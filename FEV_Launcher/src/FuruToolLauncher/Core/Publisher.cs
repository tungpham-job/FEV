using System.IO;

namespace FuruToolLauncher.Core;

/// <param name="Conflict">Admin khác đã phát hành; cần tải bản mới rồi sửa lại.</param>
/// <param name="Warnings">Việc phụ không làm được dù đã phát hành thành công.</param>
public sealed record PublishResult(int Revision, string? Error, bool Conflict, IReadOnlyList<string> Warnings)
{
    public bool Succeeded => Error is null;
}

/// <summary>Đưa bản nháp vào thư mục nguồn. Lỗi trước khi ghi danh mục thì nhân viên không bị ảnh hưởng.</summary>
public static class Publisher
{
    public static readonly string[] Steps =
    [
        "Kiểm tra quyền ghi vào thư mục nguồn",
        "So sánh phiên bản danh mục",
        "Sao lưu danh mục hiện tại",
        "Chép các file đã thay đổi",
        "Ghi danh mục mới",
        "Xóa file của tool đã gỡ",
        "Cập nhật máy này",
    ];

    /// <param name="progress">Nhận số bước đã hoàn thành.</param>
    public static PublishResult Publish(AdminSession session, IProgress<int>? progress = null)
    {
        var warnings = new List<string>();
        CatalogDoc published;
        IReadOnlyList<string> files, icons;
        string? stagedCopy = null;
        try
        {
            string source = session.SourceFolder;
            if (!Directory.Exists(source)) return Fail("Không truy cập được thư mục nguồn.");

            // Giữ file khóa trong suốt quá trình để hai admin không phát hành cùng lúc
            using FileStream guard = AcquireLock(source);
            progress?.Report(1);

            int current = AdminSession.ReadSource(source)?.Revision ?? 0;
            if (current != session.BaseRevision)
                return new PublishResult(current,
                    $"Admin khác vừa phát hành bản {current}, còn bản nháp dựa trên bản {session.BaseRevision}. Hãy tải bản mới rồi sửa lại.", true, []);
            progress?.Report(2);

            string archive = Path.Combine(session.DataFolder, "archive", $"{DateTime.Now:yyyyMMdd-HHmmss}-r{current}");
            Archive(source, archive, Path.Combine(Catalog.LauncherFolder, "catalog.json"));
            progress?.Report(3);

            files = session.StagedFiles();
            foreach (string file in files)
            {
                string to = Catalog.ResolveInside(source, file) ?? throw new UserException($"Đường dẫn không hợp lệ: {file}");
                Archive(source, archive, file);
                CopyFile(Path.Combine(session.StagedFolder, file), to);
            }
            icons = Directory.Exists(session.StagedIconFolder)
                ? [.. Directory.GetFiles(session.StagedIconFolder).Select(f => Path.GetFileName(f)).Where(n => session.Tools.Any(t => t.Icon == n))]
                : [];
            foreach (string icon in icons)
                CopyFile(Path.Combine(session.StagedIconFolder, icon), Path.Combine(AdminSession.IconFolder(source), icon));

            // Danh mục không được trỏ đến file không có ở nguồn
            ToolDoc? missing = session.Tools.FirstOrDefault(t => t.IsFolder != true && t.Remote != true &&
                (Catalog.ResolveToolPath(source, t.Path) is not { } path || !File.Exists(path)));
            if (missing is not null)
                return Fail($"File của tool \"{missing.Name}\" không có ở thư mục nguồn ({missing.Path}). Hãy thay file hoặc xóa tool này rồi phát hành lại.");
            progress?.Report(4);

            published = session.Draft.Clone();
            published.Revision = Math.Max(session.BaseRevision, published.Revision) + 1;
            published.PublishedAt = DateTimeOffset.Now;
            published.PublishedBy = $"{Environment.MachineName}\\{Environment.UserName}";
            // Đọc lại đúng cách nhân viên sẽ đọc trước khi ghi
            Catalog.Parse(published.ToJson(), source);
            JsonFile.WriteText(AdminSession.CatalogPath(source), published.ToJson());
            progress?.Report(5);

            // Từ đây đã phát hành xong; lỗi ở các bước sau chỉ là cảnh báo
            foreach (PendingDelete target in session.Deletes.Where(d => !session.IsUsed(d)))
                TryRun(warnings, $"Chưa xóa được {target.Path} ở thư mục nguồn", () => Delete(source, archive, target));
            foreach (string icon in session.RemovedIcons())
                TryRun(warnings, $"Chưa xóa được icon {icon} ở thư mục nguồn",
                    () => Delete(source, archive, new PendingDelete(Path.Combine(Catalog.LauncherFolder, "icons", icon), false)));
            progress?.Report(6);

            stagedCopy = session.StagedFolder;
        }
        catch (UserException ex)
        {
            return Fail(ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            Log.Write("Phát hành thất bại", ex);
            return Fail("Tài khoản Windows này không có quyền ghi vào thư mục nguồn, hoặc có file đang bị khóa chỉ đọc.\n" + ex.Message);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            Log.Write("Phát hành thất bại", ex);
            return Fail(ex.Message);
        }

        UpdateThisMachine(session, published, files, icons, stagedCopy, warnings);
        session.AcceptPublished(published);
        progress?.Report(Steps.Length);
        Log.Write($"Đã phát hành danh mục bản {published.Revision}");
        return new PublishResult(published.Revision, null, false, warnings);
    }

    private static PublishResult Fail(string message) => new(0, message, false, []);

    private static FileStream AcquireLock(string source)
    {
        string folder = Path.Combine(source, Catalog.LauncherFolder);
        Directory.CreateDirectory(folder);
        try
        {
            return new FileStream(Path.Combine(folder, "publish.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None,
                1, FileOptions.DeleteOnClose);
        }
        catch (IOException)
        {
            throw new UserException("Admin khác đang phát hành. Hãy thử lại sau ít phút.");
        }
    }

    /// <summary>Tool đang chạy trên máy admin sẽ khóa file, nên lỗi ở đây không làm hỏng việc phát hành.</summary>
    private static void UpdateThisMachine(AdminSession session, CatalogDoc published, IReadOnlyList<string> files,
        IReadOnlyList<string> icons, string staged, List<string> warnings)
    {
        string app = session.AppFolder;
        if (ToolImport.IsSameOrInside(Path.GetFullPath(app), Path.GetFullPath(session.SourceFolder))) return;
        TryRun(warnings, "Chưa cập nhật được danh mục trên máy này, hãy bấm Check for Update", () =>
        {
            if (!Directory.Exists(app)) throw new DirectoryNotFoundException($"Không có thư mục {app}");
            foreach (string file in files)
                TryRun(warnings, $"Chưa cập nhật được {file} trên máy này, hãy đóng phần mềm đang chạy rồi bấm Check for Update",
                    () => CopyFile(Path.Combine(staged, file), Path.Combine(app, file)));
            foreach (string icon in icons)
                CopyFile(Path.Combine(session.StagedIconFolder, icon), Path.Combine(AdminSession.IconFolder(app), icon));
            JsonFile.WriteText(AdminSession.CatalogPath(app), published.ToJson());
        });
    }

    private static void TryRun(List<string> warnings, string failure, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write(failure, ex);
            warnings.Add($"{failure}: {ex.Message}");
        }
    }

    private static void Archive(string root, string archive, string relative)
    {
        string from = Path.Combine(root, relative);
        if (File.Exists(from)) CopyFile(from, Path.Combine(archive, relative));
    }

    /// <summary>Sao lưu xong toàn bộ rồi mới xóa.</summary>
    private static void Delete(string root, string archive, PendingDelete target)
    {
        if (Catalog.ResolveInside(root, target.Path) is not { } path) return;
        if (!target.IsFolder)
        {
            if (!File.Exists(path)) return;
            Archive(root, archive, target.Path);
            File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path);
            return;
        }

        if (!Directory.Exists(path)) return;
        string[] files = Directory.GetFiles(path, "*", ToolImport.AllFiles);
        foreach (string file in files) Archive(root, archive, Path.GetRelativePath(root, file));
        foreach (string file in files) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(path, recursive: true);
    }

    internal static void CopyFile(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        string temp = to + ".tmp~";
        try
        {
            File.Copy(from, temp, overwrite: true);
            File.SetAttributes(temp, FileAttributes.Normal);
            if (File.Exists(to)) File.SetAttributes(to, FileAttributes.Normal);
            File.Move(temp, to, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
