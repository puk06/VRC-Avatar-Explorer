using AvatarExplorer.UI.Models.Common;
using AvatarExplorer.UI.Models.Sort;

namespace AvatarExplorer.UI.Models.Settings;

public record UserPreferences
{
    public int Language { get; init; } = 0;
    public DefaultCategoryTab DefaultCategoryTab { get; init; } = DefaultCategoryTab.Category;
    public int NormalIconSize { get; init; } = 70;
    public bool EnableHoverIconSize { get; init; } = true;
    public int HoverIconSize { get; init; } = 200;
    public int ThumbnailCompressionMaxEdge { get; init; } = 256;
    public bool UseBackgroundImage { get; init; } = false;
    public string BackgroundImage { get; init; } = string.Empty;
    public int BackgroundOpacity { get; init; } = 20;
    public int BackgroundBlurRadius { get; init; } = 0;
    public Theme Theme { get; init; } = Theme.Dark;
    public int ItemsPerPage { get; init; } = 30;
    public BitmapAntiAliasingMode AntiAliasingMode { get; init; } = BitmapAntiAliasingMode.None;
    public bool RemoveBrackets { get; init; } = false;
    public ItemSortOrder SortOrder { get; init; } = ItemSortOrder.UpdatedDate;
    public SortDirection SortDirection { get; init; } = SortDirection.Descending;
    public ImplementedSort ImplementedSort { get; init; } = ImplementedSort.None;
    public MainItemViewMode MainViewMode { get; init; } = MainItemViewMode.List;
    public GridItemSize GridItemSize { get; init; } = GridItemSize.Medium;
    public GridTagDisplayMode GridTagsDisplay { get; init; } = GridTagDisplayMode.OnHover;
    public bool EnableSearchInFolder { get; init; } = true;
    public bool ReverseSearchResults { get; init; } = false;
    public bool EnableButtonAnimation { get; init; } = true;
    public double UiScale { get; init; } = 1.0;
    public bool InitialSetupCompleted { get; init; } = false;
    public bool SupportedAvatarBulkEditPromptPending { get; init; } = false;
}
