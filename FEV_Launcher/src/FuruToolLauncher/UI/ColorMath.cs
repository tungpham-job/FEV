using System.Windows.Media;

namespace FuruToolLauncher.UI;

public static class ColorMath
{
    /// <summary>Màu chữ tối của launcher.</summary>
    public static readonly Color Dark = Color.FromRgb(0x22, 0x28, 0x2E);

    public static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static Color WithOpacity(Color color, double opacity) =>
        Color.FromArgb((byte)Math.Round(255 * opacity), color.R, color.G, color.B);

    /// <summary>Trộn hai màu, <paramref name="amount"/> là tỷ lệ của màu thứ hai.</summary>
    public static Color Mix(Color a, Color b, double amount)
    {
        byte Blend(byte x, byte y) => (byte)Math.Round(x + (y - x) * amount);
        return Color.FromRgb(Blend(a.R, b.R), Blend(a.G, b.G), Blend(a.B, b.B));
    }

    /// <summary>Màu chữ của launcher: chọn sáng hoặc tối để tương phản tốt hơn với nền.</summary>
    public static Color TextOn(Color background) => Luminance(background) > 0.18 ? Dark : Colors.White;

    /// <summary>Màu ký hiệu của icon: mặc định trắng, chỉ đổi sang tối khi nền thật sự sáng.</summary>
    public static Color SymbolOn(Color background) => Luminance(background) > 0.3 ? Dark : Colors.White;

    /// <summary>Độ tương phản theo WCAG, từ 1 đến 21; chữ thường cần ít nhất 4,5.</summary>
    public static double Contrast(Color a, Color b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    /// <summary>Nền trong đến mức chữ khó đọc khi phía sau launcher là cửa sổ trắng hoặc đen.</summary>
    public static bool IsTooFaint(Color background, double opacity, Color text) => HardOn(background, opacity, text, Colors.White) || HardOn(background, opacity, text, Colors.Black);

    /// <summary>Chữ khó đọc khi phía sau launcher có màu <paramref name="behind"/>.</summary>
    public static bool HardOn(Color background, double opacity, Color text, Color behind) => Contrast(text, Mix(behind, background, opacity)) < 4.5;

    /// <summary>Nền nổi lên một chút so với <paramref name="surface"/> mà chữ trên đó vẫn đọc được.</summary>
    public static Color Raise(Color surface, Color text, double amount)
    {
        Color color = Mix(surface, text, amount), away = Luminance(text) > 0.18 ? Colors.Black : Colors.White;
        for (int i = 0; i < 20 && Contrast(text, color) < 4.5; i++) color = Mix(color, away, 0.1);
        return color;
    }

    public static bool IsLight(Color color) => Luminance(color) > 0.18;

    private static double Luminance(Color c)
    {
        static double Linear(byte v)
        {
            double s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
    }

    public static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
