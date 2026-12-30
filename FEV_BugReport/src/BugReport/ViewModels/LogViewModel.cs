using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Data;
using Fev.BugReport.Models;
using Fev.BugReport.Mvvm;
using Fev.BugReport.Services;

namespace Fev.BugReport.ViewModels;

/// <summary>
/// Cửa sổ Nhật ký báo cáo: gộp nhật ký của mọi máy trên thư mục dùng chung, mới nhất ở trên,
/// tìm và lọc theo thao tác, máy, dòng lỗi. Chỉ đọc, không ghi gì vào thư mục Log.
/// </summary>
public sealed class LogViewModel : ObservableObject
{
    public const string AllActions = "Tất cả thao tác";
    public const string AllMachines = "Tất cả máy";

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
        View = new ListCollectionView(Entries) { Filter = Matches };
        View.SortDescriptions.Add(new SortDescription(nameof(LogEntry.Time), ListSortDirection.Descending));
        Reload();
    }

    public ObservableCollection<LogEntry> Entries { get; } = [];
    public ListCollectionView View { get; }
    public ObservableCollection<string> Actions { get; } = [AllActions];
    public ObservableCollection<string> Machines { get; } = [AllMachines];

    public string LogFolder => new SharedReports(_root).LogFolder;

    public string Search { get => _search; set { if (Set(ref _search, value ?? "")) Refresh(); } }
    public string ActionFilter { get => _actionFilter; set { if (Set(ref _actionFilter, value ?? AllActions)) Refresh(); } }
    public string MachineFilter { get => _machineFilter; set { if (Set(ref _machineFilter, value ?? AllMachines)) Refresh(); } }
    public bool OnlyErrors { get => _onlyErrors; set { if (Set(ref _onlyErrors, value)) Refresh(); } }

    /// <summary>Đọc lúc nào, hoặc lỗi khi không đọc được.</summary>
    public string Note { get => _note; private set => Set(ref _note, value); }

    /// <summary>"7 dòng · 2 máy" theo các dòng đang hiện.</summary>
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    /// <summary>Đã có thư mục Log: nút Mở thư mục bấm được.</summary>
    public bool HasFolder { get => _hasFolder; private set => Set(ref _hasFolder, value); }

    public bool IsEmpty => View.IsEmpty;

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

    private void Refresh()
    {
        View.Refresh();
        var shown = View.Cast<LogEntry>().ToList();
        var machines = shown.Select(e => e.Machine).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        Summary = $"{shown.Count} dòng · {machines} máy";
        Raise(nameof(IsEmpty));
    }

    private bool Matches(object item)
    {
        var entry = (LogEntry)item;
        if (OnlyErrors && !entry.IsError) return false;
        if (ActionFilter != AllActions && entry.Action != ActionFilter) return false;
        if (MachineFilter != AllMachines && !entry.Machine.Equals(MachineFilter, StringComparison.OrdinalIgnoreCase)) return false;
        var text = Search.Trim();
        if (text.Length == 0) return true;
        return new[] { entry.ReportId, entry.Title, entry.User, entry.Machine, entry.Action, entry.Result, entry.Detail, entry.TimeText }
            .Any(v => v.Contains(text, StringComparison.CurrentCultureIgnoreCase));
    }
}
