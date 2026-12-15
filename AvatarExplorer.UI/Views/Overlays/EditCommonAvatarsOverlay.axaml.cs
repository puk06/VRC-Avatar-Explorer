using AvatarExplorer.UI.Services;

namespace AvatarExplorer.UI.Views.Overlays;

public partial class EditCommonAvatarsOverlay : ClosableViewBase
{
    public EditCommonAvatarsOverlay()
    {
        InitializeComponent();
        DataContext = InstanceRepository.MainWindow.EditCommonAvatarsVM;
    }
}
