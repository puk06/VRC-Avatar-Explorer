using System.Collections.ObjectModel;
using System.Reactive.Linq;
using Avalonia.Controls.Notifications;
using AvatarExplorer.Core.Data.Links;
using AvatarExplorer.Core.Extensions;
using AvatarExplorer.Core.Localization;
using AvatarExplorer.Core.Models.External.Booth;
using AvatarExplorer.Core.Models.Items;
using AvatarExplorer.Core.Services.IO;
using AvatarExplorer.Core.Services.System;
using AvatarExplorer.Core.Utils;
using AvatarExplorer.UI.Interfaces;
using AvatarExplorer.UI.Localization;
using AvatarExplorer.UI.Models.System;
using AvatarExplorer.UI.Services;
using AvatarExplorer.UI.Services.System;
using AvatarExplorer.UI.Services.Utilities;
using AvatarExplorer.UI.ViewModels.Component;
using DynamicData;
using ErrorOr;
using ReactiveUI;
using ReactiveUI.SourceGenerators;

namespace AvatarExplorer.UI.ViewModels.Overlays;

public partial class ItemEditorViewModel : ViewModelBase, IClosableViewModel
{
    [Reactive] public partial bool IsVisible { get; set; } = false;
    public string? Identifier { get; set; } = null;
    public ObservableCollection<ItemContentViewModel> ItemContents { get; set; } = [];
    [Reactive] public partial bool ShouldLinkToOriginal { get; set; } = false;

    [Reactive] public partial string Url { get; set; } = string.Empty;
    [Reactive] public partial string Title { get; set; } = string.Empty;
    [Reactive] public partial string Author { get; set; } = string.Empty;
    [Reactive] public partial int SelectedCategoryIndex { get; set; } = 0;
    public ItemCategoryViewModel? SelectedCategory => Categories.IsValidIndex(SelectedCategoryIndex) ? Categories[SelectedCategoryIndex] : null;
    [Reactive] public partial ObservableCollection<ItemCategoryViewModel> Categories { get; set; } = [];

    [Reactive] public partial string SupportedAvatarsText { get; set; } = string.Empty;
    public IEnumerable<string> SupportedAvatars { get; set; } = []; // 変更時、もしくはLocalizerの言語変更時にテキストを更新する

    private bool _supportsAllAvatars = false;
    private IEnumerable<string> _supportedAvatarsBackup = [];
    /// <summary>すべてのアバターに対応するかどうか。ONの間は個別の対応アバターを退避し、OFFに戻すと復元します。</summary>
    public bool SupportsAllAvatars
    {
        get => _supportsAllAvatars;
        set
        {
            // NOTE: ReactiveUI の RaiseAndSetIfChanged は「変更されたか」ではなく新しい値を返すため、
            // ここでは戻り値を判定に使わない。
            if (_supportsAllAvatars == value) return;

            _supportsAllAvatars = value;
            this.RaisePropertyChanged(nameof(SupportsAllAvatars));

            if (value)
            {
                _supportedAvatarsBackup = SupportedAvatars.ToArray();
                SupportedAvatars = [];
            }
            else
            {
                SupportedAvatars = _supportedAvatarsBackup;
                _supportedAvatarsBackup = [];
            }

            UpdateSupportedAvatarsText();
        }
    }

    public string Memo { get; set; } = string.Empty;

    [Reactive] public partial string TagsText { get; set; } = string.Empty;
    public IEnumerable<string> Tags { get; set; } = []; // 変更時、もしくはLocalizerの言語変更時にテキストを更新する

    [Reactive] public partial string AuthorId { get; set; } = string.Empty;
    [Reactive] public partial string BoothId { get; set; } = string.Empty;
    [Reactive] public partial string ThumbnailUrl { get; set; } = string.Empty;
    [Reactive] public partial bool SkipIndirectCommonAvatarCheck { get; set; } = false;
    [Reactive] public partial bool IsHidden { get; set; } = false;

    public IReactiveCommand AddFolderCommand { get; }
    public IReactiveCommand AddFileCommand { get; }
    public IReactiveCommand AddUrlCommand { get; }
    public IReactiveCommand RemoveContentCommand { get; }
    public IReactiveCommand FetchDataCommand { get; }
    public IReactiveCommand AddCustomCategoryCommand { get; }
    public IReactiveCommand SelectSupportedAvatarsCommand { get; }
    public IReactiveCommand EditItemMemoCommand { get; }
    public IReactiveCommand EditItemTagsCommand { get; }

    public IReactiveCommand CancelCommand { get; }
    public IReactiveCommand ConfirmCommand { get; }

    public ItemEditorViewModel()
    {
        AddFolderCommand = ReactiveCommand.CreateFromTask(SelectAndAddFolders);
        AddFileCommand = ReactiveCommand.CreateFromTask(SelectAndAddFiles);
        AddUrlCommand = ReactiveCommand.CreateFromTask(AddUrl);
        RemoveContentCommand = ReactiveCommand.Create<ItemContentViewModel>(RemoveContent);
        FetchDataCommand = ReactiveCommand.CreateFromTask(FetchData);
        AddCustomCategoryCommand = ReactiveCommand.CreateFromTask(AddCustomCategory);
        SelectSupportedAvatarsCommand = ReactiveCommand.CreateFromTask(SelectSupportedAvatars);
        EditItemMemoCommand = ReactiveCommand.CreateFromTask(EditItemMemo);
        EditItemTagsCommand = ReactiveCommand.CreateFromTask(EditItemTags);
        CancelCommand = ReactiveCommand.Create(Cancel);
        ConfirmCommand = ReactiveCommand.CreateFromTask(Confirm);
    }

    private void ResetFields()
    {
        Identifier = null;
        ItemContents.Clear();
        Url = string.Empty;
        Title = string.Empty;
        Author = string.Empty;
        SelectedCategoryIndex = -1;
        AuthorId = string.Empty;
        BoothId = string.Empty;
        ThumbnailUrl = string.Empty;
        Memo = string.Empty;
        SetSupportedAvatarsState(supportsAllAvatars: false, []);
        Tags = [];
        SkipIndirectCommonAvatarCheck = false;
        IsHidden = false;
    }

    public void Open(string? itemId = null)
    {
        ResetFields();
        Identifier = itemId;
        RefleshCategories();

        if (itemId != null)
        {
            var item = InstanceRepository.Items.Get(itemId);
            if (item != null)
            {
                // TODO: itemのソースがBooth以外も対応した場合、Itemデータベースにソースの種類を追加して、URLの生成をソースごとに分岐させる必要がある。
                if (item.BoothId != -1) Url = item.GetBoothLink(Localizer.Instance[Loc.BoothLanguageCode]);
                Title = item.Title;
                Author = item.Author;
                AuthorId = item.AuthorId;
                if (item.BoothId != -1) BoothId = item.BoothId.ToString();
                Memo = item.ItemMemo;
                SetSupportedAvatarsState(item.SupportsAllAvatars, item.SupportedAvatars);
                Tags = item.Tags;
                SkipIndirectCommonAvatarCheck = item.SkipIndirectCommonAvatarCheck;
                IsHidden = item.IsHidden;
                SelectedCategoryIndex = GetCategoryIndex(item.Category);
            }
        }
        else
        {
            SelectedCategoryIndex = 0;
        }

        ShouldLinkToOriginal = InstanceRepository.RuntimeSettings.ShouldLinkToOriginal;

        UpdateCountField();
        IsVisible = true;
    }
    public async Task Open(LaunchInfo launchInfo)
    {
        if (IsVisible && BoothId == launchInfo.BoothId)
        {
            AddContents(launchInfo.AssetPaths);
            return;
        }

        ResetFields();

        // TODO: itemのソースがBooth以外も対応した場合、Itemデータベースにソースの種類を追加して、URLの生成をソースごとに分岐させる必要がある。
        Url = string.Format(BoothLink.ItemURLWithoutAuthorFormat, Localizer.Instance[Loc.BoothLanguageCode], launchInfo.BoothId);
        BoothId = launchInfo.BoothId;

        RefleshCategories();
        SelectedCategoryIndex = 0;
        UpdateCountField();
        IsVisible = true;

        AddContents(launchInfo.AssetPaths);
        await FetchData();
    }

    public async Task Open(ImportItemInfo itemInfo)
    {
        if (IsVisible && BoothId == itemInfo.ItemID)
        {
            ItemContents.Add(new ItemContentViewModel(itemInfo.DownloadableFilename, itemInfo.DownloadURL, ItemContentType.URL));
            RemoveDuplicatePaths();
            return;
        }

        ResetFields();

        // TODO: itemのソースがBooth以外も対応した場合、Itemデータベースにソースの種類を追加して、URLの生成をソースごとに分岐させる必要がある。
        Url = string.Format(BoothLink.ItemURLWithoutAuthorFormat, Localizer.Instance[Loc.BoothLanguageCode], itemInfo.ItemID);
        BoothId = itemInfo.ItemID;

        RefleshCategories();
        SelectedCategoryIndex = 0;
        UpdateCountField();
        IsVisible = true;

        ItemContents.Add(new ItemContentViewModel(itemInfo.DownloadableFilename, itemInfo.DownloadURL, ItemContentType.URL));
        RemoveDuplicatePaths();

        await FetchData();
    }

    public void AddContents(string[] contents)
    {
        if (!IsVisible) Open();
        ItemContents.AddRange(contents.Select(i =>
        {
            var itemPathType = ItemContentType.Unknown;
            if (i.StartsWith("http")) itemPathType = ItemContentType.URL;
            else if (File.Exists(i)) itemPathType = ItemContentType.File;
            else if (Directory.Exists(i)) itemPathType = ItemContentType.Folder;

            var fileName = itemPathType == ItemContentType.URL && UriUtils.TryParse(i, out var uri)
                ? Path.GetFileName(uri.GetLeftPart(UriPartial.Path))
                : Path.GetFileName(i);

            return new ItemContentViewModel(fileName, i, itemPathType);
        }));

        RemoveDuplicatePaths();
    }

    private void RemoveDuplicatePaths()
    {
        var uniqueContents = new HashSet<string>();
        var contentsToRemove = new List<ItemContentViewModel>();

        contentsToRemove.AddRange(ItemContents.Where(i => !uniqueContents.Add(i.FullPath)));
        foreach (var content in contentsToRemove)
        {
            ItemContents.Remove(content);
        }
    }

    private void Close()
    {
        ResetFields();
        IsVisible = false;
    }
    public void OnCloseRequested() => Close();

    public int GetCategoryIndex(ItemCategory category)
    {
        for (int i = 0; i < Categories.Count; i++)
        {
            if (Categories[i].Category.Equals(category))
            {
                return i;
            }
        }

        return 0; // Default = Avatar
    }

    private void Cancel() => Close();

    public async Task Confirm()
    {
        var validationResult = ValidateFields();
        if (!validationResult) return;

        var identifier = Identifier != null ? await ConfirmEdit(Identifier) : await ConfirmCreate();

        var itemContents = ItemContents.Select(i => new ItemContentEntry
        {
            FileName = i.FileName,
            Path = i.FullPath,
            IsUrl = i.IsUrl
        }).ToList();
        var shouldLinkToOriginal = ShouldLinkToOriginal;

        Close();

        await CheckTempAvatarBoothId(identifier);

        if (itemContents.Count == 0) return;
        _ = AddContentsInBackground(identifier, itemContents, shouldLinkToOriginal);
    }

    private async Task<string> ConfirmEdit(string identifier)
    {
        var editContext = new ItemEditContext
        {
            Title = Title,
            Author = Author,
            AuthorId = AuthorId,
            BoothId = ValueParser.Int(BoothId, -1),
            ItemType = SelectedCategory?.Category.Type ?? ItemType.Avatar,
            CustomCategory = SelectedCategory?.Category.Type == ItemType.Custom ? SelectedCategory.Category.CustomCategory : string.Empty,
            ThumbnailUrl = ThumbnailUrl,
            SupportedAvatars = SupportsAllAvatars ? [] : SupportedAvatars,
            SupportsAllAvatars = SupportsAllAvatars,
            ItemMemo = Memo,
            Tags = Tags,
            IsHidden = IsHidden,
            SkipIndirectCommonAvatarCheck = SkipIndirectCommonAvatarCheck
        };

        bool updateResult = await InstanceRepository.Items.Update(identifier, editContext);
        NotificationManager.Show(
            Localizer.Instance[updateResult ? Loc.Success.Default : Loc.Error.Default],
            Localizer.Instance[updateResult ? Loc.Success.ItemEdit : Loc.Error.ItemEditFailed],
            updateResult ? NotificationType.Success : NotificationType.Error
        );
        return identifier;
    }
    private async Task<string> ConfirmCreate()
    {
        var creationContext = new ItemCreationContext
        {
            Title = Title,
            Author = Author,
            AuthorId = AuthorId,
            BoothId = ValueParser.Int(BoothId, -1),
            ItemType = SelectedCategory?.Category.Type ?? ItemType.Avatar,
            CustomCategory = SelectedCategory?.Category.Type == ItemType.Custom ? SelectedCategory.Category.CustomCategory ?? string.Empty : string.Empty,
            ThumbnailUrl = ThumbnailUrl,
            SupportedAvatars = SupportsAllAvatars ? [] : SupportedAvatars,
            SupportsAllAvatars = SupportsAllAvatars,
            ItemMemo = Memo,
            Tags = Tags,
            IsHidden = IsHidden,
            SkipIndirectCommonAvatarCheck = SkipIndirectCommonAvatarCheck
        };

        if (creationContext.BoothId != -1)
        {
            var existingSameBoothIdItem = InstanceRepository.Items.GetAll().FirstOrDefault(i => i.BoothId == creationContext.BoothId);

            if (existingSameBoothIdItem != null)
            {
                var addToExistingItem = await InstanceRepository.MainWindow.ShowYesNoDialog(
                    Localizer.Instance[Loc.Dialog.Confirmation.Default],
                    Localizer.Instance[Loc.Dialog.Confirmation.AddToExistingItem]
                );
                if (addToExistingItem) return existingSameBoothIdItem.Identifier;
            }
        }

        var item = await InstanceRepository.Items.Create(creationContext);
        NotificationManager.Show(
            Localizer.Instance[Loc.Success.Default],
            Localizer.Instance[Loc.Success.ItemAdd],
            NotificationType.Success
        );
        return item.Identifier;
    }

    private async static Task CheckTempAvatarBoothId(string identidier)
    {
        var boothId = InstanceRepository.Items.Get(identidier)?.BoothId ?? -1;
        if (boothId == -1) return;

        var sameIdAvatar = InstanceRepository.TempAvatars.GetAll()
            .Where(i => i.BoothId != -1)
            .FirstOrDefault(i => i.BoothId == boothId);
        if (sameIdAvatar == null) return;

        var resolveTempAvatar = await InstanceRepository.MainWindow.ShowYesNoDialog(
            Localizer.Instance[Loc.Dialog.Confirmation.Default],
            Localizer.Instance.Get(Loc.Dialog.Confirmation.ResolveSameBoothIdTempAvatar, sameIdAvatar.AvatarName)
        );
        if (!resolveTempAvatar) return;

        InstanceRepository.ItemGroupService.ResolveTempAvatar(sameIdAvatar.Identifier, identidier);

        NotificationManager.Show(
            Localizer.Instance[Loc.Success.Default],
            Localizer.Instance[Loc.Success.ResolveTempAvatar],
            NotificationType.Success
        );
    }

    private static async Task AddContentsInBackground(string identifier, List<ItemContentEntry> itemContents, bool shouldLinkToOriginal)
    {
        try
        {
            ErrorOr<ExtractResult>? result = null;

            await NotificationManager.ShowWithProgress(
                Localizer.Instance[Loc.Processing.AddContent.Title],
                async progress =>
                {
                    progress.Report(Localizer.Instance[Loc.Processing.AddContent.Status.Preparing], 0);

                    result = await InstanceRepository.Items.AddContents(
                        identifier,
                        itemContents,
                        shouldLinkToOriginal,
                        reportProgress: p =>
                        {
                            progress.Report(Localizer.Instance.Get(p.Message, p.Percent.ToString()), p.Percent);
                            return Task.CompletedTask;
                        }
                    );
                }
            );

            if (result == null) return;

            if (result.Value.IsError)
            {
                NotificationManager.Show(
                    Localizer.Instance[Loc.Error.Default],
                    Localizer.Instance[Loc.Error.AddContentFailed],
                    NotificationType.Error
                );
                return;
            }

            var processingFailedPathNames = result.Value.Value.ProcessingFailedPathNames;
            if (processingFailedPathNames.Count > 0)
            {
                NotificationManager.Show(
                    Localizer.Instance[Loc.Warning.Default],
                    Localizer.Instance.Get(
                        Loc.Warning.FoundProcessingFailedPath,
                        [
                            processingFailedPathNames.Count.ToString(),
                            string.Join("\n", processingFailedPathNames.Select(i => $"- {i}"))
                        ]
                    ),
                    NotificationType.Warning
                );
            }
            else
            {
                NotificationManager.Show(
                    Localizer.Instance[Loc.Success.Default],
                    Localizer.Instance[Loc.Success.ContentAdd],
                    NotificationType.Success
                );
            }
        }
        catch (Exception ex)
        {
            ErrorManager.Instance.PostInternalError("Failed to add item paths in background.", ex);
        }
    }
    private async Task SelectAndAddFolders()
    {
        var folders = await StorageService.OpenFolderDialog(
            Localizer.Instance[Loc.Dialog.SelectFolderPath],
            allowMultiple: true
        );
        if (folders == null || folders.Length == 0) return;

        ItemContents.AddRange(folders.Select(i => new ItemContentViewModel(Path.GetFileName(i), i, ItemContentType.Folder)));
        RemoveDuplicatePaths();
    }
    private async Task SelectAndAddFiles()
    {
        var files = await StorageService.OpenFileDialog(
            Localizer.Instance[Loc.Dialog.SelectFilePath],
            allowMultiple: true
        );
        if (files == null || files.Length == 0) return;

        ItemContents.AddRange(files.Select(i => new ItemContentViewModel(Path.GetFileName(i), i, ItemContentType.File)));
        RemoveDuplicatePaths();
    }
    private async Task AddUrl()
    {
        var url = await InstanceRepository.MainWindow.ShowTextDialog(Localizer.Instance[Loc.Dialog.Title.AddUrl]);
        if (string.IsNullOrEmpty(url)) return;

        if (!UriUtils.TryParse(url, out var uri))
        {
            NotificationManager.Show(
                Localizer.Instance[Loc.Error.Default],
                Localizer.Instance[Loc.Error.InvalidUrl],
                NotificationType.Error
            );
            return;
        }

        var fileName = FileNameUtils.GetSafeFileName(Path.GetFileName(uri.GetLeftPart(UriPartial.Path))) ?? "downloaded_file";
        var newFileName = await InstanceRepository.MainWindow.ShowTextDialog(
            Localizer.Instance[Loc.Dialog.Title.EditDownloadFileName],
            fileName
        );
        if (string.IsNullOrEmpty(newFileName)) return;

        ItemContents.Add(new ItemContentViewModel(newFileName, url, ItemContentType.URL));
        RemoveDuplicatePaths();
    }
    public async Task FetchData()
    {
        if (Url.Contains("booth.pm", StringComparison.OrdinalIgnoreCase))
        {
            await FetchBoothData();
            return;
        }

        NotificationManager.Show(
            Localizer.Instance[Loc.Error.Default],
            Localizer.Instance[Loc.Error.UnsupportedUrl],
            NotificationType.Error
        );
    }

    private async Task FetchBoothData()
    {
        ErrorOr<BoothItem>? fetchResult = null;
        await NotificationManager.ShowWithProgress(
            Localizer.Instance[Loc.Processing.Booth.Title],
            async progress =>
            {
                progress.Report(Localizer.Instance[Loc.Processing.Booth.Status.Fetching], 0);
                fetchResult = await BoothService.Fetch(Url, waitCooldown: true);
                progress.Report(Localizer.Instance[Loc.Processing.Booth.Status.Fetching], 100);
                await Task.Delay(300); // To ensure the progress bar is visible for a short time
            }
        );

        if (fetchResult?.IsError is false && fetchResult.Value.Value is BoothItem boothData)
        {
            Title = boothData.Title;
            Author = boothData.Shop.Name;
            SelectedCategoryIndex = GetCategoryIndex(boothData.EstimatedCategory);
            AuthorId = boothData.Shop.Id;
            BoothId = boothData.BoothId.ToString();
            ThumbnailUrl = boothData.ThumbnailUrl;

            NotificationManager.Show(
                Localizer.Instance[Loc.Success.Default],
                Localizer.Instance[Loc.Success.FetchItemInfo],
                NotificationType.Success
            );
        }
        else
        {
            NotificationManager.Show(
                Localizer.Instance[Loc.Error.Default],
                Localizer.Instance[Loc.Error.RetrieveItemFailed],
                NotificationType.Error
            );
        }
    }

    private void RemoveContent(ItemContentViewModel contentModel) => ItemContents.Remove(contentModel);

    private void RefleshCategories()
    {
        var categories = InstanceRepository.ItemGroupService
            .GetCategoryFolders(includeEmptyCategory: true)
            .Select(i => ItemCategory.FromIdentifier(i.Identifier));

        Categories.Clear();
        Categories.AddRange(categories.Select(i => new ItemCategoryViewModel(i).Update()));
    }

    private async Task AddCustomCategory()
    {
        var newCategory = await InstanceRepository.MainWindow.ShowTextDialog(Localizer.Instance[Loc.Dialog.Title.AddCustomCategory]);
        if (string.IsNullOrEmpty(newCategory)) return;

        Categories.Add(new ItemCategoryViewModel(ItemCategory.Get(newCategory)).Update());
        SelectedCategoryIndex = Categories.Count - 1;
    }

    private void SetSupportedAvatarsState(bool supportsAllAvatars, IEnumerable<string> supportedAvatars)
    {
        _supportsAllAvatars = supportsAllAvatars;
        this.RaisePropertyChanged(nameof(SupportsAllAvatars));

        SupportedAvatars = supportsAllAvatars ? [] : supportedAvatars;
        _supportedAvatarsBackup = supportsAllAvatars ? [] : supportedAvatars.ToArray();
    }

    private async Task SelectSupportedAvatars()
    {
        if (SupportsAllAvatars) return;

        var avatars = await InstanceRepository.MainWindow.ShowSelectAvatars(
            Localizer.Instance[Loc.SelectAvatars.Title.SupportedAvatars],
            SupportedAvatars.ToArray(),
            includeCommonAvatar: true,
            includeTempAvatar: true,
            allowCreateTempAvatar: true
        );
        if (avatars == null) return;

        SupportedAvatars = avatars;
        UpdateSupportedAvatarsText();
    }
    private int GetSupportedAvatarsCount()
    {
        return InstanceRepository.ItemGroupService.GetAllSupportedAvatarsIds(SupportedAvatars, false).Length;
    }

    private async Task EditItemMemo()
    {
        var newMemo = await InstanceRepository.MainWindow.ShowEditMemoDialog(Memo);
        if (newMemo == null) return;

        Memo = newMemo;
    }
    private async Task EditItemTags()
    {
        var newTags = await InstanceRepository.MainWindow.ShowEditTagsDialog(Tags.ToArray());
        if (newTags == null) return;

        Tags = newTags;
        UpdateTagsText();
    }

    private void UpdateCountField()
    {
        UpdateTagsText();
        UpdateSupportedAvatarsText();
    }
    private void UpdateTagsText() => TagsText = Localizer.Instance.Get(Loc.ItemEditor.SelectedTagsCount, Tags.Count().ToString());
    private void UpdateSupportedAvatarsText()
    {
        if (!SupportedAvatars.Any())
            SupportedAvatarsText = Localizer.Instance[Loc.ItemEditor.SupportedAvatarsNone];
        else
            SupportedAvatarsText = Localizer.Instance.Get(Loc.ItemEditor.SelectedAvatarsCount, GetSupportedAvatarsCount().ToString());
    }

    private bool ValidateFields()
    {
        // Title
        if (string.IsNullOrWhiteSpace(Title))
        {
            NotificationManager.Show(
                Localizer.Instance[Loc.Error.Default],
                Localizer.Instance[Loc.Error.Validation.EmptyTitle],
                NotificationType.Error
            );
            return false;
        }

        // Author
        if (string.IsNullOrWhiteSpace(Author))
        {
            NotificationManager.Show(
                Localizer.Instance[Loc.Error.Default],
                Localizer.Instance[Loc.Error.Validation.EmptyAuthor],
                NotificationType.Error
            );
            return false;
        }

        // Category
        if (SelectedCategory == null)
        {
            NotificationManager.Show(
                Localizer.Instance[Loc.Error.Default],
                Localizer.Instance[Loc.Error.InvalidCategory],
                NotificationType.Error
            );
            return false;
        }

        return true;
    }
}
