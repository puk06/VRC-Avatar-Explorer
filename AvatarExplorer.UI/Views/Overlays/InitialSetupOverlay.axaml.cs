using AvatarExplorer.UI.Services;

namespace AvatarExplorer.UI.Views.Overlays;

public partial class InitialSetupOverlay : OverlayViewBase
{
    public InitialSetupOverlay()
    {
        InitializeComponent();
        DataContext = InstanceRepository.MainWindow.InitialSetupVM;
    }
}
