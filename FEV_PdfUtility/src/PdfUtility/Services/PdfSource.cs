using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows;
using System.Windows.Media.Imaging;
using Windows.Storage.Streams;
using WinPdf = Windows.Data.Pdf;

namespace Fev.PdfUtility.Services;

/// <summary>
/// Đọc và vẽ trang PDF bằng Windows.Data.Pdf (có sẵn trong Windows).
/// File được đọc hết vào bộ nhớ nên không bị khoá: lưu đè lên file gốc vẫn được.
/// Mỗi lần chỉ vẽ một trang để không tranh nhau tài liệu.
/// </summary>
public sealed class PdfSource
{
    /// <summary>HRESULT của ERROR_WRONG_PASSWORD: Windows báo khi thiếu hoặc sai mật khẩu.</summary>
    private const int WrongPassword = unchecked((int)0x8007052B);

    /// <summary>Windows trả mã này với file khoá AES-256 (Acrobat X trở lên), dù mật khẩu đúng hay sai.</summary>
    private const int UnknownLock = unchecked((int)0x80048040);

    private readonly Dictionary<string, WinPdf.PdfDocument> _documents = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _passwords = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// Mở file và trả về kích thước từng trang như khi xem (point). Lỗi thì ném <see cref="PdfOpenException"/>;
    /// thiếu hoặc sai mật khẩu thì ném <see cref="PdfPasswordException"/>.
    /// </summary>
    public async Task<IReadOnlyList<Size>> OpenAsync(string path, string? password = null)
    {
        WinPdf.PdfDocument document;
        byte[] bytes;
        try
        {
            bytes = await File.ReadAllBytesAsync(path);
            try
            {
                document = await LoadAsync(bytes, password);
            }
            catch (Exception ex) when (ex.HResult == UnknownLock)
            {
                document = await LoadAsync(await Task.Run(() => Unlock(path, bytes, password)), null);
            }
        }
        catch (PdfOpenException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new PdfOpenException($"Không đọc được file {Path.GetFileName(path)}: {ex.Message}");
        }
        catch (Exception ex) when (ex.HResult == WrongPassword)
        {
            throw new PdfPasswordException($"{Path.GetFileName(path)} có mật khẩu.");
        }
        catch (Exception ex)
        {
            throw new PdfOpenException($"Không mở được {Path.GetFileName(path)}. File có thể bị hỏng.\n({ex.Message})");
        }

        // File nhiều trang: đọc khổ từng trang mất thời gian, không làm trên luồng giao diện
        var sizes = await Task.Run(() =>
        {
            if (!string.IsNullOrEmpty(password) || document.IsPasswordProtected) CheckReadable(path, bytes, password);
            var list = new List<Size>((int)document.PageCount);
            for (uint i = 0; i < document.PageCount; i++)
            {
                using var page = document.GetPage(i);
                // Size tính theo DIP (1/96 inch), đã gồm CropBox và /Rotate
                list.Add(new Size(page.Size.Width * 72 / 96, page.Size.Height * 72 / 96));
            }
            return list;
        });
        _documents[path] = document;
        if (string.IsNullOrEmpty(password)) _passwords.Remove(path);
        else _passwords[path] = password;
        return sizes;
    }

    private static async Task<WinPdf.PdfDocument> LoadAsync(byte[] bytes, string? password)
    {
        var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(bytes.AsBuffer());
        stream.Seek(0);
        return string.IsNullOrEmpty(password)
            ? await WinPdf.PdfDocument.LoadFromStreamAsync(stream)
            : await WinPdf.PdfDocument.LoadFromStreamAsync(stream, password);
    }

    /// <summary>Bản không khoá của file, chỉ nằm trong bộ nhớ để vẽ. Dùng cho kiểu khoá mà Windows không đọc được.</summary>
    private static byte[] Unlock(string path, byte[] bytes, string? password)
    {
        try
        {
            using var source = PdfExport.Read(bytes, password);
            using var plain = new PdfSharp.Pdf.PdfDocument();
            foreach (var page in source.Pages) plain.AddPage(page);
            using var stream = new MemoryStream();
            plain.Save(stream, closeStream: false);
            return stream.ToArray();
        }
        catch (Exception ex) when (ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase))
        {
            throw new PdfPasswordException($"{Path.GetFileName(path)} có mật khẩu.");
        }
    }

    /// <summary>Windows xem được chưa chắc PDFsharp giải mã được. Báo ngay lúc mở, không đợi sửa xong mới lỗi khi lưu.</summary>
    private static void CheckReadable(string path, byte[] bytes, string? password)
    {
        try
        {
            using var document = PdfExport.Read(bytes, password);
        }
        catch (Exception ex)
        {
            throw new PdfOpenException($"{Path.GetFileName(path)} dùng kiểu khoá chưa hỗ trợ, nên mở ra cũng không lưu được.\n({ex.Message})");
        }
    }

    /// <summary>Mật khẩu đã nhập đúng của file. Chỉ giữ trong bộ nhớ, đóng ứng dụng là mất.</summary>
    public string? PasswordOf(string path) => _passwords.GetValueOrDefault(path);

    public void Forget(string path)
    {
        _documents.Remove(path);
        _passwords.Remove(path);
    }

    /// <summary>Vẽ trang thành ảnh rộng <paramref name="width"/> pixel. Null khi file chưa mở hoặc vẽ lỗi.</summary>
    public Task<BitmapSource?> RenderAsync(string path, int index, int width) =>
        RenderAsync(path, index, new WinPdf.PdfPageRenderOptions { DestinationWidth = (uint)width });

    /// <summary>
    /// Vẽ riêng phần <paramref name="area"/> của trang (point, trang như khi xem), <paramref name="scale"/> điểm ảnh mỗi point.
    /// Dùng để lấy nền quanh vùng che ở độ phân giải cao mà không phải vẽ cả trang.
    /// </summary>
    public Task<BitmapSource?> RenderAreaAsync(string path, int index, Rect area, double scale) =>
        area.Width <= 0 || area.Height <= 0 ? Task.FromResult<BitmapSource?>(null) : RenderAsync(path, index, AreaOptions(area, scale));

    private static WinPdf.PdfPageRenderOptions AreaOptions(Rect area, double scale)
    {
        const double dip = 96.0 / 72;
        return new WinPdf.PdfPageRenderOptions
        {
            SourceRect = new Windows.Foundation.Rect(area.X * dip, area.Y * dip, area.Width * dip, area.Height * dip),
            DestinationWidth = (uint)Math.Max(1, Math.Round(area.Width * scale)),
            DestinationHeight = (uint)Math.Max(1, Math.Round(area.Height * scale)),
        };
    }

    private async Task<BitmapSource?> RenderAsync(string path, int index, WinPdf.PdfPageRenderOptions options)
    {
        if (!_documents.TryGetValue(path, out var document) || index < 0 || index >= document.PageCount) return null;
        await _gate.WaitAsync();
        try
        {
            return await RenderPageAsync(document, index, options);
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static async Task<BitmapSource> RenderPageAsync(WinPdf.PdfDocument document, int index, WinPdf.PdfPageRenderOptions options)
    {
        options.BackgroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
        using var page = document.GetPage((uint)index);
        using var stream = new InMemoryRandomAccessStream();
        await page.RenderToStreamAsync(stream, options);
        stream.Seek(0);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream.AsStreamForRead();
        image.EndInit();
        image.Freeze();
        return image;
    }

    /// <summary>Vẽ trang đầu của một file PDF nằm trong bộ nhớ (trang kết quả dựng để xem trước). Null khi lỗi.</summary>
    public static Task<BitmapSource?> RenderBytesAsync(byte[] pdf, int width) =>
        RenderBytesAsync(pdf, new WinPdf.PdfPageRenderOptions { DestinationWidth = (uint)width });

    /// <summary>Như <see cref="RenderAreaAsync"/> nhưng cho trang đầu của file nằm trong bộ nhớ.</summary>
    public static Task<BitmapSource?> RenderBytesAsync(byte[] pdf, Rect area, double scale) => RenderBytesAsync(pdf, AreaOptions(area, scale));

    private static async Task<BitmapSource?> RenderBytesAsync(byte[] pdf, WinPdf.PdfPageRenderOptions options)
    {
        try
        {
            var document = await LoadAsync(pdf, null);
            return document.PageCount == 0 ? null : await RenderPageAsync(document, 0, options);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Có nhận dạng chữ được không (Windows cần có gói nhận dạng của một ngôn ngữ đã cài).</summary>
    public static bool CanRecognize => OcrEngine() is not null;

    private static Windows.Media.Ocr.OcrEngine? OcrEngine() =>
        Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages()
        ?? Windows.Media.Ocr.OcrEngine.AvailableRecognizerLanguages.Select(Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage).FirstOrDefault(e => e is not null);

    /// <summary>
    /// Nhận dạng chữ trên phần <paramref name="area"/> của trang (cả trang là ảnh scan cũng được).
    /// Trả về từng dòng: các từ và chỗ của từng từ (point, trang như khi xem). Rỗng khi không nhận dạng được.
    /// </summary>
    public async Task<IReadOnlyList<IReadOnlyList<(string Text, Rect Box)>>> RecognizeAsync(string path, int index, Rect area, double scale)
    {
        var lines = new List<IReadOnlyList<(string, Rect)>>();
        if (OcrEngine() is not { } engine || !_documents.TryGetValue(path, out var document) || index < 0 || index >= document.PageCount) return lines;
        // Ảnh quá lớn thì Windows không nhận dạng
        scale = Math.Min(scale, Windows.Media.Ocr.OcrEngine.MaxImageDimension / Math.Max(area.Width, area.Height));
        const double dip = 96.0 / 72;
        await _gate.WaitAsync();
        try
        {
            using var page = document.GetPage((uint)index);
            using var stream = new InMemoryRandomAccessStream();
            await page.RenderToStreamAsync(stream, new WinPdf.PdfPageRenderOptions
            {
                SourceRect = new Windows.Foundation.Rect(area.X * dip, area.Y * dip, area.Width * dip, area.Height * dip),
                DestinationWidth = (uint)Math.Max(1, Math.Round(area.Width * scale)),
                DestinationHeight = (uint)Math.Max(1, Math.Round(area.Height * scale)),
                BackgroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255),
            });
            stream.Seek(0);
            var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
            using var bitmap = await decoder.GetSoftwareBitmapAsync(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied);
            var result = await engine.RecognizeAsync(bitmap);
            double kx = area.Width / bitmap.PixelWidth, ky = area.Height / bitmap.PixelHeight;
            foreach (var line in result.Lines)
                lines.Add(line.Words.Select(w => (w.Text, new Rect(area.X + w.BoundingRect.X * kx, area.Y + w.BoundingRect.Y * ky,
                    w.BoundingRect.Width * kx, w.BoundingRect.Height * ky))).ToList());
        }
        catch (Exception)
        {
            lines.Clear();
        }
        finally
        {
            _gate.Release();
        }
        return lines;
    }
}

public class PdfOpenException(string message) : Exception(message);

/// <summary>File cần mật khẩu, hoặc mật khẩu vừa nhập không đúng.</summary>
public sealed class PdfPasswordException(string message) : PdfOpenException(message);
