using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>
/// Trang Cá nhân. Nhân viên chỉnh các nhóm yêu thích của mình, có hiệu lực và được lưu ngay.
/// Admin chỉ thấy và chỉnh nhóm mặc định, nằm trong bản nháp cho đến khi phát hành.
/// </summary>
public partial class PersonalPage : UserControl, IRefreshable
{
    private const string HotkeyHint = "Bấm vào ô rồi nhấn tổ hợp phím mới, ví dụ Ctrl+Alt+L.";
    private static readonly Brush Normal = ColorMath.Frozen(ColorMath.Parse("#5D6873"));
    private static readonly Brush Error = ColorMath.Frozen(ColorMath.Parse("#B3261E"));
    private static readonly Brush Success = ColorMath.Frozen(ColorMath.Parse("#1E7B34"));

    private readonly LauncherState _state;
    private readonly Func<Hotkey, bool> _registerHotkey;
    private string _groupId;
    private bool _loading;

    public PersonalPage(LauncherState state, Func<Hotkey, bool> registerHotkey)
    {
        _state = state;
        _registerHotkey = registerHotkey;
        _groupId = state.Settings.Favorites.Groups[0].Id;
        InitializeComponent();
        HotkeyBox.Text = Settings.Hotkey.ToString();
        ShowHotkeyMessage(HotkeyHint, Normal);
        Refresh();
    }

    private UserSettings Settings => _state.Settings;
    private Favorites Favorites => _state.Settings.Favorites;

    public void Refresh()
    {
        Catalog? catalog = _state.Catalog;
        CatalogTab[] tabs = [new(LauncherView.FavoritesTabId, "★ Yêu thích"), .. catalog?.Tabs ?? []];
        _loading = true;
        TabBox.ItemsSource = tabs;
        // Tab đã chọn có thể đã bị admin xóa; khi đó launcher mở tab đầu tiên của danh mục
        TabBox.SelectedValue = tabs.Any(t => t.Id == Settings.DefaultTabId) ? Settings.DefaultTabId : catalog?.Tabs[0].Id;
        TabBox.IsEnabled = catalog is not null;

        GroupButtons.Visibility = TransferButtons.Visibility = ClearKeysButton.Visibility = _state.IsAdmin ? Visibility.Collapsed : Visibility.Visible;
        ClearKeysButton.IsEnabled = Settings.ToolKeys.Keys.Any(id => _state.ToolKeyOf(id) is not null);
        DefaultGroupHint.Visibility = _state.IsAdmin ? Visibility.Visible : Visibility.Collapsed;
        if (_state.Session is { } session)
        {
            ShowDefaultGroup(session);
            _loading = false;
            return;
        }

        IReadOnlyList<FavoriteGroup> groups = Favorites.Groups;
        if (groups.All(g => g.Id != _groupId)) _groupId = groups[0].Id;
        GroupList.ItemsSource = groups.Select(g => new TabRow(g.Id, g.Name, Visible(g).Length)).ToArray();
        GroupList.SelectedValue = _groupId;
        _loading = false;
        ShowGroup(groups);
    }

    private void ShowDefaultGroup(AdminSession session)
    {
        IReadOnlyList<ToolDoc> tools = session.DefaultTools;
        GroupList.ItemsSource = new[] { new TabRow(Catalog.FavoritesTabId, "Mặc định", tools.Count) };
        GroupList.SelectedIndex = 0;
        ToolList.ItemsSource = ToolsPage.CreateRows(_state, tools, t => t.TabId == Catalog.FavoritesTabId
            ? t.Path ?? "" : $"Tool công ty ({session.Tabs.FirstOrDefault(tab => tab.Id == t.TabId)?.Name ?? "không thuộc tab nào"})");
        EmptyText.Text = tools.Count == 0 ? "Nhóm mặc định chưa có tool nên không hiện trên launcher. Bấm ＋ Thêm tool." : "";
    }

    private void ShowGroup(IReadOnlyList<FavoriteGroup> groups)
    {
        int index = groups.ToList().FindIndex(g => g.Id == _groupId);
        GroupUpButton.IsEnabled = index > 0;
        GroupDownButton.IsEnabled = index < groups.Count - 1;
        GroupDeleteButton.IsEnabled = groups.Count > 1;

        CatalogTool[] tools = Visible(groups[index]);
        IReadOnlyList<string> icons = _state.IconFolders;
        ToolList.ItemsSource = tools.Select((t, i) => new AdminRow(t.Id, t.Name, Describe(t), ToolIcon.Create(t, icons), i > 0, i < tools.Length - 1)).ToArray();
        EmptyText.Text = tools.Length == 0 ? "Nhóm này chưa có tool. Bấm ＋ Thêm tool, hoặc bấm phải vào một tool trên launcher để ghim." : "";
    }

    /// <summary>Tool công ty đã bị admin xóa thì không hiện, giống như trên launcher.</summary>
    private CatalogTool[] Visible(FavoriteGroup group) => [.. group.Items.Select(_state.FindFavorite).OfType<CatalogTool>()];

    /// <summary>Dòng phụ dưới tên: phím tắt riêng nếu có, rồi nguồn của tool.</summary>
    private string Describe(CatalogTool tool) => (_state.ToolKeyOf(tool.Id) is { } key ? $"{key}  ·  " : "") + (Favorites.Find(tool.Id) is { IsOwn: false }
        ? $"Tool công ty ({_state.Catalog?.Tabs.FirstOrDefault(t => t.Id == tool.TabId)?.Name})"
        : tool.IsFolder || File.Exists(tool.FullPath) ? tool.FullPath : "Không tìm thấy: " + tool.FullPath);

    public bool IsCapturing => HotkeyBox.IsKeyboardFocused;

    /// <summary>Windows chuyển phím tắt đang dùng thẳng cho launcher, nên ô nhập không tự nhận được phím này.</summary>
    public void OnCurrentHotkeyPressed() => ShowHotkeyMessage($"Bạn đang dùng phím tắt {Settings.Hotkey}.", Normal);

    public void ApplyHotkey(ModifierKeys modifiers, Key key)
    {
        if (!Hotkey.TryCreate(modifiers, key, out Hotkey? hotkey, out string? error))
        {
            ShowHotkeyMessage($"{error} Vẫn giữ {Settings.Hotkey}.", Error);
            return;
        }
        if (Settings.ToolOfKey(hotkey) is { } toolId && _state.ToolKeyOf(toolId) is not null)
        {
            ShowHotkeyMessage($"{hotkey} đang dùng cho tool {_state.FindTool(toolId)?.Name ?? toolId}. Vẫn giữ {Settings.Hotkey}.", Error);
            return;
        }
        if (!_registerHotkey(hotkey))
        {
            ShowHotkeyMessage($"{hotkey} bị trùng với phím tắt của Windows hoặc ứng dụng khác đang chạy. Vẫn giữ {Settings.Hotkey}.", Error);
            return;
        }
        Settings.Hotkey = hotkey;
        HotkeyBox.Text = hotkey.ToString();
        ShowHotkeyMessage($"Đổi thành công. Phím tắt mới là {hotkey}.", Success);
        Save();
    }

    private void OnHotkeyKeyDown(object sender, KeyEventArgs e)
    {
        Key key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            _ => e.Key,
        };
        ModifierKeys modifiers = Keyboard.Modifiers;
        // Keyboard.Modifiers không tính phím Windows
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) modifiers |= ModifierKeys.Windows;

        // Vẫn dùng Tab để sang ô khác, Alt+F4 và Esc để đóng cửa sổ
        if (key == Key.Tab || (key == Key.F4 && modifiers == ModifierKeys.Alt) || (key == Key.Escape && modifiers == ModifierKeys.None)) return;
        e.Handled = true;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        ApplyHotkey(modifiers, key);
    }

    private void OnTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || TabBox.SelectedValue is not string id) return;
        Settings.DefaultTabId = id;
        Save();
    }

    private void Save()
    {
        bool saved = Settings.Save();
        SaveMessage.Text = saved
            ? "Đã lưu. Thiết lập chỉ áp dụng cho tài khoản Windows của bạn."
            : "Không lưu được thiết lập. Thay đổi chỉ có hiệu lực đến khi thoát launcher.";
        SaveMessage.Foreground = saved ? Normal : Error;
    }

    private void ShowHotkeyMessage(string text, Brush color)
    {
        HotkeyMessage.Text = text;
        HotkeyMessage.Foreground = color;
    }

    /// <summary>Lưu rồi cập nhật cả launcher và trang này. Tool vừa bị gỡ khỏi tab ★ thì mất luôn phím tắt riêng.</summary>
    private void SaveFavorites()
    {
        _state.PruneToolKeys();
        Save();
        _state.NotifyChanged();
    }

    #region Phím tắt riêng, xuất nhập

    private void OnClearKeys(object sender, RoutedEventArgs e) => ClearKeys(ask: true);

    /// <summary>Xóa phím tắt riêng của mọi tool; tool vẫn còn trong tab ★.</summary>
    public void ClearKeys(bool ask)
    {
        string[] lines = [.. Settings.ToolKeys.Where(p => _state.ToolKeyOf(p.Key) is not null)
            .Select(p => $"•  {_state.FindTool(p.Key)?.Name ?? p.Key}: {p.Value}")];
        if (lines.Length == 0) return;
        if (ask && !ConfirmDialog.Ask(Window.GetWindow(this)!, "Xóa phím tắt?",
            $"Phím tắt riêng của {lines.Length} tool trong tab Yêu thích sẽ bị xóa. Các tool vẫn còn trong tab Yêu thích.\n\n{string.Join("\n", lines)}",
            "Xóa phím tắt", danger: true)) return;
        Settings.ToolKeys.Clear();
        SaveFavorites();
    }

    private static string Documents => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    private void OnExport(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Xuất thiết lập",
            FileName = SettingsTransfer.DefaultFileName(Environment.MachineName, DateTime.Now),
            Filter = "Thiết lập FURU Tool Launcher (*.json)|*.json",
            DefaultExt = ".json",
            InitialDirectory = Documents,
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) Export(dialog.FileName);
    }

    /// <summary>Ghi toàn bộ thiết lập ở trang Cá nhân và Giao diện ra file.</summary>
    public bool Export(string path)
    {
        // Thay đổi giao diện đang chờ ghi cũng phải có trong file
        _state.FlushSave();
        if (!Dialogs.Run(this, () => SettingsTransfer.ExportTo(Settings, path))) return false;
        SaveMessage.Text = $"Đã xuất thiết lập ra {path}";
        SaveMessage.Foreground = Normal;
        return true;
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Nhập thiết lập",
            Filter = "Thiết lập FURU Tool Launcher (*.json)|*.json",
            InitialDirectory = Documents,
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) Import(dialog.FileName, ask: true);
    }

    /// <summary>Thay toàn bộ thiết lập ở trang Cá nhân và Giao diện bằng nội dung của file. Trả về true nếu đã nhập.</summary>
    public bool Import(string path, bool ask)
    {
        Window owner = Window.GetWindow(this)!;
        ImportedSettings imported;
        try
        {
            imported = SettingsTransfer.ReadFile(Settings, path);
        }
        catch (UserException ex)
        {
            ConfirmDialog.ShowMessage(owner, "Không nhập được", $"{ex.Message} Thiết lập hiện tại chưa thay đổi.");
            return false;
        }
        UserSettings s = imported.Settings;
        string body = $"Toàn bộ thiết lập ở trang Cá nhân và Giao diện sẽ được thay bằng nội dung của file:\n{path}\n\n"
            + $"•  Phím tắt mở launcher: {s.Hotkey}\n"
            + $"•  Tab yêu thích: {s.Favorites.Groups.Count} nhóm, {s.Favorites.Items.Count()} tool\n"
            + $"•  Phím tắt riêng: {s.ToolKeys.Count} tool\n"
            + $"•  Giao diện: {(s.Appearance is null ? "mặc định của công ty" : "tự chỉnh")}";
        if (imported.MissingPaths.Count > 0) body += "\n\nChưa có trên máy này, vẫn được nhập:\n" + string.Join("\n", imported.MissingPaths);
        body += "\n\nThiết lập hiện tại được giữ lại trong một file sao lưu.";
        if (ask && !ConfirmDialog.Ask(owner, "Nhập thiết lập?", body, "Nhập")) return false;

        _state.FlushSave();
        Hotkey oldHotkey = Settings.Hotkey;
        (string backup, bool saved) result;
        try
        {
            result = SettingsTransfer.Apply(Settings, imported, Path.GetDirectoryName(Settings.IconFolder)!);
        }
        catch (UserException ex)
        {
            ConfirmDialog.ShowMessage(owner, "Không nhập được", ex.Message);
            return false;
        }
        string note = "";
        if (Settings.Hotkey != oldHotkey && !_registerHotkey(Settings.Hotkey))
        {
            note = $"\n\nPhím tắt {Settings.Hotkey} đang bị ứng dụng khác dùng nên vẫn giữ {oldHotkey}.";
            Settings.Hotkey = oldHotkey;
            result.saved = Settings.Save();
        }
        HotkeyBox.Text = Settings.Hotkey.ToString();
        ShowHotkeyMessage(HotkeyHint, Normal);
        _groupId = Favorites.Groups[0].Id;
        _state.NotifyChanged();
        if (!result.saved) note += "\n\nKhông lưu được thiết lập. Thay đổi chỉ có hiệu lực đến khi thoát launcher.";
        if (ask) ConfirmDialog.ShowMessage(owner, "Đã nhập thiết lập",
            $"Muốn quay lại thiết lập cũ, bấm Nhập… rồi chọn file sao lưu:\n{result.backup}{note}");
        return true;
    }

    #endregion

    #region Nhóm

    private void OnGroupSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && GroupList.SelectedValue is string id) SelectGroup(id);
    }

    public void SelectGroup(string id)
    {
        _groupId = id;
        Refresh();
        Scroll.ScrollToTop();
    }

    private void OnAddGroup(object sender, RoutedEventArgs e) => EditGroup(null, "");
    private void OnGroupEdit(object sender, RoutedEventArgs e) => EditGroup(_groupId, SelectedGroup.Name);
    private void OnGroupUp(object sender, RoutedEventArgs e) => MoveGroup(-1);
    private void OnGroupDown(object sender, RoutedEventArgs e) => MoveGroup(1);

    private FavoriteGroup SelectedGroup => Favorites.Groups.First(g => g.Id == _groupId);

    private void EditGroup(string? id, string name)
    {
        if (ConfirmDialog.EditName(Window.GetWindow(this)!, id is null ? "Thêm nhóm" : "Sửa nhóm", "Tên nhóm", Favorites.MaxGroupName, "Lưu", name,
            n => _groupId = Favorites.SaveGroup(id, n).Id)) SaveFavorites();
    }

    private void MoveGroup(int delta)
    {
        Favorites.MoveGroup(_groupId, delta);
        SaveFavorites();
    }

    private void OnGroupDelete(object sender, RoutedEventArgs e)
    {
        FavoriteGroup group = SelectedGroup;
        int count = Visible(group).Length;
        if (count > 0 && !ConfirmDialog.Ask(Window.GetWindow(this)!, "Xóa nhóm?",
            $"Nhóm {group.Name} và {count} tool trong nhóm sẽ bị gỡ khỏi yêu thích. File gốc trên máy không bị xóa.", "Xóa nhóm", danger: true)) return;
        // Chọn nhóm liền kề để không nhảy về đầu danh sách
        int index = Favorites.Groups.ToList().IndexOf(group);
        Favorites.DeleteGroup(group.Id);
        _groupId = Favorites.Groups[Math.Min(index, Favorites.Groups.Count - 1)].Id;
        SaveFavorites();
    }

    #endregion

    #region Tool

    private static string IdOf(object sender) => ((AdminRow)((FrameworkElement)sender).DataContext).Id;

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        if (_state.Session is { } session) AddToDefaultGroup(session);
        else ShowDialog(null);
    }

    private void OnEdit(object sender, RoutedEventArgs e) => Edit(IdOf(sender));
    private void OnDelete(object sender, RoutedEventArgs e) => Delete(IdOf(sender));
    private void OnUp(object sender, RoutedEventArgs e) => Move(IdOf(sender), -1);
    private void OnDown(object sender, RoutedEventArgs e) => Move(IdOf(sender), 1);

    /// <summary>Mở nhóm chứa tool, dùng khi bấm phải vào tool cá nhân trên launcher.</summary>
    public void ShowTool(string id)
    {
        if (Favorites.GroupOf(id) is { } group) SelectGroup(group.Id);
    }

    public void Edit(string id)
    {
        if (_state.Session is { } session)
        {
            if (session.FindTool(id) is { } tool) ShowToolDialog(tool);
            return;
        }
        if (Favorites.Find(id) is { } item) ShowDialog(item);
    }

    private void ShowDialog(FavoriteItem? item)
    {
        var dialog = new FavoriteDialog(_state, item, _groupId) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true) return;
        // Tool có thể vừa được đặt vào nhóm khác, nên chuyển theo để thấy kết quả
        _groupId = (string)dialog.GroupBox.SelectedValue;
        SaveFavorites();
    }

    private void Move(string id, int delta)
    {
        if (_state.Session is { } session)
        {
            ApplyToDraft(() => session.MoveInDefaultGroup(id, delta));
            return;
        }
        // Đổi chỗ với tool đang thấy bên cạnh, bỏ qua tool đã bị admin xóa
        CatalogTool[] tools = Visible(SelectedGroup);
        int target = Array.FindIndex(tools, t => t.Id == id) + delta;
        if (target < 0 || target >= tools.Length) return;
        Favorites.Swap(id, tools[target].Id);
        SaveFavorites();
    }

    public void Delete(string id)
    {
        if (_state.Session is { } session)
        {
            DeleteFromDefaultGroup(session, id);
            return;
        }
        if (Favorites.Find(id) is not { } item || _state.FindFavorite(item) is not { } tool) return;
        string note = item.IsFolder ? "Thư mục gốc không bị xóa." : item.IsOwn ? "File gốc trên máy không bị xóa." : "Tool vẫn còn ở tab của công ty.";
        if (!ConfirmDialog.Ask(Window.GetWindow(this)!, ConfirmDialog.DeleteTitle(tool.IsFolder), $"{tool.Name} sẽ bị gỡ khỏi yêu thích. {note}", "Xóa", danger: true)) return;
        Favorites.Remove(id);
        SaveFavorites();
    }

    #endregion

    #region Nhóm mặc định, chỉ khi đăng nhập admin

    private void ApplyToDraft(Action action)
    {
        _state.FlushSave();
        if (Dialogs.Run(this, action)) _state.NotifyChanged();
    }

    private void AddToDefaultGroup(AdminSession session)
    {
        var dialog = new DefaultGroupDialog(_state) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true) return;
        if (dialog.WantsNewFile) ShowToolDialog(null);
        else ApplyToDraft(() => session.AddToDefaultGroup(dialog.Selected));
    }

    private void ShowToolDialog(ToolDoc? tool)
    {
        _state.FlushSave();
        if (new ToolDialog(_state, tool, Catalog.FavoritesTabId) { Owner = Window.GetWindow(this) }.ShowDialog() == true) _state.NotifyChanged();
    }

    /// <summary>Tool công ty chỉ bị gỡ khỏi nhóm; tool chỉ có trong nhóm này thì bị xóa hẳn khỏi danh mục.</summary>
    private void DeleteFromDefaultGroup(AdminSession session, string id)
    {
        if (session.FindTool(id) is not { } tool) return;
        if (tool.TabId == Catalog.FavoritesTabId)
        {
            ToolsPage.Delete(this, _state, id);
            return;
        }
        string tab = session.Tabs.FirstOrDefault(t => t.Id == tool.TabId)?.Name is { } name ? $"Tool vẫn còn ở tab {name}." : "Tool vẫn còn trong danh mục.";
        if (ConfirmDialog.Ask(Window.GetWindow(this)!, ConfirmDialog.DeleteTitle(tool.IsFolder == true), $"{tool.Name} sẽ bị gỡ khỏi nhóm mặc định khi bạn phát hành. {tab}", "Xóa khỏi nháp", danger: true))
            ApplyToDraft(() => session.RemoveFromDefaultGroup(id));
    }

    #endregion
}
