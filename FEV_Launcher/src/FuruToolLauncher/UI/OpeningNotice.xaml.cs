using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using FuruToolLauncher.Core;
using Forms = System.Windows.Forms;

namespace FuruToolLauncher.UI;

/// <summary>
/// Ô nhỏ "Đang mở…" ở góc dưới bên phải, vì launcher ẩn ngay khi bấm còn tool nặng vài giây sau mới hiện.
/// Tự ẩn khi có cửa sổ mới hiện lên trước, hoặc sau vài giây. Không nhận chuột và không lấy focus.
/// </summary>
public partial class OpeningNotice : Window
{
    /// <summary>Tool mở nhanh hơn thì không hiện, để khỏi nháy.</summary>
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(300);
    /// <summary>Tool chạy ngầm hoặc dùng lại cửa sổ có sẵn thì không có cửa sổ mới, nên phải có giới hạn.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);
    private const double CornerGap = -4;

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private HashSet<IntPtr> _before = [];
    private long _startedAt;

    public OpeningNotice()
    {
        InitializeComponent();
        SetResourceReference(FontFamilyProperty, "AppFont");
        Theme.Attach(this);
        _timer.Tick += (_, _) => OnTick();
    }

    /// <summary>Cửa sổ đang ở trước; kiểm thử thay bằng giá trị giả để không phụ thuộc cửa sổ của chương trình khác.</summary>
    public Func<IntPtr> FrontWindow { get; set; } = NativeMethods.GetForegroundWindow;

    public bool IsRunning => _timer.IsEnabled;

    /// <summary>Gọi ngay trước khi mở tool.</summary>
    public void Start(string toolName)
    {
        NoticeText.Text = $"Đang mở {toolName}…";
        _before = OpenWindows();
        _startedAt = Environment.TickCount64;
        _timer.Start();
        if (IsVisible) Place();
    }

    public void Finish()
    {
        _timer.Stop();
        if (!IsVisible) return;
        Spin.BeginAnimation(RotateTransform.AngleProperty, null);
        Hide();
    }

    private void OnTick()
    {
        TimeSpan elapsed = TimeSpan.FromMilliseconds(Environment.TickCount64 - _startedAt);
        IntPtr front = FrontWindow();
        bool opened = front != IntPtr.Zero && NativeMethods.IsWindowVisible(front) && !_before.Contains(front);
        if (opened || elapsed > Limit) Finish();
        else if (!IsVisible && elapsed >= Delay) ShowInCorner();
    }

    private void ShowInCorner()
    {
        // Đặt vị trí khi còn vô hình để không thấy cửa sổ nhảy chỗ
        Opacity = 0;
        Show();
        IntPtr handle = new WindowInteropHelper(this).Handle;
        int style = NativeMethods.GetWindowLong(handle, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLong(handle, NativeMethods.GWL_EXSTYLE,
            style | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TRANSPARENT);
        Place();
        Spin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever });
        Opacity = 1;
    }

    private void Place()
    {
        const uint move = NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE;
        IntPtr handle = new WindowInteropHelper(this).Handle;
        System.Drawing.Rectangle area = Forms.Screen.PrimaryScreen!.WorkingArea;
        // Sang màn hình chính trước để Windows áp dụng đúng tỷ lệ phóng to, rồi mới đo kích thước
        NativeMethods.SetWindowPos(handle, IntPtr.Zero, area.Left, area.Top, 0, 0, move);
        UpdateLayout();
        if (!NativeMethods.GetWindowRect(handle, out NativeMethods.RECT rect)) return;
        int gap = (int)Math.Round(CornerGap * NativeMethods.GetDpiForWindow(handle) / 96.0);
        NativeMethods.SetWindowPos(handle, IntPtr.Zero, area.Right - (rect.Right - rect.Left) - gap, area.Bottom - (rect.Bottom - rect.Top) - gap, 0, 0, move);
    }

    private static HashSet<IntPtr> OpenWindows()
    {
        var result = new HashSet<IntPtr>();
        NativeMethods.EnumWindows((handle, _) =>
        {
            if (NativeMethods.IsWindowVisible(handle)) result.Add(handle);
            return true;
        }, IntPtr.Zero);
        return result;
    }
}
