using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace FuruToolLauncher.Core;

/// <summary>Kết quả so máy này với thư mục nguồn.</summary>
/// <param name="LauncherVersion">Phiên bản launcher mới hơn ở nguồn; null khi không có.</param>
/// <param name="NewCatalog">Danh sách tool ở nguồn khác với máy này.</param>
public sealed record UpdateCheck(bool SourceReachable, string? LauncherVersion, bool NewCatalog)
{
    /// <summary>FDIS-Update, có trên mọi máy của công ty.</summary>
    public const string UpdaterPath = @"C:\tool\realsync_FDIS\RealSync.exe";
    private const string UpdaterArguments = "-r";

    private sealed class VersionDoc
    {
        public string? Version { get; set; }
    }

    public bool HasNews => LauncherVersion is not null || NewCatalog;

    public string News => string.Join(", ", new[] { LauncherVersion is null ? null : $"launcher {LauncherVersion}", NewCatalog ? "danh sách tool" : null }.OfType<string>());

    /// <summary>Có thể chờ lâu khi mất mạng, không gọi trên luồng giao diện.</summary>
    /// <exception cref="UserException">Danh mục ở nguồn bị hỏng hoặc cần launcher mới hơn.</exception>
    public static UpdateCheck Run(string sourceFolder, int localRevision, string currentVersion)
    {
        if (!Directory.Exists(sourceFolder)) return new UpdateCheck(false, null, false);
        string? launcher = ReadLauncherVersion(sourceFolder) is { } found
            && Version.TryParse(currentVersion, out Version? current) && found > current ? found.ToString() : null;
        return new UpdateCheck(true, launcher, AdminSession.ReadSource(sourceFolder) is { } doc && doc.Revision != localRevision);
    }

    private static Version? ReadLauncherVersion(string sourceFolder)
    {
        string path = Path.Combine(sourceFolder, Catalog.LauncherFolder, "update", "version.json");
        try
        {
            if (!File.Exists(path)) return null;
            return Version.TryParse(JsonSerializer.Deserialize<VersionDoc>(JsonFile.ReadShared(path), JsonFile.Options)?.Version, out Version? v) ? v : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Write($"Không đọc được {path}: {ex.Message}");
            return null;
        }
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
