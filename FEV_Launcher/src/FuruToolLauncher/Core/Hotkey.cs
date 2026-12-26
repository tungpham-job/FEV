using System.Diagnostics.CodeAnalysis;
using System.Windows.Input;

namespace FuruToolLauncher.Core;

/// <summary>Tổ hợp phím dạng "Ctrl+Alt+L". Phải có ít nhất Ctrl, Alt hoặc Win.</summary>
public sealed record Hotkey(ModifierKeys Modifiers, Key Key)
{
    /// <summary>Không trùng với Windows, Excel và BricsCAD; một số ứng dụng khác dùng làm lệnh làm lại (redo).</summary>
    public static readonly Hotkey Default = new(ModifierKeys.Control | ModifierKeys.Shift, Key.Z);

    /// <summary>Mặc định trước bản 1.20.0; trùng với lệnh chọn cả cột của Excel và gợi ý code của VBA Editor.</summary>
    public static readonly Hotkey OldDefault = new(ModifierKeys.Control, Key.Space);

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

    /// <summary>
    /// Phím có chức năng quen thuộc trong Windows và phần lớn ứng dụng. Windows không báo trùng với phím riêng của từng ứng dụng,
    /// nên phải liệt kê. Ctrl+Space không nằm ở đây để người quen phím mặc định cũ vẫn chọn lại được.
    /// </summary>
    private static readonly Dictionary<string, string> KnownFunctions = new()
    {
        ["Alt+F4"] = "đóng cửa sổ", ["Alt+Space"] = "mở menu cửa sổ", ["Alt+Left"] = "quay lại trang trước", ["Alt+Right"] = "sang trang sau",
        ["Ctrl+A"] = "chọn tất cả", ["Ctrl+B"] = "chữ đậm", ["Ctrl+C"] = "sao chép", ["Ctrl+F"] = "tìm kiếm", ["Ctrl+H"] = "thay thế",
        ["Ctrl+I"] = "chữ nghiêng", ["Ctrl+K"] = "chèn liên kết", ["Ctrl+N"] = "tạo mới", ["Ctrl+O"] = "mở file", ["Ctrl+P"] = "in",
        ["Ctrl+S"] = "lưu", ["Ctrl+T"] = "mở tab mới", ["Ctrl+U"] = "gạch chân", ["Ctrl+V"] = "dán", ["Ctrl+W"] = "đóng tab",
        ["Ctrl+X"] = "cắt", ["Ctrl+Y"] = "làm lại", ["Ctrl+Z"] = "hoàn tác", ["Ctrl+F4"] = "đóng file đang mở",
        ["Ctrl+Home"] = "về đầu tài liệu", ["Ctrl+End"] = "về cuối tài liệu", ["Ctrl+Insert"] = "sao chép",
        ["Ctrl+Left"] = "nhảy sang trái", ["Ctrl+Right"] = "nhảy sang phải", ["Ctrl+Up"] = "nhảy lên", ["Ctrl+Down"] = "nhảy xuống",
        ["Ctrl+Shift+Left"] = "chọn sang trái", ["Ctrl+Shift+Right"] = "chọn sang phải", ["Ctrl+Shift+Up"] = "chọn lên trên", ["Ctrl+Shift+Down"] = "chọn xuống dưới",
        ["Ctrl+Shift+Home"] = "chọn đến đầu tài liệu", ["Ctrl+Shift+End"] = "chọn đến cuối tài liệu",
        ["Ctrl+Shift+N"] = "tạo thư mục mới", ["Ctrl+Shift+S"] = "lưu thành file khác", ["Ctrl+Shift+T"] = "mở lại tab vừa đóng", ["Ctrl+Shift+V"] = "dán không kèm định dạng",
        ["Ctrl+Alt+Delete"] = "mở màn hình bảo mật của Windows",
        ["Win+D"] = "hiện màn hình nền", ["Win+E"] = "mở File Explorer", ["Win+I"] = "mở Settings", ["Win+L"] = "khóa máy", ["Win+R"] = "mở hộp Run",
        ["Win+S"] = "tìm kiếm", ["Win+V"] = "mở lịch sử sao chép", ["Win+X"] = "mở menu quản trị", ["Win+Space"] = "đổi ngôn ngữ nhập",
        ["Win+Left"] = "xếp cửa sổ sang trái", ["Win+Right"] = "xếp cửa sổ sang phải", ["Win+Up"] = "phóng to cửa sổ", ["Win+Down"] = "thu nhỏ cửa sổ",
        ["Win+Shift+S"] = "chụp màn hình",
    };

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
            if (KnownFunctions.TryGetValue(created.ToString(), out string? function))
                error = $"{created} bị trùng với chức năng {function}.";
            else
                hotkey = created;
        }
        return hotkey is not null;
    }

    /// <summary>Phím tắt riêng của tool yêu thích luôn là Ctrl+Alt và một chữ cái hoặc chữ số.</summary>
    public const ModifierKeys ToolModifiers = ModifierKeys.Control | ModifierKeys.Alt;

    /// <summary>36 phím chọn được cho tool, theo thứ tự A..Z rồi 0..9.</summary>
    public static IReadOnlyList<Hotkey> ToolKeys { get; } =
        [.. Enumerable.Range(0, 26).Select(i => new Hotkey(ToolModifiers, Key.A + i)), .. Enumerable.Range(0, 10).Select(i => new Hotkey(ToolModifiers, Key.D0 + i))];

    public bool IsToolKey => Modifiers == ToolModifiers && Key is (>= Key.A and <= Key.Z) or (>= Key.D0 and <= Key.D9);

    /// <summary>Chữ hiện trên nút chọn phím, ví dụ "S" hoặc "1".</summary>
    public string KeyText => ToString()[(ToString().LastIndexOf('+') + 1)..];

    /// <summary>Phím Ctrl+Alt có chức năng trong các ứng dụng hay dùng ở công ty; Windows không báo trùng nên phải liệt kê.</summary>
    private static readonly Dictionary<string, string> KnownToolKeyFunctions = new()
    {
        ["Ctrl+Alt+V"] = "dán đặc biệt của Excel",
    };

    /// <summary>Chức năng mà phím Ctrl+Alt này đã có; null nếu không biết.</summary>
    public string? KnownFunction => KnownToolKeyFunctions.TryGetValue(ToString(), out string? f) || KnownFunctions.TryGetValue(ToString(), out f) ? f : null;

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
        if (Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        parts.Add(Key is >= Key.D0 and <= Key.D9 ? ((char)('0' + (Key - Key.D0))).ToString() : Key.ToString());
        return string.Join("+", parts);
    }
}
