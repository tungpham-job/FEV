using System.Windows;
using System.Windows.Media;

namespace FuruToolLauncher.UI;

/// <summary>
/// Màu của cửa sổ Thiết lập, các hộp thoại, menu và thông báo, tính từ màu nền đang chọn cho launcher:
/// nền đậm 100 %, chữ tự chọn trắng hoặc đen, không bóng, không viền. Màu của chính launcher không nằm ở đây.
/// XAML phải dùng DynamicResource thì màu mới đổi được khi cửa sổ đang mở.
/// </summary>
public static class Theme
{
    // Một màu cam duy nhất cho nền của mọi nút, trên mọi màu nền
    private static readonly Color Accent = ColorMath.Parse("#A94F1D"), AccentDark = ColorMath.Parse("#8B3F15");

    private static Color _background = ColorMath.Parse(Core.Appearance.Default.BackgroundColor);
    private static Dictionary<string, Brush> _brushes = Build(_background);

    /// <summary>Màu nền đang dùng để tính bộ màu.</summary>
    public static Color Background => _background;

    /// <summary>Nền tối, chữ trắng.</summary>
    public static bool IsDark => Get("Ink") == Colors.White;

    /// <summary>Màu vừa đổi; các cửa sổ đang mở đã có màu mới.</summary>
    public static event Action? Changed;

    public static Color Get(string key) => ((SolidColorBrush)_brushes[key]).Color;

    /// <summary>Theo màu nền của launcher từ bây giờ, kể cả bản nháp của admin đang đăng nhập.</summary>
    public static void Follow(LauncherState state)
    {
        void Apply() => Set(ColorMath.Parse(state.Look.BackgroundColor));
        Apply();
        state.Changed += Apply;
        state.SessionChanged += Apply;
    }

    public static void Set(Color background)
    {
        if (background == _background) return;
        _background = background;
        _brushes = Build(background);
        Changed?.Invoke();
    }

    private static Dictionary<string, Brush> Build(Color back)
    {
        Color ink = ColorMath.Contrast(Colors.White, back) >= ColorMath.Contrast(ColorMath.Dark, back) ? Colors.White : ColorMath.Dark;
        bool dark = ink == Colors.White;
        Color Tone(double amount) => ColorMath.Mix(back, ink, amount);
        // Nền lưng chừng làm chữ khó đọc thì chỉnh nền đậm hoặc nhạt đi cho đủ đọc
        for (int i = 0; i < 20 && ColorMath.Contrast(ink, Tone(0.12)) < 4.5; i++) back = ColorMath.Mix(back, dark ? Colors.Black : Colors.White, 0.06);

        Color card = Tone(0.04), field = Tone(0.08), soft = Tone(0.12), selected = Tone(0.10), locked = Tone(0.05);
        Color bar = ColorMath.Mix(back, dark ? Colors.Black : ColorMath.Dark, dark ? 0.18 : 0.04);
        Color[] surfaces = [back, card, field, selected, locked, bar];
        // Màu báo và màu cam của chữ: khó thấy trên nền này thì dùng màu chữ
        Color Read(string onDark, string onLight)
        {
            Color color = ColorMath.Parse(dark ? onDark : onLight);
            return surfaces.All(s => ColorMath.Contrast(color, s) >= 4.5) ? color : ink;
        }
        Color muted = ColorMath.Mix(ink, back, 0.25);
        if (surfaces.Any(s => ColorMath.Contrast(muted, s) < 4.5)) muted = ink;
        Color inputLine = Tone(0.5);
        for (int i = 0; i < 10 && ColorMath.Contrast(inputLine, back) < 3; i++) inputLine = ColorMath.Mix(inputLine, ink, 0.2);

        return new (string Key, Color Color)[]
        {
            ("Accent", Accent),
            ("AccentDark", AccentDark),
            // Viền của nút cam: nền gần màu cam thì thêm viền sáng hoặc tối để nút không chìm
            ("AccentLine", ColorMath.Contrast(Accent, back) < 2.5 ? ColorMath.Mix(Accent, ink, 0.55) : Accent),
            ("AccentInk", Read("#FFA36B", "#A94F1D")),
            ("AccentSoft", selected),
            ("Back", back),
            ("CardBack", card),
            ("FieldBack", field),
            ("LockedBack", locked),
            ("Soft", soft),
            ("Bar", bar),
            ("Caption", bar),
            ("Ink", ink),
            ("Muted", muted),
            ("Faint", ColorMath.Mix(ink, back, 0.45)),
            ("Line", Tone(0.17)),
            ("ButtonLine", Tone(0.32)),
            ("InputLine", inputLine),
            ("TrackBack", field),
            ("TrackLine", inputLine),
            ("SwatchLine", ColorMath.WithOpacity(ink, 0.35)),
            ("Bad", Read("#FF9A92", "#B3261E")),
            ("Good", Read("#7BD08F", "#1E7B34")),
            ("Warn", Read("#F2C063", "#7A4B00")),
        }.ToDictionary(p => p.Key, p => ColorMath.Frozen(p.Color));
    }

    /// <summary>Cho cửa sổ dùng bộ màu này và đổi theo đến khi đóng.</summary>
    /// <param name="after">Việc cần làm thêm mỗi khi đổi màu.</param>
    public static void Attach(Window window, Action? after = null)
    {
        void Paint()
        {
            foreach ((string key, Brush brush) in _brushes) window.Resources[key] = brush;
            after?.Invoke();
        }
        Paint();
        Changed += Paint;
        window.Closed += (_, _) => Changed -= Paint;
    }
}
