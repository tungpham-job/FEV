using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using FuruToolLauncher.Core;
using Forms = System.Windows.Forms;

namespace FuruToolLauncher.UI;

/// <summary>Cửa sổ chính: hiện ở góc dưới bên phải, tự ẩn khi mất focus hoặc nhấn Esc.</summary>
public partial class LauncherWindow : Window
{
    private const double ScreenGap = 12;
    private const double ShadowMargin = 16;

    private readonly IntPtr _handle;
    private Forms.Screen _screen = Forms.Screen.PrimaryScreen!;
    private long _hiddenAt = long.MinValue / 2;

    public LauncherWindow()
    {
        InitializeComponent();
        _handle = new WindowInteropHelper(this).EnsureHandle();

        // Không hiện trong Alt+Tab
        int style = NativeMethods.GetWindowLong(_handle, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLong(_handle, NativeMethods.GWL_EXSTYLE, style | NativeMethods.WS_EX_TOOLWINDOW);

        Deactivated += (_, _) => Hide();
        SizeChanged += (_, _) => { if (IsVisible) MoveToCorner(); };
        IsVisibleChanged += (_, _) => { if (!IsVisible) _hiddenAt = Environment.TickCount64; };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Hide();
        };
    }

    /// <summary>Vừa tự ẩn trong tích tắc trước, do người dùng bấm sang chỗ khác.</summary>
    public bool WasJustHidden => Environment.TickCount64 - _hiddenAt < 300;

    public void Toggle()
    {
        if (IsVisible) Hide();
        else ShowNearTray(useCursorScreen: false);
    }

    /// <param name="useCursorScreen">true: màn hình có con trỏ chuột; false: màn hình có cửa sổ đang dùng.</param>
    public void ShowNearTray(bool useCursorScreen)
    {
        if (!IsVisible)
        {
            _screen = useCursorScreen
                ? Forms.Screen.FromPoint(Forms.Cursor.Position)
                : Forms.Screen.FromHandle(NativeMethods.GetForegroundWindow());

            // Đặt vị trí khi còn vô hình để không thấy cửa sổ nhảy chỗ
            Opacity = 0;
            Show();
            MoveToCorner();
            Opacity = 1;
        }
        Activate();
        NativeMethods.SetForegroundWindow(_handle);
        // Cửa sổ phải giữ focus bàn phím thì mới nhận được Esc
        Keyboard.Focus(this);
    }

    /// <summary>Tính theo pixel thật để đúng cả khi các màn hình có tỷ lệ phóng to khác nhau.</summary>
    private void MoveToCorner()
    {
        const uint flags = NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE;
        System.Drawing.Rectangle area = _screen.WorkingArea;

        // Chuyển sang màn hình đích trước để Windows áp dụng đúng DPI, rồi mới đo kích thước
        NativeMethods.SetWindowPos(_handle, IntPtr.Zero, area.Left, area.Top, 0, 0, flags);
        UpdateLayout();

        if (!NativeMethods.GetWindowRect(_handle, out NativeMethods.RECT rect)) return;
        double scale = NativeMethods.GetDpiForWindow(_handle) / 96.0;
        int gap = (int)Math.Round((ScreenGap - ShadowMargin) * scale);
        int x = Math.Max(area.Left, area.Right - (rect.Right - rect.Left) - gap);
        int y = Math.Max(area.Top, area.Bottom - (rect.Bottom - rect.Top) - gap);
        NativeMethods.SetWindowPos(_handle, IntPtr.Zero, x, y, 0, 0, flags);
    }

    /// <summary>Alt+F4 chỉ ẩn cửa sổ; thoát hẳn bằng menu ở khay hệ thống.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!Application.Current.Dispatcher.HasShutdownStarted)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }
}
