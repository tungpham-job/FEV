using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>Trang Giới thiệu: thông tin phiên bản ở đầu trang, đăng nhập admin ở giữa, sao lưu thiết lập ở cuối trang.</summary>
public partial class AboutPage : UserControl
{
    private readonly LauncherState _state;
    private readonly Func<Hotkey, bool> _registerHotkey;
    private bool _setup;
    private bool _busy;

    /// <summary>Đã cập nhật xong; cần mở lại cửa sổ Thiết lập và hiện thông báo này.</summary>
    public event Action<string>? Updated;

    /// <param name="registerHotkey">Đổi phím mở launcher khi nhập thiết lập; trả về false nếu phím đã bị chiếm.</param>
    public AboutPage(LauncherState state, Func<Hotkey, bool> registerHotkey)
    {
        _state = state;
        _registerHotkey = registerHotkey;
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
              (info.Password is null ? "\n\nMáy này cũng chưa có danh mục nên chưa đăng nhập được." : "");
        StatusText.Visibility = StatusText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        PasswordForm.Visibility = canLogin ? Visibility.Visible : Visibility.Collapsed;
        PasswordForm.IsEnabled = info is not null;
        PasswordLabel.Content = _setup ? "Mật khẩu mới" : "Mật khẩu";
        RepeatForm.Visibility = _setup ? Visibility.Visible : Visibility.Collapsed;
        SubmitButton.Content = _setup ? "Tạo và đăng nhập" : "Đăng nhập";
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

    /// <summary>So máy này với thư mục nguồn; có bản mới thì hỏi để sao chép về rồi dùng launcher mới.</summary>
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
            ? $"Launcher {result.PendingLauncher} đã được chép về máy này.\n\nBạn có đồng ý dùng bản này ngay không? Launcher sẽ đóng rồi tự mở lại."
            : "Bạn có đồng ý cập nhật không? Hãy đóng các tool đang mở trước khi tiếp tục."
                + (result.LauncherVersion is null ? "" : " Cập nhật xong, launcher sẽ đóng rồi tự mở lại bằng bản mới."),
        "Đồng ý", danger: false);

    private static string ListFiles(IReadOnlyList<string> files) =>
        string.Join("\n", files.Take(5).Select(f => "  " + f)) + (files.Count > 5 ? $"\n  và {files.Count - 5} file khác" : "");

    /// <summary>Null khi mọi file đã được đồng bộ.</summary>
    public static string? DescribeFailure(MirrorResult result) => result.Failed.Count == 0 ? null
        : $"Chưa cập nhật được {result.Failed.Count} file, có thể vì tool đang mở. Hãy đóng các tool rồi thử lại.\n{ListFiles(result.Failed)}";

    private static string NotInstalled(string version) =>
        $"Launcher {version} đã được chép về nhưng chưa dùng được. Hãy đóng các hộp thoại đang mở rồi bấm Check for Update để thử lại.";

    private async Task<bool> InstallAsync(string version)
    {
        UpdateText.Text = $"Đang chuẩn bị mở launcher {version}…";
        return await _state.InstallNewLauncherAsync();
    }

    /// <summary>Sao chép từ thư mục nguồn về, rồi dùng launcher mới nếu có.</summary>
    /// <exception cref="UserException">Không đồng bộ được.</exception>
    public async Task UpdateAsync()
    {
        UpdateText.Text = "Đang cập nhật…";
        // Báo cáo cuối có thể đến sau khi đã xong, không để nó che kết quả
        var progress = new Progress<int>(n => { if (_state.IsUpdating) UpdateText.Text = $"Đang cập nhật… đã xong {n} file"; });
        if (DescribeFailure(await _state.UpdateDataAsync(progress)) is { } failure)
        {
            UpdateText.Text = failure;
            return;
        }
        UpdateCheck result = await _state.CheckUpdateAsync();
        if (!result.SourceReachable) UpdateText.Text = "Đã chép xong, nhưng không kết nối được thư mục nguồn để kiểm tra lại.";
        else if (result.HasNews) UpdateText.Text = "Đã chép xong nhưng máy này vẫn chưa có bản mới. Hãy thử lại.";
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

    #region Sao lưu thiết lập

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

    /// <summary>Ghi toàn bộ thiết lập ở trang Cá nhân và Giao diện ra file. Luôn là thiết lập riêng của người đang dùng, kể cả khi đăng nhập admin.</summary>
    public bool Export(string path)
    {
        // Thay đổi giao diện đang chờ ghi cũng phải có trong file
        _state.FlushSave();
        if (!Dialogs.Run(this, () => SettingsTransfer.ExportTo(_state.Settings, path))) return false;
        BackupText.Text = $"Đã xuất thiết lập ra {path}";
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
        UserSettings settings = _state.Settings;
        Window owner = Window.GetWindow(this)!;
        ImportedSettings imported;
        try
        {
            imported = SettingsTransfer.ReadFile(settings, path);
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
        Hotkey oldHotkey = settings.Hotkey;
        (string backup, bool saved) result;
        try
        {
            result = SettingsTransfer.Apply(settings, imported, System.IO.Path.GetDirectoryName(settings.IconFolder)!);
        }
        catch (UserException ex)
        {
            ConfirmDialog.ShowMessage(owner, "Không nhập được", ex.Message);
            return false;
        }
        string note = "";
        if (settings.Hotkey != oldHotkey && !_registerHotkey(settings.Hotkey))
        {
            note = $"\n\nPhím tắt {settings.Hotkey} đang bị ứng dụng khác dùng nên vẫn giữ {oldHotkey}.";
            settings.Hotkey = oldHotkey;
            result.saved = settings.Save();
        }
        _state.NotifyChanged();
        if (!result.saved) note += "\n\nKhông lưu được thiết lập. Thay đổi chỉ có hiệu lực đến khi thoát launcher.";
        BackupText.Text = "Đã nhập thiết lập.";
        if (ask) ConfirmDialog.ShowMessage(owner, "Đã nhập thiết lập",
            $"Muốn quay lại thiết lập cũ, bấm Nhập… rồi chọn file sao lưu:\n{result.backup}{note}");
        return true;
    }

    #endregion

    private static string Describe(UpdateCheck result) =>
        !result.SourceReachable ? "Không kết nối được thư mục nguồn nên chưa kiểm tra được."
        : result.HasNews ? "Có bản cập nhật mới."
        : result.PendingLauncher is { } version ? $"Launcher {version} đã được chép về, chưa dùng."
        : "Bạn đang dùng phiên bản mới nhất";
}
