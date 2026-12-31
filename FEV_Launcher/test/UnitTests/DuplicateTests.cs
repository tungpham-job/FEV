using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using FuruToolLauncher.Core;
using FuruToolLauncher.UI;

/// <summary>Tool riêng đã có trong nhóm mặc định, và chặn trùng khi thêm hoặc sửa tool.</summary>
internal static partial class Program
{
    private static void DuplicateTests(string output, string work)
    {
        string root = Path.Combine(work, "duplicates"), app = Path.Combine(root, "app"), source = Path.Combine(root, "source"), data = Path.Combine(root, "data");
        foreach (string folder in new[] { app, source })
        {
            Directory.CreateDirectory(Path.Combine(folder, Catalog.LauncherFolder));
            foreach (string name in new[] { "a", "b", "c" })
            {
                Directory.CreateDirectory(Path.Combine(folder, name));
                File.WriteAllText(Path.Combine(folder, name, name + ".bat"), "@echo " + name);
            }
            File.WriteAllText(AdminSession.CatalogPath(folder), """
                {"schemaVersion":1,"revision":5,"tabs":[{"id":"design","name":"設計","order":1},{"id":"dev","name":"開発","order":2}],
                "defaultGroup":["a","b"],"tools":[{"id":"a","name":"図面一括印刷","tabId":"design","path":"a\\a.bat","order":1},
                {"id":"b","name":"ログ表示","tabId":"dev","path":"b\\b.bat","order":2},{"id":"c","name":"部品表作成","tabId":"design","path":"c\\c.bat","order":3}]}
                """);
        }
        string Mine(string name, string content)
        {
            string path = Path.Combine(root, "mine", name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
            return path;
        }
        string sameFile = Mine("a.bat", "@echo mine"), sameName = Mine("other.bat", "@exit"), free = Mine("free.bat", "@exit");

        UserSettings settings = NewSettings(work);
        settings.DefaultTabId = Catalog.FavoritesTabId;
        settings.Animations = settings.Acrylic = false;
        Favorites fav = settings.Favorites;
        string group = fav.Groups[0].Id;
        fav.Put(new FavoriteItem("own-file", "Của tôi A", sameFile), group);
        fav.Put(new FavoriteItem("own-name", "ログ表示", sameName), group);
        fav.Put(new FavoriteItem("own-free", "自分のツール", free), group);
        var key = new Hotkey(Hotkey.ToolModifiers, Key.J);
        settings.ToolKeys["own-file"] = key;
        var state = new LauncherState(settings, app, source, data);

        // Nhắc trên launcher
        var window = new LauncherWindow(state) { ShowActivated = false, KeepOpen = true };
        LauncherView View() => (LauncherView)window.DataContext;
        var bar = (Border)window.FindName("DuplicateBar");
        var line = (TextBlock)window.FindName("DuplicateLine");
        var view = (Button)window.FindName("DuplicateButton");
        string Line() => new TextRange(line.ContentStart, line.ContentEnd).Text;
        ToolItemView Item(string id) => View().Groups.SelectMany(g => g.Tools).Single(t => t.Tool.Id == id);
        window.ShowNearTray();
        Pump(300);
        Check("duplicates are found by file name and by display name", string.Join("|", state.DuplicatePins().Select(p => $"{p.Own.Id}>{p.Default.Id}:{p.Reason}"))
            == "own-file>a:Cùng tên file a.bat|own-name>b:Cùng tên hiển thị");
        Check("the star tab says how many and offers to look", bar.IsVisible && Line().StartsWith("2 tool riêng đã có ở Mặc định.") && view.IsVisible);
        Check("duplicate tiles are marked, others are not", Item("own-file") is { IsDuplicate: true, Note: "Đã có ở Mặc định", IsKeyNote: false }
            && Item("own-name").IsDuplicate && !Item("own-free").IsDuplicate && !Item("a").IsDuplicate);
        Save(window, Path.Combine(output, "duplicates.png"));
        window.ShowNearTray();
        Click((FrameworkElement)window.Content, b => b.DataContext is TabItemView { Id: "design" });
        Check("no reminder on the company tabs", bar.Visibility == Visibility.Collapsed);
        Click((FrameworkElement)window.Content, b => b.DataContext is TabItemView { Id: LauncherView.FavoritesTabId });

        ConfirmDialog dialog = LauncherWindow.CreateDuplicateDialog(state);
        string body = ((TextBlock)dialog.FindName("Body")).Text;
        Check("the dialog lists each pair and the key that moves", body.Contains("Của tôi A  →  Mặc định: 図面一括印刷") && body.Contains($"Phím {key} được chuyển sang tool Mặc định")
            && (string)((Button)dialog.FindName("CancelButton")).Content == "Đóng" && (string)((Button)dialog.FindName("OkButton")).Content == "Bỏ ghim"
            && !((Button)dialog.FindName("OkButton")).IsDefault);
        Save(dialog, Path.Combine(output, "duplicatedialog.png"));

        // Đóng: tạm ẩn, lần mở sau nhắc lại
        var closer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        bool asked = false;
        closer.Tick += (_, _) => { foreach (Window owned in window.OwnedWindows.Cast<Window>().ToList()) { asked = true; closer.Stop(); owned.Close(); } };
        closer.Start();
        view.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Check("closing the dialog hides the reminder, keeps the marks and the tools", asked && bar.Visibility == Visibility.Collapsed && Item("own-file").IsDuplicate && fav.Items.Count() == 3);
        window.Hide();
        window.ShowNearTray();
        Pump(200);
        Check("the reminder comes back at the next opening", bar.IsVisible && Line().StartsWith("2 tool riêng"));

        window.RemoveDuplicates();
        window.UpdateLayout();
        Check("unpin removes every duplicate and moves the key", string.Join(",", fav.Items.Select(i => i.Id)) == "own-free" && settings.ToolKeys.Count == 1 && settings.ToolKeys["a"] == key
            && File.Exists(sameFile) && state.DuplicatePins().Count == 0);
        Check("then it says what was done", bar.IsVisible && Line() == "Đã bỏ ghim 2 tool." && !view.IsVisible);
        Pump(3300);
        Check("and the reminder goes away", bar.Visibility == Visibility.Collapsed);
        window.Hide();

        // Thêm tool riêng
        FavoriteDialog Adding() => new(state, null, group);
        string Checked(FavoriteDialog d, string box) => ((TextBlock)d.FindName(box)).Text;
        bool CanSave(FavoriteDialog d) => ((Button)d.FindName("SaveButton")).IsEnabled;
        string Link(FavoriteDialog d) => ((TextBlock)d.FindName("FileLinkLine")).Visibility == Visibility.Visible ? ((Run)d.FindName("FileLinkText")).Text : "";

        FavoriteDialog add = Adding();
        add.SetFile(free);
        Check("a file already added is refused, with a way to open it", Checked(add, "FileCheck") == "File này đã có ở nhóm Chung với tên \"自分のツール\"." && !CanSave(add) && !add.Save()
            && Link(add) == "Mở tool \"自分のツール\" để sửa" && fav.Items.Count() == 1);
        Save(add, Path.Combine(output, "duplicateadd.png"));
        add = Adding();
        add.SetFile(Path.Combine(app, "a", "a.bat"));
        Check("the file of a default tool is refused", Checked(add, "FileCheck").Contains("đã có ở Mặc định") && !CanSave(add) && Link(add) == "");
        add = Adding();
        add.SetFile(Path.Combine(app, "c", "c.bat"));
        Check("the file of another company tool is refused, pinning is offered", Checked(add, "FileCheck") == "Đây là tool công ty \"部品表作成\" ở tab 設計." && !CanSave(add)
            && Link(add) == "Ghim tool công ty vào ★ thay vì thêm mới");
        add = Adding();
        add.SetFile(sameFile);
        Check("same file name in another folder is only a warning", Checked(add, "FileCheck").StartsWith("Mặc định đã có tool \"図面一括印刷\"") && CanSave(add));
        add = Adding();
        add.SetFile(sameName);
        var box = (TextBox)add.FindName("NameBox");
        box.Text = "自分のツール";
        Check("name of an own tool is refused", Checked(add, "NameCheck").Contains("nhóm Chung") && !CanSave(add));
        box.Text = "部品表作成";
        Check("name of a company tool is refused", Checked(add, "NameCheck").Contains("tool công ty") && !CanSave(add));
        box.Text = "Tool mới";
        Check("a new name is accepted", Checked(add, "NameCheck") == "" && CanSave(add) && add.Save() && fav.Items.Count() == 2);
        var editing = new FavoriteDialog(state, fav.Find("own-free"), group);
        Check("editing a tool does not clash with itself", ((Button)editing.FindName("SaveButton")).IsEnabled && editing.Save());

        // Phía admin
        Pump(async () => await state.SetupAsync(await state.ReadLoginInfoAsync(), Guid.NewGuid().ToString()));
        AdminSession session = state.Session!;
        Check("admin gets no reminder", state.DuplicatePins().Count == 0);
        var tool = new ToolDialog(state, null, "design");
        Pump(() => tool.SetFileAsync(Mine("x\\c.bat", "@echo c")));
        ((TextBox)tool.FindName("NameBox")).Text = "Mới";
        Check("admin: the same file picked from elsewhere is refused", ((TextBlock)tool.FindName("FileCheck")).Text == "File này đã có trong danh mục: \"部品表作成\" (tab 設計)."
            && !((Button)tool.FindName("SaveButton")).IsEnabled);
        ((TextBox)tool.FindName("NameBox")).Text = "ログ表示";
        Check("admin: a used name is refused", ((TextBlock)tool.FindName("NameCheck")).Text == "Đã có tool tên này ở tab 開発.");
        Save(tool, Path.Combine(output, "duplicateadmin.png"));
        Check("admin: saving is refused too", Throws<UserException>(() => session.SaveTool(new ToolDoc { Id = "n", Name = "ログ表示", TabId = "design", Path = @"a\a.bat" }, null, null)));
        var other = new ToolDialog(state, null, "design");
        Pump(() => other.SetFileAsync(Mine("y\\c.bat", "@echo different")));
        Check("admin: a different file with the same name is allowed", ((TextBlock)other.FindName("FileCheck")).Text == "");
        var keep = new ToolDialog(state, session.FindTool("a"));
        Check("admin: editing a tool does not clash with itself", ((Button)keep.FindName("SaveButton")).IsEnabled);
        state.Logout();
    }
}
