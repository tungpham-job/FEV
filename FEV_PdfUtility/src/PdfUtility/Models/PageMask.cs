using System.Windows;
using System.Windows.Media;

namespace Fev.PdfUtility.Models;

/// <summary>Cách che một vùng.</summary>
public enum MaskMethod
{
    /// <summary>Xoá thật chữ nằm trong vùng khỏi nội dung trang. Nền, hình, đường kẻ giữ nguyên.</summary>
    EraseText,
    /// <summary>Tô vùng bằng màu lấy ở mép vùng, chuyển màu mượt.</summary>
    FillAround,
    /// <summary>Chép mảng nền ngay bên cạnh đè lên vùng.</summary>
    CopyNearby,
    /// <summary>Một màu phẳng.</summary>
    Color,
}

/// <summary>Phía lấy nền của <see cref="MaskMethod.CopyNearby"/>.</summary>
public enum MaskSide { Left, Right, Up, Down }

/// <summary>Phạm vi của một vùng che: chỉ một trang, một số trang, hay mọi trang.</summary>
public enum MaskScope { ThisPage, Pages, All }

/// <summary>
/// Một vùng che trên một trang. <see cref="Area"/> là toạ độ trên trang nguồn như khi xem (point, gốc trên-trái, chưa cắt / xoay thêm),
/// nên vùng che luôn bám đúng nội dung cũ dù sau đó trang bị xoay hay đổi vùng in. <see cref="Side"/> cũng theo hướng trang nguồn.
/// Các trang có chung <see cref="Group"/> là cùng một vùng trong hộp thoại Che.
/// </summary>
public sealed record PageMask(int Group, Rect Area, MaskMethod Method, MaskSide Side, string Color, MaskScope Scope)
{
    public const string White = "#FFFFFF";

    /// <summary>Màu dạng (đỏ, xanh lá, xanh dương); mã sai thì là trắng.</summary>
    public (byte R, byte G, byte B) Rgb => ParseColor(Color);

    public static (byte R, byte G, byte B) ParseColor(string color) =>
        color.Length == 7 && color[0] == '#' && int.TryParse(color[1..], System.Globalization.NumberStyles.HexNumber, null, out var v)
            ? ((byte)(v >> 16), (byte)(v >> 8), (byte)v)
            : ((byte)255, (byte)255, (byte)255);

    /// <summary>Có cần ảnh nền (vẽ lại từ trang) để che không.</summary>
    public bool NeedsPixels => Method is MaskMethod.FillAround or MaskMethod.CopyNearby;

    /// <summary>Vùng lấy nền của <see cref="MaskMethod.CopyNearby"/>: vùng che dời đúng một lần cỡ của nó về phía <see cref="Side"/>.</summary>
    public static Rect Nearby(Rect area, MaskSide side) => side switch
    {
        MaskSide.Left => new Rect(area.X - area.Width, area.Y, area.Width, area.Height),
        MaskSide.Right => new Rect(area.X + area.Width, area.Y, area.Width, area.Height),
        MaskSide.Up => new Rect(area.X, area.Y - area.Height, area.Width, area.Height),
        _ => new Rect(area.X, area.Y + area.Height, area.Width, area.Height),
    };
}

/// <summary>Đổi toạ độ vùng che giữa trang kết quả (đang thấy) và trang nguồn của một trang.</summary>
public static class MaskGeometry
{
    /// <summary>Vùng trên trang kết quả → trang nguồn như khi xem.</summary>
    public static Rect ToSource(PageLayout layout, Rect final)
    {
        var m = layout.Transform;
        if (!m.HasInverse) return final;
        m.Invert();
        return Bounds(m, final);
    }

    /// <summary>Vùng trên trang nguồn → trang kết quả.</summary>
    public static Rect ToFinal(PageLayout layout, Rect source) => Bounds(layout.Transform, source);

    /// <summary>Hướng trên trang kết quả → hướng trên trang nguồn (và ngược lại khi <paramref name="toSource"/> là false).</summary>
    public static MaskSide MapSide(PageLayout layout, MaskSide side, bool toSource)
    {
        var m = layout.Transform;
        if (toSource && m.HasInverse) m.Invert();
        var v = side switch { MaskSide.Left => new Vector(-1, 0), MaskSide.Right => new Vector(1, 0), MaskSide.Up => new Vector(0, -1), _ => new Vector(0, 1) };
        var w = m.Transform(v);
        return Math.Abs(w.X) >= Math.Abs(w.Y) ? (w.X < 0 ? MaskSide.Left : MaskSide.Right) : (w.Y < 0 ? MaskSide.Up : MaskSide.Down);
    }

    /// <summary>
    /// Vùng vẽ trên trang khổ <paramref name="reference"/> đặt lên trang khổ <paramref name="size"/>: giữ khoảng cách tới góc gần nhất,
    /// nên trang khác khổ (A3 / A4) vẫn che đúng chỗ số trang ở mép.
    /// </summary>
    public static Rect Anchor(Rect area, Size reference, Size size)
    {
        if (Math.Abs(reference.Width - size.Width) < 0.5 && Math.Abs(reference.Height - size.Height) < 0.5) return area;
        var x = area.X + area.Width / 2 < reference.Width / 2 ? area.X : size.Width - (reference.Width - area.X);
        var y = area.Y + area.Height / 2 < reference.Height / 2 ? area.Y : size.Height - (reference.Height - area.Y);
        var w = Math.Min(area.Width, size.Width);
        var h = Math.Min(area.Height, size.Height);
        return new Rect(Math.Clamp(x, 0, size.Width - w), Math.Clamp(y, 0, size.Height - h), w, h);
    }

    private static Rect Bounds(Matrix m, Rect r)
    {
        var a = m.Transform(r.TopLeft);
        var b = m.Transform(r.BottomRight);
        return new Rect(a, b);
    }
}
