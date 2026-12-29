using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fev.BugReport.Editing;
using Fev.BugReport.Models;

namespace Fev.BugReport.Video;

/// <summary>
/// Vẽ chú thích lên khung hình video, giống hệt cách vẽ trên ảnh (dùng chung ShotPainter):
/// vùng che dạng điểm ảnh tính trên chính khung hình, các hình còn lại (che tô màu, khung, mũi tên, chữ, số, ảnh chèn)
/// vẽ một lần thành lớp trong suốt rồi phủ lên từng khung hình. Khung hình là BGR 32 bit, dòng dưới cùng nằm trước.
/// Vẽ lớp phủ dùng WPF nên phải chạy trên luồng STA.
/// </summary>
public static class NoteOverlay
{
    /// <summary>Lớp phủ đã vẽ sẵn (BGRA nhân sẵn độ trong, dòng trên cùng trước) cho một nhóm chú thích.</summary>
    public sealed record Layer(byte[] Pixels, int Width, int Height, IReadOnlyList<(Mark Mark, double Opacity)> PixelMasks, double Unit);

    /// <summary>Đọc ảnh chèn; null khi không có hoặc không đọc được.</summary>
    public static BitmapSource? LoadImage(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException)
        {
            return null;
        }
    }

    /// <summary>Vẽ lớp phủ cho các chú thích đang hiện; có <paramref name="at"/> thì chú thích hiện dần, mờ dần theo thời điểm đó.</summary>
    public static Layer Build(IReadOnlyList<VideoNote> notes, int width, int height, Func<string, BitmapSource?> imageOf, TimeSpan? at = null)
    {
        var unit = ShotPainter.UnitOf(width, height);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
            Draw(context, notes, width, height, imageOf, at);
        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        var pixels = new byte[width * height * 4];
        target.CopyPixels(pixels, width * 4, 0);
        var masks = notes.Where(n => !n.IsImage && n.Mark is { Kind: MarkKind.Mask, IsPixel: true })
            .Select(n => (n.Mark, at is { } time ? n.OpacityAt(time) : 1.0)).ToList();
        return new Layer(pixels, width, height, masks, unit);
    }

    /// <summary>Vẽ các chú thích (trừ vùng che dạng điểm ảnh) lên một DrawingContext theo toạ độ khung video.</summary>
    public static void Draw(DrawingContext context, IReadOnlyList<VideoNote> notes, int width, int height, Func<string, BitmapSource?> imageOf, TimeSpan? at = null)
    {
        var unit = ShotPainter.UnitOf(width, height);
        double OpacityOf(VideoNote note) => at is { } time ? note.OpacityAt(time) : 1;
        // Ảnh chèn nằm dưới các hình vẽ, để khung, chữ vẽ chồng lên vẫn thấy
        foreach (var note in notes.Where(n => n.IsImage))
        {
            var opacity = OpacityOf(note);
            if (opacity <= 0 || imageOf(note.Image) is not { } image) continue;
            if (opacity < 1) context.PushOpacity(opacity);
            context.DrawImage(image, ShotPainter.BoundsOf(note.Mark, unit));
            if (opacity < 1) context.Pop();
        }
        var drawn = notes.Where(n => !n.IsImage && n.Mark is not { Kind: MarkKind.Mask, IsPixel: true }).ToArray();
        if (drawn.Length == 0) return;
        ShotPainter.Draw(context, new ShotImage(Transparent(1, 1), width, height), new ShotState(null, [.. drawn.Select(n => n.Mark)]),
            at is null ? null : i => OpacityOf(drawn[i]));
    }

    /// <summary>Khoá của nhóm chú thích tại một thời điểm: đổi khi nhóm đổi hoặc độ đậm đổi (bước 1/32), để chỉ vẽ lại lớp phủ khi cần.</summary>
    public static string KeyAt(IReadOnlyList<VideoNote> notes, TimeSpan at) =>
        string.Join("|", notes.Select(n => $"{n.Id}:{n.Mark.GetHashCode()}:{Math.Round(n.OpacityAt(at) * 32)}"));

    /// <summary>Phủ lớp đã vẽ lên khung hình: trước hết làm điểm ảnh các vùng che, rồi trộn lớp phủ theo độ trong.</summary>
    public static void Apply(Layer layer, byte[] frame)
    {
        int width = layer.Width, height = layer.Height;
        foreach (var (mask, opacity) in layer.PixelMasks)
            if (opacity > 0) Mosaic(frame, width, height, ShotPainter.BoundsOf(mask, layer.Unit), (int)Math.Max(4, 16 * layer.Unit), opacity);
        var source = layer.Pixels;
        for (var y = 0; y < height; y++)
        {
            var from = y * width * 4;
            var to = (height - 1 - y) * width * 4;
            for (var x = 0; x < width * 4; x += 4)
            {
                var alpha = source[from + x + 3];
                if (alpha == 0) continue;
                var keep = 255 - alpha;
                for (var c = 0; c < 3; c++)
                    frame[to + x + c] = (byte)(source[from + x + c] + (frame[to + x + c] * keep + 127) / 255);
            }
        }
    }

    /// <summary>Làm điểm ảnh một vùng (toạ độ tính từ trên xuống) của khung hình dòng dưới cùng trước; độ đậm dưới 1 thì trộn với hình gốc.</summary>
    private static void Mosaic(byte[] frame, int width, int height, Rect area, int block, double opacity = 1)
    {
        var left = Math.Clamp((int)Math.Floor(area.Left), 0, width);
        var right = Math.Clamp((int)Math.Ceiling(area.Right), 0, width);
        var top = Math.Clamp((int)Math.Floor(area.Top), 0, height);
        var bottom = Math.Clamp((int)Math.Ceiling(area.Bottom), 0, height);
        for (var by = top; by < bottom; by += block)
        {
            for (var bx = left; bx < right; bx += block)
            {
                int ey = Math.Min(by + block, bottom), ex = Math.Min(bx + block, right);
                long b = 0, g = 0, r = 0, count = 0;
                for (var y = by; y < ey; y++)
                {
                    var row = (height - 1 - y) * width * 4;
                    for (var x = bx; x < ex; x++)
                    {
                        var o = row + x * 4;
                        b += frame[o]; g += frame[o + 1]; r += frame[o + 2]; count++;
                    }
                }
                if (count == 0) continue;
                byte mb = (byte)(b / count), mg = (byte)(g / count), mr = (byte)(r / count);
                for (var y = by; y < ey; y++)
                {
                    var row = (height - 1 - y) * width * 4;
                    for (var x = bx; x < ex; x++)
                    {
                        var o = row + x * 4;
                        // Đang hiện dần, mờ dần: trộn ô vuông với hình gốc theo độ đậm
                        if (opacity >= 1)
                        {
                            frame[o] = mb; frame[o + 1] = mg; frame[o + 2] = mr;
                        }
                        else
                        {
                            frame[o] = (byte)(frame[o] + (mb - frame[o]) * opacity);
                            frame[o + 1] = (byte)(frame[o + 1] + (mg - frame[o + 1]) * opacity);
                            frame[o + 2] = (byte)(frame[o + 2] + (mr - frame[o + 2]) * opacity);
                        }
                    }
                }
            }
        }
    }

    private static BitmapSource Transparent(int width, int height)
    {
        var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, new byte[width * height * 4], width * 4);
        image.Freeze();
        return image;
    }
}
