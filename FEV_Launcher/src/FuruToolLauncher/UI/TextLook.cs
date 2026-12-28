using System.Windows.Media;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>Màu chữ launcher đang dùng và nền mà chữ nằm trên đó.</summary>
/// <param name="Surface">Màu trung bình của nền mắt nhìn thấy: màu nền phủ lên những gì ở phía sau.</param>
/// <param name="Score">1 là mọi chỗ đều dễ đọc, càng nhỏ càng khó đọc; null khi nền trong mà chưa biết phía sau có gì.</param>
public sealed record TextLook(Color Text, Color Surface, double? Score)
{
    /// <summary>Từ mức này trở lên thì coi là dễ đọc ở mọi chỗ.</summary>
    public const double Readable = 0.95;
    /// <summary>Thấp hơn mức này thì nền lẫn lộn sáng tối, không màu chữ nào đọc được ở khắp nơi.</summary>
    private const double Mixed = 0.8;
    /// <summary>Màu kia phải hơn chừng này mới đổi, để chữ không nhấp nháy khi phía sau thay đổi liên tục.</summary>
    private const double Margin = 0.05;

    /// <param name="behind">Các điểm màu phía sau launcher; null khi chưa biết.</param>
    /// <param name="current">Màu chữ đang dùng, được giữ lại nếu màu kia không hơn rõ rệt.</param>
    public static TextLook Choose(Appearance look, IReadOnlyList<Color>? behind, Color? current = null)
    {
        Color background = ColorMath.Parse(look.BackgroundColor), nominal = ColorMath.TextOn(background);
        // Nền đủ đậm thì phía sau có gì chữ cũng đọc được
        bool faint = ColorMath.IsTooFaint(background, look.BackgroundOpacity, nominal);
        Color[] surfaces = behind is { Count: > 0 } ? [.. behind.Select(c => ColorMath.Mix(c, background, look.BackgroundOpacity))] : [];
        double Rate(Color text) => surfaces.Length == 0 ? Rated(text, background) : surfaces.Average(s => Rated(text, s));

        Color text = look.TextColor is { } own ? ColorMath.Parse(own) : faint && surfaces.Length > 0 ? Pick(Rate, look.TextEffect, current) : nominal;
        bool known = surfaces.Length > 0 || !ColorMath.IsTooFaint(background, look.BackgroundOpacity, text)
            || ColorMath.Contrast(text, background) < 4.5 && look.BackgroundOpacity >= 1;
        return new TextLook(text, faint && surfaces.Length > 0 ? Average(surfaces) : background, known ? Math.Round(Rate(text), 2) : null);
    }

    private static double Rated(Color text, Color surface) => Math.Min(ColorMath.Contrast(text, surface), 4.5) / 4.5;

    private static Color Pick(Func<Color, double> rate, TextEffectKind effect, Color? current)
    {
        double light = rate(Colors.White), dark = rate(ColorMath.Dark);
        bool wasLight = current == Colors.White, wasDark = current == ColorMath.Dark;
        // Nền lẫn lộn và có hiệu ứng: chữ trắng viền tối dễ đọc hơn chữ tối viền trắng
        if (effect != TextEffectKind.None && Math.Max(light, dark) < Mixed + (wasLight ? Margin : 0)) return Colors.White;
        double lead = light - dark + (wasLight ? Margin : wasDark ? -Margin : 0);
        return lead >= 0 ? Colors.White : ColorMath.Dark;
    }

    private static Color Average(Color[] colors) => Color.FromRgb(
        (byte)colors.Average(c => c.R), (byte)colors.Average(c => c.G), (byte)colors.Average(c => c.B));

    /// <summary>Khác nhau đủ để mắt thấy; phía sau đổi rất ít thì không cần tô lại launcher.</summary>
    public bool LooksLike(TextLook other) => Text == other.Text
        && Math.Abs(Surface.R - other.Surface.R) <= 12 && Math.Abs(Surface.G - other.Surface.G) <= 12 && Math.Abs(Surface.B - other.Surface.B) <= 12;
}
