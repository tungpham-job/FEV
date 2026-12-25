using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using FuruToolLauncher.Core;
using FuruToolLauncher.UI;

namespace FuruToolLauncher;

public partial class App : Application
{
    /// <summary>Các tham số chạy thử, để launcher do bộ cài mở lại vẫn dùng đúng thư mục thử.</summary>
    private const string ArgumentsVariable = "FURU_TOOL_LAUNCHER_ARGS";
    private static readonly string[] PathArguments = ["--app-folder", "--source-folder", "--user-file", "--data-folder"];
    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(10);

    private Mutex? _mutex;
    private EventWaitHandle? _showSignal;
    private RegisteredWaitHandle? _showWait;
    private EventWaitHandle? _quitSignal;
    private RegisteredWaitHandle? _quitWait;
    private DispatcherTimer? _updateTimer;
    private bool _updating;
    private HotkeyService? _hotkey;
    private TrayIcon? _tray;
    private LauncherWindow? _window;
    private SettingsWindow? _settingsWindow;
    private LauncherState? _state;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        string[] args = [.. e.Args, .. InheritedArguments()];
        string dataFolder = GetPathArgument(args, "--data-folder") ?? Log.Folder;
        bool isTrial = PathArguments.Any(args.Contains);
        Log.Folder = dataFolder;

        // Mỗi người dùng chỉ chạy một tiến trình trong phiên Windows của mình; bản chạy thử với thư mục dữ liệu khác thì tính riêng
        string instanceName = @"Local\FuruToolLauncher." + Environment.UserName + (args.Contains("--data-folder") ? "." + ShortHash(dataFolder) : "");
        if (e.Args.Contains("--quit"))
        {
            QuitRunning(instanceName);
            Shutdown();
            return;
        }

        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, instanceName + ".Show");
        _mutex = new Mutex(true, instanceName, out bool isFirst);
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

        UserSettings settings = UserSettings.Load(GetPathArgument(args, "--user-file") ?? UserSettings.DefaultPath);

        _state = new LauncherState(settings,
            GetPathArgument(args, "--app-folder") ?? settings.AppFolder,
            GetPathArgument(args, "--source-folder") ?? settings.SourceFolder,
            dataFolder);
        _window = new LauncherWindow(_state);
        _hotkey = new HotkeyService();
        _tray = new TrayIcon(_window, _state, () => ShowSettings(), Shutdown);
        _window.SettingsRequested += () => ShowSettings();
        _window.EditRequested += id => ShowSettings().EditTool(id);
        _window.DeleteRequested += id => ShowSettings().DeleteTool(id);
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
            (_, _) => Dispatcher.BeginInvoke(() => _window.ShowNearTray()),
            null, Timeout.Infinite, executeOnlyOnce: false);

        // Bộ cài yêu cầu thoát để thay file; đang phát hành thì không dừng giữa chừng
        _quitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, instanceName + ".Quit");
        _quitWait = ThreadPool.RegisterWaitForSingleObject(
            _quitSignal,
            (_, _) => Dispatcher.BeginInvoke(() => { if (!PublishDialog.IsPublishing) Shutdown(); }),
            null, Timeout.Infinite, executeOnlyOnce: false);

        if (!Installation.IsInstalled) return;
        if (!isTrial) Installation.EnsureRunsAtLogon(Environment.ProcessPath!);
        StartSelfUpdate(dataFolder, isTrial ? args : []);
    }

    /// <summary>Định kỳ xem FDIS-Update đã chép bản launcher mới về chưa.</summary>
    private void StartSelfUpdate(string dataFolder, string[] trialArguments)
    {
        var update = new SelfUpdate(dataFolder, AppInfo.Version);
        if (update.TakeFinished()) _tray!.Notify($"Launcher đã cập nhật lên phiên bản {AppInfo.Version}.", warning: false);
        var environment = new Dictionary<string, string>();
        if (trialArguments.Length > 0) environment[ArgumentsVariable] = JsonSerializer.Serialize(trialArguments);

        _updateTimer = new DispatcherTimer { Interval = UpdateInterval };
        _updateTimer.Tick += async (_, _) =>
        {
            if (_updating) return;
            _updating = true;
            try
            {
                string appFolder = _state!.Store.AppFolder;
                UpdatePackage? package = await Task.Run(() => update.Prepare(appFolder));
                // Đợi đến khi người dùng không dùng launcher; Thiết lập đang mở có thể còn chữ đang nhập dở
                if (package is null || _window!.IsVisible || _settingsWindow is not null || ComponentDispatcher.IsThreadModal || _state.IsUpdating) return;
                if (update.Start(package, environment)) Shutdown();
            }
            finally
            {
                _updating = false;
            }
        };
        _updateTimer.Start();
    }

    private static void QuitRunning(string instanceName)
    {
        if (EventWaitHandle.TryOpenExisting(instanceName + ".Quit", out EventWaitHandle? signal))
        {
            using (signal) signal.Set();
        }
        Installation.WaitForOthers(TimeSpan.FromSeconds(15));
    }

    private static string[] InheritedArguments()
    {
        string? json = Environment.GetEnvironmentVariable(ArgumentsVariable);
        if (json is null) return [];
        // Không để các tool mở từ launcher nhận biến này
        Environment.SetEnvironmentVariable(ArgumentsVariable, null);
        try
        {
            return JsonSerializer.Deserialize<string[]>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string ShortHash(string path) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToLowerInvariant())))[..8];

    private SettingsWindow ShowSettings()
    {
        if (_settingsWindow is not null)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.Activate();
            return _settingsWindow;
        }

        _settingsWindow = new SettingsWindow(_state!, _hotkey!.Register);
        _settingsWindow.ReopenRequested += text =>
        {
            _settingsWindow?.Close();
            ShowSettings().ShowUpdateResult(text);
        };
        // Launcher luôn nằm trên cùng, nên phải là cửa sổ chủ thì mới không che cửa sổ Thiết lập
        new WindowInteropHelper(_settingsWindow).Owner = new WindowInteropHelper(_window!).Handle;
        _settingsWindow.Closed += (_, _) =>
        {
            _settingsWindow = null;
            _window!.KeepOpen = false;
            // Trả focus về launcher để nó tự ẩn được khi người dùng bấm ra ngoài
            if (_window.IsOpen) _window.ShowNearTray();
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
        _updateTimer?.Stop();
        _showWait?.Unregister(null);
        _quitWait?.Unregister(null);
        _quitSignal?.Dispose();
        _hotkey?.Dispose();
        _tray?.Dispose();
        _showSignal?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
