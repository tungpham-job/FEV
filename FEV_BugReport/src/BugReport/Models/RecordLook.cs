namespace Fev.BugReport.Models;

/// <summary>Con trỏ chuột trong video quay: như hiện nay, làm nổi bằng vòng vàng, hoặc ẩn.</summary>
public enum RecordCursor { Normal, Highlight, Hidden }

/// <summary>Cách vẽ chuột vào video, lấy từ Cài đặt lúc bắt đầu quay. Mặc định giữ như bản cũ.</summary>
public readonly record struct RecordLook(RecordCursor Cursor = RecordCursor.Normal, bool ShowClicks = false, ExportQuality Quality = ExportQuality.Compact)
{
    /// <summary>Chữ trong ô chọn của Cài đặt, theo thứ tự của enum.</summary>
    public static string[] CursorTexts { get; } = ["Hiện bình thường", "Làm nổi (vòng vàng)", "Ẩn"];

    public static string[] ClickTexts { get; } = ["Không hiện", "Hiện vòng tròn khi click"];
}
