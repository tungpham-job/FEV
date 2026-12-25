using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FuruToolLauncher.Core;

public enum IconSource { Builtin, File, Exe }

public sealed record CatalogTab(string Id, string Name);

public sealed record CatalogTool(
    string Id, string Name, string TabId, string FullPath, IconSource IconSource, string? Icon, string? IconColor);

public sealed record Appearance(
    int Columns, int TileWidth, int TileHeight, int FontSize, string BackgroundColor, double BackgroundOpacity, double ButtonOpacity)
{
    public static readonly Appearance Default = new(3, 200, 48, 14, "#1F2937", 0.85, 1.0);
}

/// <summary>Danh mục tool đã kiểm tra hợp lệ. Mục sai lẻ bị bỏ qua và ghi vào <see cref="Warnings"/>.</summary>
public sealed partial class Catalog
{
    public const int SupportedSchema = 1;

    private static readonly string[] ToolExtensions = [".exe", ".bat", ".hta"];

    public int Revision { get; private init; }
    public Appearance Appearance { get; private init; } = Appearance.Default;
    public IReadOnlyList<CatalogTab> Tabs { get; private init; } = [];
    public IReadOnlyList<CatalogTool> Tools { get; private init; } = [];
    public IReadOnlyList<string> Warnings { get; private init; } = [];

    /// <exception cref="JsonException">Không phải JSON đúng cấu trúc.</exception>
    /// <exception cref="InvalidDataException">JSON đúng nhưng nội dung không dùng được.</exception>
    public static Catalog Parse(string json, string appFolder)
    {
        Dto dto = JsonSerializer.Deserialize<Dto>(json, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException("Danh mục rỗng.");
        if (dto.SchemaVersion != SupportedSchema)
            throw new InvalidDataException($"Phiên bản cấu trúc danh mục {dto.SchemaVersion} không được hỗ trợ.");

        var warnings = new List<string>();

        var tabs = new List<CatalogTab>();
        foreach (TabDto? tab in (dto.Tabs ?? []).OrderBy(t => t?.Order ?? 0))
        {
            if (string.IsNullOrWhiteSpace(tab?.Id) || string.IsNullOrWhiteSpace(tab.Name) || tabs.Any(t => t.Id == tab.Id))
                warnings.Add($"Bỏ qua tab thiếu thông tin hoặc trùng ID: {tab?.Id} {tab?.Name}");
            else
                tabs.Add(new CatalogTab(tab.Id, tab.Name.Trim()));
        }
        if (tabs.Count == 0) throw new InvalidDataException("Danh mục không có tab nào.");

        var tools = new List<CatalogTool>();
        var toolIds = new HashSet<string>();
        foreach (ToolDto? tool in (dto.Tools ?? []).OrderBy(t => t?.Order ?? 0))
        {
            string label = $"{tool?.Id} {tool?.Name}";
            if (string.IsNullOrWhiteSpace(tool?.Id) || string.IsNullOrWhiteSpace(tool.Name))
                warnings.Add($"Bỏ qua tool thiếu ID hoặc tên: {label}");
            else if (tabs.All(t => t.Id != tool.TabId))
                warnings.Add($"Bỏ qua tool thuộc tab không tồn tại: {label}");
            else if (ResolveToolPath(appFolder, tool.Path) is not { } fullPath)
                warnings.Add($"Bỏ qua tool có đường dẫn không hợp lệ: {label} ({tool.Path})");
            else if (!toolIds.Add(tool.Id))
                warnings.Add($"Bỏ qua tool trùng ID: {label}");
            else
                tools.Add(new CatalogTool(tool.Id, tool.Name.Trim(), tool.TabId!, fullPath, ParseSource(tool.IconSource), tool.Icon, tool.IconColor));
        }

        return new Catalog
        {
            Revision = dto.Revision,
            Appearance = ParseAppearance(dto.Appearance),
            Tabs = tabs,
            Tools = tools,
            Warnings = warnings,
        };
    }

    /// <summary>Trả về null nếu đường dẫn trỏ ra ngoài thư mục ứng dụng hoặc không phải exe, bat, hta.</summary>
    public static string? ResolveToolPath(string appFolder, string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath)) return null;
        try
        {
            string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(appFolder)) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(root, relativePath));
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                && ToolExtensions.Contains(Path.GetExtension(full), StringComparer.OrdinalIgnoreCase)
                ? full : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    public static bool IsColor(string? text) => text is not null && ColorPattern().IsMatch(text);

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex ColorPattern();

    private static IconSource ParseSource(string? text) => text?.ToLowerInvariant() switch
    {
        "file" => IconSource.File,
        "exe" => IconSource.Exe,
        _ => IconSource.Builtin,
    };

    private static Appearance ParseAppearance(AppearanceDto? dto)
    {
        Appearance d = Appearance.Default;
        if (dto is null) return d;
        return new Appearance(
            Math.Clamp(dto.Columns ?? d.Columns, 1, 4),
            Math.Clamp(dto.TileWidth ?? d.TileWidth, 120, 320),
            Math.Clamp(dto.TileHeight ?? d.TileHeight, 36, 88),
            Math.Clamp(dto.FontSize ?? d.FontSize, 11, 22),
            IsColor(dto.BackgroundColor) ? dto.BackgroundColor! : d.BackgroundColor,
            Math.Clamp(dto.BackgroundOpacity ?? d.BackgroundOpacity, 0.2, 1),
            Math.Clamp(dto.ButtonOpacity ?? d.ButtonOpacity, 0, 1));
    }

    private sealed class Dto
    {
        public int SchemaVersion { get; set; }
        public int Revision { get; set; }
        public AppearanceDto? Appearance { get; set; }
        public List<TabDto?>? Tabs { get; set; }
        public List<ToolDto?>? Tools { get; set; }
    }

    private sealed class AppearanceDto
    {
        public int? Columns { get; set; }
        public int? TileWidth { get; set; }
        public int? TileHeight { get; set; }
        public int? FontSize { get; set; }
        public string? BackgroundColor { get; set; }
        public double? BackgroundOpacity { get; set; }
        public double? ButtonOpacity { get; set; }
    }

    private sealed class TabDto
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public int Order { get; set; }
    }

    private sealed class ToolDto
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? TabId { get; set; }
        public string? Path { get; set; }
        public string? IconSource { get; set; }
        public string? Icon { get; set; }
        public string? IconColor { get; set; }
        public int Order { get; set; }
    }
}
