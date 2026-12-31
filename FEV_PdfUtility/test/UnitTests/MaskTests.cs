using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media.Imaging;
using Fev.PdfUtility.Models;
using Fev.PdfUtility.Services;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

/// <summary>Bài thử của chức năng Che: xoá chữ, tô nền, lấy nền bên cạnh, màu phẳng và hộp thoại.</summary>
internal static partial class Program
{
    /// <summary>Chỗ in số trang trên trang A4 dọc của <see cref="MakeNumbered"/> (trang như khi xem, point).</summary>
    private static Rect NumberArea => new(A4P.Width - 110, A4P.Height - 44, 80, 26);

    /// <summary>
    /// File 4 trang A4 dọc: tiêu đề, khung, chân trang nền chuyển màu có đường kẻ, chữ "FEV" bên trái và số trang "n / 4" bên phải.
    /// </summary>
    private static string MakeNumbered(string name)
    {
        var path = Path.Combine(_root, name);
        using var doc = new PdfDocument();
        for (var i = 1; i <= 4; i++)
        {
            var page = doc.AddPage();
            page.MediaBox = new PdfRectangle(new XRect(0, 0, A4P.Width, A4P.Height));
            using var g = XGraphics.FromPdfPage(page);
            g.DrawString($"Report page title {i}", new XFont("Arial", 26), XBrushes.Navy, 40, 80);
            g.DrawRectangle(new XPen(XColors.Green, 2), 40, 120, 400, 300);
            var band = new XRect(0, A4P.Height - 60, A4P.Width, 60);
            g.DrawRectangle(new XLinearGradientBrush(band, XColor.FromArgb(255, 200, 220, 255), XColor.FromArgb(255, 255, 215, 180), XLinearGradientMode.Horizontal), band);
            g.DrawLine(new XPen(XColors.Red, 1), 0, A4P.Height - 60, A4P.Width, A4P.Height - 60);
            g.DrawString("FEV", new XFont("Arial", 14), XBrushes.Black, 40, A4P.Height - 26);
            g.DrawString($"{i} / 4", new XFont("Arial", 14), XBrushes.Black, new XRect(NumberArea.X, NumberArea.Y, NumberArea.Width, NumberArea.Height), XStringFormats.Center);
        }
        doc.Save(path);
        return path;
    }

    /// <summary>File mà mỗi trang chỉ là một ảnh (như bản scan), chụp từ <paramref name="source"/>.</summary>
    private static string MakeScan(string source, string name, bool hiddenText = false)
    {
        var reader = new PdfSource();
        var sizes = Wait(reader.OpenAsync(source));
        var path = Path.Combine(_root, name);
        using var doc = new PdfDocument();
        for (var i = 0; i < sizes.Count; i++)
        {
            var png = Path.Combine(_root, $"{name}_{i}.png");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(Wait(reader.RenderAsync(source, i, 1500))!));
            using (var file = File.Create(png)) encoder.Save(file);
            var page = doc.AddPage();
            page.MediaBox = new PdfRectangle(new XRect(0, 0, sizes[i].Width, sizes[i].Height));
            using var g = XGraphics.FromPdfPage(page);
            // Như bản scan đã nhận dạng chữ: có lớp chữ thật nằm khuất dưới ảnh
            if (hiddenText) g.DrawString($"{i + 1} / 4", new XFont("Arial", 14), XBrushes.Black, new XRect(NumberArea.X, NumberArea.Y, NumberArea.Width, NumberArea.Height), XStringFormats.Center);
            using var image = XImage.FromFile(png);
            g.DrawImage(image, 0, 0, sizes[i].Width, sizes[i].Height);
        }
        doc.Save(path);
        return path;
    }

    /// <summary>Chờ xong, dù đang có vòng lặp giao diện (chế độ ui) hay không.</summary>
    private static T Wait<T>(Task<T> task)
    {
        if (SynchronizationContext.Current is not null)
            for (var i = 0; i < 1500 && !task.IsCompleted; i++) Pump(0.02);
        return task.GetAwaiter().GetResult();
    }

    /// <summary>Ảnh BGR của một trang, đọc màu theo point.</summary>
    private sealed class Shot
    {
        private readonly byte[] _data;
        private readonly double _scale;
        public int Width { get; }
        public int Height { get; }

        public Shot(BitmapSource image, double pageWidth)
        {
            var bgr = new FormatConvertedBitmap(image, System.Windows.Media.PixelFormats.Bgr24, null, 0);
            Width = bgr.PixelWidth;
            Height = bgr.PixelHeight;
            _data = new byte[Width * 3 * Height];
            bgr.CopyPixels(_data, Width * 3, 0);
            _scale = Width / pageWidth;
        }

        public static Shot Of(string path, int index, int width = 900)
        {
            var reader = new PdfSource();
            var size = Wait(reader.OpenAsync(path))[index];
            return new Shot(Wait(reader.RenderAsync(path, index, width)) ?? throw new Exception("không vẽ được"), size.Width);
        }

        public (int R, int G, int B) At(double x, double y)
        {
            var k = (Math.Clamp((int)(y * _scale), 0, Height - 1) * Width + Math.Clamp((int)(x * _scale), 0, Width - 1)) * 3;
            return (_data[k + 2], _data[k + 1], _data[k]);
        }

        /// <summary>Số điểm tối (nét chữ đen) trong vùng.</summary>
        public int Dark(Rect area)
        {
            var count = 0;
            for (var y = area.Top; y < area.Bottom; y += 1 / _scale)
                for (var x = area.Left; x < area.Right; x += 1 / _scale)
                    if (At(x, y) is var c && c.R + c.G + c.B < 240) count++;
            return count;
        }

        /// <summary>Độ lệch màu lớn nhất với <paramref name="other"/>, tính các điểm nằm trong / ngoài vùng.</summary>
        public int MaxDiff(Shot other, Rect area, bool inside)
        {
            var max = 0;
            for (var y = 0; y < Height; y++)
                for (var x = 0; x < Width; x++)
                {
                    if (area.Contains(new Point((x + 0.5) / _scale, (y + 0.5) / _scale)) != inside) continue;
                    var k = (y * Width + x) * 3;
                    for (var c = 0; c < 3; c++) max = Math.Max(max, Math.Abs(_data[k + c] - other._data[k + c]));
                }
            return max;
        }
    }

    private static PageMask Mask(Rect area, MaskMethod method, MaskSide side = MaskSide.Left, string color = "#00FF00", int group = 1) =>
        new(group, area, method, PageMask.Beside(area.Size, side), color, MaskScope.All);

    private static string SaveMasked(PdfSource reader, string name, params PageState[] states)
    {
        var pages = Wait(MaskWork.WithImagesAsync(reader, states.Select(s => new ExportPage(s, null)).ToList(), null, default));
        var target = Path.Combine(_root, name);
        PdfExport.Save(pages, target, false);
        return target;
    }

    private static void MaskMethods()
    {
        var source = MakeNumbered("so.pdf");
        var reader = new PdfSource();
        var size = Wait(reader.OpenAsync(source))[0];
        var plain = new PageState(1, source, 1, size, 0, null);
        var before = Shot.Of(source, 1);
        Check(before.Dark(NumberArea) > 20, "file thử phải có số trang");
        var around = Rect.Inflate(NumberArea, 1.5, 1.5);

        // Xoá chữ: số mất hẳn khỏi nội dung, chữ bên cạnh còn, nền chuyển màu và đường kẻ không đổi
        var erased = SaveMasked(reader, "xoa.pdf", plain with { Masks = [Mask(NumberArea, MaskMethod.EraseText)] });
        using (var doc = Load(erased))
        {
            Check(PdfExport.CountTextAt(doc, 0, size, NumberArea) == 0, $"số trang vẫn còn trong nội dung: {PdfExport.CountTextAt(doc, 0, size, NumberArea)}");
            Check(PdfExport.CountTextAt(doc, 0, size, new Rect(30, A4P.Height - 44, 60, 26)) > 0, "chữ FEV bên cạnh bị mất");
            Check(PdfExport.CountTextAt(doc, 0, size, new Rect(30, 50, 400, 40)) > 0, "tiêu đề bị mất");
        }
        var after = Shot.Of(erased, 0);
        Check(after.Dark(NumberArea) == 0, "số trang vẫn còn thấy");
        Check(after.MaxDiff(before, around, inside: false) <= 2, $"xoá chữ làm đổi hình ngoài vùng: {after.MaxDiff(before, around, false)}");
        var (left, middle) = (after.At(NumberArea.X - 3, NumberArea.Y + 13), after.At(NumberArea.X + 40, NumberArea.Y + 13));
        Check(Math.Abs(left.R - middle.R) < 12 && Math.Abs(left.B - middle.B) < 12, $"nền dưới số phải còn: {left} / {middle}");

        // Tô theo nền / lấy nền bên cạnh: không còn nét chữ, màu gần như nền, ngoài vùng không đổi
        foreach (var method in new[] { MaskMethod.FillAround, MaskMethod.CopyNearby })
        {
            var file = SaveMasked(reader, $"{method}.pdf", plain with { Masks = [Mask(NumberArea, method)] });
            var shot = Shot.Of(file, 0);
            Check(shot.Dark(NumberArea) == 0, $"{method}: số vẫn còn thấy");
            var diff = shot.MaxDiff(after, NumberArea, inside: true);
            Check(diff < 45, $"{method}: khác nền thật {diff}");
            Check(shot.MaxDiff(before, around, inside: false) <= 2, $"{method}: đổi hình ngoài vùng");
        }

        // Màu phẳng, chồng thứ tự: vùng sau đè lên vùng trước
        var color = Shot.Of(SaveMasked(reader, "mau.pdf", plain with { Masks = [Mask(NumberArea, MaskMethod.Color), Mask(new Rect(NumberArea.X, NumberArea.Y, 20, 26), MaskMethod.Color, color: "#FF00FF", group: 2)] }), 0);
        Check(color.At(NumberArea.X + 50, NumberArea.Y + 13) == (0, 255, 0) && color.At(NumberArea.X + 10, NumberArea.Y + 13) == (255, 0, 255), "màu phẳng sai màu hoặc sai thứ tự");
        Check(color.MaxDiff(before, around, inside: false) <= 2, "màu phẳng đổi hình ngoài vùng");

        // Thiếu nền thì phải báo lỗi, không được lưu ra file còn số cũ
        var refused = false;
        try { PdfExport.Save([new ExportPage(plain with { Masks = [Mask(NumberArea, MaskMethod.FillAround)] }, null)], Path.Combine(_root, "loi.pdf"), false); }
        catch (InvalidDataException) { refused = true; }
        Check(refused && !File.Exists(Path.Combine(_root, "loi.pdf")), "thiếu nền mà vẫn lưu");
    }

    /// <summary>Trang có /Rotate, xoay thêm, đổi khổ, vùng in: vùng che vẫn bám đúng chỗ trên nội dung.</summary>
    private static void MaskFollowsPage()
    {
        var source = MakeNumbered("so.pdf");
        var turned = Path.Combine(_root, "xoay.pdf");
        using (var doc = PdfSharp.Pdf.IO.PdfReader.Open(source, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Modify))
        {
            foreach (var page in doc.Pages) page.Elements.SetInteger("/Rotate", 90);
            doc.Save(turned);
        }
        foreach (var path in new[] { source, turned })
        {
            var reader = new PdfSource();
            var size = Wait(reader.OpenAsync(path))[0];
            // Trang /Rotate 90: góc trên-trái của trang gốc về góc trên-phải
            var area = path == source ? NumberArea : new Rect(A4P.Height - NumberArea.Bottom, NumberArea.X, NumberArea.Height, NumberArea.Width);
            Check(Shot.Of(path, 0).Dark(area) > 20, "chỗ của số trang trên trang nguồn");
            foreach (var rotation in new[] { 0, 90, 180, 270 })
            {
                foreach (var crop in new CropSpec?[] { null, new(new Rect(size), CropSpec.Full, Paper.A3Landscape), new(new Rect(size.Width / 2, size.Height / 2, size.Width / 2, size.Height / 2), "Tự chọn", null) })
                {
                    var state = new PageState(1, path, 0, size, rotation, crop);
                    var layout = PageLayout.Of(state);
                    var final = MaskGeometry.ToFinal(layout, area);
                    var back = MaskGeometry.ToSource(layout, final);
                    Check(Math.Abs(back.X - area.X) < 0.01 && Math.Abs(back.Y - area.Y) < 0.01 && Math.Abs(back.Width - area.Width) < 0.01, "đổi toạ độ đi về phải khớp");
                    var offset = new Vector(-31, 7);
                    Check((MaskGeometry.MapOffset(layout, MaskGeometry.MapOffset(layout, offset, true), false) - offset).Length < 0.01, "đổi độ dời đi về phải khớp");
                    if (!new Rect(layout.Final).IntersectsWith(final)) continue;
                    foreach (var method in Enum.GetValues<MaskMethod>())
                    {
                        // Lấy nền phía không có chữ, không ra ngoài trang: phía chữ FEV (bên trái trên trang đọc được)
                        var side = path == source ? MaskSide.Left : MaskSide.Up;
                        var shot = Shot.Of(SaveMasked(reader, "o.pdf", state with { Masks = [Mask(area, method, side)] }), 0, 700);
                        var what = $"{method}, xoay {rotation}, {crop?.Name ?? "không vùng in"}, {Path.GetFileName(path)}";
                        var seen = Rect.Intersect(final, new Rect(layout.Final));
                        Check(shot.Dark(seen) == 0, $"{what}: số vẫn còn thấy");
                        if (method != MaskMethod.Color) continue;
                        Check(shot.At(final.X + final.Width / 2, final.Y + final.Height / 2) == (0, 255, 0), $"{what}: màu không nằm đúng chỗ");
                    }
                }
            }
        }
        // Trang khác khổ: giữ khoảng cách tới góc gần nhất
        var moved = MaskGeometry.Anchor(NumberArea, A4P, A3L);
        Near(A3L.Width - moved.Right, A4P.Width - NumberArea.Right, "cách mép phải");
        Near(A3L.Height - moved.Bottom, A4P.Height - NumberArea.Bottom, "cách mép dưới");
        Check(PageNumbers.Format([6, 1, 2, 3, 8, 9]) == "1-3, 6, 8-9" && PageNumbers.Format([]) == "", PageNumbers.Format([6, 1, 2, 3, 8, 9]));
    }

    private static void MaskPreview()
    {
        var source = MakeNumbered("so.pdf");
        var reader = new PdfSource();
        var size = Wait(reader.OpenAsync(source))[0];
        var render = new PageRender(reader);
        var state = new PageState(1, source, 2, size, 0, null, [Mask(NumberArea, MaskMethod.EraseText)]);
        // Vẽ nhiều lần từ cùng một phiên, xen các trang: lần nào cũng đúng trang và đã xoá số
        foreach (var index in new[] { 2, 0, 2, 3, 0 })
        {
            var shot = new Shot(Wait(render.SourceAsync(state with { SourceIndex = index }, 900))!, size.Width);
            Check(shot.Dark(NumberArea) == 0, $"xem trước trang {index + 1}: số vẫn còn");
            Check(shot.MaxDiff(Shot.Of(source, index), Rect.Inflate(NumberArea, 1.5, 1.5), inside: false) <= 2, $"xem trước trang {index + 1}: khác trang gốc ngoài vùng");
        }
        Check(Wait(render.CountTextAsync(state, NumberArea)) > 0, "phải đếm được chữ");
        Check(Wait(render.CountTextAsync(state, new Rect(300, 600, 80, 30))) == 0, "vùng trống phải là 0 chữ");
        var scan = MakeScan(source, "scan.pdf");
        Wait(reader.OpenAsync(scan));
        Check(Wait(render.CountTextAsync(state with { SourcePath = scan }, NumberArea)) <= 0, "trang ảnh không có chữ");
        var layered = MakeScan(source, "scan_ocr.pdf", hiddenText: true);
        Wait(reader.OpenAsync(layered));
        using (var doc = Load(layered)) Check(PdfExport.CountTextAt(doc, 0, size, NumberArea) > 0, "file thử phải có lớp chữ ẩn");
        Check(Wait(render.CountTextAsync(state with { SourcePath = layered }, NumberArea)) == 0, "chữ ẩn dưới ảnh: xoá không làm mất số đang thấy, phải báo không xoá được");
        Check(!Wait(render.HasCommentAsync(state, NumberArea)), "trang không có comment");
        var commented = MakeCommented();
        var big = Wait(reader.OpenAsync(commented))[0];
        var noted = new PageState(1, commented, 0, big, 0, null);
        Check(Wait(render.HasCommentAsync(noted, new Rect(700, big.Height - 440, 200, 40))), "phải thấy comment tô sáng");
        Check(!Wait(render.HasCommentAsync(noted, new Rect(950, 20, 40, 40))), "chỗ không có comment");
        // Ô bao của comment rộng hơn nét thấy được: tô sáng chỉ vẽ nửa trái, nét chéo bỏ trống hai góc
        Check(!Wait(render.HasCommentAsync(noted, new Rect(820, big.Height - 440, 60, 40))), "trong ô bao nhưng không có nét thì không tính là đè");
        Check(!Wait(render.HasCommentAsync(noted, new Rect(110, big.Height - 290, 40, 40))), "góc trống cạnh nét chéo");
        Check(Wait(render.HasCommentAsync(noted, new Rect(180, big.Height - 220, 40, 40))), "đè lên nét chéo");
        Check(Wait(render.HasCommentAsync(noted with { Rotation = 90, Crop = new CropSpec(new Rect(0, 0, 400, 400), "Tự chọn", null) }, new Rect(180, big.Height - 220, 40, 40))), "trang đã xoay và cắt vẫn dò trên trang nguồn");
        render.Clear();
    }

    /// <summary>Tham số "mask-file=đường dẫn": thử Che trên một file PDF thật (chỉ đọc file đó, kết quả ghi vào thư mục tạm).</summary>
    private static int MaskRealFile(string path)
    {
        _root = Path.Combine(Path.GetTempPath(), "FEV_PdfUtility_maskfile");
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
        Directory.CreateDirectory(_root);
        var reader = new PdfSource();
        var render = new PageRender(reader);
        var sizes = Wait(reader.OpenAsync(path));
        var states = sizes.Select((s, i) => new PageState(i + 1, path, i, s, 0, null)).ToList();
        // Góc dưới phải, chỗ thường có số trang
        var area = new Rect(sizes[0].Width * 0.7, sizes[0].Height * 0.9, sizes[0].Width * 0.3, sizes[0].Height * 0.1);
        Console.WriteLine($"{sizes.Count} trang, vùng thử {area}");
        var failed = 0;
        foreach (var method in Enum.GetValues<MaskMethod>())
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var saved = SaveMasked(reader, $"{method}.pdf", states.Select(s => s with { Masks = [Mask(area, method)] }).ToArray());
            var took = clock.ElapsedMilliseconds;
            var worst = 0;
            var left = 0;
            var had = 0;
            using (var doc = Load(saved))
                foreach (var i in new[] { 0, 1, sizes.Count / 2, sizes.Count - 1 }.Where(i => i < sizes.Count).Distinct())
                {
                    worst = Math.Max(worst, Shot.Of(saved, i).MaxDiff(Shot.Of(path, i), Rect.Inflate(area, 2, 2), inside: false));
                    had += Math.Max(0, Wait(render.CountTextAsync(states[i], area)));
                    left += Math.Max(0, PdfExport.CountTextAt(doc, i, sizes[i], area));
                }
            Console.WriteLine($"{method,-11} {took,5} ms · {new FileInfo(path).Length / 1024} → {new FileInfo(saved).Length / 1024} KB · lệch màu ngoài vùng {worst} · đoạn chữ trong vùng {had} → {left}");
            if (worst > 12 || method == MaskMethod.EraseText && left > 0) failed++;
            // Ảnh quanh vùng của trang cuối để xem bằng mắt: phép đếm chữ không cho biết số còn thấy hay không
            var near = Rect.Inflate(area, 60, 20);
            near.Intersect(new Rect(sizes[^1]));
            var output = new PdfSource();
            Wait(output.OpenAsync(saved));
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(Wait(output.RenderAreaAsync(saved, sizes.Count - 1, near, 5))!));
            using var file = File.Create(Path.Combine(_root, $"{method}.png"));
            encoder.Save(file);
        }
        Console.WriteLine(_root);
        return failed;
    }

    /// <summary>Tham số "comment-at=file|trang|x,y,rộng,cao (mm)": vùng có đè lên comment không, trên file thật (chỉ đọc).</summary>
    private static int CommentAtRealFile(string what)
    {
        var parts = what.Split((char)124);
        var mm = parts[2].Split((char)44).Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture) * Papers.Mm).ToArray();
        var reader = new PdfSource();
        var index = int.Parse(parts[1]) - 1;
        var size = Wait(reader.OpenAsync(parts[0]))[index];
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var on = Wait(new PageRender(reader).HasCommentAsync(new PageState(1, parts[0], index, size, 0, null), new Rect(mm[0], mm[1], mm[2], mm[3])));
        // Hình quanh vùng, để xem bằng mắt
        var area = new Rect(mm[0], mm[1], mm[2], mm[3]);
        var picture = new PngBitmapEncoder();
        picture.Frames.Add(BitmapFrame.Create(Wait(reader.RenderAreaAsync(parts[0], index, area, 5))!));
        using (var file = File.Create(Path.Combine(Path.GetTempPath(), "FEV_PdfUtility_comment_at.png"))) picture.Save(file);
        Console.WriteLine($"trang {parts[1]}, vùng {parts[2]} mm: {(on ? "đè lên comment" : "không đè")} · {clock.ElapsedMilliseconds} ms");
        return 0;
    }

    /// <summary>Tham số "ui-mask": hộp thoại Che trong cửa sổ thật, tài liệu ghép từ file chữ, file scan và một trang trắng.</summary>
    private static int UiMask()
    {
        _root = Path.Combine(Path.GetTempPath(), "FEV_PdfUtility_mask");
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
        Directory.CreateDirectory(_root);
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        var app = new Fev.PdfUtility.App();
        app.InitializeComponent();
        var source = MakeNumbered("Bao_cao.pdf");
        var scan = MakeScan(source, "Scan.pdf");
        var model = new Fev.PdfUtility.ViewModels.MainViewModel();
        var window = new Fev.PdfUtility.Views.MainWindow(model, [source, scan]);
        window.Show();
        void Until(Func<bool> done, string what)
        {
            for (var i = 0; i < 1500 && !done(); i++) Pump(0.02);
            Check(done(), "quá lâu: " + what);
        }
        Until(() => model.Pages.Count == 8 && model.Pages.All(p => p.Thumbnail is not null), "mở file");
        model.InsertBlankAfter(model.Pages[7]);
        Pump(0.3);
        // Từng bị: chèn trang trắng xong thì lưới chỉ còn dựng 2 ô
        var tiles = Find<System.Windows.Controls.ListBoxItem>(window.List).Count();
        Check(tiles == 9, $"chèn trang trắng xong lưới chỉ dựng {tiles} / 9 ô");
        window.List.SelectOnly([model.Pages[4], model.Pages[5], model.Pages[6]]);
        Pump(0.3);
        Snap(window, "0_main.png");
        UiCapture(window, model);

        Fev.PdfUtility.Views.MaskWindow Open(int page)
        {
            var opened = new Fev.PdfUtility.Views.MaskWindow(model, model.Pages[page]) { Owner = window };
            opened.Show();
            Until(() => !opened.IsWorking, "kiểm tra vùng");
            Pump(0.4);
            return opened;
        }
        void Click(System.Windows.Controls.Primitives.ButtonBase button)
        {
            if (button is System.Windows.Controls.RadioButton radio) radio.IsChecked = true;
            else button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Pump(0.1);
        }
        void Settle(Fev.PdfUtility.Views.MaskWindow w)
        {
            Until(() => !w.IsWorking, "kiểm tra vùng");
            Pump(0.4);
        }

        // Kéo chuột thêm vùng trên trang đang chọn → phạm vi là các trang đang chọn; bấm chỗ trống → bỏ chọn; bấm nhầm không tạo vùng
        var dialog = Open(4);
        Check(dialog.RegionCount == 0 && !dialog.ClearButton.IsEnabled && dialog.PageLabel.Text == "Trang 5 / 9", "lúc mới mở: " + dialog.PageLabel.Text);
        Snap(dialog, "1_empty.png");
        // Phóng to để xem: trang lớn lên, có ảnh nét cho phần đang thấy, rồi về vừa trang
        var fitted = dialog.Board.TranslatePoint(new Point(dialog.Board.Width, 0), dialog).X - dialog.Board.TranslatePoint(new Point(), dialog).X;
        dialog.ZoomTo(5, new Point(200, 200));
        Pump(1.5);
        var zoomed = dialog.Board.TranslatePoint(new Point(dialog.Board.Width, 0), dialog).X - dialog.Board.TranslatePoint(new Point(), dialog).X;
        Check(dialog.Zoom == 5 && dialog.FitButton.IsEnabled && zoomed > fitted * 4, $"phóng ở cửa sổ Che: {fitted:0} → {zoomed:0}");
        Check(dialog.Preview.Detail is not null && dialog.Scroller.HorizontalOffset > 0, "phóng to chưa có ảnh nét / chưa cuộn được");
        Snap(dialog, "1z_zoom.png");
        dialog.ZoomTo(1, default);
        Pump(0.5);
        Check(!dialog.FitButton.IsEnabled && dialog.Preview.Detail is null && dialog.Scroller.ScrollableWidth < 1, "Vừa trang chưa về như cũ");
        dialog.PointerDown(NumberArea.TopLeft);
        dialog.PointerMove(NumberArea.BottomRight);
        dialog.PointerUp();
        Settle(dialog);
        var masks = dialog.Build();
        Check(dialog.RegionCount == 1 && masks.Count == 3 && masks.Keys.Order().SequenceEqual(new[] { 4, 5, 6 }.Select(i => model.Pages[i].Id).Order()), $"vùng mới: {masks.Count} trang");
        Check(masks.Values.All(m => m.Single().Method == MaskMethod.FillAround && (m.Single().Area.TopLeft - NumberArea.TopLeft).Length < 0.01), "vùng mới sai chỗ");
        Snap(dialog, "2_fill.png");

        // ‹ › chạy qua mọi trang dù đang chọn vùng, vòng lại khi hết; vùng vẫn được chọn
        var visited = new List<string>();
        for (var i = 0; i < 9; i++)
        {
            Click(dialog.NextButton);
            visited.Add(dialog.PageLabel.Text);
            var covered = dialog.PageLabel.Text is "Trang 5 / 9" or "Trang 6 / 9" or "Trang 7 / 9";
            Check(dialog.PageNote.Text.Contains("Vùng 1 không che trang này") != covered, dialog.PageLabel.Text + ": " + dialog.PageNote.Text);
        }
        Check(string.Join("|", visited) == string.Join("|", new[] { 6, 7, 8, 9, 1, 2, 3, 4, 5 }.Select(n => $"Trang {n} / 9")), string.Join("|", visited));

        // Xoá chữ trên trang scan: phải cảnh báo
        System.Windows.Controls.RadioButton Method(MaskMethod m) => Find<System.Windows.Controls.RadioButton>(dialog.Cards).Single(r => r.Tag is MaskMethod x && x == m);
        System.Windows.Controls.RadioButton Radio(string text) => Find<System.Windows.Controls.RadioButton>(dialog.Cards).Single(r => r.Content as string == text);
        string Shown() => string.Join("\n", Find<System.Windows.Controls.TextBlock>(dialog.Cards).Where(t => t.IsVisible).Select(t => t.Text));
        Click(Method(MaskMethod.EraseText));
        Settle(dialog);
        Check(Shown().Contains("Trang 5-7: không xoá được"), "phải báo không xoá được: " + Shown());
        Snap(dialog, "3_warning.png");
        Click(Method(MaskMethod.CopyNearby));
        Click(Radio("Phải →"));
        Settle(dialog);
        Check(Shown().Contains("mảng nền lấy về nằm ngoài trang"), "phải báo nền ra ngoài trang");
        Click(Radio("← Trái"));
        Settle(dialog);
        Check(!Shown().Contains("nằm ngoài trang"), "phía trái còn trong trang mà vẫn báo");
        // Khung lấy nền: kéo tới chỗ khác, gần ngang hàng thì hít; dời vùng che thì khung đi theo; nút đặt nhanh đưa về sát cạnh
        PageMask Now() => dialog.Build().Values.First().Single();
        var w = NumberArea.Width;
        var start = new Point(NumberArea.X - w / 2, NumberArea.Y + NumberArea.Height / 2);
        Check((Now().Offset - new Vector(-w, 0)).Length < 0.01, "mặc định lấy sát bên trái");
        dialog.PointerDown(start);
        dialog.PointerMove(start + new Vector(-100, 3));
        Pump(0.6);
        Snap(dialog, "4a_source_drag.png");
        dialog.PointerUp();
        Settle(dialog);
        Check(dialog.RegionCount == 1 && (Now().Offset - new Vector(-w - 100, 0)).Length < 0.01 && (Now().Area.TopLeft - NumberArea.TopLeft).Length < 0.01, $"kéo khung: {Now().Offset}");
        Check(dialog.Build().Values.All(m => m.Single().Offset == Now().Offset), "mọi trang của vùng cùng độ dời");
        Check(Shown().Contains("Đang lấy nền: trái 63 mm"), "dòng báo chỗ lấy: " + Shown());
        Check(Find<System.Windows.Controls.RadioButton>(dialog.Cards).Where(r => r.GroupName == "MaskSide").All(r => r.IsChecked != true), "kéo tự do thì không nút đặt nhanh nào được chọn");
        var grab = NumberArea.TopLeft + new Vector(20, 10);
        dialog.PointerDown(grab);
        dialog.PointerMove(grab + new Vector(-40, 0));
        dialog.PointerUp();
        Settle(dialog);
        Check((Now().Offset - new Vector(-w - 100, 0)).Length < 0.01 && Math.Abs(Now().Area.X - (NumberArea.X - 40)) < 0.01, "dời vùng che thì khung đi theo");
        dialog.PointerDown(grab + new Vector(-40, 0));
        dialog.PointerMove(grab);
        dialog.PointerUp();
        Settle(dialog);
        var from = new Point(NumberArea.X - w - 100 + w / 2, start.Y);
        dialog.PointerDown(from);
        dialog.PointerMove(new Point(NumberArea.X + w / 2 + 2, from.Y - 60));
        dialog.PointerUp();
        Settle(dialog);
        Check(Math.Abs(Now().Offset.X) < 0.01 && Math.Abs(Now().Offset.Y + 60) < 0.01, $"thẳng cột phải hít: {Now().Offset}");
        from = new Point(NumberArea.X + w / 2, start.Y - 60);
        dialog.PointerDown(from);
        dialog.PointerMove(from + new Vector(0, 45));
        dialog.PointerUp();
        Settle(dialog);
        Check(Shown().Contains("khung lấy nền đè lên vùng che"), "đè lên vùng phải báo: " + Shown());
        Click(Radio("← Trái"));
        Settle(dialog);
        Check((Now().Offset - new Vector(-w, 0)).Length < 0.01 && !Shown().Contains("đè lên vùng che"), "đặt nhanh về bên trái");

        Click(Method(MaskMethod.Color));
        Snap(dialog, "4_color.png");

        // Màu phẳng: ống hút, Tuỳ chọn (bảng chọn màu), Trắng
        System.Windows.Controls.Button Named(string name) => Find<System.Windows.Controls.Button>(dialog.Cards).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == name);
        string Painted() => dialog.Build().Values.First().Single().Color;
        Check(Named("Hút màu") is not null && !dialog.PickerOpen, "thiếu nút hút màu");
        Click(Named("Tuỳ chọn màu"));
        Pump(0.4);
        var picker = dialog.Picker!;
        Check(dialog.PickerOpen && picker.Color == "#FFFFFF", "bảng chọn màu chưa mở");
        picker.PickShade(1, 0);
        Check(Painted() == "#FF0000" && dialog.PickerOpen, "góc trên phải phải là đỏ: " + Painted());
        picker.PickHue(1.0 / 3);
        Check(Painted() == "#0000FF", "thanh sắc màu 1/3 là xanh dương: " + Painted());
        picker.Boxes[0].Text = "253";
        picker.Boxes[1].Text = "207";
        picker.Boxes[2].Text = "140";
        Check(Painted() == "#FDCF8C", "gõ R G B: " + Painted());
        Pump(0.3);
        SnapElement(picker, "4_color_picker.png");
        picker.ToggleHex();
        Check(picker.Boxes[0].Text == "#FDCF8C", "ô HEX: " + picker.Boxes[0].Text);
        picker.Boxes[0].Text = "#336699";
        Check(Painted() == "#336699", "gõ HEX: " + Painted());
        picker.ToggleHex();
        Check(picker.Boxes[2].Text == "153", "về RGB: " + picker.Boxes[2].Text);
        Settle(dialog);
        Snap(dialog, "4_color_custom.png");
        Click(Named("Tuỳ chọn màu"));
        Check(!dialog.PickerOpen, "bấm Tuỳ chọn lần nữa phải đóng bảng");
        Click(Find<System.Windows.Controls.Button>(dialog.Cards).Single(b => b.Content as string == "Trắng"));
        Check(Painted() == "#FFFFFF", "nút Trắng: " + Painted());

        // Phạm vi: tất cả trang (trừ trang trắng), chỉ trang này, gõ số trang sai
        Click(Radio("Tất cả trang"));
        Check(dialog.Build().Count == 8, $"tất cả trang: {dialog.Build().Count}");
        Click(Radio("Chỉ trang này"));
        Check(dialog.Build().Keys.Single() == model.Pages[4].Id, "chỉ trang này");
        // Từng bị: vùng chỉ che một trang thì hai nút bị khoá
        Check(dialog.PreviousButton.IsEnabled && dialog.NextButton.IsEnabled, "vùng chỉ che một trang vẫn phải chuyển trang được");
        Click(dialog.PreviousButton);
        Check(dialog.PageLabel.Text == "Trang 4 / 9" && dialog.PageNote.Text.Contains("Vùng 1 không che trang này"), "trang trước: " + dialog.PageLabel.Text + dialog.PageNote.Text);
        Snap(dialog, "4b_other_page.png");
        Click(dialog.NextButton);
        Check(dialog.PageLabel.Text == "Trang 5 / 9" && dialog.Build().Keys.Single() == model.Pages[4].Id, "chuyển trang không được đổi vùng");
        Click(Radio("Các trang đang chọn"));
        var box = Find<System.Windows.Controls.TextBox>(dialog.Cards).Single();
        box.Text = "5-99";
        Check(!dialog.ApplyButton.IsEnabled && Shown().Contains("Gõ số trang"), "gõ sai số trang phải báo và khoá Áp dụng");
        box.Text = "6-7";
        Check(dialog.ApplyButton.IsEnabled && dialog.Build().Count == 2, "gõ đúng thì áp dụng được");
        Click(Find<System.Windows.Controls.Button>(dialog.Cards).Single(b => b.Content as string == "Scan.pdf"));
        Check(dialog.Build().Count == 4, "chip file scan");

        // Dời và đổi cỡ
        dialog.PointerDown(new Point(NumberArea.X + 20, NumberArea.Y + 10));
        dialog.PointerMove(new Point(NumberArea.X + 10, NumberArea.Y + 5));
        dialog.PointerUp();
        var shifted = dialog.Build().Values.First().Single().Area;
        Check(Math.Abs(shifted.X - (NumberArea.X - 10)) < 0.01 && Math.Abs(shifted.Width - NumberArea.Width) < 0.01, "dời vùng: " + shifted);
        dialog.PointerDown(shifted.BottomRight);
        dialog.PointerMove(shifted.BottomRight + new Vector(12, 6));
        dialog.PointerUp();
        Check(Math.Abs(dialog.Build().Values.First().Single().Area.Width - NumberArea.Width - 12) < 0.01, "đổi cỡ vùng");
        dialog.PointerDown(new Point(300, 500));
        dialog.PointerUp();
        Check(dialog.RegionCount == 1 && dialog.PageNote.Text.Contains("Chưa chọn vùng"), "bấm chỗ trống phải bỏ chọn, không thêm vùng");
        Click(dialog.ClearButton);
        Check(dialog.RegionCount == 0 && dialog.Build().Count == 0, "bỏ hết vùng che");

        // Hai vùng: file chữ → xoá chữ, file scan → tô nền
        {
            foreach (var (text, method) in new[] { ("Bao_cao.pdf", MaskMethod.EraseText), ("Scan.pdf", MaskMethod.FillAround) })
            {
                dialog.PointerDown(new Point(200, 500));
                dialog.PointerUp();
                while (dialog.PageLabel.Text != (method == MaskMethod.EraseText ? "Trang 1 / 9" : "Trang 5 / 9")) Click(dialog.NextButton);
                dialog.PointerDown(NumberArea.TopLeft);
                dialog.PointerMove(NumberArea.BottomRight);
                dialog.PointerUp();
                Click(Method(method));
                if (method == MaskMethod.EraseText) Click(Radio("Các trang đang chọn"));
                Click(Find<System.Windows.Controls.Button>(dialog.Cards).Single(b => b.Content as string == text));
            }
            Settle(dialog);
            Check(dialog.RegionCount == 2 && dialog.Build().Count == 8, $"{dialog.RegionCount} vùng, {dialog.Build().Count} trang");
            Snap(dialog, "5_two.png");
        }

        // Xem trước, bản gốc
        Shot Board() => ShotOf(dialog.Preview);
        while (dialog.PageLabel.Text != "Trang 1 / 9") Click(dialog.PreviousButton);
        Settle(dialog);
        var part = new Rect(NumberArea.X / A4P.Width, NumberArea.Y / A4P.Height, NumberArea.Width / A4P.Width, NumberArea.Height / A4P.Height);
        Rect In(Shot s) => new(part.X * s.Width, part.Y * s.Height, part.Width * s.Width, part.Height * s.Height);
        var preview = Board();
        Check(preview.Dark(In(preview)) == 0, "xem trước: số phải mất");
        dialog.ShowOriginal(true);
        Pump(0.8);
        var original = Board();
        Check(original.Dark(In(original)) > 5, "bản gốc phải thấy số cũ");
        dialog.ShowOriginal(false);
        Pump(0.5);

        // Áp dụng → ảnh thu nhỏ đổi, hoàn tác, làm lại
        var result = dialog.Build();
        dialog.Close();
        model.SetMasks(result);
        Check(model.Pages.Count(p => p.State.HasMasks) == 8 && model.StatusText.Contains("che 8 trang"), model.StatusText);
        Until(() => model.Pages.All(p => p.State.IsBlank || p.ThumbnailKey == p.State.EraseKey), "vẽ lại ảnh thu nhỏ");
        Pump(0.5);
        Snap(window, "6_applied.png");
        var thumb = new Shot(model.Pages[0].Thumbnail!, A4P.Width);
        Check(thumb.Dark(NumberArea) == 0, "ảnh thu nhỏ phải mất số cũ");
        model.Undo();
        Until(() => model.Pages.All(p => p.State.IsBlank || p.ThumbnailKey == p.State.EraseKey), "ảnh sau hoàn tác");
        Check(model.Pages.All(p => !p.State.HasMasks) && new Shot(model.Pages[0].Thumbnail!, A4P.Width).Dark(NumberArea) > 0, "hoàn tác phải trả lại số cũ");
        model.Redo();

        // Cửa sổ Vùng in phải hiện trang đã che: trang chữ (xoá chữ) và trang scan (tô nền)
        foreach (var i in new[] { 0, 4 })
        {
            var page = model.Pages[i];
            var region = new Fev.PdfUtility.Views.RegionWindow(page, Wait(model.Render.SourceAsync(page.State, 1800)), [page], model.Pages) { Owner = window };
            region.Show();
            Pump(0.5);
            var shown = ShotOf(region.Picture);
            Check(shown.Dark(In(shown)) == 0, $"Vùng in, trang {i + 1}: số cũ vẫn hiện");
            Check(shown.Dark(new Rect(0, 0, shown.Width, shown.Height)) > 20, $"Vùng in, trang {i + 1}: hình trang trống");
            Snap(region, $"8_region_{i + 1}.png");
            region.Close();
        }

        // Xoay một trang rồi mở lại: các vùng còn nguyên, bấm Áp dụng ngay thì không trang nào đổi
        model.Rotate([model.Pages[1]], 90);
        var kept = model.Pages.Select(p => p.State.Masks).ToList();
        dialog = Open(1);
        Check(dialog.RegionCount == 2, $"mở lại còn {dialog.RegionCount} vùng");
        Snap(dialog, "7_reopen.png");
        var again = dialog.Build();
        for (var i = 0; i < 9; i++)
            Check((again.TryGetValue(model.Pages[i].Id, out var m) ? m : []).SequenceEqual(kept[i] ?? []), $"trang {i + 1}: vùng bị đổi khi mở lại");
        dialog.Close();

        // Lưu từ cửa sổ chính, kèm header/footer: số cũ mất trên mọi trang
        var saved = Path.Combine(_root, "saved.pdf");
        var saving = window.ExportAsync(model.ExportPages(model.Pages), saved, false, "Đang lưu");
        Until(() => saving.IsCompleted, "lưu");
        Check(saving.Result, "lưu không được");
        for (var i = 0; i < 8; i++)
        {
            var layout = PageLayout.Of(model.Pages[i].State);
            Check(Shot.Of(saved, i).Dark(MaskGeometry.ToFinal(layout, NumberArea)) == 0, $"file lưu ra, trang {i + 1}: số cũ vẫn còn");
        }
        Console.WriteLine($"file nguồn {new FileInfo(source).Length / 1024 + new FileInfo(scan).Length / 1024} KB, lưu ra {new FileInfo(saved).Length / 1024} KB");
        model.MarkSaved(saved);

        // Vùng đè lên comment: khoá Áp dụng và nói lý do; dời ra chỗ không có nét comment thì mở lại
        var noted = new Fev.PdfUtility.ViewModels.MainViewModel();
        var second = new Fev.PdfUtility.Views.MainWindow(noted, [MakeCommented()]);
        second.Show();
        Until(() => noted.Pages.Count == 1 && noted.Pages[0].Thumbnail is not null, "mở file có comment");
        dialog = new Fev.PdfUtility.Views.MaskWindow(noted, noted.Pages[0]) { Owner = second };
        dialog.Show();
        Settle(dialog);
        Check(dialog.ApplyButton.IsEnabled, "chưa có vùng thì áp dụng được");
        dialog.PointerDown(new Point(720, A3L.Height - 435));
        dialog.PointerMove(new Point(760, A3L.Height - 405));
        Check(!dialog.ApplyButton.IsEnabled, "chưa dò xong comment thì chưa cho áp dụng");
        dialog.PointerUp();
        Settle(dialog);
        Check(!dialog.ApplyButton.IsEnabled && dialog.Summary.Text.Contains("Vùng 1 (trang 1) đè lên comment") && Shown().Contains("Trang 1: vùng đè lên comment"), "đè lên comment phải khoá Áp dụng: " + dialog.Summary.Text);
        Snap(dialog, "9_comment.png");
        dialog.PointerDown(new Point(740, A3L.Height - 420));
        dialog.PointerMove(new Point(850, A3L.Height - 420));
        dialog.PointerUp();
        Settle(dialog);
        Check(dialog.ApplyButton.IsEnabled && !Shown().Contains("đè lên comment"), "dời khỏi nét comment thì phải áp dụng được: " + dialog.Summary.Text);
        Snap(dialog, "9b_comment_moved.png");
        dialog.Close();
        second.Close();
        window.Close();
        Console.WriteLine(_root);
        return 0;

        static Shot ShotOf(FrameworkElement element)
        {
            // Chụp riêng trang (không có khung vùng che) ở cỡ thật của nó
            var bitmap = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(element);
            return new Shot(bitmap, bitmap.PixelWidth);
        }
    }
}
