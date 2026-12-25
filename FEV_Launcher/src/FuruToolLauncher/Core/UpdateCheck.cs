using System.Diagnostics;
using System.IO;

namespace FuruToolLauncher.Core;

/// <summary>Kết quả so máy này với thư mục nguồn.</summary>
/// <param name="LauncherVersion">Phiên bản launcher mới hơn ở nguồn; null khi không có.</param>
/// <param name="NewCatalog">Danh sách tool ở nguồn khác với máy này.</param>
/// <param name="PendingLauncher">Phiên bản mới đã có trên máy này, chỉ còn cài hoặc mở lại launcher.</param>
/// <param name="Plan">Các file khác nhau; chỉ có khi người dùng bấm Check for Update, vì phải đọc cả thư mục nguồn.</param>
public sealed record UpdateCheck(bool SourceReachable, string? LauncherVersion, bool NewCatalog, string? PendingLauncher = null, MirrorPlan? Plan = null)
{
    public bool HasNews => LauncherVersion is not null || NewCatalog || Plan is { FileCount: > 0 };

    /// <summary>Có thể chờ lâu khi mất mạng, không gọi trên luồng giao diện.</summary>
    /// <exception cref="UserException">Danh mục ở nguồn bị hỏng hoặc cần launcher mới hơn.</exception>
    /// <param name="selfUpdateFolder">Thư mục ứng dụng trên máy này; null nếu launcher không tự cập nhật được.</param>
    /// <param name="launcherExe">Đường dẫn tương đối của launcher khi nó chạy ngay trong thư mục ứng dụng; khi đó không dùng bộ cài.</param>
    public static UpdateCheck Run(string sourceFolder, int localRevision, string currentVersion, string? selfUpdateFolder = null, string? launcherExe = null)
    {
        if (!Directory.Exists(sourceFolder)) return new UpdateCheck(false, null, false);
        string? Newer(string folder) => launcherExe is null ? VersionDoc.ReadNewer(folder, currentVersion)?.Version
            : NewerExe(Path.Combine(folder, launcherExe), currentVersion);
        string? launcher = Newer(sourceFolder);
        string? pending = launcher is null || selfUpdateFolder is null ? null : Newer(selfUpdateFolder);
        if (pending != launcher) pending = null;
        return new UpdateCheck(true, pending is null ? launcher : null,
            AdminSession.ReadSource(sourceFolder) is { } doc && doc.Revision != localRevision, pending);
    }

    private static string? NewerExe(string path, string currentVersion)
    {
        if (!File.Exists(path)) return null;
        string? found = FileVersionInfo.GetVersionInfo(path).ProductVersion;
        return Version.TryParse(found, out Version? version) && Version.TryParse(currentVersion, out Version? current) && version > current ? found : null;
    }
}
