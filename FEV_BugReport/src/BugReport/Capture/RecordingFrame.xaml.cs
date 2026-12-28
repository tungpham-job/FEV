using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Fev.BugReport.Capture;

/// <summary>Khung nằm ngoài vùng quay, chuột bấm xuyên qua được: xanh nét đứt khi sẵn sàng, đỏ khi đang quay, vàng khi tạm dừng.</summary>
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
        Line.StrokeThickness = Thickness / VisualTreeHelper.GetDpi(this).DpiScaleX;
    }

    public void Paint(RecordingState state)
    {
        Line.Stroke = state switch
        {
            RecordingState.Ready => (Brush)FindResource("Accent"),
            RecordingState.Running => (Brush)FindResource("Live"),
            _ => new SolidColorBrush(Color.FromRgb(0xB8, 0x90, 0x2E)),
        };
        Line.StrokeDashArray = state == RecordingState.Ready ? [3, 2] : null;
    }
}