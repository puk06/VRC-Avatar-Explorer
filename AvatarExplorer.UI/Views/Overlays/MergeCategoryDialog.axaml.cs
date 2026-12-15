using AvatarExplorer.UI.Services;

namespace AvatarExplorer.UI.Views.Overlays;

public partial class MergeCategoryDialog : ClosableViewBase
{
    public MergeCategoryDialog()
    {
        InitializeComponent();
        DataContext = InstanceRepository.MainWindow.MergeCategoryVM;
    }
}
