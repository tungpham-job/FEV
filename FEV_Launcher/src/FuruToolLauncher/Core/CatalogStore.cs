using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FuruToolLauncher.Core;

/// <summary>
/// Đọc catalog.json trong thư mục ứng dụng và phát hiện thay đổi.
/// File lỗi hoặc chưa có thì dùng bản hợp lệ gần nhất, kể cả sau khi khởi động lại.
/// </summary>
public sealed class CatalogStore
{
    private readonly string _cachePath;
    private (DateTime Time, long Length)? _lastStamp;
    private string? _lastError;

    public string AppFolder { get; }
    public string CatalogPath { get; }
    public string IconFolder { get; }
    public Catalog? Current { get; private set; }

    public CatalogStore(string appFolder, string cacheFolder)
    {
        AppFolder = appFolder;
        CatalogPath = Path.Combine(appFolder, "_launcher", "catalog.json");
        IconFolder = Path.Combine(appFolder, "_launcher", "icons");

        // Mỗi thư mục ứng dụng có bản dự phòng riêng để dữ liệu thử không lẫn với dữ liệu thật
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(Path.TrimEndingDirectorySeparator(appFolder).ToUpperInvariant()));
        _cachePath = Path.Combine(cacheFolder, $"catalog.{Convert.ToHexString(hash, 0, 4)}.json");
    }

    /// <summary>Đọc lại nếu file đã đổi. Trả về true khi <see cref="Current"/> thay đổi.</summary>
    public bool Refresh()
    {
        try
        {
            var info = new FileInfo(CatalogPath);
            if (!info.Exists)
            {
                _lastStamp = null;
                return Current is null && LoadCache();
            }

            var stamp = (info.LastWriteTimeUtc, info.Length);
            if (stamp == _lastStamp) return false;

            string json = ReadShared(CatalogPath);
            // Chỉ ghi nhớ sau khi đọc được, để file đang bị khóa sẽ được thử lại ở lần sau
            _lastStamp = stamp;

            Catalog catalog = Catalog.Parse(json, AppFolder);
            foreach (string warning in catalog.Warnings) Log.Write(warning);
            Current = catalog;
            _lastError = null;
            SaveCache(json);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            // Refresh chạy định kỳ, chỉ ghi log khi lỗi thay đổi
            if (_lastError != ex.Message) Log.Write($"Không đọc được danh mục {CatalogPath}: {ex.Message}");
            _lastError = ex.Message;
            return Current is null && LoadCache();
        }
    }

    /// <summary>Không khóa file, để đồng bộ vẫn ghi đè được trong lúc đọc.</summary>
    private static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private bool LoadCache()
    {
        try
        {
            if (!File.Exists(_cachePath)) return false;
            Current = Catalog.Parse(File.ReadAllText(_cachePath), AppFolder);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            return false;
        }
    }

    private void SaveCache(string json)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_cachePath)!);
            File.WriteAllText(_cachePath, json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write("Không lưu được bản dự phòng của danh mục", ex);
        }
    }
}
