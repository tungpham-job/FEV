using System.IO;
using System.Text.Json;

namespace FuruToolLauncher.Core;

/// <summary>Thiết lập cá nhân trong %AppData%\FuruToolLauncher\user.json.</summary>
public sealed class UserSettings
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FuruToolLauncher", "user.json");

    public const string DefaultAppFolder = @"C:\tool\FURU_TOOLS\_SysApps";

    public Hotkey Hotkey { get; private init; } = Hotkey.Default;

    /// <summary>Thư mục chứa tool và danh mục, chỉ có hiệu lực trên máy này.</summary>
    public string AppFolder { get; private init; } = DefaultAppFolder;

    private sealed class Dto
    {
        public string? Hotkey { get; set; }
        public string? AppFolder { get; set; }
    }

    public static UserSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new UserSettings();
            Dto? dto = JsonSerializer.Deserialize<Dto>(File.ReadAllText(FilePath), JsonSerializerOptions.Web);
            if (!Hotkey.TryParse(dto?.Hotkey, out Hotkey? hotkey) && dto?.Hotkey is not null)
                Log.Write($"Phím tắt không hợp lệ trong user.json: {dto.Hotkey}");
            return new UserSettings
            {
                Hotkey = hotkey ?? Hotkey.Default,
                AppFolder = Path.IsPathFullyQualified(dto?.AppFolder ?? "") ? dto!.AppFolder! : DefaultAppFolder,
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Write("Không đọc được user.json, dùng thiết lập mặc định", ex);
        }
        return new UserSettings();
    }
}
