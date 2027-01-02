using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FuruToolLauncher.Core;

/// <summary>
/// Nội dung nguyên gốc của catalog.json, dùng để sửa và ghi lại.
/// Mục mà phiên bản này không biết được giữ trong Extra để không bị mất khi phát hành.
/// </summary>
public sealed class CatalogDoc
{
    public int SchemaVersion { get; set; }
    public int Revision { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public string? PublishedBy { get; set; }
    public AppearanceDoc? Appearance { get; set; }
    public AdminDoc? Admin { get; set; }
    public List<TabDoc?>? Tabs { get; set; }
    public List<ToolDoc?>? Tools { get; set; }

    /// <summary>ID các tool trong nhóm mặc định của tab ★, theo thứ tự hiện.</summary>
    public List<string?>? DefaultGroup { get; set; }
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    /// <exception cref="JsonException">Không phải JSON đúng cấu trúc.</exception>
    /// <exception cref="InvalidDataException">JSON đúng nhưng phiên bản này không dùng được.</exception>
    public static CatalogDoc Parse(string json)
    {
        CatalogDoc doc = JsonSerializer.Deserialize<CatalogDoc>(json, JsonFile.Options)
            ?? throw new InvalidDataException("Danh mục rỗng.");
        if (doc.SchemaVersion != Catalog.SupportedSchema)
            throw new InvalidDataException($"Phiên bản cấu trúc danh mục {doc.SchemaVersion} không được hỗ trợ.");
        return doc;
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonFile.Options);

    public CatalogDoc Clone() => JsonSerializer.Deserialize<CatalogDoc>(ToJson(), JsonFile.Options)!;

    /// <summary>Danh mục ban đầu khi công ty chưa phát hành lần nào.</summary>
    public static CatalogDoc CreateNew() => new()
    {
        SchemaVersion = Catalog.SupportedSchema,
        Appearance = Core.Appearance.Default.ToDoc(),
        Tabs = [new TabDoc { Id = "design", Name = "設計", Order = 1 }, new TabDoc { Id = "dev", Name = "開発", Order = 2 }],
        Tools = [],
    };
}

public sealed class AppearanceDoc
{
    public int? Columns { get; set; }
    public int? Rows { get; set; }
    public int? TileWidth { get; set; }
    public int? TileHeight { get; set; }
    public int? FontSize { get; set; }
    public int? IconSize { get; set; }
    public string? BackgroundColor { get; set; }
    /// <summary>Mã #RRGGBB hoặc "auto".</summary>
    public string? TextColor { get; set; }
    /// <summary>"none", "shadow" hoặc "outline".</summary>
    public string? TextEffect { get; set; }
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

public sealed class AdminDoc
{
    public string? Algorithm { get; set; }
    public int Iterations { get; set; }
    public string? Salt { get; set; }
    public string? Hash { get; set; }
}

public sealed class TabDoc
{
    public string? Id { get; set; }
    public string? Name { get; set; }
    public int Order { get; set; }
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

public sealed class ToolDoc
{
    public string? Id { get; set; }
    public string? Name { get; set; }
    public string? TabId { get; set; }
    public string? Path { get; set; }

    /// <summary>true khi <see cref="Path"/> là đường dẫn đầy đủ của một thư mục; launcher chỉ mở, không chép.</summary>
    public bool? IsFolder { get; set; }

    /// <summary>true khi <see cref="Path"/> là đường dẫn đầy đủ của file giữ ở ổ mạng; mỗi lần mở tải về máy.</summary>
    public bool? Remote { get; set; }

    /// <summary>Khi tải chương trình về thì chép cả thư mục chứa nó; không ghi là có.</summary>
    public bool? CopyFolder { get; set; }
    public string? IconSource { get; set; }
    public string? Icon { get; set; }
    public string? IconColor { get; set; }
    public int Order { get; set; }

    /// <summary>File của tool do launcher chép vào nguồn; false với tool đã có sẵn từ trước.</summary>
    public bool? Managed { get; set; }
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    public ToolDoc Clone() => JsonSerializer.Deserialize<ToolDoc>(JsonSerializer.Serialize(this, JsonFile.Options), JsonFile.Options)!;
}

/// <summary>Cách đọc, ghi các file JSON của launcher.</summary>
public static class JsonFile
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // Giữ nguyên chữ Việt và chữ Nhật để đọc được bằng mắt
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Ghi qua file tạm rồi đổi tên, để nơi khác không bao giờ đọc phải file ghi dở.</summary>
    public static void WriteText(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, text);
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Đọc mà không khóa file, để đồng bộ vẫn ghi đè được.</summary>
    public static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
