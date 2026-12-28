using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Fev.BugReport.Editing;

namespace Fev.BugReport.Capture;

/// <summary>Phủ một màn hình bằng ảnh đứng yên và một kính lúp để lấy màu của một điểm bất kỳ.</summary>
public partial class ColorDropWindow : Window
{
    /// <summary>Số điểm ảnh mỗi chiều hiện trong kính lúp; số lẻ để có điểm chính giữa.</summary>
    private const int LensPixels = 11;

    private readonly Snapshot _snapshot;
    private readonly PixelRect _monitor;
    private string? _pressed;

    public ColorDropWindow(Snapshot snapshot, PixelRect monitor)
    {
        _snapshot = snapshot;
        _monitor = monitor;
        InitializeComponent();
        Frozen.Source = snapshot.Crop(monitor);
        SourceInitialized += (_, _) => Cover();
        // Sang màn hình khác tỷ lệ, WPF tự đổi cỡ cửa sổ nên phải đặt lại
        Loaded += (_, _) => Cover();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Cover);
    }

    /// <summary>Màu đã chọn dạng #RRGGBB, hoặc null khi bỏ.</summary>
    public event Action<string?>? Finished;

    /// <summary>Phủ mọi màn hình và chờ người dùng chọn. <paramref name="done"/> được gọi đúng một lần.</summary>
    public static void Start(Action<string?> done)
    {
        var snapshot = ScreenGrabber.Grab([]);
        var windows = snapshot.Monitors.Select(m => new ColorDropWindow(snapshot, m)).ToArray();
        var ended = false;
        void End(string? color)
        {
            if (ended) return;
            ended = true;
            foreach (var window in windows) window.Close();
            done(color);
        }
        foreach (var window in windows)
        {
            window.Finished += End;
            // Alt+F4 trên một màn hình cũng là bỏ
            window.Closed += (_, _) => End(null);
            window.Show();
        }
        var (x, y) = ScreenGrabber.Cursor();
        var current = snapshot.MonitorAt(x, y);
        // Lấy tiêu điểm để phím Esc hoạt động
        windows.First(w => w._monitor == current).Activate();
    }

    public void PointAt(int x, int y)
    {
        var color = _snapshot.ColorAt(x, y);
        var show = color is not null && _monitor.Contains(x, y) && ActualWidth > 0;
        Lens.Visibility = CodeTag.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show || !MarkColor.TryParse(color, out var value)) return;

        const int half = LensPixels / 2;
        double left = (x - _monitor.X + 0.5) * ActualWidth / _monitor.Width, top = (y - _monitor.Y + 0.5) * ActualHeight / _monitor.Height;
        // Viewbox tính theo đơn vị WPF của ảnh, bằng điểm ảnh khi ảnh ở 96 dpi
        double unitX = _snapshot.Image.Width / _snapshot.Image.PixelWidth, unitY = _snapshot.Image.Height / _snapshot.Image.PixelHeight;
        Zoom.Fill = new ImageBrush(_snapshot.Image)
        {
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect((x - _snapshot.Bounds.X - half) * unitX, (y - _snapshot.Bounds.Y - half) * unitY, LensPixels * unitX, LensPixels * unitY),
            Stretch = Stretch.Fill,
        };
        Sample.Fill = new SolidColorBrush(value);
        Code.Text = color;
        Canvas.SetLeft(Lens, left - Lens.Width / 2);
        Canvas.SetTop(Lens, top - Lens.Height / 2);
        Canvas.SetLeft(CodeTag, Math.Clamp(left - CodeTag.Width / 2, 0, Math.Max(0, ActualWidth - CodeTag.Width)));
        // Sát đáy màn hình thì đưa mã màu lên trên kính lúp
        Canvas.SetTop(CodeTag, top + 95 > ActualHeight ? top - 92 : top + 62);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var (x, y) = ScreenGrabber.Cursor();
        PointAt(x, y);
    }

    protected override void OnMouseLeave(MouseEventArgs e) => Lens.Visibility = CodeTag.Visibility = Visibility.Collapsed;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var (x, y) = ScreenGrabber.Cursor();
        _pressed = _snapshot.ColorAt(x, y);
    }

    // Đóng khi nhả chuột, nếu không lần nhả sẽ rơi vào cửa sổ nằm dưới
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_pressed is not null) Finished?.Invoke(_pressed);
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) => Finished?.Invoke(null);

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Finished?.Invoke(null);
    }

    private void Cover() => ScreenGrabber.Cover(new WindowInteropHelper(this).Handle, _monitor);
}
