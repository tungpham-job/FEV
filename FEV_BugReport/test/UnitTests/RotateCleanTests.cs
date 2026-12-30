using System.IO;
using Fev.BugReport.Capture;
using Fev.BugReport.Editing;
using Fev.BugReport.Models;
using Fev.BugReport.Services;
using Fev.BugReport.Video;
using Fev.BugReport.ViewModels;

internal static partial class Program
{
    private static readonly (string Name, Action Run)[] RotateCleanTests =
    [
        ("Chất lượng xuất ra: mặc định Nhỏ gọn, lưu theo người dùng; Xuất ảnh Nhỏ gọn là JPG, Giữ như gốc là PNG", QualitySettingsAndImage),
        ("Chất lượng video: Nhỏ gọn 15 khung/giây; Giữ như gốc giữ 30 khung/giây (lưu video, đổi MOV); quay không thu nhỏ", QualityVideo),
        ("Xoay ảnh: hình vẽ, khung cắt xoay theo, ảnh đổi chiều ở mọi nơi; hoàn tác, làm lại; mở lại vẫn còn; file gốc không đổi", RotateImage),
        ("Xoay video: khung đổi chiều, chú thích xoay theo, Lưu video ra đúng chiều; hoàn tác", RotateVideo),
        ("Dọn dẹp: hỏi trước; xoá Kho media, file tạm, mục đã xoá của báo cáo; giữ mục đang có và thư mục dùng chung", CleanupAll),
    ];

    private static void QualitySettingsAndImage()
    {
        Equal(ExportQuality.Compact, new AppSettings().ExportQuality);
        var model = Open();
        True(model.Settings.ExportQuality == ExportQuality.Compact, "mặc định Nhỏ gọn");
        model.AddShot(Fake().Image);
        var desk = Path.Combine(_root, "xuat");
        Directory.CreateDirectory(desk);
        string? asked = null;
        model.Queue.AskSavePath = name => { asked = name; return Path.Combine(desk, name); };
        model.Queue.SaveImageCommand.Execute(null);
        True(asked!.EndsWith(".jpg") && File.ReadAllBytes(Path.Combine(desk, asked))[..2].SequenceEqual(new byte[] { 0xFF, 0xD8 }), $"Nhỏ gọn: JPG {asked}");

        // Đổi sang Giữ như file gốc: lưu vào cài đặt của người dùng, xuất PNG
        True(model.ApplySettings(model.Settings with { ExportQuality = ExportQuality.Original }) is null, "lưu cài đặt");
        Equal(ExportQuality.Original, new SettingsStore(_root).Load().ExportQuality);
        Equal(ExportQuality.Original, Open().Settings.ExportQuality);
        model.Queue.SaveImageCommand.Execute(null);
        True(asked!.EndsWith(".png") && File.ReadAllBytes(Path.Combine(desk, asked))[..4].SequenceEqual(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }), $"Giữ như gốc: PNG {asked}");
        Equal(new RecordLook(RecordCursor.Normal, false, ExportQuality.Original), model.Settings.RecordLook);
        Equal(2, ExportQualityText.Texts.Length);
    }

    private static void QualityVideo()
    {
        var source = MakeVideo("q30", 320, 180, 2, fps: 30);
        using (var reader = new Mp4Reader(source)) True(Math.Abs(reader.FramesPerSecond - 30) < 0.5, $"đọc được 30 khung/giây: {reader.FramesPerSecond}");
        var piece = new[] { new RenderPiece(source, TimeSpan.Zero, TimeSpan.FromSeconds(2)) };
        var compact = Path.Combine(_root, "videos", "q-compact.mp4");
        var original = Path.Combine(_root, "videos", "q-original.mp4");
        VideoRenderer.Render(piece, compact);
        VideoRenderer.Render(piece, original, quality: ExportQuality.Original);
        var (_, _, small) = ReadAll(compact);
        var (_, _, full) = ReadAll(original);
        True(Math.Abs(small.Count - 30) <= 2 && Math.Abs(full.Count - 60) <= 2, $"Nhỏ gọn {small.Count} khung, Giữ như gốc {full.Count} khung");
        True(new FileInfo(original).Length > new FileInfo(compact).Length, "Giữ như gốc file lớn hơn");
        Equal((15, 1_000_000), VideoRenderer.Encoding([source], 320, 180, ExportQuality.Compact));
        Equal(30, VideoRenderer.Encoding([source], 320, 180, ExportQuality.Original).Fps);

        // Đổi MOV theo cài đặt
        Directory.CreateDirectory(ImportFolder);
        var mov = Path.Combine(ImportFolder, "q30.mov");
        File.Copy(source, mov, true);
        var model = Open();
        model.ApplySettings(model.Settings with { ExportQuality = ExportQuality.Original });
        model.ImportFilesAsync([mov]).GetAwaiter().GetResult();
        var shot = model.Queue.Items.Last();
        using (var reader = new Mp4Reader(shot.VideoPath)) True(Math.Abs(reader.FramesPerSecond - 30) < 0.5, $"MOV giữ 30 khung/giây: {reader.FramesPerSecond}");

        // Quay: Giữ như gốc không thu nhỏ
        Equal((1920, 1080), ScreenRecorder.OutputSize(3840, 2160));
        Equal((3840, 2160), ScreenRecorder.OutputSize(3840, 2160, keepSize: true));
    }

    private static void RotateImage()
    {
        var model = Open();
        model.AddShot(Fake().Image);
        var shot = model.Queue.Selected!;
        var editor = model.Queue.Editor;
        var before = File.ReadAllBytes(shot.Path);
        int w = editor.Image!.Width, h = editor.Image.Height;
        Drag(editor, Tool.Rect, 10, 10, 60, 40);
        Drag(editor, Tool.Arrow, 100, 20, 150, 50);
        editor.Tool = Tool.Pick;

        editor.RotateRightCommand.Execute(null);
        Equal(90, shot.State.Rotation);
        Equal((h, w), (editor.Image!.Width, editor.Image.Height));
        var rect = shot.State.Marks.Single(m => m.Kind == MarkKind.Rect);
        Equal((h - 40.0, 10.0, h - 10.0, 60.0), (rect.X1, rect.Y1, rect.X2, rect.Y2));
        var arrow = shot.State.Marks.Single(m => m.Kind == MarkKind.Arrow);
        Equal((h - 20.0, 100.0, h - 50.0, 150.0), (arrow.X1, arrow.Y1, arrow.X2, arrow.Y2));
        var flat = ShotPainter.Flatten(editor.Image, shot.State);
        Equal((h, w), (flat.PixelWidth, flat.PixelHeight));
        Equal((h, w), (shot.Thumbnail!.Width, shot.Thumbnail.Height));
        True(before.SequenceEqual(File.ReadAllBytes(shot.Path)), "file ảnh gốc không đổi");

        // Xoay trái hai lần thành ngược 90°; hoàn tác về lại
        editor.RotateLeftCommand.Execute(null);
        editor.RotateLeftCommand.Execute(null);
        Equal(270, shot.State.Rotation);
        Equal((h, w), (editor.Image!.Width, editor.Image.Height));
        editor.Undo();
        editor.Undo();
        Equal(90, shot.State.Rotation);
        editor.Undo();
        Equal((0, w, h), (shot.State.Rotation, editor.Image!.Width, editor.Image.Height));
        Equal((10.0, 10.0, 60.0, 40.0), (shot.State.Marks[0].X1, shot.State.Marks[0].Y1, shot.State.Marks[0].X2, shot.State.Marks[0].Y2));
        editor.Redo();
        Equal((90, h), (shot.State.Rotation, editor.Image!.Width));

        // Mở lại ứng dụng: vẫn xoay; Excel, sao chép dùng ảnh đã xoay
        model.Flush();
        var again = Open().Queue.Items.Single(s => s.Path == shot.Path);
        Equal((90, h, w), (again.State.Rotation, again.LoadFull()!.Width, again.LoadFull()!.Height));

        // Cắt rồi xoay: khung cắt xoay theo
        editor.Tool = Tool.Crop;
        Drag(editor, Tool.Crop, 5, 6, 55, 46);
        editor.ConfirmCrop();
        var crop = shot.State.Crop!.Value;
        editor.Tool = Tool.Pick;
        editor.RotateRightCommand.Execute(null);
        var turned = shot.State.Crop!.Value;
        Equal((180, w - crop.Bottom, crop.X, crop.Height, crop.Width), (shot.State.Rotation, turned.X, turned.Y, turned.Width, turned.Height));
    }

    private static void RotateVideo()
    {
        var (model, video) = WithTestVideo();
        var shot = video.Shot;
        Equal((320, 180), video.FrameSize);
        video.Position = TimeSpan.FromSeconds(1);
        video.OpenFrame();
        Drag(video.FrameEditor, Tool.Rect, 20, 100, 80, 160);
        var note = video.Edit.AllNotes.Single();
        video.Rotate(90);
        Equal((90, 180, 320), (video.Edit.Rotation, video.FrameSize.Width, video.FrameSize.Height));
        var moved = video.Edit.AllNotes.Single().Mark;
        Equal((180 - 160.0, 20.0, 180 - 100.0, 80.0), (moved.X1, moved.Y1, moved.X2, moved.Y2));
        True(video.IsDirty && shot.HasVideoDraft, "xoay là chỗ sửa chưa lưu");
        // Khung vẽ lúc dừng cũng theo chiều mới
        video.OpenFrame();
        Equal((180, 320), (video.FrameEditor.Image!.Width, video.FrameEditor.Image.Height));

        True(video.SaveAsync().GetAwaiter().GetResult(), "lưu được");
        var (width, height, frames) = ReadAll(shot.VideoPath, 170, 160);
        Equal((180, 320), (width, height));
        True(Near(frames[0].Color, (250, 250, 250)), $"dải trắng phía trên của video gốc nằm bên phải: {frames[0].Color}");
        True(Near(ReadAll(shot.VideoPath, 10, 160).Frames[0].Color, SecondColor(0)), "phần màu nằm bên trái");
        Equal(90, VideoEditor.Load(shot.VideoPath).Rotation);

        // Hoàn tác xoay (bản nháp mới): về lại 320x180, chú thích về chỗ cũ
        video.Undo();
        Equal((0, 320, 180), (video.Edit.Rotation, video.FrameSize.Width, video.FrameSize.Height));
        Equal(note.Mark, video.Edit.AllNotes.Single().Mark);
    }

    private static void CleanupAll()
    {
        var temp = Path.Combine(_root, "temp-don");
        LocalCleanup.TempRoot = temp;
        try
        {
            var model = Open();
            model.RemovePath = p => { if (Directory.Exists(p)) Directory.Delete(p, true); else File.Delete(p); };
            // Kho media: 2 ảnh; báo cáo: 1 mục đang có, 1 mục đã xoá; file tạm của tool
            model.AddShot(Fake().Image);
            model.AddShot(Fake().Image);
            NewDraft(model);
            model.Selected!.Title = "Giữ lại";
            NewDraft(model);
            model.RemoveCommand.Execute(null);
            var frames = Path.Combine(temp, "FEV_BugReport_frames", "abc");
            Directory.CreateDirectory(frames);
            File.WriteAllBytes(Path.Combine(frames, "frame.png"), new byte[2048]);
            Directory.CreateDirectory(Path.Combine(temp, "FEV_BugReport_video"));
            File.WriteAllBytes(Path.Combine(temp, "FEV_BugReport_video", "quay-do.mp4"), new byte[4096]);
            File.WriteAllBytes(Path.Combine(model.Settings.ReportPath, "bugs", "x.tmp"), new byte[10]);
            Directory.CreateDirectory(SharedRoot);
            File.WriteAllText(Path.Combine(SharedRoot, "khong-dung.txt"), "x");
            var queueCount = model.Queue.Items.Count;

            // Bấm Huỷ: không xoá gì
            IReadOnlyList<CleanupGroup>? shown = null;
            model.AskCleanup = groups => { shown = groups; return null; };
            model.CleanUpCommand.Execute(null);
            Equal(queueCount, model.Queue.Items.Count);
            Equal("Tất cả ảnh, video trong Kho media|File tạm khi sửa ảnh, video ở Kho media|File tạm của báo cáo đã lưu", string.Join("|", shown!.Select(g => g.Title)));
            True(shown![0].Detail.StartsWith($"{queueCount} mục ({queueCount} ảnh)") && shown[1].Bytes >= 6144 && shown[2].Paths.Count >= 2, $"{shown[0].Detail} · {shown[1].Bytes} · {shown[2].Paths.Count}");

            // Chỉ dọn file tạm: Kho media giữ nguyên
            model.AskCleanup = _ => [CleanupKind.EditTemp];
            model.CleanUpCommand.Execute(null);
            True(model.Queue.Items.Count == queueCount && !File.Exists(Path.Combine(frames, "frame.png")) && Directory.GetFileSystemEntries(Path.Combine(temp, "FEV_BugReport_video")).Length == 0, model.Notice);
            True(model.Notice.StartsWith("Đã dọn ") && model.Notice.Contains(": file tạm"), model.Notice);

            // Dọn tất cả
            model.AskCleanup = groups => [.. groups.Select(g => g.Kind)];
            model.CleanUpCommand.Execute(null);
            True(model.Queue.Items.Count == 0 && Directory.GetFileSystemEntries(model.Settings.QueuePath).Length == 0, $"Kho media trống: {model.Notice}");
            True(!Directory.Exists(Path.Combine(model.Settings.ReportPath, "deleted")) && !File.Exists(Path.Combine(model.Settings.ReportPath, "bugs", "x.tmp")), "mục đã xoá, file sót của báo cáo đã dọn");
            True(model.Bugs.Count == 1 && model.Bugs[0].Title == "Giữ lại" && Directory.Exists(Path.Combine(model.Settings.ReportPath, "bugs", model.Bugs[0].Id)), "mục đang có giữ nguyên");
            True(File.Exists(Path.Combine(SharedRoot, "khong-dung.txt")), "không đụng thư mục dùng chung");
            True(model.Notice.Contains($"{queueCount} mục trong Kho media, file tạm"), model.Notice);
            Equal("203 MB", LocalCleanup.SizeText(203L << 20));
        }
        finally
        {
            LocalCleanup.TempRoot = Path.GetTempPath();
        }
    }
}
