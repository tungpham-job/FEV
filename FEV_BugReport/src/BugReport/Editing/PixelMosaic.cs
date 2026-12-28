using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fev.BugReport.Models;

namespace Fev.BugReport.Editing;

/// <summary>Thay một vùng ảnh bằng các ô lớn, mỗi ô một màu trung bình.</summary>
public static class PixelMosaic
{
    // Kéo một hình thì cả ảnh được vẽ lại, nên giữ kết quả của các vùng không đổi. Ảnh bị thu hồi thì phần này mất theo
    private static readonly ConditionalWeakTable<BitmapSource, Dictionary<(Rect, double), BitmapSource>> Cache = [];

    public static void Draw(DrawingContext target, ShotImage image, Rect area, double block)
    {
        area.Intersect(new Rect(0, 0, image.Width, image.Height));
        if (area.IsEmpty || area.Width <= 0 || area.Height <= 0) return;
        var known = Cache.GetOrCreateValue(image.Bitmap);
        BitmapSource? mosaic;
        lock (known)
        {
            if (!known.TryGetValue((area, block), out mosaic))
            {
                if (known.Count >= 32) known.Clear();
                known[(area, block)] = mosaic = Build(image, area, block);
            }
        }
        var group = new DrawingGroup();
        RenderOptions.SetBitmapScalingMode(group, BitmapScalingMode.NearestNeighbor);
        group.Children.Add(new ImageDrawing(mosaic, area));
        group.Freeze();
        target.DrawDrawing(group);
    }

    private static BitmapSource Build(ShotImage image, Rect area, double block)
    {
        // Ảnh nhỏ trong danh sách có ít điểm ảnh hơn cỡ gốc
        double scaleX = (double)image.Bitmap.PixelWidth / image.Width, scaleY = (double)image.Bitmap.PixelHeight / image.Height;
        int left = Math.Clamp((int)(area.X * scaleX), 0, image.Bitmap.PixelWidth - 1), top = Math.Clamp((int)(area.Y * scaleY), 0, image.Bitmap.PixelHeight - 1);
        var width = Math.Clamp((int)Math.Ceiling(area.Right * scaleX) - left, 1, image.Bitmap.PixelWidth - left);
        var height = Math.Clamp((int)Math.Ceiling(area.Bottom * scaleY) - top, 1, image.Bitmap.PixelHeight - top);
        var source = new byte[width * height * 4];
        new FormatConvertedBitmap(new CroppedBitmap(image.Bitmap, new Int32Rect(left, top, width, height)), PixelFormats.Bgr32, null, 0)
            .CopyPixels(source, width * 4, 0);

        int columns = Math.Clamp((int)Math.Round(area.Width / block), 1, width), rows = Math.Clamp((int)Math.Round(area.Height / block), 1, height);
        var result = new byte[columns * rows * 4];
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                int x1 = width * column / columns, x2 = width * (column + 1) / columns, y1 = height * row / rows, y2 = height * (row + 1) / rows;
                long blue = 0, green = 0, red = 0;
                for (var y = y1; y < y2; y++)
                {
                    for (var i = (y * width + x1) * 4; i < (y * width + x2) * 4; i += 4)
                    {
                        blue += source[i];
                        green += source[i + 1];
                        red += source[i + 2];
                    }
                }
                var count = (x2 - x1) * (y2 - y1);
                var at = (row * columns + column) * 4;
                result[at] = (byte)(blue / count);
                result[at + 1] = (byte)(green / count);
                result[at + 2] = (byte)(red / count);
            }
        }
        var mosaic = BitmapSource.Create(columns, rows, 96, 96, PixelFormats.Bgr32, null, result, columns * 4);
        mosaic.Freeze();
        return mosaic;
    }
}
