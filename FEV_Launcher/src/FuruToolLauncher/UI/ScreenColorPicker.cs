using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace FuruToolLauncher.UI;

/// <summary>
/// Lấy màu tại một điểm trên màn hình. Chụp toàn bộ các màn hình rồi cho bấm trên ảnh chụp,
/// nên màu lấy được đúng là màu đang thấy. Dùng WinForms vì cần tọa độ pixel thật trên mọi màn hình.
/// </summary>
public sealed class ScreenColorPicker : Form
{
    private const int WM_DPICHANGED = 0x02E0;
    private static readonly Size LabelSize = new(150, 44);

    private readonly Bitmap _screen;
    private readonly Rectangle _bounds;
    private Point _cursor = new(-1000, -1000);
    private Color? _picked;

    /// <summary>Trả về mã #RRGGBB, hoặc null nếu người dùng nhấn Esc hay bấm chuột phải.</summary>
    public static string? Pick()
    {
        using var picker = new ScreenColorPicker(SystemInformation.VirtualScreen);
        picker.ShowDialog();
        return picker._picked is { } c ? ToHex(c) : null;
    }

    private static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    private ScreenColorPicker(Rectangle bounds)
    {
        _bounds = bounds;
        _screen = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb);
        using (Graphics g = Graphics.FromImage(_screen)) g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);

        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        KeyPreview = true;
        Cursor = Cursors.Cross;
        Text = "Lấy màu trên màn hình";
        Bounds = bounds;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Bounds = _bounds;
        Activate();
        MoveLabel(PointToClient(Cursor.Position));
    }

    /// <summary>Cửa sổ trải trên nhiều màn hình có tỷ lệ khác nhau, không để Windows đổi kích thước của nó.</summary>
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_DPICHANGED) return;
        base.WndProc(ref m);
    }

    private Rectangle LabelAt(Point p)
    {
        // Đổi phía khi gần mép màn hình đang có con trỏ
        Rectangle screen = RectangleToClient(Screen.FromPoint(PointToScreen(p)).Bounds);
        int x = p.X + 20 + LabelSize.Width > screen.Right ? p.X - 20 - LabelSize.Width : p.X + 20;
        int y = p.Y + 20 + LabelSize.Height > screen.Bottom ? p.Y - 20 - LabelSize.Height : p.Y + 20;
        return new Rectangle(new Point(x, y), LabelSize);
    }

    private void MoveLabel(Point p)
    {
        Invalidate(Rectangle.Inflate(LabelAt(_cursor), 2, 2));
        _cursor = p;
        Invalidate(Rectangle.Inflate(LabelAt(_cursor), 2, 2));
    }

    private Color? ColorAt(Point p) =>
        p.X >= 0 && p.Y >= 0 && p.X < _screen.Width && p.Y < _screen.Height ? _screen.GetPixel(p.X, p.Y) : null;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.Location != _cursor) MoveLabel(e.Location);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left) _picked = ColorAt(e.Location);
        Close();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) Close();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImage(_screen, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
        g.CompositingMode = CompositingMode.SourceOver;
        if (ColorAt(_cursor) is not { } color) return;

        Rectangle label = LabelAt(_cursor);
        g.FillRectangle(Brushes.White, label);
        g.DrawRectangle(Pens.Black, label);
        var swatch = new Rectangle(label.X + 7, label.Y + 7, 30, 30);
        using (var brush = new SolidBrush(color)) g.FillRectangle(brush, swatch);
        g.DrawRectangle(Pens.Gray, swatch);
        using var font = new Font("Segoe UI", 18, GraphicsUnit.Pixel);
        g.DrawString(ToHex(color), font, Brushes.Black, label.X + 44, label.Y + 9);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _screen.Dispose();
        base.Dispose(disposing);
    }
}
