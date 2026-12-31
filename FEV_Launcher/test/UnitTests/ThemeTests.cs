using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using FuruToolLauncher.Core;
using FuruToolLauncher.UI;

/// <summary>Màu của Thiết lập, hộp thoại, menu theo màu nền launcher: đủ tương phản trên mọi màu, cửa sổ đang mở đổi theo.</summary>
internal static partial class Program
{
    /// <summary>Hai màu nền dùng cho ảnh chụp: sáng và tối.</summary>
    private static void Shade(bool dark) => Theme.Set(dark ? ColorMath.Parse("#1A2330") : Colors.White);

    /// <summary>Các màu có sẵn ở trang Giao diện và vài màu khó: xám lưng chừng, màu đậm rực, đen, trắng.</summary>
    private static readonly string[] Backgrounds =
        ["#FFFFFF", "#000000", "#1F2937", "#17413C", "#4A2432", "#E9EDF0", "#F4E8D3", "#8A8F96", "#808080", "#C03301", "#A94F1D", "#2563EB", "#FFD700", "#00C853"];

    private static void ThemeTests(string output, string work)
    {
        Color before = Theme.Background;
        var weak = new List<string>();
        // Thêm một lưới màu, vì người dùng chọn được màu bất kỳ
        int[] steps = [0, 64, 128, 192, 255];
        foreach (Color background in Backgrounds.Select(ColorMath.Parse)
                     .Concat(from r in steps from g in steps from b in steps select Color.FromRgb((byte)r, (byte)g, (byte)b)))
        {
            Theme.Set(background);
            double Ratio(string text, string back) => ColorMath.Contrast(Theme.Get(text), Theme.Get(back));
            weak.AddRange(new[] { "Ink", "Muted", "Bad", "Warn", "Good", "AccentInk" }.SelectMany(t => new[] { "Back", "CardBack" }.Select(b => (t, b)))
                .Concat([("Ink", "FieldBack"), ("Ink", "Soft"), ("Ink", "Bar"), ("Ink", "Caption"), ("Muted", "FieldBack"), ("Muted", "LockedBack"), ("AccentInk", "AccentSoft")])
                .Where(p => Ratio(p.Item1, p.Item2) < 4.5).Select(p => $"{background}: {p.Item1} on {p.Item2} {Ratio(p.Item1, p.Item2):0.0}"));
            if (Ratio("InputLine", "Back") < 3) weak.Add($"{background}: input border {Ratio("InputLine", "Back"):0.0}");
        }
        Check($"text is readable on any launcher colour {string.Join(", ", weak.Take(6))} ({weak.Count})", weak.Count == 0 && ColorMath.Contrast(Colors.White, Theme.Get("Accent")) >= 4.5);

        // Mọi nút màu cam dùng chung một màu, kể cả nút xóa, trên mọi nền; nền gần màu cam thì nút có viền để không chìm
        var fills = new HashSet<Color>();
        foreach (string background in Backgrounds)
        {
            Theme.Set(ColorMath.Parse(background));
            foreach (bool danger in new[] { false, true })
            {
                var dialog = new ConfirmDialog("a", "b", "c", danger) { ShowActivated = false, Opacity = 0 };
                dialog.Show();
                fills.Add(((SolidColorBrush)((Button)dialog.FindName("OkButton")).Background).Color);
                dialog.Close();
            }
        }
        Check($"every orange button has one colour ({string.Join(", ", fills)})", fills.SetEquals([(Color)ColorConverter.ConvertFromString("#A94F1D")]));
        Theme.Set(ColorMath.Parse("#C03301"));
        Check("a button on an orange background gets a visible edge", ColorMath.Contrast(Theme.Get("AccentLine"), Theme.Get("Back")) > ColorMath.Contrast(Theme.Get("Accent"), Theme.Get("Back")) + 0.4);

        UserSettings settings = NewSettings(work);
        settings.Appearance = (Appearance.Default with { BackgroundColor = "#FFFFFF" }).ToDoc();
        LauncherState state = NewState(work, FindSample(), settings);
        state.Store.Refresh();
        Theme.Follow(state);
        var window = new SettingsWindow(state, _ => true) { ShowActivated = false, Opacity = 0 };
        window.Show();
        window.UpdateLayout();
        Color Back() => ((SolidColorBrush)window.Background).Color;
        Check("settings start in the launcher colour", Back() == Colors.White);

        var launcher = new LauncherWindow(state) { ShowActivated = false, KeepOpen = true, Opacity = 0 };
        launcher.ShowNearTray();
        var box = Descendants(window).OfType<ComboBox>().First();
        Color Of(DependencyObject root) => Descendants(root).OfType<Border>().FirstOrDefault()?.Background is SolidColorBrush { Color: var found } ? found : default;
        Color Drop() => ((SolidColorBrush)((Border)((Popup)box.Template.FindName("PART_Popup", box)).Child).Background).Color;
        // Mở từng cái một: mở cái sau thì menu chuột phải tự đóng
        (Color Menu, Color Tip, Color List) Popups()
        {
            Button tile = Descendants((Grid)launcher.FindName("Root")).OfType<Button>().First(b => b.DataContext is ToolItemView);
            ContextMenu menu = tile.ContextMenu;
            menu.PlacementTarget = tile;
            menu.IsOpen = true;
            Pump(150);
            Color first = Of(menu);
            menu.IsOpen = false;
            var tip = new ToolTip { Content = "x", PlacementTarget = tile, IsOpen = true };
            tile.ToolTip = tip;
            Pump(150);
            Color second = Of(tip);
            tip.IsOpen = false;
            box.IsDropDownOpen = true;
            Pump(150);
            Color third = Drop();
            box.IsDropDownOpen = false;
            return (first, second, third);
        }
        bool Match((Color Menu, Color Tip, Color List) colors) => colors.Menu == Theme.Get("CardBack") && colors.Tip == colors.Menu && colors.List == colors.Menu;
        var popups = Popups();
        Check($"menu, tip and list match {popups}", Match(popups));

        box.IsDropDownOpen = true;
        state.SetLook(state.Look with { BackgroundColor = "#17413C", BackgroundOpacity = 0.4, TextColor = "#FFE9A8", TextEffect = TextEffectKind.Outline });
        Pump(200);
        Check($"open settings follow a new launcher colour at once, solid, with automatic text ({Back()}, {Theme.Get("Ink")})",
            Back() == ColorMath.Parse("#17413C") && Theme.Get("Ink") == Colors.White && Theme.IsDark);
        Check($"an open list follows too ({Drop()})", Drop() == Theme.Get("CardBack"));
        box.IsDropDownOpen = false;
        popups = Popups();
        Check($"menu, tip and list follow the new colour {popups}", Match(popups));

        // Ảnh những cửa sổ hay gặp trên vài màu nền
        foreach ((string name, string color) in new[] { ("light", "#F4E8D3"), ("dark", "#17413C"), ("orange", "#C03301") })
        {
            state.SetLook(state.Look with { BackgroundColor = color });
            window.Navigate(SettingsPage.Appearance);
            Save(window, Path.Combine(output, $"theme-settings-{name}.png"));
            window.Show();
            Theme.Set(ColorMath.Parse(color));
            Save(new ConfirmDialog("Xóa nhóm?", "Nhóm Bản vẽ và 3 tool trong nhóm sẽ bị gỡ khỏi yêu thích.", "Xóa nhóm", true), Path.Combine(output, $"theme-confirm-{name}.png"));
            var notice = new OpeningNotice();
            ((TextBlock)notice.FindName("NoticeText")).Text = "Đang mở 図面一括印刷…";
            Save(notice, Path.Combine(output, $"theme-notice-{name}.png"), 30);
        }

        window.Close();
        Theme.Set(Colors.White);
        Check("a closed window no longer follows", Back() != Colors.White);
        launcher.Close();
        Theme.Set(before);
    }

    /// <summary>Mọi chữ dùng font chung; font mặc định của Windows tiếng Nhật không vẽ được dấu tiếng Việt rời.</summary>
    private static void CheckFont(Window window, string name)
    {
        string font = window.TryFindResource("AppFont") is FontFamily f ? f.Source : "";
        var wrong = Descendants(window).OfType<TextBlock>()
            .Where(t => t.Text.Length > 0 && t.Text[0] is < '\uE000' or > '\uF8FF' && !IsHiddenPart(t, window) && t.FontFamily.Source != font)
            .Select(t => $"'{t.Text}' {t.FontFamily.Source}").Distinct().ToList();
        Check($"every text uses the app font in {name} {string.Join("; ", wrong.Take(3))}", font.Length > 0 && wrong.Count == 0);
    }

    private static void CheckReadable(Window window, string name)
    {
        if (window is LauncherWindow || !window.Resources.Contains("Ink")) return;
        Color before = Theme.Background;
        var weak = new List<string>();
        int measured = 0;
        foreach (string background in new[] { "#FFFFFF", "#1A2330", "#F4E8D3", "#8A8F96", "#C03301" })
        {
            Theme.Set(ColorMath.Parse(background));
            window.UpdateLayout();
            foreach (DependencyObject d in Descendants(window))
            {
                if (IsHiddenPart(d, window)) continue;
                (string text, Brush[] brushes) = d switch
                {
                    TextBlock t when t.Text.Length > 0 && t.Text[0] is < '\uE000' or > '\uF8FF' => (t.Text, t.Inlines.Select(i => i.Foreground).Append(t.Foreground).ToArray()),
                    TextBox or PasswordBox => (((FrameworkElement)d).Name, new[] { ((Control)d).Foreground }),
                    _ => ("", Array.Empty<Brush>())
                };
                if (brushes.Length == 0) continue;
                measured++;
                Color back = BackOf(d is Control ? VisualTreeHelper.GetChild(d, 0) : d, window is OpeningNotice ? Theme.Get("CardBack") : Colors.White);
                foreach (Color color in brushes.OfType<SolidColorBrush>().Select(b => b.Color).Distinct())
                    if (ColorMath.Contrast(color, back) < 4.5) weak.Add($"{background} '{text}' {color} on {back}");
            }
        }
        Theme.Set(before);
        window.UpdateLayout();
        Check($"every text is readable in {name} {string.Join("; ", weak)}", measured > 0 && weak.Count == 0);
    }

    /// <summary>Không dùng IsVisible, vì cửa sổ có cửa sổ mẹ đang ẩn thì mọi thứ bên trong đều bị coi là không hiện.</summary>
    private static bool IsHiddenPart(DependencyObject? d, Window window)
    {
        for (; d is not null && d != window; d = VisualTreeHelper.GetParent(d)) if (d is UIElement { Visibility: not Visibility.Visible }) return true;
        return false;
    }

    /// <summary>Màu nền thật phía sau, tính cả các lớp bán trong suốt.</summary>
    private static Color BackOf(DependencyObject? d, Color screen)
    {
        var layers = new Stack<Color>();
        for (; d is not null; d = VisualTreeHelper.GetParent(d))
        {
            Brush? brush = d switch { Border b => b.Background, Panel p => p.Background, Window w => w.Background, _ => null };
            if (brush is not SolidColorBrush { Color.A: > 0 } solid) continue;
            layers.Push(solid.Color);
            if (solid.Color.A == 255) break;
        }
        Color back = screen;
        foreach (Color c in layers)
        {
            byte Mix(byte over, byte under) => (byte)((over * c.A + under * (255 - c.A)) / 255);
            back = Color.FromRgb(Mix(c.R, back.R), Mix(c.G, back.G), Mix(c.B, back.B));
        }
        return back;
    }
}
