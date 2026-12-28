using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fev.BugReport.Services;

/// <summary>Đọc và ghi JSON sao cho mất điện hay tắt đột ngột giữa chừng không làm hỏng file cũ.</summary>
public static class JsonFile
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        // Giữ nguyên chữ Việt và Nhật để mở file ra đọc được
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    public static byte[] ToBytes<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, Options);

    /// <summary>Ghi ra file tạm, đẩy xuống đĩa, rồi mới thay file chính. Bản trước được giữ ở .bak.</summary>
    public static void Write<T>(string path, T value)
    {
        var temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(ToBytes(value));
            stream.Flush(flushToDisk: true);
        }

        if (File.Exists(path)) File.Replace(temp, path, path + ".bak", ignoreMetadataErrors: true);
        else File.Move(temp, path);
    }

    /// <summary>Đọc file chính, nếu hỏng thì dùng bản .bak.</summary>
    public static T Read<T>(string path)
    {
        try
        {
            return Parse<T>(path);
        }
        catch (Exception ex) when (ex is JsonException or FileNotFoundException && File.Exists(path + ".bak"))
        {
            return Parse<T>(path + ".bak");
        }
    }

    private static T Parse<T>(string path) =>
        JsonSerializer.Deserialize<T>(File.ReadAllBytes(path), Options) ?? throw new JsonException($"File trống: {path}");
}
