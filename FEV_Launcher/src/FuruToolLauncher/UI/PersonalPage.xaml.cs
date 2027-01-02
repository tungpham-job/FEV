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
    // Tên màu trong Theme.cs
    private const string Normal = "Muted", Error = "Bad", Success = "Good";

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
        RowDrag.Attach(ToolList, MoveTo);
        RowDrag.Attach(GroupList, MoveGroupTo);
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

        AddGroupButton.Visibility = ClearKeysButton.Visibility = _state.IsAdmin ? Visibility.Collapsed : Visibility.Visible;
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
        GroupList.ItemsSource = groups.Select(g => new TabRow(g.Id, g.Name, Visible(g).Length)
        {
            CanMove = groups.Count > 1,
            CanEdit = true,
            CanDelete = groups.Count > 1,
            DeleteTip = groups.Count > 1 ? "Xóa" : "Phải còn ít nhất một nhóm",
        }).ToArray();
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
        CatalogTool[] tools = Visible(groups.First(g => g.Id == _groupId));
        IReadOnlyList<string> icons = _state.IconFolders;
        ToolList.ItemsSource = tools.Select((t, i) => new AdminRow(t.Id, t.Name, Describe(t), ToolIcon.Create(t, icons), i > 0, i < tools.Length - 1)).ToArray();
        EmptyText.Text = tools.Length == 0 ? "Nhóm này chưa có tool. Bấm ＋ Thêm tool, hoặc bấm phải vào một tool trên launcher để ghim." : "";
    }

    /// <summary>Tool công ty đã bị admin xóa thì không hiện, giống như trên launcher.</summary>
    private CatalogTool[] Visible(FavoriteGroup group) => [.. group.Items.Select(_state.FindFavorite).OfType<CatalogTool>()];

    /// <summary>Dòng phụ dưới tên: phím tắt riêng nếu có, rồi nguồn của tool.</summary>
    private string Describe(CatalogTool tool) => (_state.ToolKeyOf(tool.Id) is { } key ? $"{key}  ·  " : "") + (Favorites.Find(tool.Id) is { IsOwn: false }
        ? $"Tool công ty ({_state.Catalog?.Tabs.FirstOrDefault(t => t.Id == tool.TabId)?.Name})"
        : tool.IsFolder || WorkCopy.IsOutside(tool.FullPath) || File.Exists(tool.FullPath) ? tool.FullPath : "Không tìm thấy: " + tool.FullPath);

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
        SaveMessage.SetResourceReference(TextBlock.ForegroundProperty, saved ? Normal : Error);
    }

    private void ShowHotkeyMessage(string text, string color)
    {
        HotkeyMessage.Text = text;
        HotkeyMessage.SetResourceReference(TextBlock.ForegroundProperty, color);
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

    /// <summary>Nút Sửa, Xóa trong dòng đang chọn.</summary>
    private void OnGroupButton(object sender, RoutedEventArgs e)
    {
        switch ((e.OriginalSource as FrameworkElement)?.Tag)
        {
            case "Edit": EditGroup(_groupId, SelectedGroup.Name); break;
            case "Delete": DeleteGroup(); break;
        }
    }

    private FavoriteGroup SelectedGroup => Favorites.Groups.First(g => g.Id == _groupId);

    private void EditGroup(string? id, string name)
    {
        if (ConfirmDialog.EditName(Window.GetWindow(this)!, id is null ? "Thêm nhóm" : "Sửa nhóm", "Tên nhóm", Favorites.MaxGroupName, "Lưu", name,
            n => _groupId = Favorites.SaveGroup(id, n).Id)) SaveFavorites();
    }

    /// <summary>Đưa nhóm đến chỗ của nhóm khác, khi kéo thả.</summary>
    public void MoveGroupTo(string id, string targetId)
    {
        List<string> ids = [.. Favorites.Groups.Select(g => g.Id)];
        int from = ids.IndexOf(id), to = ids.IndexOf(targetId);
        if (from < 0 || to < 0 || from == to) return;
        for (int i = from; i != to; i += Math.Sign(to - from)) Favorites.MoveGroup(id, Math.Sign(to - from));
        _groupId = id;
        SaveFavorites();
    }

    private void DeleteGroup()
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

    private void OnAdd(object sender, RoutedEventArgs e) => Add();

    public void Add()
    {
        if (_state.Session is { } session) AddToDefaultGroup(session);
        else ShowDialog(null);
    }

    private void OnEdit(object sender, RoutedEventArgs e) => Edit(IdOf(sender));
    private void OnDelete(object sender, RoutedEventArgs e) => Delete(IdOf(sender));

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

    /// <summary>Đưa tool đến chỗ của tool khác trong cùng nhóm, khi kéo thả.</summary>
    public void MoveTo(string id, string targetId)
    {
        List<string> ids = [.. ToolList.Items.Cast<AdminRow>().Select(r => r.Id)];
        int from = ids.IndexOf(id), to = ids.IndexOf(targetId);
        if (from < 0 || to < 0 || from == to) return;
        int step = Math.Sign(to - from);
        if (_state.Session is { } session)
        {
            ApplyToDraft(() =>
            {
                for (int i = from; i != to; i += step) session.MoveInDefaultGroup(id, step);
            });
            return;
        }
        // Đổi chỗ lần lượt với các tool đang thấy, bỏ qua tool đã bị admin xóa
        for (int i = from; i != to; i += step) Favorites.Swap(id, ids[i + step]);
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
