using AvatarExplorer.UI.Services;

namespace AvatarExplorer.UI.Views.Overlays;

public partial class UpdateDialogOverlay : ClosableViewBase
{
    public UpdateDialogOverlay()
    {
        InitializeComponent();
        DataContext = InstanceRepository.MainWindow.UpdateDialogVM;
    }
}
