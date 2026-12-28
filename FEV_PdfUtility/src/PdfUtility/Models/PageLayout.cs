using System.Windows;
using System.Windows.Media;

namespace Fev.PdfUtility.Models;

/// <summary>
/// Hình học của trang kết quả, dùng chung cho màn hình và khi lưu PDF để hai bên luôn khớp nhau.
/// Thứ tự: cắt vùng in trên trang nguồn → đặt vừa và giữa khổ giấy ra → xoay. Toạ độ đều gốc trên-trái, đơn vị point.
/// </summary>
public readonly record struct PageLayout(Rect Crop, Size Paper, double Scale, Point Offset, int Rotation, Size Final)
{
    public static PageLayout Of(PageState page)
    {
        var crop = page.Crop?.Area ?? new Rect(page.SourceSize);
        var paper = page.Crop?.Output is { } output ? Papers.SizeOf(output) : crop.Size;
        var scale = Math.Min(paper.Width / crop.Width, paper.Height / crop.Height);
        var offset = new Point((paper.Width - crop.Width * scale) / 2, (paper.Height - crop.Height * scale) / 2);
        var rotation = ((page.Rotation % 360) + 360) % 360;
        var final = rotation % 180 == 0 ? paper : new Size(paper.Height, paper.Width);
        return new PageLayout(crop, paper, scale, offset, rotation, final);
    }

    /// <summary>Điểm trên trang nguồn → điểm trên trang kết quả.</summary>
    public Point Map(Point source)
    {
        var u = (source.X - Crop.X) * Scale + Offset.X;
        var v = (source.Y - Crop.Y) * Scale + Offset.Y;
        return Rotation switch
        {
            90 => new Point(Paper.Height - v, u),
            180 => new Point(Paper.Width - u, Paper.Height - v),
            270 => new Point(v, Paper.Width - u),
            _ => new Point(u, v),
        };
    }

    /// <summary>Phép biến đổi trang nguồn → trang kết quả.</summary>
    public Matrix Transform
    {
        get
        {
            var o = Map(new Point(0, 0));
            var x = Map(new Point(1, 0));
            var y = Map(new Point(0, 1));
            return new Matrix(x.X - o.X, x.Y - o.Y, y.X - o.X, y.Y - o.Y, o.X, o.Y);
        }
    }

    /// <summary>Chỗ nội dung vùng in nằm trên trang kết quả. Ngoài chỗ này là lề trắng.</summary>
    public Rect Content
    {
        get
        {
            var a = Map(Crop.TopLeft);
            var b = Map(Crop.BottomRight);
            return new Rect(a, b);
        }
    }
}
