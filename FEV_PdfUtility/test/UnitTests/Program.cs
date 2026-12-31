using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media.Imaging;
using Fev.PdfUtility.Models;
using Fev.PdfUtility.Services;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

/// <summary>
/// Kiểm tra phần hình học và phần ghi PDF. Chạy: run_test.bat.
/// Tham số "keep": giữ thư mục thử và ảnh PNG của từng trang kết quả để xem bằng mắt.
/// </summary>
internal static partial class Program
{
    private static string _root = "";

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var keep = args.Contains("keep");
        SystemFontResolver.Install();
        if (args.Contains("ui")) return UiSnapshots();
        if (args.Contains("ui-many")) return UiManyPages();
        if (args.Contains("ui-lock")) return UiLockedFile();
        if (args.Contains("ui-mask")) return UiMask();
        if (args.FirstOrDefault(a => a.StartsWith("comment-at=")) is { } at) return CommentAtRealFile(at[11..]);
        if (args.FirstOrDefault(a => a.StartsWith("mask-file=")) is { } real) return MaskRealFile(real[10..]);
        (string Name, Action Run)[] tests =
        [
            ("Nửa phải A3 ngang → A4 dọc 100%", HalfA3),
            ("Xoay thêm: kích thước và toạ độ", Rotations),
            ("Header/Footer: số trang, bỏ bìa, ngày", HeaderFooterTexts),
            ("Tên khổ ngắn: A4 / A3, ≈ khi không chuẩn", ShortNames),
            ("Gõ số trang: 1-3, 6 và chữ toàn góc", PageRanges),
            ("Nhãn trang đã sửa", ChangeLabels),
            ("Font: tiếng Việt không bị lẫn hai font", VietnameseFont),
            ("Ghi PDF: khổ, /Rotate, số trang", SaveRoundTrip),
            ("Huỷ khi đang lưu: file cũ giữ nguyên", CancelSave),
            ("Lưu đè file nguồn giữ bản .bak", OverwriteBackup),
            ("File có mật khẩu: hỏi, mở, lưu lại", PasswordFile),
            ("Comment: giữ nguyên, dời và xoay theo trang", Comments),
            ("Giữ mục lục, link, tiêu đề, form, lớp", KeepDocumentParts),
            ("Vùng in: xoá thật phần ngoài, khung còn lại vẫn rời", CutOutside),
            ("Che: xoá chữ, tô nền, lấy nền, màu", MaskMethods),
            ("Che: đúng chỗ khi xoay, vùng in, đổi khổ", MaskFollowsPage),
            ("Che: xem trước đã xoá chữ, đếm chữ, comment", MaskPreview),
            ("Lề Header/Footer: file lưu và xem trước khớp nhau", OverlayMargins),
            ("Trang gốc: thu nhỏ, dời, xoá trắng ngoài lề trong file lưu", ShiftedPage),
            ("Header/Footer: chữ Hàn, Trung, Thái, emoji không thành ô vuông", ManyScripts),
            ("Comment vắt qua mép vùng in bị cắt theo", CommentsAtEdge),
            ("Vẽ bằng PDFium, sự cố thì vẽ bằng Windows", PdfiumRender),
        ];

        // "part=2/3": chỉ chạy các bài thứ 2, 5, 8…, để chia ra chạy song song
        if (args.FirstOrDefault(a => a.StartsWith("part=")) is { } part)
        {
            var ends = part[5..].Split('/').Select(int.Parse).ToArray();
            tests = tests.Where((_, i) => i % ends[1] == ends[0] - 1).ToArray();
        }

        var failed = 0;
        foreach (var (name, run) in tests)
        {
            _root = Path.Combine(Path.GetTempPath(), "FEV_PdfUtility_test", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            try
            {
                run();
                Console.WriteLine($"OK    {name}");
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine($"FAIL  {name}: {ex.Message}");
                // Lỗi không phải do Check: in chỗ hỏng để sửa
                if (ex.GetType() != typeof(Exception)) Console.WriteLine("      " + ex.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("Fev.") || l.Contains("Program"))?.Trim());
            }
            finally
            {
                if (keep) Console.WriteLine($"      {_root}");
                else Directory.Delete(_root, recursive: true);
            }
        }
        Console.WriteLine(failed == 0 ? "Tất cả đều đạt." : $"{failed} bài lỗi.");
        return failed == 0 ? 0 : 1;
    }

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new Exception(what);
    }

    private static void Near(double actual, double expected, string what, double tolerance = 0.5) =>
        Check(Math.Abs(actual - expected) <= tolerance, $"{what}: {actual:0.##} thay vì {expected:0.##}");

    private static readonly Size A3L = Papers.SizeOf(Paper.A3Landscape);
    private static readonly Size A4P = Papers.SizeOf(Paper.A4Portrait);

    private static void HalfA3()
    {
        var area = new Rect(A3L.Width / 2, 0, A3L.Width / 2, A3L.Height);
        var state = new PageState(1, "x.pdf", 0, A3L, 0, new CropSpec(area, "Nửa phải", Paper.A4Portrait));
        var layout = PageLayout.Of(state);
        Near(layout.Final.Width, A4P.Width, "rộng");
        Near(layout.Final.Height, A4P.Height, "cao");
        Near(layout.Scale, 1, "tỉ lệ", 0.001);
        var p = layout.Map(new Point(A3L.Width / 2, 0));
        Near(p.X, 0, "góc trái trên x");
        Near(p.Y, 0, "góc trái trên y");
    }

    private static void Rotations()
    {
        var state = new PageState(1, "x.pdf", 0, A4P, 90, null);
        var layout = PageLayout.Of(state);
        Near(layout.Final.Width, A4P.Height, "rộng sau xoay 90");
        // Góc trên-trái của trang gốc về góc trên-phải khi xoay phải 90°
        var p = layout.Map(new Point(0, 0));
        Near(p.X, A4P.Height, "x");
        Near(p.Y, 0, "y");
        var q = PageLayout.Of(state with { Rotation = 270 }).Map(new Point(0, 0));
        Near(q.X, 0, "x (270)");
        Near(q.Y, A4P.Width, "y (270)");
    }

    private static void ShortNames()
    {
        string N(double w, double h) => Papers.ShortName(new Size(w * Papers.Mm, h * Papers.Mm));
        Check(N(210, 297) == "A4 dọc", N(210, 297));
        Check(N(420, 297) == "A3 ngang", N(420, 297));
        Check(N(339, 190) == "≈A4 ngang", N(339, 190));
        Check(N(841, 594) == "A1 ngang", N(841, 594));
    }

    private static void VietnameseFont()
    {
        const string marks = "àáảãạăằắẳẵặâầấẩẫậđèéẻẽẹêềếểễệìíỉĩịòóỏõọôồốổỗộơờớởỡợùúủũụưừứửữựỳýỷỹỵ";
        var all = TextRuns.Split("Đã duyệt bản vẽ 3 / 16 " + marks + marks.ToUpperInvariant());
        Check(all.Count == 1 && all[0].Family == "Segoe UI", "tiếng Việt bị chia: " + string.Join("|", all.Select(r => $"{r.Family}={r.Text}")));
        var mixed = TextRuns.Split("Bản vẽ 盤図面 số 1");
        Check(mixed.Count == 3 && mixed[1].Family == "Yu Gothic UI", "chữ Nhật: " + string.Join("|", mixed.Select(r => $"{r.Family}={r.Text}")));
    }

    private static void PageRanges()
    {
        string P(string text) => PageNumbers.Parse(text, 8) is { } list ? string.Join(" ", list) : "sai";
        foreach (var (text, expected) in new[]
                 {
                     ("1-3, 6", "1 2 3 6"), ("6,1-3,2", "1 2 3 6"), ("3-1", "1 2 3"), ("8", "8"), ("１－３、６", "1 2 3 6"), ("1 - 2,", "1 2"),
                     ("", "sai"), ("0", "sai"), ("9", "sai"), ("1-9", "sai"), ("a", "sai"), ("1-2-3", "sai"), ("-3", "sai"), ("99999999999", "sai"),
                 })
            Check(P(text) == expected, $"\"{text}\": {P(text)} thay vì {expected}");
    }

    private static void ChangeLabels()
    {
        string C(CropSpec? crop, int rotation = 0) => string.Join("|", new PageItem(new PageState(1, "x.pdf", 0, A3L, rotation, crop)).Changes);
        var half = new Rect(0, 0, A3L.Width / 2, A3L.Height);
        Check(C(null) == "", "trang chưa sửa: " + C(null));
        Check(C(null, 90) == "↻ 90°", C(null, 90));
        Check(C(new CropSpec(half, "Nửa trái", Paper.A4Portrait)) == "Vùng in", C(new CropSpec(half, "Nửa trái", Paper.A4Portrait)));
        var full = new CropSpec(new Rect(A3L), CropSpec.Full, Paper.A4Landscape);
        Check(C(full, 180) == "71%|↻ 180°", C(full, 180));
        Check(new PageItem(new PageState(1, "x.pdf", 0, A3L, 0, full)).SizeName == "A4 ngang", "khổ sau khi thu");

        // Chưa thiết lập gì thì Header / Footer không in gì; có chữ hoặc đổi trang gốc mới hiện nhãn
        var item = new PageItem(new PageState(1, "x.pdf", 0, A3L, 0, null));
        var hf = HeaderFooter.Default;
        Check(!hf.Enabled && hf.Slots.All(s => s.Length == 0) && hf.Shift is null, "mặc định phải trống");
        PageOverlay With(string text, PageShift? shift = null) => new([text, "", "", "", "", ""], 12, PageMargins.Default, shift);
        item.Overlay = With("");
        Check(item.Changes.Count == 0, "ô trống không được có nhãn");
        item.Overlay = With("a");
        Check(string.Join("|", item.Changes) == "Header/Footer" && !item.Details.Contains("Header"), "nhãn khi có chữ");
        item.Overlay = With("", new PageShift(0.9, 0, 0, false));
        Check(string.Join("|", item.Changes) == "Header/Footer", "nhãn khi đổi trang gốc");
        item.Overlay = null;
        Check(item.Changes.Count == 0, "bỏ Header / Footer thì hết nhãn");
    }

    /// <summary>Nhận tiến trình ngay trên luồng đang ghi (Progress thường báo trễ qua luồng khác).</summary>
    private sealed class Now(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }

    private static void CancelSave()
    {
        var source = MakeSource("doc.pdf");
        var sizes = new PdfSource().OpenAsync(source).GetAwaiter().GetResult();
        var before = File.ReadAllBytes(source);
        var pages = Enumerable.Range(0, 3).Select(i => new ExportPage(new PageState(i + 1, source, i, sizes[i], 0, null), null)).ToList();
        // Huỷ sau trang 1, và huỷ ở phút cuối khi mọi trang đã dựng xong
        foreach (var stopAt in new[] { 1, 3 })
        {
            using var cancel = new CancellationTokenSource();
            var seen = new List<int>();
            var cancelled = false;
            try
            {
                PdfExport.Save(pages, source, backup: true, new Now(n =>
                {
                    seen.Add(n);
                    if (n == stopAt) cancel.Cancel();
                }), cancel.Token);
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
            }
            Check(cancelled, $"không huỷ được ở trang {stopAt}");
            Check(seen.SequenceEqual(Enumerable.Range(1, stopAt)), "tiến trình: " + string.Join(" ", seen));
            Check(File.ReadAllBytes(source).SequenceEqual(before), "file cũ bị đổi");
            Check(Directory.GetFiles(_root).Length == 1, "còn file tạm hoặc .bak");
        }
    }

    private static void HeaderFooterTexts()
    {
        var hf = HeaderFooter.Default with { Enabled = true, Slots = ["{F}", "", "{D}", "", "{P} / {N}", "P.{P}"], Date = new DateTime(2026, 12, 28) };
        var texts = hf.TextsFor(2, 5, "abc");
        Check(texts[4] == "3 / 5" && texts[5] == "P.3" && texts[0] == "abc" && texts[2] == "2026.12.28", "chữ ô: " + string.Join("|", texts));
        var skip = hf with { SkipHeader = [1], SkipFooter = [1] };
        Check(!skip.AppliesTo(0) && skip.AppliesTo(1), "bỏ trang bìa");
        Check(skip.TextsFor(1, 5, "")[4] == "1 / 4", "đếm khi bỏ bìa: " + skip.TextsFor(1, 5, "")[4]);

        // Footer bỏ 1-5, 7 trong 11 trang, Header chỉ bỏ trang 1: hai bên bỏ và đếm riêng
        var own = hf with { Slots = ["{P} / {N}", "", "", "", "{P} / {N}", ""], SkipHeader = [1], SkipFooter = [1, 2, 3, 4, 5, 7] };
        string Row(HeaderFooter h, int slot) => string.Join(",", Enumerable.Range(0, 11).Select(i => h.TextsFor(i, 11, "")[slot].Replace(" ", "")));
        Check(Row(own, 4) == ",,,,,1/5,,2/5,3/5,4/5,5/5", "footer không đếm: " + Row(own, 4));
        Check(Row(own, 0) == ",1/10,2/10,3/10,4/10,5/10,6/10,7/10,8/10,9/10,10/10", "header không đếm: " + Row(own, 0));
        Check(!own.AppliesTo(0) && own.AppliesTo(1), "trang 2 chỉ bỏ footer, vẫn có header");
        var later = own with { StartNumber = 3 };
        Check(Row(later, 4) == ",,,,,3/7,,4/7,5/7,6/7,7/7", "footer bắt đầu từ 3: " + Row(later, 4));
        Check((own with { SkipFooter = [1, 99] }).TextsFor(1, 5, "")[4] == "1 / 4", "số trang bỏ vượt quá tài liệu không được trừ vào tổng");
        Check((hf with { DateStyle = DateStyle.Japanese }).DateText == "2026年12月28日", "ngày kiểu Nhật");
    }

    /// <summary>File thử: trang 1 A3 ngang (chữ LEFT / RIGHT hai nửa), trang 2 A4 dọc có /Rotate 90, trang 3 A4 dọc chữ Nhật.</summary>
    private static string MakeSource(string name)
    {
        var path = Path.Combine(_root, name);
        using var doc = new PdfDocument();
        var p1 = doc.AddPage();
        p1.MediaBox = new PdfRectangle(new XRect(0, 0, A3L.Width, A3L.Height));
        using (var g = XGraphics.FromPdfPage(p1))
        {
            var font = new XFont("Arial", 60);
            g.DrawRectangle(new XPen(XColors.Black, 3), 20, 20, A3L.Width - 40, A3L.Height - 40);
            g.DrawLine(new XPen(XColors.Gray, 1), A3L.Width / 2, 20, A3L.Width / 2, A3L.Height - 20);
            g.DrawString("LEFT", font, XBrushes.Blue, new XRect(0, 0, A3L.Width / 2, A3L.Height), XStringFormats.Center);
            g.DrawString("RIGHT", font, XBrushes.Red, new XRect(A3L.Width / 2, 0, A3L.Width / 2, A3L.Height), XStringFormats.Center);
            g.DrawString("2 / 3", new XFont("Arial", 14), XBrushes.Black, new XRect(0, 0, A3L.Width - 30, A3L.Height - 30), XStringFormats.BottomRight);
        }
        var p2 = doc.AddPage();
        p2.MediaBox = new PdfRectangle(new XRect(0, 0, A4P.Width, A4P.Height));
        using (var g = XGraphics.FromPdfPage(p2))
        {
            g.DrawRectangle(new XPen(XColors.Green, 4), 30, 30, A4P.Width - 60, 120);
            g.DrawString("TOP of P2", new XFont("Arial", 36), XBrushes.Green, new XRect(30, 30, A4P.Width - 60, 120), XStringFormats.Center);
        }
        p2.Elements.SetInteger("/Rotate", 90);
        var p3 = doc.AddPage();
        p3.MediaBox = new PdfRectangle(new XRect(0, 0, A4P.Width, A4P.Height));
        using (var g = XGraphics.FromPdfPage(p3))
        {
            g.DrawString("Trang ba 日本語", new XFont("Yu Gothic UI", 30), XBrushes.Black, new XRect(0, 0, A4P.Width, A4P.Height), XStringFormats.Center);
            g.DrawString("old 3", new XFont("Arial", 12), XBrushes.Black, new XRect(0, 0, A4P.Width - 40, A4P.Height - 30), XStringFormats.BottomRight);
        }
        doc.Save(path);
        return path;
    }

    private static void SaveRoundTrip()
    {
        var source = MakeSource("source.pdf");
        var reader = new PdfSource();
        var sizes = reader.OpenAsync(source).GetAwaiter().GetResult();
        Check(sizes.Count == 3, "số trang nguồn");
        Near(sizes[1].Width, A4P.Height, "trang 2 (đã /Rotate 90) rộng");

        var hf = HeaderFooter.Default with
        {
            Enabled = true,
            Slots = ["{F} 日本語", "", "{D}", "Đã duyệt bản vẽ", "{P} / {N}", ""],
        };
        PageOverlay Overlay(int i, int n) => new(hf.TextsFor(i, n, "source"), hf.FontSize, hf.Margins);
        var half = new CropSpec(new Rect(sizes[0].Width / 2, 0, sizes[0].Width / 2, sizes[0].Height), "Nửa phải", Paper.A4Portrait);
        PageState[] states =
        [
            new(1, source, 0, sizes[0], 0, half),
            new(2, source, 0, sizes[0], 0, new CropSpec(new Rect(sizes[0]), CropSpec.Full, Paper.A4Landscape)),
            new(3, source, 1, sizes[1], 90, null),
            new(4, source, 1, sizes[1], 90, null),
            new(5, source, 2, sizes[2], 0, null),
            new(6, null, 0, A4P, 0, null),
        ];
        var pages = states.Select((s, i) => new ExportPage(s, i is 0 or 2 ? null : Overlay(i, states.Length))).ToList();
        var target = Path.Combine(_root, "out.pdf");
        PdfExport.Save(pages, target, backup: false);

        using (var saved = PdfReader.Open(target, PdfDocumentOpenMode.Import))
        {
            Check(saved.PageCount == 6, "số trang ghi ra");
            void Box(int index, double w, double h, int rotate)
            {
                var page = saved.Pages[index];
                var box = page.Elements.GetRectangle("/MediaBox");
                Near(box.Width, w, $"trang {index + 1} rộng");
                Near(box.Height, h, $"trang {index + 1} cao");
                Check(page.Elements.GetInteger("/Rotate") == rotate, $"trang {index + 1} /Rotate = {page.Elements.GetInteger("/Rotate")}");
            }
            Box(0, A4P.Width, A4P.Height, 0);
            Box(1, A4P.Height, A4P.Width, 0);
            Box(2, A4P.Width, A4P.Height, 180);   // chỉ xoay: giữ trang, cộng /Rotate
            Box(3, A4P.Width, A4P.Height, 0);     // có header/footer: dựng lại, xoay vào nội dung
            Box(4, A4P.Width, A4P.Height, 0);
            Box(5, A4P.Width, A4P.Height, 0);
        }

        // Ảnh từng trang để xem bằng mắt (chạy với tham số keep)
        var check = new PdfSource();
        var outSizes = check.OpenAsync(target).GetAwaiter().GetResult();
        for (var i = 0; i < outSizes.Count; i++)
        {
            var image = check.RenderAsync(target, i, 600).GetAwaiter().GetResult() ?? throw new Exception($"không vẽ được trang {i + 1}");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var file = File.Create(Path.Combine(_root, $"out_p{i + 1}.png"));
            encoder.Save(file);
        }
    }

    /// <summary>
    /// Tham số "ui": mở cửa sổ thật với file thử, chụp ảnh các màn hình (Lưới, Dải, Vùng in, Header/Footer) để xem bằng mắt.
    /// Cửa sổ sẽ hiện lên vài giây.
    /// </summary>
    private static int UiSnapshots()
    {
        _root = Path.Combine(Path.GetTempPath(), "FEV_PdfUtility_ui");
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
        Directory.CreateDirectory(_root);
        // Như khi ứng dụng chạy thật: phần sau await quay về luồng giao diện
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        var app = new Fev.PdfUtility.App();
        app.InitializeComponent();
        var source = MakeSource("source.pdf");
        var model = new Fev.PdfUtility.ViewModels.MainViewModel();
        var second = Path.Combine(_root, "図面_追加.pdf");
        File.Copy(source, second);
        var window = new Fev.PdfUtility.Views.MainWindow(model, [source, second]);
        window.Show();
        Pump(3);

        // Ctrl + cuộn: đổi cỡ trang thu nhỏ, giữ trong giới hạn của thanh trượt
        var sizeBefore = model.ThumbSize;
        window.ZoomThumbs(120);
        Check(model.ThumbSize == sizeBefore + 20, $"Ctrl + lăn lên: {model.ThumbSize}");
        for (var i = 0; i < 20; i++) window.ZoomThumbs(-120);
        Check(model.ThumbSize == 100, $"Ctrl + lăn xuống tới đáy: {model.ThumbSize}");
        // Phóng lớn: vượt 240 thì nhích 60, tối đa 600; trang đang thấy có ảnh nét hơn; trang chọn đầu tiên ở trong tầm nhìn
        var tiles = Find<Fev.PdfUtility.Views.PageListBox>(window).First();
        tiles.SelectOnly([model.Pages[^2], model.Pages[^1]]);
        Pump(0.3);
        model.ThumbSize = 240;
        window.ZoomThumbs(120);
        Check(model.ThumbSize == 300, $"trên 240 nhích 60: {model.ThumbSize}");
        for (var i = 0; i < 20; i++) window.ZoomThumbs(120);
        Check(model.ThumbSize == 600, $"cỡ lớn nhất: {model.ThumbSize}");
        Pump(3);
        var chosen = model.Selection[0];
        var tile = tiles.ItemContainerGenerator.ContainerFromItem(chosen) as FrameworkElement;
        Check(tile is not null, "trang chọn đầu tiên không nằm trong tầm nhìn");
        var top = tile!.TranslatePoint(new Point(), tiles).Y;
        Check(top > -1 && top < tiles.ActualHeight / 2, $"trang chọn đầu tiên ở {top:0} / {tiles.ActualHeight:0}");
        Check(chosen.Sharp is { PixelWidth: > 320 }, $"trang đang thấy chưa có ảnh nét: {chosen.Sharp?.PixelWidth}");
        Snap(window, "1b_grid_zoom.png");
        model.ThumbSize = sizeBefore;
        Pump(0.5);
        Check(model.Pages.All(p => p.Sharp is null), "thu nhỏ rồi mà còn giữ ảnh nét");
        tiles.SelectOnly([]);
        tiles.ScrollIntoView(model.Pages[0]);
        Pump(0.5);

        // File gốc (mở, kéo thả, chèn) không được ghi đè, kể cả khi đã xoá hết trang của nó
        model.Remove(model.Pages.Where(p => p.FileName == "図面_追加").ToList());
        Check(model.IsSource(source) && model.IsSource(second.ToUpperInvariant()) && !model.IsSource(Path.Combine(_root, "moi.pdf")), "nhận diện file gốc");
        model.Undo();
        var edited = Path.Combine(_root, "a_編集.pdf");
        File.Copy(source, edited);
        var other = new Fev.PdfUtility.ViewModels.MainViewModel();
        Wait(other.AddFilesAsync([edited], 0, replace: true));
        Check(other.SuggestFileName("_編集") == "a_編集2.pdf" && other.SuggestFileName("_抜粋") == "a_抜粋.pdf", "tên gợi ý trùng file gốc: " + other.SuggestFileName("_編集"));
        model.ChangeSize([model.Pages[0]], Fev.PdfUtility.ViewModels.SizeChange.A4);
        model.SetHeaderFooter(HeaderFooter.Default with { Enabled = true, Slots = ["", "", "", "", "{P} / {N}", ""] });
        // Icon cửa sổ đúng cỡ taskbar / tiêu đề theo tỉ lệ màn hình, không để Windows co giãn ảnh 32 px
        var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        var scale = System.Windows.Media.VisualTreeHelper.GetDpi(window).DpiScaleX;
        Check(IconSize(SendMessage(hwnd, 0x7F, 1, 0)) == (int)Math.Round(24 * scale), $"icon taskbar {IconSize(SendMessage(hwnd, 0x7F, 1, 0))} px");
        Check(IconSize(SendMessage(hwnd, 0x7F, 0, 0)) == (int)Math.Round(16 * scale), $"icon tiêu đề {IconSize(SendMessage(hwnd, 0x7F, 0, 0))} px");
        window.List.SelectedItems.Add(model.Pages[1]);
        Pump(1);
        Snap(window, "1_grid.png");

        void Click(System.Windows.Controls.Primitives.ButtonBase button)
        {
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Pump(0.5);
        }
        string Picked() => string.Join(" ", model.Selection.Select(p => p.Number));
        void Expect(string expected, string what) => Check(Picked() == expected, $"{what}: chọn [{Picked()}] thay vì [{expected}]");
        var items = (FrameworkElement)window.SelectMenu.Child;
        System.Windows.Controls.Button Item(string text) => Find<System.Windows.Controls.Button>(items).First(b => b.Content as string == text);

        // Menu và gợi ý không được rơi về font của Windows (Yu Gothic UI thiếu chữ tiếng Việt)
        foreach (var (button, name) in new[] { (window.InsertButton, "1d_menu_insert.png"), (window.SizeButton, "1e_menu_size.png") })
        {
            Click(button);
            var menu = window.OpenMenu!;
            Check(menu.FontFamily.Source.StartsWith("Segoe UI") && menu.FontSize == 14, "font menu: " + menu.FontFamily.Source);
            SnapElement(menu, name);
            menu.IsOpen = false;
            Pump(0.2);
        }
        var tip = new System.Windows.Controls.ToolTip { Content = "Hút màu: bấm rồi bấm vào chỗ bất kỳ trên màn hình để lấy màu cho dải che", PlacementTarget = window.InsertButton, IsOpen = true };
        Pump(0.3);
        Check(tip.FontFamily.Source.StartsWith("Segoe UI"), "font gợi ý: " + tip.FontFamily.Source);
        SnapElement(tip, "1f_tooltip.png");
        tip.IsOpen = false;
        var message = new Fev.PdfUtility.Views.MessageWindow("Tài liệu có thay đổi chưa lưu.\nLưu trước khi tiếp tục?",
            Fev.PdfUtility.Views.MessageKind.Question, ["Huỷ", "Không lưu", "Lưu"]);
        message.Show();
        Pump(0.3);
        Snap(message, "1g_message.png");
        message.Close();

        // Esc đóng bảng Chọn, cả khi con trỏ ở cửa sổ chính lẫn khi đang gõ trong ô số trang
        foreach (var from in new FrameworkElement[] { window.SelectButton, window.RangeBox })
        {
            Click(window.SelectButton);
            Pump(0.2);
            var esc = new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(from)!, 0, System.Windows.Input.Key.Escape)
            { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent };
            from.RaiseEvent(esc);
            Check(!window.SelectMenu.IsOpen && esc.Handled, "Esc không đóng bảng Chọn từ " + from.Name);
        }

        Click(window.SelectButton);
        window.RangeBox.Text = "1-99";
        Click(Item("Chọn"));
        Check(window.RangeError.Visibility == Visibility.Visible, "số trang sai phải báo ngay trong bảng");
        SnapElement(items, "1b_select.png");
        window.RangeBox.Text = "1-3, 6";
        Click(Item("Chọn"));
        Expect("1 2 3 6", "số trang");
        Click(Item("Trang lẻ"));
        Expect("1 3 5", "trang lẻ");
        Click(Item("Trang chẵn"));
        Expect("2 4 6", "trang chẵn");
        Click(Item("Đảo lựa chọn"));
        Expect("1 3 5", "đảo");
        // Trang 1 đã đổi sang A4 nên chỉ còn trang 4 là A3
        Click(Item("Các trang khổ A3"));
        Expect("4", "khổ A3");
        Click(Find<System.Windows.Controls.Button>(window.SourceList).Last());
        Expect("4 5 6", "file nguồn thứ hai");
        model.Rotate(model.Selection, 90);
        Pump(0.5);
        Snap(window, "1c_source.png");
        window.StripMode.IsChecked = true;
        Pump(2);
        Snap(window, "2_strip.png");
        Check(window.PreviewScroll.ScrollableWidth == 0 && window.PreviewScroll.ScrollableHeight == 0, "100% không được có thanh cuộn");
        var fit = window.Preview.Width;
        var scroll = window.PreviewScroll;
        Check(!window.ZoomFitButton.IsEnabled, "100% thì nút Vừa trang phải mờ");
        // Phóng 200% quanh một điểm lệch tâm: chỗ của trang dưới điểm đó phải đứng yên
        var anchor = new Point(scroll.ActualWidth * 0.6, scroll.ActualHeight * 0.6);
        window.ZoomAt(1.5, anchor);
        Point OnPage() { var p = scroll.TranslatePoint(anchor, window.Preview); return new Point(p.X / window.Preview.Width, p.Y / window.Preview.Height); }
        Pump(0.3);
        // Cả hai chiều đã tràn khung thì mới giữ được điểm theo cả hai chiều
        window.ZoomAt(3, anchor);
        Pump(0.3);
        var before = OnPage();
        window.ZoomAt(4, anchor);
        Check(window.ZoomBadge.IsVisible && window.ZoomText.Text == "400%", "mức phóng: " + window.ZoomText.Text);
        Pump(1.5);
        var after = OnPage();
        Check(Math.Abs(after.X - before.X) < 0.01 && Math.Abs(after.Y - before.Y) < 0.01, $"phóng lệch khỏi con trỏ: {before} → {after}");
        window.ZoomAt(99, anchor);
        Check(Math.Abs(window.Preview.Width - fit * 32) < 1, $"tối đa 3200%: {window.Preview.Width} / {fit}");
        window.ZoomAt(4, anchor);
        Pump(1.5);
        Check(window.ZoomFitButton.IsEnabled && !window.ZoomBadge.IsVisible, "đã phóng thì nút Vừa trang phải bấm được, nhãn mức phóng tự ẩn");
        Check(window.Preview.Image is { PixelWidth: >= 1600 }, "ảnh xem lớn chưa vẽ");
        // Giữ chuột trái rồi kéo: trang đi theo chuột
        var (x0, y0) = (scroll.HorizontalOffset, scroll.VerticalOffset);
        window.StartPan(anchor);
        window.MovePan(new Point(anchor.X + 40, anchor.Y + 30));
        Pump(0.2);
        Check(Math.Abs(scroll.HorizontalOffset - (x0 - 40)) < 1 && Math.Abs(scroll.VerticalOffset - (y0 - 30)) < 1, $"kéo: {x0},{y0} → {scroll.HorizontalOffset},{scroll.VerticalOffset}");
        window.EndPan();
        window.MovePan(new Point(anchor.X + 200, anchor.Y));
        Pump(0.2);
        Check(Math.Abs(scroll.HorizontalOffset - (x0 - 40)) < 1, "nhả nút rồi vẫn còn kéo");
        Snap(window, "2b_zoom.png");
        // Phóng 3200% vào mép chữ: chỉ phần đang xem được vẽ lại, đúng cỡ màn hình
        Click(window.ZoomFitButton);
        Pump(0.5);
        foreach (var zoom in new[] { 2.0, 4, 8, 16, 32 })
        {
            window.ZoomAt(zoom, window.Preview.TranslatePoint(new Point(window.Preview.Width * 0.515, window.Preview.Height * 0.215), scroll));
            Pump(0.2);
        }
        Pump(2);
        var detail = window.Preview.Detail;
        Check(window.Preview.Image is { PixelWidth: <= 3200 }, $"ảnh cả trang quá lớn: {window.Preview.Image?.PixelWidth}");
        // Trang đang xoay 90° nên so cạnh dài với cạnh dài, cạnh ngắn với cạnh ngắn
        var (longSide, shortSide) = (Math.Max(scroll.ViewportWidth, scroll.ViewportHeight), Math.Min(scroll.ViewportWidth, scroll.ViewportHeight));
        Check(detail is not null && Math.Abs(Math.Max(detail.PixelWidth, detail.PixelHeight) - longSide) < 3 && Math.Abs(Math.Min(detail.PixelWidth, detail.PixelHeight) - shortSide) < 3,
            $"ảnh nét 3200%: {detail?.PixelWidth}x{detail?.PixelHeight} / khung {scroll.ViewportWidth}x{scroll.ViewportHeight}");
        Snap(window, "2d_zoom3200.png");
        window.StartPan(anchor);
        window.MovePan(new Point(anchor.X - 300, anchor.Y));
        window.EndPan();
        Pump(1.5);
        Check(window.Preview.Detail is not null && window.Preview.Detail != detail, "kéo sang chỗ khác phải vẽ lại phần đang xem");
        Click(window.ZoomFitButton);
        Pump(0.6);
        Check(window.Preview.Detail is null, "về 100% thì bỏ ảnh phần phóng sâu");
        Check(Math.Abs(window.Preview.Width - fit) < 1 && !window.ZoomFitButton.IsEnabled, "Vừa trang không về 100%");

        // Lưu nhiều trang để thấy tiến trình, rồi huỷ
        var many = Enumerable.Repeat(model.ExportPages(model.Pages), 300).SelectMany(p => p).ToList();
        var target = Path.Combine(_root, "huy.pdf");
        var saving = window.ExportAsync(many, target, false, "Đang lưu");
        for (var i = 0; i < 50 && !window.BusyPanel.IsVisible && !saving.IsCompleted; i++) Pump(0.05);
        Check(window.BusyPanel.IsVisible, "không thấy hộp tiến trình");
        Snap(window, "2c_busy.png");
        Click(window.BusyCancel);
        for (var i = 0; i < 600 && !saving.IsCompleted; i++) Pump(0.1);
        Check(saving.IsCompleted && !saving.Result && !File.Exists(target), "huỷ lưu không đúng");
        Check(!window.Busy.IsVisible, "cửa sổ còn bị chặn sau khi huỷ");

        var page = model.Pages[3];
        var region = new Fev.PdfUtility.Views.RegionWindow(page, page.Thumbnail, [page], model.Pages);
        region.Show();
        Pump(1);
        Snap(region, "3_region.png");
        System.Windows.Controls.RadioButton CustomChip(Fev.PdfUtility.Views.RegionWindow w) =>
            w.Presets.Children.OfType<System.Windows.Controls.RadioButton>().Single(c => (string)c.Tag == "Tự chọn");
        Check(!CustomChip(region).IsVisible, "chip Tự chọn phải ẩn khi vùng có sẵn");
        region.Close();
        // Khung đã kéo tự do: chip hiện và đang được chọn; bấm lại vùng có sẵn thì ẩn
        var dragged = new PageItem(page.State with { Crop = new CropSpec(new Rect(100, 80, 500, 400), "Tự chọn", null) }) { Thumbnail = page.Thumbnail };
        var custom = new Fev.PdfUtility.Views.RegionWindow(dragged, page.Thumbnail, [dragged], model.Pages);
        custom.Show();
        Pump(0.4);
        Check(CustomChip(custom) is { IsVisible: true, IsEnabled: true, IsChecked: true }, "chip Tự chọn phải hiện và được chọn");
        Snap(custom, "3b_region_custom.png");
        ((System.Windows.Controls.RadioButton)custom.Presets.Children[0]).IsChecked = true;
        Pump(0.2);
        Check(!CustomChip(custom).IsVisible, "chip Tự chọn phải ẩn sau khi chọn vùng có sẵn");
        custom.Close();
        RegionTurned(page);

        var hf = new Fev.PdfUtility.Views.HeaderFooterWindow(model, model.Pages[1]);
        hf.Show();
        Pump(1);
        Check(new[] { hf.Slot0, hf.Slot1, hf.Slot2, hf.Slot3, hf.Slot4, hf.Slot5 }.All(s => !s.IsKeyboardFocused) && !hf.AddPage.IsEnabled && !hf.ClearButton.IsEnabled && hf.SelectedName.Text == "(chưa chọn)", "mở Header / Footer mà đã chọn sẵn ô: " + hf.SelectedName.Text);
        Snap(hf, "4_headerfooter.png");
        Check(hf.SkipHeaderBox.Text == "" && hf.SkipFooterBox.Text == "", "mặc định: in mọi trang");
        hf.SkipFooterBox.Text = "1-99";
        Check(!hf.ApplyButton.IsEnabled && hf.NoteText.Text.StartsWith("Footer"), "gõ sai số trang bỏ phải báo và khoá Áp dụng: " + hf.NoteText.Text);
        Pump(0.2);
        Snap(hf, "4d_skip_wrong.png");
        hf.Slot0.Text = "{F}";
        hf.SkipHeaderBox.Text = "1";
        hf.SkipFooterBox.Text = "１－２、";
        Check(hf.ApplyButton.IsEnabled && hf.NoteText.Text == "Footer: không in trang này", "trạng thái trang 2: " + hf.NoteText.Text);
        Pump(0.2);
        Snap(hf, "4e_skip.png");
        MarginLines(hf);
        ContentPicks(hf);
        ShiftPicks(hf);
        hf.FontSizeBox.IsDropDownOpen = true;
        Pump(0.4);
        var list = (System.Windows.Controls.Primitives.Popup)hf.FontSizeBox.Template.FindName("PART_Popup", hf.FontSizeBox);
        SnapElement((FrameworkElement)list.Child, "4b_sizes.png");
        hf.FontSizeBox.SelectedItem = "16";
        hf.FontSizeBox.IsDropDownOpen = false;
        Pump(0.3);
        Check(hf.FontSizeBox.Text == "16", "chọn cỡ chữ: " + hf.FontSizeBox.Text);
        hf.FontSizeBox.Text = "13";
        hf.DateBox.Text = "2026/12/05";
        hf.DateBox.IsDropDownOpen = true;
        Pump(0.4);
        Check(hf.DateBox.IsDropDownOpen, "lịch không mở");
        var calendar = (System.Windows.Controls.Primitives.Popup)hf.DateBox.Template.FindName("PART_Popup", hf.DateBox);
        SnapElement((FrameworkElement)calendar.Child, "4c_calendar.png");
        hf.DateBox.SelectedDate = new DateTime(2026, 12, 5);
        hf.DateBox.IsDropDownOpen = false;
        Pump(0.3);
        Check(hf.DateBox.Text.Contains("05") || hf.DateBox.Text.Contains('5'), "ngày: " + hf.DateBox.Text);
        hf.Close();
        // Kéo cửa sổ hẹp hết cỡ: không được hẹp hơn thanh công cụ, nút cuối (Xoá) không chạm Lưới / Dải, số trang không bị cắt
        window.StripMode.IsChecked = false;
        window.GridMode.IsChecked = true;
        window.Width = 500;
        Pump(0.6);
        var bar = (FrameworkElement)window.Content;
        double Left(FrameworkElement e) => e.TranslatePoint(new Point(0, 0), bar).X;
        var remove = Find<System.Windows.Controls.Button>(window).First(b => b.Content as string == "Xoá");
        Check(window.ActualWidth >= window.MinWidth - 1 && window.MinWidth > 900, $"cửa sổ {window.ActualWidth} / tối thiểu {window.MinWidth}");
        Check(Left(remove) + remove.ActualWidth + 8 <= Left(window.HelpButton), $"nút Xoá ({Left(remove) + remove.ActualWidth:0}) đè lên Hướng dẫn ({Left(window.HelpButton):0})");
        // Thanh trạng thái: − thanh trượt +, rồi Đến trang, rồi Lưới / Dải, không bị cắt ở mép phải
        Check(Left(window.ThumbSmaller) < Left(window.ThumbSlider) && Left(window.ThumbSlider) < Left(window.ThumbLarger) && Left(window.ThumbLarger) < Left(window.GotoBox)
            && Left(window.GotoTotal) < Left(window.GridMode) && Left(window.StripMode) + window.StripMode.ActualWidth <= bar.ActualWidth, "thứ tự trên thanh trạng thái");
        Check(window.GridMode.TranslatePoint(new Point(0, 0), bar).Y > bar.ActualHeight - 50, "Lưới / Dải phải nằm ở thanh trạng thái");
        // Chế độ Dải ở cửa sổ hẹp nhất: nút Vừa trang không bị cắt
        window.StripMode.IsChecked = true;
        Pump(0.8);
        var fitRight = Left(window.ZoomFitButton) + window.ZoomFitButton.ActualWidth;
        Check(fitRight <= bar.ActualWidth && Left(window.ZoomFitButton) > 196, $"nút Vừa trang bị cắt: {fitRight} / {bar.ActualWidth}");
        Snap(window, "5b_narrow_strip.png");
        window.GridMode.IsChecked = true;
        Pump(0.5);
        var thumb = model.ThumbSize;
        Click(window.ThumbLarger);
        Check(model.ThumbSize == thumb + 20, $"nút +: {thumb} → {model.ThumbSize}");
        Click(window.ThumbSmaller);
        for (var i = 0; i < 10; i++) Click(window.ThumbSmaller);
        Check(model.ThumbSize == 100, $"nút − phải dừng ở nhỏ nhất: {model.ThumbSize}");
        window.ThumbSlider.Value = thumb;
        // Xoá phải hỏi trước: không đồng ý thì giữ nguyên, đồng ý mới xoá
        var (pages, picked, asked) = (model.Pages.Count, window.List.SelectedItems.Count, 0);
        window.ConfirmRemove = count => { asked = count; return false; };
        Click(remove);
        Check(picked > 0 && asked == picked && model.Pages.Count == pages, $"huỷ xoá: hỏi {asked}, còn {model.Pages.Count}/{pages} trang");
        window.ConfirmRemove = _ => true;
        Click(remove);
        Check(model.Pages.Count == pages - picked, $"đồng ý xoá: còn {model.Pages.Count}/{pages} trang");
        model.Undo();
        Pump(0.6);
        Check(model.Pages.Count == pages, "hoàn tác sau khi xoá");

        // Đặt lại: hỏi trước; đồng ý thì về đúng lúc mới chèn file, Hoàn tác lấy lại được
        model.Rotate([model.Pages[0]], 90);
        model.Remove([model.Pages[1]]);
        model.InsertBlankAfter(model.Pages[0]);
        var beforeReset = model.Pages.Select(p => p.State).ToArray();
        window.ConfirmReset = () => false;
        Click(window.ResetButton);
        Check(window.ResetButton.IsEnabled && model.Pages.Select(p => p.State).SequenceEqual(beforeReset), "huỷ Đặt lại mà tài liệu đổi");
        window.ConfirmReset = () => true;
        Click(window.ResetButton);
        Pump(0.6);
        Check(!model.CanReset && !window.ResetButton.IsEnabled && !model.HeaderFooter.Enabled
            && model.Pages.All(p => !p.State.IsBlank && p.State.Rotation == 0 && p.State.Crop is null && !p.State.HasMasks), "Đặt lại chưa về gốc");
        model.Undo();
        Check(model.Pages.Select(p => p.State).SequenceEqual(beforeReset), "Hoàn tác sau Đặt lại");
        for (var i = 0; i < 3; i++) model.Undo();
        Pump(0.6);
        Check(model.Pages.Count == pages, "trả lại trạng thái trước bài thử Đặt lại");
        Check(Left(window.HelpButton) + window.HelpButton.ActualWidth <= bar.ActualWidth, "nút Hướng dẫn bị cắt ở mép phải");
        Snap(window, "5_narrow.png");
        window.OpenManual(Path.Combine(_root, "khong_co", "Manual.html"));
        Check(window.ToastText.Text.StartsWith("Không thấy file hướng dẫn"), "thiếu Manual phải báo: " + window.ToastText.Text);
        Console.WriteLine($"hẹp nhất: {window.ActualWidth:0} px");
        window.Width = 1280;
        Pump(0.4);

        SizeMenuTurned(window, model);

        // Chấm cam trên nút Lưu theo trạng thái chưa lưu
        Check(Fev.PdfUtility.Views.Glyph.GetBadge(window.SaveButton), "nút Lưu phải có chấm khi còn thay đổi chưa lưu");
        // Không để hộp thoại "Lưu trước khi đóng?" chặn bài thử
        model.MarkSaved(source);
        Pump(0.2);
        Check(!Fev.PdfUtility.Views.Glyph.GetBadge(window.SaveButton), "đã lưu thì nút Lưu không còn chấm");
        window.Close();
        Console.WriteLine(_root);
        return 0;
    }

    /// <summary>
    /// Tham số "ui-many": mở file 2000 trang trong cửa sổ thật, đo thời gian và kiểm tra chỉ dựng / vẽ ảnh chỗ đang thấy.
    /// </summary>
    private static int UiManyPages()
    {
        _root = Path.Combine(Path.GetTempPath(), "FEV_PdfUtility_many");
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
        Directory.CreateDirectory(_root);
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        var app = new Fev.PdfUtility.App();
        app.InitializeComponent();
        const int total = 2000;
        var source = Path.Combine(_root, "many.pdf");
        using (var doc = new PdfDocument())
        {
            var font = new XFont("Arial", 120);
            for (var i = 1; i <= total; i++)
            {
                var added = doc.AddPage();
                added.MediaBox = new PdfRectangle(new XRect(0, 0, A4P.Width, A4P.Height));
                using var g = XGraphics.FromPdfPage(added);
                g.DrawString(i.ToString(), font, XBrushes.Navy, new XRect(0, 0, A4P.Width, A4P.Height), XStringFormats.Center);
            }
            doc.Save(source);
        }

        var model = new Fev.PdfUtility.ViewModels.MainViewModel();
        var window = new Fev.PdfUtility.Views.MainWindow(model, []);
        window.Show();
        Pump(0.5);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        void Lap(string what)
        {
            Console.WriteLine($"{clock.ElapsedMilliseconds,6} ms  {what} · {Tiles().Count} ô đang dựng · {Environment.WorkingSet / 1048576} MB");
            clock.Restart();
        }
        List<System.Windows.Controls.ListBoxItem> Tiles() => Find<System.Windows.Controls.ListBoxItem>(window.List).ToList();
        // Các trang nằm trong khung nhìn, tính theo vị trí thật trên màn hình
        List<PageItem> Seen() => Tiles().Where(t =>
        {
            var y = t.TranslatePoint(new Point(0, 0), window.List).Y;
            return y + t.ActualHeight > 1 && y < window.List.ActualHeight - 1;
        }).Select(t => (PageItem)t.DataContext).ToList();
        void Until(Func<bool> done, string what, double limit = 60)
        {
            var wait = System.Diagnostics.Stopwatch.StartNew();
            while (!done())
            {
                Check(wait.Elapsed.TotalSeconds < limit, "quá lâu: " + what);
                Pump(0.02);
            }
        }
        bool Drawn() => Seen() is { Count: > 0 } seen && seen.All(p => p.Thumbnail is not null);

        // Tiến độ vẽ ảnh: đếm tăng dần tới đủ, xong thì hộp ẩn
        var steps = new List<(int Done, int Total)>();
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(model.Drawing)) steps.Add(model.Drawing);
        };
        var open = model.AddFilesAsync([source], 0, replace: true);
        Until(() => open.IsCompleted && Drawn(), "mở file");
        Pump(1.3);
        if (model.Drawing.Done < model.Drawing.Total)
        {
            Check(window.Drawing.Visibility == Visibility.Visible && window.DrawingText.Text.StartsWith("Đang vẽ ảnh "), "chưa hiện tiến độ vẽ ảnh");
            Snap(window, "progress.png");
        }
        Until(() => model.Drawing.Done == model.Drawing.Total, "vẽ xong ảnh", 120);
        Check(steps.Count > 2 && steps.Any(s => s.Done > 0 && s.Done < s.Total) && window.Drawing.Visibility != Visibility.Visible,
            $"tiến độ vẽ ảnh: {steps.Count} lần báo, hộp {window.Drawing.Visibility}");
        Lap("mở 2000 trang, ảnh các ô đang thấy đã hiện");
        Check(Tiles().Count < 100, $"dựng {Tiles().Count} ô");

        void GoTo(int page)
        {
            window.GotoBox.Text = page.ToString();
            window.GotoBox.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, System.Windows.Input.Key.Enter)
            {
                RoutedEvent = UIElement.KeyDownEvent,
            });
        }
        foreach (var strip in new[] { false, true })
        {
            if (strip)
            {
                window.StripMode.IsChecked = true;
                Until(Drawn, "sang Dải");
                Check(Seen().Contains(model.Current!), "sang Dải phải còn thấy trang đang chọn");
                Lap("sang Dải");
            }
            foreach (var number in new[] { 1500, 2000, 3, 1000 })
            {
                clock.Restart();
                GoTo(number);
                Until(() => Seen().Any(p => p.Number == number) && Drawn(), "đến trang " + number);
                Lap($"đến trang {number}");
                Check(model.Selection.Single().Number == number, "chọn sai trang");
                Check(Tiles().Single(t => ((PageItem)t.DataContext).Number == number).IsSelected, "ô chưa hiện đang chọn");
                Check(Tiles().Count < 100, $"dựng {Tiles().Count} ô");
            }
            Snap(window, strip ? "strip.png" : "grid.png");

            // Chỗ thả khi kéo: nửa đầu của ô là trước ô đó, nửa sau là sau ô đó
            var slotAt = typeof(Fev.PdfUtility.Views.PageListBox).GetMethod("SlotAt", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            foreach (var page in Seen())
            {
                var tile = Tiles().Single(t => t.DataContext == page);
                int Slot(double part) => (int)slotAt.Invoke(window.List, [tile.TranslatePoint(new Point(tile.ActualWidth * (strip ? 0.5 : part), tile.ActualHeight * (strip ? part : 0.5)), window.List)])!;
                Check(Slot(0.25) == page.Number - 1, $"thả trước trang {page.Number}: khe {Slot(0.25)}");
                Check(Slot(0.75) == page.Number, $"thả sau trang {page.Number}: khe {Slot(0.75)}");
            }

            // Phím mũi tên và cuộn: ô đang có con trỏ phải còn sau khi cuộn đi xa
            Pump(0.3);
            var focused = System.Windows.Input.Keyboard.FocusedElement as System.Windows.Controls.ListBoxItem;
            // Chạy song song với bài thử khác, cửa sổ có thể mất con trỏ bàn phím giữa chừng: khi đó bỏ qua phần phím
            if (focused is not null)
            try
            {
                void Press(System.Windows.Input.Key key)
                {
                    // Có người đang giữ Ctrl / Shift trên máy thì phím thử mang nghĩa khác (Ctrl+Home chỉ dời con trỏ): đợi nhả ra
                    var held = System.Diagnostics.Stopwatch.StartNew();
                    while (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.None && held.Elapsed.TotalSeconds < 5) Pump(0.05);
                    if (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.None) throw new OperationCanceledException();
                    if (System.Windows.Input.Keyboard.FocusedElement is not UIElement target) throw new OperationCanceledException();
                    target.RaiseEvent(
                        new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, key) { RoutedEvent = UIElement.KeyDownEvent });
                    Pump(0.1);
                }
                var before = model.Selection.Single().Number;
                for (var i = 0; i < 12; i++) Press(System.Windows.Input.Key.Down);
                var after = model.Selection.Single().Number;
                Check(after > before && (after - before) % 12 == 0 && Seen().Any(p => p.Number == after), $"mũi tên xuống: {before} → {after}");
                Press(System.Windows.Input.Key.End);
                Check(model.Selection.Single().Number == total, "End: " + model.Selection.Single().Number);
                Press(System.Windows.Input.Key.Home);
                Check(model.Selection.Single().Number == 1, $"Home: {model.Selection.Single().Number}, con trỏ ở {System.Windows.Input.Keyboard.FocusedElement}, phím đang giữ {System.Windows.Input.Keyboard.Modifiers}, cửa sổ đang dùng {window.IsActive}");
                Press(System.Windows.Input.Key.PageDown);
                Check(model.Selection.Single().Number > 1, "PageDown không chạy");
                Console.WriteLine($"           phím: Down x12 {before} → {after}, End, Home, PageDown → {model.Selection.Single().Number}");
            }
            catch (OperationCanceledException)
            {
                Console.WriteLine("           (mất con trỏ bàn phím hoặc có phím đang giữ, bỏ qua phần phím)");
            }
            else Console.WriteLine("           (cửa sổ không có con trỏ bàn phím, bỏ qua phần phím)");
        }
        window.GridMode.IsChecked = true;
        Pump(0.5);

        // Đổi cỡ trang thu nhỏ: hàng trên cùng vẫn quanh chỗ đang xem
        GoTo(1000);
        Until(Drawn, "về trang 1000");
        model.ThumbSize = 240;
        Pump(0.5);
        Check(Seen().Any(p => Math.Abs(p.Number - 1000) < 60), "đổi cỡ bị nhảy tới trang " + Seen()[0].Number);
        model.ThumbSize = 150;
        Pump(0.5);

        clock.Restart();
        window.List.SelectAll();
        Pump(0.01);
        Check(model.Selection.Count == total, "chọn tất cả");
        Lap("chọn tất cả");
        model.Rotate(model.Selection, 90);
        Pump(0.01);
        Lap("xoay tất cả");
        window.List.SelectOnly([model.Pages[0]]);
        model.Move([model.Pages[0]], total);
        Pump(0.01);
        Check(model.Pages[^1].State.SourceIndex == 0, "chuyển trang 1 xuống cuối");
        Lap("chuyển trang");
        model.Undo();
        Pump(0.01);
        Lap("hoàn tác");
        var limit = Fev.PdfUtility.ViewModels.MainViewModel.ThumbLimit;
        Until(() => model.Pages.Count(p => p.Thumbnail is not null) >= limit, "vẽ nền quanh chỗ đang xem");
        Pump(1);
        var kept = model.Pages.Count(p => p.Thumbnail is not null);
        Check(kept <= limit * 5 / 4, $"giữ {kept} ảnh");
        Lap($"vẽ nền xong, giữ {kept} ảnh");
        model.MarkSaved(source);
        window.Close();
        Console.WriteLine(_root);
        return 0;
    }

    /// <summary>Tham số "ui-lock": mở file có mật khẩu trong cửa sổ thật (nhập sai, nhập đúng, huỷ), lưu lại, chụp hộp hỏi mật khẩu.</summary>
    private static int UiLockedFile()
    {
        _root = Path.Combine(Path.GetTempPath(), "FEV_PdfUtility_lock");
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
        Directory.CreateDirectory(_root);
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        var app = new Fev.PdfUtility.App();
        app.InitializeComponent();
        var model = new Fev.PdfUtility.ViewModels.MainViewModel();
        var window = new Fev.PdfUtility.Views.MainWindow(model, []);
        window.Show();
        void Until(Func<bool> done, string what)
        {
            for (var i = 0; i < 1000 && !done(); i++) Pump(0.02);
            Check(done(), "quá lâu: " + what);
        }
        // Chưa mở file: thanh công cụ chỉ còn Mở, Chèn và nút Hướng dẫn
        Pump(0.5);
        var shown = Find<System.Windows.Controls.Button>(window).Where(b => b.IsVisible && b.Style == window.FindResource("ToolButton")).Select(b => b.Content as string).ToList();
        Check(shown.SequenceEqual(["Mở", "Chèn", "Hướng dẫn"]) && window.HelpButton.IsVisible, "chưa mở file mà còn nút: " + string.Join(", ", shown));
        Snap(window, "empty.png");

        // File có mật khẩu: nhập sai một lần rồi đúng; lần sau không hỏi lại; bấm Huỷ thì bỏ qua file
        var locked = MakeLocked("図面_khoá.pdf", "matkhau1", true);
        var asked = new List<bool>();
        model.AskPassword = (_, wrong) =>
        {
            asked.Add(wrong);
            return wrong ? "matkhau1" : "sai";
        };
        IReadOnlyList<PageItem> Add(string path)
        {
            var task = model.AddFilesAsync([path], 0, replace: false);
            Until(() => task.IsCompleted, "mở file có mật khẩu");
            return task.Result;
        }
        var warnings = new List<string>();
        model.ShowWarning = warnings.Add;
        Check(Add(locked).Count == 3 && asked.SequenceEqual([false, true]), "hỏi mật khẩu: " + string.Join(" ", asked));
        // Chèn lại file đã có: bị chặn, có báo, không hỏi mật khẩu lần nữa
        Check(Add(locked).Count == 0 && model.Pages.Count == 3 && asked.Count == 2, "chèn lại cùng file phải bị chặn");
        Check(warnings.Count == 1 && warnings[0].Contains("đã có trong tài liệu"), "phải báo file đã có: " + string.Join(" | ", warnings));
        // Chọn trùng một file trong cùng một lần: chỉ chèn một lần
        var plain = MakeSource("thuong.pdf");
        var both = model.AddFilesAsync([plain, plain], 0, replace: false);
        Until(() => both.IsCompleted, "chèn file trùng trong cùng lần");
        Check(both.Result.Count == 3 && model.Pages.Count == 6 && warnings.Count == 2, $"chọn trùng trong cùng lần: thêm {both.Result.Count} trang");
        // Xoá hết trang của file rồi chèn lại thì được (và không hỏi lại mật khẩu)
        model.Remove(model.Pages.Where(p => string.Equals(p.State.SourcePath, Path.GetFullPath(locked), StringComparison.OrdinalIgnoreCase)).ToList());
        Check(Add(locked).Count == 3 && asked.Count == 2 && model.Pages.Count == 6, "xoá hết trang rồi chèn lại phải được, không hỏi lại mật khẩu");
        model.AskPassword = (_, _) => null;
        Check(Add(MakeLocked("khac.pdf", "x", false)).Count == 0 && model.Pages.Count == 6, "bấm Huỷ thì bỏ qua file");
        Until(() => model.Pages.All(p => p.Thumbnail is not null), "ảnh file có mật khẩu");
        Snap(window, "locked.png");
        var saved = Path.Combine(_root, "saved.pdf");
        var saving = window.ExportAsync(model.ExportPages(model.Pages.Take(3)), saved, false, "Đang lưu");
        Until(() => saving.IsCompleted, "lưu");
        var reopened = new PdfSource().OpenAsync(saved);
        Until(() => reopened.IsCompleted, "mở lại file đã lưu");
        Check(saving.Result && reopened.Result.Count == 3, "lưu từ file có mật khẩu");

        foreach (var wrong in new[] { false, true })
        {
            var ask = new Fev.PdfUtility.Views.PasswordWindow("図面_khoá.pdf", wrong);
            ask.Show();
            Pump(0.3);
            Check(!ask.OpenButton.IsEnabled, "chưa nhập thì nút Mở phải tắt");
            if (!wrong) ask.Password.Password = "abcdef";
            Pump(0.2);
            Check(ask.OpenButton.IsEnabled == !wrong, "nút Mở");
            Snap(ask, wrong ? "password_wrong.png" : "password.png");
            ask.Close();
        }
        model.MarkSaved(saved);
        window.Close();
        Console.WriteLine(_root);
        return 0;
    }

    private static string MakeLocked(string name, string password, bool aes256)
    {
        var plain = MakeSource("plain_" + name);
        using var doc = PdfReader.Open(plain, PdfDocumentOpenMode.Modify);
        if (aes256) doc.SecurityHandler.SetEncryptionToV5();
        doc.SecuritySettings.UserPassword = password;
        doc.SecuritySettings.OwnerPassword = "owner";
        var path = Path.Combine(_root, name);
        doc.Save(path);
        return path;
    }

    /// <summary>
    /// File thử A3 ngang có comment như Acrobat thêm vào: tô sáng ở nửa phải (hình chỉ tô nửa trái của ô, để biết có xoay đúng),
    /// nét vẽ tay ở nửa trái kèm popup.
    /// </summary>
    private static string MakeCommented()
    {
        var path = Path.Combine(_root, "comment.pdf");
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        page.MediaBox = new PdfRectangle(new XRect(0, 0, A3L.Width, A3L.Height));
        using (var g = XGraphics.FromPdfPage(page))
            g.DrawString("RIGHT", new XFont("Arial", 60), XBrushes.Blue, new XRect(A3L.Width / 2, 0, A3L.Width / 2, A3L.Height), XStringFormats.Center);
        PdfDictionary Form(string drawing, double x1, double y1, double x2, double y2)
        {
            var form = new PdfDictionary(doc);
            form.Elements.SetName("/Type", "/XObject");
            form.Elements.SetName("/Subtype", "/Form");
            form.Elements["/BBox"] = new PdfRectangle(new XPoint(x1, y1), new XPoint(x2, y2));
            form.CreateStream(Encoding.ASCII.GetBytes(drawing));
            doc.Internals.AddObject(form);
            return form;
        }
        PdfArray Numbers(params double[] values) => new(doc, values.Select(v => (PdfItem)new PdfReal(v)).ToArray());
        PdfDictionary Annot(string subtype, double x1, double y1, double x2, double y2)
        {
            var annot = new PdfDictionary(doc);
            annot.Elements.SetName("/Type", "/Annot");
            annot.Elements.SetName("/Subtype", subtype);
            annot.Elements["/Rect"] = new PdfRectangle(new XPoint(x1, y1), new XPoint(x2, y2));
            annot.Elements["/T"] = new PdfString("WKSTN596");
            annot.Elements["/NM"] = new PdfString(Guid.NewGuid().ToString());
            annot.Elements.SetInteger("/F", 4);
            annot.Elements["/P"] = page.Reference!;
            doc.Internals.AddObject(annot);
            return annot;
        }
        var highlight = Annot("/Highlight", 700, 400, 900, 440);
        highlight.Elements["/Contents"] = new PdfString("Kiểm tra lại số này");
        highlight.Elements["/QuadPoints"] = Numbers(700, 440, 900, 440, 700, 400, 900, 400);
        var ap = new PdfDictionary(doc);
        ap.Elements["/N"] = Form("1 1 0 rg 700 400 100 40 re f", 700, 400, 900, 440).Reference!;
        highlight.Elements["/AP"] = ap;
        var ink = Annot("/Ink", 100, 100, 300, 300);
        ink.Elements["/InkList"] = new PdfArray(doc, Numbers(100, 100, 300, 300));
        var inkAp = new PdfDictionary(doc);
        inkAp.Elements["/N"] = Form("1 0 0 RG 3 w 100 100 m 300 300 l S", 100, 100, 300, 300).Reference!;
        ink.Elements["/AP"] = inkAp;
        var popup = Annot("/Popup", 1200, 600, 1380, 720);
        popup.Elements["/Parent"] = ink.Reference!;
        ink.Elements["/Popup"] = popup.Reference!;
        page.Elements["/Annots"] = new PdfArray(doc, highlight.Reference!, ink.Reference!, popup.Reference!);
        doc.Save(path);
        return path;
    }

    private static void Comments()
    {
        var source = MakeCommented();
        var reader = new PdfSource();
        var size = reader.OpenAsync(source).GetAwaiter().GetResult()[0];
        var right = new CropSpec(new Rect(size.Width / 2, 0, size.Width / 2, size.Height), "Nửa phải", Paper.A4Portrait);
        var hf = HeaderFooter.Default with { Enabled = true, Slots = ["", "", "", "", "{P}", ""] };
        PageState[] states =
        [
            new(1, source, 0, size, 0, null),
            new(2, source, 0, size, 0, null),
            new(3, source, 0, size, 0, right),
            new(4, source, 0, size, 90, null),
        ];
        var target = Path.Combine(_root, "out.pdf");
        PdfExport.Save(states.Select((s, i) => new ExportPage(s, i == 3 ? new PageOverlay(hf.TextsFor(i, 4, ""), 12, hf.Margins) : null)).ToList(), target, false);

        var check = new PdfSource();
        check.OpenAsync(target).GetAwaiter().GetResult();
        Check(Pixels(reader, source, 0).SequenceEqual(Pixels(check, target, 0)), "trang giữ nguyên phải giống hệt từng điểm ảnh");
        using var saved = PdfReader.Open(target, PdfDocumentOpenMode.Import);
        List<PdfDictionary> Annots(int page) => saved.Pages[page].Elements.GetArray("/Annots")!.Elements
            .Select(e => (PdfDictionary)((PdfSharp.Pdf.Advanced.PdfReference)e).Value).ToList();
        PdfDictionary Find(int page, string subtype) => Annots(page).Single(a => a.Elements.GetName("/Subtype") == subtype);
        var seen = new HashSet<PdfDictionary>();
        for (var p = 0; p < 4; p++)
            foreach (var annot in Annots(p))
            {
                Check(seen.Add(annot), $"trang {p + 1}: comment dùng chung với trang khác");
                Check(annot.Elements.GetReference("/P")?.Value == saved.Pages[p], $"trang {p + 1}: /P trỏ sai trang");
                if (annot.Elements.GetReference("/Popup")?.Value is PdfDictionary popup)
                    Check(Annots(p).Contains(popup) && popup.Elements.GetReference("/Parent")?.Value == annot, $"trang {p + 1}: popup nối sai");
            }
        Check(Annots(0).Count == 3 && Annots(1).Count == 3, "trang giữ nguyên phải còn đủ 3 comment");
        Check(Find(1, "/Highlight").Elements.GetString("/Contents") == "Kiểm tra lại số này" && Find(1, "/Highlight").Elements.GetString("/T") == "WKSTN596", "mất nội dung / tác giả comment");
        Check(Annots(2).Count == 1, $"nửa phải: còn {Annots(2).Count} comment, nét vẽ ở nửa trái phải bỏ cùng popup");
        Check(Annots(3).Count == 3, "xoay: phải còn đủ comment");

        // Tô sáng sau khi dựng lại: điểm và ô theo trang mới, hình vẽ nằm đúng chỗ (nửa trái của ô có màu vàng, nửa phải không)
        foreach (var p in new[] { 2, 3 })
        {
            var mark = Find(p, "/Highlight");
            var rect = mark.Elements.GetRectangle("/Rect");
            var quad = mark.Elements.GetArray("/QuadPoints")!;
            for (var i = 0; i < 8; i += 2)
                Check(quad.Elements.GetReal(i) >= rect.X1 - 0.5 && quad.Elements.GetReal(i) <= rect.X2 + 0.5 && quad.Elements.GetReal(i + 1) >= rect.Y1 - 0.5 && quad.Elements.GetReal(i + 1) <= rect.Y2 + 0.5,
                    $"trang {p + 1}: QuadPoints nằm ngoài ô");
            var layout = PageLayout.Of(states[p]);
            var image = new FormatConvertedBitmap(check.RenderAsync(target, p, 1000).GetAwaiter().GetResult()!, System.Windows.Media.PixelFormats.Bgr24, null, 0);
            (byte B, byte G, byte R) At(double x, double y)
            {
                var q = layout.Map(new Point(x, size.Height - y));
                var k = image.PixelWidth / layout.Final.Width;
                var pixel = new byte[3];
                image.CopyPixels(new Int32Rect((int)(q.X * k), (int)(q.Y * k), 1, 1), pixel, 3, 0);
                return (pixel[0], pixel[1], pixel[2]);
            }
            var yellow = At(750, 420);
            var plain = At(850, 420);
            Check(yellow.R > 200 && yellow.G > 200 && yellow.B < 80, $"trang {p + 1}: chỗ tô vàng không có màu vàng ({yellow})");
            Check(plain.B > 200, $"trang {p + 1}: hình tô sáng bị kéo giãn / không xoay theo trang ({plain})");
        }
    }

    private static PdfDocument Load(string path) => PdfReader.Open(path, PdfDocumentOpenMode.Import);
    private static PdfDictionary Deref(PdfItem item) => (PdfDictionary)(item is PdfSharp.Pdf.Advanced.PdfReference r ? r.Value : item);

    private static void KeepDocumentParts()
    {
        var plain = MakeSource("plain.pdf");
        var source = Path.Combine(_root, "src.pdf");
        using (var doc = PdfReader.Open(plain, PdfDocumentOpenMode.Modify))
        {
            doc.Info.Title = "Bản vẽ thử";
            doc.Info.Author = "FEV";
            var o1 = doc.Outlines.Add("Chương 1", doc.Pages[0]);
            o1.Outlines.Add("Mục 1.1", doc.Pages[1]);
            doc.Outlines.Add("Chương 2", doc.Pages[2]);
            doc.Pages[0].AddDocumentLink(new PdfRectangle(new XRect(50, 50, 100, 30)), 3);
            doc.Pages[0].AddDocumentLink(new PdfRectangle(new XRect(50, 90, 100, 30)), 2);
            doc.Pages[0].AddWebLink(new PdfRectangle(new XRect(50, 130, 100, 30)), "https://example.com");
            // Ô nhập liệu có ô cha (tên đầy đủ "BanVe.So"), ô con nằm trên trang 1
            var parent = new PdfDictionary(doc);
            parent.Elements["/T"] = new PdfString("BanVe");
            doc.Internals.AddObject(parent);
            var field = new PdfDictionary(doc);
            field.Elements.SetName("/Type", "/Annot");
            field.Elements.SetName("/Subtype", "/Widget");
            field.Elements.SetName("/FT", "/Tx");
            field.Elements["/T"] = new PdfString("So");
            field.Elements["/V"] = new PdfString("ABC-01");
            field.Elements["/Rect"] = new PdfRectangle(new XRect(50, 200, 150, 20));
            field.Elements["/P"] = doc.Pages[0].Reference!;
            field.Elements["/Parent"] = parent.Reference!;
            doc.Internals.AddObject(field);
            parent.Elements["/Kids"] = new PdfArray(doc, field.Reference!);
            doc.Pages[0].Elements.GetArray("/Annots")!.Elements.Add(field.Reference!);
            var form = new PdfDictionary(doc);
            form.Elements["/Fields"] = new PdfArray(doc, parent.Reference!);
            form.Elements["/DA"] = new PdfString("/Helv 0 Tf 0 g");
            doc.Internals.Catalog.Elements["/AcroForm"] = form;
            // Lớp (layer) "Kích thước", mặc định ẩn
            var layer = new PdfDictionary(doc);
            layer.Elements.SetName("/Type", "/OCG");
            layer.Elements["/Name"] = new PdfString("Kích thước");
            doc.Internals.AddObject(layer);
            var config = new PdfDictionary(doc);
            config.Elements["/Order"] = new PdfArray(doc, layer.Reference!);
            config.Elements["/OFF"] = new PdfArray(doc, layer.Reference!);
            var layers = new PdfDictionary(doc);
            layers.Elements["/OCGs"] = new PdfArray(doc, layer.Reference!);
            layers.Elements["/D"] = config;
            doc.Internals.Catalog.Elements["/OCProperties"] = layers;
            doc.Save(source);
        }
        var reader = new PdfSource();
        var sizes = reader.OpenAsync(source).GetAwaiter().GetResult();
        foreach (var (name, picked) in new[] { ("full", new[] { 0, 1, 2 }), ("drop2", new[] { 0, 2 }) })
        {
            var target = Path.Combine(_root, name + ".pdf");
            PdfExport.Save(picked.Select((i, k) => new ExportPage(new PageState(k + 1, source, i, sizes[i], 0, null), null)).ToList(), target, false);
            using var o = Load(target);
            Check(o.Info.Title == "Bản vẽ thử" && o.Info.Author == "FEV", $"{name}: mất tiêu đề / tác giả");
            var titles = o.Outlines.Select(x => x.Title + "(" + string.Join(",", x.Outlines.Select(c => c.Title)) + ")").ToList();
            var expected = name == "full" ? "Chương 1(Mục 1.1)|Chương 2()" : "Chương 1()|Chương 2()";
            Check(string.Join("|", titles) == expected, $"{name}: mục lục {string.Join("|", titles)}");
            var pages = o.Pages.Cast<PdfPage>().ToList();
            Check(pages.IndexOf(o.Outlines[1].DestinationPage!) == picked.Length - 1, $"{name}: mục Chương 2 trỏ sai trang");
            var annots = o.Pages[0].Elements.GetArray("/Annots")!.Elements.Select(Deref).ToList();
            var targets = annots.Where(a => a.Elements.GetName("/Subtype") == "/Link" && a.Elements.ContainsKey("/Dest"))
                .Select(a => pages.IndexOf((PdfPage)((PdfSharp.Pdf.Advanced.PdfReference)a.Elements.GetArray("/Dest")!.Elements[0]).Value) + 1).ToList();
            // Link tới trang 3 (giờ là trang cuối); link tới trang 2: còn khi đủ trang, bị bỏ khi trang 2 đã xoá
            var want = name == "full" ? "3,2" : "2";
            Check(string.Join(",", targets) == want, $"{name}: link nhảy tới trang [{string.Join(",", targets)}] thay vì [{want}]");
            Check(annots.Count(a => a.Elements.GetName("/Subtype") == "/Link" && a.Elements.ContainsKey("/A")) == 1, $"{name}: mất link web");
            var acro = Deref(o.Internals.Catalog.Elements["/AcroForm"] ?? throw new Exception($"{name}: mất form"));
            var root = Deref(acro.Elements.GetArray("/Fields")!.Elements.Single());
            var kid = Deref(root.Elements.GetArray("/Kids")!.Elements.Single());
            Check(root.Elements.GetString("/T") == "BanVe" && kid.Elements.GetString("/V") == "ABC-01" && annots.Contains(kid), $"{name}: ô nhập liệu không còn nối với form");
            Check(acro.Elements.GetString("/DA").Contains("Helv"), $"{name}: mất kiểu chữ mặc định của form");
            var ocp = Deref(o.Internals.Catalog.Elements["/OCProperties"] ?? throw new Exception($"{name}: mất lớp"));
            var off = Deref(ocp.Elements["/D"]!).Elements.GetArray("/OFF")!;
            Check(Deref(off.Elements.Single()).Elements.GetString("/Name") == "Kích thước", $"{name}: mất lớp hoặc trạng thái ẩn của lớp");
            foreach (var page in pages)
                Check(!page.Elements.Keys.Any(k => k.StartsWith("/Fev")) && !Deref(page.Elements["/Resources"]!).Elements.Keys.Any(k => k.StartsWith("/Fev")), $"{name}: còn khoá tạm trong trang");
        }
    }

    /// <summary>
    /// Trang A3 ngang có nội dung tự viết (biết rõ toạ độ): khung vắt qua giữa trang, đường ở nửa trái, chữ LEFT / RIGHT,
    /// hình tô màu vắt qua giữa, đường cong vắt qua giữa; comment: khung (Square), nét vẽ tay, tô sáng vắt qua giữa, chữ ở nửa trái.
    /// </summary>
    private static string MakeCutSource()
    {
        var path = Path.Combine(_root, "cut.pdf");
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        page.MediaBox = new PdfRectangle(new XRect(0, 0, A3L.Width, A3L.Height));
        var font = new PdfDictionary(doc);
        font.Elements.SetName("/Type", "/Font");
        font.Elements.SetName("/Subtype", "/Type1");
        font.Elements.SetName("/BaseFont", "/Helvetica");
        doc.Internals.AddObject(font);
        var fonts = new PdfDictionary(doc);
        fonts.Elements["/F1"] = font.Reference!;
        var resources = new PdfDictionary(doc);
        resources.Elements["/Font"] = fonts;
        page.Elements["/Resources"] = resources;
        const string content = """
            q 0 0 1 RG 3 w 100 100 980 600 re S Q
            q 0 g 2 w 200 200 m 400 400 l S Q
            BT /F1 40 Tf 150 450 Td (LEFT) Tj ET
            BT /F1 40 Tf 800 450 Td (RIGHT) Tj ET
            q 1 0 0 rg 300 750 600 60 re f Q
            q 0 0.6 0 RG 4 w 450 300 m 550 100 650 500 750 300 c S Q
            """;
        var stream = new PdfDictionary(doc);
        stream.CreateStream(Encoding.ASCII.GetBytes(content));
        doc.Internals.AddObject(stream);
        page.Elements["/Contents"] = stream.Reference!;

        PdfArray Numbers(params double[] values) => new(doc, values.Select(v => (PdfItem)new PdfReal(v)).ToArray());
        PdfDictionary Annot(string subtype, double x1, double y1, double x2, double y2)
        {
            var annot = new PdfDictionary(doc);
            annot.Elements.SetName("/Type", "/Annot");
            annot.Elements.SetName("/Subtype", subtype);
            annot.Elements["/Rect"] = new PdfRectangle(new XPoint(x1, y1), new XPoint(x2, y2));
            annot.Elements["/C"] = Numbers(1, 0, 0);
            annot.Elements.SetInteger("/F", 4);
            doc.Internals.AddObject(annot);
            return annot;
        }
        var square = Annot("/Square", 150, 150, 1000, 650);
        var bs = new PdfDictionary(doc);
        bs.Elements["/W"] = new PdfReal(2);
        square.Elements["/BS"] = bs;
        var ink = Annot("/Ink", 300, 495, 900, 505);
        ink.Elements["/InkList"] = new PdfArray(doc, Numbers(300, 500, 600, 500, 900, 500));
        var mark = Annot("/Highlight", 500, 560, 700, 590);
        mark.Elements["/QuadPoints"] = Numbers(500, 590, 700, 590, 500, 560, 700, 560);
        var text = Annot("/FreeText", 120, 600, 300, 630);
        text.Elements["/Contents"] = new PdfString("ghi chú bên trái");
        // Khung kiểu mây vắt qua giữa trang: không cắt nét được, ô thu về phần trong vùng
        var cloud = Annot("/Square", 400, 300, 800, 420);
        var effect = new PdfDictionary(doc);
        effect.Elements.SetName("/S", "/C");
        effect.Elements.SetInteger("/I", 1);
        cloud.Elements["/BE"] = effect;
        page.Elements["/Annots"] = new PdfArray(doc, square.Reference!, ink.Reference!, mark.Reference!, text.Reference!, cloud.Reference!);
        doc.Save(path);
        return path;
    }

    private static void CutOutside()
    {
        var source = MakeCutSource();
        var reader = new PdfSource();
        var size = reader.OpenAsync(source).GetAwaiter().GetResult()[0];
        var half = size.Width / 2;
        var right = new CropSpec(new Rect(half, 0, half, size.Height), "Nửa phải", Paper.A4Portrait);
        var state = new PageState(1, source, 0, size, 0, right);
        var cut = Path.Combine(_root, "cut_out.pdf");
        var masked = Path.Combine(_root, "mask_out.pdf");
        PdfExport.Save([new ExportPage(state, null)], cut, false);
        PdfExport.CutContent = false;
        try { PdfExport.Save([new ExportPage(state, null)], masked, false); }
        finally { PdfExport.CutContent = true; }

        using var o = Load(cut);
        var page = o.Pages[0];
        var parts = page.Elements.GetArray("/Contents")!.Elements.Select(Deref).ToList();
        Check(parts.Count == 3, "nội dung trang phải gồm: đầu, phần đã cắt, cuối");
        var body = Encoding.Latin1.GetString(parts[1].Stream.UnfilteredValue);
        Check(!body.Contains("(LEFT)") && body.Contains("(RIGHT)"), "chữ ở nửa trái phải bị xoá, chữ nửa phải còn: " + body);
        Check(!body.Contains("200 200 m"), "đường ở nửa trái phải bị xoá");
        // Mọi toạ độ dựng hình còn lại phải nằm trong nửa phải (toạ độ trang nguồn, nội dung tự viết không có cm)
        var tokens = body.Split([' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
        var numbers = new List<double>();
        foreach (var token in tokens)
        {
            if (double.TryParse(token, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) { numbers.Add(v); continue; }
            var xs = token switch
            {
                "m" or "l" => new[] { numbers[^2] },
                "c" => new[] { numbers[^6], numbers[^4], numbers[^2] },
                "re" => new[] { numbers[^4], numbers[^4] + numbers[^2] },
                _ => [],
            };
            foreach (var x in xs) Check(x >= half - 0.01, $"còn toạ độ x = {x} ngoài vùng ({token})");
            numbers.Clear();
        }
        // Khung bị cắt: còn một nét gấp khúc riêng (không phải hình chữ nhật), đi qua 2 góc bên phải
        Check(body.Contains("1080 100 l") && body.Contains("1080 700 l") && !body.Contains("100 100 980 600 re"), "khung còn lại không đúng: " + body);
        Check(body.Contains(" c\n"), "đường cong phải còn là đường cong");
        // Hình trang giống hệt cách chỉ che
        var a = new PdfSource();
        var b = new PdfSource();
        a.OpenAsync(cut).GetAwaiter().GetResult();
        b.OpenAsync(masked).GetAwaiter().GetResult();
        var pa = Pixels(a, cut, 0);
        var pb = Pixels(b, masked, 0);
        var diff = 0;
        // So từng điểm ảnh: chỉ tính điểm đổi hẳn màu (thiếu / thừa nét), không tính độ đậm nhạt ở mép nét — Windows vẽ khung
        // "re" khớp hẳn vào điểm ảnh còn đường gấp khúc (khung sau khi cắt) thì khử răng cưa. Cho lệch 1 điểm ảnh, bỏ 2 cột sát mép cắt.
        const int w = 300;
        var h = pa.Length / 3 / w;
        int At(byte[] p, int x, int y) => p[(y * w + x) * 3] + p[(y * w + x) * 3 + 1] + p[(y * w + x) * 3 + 2];
        for (var y = 1; y < h - 1; y++)
            for (var x = 2; x < w - 1; x++)
            {
                var v = At(pa, x, y);
                var near = false;
                for (var dy = -1; dy <= 1 && !near; dy++)
                    for (var dx = -1; dx <= 1 && !near; dx++) near = Math.Abs(v - At(pb, x + dx, y + dy)) <= 300;
                if (!near) diff++;
            }
        foreach (var (src, file, png) in new[] { (a, cut, "cut.png"), (b, masked, "mask.png") })
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(src.RenderAsync(file, 0, 600).GetAwaiter().GetResult()!));
            using var stream = File.Create(Path.Combine(_root, png));
            encoder.Save(stream);
        }
        Check(diff == 0, $"hình trang khác cách chỉ che: {diff} điểm");

        // Comment: khung → đường gấp khúc trong trang, nét vẽ tay rút ngắn, tô sáng cắt theo mép, chữ ở nửa trái bị bỏ
        var annots = page.Elements.GetArray("/Annots")!.Elements.Select(Deref).ToList();
        var media = page.Elements.GetRectangle("/MediaBox");
        bool InPage(double x, double y) => x >= -0.01 && x <= media.Width + 0.01 && y >= -0.01 && y <= media.Height + 0.01;
        Check(annots.All(x => x.Elements.GetName("/Subtype") != "/FreeText"), "chữ comment ở nửa trái phải bị bỏ");
        var squares = annots.Where(x => x.Elements.GetName("/Subtype") == "/Square").ToList();
        Check(squares.Count == 1 && squares[0].Elements.ContainsKey("/BE"), "khung thường phải thành đường gấp khúc, khung mây vẫn là comment khung");
        var cloudRect = squares[0].Elements.GetRectangle("/Rect");
        Check(Math.Abs(cloudRect.Width - 205) < 2 && cloudRect.X1 >= -0.6, $"khung mây phải thu về trong vùng: rộng {cloudRect.Width:0}, trái {cloudRect.X1:0}");
        var lines = annots.Where(x => x.Elements.GetName("/Subtype") == "/PolyLine").ToList();
        Check(lines.Count == 1 && lines[0].Elements.GetArray("/Vertices")!.Elements.Count == 8, $"khung comment: {lines.Count} đoạn");
        foreach (var x in annots.Where(x => !x.Elements.ContainsKey("/BE")))
        {
            Check(x.Elements.ContainsKey("/AP"), $"{x.Elements.GetName("/Subtype")}: thiếu hình vẽ sẵn");
            foreach (var key in new[] { "/Vertices", "/QuadPoints" })
                if (x.Elements.GetArray(key) is { } pts)
                    for (var i = 0; i + 1 < pts.Elements.Count; i += 2)
                        Check(InPage(pts.Elements.GetReal(i), pts.Elements.GetReal(i + 1)), $"{x.Elements.GetName("/Subtype")}: điểm ngoài trang");
            if (x.Elements.GetArray("/InkList") is { } inkList)
                foreach (var stroke in inkList.Elements.OfType<PdfArray>())
                    for (var i = 0; i + 1 < stroke.Elements.Count; i += 2)
                        Check(InPage(stroke.Elements.GetReal(i), stroke.Elements.GetReal(i + 1)), "nét vẽ tay ngoài trang");
        }
        Check(annots.Count(x => x.Elements.GetName("/Subtype") == "/Ink") == 1 && annots.Count(x => x.Elements.GetName("/Subtype") == "/Highlight") == 1, "mất nét vẽ tay hoặc tô sáng");
    }

    private static void PasswordFile()
    {
        foreach (var aes in new[] { false, true })
        {
            var path = MakeLocked($"khoa_{aes}.pdf", "matkhau", aes);
            var reader = new PdfSource();
            foreach (var wrong in new[] { null, "sai" })
            {
                try
                {
                    reader.OpenAsync(path, wrong).GetAwaiter().GetResult();
                    throw new Exception("mở được mà không cần mật khẩu đúng");
                }
                catch (PdfPasswordException) { }
            }
            Check(reader.PasswordOf(path) is null, "không được nhớ mật khẩu sai");
            var sizes = reader.OpenAsync(path, "matkhau").GetAwaiter().GetResult();
            Check(sizes.Count == 3 && reader.PasswordOf(path) == "matkhau", "mở bằng mật khẩu đúng");

            var target = Path.Combine(_root, $"mo_{aes}.pdf");
            var pages = Enumerable.Range(0, 3).Select(i => new ExportPage(new PageState(i + 1, path, i, sizes[i], 0, null), null)).ToList();
            PdfExport.Save(pages, target, backup: false, passwordOf: reader.PasswordOf);
            var plain = new PdfSource();
            Check(plain.OpenAsync(target).GetAwaiter().GetResult().Count == 3, "file lưu ra mở không cần mật khẩu");
            // Nội dung phải giống hệt file nguồn, không chỉ mở được
            for (var i = 0; i < 3; i++)
                Check(Pixels(reader, path, i).SequenceEqual(Pixels(plain, target, i)), $"trang {i + 1} khác file nguồn (AES-256: {aes})");
            Check(Pixels(plain, target, 0).Any(b => b < 100), "trang 1 trắng");
        }
    }

    private static byte[] Pixels(PdfSource reader, string path, int index)
    {
        var image = reader.RenderAsync(path, index, 300).GetAwaiter().GetResult() ?? throw new Exception("không vẽ được");
        var converted = new FormatConvertedBitmap(image, System.Windows.Media.PixelFormats.Bgr24, null, 0);
        var data = new byte[converted.PixelWidth * 3 * converted.PixelHeight];
        converted.CopyPixels(data, converted.PixelWidth * 3, 0);
        return data;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, int wParam, int lParam);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetIconInfo(IntPtr icon, out IconInfo info);

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern int GetObject(IntPtr bitmap, int size, out BitmapInfo info);

    private struct IconInfo { public bool IsIcon; public int X; public int Y; public IntPtr Mask; public IntPtr Color; }
    private struct BitmapInfo { public int Type; public int Width; public int Height; public int Stride; public short Planes; public short Bits; public IntPtr Data; }

    private static int IconSize(IntPtr icon)
    {
        if (icon == IntPtr.Zero || !GetIconInfo(icon, out var info)) return 0;
        GetObject(info.Color != IntPtr.Zero ? info.Color : info.Mask, System.Runtime.InteropServices.Marshal.SizeOf<BitmapInfo>(), out var bitmap);
        return bitmap.Width;
    }

    private static void Pump(double seconds)
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is T hit) yield return hit;
            foreach (var deeper in Find<T>(child)) yield return deeper;
        }
    }

    private static void Snap(Window window, string name) => SnapElement((FrameworkElement)window.Content, name);

    private static void SnapElement(FrameworkElement content, string name)
    {
        var bitmap = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(_root, name));
        encoder.Save(file);
    }

    private static void OverwriteBackup()
    {
        var source = MakeSource("doc.pdf");
        var reader = new PdfSource();
        var sizes = reader.OpenAsync(source).GetAwaiter().GetResult();
        var before = File.ReadAllBytes(source);
        PdfExport.Save([new ExportPage(new PageState(1, source, 2, sizes[2], 0, null), null)], source, backup: true);
        Check(File.Exists(source + ".bak"), "không có .bak");
        Check(File.ReadAllBytes(source + ".bak").SequenceEqual(before), ".bak khác bản cũ");
        using var saved = PdfReader.Open(source, PdfDocumentOpenMode.Import);
        Check(saved.PageCount == 1, "file mới phải còn 1 trang");
        Check(Directory.GetFiles(_root, "*.tmp").Length == 0, "còn file tạm");
    }
}
