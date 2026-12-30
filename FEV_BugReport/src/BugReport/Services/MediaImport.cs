using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fev.BugReport.Capture;
using Fev.BugReport.Models;
using Fev.BugReport.Video;

namespace Fev.BugReport.Services;

/// <summary>
/// Nhận ảnh, video từ file (kéo thả hoặc nút Thêm từ file…) vào Kho media. File được chép, file gốc giữ nguyên.
/// Ảnh: PNG, JPG, BMP, GIF (khung đầu), TIFF, WEBP, HEIC/HEIF. Video: MP4 (chép nguyên), MOV, AVI, WMV, MKV (đổi sang MP4).
/// WEBP, HEIC và các video không phải MP4 đọc bằng bộ giải mã của Windows; máy thiếu bộ giải mã thì báo không đọc được.
/// </summary>
public static class MediaImport
{
    public static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".jpe", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic", ".heif"];
    public static readonly string[] VideoExtensions = [".mp4", ".mov", ".avi", ".wmv", ".mkv"];

    /// <summary>Các loại nhận được, để ghi trong thông báo.</summary>
    public const string Kinds = "ảnh PNG, JPG, BMP, GIF, TIFF, WEBP, HEIC và video MP4, MOV, AVI, WMV, MKV";

    /// <summary>Bộ lọc của hộp chọn file.</summary>
    public const string DialogFilter = "Ảnh, video|*.png;*.jpg;*.jpeg;*.jpe;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.heic;*.heif;*.mp4;*.mov;*.avi;*.wmv;*.mkv|Tất cả file|*.*";

    public static bool IsImage(string path) => ImageExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    public static bool IsVideo(string path) => VideoExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>Video không phải MP4: đổi sang MP4 khi nhận, để phát, sửa, lưu, xuất Excel như video quay.</summary>
    public static bool NeedsConvert(string path) => IsVideo(path) && !Path.GetExtension(path).Equals(".mp4", StringComparison.OrdinalIgnoreCase);

    /// <summary>Ảnh HEIC/HEIF: thường cần cài thêm HEVC Video Extensions mới đọc được.</summary>
    public static bool IsHeic(string path) => Path.GetExtension(path).ToLowerInvariant() is ".heic" or ".heif";

    /// <summary>
    /// Các file sẽ nhận, theo thứ tự tên như Explorer (Ảnh 2 trước Ảnh 10). Thư mục thì lấy file nằm ngay trong đó,
    /// không lấy thư mục con. <paramref name="skipped"/> là tên các file không phải ảnh, video MP4.
    /// </summary>
    public static List<string> Collect(IEnumerable<string> dropped, out List<string> skipped)
    {
        skipped = [];
        var files = new List<string>();
        foreach (var path in dropped)
        {
            IEnumerable<string> inside;
            try
            {
                inside = Directory.Exists(path) ? Directory.EnumerateFiles(path).Where(f => !IsHidden(f)).ToList() : [path];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                skipped.Add(Path.GetFileName(path));
                continue;
            }
            foreach (var file in inside)
            {
                if (IsImage(file) || IsVideo(file)) files.Add(file);
                else if (!Directory.Exists(path)) skipped.Add(Path.GetFileName(file));
            }
        }
        files = [.. files.Distinct(StringComparer.OrdinalIgnoreCase)];
        files.Sort(CompareNames);
        return files;
    }

    private static bool IsHidden(string file)
    {
        try { return (File.GetAttributes(file) & (FileAttributes.Hidden | FileAttributes.System)) != 0; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    }

    /// <summary>So tên như Explorer: số trong tên so theo giá trị.</summary>
    public static int CompareNames(string a, string b) => StrCmpLogicalW(Path.GetFileName(a), Path.GetFileName(b));

    /// <summary>
    /// Đọc file và chép vào thư mục Kho media (chạy ở nền được). Ảnh lấy khung đầu; video lấy khung đầu làm ảnh đại diện và độ dài.
    /// File không đọc được thì báo lỗi, không để lại gì trong Kho media.
    /// </summary>
    public static Shot Store(string folder, string file, DateTime now, Action<double>? progress = null, ExportQuality quality = ExportQuality.Compact)
    {
        if (NeedsConvert(file))
        {
            // Đổi sang MP4 (H.264, không tiếng; số khung hình và bitrate theo Cài đặt chất lượng) vào thư mục tạm, chép vào Kho media rồi xoá bản tạm
            var temp = Path.Combine(Path.GetTempPath(), "FEV_BugReport_import");
            Directory.CreateDirectory(temp);
            var output = Path.Combine(temp, Guid.NewGuid().ToString("N") + ".mp4");
            try
            {
                TimeSpan length;
                using (var probe = new Mp4Reader(file))
                {
                    if (!probe.Read(out _)) throw new InvalidDataException("Video không có khung hình nào");
                    length = probe.Length;
                }
                if (length <= TimeSpan.Zero) throw new InvalidDataException("Không đọc được độ dài video");
                var rendered = VideoRenderer.Render([new RenderPiece(file, TimeSpan.Zero, length)], output, progress, quality: quality);
                return ShotStore.Add(folder, rendered.FirstFrame, now, new RecordedVideo(output, rendered.FirstFrame, rendered.Length));
            }
            finally
            {
                try { if (File.Exists(output)) File.Delete(output); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        if (IsVideo(file))
        {
            BitmapSource first;
            TimeSpan length;
            using (var reader = new Mp4Reader(file))
            {
                if (!reader.Read(out _)) throw new InvalidDataException("Video không có khung hình nào");
                first = reader.ToImage();
                length = reader.Length;
            }
            if (length <= TimeSpan.Zero) throw new InvalidDataException("Không đọc được độ dài video");
            return ShotStore.Add(folder, first, now, new RecordedVideo(file, first, length));
        }
        return ShotStore.Add(folder, LoadImage(file), now);
    }

    /// <summary>Đọc khung đầu của ảnh, đổi về 32 bit, không giữ file. Ảnh có xoay EXIF thì giữ như file gốc.</summary>
    public static BitmapSource LoadImage(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        if (decoder.Frames.Count == 0) throw new InvalidDataException("Ảnh không có khung hình nào");
        BitmapSource frame = decoder.Frames[0];
        if (frame.Format != PixelFormats.Bgra32 && frame.Format != PixelFormats.Bgr32) frame = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        // Ảnh 96 dpi để vẽ, cắt đúng toạ độ điểm ảnh như ảnh chụp
        var stride = frame.PixelWidth * 4;
        var pixels = new byte[stride * frame.PixelHeight];
        frame.CopyPixels(pixels, stride, 0);
        var result = BitmapSource.Create(frame.PixelWidth, frame.PixelHeight, 96, 96, frame.Format, null, pixels, stride);
        result.Freeze();
        return result;
    }

    /// <summary>Lỗi khi đọc một file: bỏ qua file đó, các file khác vẫn nhận.</summary>
    public static bool IsFileProblem(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or COMException
            or InvalidOperationException or ArgumentException or OverflowException;

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] private static extern int StrCmpLogicalW(string a, string b);
}
