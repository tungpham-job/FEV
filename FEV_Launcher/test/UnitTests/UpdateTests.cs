using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using FuruToolLauncher.Core;
using FuruToolLauncher.UI;

/// <summary>Kiểm tra bước 5: icon ở ổ mạng, dải báo bản mới, sao chép và tự cập nhật.</summary>
internal static partial class Program
{
    private static void UpdateTests(string output, string work)
    {
        string root = Path.Combine(work, "update");
        // Không có Application.Run nên phải tự đặt, để phần sau await quay lại luồng giao diện
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        RemoteIconTests(Path.Combine(root, "remote"));
        NewsTests(output, Path.Combine(root, "news"));
        MirrorTests(output, Path.Combine(root, "mirror"));
    }

    /// <summary>File exe có phiên bản cao hơn launcher, dùng làm launcher mới.</summary>
    private static readonly string NewerLauncher = Path.Combine(Environment.SystemDirectory, "PING.EXE");

    /// <returns>Phiên bản của file vừa chép; Windows trả số khác cho file gốc trong System32.</returns>
    private static string PutLauncher(string folder)
    {
        string file = Path.Combine(folder, Catalog.LauncherFolder, "FuruToolLauncher.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.Copy(NewerLauncher, file, overwrite: true);
        return System.Diagnostics.FileVersionInfo.GetVersionInfo(file).ProductVersion!;
    }

    /// <summary>Icon ở ổ mạng được đọc ngầm, để mất kết nối không làm cửa sổ hiện chậm.</summary>
    private static void RemoteIconTests(string root)
    {
        string folder = Path.Combine(root, "icons"), png = Path.Combine(folder, "a.png");
        Directory.CreateDirectory(folder);
        void Draw(byte shade) => File.WriteAllBytes(png, ToolIcon.ToPng(System.Windows.Media.Imaging.BitmapSource.Create(1, 1, 96, 96, System.Windows.Media.PixelFormats.Gray8, null, new[] { shade }, 1)));
        Draw(10);
        CatalogTool Tool(string icon) => new("1", "x", "a", "C:\\none.exe", IconSource.File, icon, null);
        bool HasImage(string dir, string icon = "a.png") => ToolIcon.Create(Tool(icon), [dir]) is Image;

        Check("remote icon: drives are told apart", !ToolIcon.IsRemote("C:\\x.png") && ToolIcon.IsRemote(@"\\srv\share\x.png") && !ToolIcon.IsRemote("") && !ToolIcon.IsRemote("x.png"));
        Check("remote icon: local file is shown at once", HasImage(folder));

        Func<string, bool> real = ToolIcon.IsRemote;
        int arrived = 0;
        Action count = () => arrived++;
        ToolIcon.IconArrived += count;
        try
        {
            string remote = Path.Combine(folder, ".");
            ToolIcon.IsRemote = p => p.Contains(@"\.\");
            Check("remote icon: default icon first", !HasImage(remote) && !HasImage(remote));
            Pump(400);
            Check("remote icon: then the real one, read once", arrived == 1 && HasImage(remote));
            HasImage(remote, "none.png");
            Pump(300);
            Check("remote icon: missing file raises nothing", arrived == 1 && !HasImage(remote, "none.png"));
        }
        finally
        {
            ToolIcon.IsRemote = real;
            ToolIcon.IconArrived -= count;
        }

        // Máy chủ không tồn tại: Windows chờ rất lâu
        var clock = System.Diagnostics.Stopwatch.StartNew();
        bool found = HasImage(@"\\192.0.2.1\share\icons");
        Console.WriteLine($"     unreachable server: {clock.ElapsedMilliseconds} ms");
        Check("remote icon: unreachable server does not block", !found && clock.ElapsedMilliseconds < 300);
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
        string appCatalog = Write(app, 1);
        Write(source, 1);
        string exe = Path.Combine(Catalog.LauncherFolder, "FuruToolLauncher.exe");
        int runs = 0, installs = 0;
        string order = "";
        bool canInstall = true, failNext = false;
        var gate = new TaskCompletionSource();
        var state = new LauncherState(UserSettings.Load(Path.Combine(root, "user.json")), app, source, Path.Combine(root, "data"))
        {
            ExePath = Path.Combine(app, exe),
            InstallLauncher = () => { installs++; order += "install "; return Task.FromResult(canInstall); },
            RunUpdater = async () =>
            {
                runs++;
                await gate.Task;
                if (failNext) return new MirrorResult(0, 0, [@"A\a.exe", @"B\b.exe"]);
                Write(app, 2);
                order += "sync ";
                return new MirrorResult(1, 0, []);
            },
        };
        var window = new LauncherWindow(state) { ShowActivated = false, KeepOpen = true };
        LauncherView View() => (LauncherView)window.DataContext;
        var area = (Grid)window.FindName("ToolArea");
        var bar = (Border)window.FindName("NewsBar");
        var button = (Button)window.FindName("UpdateButton");
        var line = (TextBlock)window.FindName("NewsLine");
        var progress = (FrameworkElement)window.FindName("NewsProgress");
        var progressBar = (ProgressBar)window.FindName("NewsProgressBar");
        string Line() => new System.Windows.Documents.TextRange(line.ContentStart, line.ContentEnd).Text;
        string Small(string name) => ((TextBlock)window.FindName(name)).Text;

        window.ShowNearTray();
        Pump(500);
        double height = window.ActualHeight, tools = area.ActualHeight;
        Check("news: no bar when up to date", bar.Visibility == Visibility.Collapsed && state.News is null);
        window.Hide();

        // Danh mục trên máy bị mất hoặc hỏng, launcher đang dùng bản dự phòng cùng số bản với nguồn
        File.Delete(appCatalog);
        window.ShowNearTray();
        Pump(700);
        Check("news: lost catalog is news although the backup is current", bar.IsVisible && state.News is { NewCatalog: true, LauncherVersion: null } && state.Catalog!.Revision == 1);
        window.Hide();
        Write(app, 1);
        window.ShowNearTray();
        Pump(700);
        Check("news: bar goes away when the catalog is back", bar.Visibility == Visibility.Collapsed && state.News is null);
        window.Hide();

        Write(source, 2);
        string newer = PutLauncher(source);
        window.ShowNearTray();
        Pump(700);
        Check("news: bar is shown", bar.IsVisible && View().NewsText == "Có bản cập nhật mới." && state.News is { NewCatalog: true } && state.News.LauncherVersion == newer);
        Check("news: the strip says which programs to close", Line() == "Có bản cập nhật mới. Đóng các phần mềm đang chạy từ Launcher.");
        Check("news: bar does not take room from the tools", area.ActualHeight == tools && window.ActualHeight > height);
        Save(window, Path.Combine(output, "news.png"));
        window.KeepOpen = true;
        window.ShowNearTray();
        Pump(400);

        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Pump(100);
        Check("news: update starts once, the button makes room for a running bar", runs == 1 && state.IsUpdating && !button.IsVisible
            && progress.IsVisible && progressBar.IsIndeterminate && Line() == "Đang kiểm tra thư mục nguồn…" && Small("NewsDetail") == "Đóng các phần mềm đang chạy từ Launcher.");
        Save(window, Path.Combine(output, "news-checking.png"));
        window.ShowNearTray();
        // Đợi hiệu ứng mở xong rồi mới chụp ảnh tiếp theo
        Pump(400);
        state.ReportUpdate(new MirrorProgress(340, 0));
        Check("news: files compared are counted", Small("NewsCount") == "Đã so 340 file" && progressBar.IsIndeterminate);
        state.ReportUpdate(new MirrorProgress(12, 48, @"FEV_BugReport\FEV_BugReport.exe"));
        window.UpdateLayout();
        Check("news: copying shows files, percent and the file name", Line() == "Đang cập nhật 12/48 file" && Small("NewsCount") == "25 %"
            && Small("NewsDetail") == @"FEV_BugReport\FEV_BugReport.exe" && !progressBar.IsIndeterminate && progressBar.Value == 0.25);
        Check($"news: the bar is as wide as the strip ({progressBar.ActualWidth:0} of {bar.ActualWidth:0})", progressBar.ActualWidth >= bar.ActualWidth - 12 - 7 - 5 - 1);
        Check("news: the second line pushes the tools down, the tool area keeps its size", area.ActualHeight == tools && bar.ActualHeight > 50);
        Save(window, Path.Combine(output, "news-copying.png"));
        window.ShowNearTray();
        Check("news: second run is refused", Refused());
        // Đồng bộ xong cả danh mục và launcher
        PutLauncher(app);
        gate.SetResult();
        Pump(700);
        Check("news: launcher is installed right after the sync", order == "sync install ");
        Check("news: done is said on the strip for a moment", !state.IsUpdating && bar.IsVisible && Line() == "Đã cập nhật xong." && !button.IsVisible && !progress.IsVisible);
        Save(window, Path.Combine(output, "news-done.png"));
        window.ShowNearTray();
        Pump(3300);
        Check("news: bar goes away when everything has arrived", state.News is null && bar.Visibility == Visibility.Collapsed);

        // Lỗi: dải giữ lại câu đầu của lỗi, nút thành Thử lại; hộp báo lỗi được đóng giúp
        failNext = true;
        var closer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        bool asked = false;
        closer.Tick += (_, _) => { foreach (Window owned in window.OwnedWindows.Cast<Window>().ToList()) { asked = true; owned.Close(); } };
        closer.Start();
        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Pump(900);
        closer.Stop();
        Check("news: an error stays on the strip with a retry button", asked && bar.IsVisible && Line().StartsWith("Chưa cập nhật được 2 file") && !Line().Contains('\n')
            && button.IsVisible && (string)button.Content == "Thử lại" && !progress.IsVisible);
        Save(window, Path.Combine(output, "news-error.png"));
        window.ShowNearTray();
        failNext = false;
        UpdateCheck check = UpdateCheck.Run(source, 2, "1.0.0", app, exe);
        Check("news: launcher waiting to install is not asked again", !check.HasNews && check.PendingLauncher == newer);
        Check("news: without self-update it stays news", UpdateCheck.Run(source, 2, "1.0.0", null, exe) is { HasNews: true, PendingLauncher: null });
        Check("news: launcher outside the app folder only compares the catalog", UpdateCheck.Run(source, 2, "1.0.0", app) is { HasNews: false, PendingLauncher: null });

        // Trang Giới thiệu: đồng bộ rồi cài ngay, không cần đóng Thiết lập
        order = "";
        var settings = new SettingsWindow(state, _ => true) { ShowActivated = false };
        settings.Navigate(SettingsPage.About);
        settings.Show();
        Pump(300);
        var about = (AboutPage)settings.CurrentPage!;
        string Text() => ((TextBlock)about.FindName("UpdateText")).Text;
        Task first = about.UpdateAsync();
        for (int i = 0; i < 50 && !first.IsCompleted; i++) Pump(100);
        Check("about: sync, then install", first.IsCompletedSuccessfully && order == "sync install " && Text().StartsWith("Đang chuẩn bị mở launcher " + newer));
        canInstall = false;
        Task blocked = about.UpdateAsync();
        for (int i = 0; i < 50 && !blocked.IsCompleted; i++) Pump(100);
        Check("about: an install that did not start is explained", blocked.IsCompletedSuccessfully && Text().Contains("chưa dùng được") && settings.IsVisible);
        File.Delete(Path.Combine(app, exe));
        int before = installs;
        Task missing = about.UpdateAsync();
        for (int i = 0; i < 50 && !missing.IsCompleted; i++) Pump(100);
        Check("about: nothing is installed when the sync brought no launcher", missing.IsCompletedSuccessfully && installs == before && Text().Contains("vẫn chưa có bản mới"));
        settings.Close();
        Save(AboutPage.CreateUpdateDialog(check), Path.Combine(output, "installdialog.png"));
        Save(AboutPage.CreateUpdateDialog(new UpdateCheck(true, "99.0.0", false)), Path.Combine(output, "syncdialog.png"));

        File.WriteAllText(AdminSession.CatalogPath(source), "{ half");
        window.Hide();
        window.ShowNearTray();
        Pump(400);
        Check("news: broken source is ignored", state.News is null && window.IsVisible);
        window.Hide();
        CatalogTool lost = state.Catalog!.Tools[0];
        ConfirmDialog lostDialog = LauncherWindow.CreateMissingDialog(lost);
        T Part<T>(string name) where T : class => (T)lostDialog.FindName(name);
        string? copied = null;
        lostDialog.CopyText = text => copied = text;
        lostDialog.ShowActivated = false;
        lostDialog.Show();
        Pump(100);
        double folded = lostDialog.ActualHeight;
        var detail = Part<FrameworkElement>("DetailBody");
        Check("missing: says what to do, path is folded away", Part<TextBlock>("Heading").Text == $"Máy này chưa có {lost.Name}" && !Part<TextBlock>("Body").Text.Contains(lost.FullPath)
            && (string)Part<Button>("OkButton").Content == "Cập nhật" && Part<FrameworkElement>("DetailPart").IsVisible && !detail.IsVisible);
        Part<System.Windows.Controls.Primitives.ToggleButton>("DetailToggle").IsChecked = true;
        Pump(100);
        Check("missing: details show the path and the box grows", detail.IsVisible && Part<TextBlock>("DetailText").Text == lost.FullPath && lostDialog.ActualHeight > folded);
        var copy = Part<Button>("CopyButton");
        lostDialog.CopyText = _ => throw new System.Runtime.InteropServices.COMException("busy");
        copy.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Check("missing: a busy clipboard is explained", ((string)copy.Content).StartsWith("Chưa sao chép được"));
        lostDialog.CopyText = text => copied = text;
        copy.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Check("missing: path is copied", copied == lost.FullPath && (string)copy.Content == "Đã sao chép");
        Save(lostDialog, Path.Combine(output, "missing-detail.png"));
        Save(LauncherWindow.CreateMissingDialog(lost), Path.Combine(output, "missing.png"));
        Check("missing: other boxes have no details", !((FrameworkElement)ConfirmDialog.CreateMessage("A", "B").FindName("DetailPart")).IsVisible
            && ((FrameworkElement)ConfirmDialog.CreateMessage("A", "B").FindName("DetailPart")).Visibility == Visibility.Collapsed);

        bool Refused()
        {
            Task second = state.UpdateDataAsync();
            return second.IsFaulted && second.Exception!.InnerException is UserException && runs == 1;
        }
    }
}