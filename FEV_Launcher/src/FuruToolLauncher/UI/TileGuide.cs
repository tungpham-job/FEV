using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace FuruToolLauncher.UI;

/// <summary>Lớp phủ vẽ viền các ô của launcher và số đo của ô. Vẽ đè lên nên không làm ô đổi kích thước.</summary>
public sealed class TileGuide : FrameworkElement
{
    private const double LabelHeight = 18, LabelPadding = 7;

    private LauncherView? _view;
    private string _label = "";

    public IReadOnlyList<Rect> Used { get; private set; } = [];
    public IReadOnlyList<Rect> Empty { get; private set; } = [];

    public void Draw(IReadOnlyList<Rect> used, IReadOnlyList<Rect> empty, string label, LauncherView view)
    {
        (Used, Empty, _label, _view) = (used, empty, label, view);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_view is null) return;
        // Ô cuộn ra ngoài không được vẽ đè lên hàng tab
        dc.PushClip(new RectangleGeometry(new Rect(RenderSize)));
        dc.PushOpacity(0.4);
        DrawCells(dc, Empty, _view.TextBrush);
        dc.Pop();
        DrawCells(dc, Used, _view.HighlightBrush);
        dc.Pop();
        DrawLabel(dc);
    }

    private void DrawCells(DrawingContext dc, IReadOnlyList<Rect> cells, Brush brush)
    {
        var pen = new Pen(brush, 1) { DashStyle = new DashStyle([3, 3], 0) };
        pen.Freeze();
        foreach (Rect cell in cells.Where(c => c.Bottom > 0 && c.Top < ActualHeight && c.Width > 1))
            dc.DrawRoundedRectangle(null, pen, new Rect(cell.X + 0.5, cell.Y + 0.5, cell.Width - 1, cell.Height - 1), 6, 6);
    }

    private void DrawLabel(DrawingContext dc)
    {
        Rect first = Used.Concat(Empty).Where(c => c.Top >= 0).DefaultIfEmpty(Rect.Empty).First();
        if (first.IsEmpty || _view!.HighlightBrush is not SolidColorBrush highlight) return;
        var text = new FormattedText(_label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Arial"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 12,
            ColorMath.Frozen(ColorMath.TextOn(highlight.Color)), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        double width = Math.Ceiling(text.Width) + 2 * LabelPadding;
        // Phía trên ô là tên nhóm thì đặt nhãn ở bên phải để không che tên
        double x = first.Top > LabelHeight ? first.Right - width : first.X, y = Math.Round(first.Y - LabelHeight * 0.45);
        dc.DrawRoundedRectangle(highlight, null, new Rect(x, y, width, LabelHeight), 4, 4);
        dc.DrawText(text, new Point(x + LabelPadding, y + (LabelHeight - text.Height) / 2));
    }
}
