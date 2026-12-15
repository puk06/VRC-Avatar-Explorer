using AvatarExplorer.UI.Services;

namespace AvatarExplorer.UI.Views.Overlays;

public partial class EditMemoOverlay : ClosableViewBase
{
    public EditMemoOverlay()
    {
        InitializeComponent();
        DataContext = InstanceRepository.MainWindow.EditMemoVM;
    }
}
