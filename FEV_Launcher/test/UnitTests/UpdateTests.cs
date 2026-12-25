using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using FuruToolLauncher.Core;
using FuruToolLauncher.UI;
using Microsoft.Win32;

/// <summary>Kiểm tra bước 5: chạy cùng Windows, tự cập nhật và dải báo bản mới. Không chạy bộ cài và không đụng mục khởi động thật.</summary>
internal static partial class Program
{
    private static void UpdateTests(string output, string work)
    {
        string root = Path.Combine(work, "update");
        // Không có Application.Run nên phải tự đặt, để phần sau await quay lại luồng giao diện
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        StartupTests();
        SelfUpdateTests(Path.Combine(root, "self"));
        NewsTests(output, Path.Combine(root, "news"));
        MirrorTests(output, Path.Combine(root, "mirror"));
    }

    private static void StartupTests()
    {
        const string testKey = @"Software\FuruToolLauncher.UnitTests";
        try
        {
            string? Value() => Registry.CurrentUser.OpenSubKey(testKey)?.GetValue(Installation.RunValue) as string;
            Installation.EnsureRunsAtLogon(@"C:\a b\x.exe", testKey);
            Check("startup entry is quoted", Value() == "\"C:\\a b\\x.exe\"");
            Installation.EnsureRunsAtLogon(@"C:\new\x.exe", testKey);
            Check("wrong startup path is repaired", Value() == "\"C:\\new\\x.exe\"");
            Check("build folder is not an installation", !Installation.IsInstalled);
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(testKey, throwOnMissingSubKey: false);
        }
    }

    private static void WriteVersion(string app, string version, string file, string sha)
    {
        string folder = VersionDoc.FolderIn(app);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "version.json"), $$"""{"version":"{{version}}","file":{{System.Text.Json.JsonSerializer.Serialize(file)}},"sha256":"{{sha}}"}""");
    }

    private static void SelfUpdateTests(string root)
    {
        string app = Path.Combine(root, "app"), data = Path.Combine(root, "data"), copy = Path.Combine(data, "update", "setup.exe");
        string setup = Path.Combine(VersionDoc.FolderIn(app), "s.exe");
        byte[] content = [1, 2, 3, 4];
        string sha = Convert.ToHexString(SHA256.HashData(content));
        SelfUpdate New(string current = "1.9.0") => new(data, current);

        Check("self-update: no version file", New().Prepare(app) is null);
        WriteVersion(app, "1.10.0", "s.exe", sha.ToLowerInvariant());
        Check("self-update: setup not copied yet", New().Prepare(app) is null);
        SelfUpdate update = New();
        File.WriteAllBytes(setup, [1, 2]);
        Check("self-update: half a setup is refused", update.Prepare(app) is null && !File.Exists(copy));
        File.WriteAllBytes(setup, content);
        Check("self-update: finished copy is accepted", update.Prepare(app) is { Version: "1.10.0" } p && p.SetupPath == copy && File.ReadAllBytes(copy).SequenceEqual(content));
        Check("self-update: prepared once", ReferenceEquals(update.Prepare(app), update.Prepare(app)));
        Check("self-update: same or older version is ignored", New("1.10.0").Prepare(app) is null && New("2.0.0").Prepare(app) is null && !File.Exists(copy));
        foreach (string bad in new[] { @"..\s.exe", @"C:\Windows\notepad.exe", "s.bat", "" })
        {
            WriteVersion(app, "1.10.0", bad, sha);
            Check($"self-update: file name '{bad}' is refused", New().Prepare(app) is null);
        }

        // Bộ cài giả không chạy được: launcher phải chạy tiếp và không thử lại ngay
        WriteVersion(app, "1.10.0", "s.exe", sha);
        Check("self-update: broken setup does not start", New().Prepare(app) is { } broken && !New().Start(broken, root, false, new Dictionary<string, string>()));
        Check("self-update: failed version waits before the next try", New().Prepare(app) is null);
        Check("self-update: the user can retry at once", New().Prepare(app, retryNow: true) is not null);
        Check("self-update: failure is reported once", New().TakeResult() is { Succeeded: false, Version: "1.10.0" } && New().TakeResult() is null);
        Check("self-update: a new build is tried at once", Retry());
        Check("self-update: finish is reported once", New("1.10.0").TakeResult() is { Succeeded: true, Version: "1.10.0" } && New("1.10.0").TakeResult() is null);
        Check("self-update: setup arguments", SelfUpdate.Arguments(@"C:\a b", @"C:\l", false, @"C:\d\x.exe") is ["/VERYSILENT", .., @"/DIR=C:\a b", @"/REOPEN=C:\d\x.exe", @"/LOG=C:\l\setup.log"]
            && SelfUpdate.Arguments("", "", true, "")[0] == "/SILENT");

        bool Retry()
        {
            byte[] other = [9, 9];
            File.WriteAllBytes(setup, other);
            WriteVersion(app, "1.10.0", "s.exe", Convert.ToHexString(SHA256.HashData(other)));
            return New().Prepare(app) is not null;
        }
    }

    private static void NewsTests(string output, string root)
    {
        string app = Path.Combine(root, "app"), source = Path.Combine(root, "source");
        string Write(string folder, int revision)
        {
            string path = AdminSession.CatalogPath(folder);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, Json("""{"id":"1","name":"図面一括印刷","tabId":"a","path":"no.exe","order":1}""").Replace("\"revision\":7", $"\"revision\":{revision}"));
            return path;
        }
        Write(app, 1);
        Write(source, 1);
        int runs = 0, installs = 0;
        string order = "";
        bool canInstall = true;
        var gate = new TaskCompletionSource();
        var state = new LauncherState(UserSettings.Load(Path.Combine(root, "user.json")), app, source, Path.Combine(root, "data"))
        {
            InstallLauncher = () => { installs++; order += "install "; return Task.FromResult(canInstall); },
            RunUpdater = async () => { runs++; await gate.Task; Write(app, 2); order += "sync "; return new MirrorResult(1, 0, []); },
        };
        var window = new LauncherWindow(state) { ShowActivated = false, KeepOpen = true };
        LauncherView View() => (LauncherView)window.DataContext;
        var area = (Grid)window.FindName("ToolArea");
        var bar = (Border)window.FindName("NewsBar");
        var button = (Button)window.FindName("UpdateButton");

        window.ShowNearTray();
        Pump(500);
        double height = window.ActualHeight, tools = area.ActualHeight;
        Check("news: no bar when up to date", bar.Visibility == Visibility.Collapsed && state.News is null);
        window.Hide();

        Write(source, 2);
        WriteVersion(source, "99.0.0", "s.exe", new string('0', 64));
        window.ShowNearTray();
        Pump(700);
        Check("news: bar is shown", bar.IsVisible && View().NewsText == "Có bản cập nhật mới." && state.News is { LauncherVersion: "99.0.0", NewCatalog: true });
        Check("news: bar does not take room from the tools", area.ActualHeight == tools && window.ActualHeight > height);
        Save(window, Path.Combine(output, "news.png"));
        window.KeepOpen = true;
        window.ShowNearTray();
        Pump(400);

        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Pump(100);
        Check("news: update starts once and the button waits", runs == 1 && state.IsUpdating && !button.IsEnabled);
        Check("news: second run is refused", Refused());
        // Đồng bộ xong cả danh mục và bộ cài
        WriteVersion(app, "99.0.0", "s.exe", new string('0', 64));
        gate.SetResult();
        Pump(700);
        Check("news: launcher is installed right after the sync", order == "sync install ");
        Check("news: bar goes away when everything has arrived", state.News is null && !state.IsUpdating && bar.Visibility == Visibility.Collapsed);
        UpdateCheck check = UpdateCheck.Run(source, 2, "1.0.0", app);
        Check("news: launcher waiting to install is not asked again", check is { HasNews: false, PendingLauncher: "99.0.0" });
        Check("news: without self-update it stays news", UpdateCheck.Run(source, 2, "1.0.0") is { HasNews: true, PendingLauncher: null });

        // Trang Giới thiệu: đồng bộ rồi cài ngay, không cần đóng Thiết lập
        order = "";
        var settings = new SettingsWindow(state, _ => true) { ShowActivated = false };
        settings.Navigate(SettingsPage.About);
        settings.Show();
        Pump(300);
        var about = (AboutPage)settings.CurrentPage!;
        string Text() => ((TextBlock)about.FindName("UpdateText")).Text;
        Task first = about.UpdateAsync();
        Pump(700);
        Check("about: sync, then install", first.IsCompletedSuccessfully && order == "sync install " && Text().StartsWith("Đang chuẩn bị mở launcher 99.0.0"));
        canInstall = false;
        Task blocked = about.UpdateAsync();
        Pump(700);
        Check("about: an install that did not start is explained", blocked.IsCompletedSuccessfully && Text().Contains("chưa dùng được") && settings.IsVisible);
        File.Delete(Path.Combine(VersionDoc.FolderIn(app), "version.json"));
        int before = installs;
        Task missing = about.UpdateAsync();
        Pump(700);
        Check("about: nothing is installed when the sync brought no setup", missing.IsCompletedSuccessfully && installs == before && Text().Contains("vẫn chưa có bản mới"));
        settings.Close();
        Save(AboutPage.CreateUpdateDialog(check), Path.Combine(output, "installdialog.png"));
        Save(AboutPage.CreateUpdateDialog(new UpdateCheck(true, "99.0.0", false)), Path.Combine(output, "syncdialog.png"));

        File.WriteAllText(AdminSession.CatalogPath(source), "{ half");
        window.Hide();
        window.ShowNearTray();
        Pump(400);
        Check("news: broken source is ignored", state.News is null && window.IsVisible);
        window.Hide();
        Save(LauncherWindow.CreateMissingDialog(state.Catalog!.Tools[0]), Path.Combine(output, "missing.png"));

        bool Refused()
        {
            Task second = state.UpdateDataAsync();
            return second.IsFaulted && second.Exception!.InnerException is UserException && runs == 1;
        }
    }
}