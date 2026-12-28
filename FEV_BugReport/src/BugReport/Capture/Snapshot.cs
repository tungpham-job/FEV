using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Fev.BugReport.Capture;

public enum CaptureMode { Region, Window, Screen, Video }

/// <summary>Hình chữ nhật theo điểm ảnh thật của màn hình ảo, không phụ thuộc tỷ lệ DPI.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    [JsonIgnore] public int Right => X + Width;
    [JsonIgnore] public int Bottom => Y + Height;
    [JsonIgnore] public bool IsEmpty => Width <= 0 || Height <= 0;

    public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;

    public PixelRect Intersect(PixelRect other)
    {
        int left = Math.Max(X, other.X), top = Math.Max(Y, other.Y);
        return new PixelRect(left, top, Math.Max(0, Math.Min(Right, other.Right) - left), Math.Max(0, Math.Min(Bottom, other.Bottom) - top));
    }

    /// <summary>Vùng gồm cả hai điểm đầu và cuối, kéo theo hướng nào cũng được.</summary>
    public static PixelRect Between(int x1, int y1, int x2, int y2) =>
        new(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1) + 1, Math.Abs(y2 - y1) + 1);
}

/// <summary>Ảnh đứng yên của mọi màn hình tại một thời điểm, kèm vị trí màn hình và cửa sổ lúc đó.</summary>
public sealed record Snapshot(
    BitmapSource Image, PixelRect Bounds, IReadOnlyList<PixelRect> Monitors, IReadOnlyList<PixelRect> Windows)
{
    /// <summary>Cắt ra ảnh riêng, không giữ tham chiếu tới ảnh toàn màn hình. Null nếu nằm ngoài màn hình.</summary>
    public BitmapSource? Crop(PixelRect area)
    {
        var part = area.Intersect(Bounds);
        if (part.IsEmpty) return null;
        var cropped = new CroppedBitmap(Image, new Int32Rect(part.X - Bounds.X, part.Y - Bounds.Y, part.Width, part.Height));
        var copy = new WriteableBitmap(new FormatConvertedBitmap(cropped, PixelFormats.Bgr24, null, 0));
        copy.Freeze();
        return copy;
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

    /// <summary>Cửa sổ trên cùng tại điểm này; danh sách đã xếp từ trên xuống dưới.</summary>
    public PixelRect? WindowAt(int x, int y)
    {
        foreach (var window in Windows)
            if (window.Contains(x, y)) return window.Intersect(Bounds);
        return null;
    }

    public PixelRect MonitorAt(int x, int y)
    {
        foreach (var monitor in Monitors)
            if (monitor.Contains(x, y)) return monitor;
        return Monitors[0];
    }
}
