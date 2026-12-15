using AvatarExplorer.UI.Services;

namespace AvatarExplorer.UI.Views.Overlays;

public partial class YesNoDialogOverlay : OverlayViewBase
{
    public YesNoDialogOverlay()
    {
        InitializeComponent();
        DataContext = InstanceRepository.MainWindow.YesNoDialogVM;
    }
}
