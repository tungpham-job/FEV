using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Fev.BugReport.Capture;

/// <summary>Khung đỏ nằm ngoài vùng đang quay, chuột bấm xuyên qua được.</summary>
public partial class RecordingFrame : Window
{
    private const int Thickness = 3;
    private readonly PixelRect _outer;

    public RecordingFrame(PixelRect area)
    {
        _outer = new PixelRect(area.X - Thickness, area.Y - Thickness, area.Width + 2 * Thickness, area.Height + 2 * Thickness);
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            ScreenGrabber.MakeOverlay(handle, clickThrough: true);
            Cover();
        };
        Loaded += (_, _) => Cover();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Cover);
    }

    private void Cover()
    {
        ScreenGrabber.Cover(new WindowInteropHelper(this).Handle, _outer);
        Line.BorderThickness = new Thickness(Thickness / VisualTreeHelper.GetDpi(this).DpiScaleX);
    }
}