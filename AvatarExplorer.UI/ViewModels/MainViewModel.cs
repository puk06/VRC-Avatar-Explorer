using System.Collections.ObjectModel;
using System.Reactive.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Notifications;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using AvatarExplorer.Core.Extensions;
using AvatarExplorer.Core.Interfaces;
using AvatarExplorer.Core.Localization;
using AvatarExplorer.Core.Models.Items;
using AvatarExplorer.Core.Services.Avatars;
using AvatarExplorer.Core.Services.Items;
using AvatarExplorer.Core.Services.System;
using AvatarExplorer.Core.Utils;
using AvatarExplorer.UI.Extensions;
using AvatarExplorer.UI.Factories;
using AvatarExplorer.UI.Interfaces;
using AvatarExplorer.UI.Localization;
using AvatarExplorer.UI.Models.Common;
using AvatarExplorer.UI.Models.Settings;
using AvatarExplorer.UI.Models.Sort;
using AvatarExplorer.UI.Models.System;
using AvatarExplorer.UI.Services;
using AvatarExplorer.UI.Services.External;
using AvatarExplorer.UI.Services.Sort;
using AvatarExplorer.UI.Services.System;
using AvatarExplorer.UI.Services.Utilities;
using AvatarExplorer.UI.Services.ViewControl;
using AvatarExplorer.UI.ViewModels.Component;
using AvatarExplorer.UI.ViewModels.Managers;
using AvatarExplorer.UI.ViewModels.Panels;
using ReactiveUI;
using ReactiveUI.SourceGenerators;

namespace AvatarExplorer.UI.ViewModels;

public partial class MainViewModel : ViewModelBase, IInitializable, IPostInitializable
{
    #region Properties
    public AdvancedSearchViewModel AdvancedSearchVM { get; } = new();
    public BulkImportViewModel BulkImportVM { get; } = new();
    public BulkImportPresetViewModel BulkImportPresetVM { get; } = new();
    public BoothFilesViewModel BoothFilesVM { get; } = new();

    [Reactive] public partial ObservableCollection<PathSegment> PathSegments { get; set; } = [];
    [Reactive] public partial bool HasOverflow { get; set; }
    [Reactive] public partial string SearchText { get; set; } = string.Empty;

    [Reactive] public partial int SelectedCategory { get; set; } = 0;
    [Reactive] public partial IEnumerable<ItemViewModel> LeftItems { get; set; } = [];
    [Reactive] public partial IEnumerable<ItemViewModel> MainItems { get; set; } = [];
    [Reactive] public partial bool IsMainItemsEmpty { get; set; }
    [Reactive] public partial bool IsItemFolderView { get; private set; }

    [Reactive] public partial MainItemViewMode MainViewMode { get; set; } = MainItemViewMode.List;
    [Reactive] public partial int MainGridItemSize { get; set; } = (int)GridItemSize.Medium;
    [Reactive] public partial int MainGridTagsDisplay { get; set; } = (int)GridTagDisplayMode.OnHover;
    [Reactive] public partial int MainSortOrder { get; set; } = (int)ItemSortOrder.UpdatedDate;
    [Reactive] public partial int MainSortDirection { get; set; } = (int)SortDirection.Descending;
    [Reactive] public partial int MainImplementedSort { get; set; } = (int)ImplementedSort.None;
    [Reactive] public partial bool MainReverseSearchResults { get; set; }

    [Reactive] public partial PanelPageInfo LeftPageInfo { get; set; } = new();
    [Reactive] public partial PanelPageInfo RightPageInfo { get; set; } = new();

    [Reactive] public partial bool IsSidePanelVisible { get; set; }
    [Reactive] public partial int SelectedSidePanelTab { get; set; }
    [Reactive] public partial double SidePanelMinWidth { get; set; } = 50;
    [Reactive] public partial double SidePanelMaxWidth { get; set; } = 50;
    [Reactive] public partial GridLength SidePanelWidth { get; set; } = new(50);

    [Reactive] public partial Bitmap? HoverThumbnailImage { get; set; }
    [Reactive] public partial bool IsHoverThumbnailVisible { get; set; }
    [Reactive] public partial PixelPoint HoverThumbnailPosition { get; set; }
    #endregion

    #region Commands
    public IReactiveCommand UndoCommand { get; }
    public IReactiveCommand HomeCommand { get; }
    public IReactiveCommand OpenSettingsCommand { get; }
    public IReactiveCommand AddItemCommand { get; }
    public IReactiveCommand OpenSidePanelCommand { get; }
    public IReactiveCommand SidePanelButtonPressedCommand { get; }
    public IReactiveCommand SelectLeftItemCommand { get; }
    public IReactiveCommand SelectRightItemCommand { get; }
    public IReactiveCommand OpenFolderCategoryCommand { get; }
    public IReactiveCommand NavigateToSegmentCommand { get; }

    public IReactiveCommand LeftGoFirstCommand { get; }
    public IReactiveCommand LeftGoPrevCommand { get; }
    public IReactiveCommand LeftGoNextCommand { get; }
    public IReactiveCommand LeftGoLastCommand { get; }
    public IReactiveCommand RightGoFirstCommand { get; }
    public IReactiveCommand RightGoPrevCommand { get; }
    public IReactiveCommand RightGoNextCommand { get; }
    public IReactiveCommand RightGoLastCommand { get; }
    #endregion

    #region Fields
    private readonly ItemGroupService _itemGroupService;
    private readonly ItemNavigationService _itemNavigationService;
    private readonly HoverThumbnailManager _hoverThumbnailManager;
    private readonly SidePanelManager _sidePanelManager;
    private readonly StateCacheManager _stateCacheManager;
    private readonly SearchManager _searchManager;
    private readonly SkipController _sortSkip = new(); // SortOrderのLocalization更新時などに、無駄にRefresh()が呼ばれないようにするためのObservable

    private List<ItemViewModel> _allLeftItems = [];
    private List<ItemViewModel> _allMainItems = [];

    private string? _searchItemBaseState;
    private bool _hasSearchItem;

    private readonly HashSet<string> _processingUnitypackages = [];

    private readonly Guid _preLevel0StateGuid = Guid.NewGuid();
    private readonly Guid _preLevel1StateGuid = Guid.NewGuid();
    private readonly Guid _initialWindowStateGuid = Guid.NewGuid();
    private const string _initialWindowState = "initial_window_state";
    private bool _isPreviousScreenSearch = false;

    private readonly HashSet<Guid> _skippedGuids = [];

    private static UserPreferences UserPreferences => InstanceRepository.UserPreferences;
    #endregion

    #region Constructor
    public MainViewModel()
    {
        UndoCommand = ReactiveCommand.Create(Undo);
        HomeCommand = ReactiveCommand.Create(GoHome);
        OpenSettingsCommand = ReactiveCommand.Create(OpenSettings);
        AddItemCommand = ReactiveCommand.Create(OpenItemEditor);
        SidePanelButtonPressedCommand = ReactiveCommand.Create<int>(SidePanelButtonPressed);
        SelectLeftItemCommand = ReactiveCommand.Create<ItemViewModel>(OnLeftItemSelected);
        SelectRightItemCommand = ReactiveCommand.Create<ItemViewModel>(OnRightItemSelected);
        OpenFolderCategoryCommand = ReactiveCommand.Create<FolderCategoryShortcut>(OpenFolderCategory);
        OpenSidePanelCommand = ReactiveCommand.Create<string>(i => OpenSidePanel(ValueParser.Int(i)));
        NavigateToSegmentCommand = ReactiveCommand.Create<string>(NavigateToSegment);

        LeftGoFirstCommand = ReactiveCommand.Create(LeftPageInfo.GoFirst);
        LeftGoPrevCommand = ReactiveCommand.Create(LeftPageInfo.GoPrev);
        LeftGoNextCommand = ReactiveCommand.Create(LeftPageInfo.GoNext);
        LeftGoLastCommand = ReactiveCommand.Create(LeftPageInfo.GoLast);
        RightGoFirstCommand = ReactiveCommand.Create(RightPageInfo.GoFirst);
        RightGoPrevCommand = ReactiveCommand.Create(RightPageInfo.GoPrev);
        RightGoNextCommand = ReactiveCommand.Create(RightPageInfo.GoNext);
        RightGoLastCommand = ReactiveCommand.Create(RightPageInfo.GoLast);

        _itemGroupService = InstanceRepository.ItemGroupService;
        _itemNavigationService = InstanceRepository.NavigationService;

        _hoverThumbnailManager = new HoverThumbnailManager(this);
        _sidePanelManager = new SidePanelManager(this);
        _stateCacheManager = new StateCacheManager(_itemNavigationService);
        _searchManager = new SearchManager(
            _itemGroupService,
            () => SearchText,
            () => AdvancedSearchVM,
            () => Refresh(false)
        );

        InitializableRegistry.Register(0, (IInitializable)this);
        InitializableRegistry.Register(0, (IPostInitializable)this);
    }

    public async Task Initialize()
    {
        UpdateSortSettings();
        UpdateViewSettings();
        UpdateDefaultCategoryTab();
        InitializeSubscriptions();

        Localizer.Instance.LanguageChanged += () =>
        {
            var previousSize = MainGridItemSize;
            MainGridItemSize = -1;
            MainGridItemSize = previousSize; // For localization of grid item size

            var previousTagsDisplay = MainGridTagsDisplay;
            MainGridTagsDisplay = -1;
            MainGridTagsDisplay = previousTagsDisplay; // For localization of grid tags display

            _sortSkip.SkipNext(); // 最後にRefleshAllItems()が呼ばれるので、次のSortSettings()の更新は無視する
            UpdateSortSettings();
            RefreshAllItems();
        };
        InstanceRepository.UserPreferencesRepository.OnSettingsChanged += _ =>
        {
            _sortSkip.SkipNext(); // 最後にReflesh()が呼ばれるので、次のSortSettings()の更新は無視する
            UpdateSortSettings();
            UpdateViewSettings();
            UpdateItemsPerPage();
            Refresh();
        };
        _itemNavigationService.SelectionChanged += () =>
        {
            // 履歴から消えたノードは Undo で二度と pop されないため、追跡対象から外す
            var nodeIds = _itemNavigationService.GetCurrentSelectionNodes().Select(node => node.Id).ToHashSet();
            _skippedGuids.RemoveWhere(guid => !nodeIds.Contains(guid));
        };
        _itemNavigationService.FileOpenRequested += OnFileOpenRequested;
        AdvancedSearchVM.SearchPropertyChanged += _searchManager.RestartTimer;
        BulkImportVM.OnItemsAdded += () => OpenSidePanel(1);
    }

    public async Task OnInitialized()
    {
        UpdateItemsPerPage();
        Refresh();
    }

    private void InitializeSubscriptions()
    {
        LeftPageInfo.WhenAnyValue(x => x.CurrentPage).Subscribe(_ => RefreshLeftItems());
        RightPageInfo.WhenAnyValue(x => x.CurrentPage).Subscribe(_ => RefreshMainItems());

        this.WhenAnyValue(i => i.SelectedCategory)
            .Subscribe(_ => UpdateLeftPanelItems());

        this.WhenAnyValue(x => x.SearchText)
            .Skip(1)
            .Subscribe(_ => _searchManager.RestartTimer());

        this.WhenAnyValue(x => x.SidePanelWidth)
            .Subscribe(width => _sidePanelManager.OnWidthChanged(width.Value));

        Observable
            .Merge(
                Observable.FromEvent(h => InstanceRepository.Items.OnUpdated += h, h => InstanceRepository.Items.OnUpdated -= h),
                Observable.FromEvent(h => InstanceRepository.CommonAvatars.OnUpdated += h, h => InstanceRepository.CommonAvatars.OnUpdated -= h),
                Observable.FromEvent(h => InstanceRepository.TempAvatars.OnUpdated += h, h => InstanceRepository.TempAvatars.OnUpdated -= h)
            )
            .Throttle(TimeSpan.FromMilliseconds(100))
            .Subscribe(async _ => await Dispatcher.UIThread.InvokeAsync(() => Refresh()));

        Observable
            .Merge(
                this.WhenAnyValue(x => x.MainSortOrder),
                this.WhenAnyValue(x => x.MainSortDirection),
                this.WhenAnyValue(x => x.MainImplementedSort),
                this.WhenAnyValue(x => x.MainReverseSearchResults).Select(reverse => reverse ? 1 : 0)
            )
            .Throttle(TimeSpan.FromMilliseconds(100))
            .Skip(1)
            .SkipControlled(_sortSkip)
            .Subscribe(async _ => await Dispatcher.UIThread.InvokeAsync(() => Refresh()));
    }
    #endregion

    #region Hover Thumbnail
    public void ShowHoverThumbnail(ItemViewModel item) => _hoverThumbnailManager.Show(item);
    public void HideHoverThumbnail() => _hoverThumbnailManager.Hide();
    public void UpdateHoverThumbnailPosition(PixelPoint position) => _hoverThumbnailManager.UpdatePosition(position);
    #endregion

    #region Navigation
    public async void OnFileOpenRequested(string file)
    {
        if (PathUtils.IsUnitypackageFile(file))
        {
            _ = HandleUnitypackage(file);
        }
        else
        {
            var result = await LauncherService.OpenFile(file);
            if (result.IsError)
            {
                NotificationManager.Show(
                    Localizer.Instance[Loc.Error.Default],
                    Localizer.Instance[Loc.Error.OpenFileFailed],
                    NotificationType.Error
                );
            }
        }
    }
    private async Task HandleUnitypackage(string filePath)
    {
        if (_processingUnitypackages.Contains(filePath))
        {
            NotificationManager.Show(
                Localizer.Instance[Loc.Error.Default],
                Localizer.Instance[Loc.Error.UnitypackageAlreadyProcessing],
                NotificationType.Error
            );
            return;
        }

        var itemId = _itemNavigationService.GetCurrentItemId();
        if (itemId == null)
        {
            NotificationManager.Show(
                Localizer.Instance[Loc.Error.Default],
                Localizer.Instance[Loc.Error.FailedToGetCurrentItem],
                NotificationType.Error
            );
            return;
        }

        var item = InstanceRepository.Items.Get(itemId);
        if (item == null)
        {
            NotificationManager.Show(
                Localizer.Instance[Loc.Error.Default],
                Localizer.Instance[Loc.Error.ItemNotFound],
                NotificationType.Error
            );
            return;
        }

        _processingUnitypackages.Add(filePath);
        try
        {
            var displayName = UnitypackageService.GetCategoryDisplayName(item.Category);
            await UnitypackageService.ImportWithProgress(
                [new() { FilePath = filePath, CategoryDisplayName = displayName }]
            );
        }
        finally
        {
            _processingUnitypackages.Remove(filePath);
        }
    }
    public void OpenSidePanel(int index) => _sidePanelManager.Open(index);
    #endregion

    #region Refresh
    private void UpdateItemsPerPage()
    {
        var itemsPerPage = UserPreferences.ItemsPerPage;
        LeftPageInfo.PageSize = RightPageInfo.PageSize = itemsPerPage;
    }
    private void UpdateSortSettings()
    {
        MainSortOrder = -1;
        MainSortOrder = (int)UserPreferences.SortOrder;

        MainSortDirection = -1;
        MainSortDirection = (int)UserPreferences.SortDirection;

        MainImplementedSort = -1;
        MainImplementedSort = (int)UserPreferences.ImplementedSort;

        MainReverseSearchResults = UserPreferences.ReverseSearchResults;
    }

    private void UpdateViewSettings()
    {
        MainViewMode = UserPreferences.MainViewMode;

        MainGridItemSize = -1;
        MainGridItemSize = (int)UserPreferences.GridItemSize;

        MainGridTagsDisplay = -1;
        MainGridTagsDisplay = (int)UserPreferences.GridTagsDisplay;
    }

    /// <summary>起動時に表示するカテゴリタブをユーザー設定に合わせて選択します。</summary>
    private void UpdateDefaultCategoryTab()
    {
        SelectedCategory = UserPreferences.DefaultCategoryTab switch
        {
            DefaultCategoryTab.Author => (int)QueryType.Author,
            DefaultCategoryTab.Avatar => (int)QueryType.Avatar,
            _ => (int)QueryType.Category
        };
    }

    /// <summary>右上の表示オプションの設定をユーザー設定へ保存します。</summary>
    public void SaveDisplayOptions()
    {
        var current = InstanceRepository.UserPreferences;
        var updated = current with
        {
            MainViewMode = MainViewMode,
            GridItemSize = (GridItemSize)MainGridItemSize,
            GridTagsDisplay = (GridTagDisplayMode)MainGridTagsDisplay,
            SortOrder = (ItemSortOrder)MainSortOrder,
            SortDirection = (SortDirection)MainSortDirection,
            ImplementedSort = (ImplementedSort)MainImplementedSort,
            ReverseSearchResults = MainReverseSearchResults,
            UiScale = MainWindowViewModel.ClampUiScale(InstanceRepository.MainWindow.UiScale)
        };

        if (updated == current) return;
        InstanceRepository.UserPreferencesRepository.UpdateWithoutNotify(updated);
    }

    private void Refresh(bool refreshLeftPanelItems = true, Guid? restoreRightStateGuid = null)
    {
        if (refreshLeftPanelItems) UpdateLeftPanelItems();

        if (!string.IsNullOrWhiteSpace(_searchManager.ActiveSearchQuery))
            RefreshSearchResults(_searchManager.ActiveSearchQuery);
        else
            RefreshNavigationView(restoreRightStateGuid);
    }

    private void RefreshSearchResults(string searchQuery)
    {
        IsItemFolderView = false;

        // 検索前の画面状態を保存
        // 通常画面から検索に入るところ（Lv0）: _preLevel0StateGuid に保存
        // アイテム表示中からファイル検索に入るところ（Lv1）: _preLevel1StateGuid に保存
        if (!_isPreviousScreenSearch)
        {
            if (_hasSearchItem)
                _stateCacheManager.SaveRightStateIfAbsent(RightPageInfo, _preLevel1StateGuid);
            else
                _stateCacheManager.SaveRightStateIfAbsent(RightPageInfo, _preLevel0StateGuid);
        }
        _isPreviousScreenSearch = true;

        var sortOrder = (ItemSortOrder)MainSortOrder;
        var sortDirection = (SortDirection)MainSortDirection;
        var isFolderSearchEnabled = UserPreferences.EnableSearchInFolder && _itemNavigationService.GetCurrentItemId() != null;
        var isAnimated = UserPreferences.EnableButtonAnimation;

        IEnumerable<IIdentifiable> results = isFolderSearchEnabled
            ? _itemNavigationService.SearchFilesForCurrentItem(searchQuery)
            : _searchManager.SearchItems(searchQuery);

        if (MainReverseSearchResults)
            results = results.Reverse();

        DisposeItemViewModels(_allMainItems);
        _allMainItems = results
            .Select(i => CreateItemViewModel(i, isAnimated))
            .ToList();

        RightPageInfo.TotalItems = _allMainItems.Count;

        if (_searchManager.IsRestoring)
        {
            _searchManager.RestorePageInfo(RightPageInfo);
            _searchManager.MarkAsRestored();
        }
        else
        {
            RightPageInfo.Reset();
        }

        RefreshMainItems();

        PathSegments = [new PathSegment
        {
            DisplayName = _searchManager.ActiveSearchQueryDisplayText ?? _searchManager.ActiveSearchQuery ?? ""
        }];
    }

    private void RefreshNavigationView(Guid? restoreRightStateGuid = null)
    {
        IsItemFolderView = _itemNavigationService.CurrentState?.Value is { } state
            && ItemNavigationService.TryParseState(state, out var prefix, out _)
            && prefix == ItemNavigationService.ItemPrefix;

        var avatarId = _itemNavigationService.GetCurrentAvatarId();
        var commonAvatars = InstanceRepository.CommonAvatars.GetAll();
        var sortOrder = (ItemSortOrder)MainSortOrder;
        var sortDirection = (SortDirection)MainSortDirection;
        var implementedSort = (ImplementedSort)MainImplementedSort;
        var implementedEnabled = implementedSort != ImplementedSort.None;

        var navigationables = _itemNavigationService.GetCurrentSelectionView();
        var items = navigationables.OfType<Item>().ToList();
        var nonItems = navigationables.Where(i => i is not Item).ToList();

        var sortedItems = SortNavigationItems(items, sortOrder, sortDirection, implementedSort, avatarId);
        var sortedNavigationables = sortedItems.Cast<IIdentifiable>().Concat(nonItems);
        var folderCategories = IsItemFolderView
            ? navigationables.OfType<Folder>().SelectMany(folder => folder.FileCategories).Distinct().Order().ToArray()
            : [];

        var isAnimated = UserPreferences.EnableButtonAnimation;

        DisposeItemViewModels(_allMainItems);
        _allMainItems = sortedNavigationables
            .Select(nav => CreateItemViewModelWithStatus(nav, avatarId, commonAvatars, implementedEnabled, isAnimated, folderCategories))
            .ToList();

        RightPageInfo.TotalItems = _allMainItems.Count;
        RefreshMainItems();

        PathSegments = new ObservableCollection<PathSegment>(
            BuildPathSegments(_itemNavigationService.GetCurrentSelectionNodes().Select(i => i.Value)));

        // TotalItems 設定後に復元する（0クランプによるページリセットを回避）
        if (restoreRightStateGuid != null)
        {
            _stateCacheManager.RestoreRightState(RightPageInfo, restoreRightStateGuid);
        }
        else if (_isPreviousScreenSearch)
        {
            if (_hasSearchItem)
                _stateCacheManager.RestoreRightState(RightPageInfo, _preLevel1StateGuid);
            else
                _stateCacheManager.RestoreRightState(RightPageInfo, _preLevel0StateGuid);

            _isPreviousScreenSearch = false;
        }
    }

    private static IEnumerable<Item> SortNavigationItems(List<Item> items, ItemSortOrder sortOrder, SortDirection sortDirection, ImplementedSort implementedSort, string? avatarId)
    {
        var sorted = ItemSortService.Sort(items, sortOrder, sortDirection, UserPreferences.RemoveBrackets);

        if (implementedSort == ImplementedSort.None || avatarId == null)
            return sorted;

        var priority = implementedSort == ImplementedSort.Implemented;
        return sorted.OrderByDescending(i => i.ImplementedAvatars.Contains(avatarId) == priority);
    }

    private static ItemViewModel CreateItemViewModelWithStatus(IIdentifiable nav, string? avatarId, IReadOnlyList<CommonAvatar> commonAvatars, bool implementedEnabled, bool isAnimated, ItemFileCategoryType[] folderCategories)
    {
        var vm = CreateItemViewModel(nav, isAnimated, folderCategories);

        if (nav is not Item item) return vm;

        if (!implementedEnabled || avatarId == null)
        {
            vm.IsImplemented = false;
            vm.IsNotImplemented = false;
        }
        else
        {
            var isImplemented = item.ImplementedAvatars.Contains(avatarId);
            vm.IsImplemented = isImplemented;
            vm.IsNotImplemented = !isImplemented;
        }

        var status = AvatarStatusResolver.Resolve(item, avatarId, commonAvatars);
        if (status.IsOnlyCommon)
        {
            var tags = new List<TagViewModel>(item.Tags.Length + 1)
            {
                new(status.CommonAvatarName) { IsCommonAvatar = true }
            };
            tags.AddRange(vm.Tags);
            vm.Tags = tags.ToArray();
        }
        else if (status.IsSupportedAllAvatars)
        {
            var tags = new List<TagViewModel>(item.Tags.Length + 1)
            {
                new(string.Empty) { IsSupportedAvatarAll = true }
            };
            tags.AddRange(vm.Tags);
            vm.Tags = tags.ToArray();
        }
        else if (status.IsSupportedAvatarNone)
        {
            var tags = new List<TagViewModel>(item.Tags.Length + 1)
            {
                new(string.Empty) { IsSupportedAvatarNone = true }
            };
            tags.AddRange(vm.Tags);
            vm.Tags = tags.ToArray();
        }

        return vm;
    }

    private void RefreshAllItems()
    {
        RefreshLeftItems();
        RefreshMainItems();
    }

    private static void DisposeItemViewModels(IEnumerable<ItemViewModel> items)
    {
        foreach (var item in items)
            item.Dispose();
    }
    private void RefreshLeftItems()
    {
        LeftItems = LeftPageInfo.GetPageItems(_allLeftItems)
            .Select(i => i.Update(UserPreferences.NormalIconSize, UserPreferences.RemoveBrackets))
            .ToList();
    }
    private void RefreshMainItems()
    {
        MainItems = RightPageInfo.GetPageItems(_allMainItems)
            .Select(i => i.Update(UserPreferences.NormalIconSize, UserPreferences.RemoveBrackets))
            .ToList();

        IsMainItemsEmpty = !MainItems.Any();
    }
    #endregion

    #region Path Segments
    private void NavigateToSegment(string? state)
    {
        if (string.IsNullOrEmpty(state)) return;
        _itemNavigationService.PopToState(state);
        Refresh(false, _itemNavigationService.CurrentState?.Id);
    }

    private List<PathSegment> BuildPathSegments(IEnumerable<string> states)
    {
        string FormatPathNode(string state)
        {
            if (!ItemNavigationService.TryParseState(state, out var prefix, out var value)) return state;

            if (prefix == ItemNavigationService.AvatarPrefix)
            {
                // Item
                if (value.StartsWith("item"))
                    return InstanceRepository.Items.Get(value)?.Title ?? value;

                // Temp Avatar
                if (value.StartsWith("tempavatar"))
                    return InstanceRepository.TempAvatars.Get(value)?.AvatarName ?? value;

                // Common Avatar (現在は未実装)
                if (value.StartsWith("commonavatar"))
                    return InstanceRepository.CommonAvatars.Get(value)?.GroupName ?? value;

                return value;
            }

            if (prefix == ItemNavigationService.AuthorPrefix)
                return value;

            if (prefix == ItemNavigationService.TypePrefix || prefix == ItemNavigationService.CustomPrefix)
            {
                var category = ItemCategory.FromIdentifier(state);
                return category.IsLocalizable ? Localizer.Instance[category.ToString()] : category.ToString();
            }

            if (prefix == ItemNavigationService.ItemPrefix)
                return InstanceRepository.Items.Get(state)?.Title ?? value;

            if (prefix == ItemNavigationService.FolderPrefix)
                return System.IO.Path.GetFileName(_itemNavigationService.ResolvePath(state) ?? "Unknown Folder");

            if (prefix == ItemNavigationService.ExtensionPrefix && Enum.TryParse<ItemFileCategoryType>(value, out var extensionCategory))
                return Localizer.Instance[extensionCategory.GetLocalizationKey() ?? value];

            return value;
        }

        var segments = new List<PathSegment>();
        var stateList = states.ToList();
        var currentItemState = _itemNavigationService.GetCurrentItemId();

        for (int i = 0; i < stateList.Count; i++)
        {
            // 検索状況は前の状況に依存しないため、パスセグメントは検索アイテムのところでリセットする
            var searchResultPrefixFlag = false;
            if (_hasSearchItem && stateList[i] == currentItemState)
            {
                segments.Clear();
                segments.Add(new PathSegment { DisplayName = Localizer.Instance[Loc.Main.Path.SearchResult] });
                searchResultPrefixFlag = true;
            }

            var displayName = FormatPathNode(stateList[i]);
            if (string.IsNullOrWhiteSpace(displayName)) continue;

            if ((i > 0 && segments.Count != 0) || searchResultPrefixFlag)
                segments.Add(new PathSegment { DisplayName = " > " });

            segments.Add(new PathSegment { DisplayName = displayName, State = stateList[i] });
        }

        return segments;
    }
    #endregion

    #region Items
    private static ItemViewModel CreateItemViewModel(IIdentifiable item, bool isAnimated, ItemFileCategoryType[]? folderCategories = null)
    {
        var navigationItem = NavigationItemFactory.CreateFromNavigationable(item, folderCategories ?? []);
        if (isAnimated) navigationItem.IsAnimated = true;
        navigationItem.Actions = ContextMenuCreator.Create(navigationItem.ViewModelType, navigationItem);

        return navigationItem;
    }

    private int _lastSelectedCategory = -1;
    private void UpdateLeftPanelItems()
    {
        if (_lastSelectedCategory != -1) _stateCacheManager.SaveLeftState(_lastSelectedCategory, LeftPageInfo);

        var type = (QueryType)SelectedCategory;
        var queryItems = _itemGroupService.GetQueryFilters(type);
        if (type == QueryType.Avatar)
        {
            var sortOrder = UserPreferences.SortOrder;
            var sortDirection = UserPreferences.SortDirection;
            var removeBrackets = UserPreferences.RemoveBrackets;
            queryItems = ItemSortService.SortAvatars(queryItems, sortOrder, sortDirection, removeBrackets);
        }

        var isAnimated = UserPreferences.EnableButtonAnimation;

        DisposeItemViewModels(_allLeftItems);
        _allLeftItems = queryItems.ConvertAll(i => CreateItemViewModel(i, isAnimated));

        LeftPageInfo.TotalItems = _allLeftItems.Count;
        RefreshLeftItems();

        _stateCacheManager.RestoreLeftState(SelectedCategory, LeftPageInfo);
        _lastSelectedCategory = SelectedCategory;
    }
    #endregion

    #region Selection
    private void OnLeftItemSelected(ItemViewModel? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.Identifier)) return;

        _searchManager.ClearQuery();
        _searchManager.ClearSuspendedQuery();
        _hasSearchItem = false;
        _itemNavigationService.Clear();
        _itemNavigationService.Select(item.Identifier);
        RightPageInfo.Reset();
        Refresh(false);
    }

    private void OnRightItemSelected(ItemViewModel? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.Identifier)) return;

        // ファイルだった場合
        if (item.ViewModelType == ViewModelType.File && item.Identifier.StartsWith(ItemNavigationService.FilePrefix))
        {
            // ファイルはただ選択してイベントを発生させる（選択処理が行われないため、再描画などが必要ない）
            _itemNavigationService.Select(item.Identifier);
            return;
        }

        if (_searchManager.ActiveSearchQuery != null)
        {
            // 検索からアイテム選択: 検索アイテムは1つのみ（上書き）
            if (_hasSearchItem && _searchItemBaseState != null)
            {
                // 前の検索アイテムまでpop
                _itemNavigationService.PopToState(_searchItemBaseState);
            }
            else
            {
                _stateCacheManager.SaveRightState(RightPageInfo);
            }

            _searchItemBaseState = GetCurrentWindowStateOrDefault(_itemNavigationService.CurrentState);
            _searchManager.SuspendQuery(RightPageInfo);
            _itemNavigationService.Select(item.Identifier);
            _hasSearchItem = true;

            // B画面に入るので、検索モードを一時的に抜ける
            // これによりRefreshNavigationViewでの復元を防ぎ、ファイル検索時に_preLevel1StateGuidが保存される
            _isPreviousScreenSearch = false;
        }
        else
        {
            var isInitial = _itemNavigationService.CurrentState == null;
            _stateCacheManager.SaveRightState(RightPageInfo, isInitial ? _initialWindowStateGuid : null);
            _itemNavigationService.Select(item.Identifier);
        }

        RightPageInfo.Reset();
        Refresh(false);
    }

    private void OpenFolderCategory(FolderCategoryShortcut shortcut)
    {
        _stateCacheManager.SaveRightState(RightPageInfo);

        // フォルダーショートカット
        _itemNavigationService.Select(shortcut.FolderIdentifier);

        var selectedResult = _itemNavigationService.Select(ItemNavigationService.GetPrefix(ItemNavigationService.ExtensionPrefix, ((int)shortcut.Category).ToString()));
        if (selectedResult != null) _skippedGuids.Add(selectedResult.Value);

        RightPageInfo.Reset();
        Refresh(false);
    }

    internal void Undo()
    {
        Guid? restoreGuid = null;
        if (_searchManager.ActiveSearchQuery != null)
        {
            // 検索中の Undo: 検索クエリを消して1つ前の画面に戻る
            var wasInsideSearchItem = _hasSearchItem; // Lv1(ファイル検索)中か否か
            _searchManager.ClearQuery();

            if (!wasInsideSearchItem)
            {
                _hasSearchItem = false;
            }
        }
        else
        {
            // Pop は SelectionChanged を先に発火して _skippedGuids を掃除するため、判定のみ Pop 前に済ませる
            var wasSkipped = _itemNavigationService.CurrentState is { } current && _skippedGuids.Contains(current.Id);
            var popped = _itemNavigationService.Undo();

            if (popped != null && wasSkipped)
            {
                // フォルダーショートカットのUndo: 1つ前の画面に戻る
                popped = _itemNavigationService.Undo();
            }

            if (popped != null)
            {
                var currentState = _itemNavigationService.CurrentState;
                if (_hasSearchItem && GetCurrentWindowStateOrDefault(currentState) == _searchItemBaseState)
                {
                    // 検索アイテムがpopされた → 検索状態を復元
                    _searchManager.MarkAsRestoring();
                    _searchManager.TryRestoreQuery();
                    _hasSearchItem = false;
                }
                else
                {
                    restoreGuid = currentState?.Id ?? _initialWindowStateGuid;
                }
            }
            else
            {
                // はじめの画面なので最初に戻す
                GoHome();
            }
        }

        Refresh(false, restoreGuid);
    }

    private static string GetCurrentWindowStateOrDefault(SelectionNode? state)
    {
        return state?.Value ?? _initialWindowState;
    }

    private void GoHome()
    {
        _itemNavigationService.Clear();
        _searchManager.ClearQuery();
        _searchManager.ClearSuspendedQuery();
        _hasSearchItem = false;
        RightPageInfo.Reset();
        Refresh(false);
    }

    private static void OpenSettings() => InstanceRepository.MainWindow.SettingsVM.Open();
    private static void OpenItemEditor() => InstanceRepository.MainWindow.ItemEditorVM.Open();
    #endregion

    #region Side Panel
    public void SidePanelButtonPressed(int index) => _sidePanelManager.OnButtonPressed(index);
    #endregion
}
