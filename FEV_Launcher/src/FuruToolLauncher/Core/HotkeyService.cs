using System.Windows.Input;
using System.Windows.Interop;

namespace FuruToolLauncher.Core;

/// <summary>Đăng ký phím tắt toàn Windows và báo khi phím được nhấn.</summary>
public sealed class HotkeyService : IDisposable
{
    private const int Id = 1;
    private const uint ModNoRepeat = 0x4000;
    private static readonly IntPtr MessageOnlyParent = new(-3);

    private readonly HwndSource _source;
    private bool _registered;

    public event Action? Pressed;

    public HotkeyService()
    {
        _source = new HwndSource(new HwndSourceParameters("FuruToolLauncher.Hotkey") { ParentWindow = MessageOnlyParent, WindowStyle = 0 });
        _source.AddHook(OnMessage);
    }

    /// <summary>Trả về false nếu tổ hợp phím đã bị ứng dụng khác chiếm.</summary>
    public bool Register(Hotkey hotkey)
    {
        Unregister();
        // Giá trị ModifierKeys của WPF trùng với MOD_ALT, MOD_CONTROL, MOD_SHIFT, MOD_WIN
        _registered = NativeMethods.RegisterHotKey(
            _source.Handle, Id, (uint)hotkey.Modifiers | ModNoRepeat, (uint)KeyInterop.VirtualKeyFromKey(hotkey.Key));
        return _registered;
    }

    private void Unregister()
    {
        if (!_registered) return;
        NativeMethods.UnregisterHotKey(_source.Handle, Id);
        _registered = false;
    }

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == Id)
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
