using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using Fev.BugReport.Capture;
using Fev.BugReport.Editing;
using Fev.BugReport.Models;
using Fev.BugReport.Services;
using Fev.BugReport.Video;
using Fev.BugReport.ViewModels;

internal static partial class Program
{
    private static readonly (string Name, Action Run)[] VideoEditTests =
    [
        ("Đọc video: đúng cỡ (cả cỡ lẻ), đúng chiều, màu, số khung, nhảy vị trí", VideoReads),
        ("Đọc được video do tool quay", VideoReadsRecorded),
        ("Dựng video: cắt đoạn giữa, dài đúng, đúng hình", VideoRenderCut),
        ("Dựng video: nối video khác cỡ, khung bằng video lớn, nền xám", VideoRenderJoin),
        ("Phần sửa video: tách, xoá, đổi thứ tự đoạn", VideoEditPieces),
        ("Lưu video đã sửa: giữ bản gốc, mở lại đúng phần sửa, sửa tiếp, hoàn nguyên", VideoEditSave),
        ("Lưu video: bấm dừng hay lỗi thì video đang dùng còn nguyên, không để file tạm", VideoEditCancel),
        ("Chép, xoá ảnh video đã sửa thì bản gốc và phần sửa đi theo", VideoEditFilesFollow),
        ("Dòng thời gian: tách tại vạch đỏ, chọn, xoá đoạn, kéo đổi thứ tự, hoàn tác, làm lại", VideoTimelineEdits),
        ("Dòng thời gian: phần sửa chưa lưu thành bản nháp, mở lại vẫn còn", VideoTimelineDraft),
        ("Lưu video từ dòng thời gian: thay video, ảnh đại diện, độ dài; giữ bản gốc", VideoTimelineSave),
        ("Ghép video: đánh dấu từ 2 video thì Ghép được; tạo Video ghép chưa lưu ngay sau video đầu", VideoJoinCreates),
        ("Ghép video: sửa tiếp, lưu ra một file theo thứ tự đoạn; video gốc giữ nguyên", VideoJoinSaves),
        ("Ghép video: chọn xoá video gốc sau khi lưu, hoàn tác lấy lại được cả nhóm", VideoJoinDeletesSources),
        ("Ghép video: chưa lưu vẫn đưa vào báo cáo được (kèm file đoạn); Lưu báo cáo thì tự lưu video ghép", VideoJoinToReport),
        ("Lưu báo cáo khi còn video chưa lưu: tự Lưu video trước, video trên thư mục dùng chung có chỗ sửa", VideoAutoSaveOnReport),
        ("Lưu báo cáo: lưu video lỗi thì dừng, không lưu báo cáo, video còn bản nháp", VideoAutoSaveFails),
        ("Chú thích: dựng vào video đúng từ A đến B (che tô màu, khung, che điểm ảnh)", VideoNotesRender),
        ("Chú thích: vẽ trên khung hình đang dừng thành chú thích 5 giây, sửa, đặt giờ, xoá, hoàn tác", VideoNotesDraw),
        ("Chú thích: lưu bản nháp, lưu video có chú thích, mở lại sửa tiếp", VideoNotesSave),
        ("Chú thích: chèn ảnh (không thành ảnh thừa trong danh sách), chép video kèm ảnh chèn, dựng ảnh vào video", VideoNotesImage),
        ("Chọn: mỗi lần một đối tượng (đoạn, chú thích, hình), Esc bỏ chọn, chèn ảnh xong chuyển sang Chọn", VideoNotesPick),
        ("Chú thích: hiện dần, mờ dần (mặc định 0,3 giây, chọn 0,1/0,3/0,5; ngắn thì nửa khoảng hiện), cả vùng che", VideoNotesFade),
        ("Chú thích: đọc giờ gõ vào ô Từ, đến", VideoNotesParseTime),
    ];

    /// <summary>Màu của giây thứ n trong video thử: đỏ, xanh lá, xanh dương, vàng… (B, G, R).</summary>
    private static (byte B, byte G, byte R) SecondColor(int second) => (second % 4) switch
    {
        0 => (20, 20, 220),
        1 => (20, 220, 20),
        2 => (220, 20, 20),
        _ => (20, 220, 220),
    };

    /// <summary>Tạo video thử: 1/4 phía trên trắng (để biết chiều), phần dưới đổi màu theo từng giây.</summary>
    private static string MakeVideo(string name, int width, int height, double seconds, int fps = 15)
    {
        var folder = Path.Combine(_root, "videos");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name + ".mp4");
        var pixels = new byte[width * height * 4];
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            using var writer = new Mp4Writer(path, width, height, fps, 2_000_000);
            for (var i = 0; i < (int)Math.Round(seconds * fps); i++)
            {
                var (b, g, r) = SecondColor(i / fps);
                for (var y = 0; y < height; y++)
                {
                    // Dòng dưới cùng nằm trước: y lớn là phía trên
                    var top = y >= height - height / 4;
                    for (var x = 0; x < width; x++)
                    {
                        var o = (y * width + x) * 4;
                        (pixels[o], pixels[o + 1], pixels[o + 2], pixels[o + 3]) = top ? ((byte)250, (byte)250, (byte)250, (byte)255) : (b, g, r, (byte)255);
                    }
                }
                writer.Write(handle.AddrOfPinnedObject(), pixels.Length, TimeSpan.FromSeconds((double)i / fps).Ticks, TimeSpan.TicksPerSecond / fps);
            }
            writer.Finish();
        }
        finally
        {
            handle.Free();
        }
        return path;
    }

    /// <summary>Màu tại (x, y) tính từ trên xuống của khung hình dòng dưới cùng trước.</summary>
    private static (byte B, byte G, byte R) PixelAt(byte[] bottomUp, int width, int height, int x, int y)
    {
        var o = ((height - 1 - y) * width + x) * 4;
        return (bottomUp[o], bottomUp[o + 1], bottomUp[o + 2]);
    }

    private static bool Near((byte B, byte G, byte R) a, (byte B, byte G, byte R) b) =>
        Math.Abs(a.B - b.B) < 40 && Math.Abs(a.G - b.G) < 40 && Math.Abs(a.R - b.R) < 40;

    /// <summary>Đọc hết video: số khung, độ dài, và màu phần dưới của từng khung.</summary>
    private static (int Width, int Height, List<(TimeSpan Time, (byte B, byte G, byte R) Color)> Frames) ReadAll(string path, int x = -1, int y = -1)
    {
        using var reader = new Mp4Reader(path);
        var frames = new List<(TimeSpan, (byte, byte, byte))>();
        while (reader.Read(out var time))
            frames.Add((time, PixelAt(reader.Pixels, reader.Width, reader.Height, x < 0 ? reader.Width / 2 : x, y < 0 ? reader.Height * 3 / 4 : y)));
        return (reader.Width, reader.Height, frames);
    }

    private static void VideoReads()
    {
        foreach (var (width, height) in new[] { (320, 180), (300, 200) })
        {
            var path = MakeVideo($"v{width}", width, height, 3);
            using var reader = new Mp4Reader(path);
            Equal((width, height), (reader.Width, reader.Height));
            True(Math.Abs(reader.Length.TotalSeconds - 3) < 0.1, $"dài {reader.Length}");
            True(reader.Read(out var first) && first == TimeSpan.Zero, "khung đầu ở 0");
            True(Near(PixelAt(reader.Pixels, width, height, width / 2, 5), (250, 250, 250)), "phía trên phải là dải trắng (đúng chiều)");
            True(Near(PixelAt(reader.Pixels, width, height, width / 2, height - 2), SecondColor(0)), "dòng dưới cùng là màu giây 0, không phải phần đệm");
            var count = 1;
            while (reader.Read(out _)) count++;
            Equal(45, count);
            reader.Seek(TimeSpan.FromSeconds(1.5));
            True(reader.Read(out var at) && at <= TimeSpan.FromSeconds(1.5), $"nhảy tới khung khoá trước 1,5 giây, được {at}");
        }
        Equal(true, Throws(() => new Mp4Reader(Path.Combine(_root, "khong-co.mp4"))));
    }

    private static bool Throws(Action act)
    {
        try { act(); return false; }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException) { return true; }
    }

    private static void VideoReadsRecorded()
    {
        var recorder = new ScreenRecorder(new PixelRect(0, 0, 300, 200), TimeSpan.FromMilliseconds(700));
        var video = recorder.Completion.GetAwaiter().GetResult()!;
        try
        {
            var (width, height, frames) = ReadAll(video.Path);
            Equal((300, 200), (width, height));
            True(frames.Count >= 5, $"phải đọc được khung hình: {frames.Count}");
        }
        finally
        {
            File.Delete(video.Path);
        }
    }

    private static void VideoRenderCut()
    {
        var source = MakeVideo("cut", 320, 180, 3);
        var output = Path.Combine(_root, "videos", "cut-out.mp4");
        var result = VideoRenderer.Render([new RenderPiece(source, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2))], output);
        True(Math.Abs(result.Length.TotalSeconds - 1) < 0.08, $"dài {result.Length}");
        Equal((320, 180, 320, 180), (result.Width, result.Height, result.FirstFrame.PixelWidth, result.FirstFrame.PixelHeight));
        var (_, _, frames) = ReadAll(output);
        True(frames.Count is >= 14 and <= 16, $"{frames.Count} khung");
        True(frames.All(f => Near(f.Color, SecondColor(1))), "chỉ còn phần giây thứ 2 (xanh lá)");
        True(frames[0].Time == TimeSpan.Zero, "video mới bắt đầu từ 0");
        Equal(0, Directory.GetFiles(Path.Combine(_root, "videos"), ".render_*").Length);
        // Đoạn vượt quá cuối video thì dừng ở cuối, không kéo dài hình đứng yên
        var tail = VideoRenderer.Render([new RenderPiece(source, TimeSpan.FromSeconds(2.5), TimeSpan.FromSeconds(10))], output);
        True(tail.Length.TotalSeconds < 0.7, $"đoạn cuối dài {tail.Length}");
    }

    private static void VideoRenderJoin()
    {
        var big = MakeVideo("big", 320, 180, 2);
        var small = MakeVideo("small", 160, 100, 1);
        var output = Path.Combine(_root, "videos", "join.mp4");
        var progress = new List<double>();
        var result = VideoRenderer.Render([new RenderPiece(big, TimeSpan.Zero, TimeSpan.FromSeconds(2)), new RenderPiece(small, TimeSpan.Zero, TimeSpan.FromSeconds(1))], output, progress.Add);
        True(Math.Abs(result.Length.TotalSeconds - 3) < 0.1, $"dài {result.Length}");
        Equal((320, 180), (result.Width, result.Height));
        True(progress.Count > 5 && progress[^1] == 1 && progress.SequenceEqual(progress.Order()), "tiến độ tăng dần tới 1");
        using var reader = new Mp4Reader(output);
        TimeSpan time;
        while (reader.Read(out time) && time < TimeSpan.FromSeconds(2.3)) { }
        var background = (VideoRenderer.Background.B, VideoRenderer.Background.G, VideoRenderer.Background.R);
        True(Near(PixelAt(reader.Pixels, 320, 180, 160, 100), SecondColor(0)), "video nhỏ nằm giữa khung");
        True(Near(PixelAt(reader.Pixels, 320, 180, 10, 10), background) && Near(PixelAt(reader.Pixels, 320, 180, 310, 170), background), "phần thừa là nền xám");
        True(Near(PixelAt(reader.Pixels, 320, 180, 160, 50), (250, 250, 250)), "dải trắng của video nhỏ ở trên (đúng chiều)");
    }

    private static void VideoEditPieces()
    {
        var edit = VideoEdit.Whole(TimeSpan.FromSeconds(10));
        var split = edit.Split(TimeSpan.FromSeconds(4)).Split(TimeSpan.FromSeconds(7));
        Equal("0-4,4-7,7-10", Pieces(split));
        Equal(TimeSpan.FromSeconds(10), split.Length);
        Equal("0-4,7-10", Pieces(split.Remove(1)));
        Equal("7-10,0-4,4-7", Pieces(split.Move(2, 0)));
        Equal("0-4,4-7,7-10", Pieces(split.Split(TimeSpan.FromSeconds(4))));
        Equal("0-4,4-7,7-10", Pieces(split.Split(TimeSpan.FromMilliseconds(4030))));
        Equal(1, edit.Remove(0).Pieces.Count);
        // Tách trên video đã đổi thứ tự: thời điểm tính trên video đã sửa
        Equal("7-8,8-10,0-4,4-7", Pieces(split.Move(2, 0).Split(TimeSpan.FromSeconds(1))));
    }

    private static string Pieces(VideoEdit edit) => string.Join(",", edit.Pieces.Select(p => $"{p.Start.TotalSeconds:0.##}-{p.End.TotalSeconds:0.##}"));

    private static void VideoEditSave()
    {
        var video = MakeVideo("edit", 320, 180, 4);
        var before = File.ReadAllBytes(video);
        var edit = VideoEditor.Load(video);
        True(!VideoEditor.IsEdited(video) && edit.Pieces.Count == 1 && Math.Abs(edit.Length.TotalSeconds - 4) < 0.1, "chưa sửa: một đoạn là cả video");
        // Bỏ giây thứ 2, đưa giây cuối lên đầu
        edit = edit.Split(TimeSpan.FromSeconds(1)).Split(TimeSpan.FromSeconds(2)).Split(TimeSpan.FromSeconds(3));
        edit = edit.Remove(1).Move(2, 0);
        var result = VideoEditor.Save(video, edit);
        True(Math.Abs(result.Length.TotalSeconds - 3) < 0.1, $"dài {result.Length}");
        True(VideoEditor.IsEdited(video) && before.SequenceEqual(File.ReadAllBytes(VideoEditor.OriginalPath(video))), "bản gốc được giữ nguyên");
        var colors = ReadAll(video).Frames.Select(f => f.Color).ToList();
        True(Near(colors[0], SecondColor(3)) && Near(colors[20], SecondColor(0)) && Near(colors[^1], SecondColor(2)), "thứ tự: giây 4, giây 1, giây 3");
        True(colors.All(c => !Near(c, SecondColor(1))), "giây thứ 2 đã bị bỏ");
        // Mở lại: phần sửa còn nguyên, sửa tiếp vẫn lấy từ bản gốc
        var again = VideoEditor.Load(video);
        Equal(Pieces(edit), Pieces(again));
        VideoEditor.Save(video, again.Remove(0));
        Equal(2.0, Math.Round(ReadAll(video).Frames.Count / 15.0, 1));
        True(before.SequenceEqual(File.ReadAllBytes(VideoEditor.OriginalPath(video))), "sửa lần hai không đụng bản gốc");
        // Hoàn nguyên
        VideoEditor.Revert(video);
        True(!VideoEditor.IsEdited(video) && !File.Exists(VideoEditor.EditPath(video)) && before.SequenceEqual(File.ReadAllBytes(video)), "hoàn nguyên về đúng bản gốc");
        // Phần sửa hỏng thì coi như chưa sửa
        VideoEditor.Save(video, VideoEditor.Load(video).Split(TimeSpan.FromSeconds(2)).Remove(0));
        File.WriteAllText(VideoEditor.EditPath(video), "{");
        True(Math.Abs(VideoEditor.Load(video).Length.TotalSeconds - 4) < 0.1, "phần sửa hỏng: mở lại thấy cả video gốc");
    }

    private static void VideoEditCancel()
    {
        var video = MakeVideo("cancel", 320, 180, 3);
        var before = File.ReadAllBytes(video);
        using var stop = new CancellationTokenSource();
        var edit = VideoEditor.Load(video).Split(TimeSpan.FromSeconds(1)).Remove(0);
        var cancelled = false;
        try { VideoEditor.Save(video, edit, p => { if (p > 0.3) stop.Cancel(); }, stop.Token); }
        catch (OperationCanceledException) { cancelled = true; }
        True(cancelled && !VideoEditor.IsEdited(video) && before.SequenceEqual(File.ReadAllBytes(video)), "dừng thì video còn nguyên, chưa thành đã sửa");
        // Nguồn không đọc được (video ghép thiếu file)
        var broken = new VideoEdit([new VideoPiece("khong-co.mp4", TimeSpan.Zero, TimeSpan.FromSeconds(1))]);
        True(Throws(() => VideoEditor.Save(video, broken)) && before.SequenceEqual(File.ReadAllBytes(video)), "lỗi thì video còn nguyên");
        var folder = Path.GetDirectoryName(video)!;
        Equal(0, Directory.GetFiles(folder, ".render_*").Length + Directory.GetFiles(folder, "*.new.mp4").Length);
    }

    /// <summary>Kho media có một video thử 4 giây (đổi màu theo giây), đang mở.</summary>
    private static (MainViewModel Model, VideoEditViewModel Video) WithTestVideo()
    {
        var model = Open();
        var source = MakeVideo("kho", 320, 180, 4);
        using (var reader = new Mp4Reader(source))
        {
            reader.Read(out _);
            model.AddShot(reader.ToImage(), new RecordedVideo(source, reader.ToImage(), reader.Length));
        }
        model.Queue.RunVideoInBackground = work => Task.FromResult(work());
        var shot = model.Queue.Items.Last();
        model.Queue.Selected = null;
        model.Queue.Selected = shot;
        return (model, model.Queue.Video!);
    }

    private static void VideoTimelineEdits()
    {
        var (_, video) = WithTestVideo();
        True(Math.Abs(video.Length.TotalSeconds - 4) < 0.1 && video.Pieces.Count == 1 && !video.IsDirty, "mở video: một đoạn, chưa sửa");
        True(!video.SplitCommand.CanExecute(null), "vạch đỏ ở đầu thì không tách được");
        video.Position = TimeSpan.FromSeconds(1);
        Equal("Tách tại 0:01", video.SplitLabel);
        video.Split();
        video.Position = TimeSpan.FromSeconds(3);
        video.Split();
        Equal("Đoạn 1 · 0:01,Đoạn 2 · 0:02,Đoạn 3 · 0:01", string.Join(",", video.Pieces.Select(p => p.Label)));
        True(video.IsDirty && video.SelectedIndex == 2, "tách xong thì chọn đoạn sau chỗ tách");
        video.Move(2, 0);
        Equal("3-4,0-1,1-3", Pieces(video.Edit));
        var (path, at, end, start) = video.SourceAt(TimeSpan.FromSeconds(1.5));
        True(path.EndsWith(".mp4") && Math.Abs(at.TotalSeconds - 0.5) < 0.01 && Math.Abs(end.TotalSeconds - 1) < 0.01 && Math.Abs(start.TotalSeconds - 1) < 0.01, $"phát đúng chỗ trong file: {at} {end} {start}");
        video.SelectedIndex = 1;
        video.DeleteSelected();
        Equal("3-4,1-3", Pieces(video.Edit));
        True(Math.Abs(video.Length.TotalSeconds - 3) < 0.1 && video.SelectedIndex == -1, "xoá đoạn thì video ngắn lại");
        video.Undo();
        Equal("3-4,0-1,1-3", Pieces(video.Edit));
        video.Undo();
        Equal("0-1,1-3,3-4", Pieces(video.Edit));
        video.Redo();
        Equal("3-4,0-1,1-3", Pieces(video.Edit));
        video.SelectedIndex = 0;
        video.DeleteSelected();
        video.SelectedIndex = 0;
        video.DeleteSelected();
        True(!video.DeleteCommand.CanExecute(null) && video.Pieces.Count == 1, "phải còn ít nhất một đoạn");
        video.Position = TimeSpan.FromSeconds(10);
        True(video.Position == video.Length, "vạch đỏ không vượt quá cuối video");
    }

    private static void VideoTimelineDraft()
    {
        var (model, video) = WithTestVideo();
        var shot = video.Shot;
        video.Position = TimeSpan.FromSeconds(2);
        video.Split();
        video.SelectedIndex = 0;
        video.DeleteSelected();
        True(File.Exists(VideoEditor.DraftPath(shot.VideoPath)) && !VideoEditor.IsEdited(shot.VideoPath), "bản nháp được ghi, video chưa đổi");
        True(video.Note.StartsWith("Đã sửa, chưa lưu"), video.Note);
        // Rời đi rồi quay lại: vẫn còn phần sửa chưa lưu
        model.Queue.Selected = null;
        model.Queue.Selected = shot;
        var again = model.Queue.Video!;
        True(again.IsDirty && Pieces(again.Edit) == "2-4", Pieces(again.Edit));
        // Mở lại ứng dụng cũng vậy
        model.Flush();
        var reopened = Open();
        reopened.Queue.Selected = reopened.Queue.Items.Single(s => s.Path == shot.Path);
        True(reopened.Queue.Video!.IsDirty && Pieces(reopened.Queue.Video.Edit) == "2-4", "mở lại ứng dụng vẫn còn bản nháp");
    }

    private static void VideoTimelineSave()
    {
        var (_, video) = WithTestVideo();
        var shot = video.Shot;
        var before = File.ReadAllBytes(shot.VideoPath);
        string? told = null;
        video.Told += text => told = text;
        video.Position = TimeSpan.FromSeconds(1);
        video.Split();
        video.SelectedIndex = 0;
        video.DeleteSelected();
        var thumbnailChanged = false;
        shot.PropertyChanged += (_, e) => thumbnailChanged |= e.PropertyName == nameof(Shot.Thumbnail);
        True(video.SaveAsync().GetAwaiter().GetResult(), told ?? "phải lưu được");
        True(!video.IsDirty && !video.IsSaving && told!.StartsWith("Đã lưu video (0:03)"), told ?? "");
        True(before.SequenceEqual(File.ReadAllBytes(VideoEditor.OriginalPath(shot.VideoPath))) && !File.Exists(VideoEditor.DraftPath(shot.VideoPath)), "giữ bản gốc, bỏ bản nháp");
        True(Math.Abs(shot.VideoSeconds - 3) < 0.1 && shot.VideoLength == "0:03" && thumbnailChanged, $"độ dài {shot.VideoSeconds}");
        var poster = shot.LoadFull()!.Bitmap;
        var pixels = new byte[poster.PixelWidth * poster.PixelHeight * 4];
        new FormatConvertedBitmap(poster, System.Windows.Media.PixelFormats.Bgra32, null, 0).CopyPixels(pixels, poster.PixelWidth * 4, 0);
        var o = (poster.PixelHeight * 3 / 4 * poster.PixelWidth + poster.PixelWidth / 2) * 4;
        True(Near((pixels[o], pixels[o + 1], pixels[o + 2]), SecondColor(1)), "ảnh đại diện là khung đầu mới (giây thứ 2)");
        True(Near(ReadAll(shot.VideoPath).Frames[0].Color, SecondColor(1)), "video đang dùng là video đã sửa");
        // Đọc lại từ file (như mở ứng dụng lần sau)
        Equal(3.0, Math.Round(new Shot(shot.Path).VideoSeconds, 1));
    }

    /// <summary>Kho media: Video 1 (4 giây, 320x180), Ảnh 2, Video 3 (2 giây, 200x120, khác cỡ). Đã đánh dấu hai video.</summary>
    private static MainViewModel WithTwoVideos()
    {
        var model = Open();
        model.Queue.RunVideoInBackground = work => Task.FromResult(work());
        foreach (var (name, width, height, seconds) in new[] { ("j1", 320, 180, 4.0), ("", 0, 0, 0), ("j2", 200, 120, 2.0) })
        {
            if (name.Length == 0) { model.AddShot(Fake().Image); continue; }
            var source = MakeVideo(name, width, height, seconds);
            using var reader = new Mp4Reader(source);
            reader.Read(out _);
            model.AddShot(reader.ToImage(), new RecordedVideo(source, reader.ToImage(), reader.Length));
        }
        model.Queue.Items[0].IsTicked = model.Queue.Items[2].IsTicked = true;
        return model;
    }

    private static void VideoJoinCreates()
    {
        var model = WithTwoVideos();
        var queue = model.Queue;
        True(queue.CanJoin && queue.JoinCommand.CanExecute(null), "đánh dấu 2 video thì Ghép được");
        queue.Items[1].IsTicked = true;
        True(queue.CanJoin, "đánh dấu thêm ảnh vẫn ghép được (chỉ lấy video)");
        queue.Items[2].IsTicked = false;
        True(!queue.CanJoin, "chỉ 1 video thì không ghép");
        queue.Items[2].IsTicked = true;
        var sources = new[] { queue.Items[0], queue.Items[2] };
        var before = sources.Select(s => File.ReadAllBytes(s.VideoPath)).ToList();
        queue.JoinTicked();
        Equal(4, queue.Items.Count);
        var joined = queue.Items[1];
        True(queue.Selected == joined && joined.IsVideo && joined.Name == "Video ghép 1" && queue.Items.All(s => !s.IsTicked), "Video ghép nằm ngay sau video đầu, đang mở, bỏ hết dấu chọn");
        True(joined.HasVideoDraft && VideoEditor.IsUnsavedJoin(joined.VideoPath), "chưa lưu: có nhãn chưa lưu");
        var video = queue.Video!;
        True(video.IsJoin && video.Note.StartsWith("Video ghép chưa lưu"), video.Note);
        Equal("Video 1 · 0:04,Video 3 · 0:02", string.Join(",", video.Pieces.Select(p => p.Label)));
        True(Math.Abs(video.Length.TotalSeconds - 6) < 0.15 && video.Pieces[1].Seam && video.Seams.Count == 1, "dài 6 giây, có 1 chỗ nối");
        True(sources.Select(s => File.ReadAllBytes(s.VideoPath)).Zip(before).All(p => p.First.SequenceEqual(p.Second)), "video gốc giữ nguyên");
        // Ghép tiếp từ video ghép chưa lưu thì bị chặn
        string? problem = null;
        queue.Problem += text => problem = text;
        joined.IsTicked = true;
        queue.Items[0].IsTicked = true;
        queue.JoinTicked();
        True(problem?.Contains("chưa lưu") == true && queue.Items.Count == 4, problem ?? "phải chặn");
    }

    private static void VideoJoinSaves()
    {
        var model = WithTwoVideos();
        model.Queue.JoinTicked();
        var joined = model.Queue.Selected!;
        var video = model.Queue.Video!;
        video.Move(1, 0);
        Equal("Video 3 · 0:02,Video 1 · 0:04", string.Join(",", video.Pieces.Select(p => p.Label)));
        True(video.SaveAsync().GetAwaiter().GetResult(), "phải lưu được");
        True(!VideoEditor.IsUnsavedJoin(joined.VideoPath) && !joined.HasVideoDraft && !VideoEditor.IsEdited(joined.VideoPath), "đã lưu: không còn nhãn chưa lưu, không cần bản gốc");
        var (width, height, frames) = ReadAll(joined.VideoPath, 160, 120);
        Equal((320, 180), (width, height));
        True(Math.Abs(frames.Count / 15.0 - 6) < 0.2, $"{frames.Count} khung");
        True(Near(frames[0].Color, SecondColor(0)) && Near(frames[20].Color, SecondColor(1)) && Near(frames[40].Color, SecondColor(0)), "video ngắn trước, video dài sau");
        True(Near(ReadAll(joined.VideoPath, 5, 175).Frames[0].Color, (VideoRenderer.Background.B, VideoRenderer.Background.G, VideoRenderer.Background.R)), "video nhỏ có nền xám xung quanh");
        Equal(3, model.Queue.Items.Count(s => s.IsVideo));
        // Mở lại sửa tiếp vẫn còn các đoạn
        model.Queue.Selected = null;
        model.Queue.Selected = joined;
        Equal(2, model.Queue.Video!.Pieces.Count);
    }

    private static void VideoJoinDeletesSources()
    {
        var model = WithTwoVideos();
        var queue = model.Queue;
        var sources = new[] { queue.Items[0], queue.Items[2] };
        queue.JoinTicked();
        var joined = queue.Selected!;
        var video = queue.Video!;
        video.DeleteSourcesAfterSave = true;
        True(video.SaveAsync().GetAwaiter().GetResult(), "phải lưu được");
        True(queue.Items.Count == 2 && !queue.Items.Intersect(sources).Any() && queue.HasRemoved && queue.RemovedText == "Đã xoá 2 video gốc khỏi Kho media", queue.RemovedText);
        queue.UndoRemove();
        Equal(4, queue.Items.Count);
        True(queue.Items[0] == sources[0] && queue.Items[3] == sources[1] && queue.Items[1] == joined, "hoàn tác về đúng chỗ cũ");
        video = queue.Video!;
        queue.RemoveMany(sources);
        queue.CommitRemoval();
        True(sources.All(s => !File.Exists(s.VideoPath)) && File.Exists(joined.VideoPath) && File.Exists(VideoEditor.SourceOf(joined.VideoPath, "part1")), "xoá hẳn video gốc, video ghép vẫn còn đủ file");
    }

    private static void VideoJoinToReport()
    {
        var model = WithTwoVideos();
        model.RunVideoWork = work => Task.FromResult(work());
        model.Queue.JoinTicked();
        var joined = model.Queue.Selected!;
        // Chưa lưu vẫn đưa vào báo cáo được, kèm file đoạn và bản nháp
        model.WriteReportCommand.Execute(null);
        Equal(1, model.Bugs.Count);
        var copy = model.ReportShots.Items.Single();
        True(copy.IsVideo && File.Exists(VideoEditor.SourceOf(copy.VideoPath, "part1")) && File.Exists(VideoEditor.SourceOf(copy.VideoPath, "part2")) && VideoEditor.IsUnsavedJoin(copy.VideoPath), "chuyển kèm file đoạn, vẫn là video ghép chưa lưu");
        // Lưu báo cáo: tự lưu (nén) video ghép trước
        FillReport(model, "Ghép");
        model.SaveCommand.Execute(null);
        True(model.Notice.Contains(", đã lưu 1 video có chỗ sửa"), model.Notice);
        var folder = Path.Combine(SharedRoot, "Reports", SharedIds().Single());
        var video = Directory.GetFiles(folder, "*.mp4", SearchOption.AllDirectories).Single(f => !f.Contains(".part") && !f.Contains(".orig"));
        True(Math.Abs(ReadAll(video).Frames.Count / 15.0 - 6) < 0.2 && File.Exists(VideoEditor.EditPath(video)), "video trên thư mục dùng chung là video ghép thật, 6 giây");
        True(!Directory.GetFiles(folder, "*.video.draft.json", SearchOption.AllDirectories).Any(), "không còn bản nháp");
    }

    /// <summary>Điền thông tin báo cáo và nội dung các mục, để Lưu báo cáo được.</summary>
    private static void FillReport(MainViewModel model, string title)
    {
        foreach (var bug in model.Bugs) if (!bug.HasTitle) bug.Title = $"{title} – mục";
        model.ShowListCommand.Execute(null);
        model.Report.Title = title;
        model.Report.Department = "配";
        model.Report.Proposer = "Nguyễn An";
    }

    private static void VideoAutoSaveOnReport()
    {
        var (model, video) = WithTestVideo();
        model.RunVideoWork = work => Task.FromResult(work());
        var shot = video.Shot;
        // Sửa: bỏ 2 giây đầu, chưa bấm Lưu video
        video.Position = TimeSpan.FromSeconds(2);
        video.Split();
        video.SelectedIndex = 0;
        video.DeleteSelected();
        model.Queue.Selected = shot;
        model.WriteReportCommand.Execute(null);
        var copy = model.ReportShots.Items.Single();
        True(copy.HasVideoDraft && !VideoEditor.IsEdited(copy.VideoPath), "trong báo cáo: video còn nhãn chưa lưu");
        FillReport(model, "Tự lưu video");
        model.SaveCommand.Execute(null);
        True(model.Notice.Contains(": 1 mục, đã lưu 1 video có chỗ sửa, đã xoá bản trên máy"), model.Notice);
        var folder = Path.Combine(SharedRoot, "Reports", SharedIds().Single());
        var uploaded = Directory.GetFiles(folder, "*.mp4", SearchOption.AllDirectories).Single(f => !f.Contains(".orig"));
        var frames = ReadAll(uploaded).Frames;
        True(Math.Abs(frames.Count / 15.0 - 2) < 0.2 && Near(frames[0].Color, SecondColor(2)), $"video đã lưu có chỗ sửa: {frames.Count} khung");
        True(File.Exists(VideoEditor.OriginalPath(uploaded)) && !File.Exists(VideoEditor.DraftPath(uploaded)), "giữ bản gốc, không còn bản nháp");

        // Không có video chưa lưu thì lưu như cũ, không nhắc tới video
        NewDraft(model);
        FillReport(model, "Chỉ ảnh");
        model.SaveCommand.Execute(null);
        True(!model.Notice.Contains("video"), model.Notice);
    }

    private static void VideoAutoSaveFails()
    {
        var (model, video) = WithTestVideo();
        video.Position = TimeSpan.FromSeconds(2);
        video.Split();
        model.Queue.Selected = video.Shot;
        model.WriteReportCommand.Execute(null);
        var bug = model.Bugs.Single();
        FillReport(model, "Lỗi lưu video");
        model.Selected = bug;
        model.RunVideoWork = _ => Task.FromException<object?>(new IOException("hết chỗ trống trên ổ đĩa"));
        model.SaveCommand.Execute(null);
        True(model.Notice.StartsWith("Không lưu được video") && model.Notice.Contains("của BUG-001: hết chỗ trống trên ổ đĩa. Báo cáo chưa được lưu, vẫn còn nguyên trên máy"), model.Notice);
        True(SharedIds().Length == 0 && model.Bugs.Count == 1 && model.ReportShots.Items.Single().HasVideoDraft, "không lưu báo cáo, video còn bản nháp");
        True(!model.IsSaving && model.Selected == bug && model.SaveCommand.CanExecute(null), "mở lại mục đang sửa, lưu lại được");
        model.RunVideoWork = work => Task.FromResult(work());
        model.SaveCommand.Execute(null);
        Equal(1, SharedIds().Length);
    }

    private static (byte B, byte G, byte R) Black => (0, 0, 0);

    private static void VideoNotesRender()
    {
        var source = MakeVideo("notes", 320, 180, 3);
        var output = Path.Combine(_root, "videos", "notes-out.mp4");
        var notes = new VideoNote[]
        {
            new("che", new Mark(MarkKind.Mask, 10, 100, 100, 160, Color: "#000000"), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)),
            new("khung", new Mark(MarkKind.Rect, 200, 100, 300, 170, Color: "#FFFF00", Size: 2), TimeSpan.Zero, TimeSpan.FromSeconds(3)),
            new("diem", new Mark(MarkKind.Mask, 150, 60, 190, 90, IsPixel: true), TimeSpan.Zero, TimeSpan.FromSeconds(3)),
        };
        VideoRenderer.Render([new RenderPiece(source, TimeSpan.Zero, TimeSpan.FromSeconds(3))], output, notes: notes);
        using var reader = new Mp4Reader(output);
        var checks = new List<string>();
        var fadeIn = new List<byte>();
        var fadeOut = new List<byte>();
        var index = 0;
        while (reader.Read(out var time))
        {
            var masked = Near(PixelAt(reader.Pixels, 320, 180, 50, 130), Black);
            var inRange = time >= TimeSpan.FromSeconds(1.32) && time < TimeSpan.FromSeconds(1.68);
            var outRange = time < TimeSpan.FromSeconds(0.95) || time >= TimeSpan.FromSeconds(2.05);
            if (inRange && !masked) checks.Add($"khung {index} ({time}) thiếu vùng che");
            if (outRange && masked) checks.Add($"khung {index} ({time}) thừa vùng che");
            // Khung hiện dần trong 0,5 giây đầu, mờ dần trong 0,5 giây cuối; vùng che thì không (đã kiểm ở trên: đủ từ đầu tới cuối)
            var edge = PixelAt(reader.Pixels, 320, 180, 200, 135);
            if (time >= TimeSpan.FromSeconds(0.55) && time < TimeSpan.FromSeconds(2.45) && !Near(edge, (0, 255, 255))) checks.Add($"khung {index} ({time}) thiếu viền khung vàng");
            if (index == 0 && Near(edge, (0, 255, 255))) checks.Add("khung đầu đã đậm hẳn, chưa hiện dần");
            if (time > TimeSpan.FromSeconds(0.04) && time < TimeSpan.FromSeconds(0.25)) fadeIn.Add(edge.G);
            if (time > TimeSpan.FromSeconds(2.75) && time < TimeSpan.FromSeconds(2.96)) fadeOut.Add(edge.G);
            index++;
        }
        True(checks.Count == 0, string.Join("; ", checks.Take(3)));
        True(fadeIn.Count > 0 && fadeIn.All(g => g is > 50 and < 235) && fadeOut.Count > 0 && fadeOut.All(g => g is > 50 and < 235),
            $"khung nửa đậm lúc đang hiện dần, mờ dần: {string.Join(",", fadeIn)} / {string.Join(",", fadeOut)}");
        True(index >= 44, $"{index} khung");
    }

    private static void VideoNotesDraw()
    {
        var (_, video) = WithTestVideo();
        video.Position = TimeSpan.FromSeconds(1);
        video.OpenFrame();
        True(video.IsFrameOpen && video.FrameEditor.HasImage && video.FrameSize == (320, 180), "đang dừng thì mở được khung hình để vẽ");
        Drag(video.FrameEditor, Tool.Rect, 20, 20, 120, 80);
        var note = video.NoteBars.Single();
        True(note.Lane == NoteLane.Shape && note.Label == "Khung" && note.Start == TimeSpan.FromSeconds(1) && Math.Abs(note.End.TotalSeconds - 4) < 0.1 && video.IsDirty,
            $"vẽ khung thành chú thích từ vạch đỏ, tối đa tới cuối video: {note.Start}–{note.End}");
        Drag(video.FrameEditor, Tool.Mask, 150, 20, 250, 60);
        True(video.NoteBars.Count == 2 && video.NoteBars.Any(n => n.Lane == NoteLane.Mask), "vẽ vùng che vào hàng Che");
        // Di chuyển khung: vẫn là chú thích đó, chỉ đổi chỗ
        Drag(video.FrameEditor, Tool.Pick, 20, 50, 40, 70);
        var moved = video.Edit.AllNotes.Single(n => n.Id == note.Id);
        Equal((40.0, 40.0), (moved.Mark.X1, moved.Mark.Y1));
        // Đặt giờ bằng ô Từ, đến
        video.SelectedNoteId = note.Id;
        Equal("0:01", video.NoteFromText);
        True(video.DeleteTip.StartsWith("Xoá chú thích"), video.DeleteTip);
        video.NoteFromText = "0:02";
        video.NoteToText = "3.5";
        Equal(("0:02", "0:03.5"), (video.NoteFromText, video.NoteToText));
        True(video.IsFrameOpen && video.FrameEditor.Shown.Marks.Length == 1, "vạch đỏ ở 0:01 thì khung không còn hiện trên khung hình");
        video.MoveNote(note.Id, TimeSpan.FromSeconds(10));
        var clamped = video.Edit.AllNotes.Single(n => n.Id == note.Id);
        True(clamped.End <= video.Length && Math.Abs((clamped.End - clamped.Start).TotalSeconds - 1.5) < 0.01, "dời không vượt cuối video, giữ độ dài");
        // Xoá rồi hoàn tác
        video.DeleteSelected();
        Equal(1, video.NoteBars.Count);
        video.Undo();
        Equal(2, video.NoteBars.Count);
        // Xoá hình trên khung hình thì xoá chú thích
        video.Position = TimeSpan.FromSeconds(1);
        video.OpenFrame();
        video.FrameEditor.Tool = Tool.Pick;
        video.FrameEditor.Down(new System.Windows.Point(200, 40));
        video.FrameEditor.Up(new System.Windows.Point(200, 40));
        video.FrameEditor.DeleteMark();
        True(video.NoteBars.All(n => n.Lane != NoteLane.Mask), "xoá vùng che trên khung hình thì mất chú thích che");
        // Xoá đoạn video làm video ngắn lại: chú thích co theo
        video.Position = TimeSpan.FromSeconds(1);
        video.Split();
        video.SelectedIndex = 1;
        video.DeleteSelected();
        True(video.Edit.AllNotes.All(n => n.End <= video.Length + TimeSpan.FromMilliseconds(1)), "chú thích không vượt cuối video sau khi xoá đoạn");
        video.CloseFrame();
        True(!video.IsFrameOpen && !video.FrameEditor.HasImage, "đóng khung hình khi phát");
    }

    private static void VideoNotesSave()
    {
        var (model, video) = WithTestVideo();
        var shot = video.Shot;
        video.Position = TimeSpan.FromSeconds(1);
        video.OpenFrame();
        video.FrameEditor.Tool = Tool.Mask;
        Drag(video.FrameEditor, Tool.Mask, 100, 100, 220, 170);
        var note = video.Edit.AllNotes.Single();
        video.SetNoteRange(note.Id, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
        // Bản nháp giữ chú thích
        model.Queue.Selected = null;
        model.Queue.Selected = shot;
        video = model.Queue.Video!;
        Equal(1, video.NoteBars.Count);
        True(video.SaveAsync().GetAwaiter().GetResult(), "phải lưu được");
        var gray = (VideoRenderer.Background.B, VideoRenderer.Background.G, VideoRenderer.Background.R);
        var masked = ReadAll(shot.VideoPath, 160, 135).Frames.Select(f => (f.Time, Masked: Near(f.Color, (0x8A, 0x91, 0x9B)) || Near(f.Color, (155, 145, 138)))).ToList();
        True(masked.Where(f => f.Time > TimeSpan.FromSeconds(1.32) && f.Time < TimeSpan.FromSeconds(1.68)).All(f => f.Masked), "vùng che có trong video từ giây 1 tới giây 2 (hiện dần 0,3 giây ở hai đầu)");
        True(masked.Where(f => f.Time < TimeSpan.FromSeconds(0.9) || f.Time > TimeSpan.FromSeconds(2.1)).All(f => !f.Masked), "ngoài khoảng đó không che");
        model.Queue.Selected = null;
        model.Queue.Selected = shot;
        True(model.Queue.Video!.NoteBars.Count == 1 && !model.Queue.Video.IsDirty, "mở lại vẫn sửa tiếp được chú thích");
    }

    private static void VideoNotesImage()
    {
        var (model, video) = WithTestVideo();
        var shot = video.Shot;
        var file = Path.Combine(_root, "chen.png");
        var pixels = Enumerable.Repeat(new byte[] { 255, 0, 255, 255 }, 40 * 30).SelectMany(p => p).ToArray();
        using (var stream = File.Create(file))
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(40, 30, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, 160)));
            encoder.Save(stream);
        }
        video.Position = TimeSpan.Zero;
        video.AddImage(file);
        var note = video.Edit.AllNotes.Single();
        True(note.IsImage && File.Exists(VideoEditor.ImagePath(shot.VideoPath, note.Image)) && video.NoteBars.Single().Label == "Ảnh", "chèn ảnh thành chú thích, ảnh được chép đi kèm video");
        Equal(1, ShotStore.List(Path.GetDirectoryName(shot.Path)!).Count);
        model.Flush();
        Equal(1, Open().Queue.Items.Count);
        File.Delete(file);
        True(Math.Abs((note.End - note.Start).TotalSeconds - 4) < 0.1, "video 4 giây: ảnh hiện tới cuối");
        video.SetNoteRange(note.Id, TimeSpan.Zero, TimeSpan.FromSeconds(2));
        True(video.SaveAsync().GetAwaiter().GetResult(), "phải lưu được");
        var center = ReadAll(shot.VideoPath, 160, 90).Frames;
        // Ảnh hiện dần trong 0,5 giây đầu (khung 0 chưa thấy), đậm hẳn ở giây 0,5–1,5
        True(Near(center[10].Color, (255, 0, 255)) && !Near(center[0].Color, (255, 0, 255)) && !Near(center[^1].Color, (255, 0, 255)),
            $"ảnh hiện dần, có trong video 2 giây đầu, sau đó không: {center[0].Color} {center[10].Color} {center[^1].Color}");
        var copy = ShotStore.Copy(shot, Path.Combine(_root, "copy-img"));
        True(File.Exists(VideoEditor.ImagePath(copy.VideoPath, note.Image)), "chép video kèm ảnh chèn");
        _ = model;
    }

    private static void VideoNotesPick()
    {
        var (_, video) = WithTestVideo();
        video.Position = TimeSpan.FromSeconds(1);
        video.OpenFrame();
        Drag(video.FrameEditor, Tool.Rect, 20, 20, 120, 80);
        var note = video.NoteBars.Single();
        video.PickNone();
        video.SelectedNoteId = note.Id;
        True(video.FrameEditor.SelectedMarks.Length == 1 && video.FrameEditor.Tool == Tool.Pick, "chọn thanh chú thích thì chọn đúng hình đó trên khung hình");
        video.Split();
        True(video.SelectedIndex == 1 && video.SelectedNoteId is null && video.FrameEditor.SelectedMarks.Length == 0,
            $"chọn đoạn thì bỏ chọn chú thích và hình: đoạn {video.SelectedIndex}, chú thích {video.SelectedNoteId}, hình {video.FrameEditor.SelectedMarks.Length}");
        video.SelectedNoteId = note.Id;
        True(video.SelectedIndex == -1 && video.FrameEditor.SelectedMarks.Length == 1, "chọn chú thích thì bỏ chọn đoạn");
        // Bấm chỗ trống trên khung hình: bỏ chọn cả thanh
        video.FrameEditor.Down(new System.Windows.Point(300, 170));
        video.FrameEditor.Up(new System.Windows.Point(300, 170));
        True(video.SelectedNoteId is null, "bấm chỗ trống trên khung hình thì bỏ chọn chú thích");
        // Esc: bỏ chọn tất cả
        video.SelectedIndex = 0;
        video.PickNone();
        True(video.SelectedNoteId is null && video.SelectedIndex == -1 && video.FrameEditor.SelectedMarks.Length == 0, "Esc bỏ chọn tất cả");
        // Chèn ảnh xong: chuyển sang Chọn, ảnh đang được chọn để sửa ngay
        var file = Path.Combine(_root, "chen-chon.png");
        var pixels = Enumerable.Repeat(new byte[] { 0, 255, 0, 255 }, 20 * 20).SelectMany(p => p).ToArray();
        using (var stream = File.Create(file))
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(20, 20, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, 80)));
            encoder.Save(stream);
        }
        video.FrameEditor.Tool = Tool.Arrow;
        video.AddImage(file);
        True(video.FrameEditor.Tool == Tool.Pick && video.FrameEditor.SelectedMarks.Length == 1 && video.SelectedNote?.Label == "Ảnh",
            $"chèn ảnh xong chuyển sang Chọn, ảnh đang chọn: công cụ {video.FrameEditor.Tool}, {video.FrameEditor.SelectedMarks.Length} hình, {video.SelectedNote?.Label}");
        File.Delete(file);
        video.CloseFrame();
    }

    private static void VideoNotesFade()
    {
        static TimeSpan S(double s) => TimeSpan.FromSeconds(s);
        var box = new VideoNote("k", new Mark(MarkKind.Rect, 0, 0, 10, 10), S(2), S(6), FadeSeconds: 0.5);
        Equal("0,0,0.5,1,0.5,0", string.Join(",", new[] { 1.9, 2, 2.25, 4, 5.75, 6 }.Select(t => Math.Round(box.OpacityAt(S(t)), 2).ToString(System.Globalization.CultureInfo.InvariantCulture))));
        // Ngắn hơn 1 giây: mỗi đầu nửa khoảng hiện
        var shortNote = box with { Start = S(2), End = S(2.6) };
        Equal(1.0, Math.Round(shortNote.OpacityAt(S(2.3)), 2));
        Equal(0.5, Math.Round(shortNote.OpacityAt(S(2.15)), 2));
        // Vùng che (tô màu và điểm ảnh) không hiện dần
        var mask = new VideoNote("c", new Mark(MarkKind.Mask, 0, 0, 10, 10, IsPixel: true), S(2), S(6));
        True(mask.OpacityAt(S(2)) == 0 && mask.OpacityAt(S(4)) == 1 && Math.Abs(mask.OpacityAt(S(2.15)) - 0.5) < 0.01, "vùng che cũng hiện dần, mờ dần");
        Equal(0.5, Math.Round(new VideoNote("a", new Mark(MarkKind.Rect, 0, 0, 10, 10), S(0), S(4), "img1").OpacityAt(S(0.15)), 2));
        // Mặc định 0,3 giây; phần sửa cũ (chưa có FadeSeconds) đọc ra cũng 0,3 giây
        Equal(0.3, new VideoNote("m", new Mark(MarkKind.Rect, 0, 0, 10, 10), S(2), S(6)).FadeSeconds);
        var oldJson = Path.Combine(_root, "old-edit.json");
        JsonFile.Write(oldJson, new VideoEdit([new VideoPiece("", S(0), S(4), "")], null, [new VideoNote("x", new Mark(MarkKind.Rect, 0, 0, 10, 10), S(1), S(3), FadeSeconds: 0.1)]));
        var text = File.ReadAllText(oldJson);
        var stripped = System.Text.RegularExpressions.Regex.Replace(text, @",?\s*""FadeSeconds""\s*:\s*[0-9.]+", "");
        True(text != stripped && !stripped.Contains("FadeSeconds"), "bỏ được FadeSeconds khỏi bản cũ giả");
        File.WriteAllText(oldJson, stripped);
        var old = JsonFile.Read<VideoEdit>(oldJson)!;
        Equal(0.3, old.AllNotes.Single().FadeSeconds);
        // Ô Hiệu ứng: đổi thời gian của chú thích đang chọn, có Hoàn tác; vùng che thì ẩn ô
        var (_, video) = WithTestVideo();
        video.Position = S(1);
        video.OpenFrame();
        Drag(video.FrameEditor, Tool.Rect, 20, 20, 120, 80);
        var id = video.Edit.AllNotes.Single().Id;
        video.SelectedNoteId = id;
        True(video.NoteFadeText == "0,3 giây" && string.Join("|", VideoEditViewModel.FadeTexts) == "0,1 giây|0,3 giây|0,5 giây", $"ô Hiệu ứng: {video.NoteFadeText}, {string.Join("|", VideoEditViewModel.FadeTexts)}");
        video.NoteFadeText = "0,5 giây";
        True(video.Edit.AllNotes.Single().FadeSeconds == 0.5 && video.NoteFadeText == "0,5 giây", "chọn 0,5 giây");
        Drag(video.FrameEditor, Tool.Pick, 20, 50, 40, 70);
        Equal(0.5, video.Edit.AllNotes.Single(n => n.Id == id).FadeSeconds);
        video.Undo();
        video.Undo();
        Equal(0.3, video.Edit.AllNotes.Single().FadeSeconds);
        Drag(video.FrameEditor, Tool.Mask, 150, 20, 250, 60);
        video.SelectedNoteId = video.Edit.AllNotes.Single(n => n.Lane == NoteLane.Mask).Id;
        Equal("0,3 giây", video.NoteFadeText);
        video.CloseFrame();
    }

    private static void VideoNotesParseTime()
    {
        Equal(TimeSpan.FromSeconds(8), VideoEditViewModel.ParseTime("0:08"));
        Equal(TimeSpan.FromSeconds(8.5), VideoEditViewModel.ParseTime("0:08.5"));
        Equal(TimeSpan.FromSeconds(8.5), VideoEditViewModel.ParseTime("0:08,5"));
        Equal(TimeSpan.FromSeconds(75), VideoEditViewModel.ParseTime("1:15"));
        Equal(TimeSpan.FromSeconds(3.5), VideoEditViewModel.ParseTime(" 3.5 "));
        True(VideoEditViewModel.ParseTime("abc") is null && VideoEditViewModel.ParseTime("0:75") is null && VideoEditViewModel.ParseTime("-2") is null, "giờ sai thì bỏ qua");
    }

    private static void VideoEditFilesFollow()
    {
        var model = Open();
        var recorder = new ScreenRecorder(new PixelRect(0, 0, 200, 120), TimeSpan.FromMilliseconds(900));
        var recorded = recorder.Completion.GetAwaiter().GetResult()!;
        var (_, shot) = model.AddShot(recorded.FirstFrame, recorded);
        File.Delete(recorded.Path);
        VideoEditor.Save(shot!.VideoPath, VideoEditor.Load(shot.VideoPath).Split(TimeSpan.FromMilliseconds(400)).Remove(0));
        var copy = ShotStore.Copy(shot, Path.Combine(_root, "copy"));
        True(copy.IsVideo && VideoEditor.IsEdited(copy.VideoPath) && File.Exists(VideoEditor.EditPath(copy.VideoPath)), "chép kèm bản gốc và phần sửa");
        ShotStore.Delete(copy);
        Equal(0, Directory.GetFiles(Path.Combine(_root, "copy")).Length);
    }
}
