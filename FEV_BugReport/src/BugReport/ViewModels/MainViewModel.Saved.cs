using System.Collections.ObjectModel;
using System.IO;
using System.ComponentModel;
using System.Windows.Data;
using Fev.BugReport.Models;
using Fev.BugReport.Mvvm;
using Fev.BugReport.Services;

namespace Fev.BugReport.ViewModels;

/// <summary>Phần Danh sách báo cáo đã lưu: đọc từ thư mục dùng chung, tìm, lọc Ưu tiên, sửa báo cáo, xoá báo cáo.</summary>
public sealed partial class MainViewModel
{
    private SavedReportRow? _selectedSaved;
    private string _savedSearch = "";
    private string _priorityFilter = AllPriorities;
    private string _savedNote = "";
    private bool _isLoadingSaved;
    private bool _savedLoaded;
    private string? _pendingSelect;

    public const string AllPriorities = "Mọi ưu tiên";

    public static string[] PriorityFilters { get; } = [AllPriorities, .. SavedReportRow.Priorities];

    public ObservableCollection<SavedReportRow> SavedRows { get; } = [];

    /// <summary>Bảng đang hiện; bấm tiêu đề cột để sắp xếp, mặc định báo cáo mới lưu nhất ở trên.</summary>
    public ListCollectionView SavedView { get; private set; } = null!;

    public RelayCommand RefreshSavedCommand { get; private set; } = null!;
    public RelayCommand DownloadCommand { get; private set; } = null!;
    public RelayCommand DeleteSavedCommand { get; private set; } = null!;

    /// <summary>Hỏi lại trước khi xoá báo cáo đã lưu (tiêu đề báo cáo). Kiểm thử thay bằng trả lời sẵn.</summary>
    public Func<string, bool> AskDeleteSaved { get; set; } = _ => false;

    /// <summary>Hỏi nơi lưu file Excel với tên gợi ý; trả về đường dẫn, null khi bấm Huỷ. Kiểm thử thay bằng thư mục tạm.</summary>
    public Func<string, string?> AskExcelPath { get; set; } = AskExcelFile;

    public bool HasSelectedSaved => SelectedSaved is not null;

    /// <summary>
    /// Chuẩn bị xuất Excel cho báo cáo đang chọn: hỏi nơi lưu (mặc định Desktop, tên FEVReport_ngày giờ lưu).
    /// Null khi chưa chọn báo cáo, bấm Huỷ ở hộp lưu, hoặc không đọc được báo cáo.
    /// </summary>
    public ExportViewModel? PrepareExport(SavedReportRow? report = null)
    {
        if ((report ?? SelectedSaved) is not { } row) return null;
        if (AskExcelPath(ExcelExport.FileNameFor(row.SavedAt)) is not { } path) return null;
        try
        {
            return new ExportViewModel(row.Info, Path.Combine(new SharedReports(SharedReports.DefaultRoot).ReportsFolder, row.Id), path);
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            Show($"Không đọc được báo cáo để xuất: {Services.Problem.Reason(ex)}");
            return null;
        }
    }

    /// <summary>
    /// Nút Xem trên một dòng: chọn dòng đó và đọc báo cáo để mở cửa sổ chỉ xem. Đọc thẳng từ thư mục dùng chung,
    /// không tải về và không đổi gì trên đó. Null khi không đọc được (đã báo lỗi).
    /// </summary>
    public ReportViewModel? ViewSaved(SavedReportRow row)
    {
        SelectedSaved = row;
        var view = new ReportViewModel(row, Path.Combine(new SharedReports(SharedReports.DefaultRoot).ReportsFolder, row.Id));
        if (view.Items.Count == 0 && view.Note.StartsWith("Không đọc được", StringComparison.Ordinal))
        {
            Show(view.Note);
            return null;
        }
        return view;
    }

    /// <summary>Nút Xem Log: đọc nhật ký của mọi máy (chỉ đọc) cho cửa sổ Nhật ký báo cáo.</summary>
    public LogViewModel ViewLog() => new(SharedReports.DefaultRoot, Users);

    /// <summary>Mở Explorer chọn sẵn một thư mục (nút Mở thư mục lưu báo cáo); kiểm thử thay bằng ghi lại đường dẫn.</summary>
    public Action<string> RevealFolder { get; set; } = folder => System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{folder}\"")?.Dispose();

    /// <summary>Nút Mở thư mục lưu báo cáo trong cửa sổ Nhật ký. Thư mục vừa bị máy khác chuyển đi thì báo.</summary>
    public void RevealReportFolder(string folder)
    {
        try
        {
            if (!Directory.Exists(folder))
            {
                Show($"Không còn thư mục {folder}. Bấm Làm mới trong cửa sổ Nhật ký rồi chọn lại dòng");
                return;
            }
            RevealFolder(folder);
        }
        catch (Exception ex) when (IsStorageProblem(ex) || ex is System.ComponentModel.Win32Exception)
        {
            Show($"Không mở được thư mục báo cáo: {Services.Problem.Reason(ex)}");
        }
    }

    /// <summary>Mở thư mục ra Explorer (nút Mở thư mục Log trong cửa sổ Nhật ký); kiểm thử thay bằng ghi lại đường dẫn.</summary>
    public Action<string> OpenFolder { get; set; } = folder => System.Diagnostics.Process.Start("explorer.exe", $"\"{folder}\"")?.Dispose();

    /// <summary>
    /// Nút Xem Log: mở thư mục Log trên thư mục dùng chung (mỗi máy một file CSV). Không đọc hay ghi gì trong đó.
    /// Chưa có thư mục Log (chưa ai lưu báo cáo) hoặc không vào được thư mục dùng chung thì báo.
    /// </summary>
    public void OpenLog()
    {
        var folder = new SharedReports(SharedReports.DefaultRoot).LogFolder;
        try
        {
            if (!Directory.Exists(folder))
            {
                Show($"Chưa có nhật ký: không thấy thư mục {folder}");
                return;
            }
            OpenFolder(folder);
        }
        catch (Exception ex) when (IsStorageProblem(ex) || ex is System.ComponentModel.Win32Exception)
        {
            Show($"Không mở được thư mục nhật ký: {Services.Problem.Reason(ex)}");
        }
    }

    /// <summary>Nút Sửa (trên dòng hoặc trong cửa sổ Xem): như Sửa báo cáo cho đúng báo cáo đó.</summary>
    public Task EditSavedAsync(SavedReportRow row)
    {
        SelectedSaved = SavedRows.FirstOrDefault(r => r.Id == row.Id) ?? row;
        return DownloadCommand.CanExecute(null) ? DownloadAsync() : Task.CompletedTask;
    }

    /// <summary>Nút Xoá trên dòng: hỏi lại rồi chuyển báo cáo đó vào thư mục Delete.</summary>
    public Task DeleteSavedAsync(SavedReportRow row)
    {
        SelectedSaved = row;
        return DeleteSavedCommand.CanExecute(null) ? DeleteSavedAsync() : Task.CompletedTask;
    }

    private static string? AskExcelFile(string fileName)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Xuất Excel",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            FileName = fileName,
            DefaultExt = ".xlsx",
            Filter = "Excel (*.xlsx)|*.xlsx",
            AddExtension = true,
            OverwritePrompt = true,
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    /// <summary>Đang có báo cáo chưa lưu khi bấm Sửa báo cáo. Trả về true nếu người dùng muốn mở báo cáo đang sửa.</summary>
    public Func<int, bool> AskDraftFirst { get; set; } = _ => false;

    public SavedReportRow? SelectedSaved
    {
        get => _selectedSaved;
        set
        {
            if (!Set(ref _selectedSaved, value)) return;
            Raise(nameof(HasSelectedSaved));
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        }
    }

    public string SavedSearch
    {
        get => _savedSearch;
        set { if (Set(ref _savedSearch, value ?? "")) RefreshSaved(); }
    }

    public string PriorityFilter
    {
        get => _priorityFilter;
        set { if (Set(ref _priorityFilter, value ?? AllPriorities)) RefreshSaved(); }
    }

    /// <summary>Cập nhật lúc nào; hoặc lỗi khi không đọc được.</summary>
    public string SavedNote { get => _savedNote; private set => Set(ref _savedNote, value); }

    public bool IsLoadingSaved
    {
        get => _isLoadingSaved;
        private set { if (Set(ref _isLoadingSaved, value)) System.Windows.Input.CommandManager.InvalidateRequerySuggested(); }
    }

    public bool HasSavedRows => SavedRows.Count > 0;
    public bool HasNoSavedMatch => SavedRows.Count > 0 && SavedView.IsEmpty;
    public bool NoSavedReports => _savedLoaded && SavedRows.Count == 0 && !IsLoadingSaved;

    private void InitSaved()
    {
        SavedView = new ListCollectionView(SavedRows) { Filter = MatchesSaved };
        SavedView.SortDescriptions.Add(new SortDescription(nameof(SavedReportRow.SavedAt), ListSortDirection.Descending));
        RefreshSavedCommand = new RelayCommand(() => { ReloadUsers(); _ = LoadSavedAsync(); }, () => !IsLoadingSaved);
        DownloadCommand = new RelayCommand(() => _ = DownloadAsync(), () => SelectedSaved is not null && !IsLoadingSaved && !IsSaving);
        DeleteSavedCommand = new RelayCommand(() => _ = DeleteSavedAsync(), () => SelectedSaved is not null && !IsLoadingSaved && !IsSaving);
    }

    /// <summary>Đọc lại danh sách từ thư mục dùng chung (chạy nền). <paramref name="select"/> là mã báo cáo cần chọn sau khi đọc.</summary>
    public async Task LoadSavedAsync(string? select = null)
    {
        // Đang đọc dở thì chỉ ghi nhớ báo cáo cần chọn, lần đọc đang chạy sẽ chọn nó
        if (IsLoadingSaved)
        {
            _pendingSelect = select ?? _pendingSelect;
            return;
        }
        IsLoadingSaved = true;
        var shared = new SharedReports(SharedReports.DefaultRoot);
        SavedNote = "Đang đọc danh sách…";
        try
        {
            var (rows, broken) = ((List<SavedReportRow>, List<string>))(await RunInBackground(() =>
            {
                var list = shared.List(out var bad);
                return (list, bad);
            }))!;
            var keep = select ?? _pendingSelect ?? SelectedSaved?.Id;
            _pendingSelect = null;
            SavedRows.Clear();
            foreach (var row in rows) SavedRows.Add(row);
            RefreshAssigneeNames();
            _savedLoaded = true;
            RefreshSaved();
            SelectedSaved = SavedView.Cast<SavedReportRow>().FirstOrDefault(r => r.Id == keep);
            SavedNote = $"Cập nhật lúc {DateTime.Now:HH:mm:ss}" + (broken.Count > 0 ? $". Không đọc được {broken.Count} báo cáo: {string.Join(", ", broken)}" : "");
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            SavedNote = "Không đọc được danh sách báo cáo. Kiểm tra mạng rồi thử lại";
        }
        finally
        {
            IsLoadingSaved = false;
            Raise(nameof(NoSavedReports));
        }
    }

    /// <summary>
    /// Sửa báo cáo: tải báo cáo đang chọn về Báo cáo đang sửa để sửa tiếp. Chỉ một báo cáo đang sửa, nên phải lưu hoặc huỷ báo cáo dở trước.
    /// Bản trên thư mục dùng chung giữ nguyên; lưu lại thì được hỏi lưu đè hay lưu mới.
    /// </summary>
    public async Task DownloadAsync()
    {
        if (SelectedSaved is not { } row || _store is null) return;
        if (Bugs.Count > 0)
        {
            if (AskDraftFirst(Bugs.Count)) Go(Screen.List);
            return;
        }
        if (!Flush())
        {
            Show("Còn nội dung chưa lưu được trên máy, hãy thử lại");
            return;
        }

        var shared = new SharedReports(SharedReports.DefaultRoot);
        var store = _store;
        var now = DateTimeOffset.Now;
        string machine = System.Environment.MachineName, user = UserName;
        IsLoadingSaved = true;
        Show($"Đang mở \"{row.Title}\"…");
        try
        {
            var (info, count, source, assignee) = ((SavedReport, int, ReportSource?, string))(await RunInBackground(() =>
            {
                var (got, total) = shared.Download(row.Id, store);
                var assignee = shared.TrackingOf(row.Id).Assignee;
                // Chụp lại lúc tải về để khi Lưu sửa, nhật ký ghi được đã đổi gì; không chụp được thì chỉ thiếu phần Chi tiết
                ReportSource? snapshot;
                try
                {
                    snapshot = ReportChanges.Snapshot(got, store, assignee);
                }
                catch (Exception ex) when (IsStorageProblem(ex) || ex is System.Text.Json.JsonException)
                {
                    snapshot = null;
                }
                return (got, total, snapshot, assignee);
            }))!;
            store.SaveInfo(new ReportInfo
            {
                Title = info.Title,
                ToolName = info.ToolName,
                ToolCode = info.ToolCode,
                Department = info.Department,
                Proposer = info.Proposer,
                SourceId = info.Id,
                Source = source,
                Assignee = assignee,
            });
            var logged = shared.Log(now, machine, user, LogActions.OpenToEdit, info.Id, info.Title, count, "Thành công");
            OpenStorage();
            SaveOrder();
            Go(Screen.List);
            Show($"Đã mở \"{info.Title}\" ở Báo cáo đang sửa: {count} mục. Bản đã gửi giữ nguyên cho tới khi gửi lại" + (logged ? "" : ". Chưa ghi được nhật ký"));
        }
        catch (Exception ex) when (IsStorageProblem(ex) || ex is System.Text.Json.JsonException)
        {
            shared.Log(now, machine, user, LogActions.OpenToEdit, row.Id, row.Title, row.ItemCount, $"Lỗi: {Services.Problem.Reason(ex)}");
            Show($"Không mở được báo cáo để sửa: {Services.Problem.Reason(ex)}");
        }
        finally
        {
            IsLoadingSaved = false;
        }
    }

    /// <summary>
    /// Xoá báo cáo đang chọn sau khi hỏi lại: chuyển vào thư mục Delete trên thư mục dùng chung, không xoá hẳn.
    /// Ghi nhật ký; thông báo có Hoàn tác trong 8 giây để chuyển về lại.
    /// </summary>
    public async Task DeleteSavedAsync()
    {
        if (SelectedSaved is not { } row || !AskDeleteSaved(row.Title)) return;
        var shared = new SharedReports(SharedReports.DefaultRoot);
        var now = DateTimeOffset.Now;
        string machine = System.Environment.MachineName, user = UserName;
        IsLoadingSaved = true;
        try
        {
            var name = (string)(await RunInBackground(() => shared.Delete(row.Id)))!;
            var logged = shared.Log(now, machine, user, LogActions.Delete, row.Id, row.Title, row.ItemCount, "Thành công", $"Chuyển vào Delete\\{name}");
            var index = SavedRows.IndexOf(row);
            SavedRows.Remove(row);
            RefreshSaved();
            Show($"Đã xoá \"{row.Title}\"" + (logged ? "" : ". Chưa ghi được nhật ký"), undo: () => RestoreSaved(row, index, name));
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            shared.Log(now, machine, user, LogActions.Delete, row.Id, row.Title, row.ItemCount, $"Lỗi: {Services.Problem.Reason(ex)}");
            Show($"Không xoá được báo cáo: {Services.Problem.Reason(ex)}");
        }
        finally
        {
            IsLoadingSaved = false;
        }
    }

    private void RestoreSaved(SavedReportRow row, int index, string deletedName)
    {
        var shared = new SharedReports(SharedReports.DefaultRoot);
        var now = DateTimeOffset.Now;
        string machine = System.Environment.MachineName, user = UserName;
        try
        {
            shared.Restore(deletedName, row.Id);
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            shared.Log(now, machine, user, LogActions.UndoDelete, row.Id, row.Title, row.ItemCount, $"Lỗi: {Services.Problem.Reason(ex)}", $"Delete\\{deletedName}");
            Show($"Không chuyển \"{row.Title}\" về lại được: {Services.Problem.Reason(ex)}");
            return;
        }
        shared.Log(now, machine, user, LogActions.UndoDelete, row.Id, row.Title, row.ItemCount, "Thành công", "Chuyển về lại Reports");
        SavedRows.Insert(Math.Min(index, SavedRows.Count), row);
        RefreshSaved();
        SelectedSaved = row;
        Show($"Đã chuyển \"{row.Title}\" về lại danh sách");
    }

    private bool MatchesSaved(object item)
    {
        var row = (SavedReportRow)item;
        return (PriorityFilter == AllPriorities || row.Priority == PriorityFilter)
            && (StatusFilter == AllStatuses || row.StatusText == StatusFilter)
            && (AssigneeFilter == AllAssignees || row.AssigneeText == AssigneeFilter)
            && Contains(row.SearchText, SavedSearch);
    }

    public const string AllStatuses = "Mọi trạng thái";
    public const string AllAssignees = "Mọi người phụ trách";

    public static string[] StatusFilters { get; } = [AllStatuses, .. ReportTracking.StatusTexts];

    private string _statusFilter = AllStatuses;
    private string _assigneeFilter = AllAssignees;

    /// <summary>Lọc theo Trạng thái chung.</summary>
    public string StatusFilter
    {
        get => _statusFilter;
        set { if (Set(ref _statusFilter, value ?? AllStatuses)) RefreshSaved(); }
    }

    /// <summary>Lọc theo Người phụ trách, gồm "(chưa phân công)".</summary>
    public string AssigneeFilter
    {
        get => _assigneeFilter;
        set { if (Set(ref _assigneeFilter, value ?? AllAssignees)) RefreshSaved(); }
    }

    /// <summary>Bộ lọc Người phụ trách: Mọi người phụ trách, (chưa phân công), rồi các tên đang được phân công.</summary>
    public ObservableCollection<string> AssigneeFilters { get; } = [AllAssignees, ReportTracking.Unassigned];

    /// <summary>
    /// Tên gợi ý trong ô Người phụ trách: (chưa phân công), rồi những người đã từng được phân công hoặc đã đề xuất báo cáo.
    /// Gõ tên mới cũng được.
    /// </summary>
    public ObservableCollection<string> AssigneeChoices { get; } = [ReportTracking.Unassigned];

    /// <summary>Tên gợi ý cho ô Người phụ trách ở Báo cáo đang sửa (không có mục "(chưa phân công)").</summary>
    public ObservableCollection<string> AssigneeNames { get; } = [];

    private void RefreshAssigneeNames()
    {
        var assigned = SavedRows.Select(r => r.Assignee).Where(n => n.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCulture).ToList();
        var known = assigned.Concat(SavedRows.Select(r => r.Proposer.Trim())).Where(n => n.Length > 0)
            .Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCulture).ToList();
        Replace(AssigneeFilters, [AllAssignees, ReportTracking.Unassigned, .. assigned]);
        var developers = _users.NamesOf(UserDirectory.Development);
        // Có danh sách người 開発 thì chỉ chọn trong đó
        Replace(AssigneeChoices, [ReportTracking.Unassigned, .. developers.Length > 0 ? (IEnumerable<string>)developers : known]);
        // Ô Người phụ trách ở Báo cáo đang sửa: chỉ các tên (ô trống là chưa phân công)
        string[] names = developers.Length > 0 ? ["", .. developers] : [.. known];
        if (!AssigneeNames.SequenceEqual(names))
        {
            // Ô chọn tự xoá chữ khi danh sách bị thay: giữ lại người đã chọn trong báo cáo đang sửa
            var keep = Report.Assignee;
            AssigneeNames.Clear();
            foreach (var name in names) AssigneeNames.Add(name);
            Report.Assignee = keep;
        }
        if (!AssigneeFilters.Contains(AssigneeFilter)) AssigneeFilter = AllAssignees;
    }

    private static void Replace(ObservableCollection<string> list, List<string> wanted)
    {
        if (list.SequenceEqual(wanted)) return;
        // Giữ mục đầu để ô đang chọn nó không bị xoá trắng
        while (list.Count > 1) list.RemoveAt(1);
        foreach (var name in wanted.Skip(1)) list.Add(name);
    }

    /// <summary>Hỏi Người phụ trách, Trạng thái chung mới cho một báo cáo (hộp Phân công); null là bấm Huỷ. Kiểm thử thay bằng trả lời sẵn.</summary>
    public Func<SavedReportRow, (string Assignee, OverallStatus Status)?> AskAssign { get; set; } = _ => null;

    /// <summary>
    /// Nút Phân công trên dòng: mở hộp chọn Người phụ trách, Trạng thái chung; bấm Xác nhận mới ghi status.json và một dòng nhật ký
    /// "Phân công" (chỉ ghi phần đã đổi). Rỗng hoặc "(chưa phân công)" là bỏ phân công.
    /// </summary>
    public async Task AssignSavedAsync(SavedReportRow row)
    {
        SelectedSaved = row;
        if (AskAssign(row) is not { } answer) return;
        var assignee = answer.Assignee.Trim();
        if (assignee == ReportTracking.Unassigned) assignee = "";
        var changes = new List<string>();
        static string Who(string name) => name.Length > 0 ? name : ReportTracking.Unassigned;
        if (assignee != row.Assignee) changes.Add($"Người phụ trách: {Who(row.Assignee)} → {Who(assignee)}");
        if (answer.Status != row.Status) changes.Add($"Trạng thái: {row.StatusText} → {ReportTracking.TextOf(answer.Status)}");
        if (changes.Count == 0) return;
        await ChangeTrackingAsync(row, row.Tracking with { Assignee = assignee, Status = answer.Status }, LogActions.Assign, string.Join("; ", changes),
            $"Đã phân công \"{row.Title}\": {Who(assignee)}, {ReportTracking.TextOf(answer.Status)}");
    }

    private async Task ChangeTrackingAsync(SavedReportRow row, ReportTracking next, string action, string detail, string done)
    {
        var shared = new SharedReports(SharedReports.DefaultRoot);
        var now = DateTimeOffset.Now;
        string machine = System.Environment.MachineName, user = UserName;
        var before = row.Tracking;
        next = next with { ChangedBy = user, ChangedAt = now };
        // Hiện ngay trên danh sách, ghi ở nền
        row.Tracking = next;
        try
        {
            await RunInBackground(() => { shared.WriteTracking(row.Id, next); return null; });
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            row.Tracking = before;
            shared.Log(now, machine, user, action, row.Id, row.Title, row.ItemCount, $"Lỗi: {Services.Problem.Reason(ex)}", detail);
            Show($"Không lưu được thay đổi của \"{row.Title}\": {Services.Problem.Reason(ex)}");
            return;
        }
        var logged = shared.Log(now, machine, user, action, row.Id, row.Title, row.ItemCount, "Thành công", detail);
        RefreshAssigneeNames();
        RefreshSaved();
        Show(done + (logged ? "" : ". Chưa ghi được nhật ký"));
    }

    private void RefreshSaved()
    {
        SavedView.Refresh();
        Raise(nameof(HasSavedRows));
        Raise(nameof(HasNoSavedMatch));
        Raise(nameof(NoSavedReports));
        if (SelectedSaved is not null && !SavedView.Contains(SelectedSaved)) SelectedSaved = null;
    }
}
