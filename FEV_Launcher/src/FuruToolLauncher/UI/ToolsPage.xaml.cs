using System.IO;
using System.Windows;
using System.Windows.Controls;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>Một dòng trong danh sách tool. Path là dòng phụ bên dưới tên.</summary>
public sealed record AdminRow(string Id, string Name, string Path, FrameworkElement Icon, bool CanUp, bool CanDown) : IDragRow
{
    public bool CanMove => CanUp || CanDown;
    /// <summary>Chỉ một tool hoặc không đổi được thứ tự thì không có tay kéo, nhưng vẫn giữ chỗ cho thẳng hàng.</summary>
    public Visibility GripVisibility => CanMove ? Visibility.Visible : Visibility.Hidden;
    public string EditLabel => "Sửa: " + Name;
    public string DeleteLabel => "Xóa: " + Name;
}

/// <summary>Một tab hoặc nhóm ở cột trái, xem mẫu NavRow trong Styles.xaml.</summary>
public sealed record TabRow(string Id, string Name, int Count) : IDragRow
{
    public bool CanMove { get; init; }
    public bool CanEdit { get; init; }
    public bool CanDelete { get; init; }
    /// <summary>Chú thích của nút Xóa: nói lý do khi chưa xóa được.</summary>
    public string DeleteTip { get; init; } = "Xóa";
    public string EditLabel => "Sửa tên: " + Name;
    public string DeleteLabel => "Xóa: " + Name;
}

/// <summary>Trang quản lý tab (cột trái) và tool của tab đang chọn (cột phải). Mọi thay đổi chỉ nằm trong bản nháp.</summary>
public partial class ToolsPage : UserControl, IRefreshable
{
    /// <summary>Mục cho các tool trỏ đến tab không còn tồn tại; chỉ hiện khi có.</summary>
    private const string OrphanId = "";

    private readonly LauncherState _state;
    private string _tabId;
    private bool _loading;

    public ToolsPage(LauncherState state)
    {
        _state = state;
        _tabId = state.Session!.Tabs[0].Id!;
        InitializeComponent();
        RowDrag.Attach(ToolList, MoveTo);
        RowDrag.Attach(TabList, MoveTabTo);
        Refresh();
    }

    public void Refresh()
    {
        if (_state.Session is not { } session) return;
        IReadOnlyList<TabDoc> tabs = session.Tabs;
        List<TabRow> rows = [.. tabs.Select(t => new TabRow(t.Id!, t.Name ?? "", ToolsOf(session, t.Id!).Length)
        {
            CanMove = tabs.Count > 1,
            CanEdit = true,
            CanDelete = session.CanDeleteTab(t.Id!),
            DeleteTip = session.CanDeleteTab(t.Id!) ? "Xóa" : "Chỉ xóa được tab không còn tool",
        })];
        if (ToolsOf(session, OrphanId) is { Length: > 0 } orphans) rows.Add(new TabRow(OrphanId, "Không thuộc tab nào", orphans.Length));
        if (rows.All(r => r.Id != _tabId)) _tabId = rows[0].Id;

        _loading = true;
        TabList.ItemsSource = rows;
        TabList.SelectedValue = _tabId;
        _loading = false;
        ShowTab(session);
    }

    private static ToolDoc[] ToolsOf(AdminSession session, string tabId) =>
        [.. session.Tools.Where(t => tabId == OrphanId ? t.TabId != Catalog.FavoritesTabId && session.Tabs.All(tab => tab.Id != t.TabId) : t.TabId == tabId)];

    private void ShowTab(AdminSession session)
    {
        int index = session.Tabs.ToList().FindIndex(t => t.Id == _tabId);
        ToolDoc[] tools = ToolsOf(session, _tabId);
        ToolList.ItemsSource = CreateRows(_state, tools, t => t.Path ?? "", canMove: index >= 0);
        EmptyText.Text = index < 0 ? "Nhân viên không thấy các tool này. Bấm Sửa để chọn tab cho tool." : tools.Length == 0 ? "Tab này chưa có tool." : "";
    }

    /// <param name="describe">Dòng phụ bên dưới tên tool.</param>
    internal static AdminRow[] CreateRows(LauncherState state, IReadOnlyList<ToolDoc> tools, Func<ToolDoc, string> describe, bool canMove = true)
    {
        Dictionary<string, CatalogTool> valid = state.Catalog!.Tools.ToDictionary(t => t.Id);
        IReadOnlyList<string> icons = state.IconFolders;
        return [.. tools.Select((t, i) => new AdminRow(t.Id!, t.Name ?? "", describe(t),
            valid.TryGetValue(t.Id!, out CatalogTool? tool) ? ToolIcon.Create(tool, icons) : ToolIcon.CreateBuiltin(IconLibrary.Get(null), null),
            canMove && i > 0, canMove && i < tools.Count - 1))];
    }

    #region Tab

    private void OnTabSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && TabList.SelectedValue is string id) SelectTab(id);
    }

    public void SelectTab(string id)
    {
        _tabId = id;
        Refresh();
        Scroll.ScrollToTop();
    }

    private void OnAddTab(object sender, RoutedEventArgs e)
    {
        if (EditTabName(null, "") && _state.Session is { } session) SelectTab(session.Tabs[^1].Id!);
    }

    /// <summary>Nút Sửa, Xóa trong dòng đang chọn.</summary>
    private void OnTabButton(object sender, RoutedEventArgs e)
    {
        switch ((e.OriginalSource as FrameworkElement)?.Tag)
        {
            case "Edit": EditTabName(_tabId, ((TabRow)TabList.SelectedItem).Name); break;
            case "Delete": DeleteTab(); break;
        }
    }

    /// <summary>Đưa tab đến chỗ của tab khác, khi kéo thả.</summary>
    public void MoveTabTo(string id, string targetId) => ApplyToTab(s =>
    {
        List<string> ids = [.. s.Tabs.Select(t => t.Id!)];
        int from = ids.IndexOf(id), to = ids.IndexOf(targetId);
        if (from < 0 || to < 0) return;
        for (int i = from; i != to; i += Math.Sign(to - from)) s.MoveTab(id, Math.Sign(to - from));
        _tabId = id;
    });

    private void DeleteTab() => ApplyToTab(s =>
    {
        string deleted = _tabId;
        // Chọn tab liền kề để không nhảy về đầu danh sách
        int index = s.Tabs.ToList().FindIndex(t => t.Id == deleted);
        s.DeleteTab(deleted);
        _tabId = s.Tabs[Math.Min(index, s.Tabs.Count - 1)].Id!;
    });

    private void ApplyToTab(Action<AdminSession> action)
    {
        if (_state.Session is not { } session) return;
        _state.FlushSave();
        if (Dialogs.Run(this, () => action(session))) _state.NotifyChanged();
    }

    private bool EditTabName(string? id, string name)
    {
        if (_state.Session is not { } session) return false;
        _state.FlushSave();
        if (!ConfirmDialog.EditName(Window.GetWindow(this)!, id is null ? "Thêm tab" : "Sửa tab", "Tên tab", 20, "Lưu vào nháp", name, n => session.SaveTab(id, n))) return false;
        _state.NotifyChanged();
        return true;
    }

    #endregion

    #region Tool

    private static string IdOf(object sender) => ((AdminRow)((FrameworkElement)sender).DataContext).Id;

    private void OnAdd(object sender, RoutedEventArgs e) => ShowDialog(null);
    private void OnEdit(object sender, RoutedEventArgs e) => Edit(IdOf(sender));
    private void OnDelete(object sender, RoutedEventArgs e) => Delete(IdOf(sender));

    /// <summary>Mở tab chứa tool, dùng khi admin bấm phải vào tool trên launcher.</summary>
    public void ShowTool(string id)
    {
        if (_state.Session is { } session && session.FindTool(id) is { } tool)
            SelectTab(session.Tabs.Any(t => t.Id == tool.TabId) ? tool.TabId! : OrphanId);
    }

    public void Edit(string id)
    {
        if (_state.Session?.FindTool(id) is { } tool) ShowDialog(tool);
    }

    private void ShowDialog(ToolDoc? tool)
    {
        if (_state.Session is not { } session) return;
        _state.FlushSave();
        if (new ToolDialog(_state, tool, _tabId) { Owner = Window.GetWindow(this) }.ShowDialog() != true) return;
        // Tool có thể vừa được đặt vào tab khác, nên chuyển theo để thấy kết quả
        _tabId = (tool is null ? session.Tools[^1] : session.FindTool(tool.Id!)!).TabId!;
        _state.NotifyChanged();
    }

    /// <summary>Đưa tool đến chỗ của tool khác trong cùng tab, khi kéo thả.</summary>
    public void MoveTo(string id, string targetId)
    {
        List<string> ids = [.. ToolList.Items.Cast<AdminRow>().Select(r => r.Id)];
        int delta = ids.IndexOf(targetId) - ids.IndexOf(id);
        if (delta == 0 || !ids.Contains(id) || !ids.Contains(targetId)) return;
        if (Dialogs.Run(this, () =>
        {
            for (int i = 0; i < Math.Abs(delta); i++) _state.Session?.MoveTool(id, Math.Sign(delta));
        })) _state.NotifyChanged();
    }

    public void Delete(string id) => Delete(this, _state, id);

    /// <summary>Hỏi rồi xóa hẳn tool khỏi bản nháp.</summary>
    internal static async void Delete(DependencyObject owner, LauncherState state, string id)
    {
        if (state.Session is not { } session || session.FindTool(id) is not { } tool) return;
        state.FlushSave();
        string body = $"{tool.Name} sẽ bị gỡ khỏi danh mục khi bạn phát hành.";
        string? option = null;
        if (session.DeleteTarget(tool) is { } target)
        {
            string size = target.IsFolder ? await Task.Run(() => Describe(Path.Combine(session.SourceFolder, target.Path))) : "";
            if (state.Session != session) return;
            option = target.IsFolder ? $"Xóa cả thư mục {target.Path}{size}" : $"Xóa cả file {target.Path}";
            body += "\n\nNếu xóa file ở thư mục nguồn, file trên máy nhân viên cũng bị xóa ở lần đồng bộ tiếp theo. Một bản sao được giữ trên máy này.";
        }
        // Tool có sẵn từ trước có thể còn được dùng ngoài launcher, nên mặc định giữ file
        (bool ok, bool deleteFiles) = ConfirmDialog.AskWithOption(Window.GetWindow(owner)!, ConfirmDialog.DeleteTitle(tool.IsFolder == true), body, "Xóa khỏi nháp", option, tool.Managed == true);
        if (ok && Dialogs.Run(owner, () => session.DeleteTool(id, deleteFiles))) state.NotifyChanged();
    }

    private static string Describe(string folder)
    {
        try
        {
            return Directory.Exists(folder) ? $" ({Directory.EnumerateFiles(folder, "*", ToolImport.AllFiles).Count()} file)" : " (hiện không có ở nguồn)";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    #endregion
}
