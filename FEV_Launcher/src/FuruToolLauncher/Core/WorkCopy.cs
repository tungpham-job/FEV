using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace FuruToolLauncher.Core;

/// <summary>Cách mở một file nằm ngoài ổ C: chép về rồi chạy bản sao.</summary>
/// <param name="Source">File gốc.</param>
/// <param name="Copy">Bản sao sẽ chạy, nằm trong thư mục temp.</param>
/// <param name="WholeFolder">Chép cả thư mục chứa file, gồm thư mục con.</param>
public sealed record CopyPlan(string Source, string Copy, bool WholeFolder, string Arguments, string WorkingFolder);

/// <summary>Không chép được; nội dung hiện thẳng cho người dùng.</summary>
/// <param name="isBusy">Bản sao trước đang mở nên không thay được.</param>
public sealed class CopyException(string message, bool isBusy = false) : Exception(message)
{
    public bool IsBusy { get; } = isBusy;
}

/// <summary>
/// File nằm ngoài ổ C (ổ mạng, \\máy chủ, ổ khác) không được mở trực tiếp: chép về thư mục temp cạnh
/// thư mục ứng dụng rồi mở từ đó. Bản sao sửa được; lần mở sau ghi đè nếu khác file gốc.
/// </summary>
public static class WorkCopy
{
    public const int KeepDays = 7;

    /// <summary>Ghi lúc chép xong; thời điểm sửa file này là lần tải gần nhất.</summary>
    private const string Stamp = ".downloaded";
    private const string FolderPrefix = "fl-";
    private const string Partial = ".tmp~";

    /// <summary>Chỉ nhìn chữ ổ đĩa, không đọc đĩa nên không bị treo khi mất mạng. Chỉ thay khi kiểm thử.</summary>
    public static Func<string, bool> IsOutside { get; set; } = DefaultIsOutside;

    public static bool DefaultIsOutside(string path) =>
        Path.GetPathRoot(path) is { Length: > 0 } root && !root.Equals(@"C:\", StringComparison.OrdinalIgnoreCase);

    /// <summary>C:\tool\FURU_TOOLS\temp. Nằm ngoài thư mục ứng dụng để Check for Update không đụng tới.</summary>
    public static string TempRoot(string appFolder) =>
        Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(appFolder))) ?? Path.GetTempPath(), "temp");

    /// <summary>
    /// Null nếu mở thẳng được. Shortcut đến file ngoài ổ C thì chép file đích; shortcut đến thư mục hay địa chỉ web
    /// mở như thường. Đọc đĩa, có thể là ổ mạng: không gọi trên luồng giao diện.
    /// </summary>
    /// <param name="copyFolder">Với chương trình thì chép cả thư mục. Tài liệu luôn chỉ chép một file.</param>
    public static CopyPlan? Plan(string path, bool copyFolder, string tempRoot)
    {
        string source = path, arguments = "", working = "";
        if (Shortcut.IsShortcut(path))
        {
            Shortcut? link = Shortcut.Read(path);
            bool local = link is { IsWeb: false, Target.Length: > 0 } && Path.IsPathFullyQualified(link.Target);
            if (local && Directory.Exists(link!.Target)) return null;
            if (local && IsOutside(link!.Target)) (source, arguments, working) = (link.Target, link.Arguments, link.WorkingDirectory);
            // Shortcut ngoài ổ C không trỏ đến file ngoài ổ C: chỉ chép chính shortcut
            else return IsOutside(path) ? Single(path, tempRoot) : null;
        }
        else if (!IsOutside(path)) return null;
        bool whole = copyFolder && !Catalog.IsDocument(source) && ToolImport.CanCopyFolder(source);
        string key = whole ? "dir|" + Path.GetDirectoryName(source) : "file|" + source;
        string folder = Path.Combine(tempRoot, FolderName(key));
        // Thư mục làm việc ghi trong shortcut chỉ giữ lại khi nằm trên ổ C
        if (working.Length == 0 || IsOutside(working)) working = folder;
        return new CopyPlan(source, Path.Combine(folder, Path.GetFileName(source)), whole, arguments, working);
    }

    private static CopyPlan Single(string path, string tempRoot)
    {
        string folder = Path.Combine(tempRoot, FolderName("file|" + path));
        return new CopyPlan(path, Path.Combine(folder, Path.GetFileName(path)), false, "", folder);
    }

    private static string FolderName(string key) =>
        FolderPrefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key.ToUpperInvariant())))[..16].ToLowerInvariant();

    /// <summary>Thời điểm tải bản sao đang có trên máy; null nếu chưa tải trọn lần nào.</summary>
    public static DateTime? OldCopy(CopyPlan plan)
    {
        string stamp = Path.Combine(Path.GetDirectoryName(plan.Copy)!, Stamp);
        return File.Exists(plan.Copy) && File.Exists(stamp) ? File.GetLastWriteTime(stamp) : null;
    }

    /// <summary>Chép những file khác bản đang có. Có thể lâu, không gọi trên luồng giao diện.</summary>
    /// <param name="progress">Số byte đã chép và tổng số byte cần chép.</param>
    /// <exception cref="CopyException">Không đọc được file gốc, hoặc bản sao đang mở nên không thay được.</exception>
    /// <exception cref="OperationCanceledException">Người dùng hủy.</exception>
    public static void Copy(CopyPlan plan, IProgress<(long Done, long Total)>? progress, CancellationToken cancel)
    {
        const string unreachable = "Không tải được file. Kiểm tra kết nối ổ mạng rồi thử lại.";
        string sourceFolder = Path.GetDirectoryName(plan.Source)!, targetFolder = Path.GetDirectoryName(plan.Copy)!;
        var pending = new List<(FileInfo From, string To)>();
        try
        {
            if (!File.Exists(plan.Source)) throw new CopyException($"Không tìm thấy file:\n{plan.Source}");
            IEnumerable<string> files = plan.WholeFolder ? Directory.EnumerateFiles(sourceFolder, "*", ToolImport.AllFiles) : [plan.Source];
            foreach (string file in files)
            {
                cancel.ThrowIfCancellationRequested();
                var from = new FileInfo(file);
                string to = Path.Combine(targetFolder, Path.GetRelativePath(sourceFolder, file));
                var there = new FileInfo(to);
                // Chưa đổi và chưa bị sửa thì không chép lại, để chương trình đang chạy vẫn mở thêm được
                if (!there.Exists || there.Length != from.Length || there.LastWriteTimeUtc != from.LastWriteTimeUtc) pending.Add((from, to));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write($"Không đọc được {plan.Source}", ex);
            throw new CopyException(unreachable);
        }

        long total = pending.Sum(p => p.From.Length), done = 0;
        var buffer = new byte[256 * 1024];
        foreach ((FileInfo from, string to) in pending)
        {
            string partial = to + Partial;
            bool replacing = false;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                using (FileStream input = new(from.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (FileStream output = new(partial, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    for (int read; (read = input.Read(buffer)) > 0;)
                    {
                        cancel.ThrowIfCancellationRequested();
                        output.Write(buffer, 0, read);
                        progress?.Report((done += read, total));
                    }
                }
                File.SetLastWriteTimeUtc(partial, from.LastWriteTimeUtc);
                replacing = true;
                // Bản cũ có thể bị đặt chỉ đọc
                if (File.Exists(to)) File.SetAttributes(to, FileAttributes.Normal);
                File.Move(partial, to, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Write($"Không chép được {from.FullName}", ex);
                throw replacing
                    ? new CopyException($"{Path.GetFileName(to)} đang mở nên chưa thay bằng bản mới được. Hãy đóng file rồi mở lại.", isBusy: true)
                    : new CopyException(unreachable);
            }
            finally
            {
                try { File.Delete(partial); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }

        try
        {
            Directory.CreateDirectory(targetFolder);
            File.WriteAllText(Path.Combine(targetFolder, Stamp), plan.Source);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write($"Không ghi được dấu tải của {plan.Source}", ex);
        }
    }

    /// <summary>
    /// Xóa bản sao không mở và không sửa trong <see cref="KeepDays"/> ngày. Chỉ đụng đến thư mục do launcher tạo.
    /// </summary>
    public static void Cleanup(string tempRoot, DateTime now)
    {
        try
        {
            if (!Directory.Exists(tempRoot)) return;
            foreach (string folder in Directory.GetDirectories(tempRoot, FolderPrefix + "*"))
            {
                string name = Path.GetFileName(folder)[FolderPrefix.Length..];
                if (name.Length != 16 || !name.All(char.IsAsciiHexDigit)) continue;
                try
                {
                    DateTime newest = Directory.EnumerateFiles(folder, "*", ToolImport.AllFiles).Select(File.GetLastWriteTimeUtc)
                        .Append(Directory.GetCreationTimeUtc(folder)).Max();
                    if (now.ToUniversalTime() - newest <= TimeSpan.FromDays(KeepDays)) continue;
                    foreach (string file in Directory.EnumerateFiles(folder, "*", ToolImport.AllFiles)) File.SetAttributes(file, FileAttributes.Normal);
                    Directory.Delete(folder, recursive: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Đang mở thì lần sau dọn
                    Log.Write($"Chưa dọn được {folder}: {ex.Message}");
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write($"Không dọn được {tempRoot}", ex);
        }
    }
}
