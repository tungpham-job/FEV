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

/// <param name="Version">Phiên bản đã cài, hoặc phiên bản không cài được.</param>
public sealed record UpdateResult(bool Succeeded, string Version);

/// <summary>
/// Cài bản launcher mới đã được chép vào thư mục ứng dụng. Chỉ dùng cho launcher cài bằng bộ cài.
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

    private sealed record Attempt(string Version, string Sha256, DateTime At, bool Reported = false);

    private string AttemptPath => Path.Combine(_folder, "attempt.json");

    /// <summary>Kết quả của lần cập nhật vừa chạy, hoặc null. Mỗi lần cập nhật chỉ báo một lần.</summary>
    public UpdateResult? TakeResult()
    {
        if (ReadAttempt() is not { } attempt) return null;
        if (attempt.Version == currentVersion)
        {
            TryDelete(AttemptPath);
            Log.Write($"Đã tự cập nhật lên {currentVersion}");
            return new UpdateResult(true, currentVersion);
        }
        if (attempt.Reported) return null;
        Log.Write($"Lần cập nhật lên {attempt.Version} không thành công, vẫn dùng {currentVersion}. Xem {Path.Combine(_folder, "setup.log")}");
        try
        {
            WriteAttempt(attempt with { Reported = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write($"Không ghi được {AttemptPath}: {ex.Message}");
        }
        return new UpdateResult(false, attempt.Version);
    }

    /// <summary>Trả về bộ cài dùng được, hoặc null khi không có bản mới hay file chưa chép xong. Không gọi trên luồng giao diện.</summary>
    /// <param name="retryNow">Người dùng vừa yêu cầu cài, nên không chờ sau lần cài hỏng trước.</param>
    public UpdatePackage? Prepare(string appFolder, bool retryNow = false)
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
        if (!retryNow && ReadAttempt() is { } last && last.Sha256 == expected && DateTime.UtcNow - last.At is { } age && age >= TimeSpan.Zero && age < RetryAfter) return null;

        string? key = null;
        try
        {
            var source = new FileInfo(Path.Combine(VersionDoc.FolderIn(appFolder), name));
            if (!source.Exists) return null;
            key = $"{expected}|{source.Length}|{source.LastWriteTimeUtc.Ticks}";
            if (!retryNow && key == _badFile && DateTime.UtcNow - _badAt < RecheckAfter) return null;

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

    /// <summary>Chạy bộ cài. Launcher phải thoát ngay sau đó; bộ cài mở lại launcher, kể cả khi cài hỏng.</summary>
    /// <param name="environment">Biến môi trường thêm cho bộ cài và launcher được mở lại.</param>
    /// <param name="showProgress">Hiện cửa sổ tiến trình, khi người dùng đang chờ.</param>
    /// <returns>False nếu không chạy được bộ cài.</returns>
    public bool Start(UpdatePackage package, string installFolder, bool showProgress, IReadOnlyDictionary<string, string> environment)
    {
        _ready = null;
        try
        {
            WriteAttempt(new Attempt(package.Version, package.Sha256, DateTime.UtcNow));
            var start = new ProcessStartInfo(package.SetupPath) { UseShellExecute = false, WorkingDirectory = _folder };
            foreach (string argument in Arguments(installFolder, _folder, showProgress, Environment.ProcessPath!)) start.ArgumentList.Add(argument);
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

    /// <param name="reopen">Launcher được mở lại nếu cài hỏng và thư mục cài chưa có launcher.</param>
    public static string[] Arguments(string installFolder, string logFolder, bool showProgress, string reopen) =>
        [showProgress ? "/SILENT" : "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/UPDATE=1",
            $"/DIR={installFolder}", $"/REOPEN={reopen}", $"/LOG={Path.Combine(logFolder, "setup.log")}"];

    private void WriteAttempt(Attempt attempt) => JsonFile.WriteText(AttemptPath, JsonSerializer.Serialize(attempt, JsonFile.Options));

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