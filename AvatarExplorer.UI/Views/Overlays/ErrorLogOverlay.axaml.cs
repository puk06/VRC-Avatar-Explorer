using AvatarExplorer.UI.Services;

namespace AvatarExplorer.UI.Views.Overlays;

public partial class ErrorLogOverlay : ClosableViewBase
{
    public ErrorLogOverlay()
    {
        InitializeComponent();
        DataContext = InstanceRepository.MainWindow.ErrorLogVM;
    }
}
