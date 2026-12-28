using System.IO;
using System.Text.Json;
using Fev.BugReport.Models;

namespace Fev.BugReport.Services;

/// <summary>Cài đặt của từng người dùng, nằm ngoài thư mục dữ liệu để dùng được với thư mục chung.</summary>
public sealed class SettingsStore(string folder)
{
    /// <summary>Đặt biến này để chạy thử mà không đụng tới cài đặt thật.</summary>
    public const string HomeVariable = "FEV_BUGREPORT_HOME";

    private readonly string _path = Path.Combine(folder, "settings.json");

    public static string DefaultFolder =>
        System.Environment.GetEnvironmentVariable(HomeVariable) is { Length: > 0 } home
            ? home
            : Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "FEV_BugReport");

    public AppSettings Load()
    {
        try
        {
            return JsonFile.Read<AppSettings>(_path);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(folder);
        JsonFile.Write(_path, settings);
    }
}
