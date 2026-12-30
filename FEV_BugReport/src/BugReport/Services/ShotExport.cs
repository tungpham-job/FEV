using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Fev.BugReport.Services;

/// <summary>Đưa một ảnh đã sửa ra ngoài: lưu JPG hoặc chép vào bộ nhớ tạm. Ảnh luôn là bản đã cắt và đã che.</summary>
public static class ShotExport
{
    /// <summary>Tên file mặc định: Tên ảnh_yyyyMMdd_HHmmss.jpg, bỏ các ký tự Windows không cho dùng trong tên file.</summary>
    public static string FileName(string name, DateTime now, string extension = ".jpg")
    {
        var bad = Path.GetInvalidFileNameChars();
        var clean = new string([.. name.Select(c => bad.Contains(c) ? '_' : c)]).Trim().TrimEnd('.', ' ');
        if (clean.Length > 80) clean = clean[..80].TrimEnd('.', ' ');
        if (clean.Length == 0) clean = "Ảnh";
        return $"{clean}_{now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)}{extension}";
    }

    /// <summary>
    /// Lưu JPG đúng đường dẫn người dùng đã chọn; hộp chọn nơi lưu đã hỏi trước nếu file có sẵn.
    /// Ghi ra file tạm rồi mới thay, nên lỗi giữa chừng không làm hỏng file cũ.
    /// </summary>
    public static void SaveJpeg(BitmapSource image, string path) => Save(new JpegBitmapEncoder { QualityLevel = 92 }, image, path);

    /// <summary>Lưu PNG (Giữ như file gốc): không nén mất chi tiết.</summary>
    public static void SavePng(BitmapSource image, string path) => Save(new PngBitmapEncoder(), image, path);

    private static void Save(BitmapEncoder encoder, BitmapSource image, string path)
    {
        encoder.Frames.Add(BitmapFrame.Create(Opaque(image)));
        var temp = path + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None)) encoder.Save(stream);
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            try { File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>
    /// Dữ liệu cho bộ nhớ tạm: dạng ảnh chuẩn của Windows cho Word, Excel, Paint, và dạng PNG
    /// cho các ứng dụng chat thường đọc PNG trước.
    /// </summary>
    public static DataObject ClipboardData(BitmapSource image)
    {
        var data = new DataObject();
        var opaque = Opaque(image);
        data.SetImage(opaque);
        var png = new MemoryStream();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(opaque));
        encoder.Save(png);
        data.SetData("PNG", png, false);
        return data;
    }

    /// <summary>Ảnh đã ghép không trong suốt; bỏ kênh alpha để JPG và ứng dụng khác không hiện nền đen.</summary>
    private static BitmapSource Opaque(BitmapSource image)
    {
        var converted = new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0);
        converted.Freeze();
        return converted;
    }
}