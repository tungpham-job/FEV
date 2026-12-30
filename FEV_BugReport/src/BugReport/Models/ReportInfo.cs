using Fev.BugReport.Mvvm;

namespace Fev.BugReport.Models;

/// <summary>
/// Thông tin chung của báo cáo đang sửa, lưu ở report.json của thư mục báo cáo.
/// SourceId là mã của báo cáo đã lưu được tải về để sửa, trống khi là báo cáo mới.
/// </summary>
public sealed class ReportInfo : ObservableObject
{
    private string _title = "";
    private string _toolName = "";
    private string _toolCode = "";
    private string _department = "";
    private string _proposer = "";
    private string _sourceId = "";
    private string _assignee = "";
    private ReportSource? _source;

    public string Title { get => _title; set => Set(ref _title, value ?? ""); }
    public string ToolName { get => _toolName; set => Set(ref _toolName, value ?? ""); }
    public string ToolCode { get => _toolCode; set => Set(ref _toolCode, value ?? ""); }
    public string Department { get => _department; set => Set(ref _department, value ?? ""); }
    public string Proposer { get => _proposer; set => Set(ref _proposer, value ?? ""); }
    public string SourceId { get => _sourceId; set => Set(ref _sourceId, value ?? ""); }

    /// <summary>Người phụ trách ghi lên báo cáo khi Lưu; có thể trống (chưa phân công). Báo cáo mở bằng Sửa thì điền sẵn người hiện tại.</summary>
    public string Assignee { get => _assignee; set => Set(ref _assignee, value ?? ""); }

    /// <summary>Báo cáo lúc tải về để sửa, để nhật ký ghi được đã đổi gì; null với báo cáo mới hoặc tải về từ bản cũ.</summary>
    public ReportSource? Source { get => _source; set => Set(ref _source, value); }
}