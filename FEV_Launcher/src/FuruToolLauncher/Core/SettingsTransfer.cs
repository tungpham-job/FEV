using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FuruToolLauncher.Core;

/// <summary>Thiết lập đọc từ file xuất, chưa áp dụng.</summary>
/// <param name="Icons">Icon của tool cá nhân, theo tên file.</param>
public sealed record ImportedSettings(UserSettings Settings, IReadOnlyDictionary<string, byte[]> Icons)
{
    /// <summary>Tool cá nhân có file hoặc thư mục không còn trên máy này.</summary>
    public IReadOnlyList<string> MissingPaths => [.. Settings.Favorites.Items
        .Where(i => i.IsOwn && !(i.IsFolder ? Directory.Exists(i.Path) : File.Exists(i.Path))).Select(i => i.Path!)];
}

/// <summary>
/// Xuất, nhập toàn bộ thiết lập ở trang Cá nhân và Giao diện. File là JSON, có kèm icon của tool cá nhân
/// để dùng được trên máy khác. Không chứa thư mục ứng dụng, thư mục nguồn và tool gần đây.
/// </summary>
public static class SettingsTransfer
{
    private const string FileType = "FuruToolLauncher.settings";
    private const int FileVersion = 1;
    private const int MaxIconBytes = 1024 * 1024;

    /// <summary>File sao lưu tự tạo trước mỗi lần nhập, nằm cạnh user.json.</summary>
    public const string BackupName = "thiet-lap-truoc-khi-nhap.json";

    /// <summary>Tên file xuất có tên máy để biết thiết lập lấy từ máy nào, ví dụ FuruToolLauncher_F00328_20261226.json.</summary>
    public static string DefaultFileName(string machine, DateTime now)
    {
        // Bỏ ký tự không dùng được trong tên file; tên máy Windows thường không có, nhưng phòng trường hợp
        string safe = string.Concat(machine.Trim().Where(c => !Path.GetInvalidFileNameChars().Contains(c) && c != ' '));
        return safe.Length == 0 ? $"FuruToolLauncher_{now:yyyyMMdd}.json" : $"FuruToolLauncher_{safe}_{now:yyyyMMdd}.json";
    }

    public static string Export(UserSettings settings)
    {
        var icons = new JsonObject();
        foreach (string name in settings.IconNames)
        {
            try
            {
                if (settings.IconPath(name) is { } path && File.Exists(path)) icons[name] = Convert.ToBase64String(File.ReadAllBytes(path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Thiếu icon thì tool dùng icon mặc định, vẫn xuất được phần còn lại
                Log.Write($"Không đọc được icon {name} khi xuất", ex);
            }
        }
        var root = new JsonObject
        {
            ["type"] = FileType,
            ["version"] = FileVersion,
            ["app"] = AppInfo.Version,
            ["settings"] = settings.ToPortable(),
            ["icons"] = icons,
        };
        return root.ToJsonString(JsonFile.Options);
    }

    /// <summary>Ghi file xuất.</summary>
    /// <exception cref="IOException">Không ghi được.</exception>
    public static void ExportTo(UserSettings settings, string path) => JsonFile.WriteText(path, Export(settings));

    /// <exception cref="UserException">File không phải file thiết lập của launcher, hoặc bị hỏng.</exception>
    public static ImportedSettings Read(UserSettings current, string json)
    {
        const string notOurs = "File này không phải file thiết lập của FURU Tool Launcher.";
        try
        {
            if (JsonNode.Parse(json, new JsonNodeOptions { PropertyNameCaseInsensitive = true }) is not JsonObject root
                || root["type"]?.GetValueKind() != JsonValueKind.String || (string?)root["type"] != FileType
                || root["settings"] is not JsonObject portable) throw new UserException(notOurs);
            if (root["version"]?.GetValueKind() == JsonValueKind.Number && (int)root["version"]! > FileVersion)
                throw new UserException("File này được xuất từ phiên bản launcher mới hơn. Hãy cập nhật launcher rồi thử lại.");

            UserSettings settings = current.ReadPortable(portable);
            var icons = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            if (root["icons"] is JsonObject list)
            {
                foreach ((string name, JsonNode? value) in list)
                {
                    // Chỉ nhận tên file đơn giản, để không ghi ra ngoài thư mục icon
                    if (current.IconPath(name) is null || value?.GetValueKind() != JsonValueKind.String) continue;
                    byte[] bytes;
                    try
                    {
                        bytes = Convert.FromBase64String((string)value!);
                    }
                    catch (FormatException)
                    {
                        continue;
                    }
                    if (bytes.Length <= MaxIconBytes) icons[name] = bytes;
                }
            }
            return new ImportedSettings(settings, icons);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            throw new UserException(notOurs);
        }
    }

    /// <exception cref="UserException">Không đọc được file.</exception>
    public static ImportedSettings ReadFile(UserSettings current, string path)
    {
        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new UserException($"Không đọc được file.\n\n{ex.Message}");
        }
        return Read(current, json);
    }

    /// <summary>
    /// Giữ thiết lập hiện tại thành file sao lưu, chép icon, rồi thay thiết lập. Trả về đường dẫn file sao lưu.
    /// Thiết lập mới đã có hiệu lực; trả về saved = false nếu không lưu được vào user.json.
    /// </summary>
    /// <exception cref="UserException">Không tạo được file sao lưu hoặc không chép được icon; thiết lập chưa đổi.</exception>
    public static (string Backup, bool Saved) Apply(UserSettings current, ImportedSettings imported, string backupFolder)
    {
        string backup = Path.Combine(backupFolder, BackupName);
        try
        {
            ExportTo(current, backup);
            foreach ((string name, byte[] bytes) in imported.Icons)
            {
                string path = current.IconPath(name)!;
                // Tên icon là chuỗi ngẫu nhiên; file đã có cùng tên là cùng một icon
                if (File.Exists(path)) continue;
                Directory.CreateDirectory(current.IconFolder);
                File.WriteAllBytes(path, bytes);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write("Không nhập được thiết lập", ex);
            throw new UserException($"Chưa nhập được, thiết lập hiện tại chưa thay đổi.\n\n{ex.Message}");
        }
        current.ReplaceWith(imported.Settings);
        return (backup, current.Save());
    }
}
