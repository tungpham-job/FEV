using System.Windows;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>
/// Popup đăng nhập admin, mở bằng nút Đăng nhập ở góc dưới bên trái cửa sổ Thiết lập.
/// Thư mục nguồn chưa có danh mục thì thành popup tạo mật khẩu. Đăng nhập được thì đóng với kết quả true.
/// </summary>
public partial class LoginDialog : Window
{
    private readonly LauncherState _state;
    private bool _setup;
    private bool _busy;

    public LoginDialog(LauncherState state)
    {
        _state = state;
        InitializeComponent();
        WindowLook.Apply(this);
        ShowForm(null);
        Loaded += async (_, _) => await CheckAsync();
    }

    /// <summary>Lần đọc thư mục nguồn đầu tiên đã xong; dùng khi kiểm thử.</summary>
    public Task Ready { get; private set; } = Task.CompletedTask;

    /// <summary>Đọc thư mục nguồn ngay, không đợi popup hiện; dùng khi kiểm thử.</summary>
    public Task LoadAsync() => Ready = CheckAsync();

    /// <param name="info">Null khi chưa đọc xong thư mục nguồn.</param>
    private void ShowForm(LoginInfo? info)
    {
        _setup = info?.NeedsSetup == true;
        bool canLogin = info is null || _setup || info.Password is not null;
        Heading.Text = Title = _setup ? "Tạo mật khẩu admin" : "Đăng nhập Admin";
        StatusText.Text =
            info is null ? "Đang kết nối thư mục nguồn…"
            : _setup ? $"Thư mục nguồn chưa có danh mục. Hãy tạo mật khẩu admin dùng chung, ít nhất {AdminPassword.MinLength} ký tự. Mật khẩu có hiệu lực sau lần phát hành đầu tiên.\n\n{_state.SourceFolder}"
            : info.SourceReachable ? ""
            : $"Không kết nối được thư mục nguồn:\n{_state.SourceFolder}" +
              (info.Password is null ? "\n\nMáy này cũng chưa có danh mục nên chưa đăng nhập được." : "");
        StatusText.Visibility = StatusText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        PasswordForm.Visibility = canLogin ? Visibility.Visible : Visibility.Collapsed;
        PasswordForm.IsEnabled = info is not null;
        SubmitButton.IsEnabled = info is not null && canLogin;
        PasswordLabel.Content = _setup ? "Mật khẩu mới" : "Mật khẩu";
        RepeatForm.Visibility = _setup ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task CheckAsync()
    {
        try
        {
            LoginInfo info = await _state.ReadLoginInfoAsync();
            if (_state.IsAdmin) return;
            ShowForm(info);
            if (IsVisible) Password.Focus();
        }
        catch (UserException ex)
        {
            StatusText.Text = "";
            ErrorText.Text = ex.Message;
        }
    }

    private async void OnSubmit(object sender, RoutedEventArgs e) => await SubmitAsync();

    /// <summary>Kiểm tra rồi đăng nhập hoặc tạo mật khẩu. Thành công thì đóng popup.</summary>
    public async Task SubmitAsync()
    {
        if (_busy) return;
        string password = Password.Password;
        ErrorText.Text = !_setup ? (password.Length == 0 ? "Hãy nhập mật khẩu." : "")
            : password != Repeat.Password ? "Hai mật khẩu không giống nhau."
            : password.Length < AdminPassword.MinLength ? $"Mật khẩu cần ít nhất {AdminPassword.MinLength} ký tự." : "";
        if (ErrorText.Text.Length > 0) return;

        _busy = true;
        PasswordForm.IsEnabled = SubmitButton.IsEnabled = false;
        try
        {
            // Đọc lại, vì admin khác có thể vừa phát hành trong lúc popup đang mở
            bool setup = _setup;
            LoginInfo info = await _state.ReadLoginInfoAsync();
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
            PasswordForm.IsEnabled = SubmitButton.IsEnabled = true;
        }
        if (_state.IsAdmin)
        {
            if (!IsVisible) return;
            try
            {
                DialogResult = true;
            }
            catch (InvalidOperationException)
            {
                // Hiện bằng Show thay vì ShowDialog, ví dụ khi kiểm thử
                Close();
            }
            return;
        }
        if (IsVisible)
        {
            Password.SelectAll();
            Password.Focus();
        }
    }
}
