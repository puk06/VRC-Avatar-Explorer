using AvatarExplorer.UI.Services;

namespace AvatarExplorer.UI.Views.Overlays;

public partial class TextDialogOverlay : ClosableViewBase
{
    public TextDialogOverlay()
    {
        InitializeComponent();
        DataContext = InstanceRepository.MainWindow.TextDialogVM;
    }
}
