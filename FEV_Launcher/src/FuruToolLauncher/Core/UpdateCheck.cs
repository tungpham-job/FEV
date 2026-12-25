using System.Diagnostics;
using System.IO;

namespace FuruToolLauncher.Core;

/// <summary>Kết quả so máy này với thư mục nguồn.</summary>
/// <param name="LauncherVersion">Phiên bản launcher mới hơn ở nguồn; null khi không có.</param>
/// <param name="NewCatalog">Danh sách tool ở nguồn khác với máy này.</param>
/// <param name="PendingLauncher">Phiên bản mới đã có trên máy này, chỉ còn mở lại launcher.</param>
/// <param name="Plan">Các file khác nhau; chỉ có khi người dùng bấm Check for Update, vì phải đọc cả thư mục nguồn.</param>
public sealed record UpdateCheck(bool SourceReachable, string? LauncherVersion, bool NewCatalog, string? PendingLauncher = null, MirrorPlan? Plan = null)
{
    public bool HasNews => LauncherVersion is not null || NewCatalog || Plan is { FileCount: > 0 };

    /// <summary>Có thể chờ lâu khi mất mạng, không gọi trên luồng giao diện.</summary>
    /// <exception cref="UserException">Danh mục ở nguồn bị hỏng hoặc cần launcher mới hơn.</exception>
    /// <param name="appFolder">Thư mục ứng dụng trên máy này; null nếu launcher không tự mở lại được.</param>
    /// <param name="launcherExe">Đường dẫn tương đối của launcher trong thư mục ứng dụng; null nếu launcher chạy ở nơi khác, khi đó chỉ so danh mục.</param>
    public static UpdateCheck Run(string sourceFolder, int localRevision, string currentVersion, string? appFolder = null, string? launcherExe = null)
    {
        if (!Directory.Exists(sourceFolder)) return new UpdateCheck(false, null, false);
        string? Newer(string? folder) => folder is null || launcherExe is null ? null : NewerExe(Path.Combine(folder, launcherExe), currentVersion);
        string? launcher = Newer(sourceFolder);
        string? pending = launcher is null ? null : Newer(appFolder);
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
