using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Fev.PdfUtility.Models;
using Fev.PdfUtility.Services;

internal static partial class Program
{
    /// <summary>Cửa sổ Chụp vùng và ảnh chụp: đúng cỡ, đúng như trang đã che / xoay, ghép mảnh không hở.</summary>
    private static void UiCapture(Fev.PdfUtility.Views.MainWindow window, Fev.PdfUtility.ViewModels.MainViewModel model)
    {
        var opening = window.SnapshotAsync();
        Wait(Done(opening));
        var dialog = opening.Result!;
        dialog.Show();
        Pump(1.5);
        Check(!dialog.CopyButton.IsEnabled && !dialog.SaveButton.IsEnabled && dialog.Percent == 100, "lúc mới mở chụp vùng");
        Snap(dialog, "c1_empty.png");

        var area = new Rect(20, 20, 300, 200);
        dialog.Selection = area;
        dialog.Percent = 400;
        Pump(1.5);
        Check(dialog.CopyButton.IsEnabled && dialog.SaveButton.IsEnabled, "chọn vùng rồi phải bấm được Copy, Save");
        Check(System.Text.RegularExpressions.Regex.IsMatch(dialog.FileName, "_trang[567]_400%\\.png$"), "tên file: " + dialog.FileName);
        Check(dialog.Real.Source is BitmapSource && dialog.OverImage.Source is not null, "thiếu hình xem");
        dialog.LookAt(new Point(area.X + 40, area.Y + 40));
        Check(dialog.Real.Source is not null && dialog.Waiting.Visibility != Visibility.Visible, "dời chỗ xem trong phần đã vẽ phải hiện ngay");
        var before = dialog.RealArea();
        dialog.LookAt(new Point(area.Right, area.Bottom));
        Pump(0.5);
        Check(dialog.RealArea() != before && area.Contains(dialog.RealArea()), $"chọn vùng xem: {dialog.RealArea()}");
        var shot = Wait(dialog.CaptureAsync());
        Check(shot.PixelWidth == 1200 && shot.PixelHeight == 800, $"cỡ ảnh {shot.PixelWidth}×{shot.PixelHeight}");
        var path = Path.Combine(_root, dialog.FileName);
        PageCapture.SavePng(shot, path);
        using (var file = File.OpenRead(path))
        {
            var saved = BitmapFrame.Create(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Check(saved.PixelWidth == 1200 && Math.Abs(saved.DpiX - 288) < 1, $"file PNG {saved.PixelWidth} px, {saved.DpiX} dpi");
        }
        dialog.LookAt(new Point(60, 45));
        Pump(0.5);
        Snap(dialog, "c2_fit.png");

        // Hình mẫu và ô Xem thật giãn theo cửa sổ, Xem thật nằm ngay dưới hình mẫu và chạm đáy cột phải
        void Fitted(string what)
        {
            Pump(0.8);
            var over = dialog.Over.TransformToAncestor(dialog.SidePanel).TransformBounds(new Rect(dialog.Over.RenderSize));
            var real = dialog.RealFrame.TransformToAncestor(dialog.SidePanel).TransformBounds(new Rect(dialog.RealFrame.RenderSize));
            Check(real.Top - over.Bottom is > 0 and < 45, $"{what}: Xem thật cách hình mẫu {real.Top - over.Bottom:0}");
            Check(dialog.Side.ScrollableHeight < 1 && dialog.Side.ViewportHeight - real.Bottom < 4, $"{what}: còn trống {dialog.Side.ViewportHeight - real.Bottom:0}, cuộn {dialog.Side.ScrollableHeight:0}");
            Check(over.Right <= dialog.SidePanel.ActualWidth + 0.5 && dialog.OverImage.Source is not null, $"{what}: hình mẫu lọt ra ngoài cột");
        }

        dialog.Selection = new Rect(40, 40, 120, 120);
        Fitted("vùng vuông");
        var (thumb, frame) = (dialog.Over.ActualHeight, dialog.RealFrame.ActualHeight);
        Check(thumb > 180 && frame >= 200, $"hình mẫu {thumb:0}, Xem thật {frame:0}");
        Snap(dialog, "c4_square.png");
        (dialog.Width, dialog.Height) = (1500, 980);
        Fitted("cửa sổ lớn");
        Check(dialog.Over.ActualHeight > thumb + 60, $"cửa sổ lớn mà hình mẫu chỉ {dialog.Over.ActualHeight:0}");
        dialog.Selection = new Rect(40, 40, 400, 90);
        Fitted("vùng ngang");
        Check(dialog.RealFrame.ActualHeight > 300, $"vùng ngang: Xem thật phải lấp chỗ trống, đang {dialog.RealFrame.ActualHeight:0}");
        Snap(dialog, "c5_wide.png");
        (dialog.Width, dialog.Height) = (1200, 780);
        Fitted("thu lại");
        dialog.Selection = area;
        Pump(0.5);
        Check(!dialog.FitButton.IsEnabled && !dialog.HBar.IsVisible && !dialog.VBar.IsVisible, "100% thì Vừa trang phải mờ, không có thanh cuộn");
        dialog.ZoomTo(6, new Point(150, 150));
        Pump(1.5);
        Check(dialog.Zoom == 6 && dialog.Detail.Source is not null, "phóng to trang trong cửa sổ chụp");
        Check(dialog.FitButton.IsEnabled && dialog.HBar.IsVisible && dialog.VBar is { IsVisible: true, Value: > 0 }, "đã phóng thì Vừa trang bấm được, có thanh cuộn");
        Snap(dialog, "c2_selected.png");

        dialog.Selection = new Rect(0, 0, 10000, 10000);
        dialog.Percent = 6400;
        Pump(0.5);
        Check(!dialog.CopyButton.IsEnabled && !dialog.SaveButton.IsEnabled && dialog.Warning.Visibility == Visibility.Visible, "ảnh quá lớn phải chặn");
        Snap(dialog, "c3_too_large.png");
        dialog.Close();

        // Ảnh chụp đúng như trang đã che và xoay
        var page = model.Pages[4];
        var cover = new Rect(100, 100, 60, 40);
        var state = page.State with { Rotation = 90, Masks = [new PageMask(1, cover, MaskMethod.Color, default, "#FF0000", MaskScope.ThisPage)] };
        var built = PageCapture.BuildAsync(model.Source, new ExportPage(state, null));
        Wait(Done(built));
        var seen = MaskGeometry.ToFinal(PageLayout.Of(state), cover);
        var red = Wait(PageCapture.RenderAsync(built.Result, seen, 2));
        var pixel = new byte[3];
        red.CopyPixels(new Int32Rect(red.PixelWidth / 2, red.PixelHeight / 2, 1, 1), pixel, 3, 0);
        Check(pixel[2] > 230 && pixel[1] < 30 && pixel[0] < 30, $"vùng che trong ảnh chụp: B{pixel[0]} G{pixel[1]} R{pixel[2]}");

        // Ảnh rộng hơn một mảnh: phần sau mốc 4096 phải trùng với khi vẽ riêng phần đó
        var wide = Wait(PageCapture.RenderAsync(built.Result, new Rect(seen.X - 40, seen.Y - 10, 100, 30), 64));
        var tail = Wait(PageCapture.RenderAsync(built.Result, new Rect(seen.X + 24, seen.Y - 10, 36, 30), 64));
        Check(wide.PixelWidth == 6400 && wide.PixelHeight == 1920 && tail.PixelWidth == 2304, $"ảnh ghép {wide.PixelWidth}×{wide.PixelHeight}");
        byte[] a = new byte[2304 * 3 * 1920], b = new byte[a.Length];
        wide.CopyPixels(new Int32Rect(4096, 0, 2304, 1920), a, 2304 * 3, 0);
        tail.CopyPixels(b, 2304 * 3, 0);
        var differ = a.Zip(b).Count(x => Math.Abs(x.First - x.Second) > 40);
        Check(differ < a.Length / 500, $"ghép mảnh lệch {differ} / {a.Length}");

        static async Task<bool> Done(Task task)
        {
            await task;
            return true;
        }
    }
}
