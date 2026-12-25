using System.Diagnostics.CodeAnalysis;
using System.Windows.Input;

namespace FuruToolLauncher.Core;

/// <summary>Tổ hợp phím dạng "Ctrl+Alt+L". Phải có ít nhất Ctrl, Alt hoặc Win.</summary>
public sealed record Hotkey(ModifierKeys Modifiers, Key Key)
{
    public static readonly Hotkey Default = new(ModifierKeys.Control, Key.Space);

    public static bool TryParse(string? text, [NotNullWhen(true)] out Hotkey? hotkey)
    {
        hotkey = null;
        if (string.IsNullOrWhiteSpace(text)) return false;

        ModifierKeys modifiers = ModifierKeys.None;
        Key key = Key.None;
        foreach (string part in text.Split('+', StringSplitOptions.TrimEntries))
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL": modifiers |= ModifierKeys.Control; break;
                case "ALT": modifiers |= ModifierKeys.Alt; break;
                case "SHIFT": modifiers |= ModifierKeys.Shift; break;
                case "WIN": modifiers |= ModifierKeys.Windows; break;
                default:
                    if (key != Key.None || !TryParseKey(part, out key)) return false;
                    break;
            }
        }

        const ModifierKeys required = ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows;
        if (key == Key.None || (modifiers & required) == 0) return false;
        hotkey = new Hotkey(modifiers, key);
        return true;
    }

    private static bool TryParseKey(string text, out Key key)
    {
        // Phím số có tên D0..D9 trong WPF; không để Enum.TryParse hiểu "1" là giá trị số
        if (text.Length == 1 && char.IsAsciiDigit(text[0]))
        {
            key = Key.D0 + (text[0] - '0');
            return true;
        }
        key = Key.None;
        return text.Length > 0 && char.IsAsciiLetter(text[0])
            && Enum.TryParse(text, ignoreCase: true, out key)
            && KeyInterop.VirtualKeyFromKey(key) != 0;
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(Key is >= Key.D0 and <= Key.D9 ? ((char)('0' + (Key - Key.D0))).ToString() : Key.ToString());
        return string.Join("+", parts);
    }
}
