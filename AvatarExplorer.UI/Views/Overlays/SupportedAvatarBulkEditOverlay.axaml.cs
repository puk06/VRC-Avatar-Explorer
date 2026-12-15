using AvatarExplorer.UI.Services;

namespace AvatarExplorer.UI.Views.Overlays;

public partial class SupportedAvatarBulkEditOverlay : ClosableViewBase
{
    public SupportedAvatarBulkEditOverlay()
    {
        InitializeComponent();
        DataContext = InstanceRepository.MainWindow.SupportedAvatarBulkEditVM;
    }
}
