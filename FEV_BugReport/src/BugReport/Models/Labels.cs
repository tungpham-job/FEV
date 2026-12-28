namespace Fev.BugReport.Models;

/// <summary>Tên hiển thị tiếng Việt của mức độ, trạng thái và loại báo cáo.</summary>
public static class Labels
{
    public static string Of(object? value) => value switch
    {
        Severity.Critical => "Nghiêm trọng",
        Severity.Medium => "Trung bình",
        Severity.Minor => "Nhẹ",
        BugStatus.Draft => "Nháp",
        BugStatus.New => "Mới",
        BugStatus.InProgress => "Đang sửa",
        BugStatus.Fixed => "Đã sửa",
        BugStatus.Closed => "Đóng",
        ReportKind.Bug => "Báo lỗi",
        ReportKind.Suggestion => "Cải tiến",
        _ => "",
    };
}