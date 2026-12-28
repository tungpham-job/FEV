using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Fev.BugReport.Capture;

/// <summary>Chép liên tục một vùng màn hình, kèm con trỏ chuột, vào một vùng nhớ cố định.</summary>
public sealed class FrameSource : IDisposable
{
    private readonly PixelRect _area;
    private readonly nint _screen;
    private readonly nint _memory;
    private readonly nint _bitmap;
    private readonly nint _old;

    public FrameSource(PixelRect area, int width, int height)
    {
        _area = area;
        Width = width;
        Height = height;
        // Chiều cao dương: dòng dưới cùng nằm trước, đúng thứ tự Mp4Writer cần
        var header = new BitmapHeader { Size = Marshal.SizeOf<BitmapHeader>(), Width = width, Height = height, Planes = 1, Bits = 32 };
        _screen = GetDC(0);
        _memory = CreateCompatibleDC(_screen);
        _bitmap = CreateDIBSection(_memory, ref header, 0, out var pixels, 0, 0);
        if (_memory == 0 || _bitmap == 0)
        {
            Dispose();
            throw new Win32Exception("Windows không cấp được bộ nhớ ảnh");
        }
        Pixels = pixels;
        _old = SelectObject(_memory, _bitmap);
        const int halftone = 4;
        SetStretchBltMode(_memory, halftone);
    }

    public int Width { get; }
    public int Height { get; }
    public nint Pixels { get; }
    public int Bytes => Width * Height * 4;

    /// <summary>False khi Windows tạm không cho chụp, ví dụ lúc khoá màn hình; khung hình trước được giữ nguyên.</summary>
    public bool Grab()
    {
        const uint sourceCopy = 0x00CC0020;
        var done = Width == _area.Width && Height == _area.Height
            ? BitBlt(_memory, 0, 0, Width, Height, _screen, _area.X, _area.Y, sourceCopy)
            : StretchBlt(_memory, 0, 0, Width, Height, _screen, _area.X, _area.Y, _area.Width, _area.Height, sourceCopy);
        if (done) DrawCursor();
        GdiFlush();
        return done;
    }

    public BitmapSource ToImage()
    {
        var stride = Width * 4;
        var rows = new byte[Bytes];
        for (var y = 0; y < Height; y++) Marshal.Copy(Pixels + (Height - 1 - y) * stride, rows, y * stride, stride);
        var image = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgr32, null, rows, stride);
        image.Freeze();
        return image;
    }

    public void Dispose()
    {
        if (_old != 0) SelectObject(_memory, _old);
        if (_bitmap != 0) DeleteObject(_bitmap);
        if (_memory != 0) DeleteDC(_memory);
        if (_screen != 0) _ = ReleaseDC(0, _screen);
    }

    private void DrawCursor()
    {
        const int showing = 1, normal = 3;
        var cursor = new CursorInfo { Size = Marshal.SizeOf<CursorInfo>() };
        if (!GetCursorInfo(ref cursor) || (cursor.Flags & showing) == 0 || !GetIconInfo(cursor.Handle, out var icon)) return;
        var x = (int)((long)(cursor.X - _area.X) * Width / _area.Width) - icon.HotX;
        var y = (int)((long)(cursor.Y - _area.Y) * Height / _area.Height) - icon.HotY;
        DrawIconEx(_memory, x, y, cursor.Handle, 0, 0, 0, 0, normal);
        if (icon.Mask != 0) DeleteObject(icon.Mask);
        if (icon.Color != 0) DeleteObject(icon.Color);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public int Size, Width, Height;
        public short Planes, Bits;
        public int Compression, ImageSize, PerMeterX, PerMeterY, Used, Important;
    }

    [StructLayout(LayoutKind.Sequential)] private struct CursorInfo { public int Size, Flags; public nint Handle; public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct IconInfo { public int IsIcon, HotX, HotY; public nint Mask, Color; }

    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("user32.dll")] private static extern bool GetCursorInfo(ref CursorInfo cursor);
    [DllImport("user32.dll")] private static extern bool GetIconInfo(nint icon, out IconInfo info);
    [DllImport("user32.dll")] private static extern bool DrawIconEx(nint dc, int x, int y, nint icon, int width, int height, int step, nint brush, int flags);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateDIBSection(nint dc, ref BitmapHeader header, uint usage, out nint pixels, nint section, uint offset);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(nint dc, int mode);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(nint target, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);
    [DllImport("gdi32.dll")] private static extern bool StretchBlt(nint target, int x, int y, int width, int height, nint source, int sourceX, int sourceY, int sourceWidth, int sourceHeight, uint operation);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
}