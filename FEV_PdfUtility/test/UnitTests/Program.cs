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
internal static class Program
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
        ];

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
        var skip = hf with { SkipFirst = true, StartNumber = 1 };
        Check(!skip.AppliesTo(0) && skip.AppliesTo(1), "bỏ trang bìa");
        Check(skip.TextsFor(1, 5, "")[4] == "1 / 4", "đếm khi bỏ bìa: " + skip.TextsFor(1, 5, "")[4]);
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
            MaskBottom = new MaskBand(true, 15, false, false, true, "#FFE8A0"),
        };
        PageOverlay Overlay(int i, int n) => new(hf.TextsFor(i, n, "source"), hf.FontSize, hf.MaskTop, hf.MaskBottom);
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
        model.ChangeSize([model.Pages[0]], Fev.PdfUtility.ViewModels.SizeChange.A4);
        model.SetHeaderFooter(HeaderFooter.Default with { Enabled = true, MaskBottom = new MaskBand(true, 12, false, false, true, "#FFE8A0") });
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
        for (var i = 0; i < 3; i++) Click(window.ZoomInButton);
        Pump(1.5);
        Check(Math.Abs(window.Preview.Width - fit * 2) < 1, $"phóng 200%: {window.Preview.Width} / {fit}");
        Check(window.Preview.Image is { PixelWidth: >= 1600 }, "ảnh xem lớn chưa vẽ");
        Snap(window, "2b_zoom.png");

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

        var hf = new Fev.PdfUtility.Views.HeaderFooterWindow(model, model.Pages[1]);
        hf.Show();
        Pump(1);
        Snap(hf, "4_headerfooter.png");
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
        // Không để hộp thoại "Lưu trước khi đóng?" chặn bài thử
        model.MarkSaved(source);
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

        var open = model.AddFilesAsync([source], 0, replace: true);
        Until(() => open.IsCompleted && Drawn(), "mở file");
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
            if (focused is not null)
            {
                void Press(System.Windows.Input.Key key)
                {
                    ((UIElement)System.Windows.Input.Keyboard.FocusedElement).RaiseEvent(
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
                Check(model.Selection.Single().Number == 1, "Home: " + model.Selection.Single().Number);
                Press(System.Windows.Input.Key.PageDown);
                Check(model.Selection.Single().Number > 1, "PageDown không chạy");
                Console.WriteLine($"           phím: Down x12 {before} → {after}, End, Home, PageDown → {model.Selection.Single().Number}");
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
        Check(Add(locked).Count == 3 && asked.SequenceEqual([false, true]), "hỏi mật khẩu: " + string.Join(" ", asked));
        Check(Add(locked).Count == 3 && asked.Count == 2, "không được hỏi lại");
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
