using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace FuruToolLauncher.Core;

/// <summary>Kết quả so máy này với thư mục nguồn.</summary>
/// <param name="LauncherVersion">Phiên bản launcher mới hơn ở nguồn; null khi không có.</param>
/// <param name="NewCatalog">Danh sách tool ở nguồn khác với máy này.</param>
/// <param name="PendingLauncher">Phiên bản mới đã có trên máy này và launcher sắp tự cài; khi đó không cần chạy FDIS-Update nữa.</param>
public sealed record UpdateCheck(bool SourceReachable, string? LauncherVersion, bool NewCatalog, string? PendingLauncher = null)
{
    /// <summary>FDIS-Update, có trên mọi máy của công ty.</summary>
    public const string UpdaterPath = @"C:\tool\realsync_FDIS\RealSync.exe";
    private const string UpdaterArguments = "-r";

    public bool HasNews => LauncherVersion is not null || NewCatalog;

    public string News => string.Join(", ", new[] { LauncherVersion is null ? null : $"launcher {LauncherVersion}", NewCatalog ? "danh sách tool" : null }.OfType<string>());

    /// <summary>Có thể chờ lâu khi mất mạng, không gọi trên luồng giao diện.</summary>
    /// <exception cref="UserException">Danh mục ở nguồn bị hỏng hoặc cần launcher mới hơn.</exception>
    /// <param name="selfUpdateFolder">Thư mục ứng dụng trên máy này; null nếu launcher không tự cập nhật được.</param>
    public static UpdateCheck Run(string sourceFolder, int localRevision, string currentVersion, string? selfUpdateFolder = null)
    {
        if (!Directory.Exists(sourceFolder)) return new UpdateCheck(false, null, false);
        string? launcher = VersionDoc.ReadNewer(sourceFolder, currentVersion)?.Version;
        string? pending = launcher is null || selfUpdateFolder is null ? null : VersionDoc.ReadNewer(selfUpdateFolder, currentVersion)?.Version;
        if (pending != launcher) pending = null;
        return new UpdateCheck(true, pending is null ? launcher : null,
            AdminSession.ReadSource(sourceFolder) is { } doc && doc.Revision != localRevision, pending);
    }
    /// <summary>Chạy FDIS-Update và chờ đến khi nó tự đóng.</summary>
    /// <exception cref="UserException">Không mở được.</exception>
    public static async Task RunUpdaterAsync()
    {
        if (!File.Exists(UpdaterPath)) throw new UserException($"Không tìm thấy FDIS-Update trên máy này:\n{UpdaterPath}");
        try
        {
            using Process? process = Process.Start(new ProcessStartInfo(UpdaterPath, UpdaterArguments)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(UpdaterPath)!,
            });
            if (process is not null) await process.WaitForExitAsync();
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException)
        {
            Log.Write("Không chạy được FDIS-Update", ex);
            throw new UserException($"Không chạy được FDIS-Update: {ex.Message}");
        }
    }
}
