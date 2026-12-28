using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Fev.BugReport.Capture;

/// <summary>Thanh nhỏ hiện thời gian và nút dừng. Không lấy tiêu điểm của ứng dụng đang test và không lọt vào video.</summary>
public partial class RecordingBar : Window
{
    private readonly PixelRect _area;
    private readonly PixelRect _monitor;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(200) };

    public RecordingBar(PixelRect area, PixelRect monitor, ScreenRecorder recorder, TimeSpan limit)
    {
        _area = area;
        _monitor = monitor;
        InitializeComponent();
        void Tick() => Clock.Text = $@"Đang quay {recorder.Elapsed:m\:ss} / {limit:m\:ss}";
        Tick();
        _timer.Tick += (_, _) => Tick();
        StopButton.Click += (_, _) =>
        {
            ShowSaving();
            recorder.Stop();
        };
        CancelButton.Click += (_, _) => recorder.Cancel();
        SourceInitialized += (_, _) => ScreenGrabber.MakeOverlay(new WindowInteropHelper(this).Handle, clickThrough: false);
        Loaded += (_, _) => { Place(); _timer.Start(); };
        SizeChanged += (_, _) => Place();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Place);
        Closed += (_, _) => _timer.Stop();
    }

    public void ShowSaving()
    {
        _timer.Stop();
        Clock.Text = "Đang lưu video";
        StopButton.IsEnabled = CancelButton.IsEnabled = false;
    }

    /// <summary>Đặt dưới vùng quay, hết chỗ thì đặt trên, không được nữa thì nằm trong vùng ở mép dưới.</summary>
    private void Place()
    {
        const int gap = 10, taskbar = 60;
        var handle = new WindowInteropHelper(this).Handle;
        var (width, height) = ScreenGrabber.SizeOf(handle);
        var x = Math.Clamp(_area.X + (_area.Width - width) / 2, _monitor.X, Math.Max(_monitor.X, _monitor.Right - width));
        var below = _area.Bottom + gap;
        var above = _area.Y - gap - height;
        var y = below + height <= _monitor.Bottom - taskbar ? below
            : above >= _monitor.Y ? above
            : Math.Min(_area.Bottom, _monitor.Bottom - taskbar) - gap - height;
        ScreenGrabber.MoveTo(handle, x, y);
    }
}