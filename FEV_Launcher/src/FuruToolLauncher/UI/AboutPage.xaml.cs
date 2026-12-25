using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>Trang Giới thiệu: đăng nhập admin ở trên, thông tin phiên bản sát cạnh dưới.</summary>
public partial class AboutPage : UserControl
{
    private readonly LauncherState _state;
    private bool _setup;
    private bool _busy;

    public AboutPage(LauncherState state)
    {
        _state = state;
        InitializeComponent();
        Logo.Source = BitmapFrame.Create(new Uri("pack://application:,,,/FuruToolLauncher;component/Assets/app.ico"))
            .Decoder.Frames.MaxBy(f => f.PixelWidth);
        VersionText.Text = $"FURU Tool Launcher\nVersion {AppInfo.Version}\nBuild {AppInfo.BuildDate}";
        ShowForm(null);
        if (!state.IsAdmin) Loaded += async (_, _) => await CheckAsync();
    }

    /// <param name="info">Null khi chưa đọc xong thư mục nguồn.</param>
    private void ShowForm(LoginInfo? info)
    {
        bool admin = _state.IsAdmin;
        _setup = info?.NeedsSetup == true;
        bool canLogin = !admin && (info is null || _setup || info.Password is not null);
        Heading.Text = _setup ? "Tạo mật khẩu admin" : "Đăng nhập Admin";
        StatusText.Text =
            admin ? "Bạn đang đăng nhập với quyền Admin."
            : info is null ? "Đang kết nối thư mục nguồn…"
            : _setup ? $"Thư mục nguồn chưa có danh mục. Hãy tạo mật khẩu admin dùng chung, ít nhất {AdminPassword.MinLength} ký tự. Mật khẩu có hiệu lực sau lần phát hành đầu tiên.\n\n{_state.SourceFolder}"
            : info.SourceReachable ? ""
            : $"Không kết nối được thư mục nguồn:\n{_state.SourceFolder}" +
              (info.Password is null ? "\n\nMáy này cũng chưa có danh mục nên chưa đăng nhập được." : "\n\nBạn vẫn đăng nhập và sửa bản nháp được, nhưng chưa phát hành được.");
        StatusText.Visibility = StatusText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        PasswordForm.Visibility = canLogin ? Visibility.Visible : Visibility.Collapsed;
        PasswordForm.IsEnabled = info is not null;
        PasswordLabel.Content = _setup ? "Mật khẩu mới" : "Mật khẩu";
        RepeatForm.Visibility = _setup ? Visibility.Visible : Visibility.Collapsed;
        SubmitButton.Content = _setup ? "Tạo và đăng nhập" : "Đăng nhập";
        SourceButton.Visibility = info?.SourceReachable == false ? Visibility.Visible : Visibility.Collapsed;
        LogoutButton.Visibility = admin ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task<LoginInfo?> CheckAsync()
    {
        try
        {
            LoginInfo info = await _state.ReadLoginInfoAsync();
            if (_state.IsAdmin) return null;
            ShowForm(info);
            if (IsVisible) Password.Focus();
            return info;
        }
        catch (UserException ex)
        {
            StatusText.Text = "";
            ErrorText.Text = ex.Message;
            return null;
        }
    }

    private void OnPasswordKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        OnSubmit(sender, e);
    }

    private async void OnSubmit(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        string password = Password.Password;
        ErrorText.Text = !_setup ? (password.Length == 0 ? "Hãy nhập mật khẩu." : "")
            : password != Repeat.Password ? "Hai mật khẩu không giống nhau."
            : password.Length < AdminPassword.MinLength ? $"Mật khẩu cần ít nhất {AdminPassword.MinLength} ký tự." : "";
        if (ErrorText.Text.Length > 0) return;

        _busy = true;
        PasswordForm.IsEnabled = false;
        try
        {
            // Đọc lại, vì admin khác có thể vừa phát hành trong lúc trang này đang mở
            bool setup = _setup;
            LoginInfo info = await _state.ReadLoginInfoAsync();
            if (_state.IsAdmin) return;
            if (info.NeedsSetup != setup || (info.Password is null && !setup))
            {
                ShowForm(info);
                ErrorText.Text = "Tình trạng thư mục nguồn vừa thay đổi. Hãy thử lại.";
                return;
            }
            if (setup) await _state.SetupAsync(info, password);
            else if (!await _state.LoginAsync(info, password)) ErrorText.Text = "Mật khẩu không đúng.";
        }
        catch (Exception ex) when (ex is UserException or System.IO.IOException or UnauthorizedAccessException)
        {
            ErrorText.Text = ex.Message;
        }
        finally
        {
            _busy = false;
            PasswordForm.IsEnabled = true;
            if (!_state.IsAdmin && IsVisible)
            {
                Password.SelectAll();
                Password.Focus();
            }
        }
    }

    private async void OnPickSource(object sender, RoutedEventArgs e)
    {
        if (!SystemPage.PickSourceFolder(Window.GetWindow(this)!, _state)) return;
        ErrorText.Text = "";
        ShowForm(null);
        await CheckAsync();
    }

    private void OnLogout(object sender, RoutedEventArgs e) => _state.Logout();
}
