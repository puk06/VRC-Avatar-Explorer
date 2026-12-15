using AvatarExplorer.UI.Services;

namespace AvatarExplorer.UI.Views.Overlays;

public partial class PdfViewerOverlay : ClosableViewBase
{
    public PdfViewerOverlay()
    {
        InitializeComponent();
        DataContext = InstanceRepository.MainWindow.PdfViewerVM;
    }
}
