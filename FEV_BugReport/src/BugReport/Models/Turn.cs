using Fev.BugReport.Capture;

namespace Fev.BugReport.Models;

/// <summary>
/// Xoay ảnh, video theo bội số 90° chiều kim đồng hồ: đổi kích thước, chép điểm ảnh, và đổi toạ độ hình vẽ, khung cắt, chú thích.
/// Toạ độ hình vẽ luôn tính trên ảnh đang hiển thị (đã xoay), nên xoay thì đổi toạ độ theo, mọi phần sửa khác giữ nguyên cách làm.
/// </summary>
public static class Turn
{
    /// <summary>Đưa góc về 0, 90, 180 hoặc 270.</summary>
    public static int Normalize(int degrees) => ((degrees % 360) + 360) % 360 / 90 * 90;

    /// <summary>Kích thước sau khi xoay: 90° và 270° đổi chiều rộng với chiều cao.</summary>
    public static (int Width, int Height) Size(int width, int height, int degrees) =>
        Normalize(degrees) is 90 or 270 ? (height, width) : (width, height);

    /// <summary>
    /// Chép điểm ảnh 32 bit (dòng dưới cùng trước, như khung hình video) từ <paramref name="source"/> cỡ w×h sang <paramref name="target"/> đã xoay.
    /// </summary>
    public static void Pixels(byte[] source, int width, int height, byte[] target, int degrees)
    {
        var turn = Normalize(degrees);
        var (ow, oh) = Size(width, height, turn);
        var src = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, int>(source.AsSpan());
        var dst = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, int>(target.AsSpan());
        for (var oy = 0; oy < oh; oy++)
        {
            // Dòng dưới cùng trước: dòng oy (tính từ trên) nằm ở vị trí oh - 1 - oy
            var row = (oh - 1 - oy) * ow;
            for (var ox = 0; ox < ow; ox++)
            {
                int sx, sy;
                switch (turn)
                {
                    case 90: sx = oy; sy = height - 1 - ox; break;
                    case 180: sx = width - 1 - ox; sy = height - 1 - oy; break;
                    case 270: sx = width - 1 - oy; sy = ox; break;
                    default: sx = ox; sy = oy; break;
                }
                dst[row + ox] = src[(height - 1 - sy) * width + sx];
            }
        }
    }

    /// <summary>Điểm (x, y) trên ảnh cỡ w×h sau khi xoay thêm <paramref name="degrees"/>.</summary>
    public static (double X, double Y) Point(double x, double y, double width, double height, int degrees) => Normalize(degrees) switch
    {
        90 => (height - y, x),
        180 => (width - x, height - y),
        270 => (y, width - x),
        _ => (x, y),
    };

    /// <summary>
    /// Hình vẽ sau khi xoay cả ảnh. Khung, vùng che: hai góc (sắp lại trái trên, phải dưới); mũi tên: hai đầu; số: tâm;
    /// chữ vẫn nằm ngang, góc trái trên đặt sao cho chữ ở đúng chỗ cũ trên ảnh đã xoay.
    /// </summary>
    public static Mark Marked(Mark mark, double width, double height, int degrees, double textWidth = 0, double textHeight = 0)
    {
        if (Normalize(degrees) == 0) return mark;
        var (x1, y1) = Point(mark.X1, mark.Y1, width, height, degrees);
        var (x2, y2) = Point(mark.X2, mark.Y2, width, height, degrees);
        switch (mark.Kind)
        {
            case MarkKind.Rect or MarkKind.Mask:
                return mark with { X1 = Math.Min(x1, x2), Y1 = Math.Min(y1, y2), X2 = Math.Max(x1, x2), Y2 = Math.Max(y1, y2) };
            case MarkKind.Arrow:
                return mark with { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2 };
            case MarkKind.Text:
                // Xoay tâm của khung chữ rồi đặt lại khung chữ (không xoay chữ) quanh tâm mới
                var (cx, cy) = Point(mark.X1 + textWidth / 2, mark.Y1 + textHeight / 2, width, height, degrees);
                return mark with { X1 = cx - textWidth / 2, Y1 = cy - textHeight / 2 };
            default:
                return mark with { X1 = x1, Y1 = y1 };
        }
    }

    /// <summary>Khung cắt sau khi xoay cả ảnh.</summary>
    public static PixelRect Crop(PixelRect rect, int width, int height, int degrees)
    {
        var (x1, y1) = Point(rect.X, rect.Y, width, height, degrees);
        var (x2, y2) = Point(rect.Right, rect.Bottom, width, height, degrees);
        int left = (int)Math.Round(Math.Min(x1, x2)), top = (int)Math.Round(Math.Min(y1, y2));
        return new PixelRect(left, top, (int)Math.Round(Math.Max(x1, x2)) - left, (int)Math.Round(Math.Max(y1, y2)) - top);
    }
}
