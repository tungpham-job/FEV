namespace Fev.BugReport.Models;

/// <summary>
/// Chất lượng ảnh, video xuất ra (Cài đặt). Nhỏ gọn: xuất ảnh JPG 92, video 15 khung/giây, quay thu nhỏ cạnh dài về 1920.
/// Giữ như file gốc: xuất ảnh PNG, video giữ số khung hình như gốc (tối đa 60) với bitrate cao hơn, quay 30 khung/giây không thu nhỏ.
/// Video luôn không có tiếng.
/// </summary>
public enum ExportQuality { Compact, Original }

public static class ExportQualityText
{
    /// <summary>Chữ trong ô chọn của Cài đặt, theo thứ tự của enum.</summary>
    public static string[] Texts { get; } = ["Nhỏ gọn", "Giữ như file gốc"];
}
