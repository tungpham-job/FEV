using System.Windows;
using System.Windows.Controls;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>Trang quản lý tab. Mọi thay đổi chỉ nằm trong bản nháp.</summary>
public partial class TabsPage : UserControl, IRefreshable
{
    private readonly LauncherState _state;

    public TabsPage(LauncherState state)
    {
        _state = state;
        InitializeComponent();
        Refresh();
    }

    public void Refresh()
    {
        if (_state.Session is not { } session) return;
        IReadOnlyList<TabDoc> tabs = session.Tabs;
        List.ItemsSource = tabs.Select((t, i) => new AdminRow(t.Id!, t.Name ?? "", $"{session.Tools.Count(x => x.TabId == t.Id)} tool", null,
            i > 0, i < tabs.Count - 1, session.CanDeleteTab(t.Id!))).ToArray();
    }

    private static AdminRow RowOf(object sender) => (AdminRow)((FrameworkElement)sender).DataContext;

    private void Apply(Action<AdminSession> action)
    {
        if (_state.Session is not { } session) return;
        _state.FlushSave();
        if (Dialogs.Run(this, () => action(session))) _state.NotifyChanged();
    }

    private void OnAdd(object sender, RoutedEventArgs e) => EditName(null, "");
    private void OnRename(object sender, RoutedEventArgs e) => EditName(RowOf(sender).Id, RowOf(sender).Name);
    private void OnUp(object sender, RoutedEventArgs e) => Apply(s => s.MoveTab(RowOf(sender).Id, -1));
    private void OnDown(object sender, RoutedEventArgs e) => Apply(s => s.MoveTab(RowOf(sender).Id, 1));
    private void OnDelete(object sender, RoutedEventArgs e) => Apply(s => s.DeleteTab(RowOf(sender).Id));

    private void EditName(string? id, string name)
    {
        if (_state.Session is not { } session) return;
        _state.FlushSave();
        if (ConfirmDialog.EditTabName(Window.GetWindow(this)!, id is null ? "Thêm tab" : "Đổi tên tab", name, n => session.SaveTab(id, n)))
            _state.NotifyChanged();
    }
}
