using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Fev.PdfUtility.Models;

namespace Fev.PdfUtility.Views;

/// <summary>
/// Vẽ trang kết quả đúng như khi lưu: vùng in, khổ giấy, xoay, vùng che và header/footer.
/// Dùng chung <see cref="PageLayout"/> với phần ghi PDF. Toạ độ bên trong tính bằng point rồi thu phóng cho vừa ô.
/// </summary>
public sealed class PageView : Decorator
{
    public static readonly DependencyProperty PageProperty =
        DependencyProperty.Register(nameof(Page), typeof(PageItem), typeof(PageView), new PropertyMetadata(null, OnPageChanged));

    /// <summary>Ảnh nét hơn ảnh thu nhỏ (xem lớn). Null thì dùng ảnh thu nhỏ của trang.</summary>
    public static readonly DependencyProperty ImageProperty =
        DependencyProperty.Register(nameof(Image), typeof(BitmapSource), typeof(PageView), new PropertyMetadata(null, (d, _) => ((PageView)d).Rebuild()));

    private static readonly Brush Waiting = Freeze(new SolidColorBrush(Color.FromRgb(0xF1, 0xF3, 0xF6)));
    private static readonly Brush Frame = Freeze(new SolidColorBrush(Color.FromRgb(0x2F, 0x31, 0x36)));
    /// <summary>Cùng thứ tự font với <see cref="Services.TextRuns"/>: thiếu ký tự thì WPF tự lấy ở font sau.</summary>
    private static readonly FontFamily OverlayFont = new(string.Join(", ", Services.TextRuns.Families));
    private static readonly FontFamily MainFont = new(HeaderFooter.FontFamily);

    public PageItem? Page { get => (PageItem?)GetValue(PageProperty); set => SetValue(PageProperty, value); }
    public BitmapSource? Image { get => (BitmapSource?)GetValue(ImageProperty); set => SetValue(ImageProperty, value); }

    /// <summary>Có viền quanh trang không. Hộp thoại Che bỏ viền để khung vùng che khớp đúng từng điểm với trang.</summary>
    public bool Framed { get; set; } = true;

    // Ảnh nét của riêng một phần trang nguồn (khi phóng sâu), nằm trên ảnh cả trang và dưới vùng che
    private readonly Image _detail = new() { Stretch = Stretch.Fill };
    private Canvas? _sheet;

    /// <summary>Ảnh đang đặt cho phần phóng sâu; null khi ảnh cả trang đã đủ nét.</summary>
    public BitmapSource? Detail => _detail.Source as BitmapSource;

    /// <summary>Đặt ảnh nét cho phần <paramref name="area"/> của trang nguồn (point). Không dựng lại cả trang.</summary>
    public void ShowDetail(BitmapSource? image, Rect area = default)
    {
        _detail.Source = image;
        if (image is null) return;
        Canvas.SetLeft(_detail, area.X);
        Canvas.SetTop(_detail, area.Y);
        _detail.Width = area.Width;
        _detail.Height = area.Height;
    }

    /// <summary>
    /// Phần trang nguồn (point) đang nằm trong ô <paramref name="view"/> của <paramref name="ancestor"/>, và số điểm trên màn hình
    /// (chưa nhân DPI) mà một point của trang nguồn đang chiếm. Null khi trang chưa có ảnh hoặc không có phần nào trong ô.
    /// </summary>
    public (Rect Area, double Scale)? VisibleSource(Visual ancestor, Rect view)
    {
        if (_sheet is null || !_sheet.IsDescendantOf(ancestor)) return null;
        if (_sheet.TransformToAncestor(ancestor) is not { Inverse: { } back } to) return null;
        var area = Rect.Intersect(back.TransformBounds(view), new Rect(0, 0, _sheet.Width, _sheet.Height));
        if (area.IsEmpty || area.Width <= 0 || area.Height <= 0) return null;
        var unit = to.Transform(new Point(1, 0)) - to.Transform(new Point(0, 0));
        return (area, unit.Length);
    }

    private static T Freeze<T>(T brush) where T : Freezable
    {
        brush.Freeze();
        return brush;
    }

    private static void OnPageChanged(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        var view = (PageView)target;
        if (e.OldValue is PageItem old) PropertyChangedEventManager.RemoveHandler(old, view.OnPagePropertyChanged, "");
        if (e.NewValue is PageItem page) PropertyChangedEventManager.AddHandler(page, view.OnPagePropertyChanged, "");
        view.Rebuild();
    }

    private void OnPagePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PageItem.State) or nameof(PageItem.Thumbnail) or nameof(PageItem.Sharp) or nameof(PageItem.Overlay)) Rebuild();
    }

    private void Rebuild()
    {
        // Tấm cũ còn giữ ảnh phần phóng sâu, phải gỡ ra mới gắn được vào tấm mới
        _sheet?.Children.Remove(_detail);
        _sheet = null;
        if (Page is not { } page)
        {
            Child = null;
            return;
        }
        var state = page.State;
        var layout = PageLayout.Of(state);
        var size = layout.Final;
        var canvas = new Canvas { Width = size.Width, Height = size.Height, Background = Brushes.White, ClipToBounds = true };

        if (!state.IsBlank)
        {
            if ((Image ?? page.Sharp ?? page.Thumbnail) is { } image)
            {
                // Thu nhỏ / dời trang gốc: cả khung nội dung đi theo, chữ header/footer đứng yên
                var shift = page.Overlay?.Shift;
                var shown = shift?.Kept(layout.Content, size, page.Overlay!.Margins) ?? layout.Content;
                var holder = new Canvas { Width = size.Width, Height = size.Height, Clip = shown.IsEmpty ? Geometry.Empty : new RectangleGeometry(shown) };
                if (shift is not null) holder.RenderTransform = new MatrixTransform(shift.Transform(size));
                // Trang nguồn và vùng che cùng nằm trên một tấm, biến đổi một lần theo vùng in / khổ / xoay
                var sheet = new Canvas
                {
                    Width = state.SourceSize.Width,
                    Height = state.SourceSize.Height,
                    RenderTransform = new MatrixTransform(layout.Transform),
                };
                var picture = new Image { Source = image, Width = state.SourceSize.Width, Height = state.SourceSize.Height, Stretch = Stretch.Fill };
                RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
                sheet.Children.Add(picture);
                sheet.Children.Add(_detail);
                _sheet = sheet;
                foreach (var mask in state.Masks ?? []) DrawMask(sheet, image, state.SourceSize, mask);
                holder.Children.Add(sheet);
                canvas.Children.Add(holder);
            }
            else
            {
                var content = layout.Content;
                var waiting = new Rectangle { Width = content.Width, Height = content.Height, Fill = Waiting };
                Canvas.SetLeft(waiting, content.X);
                Canvas.SetTop(waiting, content.Y);
                canvas.Children.Add(waiting);
            }
        }

        if (page.Overlay is { } overlay) DrawOverlay(canvas, size, overlay);

        Child = new Border
        {
            BorderBrush = Frame,
            BorderThickness = new Thickness(Framed ? 1 : 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new Viewbox { Stretch = Stretch.Uniform, Child = canvas },
        };
    }

    /// <summary>
    /// Vùng che trên ảnh trang nguồn. Tô nền / lấy nền tính từ chính ảnh đang hiện. Chữ bị xoá thì đã mất sẵn trong ảnh
    /// (<see cref="Services.PageRender"/> vẽ từ trang đã xoá chữ thật), nên không vẽ gì thêm.
    /// </summary>
    private static void DrawMask(Canvas sheet, BitmapSource image, Size sourceSize, PageMask mask)
    {
        var a = mask.Area;
        if (mask.Method == MaskMethod.Color)
        {
            var (r, g, b) = mask.Rgb;
            var rect = new Rectangle { Width = a.Width, Height = a.Height, Fill = new SolidColorBrush(Color.FromRgb(r, g, b)) };
            Canvas.SetLeft(rect, a.X);
            Canvas.SetTop(rect, a.Y);
            sheet.Children.Add(rect);
            return;
        }
        if (Services.MaskPaint.Paint(image, new Rect(sourceSize), mask) is not { } pixels) return;
        var picture = new Image { Source = pixels.ToBitmap(), Width = pixels.Area.Width, Height = pixels.Area.Height, Stretch = Stretch.Fill };
        Canvas.SetLeft(picture, pixels.Area.X);
        Canvas.SetTop(picture, pixels.Area.Y);
        sheet.Children.Add(picture);
    }

    /// <summary>Cùng cách đặt với <c>PdfExport.DrawOverlay</c>: chữ cách mép theo <see cref="PageOverlay.Margins"/>, ô giữa nằm giữa lề trái và phải.</summary>
    private static void DrawOverlay(Canvas canvas, Size size, PageOverlay overlay)
    {
        double top = overlay.Margins.Top * Papers.Mm, bottom = overlay.Margins.Bottom * Papers.Mm;
        double left = overlay.Margins.Left * Papers.Mm, right = overlay.Margins.Right * Papers.Mm;
        var ascent = overlay.FontSize * MainFont.Baseline;
        var descent = overlay.FontSize * (MainFont.LineSpacing - MainFont.Baseline);
        for (var i = 0; i < 6; i++)
        {
            if (string.IsNullOrEmpty(overlay.Texts[i])) continue;
            var text = OverlayText(overlay.Texts[i], overlay.FontSize);
            var width = text.DesiredSize.Width;
            Canvas.SetLeft(text, (i % 3) switch { 0 => left, 1 => (left + size.Width - right - width) / 2, _ => size.Width - right - width });
            // Chữ Nhật làm dòng cao hơn, nên đặt theo đường chân chữ như khi ghi PDF
            Canvas.SetTop(text, (i < 3 ? top + ascent : size.Height - bottom - descent) - text.BaselineOffset);
            canvas.Children.Add(text);
        }
    }

    private static TextBlock OverlayText(string text, double fontSize)
    {
        var block = new TextBlock { Text = text, FontFamily = OverlayFont, FontSize = fontSize, Foreground = Brushes.Black };
        block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return block;
    }

    /// <summary>Header (hoặc <paramref name="footer"/>) có đè lên nhau hay tràn khỏi lề trên trang khổ <paramref name="size"/> không.</summary>
    public static bool TooLong(PageOverlay overlay, bool footer, Size size)
    {
        var widths = overlay.Texts.Skip(footer ? 3 : 0).Take(3).Select(t => t.Length == 0 ? 0 : OverlayText(t, overlay.FontSize).DesiredSize.Width).ToArray();
        if (widths.All(w => w == 0)) return false;
        var room = size.Width - (overlay.Margins.Left + overlay.Margins.Right) * Papers.Mm;
        return widths[1] > 0 ? widths[1] / 2 + Math.Max(widths[0], widths[2]) > room / 2 : widths[0] + widths[2] > room;
    }

    /// <summary>Chỗ trang (khổ <paramref name="page"/>) nằm khi khung này rộng <paramref name="view"/>, không tính viền.</summary>
    public Rect PageRect(Size view, Size page)
    {
        double edge = Framed ? 1 : 0;
        var scale = Math.Max(0, Math.Min((view.Width - 2 * edge) / page.Width, (view.Height - 2 * edge) / page.Height));
        double width = page.Width * scale, height = page.Height * scale;
        return new Rect((view.Width - width) / 2, (view.Height - height) / 2, width, height);
    }
}