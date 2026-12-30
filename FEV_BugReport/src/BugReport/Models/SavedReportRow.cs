namespace Fev.BugReport.Models;

/// <summary>Một mục trong báo cáo đã lưu, hiện ở cột Nội dung.</summary>
public sealed record SavedItem(string Code, ReportKind Kind, string Title, string Status, string Severity);

/// <summary>
/// Một dòng của Danh sách báo cáo đã lưu. Ưu tiên tính theo cách A: cộng điểm các mục còn mở (Mới, Đang sửa),
/// Nghiêm trọng 5, Trung bình 2, Nhẹ 1; từ 5 điểm là Cao, 2 đến 4 Trung bình, 1 Thấp, 0 Đã xong.
/// </summary>
public sealed class SavedReportRow : Mvvm.ObservableObject
{
    public SavedReportRow(SavedReport info, IReadOnlyList<BugItem> items, ReportTracking? tracking = null)
    {
        Info = info;
        _tracking = tracking ?? new ReportTracking();
        BugItem.Number(items);
        Items = [.. items.Select(i => new SavedItem(i.Code, i.Kind, i.DisplayTitle, Labels.Of(i.Status), Labels.Of(i.Severity)))];
        Score = ScoreOf(items);
        Priority = PriorityOf(Score);
        Detail = string.Join(" + ", items.Where(IsOpen).Select(i => $"{i.Code} {Labels.Of(i.Severity)} = {PointsOf(i.Severity)}"));
        Detail = Detail.Length == 0 ? "Mọi mục đã sửa hoặc đã đóng" : $"{Detail} → {Score} điểm";
    }

    public static string[] Priorities { get; } = ["Cao", "Trung bình", "Thấp", "Đã xong"];

    private ReportTracking _tracking;

    /// <summary>Người phụ trách, Trạng thái chung (status.json); đổi trên danh sách thì cập nhật ngay.</summary>
    public ReportTracking Tracking
    {
        get => _tracking;
        set
        {
            if (!Set(ref _tracking, value)) return;
            Raise(nameof(Assignee));
            Raise(nameof(AssigneeText));
            Raise(nameof(Status));
            Raise(nameof(StatusIndex));
            Raise(nameof(StatusText));
        }
    }

    public string Assignee => Tracking.Assignee;

    /// <summary>Chữ trong ô Người phụ trách: tên, hoặc "(chưa phân công)".</summary>
    public string AssigneeText => Assignee.Length > 0 ? Assignee : ReportTracking.Unassigned;

    public OverallStatus Status => Tracking.Status;
    public int StatusIndex => (int)Status;
    public string StatusText => ReportTracking.TextOf(Status);

    public SavedReport Info { get; }
    public string Id => Info.Id;
    public string Title => Info.Title;
    public string ToolName => Info.ToolName;
    public string ToolCode => Info.ToolCode;
    public string Department => Info.Department;
    public string Proposer => Info.Proposer;
    public DateTimeOffset SavedAt => Info.SavedAt;
    public string Machine => Info.Machine;
    public IReadOnlyList<SavedItem> Items { get; }
    public int ItemCount => Items.Count;
    public int Score { get; }
    public string Priority { get; }

    /// <summary>Cách tính, hiện khi rê chuột vào nhãn Ưu tiên.</summary>
    public string Detail { get; }

    /// <summary>Sắp xếp: Cao trước, cùng mức thì nhiều điểm trước.</summary>
    public int PrioritySort => (3 - Array.IndexOf(Priorities, Priority)) * 1000 + Score;

    /// <summary>Chữ để tìm: mọi thông tin của báo cáo và các mục.</summary>
    public string SearchText => string.Join(" ", new[] { Title, ToolName, ToolCode, Department, Proposer, Machine, Id, Assignee, StatusText }
        .Concat(Items.SelectMany(i => new[] { i.Code, i.Title })));

    public static int PointsOf(Severity severity) => severity switch
    {
        Severity.Critical => 5,
        Severity.Medium => 2,
        _ => 1,
    };

    public static bool IsOpen(BugItem item) => item.Status is BugStatus.New or BugStatus.InProgress or BugStatus.Draft;

    public static int ScoreOf(IEnumerable<BugItem> items) => items.Where(IsOpen).Sum(i => PointsOf(i.Severity));

    public static string PriorityOf(int score) => score >= 5 ? "Cao" : score >= 2 ? "Trung bình" : score >= 1 ? "Thấp" : "Đã xong";
}