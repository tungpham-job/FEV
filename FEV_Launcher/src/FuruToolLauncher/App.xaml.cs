using System.Windows;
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

        UserSettings settings = UserSettings.Load();

        _window = new LauncherWindow();
        _tray = new TrayIcon(_window, Shutdown);
        _hotkey = new HotkeyService();
        _hotkey.Pressed += _window.Toggle;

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

    protected override void OnExit(ExitEventArgs e)
    {
        _showWait?.Unregister(null);
        _hotkey?.Dispose();
        _tray?.Dispose();
        _showSignal?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
