using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Fev.BugReport.Capture;

/// <summary>Gọi Windows để chụp toàn bộ màn hình. Mọi toạ độ là điểm ảnh thật (ứng dụng chạy ở chế độ PerMonitorV2).</summary>
public static class ScreenGrabber
{
    /// <summary>
    /// Chụp mọi màn hình. Các cửa sổ trong <paramref name="hidden"/> không xuất hiện trong ảnh,
    /// phần nằm sau chúng được chụp thay, và người dùng không thấy cửa sổ nhấp nháy.
    /// </summary>
    public static Snapshot Grab(IReadOnlyCollection<nint> hidden)
    {
        const uint excludeFromCapture = 0x11;
        foreach (var window in hidden) SetWindowDisplayAffinity(window, excludeFromCapture);
        try
        {
            if (hidden.Count > 0)
            {
                // Chờ Windows vẽ lại khung hình không có các cửa sổ này
                for (var i = 0; i < 3; i++) _ = DwmFlush();
            }
            var bounds = new PixelRect(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79));
            var windows = ListWindows();
            return new Snapshot(Copy(bounds), bounds, ListMonitors(), windows);
        }
        finally
        {
            foreach (var window in hidden) SetWindowDisplayAffinity(window, 0);
        }
    }

    public static (int X, int Y) Cursor() => GetCursorPos(out var p) ? (p.X, p.Y) : (0, 0);

    /// <summary>Đặt cửa sổ phủ đúng một vùng điểm ảnh và nằm trên cùng.</summary>
    public static void Cover(nint window, PixelRect area)
    {
        const uint noActivate = 0x10;
        SetWindowPos(window, -1, area.X, area.Y, area.Width, area.Height, noActivate);
    }

    /// <summary>Cửa sổ phụ lúc quay: không lấy tiêu điểm khi bấm và không xuất hiện trong video.</summary>
    public static void MakeOverlay(nint window, bool clickThrough)
    {
        const int extendedStyle = -20, transparent = 0x20, toolWindow = 0x80, noActivate = 0x08000000;
        const uint excludeFromCapture = 0x11;
        _ = SetWindowLong(window, extendedStyle, GetWindowLong(window, extendedStyle) | toolWindow | noActivate | (clickThrough ? transparent : 0));
        SetWindowDisplayAffinity(window, excludeFromCapture);
    }

    public static (int Width, int Height) SizeOf(nint window) =>
        GetWindowRect(window, out var r) ? (r.Right - r.Left, r.Bottom - r.Top) : (0, 0);

    public static void MoveTo(nint window, int x, int y)
    {
        const uint noSize = 0x1, noActivate = 0x10;
        SetWindowPos(window, -1, x, y, 0, 0, noSize | noActivate);
    }

    private static BitmapSource Copy(PixelRect bounds)
    {
        const uint sourceCopy = 0x00CC0020;
        nint screen = GetDC(0), memory = 0, bitmap = 0, old = 0;
        try
        {
            memory = CreateCompatibleDC(screen);
            bitmap = CreateCompatibleBitmap(screen, bounds.Width, bounds.Height);
            if (memory == 0 || bitmap == 0) throw new Win32Exception("Windows không cấp được bộ nhớ ảnh");
            old = SelectObject(memory, bitmap);
            if (!BitBlt(memory, 0, 0, bounds.Width, bounds.Height, screen, bounds.X, bounds.Y, sourceCopy))
                throw new Win32Exception();
            SelectObject(memory, old);
            old = 0;
            var image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally
        {
            if (old != 0) SelectObject(memory, old);
            if (bitmap != 0) DeleteObject(bitmap);
            if (memory != 0) DeleteDC(memory);
            _ = ReleaseDC(0, screen);
        }
    }

    private static List<PixelRect> ListMonitors()
    {
        var found = new List<PixelRect>();
        EnumDisplayMonitors(0, 0, (nint _, nint _, ref Rect r, nint _) => { found.Add(r.ToPixels()); return true; }, 0);
        return found;
    }

    /// <summary>Cửa sổ nhìn thấy được của ứng dụng khác, từ trên xuống dưới.</summary>
    private static List<PixelRect> ListWindows()
    {
        const int extendedStyle = -20, transparent = 0x20, frameBounds = 9, cloaked = 14;
        var found = new List<PixelRect>();
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window) || IsIconic(window)) return true;
            GetWindowThreadProcessId(window, out var process);
            if (process == Environment.ProcessId) return true;
            if ((GetWindowLong(window, extendedStyle) & transparent) != 0) return true;
            if (DwmGetWindowAttribute(window, cloaked, out int isCloaked, sizeof(int)) == 0 && isCloaked != 0) return true;
            var name = new StringBuilder(64);
            GetClassName(window, name, name.Capacity);
            if (name.ToString() is "Progman" or "WorkerW") return true;
            // Lấy khung nhìn thấy, không gồm viền vô hình để kéo cỡ
            if (DwmGetWindowAttribute(window, frameBounds, out Rect r, Marshal.SizeOf<Rect>()) != 0 && !GetWindowRect(window, out r)) return true;
            var area = r.ToPixels();
            if (area.Width > 8 && area.Height > 8) found.Add(area);
            return true;
        }, 0);
        return found;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly PixelRect ToPixels() => new(Left, Top, Right - Left, Bottom - Top);
    }

    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }

    private delegate bool MonitorCallback(nint monitor, nint dc, ref Rect area, nint data);
    private delegate bool WindowCallback(nint window, nint data);

    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(nint window, uint affinity);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorCallback callback, nint data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, nint data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32.dll")] private static extern int SetWindowLong(nint window, int index, int value);
    [DllImport("user32.dll")] private static extern int GetWindowLong(nint window, int index);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Rect area);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, StringBuilder name, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out Rect value, int size);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern bool BitBlt(nint target, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
}
