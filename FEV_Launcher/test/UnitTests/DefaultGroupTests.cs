using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using FuruToolLauncher.Core;
using FuruToolLauncher.UI;

/// <summary>Nhóm mặc định của tab ★. Thư mục nguồn và ứng dụng đều nằm trong thư mục tạm của lần chạy.</summary>
internal static partial class Program
{
    private static void DefaultGroupTests(string output, string work)
    {
        const string star = Catalog.FavoritesTabId;
        Catalog parsed = Catalog.Parse(Json($$"""{"id":"x","name":"x","tabId":"{{star}}","path":"x.exe"},{"id":"1","name":"y","tabId":"a","path":"y.exe"}""")
            .Replace("\"tools\"", "\"defaultGroup\":[\"1\",\"gone\",null,\"1\"],\"tools\""), @"C:\apps");
        Check("default group skips missing and repeated ids, keeps its own tools", string.Join(",", parsed.DefaultTools.Select(t => t.Id)) == "1,x" && parsed.Warnings.Count == 0);

        string root = Path.Combine(work, "defaultgroup"), app = Path.Combine(root, "app"), source = Path.Combine(root, "source"), data = Path.Combine(root, "data");
        foreach (string folder in new[] { app, source })
        {
            Directory.CreateDirectory(Path.Combine(folder, Catalog.LauncherFolder));
            foreach (string name in new[] { "a", "b", "c" })
            {
                Directory.CreateDirectory(Path.Combine(folder, name));
                File.WriteAllText(Path.Combine(folder, name, name + ".bat"), "@exit");
            }
            // Danh mục của bản trước, chưa có nhóm mặc định
            File.WriteAllText(AdminSession.CatalogPath(folder), """
                {"schemaVersion":1,"revision":5,"tabs":[{"id":"design","name":"設計","order":1},{"id":"dev","name":"開発","order":2}],
                "tools":[{"id":"a","name":"図面一括印刷","tabId":"design","path":"a\\a.bat","icon":"printer","iconColor":"#2F6D8C","order":1},
                {"id":"b","name":"ログ表示","tabId":"dev","path":"b\\b.bat","order":2},{"id":"c","name":"部品表作成","tabId":"design","path":"c\\c.bat","order":3}]}
                """);
        }

        UserSettings settings = NewSettings(work);
        settings.DefaultTabId = star;
        Favorites fav = settings.Favorites;
        fav.Toggle("a");
        fav.Toggle("b");
        string own = Path.Combine(Environment.SystemDirectory, "charmap.exe");
        fav.Put(new FavoriteItem("own", "Bảng ký tự", own), fav.SaveGroup(null, "Của tôi").Id);
        // Tắt hiệu ứng để ảnh chụp không rơi vào lúc đang mờ dở
        settings.Animations = settings.Acrylic = false;
        var state = new LauncherState(settings, app, source, data);
        var launcher = new LauncherWindow(state);
        LauncherView View() => (LauncherView)launcher.DataContext;
        string Stars() => string.Join("|", View().Groups.Select(g => g.Title + ":" + string.Join(",", g.Tools.Select(t => t.Tool.Id))));
        Check("old catalog has no default group", Stars() == "Chung:a,b|Của tôi:own");

        Pump(async () => await state.SetupAsync(await state.ReadLoginInfoAsync(), Guid.NewGuid().ToString()));
        AdminSession session = state.Session!;
        Check("admin sees only the default group", View().Groups.Count == 0 && View().Message!.Contains("Nhóm mặc định chưa có tool"));
        Check("reading an old catalog is not a change", session.Changes().Count == 1);

        var window = new SettingsWindow(state, _ => true) { ShowActivated = false, Opacity = 0 };
        window.Show();
        var page = (PersonalPage)window.CurrentPage!;
        string Rows() => string.Join(",", Part<ItemsControl>(page, "ToolList").Items.Cast<AdminRow>().Select(r => r.Id));
        Check("admin page has one fixed group", Part<ListBox>(page, "GroupList").Items.Cast<TabRow>().Single() is { Name: "Mặc định", Count: 0 }
            && Part<Panel>(page, "GroupButtons").Visibility == Visibility.Collapsed && Part<TextBlock>(page, "EmptyText").Text.Length > 0);

        // Thêm bằng menu chuột phải trên launcher
        Click((FrameworkElement)launcher.Content, "design", launcher);
        ToolItemView item = View().Tools.First(t => t.Tool.Id == "a");
        Check("admin menu offers the default group", item is { PinText: "Thêm vào nhóm mặc định", PinVisibility: Visibility.Visible, EditVisibility: Visibility.Visible });
        Button tile = Descendants((FrameworkElement)launcher.Content).OfType<Button>().First(b => Equals(b.DataContext, item));
        // Gán dữ liệu thay cho việc mở menu thật, vì menu tự đóng khi cửa sổ khác lấy focus
        tile.ContextMenu!.DataContext = item;
        tile.ContextMenu.Items.OfType<MenuItem>().ElementAt(1).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Check("menu adds to the draft, personal pins stay", session.DefaultTools.Single().Id == "a" && Rows() == "a" && fav.Groups[0].Items.Count == 2
            && View().Tools.First(t => t.Tool.Id == "a").PinText == "Bỏ khỏi nhóm mặc định");

        // Chọn tool công ty đã có
        var choose = new DefaultGroupDialog(state);
        CheckBox[] boxes = [.. Part<Panel>(choose, "ToolPanel").Children.OfType<CheckBox>()];
        Check("dialog lists company tools, added ones are locked", boxes.Length == 3 && boxes.Single(b => !b.IsEnabled).Tag is "a" && choose.Selected.Count == 0);
        Part<Button>(choose, "SaveButton").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Check("dialog asks for a choice", Part<TextBlock>(choose, "ErrorText").Text.Length > 0);
        boxes.Single(b => b.Tag is "b").IsChecked = true;
        Check("dialog returns the choice", choose.Selected.SequenceEqual(["b"]));
        Part<TextBlock>(choose, "ErrorText").Text = "";
        Save(choose, Path.Combine(output, "defaultadd.png"));
        session.AddToDefaultGroup(choose.Selected);
        session.AddToDefaultGroup(["b", "nope"]);
        state.NotifyChanged();
        Check("adding twice or an unknown tool does nothing", Rows() == "a,b");

        // Thêm file mới chỉ có ở nhóm mặc định, và file mới ở cả tab
        string file = Path.Combine(root, "in", "整理", "整理.ps1");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "exit");
        foreach (string? tab in new[] { null, "dev" })
        {
            // Mỗi lần một file khác tên, khác nội dung, vì thêm trùng bị chặn
            if (tab is not null)
            {
                file = Path.Combine(root, "in", "整理2", "整理2.ps1");
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, "exit 0");
            }
            var dialog = new ToolDialog(state, null, star);
            Pump(() => dialog.SetFileAsync(file));
            ComboBox box = Part<ComboBox>(dialog, "TabBox");
            Check($"new file starts in the default group only ({tab})", box.Items.Count == 3 && (string)box.SelectedValue == star);
            if (tab is not null) box.SelectedValue = tab;
            bool saved = false;
            Pump(async () => saved = await dialog.SaveAsync());
            Check($"new file is saved ({tab})", saved);
        }
        // Chụp hộp thoại riêng, vì hộp thoại đã hiện thì không lưu được nếu không mở bằng ShowDialog
        var shown = new ToolDialog(state, null, star);
        Pump(() => shown.SetFileAsync(file));
        Save(shown, Path.Combine(output, "defaultnew.png"));
        state.NotifyChanged();
        ToolDoc only = session.Tools.Single(t => t.TabId == star), both = session.Tools[^1];
        Check("both new tools are in the group", Rows() == $"a,b,{only.Id},{both.Id}" && both.TabId == "dev");
        Check("tool dialog explains shared tools", Part<ComboBox>(new ToolDialog(state, both), "TabBox").Items.Count == 2
            && Part<TextBlock>(new ToolDialog(state, both), "TabHint").Visibility == Visibility.Visible
            && Part<ComboBox>(new ToolDialog(state, only), "TabBox") is { Items.Count: 3, SelectedIndex: 0 }
            && Part<TextBlock>(new ToolDialog(state, session.FindTool("c")!), "TabHint").Visibility == Visibility.Collapsed);

        window.UpdateLayout();
        Click(page, b => (string?)b.Content == "↑" && b.DataContext is AdminRow row && row.Id == only.Id);
        Check("order can be changed", Rows() == $"a,{only.Id},b,{both.Id}");
        Save(window, Path.Combine(output, "defaultgroup.png"));
        window.Show();
        launcher.Hide();
        launcher.ShowNearTray();
        Check("admin star tab follows the draft", Stars() == $":a,{only.Id},b,{both.Id}" && View().Tools[1].PinVisibility == Visibility.Collapsed);
        Save(launcher, Path.Combine(output, "defaultadmin.png"));

        window.Navigate(SettingsPage.Tools);
        ListBox tabs = Part<ListBox>((FrameworkElement)window.CurrentPage!, "TabList");
        Check("tools page does not list the group's own tool", tabs.Items.Count == 2 && tabs.Items.Cast<TabRow>().Sum(t => t.Count) == 4);
        window.Navigate(SettingsPage.Personal);

        session.RemoveFromDefaultGroup("b");
        session.RemoveFromDefaultGroup(only.Id!);
        Check("remove keeps the company tool; the group's own tool stays until deleted", session.FindTool("b") is not null
            && session.DefaultTools.Select(t => t.Id).Order().SequenceEqual(new[] { "a", only.Id, both.Id }.Order()));
        session.DeleteTool(both.Id!, deleteFiles: false);
        Check("deleted tool leaves the group", session.DefaultTools.Count == 2 && session.Draft.DefaultGroup!.Count == 2);
        Check("group change is listed", session.Changes().Contains("Đổi nhóm mặc định của tab ★"));
        Check("staff catalog is untouched before publishing", !File.ReadAllText(AdminSession.CatalogPath(source)).Contains("defaultGroup"));

        session.SaveTool(new ToolDoc { Id = "dir", Name = "共有", TabId = "dev", Path = @"Q:\no\such", IsFolder = true, IconSource = "builtin" }, null, null);
        PublishResult result = Publisher.Publish(session);
        Check($"publish succeeds {result.Error}", result.Succeeded && session.Changes().Count == 0
            && File.ReadAllText(AdminSession.CatalogPath(source)).Contains("\"defaultGroup\"") && File.Exists(Path.Combine(source, only.Path!)));
        Check("folder is published by path only", AdminSession.ReadSource(source)!.Tools!.Single(t => t!.Id == "dir") is { IsFolder: true, Path: @"Q:\no\such" }
            && File.ReadAllText(AdminSession.CatalogPath(source)).Split("isFolder").Length == 2);
        session.DeleteTool("dir", deleteFiles: true);
        Check("deleting a folder tool deletes no files", session.Deletes.Count == 0);
        result = Publisher.Publish(session);
        Check($"publish again {result.Error}", result.Succeeded);
        state.NotifyChanged();
        state.Logout();
        window.Navigate(SettingsPage.Personal);
        page = (PersonalPage)window.CurrentPage!;
        launcher.Hide();
        launcher.ShowNearTray();
        Check("staff: untitled default group first, no repeats", Stars() == $":a,{only.Id}|Chung:b|Của tôi:own");
        Check("staff cannot pin or edit default tools", View().Groups[0].Tools.All(t => t is { PinVisibility: Visibility.Collapsed, EditVisibility: Visibility.Collapsed })
            && View().Groups[1].Tools[0].PinText == "Bỏ ghim khỏi yêu thích");
        Check("staff page shows only personal groups", string.Join(",", Part<ListBox>(page, "GroupList").Items.Cast<TabRow>().Select(g => g.Name + g.Count)) == "Chung1,Của tôi1"
            && Part<Panel>(page, "GroupButtons").Visibility == Visibility.Visible && Rows() == "b");
        Check("closed session cannot change the group", Throws<InvalidOperationException>(() => session.AddToDefaultGroup(["c"]))
            && Throws<InvalidOperationException>(() => session.RemoveFromDefaultGroup("a")) && Throws<InvalidOperationException>(() => session.MoveInDefaultGroup("a", 1)));
        Save(launcher, Path.Combine(output, "defaultstaff.png"));
        Save(window, Path.Combine(output, "defaultstaffpage.png"));
        fav.DeleteGroup(fav.Groups[1].Id);
        state.NotifyChanged();
        Check("single personal group keeps its title below the default group", Stars() == $":a,{only.Id}|Chung:b");
        window.Close();
        launcher.Hide();
    }

    /// <summary>Mở launcher và bấm sang tab.</summary>
    private static void Click(FrameworkElement root, string tabId, LauncherWindow launcher)
    {
        launcher.Show();
        launcher.UpdateLayout();
        Click(root, b => b.DataContext is TabItemView tab && tab.Id == tabId);
        launcher.UpdateLayout();
    }

    /// <summary>Chạy hàm bất đồng bộ trên luồng giao diện cho đến khi xong.</summary>
    private static void Pump(Func<Task> action)
    {
        var frame = new DispatcherFrame();
        Task? task = null;
        Dispatcher.CurrentDispatcher.BeginInvoke(async () =>
        {
            try { await (task = action()); }
            catch { /* ném lại ở dưới */ }
            finally { frame.Continue = false; }
        });
        Dispatcher.PushFrame(frame);
        task!.GetAwaiter().GetResult();
    }
}
