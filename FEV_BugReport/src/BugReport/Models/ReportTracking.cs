namespace Fev.BugReport.Models;

/// <summary>Trạng thái chung của cả báo cáo (khác trạng thái từng mục và Ưu tiên tính từ các mục).</summary>
public enum OverallStatus { NotStarted, InProgress, Waiting, Done, OnHold, WontFix }

/// <summary>
/// Người phụ trách và Trạng thái chung của một báo cáo đã lưu, ở Reports\&lt;mã&gt;\status.json.
/// Lưu riêng để đổi nhanh, không phải ghi lại cả báo cáo; Lưu đè báo cáo thì giữ nguyên.
/// </summary>
public sealed record ReportTracking(string Assignee = "", OverallStatus Status = OverallStatus.NotStarted, string ChangedBy = "", DateTimeOffset? ChangedAt = null)
{
    public const string FileName = "status.json";

    /// <summary>Chữ trong ô chọn và bộ lọc, theo thứ tự của enum.</summary>
    public static string[] StatusTexts { get; } = ["Chưa xử lý", "Đang xử lý", "Chờ xác nhận", "Đã xong", "Tạm dừng", "Không xử lý"];

    /// <summary>Chữ hiện khi chưa có Người phụ trách, cũng là mục để bỏ phân công.</summary>
    public const string Unassigned = "(chưa phân công)";

    public static string TextOf(OverallStatus status) => StatusTexts[Math.Clamp((int)status, 0, StatusTexts.Length - 1)];
}
