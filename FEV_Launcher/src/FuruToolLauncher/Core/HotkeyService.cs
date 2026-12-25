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

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == _id)
        {
            handled = true;
            Pressed?.Invoke();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Unregister();
        _source.Dispose();
    }
}
