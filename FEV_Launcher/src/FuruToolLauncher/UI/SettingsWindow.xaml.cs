using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

public enum SettingsPage { Personal, Appearance, Tools, Tabs, System, About }

/// <summary>Trang có nội dung phụ thuộc vào danh mục, bản nháp hoặc thiết lập.</summary>
public interface IRefreshable
{
    void Refresh();
}

/// <summary>Cửa sổ Thiết lập: danh sách trang bên trái, thanh bản nháp ở dưới khi đã đăng nhập admin.</summary>
public partial class SettingsWindow : Window
{
    private sealed record NavItem(SettingsPage Page, string Name);

    private readonly LauncherState _state;
    private readonly Func<Hotkey, bool> _registerHotkey;

    /// <param name="registerHotkey">Đổi phím tắt đang dùng; trả về false và giữ phím cũ nếu phím mới đã bị chiếm.</param>
    public SettingsWindow(LauncherState state, Func<Hotkey, bool> registerHotkey)
    {
        _state = state;
        _registerHotkey = registerHotkey;
        InitializeComponent();
        WindowLook.Apply(this);
        // Đủ cao để hiện hết trang Giao diện; màn hình thấp hơn thì vừa màn hình và cuộn
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        BuildNav(SettingsPage.Personal);
        UpdateFooter();
        _state.Changed += OnStateChanged;
        _state.SessionChanged += OnSessionChanged;
    }

    public UserControl? CurrentPage => PageHost.Content as UserControl;

    public void Navigate(SettingsPage page) => Nav.SelectedValue = page;

    public void EditTool(string id)
    {
        Navigate(SettingsPage.Tools);
        (CurrentPage as ToolsPage)?.Edit(id);
    }

    public void DeleteTool(string id)
    {
        Navigate(SettingsPage.Tools);
        (CurrentPage as ToolsPage)?.Delete(id);
    }

    /// <summary>Đang chờ người dùng nhấn phím tắt mới.</summary>
    public bool IsCapturingHotkey => IsActive && CurrentPage is PersonalPage { IsCapturing: true };

    public void OnCurrentHotkeyPressed() => (CurrentPage as PersonalPage)?.OnCurrentHotkeyPressed();

    private void BuildNav(SettingsPage selected)
    {
        NavItem[] items =
        [
            new(SettingsPage.Personal, "Cá nhân"),
            new(SettingsPage.Appearance, "Giao diện"),
            .. _state.IsAdmin
                ? new NavItem[] { new(SettingsPage.Tools, "Tool"), new(SettingsPage.Tabs, "Tab"), new(SettingsPage.System, "Hệ thống") }
                : [],
            new(SettingsPage.About, "Giới thiệu"),
        ];
        // Bỏ chọn trước, để trang được dựng lại cả khi vẫn ở trang cũ
        Nav.SelectedIndex = -1;
        Nav.ItemsSource = items;
        Nav.SelectedValue = selected;
        LogoutButton.Visibility = Footer.Visibility = _state.IsAdmin ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnNavigate(object sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedValue is not SettingsPage page) return;
        PageHost.Content = page switch
        {
            SettingsPage.Appearance => new AppearancePage(_state),
            SettingsPage.Tools => new ToolsPage(_state),
            SettingsPage.Tabs => new TabsPage(_state),
            SettingsPage.System => new SystemPage(_state),
            SettingsPage.About => new AboutPage(_state),
            _ => new PersonalPage(_state, _registerHotkey),
        };
    }

    private void OnSessionChanged()
    {
        BuildNav(_state.IsAdmin ? SettingsPage.Tools : SettingsPage.About);
        UpdateFooter();
    }

    private void OnStateChanged()
    {
        UpdateFooter();
        (PageHost.Content as IRefreshable)?.Refresh();
    }

    private void UpdateFooter()
    {
        if (_state.Session is not { } session) return;
        int count = session.Changes().Count;
        DraftText.Text = _state.SaveFailed ? "Không lưu được bản nháp. Hãy kiểm tra dung lượng ổ đĩa."
            : count == 0 ? "Chưa có thay đổi"
            : $"Bản nháp có {count} thay đổi chưa phát hành";
        PublishButton.IsEnabled = DiscardButton.IsEnabled = count > 0;
    }

    private void OnLogout(object sender, RoutedEventArgs e) => _state.Logout();

    private async void OnDiscard(object sender, RoutedEventArgs e)
    {
        if (_state.Session is not { } session) return;
        _state.FlushSave();
        if (!ConfirmDialog.Ask(this, "Bỏ bản nháp?", "Mọi thay đổi chưa phát hành sẽ mất.", "Bỏ nháp", danger: true)) return;
        IsEnabled = false;
        await Dialogs.RunAsync(this, () => Task.Run(session.Discard));
        IsEnabled = true;
        _state.NotifyChanged();
    }

    private void OnPublish(object sender, RoutedEventArgs e)
    {
        if (_state.Session is not { } session) return;
        _state.FlushSave();
        string body = "Nhân viên sẽ nhận các thay đổi sau:\n\n" + string.Join("\n", session.Changes().Select(c => "•  " + c));
        string[] deletes = [.. session.Deletes.Where(d => !session.IsUsed(d)).Select(d => (d.IsFolder ? "Thư mục " : "File ") + d.Path)];
        if (deletes.Length > 0) body += "\n\nSẽ xóa ở thư mục nguồn (có giữ bản sao trên máy này):\n" + string.Join("\n", deletes.Select(d => "•  " + d));
        body += $"\n\nThư mục nguồn: {session.SourceFolder}";
        if (!ConfirmDialog.Ask(this, "Phát hành cho toàn công ty?", body, "Phát hành")) return;
        new PublishDialog(session) { Owner = this }.ShowDialog();
        _state.Store.Refresh();
        _state.NotifyChanged();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape) return;
        e.Handled = true;
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _state.Changed -= OnStateChanged;
        _state.SessionChanged -= OnSessionChanged;
        _state.FlushSave();
        base.OnClosed(e);
    }
}

/// <summary>Chạy thao tác và hiện lỗi nếu có.</summary>
public static class Dialogs
{
    public static void ShowError(DependencyObject owner, string message)
    {
        if (Window.GetWindow(owner) is { } window) ConfirmDialog.ShowMessage(window, "Có lỗi", message);
    }

    private static bool IsExpected(Exception ex) => ex is UserException or IOException or UnauthorizedAccessException;

    public static bool Run(DependencyObject owner, Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            ShowError(owner, ex.Message);
            return false;
        }
    }

    public static async Task<bool> RunAsync(DependencyObject owner, Func<Task> action)
    {
        try
        {
            await action();
            return true;
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            ShowError(owner, ex.Message);
            return false;
        }
    }
}
