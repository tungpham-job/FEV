using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Fev.BugReport.Capture;

/// <summary>Điều khiển một lần chụp: đóng băng màn hình, cho chọn, rồi trả ảnh.</summary>
public sealed class CaptureController
{
    private readonly List<OverlayWindow> _overlays = [];
    private Snapshot? _snapshot;
    private bool _forVideo;
    private ScreenRecorder? _recorder;
    private RecordingFrame? _frame;
    private RecordingBar? _bar;
    private PixelRect _area;
    private int _part;

    public event Action<BitmapSource>? Captured;
    public event Action<string>? Failed;
    /// <summary>Có video mới. Tham số thứ hai true: hết giới hạn nên đã tự lưu phần này và đang quay nối phần sau.</summary>
    public event Action<RecordedVideo, bool>? Recorded;

    /// <summary>Sắp quay: ứng dụng cất cửa sổ của mình đi để không che chỗ đang test.</summary>
    public event Action? RecordingStarting;

    /// <summary>Độ dài tối đa một phần video; hết thì tự lưu và quay nối phần sau. Kiểm thử đặt ngắn hơn.</summary>
    public static TimeSpan VideoLimit { get; set; } = TimeSpan.FromSeconds(60);
    public bool IsRecording => _recorder is not null;

    /// <summary>Cách vẽ chuột vào video (Cài đặt, Khi quay video), hỏi lúc bắt đầu quay; các phần nối sau dùng như phần đầu.</summary>
    public Func<Models.RecordLook> Look { get; set; } = () => default;
    private Models.RecordLook _look;

    /// <summary>Tạm không nhận lệnh chụp, dùng khi đang mở hộp cài đặt.</summary>
    public bool Suspended { get; set; }

    public IReadOnlyList<OverlayWindow> Overlays => _overlays;

    public void Start(CaptureMode mode)
    {
        if (_recorder is not null)
        {
            // Bấm lần nữa là dừng và lưu, khi đã bấm Bắt đầu; lúc Sẵn sàng thì không làm gì.
            // Lệnh chụp ảnh bị bỏ qua, vì lớp phủ sẽ lọt vào video
            if (mode == CaptureMode.Video && _recorder.HasStarted) StopRecording();
            return;
        }
        if (Suspended || _snapshot is not null) return;
        _forVideo = mode == CaptureMode.Video;
        if (_forVideo) mode = CaptureMode.Window;
        try
        {
            var own = Application.Current.Windows.OfType<Window>().Where(w => w.IsVisible)
                .Select(w => new WindowInteropHelper(w).Handle).ToList();
            _snapshot = ScreenGrabber.Grab(own);
        }
        catch (Win32Exception ex)
        {
            Failed?.Invoke($"Không chụp được màn hình: {Services.Problem.Reason(ex)}");
            return;
        }

        var (x, y) = ScreenGrabber.Cursor();
        var current = _snapshot.MonitorAt(x, y);
        if (mode == CaptureMode.Screen)
        {
            Finish(current);
            return;
        }

        foreach (var monitor in _snapshot.Monitors)
        {
            var overlay = new OverlayWindow(_snapshot, monitor, mode, _forVideo);
            overlay.Finished += Finish;
            overlay.ModePicked += picked => _overlays.ForEach(o => o.Mode = picked);
            // Alt+F4 trên một màn hình cũng là huỷ
            overlay.Closed += (_, _) => Finish(null);
            _overlays.Add(overlay);
            overlay.Show();
        }
        // Lấy tiêu điểm để phím Esc hoạt động
        _overlays.First(o => o.Monitor == current).Activate();
    }

    private void Finish(PixelRect? area)
    {
        if (_snapshot is not { } snapshot) return;
        _snapshot = null;
        var overlays = _overlays.ToArray();
        _overlays.Clear();
        foreach (var overlay in overlays) overlay.Close();
        if (area is not { } chosen) return;
        if (_forVideo) Record(chosen.Intersect(snapshot.Bounds), snapshot);
        else if (snapshot.Crop(chosen) is { } image) Captured?.Invoke(image);
    }

    private void Record(PixelRect area, Snapshot snapshot)
    {
        if (area.Width < ScreenRecorder.SmallestSide || area.Height < ScreenRecorder.SmallestSide)
        {
            Failed?.Invoke("Vùng quay quá nhỏ, hãy chọn vùng lớn hơn");
            return;
        }
        RecordingStarting?.Invoke();
        // Chọn xong vùng là Sẵn sàng, bấm Bắt đầu trên thanh mới quay
        _look = Look();
        var recorder = _recorder = new ScreenRecorder(area, VideoLimit, waitForStart: true, look: _look);
        _area = area;
        _part = 1;
        _frame = new RecordingFrame(area);
        _frame.Show();
        _bar = new RecordingBar(area, snapshot.MonitorAt(area.X + area.Width / 2, area.Y + area.Height / 2), recorder, VideoLimit);
        var frame = _frame;
        _bar.RecordingChanged += state => frame.Paint(state);
        _bar.Show();
        Watch(recorder);
    }

    private void Watch(ScreenRecorder recorder)
    {
        var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        recorder.Completion.ContinueWith(_ => dispatcher.BeginInvoke(() => EndRecording(recorder)), TaskScheduler.Default);
    }

    public void StopRecording()
    {
        _bar?.ShowSaving();
        _recorder?.Stop();
    }

    /// <summary>Dừng và lưu ngay, dùng khi ứng dụng sắp thoát.</summary>
    public void FinishRecording()
    {
        if (_recorder is not { } recorder) return;
        StopRecording();
        try { recorder.Completion.Wait(TimeSpan.FromSeconds(15)); }
        catch (AggregateException) { }
        if (recorder.Completion.IsCompleted) EndRecording(recorder);
    }

    private void EndRecording(ScreenRecorder recorder)
    {
        // Có thể được gọi hai lần: khi quay xong và khi thoát ứng dụng
        if (_recorder != recorder) return;
        // Hết giới hạn mà người dùng chưa bấm dừng: lưu phần này, quay nối ngay phần sau trên cùng vùng
        if (recorder.Completion.Exception is null && recorder.ReachedLimit && recorder.Completion.Result is { } part && _bar is { } bar)
        {
            var next = _recorder = new ScreenRecorder(_area, VideoLimit, settle: false, look: _look);
            _part++;
            bar.Continue(next, _part);
            Watch(next);
            Recorded?.Invoke(part, true);
            return;
        }
        _recorder = null;
        _frame?.Close();
        _bar?.Close();
        var task = recorder.Completion;
        if (task.Exception?.InnerException is { } problem)
        {
            Failed?.Invoke(problem is COMException or DllNotFoundException
                ? $"Không quay được video vì Windows trên máy này không tạo được MP4: {problem.Message}"
                : $"Không quay được video: {problem.Message}");
            return;
        }
        if (task.Result is { } video) Recorded?.Invoke(video, false);
    }
}
