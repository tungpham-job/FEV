using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fev.PdfUtility.Models;
using Fev.PdfUtility.Services;
using Fev.PdfUtility.Views;

/// <summary>Lề Header / Footer: chỗ chữ trong file đã lưu, trong hình xem trước, và vạch kéo ở hộp thoại.</summary>
internal static partial class Program
{
    private static void OverlayMargins()
    {
        Check(PageMargins.Default is { Top: 8, Bottom: 8, Left: 20, Right: 8 }, "lề mặc định");
        Check(PageMargins.Parse("7.5") == 7.5 && PageMargins.Parse(" 7,5 ") == 7.5 && PageMargins.Parse("２０") == 20 && PageMargins.Parse("0") == 0 && PageMargins.Parse("50") == 50, "đọc số lề");
        foreach (var bad in new[] { "", "x", "-1", "50.1", "1e1", "8 mm" }) Check(PageMargins.Parse(bad) is null, $"lề “{bad}” phải báo sai");

        // Mỗi trang chỉ có chữ ở một ô, để đo đúng chữ của ô đó
        var margins = new PageMargins(30, 41, 25, 12.5);
        foreach (var size in new[] { A4P, A3L })
        {
            var pages = Enumerable.Range(0, 6).Select(i => new ExportPage(
                new PageState(i + 1, null, 0, size, 0, null),
                new PageOverlay(Enumerable.Range(0, 6).Select(k => k == i ? "Hg日本 12H" : "").ToArray(), 12, margins))).ToList();
            var path = Path.Combine(_root, $"margin_{size.Width:0}.pdf");
            PdfExport.Save(pages, path, false);
            var reader = new PdfSource();
            Wait(reader.OpenAsync(path));
            for (var i = 0; i < 6; i++)
            {
                const double scale = 3;
                var saved = Ink(Wait(reader.RenderAreaAsync(path, i, new Rect(size), scale))!, scale);
                var view = new PageView { Framed = false, Page = new PageItem(pages[i].State) { Overlay = pages[i].Overlay } };
                view.Measure(new Size(size.Width * scale, size.Height * scale));
                view.Arrange(new Rect(0, 0, size.Width * scale, size.Height * scale));
                view.UpdateLayout();
                var picture = new RenderTargetBitmap((int)(size.Width * scale), (int)(size.Height * scale), 96, 96, PixelFormats.Pbgra32);
                picture.Render(view);
                var shown = Ink(picture, scale);

                var what = $"{HeaderFooter.SlotNames[i]}, rộng {size.Width:0}";
                double left = margins.Left * Papers.Mm, right = size.Width - margins.Right * Papers.Mm;
                if (i % 3 == 0) Near(saved.Left, left, what + ": mép trái chữ", 2);
                if (i % 3 == 1) Near((saved.Left + saved.Right) / 2, (left + right) / 2, what + ": giữa hai lề", 1.5);
                if (i % 3 == 2) Near(saved.Right, right, what + ": mép phải chữ", 2);
                if (i < 3) Check(saved.Top >= margins.Top * Papers.Mm - 0.5 && saved.Top < margins.Top * Papers.Mm + 6, $"{what}: chữ bắt đầu ở {saved.Top / Papers.Mm:0.0} mm");
                else Check(saved.Bottom <= size.Height - margins.Bottom * Papers.Mm + 0.5 && saved.Bottom > size.Height - margins.Bottom * Papers.Mm - 6, $"{what}: chữ hết ở {(size.Height - saved.Bottom) / Papers.Mm:0.0} mm");
                Near(shown.Left, saved.Left, what + ": xem trước lệch trái", 1.5);
                Near(shown.Right, saved.Right, what + ": xem trước lệch phải", 1.5);
                Near(shown.Top, saved.Top, what + ": xem trước lệch trên", 1);
                Near(shown.Bottom, saved.Bottom, what + ": xem trước lệch dưới", 1);
            }
        }

        var few = new PageOverlay(["Bao_cao", "", "2026.12.28", "", "1 / 5", ""], 12, PageMargins.Default);
        Check(!PageView.TooLong(few, false, A4P) && !PageView.TooLong(few, true, A4P), "chữ ngắn không được báo dài");
        var many = few with { Texts = [new string('H', 40), "", new string('H', 30), "", "1 / 5", ""] };
        Check(PageView.TooLong(many, false, A4P) && !PageView.TooLong(many, true, A4P) && !PageView.TooLong(many, false, A3L), "chữ dài phải báo ở A4, A3 thì vừa");
    }

    /// <summary>Khung bao phần có mực trên ảnh nền trắng, tính bằng point.</summary>
    private static Rect Ink(BitmapSource image, double scale)
    {
        var bgra = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var data = new byte[bgra.PixelWidth * 4 * bgra.PixelHeight];
        bgra.CopyPixels(data, bgra.PixelWidth * 4, 0);
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        for (var y = 0; y < bgra.PixelHeight; y++)
            for (var x = 0; x < bgra.PixelWidth; x++)
            {
                var at = (y * bgra.PixelWidth + x) * 4;
                if (data[at + 3] < 128 || data[at + 1] > 128) continue;
                (left, right, top, bottom) = (Math.Min(left, x), Math.Max(right, x + 1), Math.Min(top, y), Math.Max(bottom, y + 1));
            }
        Check(right > 0, "không thấy chữ trên trang");
        return new Rect(new Point(left / scale, top / scale), new Point(right / scale, bottom / scale));
    }

    /// <summary>Kéo vạch, gõ số và nút "Về mặc định" trong hộp thoại đang mở.</summary>
    private static void MarginLines(HeaderFooterWindow hf)
    {
        string Boxes() => string.Join(" ", new[] { hf.TopBox, hf.BottomBox, hf.LeftBox, hf.RightBox }.Select(b => b.Text));
        Check(Boxes() == "8 8 20 8" && !hf.DefaultMarginsButton.IsEnabled, "lề lúc mở: " + Boxes());
        var page = hf.PreviewRect();
        var host = hf.PreviewHost;
        // Vạch phải nằm đúng trên trang thật trong hình, không lệch vì viền hay co giãn
        var sheet = Find<Canvas>(hf.Preview).First();
        var real = sheet.TransformToVisual(host).TransformBounds(new Rect(0, 0, sheet.ActualWidth, sheet.ActualHeight));
        Near(page.Left, real.Left, "vạch lệch trang, trái", 1.01);
        Near(page.Top, real.Top, "vạch lệch trang, trên", 1.01);
        Near(page.Width, real.Width, "vạch lệch trang, rộng", 1.01);
        var mm = page.Width / (sheet.ActualWidth / Papers.Mm);

        hf.StartDrag(1);
        hf.DragTo(new Point(page.Left + 50, page.Bottom - 41.3 * mm));
        Pump(0.2);
        Check(Boxes() == "8 41 20 8" && hf.DefaultMarginsButton.IsEnabled, "kéo vạch dưới: " + Boxes());
        Snap(hf, "4f_margin_drag.png");
        hf.EndDrag();
        hf.StartDrag(3);
        hf.DragTo(new Point(page.Left, page.Top));
        hf.EndDrag();
        hf.StartDrag(0);
        hf.DragTo(new Point(page.Left, page.Top - 300));
        hf.EndDrag();
        hf.DragTo(new Point(page.Left, page.Top + 100));
        Check(Boxes() == "0 41 20 50", "kéo quá giới hạn, và thả rồi thì không kéo nữa: " + Boxes());
        hf.LeftBox.Text = "60";
        Check(!hf.ApplyButton.IsEnabled && hf.NoteText.Text.StartsWith("Lề Trái"), "lề sai phải báo và khoá Áp dụng: " + hf.NoteText.Text);
        hf.LeftBox.Text = "7.5";
        Check(hf.ApplyButton.IsEnabled, "sửa lề đúng thì phải áp dụng được");
        // Gõ sai ở ô này không được làm ô kia mở khoá Áp dụng
        hf.TopBox.Text = "x";
        hf.SkipHeaderBox.Text = "1";
        hf.SkipHeaderBox.Text = "";
        Check(!hf.ApplyButton.IsEnabled, "lề còn sai mà vẫn áp dụng được");
        hf.DefaultMarginsButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Check(Boxes() == "8 8 20 8" && hf.ApplyButton.IsEnabled && !hf.DefaultMarginsButton.IsEnabled, "về mặc định: " + Boxes());
        Pump(0.2);
        Snap(hf, "4g_margin_default.png");
    }

    /// <summary>Ô đen giữa trang và dải đen sát mép trên: sau khi thu nhỏ, dời, xoá mép thì nằm đúng chỗ tính được.</summary>
    private static void ShiftedPage()
    {
        var source = Path.Combine(_root, "shift.pdf");
        using (var document = new PdfSharp.Pdf.PdfDocument())
        {
            var page = document.AddPage();
            (page.Width, page.Height) = (PdfSharp.Drawing.XUnit.FromPoint(A4P.Width), PdfSharp.Drawing.XUnit.FromPoint(A4P.Height));
            using (var g = PdfSharp.Drawing.XGraphics.FromPdfPage(page))
            {
                g.DrawRectangle(PdfSharp.Drawing.XBrushes.Black, 250, 300, 100, 100);
                g.DrawRectangle(PdfSharp.Drawing.XBrushes.Black, 250, 0, 100, 15);
            }
            document.Save(source);
        }
        var reader = new PdfSource();
        var size = reader.OpenAsync(source).GetAwaiter().GetResult()[0];
        var state = new PageState(1, source, 0, size, 0, null);
        foreach (var wipe in new[] { true, false })
        {
            var shift = new PageShift(0.8, 10, 20, wipe);
            var target = Path.Combine(_root, $"shift_{wipe}.pdf");
            PdfExport.Save([new ExportPage(state, new PageOverlay(["", "", "", "", "", ""], 12, PageMargins.Default, shift))], target, false);
            var output = new PdfSource();
            var saved = output.OpenAsync(target).GetAwaiter().GetResult()[0];
            Near(saved.Width, size.Width, "khổ giấy phải giữ nguyên");
            var image = new FormatConvertedBitmap(output.RenderAsync(target, 0, (int)size.Width).GetAwaiter().GetResult()!, System.Windows.Media.PixelFormats.Bgra32, null, 0);
            bool Dark(double x, double y)
            {
                var at = shift.Transform(size).Transform(new Point(x, y));
                var pixel = new byte[4];
                var k = image.PixelWidth / size.Width;
                image.CopyPixels(new Int32Rect((int)(at.X * k), (int)(at.Y * k), 1, 1), pixel, 4, 0);
                return pixel[0] < 128;
            }
            Check(Dark(300, 350) && Dark(255, 305) && !Dark(240, 350) && !Dark(360, 350), "ô giữa trang không đúng chỗ");
            Check(Dark(300, 8) == !wipe, wipe ? "dải sát mép chưa bị che" : "dải sát mép bị mất dù không chọn xoá");
        }
    }

    /// <summary>Nhóm "Trang gốc" trong hộp thoại: tỷ lệ, Vừa Header Footer, kéo chuột, Về giữa, khung đỏ.</summary>
    private static void ShiftPicks(HeaderFooterWindow hf)
    {
        static void Click(System.Windows.Controls.Primitives.ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        PageShift? Now() => hf.Preview.Page!.Overlay?.Shift;
        Check(Now() is null && hf.ScaleBox.Text == "100" && !hf.CenterButton.IsEnabled, "lúc mở phải chưa đổi trang gốc");
        hf.ScaleSlider.Value = 90;
        Check(hf.ScaleBox.Text == "90" && Now()?.Scale == 0.9, "thanh trượt: " + hf.ScaleBox.Text);
        hf.ScaleBox.Text = "3";
        Check(!hf.ApplyButton.IsEnabled && Now()?.Scale == 0.9, "gõ sai tỷ lệ phải khoá Áp dụng");
        Click(hf.FitButton);
        var fit = Now()!.Scale;
        Check(hf.ApplyButton.IsEnabled && fit is >= 0.5 and < 0.95 && hf.ScaleSlider.Value == Math.Round(fit * 100), "Vừa Header Footer: " + hf.ScaleBox.Text);

        var page = hf.PreviewRect();
        var middle = new Point(page.Left + page.Width / 2, page.Top + page.Height / 2);
        hf.StartMove(middle);
        hf.DragMove(middle + new Vector(page.Width / 10, -page.Height / 20));
        hf.EndMove();
        Check(Now() is { X: > 0, Y: < 0 } && hf.CenterButton.IsEnabled && hf.PreviewLabel.Text.Contains("lệch phải"), "kéo trang gốc: " + hf.PreviewLabel.Text);
        hf.WipeBox.IsChecked = true;
        Click(hf.WipeBox);
        Click(hf.CenterButton);
        Pump(0.3);
        Check(Now() is { X: 0, Y: 0, Wipe: true } && hf.KeptFrame.Visibility == Visibility.Visible, "Về giữa / khung đỏ");
        var side = Find<ScrollViewer>(hf).First(s => s.Content is StackPanel);
        Check(side.ScrollableHeight == 0, $"cột phải phải vừa, còn cuộn {side.ScrollableHeight:0}");
        hf.StartMove(middle);
        hf.DragMove(middle + new Vector(page.Width / 20, page.Height / 30));
        hf.EndMove();
        Pump(0.4);
        Snap(hf, "4k_page_shift.png");

        Click(hf.CenterButton);
        hf.WipeBox.IsChecked = false;
        Click(hf.WipeBox);
        Click(hf.FullButton);
        Check(hf.ScaleBox.Text == "100" && Now() is null, "về như cũ: " + hf.ScaleBox.Text);

        // Bỏ Header / Footer: mọi thứ về trống, cửa sổ vẫn mở
        hf.Slot0.Text = "abc";
        hf.SkipFooterBox.Text = "1";
        hf.TopBox.Text = "15";
        hf.ScaleBox.Text = "70";
        hf.WipeBox.IsChecked = true;
        Click(hf.WipeBox);
        Click(hf.RemoveButton);
        Pump(0.3);
        var slots = new[] { hf.Slot0, hf.Slot1, hf.Slot2, hf.Slot3, hf.Slot4, hf.Slot5 };
        Check(hf.IsVisible && slots.All(s => s.Text == "") && hf.SkipHeaderBox.Text == "" && hf.SkipFooterBox.Text == "", "Bỏ Header / Footer còn chữ trong ô");
        Check(hf.TopBox.Text == "8" && hf.ScaleBox.Text == "100" && hf.WipeBox.IsChecked == false && Now() is null, "Bỏ Header / Footer còn lề / trang gốc: " + hf.TopBox.Text + " " + hf.ScaleBox.Text);
        Check(hf.Preview.Page!.Overlay!.Texts.All(t => t.Length == 0), "hình xem trước còn chữ");
        var edge = hf.RemoveButton.TranslatePoint(new Point(), hf).X;
        var frame = hf.PreviewHost.TranslatePoint(new Point(hf.PreviewHost.ActualWidth, 0), hf).X + 12;
        Near(edge, frame, "mép trái nút phải thẳng mép phải khung xem trước", 1);
        Snap(hf, "4l_cleared.png");

        // Phóng to hình xem trước: vạch lề vẫn khớp trang, Vừa trang về như cũ
        var fitted = hf.PreviewRect();
        Check(hf.Zoom == 1 && !hf.ZoomFitButton.IsEnabled && hf.Scroller.ScrollableHeight < 1, "Header/Footer 100%: Vừa trang phải mờ, không cuộn");
        hf.ZoomTo(4, new Point(100, 100));
        Pump(1);
        var zoomed = hf.PreviewRect();
        var paper = Find<Canvas>(hf.Preview).First();
        var real = paper.TransformToVisual(hf.PreviewHost).TransformBounds(new Rect(0, 0, paper.ActualWidth, paper.ActualHeight));
        Check(hf.ZoomFitButton.IsEnabled && zoomed.Width > fitted.Width * 3.5 && hf.Scroller.ScrollableHeight > 0 && hf.Scroller.HorizontalOffset > 0, $"Header/Footer phóng: {fitted.Width:0} → {zoomed.Width:0}");
        Near(zoomed.Left, real.Left, "phóng: vạch lệch trang, trái", 4.5);
        Near(zoomed.Width, real.Width, "phóng: vạch lệch trang, rộng", 4.5);
        Check(hf.Preview.Detail is not null, "Header/Footer phóng sâu chưa vẽ nét");

        // Phóng vào giữa trang: không thấy vạch lề nào thì không cho dời; cuộn tới góc trên trái thì dời được
        hf.ZoomTo(1, default);
        Pump(0.3);
        Check(hf.CanMove, "Header/Footer 100% phải dời được");
        hf.ZoomTo(6, new Point(hf.Scroller.ActualWidth / 2, hf.Scroller.ActualHeight / 2));
        Pump(0.5);
        Check(!hf.CanMove, "Header/Footer không thấy vạch lề mà vẫn dời được");
        var corner = hf.PreviewRect();
        var shown = hf.PreviewHost.TranslatePoint(corner.TopLeft, hf.Scroller);
        hf.Scroller.ScrollToHorizontalOffset(hf.Scroller.HorizontalOffset + shown.X);
        hf.Scroller.ScrollToVerticalOffset(hf.Scroller.VerticalOffset + shown.Y);
        Pump(0.5);
        Check(hf.CanMove, "Header/Footer thấy vạch lề thì phải dời được");
        hf.ZoomTo(4, new Point(100, 100));
        Pump(0.5);
        Snap(hf, "4m_zoom.png");
        Click(hf.ZoomFitButton);
        Pump(0.5);
        Check(hf.Zoom == 1 && !hf.ZoomFitButton.IsEnabled && hf.Preview.Detail is null && Math.Abs(hf.PreviewRect().Width - fitted.Width) < 1, "Header/Footer: Vừa trang chưa về như cũ");
    }

    /// <summary>Bấm vị trí trên trang, nút đưa số trang / ngày / tên file vào ô, Xoá ô và đổi kiểu ngày. Hộp thoại đang ở trang 2.</summary>
    private static void ContentPicks(HeaderFooterWindow hf)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        string Live(Button button) => (string)button.Content;
        var sheet = Find<Canvas>(hf.Preview).First();
        void ClickPage(int slot)
        {
            // Đúng chỗ người dùng bấm: hỏi lớp trên cùng tại điểm đó rồi gửi sự kiện chuột vào nó
            var page = hf.PreviewRect();
            var mm = page.Width / (sheet.ActualWidth / Papers.Mm);
            double left = page.Left + 20 * mm, right = page.Right - 8 * mm;
            var at = new Point(left + (right - left) * (slot % 3 * 2 + 1) / 6, slot < 3 ? page.Top + 8 * mm + 12 : page.Bottom - 8 * mm - 12);
            var hit = (UIElement)hf.PreviewHost.InputHitTest(at)!;
            hit.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        }

        for (var i = 0; i < 6; i++)
        {
            ClickPage(i);
            Check(hf.SelectedName.Text == HeaderFooter.SlotNames[i], $"bấm {HeaderFooter.SlotNames[i]} trên trang mà chọn {hf.SelectedName.Text}");
        }

        // Dòng Tên file: mặc định theo từng trang; chọn một file thì nút ghi đúng tên đó và ô nhận chữ, không nhận mã
        var names = hf.FileBox.Items.Cast<string>().ToList();
        Check(hf.FileBox.SelectedIndex == 0 && names.Count >= 3 && names.Distinct().Count() == names.Count, "danh sách tên file: " + string.Join(" | ", names));
        var cells = new[] { hf.Slot0, hf.Slot1, hf.Slot2, hf.Slot3, hf.Slot4, hf.Slot5 };
        var filled = cells.Select(c => c.Text).ToArray();
        foreach (var cell in cells) cell.Text = "";
        Check(hf.FileBox.Opacity < 1 && hf.FileBox.IsEnabled, "chưa ô nào có tên file thì danh sách phải mờ: " + hf.FileBox.Opacity);
        for (var i = 0; i < 6; i++) cells[i].Text = filled[i];
        ClickPage(0);
        var keep = hf.Slot0.Text;
        hf.FileBox.SelectedIndex = names.Count - 1;
        Check(Live(hf.AddFile) == names[^1], "nút phải ghi tên đã chọn: " + Live(hf.AddFile));
        Click(hf.AddFile);
        Check(hf.Slot0.Text == names[^1] && hf.Preview.Page!.Overlay!.Texts[0] == names[^1], "đưa tên file đã chọn: " + hf.Slot0.Text);
        Pump(0.3);
        var fileRow = (FrameworkElement)hf.FileBox.Parent;
        var right = hf.FileBox.TranslatePoint(new Point(hf.FileBox.ActualWidth, 0), fileRow).X;
        Check(right <= fileRow.ActualWidth + 0.5 && hf.FileBox.ActualWidth > 150, $"danh sách tên file bị cắt: {right:0} / {fileRow.ActualWidth:0}");
        Check(hf.FileBox.Opacity == 1, "đã đưa tên file vào ô thì danh sách hết mờ");
        Snap(hf, "4j_file_name.png");
        hf.FileBox.SelectedIndex = 0;
        Click(hf.AddFile);
        Check(hf.Slot0.Text == "{F}" && hf.Preview.Page!.Overlay!.Texts[0] == Live(hf.AddFile), "theo từng trang: " + hf.Slot0.Text);
        hf.Slot0.Text = keep;

        ClickPage(2);
        hf.SkipHeaderBox.Text = "1";
        Check(hf.Slot2.Text == "" && !hf.ClearButton.IsEnabled, "ô trống thì Xoá ô phải mờ");
        Check(Live(hf.AddPage) == "1", "trang 2 bỏ trang 1 thì nút phải ghi số 1: " + Live(hf.AddPage));
        var date = Live(hf.AddDate);
        Click(hf.AddDate);
        Check(hf.Slot2.Text == "{D}" && hf.ClearButton.IsEnabled && hf.DateSet.Opacity == 1, "đưa ngày vào Header phải: " + hf.Slot2.Text);
        Check(hf.Preview.Page!.Overlay!.Texts[2] == date, "nút ghi khác chữ in: " + date);

        // Kiểu ngày: chọn trong danh sách, và đổi ngày thì danh sách ghi theo ngày mới, giữ kiểu
        hf.DateStyleBox.IsDropDownOpen = true;
        Pump(0.3);
        SnapElement((FrameworkElement)((System.Windows.Controls.Primitives.Popup)hf.DateStyleBox.Template.FindName("PART_Popup", hf.DateStyleBox)).Child, "4h_date_styles.png");
        hf.DateStyleBox.SelectedIndex = 2;
        hf.DateStyleBox.IsDropDownOpen = false;
        hf.DateBox.SelectedDate = new DateTime(2027, 12, 25);
        Pump(0.2);
        const string japanese = "2027年12月25日";
        Check(hf.DateStyleBox.Text == japanese && Live(hf.AddDate) == japanese && hf.Preview.Page!.Overlay!.Texts[2] == japanese, $"kiểu ngày: {hf.DateStyleBox.Text} | {Live(hf.AddDate)} | {hf.Preview.Page!.Overlay!.Texts[2]}");
        var opener = (FrameworkElement)hf.DateStyleBox.Template.FindName("Opener", hf.DateStyleBox);
        Check(opener.ActualWidth >= hf.DateStyleBox.ActualWidth - 1, "bấm vào chữ của danh sách kiểu ngày phải mở được");
        hf.DateStyleBox.SelectedIndex = 1;
        Check(hf.Preview.Page!.Overlay!.Texts[2] == "2027/12/25", "đổi kiểu lần hai: " + hf.Preview.Page!.Overlay!.Texts[2]);
        hf.DateStyleBox.SelectedIndex = 2;
        Pump(0.3);
        var side = Find<ScrollViewer>(hf).First(s => s.Content is StackPanel);
        Check(side.ScrollableHeight == 0, $"cột phải phải vừa, còn cuộn {side.ScrollableHeight:0}");
        var row = (FrameworkElement)hf.DateSet.Parent;
        Check(row.DesiredSize.Width <= ((FrameworkElement)row.Parent).ActualWidth - 68, $"hàng Ngày bị cắt: {row.DesiredSize.Width:0}");
        Snap(hf, "4i_content.png");

        Click(hf.ClearButton);
        Check(hf.Slot2.Text == "" && !hf.ClearButton.IsEnabled && hf.DateSet.Opacity < 1, "Xoá ô");
        hf.DateStyleBox.SelectedIndex = 0;
    }

    /// <summary>Cửa sổ Vùng in trên trang đã xoay: hình, tên vùng, khổ giấy theo chiều đang thấy, và áp dụng ra đúng phần đang thấy.</summary>
    private static void RegionTurned(PageItem source)
    {
        var size = source.State.SourceSize;
        PageItem Turned(int id, int rotation, CropSpec? crop = null) => new(source.State with { Id = id, Rotation = rotation, Crop = crop }) { Thumbnail = source.Thumbnail, Number = id };
        var all = new[] { 0, 90, 180, 270 }.Select((r, i) => Turned(i + 1, r)).ToList();
        foreach (var page in all)
        {
            var rotation = page.State.Rotation;
            var what = $"Vùng in, trang xoay {rotation}";
            var seen = rotation % 180 == 0 ? size : new Size(size.Height, size.Width);
            var window = new RegionWindow(page, page.Thumbnail, all, all);
            window.Show();
            Pump(0.3);
            Check(window.Board.Width == seen.Width && window.Board.Height == seen.Height, $"{what}: hình {window.Board.Width:0}×{window.Board.Height:0}");
            RadioButton Chip(Panel panel, string text) => panel.Children.OfType<RadioButton>().Single(c => (string)c.Tag == text);
            var wide = seen.Width >= seen.Height;
            var half = wide ? "Nửa trái" : "Nửa trên";
            Chip(window.Presets, half).IsChecked = true;
            Pump(0.2);
            if (rotation == 270) Snap(window, "3c_region_270.png");
            if (rotation == 90)
            {
                // Phóng to: nét khung giữ cỡ trên màn hình, Vừa trang về như cũ
                var shown = window.Board.TransformToAncestor(window).TransformBounds(new Rect(window.Board.RenderSize));
                var stroke = window.Box.StrokeThickness;
                Check(window.Zoom == 1 && !window.ZoomFitButton.IsEnabled && window.Scroller.ScrollableWidth < 1, what + ": 100% thì Vừa trang phải mờ");
                window.ZoomTo(4, new Point(120, 120));
                Pump(0.8);
                var large = window.Board.TransformToAncestor(window).TransformBounds(new Rect(window.Board.RenderSize));
                Check(window.ZoomFitButton.IsEnabled && large.Width > shown.Width * 3.5 && window.Scroller.ScrollableWidth > 0, $"{what}: phóng {shown.Width:0} → {large.Width:0}");
                Near(window.Box.StrokeThickness, stroke / 4, what + ": nét khung khi phóng", 0.01);
                Snap(window, "3d_region_zoom.png");
                window.ZoomFitButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Pump(0.3);
                Check(window.Zoom == 1 && !window.ZoomFitButton.IsEnabled && window.Scroller.ScrollableWidth < 1, what + ": Vừa trang chưa về như cũ");

                // Khung cả trang, phóng vào giữa: không thấy cạnh nào thì không cho dời; cuộn ra tới mép thì dời được
                Chip(window.Presets, CropSpec.Full).IsChecked = true;
                Check(window.CanMove && window.Box.Cursor == System.Windows.Input.Cursors.SizeAll, what + ": 100% phải dời được");
                window.ZoomTo(6, new Point(window.Scroller.ActualWidth / 2, window.Scroller.ActualHeight / 2));
                Pump(0.5);
                Check(!window.CanMove && window.Box.Cursor == System.Windows.Input.Cursors.Arrow, what + ": không thấy cạnh mà vẫn dời được");
                window.Scroller.ScrollToHorizontalOffset(0);
                window.Scroller.ScrollToVerticalOffset(0);
                Pump(0.5);
                Check(window.CanMove && window.Box.Cursor == System.Windows.Input.Cursors.SizeAll, what + ": thấy cạnh thì phải dời được");
                window.ZoomTo(1, default);
                Chip(window.Presets, half).IsChecked = true;
                Pump(0.3);
            }
            var paper = wide ? Paper.A4Portrait : Paper.A4Landscape;
            Check(Chip(window.Outputs, Papers.Name(paper)).IsChecked == true, $"{what}: khổ ra của {half}");
            window.ScopeSelected.IsChecked = true;
            window.Choose(window.BuildCrop());
            Check(window.Targets.Count == 2 && window.Targets.All(t => t.State.Rotation % 180 == rotation % 180) && window.Skipped == 2, $"{what}: áp dụng cho {window.Targets.Count} trang, bỏ qua {window.Skipped}");
            foreach (var target in window.Targets)
            {
                var before = PageLayout.Of(target.State);
                var state = target.State with { Crop = window.CropOf(target) };
                var after = PageLayout.Of(state);
                Near(after.Final.Width, Papers.SizeOf(paper).Width, what + ": khổ kết quả", 0.1);
                // Mỗi góc của nửa đang thấy phải về đúng góc đó trên trang kết quả
                var area = new Rect(0, 0, wide ? seen.Width / 2 : seen.Width, wide ? seen.Height : seen.Height / 2);
                var back = before.Transform;
                back.Invert();
                Check((after.Map(back.Transform(area.TopLeft)) - after.Content.TopLeft).Length < 0.1 && (after.Map(back.Transform(area.BottomRight)) - after.Content.BottomRight).Length < 0.1, $"{what} → trang xoay {target.State.Rotation}: ra sai nửa");

                // Mở lại trang đã đặt vùng: tên và khổ vẫn như đã chọn
                var again = new RegionWindow(new PageItem(state) { Thumbnail = source.Thumbnail, Number = 1 }, source.Thumbnail, [target], all);
                Check(again.BuildCrop() is { } kept && kept.Name == half && kept.Output == paper, $"{what}: mở lại thành {again.BuildCrop()}");
                again.Close();
            }
            window.Choose(null);
            Check(window.CropOf(page) is null, what + ": bỏ vùng in");
            window.Close();
        }
    }

    /// <summary>Menu Khổ giấy trên trang đã xoay: khổ hiện tại, dấu tick và khổ ra đều theo chiều đang thấy; phần trăm khớp tỉ lệ thật.</summary>
    private static void SizeMenuTurned(MainWindow window, Fev.PdfUtility.ViewModels.MainViewModel model)
    {
        var page = model.Pages[1];
        foreach (var turn in new[] { 0, 90, 180, 270 })
        {
            if (turn > 0) model.Rotate([page], turn);
            var start = page.State;
            foreach (var paper in Papers.All)
            {
                // Hoàn tác xong thì trang không còn được chọn
                window.List.SelectOnly([page]);
                Pump(0.1);
                Check(model.HasSelection && model.Selection.Single() == page, "chưa chọn được trang");
                window.SizeButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Pump(0.1);
                var items = window.OpenMenu!.Items.OfType<MenuItem>().ToList();
                var what = $"Khổ giấy, xoay {start.Rotation}°, {Papers.Name(paper)}";
                var seen = PageLayout.Of(page.State).Final;
                Check(((string)items[0].Header).StartsWith("Khổ hiện tại: " + Papers.Describe(seen)), $"{what}: {items[0].Header}");
                var item = items.Single(m => m.Header as string == Papers.Name(paper));
                Check(Glyph.GetData(item) is not null == (Papers.Match(seen) == paper), what + ": dấu tick");
                if (turn == 270 && paper == Paper.A4Portrait) SnapElement(window.OpenMenu, "1f_menu_size_270.png");
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                window.OpenMenu.IsOpen = false;
                Pump(0.1);
                var after = PageLayout.Of(page.State);
                Check(Papers.Match(after.Final) == paper, $"{what}: ra {Papers.Describe(after.Final)}");
                Check(item.InputGestureText == $"{Math.Round(after.Scale * 100)}%", $"{what}: menu ghi {item.InputGestureText}, thật {after.Scale:P0}");
                if (page.State != start) model.Undo();
                Check(page.State == start, what + ": hoàn tác");
            }
            // Giữ hướng trang: đang thấy ngang thì vẫn ngang
            var wide = PageLayout.Of(start).Final is var f && f.Width > f.Height;
            foreach (var change in new[] { Fev.PdfUtility.ViewModels.SizeChange.A4, Fev.PdfUtility.ViewModels.SizeChange.A3 })
            {
                model.ChangeSize([page], change);
                var final = PageLayout.Of(page.State).Final;
                Check(final.Width > final.Height == wide, $"xoay {start.Rotation}°, {change}: mất hướng trang");
                if (page.State != start) model.Undo();
            }
            if (turn > 0) model.Undo();
        }
    }
}