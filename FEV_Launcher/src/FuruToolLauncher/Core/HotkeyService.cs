using System.Windows.Input;
using System.Windows.Interop;

namespace FuruToolLauncher.Core;

/// <summary>Đăng ký phím tắt toàn Windows và báo khi phím được nhấn.</summary>
public sealed class HotkeyService : IDisposable
{
    private const uint ModNoRepeat = 0x4000;
    private static readonly IntPtr MessageOnlyParent = new(-3);

    private readonly HwndSource _source;
    private Hotkey? _current;
    private int _id = 1;

    public event Action? Pressed;

    public HotkeyService()
    {
        _source = new HwndSource(new HwndSourceParameters("FuruToolLauncher.Hotkey") { ParentWindow = MessageOnlyParent, WindowStyle = 0 });
        _source.AddHook(OnMessage);
    }

    /// <summary>Trả về false và giữ phím cũ nếu tổ hợp phím mới đã bị ứng dụng khác chiếm.</summary>
    public bool Register(Hotkey hotkey)
    {
        if (hotkey == _current) return true;
        // Đang là phím riêng của một tool thì không dùng làm phím mở launcher
        if (_tools.Values.Any(t => t.Key == hotkey)) return false;

        // Đăng ký phím mới bằng ID khác trước, thành công rồi mới bỏ phím cũ
        int newId = _id == 1 ? 2 : 1;
        // Giá trị ModifierKeys của WPF trùng với MOD_ALT, MOD_CONTROL, MOD_SHIFT, MOD_WIN
        if (!NativeMethods.RegisterHotKey(
            _source.Handle, newId, (uint)hotkey.Modifiers | ModNoRepeat, (uint)KeyInterop.VirtualKeyFromKey(hotkey.Key))) return false;

        Unregister();
        _id = newId;
        _current = hotkey;
        return true;
    }

    private void Unregister()
    {
        if (_current is null) return;
        NativeMethods.UnregisterHotKey(_source.Handle, _id);
        _current = null;
    }

    #region Phím tắt riêng của tool

    private const int FirstToolId = 100;
    private const int ProbeId = 99;
    private readonly Dictionary<int, (string Tool, Hotkey Key)> _tools = [];
    private Dictionary<string, Hotkey> _requested = [];
    private Hotkey? _requestedWith;

    /// <summary>Phím tắt riêng của một tool vừa được nhấn; tham số là ID tool.</summary>
    public event Action<string>? ToolPressed;

    /// <summary>Đăng ký lại phím tắt riêng của các tool. Trả về các tool có phím đang bị ứng dụng khác chiếm.</summary>
    public IReadOnlyList<string> SetToolKeys(IReadOnlyDictionary<string, Hotkey> keys)
    {
        // Không đổi gì so với lần trước thì thôi, để không đăng ký lại và ghi log lặp lại mỗi khi thiết lập khác thay đổi
        if (keys.Count == _requested.Count && _requested.All(p => keys.TryGetValue(p.Key, out Hotkey? k) && k == p.Value) && _requestedWith == _current)
            return [];
        _requested = new Dictionary<string, Hotkey>(keys);
        _requestedWith = _current;
        foreach (int id in _tools.Keys) NativeMethods.UnregisterHotKey(_source.Handle, id);
        _tools.Clear();
        var failed = new List<string>();
        int next = FirstToolId;
        foreach ((string tool, Hotkey key) in keys)
        {
            if (key == _current || !RegisterRaw(next, key))
            {
                failed.Add(tool);
                continue;
            }
            _tools[next++] = (tool, key);
        }
        return failed;
    }

    /// <summary>Phím không bị ứng dụng khác chiếm. Phím launcher đang giữ được coi là còn trống; nơi gọi tự kiểm tra trùng với launcher.</summary>
    public bool IsFree(Hotkey key)
    {
        if (key == _current || _tools.Values.Any(t => t.Key == key)) return true;
        if (!RegisterRaw(ProbeId, key)) return false;
        NativeMethods.UnregisterHotKey(_source.Handle, ProbeId);
        return true;
    }

    private bool RegisterRaw(int id, Hotkey key) =>
        NativeMethods.RegisterHotKey(_source.Handle, id, (uint)key.Modifiers | ModNoRepeat, (uint)KeyInterop.VirtualKeyFromKey(key.Key));

    #endregion

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != NativeMethods.WM_HOTKEY) return IntPtr.Zero;
        int id = wParam.ToInt32();
        if (id == _id && _current is not null)
        {
            handled = true;
            Pressed?.Invoke();
        }
        else if (_tools.TryGetValue(id, out (string Tool, Hotkey Key) tool))
        {
            handled = true;
            ToolPressed?.Invoke(tool.Tool);
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Unregister();
        foreach (int id in _tools.Keys) NativeMethods.UnregisterHotKey(_source.Handle, id);
        _tools.Clear();
        _source.Dispose();
    }
}
