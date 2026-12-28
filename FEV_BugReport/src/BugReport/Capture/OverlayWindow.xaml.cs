using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Fev.BugReport.Capture;

/// <summary>
/// Phủ một màn hình bằng ảnh đã chụp để người dùng chọn vùng hoặc cửa sổ.
/// Toạ độ chuột luôn tính bằng điểm ảnh thật, chỉ đổi sang đơn vị WPF lúc vẽ.
/// </summary>
public partial class OverlayWindow : Window
{
    private int Smallest => _isVideo ? ScreenRecorder.SmallestSide : 5;
    private readonly Snapshot _snapshot;
    private readonly PixelRect _monitor;
    private readonly bool _isVideo;
    private CaptureMode _mode;
    private (int X, int Y)? _start;

    public OverlayWindow(Snapshot snapshot, PixelRect monitor, CaptureMode mode, bool isVideo)
    {
        _snapshot = snapshot;
        _monitor = monitor;
        _isVideo = isVideo;
        InitializeComponent();
        Frozen.Source = snapshot.Crop(monitor);
        ScreenButton.ToolTip = isVideo ? "Quay cả màn hình này" : "Chụp ngay cả màn hình này";
        CancelButton.Content = isVideo ? "Huỷ quay" : "Huỷ chụp";
        Mode = mode;
        SourceInitialized += (_, _) => Cover();
        // Sang màn hình khác tỷ lệ, WPF tự đổi cỡ cửa sổ nên phải đặt lại
        Loaded += (_, _) => { Cover(); Draw(null); };
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Cover);
        SizeChanged += (_, _) => Draw(null);
    }

    /// <summary>Vùng đã chọn, hoặc null khi huỷ.</summary>
    public event Action<PixelRect?>? Finished;

    public event Action<CaptureMode>? ModePicked;

    public PixelRect Monitor => _monitor;

    public CaptureMode Mode
    {
        get => _mode;
        set
        {
            _mode = value;
            _start = null;
            Highlight(RegionButton, value == CaptureMode.Region);
            Highlight(WindowButton, value == CaptureMode.Window);
            var verb = _isVideo ? "quay" : "chụp";
            Hint.Text = (value == CaptureMode.Window ? $"Bấm vào cửa sổ cần {verb}" : $"Kéo chuột để chọn vùng cần {verb}")
                + (_isVideo ? ". Chọn xong là quay ngay, tối đa 60 giây" : "");
            if (IsLoaded) Draw(null);
        }
    }

    public void PointerDown(int x, int y)
    {
        if (Mode == CaptureMode.Window)
        {
            if (_snapshot.WindowAt(x, y) is { } window) Finished?.Invoke(window);
            return;
        }
        _start = (x, y);
        Bar.Visibility = Visibility.Collapsed;
    }

    public void PointerMove(int x, int y)
    {
        if (Mode == CaptureMode.Window) Draw(_snapshot.WindowAt(x, y)?.Intersect(_monitor));
        else if (_start is not null) Draw(Selection(x, y));
    }

    public void PointerUp(int x, int y)
    {
        if (_start is null) return;
        var area = Selection(x, y);
        _start = null;
        Bar.Visibility = Visibility.Visible;
        // Bấm nhầm một điểm thì không chụp, cho chọn lại
        if (area.Width < Smallest || area.Height < Smallest) Draw(null);
        else Finished?.Invoke(area);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var (x, y) = ScreenGrabber.Cursor();
        if (Mode == CaptureMode.Region) CaptureMouse();
        PointerDown(x, y);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var (x, y) = ScreenGrabber.Cursor();
        PointerMove(x, y);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        var (x, y) = ScreenGrabber.Cursor();
        ReleaseMouseCapture();
        PointerUp(x, y);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        if (_start is null) Draw(null);
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) => Finished?.Invoke(null);

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Finished?.Invoke(null);
    }

    private PixelRect Selection(int x, int y) => PixelRect.Between(_start!.Value.X, _start.Value.Y, x, y).Intersect(_monitor);

    private void Cover() => ScreenGrabber.Cover(new WindowInteropHelper(this).Handle, _monitor);

    /// <summary>Làm tối màn hình, chừa sáng vùng đang chọn.</summary>
    private void Draw(PixelRect? area)
    {
        var whole = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
        var show = area is { IsEmpty: false };
        Frame.Visibility = SizeTag.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show)
        {
            Dim.Data = whole;
            return;
        }

        var pixels = area!.Value;
        double scaleX = ActualWidth / _monitor.Width, scaleY = ActualHeight / _monitor.Height;
        var hole = new Rect((pixels.X - _monitor.X) * scaleX, (pixels.Y - _monitor.Y) * scaleY, pixels.Width * scaleX, pixels.Height * scaleY);
        Dim.Data = new CombinedGeometry(GeometryCombineMode.Exclude, whole, new RectangleGeometry(hole));
        Canvas.SetLeft(Frame, hole.X);
        Canvas.SetTop(Frame, hole.Y);
        Frame.Width = hole.Width;
        Frame.Height = hole.Height;
        SizeText.Text = $"{pixels.Width} × {pixels.Height}";
        Canvas.SetLeft(SizeTag, hole.X);
        Canvas.SetTop(SizeTag, hole.Y >= 28 ? hole.Y - 28 : hole.Y + 4);
    }

    private static void Highlight(Button button, bool selected) => button.Style = (Style)button.FindResource(selected ? "GhostOn" : "Ghost");

    private void PickRegion(object sender, RoutedEventArgs e) => ModePicked?.Invoke(CaptureMode.Region);
    private void PickWindow(object sender, RoutedEventArgs e) => ModePicked?.Invoke(CaptureMode.Window);
    private void PickScreen(object sender, RoutedEventArgs e) => Finished?.Invoke(_monitor);
    private void CancelClick(object sender, RoutedEventArgs e) => Finished?.Invoke(null);
    private void IgnoreClick(object sender, MouseButtonEventArgs e) => e.Handled = true;
}
