using System.IO;
using System.Windows;
using System.Windows.Interop;
using FuruToolLauncher.Core;
using FuruToolLauncher.UI;

namespace FuruToolLauncher;

public partial class App : Application
{
    // Mỗi người dùng chỉ chạy một tiến trình trong phiên Windows của mình
    private static readonly string InstanceName = @"Local\FuruToolLauncher." + Environment.UserName;

    private Mutex? _mutex;
    private EventWaitHandle? _showSignal;
    private RegisteredWaitHandle? _showWait;
    private HotkeyService? _hotkey;
    private TrayIcon? _tray;
    private LauncherWindow? _window;
    private SettingsWindow? _settingsWindow;
    private LauncherState? _state;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Show");
        _mutex = new Mutex(true, InstanceName, out bool isFirst);
        if (!isFirst)
        {
            // Mở lần hai: nhường quyền lên trước cho tiến trình đang chạy rồi báo nó hiện cửa sổ
            NativeMethods.AllowSetForegroundWindow(NativeMethods.ASFW_ANY);
            _showSignal.Set();
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            Log.Write("Lỗi không xử lý được", args.Exception);
            args.Handled = true;
        };

        string dataFolder = GetPathArgument(e.Args, "--data-folder") ?? Log.Folder;
        Log.Folder = dataFolder;
        UserSettings settings = UserSettings.Load(GetPathArgument(e.Args, "--user-file") ?? UserSettings.DefaultPath);

        _state = new LauncherState(settings,
            GetPathArgument(e.Args, "--app-folder") ?? settings.AppFolder,
            GetPathArgument(e.Args, "--source-folder") ?? settings.SourceFolder,
            dataFolder);
        _window = new LauncherWindow(_state);
        _hotkey = new HotkeyService();
        _tray = new TrayIcon(_window, _state, page => ShowSettings(page), Shutdown);
        _window.SettingsRequested += () => ShowSettings(null);
        _window.EditRequested += id => ShowSettings(null).EditTool(id);
        _window.DeleteRequested += id => ShowSettings(null).DeleteTool(id);
        _hotkey.Pressed += () =>
        {
            if (_settingsWindow?.IsCapturingHotkey == true) _settingsWindow.OnCurrentHotkeyPressed();
            else _window.Toggle();
        };

        if (!_hotkey.Register(settings.Hotkey))
        {
            Log.Write($"Không đăng ký được phím tắt {settings.Hotkey}");
            _tray.Notify($"Phím tắt {settings.Hotkey} đang được ứng dụng khác dùng. Hãy mở launcher bằng icon ở khay hệ thống.");
        }

        _showWait = ThreadPool.RegisterWaitForSingleObject(
            _showSignal,
            (_, _) => Dispatcher.BeginInvoke(() => _window.ShowNearTray(useCursorScreen: true)),
            null, Timeout.Infinite, executeOnlyOnce: false);
    }

    /// <param name="page">Trang cần mở; null thì giữ trang đang xem.</param>
    private SettingsWindow ShowSettings(SettingsPage? page)
    {
        if (_settingsWindow is not null)
        {
            if (page is not null) _settingsWindow.Navigate(page.Value);
            if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.Activate();
            return _settingsWindow;
        }

        _settingsWindow = new SettingsWindow(_state!, _hotkey!.Register);
        if (page is not null) _settingsWindow.Navigate(page.Value);
        // Launcher luôn nằm trên cùng, nên phải là cửa sổ chủ thì mới không che cửa sổ Thiết lập
        new WindowInteropHelper(_settingsWindow).Owner = new WindowInteropHelper(_window!).Handle;
        _settingsWindow.Closed += (_, _) =>
        {
            _settingsWindow = null;
            _window!.KeepOpen = false;
            // Trả focus về launcher để nó tự ẩn được khi người dùng bấm ra ngoài
            if (_window.IsVisible) _window.ShowNearTray(useCursorScreen: false);
        };
        _window!.KeepOpen = true;
        _settingsWindow.Show();
        _settingsWindow.Activate();
        return _settingsWindow;
    }

    /// <summary>
    /// Tham số chạy thử, không lưu lại: --app-folder "thư mục ứng dụng", --source-folder "thư mục nguồn",
    /// --user-file "file thiết lập cá nhân", --data-folder "nơi giữ bản nháp, bản sao lưu và log".
    /// </summary>
    private static string? GetPathArgument(string[] args, string name)
    {
        int index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? Path.GetFullPath(args[index + 1]) : null;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _state?.FlushSave();
        _showWait?.Unregister(null);
        _hotkey?.Dispose();
        _tray?.Dispose();
        _showSignal?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
