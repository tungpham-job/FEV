using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using Fev.BugReport.Capture;
using Fev.BugReport.Models;
using Fev.BugReport.Services;
using Fev.BugReport.ViewModels;
using Fev.BugReport.Views;

namespace Fev.BugReport;

public partial class App : Application
{
    private readonly CaptureController _capture = new();
    private EventWaitHandle? _wake;
    private MainViewModel _model = null!;
    private MainWindow _window = null!;
    private HotkeySet? _hotkeys;
    private TrayIcon? _tray;
    private ToastWindow? _toast;
    private bool _trayExplained;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        // Hai bản cùng sửa một báo cáo sẽ ghi đè nhau, nên mỗi thư mục cài đặt chỉ chạy một bản.
        // Mở lần nữa thì gọi cửa sổ của bản đang chạy, vì nó có thể đang ẩn ở khay hệ thống.
        var folder = SettingsStore.DefaultFolder;
        var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(folder.ToUpperInvariant())))[..16];
        _wake = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\FEV_BugReport_{name}", out var first);
        if (!first)
        {
            _wake.Set();
            Shutdown();
            return;
        }

        var vietnamese = CultureInfo.GetCultureInfo("vi-VN");
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(vietnamese.IetfLanguageTag)));

        _model = new MainViewModel(new SettingsStore(folder));
        _window = new MainWindow(_model, () => _capture.Start(CaptureMode.Region), () => _capture.Start(CaptureMode.Video), OpenSettings, HideToTray);
        _tray = new TrayIcon(ShowMain, CaptureFromTray, ExitApp);
        _hotkeys = new HotkeySet();
        _hotkeys.Pressed += _capture.Start;
        _capture.Look = () => _model.Settings.RecordLook;
        _capture.Captured += image => OnCaptured(image);
        _capture.Recorded += OnRecorded;
        _capture.RecordingStarting += () =>
        {
            _toast?.Close();
            if (_window.IsVisible) _window.WindowState = WindowState.Minimized;
        };
        _capture.Failed += text => _tray.Notify(text, warning: true);

        // Tắt máy hoặc lỗi bất ngờ vẫn cố lưu phần đang gõ
        SessionEnding += (_, _) =>
        {
            _capture.FinishRecording();
            _model.Flush();
            _window.AllowClose = true;
        };
        DispatcherUnhandledException += (_, args) =>
        {
            _model.Flush();
            _tray.Dispose();
            MessageBox.Show($"Ứng dụng gặp lỗi và phải đóng. Nội dung đang viết đã được lưu nếu ghi được.\n\n{args.Exception.Message}",
                "Bug Report", MessageBoxButton.OK, MessageBoxImage.Error);
        };

        MainWindow = _window;
        _window.Show();
        RegisterHotkeys();
        ScreenRecorder.CleanUp();
        ViewModels.VideoEditViewModel.CleanUpFrames();
        ThreadPool.RegisterWaitForSingleObject(_wake, (_, _) => Dispatcher.BeginInvoke(ShowMain), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkeys?.Dispose();
        _tray?.Dispose();
        base.OnExit(e);
    }

    private void RegisterHotkeys()
    {
        var problem = _hotkeys!.Register(_model.Settings);
        // Menu khay hiện phím tắt đang dùng; phím không đăng ký được thì ghi "(không dùng được)"
        _tray!.ShowHotkeys(_model.Settings, _hotkeys.IsActive);
        if (problem is null) return;
        _model.Notify($"{problem}. Đổi phím trong Cài đặt");
        _tray!.Notify($"{problem}. Đổi phím trong Cài đặt", warning: true);
    }

    /// <summary>Phần video tự lưu khi hết giới hạn (<paramref name="more"/>) thì không hiện thông báo, để thông báo không lọt vào phần đang quay.</summary>
    private void OnRecorded(RecordedVideo video, bool more)
    {
        if (!OnCaptured(video.FirstFrame, video, toast: !more)) return;
        try { File.Delete(video.Path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private bool OnCaptured(BitmapSource image, RecordedVideo? video = null, bool toast = true)
    {
        _toast?.Close();
        var (text, shot) = _model.AddShot(image, video);
        if (shot is null)
        {
            _tray!.Notify(text, warning: true);
            return false;
        }
        if (!toast) return true;
        _toast = new ToastWindow(text, shot.Thumbnail?.Bitmap, video is null ? "Sửa ngay" : "Xem ngay", () =>
        {
            _model.ShowShot(shot);
            ShowMain();
        });
        _toast.Show();
        return true;
    }

    /// <summary>Chờ menu của khay hệ thống biến mất để nó không lọt vào ảnh.</summary>
    private async void CaptureFromTray(CaptureMode mode)
    {
        await Task.Delay(300);
        _capture.Start(mode);
    }

    private void OpenSettings()
    {
        // Nhả phím tắt để bấm được tổ hợp mới trong ô nhập
        _capture.Suspended = true;
        _hotkeys!.Clear();
        try
        {
            new SettingsWindow(_model.Settings, ApplySettings) { Owner = _window }.ShowDialog();
        }
        finally
        {
            _capture.Suspended = false;
            // Hộp thoại cũng đóng khi ứng dụng đang thoát, lúc đó không đăng ký lại
            if (!_window.AllowClose) RegisterHotkeys();
        }
    }

    private string? ApplySettings(AppSettings settings)
    {
        var error = _hotkeys!.Register(settings);
        _hotkeys.Clear();
        return error ?? _model.ApplySettings(settings);
    }

    private void ShowMain()
    {
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }


    private void HideToTray()
    {
        // Thôi viết, để ảnh chụp sau đó vào hàng chờ chứ không vào báo cáo đang ẩn. Mở lại vẫn ở đúng màn hình cũ
        (_model.IsQueue ? _model.ShowQueueCommand : _model.ShowListCommand).Execute(null);
        _window.Hide();
        if (!_model.Flush()) _tray!.Notify("Còn nội dung chưa lưu được, ứng dụng sẽ tự thử lại", warning: true);
        else if (!_trayExplained) _tray!.Notify("Bug Report vẫn chạy ở khay hệ thống. Bấm chuột phải vào biểu tượng để thoát");
        _trayExplained = true;
    }

    private void ExitApp()
    {
        _capture.FinishRecording();
        if (!_model.Flush())
        {
            var answer = MessageBox.Show(
                "Còn nội dung chưa lưu được vì không ghi được vào nơi lưu.\nNếu thoát bây giờ, phần đó sẽ mất.\n\nVẫn thoát?",
                "Bug Report", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes) return;
        }
        _window.AllowClose = true;
        Shutdown();
    }
}
