using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Fev.PdfUtility.Services;

/// <summary>
/// Chụp một vùng của trang thành ảnh. Trang được dựng đúng như khi lưu (vùng in, khổ, xoay, che, header/footer, comment)
/// thành một file PDF trong bộ nhớ, rồi vẽ vùng cần lấy ở độ phân giải bất kỳ. Không đụng tới file nào.
/// </summary>
public static class PageCapture
{
    /// <summary>Ảnh lớn hơn số điểm này thì không làm (mỗi điểm tốn 3 byte bộ nhớ, và khó dán đi đâu).</summary>
    public const double MaxPixels = 100e6;

    /// <summary>Cạnh một mảnh khi vẽ: bộ vẽ dự phòng của Windows không vẽ được một lần ảnh quá rộng.</summary>
    private const int Tile = 4096;

    public static async Task<byte[]> BuildAsync(PdfSource source, ExportPage page)
    {
        var ready = (await MaskWork.WithImagesAsync(source, [page], null, default))[0];
        var done = new TaskCompletionSource<byte[]>();
        // Như khi lưu: PDFsharp bản WPF dùng font của WPF nên ghi trên luồng STA
        var thread = new Thread(() =>
        {
            try
            {
                using var session = new PdfExport.Session();
                done.SetResult(PdfExport.SaveToBytes(ready, source.PasswordOf, session));
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return await done.Task;
    }

    /// <summary>Cỡ ảnh (điểm ảnh) của vùng <paramref name="area"/> (point) ở <paramref name="scale"/> điểm ảnh mỗi point.</summary>
    public static (int Width, int Height) PixelsOf(Rect area, double scale) =>
        (Math.Max(1, (int)Math.Round(area.Width * scale)), Math.Max(1, (int)Math.Round(area.Height * scale)));

    /// <summary>Ảnh của vùng. DPI ghi theo độ phân giải, nên chèn vào Excel / mail ra đúng cỡ thật.</summary>
    public static async Task<BitmapSource> RenderAsync(byte[] pdf, Rect area, double scale)
    {
        var (width, height) = PixelsOf(area, scale);
        if ((double)width * height > MaxPixels) throw new InvalidOperationException("Ảnh quá lớn.");
        var image = new WriteableBitmap(width, height, 72 * scale, 72 * scale, PixelFormats.Bgr24, null);
        for (var top = 0; top < height; top += Tile)
        {
            for (var left = 0; left < width; left += Tile)
            {
                int w = Math.Min(Tile, width - left), h = Math.Min(Tile, height - top);
                var part = new Rect(area.X + left / scale, area.Y + top / scale, w / scale, h / scale);
                var piece = await PdfSource.RenderBytesAsync(pdf, part, scale) ?? throw new InvalidDataException("Không vẽ được vùng đã chọn.");
                var flat = new FormatConvertedBitmap(piece, PixelFormats.Bgr24, null, 0);
                int pw = Math.Min(w, flat.PixelWidth), ph = Math.Min(h, flat.PixelHeight);
                var data = new byte[pw * 3 * ph];
                flat.CopyPixels(new Int32Rect(0, 0, pw, ph), data, pw * 3, 0);
                image.WritePixels(new Int32Rect(left, top, pw, ph), data, pw * 3, 0);
            }
        }
        image.Freeze();
        return image;
    }

    public static void SavePng(BitmapSource image, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
