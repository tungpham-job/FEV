using System.IO;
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

    /// <summary>Số bản của catalog.json đang có trong thư mục ứng dụng; 0 khi file bị mất hoặc hỏng,
    /// dù <see cref="Current"/> vẫn dùng được bản dự phòng.</summary>
    public int InstalledRevision { get; private set; }

    public CatalogStore(string appFolder, string cacheFolder)
    {
        AppFolder = appFolder;
        CatalogPath = AdminSession.CatalogPath(appFolder);
        IconFolder = AdminSession.IconFolder(appFolder);

        // Mỗi thư mục ứng dụng có bản dự phòng riêng để dữ liệu thử không lẫn với dữ liệu thật
        _cachePath = Path.Combine(cacheFolder, $"catalog.{AdminSession.PathKey(appFolder)}.json");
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
                InstalledRevision = 0;
                return Current is null && LoadCache();
            }

            var stamp = (info.LastWriteTimeUtc, info.Length);
            if (stamp == _lastStamp) return false;

            string json = JsonFile.ReadShared(CatalogPath);
            // Chỉ ghi nhớ sau khi đọc được, để file đang bị khóa sẽ được thử lại ở lần sau
            _lastStamp = stamp;

            Catalog catalog = Catalog.Parse(json, AppFolder);
            foreach (string warning in catalog.Warnings) Log.Write(warning);
            Current = catalog;
            InstalledRevision = catalog.Revision;
            _lastError = null;
            SaveCache(json);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            // Refresh chạy định kỳ, chỉ ghi log khi lỗi thay đổi
            if (_lastError != ex.Message) Log.Write($"Không đọc được danh mục {CatalogPath}: {ex.Message}");
            _lastError = ex.Message;
            // File đang bị khóa thì chưa biết gì mới, giữ số cũ
            if (ex is JsonException or InvalidDataException) InstalledRevision = 0;
            return Current is null && LoadCache();
        }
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
