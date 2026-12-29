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