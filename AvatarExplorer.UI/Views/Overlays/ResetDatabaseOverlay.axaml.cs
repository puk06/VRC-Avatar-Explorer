using AvatarExplorer.UI.Services;

namespace AvatarExplorer.UI.Views.Overlays;

public partial class ResetDatabaseOverlay : ClosableViewBase
{
    public ResetDatabaseOverlay()
    {
        InitializeComponent();
        DataContext = InstanceRepository.MainWindow.ResetDatabaseVM;
    }
}
