using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Fev.PdfUtility.Models;

namespace Fev.PdfUtility.Views;

/// <summary>
/// Vẽ trang kết quả đúng như khi lưu: vùng in, khổ giấy, xoay, dải che và header/footer.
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
    private static readonly Brush MaskEdge = Freeze(new SolidColorBrush(Color.FromRgb(0xC6, 0x28, 0x28)));

    public PageItem? Page { get => (PageItem?)GetValue(PageProperty); set => SetValue(PageProperty, value); }
    public BitmapSource? Image { get => (BitmapSource?)GetValue(ImageProperty); set => SetValue(ImageProperty, value); }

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
        if (e.PropertyName is nameof(PageItem.State) or nameof(PageItem.Thumbnail) or nameof(PageItem.Overlay)) Rebuild();
    }

    private void Rebuild()
    {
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
            if ((Image ?? page.Thumbnail) is { } image)
            {
                var holder = new Canvas { Width = size.Width, Height = size.Height, Clip = new RectangleGeometry(layout.Content) };
                var picture = new Image
                {
                    Source = image,
                    Width = state.SourceSize.Width,
                    Height = state.SourceSize.Height,
                    Stretch = Stretch.Fill,
                    RenderTransform = new MatrixTransform(layout.Transform),
                };
                RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
                holder.Children.Add(picture);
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
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new Viewbox { Stretch = Stretch.Uniform, Child = canvas },
        };
    }

    /// <summary>Cùng cách đặt với <c>PdfExport.DrawOverlay</c>: dải che trước, chữ sau, cách mép <see cref="HeaderFooter.MarginMm"/>.</summary>
    private static void DrawOverlay(Canvas canvas, Size size, PageOverlay overlay)
    {
        foreach (var (band, top) in new[] { (overlay.Top, true), (overlay.Bottom, false) })
        {
            if (!band.On) continue;
            var h = band.HeightMm * Papers.Mm;
            for (var third = 0; third < 3; third++)
            {
                if (!band.Part(third)) continue;
                var (r, g, b) = band.Rgb;
                var mask = new Rectangle { Width = size.Width / 3 + 0.5, Height = h, Fill = new SolidColorBrush(Color.FromRgb(r, g, b)) };
                if (overlay.ShowMask)
                {
                    mask.Stroke = MaskEdge;
                    mask.StrokeThickness = 0.8;
                    mask.StrokeDashArray = [3, 2];
                }
                Canvas.SetLeft(mask, third * size.Width / 3);
                Canvas.SetTop(mask, top ? 0 : size.Height - h);
                canvas.Children.Add(mask);
            }
        }

        var margin = HeaderFooter.MarginMm * Papers.Mm;
        var line = overlay.FontSize * 1.5;
        for (var row = 0; row < 2; row++)
        {
            var grid = new Grid { Width = Math.Max(0, size.Width - 2 * margin), Height = line };
            for (var col = 0; col < 3; col++)
            {
                var text = overlay.Texts[row * 3 + col];
                if (string.IsNullOrEmpty(text)) continue;
                grid.Children.Add(new TextBlock
                {
                    Text = text,
                    FontFamily = OverlayFont,
                    FontSize = overlay.FontSize,
                    Foreground = Brushes.Black,
                    HorizontalAlignment = col switch { 0 => HorizontalAlignment.Left, 1 => HorizontalAlignment.Center, _ => HorizontalAlignment.Right },
                    VerticalAlignment = row == 0 ? VerticalAlignment.Top : VerticalAlignment.Bottom,
                });
            }
            if (grid.Children.Count == 0) continue;
            Canvas.SetLeft(grid, margin);
            Canvas.SetTop(grid, row == 0 ? margin : size.Height - margin - line);
            canvas.Children.Add(grid);
        }
    }
}
