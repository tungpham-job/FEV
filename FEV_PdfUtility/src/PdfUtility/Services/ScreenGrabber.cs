using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Fev.PdfUtility.Services;

/// <summary>Hình chữ nhật theo điểm ảnh thật của màn hình ảo, không phụ thuộc tỷ lệ DPI.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;
}

/// <summary>Ảnh đứng yên của mọi màn hình tại một thời điểm, kèm vị trí từng màn hình.</summary>
public sealed record ScreenShot(BitmapSource Image, PixelRect Bounds, IReadOnlyList<PixelRect> Monitors)
{
    /// <summary>Cắt phần ảnh của một màn hình.</summary>
    public BitmapSource Crop(PixelRect area)
    {
        var cropped = new CroppedBitmap(Image, new Int32Rect(area.X - Bounds.X, area.Y - Bounds.Y, area.Width, area.Height));
        cropped.Freeze();
        return cropped;
    }

    /// <summary>Màu của một điểm, dạng #RRGGBB. Null nếu nằm ngoài màn hình.</summary>
    public string? ColorAt(int x, int y)
    {
        if (!Bounds.Contains(x, y)) return null;
        var point = new FormatConvertedBitmap(new CroppedBitmap(Image, new Int32Rect(x - Bounds.X, y - Bounds.Y, 1, 1)), PixelFormats.Bgr32, null, 0);
        var bytes = new byte[4];
        point.CopyPixels(bytes, 4, 0);
        return $"#{bytes[2]:X2}{bytes[1]:X2}{bytes[0]:X2}";
    }

    public PixelRect MonitorAt(int x, int y)
    {
        foreach (var monitor in Monitors)
            if (monitor.Contains(x, y)) return monitor;
        return Monitors[0];
    }
}

/// <summary>Gọi Windows để chụp màn hình cho ống hút màu (lấy từ FEV Bug Report). Toạ độ là điểm ảnh thật (PerMonitorV2).</summary>
public static class ScreenGrabber
{
    public static ScreenShot Grab()
    {
        var bounds = new PixelRect(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79));
        return new ScreenShot(Copy(bounds), bounds, ListMonitors());
    }

    public static (int X, int Y) Cursor() => GetCursorPos(out var p) ? (p.X, p.Y) : (0, 0);

    /// <summary>Đặt cửa sổ phủ đúng một vùng điểm ảnh và nằm trên cùng.</summary>
    public static void Cover(nint window, PixelRect area)
    {
        const uint noActivate = 0x10;
        SetWindowPos(window, -1, area.X, area.Y, area.Width, area.Height, noActivate);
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
        EnumDisplayMonitors(0, 0, (nint _, nint _, ref Rect r, nint _) =>
        {
            found.Add(new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top));
            return true;
        }, 0);
        return found;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }

    private delegate bool MonitorCallback(nint monitor, nint dc, ref Rect area, nint data);

    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorCallback callback, nint data);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern bool BitBlt(nint target, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
}
