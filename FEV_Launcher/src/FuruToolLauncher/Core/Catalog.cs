using System.IO;
using System.Text.RegularExpressions;

namespace FuruToolLauncher.Core;

public enum IconSource { Builtin, File, Exe }

public sealed record CatalogTab(string Id, string Name);

/// <param name="IsFolder">Mục này là một thư mục, bấm vào thì mở bằng Explorer.</param>
/// <param name="CopyFolder">Khi phải chép chương trình về máy thì chép cả thư mục; tool riêng chỉ chép một file.</param>
public sealed record CatalogTool(
    string Id, string Name, string TabId, string FullPath, IconSource IconSource, string? Icon, string? IconColor, bool IsFolder = false,
    bool CopyFolder = true);

/// <summary>Phần làm chữ trên launcher tách khỏi nền.</summary>
public enum TextEffectKind { None, Shadow, Outline }

/// <param name="TextColor">Màu chữ trên launcher; null là tự chọn trắng hoặc đen theo nền.</param>
public sealed record Appearance(
    int Columns, int Rows, int TileWidth, int TileHeight, int FontSize, int IconSize, string BackgroundColor,
    string? TextColor = null, TextEffectKind TextEffect = TextEffectKind.Shadow)
{
    /// <summary>Ghi vào file khi màu chữ là tự động, để khác với "không có mục này".</summary>
    private const string AutoText = "auto";

    public static readonly Appearance Default = new(2, 5, 200, 46, 16, 36, "#1F2937");

    /// <summary>Các số hàng chọn được; chiều cao launcher theo số hàng, không theo số tool.</summary>
    public static readonly IReadOnlyList<int> RowChoices = [5, 10, 15, 20];

    /// <summary>Khoảng trống tối thiểu trên và dưới icon trong ô, tính gộp.</summary>
    private const int IconMargin = 8;

    /// <summary>Đổi chiều cao ô; icon không còn vừa thì thu nhỏ theo.</summary>
    public Appearance WithTileHeight(int height) => this with { TileHeight = height, IconSize = Math.Min(IconSize, height - IconMargin) };

    /// <summary>Đổi cỡ icon; ô thấp quá thì tăng chiều cao theo.</summary>
    public Appearance WithIconSize(int size) => this with { IconSize = size, TileHeight = Math.Max(TileHeight, size + IconMargin) };

    /// <summary>Mục thiếu hoặc sai lấy theo <paramref name="fallback"/>; số ngoài giới hạn được kéo về giới hạn.</summary>
    public static Appearance From(AppearanceDoc? doc, Appearance fallback) => doc is null ? fallback : new Appearance(
        Math.Clamp(doc.Columns ?? fallback.Columns, 1, 5),
        RowChoices.MinBy(n => Math.Abs((long)n - (doc.Rows ?? fallback.Rows))),
        Math.Clamp(doc.TileWidth ?? fallback.TileWidth, 120, 320),
        Math.Clamp(doc.TileHeight ?? fallback.TileHeight, 36, 88),
        Math.Clamp(doc.FontSize ?? fallback.FontSize, 11, 22),
        Math.Clamp(doc.IconSize ?? fallback.IconSize, 16, Math.Clamp(doc.TileHeight ?? fallback.TileHeight, 36, 88) - IconMargin),
        Catalog.IsColor(doc.BackgroundColor) ? doc.BackgroundColor! : fallback.BackgroundColor,
        doc.TextColor == AutoText ? null : Catalog.IsColor(doc.TextColor) ? doc.TextColor : fallback.TextColor,
        doc.TextEffect switch { "none" => TextEffectKind.None, "shadow" => TextEffectKind.Shadow, "outline" => TextEffectKind.Outline, _ => fallback.TextEffect });

    public AppearanceDoc ToDoc() => new()
    {
        Columns = Columns,
        Rows = Rows,
        TileWidth = TileWidth,
        TileHeight = TileHeight,
        FontSize = FontSize,
        IconSize = IconSize,
        BackgroundColor = BackgroundColor,
        TextColor = TextColor ?? AutoText,
        TextEffect = TextEffect.ToString().ToLowerInvariant(),
    };
}

/// <summary>Danh mục tool đã kiểm tra hợp lệ. Mục sai lẻ bị bỏ qua và ghi vào <see cref="Warnings"/>.</summary>
public sealed partial class Catalog
{
    public const int SupportedSchema = 1;

    /// <summary>Thư mục riêng của launcher trong thư mục ứng dụng; tool không được nằm ở đây.</summary>
    public const string LauncherFolder = "FuruToolLauncher";

    /// <summary>ID của tab ★; ký tự $ để không trùng với ID tab trong danh mục. Tool thuộc tab này chỉ có trong nhóm mặc định.</summary>
    public const string FavoritesTabId = "$favorites";

    private static readonly string[] DocumentExtensions =
        [".xlsx", ".xlsm", ".xls", ".xlsb", ".docx", ".doc", ".pptx", ".ppt", ".pdf", ".csv", ".txt", ".dwg", ".dxf"];

    private static readonly string[] ToolExtensions =
        [".exe", ".bat", ".cmd", ".com", ".ps1", ".msi", ".msc", ".scr", ".hta", ".html", ".htm", ".lnk", ".url", .. DocumentExtensions];

    /// <summary>Các loại file dùng được, để hiện cho người dùng.</summary>
    public const string ToolTypes = "exe, bat, cmd, com, ps1, msi, msc, scr, hta, html, lnk, url, "
        + "xlsx, xlsm, xls, xlsb, docx, doc, pptx, ppt, pdf, csv, txt, dwg, dxf";

    /// <summary>Bộ lọc của hộp chọn file tool.</summary>
    public static readonly string ToolFilter = $"Tool ({ToolTypes})|{string.Join(";", ToolExtensions.Select(e => "*" + e))}";

    public required CatalogDoc Doc { get; init; }
    public Appearance Appearance { get; private init; } = Appearance.Default;
    public IReadOnlyList<CatalogTab> Tabs { get; private init; } = [];
    public IReadOnlyList<CatalogTool> Tools { get; init; } = [];
    /// <summary>Nhóm mặc định: hiện đầu tab ★ của mọi nhân viên, chỉ admin sửa được.</summary>
    public IReadOnlyList<CatalogTool> DefaultTools { get; private init; } = [];
    public IReadOnlyList<string> Warnings { get; private init; } = [];
    public int Revision => Doc.Revision;

    /// <exception cref="System.Text.Json.JsonException">Không phải JSON đúng cấu trúc.</exception>
    /// <exception cref="InvalidDataException">JSON đúng nhưng nội dung không dùng được.</exception>
    public static Catalog Parse(string json, string appFolder) => FromDoc(CatalogDoc.Parse(json), appFolder);

    /// <param name="locate">Đổi đường dẫn tương đối thành nơi chứa file; mặc định là thư mục ứng dụng.</param>
    public static Catalog FromDoc(CatalogDoc doc, string appFolder, Func<string, string?>? locate = null)
    {
        var warnings = new List<string>();

        var tabs = new List<CatalogTab>();
        foreach (TabDoc? tab in (doc.Tabs ?? []).OrderBy(t => t?.Order ?? 0))
        {
            if (string.IsNullOrWhiteSpace(tab?.Id) || string.IsNullOrWhiteSpace(tab.Name) || tabs.Any(t => t.Id == tab.Id))
                warnings.Add($"Bỏ qua tab thiếu thông tin hoặc trùng ID: {tab?.Id} {tab?.Name}");
            else
                tabs.Add(new CatalogTab(tab.Id, CleanName(tab.Name)));
        }
        if (tabs.Count == 0) throw new InvalidDataException("Danh mục không có tab nào.");

        var tools = new List<CatalogTool>();
        var toolIds = new HashSet<string>();
        foreach (ToolDoc? tool in (doc.Tools ?? []).OrderBy(t => t?.Order ?? 0))
        {
            string label = $"{tool?.Id} {tool?.Name}";
            if (string.IsNullOrWhiteSpace(tool?.Id) || string.IsNullOrWhiteSpace(tool.Name))
                warnings.Add($"Bỏ qua tool thiếu ID hoặc tên: {label}");
            else if (tool.TabId != FavoritesTabId && tabs.All(t => t.Id != tool.TabId))
                warnings.Add($"Bỏ qua tool thuộc tab không tồn tại: {label}");
            else if ((tool.IsFolder == true ? CheckFolder(tool.Path)
                : tool.Remote == true ? CheckFile(tool.Path) : ResolveToolPath(appFolder, tool.Path)) is not { } fullPath)
                warnings.Add($"Bỏ qua tool có đường dẫn không hợp lệ: {label} ({tool.Path})");
            else if (!toolIds.Add(tool.Id))
                warnings.Add($"Bỏ qua tool trùng ID: {label}");
            else
                tools.Add(new CatalogTool(tool.Id, CleanName(tool.Name), tool.TabId!,
                    tool.IsFolder == true || tool.Remote == true ? fullPath : locate?.Invoke(tool.Path!) ?? fullPath,
                    ParseSource(tool.IconSource), tool.Icon, tool.IconColor, tool.IsFolder == true, tool.CopyFolder ?? true));
        }

        return new Catalog
        {
            Doc = doc,
            Appearance = Appearance.From(doc.Appearance, Appearance.Default),
            Tabs = tabs,
            Tools = tools,
            DefaultTools = [.. DefaultGroupIds(doc).Select(id => tools.FirstOrDefault(t => t.Id == id)).OfType<CatalogTool>()],
            Warnings = warnings,
        };
    }

    /// <summary>ID các tool của nhóm mặc định, bỏ ID trùng hoặc không còn tool. Tool chỉ thuộc nhóm này luôn có mặt.</summary>
    public static IReadOnlyList<string> DefaultGroupIds(CatalogDoc doc)
    {
        ToolDoc[] tools = [.. (doc.Tools ?? []).OfType<ToolDoc>()];
        return [.. (doc.DefaultGroup ?? []).Where(id => tools.Any(t => t.Id == id))
            .Concat(tools.Where(t => t.TabId == FavoritesTabId).Select(t => t.Id)).OfType<string>().Distinct()];
    }

    public static bool IsToolFile(string path) => ToolExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>File tài liệu, mở bằng phần mềm mặc định của máy.</summary>
    public static bool IsDocument(string path) => DocumentExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>Đường dẫn đầy đủ của file tool ở ổ bất kỳ; null nếu không dùng được. Không đọc đĩa.</summary>
    public static string? CheckFile(string? path) => CheckFolder(path) is { } full && IsToolFile(full) ? full : null;

    /// <summary>
    /// Đường dẫn đầy đủ của thư mục ở ổ C, ổ mạng hoặc \\máy chủ; null nếu không dùng được.
    /// Không kiểm tra thư mục có tồn tại, vì ổ mạng mất kết nối làm launcher bị treo lâu.
    /// </summary>
    public static string? CheckFolder(string? path)
    {
        if (!Path.IsPathFullyQualified(path ?? "")) return null;
        try
        {
            string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path!));
            // Đường dẫn thiết bị như \\?\ và \\.\ không phải thư mục người dùng chọn được
            return full.StartsWith(@"\\?\") || full.StartsWith(@"\\.\") ? null : full;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>Tên gợi ý cho thư mục vừa chọn; gốc của ổ đĩa không có tên thì dùng chữ ổ đĩa.</summary>
    public static string FolderName(string folder) =>
        Path.GetFileName(folder) is { Length: > 0 } name ? name : Path.TrimEndingDirectorySeparator(folder).TrimEnd(Path.DirectorySeparatorChar);

    /// <summary>Trả về null nếu đường dẫn trỏ ra ngoài thư mục ứng dụng hoặc không phải loại file dùng được.</summary>
    public static string? ResolveToolPath(string appFolder, string? relativePath) =>
        ResolveInside(appFolder, relativePath) is { } full && IsToolFile(full) ? full : null;

    /// <summary>Trả về null nếu đường dẫn là chính thư mục gốc hoặc trỏ ra ngoài.</summary>
    public static string? ResolveInside(string folder, string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath)) return null;
        try
        {
            string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(root, relativePath));
            return full.Length > root.Length && full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>
    /// Tên để hiện và lưu: bỏ khoảng trắng hai đầu, gộp chữ và dấu tiếng Việt thành một ký tự.
    /// Bộ gõ để kiểu Unicode tổ hợp lưu "ạ" thành "a" và dấu nặng rời; nhiều font tiếng Nhật không vẽ được dấu rời.
    /// </summary>
    public static string CleanName(string name) => name.Trim().Normalize(System.Text.NormalizationForm.FormC);

    public static bool IsColor(string? text) => text is not null && ColorPattern().IsMatch(text);

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex ColorPattern();

    private static IconSource ParseSource(string? text) => text?.ToLowerInvariant() switch
    {
        "file" => IconSource.File,
        "exe" => IconSource.Exe,
        _ => IconSource.Builtin,
    };
}
