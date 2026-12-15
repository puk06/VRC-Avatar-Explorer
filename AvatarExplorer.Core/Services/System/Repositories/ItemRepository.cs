using AvatarExplorer.Core.Data.Paths;
using AvatarExplorer.Core.Extensions;
using AvatarExplorer.Core.Models.Items;
using AvatarExplorer.Core.Models.Search;
using AvatarExplorer.Core.Services.IO;
using AvatarExplorer.Core.Services.Network;
using AvatarExplorer.Core.Utils;
using ErrorOr;

namespace AvatarExplorer.Core.Services.System.Repositories;

public class ItemRepository : RepositoryBase<Item>
{
    /// <summary>読み込み前のアイテムデータベースのスキーマバージョンです。</summary>
    public int PreviousMigrationVersion { get; private set; } = DatabaseMigrations.ItemVersion;

    /// <summary>この読み込みで旧スキーマからマイグレーションされたかどうかを示します。</summary>
    public bool WasMigratedFromPreviousVersion => PreviousMigrationVersion < DatabaseMigrations.ItemVersion;

    /// <summary>アイテムデータのリポジトリを初期化します。</summary>
    public ItemRepository() : base(SystemPath.ItemDatabasePath) { }

    /// <summary>アイテムデータベースを読み込み、必要に応じてマイグレーションを適用します。</summary>
    public override void Load()
    {
        var migrationResult = DatabaseMigrationService.MigrateDatabase(
            Db.DatabaseFilePath,
            DatabaseMigrations.ItemVersion,
            (items, version) => DatabaseMigrations.ApplyItemMigration(items, version, AvatarExplorerApp.Instance.RuntimeSettings.DataRootDirectory));

        PreviousMigrationVersion = migrationResult.FromVersion;

        Db.Load();
        Db.MigrationVersion = DatabaseMigrations.ItemVersion;
        if (NormalizeStoredItemPaths()) Db.Save();
        InvokeUpdated();
    }

    /// <summary>
    /// データベース内のアイテムパスを OS 非依存の保存形式に正規化します。
    /// 変更が必要なアイテムが存在する場合のみ true を返します。
    /// </summary>
    private bool NormalizeStoredItemPaths()
    {
        var changed = false;

        foreach (var item in Db.Items)
        {
            var normalizedPath = ItemUtils.NormalizeStoredPath(item.ItemPath);
            if (normalizedPath == item.ItemPath) continue;

            item.UpdateItemPath(normalizedPath);
            changed = true;
        }

        return changed;
    }

    /// <summary>対応アバターが未設定のアイテム数を取得します。</summary>
    /// <returns>対応アバターが未設定のアイテム数。</returns>
    public int CountItemsWithoutSupportedAvatars() => Db.Items.Count(i => i.SupportedAvatars.IsEmpty);

    /// <summary>
    /// 対応アバターが未設定のアイテムすべてに、全アバター対応かどうかのフラグを適用します。
    /// 旧バージョンからのマイグレーション時や、設定画面からの一括設定に使用します。
    /// </summary>
    /// <param name="supportsAllAvatars">全アバター対応として扱う場合は true。</param>
    public void ApplySupportsAllAvatarsToItemsWithoutSupportedAvatars(bool supportsAllAvatars)
    {
        var targets = Db.Items
            .Where(i => i.SupportedAvatars.IsEmpty && i.SupportsAllAvatars != supportsAllAvatars)
            .ToList();

        if (targets.Count == 0) return;

        foreach (var item in targets)
            item.UpdateSupportsAllAvatars(supportsAllAvatars);

        Save();
        InvokeUpdated();
    }

    /// <summary>指定したIdentifierのアイテムを削除します。関連するフォルダは削除されません。</summary>
    /// <param name="identifier">削除するアイテムのIdentifier。</param>
    public override void Remove(string identifier) => Remove(identifier, removeFolder: false);

    /// <summary>指定したIdentifierのアイテムを削除します。removeFolderがtrueの場合はアイテムのルートフォルダも削除します。</summary>
    /// <param name="identifier">削除するアイテムのIdentifier。</param>
    /// <param name="removeFolder">アイテムのルートフォルダも削除するかどうか。</param>
    public void Remove(string identifier, bool removeFolder)
    {
        var item = Get(identifier);
        if (item == null) return;

        var rootPath = item.GetItemPath();
        if (removeFolder && Directory.Exists(rootPath))
        {
            FileSystemService.DeleteDirectory(rootPath);
        }

        Db.Remove(item.Id);
        Db.Save();
        InvokeUpdated();
    }

    /// <summary>指定した作成コンテキストから新しいアイテムを作成し、データベースに保存します。BoothIdが指定されている場合は、バックグラウンドでバリエーションハッシュのシードも行われます（アイテム作成自体は失敗しません）。</summary>
    /// <param name="context">アイテムの作成に使用するコンテキスト。</param>
    /// <returns>作成されたアイテム。</returns>
    public async Task<Item> Create(ItemCreationContext context)
    {
        var item = new Item();
        item.UpdateMetadata(
            context.Title,
            context.Author,
            context.AuthorId,
            context.BoothId,
            ItemCategory.Get(context.ItemType, context.CustomCategory),
            context.ItemMemo
        );
        var now = DatetimeUtils.GetCurrentUnixTime();
        item.SetCreationDates(now, now);
        var supportedAvatars = context.SupportedAvatars.ToArray();
        var supportsAllAvatars = context.SupportsAllAvatars && supportedAvatars.Length == 0;
        item.UpdateSupportedAvatars(supportedAvatars);
        item.UpdateSupportsAllAvatars(supportsAllAvatars);
        item.UpdateTags(context.Tags);
        item.UpdateIsHidden(context.IsHidden);
        item.UpdateSkipIndirectCommonAvatarCheck(context.SkipIndirectCommonAvatarCheck);

        var destPath = Path.Combine(SystemPath.ItemThumbnailsFolderPath, item.Id);
        var downloaded = await context.FetchThumbnailAsync(destPath, overwrite: true);
        if (!downloaded.IsError) item.UpdateThumbnailFileName(item.Id);

        Add(item);

        // BoothIdがある場合は、Createの成否に影響を与えずに非同期でVariationHashをシードする
        if (item.BoothId != -1)
        {
            _ = SeedVariationHashAsync(item.BoothId.ToString());
        }

        return item;
    }

    /// <summary>
    /// アイテム作成時にバックグラウンドでVariationHashをシードします。
    /// ネットワーク障害が発生してもアイテム作成自体には影響しないよう、エラーはErrorManagerへ通報します。
    /// </summary>
    private static async Task SeedVariationHashAsync(string itemId)
    {
        try
        {
            await AvatarExplorerApp.Instance.VariationHashRepository.EnsureVariationHash(itemId);
        }
        catch (Exception ex)
        {
            ErrorManager.Instance.PostInternalError(
                $"Failed to seed variation hash for item '{itemId}'.",
                ex
            );
        }
    }

    /// <summary>指定した編集コンテキストの内容でアイテムを更新します。nullでないプロパティのみが上書きされます。</summary>
    /// <param name="identifier">更新対象のアイテムのIdentifier。</param>
    /// <param name="context">適用する更新内容。</param>
    /// <returns>更新に成功した場合はtrue、アイテムが見つからない場合はfalse。</returns>
    public async Task<bool> Update(string identifier, ItemEditContext context)
    {
        var item = Get(identifier);
        if (item == null) return false;

        ApplyMetadataUpdates(item, context);
        ApplyCollectionUpdates(item, context);
        await UpdateThumbnailIfNeeded(item, context);

        item.UpdateTimestamp(DatetimeUtils.GetCurrentUnixTime());

        Save();
        InvokeUpdated();

        return true;
    }

    private static void ApplyMetadataUpdates(Item item, ItemEditContext context)
    {
        if (context.Title != null) item.UpdateTitle(context.Title);
        if (context.Author != null) item.UpdateAuthor(context.Author);
        if (context.AuthorId != null) item.UpdateAuthorId(context.AuthorId);
        if (context.BoothId != null) item.UpdateBoothId(context.BoothId.Value);
        if (context.ItemType != null) item.UpdateCategory(ItemCategory.Get(context.ItemType.Value, context.CustomCategory ?? item.Category.CustomCategory));
        if (context.ItemMemo != null) item.UpdateMemo(context.ItemMemo);
        if (context.ItemPath != null) item.UpdateItemPath(context.ItemPath);
        if (context.IsHidden != null) item.UpdateIsHidden(context.IsHidden.Value);
        if (context.SkipIndirectCommonAvatarCheck != null) item.UpdateSkipIndirectCommonAvatarCheck(context.SkipIndirectCommonAvatarCheck.Value);
    }

    private static void ApplyCollectionUpdates(Item item, ItemEditContext context)
    {
        if (context.SupportedAvatars != null) item.UpdateSupportedAvatars(context.SupportedAvatars);
        if (context.SupportsAllAvatars != null) item.UpdateSupportsAllAvatars(context.SupportsAllAvatars.Value);
        if (context.ImplementedAvatars != null) item.UpdateImplementedAvatars(context.ImplementedAvatars);
        if (context.Tags != null) item.UpdateTags(context.Tags);
    }

    private static async Task UpdateThumbnailIfNeeded(Item item, ItemEditContext context)
    {
        if (context.ThumbnailUrl == null) return;

        var destPath = Path.Combine(SystemPath.ItemThumbnailsFolderPath, item.Id);
        var downloaded = await context.FetchThumbnailAsync(destPath, overwrite: true);
        if (!downloaded.IsError) item.UpdateThumbnailFileName(item.Id);
    }

    /// <summary>アイテムにコンテンツ（ファイル・フォルダ・URL）を追加します。</summary>
    /// <remarks>
    /// <para>ローカルファイル/フォルダはアイテムフォルダへコピー（またはリンク）されます。アーカイブファイルは自動的に展開されます。</para>
    /// <para>URL はダウンロード後に展開処理が行われます。</para>
    /// </remarks>
    /// <param name="identifier">対象のアイテムのIdentifier。</param>
    /// <param name="contents">追加するコンテンツのコレクション。</param>
    /// <param name="shouldLinkToOriginal"><see langword="true"/> の場合、フォルダはコピーせず元フォルダへのリンクとなります。</param>
    /// <param name="removeOriginal">アーカイブ展開後に元ファイルを削除するかどうか。<see langword="null"/> の場合は <c>RuntimeSettings</c> の値が使用されます。</param>
    /// <param name="reportProgress">進捗を報告するコールバック（省略可）。どのスレッドからも呼び出される可能性があります。</param>
    /// <returns>展開結果を含む <see cref="ErrorOr{ExtractResult}"/>。アイテムが見つからない場合は NotFound エラー。</returns>
    public async Task<ErrorOr<ExtractResult>> AddContents(string identifier, IEnumerable<ItemContentEntry> contents, bool shouldLinkToOriginal, bool? removeOriginal = null, Func<(string Message, int Percent), Task>? reportProgress = null)
    {
        static string GetSafePath(Item item, string dataRootDirectory)
        {
            var defaultFolderName = item.BoothId != -1 ? $"{item.BoothId} - {item.Title}" : item.Title;
            var folderName = FileNameUtils.GetSafeFileName(defaultFolderName);
            if (string.IsNullOrEmpty(folderName))
            {
                if (item.BoothId != -1)
                    folderName = item.BoothId.ToString();
                else
                    folderName = item.Id;
            }

            return FileSystemService.GetUniquePath(dataRootDirectory, folderName, true);
        }

        var item = Get(identifier);
        if (item == null) return Error.NotFound(description: "Item not found.");

        var settings = AvatarExplorerApp.Instance.RuntimeSettings;

        var currentRootPath = item.GetItemPath();
        var defaultExtractPath = string.IsNullOrEmpty(currentRootPath) ? GetSafePath(item, settings.DataRootDirectory) : currentRootPath;
        var result = await FileSystemService.ExtractItemContents(defaultExtractPath, contents, shouldLinkToOriginal, settings.MaxDegreeOfParallelism, removeOriginal ?? settings.RemoveOriginal, settings.ExtractNestedArchives, reportProgress);
        if (result.IsError) return Error.Failure(description: "Failed to extract item paths.");

        if (!string.IsNullOrEmpty(result.Value.ItemParentFolder)) item.UpdateItemPath(ItemUtils.GetRelativePath(result.Value.ItemParentFolder));
        item.UpdateItemPaths(item.ItemPaths.Concat(result.Value.FolderPaths));

        item.UpdateTimestamp(DatetimeUtils.GetCurrentUnixTime());

        Save();
        InvokeUpdated();

        return result;
    }

    /// <summary>
    /// アイテムのパスを削除します。ItemPathsに含まれている場合は追跡からも削除されます。
    /// </summary>
    /// <param name="identifier"></param>
    /// <param name="path"></param>
    /// <param name="deleteFolder"></param>
    /// <returns></returns>
    public async Task RemovePath(string identifier, string path, bool deleteFolder)
    {
        var item = Get(identifier);
        if (item == null) return;

        if (item.ItemPaths.Contains(path))
        {
            item.UpdateItemPaths(item.ItemPaths.Where(p => p != path));
        }

        if (deleteFolder && Directory.Exists(path))
        {
            FileSystemService.DeleteDirectory(path);
        }

        Save();
        InvokeUpdated();
    }

    /// <summary>アイテム一覧をカテゴリIdentifier別にグループ化します。組み込みカテゴリ（type:）が先に、カスタムカテゴリが後に並びます。</summary>
    /// <param name="items">グループ化するアイテムの列挙可能なコレクション。</param>
    /// <returns>カテゴリIdentifierと、そのカテゴリに属するアイテムIDのリストのペアの列挙可能なコレクション。</returns>
    public static IEnumerable<KeyValuePair<string, List<string>>> CategorizeItems(IEnumerable<Item> items)
    {
        var result = new Dictionary<string, List<string>>();

        foreach (var item in items)
        {
            var key = item.Category.Identifier;

            if (!result.TryGetValue(key, out var list))
            {
                list = [];
                result[key] = list;
            }

            list.Add(item.Id);
        }

        return result
            .OrderBy(kvp => kvp.Key.StartsWith(ItemCategory.TypeCategoryPrefix) ? 0 : 1)
            .ThenBy(kvp => kvp.Key.StartsWith(ItemCategory.TypeCategoryPrefix) ? int.Parse(kvp.Key[5..]) : 0)
            .ThenBy(kvp => kvp.Key);
    }

    /// <summary>指定したアイテムのルートパスおよび追加パスに含まれるフォルダ一覧を取得します。</summary>
    /// <param name="id">対象のアイテムのIdentifier（またはID）。</param>
    /// <returns>フォルダパスのリスト。アイテムが見つからない場合は空のリスト。</returns>
    public List<string> EnumerateItemFolders(string id)
    {
        var item = Get(id);
        if (item == null) return [];

        var folders = new List<string>();
        var root = item.GetItemPath();

        if (Directory.Exists(root))
        {
            if (Directory.GetFiles(root).Length > 0)
                folders.Add(root);

            folders.AddRange(Directory.GetDirectories(root));
        }

        folders.AddRange(item.ItemPaths);

        return folders;
    }

    /// <summary>指定したアイテムに含まれる全ファイルを再帰的に列挙します。</summary>
    /// <param name="id">対象のアイテムのIdentifier（またはID）。</param>
    /// <returns>アイテムファイルのリスト。アイテムが見つからない場合は空のリスト。</returns>
    public List<ItemFile> EnumerateItemFiles(string id)
    {
        var item = Get(id);
        if (item == null) return [];

        var files = new List<ItemFile>();

        var root = item.GetItemPath();
        if (Directory.Exists(root))
        {
            foreach (var rootFile in FileSystemService.EnumerateFiles(root, isRecursive: false))
                files.Add(new(root, rootFile));

            foreach (var rootFolder in Directory.GetDirectories(root))
            {
                foreach (var rootFolderFile in FileSystemService.EnumerateFiles(rootFolder, isRecursive: true))
                {
                    files.Add(new(rootFolder, rootFolderFile));
                }
            }
        }

        foreach (var otherFolder in item.ItemPaths)
        {
            foreach (var otherFile in FileSystemService.EnumerateFiles(otherFolder, isRecursive: true))
            {
                files.Add(new(otherFolder, otherFile));
            }
        }

        return files;
    }

    /// <summary>指定したアイテム内のファイルを検索文字列で絞り込みます。フィールド指定トークンは無視されます。</summary>
    /// <param name="id">対象のアイテムのIdentifier（またはID）。</param>
    /// <param name="searchString">ファイル名に対して部分一致（大文字小文字区別なし）で検索する文字列。</param>
    /// <returns>条件に一致したアイテムファイルの配列。アイテムが見つからない場合は空の配列。</returns>
    public ItemFile[] SearchItemFiles(string id, string searchString)
    {
        var item = Get(id);
        if (item == null) return [];

        return SearchItemFiles(EnumerateItemFiles(id), searchString);
    }

    /// <summary>列挙済みのアイテムファイルを検索文字列で絞り込みます。フィールド指定トークンは無視されます。</summary>
    /// <param name="files">検索対象のアイテムファイル。</param>
    /// <param name="searchString">ファイル名に対して部分一致（大文字小文字区別なし）で検索する文字列。</param>
    /// <returns>条件に一致したアイテムファイルの配列。</returns>
    public ItemFile[] SearchItemFiles(IEnumerable<ItemFile> files, string searchString)
    {
        var query = SearchQueryParser.Parse(searchString);

        return files
            .Where(f => query.Tokens.All(t => IsMatch(f.FileName, t)))
            .ToArray();
    }

    private static bool IsMatch(string fileName, SearchQueryToken token)
    {
        if (token.Field != null) return false; // フィールド指定がある場合は無視する
        var value = token.Value;
        if (token.IsNegation) return !fileName.Contains(value, StringComparison.OrdinalIgnoreCase);
        else return fileName.Contains(value, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>指定した画像ファイルからアイテムのサムネイルを更新します。</summary>
    /// <param name="identifier">対象のアイテムのIdentifier。</param>
    /// <param name="imageFilePath">サムネイルとして設定する画像ファイルのパス。</param>
    /// <returns>成功した場合はSuccess、アイテムが見つからない場合はNotFoundエラー。</returns>
    public async Task<ErrorOr<Success>> UpdateThumbnail(string identifier, string imageFilePath)
    {
        var item = Get(identifier);
        if (item == null) return Error.NotFound(description: "Item not found.");

        var destPath = Path.Combine(SystemPath.ItemThumbnailsFolderPath, item.Id);
        var result = await FileSystemService.CopyFileAsync(imageFilePath, destPath);
        if (result.IsError) return Error.Failure(description: result.Errors.ToErrorString());

        item.UpdateThumbnailFileName(item.Id);
        item.UpdateTimestamp(DatetimeUtils.GetCurrentUnixTime());

        Save();
        InvokeUpdated();

        return Result.Success;
    }

    /// <summary>カスタムカテゴリ名を一括で変更します。該当する全アイテムのカテゴリが新しい名前に更新されます。</summary>
    /// <param name="oldname">変更前のカスタムカテゴリ名。</param>
    /// <param name="newName">変更後のカスタムカテゴリ名。</param>
    public void RenameCustomCategory(string oldname, string newName)
    {
        var newCategory = ItemCategory.Get(newName);

        GetAll()
            .Where(i => i.Category.Type == ItemType.Custom && i.Category.CustomCategory == oldname)
            .ForEach(i => i.UpdateCategory(newCategory));

        Save();
        InvokeUpdated();
    }

    /// <summary>Boothから商品のサムネイル画像を取得し、アイテムのサムネイルを更新します。</summary>
    /// <param name="identifier">対象のアイテムのIdentifier。</param>
    /// <returns>成功した場合はSuccess、アイテムが見つからない、またはBoothIdが未設定・サムネイル取得失敗の場合はエラー。</returns>
    public async Task<ErrorOr<Success>> FetchThumbnailFromBooth(string identifier)
    {
        var item = Get(identifier);
        if (item == null) return Error.NotFound(description: "Item not found.");
        if (item.BoothId == -1) return Error.Failure(description: "Item has no Booth ID.");

        var boothResult = await BoothService.Fetch(item.BoothId.ToString());
        if (boothResult.IsError) return Error.Failure(description: boothResult.Errors.ToErrorString());

        var thumbnailUrl = boothResult.Value.ThumbnailUrl;
        if (string.IsNullOrEmpty(thumbnailUrl)) return Error.Failure(description: "No thumbnail found on Booth.");

        var destPath = Path.Combine(SystemPath.ItemThumbnailsFolderPath, item.Id);
        var downloaded = await Downloader.Fetch(thumbnailUrl, destPath, overwrite: true);
        if (downloaded.IsError) return Error.Failure(description: downloaded.Errors.ToErrorString());

        item.UpdateThumbnailFileName(item.Id);

        Save();
        InvokeUpdated();

        return Result.Success;
    }

    /// <summary>指定したソースカテゴリに属する全アイテムをターゲットカテゴリに統合（移動）します。</summary>
    /// <param name="sourceCategory">統合元のカテゴリ。</param>
    /// <param name="targetCategory">統合先のカテゴリ。</param>
    public void MergeCategory(ItemCategory sourceCategory, ItemCategory targetCategory)
    {
        var targetItems = GetAll()
            .Where(i => i.Category.Equals(sourceCategory))
            .ToList();

        targetItems.ForEach(i => i.UpdateCategory(targetCategory));

        Save();
        InvokeUpdated();
    }

    /// <summary>タグ名を一括で変更します。該当する全アイテムのタグが新しい名前に更新されます。</summary>
    /// <param name="oldTag">変更前のタグ名。</param>
    /// <param name="newTag">変更後のタグ名。</param>
    public void RenameTag(string oldTag, string newTag)
    {
        var targetItems = GetAll().Where(i => i.Tags.Contains(oldTag));
        if (!targetItems.Any()) return;

        targetItems
            .ForEach(i =>
            {
                var updatedTags = i.Tags.Select(t => t == oldTag ? newTag : t);
                i.UpdateTags(updatedTags);
            });

        Save();
        InvokeUpdated();
    }

    /// <summary>指定したタグを全アイテムから削除します。</summary>
    /// <param name="tag">削除するタグ名。</param>
    public void RemoveTag(string tag)
    {
        var targetItems = GetAll().Where(i => i.Tags.Contains(tag));
        if (!targetItems.Any()) return;

        targetItems
            .ForEach(i =>
            {
                var updatedTags = i.Tags.Where(t => t != tag);
                i.UpdateTags(updatedTags);
            });

        Save();
        InvokeUpdated();
    }

    /// <summary>データベース内のアイテムのカテゴリ（ItemType）を検証し、必要に応じて自動修正します。avatarExistがtrueの場合、または未定義のカテゴリ（Type値が11以上）が存在する場合に実行されます。</summary>
    /// <param name="avatarExist">ユーザーがアバターを追加したことがあるかどうか。trueの場合はカテゴリのずれを補正します。</param>
    public void ValidateAndAutoFixItemType(bool avatarExist)
    {
        var items = GetAll();
        var unknownCategoryExists = items.Any(i => (int)i.Category.Type >= 11);
        if (avatarExist || unknownCategoryExists)
        {
            int offset = 0;
            if (avatarExist) offset = (int)items.Min(i => i.Category.Type) - (int)ItemType.Avatar;
            if (unknownCategoryExists) offset = (int)items.Max(i => i.Category.Type) - (int)ItemType.Custom;
            foreach (var item in items)
            {
                item.UpdateCategory(ItemCategory.Get(item.Category.Type - offset, item.Category.CustomCategory));
            }

            Save();
            InvokeUpdated();
        }
    }
}
