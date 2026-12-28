using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Fev.BugReport.Capture;

/// <summary>
/// Thanh nhỏ hiện thời gian và các nút Bắt đầu / Tạm dừng / Dừng quay / Huỷ. Chọn xong vùng là Sẵn sàng, bấm Bắt đầu mới quay.
/// Không lấy tiêu điểm của ứng dụng đang test và không lọt vào video.
/// </summary>
public partial class RecordingBar : Window
{
    private readonly PixelRect _area;
    private readonly PixelRect _monitor;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(200) };

    private static readonly Brush Waiting = Freeze(Color.FromRgb(0x8F, 0x98, 0xA4));
    private static readonly Brush Paused = Freeze(Color.FromRgb(0xB8, 0x90, 0x2E));

    /// <summary>Đổi trạng thái (Sẵn sàng, Đang quay, Tạm dừng), để khung quanh vùng quay đổi màu theo.</summary>
    public event Action<RecordingState>? RecordingChanged;

    public RecordingBar(PixelRect area, PixelRect monitor, ScreenRecorder recorder, TimeSpan limit)
    {
        _area = area;
        _monitor = monitor;
        InitializeComponent();
        var live = (Brush)FindResource("Live");
        void Refresh()
        {
            var state = !recorder.HasStarted ? RecordingState.Ready : recorder.IsRunning ? RecordingState.Running : RecordingState.Paused;
            var time = $@"{recorder.Elapsed:m\:ss} / {limit:m\:ss}";
            Clock.Text = state switch
            {
                RecordingState.Ready => $"Sẵn sàng · {time}",
                RecordingState.Running => $"Đang quay {time}",
                _ => $"Tạm dừng {time}",
            };
            Dot.Fill = state switch { RecordingState.Ready => Waiting, RecordingState.Running => live, _ => Paused };
            StartButton.IsEnabled = state != RecordingState.Running;
            StartButton.ToolTip = state == RecordingState.Paused ? "Tiếp tục quay" : "Bắt đầu quay";
            System.Windows.Automation.AutomationProperties.SetName(StartButton, (string)StartButton.ToolTip);
            PauseButton.IsEnabled = state == RecordingState.Running;
            StopButton.IsEnabled = state != RecordingState.Ready;
        }
        void Change(Action act)
        {
            act();
            Refresh();
            RecordingChanged?.Invoke(!recorder.HasStarted ? RecordingState.Ready : recorder.IsRunning ? RecordingState.Running : RecordingState.Paused);
        }
        Refresh();
        _timer.Tick += (_, _) => Refresh();
        StartButton.Click += (_, _) => Change(recorder.Begin);
        PauseButton.Click += (_, _) => Change(recorder.Pause);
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
        StartButton.IsEnabled = PauseButton.IsEnabled = StopButton.IsEnabled = CancelButton.IsEnabled = false;
    }

    private static Brush Freeze(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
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
/// <summary>Sẵn sàng (chưa bấm Bắt đầu), Đang quay, Tạm dừng.</summary>
public enum RecordingState { Ready, Running, Paused }
