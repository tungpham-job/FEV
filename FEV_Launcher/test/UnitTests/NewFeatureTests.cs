using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FuruToolLauncher.Core;
using FuruToolLauncher.UI;

// Tools gần đây, tìm nhanh, phím tắt riêng của tool yêu thích, xuất nhập thiết lập (bản 1.22.0)
internal static partial class Program
{
    private static readonly Hotkey KeyD = new(Hotkey.ToolModifiers, Key.D), KeyS = new(Hotkey.ToolModifiers, Key.S), KeyV = new(Hotkey.ToolModifiers, Key.V);

    private static void NewFeatureTests(string output, string work)
    {
        SearchTests();
        ToolKeySettingsTests(work);
        TransferTests(work);
        OldSettingsTests(work);
        WorkCopyTests(output, work);
        ToolKeyServiceTests();
        LauncherFeatureTests(output, work);
        LookTests(output, work);
        PersonalFeatureTests(output, work);
    }

    private static void SearchTests()
    {
        Check("search ignores Vietnamese marks and case", ToolSearch.Matches("Tính trọng lượng tủ điện", "TU DIEN") && ToolSearch.Matches("Đổi tên file", "doi ten"));
        Check("search words can come in any order", ToolSearch.Matches("Cơ sở dữ liệu", "lieu co") && !ToolSearch.Matches("Cơ sở dữ liệu", "co so x"));
        Check("half-width kana matches full-width", ToolSearch.Matches("筐体展開図の自動作成ツール", "ﾂｰﾙ") && ToolSearch.Matches("DXF変換ツール", "dxf変換"));
        Check("kana voiced marks are kept", !ToolSearch.Matches("ガイド", "カイド") && ToolSearch.Matches("ガイド", "ガイ"));
    }

    private static void ToolKeySettingsTests(string work)
    {
        Check("36 tool keys, all Ctrl+Alt", Hotkey.ToolKeys.Count == 36 && Hotkey.ToolKeys.All(k => k.IsToolKey) && Hotkey.ToolKeys[0].ToString() == "Ctrl+Alt+A"
            && Hotkey.ToolKeys[35].KeyText == "9" && !Hotkey.Default.IsToolKey);
        Check("known clash of a tool key is named", KeyV.KnownFunction!.Contains("Excel") && KeyD.KnownFunction is null);

        string path = Path.Combine(work, "keys", "user.json");
        UserSettings s = UserSettings.Load(path);
        s.ToolKeys["a"] = KeyD;
        for (int i = 0; i < 12; i++) s.AddRecent("r" + i, new DateTime(2026, 12, 1).AddHours(i));
        s.AddRecent("r5", new DateTime(2026, 12, 26));
        Check("recent list keeps 10, newest first, no duplicates", s.Recent.Count == 10 && s.Recent[0].Id == "r5" && s.Recent.Count(r => r.Id == "r5") == 1 && s.Recent[1].Id == "r11");
        Check("tool keys and recent tools are saved", s.Save());
        s = UserSettings.Load(path);
        Check("and read back", s.ToolKeys["a"] == KeyD && s.Recent.Count == 10 && s.Recent[0] is { Id: "r5", At.Day: 26 });

        File.WriteAllText(path, """{"toolHotkeys":{"a":"Ctrl+Alt+D","b":"Ctrl+Alt+D","c":"Ctrl+Shift+X","d":"nope","e":"Ctrl+Alt+F5"},"recent":[{"id":"x"},null,{"id":""}]}""");
        s = UserSettings.Load(path);
        Check("bad or duplicate tool keys are skipped", s.ToolKeys.Count == 1 && s.ToolKeys["a"] == KeyD && s.Recent.Single().Id == "x");
        s.ToolKeys.Clear();
        s.Recent.Clear();
        s.Save();
        Check("empty lists are not written", !File.ReadAllText(path).Contains("toolHotkeys") && !File.ReadAllText(path).Contains("recent"));
    }

    private static void TransferTests(string work)
    {
        string folder = Path.Combine(work, "transfer");
        UserSettings a = UserSettings.Load(Path.Combine(folder, "a", "user.json"));
        string tool = Path.Combine(work, "own-tool.bat");
        File.WriteAllText(tool, "@echo off");
        // Đường dẫn tool cá nhân phải ở ổ C; thư mục thử nằm ở ổ khác thì bỏ qua phần này
        bool onC = tool.StartsWith(@"C:\", StringComparison.OrdinalIgnoreCase);
        string icon = a.AddIcon([1, 2, 3], ".png");
        if (onC) a.Favorites.Put(new FavoriteItem("own", "Của tôi", tool, "file", icon), a.Favorites.Groups[0].Id);
        a.Favorites.Toggle("t9");
        a.Favorites.SaveGroup(null, "Nhóm 2");
        a.Hotkey = new Hotkey(ModifierKeys.Control | ModifierKeys.Alt, Key.L);
        a.DefaultTabId = "dev";
        a.ToolKeys["t9"] = KeyD;
        a.Appearance = Appearance.Default.ToDoc();
        a.Appearance.Columns = 2;
        a.AppFolder = @"D:\only-here";
        a.AddRecent("t9", DateTime.Now);
        Check("settings to export are saved", a.Save());
        string file = Path.Combine(folder, SettingsTransfer.DefaultFileName("F00328", new DateTime(2026, 12, 26)));
        SettingsTransfer.ExportTo(a, file);
        string json = File.ReadAllText(file);
        Check("export file name has the machine and the date", Path.GetFileName(file) == "FuruToolLauncher_F00328_20261226.json"
            && SettingsTransfer.DefaultFileName(" PC 1:\\x ", new DateTime(2026, 1, 2)) == "FuruToolLauncher_PC1x_20260102.json"
            && SettingsTransfer.DefaultFileName("", new DateTime(2026, 1, 2)) == "FuruToolLauncher_20260102.json");
        Check("export has the personal and appearance settings only", json.Contains("FuruToolLauncher.settings") && json.Contains("Ctrl+Alt+L") && json.Contains("toolHotkeys")
            && !json.Contains("only-here") && !json.Contains("\"recent\"") && (!onC || json.Contains(icon)));

        UserSettings b = UserSettings.Load(Path.Combine(folder, "b", "user.json"));
        b.AppFolder = @"E:\keep";
        b.Favorites.Toggle("t1");
        ImportedSettings imported = SettingsTransfer.ReadFile(b, file);
        Check("import is read but not applied yet", imported.Settings.Hotkey.ToString() == "Ctrl+Alt+L" && b.Hotkey == Hotkey.Default && b.Favorites.Find("t1") is not null);
        (string backup, bool saved) = SettingsTransfer.Apply(b, imported, Path.Combine(folder, "b"));
        Check("import replaces the personal settings", saved && b.Hotkey.ToString() == "Ctrl+Alt+L" && b.DefaultTabId == "dev" && b.Favorites.Find("t1") is null
            && b.Favorites.Find("t9") is not null && b.Favorites.Groups.Count == 2 && b.ToolKeys["t9"] == KeyD && b.Appearance?.Columns == 2);
        Check("but keeps the folders of this machine", b.AppFolder == @"E:\keep");
        Check("own tool icons come along", !onC || (File.Exists(Path.Combine(b.IconFolder, icon)) && File.ReadAllBytes(Path.Combine(b.IconFolder, icon)).Length == 3));
        Check("old settings are kept in a backup that can be imported", File.Exists(backup) && SettingsTransfer.ReadFile(b, backup).Settings.Favorites.Find("t1") is not null);

        string Message(string text)
        {
            try { SettingsTransfer.Read(b, text); return ""; }
            catch (UserException ex) { return ex.Message; }
        }
        Check("other files are refused", new[] { "{}", "[]", "not json", """{"type":"x","settings":{}}""", """{"type":"FuruToolLauncher.settings","settings":[]}""" }
            .All(t => Message(t).Contains("không phải file thiết lập")));
        Check("file from a newer launcher is refused", Message("""{"type":"FuruToolLauncher.settings","version":9,"settings":{}}""").Contains("mới hơn"));
        ImportedSettings unsafeIcons = SettingsTransfer.Read(b, """{"type":"FuruToolLauncher.settings","settings":{},"icons":{"..\\x.png":"AQID","a\\b.png":"AQID","ok.png":"AQID","bad.png":"%%"}}""");
        Check("icon names with folders and bad data are skipped", unsafeIcons.Icons.Keys.SequenceEqual(["ok.png"]));
    }

    private static void ToolKeyServiceTests()
    {
        using var one = new HotkeyService();
        using var two = new HotkeyService();
        const ModifierKeys mods = ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift;
        Hotkey k5 = new(mods, Key.F5), k6 = new(mods, Key.F6), k7 = new(mods, Key.F7);
        Check("tool keys register", one.SetToolKeys(new Dictionary<string, Hotkey> { ["a"] = k5, ["b"] = k6 }).Count == 0);
        Check("taken tool keys are reported", two.SetToolKeys(new Dictionary<string, Hotkey> { ["c"] = k5, ["d"] = k7 }).SequenceEqual(["c"]));
        Check("free check sees other apps, not its own keys", !two.IsFree(k6) && one.IsFree(k6) && one.IsFree(new Hotkey(mods, Key.F8)));
        Check("a tool key cannot become the launcher key", !one.Register(k5) && !two.Register(k6));
        Check("changing tool keys releases the old ones", one.SetToolKeys(new Dictionary<string, Hotkey> { ["a"] = k6 }).Count == 0 && two.IsFree(k5));
    }

    private static void LauncherFeatureTests(string output, string work)
    {
        string sample = FindSample();
        UserSettings settings = NewSettings(work);
        settings.DefaultTabId = LauncherView.FavoritesTabId;
        settings.Favorites.Toggle("t9");
        settings.Favorites.Toggle("t1");
        LauncherState state = NewState(work, sample, settings);
        state.Store.Refresh();

        // Phím tắt riêng chỉ có hiệu lực với tool đang ở tab ★
        settings.ToolKeys["t9"] = KeyD;
        settings.ToolKeys["t8"] = KeyS;
        Check("tool key works only for tools in the star tab", state.ToolKeyOf("t9") == KeyD && state.ToolKeyOf("t8") is null);
        Check("key clashes are explained", state.ToolKeyConflict(Hotkey.Default, "t1")!.Contains("mở launcher")
            && state.ToolKeyConflict(KeyD, "t1")!.Contains("Cơ sở dữ liệu") && state.ToolKeyConflict(KeyD, "t9") is null
            && state.ToolKeyConflict(KeyV, "t1")!.Contains("Excel") && state.ToolKeyConflict(KeyS, "t1") is null);
        settings.Hotkey = new Hotkey(Hotkey.ToolModifiers, Key.L);
        Check("the launcher key is not offered", state.ToolKeyConflict(settings.Hotkey, "t1")!.Contains("mở launcher"));
        settings.Hotkey = Hotkey.Default;
        state.SetToolKey("t1", KeyD);
        Check("taking a key moves it from the other tool", state.ToolKeyOf("t1") == KeyD && state.ToolKeyOf("t9") is null && !settings.ToolKeys.ContainsKey("t8"));
        state.SetToolKey("t9", KeyS);

        var window = new LauncherWindow(state);
        LauncherView View() => (LauncherView)window.DataContext;
        window.Show();
        window.UpdateLayout();
        var root = (FrameworkElement)window.Content;
        Check("key is shown under the name in the star tab", View().Tools.Single(t => t.Tool.Id == "t9") is { Note: "Ctrl+Alt+S", IsKeyNote: true, CanSetKey: true, SetKeyVisibility: Visibility.Visible });

        Button tile = Descendants(root).OfType<Button>().First(b => b.DataContext is ToolItemView { Tool.Id: "t9" });
        Check("star tab menu offers to set a key", tile.ContextMenu!.Items.OfType<MenuItem>().Any(m => (string)m.Header == "Đặt phím tắt…"));

        // Tools gần đây: rộng thêm về bên trái, chiều cao giữ nguyên
        var recentButton = (Button)window.FindName("RecentButton");
        Check("recent button reads < Gần đây", (string)recentButton.Content == "< Gần đây" && recentButton.Visibility == Visibility.Visible);
        Check("no recent tools yet", View().RecentItems.Count == 0);
        state.RecordRecent("t8");
        state.RecordRecent("gone");
        state.RecordRecent("t9");
        double width = root.ActualWidth, height = window.ActualHeight;
        // Cửa sổ đổi kích thước hoặc vị trí khi đang hiện thì phần bên phải bị nháy một khung hình
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        int moves = 0;
        window.SizeChanged += (_, _) => moves++;
        window.LocationChanged += (_, _) => moves++;
        window.ToggleRecent();
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
        Check("recent list shows existing tools, newest first", string.Join(",", View().RecentItems.Select(i => i.Tool.Id)) == "t9,t8" && View().RecentItems[0].Note == "Vừa xong");
        Check("window grows to the left, same height", window.IsRecentOpen && root.ActualWidth > width + 150 && Math.Abs(window.ActualHeight - height) < 1
            && (string)recentButton.Content == "> Gần đây");
        Point corner = window.PointToScreen(new Point(window.ActualWidth, window.ActualHeight));
        System.Drawing.Rectangle area = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
        Check("right edge stays at the corner", Math.Abs(corner.X - area.Right) < 20);
        ToolItemView recentT8 = View().RecentItems.Single(i => i.Tool.Id == "t8"), recentT9 = View().RecentItems.Single(i => i.Tool.Id == "t9");
        Check("recent menu: pin a tool that is not a favourite, no edit or key", recentT8 is { PinText: "Ghim vào yêu thích", PinEnabled: true, CanSetKey: false, EditVisibility: Visibility.Collapsed }
            && recentT9.PinText == "Bỏ ghim khỏi yêu thích");
        Save(window, Path.Combine(output, "recent.png"));
        window.Show();
        window.ToggleRecent();
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Check("closing the list gives the width back", Math.Abs(root.ActualWidth - width) < 1);
        Check("the panel stays at the right of the window", Math.Abs(root.TranslatePoint(new Point(root.ActualWidth, 0), window).X - (window.ActualWidth - 16)) < 1);
        window.ToggleRecent();
        Click(root, b => b.DataContext is TabItemView { Id: "dev" });
        Click(root, b => b.DataContext is TabItemView { Id: LauncherView.FavoritesTabId });
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Check($"the window itself does not resize or move ({moves})", moves == 0 && !window.IsRecentOpen);

        // Tìm nhanh ở mọi tab
        window.OpenSearch("co so");
        Check("search finds tools in other tabs, with the tab name", View().Groups.Single() is { Title: "開発" } g && g.Tools.Single().Tool.Id == "t9"
            && View().Tools.All(t => !t.CanSetKey && t.Note is null) && recentButton.Visibility == Visibility.Hidden);
        var search = (TextBox)window.FindName("SearchBox");
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Check("search tip is shown and matching letters are coloured", View().SearchTipVisibility == Visibility.Visible
            && string.Concat(View().Tools[0].NameParts.Where(p => p.Brush is not null).Select(p => p.Text)).Length > 0
            && string.Concat(View().Tools[0].NameParts.Select(p => p.Text)) == View().Tools[0].Name);
        search.Text = "thu";
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Check("several matches", string.Join(",", View().Tools.Select(t => t.Tool.Id)) == "t1,t2,t3");
        Save(window, Path.Combine(output, "search.png"));
        window.Show();
        search.Text = "không có tool này";
        Check("no match explains it", View() is { MessageTitle: "Không có tool nào khớp \"không có tool này\"", Message: "Thử gõ ít chữ hơn.", MessageGlyph: not null });
        window.CloseSearch();
        Check("closing the search goes back to the tab", !window.IsSearching && View().Tabs.Single(t => t.IsSelected).Id == LauncherView.FavoritesTabId && View().Tools.Count == 2);

        Click(root, b => b.DataContext is TabItemView { Id: "dev" });
        Check("other tabs: no key text, no key menu, no recent text", View().Tools.All(t => !t.CanSetKey && t.Note is null) && recentButton.Visibility == Visibility.Hidden);
        window.Hide();

        var dialog = new ToolKeyDialog(state, state.FindTool("t9")!);
        Check("quick key dialog starts with the current key", dialog.Picker.Value == KeyS);
        dialog.Picker.Press(KeyD);
        Check("used key is refused with the reason", dialog.Picker.Value == KeyS && dialog.Picker.Message.Contains("Thử BAT") && dialog.Picker.Message.Contains("Vẫn giữ Ctrl+Alt+S"));
        dialog.Picker.Press(new Hotkey(Hotkey.ToolModifiers, Key.K));
        Check("free key is taken", dialog.Picker.Value?.ToString() == "Ctrl+Alt+K" && dialog.Picker.Message.Contains("dùng được"));
        Save(dialog, Path.Combine(output, "toolkey.png"));
        dialog.Close();
    }

    /// <summary>Phần chữ khớp nằm trong ngoặc vuông.</summary>
    private static string Marked(string name, string query) => string.Concat(ToolSearch.Split(name, query).Select(p => p.IsMatch ? $"[{p.Text}]" : p.Text));

    private static void TextLookTests(Func<string, Color> hex)
    {
        Color white = Colors.White, dark = ColorMath.Dark;
        Check("the background decides the text colour", TextLook.Choose(Appearance.Default) is { Score: >= TextLook.Readable, Text: var a } && a == white
            && TextLook.Choose(Appearance.Default with { BackgroundColor = "#E9EDF0" }) is { Score: >= TextLook.Readable, Text: var b } && b == dark);
        Check("own colour is kept", TextLook.Choose(Appearance.Default with { TextColor = "#FFE9A8" }).Text == hex("#FFE9A8"));
        Check("own colour close to the background scores low", TextLook.Choose(Appearance.Default with { TextColor = "#2B3645" }) is { Score: < TextLook.Readable });

        Appearance own = Appearance.Default with { TextColor = "#FFE9A8", TextEffect = TextEffectKind.Outline };
        Check("text settings are written and read", Appearance.From(own.ToDoc(), Appearance.Default) == own);
        Check("automatic wins over the company colour", Appearance.From(Appearance.Default.ToDoc(), own).TextColor is null);
        Check("missing or bad text settings use the fallback", Appearance.From(new AppearanceDoc(), Appearance.Default) is { TextColor: null, TextEffect: TextEffectKind.Shadow }
            && Appearance.From(new AppearanceDoc { TextColor = "red", TextEffect = "glow" }, own) is { TextColor: "#FFE9A8", TextEffect: TextEffectKind.Outline });
    }

    private static void LookTests(string output, string work)
    {
        Check("matches: Vietnamese without marks", Marked("Tính trọng lượng tủ điện", "tinh dien") == "[Tính] trọng lượng tủ [điện]");
        Check("matches: half and full width kana", Marked("DXF変換ツール", "ﾂｰﾙ dxf") == "[DXF]変換[ツール]" && Marked("ﾃﾞｰﾀ整理", "データ") == "[ﾃﾞｰﾀ]整理");
        Check("matches: decomposed and circled letters", Marked("Tu\u0309 ①", "tủ 1") == "[Tu\u0309] [①]");
        Check("matches: none or empty", Marked("ABC", "x") == "ABC" && Marked("ABC", " ") == "ABC" && Marked("", "a") == "");

        Color Hex(string h) => ColorMath.Parse(h);
        TextLookTests(Hex);

        // Danh mục riêng có tên dài và file bị thiếu
        string app = Path.Combine(work, "look");
        Directory.CreateDirectory(Path.Combine(app, Catalog.LauncherFolder));
        Directory.CreateDirectory(Path.Combine(app, "A"));
        File.WriteAllText(Path.Combine(app, "A", "a.bat"), "");
        const string longName = "筐体展開図の自動作成ツール（標準タイプ用）";
        File.WriteAllText(Path.Combine(app, Catalog.LauncherFolder, "catalog.json"), $$"""
            {"schemaVersion":1,"revision":1,"tabs":[{"id":"d","name":"設計"}],"tools":[
            {"id":"s","name":"図面印刷","tabId":"d","path":"A\\a.bat"},
            {"id":"l","name":"{{longName}}","tabId":"d","path":"A\\a.bat"},
            {"id":"v","name":"Tính trọng lượng tủ điện","tabId":"d","path":"A\\a.bat"},
            {"id":"m","name":"部品表作成","tabId":"d","path":"A\\gone.bat"},
            {"id":"ml","name":"{{longName}}","tabId":"d","path":"A\\gone.bat"}]}
            """);
        UserSettings settings = NewSettings(work);
        var state = NewState(work, app, settings);
        var window = new LauncherWindow(state);
        ToolItemView Item(string id) => ((LauncherView)window.DataContext).Tools.Single(t => t.Tool.Id == id);
        Check("look test catalog is read", ((LauncherView)window.DataContext).Tools.Count == 5);
        Check("short name stays on one line", Item("s") is { NameWrapping: TextWrapping.NoWrap, FullNameTip: null, NameFontSize: 16, Note: null });
        Check("long names wrap to two lines, with the full name as a tip", Item("l") is { NameWrapping: TextWrapping.Wrap, NameFontSize: 13, FullNameTip: longName } && Item("v").NameWrapping == TextWrapping.Wrap);
        Check("missing file says so", Item("m") is { IsMissing: true, Note: "Chưa có file trên máy", IsKeyNote: false });
        Check("no room for two lines and a note: one line and a tip", Item("ml") is { NameWrapping: TextWrapping.NoWrap, FullNameTip: longName });
        Save(window, Path.Combine(output, "look-tiles.png"));
        window.Show();
        window.UpdateLayout();
        var root = (FrameworkElement)window.Content;
        Button[] tiles = [.. Descendants(root).OfType<Button>().Where(b => b.Name == "Tile")];
        Check("tiles have no background until hovered", tiles.All(b => b.Background is SolidColorBrush { Color.A: 0 }));
        Check("wrapped names fit inside the tile", tiles.All(b => Descendants(b).OfType<StackPanel>().Single().ActualHeight <= b.ActualHeight - 2));
        Check("icons are raised", tiles.All(b => ((ToolItemView)b.DataContext).Icon.Effect is not null));
        foreach (int height in new[] { 36, 40, 44, 60, 88 })
            foreach (int font in new[] { 11, 16, 22 })
            {
                state.SetLook(state.Look.WithTileHeight(height) with { FontSize = font });
                window.UpdateLayout();
                double over = Descendants(root).OfType<Button>().Where(b => b.Name == "Tile" && b.DataContext is ToolItemView { NameWrapping: TextWrapping.Wrap })
                    .Select(b => Descendants(b).OfType<StackPanel>().Single().ActualHeight - (b.ActualHeight - 2)).DefaultIfEmpty(0).Max();
                Check($"wrapped names fit at height {height}, font {font} ({over:0.0})", over <= 0.5);
            }
        state.SetLook(Appearance.Default with { BackgroundColor = "#E9EDF0" });
        Save(window, Path.Combine(output, "look-light.png"));
        foreach (TextEffectKind effect in Enum.GetValues<TextEffectKind>())
            foreach (string color in new[] { "#FFFFFF", "#22282E" })
            {
                state.SetLook(Appearance.Default with { BackgroundColor = "#808890", TextColor = color, TextEffect = effect });
                Save(window, Path.Combine(output, $"text-{effect}-{(color == "#FFFFFF" ? "light" : "dark")}.png"));
            }
        window.Close();

        // Ảnh cho Manual.html: dải báo cập nhật, tab ★ trống, tìm không thấy
        string source = Path.Combine(work, "news-source", Catalog.LauncherFolder);
        Directory.CreateDirectory(source);
        string sample = FindSample();
        JsonObject newer = JsonNode.Parse(File.ReadAllText(Path.Combine(sample, Catalog.LauncherFolder, "catalog.json")))!.AsObject();
        newer["revision"] = 999999;
        File.WriteAllText(Path.Combine(source, "catalog.json"), newer.ToJsonString());
        UserSettings plain = NewSettings(work);
        var news = new LauncherWindow(NewState(work, sample, plain, Path.GetDirectoryName(source))) { ShowActivated = false, KeepOpen = true, Opacity = 0 };
        // Việc kiểm tra ngầm phải quay lại luồng giao diện như khi launcher chạy thật
        SynchronizationContext? before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        news.ShowNearTray();
        Pump(900);
        SynchronizationContext.SetSynchronizationContext(before);
        Check("update bar is one compact line", ((FrameworkElement)news.FindName("NewsBar")) is { IsVisible: true, ActualHeight: < 50 } && (string)((Button)news.FindName("UpdateButton")).Content == "Cập nhật");
        Save(news, Path.Combine(output, "news-sample.png"));
        news.Close();
        // Nền đỏ cam gần màu nút: nút vẫn phải tách khỏi dải nhờ viền
        plain.Appearance = (Appearance.Default with { BackgroundColor = "#C03301" }).ToDoc();
        var red = new LauncherWindow(NewState(work, sample, plain, Path.GetDirectoryName(source))) { ShowActivated = false, KeepOpen = true, Opacity = 0 };
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        red.ShowNearTray();
        Pump(900);
        SynchronizationContext.SetSynchronizationContext(before);
        var update = (Button)red.FindName("UpdateButton");
        Check("update button has a border in the text colour", update.IsVisible && update.BorderBrush is SolidColorBrush { Color: var edge } && edge == Colors.White
            && ((LauncherView)red.DataContext).TileBrush is SolidColorBrush { Color.A: 255 } bar && ColorMath.Contrast(edge, bar.Color) >= 3);
        Save(red, Path.Combine(output, "news-red.png"));
        red.Close();
        plain.Appearance = null;
        plain.DefaultTabId = LauncherView.FavoritesTabId;
        var empty = new LauncherWindow(NewState(work, sample, plain));
        Check("empty star tab has a title and an icon", (LauncherView)empty.DataContext is { MessageTitle: "Chưa có tool yêu thích", MessageGlyph: not null });
        Save(empty, Path.Combine(output, "empty.png"));
        empty.Show();
        var tabs = (ItemsControl)empty.FindName("TabList");
        var find = (Button)empty.FindName("SearchButton");
        Check($"tab groove is as tall as the icon buttons ({tabs.ActualHeight:0.#}, {find.ActualHeight:0.#})", Math.Abs(tabs.ActualHeight - find.ActualHeight) < 1);
        bool asked = false;
        empty.AddRequested += () => asked = true;
        ((Button)empty.FindName("MessageAddButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        string? target = ((LauncherView)empty.DataContext).ActionTabId;
        ((Button)empty.FindName("MessageButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Check("empty star tab: one button adds a tool, the other opens a tab with tools", asked && target is not null
            && (LauncherView)empty.DataContext is { Message: null, ActionText: null, CanAddOwn: false } opened && opened.Tabs.Single(t => t.IsSelected).Id == target && opened.Tools.Count > 0);
        empty.OpenSearch("xyz");
        Save(empty, Path.Combine(output, "nomatch.png"));
        empty.Close();

        // 5 cột trên màn hình hẹp
        state.SetLook(Appearance.Default with { Columns = 5 });
        ToolItemView Narrow(double width) => LauncherView.Create(state, "d", maxWidth: width).Tools.Single(t => t.Tool.Id == "v");
        Check("names wrap by the real width on a narrow screen", LauncherView.Create(state, "d", maxWidth: 700).Tools.Single(t => t.Tool.Id == "s") is { NameWrapping: TextWrapping.NoWrap }
            && Narrow(700) is { NameWrapping: TextWrapping.Wrap, FullNameTip: not null });
        state.SetLook(Appearance.Default with { Columns = 5, TileWidth = 320 });
        settings.DefaultTabId = LauncherView.FavoritesTabId;
        var wide = new LauncherWindow(state) { ShowActivated = false, KeepOpen = true, Opacity = 0 };
        wide.ShowNearTray();
        double closedWidth = wide.ActualWidth;
        wide.ToggleRecent();
        Pump(300);
        Check("a narrow screen does not resize the window either", Math.Abs(wide.ActualWidth - closedWidth) < 1);
        System.Drawing.Rectangle screen = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
        double right = wide.PointToScreen(new Point(wide.ActualWidth, 0)).X, left = wide.PointToScreen(new Point(0, 0)).X;
        Check($"widest launcher with the recent list stays on the screen ({left:0} to {right:0} of {screen.Width})", wide.IsRecentOpen && left >= screen.Left - 20 && right <= screen.Right + 20);
        wide.Close();

        GuideTest(output, work);
        NoticeTest(output);
    }

    private static void GuideTest(string output, string work)
    {
        UserSettings settings = NewSettings(work);
        var state = NewState(work, FindSample(), settings);
        settings.Favorites.Toggle("t9");
        var window = new LauncherWindow(state) { ShowActivated = false, KeepOpen = true, Opacity = 0 };
        var page = new AppearancePage(state);
        state.Changed += page.Refresh;
        var guide = (TileGuide)window.FindName("Guide");
        T Part<T>(string name) => (T)page.FindName(name);
        window.ShowNearTray();
        Check("no tile outline in normal use", !guide.IsVisible);
        Part<ColorEditor>("BackgroundEditor").Choose("#17413C");
        Check("a colour change shows no outline", !guide.IsVisible);
        Part<Slider>("WidthSlider").Value = 240;
        Pump(100);
        int tools = ((LauncherView)window.DataContext).Tools.Count;
        Check($"width slider outlines tiles and empty cells ({guide.Used.Count} + {guide.Empty.Count})", guide.IsVisible && guide.Used.Count == tools && guide.Used.Count + guide.Empty.Count == state.Look.Columns * state.Look.Rows);
        Check("outline follows the tile size", guide.Used.Concat(guide.Empty).All(r => Math.Abs(r.Width - 240) < 1 && r.Height == state.Look.TileHeight));
        Part<Slider>("HeightSlider").Value = 60;
        Pump(100);
        Check("outline follows the height", guide.Used.Concat(guide.Empty).All(r => r.Height == 60) && guide.Used.Count + guide.Empty.Count == state.Look.Columns * state.Look.Rows);
        Save(window, Path.Combine(output, "guide.png"));
        Check("hiding the launcher ends the outline", guide.Visibility == Visibility.Collapsed);
        window.ShowNearTray();
        ((RadioButton)Part<StackPanel>("SizeButtons").Children[0]).IsChecked = true;
        Pump(100);
        Check("presets show the outline", guide.IsVisible);
        Pump(1300);
        Check("outline goes away by itself", !guide.IsVisible);
        Click((FrameworkElement)window.Content, b => b.DataContext is TabItemView { Id: LauncherView.FavoritesTabId });
        Part<Slider>("FontSlider").Value = 15;
        Pump(100);
        Check("star tab: one tile, the rest is empty", guide.IsVisible && guide.Used.Count == 1 && guide.Empty.Count >= 7);
        Save(window, Path.Combine(output, "guide-star.png"));
        window.Close();
    }

    private static void NoticeTest(string output)
    {
        IntPtr front = IntPtr.Zero;
        var notice = new OpeningNotice { FrontWindow = () => front };
        notice.Start("DXF変換ツール");
        Check("opening notice waits before it shows", notice.IsRunning && !notice.IsVisible);
        Pump(700);
        Check("opening notice is shown without taking focus", notice.IsVisible && !notice.IsActive);
        Point corner = notice.PointToScreen(new Point(notice.ActualWidth, notice.ActualHeight));
        System.Drawing.Rectangle area = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
        Check("opening notice is in the corner", Math.Abs(corner.X - area.Right) < 20 && Math.Abs(corner.Y - area.Bottom) < 20);
        var tool = new Window { Width = 10, Height = 10, Opacity = 0, AllowsTransparency = true, WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false };
        tool.Show();
        front = new System.Windows.Interop.WindowInteropHelper(tool).Handle;
        Pump(300);
        Check("opening notice ends when a new window comes to the front", !notice.IsVisible && !notice.IsRunning);
        notice.Start("DXF変換ツール");
        Pump(700);
        Check("a window that was already open does not end it", notice.IsVisible);
        notice.Finish();
        Check("opening notice can be ended", !notice.IsVisible && !notice.IsRunning);
        tool.Close();
        front = IntPtr.Zero;
        Save(notice, Path.Combine(output, "notice.png"), 30);
        // "Tạo" gõ bằng Unicode tổ hợp: chữ a và dấu nặng rời
        notice.Start("Ta\u0323o Report");
        var text = (TextBlock)notice.FindName("NoticeText");
        Check("opening notice joins Vietnamese marks", text.Text == "Đang mở Tạo Report…");
        Save(notice, Path.Combine(output, "notice-vi.png"), 30);
        notice.Finish();
        notice.Start("x");
        Pump(5600);
        Check("opening notice goes away by itself", !notice.IsVisible && !notice.IsRunning);
        notice.Close();
    }

    private static void PersonalFeatureTests(string output, string work)
    {
        UserSettings settings = NewSettings(work);
        settings.Favorites.Toggle("t9");
        settings.Favorites.Toggle("t1");
        LauncherState state = NewState(work, FindSample(), settings);
        state.Store.Refresh();
        state.SetToolKey("t9", KeyD);
        state.SetToolKey("t1", KeyS);
        var window = new SettingsWindow(state, _ => true);
        var page = (PersonalPage)window.CurrentPage!;
        var clear = (Button)page.FindName("ClearKeysButton");
        // Chụp trước để trang được dàn và có đủ các dòng tool
        Save(window, Path.Combine(output, "personal-keys.png"));
        Check("page title", Texts(page).Contains("Thiết lập Cá nhân"));
        Check("tool rows show their key", Texts(page).Any(t => t.StartsWith("Ctrl+Alt+D  ·  Tool công ty")));
        Check("clear keys is on while there are keys", clear.IsEnabled && clear.Visibility == Visibility.Visible);

        Check("personal page has no export or import buttons", !Texts(page).Contains("Xuất…") && !Texts(page).Contains("Nhập…"));

        // Xuất, nhập nằm ở cuối trang Giới thiệu
        window.Navigate(SettingsPage.About);
        var about = (AboutPage)window.CurrentPage!;
        Save(window, Path.Combine(output, "about-backup.png"));
        static double Top(FrameworkElement e, FrameworkElement root) => e.TranslatePoint(new Point(0, 0), root).Y;
        var info = (FrameworkElement)about.FindName("InfoArea");
        var export = (Button)about.FindName("ExportButton");
        Check("about page: info in the middle, backup at the bottom, login is a button",
            Top(info, about) < Top(export, about) && Texts(about).Contains("Xuất/Nhập toàn bộ thiết lập ở trang Cá nhân và Giao diện")
            && Texts(about).Contains("Mở hướng dẫn sử dụng") && !Texts(about).Contains("Xác nhận")
            && (string)((Button)window.FindName("AccountButton")).Content == "Đăng nhập admin");
        Check("manual path is in the launcher folder", about.ManualPath == Path.Combine(state.Store.AppFolder, "FuruToolLauncher", "Manual.html"));
        var login = new LoginDialog(state) { Owner = window, ShowActivated = false, Opacity = 0 };
        Save(login, Path.Combine(output, "login.png"));
        Check("login popup has the password box and Xác nhận, Hủy", Texts(login).Contains("Đăng nhập admin") && Texts(login).Contains("Xác nhận") && Texts(login).Contains("Hủy"));
        login.Close();

        string file = Path.Combine(work, "export", "mine.json");
        Check("export from the about page", about.Export(file) && File.Exists(file) && ((TextBlock)about.FindName("BackupText")).Text.Contains(file));
        window.Navigate(SettingsPage.Personal);
        page = (PersonalPage)window.CurrentPage!;
        clear = (Button)page.FindName("ClearKeysButton");
        page.ClearKeys(ask: false);
        Check("clear keys removes them all, tools stay", settings.ToolKeys.Count == 0 && settings.Favorites.Items.Count() == 2 && !clear.IsEnabled);
        settings.Favorites.Remove("t1");
        window.Navigate(SettingsPage.About);
        about = (AboutPage)window.CurrentPage!;
        Check("import from the about page brings them back", about.Import(file, ask: false) && settings.ToolKeys.Count == 2 && settings.Favorites.Find("t1") is not null);

        // Bỏ ghim thì phím tắt riêng mất theo
        settings.Favorites.Toggle("t9");
        state.PruneToolKeys();
        Check("unpinned tool loses its key", !settings.ToolKeys.ContainsKey("t9") && settings.ToolKeys.ContainsKey("t1"));

        var fav = new FavoriteDialog(state, settings.Favorites.Find("t1"), settings.Favorites.Groups[0].Id) { Owner = window };
        var picker = (ToolKeyPicker)fav.FindName("KeyPicker");
        var toggle = (Button)fav.FindName("KeyToggle");
        var now = (TextBlock)fav.FindName("KeyNow");
        Check("the key table is folded, the current key is shown", picker.Visibility == Visibility.Collapsed && now.Text == KeyS.ToString() && (string)toggle.Content == "Đổi phím…"
            && ((Button)fav.FindName("KeyClear")).Visibility == Visibility.Visible);
        toggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Check("the button unfolds the table", picker.Visibility == Visibility.Visible && (string)toggle.Content == "Đóng bảng phím");
        // Ctrl+Alt+V là phím dán đặc biệt của Excel nên không dùng được
        picker.Press(new Hotkey(Hotkey.ToolModifiers, Key.V));
        Check("a used key keeps the table open with the reason", picker.Visibility == Visibility.Visible && picker.Message.Length > 0 && now.Text == KeyS.ToString());
        Check("edit dialog shows the current key", picker.Value == KeyS);
        picker.Press(new Hotkey(Hotkey.ToolModifiers, Key.Q));
        Check("choosing a free key folds the table again", picker.Visibility == Visibility.Collapsed && now.Text == "Ctrl+Alt+Q");
        Check("edit dialog saves the new key", fav.Save() && settings.ToolKeys["t1"].ToString() == "Ctrl+Alt+Q");
        Save(fav, Path.Combine(output, "favorite-key.png"));
        fav.Close();

        using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file)))
            Check("export file lists the icons it carries", doc.RootElement.GetProperty("icons").ValueKind == JsonValueKind.Object);
        window.Close();
    }
}
