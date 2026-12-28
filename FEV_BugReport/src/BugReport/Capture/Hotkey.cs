using System.Windows.Input;

namespace Fev.BugReport.Capture;

/// <summary>Một tổ hợp phím tắt, ghi trong cài đặt dạng "Ctrl+Shift+1".</summary>
public readonly record struct Hotkey(ModifierKeys Modifiers, Key Key)
{
    public const string Rule = "Dùng ít nhất hai phím trong Ctrl, Shift, Alt cùng một chữ hoặc số, hoặc Ctrl/Alt cùng F1 đến F12";

    private bool IsFunctionKey => Key is >= Key.F1 and <= Key.F12;

    /// <summary>Phím tắt có hiệu lực trên toàn Windows, nên không nhận tổ hợp thông dụng như Ctrl+C hay Alt+F4.</summary>
    public bool IsAllowed
    {
        get
        {
            if ((Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) == 0 || (Modifiers & ModifierKeys.Windows) != 0) return false;
            if (IsFunctionKey) return !(Key == Key.F4 && Modifiers == ModifierKeys.Alt);
            return Key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9
                && System.Numerics.BitOperations.PopCount((uint)Modifiers) >= 2;
        }
    }

    public static bool TryParse(string text, out Hotkey hotkey)
    {
        hotkey = default;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        var modifiers = ModifierKeys.None;
        foreach (var part in parts[..^1])
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL": modifiers |= ModifierKeys.Control; break;
                case "SHIFT": modifiers |= ModifierKeys.Shift; break;
                case "ALT": modifiers |= ModifierKeys.Alt; break;
                default: return false;
            }
        }
        var name = parts[^1].ToUpperInvariant();
        if (name.Length == 1 && char.IsAsciiDigit(name[0])) name = "D" + name;
        else if (name.Length == 0 || !char.IsAsciiLetter(name[0])) return false;
        if (!Enum.TryParse<Key>(name, ignoreCase: true, out var key)) return false;
        hotkey = new Hotkey(modifiers, key);
        return hotkey.IsAllowed;
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        parts.Add(Key is >= Key.D0 and <= Key.D9 ? ((int)(Key - Key.D0)).ToString() : Key.ToString());
        return string.Join("+", parts);
    }
}
