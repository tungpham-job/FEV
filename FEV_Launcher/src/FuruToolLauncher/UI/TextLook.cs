using System.Windows.Media;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>Màu chữ launcher đang dùng và nền mà chữ nằm trên đó.</summary>
/// <param name="Score">1 là dễ đọc, càng nhỏ càng khó đọc.</param>
public sealed record TextLook(Color Text, Color Surface, double Score)
{
    /// <summary>Từ mức này trở lên thì coi là dễ đọc.</summary>
    public const double Readable = 0.95;

    public static TextLook Choose(Appearance look)
    {
        Color background = ColorMath.Parse(look.BackgroundColor), nominal = ColorMath.TextOn(background);
        Color text = look.TextColor is { } own ? ColorMath.Parse(own)
            // Nền lưng chừng sáng tối: lấy màu tương phản hơn
            : ColorMath.Contrast(nominal, background) >= 4.5 ? nominal
            : ColorMath.Contrast(Colors.White, background) >= ColorMath.Contrast(ColorMath.Dark, background) ? Colors.White : ColorMath.Dark;
        return new TextLook(text, background, Math.Round(Math.Min(ColorMath.Contrast(text, background), 4.5) / 4.5, 2));
    }
}
