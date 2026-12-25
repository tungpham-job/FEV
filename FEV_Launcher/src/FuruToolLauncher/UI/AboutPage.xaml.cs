using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>Trang Giới thiệu: đăng nhập admin ở trên, thông tin phiên bản sát cạnh dưới.</summary>
public partial class AboutPage : UserControl
{
    private readonly LauncherState _state;
    private bool _setup;
    private bool _busy;

    /// <summary>Đã cập nhật xong; cần mở lại cửa sổ Thiết lập và hiện thông báo này.</summary>
    public event Action<string>? Updated;

    public AboutPage(LauncherState state)
    {
        _state = state;
        InitializeComponent();
        Logo.Source = BitmapFrame.Create(new Uri("pack://application:,,,/FuruToolLauncher;component/Assets/app.ico"))
            .Decoder.Frames.MaxBy(f => f.PixelWidth);
        VersionText.Text = $"Version {AppInfo.Version}\nBuild {AppInfo.BuildDate}";
        // Đã đăng nhập thì chỉ còn thông tin ứng dụng; nút Đăng xuất nằm ở góc dưới bên trái cửa sổ
        if (state.IsAdmin)
        {
            LoginArea.Visibility = Visibility.Collapsed;
            return;
        }
        ShowForm(null);
        Loaded += async (_, _) => await CheckAsync();
    }

    /// <param name="info">Null khi chưa đọc xong thư mục nguồn.</param>
    private void ShowForm(LoginInfo? info)
    {
        _setup = info?.NeedsSetup == true;
        bool canLogin = info is null || _setup || info.Password is not null;
        Heading.Text = _setup ? "Tạo mật khẩu admin" : "Đăng nhập Admin";
        StatusText.Text =
            info is null ? "Đang kết nối thư mục nguồn…"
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

    private async void OnCheckUpdate(object sender, RoutedEventArgs e) => await CheckUpdateAsync();

    /// <summary>So máy này với thư mục nguồn; có bản mới thì hỏi để chạy FDIS-Update rồi cài.</summary>
    public async Task CheckUpdateAsync()
    {
        UpdateButton.IsEnabled = false;
        try
        {
            UpdateText.Text = "Đang kiểm tra…";
            UpdateCheck result = await _state.CheckUpdateAsync();
            UpdateText.Text = Describe(result);
            if ((!result.HasNews && result.PendingLauncher is null) || !IsVisible) return;
            ConfirmDialog dialog = CreateUpdateDialog(result);
            dialog.Owner = Window.GetWindow(this)!;
            if (dialog.ShowDialog() != true) return;
            if (result.HasNews) await UpdateAsync();
            else if (!await InstallAsync(result.PendingLauncher!)) UpdateText.Text = NotInstalled(result.PendingLauncher!);
        }
        catch (UserException ex)
        {
            UpdateText.Text = ex.Message;
        }
        finally
        {
            UpdateButton.IsEnabled = true;
        }
    }

    public static ConfirmDialog CreateUpdateDialog(UpdateCheck result) => new("Có bản cập nhật mới",
        !result.HasNews
            ? $"Launcher {result.PendingLauncher} đã được chép về máy này.\n\nBạn có đồng ý cài ngay không? Launcher sẽ đóng rồi tự mở lại."
            : $"Thư mục nguồn có bản mới: {result.News}.\n\nBạn có đồng ý chạy FDIS-Update để cập nhật không? Hãy đóng các tool đang mở trước khi tiếp tục."
                + (result.LauncherVersion is null ? "" : " Đồng bộ xong, launcher sẽ đóng để cài bản mới rồi tự mở lại."),
        "Đồng ý", danger: false);

    private static string NotInstalled(string version) =>
        $"Launcher {version} đã được chép về nhưng chưa cài được. Hãy đóng các hộp thoại đang mở rồi bấm Check for Update để thử lại.";

    private async Task<bool> InstallAsync(string version)
    {
        UpdateText.Text = $"Đang chuẩn bị cài launcher {version}…";
        return await _state.InstallNewLauncherAsync();
    }

    /// <summary>Chạy FDIS-Update, chờ xong rồi cài launcher mới nếu có.</summary>
    /// <exception cref="UserException">Không chạy được FDIS-Update.</exception>
    public async Task UpdateAsync()
    {
        UpdateText.Text = "FDIS-Update đang chạy…";
        await _state.UpdateDataAsync();
        UpdateCheck result = await _state.CheckUpdateAsync();
        if (!result.SourceReachable) UpdateText.Text = "FDIS-Update đã chạy xong, nhưng không kết nối được thư mục nguồn để kiểm tra lại.";
        else if (result.HasNews) UpdateText.Text = $"FDIS-Update đã chạy xong nhưng máy này vẫn chưa có bản mới: {result.News}. Hãy đóng các tool đang mở rồi thử lại.";
        else if (result.PendingLauncher is { } version)
        {
            if (!await InstallAsync(version)) UpdateText.Text = NotInstalled(version);
        }
        else
        {
            UpdateText.Text = "Bạn đã cập nhật lên phiên bản mới nhất";
            // Người dùng đã sang trang khác hoặc đang mở hộp thoại thì không đóng cửa sổ của họ
            if (IsLoaded && !ComponentDispatcher.IsThreadModal) Updated?.Invoke(UpdateText.Text);
        }
    }

    public void ShowUpdateResult(string text) => UpdateText.Text = text;

    private static string Describe(UpdateCheck result) =>
        !result.SourceReachable ? "Không kết nối được thư mục nguồn nên chưa kiểm tra được."
        : result.HasNews ? $"Có bản mới: {result.News}."
        : result.PendingLauncher is { } version ? $"Launcher {version} đã được chép về, chưa cài."
        : "Bạn đang dùng phiên bản mới nhất";

    private async void OnPickSource(object sender, RoutedEventArgs e)
    {
        if (!SystemPage.PickSourceFolder(Window.GetWindow(this)!, _state)) return;
        ErrorText.Text = "";
        ShowForm(null);
        await CheckAsync();
    }
}
