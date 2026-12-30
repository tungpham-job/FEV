using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>Trang Giới thiệu: thông tin ứng dụng ở giữa trang, sao lưu thiết lập ở cuối trang. Đăng nhập admin là popup LoginDialog.</summary>
public partial class AboutPage : UserControl
{
    private readonly LauncherState _state;
    private readonly Func<Hotkey, bool> _registerHotkey;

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
        VersionText.Text = $"Version {AppInfo.Version}";
        BuildText.Text = $"Build {AppInfo.BuildDate}";
    }

    public const string ManualName = "Manual.html";

    /// <summary>Hướng dẫn sử dụng, được build_release.bat chép lên thư mục nguồn và đồng bộ về máy cùng launcher.</summary>
    public string ManualPath => System.IO.Path.Combine(_state.Store.AppFolder, Catalog.LauncherFolder, ManualName);

    private void OnOpenManual(object sender, RoutedEventArgs e) => OpenManual();

    /// <summary>Mở hướng dẫn bằng trình duyệt mặc định. Trả về false và báo lỗi nếu chưa có file hoặc không mở được.</summary>
    public bool OpenManual()
    {
        string path = ManualPath;
        if (!System.IO.File.Exists(path))
        {
            ConfirmDialog.ShowMessage(Window.GetWindow(this)!, "Chưa có hướng dẫn sử dụng",
                $"Máy này chưa có file hướng dẫn. Hãy bấm Check for Update để lấy từ thư mục nguồn.\n\n{path}");
            return false;
        }
        if (ToolRunner.Start(path) is not { } error) return true;
        ConfirmDialog.ShowMessage(Window.GetWindow(this)!, "Không mở được hướng dẫn sử dụng", $"{error}\n\n{path}");
        return false;
    }

    private async void OnCheckUpdate(object sender, RoutedEventArgs e) => await CheckUpdateAsync();

    /// <summary>So máy này với thư mục nguồn; có bản mới thì hỏi để sao chép về rồi dùng launcher mới.</summary>
    public async Task CheckUpdateAsync()
    {
        UpdateButton.IsEnabled = false;
        try
        {
            ShowProgress("Đang kiểm tra thư mục nguồn…");
            UpdateCheck result = await _state.CheckUpdateAsync(Follow("Đang kiểm tra thư mục nguồn…"));
            ShowResult(Describe(result));
            if ((!result.HasNews && result.PendingLauncher is null) || !IsVisible) return;
            ConfirmDialog dialog = CreateUpdateDialog(result);
            dialog.Owner = Window.GetWindow(this)!;
            if (dialog.ShowDialog() != true) return;
            if (result.HasNews) await UpdateAsync();
            else if (!await InstallAsync(result.PendingLauncher!)) ShowResult(NotInstalled(result.PendingLauncher!));
        }
        catch (UserException ex)
        {
            ShowResult(ex.Message);
        }
        finally
        {
            UpdateButton.IsEnabled = true;

        }
    }

    #region Tiến trình

    // Tăng mỗi khi đổi giai đoạn; báo cáo của giai đoạn cũ đến muộn thì bỏ qua
    private int _step;

    /// <summary>Hiện thanh tiến trình thay cho dòng kết quả. Không truyền phần đã xong thì thanh chạy qua lại.</summary>
    public void ShowProgress(string text, double? done = null, string count = "", string file = "")
    {
        _step++;
        Paint(text, done, count, file);
    }

    private void Paint(string text, double? done, string count, string file)
    {
        UpdateText.Text = ProgressText.Text = text;
        UpdateText.Visibility = Visibility.Collapsed;
        ProgressArea.Visibility = Visibility.Visible;
        ProgressBar.IsIndeterminate = done is null;
        ProgressBar.Value = done ?? 0;
        ProgressCount.Text = count;
        ProgressFile.Text = file;
    }

    /// <summary>Kết quả cuối: thanh tiến trình ẩn đi.</summary>
    private void ShowResult(string text)
    {
        _step++;
        ProgressArea.Visibility = Visibility.Collapsed;
        UpdateText.Visibility = Visibility.Visible;
        UpdateText.Text = text;
    }

    /// <summary>Nhận tiến trình so sánh và sao chép cho giai đoạn đang hiện.</summary>
    private Progress<MirrorProgress> Follow(string scanning)
    {
        int step = _step;
        return new Progress<MirrorProgress>(p =>
        {
            if (step != _step) return;
            if (p.Total == 0) Paint(scanning, null, $"Đã so {p.Done} file", "");
            else Paint($"Đang cập nhật {p.Done}/{p.Total} file", (double)p.Done / p.Total, $"{p.Done * 100 / p.Total} %", p.Path ?? "");
        });
    }

    #endregion

    public static ConfirmDialog CreateUpdateDialog(UpdateCheck result) => new("Có bản cập nhật mới",
        !result.HasNews
            ? $"Launcher {result.PendingLauncher} đã được chép về máy này.\n\nBạn có đồng ý dùng bản này ngay không? Launcher sẽ đóng rồi tự mở lại."
            : "Bạn có đồng ý cập nhật không? Hãy đóng các phần mềm đang chạy từ Launcher trước khi tiếp tục."
                + (result.LauncherVersion is null ? "" : " Cập nhật xong, Launcher sẽ tự đóng rồi mở lại bằng bản mới, bạn không cần thoát."),
        "Đồng ý", danger: false);

    private static string ListFiles(IReadOnlyList<string> files) =>
        string.Join("\n", files.Take(5).Select(f => "  " + f)) + (files.Count > 5 ? $"\n  và {files.Count - 5} file khác" : "");

    /// <summary>Null khi mọi file đã được đồng bộ.</summary>
    public static string? DescribeFailure(MirrorResult result) => result.Failed.Count == 0 ? null
        : $"Chưa cập nhật được {result.Failed.Count} file, có thể vì phần mềm đang chạy. Hãy đóng các phần mềm đó rồi thử lại.\n{ListFiles(result.Failed)}";

    private static string NotInstalled(string version) =>
        $"Launcher {version} đã được chép về nhưng chưa dùng được. Hãy đóng các hộp thoại đang mở rồi bấm Check for Update để thử lại.";

    private async Task<bool> InstallAsync(string version)
    {
        ShowProgress($"Đang chuẩn bị mở launcher {version}…");
        return await _state.InstallNewLauncherAsync();
    }

    /// <summary>Sao chép từ thư mục nguồn về, rồi dùng launcher mới nếu có.</summary>
    /// <exception cref="UserException">Không đồng bộ được.</exception>
    public async Task UpdateAsync()
    {
        ShowProgress("Đang chuẩn bị cập nhật…");
        MirrorResult copied;
        try
        {
            // Báo cáo cuối có thể đến sau khi đã xong; Follow bỏ qua báo cáo của giai đoạn đã qua
            copied = await _state.UpdateDataAsync(Follow("Đang chuẩn bị cập nhật…"));
        }
        catch (UserException ex)
        {
            ShowResult(ex.Message);
            throw;
        }
        if (DescribeFailure(copied) is { } failure)
        {
            ShowResult(failure);
            return;
        }
        ShowProgress("Đang kiểm tra lại…");
        UpdateCheck result = await _state.CheckUpdateAsync();
        if (!result.SourceReachable) ShowResult("Đã chép xong, nhưng không kết nối được thư mục nguồn để kiểm tra lại.");
        else if (result.HasNews) ShowResult("Đã chép xong nhưng máy này vẫn chưa có bản mới. Hãy thử lại.");
        else if (result.PendingLauncher is { } version)
        {
            if (!await InstallAsync(version)) ShowResult(NotInstalled(version));
        }
        else
        {
            ShowResult("Bạn đã cập nhật lên phiên bản mới nhất");
            // Người dùng đã sang trang khác hoặc đang mở hộp thoại thì không đóng cửa sổ của họ
            if (IsLoaded && !ComponentDispatcher.IsThreadModal) Updated?.Invoke(UpdateText.Text);
        }
    }

    public void ShowUpdateResult(string text) => ShowResult(text);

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
