using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using Fev.BugReport.Models;
using Fev.BugReport.Mvvm;
using Fev.BugReport.Services;

namespace Fev.BugReport.ViewModels;

/// <summary>
/// Cửa sổ Nhật ký báo cáo: gộp nhật ký của mọi máy trên thư mục dùng chung, mới nhất ở trên,
/// tìm và lọc theo thao tác, máy, dòng lỗi trên toàn bộ nhật ký, rồi mới chia trang. Chỉ đọc, không ghi gì vào thư mục Log.
/// </summary>
public sealed class LogViewModel : ObservableObject
{
    public const string AllActions = "Tất cả thao tác";
    public const string AllMachines = "Tất cả máy";

    /// <summary>Số dòng mỗi trang.</summary>
    public const int PageSize = 50;

    private string _sortBy = nameof(LogEntry.Time);
    private ListSortDirection _direction = ListSortDirection.Descending;
    private int _page = 1, _total;

    private readonly string _root;
    private string _search = "";
    private string _actionFilter = AllActions;
    private string _machineFilter = AllMachines;
    private bool _onlyErrors;
    private string _note = "";
    private string _summary = "";
    private bool _hasFolder;

    private readonly UserDirectory _users;

    public LogViewModel(string root, UserDirectory? users = null)
    {
        _root = root;
        _users = users ?? UserDirectory.Load();
        Reload();
    }

    public ObservableCollection<LogEntry> Entries { get; } = [];
    /// <summary>Các dòng của trang đang xem.</summary>
    public ObservableCollection<LogEntry> View { get; } = [];
    public ObservableCollection<string> Actions { get; } = [AllActions];
    public ObservableCollection<string> Machines { get; } = [AllMachines];

    public string LogFolder => new SharedReports(_root).LogFolder;

    public string Search { get => _search; set { if (Set(ref _search, value ?? "")) Refresh(); } }
    public string ActionFilter { get => _actionFilter; set { if (Set(ref _actionFilter, value ?? AllActions)) Refresh(); } }
    public string MachineFilter { get => _machineFilter; set { if (Set(ref _machineFilter, value ?? AllMachines)) Refresh(); } }
    public bool OnlyErrors { get => _onlyErrors; set { if (Set(ref _onlyErrors, value)) Refresh(); } }

    /// <summary>Đọc lúc nào, hoặc lỗi khi không đọc được.</summary>
    public string Note { get => _note; private set => Set(ref _note, value); }

    /// <summary>"7 dòng · 2 máy" theo mọi dòng khớp ô tìm và bộ lọc, không chỉ trang đang xem.</summary>
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    /// <summary>Đã có thư mục Log: nút Mở thư mục bấm được.</summary>
    public bool HasFolder { get => _hasFolder; private set => Set(ref _hasFolder, value); }

    public bool IsEmpty => View.Count == 0;

    public int Page => _page;
    public int PageCount => Math.Max(1, (_total + PageSize - 1) / PageSize);
    public bool CanPrevious => _page > 1;
    public bool CanNext => _page < PageCount;

    /// <summary>"Trang 1/5 · dòng 1–50".</summary>
    public string PageText => _total == 0 ? "Trang 1/1" : $"Trang {_page}/{PageCount} · dòng {(_page - 1) * PageSize + 1}–{Math.Min(_page * PageSize, _total)}";

    public void Previous() { if (CanPrevious) Refresh(_page - 1); }

    public void Next() { if (CanNext) Refresh(_page + 1); }

    /// <summary>Bấm tiêu đề cột: sắp xếp trên toàn bộ các dòng khớp, rồi về trang 1.</summary>
    public void Sort(string column, ListSortDirection direction)
    {
        _sortBy = column;
        _direction = direction;
        Refresh();
    }

    private LogEntry? _selectedEntry;
    private string? _reportFolder;
    private string _folderNote = "";

    /// <summary>Dòng đang chọn; chọn dòng thì tìm thư mục của báo cáo đó để nút Mở thư mục lưu báo cáo dùng.</summary>
    public LogEntry? SelectedEntry
    {
        get => _selectedEntry;
        set
        {
            if (!Set(ref _selectedEntry, value)) return;
            var found = value is null ? null : new SharedReports(_root).FolderOf(value);
            _reportFolder = found?.Path;
            FolderNote = value is null ? ""
                : found is { } f ? (f.Deleted ? "Báo cáo này đã xoá" : "")
                : "Không còn báo cáo này";
            Raise(nameof(ReportFolder));
            Raise(nameof(HasReportFolder));
        }
    }

    /// <summary>Thư mục của báo cáo ở dòng đang chọn (Reports hoặc Delete), null khi không có.</summary>
    public string? ReportFolder => _reportFolder;

    public bool HasReportFolder => _reportFolder is not null;

    /// <summary>Dòng ghi dưới cùng: thư mục sẽ mở, hoặc báo không còn thư mục.</summary>
    public string FolderNote { get => _folderNote; private set => Set(ref _folderNote, value); }

    /// <summary>Đọc lại mọi file nhật ký. Giữ nguyên ô tìm và các bộ lọc.</summary>
    public void Reload()
    {
        var shared = new SharedReports(_root);
        SelectedEntry = null;
        Entries.Clear();
        try
        {
            var entries = shared.ReadLog(out var broken);
            foreach (var entry in entries) Entries.Add(Named(entry));
            HasFolder = Directory.Exists(shared.LogFolder);
            Note = !HasFolder ? "Chưa có nhật ký nào"
                : $"Cập nhật lúc {DateTime.Now:HH:mm:ss}" + (broken.Count > 0 ? $". Không đọc được {broken.Count} file: {string.Join(", ", broken)}" : "");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            HasFolder = false;
            Note = $"Không đọc được nhật ký: {Services.Problem.Reason(ex)}";
        }
        Fill(Actions, AllActions, LogActions.All.Concat(Entries.Select(e => e.Action)));
        Fill(Machines, AllMachines, Entries.Select(e => e.Machine).Order(StringComparer.OrdinalIgnoreCase));
        if (!Actions.Contains(ActionFilter)) ActionFilter = AllActions;
        if (!Machines.Contains(MachineFilter)) MachineFilter = AllMachines;
        Refresh();
    }

    /// <summary>Cột Người dùng hiện họ tên: dòng cũ ghi tên đăng nhập thì tra theo tên máy. Chỉ đổi khi hiện, không sửa file.</summary>
    private LogEntry Named(LogEntry entry) =>
        !_users.Loaded || _users.IsName(entry.User) ? entry : entry with { User = _users.Find(entry.Machine)?.Name ?? entry.Machine };

    private static void Fill(ObservableCollection<string> list, string all, IEnumerable<string> values)
    {
        var wanted = new[] { all }.Concat(values.Where(v => v.Length > 0)).Distinct(StringComparer.Ordinal).ToList();
        if (list.SequenceEqual(wanted)) return;
        // Giữ mục đầu (Tất cả…) để ô chọn đang chọn nó không bị xoá trắng
        while (list.Count > 1) list.RemoveAt(1);
        foreach (var value in wanted.Skip(1)) list.Add(value);
    }

    /// <summary>Lọc và sắp xếp toàn bộ, rồi lấy một trang. Đổi ô tìm, bộ lọc, cách sắp xếp hay Làm mới thì về trang 1.</summary>
    private void Refresh(int page = 1)
    {
        var shown = Ordered(Entries.Where(e => Matches(e))).ToList();
        _total = shown.Count;
        _page = Math.Clamp(page, 1, PageCount);
        SelectedEntry = null;
        View.Clear();
        foreach (var entry in shown.Skip((_page - 1) * PageSize).Take(PageSize)) View.Add(entry);
        foreach (var name in new[] { nameof(Page), nameof(PageCount), nameof(PageText), nameof(CanPrevious), nameof(CanNext) }) Raise(name);
        var machines = shown.Select(e => e.Machine).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        Summary = $"{shown.Count} dòng · {machines} máy";
        Raise(nameof(IsEmpty));
    }

    private IEnumerable<LogEntry> Ordered(IEnumerable<LogEntry> entries)
    {
        Func<LogEntry, object> key = _sortBy switch
        {
            nameof(LogEntry.Machine) => e => e.Machine,
            nameof(LogEntry.User) => e => e.User,
            nameof(LogEntry.Action) => e => e.Action,
            nameof(LogEntry.Title) => e => e.Title,
            nameof(LogEntry.Count) => e => e.Count,
            nameof(LogEntry.Result) => e => e.Result,
            nameof(LogEntry.Detail) => e => e.Detail,
            _ => e => e.Time,
        };
        var sorted = _direction == ListSortDirection.Ascending ? entries.OrderBy(key) : entries.OrderByDescending(key);
        // Cùng giá trị thì dòng mới hơn ở trên
        return sorted.ThenByDescending(e => e.Time);
    }

    private bool Matches(LogEntry entry)
    {
        if (OnlyErrors && !entry.IsError) return false;
        if (ActionFilter != AllActions && entry.Action != ActionFilter) return false;
        if (MachineFilter != AllMachines && !entry.Machine.Equals(MachineFilter, StringComparison.OrdinalIgnoreCase)) return false;
        var text = Search.Trim();
        if (text.Length == 0) return true;
        return new[] { entry.ReportId, entry.Title, entry.User, entry.Machine, entry.Action, entry.Result, entry.Detail, entry.TimeText }
            .Any(v => v.Contains(text, StringComparison.CurrentCultureIgnoreCase));
    }
}
