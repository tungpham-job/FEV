using System.Reflection;

namespace FuruToolLauncher.Core;

/// <summary>Phiên bản và ngày build, nhúng vào file exe khi build.</summary>
public static class AppInfo
{
    private static readonly Assembly Assembly = typeof(AppInfo).Assembly;

    public static string Version { get; } =
        Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";

    /// <summary>Dạng yyyy/MM/dd.</summary>
    public static string BuildDate { get; } =
        (Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "BuildDate")?.Value ?? "").Replace('-', '/');
}
