using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FuruToolLauncher.Core;

/// <summary>Thiết lập cá nhân, mặc định trong %AppData%\FuruToolLauncher\user.json.</summary>
public sealed class UserSettings
{
    public const string DefaultAppFolder = @"C:\tool\FURU_TOOLS\_SysApps";
    public const string DefaultSourceFolder = @"E:\FDIS\__realsync_FDIS\FURU_TOOLS\_SysApps";
    public static readonly string DefaultPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FuruToolLauncher", "user.json");

    private readonly string _path;
    private readonly List<string> _favorites = [];
    // Giữ nguyên nội dung gốc để không làm mất các mục mà phiên bản này không dùng
    private JsonObject _raw = NewObject();
    private bool _canSave = true;

    public Hotkey Hotkey { get; set; } = Hotkey.Default;

    /// <summary>Tab hiện khi mở launcher; null là tab đầu tiên của danh mục.</summary>
    public string? DefaultTabId { get; set; }

    /// <summary>ID các tool đã ghim, theo thứ tự ghim. Có thể chứa ID của tool không còn trong danh mục.</summary>
    public IReadOnlyList<string> Favorites => _favorites;

    /// <summary>Thư mục chứa tool và danh mục, chỉ có hiệu lực trên máy này.</summary>
    public string AppFolder { get; set; } = DefaultAppFolder;

    /// <summary>Thư mục nguồn để admin phát hành, chỉ có hiệu lực trên máy này.</summary>
    public string SourceFolder { get; set; } = DefaultSourceFolder;

    /// <summary>Giao diện riêng; null khi dùng mặc định của công ty.</summary>
    public AppearanceDoc? Appearance { get; set; }

    private UserSettings(string path) => _path = path;

    private sealed class Dto
    {
        public string? Hotkey { get; set; }
        public string? DefaultTabId { get; set; }
        public List<string?>? Favorites { get; set; }
        public string? AppFolder { get; set; }
        public string? SourceFolder { get; set; }
        public AppearanceDoc? Appearance { get; set; }
    }

    public static UserSettings Load(string path)
    {
        var settings = new UserSettings(path);
        try
        {
            if (File.Exists(path)) settings.Read(File.ReadAllText(path));
        }
        catch (JsonException ex)
        {
            Log.Write("user.json bị hỏng, dùng thiết lập mặc định và giữ bản hỏng trong user.json.bad", ex);
            settings.KeepBrokenFile();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Không ghi đè file chưa đọc được, nếu không sẽ mất thiết lập cũ của người dùng
            Log.Write("Không đọc được user.json, dùng thiết lập mặc định", ex);
            settings._canSave = false;
        }
        return settings;
    }

    private void Read(string json)
    {
        JsonNode? node = JsonNode.Parse(json, new JsonNodeOptions { PropertyNameCaseInsensitive = true });
        if (node is not JsonObject raw) throw new JsonException("Nội dung không phải một đối tượng JSON.");
        Dto dto = raw.Deserialize<Dto>(JsonFile.Options)!;
        _raw = raw;

        if (Hotkey.TryParse(dto.Hotkey, out Hotkey? hotkey)) Hotkey = hotkey;
        else if (dto.Hotkey is not null) Log.Write($"Phím tắt không hợp lệ trong user.json: {dto.Hotkey}");
        DefaultTabId = dto.DefaultTabId;
        if (Path.IsPathFullyQualified(dto.AppFolder ?? "")) AppFolder = dto.AppFolder!;
        if (Path.IsPathFullyQualified(dto.SourceFolder ?? "")) SourceFolder = dto.SourceFolder!;
        Appearance = dto.Appearance;
        _favorites.AddRange((dto.Favorites ?? []).OfType<string>().Distinct());
    }

    public bool IsFavorite(string toolId) => _favorites.Contains(toolId);

    public void ToggleFavorite(string toolId)
    {
        if (!_favorites.Remove(toolId)) _favorites.Add(toolId);
    }

    /// <summary>Trả về false nếu không ghi được; thiết lập vẫn có hiệu lực đến khi thoát launcher.</summary>
    public bool Save()
    {
        if (!_canSave) return false;
        try
        {
            _raw["defaultTabId"] = DefaultTabId;
            _raw["hotkey"] = Hotkey.ToString();
            _raw["favorites"] = new JsonArray(_favorites.Select(id => (JsonNode?)JsonValue.Create(id)).ToArray());

            _raw["appearance"] = Appearance is null ? null : JsonSerializer.SerializeToNode(Appearance, JsonFile.Options);
            // Chỉ ghi khi khác mặc định, để đổi mặc định ở bản sau vẫn có hiệu lực
            SetOrRemove("appFolder", AppFolder, DefaultAppFolder);
            SetOrRemove("sourceFolder", SourceFolder, DefaultSourceFolder);
            JsonFile.WriteText(_path, _raw.ToJsonString(JsonFile.Options));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write("Không lưu được user.json", ex);
            return false;
        }
    }

    private void SetOrRemove(string name, string value, string defaultValue)
    {
        if (value == defaultValue) _raw.Remove(name);
        else _raw[name] = value;
    }

    private void KeepBrokenFile()
    {
        try
        {
            File.Copy(_path, _path + ".bad", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write("Không giữ được bản user.json hỏng", ex);
            _canSave = false;
        }
    }

    private static JsonObject NewObject() => new(new JsonNodeOptions { PropertyNameCaseInsensitive = true });
}
