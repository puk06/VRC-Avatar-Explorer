using AvatarExplorer.UI.Services;

namespace AvatarExplorer.UI.Views.Overlays;

public partial class ImportDataOverlay : ClosableViewBase
{
    public ImportDataOverlay()
    {
        InitializeComponent();
        DataContext = InstanceRepository.MainWindow.ImportDataVM;
    }
}
