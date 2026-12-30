namespace Fev.BugReport.Models;

/// <summary>Một dòng nhật ký đọc từ Log\&lt;tên máy&gt;.csv. Dòng ghi từ bản cũ không có Chi tiết.</summary>
public sealed record LogEntry(
    DateTime Time, string Machine, string User, string Action, string ReportId, string Title, int Count, string Result, string Detail)
{
    /// <summary>Chi tiết để hiện trên giao diện: không kèm tên thư mục.</summary>
    public string ShownDetail => Detail.Replace("Delete\\", "", StringComparison.Ordinal);

    public bool IsError => Result.StartsWith("Lỗi", StringComparison.Ordinal);

    public string TimeText => Time.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
}
