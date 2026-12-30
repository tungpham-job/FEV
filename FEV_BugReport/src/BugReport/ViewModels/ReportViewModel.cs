using System.Collections.ObjectModel;
using System.IO;
using Fev.BugReport.Models;
using Fev.BugReport.Mvvm;
using Fev.BugReport.Services;

namespace Fev.BugReport.ViewModels;

/// <summary>Một mục trong cửa sổ Xem báo cáo: nội dung mục và các ảnh, video của mục đó.</summary>
public sealed class ReportViewItem(BugItem bug, IReadOnlyList<Shot> shots)
{
    public BugItem Bug { get; } = bug;
    public IReadOnlyList<Shot> Shots { get; } = shots;
    public string Code => Bug.Code;
    public string Title => Bug.DisplayTitle;
    public ReportKind Kind => Bug.Kind;
    public string KindText => Bug.Kind == ReportKind.Bug ? "Báo lỗi" : "Cải tiến";
    public string Status => Labels.Of(Bug.Status);
    public string Severity => Labels.Of(Bug.Severity);
    public Shot? Cover => Shots.Count > 0 ? Shots[0] : null;
}

/// <summary>
/// Cửa sổ Xem báo cáo đã lưu: chỉ đọc, đọc thẳng từ thư mục báo cáo trên thư mục dùng chung,
/// không tải về máy và không đổi gì trên đó. Làm mới để đọc lại khi máy khác vừa lưu đè.
/// </summary>
public sealed class ReportViewModel : ObservableObject
{
    private readonly string _folder;
    private SavedReportRow _row;
    private ReportViewItem? _selectedItem;
    private Shot? _selectedShot;
    private string _note = "";

    /// <param name="folder">Thư mục của báo cáo trên thư mục dùng chung.</param>
    public ReportViewModel(SavedReportRow row, string folder)
    {
        _row = row;
        _folder = folder;
        Reload();
    }

    public SavedReportRow Row => _row;
    public string Id => _row.Id;
    public string Title => _row.Title;
    public string ToolName => Dash(_row.ToolName);
    public string ToolCode => Dash(_row.ToolCode);
    public string Department => Dash(_row.Department);
    public string Proposer => Dash(_row.Proposer);
    public string SavedAt => _row.SavedAt.ToString("dd/MM/yyyy HH:mm:ss");
    public string Priority => _row.Priority;
    public string PriorityDetail => _row.Detail;

    public ObservableCollection<ReportViewItem> Items { get; } = [];

    public ReportViewItem? SelectedItem
    {
        get => _selectedItem;
        set
        {
            if (!Set(ref _selectedItem, value)) return;
            SelectedShot = value?.Cover;
            Raise(nameof(HasManyShots));
        }
    }

    public Shot? SelectedShot
    {
        get => _selectedShot;
        set
        {
            if (!Set(ref _selectedShot, value)) return;
            Raise(nameof(ShowsVideo));
            Raise(nameof(ShowsImage));
            Raise(nameof(Image));
        }
    }

    public bool ShowsVideo => SelectedShot is { IsVideo: true };
    public bool ShowsImage => SelectedShot is { IsVideo: false };
    public bool HasManyShots => SelectedItem is { Shots.Count: > 1 };

    /// <summary>Ảnh đầy đủ của ảnh đang xem (hình vẽ lấy từ State của ảnh).</summary>
    public ShotImage? Image => SelectedShot is { IsVideo: false } shot ? shot.LoadFull() : null;

    /// <summary>Số mục, hoặc lỗi khi không đọc được.</summary>
    public string Note { get => _note; private set => Set(ref _note, value); }

    /// <summary>Đọc lại báo cáo từ thư mục dùng chung; giữ mục đang xem nếu còn.</summary>
    public void Reload()
    {
        var keep = SelectedItem?.Bug.Id;
        Items.Clear();
        try
        {
            if (!Directory.Exists(_folder)) throw new DirectoryNotFoundException("Báo cáo không còn (có thể máy khác vừa xoá)");
            var info = JsonFile.Read<SavedReport>(Path.Combine(_folder, "report.json")) with { Id = _row.Id };
            var store = new BugStore(_folder, readOnly: true);
            var bugs = store.LoadAll(out var broken);
            _row = new SavedReportRow(info, bugs, SharedReports.ReadTracking(_folder));
            foreach (var bug in bugs)
            {
                var shots = ShotStore.List(store.ImagesOf(bug.Id));
                for (var i = 0; i < shots.Count; i++) shots[i].Number = i + 1;
                Items.Add(new ReportViewItem(bug, shots));
            }
            Note = $"{Items.Count} mục · Đọc lúc {DateTime.Now:HH:mm:ss}" + (broken.Count > 0 ? $" · Không đọc được {string.Join(", ", broken)}" : "");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Note = $"Không đọc được báo cáo: {Services.Problem.Reason(ex)}";
        }
        foreach (var name in new[] { nameof(Row), nameof(Title), nameof(ToolName), nameof(ToolCode), nameof(Department), nameof(Proposer), nameof(SavedAt), nameof(Priority), nameof(PriorityDetail) })
            Raise(name);
        _selectedItem = null;
        SelectedItem = Items.FirstOrDefault(i => i.Bug.Id == keep) ?? Items.FirstOrDefault();
        Raise(nameof(SelectedItem));
    }

    private static string Dash(string text) => string.IsNullOrWhiteSpace(text) ? "—" : text;
}
