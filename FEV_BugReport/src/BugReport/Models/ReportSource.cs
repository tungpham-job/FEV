namespace Fev.BugReport.Models;

/// <summary>
/// Ảnh chụp báo cáo đã lưu lúc bấm Sửa (tải về): thông tin chung và dấu vân tay từng mục,
/// để khi Lưu sửa ghi được vào nhật ký đã đổi gì. Chỉ giữ mã mục và dấu vân tay, không chép nội dung.
/// </summary>
public sealed record ReportSource(
    string Title, string ToolName, string ToolCode, string Department, string Proposer, IReadOnlyList<SourceItem> Items, string Assignee = "");

/// <summary>Một mục lúc tải về: mã thư mục trên máy, mã hiển thị lúc đó (BUG-001…) và dấu vân tay nội dung.</summary>
public sealed record SourceItem(string Id, string Code, string Fingerprint);
