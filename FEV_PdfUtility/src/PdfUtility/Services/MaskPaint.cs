using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fev.PdfUtility.Models;

namespace Fev.PdfUtility.Services;

/// <summary>Mảng điểm ảnh che một vùng: <see cref="Area"/> là chỗ đặt trên trang nguồn (point), điểm ảnh BGRA từng hàng từ trên xuống.</summary>
public sealed record MaskPixels(Rect Area, int Width, int Height, byte[] Bgra)
{
    /// <summary>Vùng không có gì để vẽ (nằm ngoài trang).</summary>
    public static readonly MaskPixels Nothing = new(Rect.Empty, 0, 0, []);

    /// <summary>Điểm ảnh RGB liền nhau (để ghi vào PDF).</summary>
    public byte[] Rgb()
    {
        var rgb = new byte[Width * Height * 3];
        for (int i = 0, j = 0; i < Bgra.Length; i += 4, j += 3)
        {
            rgb[j] = Bgra[i + 2];
            rgb[j + 1] = Bgra[i + 1];
            rgb[j + 2] = Bgra[i];
        }
        return rgb;
    }

    public BitmapSource ToBitmap()
    {
        var bitmap = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgra32, null, Bgra, Width * 4);
        bitmap.Freeze();
        return bitmap;
    }
}

/// <summary>
/// Tính điểm ảnh che cho cách "Tô theo nền xung quanh" và "Lấy nền bên cạnh" từ ảnh của trang.
/// Dùng chung cho ảnh xem trên màn hình và khi lưu (lúc lưu thì ảnh là phần trang được vẽ lại ở độ phân giải cao).
/// </summary>
public static class MaskPaint
{
    /// <summary>
    /// <paramref name="image"/> là ảnh của phần trang <paramref name="imageArea"/> (point, trang nguồn như khi xem).
    /// Null khi vùng nằm hẳn ngoài ảnh.
    /// </summary>
    public static MaskPixels? Paint(BitmapSource image, Rect imageArea, PageMask mask)
    {
        if (!mask.NeedsPixels || imageArea.Width <= 0 || imageArea.Height <= 0) return null;
        int iw = image.PixelWidth, ih = image.PixelHeight;
        double sx = iw / imageArea.Width, sy = ih / imageArea.Height;
        var x0 = Math.Max(0, (int)Math.Floor((mask.Area.Left - imageArea.Left) * sx));
        var y0 = Math.Max(0, (int)Math.Floor((mask.Area.Top - imageArea.Top) * sy));
        var x1 = Math.Min(iw, (int)Math.Ceiling((mask.Area.Right - imageArea.Left) * sx));
        var y1 = Math.Min(ih, (int)Math.Ceiling((mask.Area.Bottom - imageArea.Top) * sy));
        int w = x1 - x0, h = y1 - y0;
        if (w <= 0 || h <= 0) return null;
        var source = image.Format == PixelFormats.Bgra32 ? image : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var area = new Rect(imageArea.Left + x0 / sx, imageArea.Top + y0 / sy, w / sx, h / sy);

        if (mask.Method == MaskMethod.CopyNearby)
        {
            // Dời hẳn ra ngoài vùng thì dời ít nhất đúng số điểm ảnh của vùng, để làm tròn không chép lấn một hàng của vùng che
            static int Step(double offset, double size, int pixels, double scale)
            {
                var step = (int)Math.Round(offset * scale);
                return Math.Abs(offset) >= size - 0.01 ? Math.Sign(offset) * Math.Max(pixels, Math.Abs(step)) : step;
            }
            int dx = Step(mask.Offset.X, mask.Area.Width, w, sx), dy = Step(mask.Offset.Y, mask.Area.Height, h, sy);
            // Chỗ lấy nền ra ngoài trang thì tô theo nền xung quanh, không để vùng bị hở
            if (x0 + dx >= 0 && y0 + dy >= 0 && x1 + dx <= iw && y1 + dy <= ih)
                return new MaskPixels(area, w, h, Read(source, x0 + dx, y0 + dy, w, h));
        }

        // Vòng điểm ảnh ngay ngoài vùng; vùng chạm mép ảnh thì bỏ phía đó
        int rx0 = Math.Max(0, x0 - 1), ry0 = Math.Max(0, y0 - 1), rx1 = Math.Min(iw, x1 + 1), ry1 = Math.Min(ih, y1 + 1);
        int rw = rx1 - rx0, rh = ry1 - ry0;
        var ring = Read(source, rx0, ry0, rw, rh);
        bool hasL = x0 > 0, hasR = x1 < iw, hasT = y0 > 0, hasB = y1 < ih;
        // Vùng phủ hết trang: không còn nền để lấy màu
        if (!hasL && !hasR && !hasT && !hasB) return new MaskPixels(area, w, h, Enumerable.Repeat((byte)255, w * h * 4).ToArray());
        int At(int x, int y) => ((y - ry0) * rw + (x - rx0)) * 4;

        // Độ "hạt" của nền (bản scan, giấy): chênh lệch trung bình giữa hai điểm liền nhau ở mép, để vùng tô không phẳng lì
        double diff = 0;
        var count = 0;
        void Edge(bool has, int fx, int fy, int stepX, int stepY, int n)
        {
            if (!has) return;
            for (var k = 1; k < n; k++)
            {
                int a = At(fx + stepX * k, fy + stepY * k), b = At(fx + stepX * (k - 1), fy + stepY * (k - 1));
                diff += (Math.Abs(ring[a] - ring[b]) + Math.Abs(ring[a + 1] - ring[b + 1]) + Math.Abs(ring[a + 2] - ring[b + 2])) / 3.0;
                count++;
            }
        }
        Edge(hasT, x0, y0 - 1, 1, 0, w);
        Edge(hasB, x0, y1, 1, 0, w);
        Edge(hasL, x0 - 1, y0, 0, 1, h);
        Edge(hasR, x1, y0, 0, 1, h);
        var grain = count > 0 ? Math.Min(10, diff / count) : 0;
        var seed = (uint)(mask.Group * 7919 + x0 * 31 + y0 * 17) | 1u;
        double Noise()
        {
            seed ^= seed << 13;
            seed ^= seed >> 17;
            seed ^= seed << 5;
            return (seed / (double)uint.MaxValue - 0.5) * grain;
        }

        var result = new byte[w * h * 4];
        for (var j = 0; j < h; j++)
        {
            for (var i = 0; i < w; i++)
            {
                int x = x0 + i, y = y0 + j;
                double r = 0, g = 0, b = 0, sum = 0;
                void Take(bool has, int px, int py, double distance)
                {
                    if (!has) return;
                    var weight = 1 / distance;
                    var p = At(px, py);
                    b += ring[p] * weight;
                    g += ring[p + 1] * weight;
                    r += ring[p + 2] * weight;
                    sum += weight;
                }
                Take(hasL, x0 - 1, y, i + 1);
                Take(hasR, x1, y, w - i);
                Take(hasT, x, y0 - 1, j + 1);
                Take(hasB, x, y1, h - j);
                var n = Noise();
                var o = (j * w + i) * 4;
                result[o] = (byte)Math.Clamp(b / sum + n, 0, 255);
                result[o + 1] = (byte)Math.Clamp(g / sum + n, 0, 255);
                result[o + 2] = (byte)Math.Clamp(r / sum + n, 0, 255);
                result[o + 3] = 255;
            }
        }
        return new MaskPixels(area, w, h, result);
    }

    private static byte[] Read(BitmapSource image, int x, int y, int w, int h)
    {
        var data = new byte[w * h * 4];
        image.CopyPixels(new Int32Rect(x, y, w, h), data, w * 4, 0);
        return data;
    }
}
