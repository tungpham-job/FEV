using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace FuruToolLauncher.Core;

/// <summary>Nội dung update\version.json, do build_setup.bat tạo cùng bộ cài.</summary>
public sealed class VersionDoc
{
    public string? Version { get; set; }
    public string? File { get; set; }
    public string? Sha256 { get; set; }

    public static string FolderIn(string appFolder) => Path.Combine(appFolder, Catalog.LauncherFolder, "update");

    /// <summary>Null khi chưa có file, file hỏng hoặc phiên bản không mới hơn.</summary>
    public static VersionDoc? ReadNewer(string appFolder, string currentVersion)
    {
        string path = Path.Combine(FolderIn(appFolder), "version.json");
        try
        {
            if (!System.IO.File.Exists(path)) return null;
            VersionDoc? doc = JsonSerializer.Deserialize<VersionDoc>(JsonFile.ReadShared(path), JsonFile.Options);
            return System.Version.TryParse(doc?.Version, out Version? found) && System.Version.TryParse(currentVersion, out Version? current)
                && found > current ? doc : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Write($"Không đọc được {path}: {ex.Message}");
            return null;
        }
    }
}

/// <summary>Bộ cài đã chép về và đúng SHA-256.</summary>
public sealed record UpdatePackage(string Version, string Sha256, string SetupPath);

/// <summary>
/// Cài bản launcher mới mà FDIS-Update đã chép vào thư mục ứng dụng.
/// Bộ cài được chép sang thư mục dữ liệu rồi mới kiểm tra và chạy, để đồng bộ không sửa file giữa chừng.
/// </summary>
public sealed class SelfUpdate(string dataFolder, string currentVersion)
{
    /// <summary>Cài hỏng thì bản cũ được mở lại; chờ lâu mới thử tiếp để không lặp mãi.</summary>
    private static readonly TimeSpan RetryAfter = TimeSpan.FromHours(4);
    private static readonly TimeSpan RecheckAfter = TimeSpan.FromMinutes(1);

    private readonly string _folder = Path.Combine(dataFolder, "update");
    private UpdatePackage? _ready;
    private string? _badFile;
    private DateTime _badAt;

    private sealed record Attempt(string Version, string Sha256, DateTime At);

    private string AttemptPath => Path.Combine(_folder, "attempt.json");

    /// <summary>Lần chạy này là ngay sau khi tự cập nhật xong. Chỉ trả về true một lần.</summary>
    public bool TakeFinished()
    {
        if (ReadAttempt() is not { } attempt) return false;
        if (attempt.Version != currentVersion)
        {
            Log.Write($"Lần cập nhật lên {attempt.Version} không thành công, vẫn dùng {currentVersion}. Xem {Path.Combine(_folder, "setup.log")}");
            return false;
        }
        TryDelete(AttemptPath);
        Log.Write($"Đã tự cập nhật lên {currentVersion}");
        return true;
    }

    /// <summary>Trả về bộ cài dùng được, hoặc null khi không có bản mới hay file chưa chép xong. Không gọi trên luồng giao diện.</summary>
    public UpdatePackage? Prepare(string appFolder)
    {
        if (VersionDoc.ReadNewer(appFolder, currentVersion) is not { } doc)
        {
            _ready = null;
            DeleteLeftovers();
            return null;
        }
        // Chỉ nhận tên file nằm ngay trong thư mục update
        if (doc.File is not { Length: > 0 } name || Path.GetFileName(name) != name || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            || doc.Sha256 is not { Length: 64 } expected) return null;
        if (_ready is not null && _ready.Sha256 == expected && File.Exists(_ready.SetupPath)) return _ready;
        if (ReadAttempt() is { } last && last.Sha256 == expected && DateTime.UtcNow - last.At is { } age && age >= TimeSpan.Zero && age < RetryAfter) return null;

        string? key = null;
        try
        {
            var source = new FileInfo(Path.Combine(VersionDoc.FolderIn(appFolder), name));
            if (!source.Exists) return null;
            key = $"{expected}|{source.Length}|{source.LastWriteTimeUtc.Ticks}";
            if (key == _badFile && DateTime.UtcNow - _badAt < RecheckAfter) return null;

            Directory.CreateDirectory(_folder);
            string copy = Path.Combine(_folder, "setup.exe");
            source.CopyTo(copy, overwrite: true);
            File.SetAttributes(copy, FileAttributes.Normal);
            string actual;
            using (FileStream stream = File.OpenRead(copy)) actual = Convert.ToHexString(SHA256.HashData(stream));
            if (string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                return _ready = new UpdatePackage(doc.Version!, expected, copy);
            File.Delete(copy);
            Log.Write($"Bộ cài launcher {doc.Version} chưa đúng SHA-256, có thể chưa chép xong");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write($"Chưa lấy được bộ cài launcher {doc.Version}: {ex.Message}");
        }
        _badFile = key;
        _badAt = DateTime.UtcNow;
        return null;
    }

    /// <summary>Chạy bộ cài im lặng. Launcher phải thoát ngay sau đó; bộ cài mở lại launcher, kể cả khi cài hỏng.</summary>
    /// <param name="environment">Biến môi trường thêm cho bộ cài và launcher được mở lại.</param>
    /// <returns>False nếu không chạy được bộ cài.</returns>
    public bool Start(UpdatePackage package, IReadOnlyDictionary<string, string> environment)
    {
        _ready = null;
        try
        {
            JsonFile.WriteText(AttemptPath, JsonSerializer.Serialize(new Attempt(package.Version, package.Sha256, DateTime.UtcNow), JsonFile.Options));
            var start = new ProcessStartInfo(package.SetupPath) { UseShellExecute = false, WorkingDirectory = _folder };
            foreach (string argument in Arguments(Installation.Folder, _folder)) start.ArgumentList.Add(argument);
            foreach ((string name, string value) in environment) start.Environment[name] = value;
            using Process? process = Process.Start(start);
            Log.Write($"Đang cài launcher {package.Version}");
            return process is not null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            Log.Write($"Không chạy được bộ cài launcher {package.Version}", ex);
            return false;
        }
    }

    public static string[] Arguments(string installFolder, string logFolder) =>
        ["/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/UPDATE=1", $"/DIR={installFolder}", $"/LOG={Path.Combine(logFolder, "setup.log")}"];

    private Attempt? ReadAttempt()
    {
        try
        {
            return File.Exists(AttemptPath) ? JsonSerializer.Deserialize<Attempt>(File.ReadAllText(AttemptPath), JsonFile.Options) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private void DeleteLeftovers()
    {
        TryDelete(Path.Combine(_folder, "setup.exe"));
        TryDelete(AttemptPath);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Bộ cài vừa mở lại launcher có thể chưa thoát hẳn; lần kiểm tra sau xóa tiếp
        }
    }
}