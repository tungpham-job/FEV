using System.Globalization;
using System.Windows.Media;
using Fev.BugReport.Models;

namespace Fev.BugReport.Editing;

/// <summary>Màu của hình vẽ: màu mặc định theo loại và đổi qua lại với dạng #RRGGBB.</summary>
public static class MarkColor
{
    public static readonly Color Red = Color.FromRgb(0xC8, 0x32, 0x1F);
    public static readonly Color Black = Color.FromRgb(0x20, 0x24, 0x2B);

    /// <summary>Màu của vùng che vẽ mới. Vùng che cũ để trống màu vẫn là đen.</summary>
    public static readonly Color Gray = Color.FromRgb(0x8A, 0x91, 0x9B);

    public static Color DefaultOf(MarkKind kind) => kind == MarkKind.Mask ? Black : Red;

    public static Color Of(Mark mark) => TryParse(mark.Color, out var color) ? color : DefaultOf(mark.Kind);

    public static string ToHex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    /// <summary>Chỉ nhận đúng #RRGGBB: màu có độ trong suốt sẽ làm lộ phần nằm dưới vùng che.</summary>
    public static bool TryParse(string? text, out Color color)
    {
        color = default;
        if (text is not { Length: 7 } || text[0] != '#' || !text.Skip(1).All(char.IsAsciiHexDigit)) return false;
        var value = int.Parse(text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        color = Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return true;
    }

    public static bool IsLight(Color color) => color.R * 0.3 + color.G * 0.59 + color.B * 0.11 > 165;
}
