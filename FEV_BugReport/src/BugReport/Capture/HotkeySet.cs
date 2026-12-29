using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using Fev.BugReport.Models;

namespace Fev.BugReport.Capture;

/// <summary>Đăng ký phím tắt với Windows, bấm được cả khi đang ở ứng dụng khác.</summary>
public sealed class HotkeySet : IDisposable
{
    private const int HotkeyMessage = 0x0312;
    private readonly HwndSource _source;
    private readonly HashSet<int> _registered = [];

    public HotkeySet()
    {
        const int messageOnly = -3;
        _source = new HwndSource(new HwndSourceParameters("FEV_BugReport_Hotkeys") { ParentWindow = messageOnly, WindowStyle = 0 });
        _source.AddHook(OnMessage);
    }

    public event Action<CaptureMode>? Pressed;

    /// <summary>
    /// Thay toàn bộ phím tắt. Trả về null khi xong, hoặc mô tả các phím không dùng được;
    /// những phím còn lại vẫn hoạt động. Ô trống nghĩa là tắt phím đó.
    /// </summary>
    public string? Register(AppSettings settings)
    {
        Clear();
        var problems = new List<string>();
        var used = new HashSet<Hotkey>();
        foreach (var (mode, text) in new[]
        {
            (CaptureMode.Region, settings.HotkeyRegion),
            (CaptureMode.Window, settings.HotkeyWindow),
            (CaptureMode.Screen, settings.HotkeyScreen),
            (CaptureMode.Video, settings.HotkeyVideo),
        })
        {
            if (string.IsNullOrWhiteSpace(text)) continue;
            if (!Hotkey.TryParse(text, out var hotkey)) problems.Add($"Phím tắt {text} không hợp lệ");
            else if (!used.Add(hotkey)) problems.Add($"Phím tắt {text} bị dùng hai lần");
            else if (!RegisterHotKey(_source.Handle, (int)mode, NativeModifiers(hotkey.Modifiers), KeyInterop.VirtualKeyFromKey(hotkey.Key)))
                problems.Add($"Phím tắt {text} đang bị ứng dụng khác dùng");
            else _registered.Add((int)mode);
        }
        return problems.Count == 0 ? null : string.Join(". ", problems);
    }

    /// <summary>Phím của chế độ này đã đăng ký được với Windows (bấm được) trong lần <see cref="Register"/> gần nhất.</summary>
    public bool IsActive(CaptureMode mode) => _registered.Contains((int)mode);

    public void Clear()
    {
        foreach (var id in _registered) UnregisterHotKey(_source.Handle, id);
        _registered.Clear();
    }

    public void Dispose()
    {
        Clear();
        _source.Dispose();
    }

    private static uint NativeModifiers(ModifierKeys keys)
    {
        const uint noRepeat = 0x4000;
        // Giá trị ModifierKeys của WPF trùng với MOD_ALT, MOD_CONTROL, MOD_SHIFT
        return (uint)keys | noRepeat;
    }

    private nint OnMessage(nint window, int message, nint id, nint data, ref bool handled)
    {
        if (message == HotkeyMessage)
        {
            handled = true;
            Pressed?.Invoke((CaptureMode)(int)id);
        }
        return 0;
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(nint window, int id, uint modifiers, int key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint window, int id);
}
