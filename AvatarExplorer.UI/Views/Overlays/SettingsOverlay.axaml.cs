using Avalonia.Controls;
using Avalonia.Threading;
using AvatarExplorer.UI.Localization;
using AvatarExplorer.UI.Services;

namespace AvatarExplorer.UI.Views.Overlays;

public partial class SettingsOverlay : ClosableViewBase
{
    public SettingsOverlay()
    {
        InitializeComponent();
        DataContext = InstanceRepository.MainWindow.SettingsVM;
        Localizer.Instance.LanguageChanged += OnLanguageChanged;

#if FLATPAK
        RegisterSchemeVRCAE.IsEnabled = false;
        RegisterSchemeVRCAE.Opacity = 0.5f;
        RegisterSchemeBLM.IsEnabled = false;
        RegisterSchemeBLM.Opacity = 0.5f;
#endif
    }

    private void OnLanguageChanged()
    {
        Dispatcher.UIThread.Post(() =>
        {
            RefreshComboBox(DefaultCategoryComboBox);
            RefreshComboBox(SortOrderComboBox);
            RefreshComboBox(ImplementedSortComboBox);
            RefreshComboBox(SortDirectionComboBox);
            RefreshComboBox(ThemeComboBox);
            RefreshComboBox(AntiAliasingComboBox);
            RefreshComboBox(ViewModeComboBox);
            RefreshComboBox(GridItemSizeComboBox);
            RefreshComboBox(GridTagsDisplayComboBox);
            RefreshComboBox(UpdateChannelComboBox);
        });
    }

    private static void RefreshComboBox(ComboBox comboBox)
    {
        var selectedIndex = comboBox.SelectedIndex;
        comboBox.SelectedIndex = -1;
        comboBox.SelectedIndex = selectedIndex;
    }
}
