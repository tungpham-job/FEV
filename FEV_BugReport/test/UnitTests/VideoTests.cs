using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClosedXML.Excel;
using Fev.BugReport.Capture;
using Fev.BugReport.Editing;
using Fev.BugReport.Models;
using Fev.BugReport.Services;

internal static partial class Program
{
    private static readonly (string Name, Action Run)[] VideoTests =
    [
        ("Video: cỡ khung hình chẵn và vừa giới hạn", VideoSize),
        ("Video: quay thật, mở lại đúng cỡ, đúng chiều, đúng màu", VideoPlays),
        ("Video: tự dừng khi hết giờ, huỷ thì không để lại file", VideoLimits),
        ("Video: chọn vùng, bấm phím lần nữa để dừng", VideoControl),
        ("Video: hết giới hạn thì tự lưu phần đã quay và quay nối phần sau", VideoContinues),
        ("Video: vào hàng chờ, chuyển sang báo cáo, nhân bản, xoá", VideoStored),
        ("Video: lưu thất bại thì không để lại file dở", VideoStoreFails),
        ("Video: có trong Excel và phần sao chép", VideoExported),
    ];

    private static void VideoSize()
    {
        Equal((1920, 1080), ScreenRecorder.OutputSize(1920, 1080));
        Equal((1920, 1080), ScreenRecorder.OutputSize(3840, 2160));
        Equal((640, 1920), ScreenRecorder.OutputSize(1000, 3000));
        Equal((300, 200), ScreenRecorder.OutputSize(301, 201));
        Equal((1920, 64), ScreenRecorder.OutputSize(3000, 70));
    }

    /// <summary>Cửa sổ trên đỏ dưới xanh dương, trả về vùng điểm ảnh của nó.</summary>
    private static (Window Window, PixelRect Area) TwoColors()
    {
        EnsureApp();
        var window = Block(Colors.Red, 300);
        window.Content = new System.Windows.Shapes.Rectangle { Height = 150, Fill = Brushes.Blue, VerticalAlignment = VerticalAlignment.Bottom };
        Pump(300);
        GetWindowRect(new WindowInteropHelper(window).Handle, out var r);
        return (window, new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top));
    }

    private static void VideoPlays()
    {
        var (window, area) = TwoColors();
        RecordedVideo video;
        try
        {
            var recorder = new ScreenRecorder(area, TimeSpan.FromSeconds(1.5));
            video = recorder.Completion.GetAwaiter().GetResult()!;
        }
        finally { window.Close(); }
        try
        {
            Equal((area.Width & ~1, area.Height & ~1), (video.FirstFrame.PixelWidth, video.FirstFrame.PixelHeight));
            True(IsColor(video.FirstFrame, 30, 30, Colors.Red) && IsColor(video.FirstFrame, 30, area.Height - 30, Colors.Blue), "ảnh đại diện sai màu hoặc bị lật");

            var player = new MediaPlayer { ScrubbingEnabled = true, IsMuted = true };
            string? problem = null;
            var opened = false;
            player.MediaFailed += (_, e) => problem = e.ErrorException.Message;
            player.MediaOpened += (_, _) => opened = true;
            player.Open(new Uri(video.Path));
            player.Pause();
            player.Position = TimeSpan.FromSeconds(1);
            for (var i = 0; i < 30 && !opened && problem is null; i++) Pump(100);
            True(problem is null && opened, $"không mở được: {problem}");
            Equal((area.Width & ~1, area.Height & ~1), (player.NaturalVideoWidth, player.NaturalVideoHeight));
            var seconds = SecondsIn(video.Path);
            True(Math.Abs(seconds - 1.5) < 0.3, $"độ dài {seconds:0.00} giây");
            Pump(500);
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen()) context.DrawVideo(player, new Rect(0, 0, area.Width, area.Height));
            var frame = new RenderTargetBitmap(area.Width, area.Height, 96, 96, PixelFormats.Pbgra32);
            frame.Render(visual);
            player.Close();
            True(IsColor(frame, 30, 30, Colors.Red) && IsColor(frame, 30, area.Height - 30, Colors.Blue), "khung hình sai màu hoặc bị lật");
        }
        finally { TryErase(video.Path); }
    }

    /// <summary>Độ dài ghi trong phần đầu "mvhd" của file; trình phát của Windows làm tròn tới giây nên không dùng được.</summary>
    private static double SecondsIn(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        var at = bytes.AsSpan().LastIndexOf("mvhd"u8) + 4;
        uint Number(int offset) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at + offset));
        return bytes[at] == 0 ? (double)Number(16) / Number(12) : (double)Number(28) / Number(20);
    }

    private static bool IsColor(BitmapSource image, int x, int y, Color color)
    {
        var pixel = new byte[4];
        image.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return Math.Abs(pixel[0] - color.B) < 40 && Math.Abs(pixel[1] - color.G) < 40 && Math.Abs(pixel[2] - color.R) < 40;
    }

    private static void TryErase(string path)
    {
        for (var i = 0; i < 20 && File.Exists(path); i++)
        {
            try { File.Delete(path); } catch (IOException) { Pump(50); }
        }
    }

    private static string[] TempVideos() => Directory.Exists(ScreenRecorder.TempFolder) ? Directory.GetFiles(ScreenRecorder.TempFolder) : [];

    private static void VideoLimits()
    {
        var before = TempVideos().Length;
        var area = new PixelRect(0, 0, 200, 100);
        var recorder = new ScreenRecorder(area, TimeSpan.FromMilliseconds(400));
        var video = recorder.Completion.GetAwaiter().GetResult()!;
        True(video.Length.TotalSeconds is > 0.2 and < 0.6, $"phải tự dừng, dài {video.Length}");
        File.Delete(video.Path);
        recorder = new ScreenRecorder(area, TimeSpan.FromSeconds(60));
        Thread.Sleep(700);
        recorder.Cancel();
        True(recorder.Completion.GetAwaiter().GetResult() is null, "huỷ thì không có video");

        // Chờ Bắt đầu: chưa bấm thì không quay; tạm dừng không tính vào video
        recorder = new ScreenRecorder(area, TimeSpan.FromSeconds(60), waitForStart: true);
        Thread.Sleep(500);
        True(!recorder.HasStarted && recorder.Elapsed == TimeSpan.Zero, "chưa bấm Bắt đầu thì chưa quay");
        recorder.Begin();
        Thread.Sleep(400);
        recorder.Pause();
        Thread.Sleep(200);
        var paused = recorder.Elapsed;
        Thread.Sleep(900);
        True(recorder.HasStarted && !recorder.IsRunning && recorder.Elapsed == paused, $"tạm dừng thì đồng hồ đứng yên: {paused} / {recorder.Elapsed}");
        recorder.Begin();
        Thread.Sleep(400);
        recorder.Stop();
        video = recorder.Completion.GetAwaiter().GetResult()!;
        True(video.Length.TotalSeconds is > 0.6 and < 1.2, $"video chỉ gồm phần đã quay, dài {video.Length}");
        File.Delete(video.Path);
        recorder = new ScreenRecorder(area, TimeSpan.FromSeconds(60), waitForStart: true);
        Thread.Sleep(300);
        recorder.Stop();
        True(recorder.Completion.GetAwaiter().GetResult() is null, "chưa bấm Bắt đầu mà dừng thì không có video");
        Equal(before, TempVideos().Length);
    }

    /// <summary>Bấm một nút của thanh quay video (theo tên), như người dùng bấm.</summary>
    private static void PressBar(string name)
    {
        var bar = Application.Current.Windows.OfType<RecordingBar>().Single();
        var button = (Button)bar.FindName(name);
        True(button.IsEnabled, $"nút {name} phải bấm được");
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump(100);
    }

    private static void VideoContinues()
    {
        EnsureApp();
        var limit = CaptureController.VideoLimit;
        CaptureController.VideoLimit = TimeSpan.FromSeconds(1.2);
        try
        {
            var capture = new CaptureController();
            var parts = new List<(RecordedVideo Video, bool More)>();
            capture.Recorded += (v, more) => parts.Add((v, more));
            capture.Start(CaptureMode.Video);
            var overlay = capture.Overlays[0];
            overlay.Mode = CaptureMode.Region;
            var (x, y) = (overlay.Monitor.X, overlay.Monitor.Y);
            overlay.PointerDown(x + 100, y + 100);
            overlay.PointerUp(x + 299, y + 199);
            PressBar("StartButton");
            for (var i = 0; i < 60 && parts.Count < 2; i++) Pump(100);
            True(parts.Count >= 2 && parts.All(p => p.More) && capture.IsRecording, $"hết giờ phải tự lưu và quay tiếp: {parts.Count} phần, đang quay={capture.IsRecording}");
            var bar = Application.Current.Windows.OfType<RecordingBar>().Single();
            True(((TextBlock)bar.FindName("Clock")).Text.Contains("phần"), ((TextBlock)bar.FindName("Clock")).Text);
            capture.Start(CaptureMode.Video);
            for (var i = 0; i < 50 && capture.IsRecording; i++) Pump(100);
            True(!capture.IsRecording && !parts[^1].More && !Application.Current.Windows.OfType<RecordingBar>().Any(), "bấm dừng thì lưu phần cuối và đóng thanh quay");
            foreach (var (video, _) in parts)
            {
                True(File.Exists(video.Path) && video.Length.TotalSeconds <= 1.35, $"mỗi phần là một file, dài {video.Length}");
                File.Delete(video.Path);
            }
        }
        finally
        {
            CaptureController.VideoLimit = limit;
        }
    }

    private static void VideoControl()
    {
        EnsureApp();
        var capture = new CaptureController();
        RecordedVideo? video = null;
        var (images, starting, problem) = (0, 0, "");
        capture.Recorded += (v, _) => video = v;
        capture.Captured += _ => images++;
        capture.RecordingStarting += () => starting++;
        capture.Failed += text => problem = text;
        capture.Start(CaptureMode.Video);
        var overlay = capture.Overlays[0];
        Equal(CaptureMode.Window, overlay.Mode);
        overlay.Mode = CaptureMode.Region;
        var (x, y) = (overlay.Monitor.X, overlay.Monitor.Y);
        overlay.PointerDown(x + 100, y + 100);
        overlay.PointerUp(x + 120, y + 120);
        True(!capture.IsRecording && capture.Overlays.Count > 0, "vùng quá nhỏ thì cho chọn lại");
        overlay.PointerDown(x + 100, y + 100);
        overlay.PointerUp(x + 399, y + 299);
        True(capture.IsRecording && starting == 1, "chọn xong vùng thì thanh quay hiện ra");
        var bar = Application.Current.Windows.OfType<RecordingBar>().Single();
        True(!((Button)bar.FindName("PauseButton")).IsEnabled && !((Button)bar.FindName("StopButton")).IsEnabled, "Sẵn sàng: chỉ bấm được Bắt đầu và Huỷ");
        capture.Start(CaptureMode.Video);
        Pump(300);
        True(capture.IsRecording && video is null, "lúc Sẵn sàng bấm phím quay video thì không làm gì");
        PressBar("StartButton");
        Pump(500);
        PressBar("PauseButton");
        True(((Button)bar.FindName("StartButton")).IsEnabled && (string)((Button)bar.FindName("StartButton")).ToolTip == "Tiếp tục quay", "tạm dừng thì nút Bắt đầu thành Tiếp tục");
        PressBar("StartButton");
        Pump(400);
        capture.Start(CaptureMode.Screen);
        Equal((0, 0), (images, capture.Overlays.Count));
        capture.Start(CaptureMode.Video);
        for (var i = 0; i < 50 && capture.IsRecording; i++) Pump(100);
        Equal("", problem);
        Equal((300, 200), (video!.FirstFrame.PixelWidth, video.FirstFrame.PixelHeight));
        File.Delete(video.Path);

        // Thoát ứng dụng lúc đang quay thì video vẫn được giữ
        video = null;
        capture.Start(CaptureMode.Video);
        overlay = capture.Overlays[0];
        overlay.Mode = CaptureMode.Region;
        overlay.PointerDown(x + 100, y + 100);
        overlay.PointerUp(x + 299, y + 199);
        PressBar("StartButton");
        Pump(300);
        capture.FinishRecording();
        True(video is not null && !capture.IsRecording, "phải lưu ngay");
        File.Delete(video!.Path);
    }

    private static RecordedVideo FakeVideo()
    {
        var path = Path.Combine(_root, "quay.mp4");
        File.WriteAllText(path, "nội dung video");
        return new RecordedVideo(path, Fake().Image, TimeSpan.FromSeconds(12.4));
    }

    private static void VideoStored()
    {
        var model = Open();
        model.ShowQueueCommand.Execute(null);
        var (text, shot) = model.AddShot(Fake().Image, FakeVideo());
        Equal("Đã đưa video vào Kho media", text);
        model.AddShot(Fake().Image);
        var again = Open();
        var video = again.Queue.Items[0];
        Equal((true, "Video 1", "0:12"), (video.IsVideo, video.Name, video.VideoLength));
        Equal("Ảnh 2", again.Queue.Items[1].Name);
        again.Queue.Selected = video;
        True(again.Queue.IsVideo && !again.Queue.IsBroken && !again.Queue.Editor.HasImage, "video không mở trong phần sửa ảnh");
        video.Title = "Nhấp nháy";
        again.ShowQueueCommand.Execute(null);
        again.WriteReportCommand.Execute(null);
        var moved = again.ReportShots.Items.Single();
        Equal((true, "Nhấp nháy", "0:12"), (moved.IsVideo, moved.Title, moved.VideoLength));
        Equal("nội dung video", File.ReadAllText(moved.VideoPath));
        True(!File.Exists(shot!.VideoPath), "video phải rời hàng chờ");
        again.ShowListCommand.Execute(null);
        Equal(200, again.Selected!.Preview!.Image!.Width);
        again.DuplicateCommand.Execute(null);
        var copy = again.ReportShots.Items.Single();
        True(copy.IsVideo && copy.Path != moved.Path, "bản sao phải có video riêng");
        again.ReportShots.Remove(copy);
        Equal("Đã xoá video khỏi mục", again.ReportShots.RemovedText);
        again.Flush();
        // Chỉ còn file thứ tự ảnh của báo cáo
        Equal(0, Directory.GetFiles(Path.GetDirectoryName(copy.Path)!).Count(f => !Path.GetFileName(f).StartsWith("order.json")));
        True(File.Exists(moved.VideoPath), "video gốc phải còn");
    }

    private static void VideoStoreFails()
    {
        var model = Open();
        model.ShowQueueCommand.Execute(null);
        var video = FakeVideo();
        using (new FileStream(video.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var (text, shot) = model.AddShot(video.FirstFrame, video);
            True(shot is null && text.Contains(video.Path), "phải báo và chỉ chỗ file tạm");
        }
        Equal(0, Directory.GetFiles(Path.Combine(_root, "data", "queue")).Length);
    }

    private static void VideoExported()
    {
        var model = WithBugs("một");
        NewShotIn(model, model.Selected!);
        model.ShowQueueCommand.Execute(null);
        model.AddShot(Fake().Image, FakeVideo());
        True(model.MoveToReport(model.Bugs[0], model.Queue.Picked), "phải thêm được video");
        model.ShowListCommand.Execute(null);
        DataObject? got = null;
        model.PutOnClipboard = data => got = data;
        model.CopyCommand.Execute(null);
        True(((string)got!.GetData(DataFormats.Html)!).Contains(".mp4"), "phải ghi tên file video");
        True(model.Notice.Contains("gửi file riêng"), model.Notice);
        True(Export(model).IsDone, "phải xuất được");
        using var book = new XLWorkbook(ExcelPath);
        var sheet = book.Worksheet("BUG-001");
        Equal(3, sheet.Pictures.Count);
        True(sheet.Cell(10, 2).GetString().Contains("Video 3 (0:12"), sheet.Cell(10, 2).GetString());
        var link = sheet.Cell(11, 2).GetHyperlink().ExternalAddress!;
        True(link.IsAbsoluteUri && File.Exists(link.LocalPath) && link.LocalPath.StartsWith(Path.Combine(_root, "shared")), $"liên kết phải tới video trên thư mục dùng chung: {link}");
    }
}