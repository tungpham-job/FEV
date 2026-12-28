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
    private ScreenRecorder _recorder;
    // Phần thứ mấy: hết giới hạn thì tự lưu và quay nối sang phần sau
    private int _part = 1;
    private readonly Action _refresh;

    private static readonly Brush Waiting = Freeze(Color.FromRgb(0x8F, 0x98, 0xA4));
    private static readonly Brush Paused = Freeze(Color.FromRgb(0xB8, 0x90, 0x2E));

    /// <summary>Đổi trạng thái (Sẵn sàng, Đang quay, Tạm dừng), để khung quanh vùng quay đổi màu theo.</summary>
    public event Action<RecordingState>? RecordingChanged;

    public RecordingBar(PixelRect area, PixelRect monitor, ScreenRecorder recorder, TimeSpan limit)
    {
        _area = area;
        _monitor = monitor;
        _recorder = recorder;
        InitializeComponent();
        var live = (Brush)FindResource("Live");
        void Refresh()
        {
            var recorder = _recorder;
            var state = !recorder.HasStarted ? RecordingState.Ready : recorder.IsRunning ? RecordingState.Running : RecordingState.Paused;
            var time = $@"{recorder.Elapsed:m\:ss} / {limit:m\:ss}" + (_part > 1 ? $" · phần {_part}" : "");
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
            RecordingChanged?.Invoke(!_recorder.HasStarted ? RecordingState.Ready : _recorder.IsRunning ? RecordingState.Running : RecordingState.Paused);
        }
        _refresh = Refresh;
        Refresh();
        _timer.Tick += (_, _) => Refresh();
        StartButton.Click += (_, _) => Change(() => _recorder.Begin());
        PauseButton.Click += (_, _) => Change(() => _recorder.Pause());
        StopButton.Click += (_, _) =>
        {
            ShowSaving();
            _recorder.Stop();
        };
        // Huỷ chỉ bỏ phần đang quay; các phần trước đã tự lưu vào Kho media
        CancelButton.Click += (_, _) => _recorder.Cancel();
        SourceInitialized += (_, _) => ScreenGrabber.MakeOverlay(new WindowInteropHelper(this).Handle, clickThrough: false);
        Loaded += (_, _) => { Place(); _timer.Start(); };
        SizeChanged += (_, _) => Place();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Place);
        Closed += (_, _) => _timer.Stop();
    }

    /// <summary>Hết giới hạn: phần trước đã lưu, thanh chuyển sang theo dõi phần quay nối tiếp.</summary>
    public void Continue(ScreenRecorder next, int part)
    {
        _recorder = next;
        _part = part;
        CancelButton.ToolTip = "Bỏ phần đang quay. Các phần trước đã lưu vào Kho media";
        _refresh();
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
