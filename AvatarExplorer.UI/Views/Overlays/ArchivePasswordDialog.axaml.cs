using AvatarExplorer.UI.Services;

namespace AvatarExplorer.UI.Views.Overlays;

public partial class ArchivePasswordDialogOverlay : ClosableViewBase
{
    public ArchivePasswordDialogOverlay()
    {
        InitializeComponent();
        DataContext = InstanceRepository.MainWindow.ArchivePasswordDialogVM;
    }
}
