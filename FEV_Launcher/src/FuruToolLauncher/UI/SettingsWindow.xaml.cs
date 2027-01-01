using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

public enum SettingsPage { Personal, Appearance, Tools, System, About }

/// <summary>Trang có nội dung phụ thuộc vào danh mục, bản nháp hoặc thiết lập.</summary>
public interface IRefreshable
{
    void Refresh();
}

/// <summary>Cửa sổ Thiết lập: danh sách trang bên trái, thanh bản nháp ở dưới khi đã đăng nhập admin.</summary>
public partial class SettingsWindow : Window
{
    private sealed record NavItem(SettingsPage Page, string Name, string Glyph)
    {
        /// <summary>Trình đọc màn hình dùng chuỗi này làm tên của mục.</summary>
        public override string ToString() => Name;
    }

    private readonly LauncherState _state;
    private readonly Func<Hotkey, bool> _registerHotkey;

    /// <param name="registerHotkey">Đổi phím tắt đang dùng; trả về false và giữ phím cũ nếu phím mới đã bị chiếm.</param>
    public SettingsWindow(LauncherState state, Func<Hotkey, bool> registerHotkey)
    {
        _state = state;
        _registerHotkey = registerHotkey;
        InitializeComponent();
        WindowLook.Apply(this);
        BuildNav(SettingsPage.Personal);
        // Chiều cao trong XAML vừa đủ hiện hết trang Giao diện khi chưa có thanh bản nháp;
        // màn hình thấp hơn thì cửa sổ vừa màn hình và trang sẽ cuộn
        Height = Math.Min(_state.IsAdmin ? Height + Footer.Height : Height, SystemParameters.WorkArea.Height);
        UpdateFooter();
        _state.Changed += OnStateChanged;
        _state.SessionChanged += OnSessionChanged;
    }

    /// <summary>Vừa cập nhật xong; nơi quản lý cửa sổ đóng và mở lại, rồi hiện thông báo này.</summary>
    public event Action<string>? ReopenRequested;

    public UserControl? CurrentPage => PageHost.Content as UserControl;

    public void Navigate(SettingsPage page) => Nav.SelectedValue = page;

    /// <summary>Mở từ bánh răng trên launcher thì vào trang Giới thiệu, kể cả khi cửa sổ đang mở sẵn ở trang khác.
    /// Đang có hộp thoại thì giữ nguyên trang, để không đổi trang bên dưới nó.</summary>
    public void OpenFromLauncher()
    {
        if (!ComponentDispatcher.IsThreadModal) Navigate(SettingsPage.About);
    }

    /// <summary>Mở hộp thêm tool riêng ở trang Cá nhân.</summary>
    public void AddOwnTool()
    {
        Navigate(SettingsPage.Personal);
        (CurrentPage as PersonalPage)?.Add();
    }

    public void EditTool(string id)
    {
        if (OpenOnPersonalPage(id) is { } personal)
        {
            personal.Edit(id);
            return;
        }
        ToolsPage? page = OpenTool(id);
        page?.Edit(id);
    }

    public void DeleteTool(string id)
    {
        if (OpenOnPersonalPage(id) is { } personal)
        {
            personal.Delete(id);
            return;
        }
        ToolsPage? page = OpenTool(id);
        page?.Delete(id);
    }

    /// <summary>Tool cá nhân và tool chỉ có trong nhóm mặc định được sửa ở trang Cá nhân. Trả về null nếu là tool khác.</summary>
    private PersonalPage? OpenOnPersonalPage(string id)
    {
        bool isHere = _state.Session is { } session
            ? session.FindTool(id)?.TabId == Catalog.FavoritesTabId
            : _state.Settings.Favorites.Find(id) is { IsOwn: true };
        if (!isHere) return null;
        Navigate(SettingsPage.Personal);
        var page = CurrentPage as PersonalPage;
        page?.ShowTool(id);
        return page;
    }

    private ToolsPage? OpenTool(string id)
    {
        Navigate(SettingsPage.Tools);
        var page = CurrentPage as ToolsPage;
        page?.ShowTool(id);
        return page;
    }

    /// <summary>Đang chờ người dùng nhấn phím tắt mới.</summary>
    public bool IsCapturingHotkey => IsActive && CurrentPage is PersonalPage { IsCapturing: true };

    public void OnCurrentHotkeyPressed() => (CurrentPage as PersonalPage)?.OnCurrentHotkeyPressed();

    /// <summary>Windows chuyển phím tắt riêng của tool thẳng cho launcher; đang nhập phím tắt mới thì coi như người dùng chọn phím đó.</summary>
    public void OnToolHotkeyPressed(Hotkey key) => (CurrentPage as PersonalPage)?.ApplyHotkey(key.Modifiers, key.Key);

    private void BuildNav(SettingsPage selected)
    {
        NavItem[] items =
        [
            new(SettingsPage.Personal, "Cá nhân", "\uE77B"),
            new(SettingsPage.Appearance, "Giao diện", "\uE790"),
            .. _state.IsAdmin
                ? new NavItem[] { new(SettingsPage.Tools, "Tools", "\uE90F"), new(SettingsPage.System, "Hệ thống", "\uE770") }
                : [],
            new(SettingsPage.About, "Giới thiệu", "\uE946"),
        ];
        // Bỏ chọn trước, để trang được dựng lại cả khi vẫn ở trang cũ
        Nav.SelectedIndex = -1;
        Nav.ItemsSource = items;
        Nav.SelectedValue = selected;
        Footer.Visibility = _state.IsAdmin ? Visibility.Visible : Visibility.Collapsed;
        AccountButton.Content = _state.IsAdmin ? "Đăng xuất" : "Đăng nhập admin";
    }

    private void OnNavigate(object sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedValue is not SettingsPage page) return;
        PageHost.Content = page switch
        {
            SettingsPage.Appearance => new AppearancePage(_state),
            SettingsPage.Tools => new ToolsPage(_state),
            SettingsPage.System => new SystemPage(_state),
            SettingsPage.About => CreateAboutPage(),
            _ => new PersonalPage(_state, _registerHotkey),
        };
    }

    private AboutPage CreateAboutPage()
    {
        var page = new AboutPage(_state, _registerHotkey);
        page.Updated += text => ReopenRequested?.Invoke(text);
        return page;
    }

    public void ShowUpdateResult(string text)
    {
        Navigate(SettingsPage.About);
        (CurrentPage as AboutPage)?.ShowUpdateResult(text);
    }

    private void OnSessionChanged()
    {
        // Thanh bản nháp vừa hiện hoặc ẩn: đổi chiều cao cửa sổ theo để phần nội dung giữ nguyên
        if (WindowState == WindowState.Normal)
            Height = Math.Min(Height + (_state.IsAdmin ? Footer.Height : -Footer.Height), Math.Max(Height, SystemParameters.WorkArea.Height));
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

    private void OnAccount(object sender, RoutedEventArgs e)
    {
        if (_state.IsAdmin) _state.Logout();
        else ShowLogin();
    }

    /// <summary>Mở popup đăng nhập admin; đăng nhập được thì cửa sổ tự chuyển sang trang Tools.</summary>
    public bool? ShowLogin()
    {
        bool? result = new LoginDialog(_state) { Owner = this }.ShowDialog();
        // Đóng popup thì Windows trả focus về nút vừa bấm, lúc này đã là Đăng xuất: bỏ đi để không bấm nhầm Enter
        if (_state.IsAdmin)
        {
            FocusManager.SetFocusedElement(this, null);
            Keyboard.ClearFocus();
            Focus();
        }
        return result;
    }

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
