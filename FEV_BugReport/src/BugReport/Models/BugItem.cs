using System.Text.Json.Serialization;
using Fev.BugReport.Mvvm;

namespace Fev.BugReport.Models;

public enum Severity { Critical, Medium, Minor }

public enum BugStatus { Draft, New, InProgress, Fixed, Closed }

/// <summary>Loại của một mục trong báo cáo; quyết định đầu mã BUG- hay SUG-.</summary>
public enum ReportKind { Bug, Suggestion }

/// <summary>
/// Môi trường lúc phát hiện lỗi, ghi một lần khi tạo mục. AppName và AppVersion chỉ còn ở báo cáo của bản cũ;
/// Machine là tên máy test, trống ở báo cáo của bản cũ.
/// </summary>
public sealed record EnvironmentSnapshot(string Windows, string Display, string AppName, string AppVersion, string Machine = "");

/// <summary>
/// Một mục (báo lỗi hoặc cải tiến) trong báo cáo đang sửa, lưu trong report.json của thư mục mục đó.
/// Id là tên thư mục, không đổi; Code (BUG-001, SUG-001…) đánh theo thứ tự trong báo cáo, nên kéo thả hay xoá thì tự đánh lại.
/// </summary>
public sealed class BugItem : ObservableObject
{
    private string _title = "";
    private string _steps = "";
    private string _actual = "";
    private string _expected = "";
    private Severity _severity = Severity.Medium;
    private BugStatus _status = BugStatus.Draft;
    private ReportKind _kind = ReportKind.Bug;
    private string _code = "";
    private Func<BugPreview>? _previewSource;

    public required string Id { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required EnvironmentSnapshot Environment { get; init; }

    public string Title
    {
        get => _title;
        set { if (!Set(ref _title, value ?? "")) return; Raise(nameof(DisplayTitle)); Raise(nameof(HasTitle)); }
    }

    public string Steps { get => _steps; set => Set(ref _steps, value ?? ""); }
    public string Actual { get => _actual; set => Set(ref _actual, value ?? ""); }
    public string Expected { get => _expected; set => Set(ref _expected, value ?? ""); }
    public Severity Severity { get => _severity; set => Set(ref _severity, value); }
    public BugStatus Status { get => _status; set => Set(ref _status, value); }
    public ReportKind Kind { get => _kind; set => Set(ref _kind, value); }

    /// <summary>Mã hiển thị, do <see cref="Number"/> đánh.</summary>
    [JsonIgnore]
    public string Code { get => _code; private set => Set(ref _code, value); }

    /// <summary>Đánh mã theo thứ tự: mỗi loại một dãy số riêng, BUG-001, BUG-002, SUG-001…</summary>
    public static void Number(IEnumerable<BugItem> items)
    {
        int bugs = 0, suggestions = 0;
        foreach (var item in items)
            item.Code = item.Kind == ReportKind.Suggestion ? $"SUG-{++suggestions:000}" : $"BUG-{++bugs:000}";
    }

    /// <summary>Cách lấy ảnh nhỏ của báo cáo. Gán lại thì danh sách tự đọc lại ảnh.</summary>
    [JsonIgnore]
    public Func<BugPreview>? PreviewSource
    {
        get => _previewSource;
        set { _previewSource = value; Raise(nameof(Preview)); }
    }

    /// <summary>Đọc từ đĩa mỗi lần hỏi, giao diện gọi ở luồng nền.</summary>
    [JsonIgnore]
    public BugPreview? Preview => PreviewSource?.Invoke();

    [JsonIgnore]
    public string DisplayTitle => HasTitle ? Title : "(chưa có tiêu đề)";

    [JsonIgnore]
    public bool HasTitle => !string.IsNullOrWhiteSpace(Title);
}
