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

    /// <summary>Từ 2: phím tắt chỉ được ghi khi khác mặc định.</summary>
    private const int CurrentFormat = 2;

    private readonly string _path;
    private HashSet<string> _savedIcons = [];
    // Giữ nguyên nội dung gốc để không làm mất các mục mà phiên bản này không dùng
    private JsonObject _raw = NewObject();
    private bool _canSave = true;

    public Hotkey Hotkey { get; set; } = Hotkey.Default;

    /// <summary>Tab hiện khi mở launcher; null là tab đầu tiên của danh mục.</summary>
    public string? DefaultTabId { get; set; }

    /// <summary>Các nhóm của tab ★. Có thể chứa tool công ty không còn trong danh mục.</summary>
    public Favorites Favorites { get; } = new();

    /// <summary>Icon của tool cá nhân, nằm cạnh user.json.</summary>
    public string IconFolder => Path.Combine(Path.GetDirectoryName(_path)!, "icons");

    /// <summary>Thư mục chứa tool và danh mục, chỉ có hiệu lực trên máy này.</summary>
    public string AppFolder { get; set; } = DefaultAppFolder;

    /// <summary>Thư mục nguồn để admin phát hành, chỉ có hiệu lực trên máy này.</summary>
    public string SourceFolder { get; set; } = DefaultSourceFolder;

    /// <summary>Giao diện riêng; null khi dùng mặc định của công ty.</summary>
    public AppearanceDoc? Appearance { get; set; }

    /// <summary>Hiệu ứng khi mở, ẩn, chuyển tab và rê chuột trên launcher. Cố ý không phụ thuộc cài đặt hiệu ứng của Windows.</summary>
    public bool Animations { get; set; } = true;

    /// <summary>Làm mờ phần màn hình phía sau launcher. Cũng không phụ thuộc cài đặt của Windows.</summary>
    public bool Acrylic { get; set; } = true;

    private UserSettings(string path) => _path = path;

    private sealed class Dto
    {
        public int? Format { get; set; }
        public string? Hotkey { get; set; }
        public string? DefaultTabId { get; set; }
        /// <summary>Cách lưu trước bản 1.8.0: chỉ có ID tool công ty, chưa có nhóm.</summary>
        public List<string?>? Favorites { get; set; }
        public List<FavoriteGroupDoc?>? FavoriteGroups { get; set; }
        public string? AppFolder { get; set; }
        public string? SourceFolder { get; set; }
        public AppearanceDoc? Appearance { get; set; }
        public bool? Animations { get; set; }
        public bool? Acrylic { get; set; }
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

        // Bản cũ luôn ghi phím tắt kể cả khi người dùng chưa đổi, nên phím mặc định cũ được chuyển sang mặc định mới
        if (Hotkey.TryParse(dto.Hotkey, out Hotkey? hotkey)) Hotkey = dto.Format is null && hotkey == Hotkey.OldDefault ? Hotkey.Default : hotkey;
        else if (dto.Hotkey is not null) Log.Write($"Phím tắt không hợp lệ trong user.json: {dto.Hotkey}");
        DefaultTabId = dto.DefaultTabId;
        if (Path.IsPathFullyQualified(dto.AppFolder ?? "")) AppFolder = dto.AppFolder!;
        if (Path.IsPathFullyQualified(dto.SourceFolder ?? "")) SourceFolder = dto.SourceFolder!;
        Appearance = dto.Appearance;
        Animations = dto.Animations ?? true;
        Acrylic = dto.Acrylic ?? true;
        if (dto.FavoriteGroups is not null) Favorites.Load(dto.FavoriteGroups);
        else foreach (string id in (dto.Favorites ?? []).OfType<string>().Distinct()) Favorites.Toggle(id);
        _savedIcons = UsedIcons();
    }

    private HashSet<string> UsedIcons() => [.. Favorites.Items.Select(i => i.Icon).OfType<string>()];

    /// <summary>Chép icon vào thư mục cá nhân, trả về tên file. Luôn dùng tên mới để icon cũ còn nguyên nếu không lưu được thiết lập.</summary>
    public string AddIcon(byte[] content, string extension)
    {
        string name = Guid.NewGuid().ToString("N") + extension;
        Directory.CreateDirectory(IconFolder);
        File.WriteAllBytes(Path.Combine(IconFolder, name), content);
        return name;
    }

    /// <summary>Chỉ xóa các icon vừa được bỏ khỏi thiết lập, sau khi thiết lập mới đã lưu xong.</summary>
    private void DeleteUnusedIcons()
    {
        HashSet<string> used = UsedIcons();
        foreach (string name in _savedIcons.Except(used))
        {
            try
            {
                File.Delete(Path.Combine(IconFolder, name));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Write($"Không xóa được icon cũ {name}", ex);
            }
        }
        _savedIcons = used;
    }

    /// <summary>Trả về false nếu không ghi được; thiết lập vẫn có hiệu lực đến khi thoát launcher.</summary>
    public bool Save()
    {
        if (!_canSave) return false;
        try
        {
            _raw["defaultTabId"] = DefaultTabId;
            _raw["format"] = CurrentFormat;
            _raw["favoriteGroups"] = JsonSerializer.SerializeToNode(Favorites.ToDocs(), JsonFile.Options);
            _raw.Remove("favorites");

            _raw["appearance"] = Appearance is null ? null : JsonSerializer.SerializeToNode(Appearance, JsonFile.Options);
            // Chỉ ghi khi khác mặc định, để đổi mặc định ở bản sau vẫn có hiệu lực
            SetOrRemove("hotkey", Hotkey.ToString(), Hotkey.Default.ToString());
            SetOrRemove("appFolder", AppFolder, DefaultAppFolder);
            SetOrRemove("sourceFolder", SourceFolder, DefaultSourceFolder);
            SetOrRemove("animations", Animations, true);
            SetOrRemove("acrylic", Acrylic, true);
            JsonFile.WriteText(_path, _raw.ToJsonString(JsonFile.Options));
            DeleteUnusedIcons();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write("Không lưu được user.json", ex);
            return false;
        }
    }

    private void SetOrRemove<T>(string name, T value, T defaultValue)
    {
        if (EqualityComparer<T>.Default.Equals(value, defaultValue)) _raw.Remove(name);
        else _raw[name] = JsonValue.Create(value);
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
