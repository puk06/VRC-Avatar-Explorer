using AvatarExplorer.UI.Services;

namespace AvatarExplorer.UI.Views.Overlays;

public partial class UnitypackageViewerOverlay : ClosableViewBase
{
    public UnitypackageViewerOverlay()
    {
        InitializeComponent();
        DataContext = InstanceRepository.MainWindow.UnitypackageViewerVM;
    }
}
