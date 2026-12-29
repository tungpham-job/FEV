namespace Fev.BugReport.Capture;

/// <summary>
/// Vẽ vòng làm nổi con trỏ và vòng click lên khung hình (32 bit BGRX, mỗi dòng <c>stride</c> byte, dòng trên cùng trước).
/// Chỉ đụng tới vùng nhỏ quanh tâm vòng, nên không làm máy nặng hơn.
/// </summary>
public static class CursorPainter
{
    /// <summary>Viền vòng làm nổi: vàng #F5B400, đặc.</summary>
    public static readonly (byte R, byte G, byte B) Ring = (0xF5, 0xB4, 0x00);

    /// <summary>Phần tô bên trong: vàng #FFD600, đậm nhất 45% sát viền, nhạt dần, trong suốt từ 40% bán kính vào tâm.</summary>
    public static readonly (byte R, byte G, byte B) Fill = (0xFF, 0xD6, 0x00);
    public const double FillStrength = 0.45, ClearInside = 0.4;

    public static readonly (byte R, byte G, byte B) LeftClick = (0xE5, 0x39, 0x35);
    public static readonly (byte R, byte G, byte B) RightClick = (0x1E, 0x88, 0xE5);

    /// <summary>Vòng click loang ra rồi mờ đi trong khoảng này.</summary>
    public static readonly TimeSpan ClickLife = TimeSpan.FromSeconds(0.5);

    /// <summary>
    /// Vòng làm nổi (mức B đã duyệt): viền vàng dày <paramref name="border"/>, tô vàng nhạt dần từ viền vào tới 40% bán kính,
    /// giữa trong suốt để chữ, nút dưới con trỏ vẫn đọc được.
    /// </summary>
    public static void Highlight(Span<byte> pixels, int width, int height, int stride, double centerX, double centerY, double radius, double border)
    {
        Paint(pixels, width, height, stride, centerX, centerY, radius, (distance, inner) =>
        {
            var t = Math.Clamp((distance / radius - ClearInside) / (1 - ClearInside), 0, 1);
            return [(Fill, FillStrength * t * inner), (Ring, Band(distance, radius, border))];
        });
    }

    /// <summary>Vòng click ở tuổi <paramref name="age"/> (0 vừa bấm, 1 hết): to dần từ 30% tới đủ bán kính, mờ dần.</summary>
    public static void Click(Span<byte> pixels, int width, int height, int stride, double centerX, double centerY, double radius, double border, double age, bool right)
    {
        if (age is < 0 or >= 1) return;
        var size = radius * (0.3 + 0.7 * age);
        var strength = 0.9 * (1 - age);
        var color = right ? RightClick : LeftClick;
        Paint(pixels, width, height, stride, centerX, centerY, size, (distance, _) => [(color, strength * Band(distance, size, border))]);
    }

    /// <summary>Độ phủ của viền dày <paramref name="border"/> sát mép vòng bán kính <paramref name="radius"/>, làm mịn mép 1 điểm ảnh.</summary>
    private static double Band(double distance, double radius, double border) =>
        Math.Clamp(radius - distance + 0.5, 0, 1) * Math.Clamp(distance - (radius - border) + 0.5, 0, 1);

    private static void Paint(Span<byte> pixels, int width, int height, int stride, double centerX, double centerY, double radius,
        Func<double, double, ((byte R, byte G, byte B) Color, double Alpha)[]> layers)
    {
        var left = Math.Max(0, (int)Math.Floor(centerX - radius - 1));
        var right = Math.Min(width - 1, (int)Math.Ceiling(centerX + radius + 1));
        var top = Math.Max(0, (int)Math.Floor(centerY - radius - 1));
        var bottom = Math.Min(height - 1, (int)Math.Ceiling(centerY + radius + 1));
        for (var y = top; y <= bottom; y++)
        {
            var row = y * stride;
            for (var x = left; x <= right; x++)
            {
                var distance = Math.Sqrt((x + 0.5 - centerX) * (x + 0.5 - centerX) + (y + 0.5 - centerY) * (y + 0.5 - centerY));
                if (distance > radius + 0.5) continue;
                // Phần tô chỉ ở trong mép ngoài, mép làm mịn
                var inner = Math.Clamp(radius - distance + 0.5, 0, 1);
                var i = row + x * 4;
                foreach (var ((r, g, b), alpha) in layers(distance, inner))
                {
                    if (alpha <= 0) continue;
                    pixels[i] = Blend(pixels[i], b, alpha);
                    pixels[i + 1] = Blend(pixels[i + 1], g, alpha);
                    pixels[i + 2] = Blend(pixels[i + 2], r, alpha);
                }
            }
        }
    }

    private static byte Blend(byte under, byte over, double alpha) => (byte)Math.Round(under + (over - under) * Math.Min(1, alpha));
}
