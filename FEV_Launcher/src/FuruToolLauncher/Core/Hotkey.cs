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

    // Chiếm các phím này sẽ làm hỏng thao tác cơ bản trong mọi ứng dụng khác
    private static readonly string[] Reserved =
        ["Alt+F4", "Alt+Space", "Ctrl+A", "Ctrl+C", "Ctrl+S", "Ctrl+V", "Ctrl+X", "Ctrl+Y", "Ctrl+Z"];

    /// <summary>Tạo phím tắt từ phím người dùng vừa nhấn; trả về lý do nếu không dùng được.</summary>
    public static bool TryCreate(
        ModifierKeys modifiers, Key key, [NotNullWhen(true)] out Hotkey? hotkey, [NotNullWhen(false)] out string? error)
    {
        hotkey = null;
        error = null;
        bool supported = key is (>= Key.A and <= Key.Z) or (>= Key.D0 and <= Key.D9) or (>= Key.F1 and <= Key.F12)
            or (>= Key.NumPad0 and <= Key.NumPad9) or Key.Space or Key.Left or Key.Right or Key.Up or Key.Down
            or Key.Home or Key.End or Key.Insert or Key.Delete;
        if (!supported)
            error = "Phím này không dùng được. Hãy dùng chữ cái, số, F1 đến F12, Space hoặc phím mũi tên.";
        else if ((modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0)
            error = "Tổ hợp phím cần có Ctrl, Alt hoặc Win.";
        else
        {
            var created = new Hotkey(modifiers, key);
            if (Reserved.Contains(created.ToString()))
                error = $"{created} là phím thông dụng của Windows, không nên dùng cho launcher.";
            else
                hotkey = created;
        }
        return hotkey is not null;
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
