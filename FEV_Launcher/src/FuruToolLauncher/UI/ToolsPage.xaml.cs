using System.IO;
using System.Windows;
using System.Windows.Controls;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>Một dòng trong danh sách tool hoặc tab. Path là dòng phụ bên dưới tên.</summary>
public sealed record AdminRow(string Id, string Name, string Path, FrameworkElement? Icon, bool CanUp, bool CanDown, bool CanDelete)
{
    public string UpLabel => "Đưa lên: " + Name;
    public string DownLabel => "Đưa xuống: " + Name;
    public string EditLabel => "Sửa: " + Name;
    public string DeleteLabel => "Xóa: " + Name;
}

public sealed record ToolGroup(string Title, IReadOnlyList<AdminRow> Rows)
{
    public Visibility EmptyVisibility => Rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>Trang quản lý tool. Mọi thay đổi chỉ nằm trong bản nháp.</summary>
public partial class ToolsPage : UserControl, IRefreshable
{
    private readonly LauncherState _state;

    public ToolsPage(LauncherState state)
    {
        _state = state;
        InitializeComponent();
        Refresh();
    }

    public void Refresh()
    {
        if (_state.Session is not { } session) return;
        Dictionary<string, CatalogTool> valid = _state.Catalog!.Tools.ToDictionary(t => t.Id);
        IReadOnlyList<string> icons = _state.IconFolders;

        ToolGroup Group(string title, ToolDoc[] tools) => new($"{title} ({tools.Length})",
            [.. tools.Select((t, i) => new AdminRow(t.Id!, t.Name ?? "", t.Path ?? "",
                valid.TryGetValue(t.Id!, out CatalogTool? tool) ? ToolIcon.Create(tool, icons) : ToolIcon.CreateBuiltin(IconLibrary.Get(null), null),
                i > 0, i < tools.Length - 1, true))]);

        List<ToolGroup> groups = [.. session.Tabs.Select(tab => Group(tab.Name ?? "", [.. session.Tools.Where(t => t.TabId == tab.Id)]))];
        ToolDoc[] orphans = [.. session.Tools.Where(t => session.Tabs.All(tab => tab.Id != t.TabId))];
        if (orphans.Length > 0) groups.Add(Group("Không thuộc tab nào, nhân viên không thấy", orphans));
        Groups.ItemsSource = groups;
    }

    private static string IdOf(object sender) => ((AdminRow)((FrameworkElement)sender).DataContext).Id;

    private void OnAdd(object sender, RoutedEventArgs e) => ShowDialog(null);
    private void OnEdit(object sender, RoutedEventArgs e) => Edit(IdOf(sender));
    private void OnDelete(object sender, RoutedEventArgs e) => Delete(IdOf(sender));
    private void OnUp(object sender, RoutedEventArgs e) => Move(IdOf(sender), -1);
    private void OnDown(object sender, RoutedEventArgs e) => Move(IdOf(sender), 1);

    public void Edit(string id)
    {
        if (_state.Session?.FindTool(id) is { } tool) ShowDialog(tool);
    }

    private void ShowDialog(ToolDoc? tool)
    {
        if (_state.Session is null) return;
        _state.FlushSave();
        if (new ToolDialog(_state, tool) { Owner = Window.GetWindow(this) }.ShowDialog() == true) _state.NotifyChanged();
    }

    private void Move(string id, int delta)
    {
        if (Dialogs.Run(this, () => _state.Session?.MoveTool(id, delta))) _state.NotifyChanged();
    }

    public async void Delete(string id)
    {
        if (_state.Session is not { } session || session.FindTool(id) is not { } tool) return;
        _state.FlushSave();
        string body = $"{tool.Name} sẽ bị gỡ khỏi danh mục khi bạn phát hành.";
        string? option = null;
        if (session.DeleteTarget(tool) is { } target)
        {
            string size = target.IsFolder ? await Task.Run(() => Describe(Path.Combine(session.SourceFolder, target.Path))) : "";
            if (_state.Session != session) return;
            option = target.IsFolder ? $"Xóa cả thư mục {target.Path}{size}" : $"Xóa cả file {target.Path}";
            body += "\n\nNếu xóa file ở thư mục nguồn, file trên máy nhân viên cũng bị xóa ở lần đồng bộ tiếp theo. Một bản sao được giữ trên máy này.";
        }
        // Tool có sẵn từ trước có thể còn được dùng ngoài launcher, nên mặc định giữ file
        (bool ok, bool deleteFiles) = ConfirmDialog.AskWithOption(Window.GetWindow(this)!, "Xóa tool?", body, "Xóa khỏi nháp", option, tool.Managed == true);
        if (ok && Dialogs.Run(this, () => session.DeleteTool(id, deleteFiles))) _state.NotifyChanged();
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
}
