using System.Diagnostics;
using System.IO;
using System.Windows.Media.Imaging;

namespace Fev.BugReport.Capture;

/// <summary>Video vừa quay: file tạm, khung hình đầu để làm ảnh đại diện, và độ dài.</summary>
public sealed record RecordedVideo(string Path, BitmapSource FirstFrame, TimeSpan Length);

/// <summary>Quay một vùng cố định của màn hình ra file MP4 tạm trên luồng riêng.</summary>
public sealed class ScreenRecorder
{
    public const int SmallestSide = 64;
    private const int FramesPerSecond = 15;
    private const int LongestSide = 1920;
    // Chờ lớp phủ và cửa sổ Bug Report biến mất hẳn rồi mới quay
    private const int SettleMilliseconds = 400;

    private readonly PixelRect _area;
    private readonly TimeSpan _limit;
    private readonly Stopwatch _clock = new();
    private readonly ManualResetEventSlim _stop = new();
    private volatile bool _discard;

    public ScreenRecorder(PixelRect area, TimeSpan limit)
    {
        _area = area;
        _limit = limit;
        Completion = Task.Factory.StartNew(Run, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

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
    public static (int Width, int Height) OutputSize(int width, int height)
    {
        var scale = Math.Min(1, (double)LongestSide / Math.Max(width, height));
        return (Math.Max(SmallestSide, (int)(width * scale) & ~1), Math.Max(SmallestSide, (int)(height * scale) & ~1));
    }

    private RecordedVideo? Run()
    {
        if (_stop.Wait(SettleMilliseconds) && _discard) return null;
        Directory.CreateDirectory(TempFolder);
        var path = System.IO.Path.Combine(TempFolder, Guid.NewGuid().ToString("N") + ".mp4");
        try
        {
            var (width, height) = OutputSize(_area.Width, _area.Height);
            // Lẻ một điểm thì bỏ điểm đó thay vì co cả khung hình
            var area = width == (_area.Width & ~1) && height == (_area.Height & ~1) ? _area with { Width = width, Height = height } : _area;
            var bits = Math.Clamp((int)(width * (long)height * FramesPerSecond / 8), 1_000_000, 6_000_000);
            using var source = new FrameSource(area, width, height);
            BitmapSource? first = null;
            var length = TimeSpan.Zero;
            using (var writer = new Mp4Writer(path, width, height, FramesPerSecond, bits))
            {
                var frame = TimeSpan.FromSeconds(1.0 / FramesPerSecond);
                _clock.Start();
                while (true)
                {
                    var now = _clock.Elapsed;
                    if (now >= _limit) break;
                    var grabbed = source.Grab();
                    if (first is null && grabbed) first = source.ToImage();
                    // Mốc thời gian là lúc chụp thật, nên máy chậm thì ít khung hình hơn chứ không sai tốc độ
                    writer.Write(source.Pixels, source.Bytes, now.Ticks, frame.Ticks);
                    length = now + frame;
                    var next = TimeSpan.FromTicks((now.Ticks / frame.Ticks + 1) * frame.Ticks);
                    var rest = next - _clock.Elapsed;
                    if (_stop.Wait(rest > TimeSpan.Zero ? rest : TimeSpan.Zero)) break;
                }
                _clock.Stop();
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