namespace Fev.BugReport.Models;

/// <summary>
/// Thông tin của một báo cáo đã lưu lên thư mục dùng chung, ở report.json trong thư mục báo cáo.
/// Id cũng là tên thư mục: ngày giờ lưu lần đầu và tên máy, ví dụ 20261228_103012_WKSTN596.
/// </summary>
public sealed record SavedReport(
    string Id, DateTimeOffset SavedAt, string Machine, string User,
    string Title, string ToolName, string ToolCode, string Department, string Proposer);

/// <summary>Người dùng chọn gì khi báo cáo tải về được lưu lại.</summary>
public enum SaveChoice { Cancel, Overwrite, New }