using System.IO;

namespace FuruToolLauncher.Core;

/// <summary>So tool với nhau để không thêm trùng và để nhắc bỏ tool riêng đã có trong nhóm mặc định.</summary>
public static class Duplicates
{
    /// <summary>Không phân biệt hoa thường và cách gõ dấu.</summary>
    public static bool SameName(string? a, string? b) =>
        a is not null && b is not null && Catalog.CleanName(a).Equals(Catalog.CleanName(b), StringComparison.OrdinalIgnoreCase);

    public static bool SamePath(string? a, string? b) =>
        !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && Normalize(a).Equals(Normalize(b), StringComparison.OrdinalIgnoreCase);

    public static bool SameFileName(string a, string b) => Path.GetFileName(a).Equals(Path.GetFileName(b), StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string path)
    {
        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }
}
