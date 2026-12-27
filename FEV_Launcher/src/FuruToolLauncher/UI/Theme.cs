using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace FuruToolLauncher.UI;

/// <summary>
/// Màu của cửa sổ Thiết lập, các hộp thoại, menu và thông báo, theo chế độ sáng hoặc tối của ứng dụng trong Windows.
/// Màu nền launcher không nằm ở đây vì người dùng tự chọn. XAML phải dùng DynamicResource thì màu mới đổi được khi cửa sổ đang mở.
/// </summary>
public static class Theme
{
    /// <summary>Tên màu, màu khi sáng, màu khi tối.</summary>
    private static readonly (string Key, string Light, string Dark)[] Palette =
    [
        // Một màu cam duy nhất cho nền của mọi nút, ở cả hai chế độ
        ("Accent", "#A94F1D", "#A94F1D"),
        ("AccentDark", "#8B3F15", "#8B3F15"),
        // Chữ, viền và nét mảnh màu cam; trên nền tối phải sáng hơn mới đọc được
        ("AccentInk", "#A94F1D", "#FFA36B"),
        ("AccentSoft", "#F6E6DC", "#3F3534"),
        ("Back", "#FFFFFF", "#1A2330"),
        ("CardBack", "#FFFFFF", "#222D3C"),
        ("FieldBack", "#FFFFFF", "#2A3748"),
        ("LockedBack", "#E9ECEF", "#202A38"),
        ("Soft", "#F2F4F6", "#344357"),
        ("Bar", "#F2F4F6", "#141C27"),
        ("Caption", "#F2F4F6", "#1A2330"),
        ("Ink", "#22282E", "#F1F4F8"),
        ("Muted", "#5D6873", "#AEBAC8"),
        ("Faint", "#8B949C", "#8091A5"),
        ("Line", "#D8DDE2", "#344256"),
        ("ButtonLine", "#A7B0B8", "#566679"),
        ("InputLine", "#8D98A2", "#8091A5"),
        ("TrackBack", "#EFEFEF", "#2A3748"),
        ("TrackLine", "#B2B2B2", "#8091A5"),
        ("SwatchLine", "#44000000", "#66FFFFFF"),
        ("Bad", "#B3261E", "#FF9A92"),
        ("Good", "#1E7B34", "#7BD08F"),
        ("Warn", "#7A4B00", "#F2C063"),
    ];

    private static readonly Dictionary<string, Brush> LightBrushes = Palette.ToDictionary(p => p.Key, p => Brush(p.Light));
    private static readonly Dictionary<string, Brush> DarkBrushes = Palette.ToDictionary(p => p.Key, p => Brush(p.Dark));

    private static Brush Brush(string color) => ColorMath.Frozen((Color)ColorConverter.ConvertFromString(color));

    public static bool IsDark { get; private set; }

    /// <summary>Chế độ vừa đổi; các cửa sổ đang mở đã có màu mới.</summary>
    public static event Action? Changed;

    public static Color Get(string key) => ((SolidColorBrush)(IsDark ? DarkBrushes : LightBrushes)[key]).Color;

    /// <summary>Theo Windows từ bây giờ, kể cả khi người dùng đổi chế độ trong lúc launcher đang chạy.</summary>
    public static void FollowWindows()
    {
        Set(WindowsIsDark());
        System.Windows.Threading.Dispatcher dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category == UserPreferenceCategory.General) dispatcher.BeginInvoke(() => Set(WindowsIsDark()));
        };
    }

    /// <summary>Đọc ở mục "Chọn chế độ ứng dụng mặc định" của Windows; không có thì coi là sáng.</summary>
    public static bool WindowsIsDark()
    {
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;
        }
        catch (Exception ex) when (ex is System.IO.IOException or System.Security.SecurityException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static void Set(bool dark)
    {
        if (IsDark == dark) return;
        IsDark = dark;
        Changed?.Invoke();
    }

    /// <summary>Cho cửa sổ dùng bộ màu này và đổi theo đến khi đóng.</summary>
    /// <param name="after">Việc cần làm thêm mỗi khi đổi chế độ.</param>
    public static void Attach(Window window, Action? after = null)
    {
        void Paint()
        {
            foreach ((string key, Brush brush) in IsDark ? DarkBrushes : LightBrushes) window.Resources[key] = brush;
            after?.Invoke();
        }
        Paint();
        Changed += Paint;
        window.Closed += (_, _) => Changed -= Paint;
    }
}
