using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using FuruToolLauncher.Core;
using FuruToolLauncher.UI;

namespace FuruToolLauncher;

public partial class App : Application
{
    /// <summary>Launcher vừa được thay: chờ tiến trình cũ có số này thoát rồi mới chạy.</summary>
    private const string WaitForArgument = "--wait-for";

    private Mutex? _mutex;
    private EventWaitHandle? _showSignal;
    private RegisteredWaitHandle? _showWait;
    private string[] _args = [];
    private HotkeyService? _hotkey;
    private TrayIcon? _tray;
    private LauncherWindow? _window;
    private SettingsWindow? _settingsWindow;
    private LauncherState? _state;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        string[] args = e.Args;
        bool isReplaced = WaitForPrevious(ref args);
        _args = args;
        // Đọc trước, vì file exe có thể được đổi tên khi cập nhật
        string exePath = Environment.ProcessPath!;
        string dataFolder = GetPathArgument(args, "--data-folder") ?? Log.Folder;
        Log.Folder = dataFolder;

        // Mỗi người dùng chỉ chạy một tiến trình trong phiên Windows của mình; bản chạy thử với thư mục dữ liệu khác thì tính riêng
        string instanceName = @"Local\FuruToolLauncher." + Environment.UserName + (args.Contains("--data-folder") ? "." + ShortHash(dataFolder) : "");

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
            dataFolder) { ExePath = exePath };
        ToolIcon.IconArrived += _state.NotifyChanged;
        // Trước khi tạo các cửa sổ, để chúng có ngay màu theo nền launcher
        Theme.Follow(_state);
        _window = new LauncherWindow(_state);
        // Dọn các bản sao tải từ ổ mạng đã lâu không dùng
        string temp = WorkCopy.TempRoot(_state.Store.AppFolder);
        _ = Task.Run(() => WorkCopy.Cleanup(temp, DateTime.Now));
        _hotkey = new HotkeyService();
        _tray = new TrayIcon(_window, _state, () => ShowSettings(), Shutdown);
        _window.SettingsRequested += () => ShowSettings().OpenFromLauncher();
        // Đợi khởi động xong rồi mới dựng sẵn, để icon khay và phím tắt có trước
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, _window.Warm);
        _window.AddRequested += () => ShowSettings().AddOwnTool();
        _window.EditRequested += id => ShowSettings().EditTool(id);
        _window.DeleteRequested += id => ShowSettings().DeleteTool(id);
        _hotkey.Pressed += () =>
        {
            if (_settingsWindow?.IsCapturingHotkey == true) _settingsWindow.OnCurrentHotkeyPressed();
            else _window.Toggle();
        };

        _hotkey.ToolPressed += id =>
        {
            if (_settingsWindow?.IsCapturingHotkey == true && settings.ToolKeys.TryGetValue(id, out Hotkey? key)) _settingsWindow.OnToolHotkeyPressed(key);
            else _window.OpenById(id);
        };
        _state.Hotkeys = _hotkey;

        if (!_hotkey.Register(settings.Hotkey))
        {
            Log.Write($"Không đăng ký được phím tắt {settings.Hotkey}");
            _tray.Notify($"Phím tắt {settings.Hotkey} đang được ứng dụng khác dùng. Hãy mở launcher bằng icon ở khay hệ thống.");
        }
        // Phím tắt riêng của tool: đăng ký lại mỗi khi thiết lập hoặc danh mục đổi; chỉ báo lên khay một lần lúc khởi động
        IReadOnlyList<string> taken = _state.ApplyToolKeys();
        if (taken.Count > 0)
        {
            Log.Write($"Không đăng ký được phím tắt riêng của: {string.Join(", ", taken)}");
            _tray.Notify($"Phím tắt riêng của {string.Join(", ", taken)} đang được ứng dụng khác dùng. Hãy đổi phím ở Thiết lập, trang Cá nhân.");
        }
        _state.Changed += () =>
        {
            IReadOnlyList<string> failed = _state.ApplyToolKeys();
            if (failed.Count > 0) Log.Write($"Không đăng ký được phím tắt riêng của: {string.Join(", ", failed)}");
        };

        _showWait = ThreadPool.RegisterWaitForSingleObject(
            _showSignal,
            (_, _) => Dispatcher.BeginInvoke(() => _window.ShowNearTray()),
            null, Timeout.Infinite, executeOnlyOnce: false);

        // Chạy ngoài thư mục ứng dụng, ví dụ từ thư mục build, thì không tự cập nhật
        if (_state.LauncherExe is null) return;
        _state.InstallLauncher = () => RestartAsync(exePath);
        FolderMirror.DeleteOldExe(exePath);
        if (isReplaced) _tray.Notify($"Launcher đã cập nhật, đang dùng phiên bản {AppInfo.Version}.", warning: false);
    }

    /// <summary>Mở bản launcher vừa được chép về rồi thoát bản này.</summary>
    /// <returns>False nếu đang mở hộp thoại hoặc không mở được; launcher vẫn chạy tiếp.</returns>
    private async Task<bool> RestartAsync(string exePath)
    {
        // Phần mềm diệt virus có thể chặn file vừa chép trong vài giây để quét
        for (int left = 10; ; left--)
        {
            if (ComponentDispatcher.IsThreadModal || PublishDialog.IsPublishing) return false;
            if (TryStart(exePath)) break;
            if (left == 0) return false;
            await Task.Delay(1000);
        }
        Log.Write("Đang mở lại bằng bản launcher mới");
        Shutdown();
        return true;
    }

    private bool TryStart(string exePath)
    {
        try
        {
            var start = new ProcessStartInfo(exePath, [.. _args, WaitForArgument, Environment.ProcessId.ToString()])
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(exePath)!,
            };
            using Process? process = Process.Start(start);
            return process is not null;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException)
        {
            Log.Write($"Chưa mở được bản launcher mới: {ex.Message}");
            return false;
        }
    }

    /// <summary>Bỏ tham số chờ khỏi danh sách và chờ tiến trình cũ thoát. Trả về true nếu có tham số này.</summary>
    private static bool WaitForPrevious(ref string[] args)
    {
        int index = Array.IndexOf(args, WaitForArgument);
        if (index < 0) return false;
        string? id = args.ElementAtOrDefault(index + 1);
        args = [.. args.Take(index), .. args.Skip(index + 2)];
        try
        {
            if (!int.TryParse(id, out int processId)) return false;
            using Process previous = Process.GetProcessById(processId);
            previous.WaitForExit(TimeSpan.FromSeconds(15));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // Tiến trình cũ đã thoát
        }
        return true;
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
        _showWait?.Unregister(null);
        _hotkey?.Dispose();
        _tray?.Dispose();
        _showSignal?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
