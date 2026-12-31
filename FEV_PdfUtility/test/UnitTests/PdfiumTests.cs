using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fev.PdfUtility.Services;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

internal static partial class Program
{
    /// <summary>Vẽ bằng PDFium: cùng cỡ và cùng hình với bộ vẽ Windows; PDFium gặp sự cố thì bộ vẽ Windows vẽ thay.</summary>
    private static void PdfiumRender()
    {
        // Trang thường, trang có /Rotate, trang có CropBox nhỏ hơn trang: ô đen ở một góc để lộ ra nếu lệch hay xoay sai
        var path = Path.Combine(_root, "pdfium.pdf");
        using (var doc = new PdfDocument())
        {
            for (var i = 0; i < 3; i++)
            {
                var page = doc.AddPage();
                page.Width = XUnit.FromPoint(600);
                page.Height = XUnit.FromPoint(400);
                using (var g = XGraphics.FromPdfPage(page)) g.DrawRectangle(XBrushes.Black, 60, 60, 120, 80);
                if (i == 1) page.Rotate = 90;
                if (i == 2) page.CropBox = new PdfRectangle(new XPoint(30, 40), new XPoint(530, 380));
            }
            doc.Save(path);
        }

        var source = new PdfSource();
        var sizes = Run(source.OpenAsync(path));
        for (var i = 0; i < 3; i++)
        {
            var fast = Run(source.RenderAsync(path, i, 500, PdfEngine.Pdfium));
            var windows = Run(source.RenderAsync(path, i, 500, PdfEngine.Windows));
            Check(fast is not null, $"PDFium không vẽ được trang {i + 1}");
            SameImage(fast!, windows!, $"trang {i + 1}");

            var area = new Rect(sizes[i].Width / 8, sizes[i].Height / 8, sizes[i].Width / 3, sizes[i].Height / 3);
            SameImage(Run(source.RenderAreaAsync(path, i, area, 3, PdfEngine.Pdfium))!, Run(source.RenderAreaAsync(path, i, area, 3, PdfEngine.Windows))!, $"một phần trang {i + 1}");
        }

        // Phóng sâu trên trang lớn: toạ độ vẽ rất lớn vẫn phải ra hình
        var deep = Run(source.RenderAreaAsync(path, 0, new Rect(100, 90, 8, 6), 64, PdfEngine.Pdfium));
        Check(deep is { PixelWidth: 512, PixelHeight: 384 } && Dark(deep) > 0.99, "phóng 6400% giữa ô đen");

        // PDFium không dùng được: Auto vẫn ra hình như bộ vẽ Windows
        var bytes = File.ReadAllBytes(path);
        PdfiumDocument.Disabled = true;
        try
        {
            Check(Run(source.RenderAsync(path, 0, 500, PdfEngine.Pdfium)) is null, "đã tắt PDFium mà vẫn vẽ");
            var spare = Run(source.RenderAsync(path, 0, 500));
            Check(spare is not null, "dự phòng: không vẽ được trang");
            SameImage(spare!, Run(source.RenderAsync(path, 0, 500, PdfEngine.Windows))!, "dự phòng");
            Check(Run(source.RenderAreaAsync(path, 0, new Rect(0, 0, 100, 100), 2)) is not null, "dự phòng: một phần trang");
            Check(Run(PdfSource.RenderBytesAsync(bytes, 300)) is not null, "dự phòng: trang trong bộ nhớ");
        }
        finally
        {
            PdfiumDocument.Disabled = false;
        }

        // File PDFium không đọc được, và khổ trang lệch với khổ đang dùng: đều trả null để bộ vẽ Windows làm
        using (var broken = new PdfiumDocument("không phải PDF"u8.ToArray(), null))
            Check(Run(broken.RenderAsync(0, null, null, 200)) is null, "file hỏng");
        using (var other = new PdfiumDocument(bytes, null))
        {
            Check(Run(other.RenderAsync(0, new Size(300, 400), null, 200)) is null, "khổ lệch");
            Check(Run(other.RenderAsync(9, null, null, 200)) is null, "trang không có");
            Check(Run(other.RenderAsync(0, sizes[0], null, 200)) is not null, "sau lỗi vẫn vẽ được trang đúng");
        }

        // File khoá AES-256: PDFium tự mở bằng mật khẩu
        var locked = MakeLocked("aes.pdf", "matkhau", aes256: true);
        var reader = new PdfSource();
        Run(reader.OpenAsync(locked, "matkhau"));
        Check(Run(reader.RenderAsync(locked, 0, 300, PdfEngine.Pdfium)) is not null, "PDFium không mở được file khoá");
    }

    private static T Run<T>(Task<T> task) => task.GetAwaiter().GetResult();

    /// <summary>Tỉ lệ điểm tối trong ảnh.</summary>
    private static double Dark(BitmapSource image)
    {
        var data = Grey(image);
        return data.Count(v => v < 96) / (double)data.Length;
    }

    private static byte[] Grey(BitmapSource image)
    {
        var grey = new FormatConvertedBitmap(image, PixelFormats.Gray8, null, 0);
        var data = new byte[grey.PixelWidth * grey.PixelHeight];
        grey.CopyPixels(data, grey.PixelWidth, 0);
        return data;
    }

    private static void SameImage(BitmapSource a, BitmapSource b, string what)
    {
        Check(a.PixelWidth == b.PixelWidth && a.PixelHeight == b.PixelHeight, $"{what}: cỡ {a.PixelWidth}×{a.PixelHeight} khác {b.PixelWidth}×{b.PixelHeight}");
        byte[] x = Grey(a), y = Grey(b);
        var different = x.Zip(y).Count(p => Math.Abs(p.First - p.Second) > 96) / (double)x.Length;
        Check(different < 0.01, $"{what}: {different:P1} điểm khác nhau");
    }
}
