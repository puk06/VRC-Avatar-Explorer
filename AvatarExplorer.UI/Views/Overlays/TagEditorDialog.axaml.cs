using AvatarExplorer.UI.Services;

namespace AvatarExplorer.UI.Views.Overlays;

public partial class TagEditorDialog : ClosableViewBase
{
    public TagEditorDialog()
    {
        InitializeComponent();
        DataContext = InstanceRepository.MainWindow.TagEditorVM;
    }
}
