using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FuruToolLauncher.Core;

/// <summary>Một lần mở tool, dùng cho danh sách Tools gần đây.</summary>
public sealed record RecentTool(string Id, DateTime At);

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

    /// <summary>Phím tắt riêng của tool yêu thích, theo ID tool. Chỉ có hiệu lực khi tool còn trong tab ★.</summary>
    public Dictionary<string, Hotkey> ToolKeys { get; } = [];

    public const int MaxRecent = 10;

    /// <summary>Tool mở gần đây, mới nhất trước. Có thể chứa tool đã bị xóa.</summary>
    public List<RecentTool> Recent { get; } = [];

    /// <summary>Ghi tool vừa mở lên đầu danh sách gần đây.</summary>
    public void AddRecent(string id, DateTime at)
    {
        Recent.RemoveAll(r => r.Id == id);
        Recent.Insert(0, new RecentTool(id, at));
        if (Recent.Count > MaxRecent) Recent.RemoveRange(MaxRecent, Recent.Count - MaxRecent);
    }

    /// <summary>Tool đang dùng phím tắt này; null nếu chưa có.</summary>
    public string? ToolOfKey(Hotkey key) => ToolKeys.FirstOrDefault(p => p.Value == key).Key;

    private UserSettings(string path) => _path = path;

    private sealed class Dto
    {
        public Dictionary<string, string?>? ToolHotkeys { get; set; }
        public List<RecentTool?>? Recent { get; set; }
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
        ReadToolKeys(dto.ToolHotkeys);
        foreach (RecentTool r in (dto.Recent ?? []).OfType<RecentTool>().Where(r => !string.IsNullOrWhiteSpace(r.Id)).Take(MaxRecent))
            if (Recent.All(x => x.Id != r.Id)) Recent.Add(r);
        _savedIcons = UsedIcons();
    }

    /// <summary>Bỏ phím sai hoặc trùng; mỗi phím chỉ thuộc một tool.</summary>
    private void ReadToolKeys(Dictionary<string, string?>? keys)
    {
        ToolKeys.Clear();
        foreach ((string id, string? text) in keys ?? [])
        {
            if (!string.IsNullOrWhiteSpace(id) && Hotkey.TryParse(text, out Hotkey? key) && key.IsToolKey && ToolOfKey(key) is null) ToolKeys[id] = key;
            else Log.Write($"Bỏ qua phím tắt riêng không hợp lệ: {id} {text}");
        }
    }

    #region Xuất, nhập

    /// <summary>Các mục ở trang Cá nhân và Giao diện, dùng khi xuất ra file. Không có thư mục ứng dụng, thư mục nguồn và tool gần đây.</summary>
    private static readonly string[] PortableNames = ["format", "hotkey", "defaultTabId", "favoriteGroups", "toolHotkeys", "appearance", "animations", "acrylic"];

    /// <summary>Nội dung để xuất ra file; giống user.json nhưng chỉ có các mục ở trang Cá nhân và Giao diện.</summary>
    public JsonObject ToPortable()
    {
        WriteTo(_raw);
        var result = NewObject();
        foreach (string name in PortableNames)
            if (_raw.TryGetPropertyValue(name, out JsonNode? value)) result[name] = value?.DeepClone();
        return result;
    }

    /// <summary>Đọc phần thiết lập trong file xuất. Thư mục icon là của thiết lập đang dùng.</summary>
    /// <exception cref="JsonException">Nội dung không đúng.</exception>
    public UserSettings ReadPortable(JsonObject portable)
    {
        var other = new UserSettings(_path);
        other.Read(portable.ToJsonString());
        return other;
    }

    /// <summary>Thay các mục ở trang Cá nhân và Giao diện bằng của thiết lập khác. Chưa lưu.</summary>
    public void ReplaceWith(UserSettings other)
    {
        Hotkey = other.Hotkey;
        DefaultTabId = other.DefaultTabId;
        Favorites.Load(other.Favorites.ToDocs());
        ToolKeys.Clear();
        foreach ((string id, Hotkey key) in other.ToolKeys) ToolKeys[id] = key;
        Appearance = other.Appearance;
        Animations = other.Animations;
        Acrylic = other.Acrylic;
    }

    /// <summary>Đường dẫn đầy đủ của icon cá nhân; null nếu tên không hợp lệ.</summary>
    public string? IconPath(string name) => Path.GetFileName(name) == name && name.Length > 0 ? Path.Combine(IconFolder, name) : null;

    public IEnumerable<string> IconNames => UsedIcons();

    #endregion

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
            WriteTo(_raw);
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

    private void WriteTo(JsonObject raw)
    {
        raw["defaultTabId"] = DefaultTabId;
        raw["format"] = CurrentFormat;
        raw["favoriteGroups"] = JsonSerializer.SerializeToNode(Favorites.ToDocs(), JsonFile.Options);
        raw.Remove("favorites");

        raw["appearance"] = Appearance is null ? null : JsonSerializer.SerializeToNode(Appearance, JsonFile.Options);
        // Chỉ ghi khi khác mặc định, để đổi mặc định ở bản sau vẫn có hiệu lực
        SetOrRemove(raw, "hotkey", Hotkey.ToString(), Hotkey.Default.ToString());
        SetOrRemove(raw, "appFolder", AppFolder, DefaultAppFolder);
        SetOrRemove(raw, "sourceFolder", SourceFolder, DefaultSourceFolder);
        SetOrRemove(raw, "animations", Animations, true);
        SetOrRemove(raw, "acrylic", Acrylic, true);
        if (ToolKeys.Count == 0) raw.Remove("toolHotkeys");
        else raw["toolHotkeys"] = new JsonObject(ToolKeys.Select(p => KeyValuePair.Create(p.Key, (JsonNode?)JsonValue.Create(p.Value.ToString()))));
        if (Recent.Count == 0) raw.Remove("recent");
        else raw["recent"] = JsonSerializer.SerializeToNode(Recent, JsonFile.Options);
    }

    private static void SetOrRemove<T>(JsonObject raw, string name, T value, T defaultValue)
    {
        if (EqualityComparer<T>.Default.Equals(value, defaultValue)) raw.Remove(name);
        else raw[name] = JsonValue.Create(value);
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
