using System.Text.Json;

namespace FuruToolLauncher.UI;

/// <summary>Một icon có sẵn: mã ký tự trong font icon của Windows, hoặc hình vẽ riêng trên khung 24x24.</summary>
public sealed record BuiltinIcon(string Id, string Name, string? Glyph, string? Path);

public sealed record IconGroup(string Name, string Icon, IReadOnlyList<BuiltinIcon> Icons);

/// <summary>Danh sách icon có sẵn, đọc từ Assets\icons.json nhúng trong ứng dụng.</summary>
public static class IconLibrary
{
    public const string FallbackId = "hop-3d";
    public const string FallbackColor = "#8A5A44";
    public const string FolderId = "thu-muc";
    public const string FolderColor = "#8F6B00";

    private sealed record Root(IReadOnlyList<IconGroup> Groups);

    public static IReadOnlyList<IconGroup> Groups { get; } = Load();

    private static readonly Dictionary<string, BuiltinIcon> ById = Groups.SelectMany(g => g.Icons).ToDictionary(i => i.Id);

    public static BuiltinIcon Get(string? id) => id is not null && ById.TryGetValue(id, out BuiltinIcon? icon) ? icon : ById[FallbackId];

    private static IReadOnlyList<IconGroup> Load()
    {
        using var stream = typeof(IconLibrary).Assembly.GetManifestResourceStream("icons.json")!;
        return JsonSerializer.Deserialize<Root>(stream, JsonSerializerOptions.Web)!.Groups;
    }
}
