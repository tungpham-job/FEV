using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using FuruToolLauncher.UI;

/// <summary>Chế độ sáng tối theo Windows: màu đủ tương phản, cửa sổ đang mở đổi theo, menu và chú thích cũng đổi.</summary>
internal static partial class Program
{
    private static void ThemeTests(string output, string work)
    {
        bool before = Theme.IsDark;
        foreach (bool dark in new[] { false, true })
        {
            Theme.Set(dark);
            string mode = dark ? "dark" : "light";
            double Ratio(string text, string back) => ColorMath.Contrast(Theme.Get(text), Theme.Get(back));
            var weak = new[] { "Ink", "Muted", "Bad", "Warn", "Good", "AccentInk" }.SelectMany(t => new[] { "Back", "CardBack" }.Select(b => (t, b)))
                .Concat([("Ink", "FieldBack"), ("Ink", "Soft"), ("Ink", "Bar"), ("Ink", "Caption"), ("Muted", "FieldBack"), ("Muted", "LockedBack"), ("AccentInk", "AccentSoft")])
                .Where(p => Ratio(p.Item1, p.Item2) < 4.5).Select(p => $"{p.Item1} on {p.Item2} {Ratio(p.Item1, p.Item2):0.0}").ToList();
            Check($"text is readable in {mode} mode {string.Join(", ", weak)}", weak.Count == 0 && ColorMath.Contrast(Colors.White, Theme.Get("Accent")) >= 4.5);
            if (dark) Check("input border is visible in dark mode", Ratio("InputLine", "Back") >= 3 && Ratio("InputLine", "CardBack") >= 3);
        }

        // Mọi nút màu cam dùng chung một màu, kể cả nút xóa, ở cả hai chế độ
        var fills = new HashSet<Color>();
        foreach (bool dark in new[] { false, true })
        {
            Theme.Set(dark);
            foreach (bool danger in new[] { false, true })
            {
                var dialog = new ConfirmDialog("a", "b", "c", danger) { ShowActivated = false, Opacity = 0 };
                dialog.Show();
                fills.Add(((SolidColorBrush)((Button)dialog.FindName("OkButton")).Background).Color);
                dialog.Close();
            }
        }
        Check($"every orange button has one colour ({string.Join(", ", fills)})", fills.SetEquals([(Color)ColorConverter.ConvertFromString("#A94F1D")]));

        Theme.Set(false);
        var state = NewState(work, FindSample());
        var window = new SettingsWindow(state, _ => true) { ShowActivated = false, Opacity = 0 };
        window.Show();
        window.UpdateLayout();
        Color Back() => ((SolidColorBrush)window.Background).Color;
        Check("settings start light", Back() == Colors.White);

        var launcher = new LauncherWindow(state) { ShowActivated = false, KeepOpen = true, Opacity = 0 };
        launcher.ShowNearTray();
        Color panel = ((SolidColorBrush)((LauncherView)launcher.DataContext).PanelBrush).Color;
        Button tile = Descendants((Grid)launcher.FindName("Root")).OfType<Button>().First(b => b.DataContext is ToolItemView);
        ContextMenu menu = tile.ContextMenu;
        menu.PlacementTarget = tile;
        menu.IsOpen = true;
        var tip = new ToolTip { Content = "x", PlacementTarget = tile, IsOpen = true };
        tile.ToolTip = tip;
        var box = Descendants(window).OfType<ComboBox>().First();
        box.IsDropDownOpen = true;
        Pump(300);
        Color Of(DependencyObject root) => ((SolidColorBrush)Descendants(root).OfType<Border>().First().Background).Color;
        Color Drop() => ((SolidColorBrush)((Border)((Popup)box.Template.FindName("PART_Popup", box)).Child).Background).Color;
        Check($"menu, tip and list are light ({Of(menu)}, {Of(tip)}, {Drop()})", new[] { Of(menu), Of(tip), Drop() }.All(c => c == Colors.White));

        Theme.Set(true);
        Pump(200);
        Check("open settings turn dark at once", Back() == Theme.Get("Back") && Back() != Colors.White);
        Check($"open menu, tip and list turn dark ({Of(menu)}, {Of(tip)}, {Drop()})", new[] { Of(menu), Of(tip), Drop() }.All(c => c == Theme.Get("CardBack")));
        Check("launcher keeps its own colour", ((SolidColorBrush)((LauncherView)launcher.DataContext).PanelBrush).Color == panel);
        menu.IsOpen = tip.IsOpen = box.IsDropDownOpen = false;

        // Ảnh cả hai chế độ của những cửa sổ hay gặp
        foreach (bool dark in new[] { false, true })
        {
            Theme.Set(dark);
            string mode = dark ? "dark" : "light";
            Save(new ConfirmDialog("Xóa nhóm?", "Nhóm Bản vẽ và 3 tool trong nhóm sẽ bị gỡ khỏi yêu thích.", "Xóa nhóm", true), Path.Combine(output, $"theme-confirm-{mode}.png"));
            var rename = new ConfirmDialog("Đổi tên nhóm", "", "Lưu", false);
            ((FrameworkElement)rename.FindName("BodyScroll")).Visibility = Visibility.Collapsed;
            ((FrameworkElement)rename.FindName("NameForm")).Visibility = Visibility.Visible;
            ((Label)rename.FindName("NameLabel")).Content = "Tên nhóm";
            ((TextBox)rename.FindName("NameBox")).Text = "Bản vẽ";
            Save(rename, Path.Combine(output, $"theme-name-{mode}.png"));
            var notice = new OpeningNotice();
            ((TextBlock)notice.FindName("NoticeText")).Text = "Đang mở 図面一括印刷…";
            Save(notice, Path.Combine(output, $"theme-notice-{mode}.png"), 30);
        }

        window.Close();
        Theme.Set(false);
        Check("a closed window no longer follows", Back() != Colors.White);
        launcher.Close();
        Check("Windows mode can be read", Theme.WindowsIsDark() == (Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0));
        Theme.Set(before);
    }

    /// <summary>
    /// Đo từng dòng chữ đang hiện trong cửa sổ, ở cả hai chế độ. Bắt được chữ quên gán màu, ví dụ Label để mặc định luôn có chữ đen.
    /// Bỏ qua launcher vì màu của launcher do người dùng chọn, và ký hiệu trong ô icon của tool.
    /// </summary>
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
        bool before = Theme.IsDark;
        var weak = new List<string>();
        int measured = 0;
        foreach (bool dark in new[] { false, true })
        {
            Theme.Set(dark);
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
                    if (ColorMath.Contrast(color, back) < 4.5) weak.Add($"{(dark ? "dark" : "light")} '{text}' {color} on {back}");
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
