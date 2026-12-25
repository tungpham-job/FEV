using System.IO;

namespace FuruToolLauncher.Core;

/// <summary>Lỗi do thao tác của người dùng, nội dung hiện thẳng trên màn hình.</summary>
public sealed class UserException(string message) : Exception(message);

/// <summary>Kế hoạch đưa một tool vào danh mục.</summary>
/// <param name="ToolPath">Đường dẫn tương đối của tool trong thư mục ứng dụng.</param>
/// <param name="CopyFrom">Thư mục chứa các file cần chép; null khi file đã có sẵn ở nguồn.</param>
/// <param name="Files">Các file cần chép, tương đối so với <paramref name="CopyFrom"/>.</param>
/// <param name="TargetFolder">Thư mục đích, tương đối so với thư mục ứng dụng.</param>
public sealed record ToolImport(string ToolPath, string? CopyFrom, IReadOnlyList<string> Files, string TargetFolder, long TotalBytes)
{
    /// <summary>Không đi theo liên kết thư mục, để không chép nhầm nơi khác.</summary>
    public static readonly EnumerationOptions AllFiles = new()
    {
        RecurseSubdirectories = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = false,
    };

    /// <summary>Các thư mục như ổ đĩa, Desktop, Downloads chứa nhiều thứ không thuộc tool nên không được chép cả thư mục.</summary>
    public static bool CanCopyFolder(string pickedFile, params string[] otherRoots)
    {
        string folder = Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(Path.GetFullPath(pickedFile))!);
        if (Path.GetPathRoot(folder) is not { } root || folder.Length <= root.Length) return false;

        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        IEnumerable<string> shared =
        [
            profile, Path.Combine(profile, "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            .. otherRoots,
        ];
        // Chặn cả thư mục cha của chúng, ví dụ C:\Users
        return !shared.Where(s => s.Length > 0).Any(s =>
            IsSameOrInside(Path.GetFullPath(s), folder));
    }

    public static bool IsSameOrInside(string path, string folder)
    {
        path = Path.TrimEndingDirectorySeparator(path);
        folder = Path.TrimEndingDirectorySeparator(folder);
        return path.Equals(folder, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
