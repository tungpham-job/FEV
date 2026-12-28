using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Fev.PdfUtility.Services;

namespace Fev.PdfUtility.Views;

/// <summary>
/// Ống hút màu (lấy từ FEV Bug Report): phủ mỗi màn hình bằng ảnh đứng yên và một kính lúp để lấy màu của một điểm bất kỳ,
/// kể cả trong trang xem trước của chính ứng dụng.
/// </summary>
public partial class ColorDropWindow : Window
{
    /// <summary>Số điểm ảnh mỗi chiều hiện trong kính lúp; số lẻ để có điểm chính giữa.</summary>
    private const int LensPixels = 11;

    private readonly ScreenShot _shot;
    private readonly PixelRect _monitor;
    private string? _pressed;

    private ColorDropWindow(ScreenShot shot, PixelRect monitor)
    {
        _shot = shot;
        _monitor = monitor;
        InitializeComponent();
        Frozen.Source = shot.Crop(monitor);
        SourceInitialized += (_, _) => Cover();
        // Sang màn hình khác tỷ lệ, WPF tự đổi cỡ cửa sổ nên phải đặt lại
        Loaded += (_, _) => Cover();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Cover);
    }

    private event Action<string?>? Finished;

    /// <summary>Phủ mọi màn hình và chờ người dùng chọn. <paramref name="done"/> được gọi đúng một lần, với #RRGGBB hoặc null khi bỏ.</summary>
    public static void Start(Action<string?> done)
    {
        var shot = ScreenGrabber.Grab();
        var windows = shot.Monitors.Select(m => new ColorDropWindow(shot, m)).ToArray();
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
        var current = shot.MonitorAt(x, y);
        // Lấy tiêu điểm để phím Esc hoạt động
        windows.First(w => w._monitor == current).Activate();
    }

    private void PointAt(int x, int y)
    {
        var color = _shot.ColorAt(x, y);
        var show = color is not null && _monitor.Contains(x, y) && ActualWidth > 0;
        Lens.Visibility = CodeTag.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;

        const int half = LensPixels / 2;
        double left = (x - _monitor.X + 0.5) * ActualWidth / _monitor.Width, top = (y - _monitor.Y + 0.5) * ActualHeight / _monitor.Height;
        // Viewbox tính theo đơn vị WPF của ảnh, bằng điểm ảnh khi ảnh ở 96 dpi
        double unitX = _shot.Image.Width / _shot.Image.PixelWidth, unitY = _shot.Image.Height / _shot.Image.PixelHeight;
        Zoom.Fill = new ImageBrush(_shot.Image)
        {
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect((x - _shot.Bounds.X - half) * unitX, (y - _shot.Bounds.Y - half) * unitY, LensPixels * unitX, LensPixels * unitY),
            Stretch = Stretch.Fill,
        };
        Sample.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color!));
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
        _pressed = _shot.ColorAt(x, y);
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
