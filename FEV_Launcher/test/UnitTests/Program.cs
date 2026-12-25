using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FuruToolLauncher.Core;
using FuruToolLauncher.UI;

// Chạy: dotnet run --project test\UnitTests -- <thư mục lưu ảnh>
// Không mở launcher; cửa sổ chỉ được vẽ ra ảnh để xem bố cục.
internal static class Program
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

        HotkeyTests();
        CatalogTests();
        StoreTests(work);
        RunnerTests(work);
        IconTests();
        RenderTests(output, work);

        Console.WriteLine(_failed == 0 ? "ALL PASS" : $"{_failed} FAILED");
        return _failed == 0 ? 0 : 1;
    }

    private static void HotkeyTests()
    {
        Check("hotkey Ctrl+Space", Hotkey.TryParse("Ctrl+Space", out Hotkey? a) && a == Hotkey.Default && a.ToString() == "Ctrl+Space");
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

        Appearance l = Catalog.Parse(Json("", """{"columns":9,"tileWidth":1,"tileHeight":999,"fontSize":0,"backgroundColor":"red","backgroundOpacity":0,"buttonOpacity":5}"""), root).Appearance;
        Check("appearance is clamped", l == new Appearance(4, 120, 88, 11, "#1F2937", 0.2, 1));

        string?[] bad = [null, "", @"..\x.exe", @"a\..\..\x.exe", @"C:\Windows\notepad.exe", @"\x.exe", @"\\srv\x.exe", "x.txt", "x.exe.lnk", "x", @"..\_SysAppsEvil\x.exe"];
        Check("unsafe tool paths are rejected", bad.All(p => Catalog.ResolveToolPath(root, p) is null));
        Check("path inside the folder is accepted", Catalog.ResolveToolPath(root + @"\", @"a\..\b.hta") == root + @"\b.hta");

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
        Check("catalog appears after sync", store.Refresh() && store.Current!.Revision == 7);
        Check("unchanged file is not reloaded", !store.Refresh());

        File.WriteAllText(store.CatalogPath, "{ half written");
        Check("broken file keeps last good catalog", !store.Refresh() && store.Current!.Revision == 7);
        Check("last good catalog survives restart", new CatalogStore(app, cache) is var s2 && s2.Refresh() && s2.Current!.Revision == 7);

        File.WriteAllText(store.CatalogPath, Json("").Replace("\"revision\":7", "\"revision\":18"));
        using (new FileStream(store.CatalogPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Check("locked file is not loaded", !store.Refresh());
        Check("and is retried afterwards", store.Refresh() && store.Current!.Revision == 18);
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
        Check("missing file returns an error", ToolRunner.Start(Path.Combine(folder, "none.exe")) is not null);
        Check("working folder is set", ToolRunner.CreateStartInfo(@"C:\a\b.hta").WorkingDirectory == @"C:\a");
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

        Save(new LauncherWindow(store), Path.Combine(output, "sample.png"));

        string app = Path.Combine(work, "light");
        Directory.CreateDirectory(Path.Combine(app, "_launcher"));
        File.WriteAllText(Path.Combine(app, "_launcher", "catalog.json"), File.ReadAllText(store.CatalogPath)
            .Replace("\"columns\": 3", "\"columns\": 1").Replace("#1F2937", "#F4E8D3").Replace("\"fontSize\": 14", "\"fontSize\": 18").Replace("\"buttonOpacity\": 1.0", "\"buttonOpacity\": 0.3"));
        Save(new LauncherWindow(new CatalogStore(app, Path.Combine(work, "cache"))), Path.Combine(output, "light.png"));

        Save(new LauncherWindow(new CatalogStore(Path.Combine(work, "nothing"), Path.Combine(work, "cache"))), Path.Combine(output, "nocatalog.png"));
    }

    private static string FindSample()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "_SysApps"))) return Path.Combine(d.FullName, "_SysApps");
        throw new DirectoryNotFoundException("_SysApps");
    }

    private static void Save(LauncherWindow window, string path)
    {
        var root = (FrameworkElement)window.Content;
        // Hiện thật nhưng vô hình và không lấy focus, để WPF dàn trang giống khi chạy
        window.ShowActivated = false;
        window.Opacity = 0;
        window.Show();
        window.UpdateLayout();
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        // Nền kẻ sọc để thấy độ trong suốt
        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            var size = new Rect(0, 0, root.ActualWidth + 32, root.ActualHeight + 32);
            dc.DrawRectangle(Brushes.White, null, size);
            for (double y = 0; y < size.Height; y += 24) dc.DrawRectangle(Brushes.SteelBlue, null, new Rect(0, y, size.Width, 6));
        }
        var bitmap = new RenderTargetBitmap((int)root.ActualWidth + 32, (int)root.ActualHeight + 32, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Render(root);
        window.Hide();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using FileStream file = File.Create(path);
        encoder.Save(file);
        Check($"rendered {Path.GetFileName(path)} {root.ActualWidth:0}x{root.ActualHeight:0}", root.ActualWidth > 200 && root.ActualHeight > 80);
    }
}
