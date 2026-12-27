using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using FuruToolLauncher.Core;
using PixelFormats = System.Windows.Media.PixelFormats;

namespace FuruToolLauncher.UI;

/// <summary>
/// Ảnh mờ của phần màn hình phía sau launcher, chụp khi mở và chụp lại khi phía sau thay đổi. Không dùng Acrylic có sẵn của Windows,
/// vì nó thành màu đặc khi máy tắt Transparency effects, bật tiết kiệm pin hoặc cửa sổ không được chọn.
/// </summary>
public static class Backdrop
{
    // Ảnh thu nhỏ còn chừng này dòng: vừa đủ cho ảnh mờ, chỉ tốn khoảng 0,1 MB
    private const int Rows = 130;
    private const int BlurRadius = 2;
    private const int BlurPasses = 3;
    // Hai lần chụp cùng lúc thì lần xong trước sẽ cho cửa sổ hiện lại trong ảnh của lần kia
    private static readonly Lock Gate = new();

    /// <param name="hidden">Cửa sổ đang hiện cần loại khỏi ảnh chụp; Zero nếu chưa hiện.</param>
    /// <returns>null nếu không chụp được, khi đó nền chỉ trong suốt như bình thường.</returns>
    public static BitmapSource? Capture(Rectangle area, IntPtr hidden)
    {
        if (hidden == IntPtr.Zero) return Capture(area);
        lock (Gate) return CaptureWithout(area, hidden);
    }

    /// <summary>Số đại diện cho vị trí và thứ tự các cửa sổ đang hiện; đổi khi có cửa sổ được mở, đóng, di chuyển hoặc đưa lên trước.</summary>
    public static int WindowLayout(IntPtr except)
    {
        var hash = new HashCode();
        NativeMethods.EnumWindows((handle, _) =>
        {
            if (handle == except || !NativeMethods.IsWindowVisible(handle) || !NativeMethods.GetWindowRect(handle, out NativeMethods.RECT rect)) return true;
            hash.Add(handle);
            hash.Add(rect);
            return true;
        }, IntPtr.Zero);
        return hash.ToHashCode();
    }

    /// <summary>Hai ảnh giống hệt nhau thì không cần thay, vì mỗi lần thay là cả launcher phải vẽ lại.</summary>
    public static bool SamePixels(BitmapSource a, BitmapSource? b)
    {
        if (b is null || a.PixelWidth != b.PixelWidth || a.PixelHeight != b.PixelHeight || a.Format != b.Format) return false;
        int stride = a.PixelWidth * 4;
        byte[] first = new byte[stride * a.PixelHeight], second = new byte[first.Length];
        a.CopyPixels(first, stride, 0);
        b.CopyPixels(second, stride, 0);
        return first.AsSpan().SequenceEqual(second);
    }

    private static BitmapSource? CaptureWithout(Rectangle area, IntPtr hidden)
    {
        if (!NativeMethods.SetWindowDisplayAffinity(hidden, NativeMethods.WDA_EXCLUDEFROMCAPTURE)) return null;
        try
        {
            // Đợi Windows vẽ lại màn hình không có cửa sổ này
            _ = NativeMethods.DwmFlush();
            _ = NativeMethods.DwmFlush();
            return Capture(area);
        }
        finally
        {
            NativeMethods.SetWindowDisplayAffinity(hidden, NativeMethods.WDA_NONE);
        }
    }

    private static BitmapSource? Capture(Rectangle area)
    {
        try
        {
            return CaptureCore(area);
        }
        catch (Exception ex) when (ex is ExternalException or ArgumentException)
        {
            Log.Write("Không chụp được nền để làm mờ", ex);
            return null;
        }
    }

    private static BitmapSource? CaptureCore(Rectangle area)
    {
        int height = Math.Min(Rows, area.Height), width = Math.Max(1, area.Width * height / area.Height);
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        if (!CopyScreen(bitmap, area)) return null;

        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, bitmap.PixelFormat);
        var pixels = new byte[data.Stride * height];
        Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        bitmap.UnlockBits(data);

        var buffer = new byte[pixels.Length];
        for (int i = 0; i < BlurPasses; i++)
        {
            Blur(pixels, buffer, height, data.Stride, width, 4);
            Blur(buffer, pixels, width, 4, height, data.Stride);
        }
        BitmapSource image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, data.Stride);
        image.Freeze();
        return image;
    }

    private static bool CopyScreen(Bitmap target, Rectangle area)
    {
        IntPtr screen = NativeMethods.GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) return false;
        try
        {
            using Graphics graphics = Graphics.FromImage(target);
            IntPtr dc = graphics.GetHdc();
            try
            {
                // HALFTONE lấy trung bình các pixel, nên thu nhỏ đã là một phần của việc làm mờ
                _ = NativeMethods.SetStretchBltMode(dc, NativeMethods.HALFTONE);
                return NativeMethods.StretchBlt(dc, 0, 0, target.Width, target.Height, screen, area.X, area.Y, area.Width, area.Height, NativeMethods.SRCCOPY);
            }
            finally
            {
                graphics.ReleaseHdc(dc);
            }
        }
        finally
        {
            _ = NativeMethods.ReleaseDC(IntPtr.Zero, screen);
        }
    }

    /// <summary>Lấy trung bình các pixel lân cận theo một chiều; pixel ở mép được lặp lại.</summary>
    private static void Blur(byte[] from, byte[] to, int lines, int lineStep, int count, int step)
    {
        for (int line = 0; line < lines; line++)
        for (int channel = 0; channel < 3; channel++)
        {
            int start = line * lineStep + channel, sum = 0;
            int At(int i) => from[start + Math.Clamp(i, 0, count - 1) * step];
            for (int i = -BlurRadius; i <= BlurRadius; i++) sum += At(i);
            for (int i = 0; i < count; i++)
            {
                to[start + i * step] = (byte)(sum / (2 * BlurRadius + 1));
                sum += At(i + BlurRadius + 1) - At(i - BlurRadius);
            }
        }
    }
}