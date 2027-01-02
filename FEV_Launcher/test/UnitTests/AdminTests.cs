using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using FuruToolLauncher.Core;
using FuruToolLauncher.UI;

/// <summary>Kiểm tra phần quản trị. Mọi thư mục, kể cả thư mục nguồn, đều nằm trong thư mục tạm của lần chạy.</summary>
internal static class AdminTests
{
    private static Action<string, bool> Check = null!;

    public static void Run(string output, string work, string sample, Action<string, bool> check)
    {
        Check = check;
        string root = Path.Combine(work, "admin");
        string app = Path.Combine(root, "app"), source = Path.Combine(root, "source"), data = Path.Combine(root, "data");
        CopyTree(sample, app);
        CopyTree(sample, source);

        PasswordTests();
        TrayMenuTest(output);
        Check("catalog without icon size uses 36", Read(source).Appearance is { IconSize: null } old && Appearance.From(old, Appearance.Default).IconSize == 36
            && Appearance.From(new AppearanceDoc { IconSize = 999, TileHeight = 50 }, Appearance.Default).IconSize == 42);
        LoginTests(root, app, data);
        string password = PublishTests(root, app, source, data);
        UpdateTests(root, source);
        ImportTests(root, app, source, data, password);
        UiTests(output, root, app, source, data, password);
    }

    private static void CopyTree(string from, string to)
    {
        foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    private static string NewFile(string path, string content = "x")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private static string? ErrorOf(Action action)
    {
        try { action(); return null; }
        catch (UserException ex) { return ex.Message; }
    }

    private static CatalogDoc Read(string folder) => CatalogDoc.Parse(File.ReadAllText(AdminSession.CatalogPath(folder)));

    private static AdminSession Login(string app, string source, string data, string password) =>
        AdminSession.Login(AdminSession.ReadLoginInfo(source, null, data), password, app, source, data)!;

    private static void PasswordTests()
    {
        string password = Guid.NewGuid().ToString();
        AdminDoc hash = AdminPassword.Create(password);
        Check("password verifies", AdminPassword.Verify(password, hash) && !AdminPassword.Verify(password + "x", hash));
        Check("password is not stored", !System.Text.Json.JsonSerializer.Serialize(hash).Contains(password) && hash.Salt != AdminPassword.Create(password).Salt);
        Check("broken hashes are refused", !AdminPassword.Verify("", new AdminDoc()) && !AdminPassword.Verify("", new AdminDoc { Algorithm = "PBKDF2-SHA256", Iterations = 1, Salt = "", Hash = "" }));
    }

    private static void LoginTests(string root, string app, string data)
    {
        string source = Path.Combine(root, "empty-source");
        LoginInfo info = AdminSession.ReadLoginInfo(source, null, data);
        Check("unreachable source without a password: no setup", !info.SourceReachable && !info.NeedsSetup && AdminSession.Login(info, "", app, source, data) is null);
        Directory.CreateDirectory(source);
        info = AdminSession.ReadLoginInfo(source, null, data);
        Check("first use needs setup", info.NeedsSetup);
        Check("short password is refused", ErrorOf(() => AdminSession.Setup(info, "short", app, source, data)) is not null);

        AdminDoc known = AdminPassword.Create(Guid.NewGuid().ToString());
        Check("no setup when this PC knows a password", !AdminSession.ReadLoginInfo(source, new CatalogDoc { Admin = known }, data).NeedsSetup);

        NewFile(AdminSession.CatalogPath(source), "{ broken");
        Check("broken source catalog is not treated as missing", ErrorOf(() => AdminSession.ReadLoginInfo(source, null, data)) is not null);
    }

    private static string PublishTests(string root, string app, string source, string data)
    {
        string password = Guid.NewGuid().ToString();
        AdminSession s = AdminSession.Setup(AdminSession.ReadLoginInfo(source, null, data), password, app, source, data);
        int start = Read(source).Revision;
        Check("setup only changes the password", s.Changes().SequenceEqual(["Đổi mật khẩu admin"]));
        Check("nothing is published before publishing", Read(source).Admin is null);

        // Thêm tool từ thư mục ngoài
        string outside = Path.Combine(root, "in", "見積 Tool");
        string exe = NewFile(Path.Combine(outside, "見積.bat"), "v1");
        NewFile(Path.Combine(outside, "sub", "data.txt"));
        ToolImport plan = s.PlanImport(exe, true, null);
        Check("folder import plan", plan.ToolPath == @"見積 Tool\見積.bat" && plan.Files.Count == 2);
        var tool = new ToolDoc { Id = "new1", Name = " 見積 ", TabId = "dev", IconSource = "file" };
        s.SaveTool(tool, plan, [1, 2, 3], ".png");
        Check("draft does not touch app or source", !Directory.Exists(Path.Combine(source, "見積 Tool")) && !Directory.Exists(Path.Combine(app, "見積 Tool")));
        Check("preview runs the staged file", s.Preview().Tools.Single(t => t.Id == "new1") is { Name: "見積" } p && File.ReadAllText(p.FullPath) == "v1");

        s.SaveTab(null, "Mới");
        Check("duplicate tab is refused", ErrorOf(() => s.SaveTab(null, " mới ")) is not null);
        Check("tab name with loose marks is the same name", ErrorOf(() => s.SaveTab(null, "Mo\u031B\u0301i")) is not null);
        Check("tab with tools cannot be deleted", !s.CanDeleteTab("dev") && s.CanDeleteTab("empty") && ErrorOf(() => s.DeleteTab("dev")) is not null);
        s.MoveTool("t2", -1);
        Check("tool moves inside its tab only", s.Tools.Where(t => t.TabId == "design").Select(t => t.Id).Take(2).SequenceEqual(["t2", "t1"]));
        Check("changes are listed", s.Changes().Count == 4);

        s.Close();
        Check("closed session refuses changes", Record(() => s.MoveTab("dev", -1)) is InvalidOperationException);
        s = AdminSession.Setup(AdminSession.ReadLoginInfo(source, null, data) with { Password = null }, password, app, source, data);
        Check("draft survives restart", s.Resumed && s.FindTool("new1") is not null && s.StagedFiles().Count == 2);

        // Danh mục mẫu cố ý có tool thiếu file, nên phải bị chặn trước khi ghi danh mục
        PublishResult result = Publisher.Publish(s);
        Check("publish stops when a tool has no file", !result.Succeeded && Read(source).Revision == start);
        foreach (string id in new[] { "t3", "t4", "bad1", "bad2" }) s.DeleteTool(id, deleteFiles: true);

        var steps = new List<int>();
        result = Publisher.Publish(s, new SyncProgress(steps.Add));
        Check($"publish succeeds {result.Error}{string.Join(";", result.Warnings)}", result.Succeeded && result.Warnings.Count == 0 && steps.SequenceEqual([1, 2, 3, 4, 5, 6, 7]));
        CatalogDoc doc = Read(source);
        string icon = doc.Tools!.Single(t => t!.Id == "new1")!.Icon!;
        Check("source has the new catalog and files", doc.Revision == start + 1 && doc.PublishedBy!.Contains('\\')
            && File.ReadAllText(Path.Combine(source, "見積 Tool", "見積.bat")) == "v1" && File.Exists(Path.Combine(source, "見積 Tool", "sub", "data.txt"))
            && File.Exists(Path.Combine(AdminSession.IconFolder(source), icon)));
        Check("this PC is updated too", Read(app).Revision == doc.Revision && File.Exists(Path.Combine(app, "見積 Tool", "見積.bat")) && File.Exists(Path.Combine(AdminSession.IconFolder(app), icon)));
        Check("no lock or temp file remains", !Directory.GetFiles(source, "*", SearchOption.AllDirectories).Any(f => f.Contains("tmp") || f.EndsWith(".lock")));
        Check("draft is empty after publishing", s.Changes().Count == 0 && s.StagedFiles().Count == 0);
        Check("catalog keeps readable text", File.ReadAllText(AdminSession.CatalogPath(source)).Contains("見積"));

        LoginInfo info = AdminSession.ReadLoginInfo(source, null, data);
        Check("login needs the right password", !info.NeedsSetup && AdminSession.Login(info, "wrong", app, source, data) is null);

        // Hai admin cùng sửa
        AdminSession a = Login(app, source, data, password), b = Login(app, source, Path.Combine(root, "data-b"), password);
        a.SaveTab("dev", "開発A");
        b.SaveTab("dev", "開発B");
        Check("first admin publishes", Publisher.Publish(a).Succeeded);
        result = Publisher.Publish(b);
        Check("second admin gets a conflict", result.Conflict && Read(source).Tabs!.Any(t => t!.Name == "開発A") && b.Changes().Count == 1);
        b.Discard();
        Check("discard loads the new catalog", b.Tabs.Any(t => t.Name == "開発A") && b.Changes().Count == 0);

        using (new FileStream(Path.Combine(source, Catalog.LauncherFolder, "publish.lock"), FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            b.SaveTab("dev", "開発");
            Check("publishing at the same time is refused", Publisher.Publish(b).Error!.Contains("Admin khác đang phát hành"));
        }
        File.Delete(Path.Combine(source, Catalog.LauncherFolder, "publish.lock"));
        Check("and works afterwards", Publisher.Publish(b).Succeeded);

        // Thay file: bản cũ được sao lưu
        a = Login(app, source, data, password);
        ToolDoc current = a.FindTool("new1")!;
        exe = NewFile(Path.Combine(root, "in2", "見積.bat"), "v2");
        plan = a.PlanImport(exe, false, current);
        Check("replacement keeps the tool folder", plan.ToolPath == @"見積 Tool\見積.bat" && plan.Files.Count == 1);
        a.SaveTool(current, plan, null);
        Check("same name replacement is a change", a.Changes().SequenceEqual(["Thay file của tool: 見積"]));
        using (new FileStream(Path.Combine(app, "見積 Tool", "見積.bat"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = Publisher.Publish(a);
            Check("running tool on this PC is only a warning", result.Succeeded && result.Warnings.Count == 1 && File.ReadAllText(Path.Combine(source, "見積 Tool", "見積.bat")) == "v2");
        }
        Check("old file is archived", Directory.GetFiles(Path.Combine(data, "archive"), "見積.bat", SearchOption.AllDirectories).Any(f => File.ReadAllText(f) == "v1"));

        // Xóa: file đi kèm và icon bị xóa ở nguồn, tool khác không bị ảnh hưởng
        Check("own folder is the delete target", a.DeleteTarget(a.FindTool("new1")!) == new PendingDelete("見積 Tool", true));
        Check("shared file is never a delete target", a.DeleteTarget(a.FindTool("t1")!) is null);
        a.DeleteTool("t2", deleteFiles: false);
        a.DeleteTool("new1", deleteFiles: true);
        Check("delete waits for publishing", Directory.Exists(Path.Combine(source, "見積 Tool")));
        result = Publisher.Publish(a);
        Check("files are deleted when asked, kept otherwise", result.Succeeded && !Directory.Exists(Path.Combine(source, "見積 Tool"))
            && !File.Exists(Path.Combine(AdminSession.IconFolder(source), icon)) && File.Exists(Path.Combine(source, "SampleHta", "sample.hta"))
            && File.Exists(Path.Combine(source, "SampleBat", "data.txt")));
        Check("deleted files are archived", Directory.GetFiles(Path.Combine(data, "archive"), "data.txt", SearchOption.AllDirectories).Length > 0);

        // Gỡ kèm file rồi đăng ký lại chính file đó: không được xóa
        a.SaveTool(new ToolDoc { Id = "again", Name = "HTA", TabId = "dev" }, a.PlanImport(Path.Combine(app, "SampleHta", "sample.hta"), true, null), null);
        Publisher.Publish(a);
        a.DeleteTool("again", deleteFiles: true);
        a.SaveTool(new ToolDoc { Id = "again2", Name = "HTA", TabId = "dev" }, a.PlanImport(Path.Combine(app, "SampleHta", "sample.hta"), true, null), null);
        Check("re-registered file is not deleted", Publisher.Publish(a).Succeeded && File.Exists(Path.Combine(source, "SampleHta", "sample.hta")));

        string moved = source + "-off";
        Directory.Move(source, moved);
        a.SaveTab("dev", "offline");
        result = Publisher.Publish(a);
        Check("unreachable source keeps the draft", !result.Succeeded && !Directory.Exists(source) && a.Changes().Count == 1);
        Directory.Move(moved, source);
        a.Discard();
        return password;
    }

    private sealed class SyncProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }

    private static Exception? Record(Action action)
    {
        try { action(); return null; }
        catch (Exception ex) { return ex; }
    }

    private static void UpdateTests(string root, string source)
    {
        int revision = Read(source).Revision;
        Check("update: same revision, no news", UpdateCheck.Run(source, revision, "1.0.0") is { SourceReachable: true, HasNews: false });
        Check("update: other revision is news", UpdateCheck.Run(source, revision - 1, "1.0.0") is { NewCatalog: true, HasNews: true });
        string exe = Path.Combine(Catalog.LauncherFolder, "FuruToolLauncher.exe"), file = Path.Combine(source, exe);
        File.Copy(typeof(AppInfo).Assembly.Location, file);
        Check("update: newer launcher is news", UpdateCheck.Run(source, revision, "1.0.0", null, exe) is { NewCatalog: false } found && found.LauncherVersion == AppInfo.Version);
        Check("update: same or older launcher is not", !UpdateCheck.Run(source, revision, AppInfo.Version, null, exe).HasNews && !UpdateCheck.Run(source, revision, "99.0.0", null, exe).HasNews);
        File.WriteAllText(file, "half");
        Check("update: broken launcher file is ignored", !UpdateCheck.Run(source, revision, "1.0.0", null, exe).HasNews);
        File.Delete(file);
        Check("update: unreachable source", !UpdateCheck.Run(Path.Combine(root, "no-such"), revision, "1.0.0").SourceReachable);
    }

    private static void ImportTests(string root, string app, string source, string data, string password)
    {
        AdminSession s = Login(app, source, data, password);
        ToolImport plan = s.PlanImport(Path.Combine(app, "SampleBat", "sample.bat"), true, null);
        Check("existing tool is registered in place", plan.CopyFrom is null && plan.ToolPath == @"SampleBat\sample.bat");
        string local = NewFile(Path.Combine(app, "LocalOnly", "a.bat"));
        NewFile(Path.Combine(app, "LocalOnly", "b.txt"));
        plan = s.PlanImport(local, true, null);
        Check("tool only on this PC is copied to the same place", plan.CopyFrom is not null && plan.ToolPath == @"LocalOnly\a.bat" && plan.Files.Count == 2);
        plan = s.PlanImport(NewFile(Path.Combine(root, "in3", "SampleBat", "other.bat")), true, null);
        Check("folder name clash gets a new name", plan.TargetFolder == "SampleBat_2");
        Check("wrong type is refused", ErrorOf(() => s.PlanImport(NewFile(Path.Combine(root, "in3", "x.zip")), true, null)) is not null);
        Check("launcher folder is refused", ErrorOf(() => s.PlanImport(NewFile(Path.Combine(app, Catalog.LauncherFolder, "x.bat")), true, null)) is not null);

        plan = s.PlanImport(NewFile(Path.Combine(root, "in6", "Manual", "使い方.html")), true, null);
        Check("html file is accepted", plan.ToolPath == @"Manual\使い方.html");
        string lnk = Path.Combine(root, "in6", "Manual", "F-DIS UPDATE.lnk");
        Program.MakeShortcut(lnk, Path.Combine(Environment.SystemDirectory, "charmap.exe"), "-r", "");
        plan = s.PlanImport(lnk, true, null);
        Check("shortcut is copied alone", plan.ToolPath == @"F-DIS UPDATE\F-DIS UPDATE.lnk" && plan.Files.Count == 1);

        plan = s.PlanImport(NewFile(Path.Combine(root, "in6", "Manual", "Web.url"), "[InternetShortcut]\r\nURL=https://example.com/\r\n"), true, null);
        Check("web shortcut is copied alone", plan.ToolPath == @"Web\Web.url" && plan.Files.Count == 1);

        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Check("shared folders are never copied whole", new[]
        {
            @"C:\x.bat", @"C:\Users\x.bat", Path.Combine(profile, "x.bat"), Path.Combine(profile, "Downloads", "x.bat"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "x.bat"), @"C:\Windows\System32\x.exe",
        }.All(f => !ToolImport.CanCopyFolder(f)) && ToolImport.CanCopyFolder(Path.Combine(profile, "Downloads", "Tool", "x.bat")));
        Check("app folder itself is never copied whole", !ToolImport.CanCopyFolder(Path.Combine(app, "x.bat"), app, source));

        // Lỗi khi chép không được làm mất bản nháp trước đó
        string file = NewFile(Path.Combine(root, "in4", "Swap", "t.bat"), "ok");
        s.SaveTool(new ToolDoc { Id = "swap", Name = "swap", TabId = "dev" }, s.PlanImport(file, true, null), null);
        ToolImport broken = s.PlanImport(file, true, s.FindTool("swap")) with { Files = ["t.bat", "missing.txt"] };
        Check("failed copy keeps the earlier draft", Record(() => s.SaveTool(s.FindTool("swap")!, broken, null)) is IOException
            && File.ReadAllText(Path.Combine(s.StagedFolder, "Swap", "t.bat")) == "ok");
        s.DeleteTool("swap", deleteFiles: true);
        Check("removing a new tool cleans the draft", s.StagedFiles().Count == 0 && !Directory.Exists(Path.Combine(s.StagedFolder, "Swap")) && s.Changes().Count == 0);
        s.Discard();
        Directory.Delete(Path.Combine(app, "LocalOnly"), recursive: true);
        File.Delete(Path.Combine(app, Catalog.LauncherFolder, "x.bat"));
    }

    /// <summary>Chạy hàm bất đồng bộ trên luồng giao diện cho đến khi xong.</summary>
    internal static void Wait(Func<Task> action)
    {
        var frame = new DispatcherFrame();
        Task task = null!;
        Dispatcher.CurrentDispatcher.BeginInvoke(async () =>
        {
            try { await (task = action()); }
            catch { /* xem lại ở dưới */ }
            finally { frame.Continue = false; }
        });
        Dispatcher.PushFrame(frame);
        task.GetAwaiter().GetResult();
    }

    /// <summary>Trang Giao diện phải hiện hết và không thừa nhiều chỗ trống ở dưới.</summary>
    private static void CheckFit(string who, SettingsWindow window)
    {
        window.UpdateLayout();
        // Nút Khôi phục nằm ở đáy trang, ngoài vùng cuộn
        var scroll = ((DockPanel)((AppearancePage)window.CurrentPage!).Content).Children.OfType<ScrollViewer>().Single();
        double spare = scroll.ViewportHeight - ((FrameworkElement)scroll.Content).DesiredSize.Height;
        Check($"appearance page fits for {who} (spare {spare:0}, window {window.ActualHeight:0})", spare is >= 0 and <= 24);
    }

    private static void TrayMenuTest(string output)
    {
        using var menu = new System.Windows.Forms.ContextMenuStrip();
        foreach (string text in new[] { "Mở", "Thiết lập", "Đăng xuất" }) menu.Items.Add(text);
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("Thoát");
        WindowLook.Apply(menu);
        menu.CreateControl();
        menu.PerformLayout();
        menu.Size = menu.PreferredSize;
        menu.Items[2].Select();
        using var image = new System.Drawing.Bitmap(menu.Width, menu.Height);
        menu.DrawToBitmap(image, new System.Drawing.Rectangle(0, 0, menu.Width, menu.Height));
        image.Save(Path.Combine(output, "tray.png"));
        Check($"tray menu renders {menu.Width}x{menu.Height}", menu.Height > 120);

        int full = menu.PreferredSize.Height;
        menu.Items[2].Available = false;
        menu.PerformLayout();
        Check("tray menu shrinks when logout is hidden", menu.PreferredSize.Height == full - menu.Items[1].Height);
    }

    private static T Find<T>(FrameworkElement root, string name) where T : class => (T)root.FindName(name);

    /// <summary>Nút đang hiện trong dòng đang chọn của danh sách tab hoặc nhóm; null nếu không hiện.</summary>
    internal static Button? RowButton(ListBox list, string tag)
    {
        list.UpdateLayout();
        IEnumerable<DependencyObject> All(DependencyObject root) => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root))
            .Select(i => VisualTreeHelper.GetChild(root, i)).SelectMany(c => All(c).Prepend(c));
        return All(list.ItemContainerGenerator.ContainerFromIndex(list.SelectedIndex)).OfType<Button>().FirstOrDefault(b => (string)b.Tag == tag && b.Visibility == Visibility.Visible);
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    private static void UiTests(string output, string root, string app, string source, string data, string password)
    {
        UserSettings settings = UserSettings.Load(Path.Combine(root, "user.json"));
        var state = new LauncherState(settings, app, source, data);
        var launcher = new LauncherWindow(state);
        var window = new SettingsWindow(state, _ => true) { ShowActivated = false, Opacity = 0 };
        window.Show();
        ListBox nav = Find<ListBox>(window, "Nav");
        Check("staff sees no admin pages", nav.Items.Count == 3 && Find<Border>(window, "Footer").Visibility == Visibility.Collapsed);

        // Giao diện riêng
        window.Navigate(SettingsPage.Appearance);
        var look = (AppearancePage)window.CurrentPage!;
        Find<Slider>(look, "WidthSlider").Value = 160;
        Find<ColorEditor>(look, "BackgroundEditor").Choose("#E9EDF0");
        Check("own look applies at once", ((LauncherView)launcher.DataContext).ContentWidth == 3 * 160 + 16 && state.Look.BackgroundColor == "#E9EDF0");
        Find<Slider>(look, "IconSlider").Value = 60;
        Check("bigger icon makes the tile taller", state.Look is { IconSize: 60, TileHeight: 68 } && Find<Slider>(look, "HeightSlider").Value == 68
            && ((LauncherView)launcher.DataContext).Tools[0].Icon.Width == 60);
        Program.Save(launcher, Path.Combine(output, "bigicon.png"));
        Find<Slider>(look, "HeightSlider").Value = 40;
        Check("lower tile makes the icon smaller", state.Look is { IconSize: 32, TileHeight: 40 } && Find<Slider>(look, "IconSlider").Value == 32);
        CheckFit("staff", window);
        StackPanel sizes = Find<StackPanel>(look, "SizeButtons");
        Check("own sizes match no preset", sizes.Children.OfType<RadioButton>().All(b => b.IsChecked != true));
        Appearance own = state.Look;
        ((RadioButton)sizes.Children[2]).IsChecked = true;
        Check("large preset sets all sizes, keeps the colour", state.Look is { TileWidth: 248, TileHeight: 60, FontSize: 18, IconSize: 46, BackgroundColor: "#E9EDF0" } && Find<Slider>(look, "FontSlider").Value == 18);
        TextBlock status = Find<TextBlock>(look, "TextStatus");
        ColorEditor textColor = Find<ColorEditor>(look, "TextEditor");
        var effects = Find<StackPanel>(look, "TextEffectButtons").Children.OfType<RadioButton>().ToList();
        Check("solid background: automatic dark text is readable", status.Text == "Chữ dễ đọc." && textColor.IsAuto && textColor.Color == "#22282E");
        Check("text effect is a shadow by default", state.Look.TextEffect == TextEffectKind.Shadow && effects.Single(b => b.IsChecked == true).Tag is TextEffectKind.Shadow);
        Check("no background opacity or blur setting", look.FindName("BackgroundSlider") is null && look.FindName("AcrylicBox") is null);
        textColor.Choose("#C5CDD3");
        Check("own text colour turns automatic off", !textColor.IsAuto && state.Look.TextColor == "#C5CDD3" && status.Text.Contains("bóng giúp"));
        effects[2].IsChecked = true;
        Check("outline is chosen", state.Look.TextEffect == TextEffectKind.Outline && status.Text.Contains("viền giúp"));
        effects[0].IsChecked = true;
        Check("no effect with a hard to read colour is warned about", state.Look.TextEffect == TextEffectKind.None && status.Text.Contains("khó đọc"));
        foreach (string editor in new[] { "BackgroundEditor", "TextEditor" })
        {
            var row = Find<ColorEditor>(look, editor);
            window.UpdateLayout();
            var parts = (FrameworkElement)row.FindName("Parts");
            double Middle(string part) { var e = (FrameworkElement)row.FindName(part); return e.TranslatePoint(new Point(0, e.ActualHeight / 2), row).Y; }
            var last = (FrameworkElement)row.FindName("PickButton");
            Check($"{editor}: own colour is on the same row and fits ({last.TranslatePoint(new Point(last.ActualWidth, 0), row).X:0} of {row.ActualWidth:0})",
                Math.Abs(Middle("Swatches") - Middle("HexBox")) < 2 && last.TranslatePoint(new Point(last.ActualWidth, 0), row).X <= row.ActualWidth + 0.5);
        }
        CheckFit("staff with the warning", window);
        Program.Save(window, Path.Combine(output, "look-faint.png"));
        window.Show();
        state.SetLook(own);
        Find<TextBox>(Find<ColorEditor>(look, "BackgroundEditor"), "HexBox").Text = "zzz";
        Find<ColorEditor>(look, "BackgroundEditor").CommitHex();
        Check("bad colour code is refused", state.Look.BackgroundColor == "#E9EDF0" && Find<TextBlock>(Find<ColorEditor>(look, "BackgroundEditor"), "ErrorText").Text.Length > 0);
        state.FlushSave();
        Check("text colour and effect survive restart", Appearance.From(UserSettings.Load(Path.Combine(root, "user.json")).Appearance, Appearance.Default) == state.Look);
        Check("own look survives restart", UserSettings.Load(Path.Combine(root, "user.json")).Appearance!.TileWidth == 160);
        Program.Save(window, Path.Combine(output, "look.png"));
        window.Show();
        Click(Find<Button>(look, "ResetButton"));
        Check("reset returns to the company look", settings.Appearance is null && state.Look.TileWidth == 200 && !Find<Button>(look, "ResetButton").IsEnabled);

        // Số cột
        var columns = Find<StackPanel>(look, "ColumnButtons").Children.OfType<RadioButton>().ToList();
        Check("1 to 5 columns can be chosen", columns.Select(b => (int)b.Tag).SequenceEqual([1, 2, 3, 4, 5]));
        columns[4].IsChecked = true;
        Check("5 columns make the launcher wider", state.Look.Columns == 5 && ((LauncherView)launcher.DataContext).ContentWidth == 5 * 200 + 4 * 8);
        Program.Save(window, Path.Combine(output, "columns-page.png"));
        window.Show();
        Program.Save(launcher, Path.Combine(output, "columns.png"));
        state.FlushSave();
        Check("5 columns are saved", UserSettings.Load(Path.Combine(root, "user.json")).Appearance!.Columns == 5);
        Click(Find<Button>(look, "ResetButton"));

        // Số hàng
        var area = Find<Grid>(launcher, "ToolArea");
        RadioButton Row(int n) => Find<StackPanel>(look, "RowButtons").Children.OfType<RadioButton>().Single(b => (int)b.Tag == n);
        Check("5 rows by default", Row(5).IsChecked == true && area.Height == 5 * 56 && Find<TextBlock>(look, "RowHint").Text == "");
        Row(10).IsChecked = true;
        Check("10 rows make the launcher taller", state.Look.Rows == 10 && area.Height == 10 * 56);
        Row(20).IsChecked = true;
        Find<Slider>(look, "HeightSlider").Value = 88;
        launcher.ShowActivated = false;
        launcher.KeepOpen = true;
        launcher.ShowNearTray();
        launcher.UpdateLayout();
        int fit = state.FittingRows ?? 0;
        double work = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea.Height / VisualTreeHelper.GetDpi(launcher).DpiScaleY;
        Check($"too many rows: launcher stops at the screen ({launcher.ActualHeight:0} of {work:0}, {fit} rows)", launcher.ActualHeight - 32 <= work - 23 && launcher.ActualHeight - 32 > work - 26);
        Check("hint tells how many rows fit", fit is > 0 and < 20 && Find<TextBlock>(look, "RowHint").Text.Contains($" {fit} hàng ("));
        CheckFit("staff with the hint", window);
        Program.Save(window, Path.Combine(output, "rowhint.png"));
        window.Show();
        launcher.Hide();
        launcher.KeepOpen = false;
        state.FlushSave();
        Check("rows are saved", UserSettings.Load(Path.Combine(root, "user.json")).Appearance!.Rows == 20);
        Check("odd row counts go to the nearest choice", Appearance.From(new AppearanceDoc { Rows = 13 }, Appearance.Default).Rows == 15
            && Appearance.From(new AppearanceDoc { Rows = -99 }, Appearance.Default).Rows == 5 && Appearance.From(new AppearanceDoc(), Appearance.Default).Rows == 5);
        Click(Find<Button>(look, "ResetButton"));
        Check("reset goes back to 5 rows", Row(5).IsChecked == true && area.Height == 5 * 56 && Find<TextBlock>(look, "RowHint").Text == "");

        // Nút gạt hiệu ứng
        void Toggle(CheckBox box)
        {
            box.IsChecked = !box.IsChecked;
            box.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }
        bool SavedAnimations() => UserSettings.Load(Path.Combine(root, "user.json")).Animations;
        var animations = Find<CheckBox>(look, "AnimationBox");
        Check("animations are on by default", animations.IsChecked == true && settings.Animations && SavedAnimations());
        Toggle(animations);
        Check("animations off is saved at once, company look is kept", !settings.Animations && !SavedAnimations() && settings.Appearance is null && Find<Button>(look, "ResetButton").IsEnabled);
        Program.Save(window, Path.Combine(output, "lookoff.png"));
        window.Show();
        Click(Find<Button>(look, "ResetButton"));
        Check("reset turns animations on", settings.Animations && SavedAnimations() && animations.IsChecked == true && !Find<Button>(look, "ResetButton").IsEnabled);

        // Đăng nhập
        window.Navigate(SettingsPage.About);
        Wait(async () => await Task.Delay(300));
        Program.Save(window, Path.Combine(output, "about.png"));
        window.Show();
        LoginInfo info = null!;
        Wait(async () => info = await state.ReadLoginInfoAsync());
        bool wrong = true;
        Wait(async () => wrong = await state.LoginAsync(info, "wrong"));
        Check("wrong password", !wrong && !state.IsAdmin);
        Wait(async () => await state.LoginAsync(info, password));
        Check("login opens the admin pages", state.IsAdmin && nav.Items.Count == 5 && window.CurrentPage is ToolsPage);
        Check("launcher shows the draft", ((LauncherView)launcher.DataContext).PreviewNote == Visibility.Visible);

        // Thêm tool qua hộp thoại
        string exe = Path.Combine(root, "in5", "CharMap", "charmap.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
        File.Copy(Path.Combine(Environment.SystemDirectory, "charmap.exe"), exe);
        var dialog = new ToolDialog(state, null);
        Wait(async () => await dialog.SaveAsync());
        Check("dialog needs a file", Find<TextBlock>(dialog, "ErrorText").Text.Contains("chọn file hoặc thư mục"));
        Wait(() => dialog.SetFileAsync(exe));
        Check("exe defaults: name from file, icon from exe", Find<TextBox>(dialog, "NameBox").Text == "charmap" && Find<RadioButton>(dialog, "ExeMode").IsChecked == true
            && Find<ContentControl>(dialog, "IconPreview").Content is Image);
        Find<TextBox>(dialog, "NameBox").Text = "文字コード表";
        bool saved = false;
        Wait(async () => saved = await dialog.SaveAsync());
        state.NotifyChanged();
        ToolDoc added = state.Session!.Tools.Single(t => t.Name == "文字コード表");
        Check("dialog saves tool and icon to the draft", saved && added.IconSource == "exe" && File.Exists(Path.Combine(state.Session.StagedIconFolder, added.Icon!)));
        Program.Save(new ToolDialog(state, added), Path.Combine(output, "tooldialog.png"));
        var editing = new ToolDialog(state, added);
        Check("edit dialog shows the tool as it is now", Find<Border>(editing, "CurrentCard").Visibility == Visibility.Visible
            && Find<TextBlock>(editing, "CurrentName").Text == added.Name && Find<TextBlock>(editing, "CurrentPath").Text == Path.Combine(state.Session.AppFolder, added.Path!)
            && Find<TextBlock>(editing, "CurrentTitle").Text.StartsWith("Đang dùng") && Find<ContentControl>(editing, "CurrentIcon").Content is not null);
        Check("add dialog has no current card and no start folder", Find<Border>(new ToolDialog(state, null), "CurrentCard").Visibility == Visibility.Collapsed
            && new ToolDialog(state, null).PickStart() == ("", ""));
        Check("pickers start at the folder of the current file", editing.PickStart() is { FileName: "charmap.exe" } start && Directory.Exists(start.Folder));
        Wait(() => editing.SetFileAsync(exe));
        Check("after choosing, pickers start at the chosen file", editing.PickStart() == (Path.GetDirectoryName(exe)!, "charmap.exe")
            && Find<TextBlock>(editing, "CurrentName").Text == added.Name);
        Check("only the chosen file is copied by default", Find<RadioButton>(editing, "FileScope").IsChecked == true && Find<RadioButton>(editing, "FolderScope").IsChecked == false);

        // Ổ mạng chậm: cửa sổ hiện ngay, thông tin điền vào sau
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        ToolDialog.FileExists = p => { Thread.Sleep(400); return File.Exists(p); };
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var slow = new ToolDialog(state, added);
        long opened = clock.ElapsedMilliseconds;
        string waiting = Find<TextBlock>(slow, "CurrentNote").Text;
        Check($"slow drive: the dialog does not wait for it ({opened} ms)", opened < 1000 && !slow.Reading.IsCompleted && waiting == "Đang đọc file…");
        Wait(() => slow.Reading);
        ToolDialog.FileExists = File.Exists;
        SynchronizationContext.SetSynchronizationContext(context);
        Check("slow drive: the details arrive later", Find<TextBlock>(slow, "CurrentNote").Text != waiting && slow.PickStart().FileName == "charmap.exe"
            && Find<ContentControl>(slow, "IconPreview").Content is Image);

        // File ở "ổ mạng": admin chọn giữ ở đó hay chép, và chép một file hay cả thư mục
        string net = Path.Combine(root, "netdrive");
        Directory.CreateDirectory(Path.Combine(net, "DXF"));
        string program = Path.Combine(net, "DXF", "dxf_convert.exe");
        File.Copy(exe, program);
        File.WriteAllText(Path.Combine(net, "DXF", "setting.txt"), "x");
        WorkCopy.IsOutside = p => p.StartsWith(net + @"\", StringComparison.OrdinalIgnoreCase);
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        var far = new ToolDialog(state, null);
        Wait(() => far.SetFileAsync(program));
        Check("network file: kept there by default, whole folder for a program", Find<StackPanel>(far, "RemoteForm").Visibility == Visibility.Visible
            && Find<RadioButton>(far, "RemoteKeep").IsChecked == true && Find<RadioButton>(far, "WhatFolder").IsChecked == true
            && Find<TextBlock>(far, "WhatText").Text.Contains("2 file") && Find<StackPanel>(far, "ScopeForm").Visibility == Visibility.Collapsed);
        var shot = new ToolDialog(state, null);
        Wait(() => shot.SetFileAsync(program));
        Program.Save(shot, Path.Combine(output, "tooldialog-network.png"));
        Find<RadioButton>(far, "WhatFile").IsChecked = true;
        Find<TextBox>(far, "NameBox").Text = "DXF network";
        bool kept = false;
        Wait(async () => kept = await far.SaveAsync());
        ToolDoc remoteTool = state.Session!.Tools.Single(t => t.Name == "DXF network");
        Check("network file is saved with its full path, nothing is copied", kept && remoteTool is { Remote: true, CopyFolder: false, Managed: null } && remoteTool.Path == program
            && !state.Session.StagedFiles().Any(f => f.EndsWith("dxf_convert.exe")));
        state.NotifyChanged();
        var networkEdit = new ToolDialog(state, remoteTool);
        Wait(() => networkEdit.Reading);
        Check("editing it shows the same choices", Find<RadioButton>(networkEdit, "RemoteKeep").IsChecked == true && Find<RadioButton>(networkEdit, "WhatFile").IsChecked == true);
        Find<RadioButton>(networkEdit, "RemoteCopy").IsChecked = true;
        Wait(async () => await Task.Delay(500));
        Check("it can be changed to a copy in the tool set", Find<StackPanel>(networkEdit, "ScopeForm").Visibility == Visibility.Visible
            && Find<TextBlock>(networkEdit, "ImportText").Text.StartsWith("Sẽ chép"));
        state.Session.DeleteTool(remoteTool.Id!, false);
        state.NotifyChanged();
        SynchronizationContext.SetSynchronizationContext(context);
        WorkCopy.IsOutside = WorkCopy.DefaultIsOutside;

        // Shortcut: giữ nguyên file .lnk, lấy icon của file đích
        dialog = new ToolDialog(state, null);
        string shortcut = Path.Combine(root, "in6", "Manual", "F-DIS UPDATE.lnk");
        Wait(() => dialog.SetFileAsync(shortcut));
        Check("shortcut dialog shows the command and icon", Find<TextBlock>(dialog, "ImportText").Text.Contains("charmap.exe -r", StringComparison.OrdinalIgnoreCase)
            && Find<RadioButton>(dialog, "ExeMode").IsChecked == true && Find<ContentControl>(dialog, "IconPreview").Content is Image
            && !Find<RadioButton>(dialog, "FolderScope").IsEnabled);
        Program.Save(dialog, Path.Combine(output, "shortcutdialog.png"));
        dialog = new ToolDialog(state, null);
        Wait(() => dialog.SetFileAsync(Path.Combine(root, "in6", "Manual", "使い方.html")));
        Check("html defaults to a built-in icon", Find<RadioButton>(dialog, "BuiltinMode").IsChecked == true && !Find<RadioButton>(dialog, "ExeMode").IsEnabled);

        dialog = new ToolDialog(state, null);
        Wait(() => dialog.SetFileAsync(Path.Combine(root, "in6", "Manual", "Web.url")));
        Check("web shortcut shows its address", Find<TextBlock>(dialog, "ImportText").Text.EndsWith("Shortcut mở: https://example.com/") && Find<RadioButton>(dialog, "BuiltinMode").IsChecked == true);

        dialog = new ToolDialog(state, added);
        string bad = NewFile(Path.Combine(root, "in5", "bad.png"), "not a png");
        dialog.SetIconFile(bad);
        Check("broken icon file is refused", Find<TextBlock>(dialog, "ErrorText").Text.Length > 0);
        Find<RadioButton>(dialog, "BuiltinMode").IsChecked = true;
        Wait(async () => saved = await dialog.SaveAsync());
        state.NotifyChanged();
        added = state.Session.FindTool(added.Id!)!;
        Check("edit switches to a built-in icon and cleans up", saved && added.IconSource == "builtin" && added.Icon == IconLibrary.FallbackId
            && Directory.GetFiles(state.Session.StagedIconFolder).Length == 0 && state.Session.StagedFiles().Count == 1);

        Program.Save(window, Path.Combine(output, "tools.png"));
        window.Show();
        Program.Save(launcher, Path.Combine(output, "preview.png"));

        // Thư mục: chỉ lưu đường dẫn, không chép gì
        dialog = new ToolDialog(state, null);
        Task planning = dialog.SetFileAsync(exe);
        dialog.SetFolder(@"E:\図面\共有\");
        Wait(() => planning);
        Check("folder replaces a file that is still being checked", Find<TextBox>(dialog, "FileBox").Text == @"E:\図面\共有" && Find<StackPanel>(dialog, "ScopeForm").Visibility == Visibility.Collapsed
            && Find<TextBlock>(dialog, "ImportText").Text.Contains("không chép file") && Find<RadioButton>(dialog, "BuiltinMode").IsChecked == true && !Find<RadioButton>(dialog, "ExeMode").IsEnabled);
        Find<TextBox>(dialog, "NameBox").Text = "共有フォルダ";
        Wait(async () => saved = await dialog.SaveAsync());
        state.NotifyChanged();
        ToolDoc shared = state.Session.Tools.Single(t => t.Name == "共有フォルダ");
        Check("folder is saved without copying", saved && shared is { Path: @"E:\図面\共有", IsFolder: true, Managed: null, Icon: IconLibrary.FolderId }
            && state.Session.StagedFiles().Count == 1 && state.Session.DeleteTarget(shared) is null);
        Check("folder is in the preview and is not dimmed", state.Catalog!.Tools.Single(t => t.Id == shared.Id) is { IsFolder: true, FullPath: @"E:\図面\共有" });
        Program.Save(new ToolDialog(state, shared), Path.Combine(output, "folderdialog.png"));
        Check("folder tool: current card and picker show that folder", new ToolDialog(state, shared).PickStart() == (@"E:\図面\共有", "")
            && Find<TextBlock>(new ToolDialog(state, shared), "CurrentPath").Text == @"E:\図面\共有");
        dialog = new ToolDialog(state, shared);
        Wait(async () => saved = await dialog.SaveAsync());
        Check("folder stays a folder when nothing changes", saved && state.Session.FindTool(shared.Id!) is { IsFolder: true, Path: @"E:\図面\共有" });
        dialog = new ToolDialog(state, state.Session.FindTool(shared.Id!));
        // File chưa có trong danh mục; chọn lại file đã thêm thì bị chặn
        string another = Path.Combine(root, "in5", "Notepad", "notepad.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(another)!);
        File.Copy(Path.Combine(Environment.SystemDirectory, "notepad.exe"), another);
        Wait(() => dialog.SetFileAsync(another));
        Wait(async () => saved = await dialog.SaveAsync());
        Check("folder can become a file", saved && state.Session.FindTool(shared.Id!) is { IsFolder: null, Managed: true } && state.Session.StagedFiles().Count == 2);
        dialog = new ToolDialog(state, state.Session.FindTool(shared.Id!));
        dialog.SetFolder(@"C:\");
        Wait(async () => saved = await dialog.SaveAsync());
        Check("file can become a folder and its copy is dropped", saved && state.Session.FindTool(shared.Id!) is { IsFolder: true, Path: @"C:\", Managed: null } && state.Session.StagedFiles().Count == 1);
        state.Session.DeleteTool(shared.Id!, deleteFiles: false);
        state.NotifyChanged();

        // Danh sách thả xuống và menu chuột phải, dựng ngoài màn hình
        var list = new ComboBox { ItemsSource = new[] { "★ Yêu thích", "設計", "開発" }, SelectedIndex = 1, Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
        var menu = new ContextMenu();
        foreach (string text in new[] { "Mở", "Ghim vào yêu thích", "Sửa…", "Xóa…" }) menu.Items.Add(new MenuItem { Header = text });
        menu.Items.Insert(2, new Separator());
        var host = new Window { Width = 400, Height = 400, FontFamily = window.FontFamily, FontSize = 14, Resources = window.Resources };
        host.SetResourceReference(Window.BackgroundProperty, "Back");
        var panel = new StackPanel { Children = { list } };
        host.Content = panel;
        // Menu dựng rời, không nằm trong cửa sổ nào, nên phải đưa bộ màu cho nó
        menu.Resources = window.Resources;
        menu.Style = (Style)window.FindResource("Menu");
        host.ShowActivated = false;
        host.Opacity = 0;
        host.Show();
        var popup = (System.Windows.Controls.Primitives.Popup)list.Template.FindName("PART_Popup", list);
        var drop = (Border)popup.Child;
        popup.Child = null;
        panel.Children.Add(drop);
        var frame = new Border { Child = new Grid(), Height = 200 };
        panel.Children.Add(frame);
        host.UpdateLayout();
        menu.Measure(new Size(400, 400));
        menu.Arrange(new Rect(menu.DesiredSize));
        menu.UpdateLayout();
        var image = new System.Windows.Media.Imaging.RenderTargetBitmap((int)menu.ActualWidth, (int)menu.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        image.Render(menu);
        frame.Child = new Image { Source = image, Stretch = System.Windows.Media.Stretch.None, HorizontalAlignment = HorizontalAlignment.Left };
        Program.Save(host, Path.Combine(output, "popups.png"));
        Check("windows and menu share one font", new[] { window.FontFamily, launcher.FontFamily, menu.FontFamily }.All(x => x.Source == "Arial, BIZ UDPGothic, Meiryo UI, Yu Gothic UI"));
        host.Close();
        Check("menu and dropdown use the shared style", menu.ActualHeight > 150 && drop.CornerRadius.TopLeft == 6);

        // Trang Tools: tab bên trái, tool của tab đang chọn bên phải
        var tools = (ToolsPage)window.CurrentPage!;
        ListBox tabList = Find<ListBox>(tools, "TabList");
        int Rows() => Find<ItemsControl>(tools, "ToolList").Items.Count;
        AdminSession session = state.Session;
        Check("tools page starts with the first tab", tabList.SelectedIndex == 0 && Rows() == session.Tools.Count(t => t.TabId == session.Tabs[0].Id));
        Check("tab with tools cannot be deleted here", !RowButton(tabList, "Delete")!.IsEnabled && RowButton(tabList, "Edit")!.IsEnabled);
        tabList.SelectedIndex = 1;
        string second = session.Tabs[1].Id!;
        Check("choosing a tab shows its tools", Rows() == session.Tools.Count(t => t.TabId == second) && ((TabRow)tabList.SelectedItem).Count == Rows());
        tools.MoveTabTo(second, session.Tabs[0].Id!);
        Check("moved tab stays selected", session.Tabs[0].Id == second && tabList.SelectedIndex == 0 && (string)tabList.SelectedValue == second);
        tools.MoveTabTo(second, session.Tabs[1].Id!);
        Check("and moves back", session.Tabs[1].Id == second && tabList.SelectedIndex == 1);
        session.SaveTab(null, "消すタブ");
        state.NotifyChanged();
        tools.SelectTab(session.Tabs[^1].Id!);
        Check("new empty tab can be deleted", Rows() == 0 && RowButton(tabList, "Delete")!.IsEnabled && Find<TextBlock>(tools, "EmptyText").Text.Length > 0);
        Program.Save(window, Path.Combine(output, "tabs.png"));
        window.Show();
        int tabCount = session.Tabs.Count;
        Click(RowButton(tabList, "Delete")!);
        Check("delete selects the tab next to it", session.Tabs.Count == tabCount - 1 && tabList.SelectedIndex == tabCount - 2);
        ToolDoc inSecond = session.Tools.First(t => t.TabId == second);
        tools.SelectTab(session.Tabs[0].Id!);
        tools.ShowTool(inSecond.Id!);
        Check("editing from the launcher opens the right tab", (string)tabList.SelectedValue == second);
        Check("add tool starts with the current tab", (string)Find<ComboBox>(new ToolDialog(state, null, second), "TabBox").SelectedValue == second
            && Find<ComboBox>(new ToolDialog(state, null, "gone"), "TabBox").SelectedIndex == 0);
        string? home = inSecond.TabId;
        inSecond.TabId = "gone";
        state.NotifyChanged();
        Check("tools without a tab stay reachable", (string)((TabRow)tabList.Items[^1]).Name == "Không thuộc tab nào");
        tools.ShowTool(inSecond.Id!);
        Check("and can be selected", Rows() == 1 && RowButton(tabList, "Edit") is null && !((TabRow)tabList.SelectedItem).CanMove);
        inSecond.TabId = home;
        state.NotifyChanged();
        Check("page returns to a real tab", tabList.SelectedIndex == 0 && Rows() > 0);
        window.Navigate(SettingsPage.About);
        Check("account button reads Đăng xuất for admins", (string)Find<Button>(window, "AccountButton").Content == "Đăng xuất");
        Button account = Find<Button>(window, "AccountButton");
        System.Windows.Input.FocusManager.SetFocusedElement(window, account);
        var closer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        closer.Tick += (_, _) => { foreach (Window owned in window.OwnedWindows.Cast<Window>().ToList()) { closer.Stop(); owned.Close(); } };
        closer.Start();
        window.ShowLogin();
        Check("after signing in, the sign out button does not keep the focus", System.Windows.Input.FocusManager.GetFocusedElement(window) != account && !account.IsKeyboardFocused);
        var aboutPage = (AboutPage)window.CurrentPage!;
        // Bỏ các file thử còn lại trên máy này, để không có gì khác nguồn và không hiện hộp hỏi cập nhật
        FolderMirror.Run(FolderMirror.Compare(source, app));
        var progressArea = Find<StackPanel>(aboutPage, "ProgressArea");
        var progressBar = Find<ProgressBar>(aboutPage, "ProgressBar");
        Task checking = aboutPage.CheckUpdateAsync();
        Check("checking shows a running bar in place of the result", progressArea.Visibility == Visibility.Visible && progressBar.IsIndeterminate
            && Find<TextBlock>(aboutPage, "UpdateText").Visibility == Visibility.Collapsed && !Find<Button>(aboutPage, "UpdateButton").IsEnabled);
        Wait(() => checking);
        Check("check for update: up to date", Find<TextBlock>(aboutPage, "UpdateText").Text == "Bạn đang dùng phiên bản mới nhất" && Find<Button>(aboutPage, "UpdateButton").IsEnabled
            && progressArea.Visibility == Visibility.Collapsed && Find<TextBlock>(aboutPage, "UpdateText").IsVisible);
        window.UpdateLayout();
        double ButtonsWidth() => Find<Button>(aboutPage, "UpdateButton").TranslatePoint(new Point(Find<Button>(aboutPage, "UpdateButton").ActualWidth, 0), aboutPage).X
            - Find<Button>(aboutPage, "ManualButton").TranslatePoint(new Point(0, 0), aboutPage).X;
        aboutPage.ShowProgress("Đang kiểm tra thư mục nguồn…", null, "Đã so 340 file");
        window.UpdateLayout();
        var runner = (FrameworkElement)progressBar.Template.FindName("Runner", progressBar);
        double Where() => ((TranslateTransform)((Border)runner).Background.RelativeTransform).X;
        double first = Where();
        Wait(async () => await Task.Delay(300));
        Check($"unknown length: a piece of the bar keeps moving ({first:0.00} then {Where():0.00})", runner.IsVisible && Where() != first);
        Program.Save(window, Path.Combine(output, "update-checking.png"));
        window.Show();
        aboutPage.ShowProgress("Đang cập nhật 12/48 file", 0.25, "25 %", @"FEV_BugReport\FEV_BugReport.exe");
        window.UpdateLayout();
        Check($"progress bar is as wide as the two buttons ({progressBar.ActualWidth:0}, {ButtonsWidth():0})", Math.Abs(progressBar.ActualWidth - ButtonsWidth()) < 1 && !progressBar.IsIndeterminate);
        Program.Save(window, Path.Combine(output, "update-copying.png"));
        window.Show();
        aboutPage.ShowUpdateResult("Bạn đang dùng phiên bản mới nhất");
        Check("result hides the bar again", progressArea.Visibility == Visibility.Collapsed);
        window.UpdateLayout();
        double Bottom(FrameworkElement e) => e.TranslatePoint(new Point(0, e.ActualHeight), window).Y;
        double logout = Bottom(Find<Button>(window, "AccountButton"));
        // Nút ở cuối trang Giới thiệu là Xuất…, ngang với nút Đăng xuất; thông tin ứng dụng ở giữa trang
        Check("bottom edges line up", Math.Abs(logout - Bottom(Find<Button>(aboutPage, "ExportButton"))) < 0.6 && Find<Button>(aboutPage, "ImportButton").IsVisible);
        var infoArea = Find<StackPanel>(aboutPage, "InfoArea");
        double CenterX(FrameworkElement e) => e.TranslatePoint(new Point(e.ActualWidth / 2, 0), aboutPage).X;
        double infoTop = infoArea.TranslatePoint(new Point(0, 0), aboutPage).Y, backupTop = Find<StackPanel>(aboutPage, "BackupArea").TranslatePoint(new Point(0, 0), aboutPage).Y;
        double above = infoTop - 18, below = backupTop - 18 - (infoTop + infoArea.ActualHeight);
        Check($"about infoArea is centred ({above:0} above, {below:0} below)", Math.Abs(CenterX(infoArea) - aboutPage.ActualWidth / 2) < 1 && Math.Abs(CenterX(Find<Image>(aboutPage, "Logo")) - aboutPage.ActualWidth / 2) < 1
            && Math.Abs(above - below) < 2 && Find<Button>(aboutPage, "ManualButton").IsVisible);
        Program.Save(window, Path.Combine(output, "aboutadmin.png"));
        window.Show();
        window.Navigate(SettingsPage.System);
        Program.Save(window, Path.Combine(output, "system.png"));
        window.Show();

        window.Navigate(SettingsPage.Appearance);
        var adminLook = (AppearancePage)window.CurrentPage!;
        window.UpdateLayout();
        var resetButton = Find<Button>(adminLook, "ResetButton");
        Check("reset button reads Khôi phục giao diện mặc định, level with Đăng xuất",
            (string)resetButton.Content == "Khôi phục giao diện mặc định" && Math.Abs(logout - Bottom(resetButton)) < 0.6);
        int changes = state.Session!.Changes().Count;
        Toggle(Find<CheckBox>(adminLook, "AnimationBox"));
        Check("admin animations are personal, not in the draft", !SavedAnimations() && state.Session.Changes().Count == changes);
        Click(Find<Button>(adminLook, "ResetButton"));
        Check("admin reset turns animations on", SavedAnimations());
        Find<Slider>(adminLook, "FontSlider").Value = 18;
        Program.Save(window, Path.Combine(output, "lookadmin.png"));
        window.Show();
        CheckFit("admin", window);
        Check("admin edits the company look, not the own one", settings.Appearance is null && state.Session.Changes().Contains("Đổi giao diện mặc định toàn công ty"));

        // Popup icon
        var picker = new IconPicker(state.Look, "Tên tool", "hop-3d", "#8A5A44");
        Find<TextBox>(picker, "SearchBox").Text = "DIEN";
        picker.Select("tu-dien");
        Find<ColorEditor>(picker, "ColorEditor").Choose("#B0622B");
        Check("icon picker returns icon and colour", picker.IconId == "tu-dien" && picker.IconColor == "#B0622B" && IconPicker.Plain("Tủ Điện") == "tu dien");
        Program.Save(picker, Path.Combine(output, "iconsearch.png"));
        Find<TextBox>(picker, "SearchBox").Text = "";
        Program.Save(picker, Path.Combine(output, "icons.png"));
        var chooser = Find<ColorEditor>(picker, "ColorEditor");
        var swatches = (WrapPanel)chooser.FindName("Swatches");
        Point[] corners = [.. swatches.Children.Cast<FrameworkElement>().Select(s => s.TranslatePoint(new Point(s.ActualWidth, s.ActualHeight), chooser))];
        Check($"icon picker shows every suggested colour ({corners.Max(p => p.X):0} of {chooser.ActualWidth:0}, {corners.Select(p => Math.Round(p.Y)).Distinct().Count()} rows)",
            corners.Length > 0 && corners.All(p => p.X <= chooser.ActualWidth + 3 && p.Y <= chooser.ActualHeight));

        // Phát hành qua hộp thoại
        state.FlushSave();
        int before = Read(source).Revision;
        var publish = new PublishDialog(state.Session) { ShowActivated = false, Opacity = 0 };
        publish.Show();
        Wait(async () => { for (int i = 0; i < 100 && !Find<Button>(publish, "CloseButton").IsEnabled; i++) await Task.Delay(50); });
        Check("publish dialog succeeds: " + Find<TextBlock>(publish, "ResultText").Text, Read(source).Revision == before + 1 && Find<TextBlock>(publish, "Heading").Text == "Đã phát hành");
        Program.Save(publish, Path.Combine(output, "publish.png"));
        Program.Save(new ConfirmDialog("Xóa tool?", "文字コード表 sẽ bị gỡ khỏi danh mục khi bạn phát hành.", "Xóa khỏi nháp", true, "Xóa cả thư mục CharMap (1 file)", true), Path.Combine(output, "confirm.png"));

        Program.Save(ConfirmDialog.CreateMessage("Không tìm thấy file", "Tool chưa có trên máy này. Hãy cập nhật để lấy file từ thư mục nguồn."), Path.Combine(output, "message.png"));

        window.Navigate(SettingsPage.About);
        Click(Find<Button>(window, "AccountButton"));
        Check("logout turns the button back into Đăng nhập admin", window.CurrentPage is AboutPage && (string)Find<Button>(window, "AccountButton").Content == "Đăng nhập admin");
        Check("logout hides the admin pages", nav.Items.Count == 3 && !state.IsAdmin && state.Look.FontSize == 18);
        Check("folder without a catalog is refused", ErrorOf(() => state.ChangeAppFolder(root)) is not null && state.Store.AppFolder == app);

        // Cập nhật: lần đầu giả lập việc sao chép không đem về được gì
        string staff = Path.Combine(root, "staff");
        CopyTree(app, staff);
        CatalogDoc oldDoc = Read(staff);
        oldDoc.Revision--;
        File.WriteAllText(AdminSession.CatalogPath(staff), oldDoc.ToJson());
        bool sync = false;
        int runs = 0;
        var staffState = new LauncherState(UserSettings.Load(Path.Combine(root, "u3.json")), staff, source, Path.Combine(root, "d3"))
        {
            RunUpdater = () =>
            {
                runs++;
                return Task.FromResult(sync ? FolderMirror.Run(FolderMirror.Compare(source, staff)) : new MirrorResult(0, 0, []));
            },
        };
        var staffWindow = new SettingsWindow(staffState, _ => true) { ShowActivated = false, Opacity = 0 };
        string? reopened = null;
        staffWindow.ReopenRequested += text => reopened = text;
        staffWindow.Navigate(SettingsPage.About);
        staffWindow.Show();
        Wait(async () => await Task.Delay(300));
        var staffAbout = (AboutPage)staffWindow.CurrentPage!;
        UpdateCheck news = null!;
        Wait(async () => news = await staffState.CheckUpdateAsync());
        Check("update is offered when the source is newer", news.HasNews && runs == 0);
        Program.Save(AboutPage.CreateUpdateDialog(news), Path.Combine(output, "updatedialog.png"));
        Wait(staffAbout.UpdateAsync);
        Check("update that changes nothing is reported, no reopening", runs == 1 && reopened is null && Find<TextBlock>(staffAbout, "UpdateText").Text.Contains("vẫn chưa có bản mới"));
        sync = true;
        Wait(staffAbout.UpdateAsync);
        Check("finished update reopens the window with the message", reopened == "Bạn đã cập nhật lên phiên bản mới nhất" && staffState.Store.Current!.Revision == Read(source).Revision
            && Find<StackPanel>(staffAbout, "ProgressArea").Visibility == Visibility.Collapsed);
        staffWindow.Close();
        var again = new SettingsWindow(staffState, _ => true);
        again.ShowUpdateResult(reopened!);
        Program.Save(again, Path.Combine(output, "updated.png"));
        Check("reopened window shows the message on the about page", again.CurrentPage is AboutPage shown && Find<TextBlock>(shown, "UpdateText").Text == reopened);
        again.Close();

        var fresh = new LauncherState(UserSettings.Load(Path.Combine(root, "u2.json")), Path.Combine(root, "none"), Path.Combine(root, "fresh"), Path.Combine(root, "d2"));
        Directory.CreateDirectory(fresh.SourceFolder);
        var setup = new LoginDialog(fresh) { ShowActivated = false, Opacity = 0 };
        Wait(setup.LoadAsync);
        Program.Save(setup, Path.Combine(output, "setup.png"));
        Check("first use shows the setup form", Find<TextBlock>(setup, "Heading").Text == "Tạo mật khẩu admin" && Find<StackPanel>(setup, "RepeatForm").Visibility == Visibility.Visible);
        window.Close();
        setup.Close();

        string gone = Path.Combine(root, "gone");
        var offline = new LauncherState(UserSettings.Load(Path.Combine(root, "u4.json")), staff, gone, Path.Combine(root, "d4"));
        offline.Refresh();
        var offlineLogin = new LoginDialog(offline) { ShowActivated = false, Opacity = 0 };
        Wait(offlineLogin.LoadAsync);
        Check("offline: only the folder is shown, login still works", Find<TextBlock>(offlineLogin, "StatusText").Text == "Không kết nối được thư mục nguồn:\n" + gone
            && Find<StackPanel>(offlineLogin, "PasswordForm") is { Visibility: Visibility.Visible, IsEnabled: true } && Find<Button>(offlineLogin, "SubmitButton").IsEnabled);
        Program.Save(offlineLogin, Path.Combine(output, "offline.png"));
        offlineLogin.Close();
    }
}
