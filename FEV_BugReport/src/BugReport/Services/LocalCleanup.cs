using System.IO;

namespace Fev.BugReport.Services;

/// <summary>Ba nhóm của nút Dọn dẹp.</summary>
public enum CleanupKind { Queue, EditTemp, ReportLeftover }

/// <summary>Một nhóm sẽ dọn: các file, thư mục (đường dẫn đầy đủ), tổng dung lượng và mô tả để hiện trong hộp hỏi.</summary>
public sealed record CleanupGroup(CleanupKind Kind, string Title, string Detail, IReadOnlyList<string> Paths, long Bytes);

/// <summary>
/// Nút Dọn dẹp: chỉ dọn trên máy cá nhân (Kho media, file tạm khi sửa, phần còn sót của báo cáo đã lưu),
/// không đụng thư mục dùng chung và các mục đang có trong Báo cáo đang sửa.
/// </summary>
public static class LocalCleanup
{
    /// <summary>Thư mục Temp chứa các thư mục tạm của tool; kiểm thử đổi sang thư mục riêng để không đụng file tạm thật.</summary>
    public static string TempRoot { get; set; } = Path.GetTempPath();

    /// <summary>Các thư mục tạm của tool trong thư mục Temp của Windows: khung hình khi vẽ chú thích, video quay dở, file đổi định dạng.</summary>
    public static IEnumerable<string> TempFolders()
    {
        var temp = TempRoot;
        string[] names = ["FEV_BugReport_frames", "FEV_BugReport_video", "FEV_BugReport_import"];
        return names.Select(n => Path.Combine(temp, n));
    }

    /// <summary>File tạm còn sót khi ghi, dựng video bị ngắt (.tmp, .tmpv, .render_*.mp4, *.new.mp4).</summary>
    public static bool IsLeftover(string file)
    {
        var name = Path.GetFileName(file);
        return name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".tmpv", StringComparison.OrdinalIgnoreCase)
            || (name.StartsWith(".render_", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
            || name.EndsWith(".new.mp4", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Tính ba nhóm sẽ dọn. Không xoá gì.</summary>
    public static List<CleanupGroup> Plan(string queueFolder, string reportFolder)
    {
        var groups = new List<CleanupGroup>();

        // 1. Kho media: mọi thứ trong thư mục Kho media
        var queue = Directory.Exists(queueFolder) ? Entries(queueFolder).ToList() : [];
        var pictures = Directory.Exists(queueFolder) ? Directory.EnumerateFiles(queueFolder, "*.png").Where(f => !IsLeftover(f)).ToList() : [];
        var videos = pictures.Count(p => File.Exists(Path.ChangeExtension(p, ".mp4")));
        var images = pictures.Count - videos;
        var parts = new List<string>();
        if (images > 0) parts.Add($"{images} ảnh");
        if (videos > 0) parts.Add($"{videos} video");
        groups.Add(new CleanupGroup(CleanupKind.Queue, "Tất cả ảnh, video trong Kho media",
            pictures.Count == 0 ? "Kho media đang trống" : $"{pictures.Count} mục ({string.Join(", ", parts)}), kể cả bản gốc và phần sửa đi kèm video",
            queue, Size(queue)));

        // 2. File tạm khi sửa: thư mục tạm của tool và file sót trong Kho media
        var temps = TempFolders().Where(Directory.Exists).SelectMany(Entries)
            .Concat(Directory.Exists(queueFolder) ? Directory.EnumerateFiles(queueFolder).Where(IsLeftover) : []).ToList();
        groups.Add(new CleanupGroup(CleanupKind.EditTemp, "File tạm khi sửa ảnh, video ở Kho media",
            "Khung hình tạm khi vẽ chú thích, video quay dở, file đổi định dạng còn sót", temps, Size(temps)));

        // 3. Báo cáo đang sửa: mục đã xoá, đã huỷ (giữ để hoàn tác) và file sót; mục đang có giữ nguyên
        var deleted = Path.Combine(reportFolder, "deleted");
        var leftovers = (Directory.Exists(deleted) && Entries(deleted).Any() ? [deleted] : Enumerable.Empty<string>())
            .Concat(Directory.Exists(reportFolder)
                ? Directory.EnumerateFiles(reportFolder, "*", SearchOption.AllDirectories).Where(f => IsLeftover(f) && !f.StartsWith(deleted + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                : []).ToList();
        groups.Add(new CleanupGroup(CleanupKind.ReportLeftover, "File tạm của báo cáo đã lưu",
            "Các mục đã xoá, đã huỷ (giữ để hoàn tác) và phần còn sót sau khi Gửi báo cáo. Mục đang có trong Báo cáo đang sửa không bị xoá",
            leftovers, Size(leftovers)));
        return groups;
    }

    /// <summary>
    /// Xoá các file, thư mục bằng <paramref name="remove"/> (mặc định chuyển vào Thùng rác). File đang bị giữ (ví dụ video đang quay) thì bỏ qua.
    /// Trả về dung lượng đã dọn và số mục không xoá được.
    /// </summary>
    public static (long Bytes, int Failed) Run(IEnumerable<CleanupGroup> groups, Action<string> remove)
    {
        long bytes = 0;
        var failed = 0;
        foreach (var path in groups.SelectMany(g => g.Paths).Distinct(StringComparer.OrdinalIgnoreCase)
                     // Thư mục trước khi xoá file bên trong thì file đó đã đi theo thư mục
                     .OrderBy(p => p.Length))
        {
            if (!File.Exists(path) && !Directory.Exists(path)) continue;
            var size = Size([path]);
            try
            {
                remove(path);
                bytes += size;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                failed++;
            }
        }
        return (bytes, failed);
    }

    /// <summary>Chuyển file, thư mục vào Thùng rác của Windows (lấy lại được), không hiện hộp thoại của Windows.</summary>
    public static void Recycle(string path)
    {
        const Microsoft.VisualBasic.FileIO.UIOption quiet = Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs;
        const Microsoft.VisualBasic.FileIO.RecycleOption bin = Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin;
        if (Directory.Exists(path)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(path, quiet, bin);
        else if (File.Exists(path)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, quiet, bin);
    }

    /// <summary>"203 MB", "850 KB"…</summary>
    public static string SizeText(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.#} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0} MB",
        >= 1L << 10 => $"{bytes / (double)(1L << 10):0} KB",
        _ => $"{bytes} B",
    };

    private static IEnumerable<string> Entries(string folder)
    {
        try { return Directory.EnumerateFileSystemEntries(folder).ToList(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    private static long Size(IEnumerable<string> paths)
    {
        long total = 0;
        foreach (var path in paths)
        {
            try
            {
                if (File.Exists(path)) total += new FileInfo(path).Length;
                else if (Directory.Exists(path)) total += Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return total;
    }
}
