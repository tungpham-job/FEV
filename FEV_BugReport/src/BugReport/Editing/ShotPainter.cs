using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fev.BugReport.Capture;
using Fev.BugReport.Models;

namespace Fev.BugReport.Editing;

/// <summary>Vẽ ảnh và các hình lên một DrawingContext, đơn vị là điểm ảnh của ảnh gốc. Dùng chung cho màn hình sửa và ảnh nhỏ.</summary>
public static class ShotPainter
{
    private static readonly Brush Dark = Fill(MarkColor.Black);
    private static readonly Typeface Bold = new(new FontFamily("Segoe UI, Yu Gothic UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    /// <summary>Ảnh lớn thì nét và chữ to theo, để vẫn đọc được khi thu nhỏ. Tính từ cỡ gốc nên cắt ảnh không làm đổi cỡ chữ.</summary>
    public static double UnitOf(int width, int height) => Math.Clamp(Math.Max(width / 900.0, height / 560.0), 1, 4);

    /// <summary>Phần ảnh được giữ lại, luôn nằm trong ảnh gốc.</summary>
    public static PixelRect Visible(ShotImage image, ShotState state)
    {
        var whole = new PixelRect(0, 0, image.Width, image.Height);
        return state.Crop?.Intersect(whole) is { IsEmpty: false } crop ? crop : whole;
    }

    /// <param name="opacityOf">Độ đậm của hình thứ i (hiện dần, mờ dần trong video); bỏ trống là đậm hẳn.</param>
    public static void Draw(DrawingContext target, ShotImage image, ShotState state, Func<int, double>? opacityOf = null)
    {
        target.DrawImage(image.Bitmap, new Rect(0, 0, image.Width, image.Height));
        var unit = UnitOf(image.Width, image.Height);
        // Vùng che nằm dưới để khung và chữ vẽ chồng lên vẫn thấy được
        // và vùng pixel nằm dưới vùng tô màu, vì pixel lấy từ ảnh gốc nên không được đè lên chỗ đã tô kín
        var marks = state.Marks;
        var labels = NumberLabels(marks, state.NumberStart);
        double OpacityOf(int i) => opacityOf is null ? 1 : Math.Clamp(opacityOf(i), 0, 1);
        if (!state.Layered)
        {
            for (var i = 0; i < marks.Length; i++)
                if (marks[i] is { Kind: MarkKind.Mask, IsPixel: true } && OpacityOf(i) is > 0 and var shade)
                {
                    if (shade < 1) target.PushOpacity(shade);
                    PixelMosaic.Draw(target, image, BoundsOf(marks[i], unit), 16 * unit);
                    if (shade < 1) target.Pop();
                }
            for (var i = 0; i < marks.Length; i++)
                if (marks[i] is { Kind: MarkKind.Mask, IsPixel: false } && OpacityOf(i) is > 0 and var shade)
                {
                    if (shade < 1) target.PushOpacity(shade);
                    target.DrawRectangle(Fill(MarkColor.Of(marks[i])), null, BoundsOf(marks[i], unit));
                    if (shade < 1) target.Pop();
                }
        }

        for (var i = 0; i < marks.Length; i++)
        {
            var mark = marks[i];
            // Vùng che (không chia lớp) đã vẽ ở trên, kèm độ đậm
            var opacity = mark.Kind == MarkKind.Mask && !state.Layered ? 1 : OpacityOf(i);
            if (opacity <= 0) continue;
            // Mờ cả hình một lượt (viền chữ và chữ cùng mờ), không mờ từng nét chồng lên nhau
            if (opacity < 1) target.PushOpacity(opacity);
            switch (mark.Kind)
            {
                case MarkKind.Mask when state.Layered && mark.IsPixel:
                    var area = BoundsOf(mark, unit);
                    PixelMosaic.Draw(target, image, area, 16 * unit);
                    // Pixel lấy từ ảnh gốc, nên tô lại các vùng che kín nằm dưới, để chỗ đã che không bị lộ ra
                    for (var j = 0; j < i; j++)
                        if (marks[j] is { Kind: MarkKind.Mask, IsPixel: false } below && Rect.Intersect(BoundsOf(below, unit), area) is { IsEmpty: false } overlap)
                            target.DrawRectangle(Fill(MarkColor.Of(below)), null, overlap);
                    break;
                case MarkKind.Mask when state.Layered:
                    target.DrawRectangle(Fill(MarkColor.Of(mark)), null, BoundsOf(mark, unit));
                    break;
                case MarkKind.Rect:
                    target.DrawRectangle(null, Line(mark, unit), BoundsOf(mark, unit));
                    break;
                case MarkKind.Arrow:
                    DrawArrow(target, mark, unit);
                    break;
                case MarkKind.Text:
                    var ink = MarkColor.Of(mark);
                    var outline = TextOf(mark, unit).BuildGeometry(new Point(mark.X1, mark.Y1));
                    // Chữ màu sáng thì viền tối, để đọc được trên mọi nền
                    var halo = mark.Edge switch
                    {
                        TextEdge.White => new Pen(Brushes.White, 4 * unit * mark.Size),
                        TextEdge.Black => new Pen(Dark, 2 * unit * mark.Size),
                        TextEdge.None => null,
                        _ => new Pen(MarkColor.IsLight(ink) ? Dark : Brushes.White, 4 * unit * mark.Size),
                    };
                    if (halo is not null)
                    {
                        halo.LineJoin = PenLineJoin.Round;
                        target.DrawGeometry(null, halo, outline);
                    }
                    target.DrawGeometry(Fill(ink), null, outline);
                    break;
                case MarkKind.Number:
                    var center = new Point(mark.X1, mark.Y1);
                    var disc = MarkColor.Of(mark);
                    target.DrawEllipse(Fill(disc), new Pen(Brushes.White, 1.5 * unit), center, 13 * unit, 13 * unit);
                    // Nền sáng thì chữ số tối, để luôn đọc được
                    var label = Layout(labels[i].ToString(CultureInfo.InvariantCulture), 15 * unit, MarkColor.IsLight(disc) ? Dark : Brushes.White);
                    target.DrawText(label, new Point(center.X - label.Width / 2, center.Y - label.Height / 2));
                    break;
            }
            if (opacity < 1) target.Pop();
        }
    }

    /// <summary>Số hiện trên từng hình số, theo thứ tự đặt (Seq) rồi tới vị trí; không phụ thuộc lớp.</summary>
    public static Dictionary<int, int> NumberLabels(Mark[] marks, int start)
    {
        var order = Enumerable.Range(0, marks.Length).Where(i => marks[i].Kind == MarkKind.Number).OrderBy(i => marks[i].Seq).ThenBy(i => i);
        return order.Select((index, rank) => (index, rank)).ToDictionary(p => p.index, p => start + p.rank);
    }

    /// <summary>Ảnh để gửi đi: đã cắt và vùng che ghép cứng vào điểm ảnh, không còn dữ liệu gốc bên dưới.</summary>
    public static BitmapSource Flatten(ShotImage image, ShotState state)
    {
        var area = Visible(image, state);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.PushTransform(new TranslateTransform(-area.X, -area.Y));
            Draw(context, image, state);
        }
        var result = new RenderTargetBitmap(area.Width, area.Height, 96, 96, PixelFormats.Pbgra32);
        result.Render(visual);
        result.Freeze();
        return result;
    }

    public static Rect BoundsOf(Mark mark, double unit)
    {
        switch (mark.Kind)
        {
            case MarkKind.Text:
                var text = TextOf(mark, unit);
                return new Rect(mark.X1, mark.Y1, text.Width, text.Height);
            case MarkKind.Number:
                return new Rect(mark.X1 - 13 * unit, mark.Y1 - 13 * unit, 26 * unit, 26 * unit);
            default:
                return new Rect(new Point(mark.X1, mark.Y1), new Point(mark.X2, mark.Y2));
        }
    }

    private static void DrawArrow(DrawingContext target, Mark mark, double unit)
    {
        var angle = Math.Atan2(mark.Y2 - mark.Y1, mark.X2 - mark.X1);
        var tip = new Point(mark.X2, mark.Y2);
        var head = (9 + 5 * mark.Size) * unit;
        Point Wing(double turn) => new(tip.X - head * Math.Cos(angle + turn), tip.Y - head * Math.Sin(angle + turn));
        var pen = Line(mark, unit);
        target.DrawLine(pen, new Point(mark.X1, mark.Y1), tip);
        target.DrawLine(pen, Wing(0.5), tip);
        target.DrawLine(pen, Wing(-0.5), tip);
    }

    private static Pen Line(Mark mark, double unit) => new(Fill(MarkColor.Of(mark)), 3 * unit * mark.Size) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

    private static FormattedText TextOf(Mark mark, double unit) => Layout(mark.Text, 17 * unit * mark.Size, Dark);

    private static FormattedText Layout(string text, double size, Brush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Bold, size, brush, 1);

    private static Brush Fill(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
