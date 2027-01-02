using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FuruToolLauncher.Core;
using FuruToolLauncher.UI;

// Chạy: dotnet run --project test\UnitTests -- <thư mục lưu ảnh> [main|admin|update]
// Bỏ trống phần cuối để chạy hết. Các phần chạy cùng lúc được nếu dùng thư mục ảnh khác nhau.
// Không mở launcher; cửa sổ chỉ được vẽ ra ảnh để xem bố cục.
internal static partial class Program
{
    private static int _failed;

    private static void Check(string name, bool ok)
    {
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}");
        if (!ok) _failed++;
    }

    private static bool Throws<T>(Action action) where T : Exception
    {
        try { action(); return false; }
        catch (T) { return true; }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        string output = args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "out");
        string work = Path.Combine(output, "work");
        if (Directory.Exists(work)) Directory.Delete(work, recursive: true);
        Directory.CreateDirectory(work);
        Log.Folder = Path.Combine(work, "log");

        // FURU_SHOT_DARK=1: mọi cửa sổ ở chế độ tối, dùng khi xem ảnh
        Shade(Environment.GetEnvironmentVariable("FURU_SHOT_DARK") is not null);

        string part = args.Length > 1 ? args[1] : "";
        if (part is "" or "main")
        {
            MainTests(output, work);
            MotionTests(work);
        }
        if (part is "" or "update")
        {
            UpdateTests(output, work);
            ThemeTests(output, work);
        }
        if (part is "" or "admin")
        {
            DefaultGroupTests(output, work);
            DuplicateTests(output, work);
            AdminTests.Run(output, work, FindSample(), Check);
        }

        Console.WriteLine(_failed == 0 ? "ALL PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;
    }

    private static void MainTests(string output, string work)
    {
        HotkeyTests();
        SettingsTests(work);
        CatalogTests();
        StoreTests(work);
        RunnerTests(work);
        IconTests();
        RenderTests(output, work);
        FavoriteTests(output, work);
        SettingsWindowTests(output, work);
        PersonalFavoriteTests(output, work);
        NewFeatureTests(output, work);
    }

    private static void HotkeyTests()
    {
        Check("default hotkey", Hotkey.TryParse("Ctrl+Shift+Z", out Hotkey? a) && a == Hotkey.Default && a.ToString() == "Ctrl+Shift+Z" && Hotkey.TryCreate(a.Modifiers, a.Key, out _, out _));
        Check("hotkey Ctrl+Alt+1", Hotkey.TryParse("ctrl + alt + 1", out Hotkey? b) && b.Key == Key.D1 && b.ToString() == "Ctrl+Alt+1");
        Check("hotkey rejects bad input", new[] { null, "", "A", "Shift+A", "Ctrl", "Ctrl+A+B", "Ctrl+Nope", "Ctrl+12" }.All(t => !Hotkey.TryParse(t, out _)));
    }

    private static string Json(string tools, string appearance = "null", int schema = 1) =>
        $$"""{"schemaVersion":{{schema}},"revision":7,"appearance":{{appearance}},"tabs":[{"id":"b","name":"B","order":2},{"id":"a","name":"A","order":1}],"tools":[{{tools}}]}""";

    private static void CatalogTests()
    {
        const string root = @"C:\apps\_SysApps";
        Catalog c = Catalog.Parse(Json("""{"id":"2","name":"y","tabId":"a","path":"x\\y.BAT","order":2},{"id":"1","name":"図面 Đo","tabId":"a","path":"z.exe","order":1},{"id":"1","name":"dup","tabId":"a","path":"z.exe","order":3},{"id":"3","name":"no tab","tabId":"zz","path":"z.exe"}"""), root);
        Check("tabs and tools are sorted", c.Tabs[0].Id == "a" && string.Join(",", c.Tools.Select(t => t.Id)) == "1,2");
        Check("bad tools are skipped with a warning", c.Warnings.Count == 2);
        Check("full path", c.Tools[1].FullPath == root + @"\x\y.BAT");
        Check("defaults when appearance is missing", c.Appearance == Appearance.Default);
        // Tên gõ bằng Unicode tổ hợp: "Tạo" là chữ a và dấu nặng rời
        c = Catalog.Parse(Json("""{"id":"1","name":" Ta\u0323o Report ","tabId":"a","path":"z.exe"}"""), root);
        Check("Vietnamese marks in names are joined", c.Tools[0].Name == "Tạo Report" && c.Tools[0].Name.Length == 10);

        Appearance l = Catalog.Parse(Json("", """{"columns":9,"tileWidth":1,"tileHeight":999,"fontSize":0,"backgroundColor":"red","backgroundOpacity":0,"buttonOpacity":5}"""), root).Appearance;
        Check("appearance is clamped", l == new Appearance(5, 5, 120, 88, 11, 36, "#1F2937"));

        string?[] bad = [null, "", @"..\x.exe", @"a\..\..\x.exe", @"C:\Windows\notepad.exe", @"\x.exe", @"\\srv\x.exe", "x.zip", "x.exe.zip", @"..\x.lnk", "x", @"..\_SysAppsEvil\x.exe"];
        Check("unsafe tool paths are rejected", bad.All(p => Catalog.ResolveToolPath(root, p) is null));
        Check("path inside the folder is accepted", Catalog.ResolveToolPath(root + @"\", @"a\..\b.hta") == root + @"\b.hta");

        string[] types = ["exe", "bat", "cmd", "com", "ps1", "msi", "msc", "scr", "hta", "html", "htm", "lnk", "url"];
        Check("every double-click type is accepted", types.All(t => Catalog.ResolveToolPath(root, "a." + t) is not null && Catalog.ResolveToolPath(root, "a." + t.ToUpperInvariant()) is not null
            && Catalog.ToolFilter.Contains("*." + t)));

        string?[] badFolders = [null, "", "x", @"\x", "C:x", @"\\?\C:\x", @"\\.\C:\x"];
        Check("folder paths: any drive or server, full path only", badFolders.All(p => Catalog.CheckFolder(p) is null)
            && Catalog.CheckFolder(@"E:\") == @"E:\" && Catalog.CheckFolder(@"c:\a\..\図面\") == @"c:\図面" && Catalog.CheckFolder(@"\\srv\share\x") == @"\\srv\share\x"
            && Catalog.FolderName(@"E:\") == "E:" && Catalog.FolderName(@"C:\図面") == "図面");
        c = Catalog.Parse(Json("""{"id":"1","name":"f","tabId":"a","path":"E:\\図面","isFolder":true},{"id":"2","name":"no flag","tabId":"a","path":"E:\\図面"},{"id":"3","name":"flag on a file","tabId":"a","path":"x\\y.exe","isFolder":true}"""), root);
        Check("catalog folder needs the flag and a full path", c.Tools.Single() is { Id: "1", IsFolder: true, FullPath: @"E:\図面" } && c.Warnings.Count == 2);

        Check("broken JSON throws", Throws<JsonException>(() => Catalog.Parse("{\"tabs\":[", root)));
        Check("newer schema throws", Throws<InvalidDataException>(() => Catalog.Parse(Json("", schema: 2), root)));
        Check("no tabs throws", Throws<InvalidDataException>(() => Catalog.Parse("""{"schemaVersion":1}""", root)));
    }

    private static void StoreTests(string work)
    {
        string app = Path.Combine(work, "app"), cache = Path.Combine(work, "cache");
        var store = new CatalogStore(app, cache);
        Check("missing folder gives no catalog", !store.Refresh() && store.Current is null);

        Directory.CreateDirectory(Path.GetDirectoryName(store.CatalogPath)!);
        File.WriteAllText(store.CatalogPath, Json(""));
        Check("catalog appears after sync", store.Refresh() && store.Current!.Revision == 7 && store.InstalledRevision == 7);
        Check("unchanged file is not reloaded", !store.Refresh());

        File.WriteAllText(store.CatalogPath, "{ half written");
        Check("broken file keeps last good catalog", !store.Refresh() && store.Current!.Revision == 7 && store.InstalledRevision == 0);
        Check("last good catalog survives restart", new CatalogStore(app, cache) is var s2 && s2.Refresh() && s2.Current!.Revision == 7);

        File.WriteAllText(store.CatalogPath, Json("").Replace("\"revision\":7", "\"revision\":18"));
        using (new FileStream(store.CatalogPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Check("locked file is not loaded", !store.Refresh());
        Check("and is retried afterwards", store.Refresh() && store.Current!.Revision == 18 && store.InstalledRevision == 18);
        using (new FileStream(store.CatalogPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Check("locked file keeps the installed revision", !store.Refresh() && store.InstalledRevision == 18);
        Check("other app folder does not use this cache", !new CatalogStore(app + "2", cache).Refresh());
    }

    private static void RunnerTests(string work)
    {
        // Tên thư mục có dấu cách, tiếng Việt và tiếng Nhật
        string folder = Path.Combine(work, "tool Đo 図面");
        Directory.CreateDirectory(folder);
        string bat = Path.Combine(folder, "run.bat"), result = Path.Combine(folder, "result.txt");
        File.WriteAllText(bat, "@echo off\r\necho done> result.txt\r\nexit\r\n");
        string? error = ToolRunner.Start(bat);
        for (int i = 0; i < 50 && !File.Exists(result); i++) Thread.Sleep(100);
        Check("bat runs in its own folder", error is null && File.Exists(result));
        Check("folder is opened as a folder, never as a program next to it", ToolRunner.CreateFolderStartInfo(@"C:\a\b") is { UseShellExecute: true, FileName: @"C:\a\b\" }
            && ToolRunner.CreateFolderStartInfo(@"E:\").FileName == @"E:\");
        CatalogTool Folder(string p) => new("f", "f", "", p, IconSource.Builtin, null, null, IsFolder: true);
        Check("missing folder, or a file in its place, returns an error", ToolRunner.Start(Folder(Path.Combine(folder, "none"))) is not null && ToolRunner.Start(Folder(bat)) is not null);
        Check("missing file returns an error", ToolRunner.Start(Path.Combine(folder, "none.exe")) is not null);

        // Shortcut: tham số và thư mục làm việc lấy từ trong shortcut
        string other = Path.Combine(folder, "đích");
        Directory.CreateDirectory(other);
        string target = Path.Combine(other, "args.bat"), args = Path.Combine(other, "args.txt"), lnk = Path.Combine(folder, "更新 Đo.lnk");
        File.WriteAllText(target, "@echo off\r\necho %1> args.txt\r\nexit\r\n");
        MakeShortcut(lnk, target, "-r", other);
        Shortcut? link = Task.Run(() => Shortcut.Read(lnk)).Result;
        Check("shortcut is read", link is { Arguments: "-r" } && link.Target.Equals(target, StringComparison.OrdinalIgnoreCase) && link.IconFile == link.Target);
        error = Task.Run(() => ToolRunner.Start(lnk)).Result;
        for (int i = 0; i < 50 && !(File.Exists(args) && new FileInfo(args).Length > 0); i++) Thread.Sleep(100);
        Thread.Sleep(200);
        Check("shortcut runs with its arguments and folder", error is null && File.Exists(args) && File.ReadAllText(args).Trim() == "-r");
        File.WriteAllText(Path.Combine(folder, "broken.lnk"), "x");
        Check("broken shortcut is not an exception", Shortcut.Read(Path.Combine(folder, "broken.lnk")) is null);
        string gone = Path.Combine(folder, "gone.exe");
        File.WriteAllText(gone, "");
        MakeShortcut(lnk, gone, "", "");
        File.Delete(gone);
        Check("shortcut keeps a missing target", Shortcut.Read(lnk)!.Target.EndsWith("gone.exe"));
        var missing = Task.Run(() => ToolRunner.Start(lnk));
        Check("missing target is explained", missing.Wait(10000) && missing.Result is { } text && text.Contains("gone.exe"));
        foreach ((string name, string script) in new[] { ("chạy 図面.cmd", "@echo off\r\necho done> cmd.txt\r\nexit\r\n"), ("it's chạy 図面.ps1", "Set-Content ps1.txt (Split-Path $PSCommandPath -Leaf).Length") })
        {
            string file = Path.Combine(folder, name), output = Path.Combine(folder, Path.GetExtension(name)[1..] + ".txt");
            File.WriteAllText(file, script);
            error = ToolRunner.Start(file);
            for (int i = 0; i < 200 && !(File.Exists(output) && new FileInfo(output).Length > 0); i++) Thread.Sleep(100);
            Check($"{Path.GetExtension(name)} runs in its own folder", error is null && File.Exists(output));
        }
        Check("missing ps1 returns an error", ToolRunner.Start(Path.Combine(folder, "none.ps1")) is not null);
        Check("msi, msc, com, scr and url are opened by Windows", new[] { "msi", "msc", "com", "scr", "url" }.All(t =>
            ToolRunner.CreateStartInfo(@"C:\a\b." + t) is { UseShellExecute: true, ArgumentList.Count: 0 } info && info.FileName == @"C:\a\b." + t));

        string web = Path.Combine(folder, "社内 Web.url");
        File.WriteAllText(web, "[InternetShortcut]\r\nURL=https://example.com/a?b=1\r\n");
        Check("web shortcut is read", Shortcut.Read(web) is { IsWeb: true, Target: "https://example.com/a?b=1", IconFile: "" } && ToolIcon.ExtractFromExe(web) is null);
        File.WriteAllText(web, "[InternetShortcut]\r\nURL=file:///C:/none/gone.pdf\r\nIconIndex=0\r\nIconFile=%SystemRoot%\\System32\\charmap.exe\r\n");
        Check("url to a file is read", Shortcut.Read(web) is { IsWeb: false, Target: @"C:\none\gone.pdf" } && ToolIcon.ExtractFromExe(web) is not null);
        Check("url to a missing file is explained", ToolRunner.Start(web)?.Contains("gone.pdf") == true);
        File.WriteAllText(web, "x");
        Check("broken url is not an exception", Shortcut.Read(web) is null);

        Check("working folder is set", ToolRunner.CreateStartInfo(@"C:\a\b.hta").WorkingDirectory == @"C:\a");
    }

    /// <summary>WScript.Shell không nhận đường dẫn tiếng Việt, nên chỉ dùng để tạo file rồi điền nội dung bằng Shell.Application.</summary>
    internal static void MakeShortcut(string path, string target, string arguments, string folder)
    {
        string temp = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid() + ".lnk");
        dynamic script = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        dynamic empty = script.CreateShortcut(temp);
        empty.TargetPath = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        empty.Save();
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        dynamic link = shell.NameSpace(Path.GetDirectoryName(temp)).ParseName(Path.GetFileName(temp)).GetLink;
        link.Path = target;
        link.Arguments = arguments;
        link.WorkingDirectory = folder;
        link.Save();
        File.Move(temp, path, overwrite: true);
    }

    private static void IconTests()
    {
        BuiltinIcon[] all = IconLibrary.Groups.SelectMany(g => g.Icons).ToArray();
        Check("202 icons in 5 groups", all.Length == 202 && IconLibrary.Groups.Count == 5);
        foreach (BuiltinIcon icon in all) ToolIcon.CreateBuiltin(icon, "#0B5C99");
        var face = new Typeface(new FontFamily("Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        Check("every glyph exists in Segoe MDL2 Assets", face.TryGetGlyphTypeface(out GlyphTypeface glyphs)
            && all.Where(i => i.Glyph is not null).All(i => glyphs.CharacterToGlyphMap.ContainsKey(Convert.ToInt32(i.Glyph, 16))));
        Check("group icons exist", IconLibrary.Groups.All(g => IconLibrary.Get(g.Icon).Id == g.Icon));
        Check("unknown icon falls back", IconLibrary.Get("nope").Id == IconLibrary.FallbackId);
    }

    private static void RenderTests(string output, string work)
    {
        string sample = FindSample();
        var store = new CatalogStore(sample, Path.Combine(work, "cache"));
        store.Refresh();
        Check("sample catalog skips the two bad tools", store.Current!.Tools.Count == 9);
        Check("sample icon ids exist", store.Current.Tools.Where(t => t.IconSource == IconSource.Builtin).All(t => IconLibrary.Get(t.Icon).Id == t.Icon));

        Save(new LauncherWindow(NewState(work, sample)), Path.Combine(output, "sample.png"));

        string app = Path.Combine(work, "light");
        Directory.CreateDirectory(Path.Combine(app, Catalog.LauncherFolder));
        File.WriteAllText(Path.Combine(app, Catalog.LauncherFolder, "catalog.json"), File.ReadAllText(store.CatalogPath)
            .Replace("\"columns\": 3", "\"columns\": 1").Replace("#1F2937", "#F4E8D3").Replace("\"fontSize\": 14", "\"fontSize\": 18"));
        Save(new LauncherWindow(NewState(work, app)), Path.Combine(output, "light.png"));

        var bare = new LauncherWindow(NewState(work, Path.Combine(work, "nothing")));
        Save(bare, Path.Combine(output, "nocatalog.png"));
        Check("no catalog: an update button, no second strip", bare.DataContext is LauncherView { ActionText: "Cập nhật", ActionTabId: null, CanAddOwn: false, MessageNote: not null }
            && ((Button)bare.FindName("MessageButton")).IsEnabled && ((Border)bare.FindName("NewsBar")).Visibility == Visibility.Collapsed);
    }

    private static LauncherState NewState(string work, string app, UserSettings? settings = null, string? source = null) =>
        new(settings ?? NewSettings(work), app, source ?? Path.Combine(work, "no-source"), Path.Combine(work, "cache"));

    /// <summary>Tắt hiệu ứng để ảnh chụp không rơi vào lúc đang mờ dở và không có màn hình của người đang chạy thử.</summary>
    private static UserSettings NewSettings(string work)
    {
        UserSettings settings = UserSettings.Load(Path.Combine(work, Guid.NewGuid() + ".json"));
        settings.Animations = false;
        return settings;
    }

    private static void SettingsTests(string work)
    {
        Check("captured hotkey is created", Hotkey.TryCreate(ModifierKeys.Control | ModifierKeys.Alt, Key.L, out Hotkey? k, out _) && k.ToString() == "Ctrl+Alt+L");
        Check("known hotkeys name the function they clash with", !Hotkey.TryCreate(ModifierKeys.Control, Key.F, out _, out string? clash) && clash.Contains("Ctrl+F bị trùng với chức năng tìm kiếm")
            && !Hotkey.TryCreate(ModifierKeys.Windows | ModifierKeys.Shift, Key.S, out _, out clash) && clash.Contains("chụp màn hình")
            && !Hotkey.TryCreate(ModifierKeys.Control | ModifierKeys.Shift, Key.Left, out _, out _) && Hotkey.TryCreate(ModifierKeys.Control, Key.Space, out _, out _));
        Check("hotkey without Ctrl, Alt or Win is refused", !Hotkey.TryCreate(ModifierKeys.Shift, Key.L, out _, out _));
        Check("unsupported and common keys are refused", !Hotkey.TryCreate(ModifierKeys.Control, Key.Oem3, out _, out _)
            && !Hotkey.TryCreate(ModifierKeys.Control, Key.C, out _, out _) && !Hotkey.TryCreate(ModifierKeys.Alt, Key.F4, out _, out _));
        Key[] all = Enum.GetValues<Key>();
        Check("every accepted hotkey can be read back", all.All(key =>
            !Hotkey.TryCreate(ModifierKeys.Control | ModifierKeys.Alt, key, out Hotkey? h, out _) || (Hotkey.TryParse(h.ToString(), out Hotkey? back) && back == h)));

        string path = Path.Combine(work, "settings", "user.json");
        UserSettings s = UserSettings.Load(path);
        Check("defaults without a file", s.Hotkey == Hotkey.Default && s.DefaultTabId is null && s.Favorites.Items.Count() == 0 && !File.Exists(path));
        s.Hotkey = k!;
        s.DefaultTabId = "dev";
        s.Favorites.Toggle("b"); s.Favorites.Toggle("a"); s.Favorites.Toggle("c"); s.Favorites.Toggle("a");
        Check("save creates the folder", s.Save());
        s = UserSettings.Load(path);
        Check("settings survive restart", s.Hotkey == k && s.DefaultTabId == "dev" && string.Join(",", s.Favorites.Items.Select(i => i.Id)) == "b,c");

        File.WriteAllText(path, """{"Hotkey":"nope","appearance":{"columns":2},"appFolder":"D:\\x","favorites":["a","a",null]}""");
        s = UserSettings.Load(path);
        string moved = Path.Combine(Path.GetDirectoryName(path)!, "moved.json");
        File.WriteAllText(moved, """{"hotkey":"Ctrl+Space"}""");
        UserSettings old = UserSettings.Load(moved);
        Check("old default hotkey becomes the new one", old.Hotkey == Hotkey.Default && old.Save() && !File.ReadAllText(moved).Contains("hotkey"));
        old.Hotkey = Hotkey.OldDefault;
        Check("choosing the old key again is kept", old.Save() && UserSettings.Load(moved).Hotkey == Hotkey.OldDefault);
        File.WriteAllText(moved, """{"hotkey":"Ctrl+Alt+L"}""");
        Check("own hotkey of an old file is kept", UserSettings.Load(moved).Hotkey.ToString() == "Ctrl+Alt+L");

        Check("bad values fall back one by one", s.Hotkey == Hotkey.Default && s.AppFolder == @"D:\x" && s.Favorites.Items.Count() == 1);
        s.Save();
        using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path)))
            Check("unknown settings are kept, no duplicate names", doc.RootElement.GetProperty("appearance").GetProperty("columns").GetInt32() == 2
                && doc.RootElement.GetProperty("appFolder").GetString() == @"D:\x"
                && !doc.RootElement.EnumerateObject().Any(e => e.Name.Equals("hotkey", StringComparison.OrdinalIgnoreCase)));
        s.Hotkey = Hotkey.OldDefault;
        s.Save();
        using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path)))
            Check("own hotkey is written once", doc.RootElement.EnumerateObject().Count(e => e.Name.Equals("hotkey", StringComparison.OrdinalIgnoreCase)) == 1);

        foreach (string broken in new[] { "{ half", "[1]", "null", """{"favorites":"x"}""" })
        {
            File.WriteAllText(path, broken);
            s = UserSettings.Load(path);
            Check($"broken file is kept as .bad: {broken}", s.Favorites.Items.Count() == 0 && File.ReadAllText(path + ".bad") == broken && s.Save());
        }

        File.WriteAllText(path, """{"favorites":["keep"]}""");
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) s = UserSettings.Load(path);
        Check("a file that could not be read is not overwritten", !s.Save() && File.ReadAllText(path).Contains("keep"));

        using var one = new HotkeyService();
        using var two = new HotkeyService();
        const ModifierKeys mods = ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift;
        Hotkey f9 = new(mods, Key.F9), f10 = new(mods, Key.F10), f11 = new(mods, Key.F11);
        Check("hotkeys register", one.Register(f9) && two.Register(f10));
        Check("taken hotkey is refused", !one.Register(f10));
        Check("and the old one is still held", !two.Register(f9));
        Check("change releases the old hotkey", one.Register(f11) && one.Register(f11) && two.Register(f9) && one.Register(f10));
    }

    private static void Click(FrameworkElement root, Func<Button, bool> match) =>
        Descendants(root).OfType<Button>().First(match).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    private static IEnumerable<DependencyObject> Descendants(DependencyObject node)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(node, i);
            yield return child;
            foreach (DependencyObject d in Descendants(child)) yield return d;
        }
    }

    private static void FavoriteTests(string output, string work)
    {
        string sample = FindSample();
        UserSettings settings = NewSettings(work);
        settings.DefaultTabId = "dev";
        var window = new LauncherWindow(NewState(work, sample, settings));
        LauncherView View() => (LauncherView)window.DataContext;
        Check("default tab is opened, star tab comes first", View().Tabs.Single(t => t.IsSelected).Id == "dev" && View().Tabs[0].Name == "★");

        Save(window, Path.Combine(output, "dev.png"));
        window.Show();
        window.UpdateLayout();
        var root = (FrameworkElement)window.Content;
        Button tile = Descendants(root).OfType<Button>().First(b => b.DataContext is ToolItemView { Tool.Id: "t9" });
        ContextMenu menu = tile.ContextMenu!;
        menu.PlacementTarget = tile;
        menu.IsOpen = true;
        menu.UpdateLayout();
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        MenuItem pin = menu.Items.OfType<MenuItem>().Single(m => ((string)m.Header).Contains("yêu thích"));
        Check("staff menu has no admin items", menu.Items.OfType<FrameworkElement>().Count(i => i.Visibility == Visibility.Visible) == 2);
        Check("context menu offers to pin", (string)pin.Header == "Ghim vào yêu thích");
        pin.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        menu.IsOpen = false;
        Check("pin is saved and the menu text changes", settings.Favorites.Find("t9") is not null && View().Tools.Single(t => t.Tool.Id == "t9").PinText == "Bỏ ghim khỏi yêu thích");

        settings.Favorites.Toggle("gone");
        settings.Favorites.Toggle("t1");
        window.UpdateLayout();
        Click(root, b => b.DataContext is TabItemView { Id: LauncherView.FavoritesTabId });
        Check("star tab keeps pin order and hides deleted tools", string.Join(",", View().Tools.Select(t => t.Tool.Id)) == "t9,t1");
        Save(window, Path.Combine(output, "favorites.png"));

        // Kéo sang màn hình khác rồi mở lại: vẫn phải về góc phải màn hình chính
        window.Hide();
        foreach (System.Windows.Forms.Screen screen in System.Windows.Forms.Screen.AllScreens)
        {
            window.Left = screen.Bounds.Left + 50;
            window.Top = screen.Bounds.Top + 50;
            window.ShowNearTray();
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Point corner = window.PointToScreen(new Point(window.ActualWidth, window.ActualHeight));
            System.Drawing.Rectangle area = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
            Check($"opens on the main screen, coming from {screen.Bounds.Left}", Math.Abs(corner.X - area.Right) < 20 && Math.Abs(corner.Y - area.Bottom) < 20);
            window.Hide();
        }
        window.Show();
        window.UpdateLayout();

        bool requested = false;
        window.SettingsRequested += () => requested = true;
        Click(root, b => (string?)b.ToolTip == "Thiết lập");
        Check("gear asks for settings", requested);

        settings.DefaultTabId = "deleted-tab";
        Check("deleted default tab falls back to the first tab", ((LauncherView)new LauncherWindow(NewState(work, sample, settings)).DataContext).Tabs.Single(t => t.IsSelected).Id == "design");
        settings.DefaultTabId = LauncherView.FavoritesTabId;
        Check("star tab can be the default", ((LauncherView)new LauncherWindow(NewState(work, sample, settings)).DataContext).Tabs[0].IsSelected);
        UserSettings empty = NewSettings(work);
        empty.DefaultTabId = LauncherView.FavoritesTabId;
        Check("empty star tab explains how to pin", ((LauncherView)new LauncherWindow(NewState(work, sample, empty)).DataContext).Message!.Contains("bấm phải"));
    }

    private static void SettingsWindowTests(string output, string work)
    {
        UserSettings settings = NewSettings(work);
        LauncherState state = NewState(work, FindSample(), settings);
        state.Store.Refresh();
        bool free = true;
        var window = new SettingsWindow(state, _ => free);
        var page = (PersonalPage)window.CurrentPage!;
        var tabs = (ComboBox)page.FindName("TabBox");
        var box = (TextBox)page.FindName("HotkeyBox");
        var message = (TextBlock)page.FindName("HotkeyMessage");
        Check("settings list the star tab and all tabs", tabs.Items.Count == 4 && (string)tabs.SelectedValue == "design" && settings.DefaultTabId is null);
        tabs.SelectedValue = "dev";
        page.ApplyHotkey(ModifierKeys.Control | ModifierKeys.Alt, Key.L);
        Check("changes apply at once", settings.DefaultTabId == "dev" && settings.Hotkey.ToString() == "Ctrl+Alt+L" && box.Text == "Ctrl+Alt+L");
        bool Is(string key) => ((SolidColorBrush)message.Foreground).Color == Theme.Get(key);
        Check("success is green", message.Text == "Đổi thành công. Phím tắt mới là Ctrl+Alt+L." && Is("Good"));
        Save(window, Path.Combine(output, "hotkeyok.png"));
        page.ApplyHotkey(ModifierKeys.Control, Key.F);
        Check("clash with a known function is red and keeps the old one", Is("Bad") && message.Text.Contains("tìm kiếm") && settings.Hotkey.ToString() == "Ctrl+Alt+L" && box.Text == "Ctrl+Alt+L");
        Save(window, Path.Combine(output, "hotkeybad.png"));
        page.OnCurrentHotkeyPressed();
        Check("pressing the current hotkey is neither", Is("Muted"));
        window.OpenFromLauncher();
        Check("gear opens the about page, also when the window is on another page", window.CurrentPage is AboutPage);
        window.Navigate(SettingsPage.Personal);
        page = (PersonalPage)window.CurrentPage!;
        tabs = (ComboBox)page.FindName("TabBox");
        box = (TextBox)page.FindName("HotkeyBox");
        message = (TextBlock)page.FindName("HotkeyMessage");
        page.ApplyHotkey(ModifierKeys.Control | ModifierKeys.Alt, Key.L);
        page.OnCurrentHotkeyPressed();
        Check("delete title follows the kind", ConfirmDialog.DeleteTitle(true) == "Xóa folder?" && ConfirmDialog.DeleteTitle(false) == "Xóa tool?");
        free = false;
        page.ApplyHotkey(ModifierKeys.Control | ModifierKeys.Alt, Key.K);
        Check("taken hotkey keeps the old one", settings.Hotkey.ToString() == "Ctrl+Alt+L" && box.Text == "Ctrl+Alt+L" && message.Text.Contains("Vẫn giữ Ctrl+Alt+L") && Is("Bad"));
        Save(window, Path.Combine(output, "settings.png"));
        Check("drop-down shows the tab name", Texts(tabs).SequenceEqual(["開発"]));
        Check("input and drop-down have the same height", box.ActualHeight == tabs.ActualHeight);
        Check("settings open without a catalog", new SettingsWindow(NewState(work, Path.Combine(work, "nothing")), _ => true).CurrentPage is PersonalPage);
    }

    private static string FindSample()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "_SysApps"))) return Path.Combine(d.FullName, "_SysApps");
        throw new DirectoryNotFoundException("_SysApps");
    }

    private static IEnumerable<string> Texts(DependencyObject root) =>
        Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root)).Select(i => VisualTreeHelper.GetChild(root, i))
            .SelectMany(c => c is TextBlock t ? [t.Text] : Texts(c));

    internal static void Save(Window window, string path, double minHeight = 80)
    {
        var root = (FrameworkElement)window.Content;
        // Hiện thật nhưng vô hình và không lấy focus, để WPF dàn trang giống khi chạy
        window.ShowActivated = false;
        window.Opacity = 0;
        window.Show();
        // Launcher neo sang phải trong cửa sổ rộng hơn; đưa về trái để ảnh chỉ có phần nhìn thấy
        HorizontalAlignment side = root.HorizontalAlignment;
        if (side == HorizontalAlignment.Right) root.HorizontalAlignment = HorizontalAlignment.Left;
        window.UpdateLayout();
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        CheckReadable(window, Path.GetFileName(path));
        CheckFont(window, Path.GetFileName(path));
        bool transparent = window.AllowsTransparency;
        // Nền kẻ sọc để thấy độ trong suốt
        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            var size = new Rect(0, 0, root.ActualWidth + 32, root.ActualHeight + 32);
            // FURU_SHOT_PLAIN=1: nền trơn màu màn hình, dùng khi chụp ảnh cho Manual.html
            bool plain = Environment.GetEnvironmentVariable("FURU_SHOT_PLAIN") is not null;
            dc.DrawRectangle(plain && transparent ? new SolidColorBrush(Color.FromRgb(0x7F, 0x98, 0xA8)) : window.TryFindResource("Back") as Brush ?? Brushes.White, null, size);
            if (transparent && !plain) for (double y = 0; y < size.Height; y += 24) dc.DrawRectangle(Brushes.SteelBlue, null, new Rect(0, y, size.Width, 6));
        }
        var bitmap = new RenderTargetBitmap((int)root.ActualWidth + 32, (int)root.ActualHeight + 32, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Render(root);
        root.HorizontalAlignment = side;
        window.Hide();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using FileStream file = File.Create(path);
        encoder.Save(file);
        Check($"rendered {Path.GetFileName(path)} {root.ActualWidth:0}x{root.ActualHeight:0}", root.ActualWidth > 200 && root.ActualHeight > minHeight);
    }
}
