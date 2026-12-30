using System.Diagnostics;
using System.IO;
using System.Windows.Media.Imaging;

namespace Fev.BugReport.Capture;

/// <summary>Video vừa quay: file tạm, khung hình đầu để làm ảnh đại diện, và độ dài.</summary>
public sealed record RecordedVideo(string Path, BitmapSource FirstFrame, TimeSpan Length);

/// <summary>
/// Quay một vùng cố định của màn hình ra file MP4 tạm trên luồng riêng. Có thể chờ bấm Bắt đầu, tạm dừng rồi quay tiếp;
/// lúc tạm dừng không ghi gì và không tính vào giới hạn, video lưu ra là các đoạn đã quay nối liền nhau.
/// </summary>
public sealed class ScreenRecorder
{
    public const int SmallestSide = 64;
    /// <summary>Số khung hình mỗi giây khi quay: Nhỏ gọn 15, Giữ như file gốc 30.</summary>
    private int FramesPerSecond => _look.Quality == Models.ExportQuality.Original ? 30 : 15;
    private const int LongestSide = 1920;
    // Chờ lớp phủ và cửa sổ Bug Report biến mất hẳn rồi mới quay
    private const int SettleMilliseconds = 400;

    private readonly PixelRect _area;
    private readonly TimeSpan _limit;
    private readonly Stopwatch _clock = new();
    private readonly ManualResetEventSlim _stop = new();
    // Đang quay; tắt là đang chờ Bắt đầu hoặc đang tạm dừng
    private readonly ManualResetEventSlim _running = new();
    private readonly bool _settle;
    private readonly Models.RecordLook _look;
    private volatile bool _discard;
    private volatile bool _started;

    /// <param name="waitForStart">true: chờ gọi <see cref="Begin"/> mới quay; false: quay ngay.</param>
    /// <param name="settle">Quay ngay thì chờ một chút cho lớp phủ biến mất; quay nối phần sau thì không cần.</param>
    /// <param name="look">Cách vẽ chuột vào video (con trỏ, vòng click), lấy từ Cài đặt.</param>
    public ScreenRecorder(PixelRect area, TimeSpan limit, bool waitForStart = false, bool settle = true, Models.RecordLook look = default)
    {
        _area = area;
        _look = look;
        _limit = limit;
        // Quay ngay thì chờ lớp phủ biến mất; chờ bấm Bắt đầu thì lớp phủ đã biến mất từ trước
        _settle = settle && !waitForStart;
        if (!waitForStart) Begin();
        Completion = Task.Factory.StartNew(Run, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    /// <summary>Dừng vì hết giới hạn thời gian, không phải vì người dùng bấm dừng hay huỷ.</summary>
    public bool ReachedLimit { get; private set; }

    /// <summary>Đã bấm Bắt đầu (kể cả đang tạm dừng).</summary>
    public bool HasStarted => _started;

    /// <summary>Đang quay, không phải đang chờ hay tạm dừng.</summary>
    public bool IsRunning => _running.IsSet;

    /// <summary>Bắt đầu quay, hoặc quay tiếp sau khi tạm dừng.</summary>
    public void Begin()
    {
        _started = true;
        _running.Set();
    }

    /// <summary>Tạm dừng: không ghi khung hình, đồng hồ đứng yên.</summary>
    public void Pause() => _running.Reset();

    public static string TempFolder => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "FEV_BugReport_video");

    public TimeSpan Elapsed => _clock.Elapsed < _limit ? _clock.Elapsed : _limit;

    /// <summary>Kết quả là null khi bị huỷ.</summary>
    public Task<RecordedVideo?> Completion { get; }

    public void Stop() => _stop.Set();

    public void Cancel()
    {
        _discard = true;
        _stop.Set();
    }

    /// <summary>Xoá file tạm còn sót từ lần chạy bị tắt ngang, chừa file mới để không đụng tới bản đang quay.</summary>
    public static void CleanUp()
    {
        try
        {
            if (!Directory.Exists(TempFolder)) return;
            foreach (var file in Directory.EnumerateFiles(TempFolder, "*.mp4"))
                if (File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddDays(-7)) File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>H.264 cần cạnh chẵn; vùng lớn được thu nhỏ để file không quá nặng.</summary>
    public static (int Width, int Height) OutputSize(int width, int height, bool keepSize = false)
    {
        var scale = keepSize ? 1 : Math.Min(1, (double)LongestSide / Math.Max(width, height));
        return (Math.Max(SmallestSide, (int)(width * scale) & ~1), Math.Max(SmallestSide, (int)(height * scale) & ~1));
    }

    private RecordedVideo? Run()
    {
        if (_settle && _stop.Wait(SettleMilliseconds) && _discard) return null;
        Directory.CreateDirectory(TempFolder);
        var path = System.IO.Path.Combine(TempFolder, Guid.NewGuid().ToString("N") + ".mp4");
        try
        {
            // Giữ như file gốc: không thu nhỏ khung hình, 30 khung/giây, bitrate cao hơn
            var original = _look.Quality == Models.ExportQuality.Original;
            var (width, height) = OutputSize(_area.Width, _area.Height, keepSize: original);
            // Lẻ một điểm thì bỏ điểm đó thay vì co cả khung hình
            var area = width == (_area.Width & ~1) && height == (_area.Height & ~1) ? _area with { Width = width, Height = height } : _area;
            var bits = original ? (int)Math.Clamp(width * (long)height * FramesPerSecond * 0.12, 2_000_000, 20_000_000) : Math.Clamp((int)(width * (long)height * FramesPerSecond / 8), 1_000_000, 6_000_000);
            // Theo dõi click trên luồng riêng suốt lúc quay, chỉ khi Cài đặt bật vòng click
            using var clicks = _look.ShowClicks ? new ClickWatcher() : null;
            using var source = new FrameSource(area, width, height, _look, clicks);
            BitmapSource? first = null;
            var length = TimeSpan.Zero;
            using (var writer = new Mp4Writer(path, width, height, FramesPerSecond, bits))
            {
                var frame = TimeSpan.FromSeconds(1.0 / FramesPerSecond);
                var written = false;
                while (true)
                {
                    if (!_running.IsSet)
                    {
                        // Chờ Bắt đầu hoặc tạm dừng: đồng hồ đứng yên nên đoạn sau nối liền đoạn trước
                        _clock.Stop();
                        if (WaitHandle.WaitAny([_running.WaitHandle, _stop.WaitHandle]) == 1) break;
                        _clock.Start();
                    }
                    else if (!_clock.IsRunning) _clock.Start();
                    var now = _clock.Elapsed;
                    if (now >= _limit)
                    {
                        ReachedLimit = !_stop.IsSet;
                        break;
                    }
                    var grabbed = source.Grab();
                    if (first is null && grabbed) first = source.ToImage();
                    // Mốc thời gian là lúc chụp thật, nên máy chậm thì ít khung hình hơn chứ không sai tốc độ
                    writer.Write(source.Pixels, source.Bytes, now.Ticks, frame.Ticks);
                    written = true;
                    length = now + frame;
                    var next = TimeSpan.FromTicks((now.Ticks / frame.Ticks + 1) * frame.Ticks);
                    var rest = next - _clock.Elapsed;
                    if (_stop.Wait(rest > TimeSpan.Zero ? rest : TimeSpan.Zero)) break;
                }
                _clock.Stop();
                // Chưa bấm Bắt đầu mà đã dừng thì không có video
                if (!written) _discard = true;
                if (!_discard) writer.Finish();
            }
            if (!_discard) return new RecordedVideo(path, first ?? source.ToImage(), length);
            File.Delete(path);
            return null;
        }
        catch
        {
            try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }
}