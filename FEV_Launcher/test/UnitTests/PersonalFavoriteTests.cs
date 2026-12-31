using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using FuruToolLauncher.Core;
using FuruToolLauncher.UI;

/// <summary>Nhóm yêu thích và tool cá nhân.</summary>
internal static partial class Program
{
    private static T Part<T>(FrameworkElement root, string name) where T : class => (T)root.FindName(name);

    private static void PersonalFavoriteTests(string output, string work)
    {
        string folder = Path.Combine(work, "personal"), path = Path.Combine(folder, "user.json");
        Directory.CreateDirectory(folder);
        File.WriteAllText(path, """{"favorites":["t9","gone","t1"]}""");
        UserSettings settings = UserSettings.Load(path);
        Favorites fav = settings.Favorites;
        Check("old pins move into one group", fav.Groups.Count == 1 && string.Join(",", fav.Items.Select(i => i.Id)) == "t9,gone,t1");

        Check("only tool files on drive C", new[] { null, "", @"D:\x.exe", @"\\srv\x.exe", @"C:\x.txt", "x.exe", "C:x.exe" }.All(p => Favorites.CheckPath(p) is null)
            && Favorites.CheckPath(@"c:\a\..\x.LNK") == @"c:\x.LNK");
        FavoriteGroup first = fav.Groups[0], second = fav.SaveGroup(null, " 図面 ");
        Check("group names are trimmed, not empty, not repeated", second.Name == "図面" && Throws<UserException>(() => fav.SaveGroup(null, " "))
            && Throws<UserException>(() => fav.SaveGroup(null, "chung")) && fav.SaveGroup(first.Id, "Chung") == first);

        LauncherState state = NewState(work, FindSample(), settings);
        state.Store.Refresh();
        string exe = Path.Combine(Environment.SystemDirectory, "charmap.exe");
        var dialog = new FavoriteDialog(state, null, second.Id);
        Check("dialog asks for a file", !dialog.Save() && Part<TextBlock>(dialog, "ErrorText").Text.Contains("chọn file"));
        dialog.SetFile(@"D:\tool.exe");
        Check("file outside C is refused", Part<TextBlock>(dialog, "ErrorText").Text.Contains("ổ C") && Part<TextBox>(dialog, "FileBox").Text == "");
        dialog.SetFile(exe);
        Check("name comes from the file, only two icon choices", Part<TextBox>(dialog, "NameBox").Text == "charmap" && Part<RadioButton>(dialog, "ExeMode").IsChecked == true
            && Part<Panel>(dialog, "IconForm").Children.OfType<RadioButton>().Count() == 2);
        Save(dialog, Path.Combine(output, "favoritedialog.png"));
        Check("own tool is added with its icon", dialog.Save() && settings.Save() && second.Items.Count == 1 && File.Exists(Path.Combine(settings.IconFolder, second.Items[0].Icon!)));

        string bat = Path.Combine(folder, "chạy thử.bat"), png = Path.Combine(folder, "anh.png");
        File.WriteAllText(bat, "@exit");
        File.Copy(Path.Combine(settings.IconFolder, second.Items[0].Icon!), png);
        dialog = new FavoriteDialog(state, null, second.Id);
        dialog.SetFile(bat);
        Check("bat without an icon gets the default one", dialog.Save() && second.Items[1] is { Icon: null, Name: "chạy thử" });
        settings.Save();

        FavoriteItem own = second.Items[0];
        string oldIcon = Path.Combine(settings.IconFolder, own.Icon!);
        dialog = new FavoriteDialog(state, own, second.Id);
        Part<RadioButton>(dialog, "FileMode").IsChecked = true;
        dialog.SetIconFile(bat);
        Check("wrong icon file is refused", Part<TextBlock>(dialog, "ErrorText").Text.Contains(".ico"));
        dialog.SetIconFile(png);
        Part<TextBox>(dialog, "NameBox").Text = "Bảng ký tự";
        Check("old icon stays until the settings are saved", dialog.Save() && File.Exists(oldIcon) && settings.Save() && !File.Exists(oldIcon));

        // Thư mục ở ổ mạng: mở tại chỗ, không cần có sẵn khi thêm
        dialog = new FavoriteDialog(state, null, second.Id);
        dialog.SetFolder("x");
        Check("bad folder is refused", Part<TextBlock>(dialog, "ErrorText").Text.Length > 0 && Part<TextBox>(dialog, "FileBox").Text == "");
        dialog.SetFolder(@"Q:\図面\共有");
        Save(dialog, Path.Combine(output, "favoritefolder.png"));
        Check("folder is added with its name", dialog.Save() && second.Items[^1] is { IsOwn: true, IsFolder: true, Name: "共有", Path: @"Q:\図面\共有", Icon: null });
        FavoriteItem dir = second.Items[^1];
        settings.Save();
        Check("folder survives restart, files have no flag", UserSettings.Load(path).Favorites.Find(dir.Id) is { IsFolder: true } && File.ReadAllText(path).Split("isFolder").Length == 2
            && state.FindFavorite(dir) is { IsFolder: true });
        dialog = new FavoriteDialog(state, dir, second.Id);
        // File chưa tool nào dùng, và đổi tên để không trùng
        dialog.SetFile(Path.Combine(Environment.SystemDirectory, "notepad.exe"));
        Part<TextBox>(dialog, "NameBox").Text = "Sổ tay";
        Check("folder can become a file with the icon of the file", dialog.Save() && fav.Find(dir.Id) is { IsFolder: false, Icon: not null });
        settings.Save();
        dialog = new FavoriteDialog(state, fav.Find(dir.Id), second.Id);
        dialog.SetFolder(@"C:\");
        Check("file can become a folder", dialog.Save() && fav.Find(dir.Id) is { IsFolder: true, Path: @"C:\", Icon: null });
        fav.Remove(dir.Id);
        settings.Save();

        // Sửa tên của tool đã có icon: không tạo lại icon
        string? kept = fav.Find(own.Id)!.Icon;
        dialog = new FavoriteDialog(state, fav.Find(own.Id), second.Id);
        Check("saving without changes keeps the icon", dialog.Save() && fav.Find(own.Id)!.Icon == kept);

        UserSettings again = UserSettings.Load(path);
        Check("groups and own tools survive restart",
            string.Join("|", again.Favorites.Groups.Select(g => g.Name + ":" + string.Join(",", g.Items.Select(i => i.Name ?? i.Id)))) == "Chung:t9,gone,t1|図面:Bảng ký tự,chạy thử"
            && again.Favorites.Find(own.Id) is { IconSource: "file", Path: not null } && !File.ReadAllText(path).Contains("\"favorites\""));

        dialog = new FavoriteDialog(state, fav.Find("t9"), first.Id);
        Check("company tool: only the group can change", !Part<TextBox>(dialog, "NameBox").IsEnabled && Part<Panel>(dialog, "IconForm").Visibility == Visibility.Collapsed
            && Part<TextBox>(dialog, "NameBox").Text.Length > 0);
        var locked = (System.Windows.Media.Brush)dialog.FindResource("LockedBack");
        Check("company tool: file and name are gray", Part<TextBox>(dialog, "FileBox") is { IsEnabled: false, Text.Length: > 0 } file && file.Background == locked
            && Part<TextBox>(dialog, "NameBox").Background == locked && Part<ComboBox>(dialog, "GroupBox").IsEnabled);
        Save(dialog, Path.Combine(output, "lockeddialog.png"));
        Part<ComboBox>(dialog, "GroupBox").SelectedValue = second.Id;
        Check("tool moves to another group once", dialog.Save() && second.Items.Count == 3 && first.Items.Count == 2 && !fav.Find("t9")!.IsOwn);
        fav.Put(fav.Find("t9")!, first.Id);

        // Trang Cá nhân: bấm thật các nút không mở hộp thoại. Nhóm đầu đang là gone, t1, t9
        fav.Swap("gone", "t1");
        var window = new SettingsWindow(state, _ => true);
        var page = (PersonalPage)window.CurrentPage!;
        string Shown() => string.Join(",", Part<ItemsControl>(page, "ToolList").Items.Cast<AdminRow>().Select(r => r.Id));
        Check("page hides pins that left the catalog", first.Items.Count == 3 && Shown() == "t1,t9");
        Save(window, Path.Combine(output, "personal.png"));
        Click(page, b => (string?)b.Content == "↓" && b.DataContext is AdminRow { Id: "t1" });
        Check("moving skips the hidden pin", Shown() == "t9,t1" && fav.Find("gone") is not null);
        Part<Button>(page, "GroupDownButton").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Check("group moves and stays selected", fav.Groups[1] == first && (string)Part<ListBox>(page, "GroupList").SelectedValue == first.Id && !Part<Button>(page, "GroupDownButton").IsEnabled);
        page.SelectGroup(second.Id);
        Save(window, Path.Combine(output, "personal2.png"));

        settings.DefaultTabId = LauncherView.FavoritesTabId;
        var launcher = new LauncherWindow(state);
        LauncherView View() => (LauncherView)launcher.DataContext;
        Check("star tab shows groups with titles", string.Join("|", View().Groups.Select(g => g.Title + g.Tools.Count)) == "図面2|Chung2");
        Check("own tools can be edited by staff, not unpinned",
            View().Tools.First() is { IsOwn: true, EditVisibility: Visibility.Visible, PinVisibility: Visibility.Collapsed }
            && View().Tools.Last() is { IsOwn: false, EditVisibility: Visibility.Collapsed });
        Save(launcher, Path.Combine(output, "groups.png"));
        fav.SaveGroup(null, "Trống");
        state.NotifyChanged();
        Check("empty group is not shown", View().Groups.Count == 2);

        fav.DeleteGroup(second.Id);
        settings.Save();
        state.NotifyChanged();
        Check("deleting a group removes its icons, not the files", File.Exists(bat) && File.Exists(png) && Directory.GetFiles(settings.IconFolder).Length == 0);
        Check("single shown group has no title", View().Groups.Single().Title is null);
        foreach (FavoriteGroup g in fav.Groups.ToArray()) fav.DeleteGroup(g.Id);
        Check("last group cannot be deleted", fav.Groups.Count == 1);

        File.WriteAllText(path, """
            {"favoriteGroups":[null,{"name":" ","tools":[null,{"id":"a"},{"id":"a"},{"id":"b","name":"x","path":"D:\\x.exe"},
            {"id":"c","name":"y","path":"C:\\y.exe","icon":"sub\\user.json"}]}]}
            """);
        fav = UserSettings.Load(path).Favorites;
        Check("bad favorites are skipped, icon cannot point elsewhere",
            string.Join(",", fav.Items.Select(i => i.Id)) == "a,c" && fav.Find("c")!.Icon is null && fav.Groups.Single().Name == "Chung");
        window.Close();
    }
}
