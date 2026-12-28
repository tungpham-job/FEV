using System.IO;

namespace FuruToolLauncher.Core;

/// <summary>Những gì phải làm để thư mục ứng dụng giống hệt thư mục nguồn. Đường dẫn đều là tương đối.</summary>
/// <param name="Revision">Số bản của danh mục ở nguồn lúc so sánh.</param>
/// <param name="RunningExe">File exe của launcher đang chạy nếu nằm trong thư mục ứng dụng.</param>
public sealed record MirrorPlan(string Source, string Target, int Revision, string? RunningExe,
    IReadOnlyList<string> Copies, IReadOnlyList<string> Deletes, IReadOnlyList<string> NewFolders, IReadOnlyList<string> OldFolders)
{
    public int FileCount => Copies.Count + Deletes.Count;
}

/// <summary>Tiến trình so sánh hoặc sao chép.</summary>
/// <param name="Done">Số file đã so, hoặc đã chép và xóa.</param>
/// <param name="Total">Tổng số file phải chép và xóa; 0 khi đang so, vì chưa biết có bao nhiêu file.</param>
/// <param name="Path">File vừa xử lý, tính từ thư mục ứng dụng; null khi đang so.</param>
public sealed record MirrorProgress(int Done, int Total, string? Path = null);

/// <param name="Failed">File chưa chép hoặc chưa xóa được, thường vì tool đang mở.</param>
public sealed record MirrorResult(int Copied, int Deleted, IReadOnlyList<string> Failed);

/// <summary>
/// Sao chép mirror từ thư mục nguồn về thư mục ứng dụng: file không có ở nguồn thì cũng bị xóa.
/// Chỉ xóa sau khi đã đọc trọn vẹn thư mục nguồn và chép xong mọi file.
/// </summary>
public static class FolderMirror
{
    /// <summary>Launcher đang chạy không ghi đè được, nhưng đổi tên được.</summary>
    public const string OldSuffix = ".old~";
    private const string TempSuffix = ".tmp~";
    private static readonly string CatalogFile = Path.Combine(Catalog.LauncherFolder, "catalog.json");
    private const int ScanStep = 25;
    private static readonly string LockFile = Path.Combine(Catalog.LauncherFolder, "publish.lock");

    // Lỗi đọc phải dừng cả việc, vì file không đọc được sẽ bị coi là đã xóa ở nguồn
    private static readonly EnumerationOptions Everything = new()
    {
        RecurseSubdirectories = true,
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
    };

    /// <summary>So sánh, chưa thay đổi gì. Có thể lâu, không gọi trên luồng giao diện.</summary>
    /// <param name="exePath">File exe của launcher đang chạy.</param>
    /// <param name="progress">Nhận số file ở nguồn đã so.</param>
    /// <exception cref="UserException">Không đủ an toàn để đồng bộ.</exception>
    public static MirrorPlan Compare(string source, string target, string? exePath = null, IProgress<MirrorProgress>? progress = null)
    {
        source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
        if (ToolImport.IsSameOrInside(source, target) || ToolImport.IsSameOrInside(target, source))
            throw new UserException("Thư mục nguồn và thư mục ứng dụng trùng hoặc nằm trong nhau nên không cập nhật được. Hãy xem lại ở Thiết lập, trang Hệ thống.");
        try
        {
            if (!Directory.Exists(source)) throw new UserException($"Không kết nối được thư mục nguồn:\n{source}");
            // Danh mục là dấu hiệu chắc chắn đây đúng là thư mục nguồn, không phải thư mục trống hay chọn nhầm
            if (AdminSession.ReadSource(source) is not { } catalog)
                throw new UserException("Thư mục nguồn chưa có danh mục tool nên chưa cập nhật được. Admin cần phát hành trước.");
            if (IsPublishing(source)) throw new UserException("Admin đang phát hành. Hãy thử lại sau ít phút.");
            CheckTarget(target);

            string? running = exePath is not null && ToolImport.IsSameOrInside(exePath, target) ? Path.GetRelativePath(target, exePath) : null;
            var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var copies = new List<string>();
            int scanned = 0;
            foreach (FileInfo file in new DirectoryInfo(source).EnumerateFiles("*", Everything))
            {
                // Báo theo từng nhóm file, để không gửi quá nhiều việc vẽ lại cho giao diện
                if (++scanned % ScanStep == 0) progress?.Report(new MirrorProgress(scanned, 0));
                string path = Path.GetRelativePath(source, file.FullName);
                if (Same(path, LockFile) || path.EndsWith(TempSuffix, StringComparison.OrdinalIgnoreCase)) continue;
                wanted.Add(path);
                if (!IsSame(file, new FileInfo(Path.Combine(target, path)))) copies.Add(path);
            }
            progress?.Report(new MirrorProgress(scanned, 0));
            var folders = new HashSet<string>(
                Directory.EnumerateDirectories(source, "*", Everything).Select(d => Path.GetRelativePath(source, d)), StringComparer.OrdinalIgnoreCase);

            List<string> deletes = [], oldFolders = [];
            if (Directory.Exists(target))
            {
                // Không đi theo liên kết thư mục ở máy này, để không xóa nhầm nơi khác
                deletes = [.. Directory.EnumerateFiles(target, "*", ToolImport.AllFiles).Select(f => Path.GetRelativePath(target, f))
                    .Where(f => !wanted.Contains(f) && !IsRunningExe(f))];
                oldFolders = [.. Directory.EnumerateDirectories(target, "*", ToolImport.AllFiles).Select(d => Path.GetRelativePath(target, d))
                    .Where(d => !folders.Contains(d)).OrderByDescending(d => d.Length)];
            }
            return new MirrorPlan(source, target, catalog.Revision, running, copies, deletes,
                [.. folders.Where(d => !Directory.Exists(Path.Combine(target, d)))], oldFolders);

            // Launcher không tự xóa mình khi nguồn chưa có file exe của nó
            bool IsRunningExe(string path) => running is not null && (Same(path, running) || Same(path, running + OldSuffix));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write("Không so sánh được thư mục nguồn và thư mục ứng dụng", ex);
            throw new UserException($"Không đọc được hết các file nên chưa thay đổi gì: {ex.Message}");
        }
    }

    /// <summary>Chép file mới, rồi danh mục, rồi mới xóa. Có file chưa chép được thì không đổi danh mục và không xóa gì.</summary>
    /// <param name="progress">Nhận số file đã xử lý trên tổng số file phải chép và xóa.</param>
    /// <exception cref="UserException">Nguồn mất kết nối hoặc thay đổi giữa chừng.</exception>
    public static MirrorResult Run(MirrorPlan plan, IProgress<MirrorProgress>? progress = null)
    {
        int copied = 0, deleted = 0, done = 0;
        var failed = new List<string>();
        foreach (string path in plan.Copies.Where(p => !Same(p, CatalogFile) && !Same(p, plan.RunningExe)))
            if (Try(path, () => Copy(plan, path))) copied++;
        if (failed.Count > 0) return Finish();

        CheckUnchanged(plan);
        foreach (string folder in plan.NewFolders) Try(folder, () => Directory.CreateDirectory(Path.Combine(plan.Target, folder)));
        foreach (string path in plan.Copies.Where(p => Same(p, CatalogFile)))
            if (Try(path, () => Copy(plan, path))) copied++;
        if (failed.Count > 0) return Finish();

        foreach (string path in plan.Deletes)
            if (Try(path, () => Delete(Path.Combine(plan.Target, path)))) deleted++;
        foreach (string folder in plan.OldFolders) DeleteEmpty(Path.Combine(plan.Target, folder));
        foreach (string path in plan.Copies.Where(p => Same(p, plan.RunningExe)))
            if (Try(path, () => ReplaceRunning(plan, path))) copied++;
        return Finish();

        MirrorResult Finish()
        {
            Log.Write($"Đồng bộ từ {plan.Source}: chép {copied}, xóa {deleted}, chưa được {failed.Count} file");
            return new MirrorResult(copied, deleted, failed);
        }

        bool Try(string path, Action action)
        {
            try
            {
                action();
                progress?.Report(new MirrorProgress(++done, plan.FileCount, path));
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Write($"Không đồng bộ được {path}: {ex.Message}");
                if (!Directory.Exists(plan.Source)) throw new UserException("Mất kết nối với thư mục nguồn khi đang cập nhật. Hãy thử lại khi có kết nối.");
                failed.Add(path);
                return false;
            }
        }
    }

    /// <summary>Xóa file exe cũ còn lại sau khi launcher được thay; chưa xóa được thì lần sau xóa tiếp.</summary>
    public static void DeleteOldExe(string exePath)
    {
        try
        {
            File.Delete(exePath + OldSuffix);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static bool Same(string path, string? other) => path.Equals(other, StringComparison.OrdinalIgnoreCase);

    /// <summary>Mirror xóa file, nên thư mục đích phải đúng là thư mục tool.</summary>
    private static void CheckTarget(string target)
    {
        bool isKnown = Same(target, UserSettings.DefaultAppFolder) || File.Exists(Path.Combine(target, CatalogFile))
            || !Directory.Exists(target) || !Directory.EnumerateFileSystemEntries(target).Any();
        if (!isKnown || Path.GetDirectoryName(target) is null)
            throw new UserException($"Thư mục ứng dụng có file nhưng chưa có danh mục tool, có thể đã chọn nhầm nên không cập nhật:\n{target}");
    }

    /// <summary>File khóa còn sót lại sau sự cố thì mở được, nên không tính là đang phát hành.</summary>
    private static bool IsPublishing(string source)
    {
        string path = Path.Combine(source, LockFile);
        if (!File.Exists(path)) return false;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return false;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    private static void CheckUnchanged(MirrorPlan plan)
    {
        if (!Directory.Exists(plan.Source)) throw new UserException("Mất kết nối với thư mục nguồn khi đang cập nhật. Hãy thử lại khi có kết nối.");
        if (IsPublishing(plan.Source) || AdminSession.ReadSource(plan.Source)?.Revision != plan.Revision)
            throw new UserException("Admin vừa phát hành trong lúc cập nhật. Hãy thử lại sau ít phút.");
    }

    private static bool IsSame(FileInfo source, FileInfo target)
    {
        if (!target.Exists || source.Length != target.Length) return false;
        if (source.LastWriteTimeUtc == target.LastWriteTimeUtc) return true;
        // Danh mục vừa phát hành được ghi riêng ở hai nơi nên giờ khác nhau dù nội dung giống nhau
        using FileStream a = source.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        FileStream b;
        try
        {
            b = target.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        using (b)
        {
            byte[] x = new byte[81920], y = new byte[81920];
            while (true)
            {
                int n = a.ReadAtLeast(x, x.Length, throwOnEndOfStream: false);
                if (n != b.ReadAtLeast(y, y.Length, throwOnEndOfStream: false) || !x.AsSpan(0, n).SequenceEqual(y.AsSpan(0, n))) return false;
                if (n < x.Length) return true;
            }
        }
    }

    private static void Copy(MirrorPlan plan, string path) =>
        Publisher.CopyFile(Path.Combine(plan.Source, path), Path.Combine(plan.Target, path));

    private static void Delete(string path)
    {
        if (!File.Exists(path)) return;
        File.SetAttributes(path, FileAttributes.Normal);
        File.Delete(path);
    }

    private static void DeleteEmpty(string folder)
    {
        try
        {
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write($"Không xóa được thư mục trống {folder}: {ex.Message}");
        }
    }

    private static void ReplaceRunning(MirrorPlan plan, string path)
    {
        string exe = Path.Combine(plan.Target, path), temp = exe + TempSuffix, old = exe + OldSuffix;
        try
        {
            File.Copy(Path.Combine(plan.Source, path), temp, overwrite: true);
            File.SetAttributes(temp, FileAttributes.Normal);
            File.Move(exe, old, overwrite: true);
            try
            {
                File.Move(temp, exe);
            }
            catch
            {
                File.Move(old, exe);
                throw;
            }
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
