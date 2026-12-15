using AvatarExplorer.UI.Services;

namespace AvatarExplorer.UI.Views.Overlays;

public partial class ExportDataOverlay : ClosableViewBase
{
    public ExportDataOverlay()
    {
        InitializeComponent();
        DataContext = InstanceRepository.MainWindow.ExportDataVM;
    }
}
