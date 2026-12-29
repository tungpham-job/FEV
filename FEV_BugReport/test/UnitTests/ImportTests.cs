using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fev.BugReport.Services;

internal static partial class Program
{
    private static readonly (string Name, Action Run)[] ImportTests =
    [
        ("Nhận file: lọc ảnh, video MP4, thư mục lấy file ngay trong đó, thứ tự tên như Explorer", ImportCollect),
        ("Kéo thả vào Kho media: chép ảnh các định dạng và video, tiêu đề là tên file, file gốc giữ nguyên, mở file đầu", ImportFiles),
        ("Kéo thả: file hỏng, file không hỗ trợ bị bỏ qua và báo tên; không có file nào thì không đổi gì", ImportProblems),
        ("Nút Thêm từ file…: chọn file rồi thêm như kéo thả; bấm Huỷ thì không làm gì", ImportFromDialog),
        ("Kéo thả WEBP; MOV, AVI đổi sang MP4 (đúng độ dài, hình); HEIC, WMV, MKV không đọc được thì báo kèm gợi ý", ImportMoreFormats),
    ];

    /// <summary>Ảnh WEBP 1x1 điểm ảnh (lossless), mẫu nhỏ nhất hay dùng để thử trình duyệt đọc WEBP.</summary>
    private const string TinyWebp = "UklGRhoAAABXRUJQVlA4TA0AAAAvAAAAEAcQERGIiP4HAA==";

    /// <summary>Video AVI không nén (RGB 24 bit) 160x120, 15 khung/giây; mỗi giây một màu như video thử MP4.</summary>
    private static string WriteAvi(string name, double seconds)
    {
        Directory.CreateDirectory(ImportFolder);
        const int w = 160, h = 120, fps = 15;
        var frames = (int)(seconds * fps);
        var frameBytes = w * h * 3;
        var path = Path.Combine(ImportFolder, name);
        using var s = new BinaryWriter(File.Create(path));
        void Tag(string t) => s.Write(System.Text.Encoding.ASCII.GetBytes(t));
        var moviSize = 4 + frames * (8 + frameBytes);
        var hdrlSize = 4 + (8 + 56) + (8 + 4 + (8 + 56) + (8 + 40));
        Tag("RIFF"); s.Write(4 + (8 + hdrlSize) + (8 + moviSize) + (8 + frames * 16)); Tag("AVI ");
        Tag("LIST"); s.Write(hdrlSize); Tag("hdrl");
        Tag("avih"); s.Write(56); s.Write(1_000_000 / fps); s.Write(frameBytes * fps); s.Write(0); s.Write(0x10); s.Write(frames); s.Write(0); s.Write(1); s.Write(frameBytes); s.Write(w); s.Write(h); s.Write(0); s.Write(0); s.Write(0); s.Write(0);
        Tag("LIST"); s.Write(4 + (8 + 56) + (8 + 40)); Tag("strl");
        Tag("strh"); s.Write(56); Tag("vids"); Tag("DIB "); s.Write(0); s.Write((short)0); s.Write((short)0); s.Write(0); s.Write(1); s.Write(fps); s.Write(0); s.Write(frames); s.Write(frameBytes); s.Write(-1); s.Write(0); s.Write((short)0); s.Write((short)0); s.Write((short)w); s.Write((short)h);
        Tag("strf"); s.Write(40); s.Write(40); s.Write(w); s.Write(h); s.Write((short)1); s.Write((short)24); s.Write(0); s.Write(frameBytes); s.Write(0); s.Write(0); s.Write(0); s.Write(0);
        Tag("LIST"); s.Write(moviSize); Tag("movi");
        var pixels = new byte[frameBytes];
        for (var i = 0; i < frames; i++)
        {
            var (b, g, r) = SecondColor(i / fps);
            for (var p = 0; p < frameBytes; p += 3) { pixels[p] = b; pixels[p + 1] = g; pixels[p + 2] = r; }
            Tag("00db"); s.Write(frameBytes); s.Write(pixels);
        }
        Tag("idx1"); s.Write(frames * 16);
        for (var i = 0; i < frames; i++) { Tag("00db"); s.Write(0x10); s.Write(4 + i * (8 + frameBytes)); s.Write(frameBytes); }
        return path;
    }

    private static void ImportMoreFormats()
    {
        var model = Open();
        model.RunVideoWork = work => Task.FromResult(work());
        Directory.CreateDirectory(ImportFolder);
        var webp = Path.Combine(ImportFolder, "anh-web.webp");
        File.WriteAllBytes(webp, Convert.FromBase64String(TinyWebp));
        var mov = Path.Combine(ImportFolder, "dien-thoai.mov");
        File.Copy(MakeVideo("lam-mov", 320, 180, 3), mov, true);
        var avi = WriteAvi("cu.avi", 2);
        var originals = new[] { webp, mov, avi }.ToDictionary(f => f, File.ReadAllBytes);
        var count = model.Queue.Items.Count;

        model.ImportFilesAsync([webp, mov, avi]).GetAwaiter().GetResult();
        True(model.Notice == "Đã thêm 1 ảnh, 2 video vào Kho media", model.Notice);
        var added = model.Queue.Items.Skip(count).ToDictionary(s => s.Title);
        var image = added["anh-web"].LoadFull()!;
        Equal((1, 1), (image.Bitmap.PixelWidth, image.Bitmap.PixelHeight));
        foreach (var (title, seconds, size) in new[] { ("dien-thoai", 3.0, (320, 180)), ("cu", 2.0, (160, 120)) })
        {
            var shot = added[title];
            True(shot.IsVideo && shot.VideoPath.EndsWith(".mp4") && Math.Abs(shot.VideoSeconds - seconds) < 0.2, $"{title}: {shot.VideoSeconds}");
            var (w, h, frames) = ReadAll(shot.VideoPath);
            True((w, h) == size && Math.Abs(frames.Count / 15.0 - seconds) < 0.2, $"{title}: {w}x{h}, {frames.Count} khung");
            True(Near(frames[0].Color, SecondColor(0)) && Near(frames[^1].Color, SecondColor((int)seconds - 1)), $"{title}: đúng màu đầu, cuối");
        }
        True(originals.All(p => File.ReadAllBytes(p.Key).SequenceEqual(p.Value)), "file gốc giữ nguyên");
        var temp = Path.Combine(Path.GetTempPath(), "FEV_BugReport_import");
        True(!Directory.Exists(temp) || Directory.GetFiles(temp).Length == 0, "không để lại file đổi tạm");

        // HEIC hỏng (hoặc máy thiếu bộ giải mã): báo kèm gợi ý cài HEVC Video Extensions
        var heic = Path.Combine(ImportFolder, "iphone.heic");
        File.WriteAllBytes(heic, [0, 0, 0, 24, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'h', (byte)'e', (byte)'i', (byte)'c']);
        model.ImportFilesAsync([heic]).GetAwaiter().GetResult();
        True(model.Notice == "Chưa thêm được file nào. Không đọc được iphone.heic (ảnh HEIC cần cài HEVC Video Extensions từ Microsoft Store, hoặc đổi ảnh sang JPG)", model.Notice);
        // WMV, MKV không đọc được: báo có thể thiếu bộ giải mã
        var wmv = Path.Combine(ImportFolder, "hong.wmv");
        var mkv = Path.Combine(ImportFolder, "hong.mkv");
        File.WriteAllBytes(wmv, [1, 2, 3, 4, 5, 6, 7, 8]);
        File.WriteAllBytes(mkv, [0x1A, 0x45, 0xDF, 0xA3, 0, 0, 0, 0]);
        model.ImportFilesAsync([wmv, mkv]).GetAwaiter().GetResult();
        True(model.Notice == "Chưa thêm được file nào. Không đọc được hong.mkv, hong.wmv (máy có thể thiếu bộ giải mã cho video này)", model.Notice);
        Equal(count + 3, model.Queue.Items.Count);
        True(!Directory.Exists(temp) || Directory.GetFiles(temp).Length == 0, "lỗi cũng không để lại file đổi tạm");
    }

    private static string ImportFolder => Path.Combine(_root, "nhap");

    /// <summary>Ghi ảnh mẫu (120x80, màu theo số) ra file với bộ mã hoá theo đuôi file.</summary>
    private static string WriteImage(string name, byte shade = 90)
    {
        Directory.CreateDirectory(ImportFolder);
        var path = Path.Combine(ImportFolder, name);
        var pixels = new byte[120 * 80 * 4];
        for (var i = 0; i < pixels.Length; i += 4) { pixels[i] = shade; pixels[i + 1] = 40; pixels[i + 2] = 200; pixels[i + 3] = 255; }
        var image = BitmapSource.Create(120, 80, 72, 72, PixelFormats.Bgra32, null, pixels, 120 * 4);
        BitmapEncoder encoder = Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => new JpegBitmapEncoder(),
            ".bmp" => new BmpBitmapEncoder(),
            ".gif" => new GifBitmapEncoder(),
            ".tif" or ".tiff" => new TiffBitmapEncoder(),
            _ => new PngBitmapEncoder(),
        };
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }

    private static void ImportCollect()
    {
        var a = WriteImage("Ảnh 10.png");
        var b = WriteImage("Ảnh 2.jpg");
        var pdf = Path.Combine(ImportFolder, "bao-cao.pdf");
        File.WriteAllText(pdf, "%PDF");
        var sub = Path.Combine(ImportFolder, "con");
        Directory.CreateDirectory(sub);
        File.Copy(a, Path.Combine(sub, "trong-thu-muc-con.png"));
        var hidden = WriteImage("an.png");
        File.SetAttributes(hidden, FileAttributes.Hidden);

        var files = MediaImport.Collect([a, b, pdf, a], out var skipped);
        Equal("Ảnh 2.jpg,Ảnh 10.png", string.Join(",", files.Select(Path.GetFileName)));
        Equal("bao-cao.pdf", string.Join(",", skipped));
        // Thả cả thư mục: lấy ảnh nằm ngay trong đó, bỏ thư mục con, file ẩn và file không hỗ trợ (không báo)
        files = MediaImport.Collect([ImportFolder], out skipped);
        Equal("Ảnh 2.jpg,Ảnh 10.png", string.Join(",", files.Select(Path.GetFileName)));
        Equal(0, skipped.Count);
        True(MediaImport.IsVideo("A.MP4") && MediaImport.IsImage("x.JPEG") && MediaImport.IsImage("x.WEBP") && MediaImport.IsVideo("x.Mkv") && !MediaImport.IsImage("x.svg") && !MediaImport.IsVideo("x.flv"), "đuôi file không phân biệt hoa thường");
    }

    private static void ImportFiles()
    {
        var model = Open();
        NewDraft(model);
        model.ShowListCommand.Execute(null);
        var before = model.Queue.Items.Count;
        var png = WriteImage("loi-tong-tien.png");
        var jpg = WriteImage("man-hinh 2.jpg", 120);
        var gif = WriteImage("hoat-hinh.gif");
        var bmp = WriteImage("cu.bmp");
        var tif = WriteImage("quet.tiff");
        var video = MakeVideo("nhap-video", 320, 180, 3);
        var originals = new[] { png, jpg, gif, bmp, tif, video }.ToDictionary(f => f, File.ReadAllBytes);

        model.ImportFilesAsync([png, jpg, gif, bmp, tif, video]).GetAwaiter().GetResult();
        True(model.IsQueue && !model.IsImporting, "thả ở tab khác thì chuyển sang Kho media");
        var added = model.Queue.Items.Skip(before).ToList();
        Equal("cu,hoat-hinh,loi-tong-tien,man-hinh 2,nhap-video,quet", string.Join(",", added.Select(s => s.Title)));
        True(model.Queue.Selected == added[0], "mở file đầu tiên");
        Equal("Đã thêm 5 ảnh, 1 video vào Kho media", model.Notice);
        var shot = added.Single(s => s.Title == "nhap-video");
        True(shot.IsVideo && Math.Abs(shot.VideoSeconds - 3) < 0.2 && File.Exists(shot.VideoPath), $"video {shot.VideoSeconds}");
        var image = added.Single(s => s.Title == "man-hinh 2").LoadFull()!;
        Equal((120, 80), (image.Bitmap.PixelWidth, image.Bitmap.PixelHeight));
        True(originals.All(p => File.Exists(p.Key) && File.ReadAllBytes(p.Key).SequenceEqual(p.Value)), "file gốc giữ nguyên");
        True(added.All(s => Path.GetDirectoryName(s.Path) == model.Settings.QueuePath), "chép vào Kho media");

        // Sửa được như ảnh chụp, tiêu đề được lưu, mở lại ứng dụng vẫn còn
        model.Queue.Selected = added[2];
        Drag(model.Queue.Editor, Fev.BugReport.Editing.Tool.Mask, 10, 10, 60, 40);
        model.Flush();
        var again = Open();
        var reopened = again.Queue.Items.Single(s => s.Path == added[2].Path);
        True(reopened.Title == "loi-tong-tien" && reopened.State.Marks.Count() == 1, "tiêu đề và vùng che được lưu");
    }

    private static void ImportProblems()
    {
        var model = Open();
        var good = WriteImage("tot.png");
        var broken = Path.Combine(ImportFolder, "hong.png");
        File.WriteAllText(broken, "không phải ảnh");
        var brokenVideo = Path.Combine(ImportFolder, "hong.mp4");
        File.WriteAllBytes(brokenVideo, [1, 2, 3, 4]);
        var pdf = Path.Combine(ImportFolder, "bao-cao.pdf");
        File.WriteAllText(pdf, "%PDF");
        var count = model.Queue.Items.Count;

        model.ImportFilesAsync([good, broken, brokenVideo, pdf]).GetAwaiter().GetResult();
        Equal(count + 1, model.Queue.Items.Count);
        Equal("Đã thêm 1 ảnh vào Kho media. Không đọc được hong.mp4, hong.png. Bỏ qua 1 file không hỗ trợ: bao-cao.pdf", model.Notice);
        True(!Directory.GetFiles(model.Settings.QueuePath).Any(f => f.EndsWith(".tmp") || f.EndsWith(".tmpv")), "không để lại file tạm");

        model.ImportFilesAsync([pdf]).GetAwaiter().GetResult();
        True(model.Queue.Items.Count == count + 1 && model.Notice.StartsWith("Không thêm được: chỉ nhận ảnh"), model.Notice);
        model.ImportFilesAsync([broken]).GetAwaiter().GetResult();
        True(model.Queue.Items.Count == count + 1 && model.Notice == "Chưa thêm được file nào. Không đọc được hong.png", model.Notice);
    }

    private static void ImportFromDialog()
    {
        var model = Open();
        var count = model.Queue.Items.Count;
        model.AskFiles = () => null;
        model.AddFromFilesAsync().GetAwaiter().GetResult();
        Equal(count, model.Queue.Items.Count);
        var file = WriteImage("chon.jpg");
        model.AskFiles = () => [file];
        model.AddFromFilesAsync().GetAwaiter().GetResult();
        True(model.Queue.Items.Count == count + 1 && model.Queue.Selected!.Title == "chon" && model.Notice == "Đã thêm 1 ảnh vào Kho media", model.Notice);
    }
}
