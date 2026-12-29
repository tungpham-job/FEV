using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Fev.PdfUtility.Views;

/// <summary>
/// Đưa cho Windows icon đúng cỡ đang hiện, để không phải co giãn (co giãn làm icon mờ).
/// WPF luôn đưa ảnh 32 px cho taskbar, trong khi taskbar Windows 10 / 11 ở màn hình 100% vẽ 24 px.
/// Ở đây chọn ảnh trong app.ico theo tỉ lệ màn hình: taskbar 24 px, thanh tiêu đề 16 px (nhân theo tỉ lệ).
/// </summary>
internal static class WindowIcon
{
    private const int WmSetIcon = 0x0080;
    private const int IconSmall = 0;
    private const int IconBig = 1;

    private static readonly Uri Source = new("pack://application:,,,/FEV_PdfUtility;component/Assets/app.ico");
    private static byte[]? _file;
    private static readonly Dictionary<IntPtr, (IntPtr Big, IntPtr Small)> Handles = [];

    /// <summary>Gắn icon cho cửa sổ ngay khi có handle và mỗi lần đổi tỉ lệ màn hình (kéo sang màn hình khác).</summary>
    public static void Attach(Window window)
    {
        window.SourceInitialized += (_, _) => Apply(window);
        window.DpiChanged += (_, _) => Apply(window);
        window.Closed += (_, _) => Release(new WindowInteropHelper(window).Handle);
    }

    private static void Apply(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        var scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
        var big = Load((int)Math.Round(24 * scale));
        var small = Load((int)Math.Round(16 * scale));
        if (big == IntPtr.Zero || small == IntPtr.Zero) return;
        SendMessage(handle, WmSetIcon, IconBig, big);
        SendMessage(handle, WmSetIcon, IconSmall, small);
        Release(handle);
        Handles[handle] = (big, small);
    }

    private static void Release(IntPtr handle)
    {
        if (!Handles.Remove(handle, out var old)) return;
        DestroyIcon(old.Big);
        DestroyIcon(old.Small);
    }

    /// <summary>Ảnh vừa đúng cỡ, không có thì ảnh nhỏ nhất lớn hơn (thu nhỏ vẫn nét hơn phóng to).</summary>
    private static IntPtr Load(int size)
    {
        try
        {
            if (_file is null)
            {
                using var stream = Application.GetResourceStream(Source)!.Stream;
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                _file = copy.ToArray();
            }
            var file = _file;
            int count = BitConverter.ToUInt16(file, 4), best = -1, bestSize = 0;
            for (var i = 0; i < count; i++)
            {
                var entry = 6 + 16 * i;
                var width = file[entry] == 0 ? 256 : file[entry];
                var better = best < 0 || (width >= size ? bestSize < size || width < bestSize : bestSize < size && width > bestSize);
                if (!better) continue;
                best = i;
                bestSize = width;
            }
            if (best < 0) return IntPtr.Zero;
            var at = 6 + 16 * best;
            var length = BitConverter.ToInt32(file, at + 8);
            var offset = BitConverter.ToInt32(file, at + 12);
            var bits = new byte[length];
            Array.Copy(file, offset, bits, 0, length);
            return CreateIconFromResourceEx(bits, length, true, 0x00030000, size, size, 0);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException)
        {
            // Không đọc được icon thì để icon mặc định của WPF, không chặn việc mở cửa sổ
            return IntPtr.Zero;
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, int wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreateIconFromResourceEx(byte[] bits, int length, bool icon, int version, int width, int height, int flags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);
}
