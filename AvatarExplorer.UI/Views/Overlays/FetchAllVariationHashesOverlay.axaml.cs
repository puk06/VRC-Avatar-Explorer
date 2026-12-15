using AvatarExplorer.UI.Services;

namespace AvatarExplorer.UI.Views.Overlays;

public partial class FetchAllVariationHashesOverlay : ClosableViewBase
{
    public FetchAllVariationHashesOverlay()
    {
        InitializeComponent();
        DataContext = InstanceRepository.MainWindow.FetchAllVariationHashesVM;
    }
}
