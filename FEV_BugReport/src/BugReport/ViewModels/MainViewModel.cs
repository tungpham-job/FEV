using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using Fev.BugReport.Capture;
using Fev.BugReport.Models;
using Fev.BugReport.Mvvm;
using Fev.BugReport.Services;

namespace Fev.BugReport.ViewModels;

public enum Screen { List, Queue, Saved }

/// <summary>Kết quả chép lên: mã báo cáo đã lưu và đã ghi được nhật ký hay chưa.</summary>
public sealed record UploadOutcome(string Id, bool Logged);

public sealed partial class MainViewModel : ObservableObject
{
    private readonly SettingsStore _settingsStore;
    private readonly AutoSaver<Shot> _shotSaver = new(shot => shot.SaveEdit());
    private BugStore? _store;
    private AutoSaver<BugItem>? _saver;
    private AutoSaver<ReportInfo>? _infoSaver;
    private ReportInfo _report = new();
    private string _reportId = "";
    private (string? Path, ShotState? State) _cover;
    // Mở ứng dụng là vào Kho media
    private Screen _screen = Screen.Queue;
    private BugItem? _selected;
    private string _storageError = "";
    private string _message = "";
    private bool _reportTitleMissing;
    private bool _isSaving;

    public MainViewModel(SettingsStore settingsStore)
    {
        _settingsStore = settingsStore;
        Settings = settingsStore.Load();

        ShowListCommand = new RelayCommand(() => Go(Screen.List));
        ShowQueueCommand = new RelayCommand(() => Go(Screen.Queue));
        ShowSavedCommand = new RelayCommand(() => Go(Screen.Saved));
        WriteReportCommand = new RelayCommand(WriteReport, () => _store is not null && Queue!.HasItems);
        SaveCommand = new RelayCommand(() => _ = SaveReportAsync(), () => _store is not null && HasBugs && !IsSaving && CanSend);

        DuplicateCommand = new RelayCommand(Duplicate, () => Selected is not null);
        CopyCommand = new RelayCommand(Copy, () => Selected is not null);
        RemoveCommand = new RelayCommand(Remove, () => Selected is not null);
        UndoRemoveCommand = new RelayCommand(UndoRemove);
        _noticeTimer.Tick += (_, _) => HideNotice();
        InitSaved();
        // View riêng, để việc lọc không ảnh hưởng hộp thoại chọn lỗi cũng dùng Bugs
        BugsView = new ListCollectionView(Bugs) { Filter = Matches };

        Queue = new ShotListViewModel(isQueue: true, _shotSaver);
        ReportShots = new ShotListViewModel(isQueue: false, _shotSaver);
        Queue.Problem += Notify;
        ReportShots.Problem += Notify;
        Queue.Told += text => Show(text);
        ReportShots.Told += text => Show(text);
        // Chất lượng xuất ảnh, lưu video theo Cài đặt của người dùng (luôn đọc cài đặt hiện tại)
        Queue.Quality = ReportShots.Quality = () => Settings.ExportQuality;
        VideoEditViewModel.Quality = () => Settings.ExportQuality;
        Queue.Items.CollectionChanged += (_, _) => { Raise(nameof(QueueTitle)); Raise(nameof(CaptureFirst)); };
        ReportShots.Items.CollectionChanged += (_, _) => RefreshCover();
        Bugs.CollectionChanged += (_, _) => BugItem.Number(Bugs);
        _shotSaver.Saved += error => { ReportSaved(error); RefreshCover(); };

        OpenStorage();
        OpenQueue();
        // Ô Người phụ trách phải có tên ngay khi mở, không đợi vào Danh sách báo cáo đã lưu
        RefreshAssigneeNames();
    }

    public AppSettings Settings { get; private set; }
    public ObservableCollection<BugItem> Bugs { get; } = [];

    /// <summary>Thông tin chung của báo cáo đang sửa: tiêu đề, công cụ, bộ phận, người đề xuất.</summary>
    public ReportInfo Report
    {
        get => _report;
        private set
        {
            _report.PropertyChanged -= OnReportChanged;
            if (Set(ref _report, value)) Raise(nameof(ProjectName));
            _report.PropertyChanged += OnReportChanged;
        }
    }
    public ShotListViewModel Queue { get; }
    public ShotListViewModel ReportShots { get; }
    public string QueueTitle => $"Kho media ({Queue.Items.Count})";

    /// <summary>Gợi ý cho ô Tên công cụ và Bộ phận: những gì đã từng nhập.</summary>
    public string[] ToolNames => Settings.ToolNames;
    public string[] Departments => UserDirectory.Departments;

    /// <summary>Vừa tạo mục mới từ Kho media; giao diện đưa con trỏ vào ô Nội dung báo cáo.</summary>
    public event Action? WroteItem;

    public RelayCommand ShowListCommand { get; }
    public RelayCommand ShowQueueCommand { get; }
    public RelayCommand ShowSavedCommand { get; }
    public RelayCommand WriteReportCommand { get; }
    /// <summary>Lưu báo cáo: chép các mục có nội dung lên thư mục dùng chung rồi xoá chúng trên máy.</summary>
    public RelayCommand SaveCommand { get; }

    /// <summary>Đang chép lên thư mục dùng chung; nút Lưu báo cáo tạm khoá.</summary>
    public bool IsSaving
    {
        get => _isSaving;
        private set { if (Set(ref _isSaving, value)) System.Windows.Input.CommandManager.InvalidateRequerySuggested(); }
    }

    /// <summary>Hỏi khi báo cáo tải về được lưu lại: lưu đè bản cũ hay lưu thành báo cáo mới. Giao diện gắn hộp hỏi vào đây.</summary>
    public Func<string, SaveChoice> AskOverwrite { get; set; } = _ => SaveChoice.Cancel;

    /// <summary>Chạy việc chép lên ở luồng nền để cửa sổ không đứng; kiểm thử thay bằng chạy ngay.</summary>
    public Func<Func<object?>, Task<object?>> RunInBackground { get; set; } = work => Task.Run(work);

    public Screen Screen
    {
        get => _screen;
        private set
        {
            if (!Set(ref _screen, value)) return;
            Raise(nameof(IsList));
            Raise(nameof(IsQueue));
            Raise(nameof(IsSaved));
            Raise(nameof(CaptureFirst));
        }
    }

    public bool IsList => Screen == Screen.List;
    public bool IsQueue => Screen == Screen.Queue;
    public bool IsSaved => Screen == Screen.Saved;


    /// <summary>Chưa có gì để làm tiếp ở màn hình này, nên nút chụp là nút chính.</summary>
    public bool CaptureFirst => IsList ? IsEmpty : IsQueue && Queue.IsEmpty;

    public BugItem? Selected
    {
        get => _selected;
        set
        {
            if (value == _selected) return;
            LeaveReport();
            Set(ref _selected, value);
            Raise(nameof(HasSelected));
            OpenReport();
        }
    }

    public bool HasSelected => Selected is not null;
    public bool HasBugs => Bugs.Count > 0;
    public bool IsEmpty => Bugs.Count == 0 && StorageError.Length == 0;

    /// <summary>Khác rỗng khi không mở được nơi lưu; giao diện hiện thanh báo lỗi.</summary>
    public string StorageError
    {
        get => _storageError;
        private set { if (Set(ref _storageError, value)) Raise(nameof(HasStorageError)); }
    }

    public bool HasStorageError => StorageError.Length > 0;
    public string Message { get => _message; private set => Set(ref _message, value); }
    /// <summary>Bấm Lưu báo cáo khi chưa có tiêu đề báo cáo.</summary>
    public bool ReportTitleMissing { get => _reportTitleMissing; private set => Set(ref _reportTitleMissing, value); }
    /// <summary>Bấm Lưu báo cáo khi chưa có bộ phận; ô Bộ phận viền đỏ.</summary>
    public bool DepartmentMissing { get => _departmentMissing; private set => Set(ref _departmentMissing, value); }
    /// <summary>Bấm Lưu báo cáo khi chưa có người đề xuất; ô Người đề xuất viền đỏ.</summary>
    public bool ProposerMissing { get => _proposerMissing; private set => Set(ref _proposerMissing, value); }
    private bool _departmentMissing, _proposerMissing;
    public string ProjectName => string.IsNullOrWhiteSpace(Report.ToolName) ? "" : $"Tên công cụ: {Report.ToolName}";

    /// <summary>Lưu mọi thứ đang dở. False nghĩa là còn nội dung chưa ghi được.</summary>
    public bool Flush()
    {
        Queue.Editor.EndTyping(keep: true);
        ReportShots.Editor.EndTyping(keep: true);
        Queue.CommitRemoval();
        ReportShots.CommitRemoval();
        var shots = _shotSaver.Flush();
        var info = _infoSaver?.Flush() ?? true;
        return (_saver?.Flush() ?? true) && shots && info;
    }

    /// <summary>Ghi cài đặt mới. Trả về thông báo lỗi, hoặc null khi xong. Cài đặt cũ giữ nguyên nếu có lỗi.</summary>
    public string? ApplySettings(AppSettings settings)
    {
        var moved = !string.Equals(settings.LocalPath, Settings.LocalPath, StringComparison.OrdinalIgnoreCase);
        try
        {
            if (moved && !Flush()) return "Còn nội dung chưa lưu được ở nơi lưu cũ, chưa thể đổi nơi lưu";
            if (moved || _store is null) _ = new BugStore(settings.ReportPath);
            _settingsStore.Save(settings);
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            return ex.Message;
        }

        var reopen = moved || _store is null;
        Settings = settings;
        if (moved) OpenQueue();
        if (reopen)
        {
            Go(Screen.Queue);
            OpenStorage();
        }
        return null;
    }

    public void Notify(string text) => Message = text;

    /// <summary>Ảnh và video chụp được luôn vào Kho media; muốn đưa vào mục đang viết thì bấm Thêm vào mục đã có.</summary>
    public (string Text, Shot? Shot) AddShot(BitmapSource image, RecordedVideo? video = null)
    {
        var kind = video is null ? "ảnh" : "video";
        try
        {
            var shot = Queue.Add(image, video);
            return (Message = $"Đã đưa {kind} vào Kho media", shot);
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            return (Message = $"{(video is null ? "Không lưu được ảnh vừa chụp" : $"Không lưu được video, file tạm còn ở {video.Path}")}: {Services.Problem.Reason(ex)}", null);
        }
    }

    private bool _isImporting;

    /// <summary>Đang nhận file vào Kho media: không nhận thêm lần kéo thả khác.</summary>
    public bool IsImporting
    {
        get => _isImporting;
        private set { if (Set(ref _isImporting, value)) System.Windows.Input.CommandManager.InvalidateRequerySuggested(); }
    }

    /// <summary>Hỏi các file để thêm (nút Thêm từ file…); null khi bấm Huỷ. Kiểm thử thay bằng danh sách sẵn.</summary>
    public Func<IReadOnlyList<string>?> AskFiles { get; set; } = AskMediaFiles;

    private static IReadOnlyList<string>? AskMediaFiles()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Thêm ảnh, video vào Kho media",
            Filter = MediaImport.DialogFilter,
            Multiselect = true,
            CheckFileExists = true,
        };
        return dialog.ShowDialog() == true ? dialog.FileNames : null;
    }

    /// <summary>Nút Thêm từ file…: chọn file rồi nhận như kéo thả.</summary>
    public async Task AddFromFilesAsync()
    {
        if (IsImporting || AskFiles() is not { Count: > 0 } files) return;
        await ImportFilesAsync(files);
    }

    /// <summary>
    /// Nhận ảnh, video (kéo thả hoặc chọn file) vào Kho media: chép từng file ở nền, giữ thứ tự tên, file gốc giữ nguyên.
    /// Tiêu đề ảnh điền sẵn tên file. Xong thì sang Kho media và mở file đầu tiên. File không hỗ trợ hoặc hỏng thì bỏ qua và báo tên.
    /// </summary>
    public async Task ImportFilesAsync(IEnumerable<string> dropped)
    {
        if (IsImporting) return;
        var files = MediaImport.Collect(dropped, out var skipped);
        if (files.Count == 0)
        {
            Show(skipped.Count > 0 ? $"Không thêm được: chỉ nhận {MediaImport.Kinds}. Bỏ qua {Names(skipped)}" : "Không có ảnh, video nào để thêm");
            return;
        }
        IsImporting = true;
        Go(Screen.Queue);
        var folder = Settings.QueuePath;
        var quality = Settings.ExportQuality;
        var added = new List<Shot>();
        var broken = new List<string>();
        try
        {
            for (var i = 0; i < files.Count; i++)
            {
                var file = files[i];
                var head = MediaImport.NeedsConvert(file)
                    ? $"Đang đổi video sang MP4 {i + 1}/{files.Count}: {Path.GetFileName(file)}"
                    : $"Đang thêm {(MediaImport.IsVideo(file) ? "video" : "ảnh")} {i + 1}/{files.Count}: {Path.GetFileName(file)}";
                Show($"{head}…");
                // Đổi video có thể lâu: báo phần trăm, gửi về luồng giao diện
                var context = SynchronizationContext.Current;
                void Report(double value)
                {
                    if (context is null) Show($"{head}… {value:0%}");
                    else context.Post(_ => { if (IsImporting) Show($"{head}… {value:0%}"); }, null);
                }
                try
                {
                    var shot = (Shot)(await RunInBackground(() => MediaImport.Store(folder, file, DateTime.Now, Report, quality)))!;
                    Queue.AddStored(shot);
                    shot.Title = Path.GetFileNameWithoutExtension(file);
                    added.Add(shot);
                }
                catch (Exception ex) when (MediaImport.IsFileProblem(ex) || ex is InvalidDataException)
                {
                    broken.Add(Path.GetFileName(file));
                }
            }
        }
        finally
        {
            IsImporting = false;
        }
        if (added.Count > 0) Queue.Selected = added[0];
        int images = added.Count(s => !s.IsVideo), videos = added.Count - images;
        var parts = new List<string>();
        if (images > 0) parts.Add($"{images} ảnh");
        if (videos > 0) parts.Add($"{videos} video");
        var text = added.Count > 0 ? $"Đã thêm {string.Join(", ", parts)} vào Kho media" : "Chưa thêm được file nào";
        if (broken.Count > 0) text += $". Không đọc được {Names(broken)}";
        if (broken.Any(MediaImport.IsHeic)) text += " (ảnh HEIC cần cài HEVC Video Extensions từ Microsoft Store, hoặc đổi ảnh sang JPG)";
        else if (broken.Any(MediaImport.NeedsConvert)) text += " (máy có thể thiếu bộ giải mã cho video này)";
        if (skipped.Count > 0) text += $". Bỏ qua {skipped.Count} file không hỗ trợ: {Names(skipped)}";
        Show(text);
    }

    private static string Names(List<string> names) => names.Count <= 3 ? string.Join(", ", names) : $"{string.Join(", ", names.Take(3))} và {names.Count - 3} file khác";

    /// <summary>Mở đúng nơi đang chứa ảnh vừa chụp. Tìm theo đường dẫn vì danh sách có thể đã được đọc lại từ đĩa.</summary>
    public void ShowShot(Shot shot)
    {
        if (Queue.Items.FirstOrDefault(s => s.Path == shot.Path) is { } queued)
        {
            Go(Screen.Queue);
            Queue.Selected = queued;
        }
        else if (Bugs.FirstOrDefault(b => _store!.ImagesOf(b.Id) == Path.GetDirectoryName(shot.Path)) is { } bug)
        {
            Select(bug);
            Go(Screen.List);
            ReportShots.Selected = ReportShots.Items.FirstOrDefault(s => s.Path == shot.Path) ?? ReportShots.Selected;
        }
    }

    /// <summary>Chuyển các ảnh từ Kho media vào một mục rồi mở mục đó. Có lỗi thì Kho media giữ nguyên.</summary>
    public bool MoveToReport(BugItem bug, IReadOnlyList<Shot> shots)
    {
        if (shots.Count == 0) return false;
        // Video ghép chưa lưu đưa vào được: khi Lưu báo cáo, tool tự lưu (nén) nó cùng các video còn chỗ sửa chưa lưu
        Queue.Editor.EndTyping(keep: true);
        if (!_shotSaver.Flush())
        {
            Message = "Chưa lưu được phần sửa của ảnh nên chưa chuyển ảnh vào báo cáo";
            return false;
        }

        var copies = new List<Shot>();
        try
        {
            foreach (var shot in shots) copies.Add(ShotStore.Copy(shot, _store!.ImagesOf(bug.Id)));
            ShotStore.Append(_store!.ImagesOf(bug.Id), copies);
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            foreach (var copy in copies)
            {
                try { ShotStore.Delete(copy); }
                catch (Exception inner) when (IsStorageProblem(inner)) { }
            }
            Message = $"Không chuyển được ảnh vào {bug.Code}: {Services.Problem.Reason(ex)}";
            return false;
        }

        Message = "";
        Queue.Release(shots);
        // Lỗi này có thể đang mở, phải đọc lại để thấy ảnh mới
        if (_reportId == bug.Id) CloseReport();
        Select(bug);
        Go(Screen.List);
        _cover = default;
        RefreshCover();
        ReportShots.Selected = ReportShots.Items.FirstOrDefault(s => s.Path == copies[0].Path) ?? ReportShots.Selected;
        return true;
    }

    private void OpenQueue()
    {
        try
        {
            Queue.Open(Settings.QueuePath);
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            Message = $"Không đọc được Kho media: {Services.Problem.Reason(ex)}";
        }
    }

    /// <summary>Mở ảnh của lỗi đang chọn. Ở màn hình khác thì chờ tới khi quay lại danh sách.</summary>
    private void OpenReport()
    {
        if (!IsList) return;
        if (Selected is null || _store is null)
        {
            CloseReport();
            return;
        }
        if (_reportId == Selected.Id) return;
        try
        {
            ReportShots.Open(_store.ImagesOf(Selected.Id));
            _reportId = Selected.Id;
            _cover = Cover;
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            _reportId = "";
            Message = $"Không đọc được ảnh của {Selected.Code}: {Services.Problem.Reason(ex)}";
        }
    }

    private void CloseReport()
    {
        _reportId = "";
        ReportShots.Open("");
    }

    /// <summary>Lưu phần sửa ảnh của lỗi đang mở trước khi chọn lỗi khác.</summary>
    private void LeaveReport()
    {
        ReportShots.Editor.EndTyping(keep: true);
        ReportShots.CommitRemoval();
        _shotSaver.Flush();
        RefreshCover();
    }

    private (string? Path, ShotState? State) Cover => ReportShots.Items.FirstOrDefault() is { } shot ? (shot.Path, shot.State) : default;

    /// <summary>Cập nhật ảnh nhỏ ở danh sách khi ảnh đầu của lỗi đang mở đã đổi.</summary>
    private void RefreshCover()
    {
        if (Selected is null || _reportId != Selected.Id || _cover == Cover) return;
        _cover = Cover;
        var shot = ReportShots.Items.FirstOrDefault();
        var state = shot?.State ?? ShotState.Empty;
        Selected.PreviewSource = () => shot is null ? new BugPreview(null, state) : BugPreview.Of(shot, state);
    }

    private void OpenStorage()
    {
        foreach (var bug in Bugs) bug.PropertyChanged -= OnBugChanged;
        Bugs.Clear();
        Selected = null;
        HideNotice();
        ClearFilter();
        _store = null;
        _saver = null;
        _infoSaver = null;
        StorageError = "";
        Message = "";
        try
        {
            var store = new BugStore(Settings.ReportPath);
            var loaded = store.LoadAll(out var broken);
            var info = ReadInfo(store);
            _store = store;
            foreach (var bug in loaded) Add(bug, Bugs.Count);
            _saver = new AutoSaver<BugItem>(store.Save);
            _saver.Saved += ReportSaved;
            _infoSaver = new AutoSaver<ReportInfo>(SaveInfo);
            _infoSaver.Saved += ReportSaved;
            Report = info;
            ApplyMe(fresh: false);
            Selected = Bugs.FirstOrDefault();
            if (broken.Count > 0) Message = $"Không đọc được {broken.Count} báo cáo: {string.Join(", ", broken)}";
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            StorageError = $"Không mở được nơi lưu \"{Settings.LocalPath}\". {Services.Problem.Reason(ex)}";
        }
        CountChanged();
    }

    private void ReportSaved(string? error) => Message = error is null
        ? $"Đã tự lưu lúc {DateTime.Now:HH:mm:ss}"
        : $"Chưa lưu được, sẽ tự thử lại: {error}";

    private void WriteReport()
    {
        var shots = Queue.Picked;
        if (shots.Count == 0) return;
        try
        {
            var bug = _store!.Create(shots[0].Taken, EnvironmentProbe.Capture());
            // Mục mới xuống cuối báo cáo, để mã các mục đã có không đổi
            Add(bug, Bugs.Count);
            bug.Title = shots.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s.Title))?.Title ?? "";
            bug.Steps = "1. ";
            if (!MoveToReport(bug, shots))
            {
                bug.PropertyChanged -= OnBugChanged;
                Bugs.Remove(bug);
                _saver!.Forget(bug);
                _store.Discard(bug);
            }
            SaveOrder();
            CountChanged();
            if (Bugs.Contains(bug)) WroteItem?.Invoke();
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            Message = $"Không tạo được báo cáo: {Services.Problem.Reason(ex)}";
        }
    }

    /// <summary>
    /// Lưu báo cáo: cần tiêu đề báo cáo và ít nhất một mục có nội dung. Các mục có nội dung được chép lên
    /// thư mục dùng chung, kiểm tra đủ file, ghi nhật ký, rồi mới xoá hẳn trên máy. Mục chưa có nội dung là nháp, ở lại máy.
    /// Báo cáo tải về mà lưu lại thì hỏi lưu đè hay lưu thành báo cáo mới.
    /// </summary>
    public async Task SaveReportAsync()
    {
        if (IsSaving) return;
        if (!CanSend)
        {
            Show(UserNotice);
            return;
        }
        // Tiêu đề báo cáo, Bộ phận và Người đề xuất là bắt buộc
        ReportTitleMissing = string.IsNullOrWhiteSpace(Report.Title);
        DepartmentMissing = string.IsNullOrWhiteSpace(Report.Department);
        ProposerMissing = string.IsNullOrWhiteSpace(Report.Proposer);
        var missing = new[] { (ReportTitleMissing, "Tiêu đề báo cáo"), (DepartmentMissing, "Bộ phận"), (ProposerMissing, "Người đề xuất") }
            .Where(x => x.Item1).Select(x => x.Item2).ToList();
        if (missing.Count > 0)
        {
            Show($"Nhập {string.Join(", ", missing)} trước khi gửi");
            return;
        }
        if (!Flush())
        {
            Show("Còn nội dung chưa lưu được trên máy, hãy thử lại");
            return;
        }
        var ready = Bugs.Where(b => b.HasTitle).ToList();
        if (ready.Count == 0)
        {
            Show("Chưa có mục nào có nội dung báo cáo để lưu");
            return;
        }

        var shared = new SharedReports(SharedReports.DefaultRoot);
        string? overwrite = null;
        if (shared.Exists(Report.SourceId))
        {
            switch (AskOverwrite(Report.Title.Trim()))
            {
                case SaveChoice.Cancel:
                    return;
                case SaveChoice.Overwrite:
                    overwrite = Report.SourceId;
                    break;
            }
        }

        // Video còn chỗ sửa chưa lưu (hoặc video ghép chưa lưu): tự Lưu video trước, để báo cáo có đúng video đã sửa.
        // Lưu video lỗi thì dừng, không lưu báo cáo
        var savedVideos = await SaveVideosAsync(ready);
        if (savedVideos < 0) return;

        var now = DateTimeOffset.Now;
        string machine = System.Environment.MachineName, user = UserName;
        var info = new SavedReport("", now, machine, user, Report.Title.Trim(), Report.ToolName.Trim(), Report.ToolCode.Trim(), Report.Department.Trim(), Report.Proposer.Trim());
        var items = ready.Select(b => new UploadItem(b.Id, _store!.FolderOf(b.Id))).ToList();
        // Nhật ký: báo cáo tải về để sửa mà lưu đè là Lưu sửa, lưu riêng là Lưu thành báo cáo mới
        var sourceId = Report.SourceId;
        var source = Report.Source;
        // Người phụ trách theo ô; "(chưa phân công)" gõ tay cũng là trống
        var assignee = Report.Assignee.Trim();
        if (assignee == ReportTracking.Unassigned) assignee = "";
        var action = overwrite is not null ? LogActions.SaveEdit : sourceId.Length > 0 ? LogActions.SaveAsNew : LogActions.SaveNew;
        var store = _store!;
        IsSaving = true;
        Show("Đang gửi báo cáo…");
        UploadOutcome outcome;
        var detail = "";
        try
        {
            outcome = (UploadOutcome)(await RunInBackground(() =>
            {
                try
                {
                    detail = action switch
                    {
                        LogActions.SaveEdit => ReportChanges.Describe(source, info, ready, store, assignee),
                        LogActions.SaveAsNew => $"Sửa từ báo cáo {sourceId}" + (shared.Exists(sourceId) ? "" : " (bản cũ không còn)"),
                        _ => ReportChanges.KindCounts(ready.Select(b => b.Kind)),
                    };
                }
                catch (Exception ex) when (IsStorageProblem(ex))
                {
                    // Chỉ là phần ghi chú của nhật ký, không chặn việc lưu
                    detail = "";
                }
                var id = shared.Upload(info, items, overwrite, assignee);
                return new UploadOutcome(id, shared.Log(now, machine, user, action, id, info.Title, items.Count, "Thành công", detail));
            }))!;
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            shared.Log(now, machine, user, action, overwrite ?? "(chưa cấp mã)", info.Title, items.Count, $"Lỗi: {Services.Problem.Reason(ex)}", detail);
            Show("Không gửi được. Kiểm tra mạng rồi thử lại; báo cáo vẫn còn trên máy");
            return;
        }
        finally
        {
            IsSaving = false;
        }

        // Đã chép đủ lên thư mục dùng chung: xoá hẳn trên máy
        Selected = null;
        CloseReport();
        var failed = 0;
        foreach (var bug in ready)
        {
            bug.PropertyChanged -= OnBugChanged;
            _saver?.Forget(bug);
            try
            {
                _store!.Delete(bug);
                Bugs.Remove(bug);
            }
            catch (Exception ex) when (IsStorageProblem(ex))
            {
                bug.PropertyChanged += OnBugChanged;
                failed++;
            }
        }
        SaveOrder();
        CountChanged();
        var kept = Report;
        Report = new ReportInfo { ToolName = kept.ToolName, ToolCode = kept.ToolCode, Department = kept.Department, Proposer = kept.Proposer };
        ReloadUsers();
        ApplyMe(fresh: true);
        _infoSaver?.Touch(Report);
        _infoSaver?.Flush();
        Selected = Bugs.FirstOrDefault();

        var text = $"Đã {(overwrite is null ? "gửi" : "gửi đè")} \"{info.Title}\": {items.Count} mục";
        if (savedVideos > 0) text += $", đã lưu {savedVideos} video có chỗ sửa";
        text += failed == 0 ? ", đã xoá bản trên máy" : $". Chưa xoá được {failed} mục trên máy";
        if (Bugs.Count > 0) text += $". {Bugs.Count} mục nháp vẫn ở Báo cáo đang sửa";
        if (!outcome.Logged) text += ". Chưa ghi được nhật ký";
        // Sang Danh sách báo cáo đã lưu, đọc lại và chọn báo cáo vừa lưu
        Go(Screen.Saved);
        Show(text);
        await LoadSavedAsync(outcome.Id);
    }

    /// <summary>Dựng video (có vẽ chú thích, WPF) trên luồng STA riêng; kiểm thử thay bằng chạy ngay.</summary>
    public Func<Func<object?>, Task<object?>> RunVideoWork { get; set; } = VideoEditViewModel.RunOnSta;

    /// <summary>
    /// Lưu video giống bấm Lưu video, cho mọi video còn chỗ sửa chưa lưu (nhãn "chưa lưu") hoặc video ghép chưa lưu
    /// trong các mục sắp lưu. Trả về số video đã lưu, hoặc -1 khi một video lưu lỗi (đã báo; video lưu xong trước đó vẫn giữ).
    /// </summary>
    private async Task<int> SaveVideosAsync(IReadOnlyList<BugItem> ready)
    {
        var pending = ready
            .SelectMany(bug => ShotStore.List(_store!.ImagesOf(bug.Id))
                .Where(s => s.IsVideo && (s.HasVideoDraft || Video.VideoEditor.IsUnsavedJoin(s.VideoPath)))
                .Select(shot => (Bug: bug, Shot: shot)))
            .ToList();
        if (pending.Count == 0) return 0;

        // Đóng khung sửa đang mở để nó không giữ phần sửa cũ; lỗi thì mở lại đúng mục đó
        var keep = Selected;
        Selected = null;
        IsSaving = true;
        var context = SynchronizationContext.Current;
        var quality = Settings.ExportQuality;
        try
        {
            for (var i = 0; i < pending.Count; i++)
            {
                var (bug, shot) = pending[i];
                var head = $"Đang lưu video {i + 1}/{pending.Count} của {bug.Code}: {shot.Name}";
                Show($"{head}… 0%");
                void Report(double value)
                {
                    if (context is null) Show($"{head}… {value:0%}");
                    else context.Post(_ => { if (IsSaving) Show($"{head}… {value:0%}"); }, null);
                }
                try
                {
                    var path = shot.VideoPath;
                    var result = (Video.RenderedVideo)(await RunVideoWork(() =>
                        Video.VideoEditor.Save(path, Video.VideoEditor.LoadWorking(path).Edit, Report, default, quality)))!;
                    shot.VideoSaved(result.FirstFrame, result.Length);
                }
                catch (Exception ex) when (VideoEditViewModel.IsVideoProblem(ex))
                {
                    Show($"Không lưu được video \"{shot.Name}\" của {bug.Code}: {Services.Problem.Reason(ex)}. Báo cáo chưa được gửi, vẫn còn nguyên trên máy");
                    Selected = keep;
                    return -1;
                }
            }
        }
        finally
        {
            IsSaving = false;
        }
        Selected = keep;
        return pending.Count;
    }

    private void Go(Screen screen)
    {
        // Lưu trước khi rời màn hình, không chờ đồng hồ
        Flush();
        ReportTitleMissing = DepartmentMissing = ProposerMissing = false;
        if (screen != Screen) HideNotice();
        Screen = screen;
        OpenReport();
        // Lần đầu mở tab thì đọc danh sách
        if (screen == Screen.Saved && !_savedLoaded && !IsLoadingSaved) _ = LoadSavedAsync();
    }

    private void Add(BugItem bug, int index)
    {
        var folder = _store!.ImagesOf(bug.Id);
        bug.PreviewSource = () => BugPreview.Load(folder);
        bug.PropertyChanged += OnBugChanged;
        Bugs.Insert(index, bug);
    }

    private void OnBugChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(BugItem.DisplayTitle) or nameof(BugItem.HasTitle) or nameof(BugItem.Preview)) return;
        if (e.PropertyName == nameof(BugItem.Code)) return;
        var bug = (BugItem)sender!;
        // Có nội dung báo cáo là xong, chưa có là nháp
        if (e.PropertyName == nameof(BugItem.Title))
        {
            if (bug.HasTitle && bug.Status == BugStatus.Draft) bug.Status = BugStatus.New;
            else if (!bug.HasTitle && bug.Status == BugStatus.New) bug.Status = BugStatus.Draft;
        }
        if (e.PropertyName == nameof(BugItem.Kind)) BugItem.Number(Bugs);
        _saver?.Touch((BugItem)sender!);
    }

    /// <summary>Đọc thông tin báo cáo; chưa có (báo cáo mới) thì điền sẵn như lần trước đã nhập.</summary>
    private ReportInfo ReadInfo(BugStore store)
    {
        try
        {
            if (store.LoadInfo() is { } saved) return saved;
        }
        catch (System.Text.Json.JsonException)
        {
            Message = "Không đọc được thông tin báo cáo, đã điền lại như lần trước";
        }
        return NewInfo();
    }

    private ReportInfo NewInfo() => new()
    {
        ToolName = Settings.LastToolName,
        ToolCode = Settings.LastToolCode,
        Department = Settings.LastDepartment,
        // Lần đầu chưa có ai nhập thì để trống
        Proposer = Settings.LastProposer,
    };

    private void OnReportChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ReportInfo.ToolName)) Raise(nameof(ProjectName));
        if (e.PropertyName == nameof(ReportInfo.Title) && Report.Title.Trim().Length > 0) ReportTitleMissing = false;
        if (e.PropertyName == nameof(ReportInfo.Department) && Report.Department.Trim().Length > 0) DepartmentMissing = false;        if (e.PropertyName == nameof(ReportInfo.Department)) OnDepartmentChanged();
        if (e.PropertyName == nameof(ReportInfo.Proposer) && Report.Proposer.Trim().Length > 0) ProposerMissing = false;
        _infoSaver?.Touch(Report);
    }

    /// <summary>Lưu thông tin báo cáo và nhớ các giá trị đã nhập để lần sau điền sẵn.</summary>
    private void SaveInfo(ReportInfo info)
    {
        _store!.SaveInfo(info);
        static string[] With(string[] list, string value) =>
            value.Trim() is { Length: > 0 } item && !list.Contains(item, StringComparer.OrdinalIgnoreCase) ? [.. list, item] : list;
        var remembered = Settings with
        {
            LastToolName = info.ToolName.Trim(),
            LastToolCode = info.ToolCode.Trim(),
            LastDepartment = info.Department.Trim(),
            LastProposer = info.Proposer.Trim(),
            Departments = With(Settings.Departments, info.Department),
            ToolNames = With(Settings.ToolNames, info.ToolName),
        };
        if (remembered.LastToolName == Settings.LastToolName && remembered.LastToolCode == Settings.LastToolCode
            && remembered.LastDepartment == Settings.LastDepartment && remembered.LastProposer == Settings.LastProposer
            && remembered.Departments == Settings.Departments && remembered.ToolNames == Settings.ToolNames) return;
        _settingsStore.Save(remembered);
        Settings = remembered;
        Raise(nameof(ToolNames));
        Raise(nameof(Departments));
    }

    private void SaveOrder()
    {
        try
        {
            _store?.SaveOrder(Bugs);
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            Message = $"Không lưu được thứ tự các mục: {Services.Problem.Reason(ex)}";
        }
    }

    private static bool IsStorageProblem(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
