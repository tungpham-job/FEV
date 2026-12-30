using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using Fev.BugReport.Models;
using Fev.BugReport.Mvvm;
using Fev.BugReport.Services;

namespace Fev.BugReport.ViewModels;

/// <summary>Một mục trong ô lọc trạng thái; Value null là không lọc.</summary>
public sealed record StatusFilter(string Label, BugStatus? Value)
{
    public override string ToString() => Label;
}

/// <summary>Phần danh sách lỗi: tìm, lọc, nhân bản, sao chép, huỷ, xoá.</summary>
public sealed partial class MainViewModel
{
    private static readonly TimeSpan NoticeTime = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan UndoTime = TimeSpan.FromSeconds(8);

    private readonly DispatcherTimer _noticeTimer = new();
    private Removed? _removed;
    // Hoàn tác khác (xoá báo cáo đã lưu)
    private Action? _undo;
    private string _search = "";
    private StatusFilter _filter = Filters[0];
    private string _notice = "";

    /// <summary>Mục vừa xoá hoặc huỷ, để hoàn tác. Returned là các ảnh đã trả về Kho media khi huỷ.</summary>
    private sealed record Removed(BugItem Bug, int Index, IReadOnlyList<Shot> Returned);

    public static StatusFilter[] Filters { get; } =
        [new("Mọi trạng thái", null), .. Enum.GetValues<BugStatus>().Select(s => new StatusFilter(Labels.Of(s), s))];

    /// <summary>
    /// Danh sách đang hiện. Chỉ lọc lại khi đổi điều kiện, nên đổi trạng thái của một lỗi
    /// không làm nó biến mất ngay dưới tay người dùng.
    /// </summary>
    public ListCollectionView BugsView { get; }

    public RelayCommand DuplicateCommand { get; }
    public RelayCommand CopyCommand { get; }
    public RelayCommand RemoveCommand { get; }
    public RelayCommand UndoRemoveCommand { get; }

    /// <summary>Nơi nhận nội dung sao chép; kiểm thử thay bằng hàm khác để không đụng tới clipboard thật.</summary>
    public Action<DataObject> PutOnClipboard { get; set; } = data => Clipboard.SetDataObject(data, copy: true);

    public string Search
    {
        get => _search;
        set { if (Set(ref _search, value ?? "")) RefreshView(); }
    }

    public StatusFilter Filter
    {
        get => _filter;
        set { if (Set(ref _filter, value ?? Filters[0])) RefreshView(); }
    }

    public bool HasNoMatch => HasBugs && BugsView.IsEmpty;

    /// <summary>Có từ hai lỗi đang hiện thì mới kéo thả được.</summary>
    public bool CanReorderBugs => BugsView.Count > 1;

    /// <summary>
    /// Kéo lỗi tới vị trí mới trong danh sách đang hiện, kể cả khi đang lọc hay tìm, rồi lưu thứ tự.
    /// Khi đang lọc, lỗi được đặt ngay trước (hoặc sau) lỗi đang hiện ở chỗ thả.
    /// </summary>
    public void MoveBug(BugItem bug, int index)
    {
        var shown = BugsView.Cast<BugItem>().ToList();
        var from = shown.IndexOf(bug);
        if (from < 0 || _store is null) return;
        index = Math.Clamp(index, 0, shown.Count - 1);
        if (index == from) return;
        shown.RemoveAt(from);
        var old = Bugs.IndexOf(bug);
        var target = index < shown.Count ? Bugs.IndexOf(shown[index]) : Bugs.IndexOf(shown[^1]) + 1;
        if (target > old) target--;
        Bugs.Move(old, target);
        Selected = bug;
        try
        {
            _store.SaveOrder(Bugs);
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            Show($"Không lưu được thứ tự lỗi: {Services.Problem.Reason(ex)}");
        }
    }

    /// <summary>Thông báo nổi, tự tắt sau vài giây.</summary>
    public string Notice
    {
        get => _notice;
        private set
        {
            if (Set(ref _notice, value)) Raise(nameof(HasNotice));
        }
    }

    public bool HasNotice => Notice.Length > 0;
    public bool CanUndoRemove => _removed is not null || _undo is not null;

    private bool Matches(object item)
    {
        var bug = (BugItem)item;
        return (Filter.Value is null || bug.Status == Filter.Value)
            && (Contains(bug.Code, Search) || Contains(bug.Title, Search));
    }

    /// <summary>Không phân biệt hoa thường và dấu, nên gõ "tong tien" vẫn ra "Tổng tiền".</summary>
    private static bool Contains(string text, string search)
    {
        const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreWidth;
        return search.Trim() is not { Length: > 0 } key
            || CultureInfo.InvariantCulture.CompareInfo.IndexOf(PlainD(text), PlainD(key), options) >= 0;
    }

    private static string PlainD(string text) => text.Replace('đ', 'd').Replace('Đ', 'D');

    private void RefreshView()
    {
        BugsView.Refresh();
        Raise(nameof(HasNoMatch));
        Raise(nameof(CanReorderBugs));
        if (Selected is null || !BugsView.Contains(Selected)) Selected = BugsView.Cast<BugItem>().FirstOrDefault();
    }

    private void ClearFilter()
    {
        _search = "";
        _filter = Filters[0];
        Raise(nameof(Search));
        Raise(nameof(Filter));
        RefreshView();
    }

    /// <summary>Chọn một báo cáo; đang bị bộ lọc ẩn thì bỏ lọc, vì bảng không chọn được dòng không hiện.</summary>
    private void Select(BugItem bug)
    {
        if (!BugsView.Contains(bug)) ClearFilter();
        Selected = bug;
    }

    private void CountChanged()
    {
        Raise(nameof(IsEmpty));
        Raise(nameof(HasBugs));
        Raise(nameof(HasNoMatch));
        Raise(nameof(CanReorderBugs));
        Raise(nameof(CaptureFirst));
    }

    private void Duplicate()
    {
        var source = Selected!;
        // Phần chưa ghi được thì bản sao sẽ thiếu, nhất là thiếu vùng che
        if (!Flush()) return;
        try
        {
            var bug = _store!.Create(DateTimeOffset.Now, EnvironmentProbe.Capture());
            try
            {
                var copies = ShotStore.List(_store.ImagesOf(source.Id)).Select(shot => ShotStore.Copy(shot, _store.ImagesOf(bug.Id))).ToList();
                ShotStore.SaveOrder(_store.ImagesOf(bug.Id), copies);
                bug.Title = source.HasTitle ? $"{source.Title} (bản sao)" : "";
                bug.Steps = source.Steps;
                bug.Actual = source.Actual;
                bug.Expected = source.Expected;
                bug.Severity = source.Severity;
                bug.Kind = source.Kind;
                bug.Status = bug.HasTitle ? BugStatus.New : BugStatus.Draft;
                _store.Save(bug);
            }
            catch
            {
                try { _store.Discard(bug); }
                catch (Exception inner) when (IsStorageProblem(inner)) { }
                throw;
            }
            Add(bug, Bugs.Count);
            SaveOrder();
            CountChanged();
            Select(bug);
            Show($"Đã tạo {bug.Code} từ {source.Code}");
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            Show($"Không tạo được mục mới từ {source.Code}: {Services.Problem.Reason(ex)}");
        }
    }

    private void Copy()
    {
        var bug = Selected!;
        ReportShots.Editor.EndTyping(keep: true);
        try
        {
            // Báo cáo đang mở thì lấy ảnh trong bộ nhớ, đã gồm phần vừa sửa
            var shots = _reportId == bug.Id ? [.. ReportShots.Items] : ShotStore.List(_store!.ImagesOf(bug.Id));
            PutOnClipboard(ReportCopy.Build(bug, shots, out var skipped));
            var count = shots.Count - skipped;
            var text = count > 0 ? $"Đã sao chép {bug.Code} kèm {count} ảnh" : $"Đã sao chép {bug.Code}";
            if (shots.Any(s => s.IsVideo)) text += ". Video chỉ có ảnh đại diện, phải gửi file riêng";
            Show(skipped > 0 ? $"{text}. Bỏ qua {skipped} ảnh vì không đọc được ảnh hoặc vùng che" : text);
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            Show($"Không đọc được ảnh của {bug.Code} nên chưa sao chép: {Services.Problem.Reason(ex)}");
        }
        catch (ExternalException)
        {
            Show("Chưa sao chép được vì ứng dụng khác đang giữ bộ nhớ tạm, hãy thử lại");
        }
    }

    private void Remove()
    {
        var bug = Selected!;
        if (!Flush()) return;
        // Video đang phát giữ file, phải đóng trước thì mới chuyển được thư mục
        CloseReport();
        try
        {
            _store!.Remove(bug);
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            OpenReport();
            Show($"Không xoá được {bug.Code}: {Services.Problem.Reason(ex)}");
            return;
        }

        var code = bug.Code;
        Show($"Đã xoá {code}", new Removed(bug, TakeOut(bug), []));
    }

    /// <summary>Bỏ một báo cáo khỏi danh sách và chọn báo cáo bên cạnh. Trả về vị trí cũ.</summary>
    private int TakeOut(BugItem bug)
    {
        var shown = BugsView.Cast<BugItem>().ToList();
        var at = shown.IndexOf(bug);
        Selected = at + 1 < shown.Count ? shown[at + 1] : at > 0 ? shown[at - 1] : null;
        var index = Bugs.IndexOf(bug);
        bug.PropertyChanged -= OnBugChanged;
        Bugs.RemoveAt(index);
        CountChanged();
        return index;
    }

    /// <summary>True khi báo cáo nháp đã có nội dung người dùng gõ, nên phải hỏi trước khi huỷ.</summary>
    public bool HasDraftText => Selected is { } bug
        && (HasText(bug.Actual) || HasText(bug.Expected) || (HasText(bug.Steps) && bug.Steps.Trim() != "1.")
            // Nội dung có thể được lấy sẵn từ tên ảnh, ảnh về Kho media vẫn giữ tên đó
            || (bug.HasTitle && ReportShots.Items.All(s => s.Title != bug.Title)));

    private static bool HasText(string text) => !string.IsNullOrWhiteSpace(text);

    /// <summary>
    /// Bỏ một mục của báo cáo đang sửa và trả ảnh, video về Kho media, giữ các hình đã vẽ để vùng che không bị mất.
    /// Mục được chuyển sang thư mục đã xoá cùng ảnh gốc của nó, nên hoàn tác được trọn vẹn.
    /// </summary>
    public void CancelReport()
    {
        if (Selected is not { } bug) return;
        if (!Flush())
        {
            Show($"Còn nội dung chưa lưu được nên chưa huỷ {bug.Code}");
            return;
        }

        var copies = new List<Shot>();
        try
        {
            foreach (var shot in ShotStore.List(_store!.ImagesOf(bug.Id))) copies.Add(ShotStore.Copy(shot, Settings.QueuePath));
            // Video đang phát giữ file, phải đóng trước thì mới chuyển được thư mục
            CloseReport();
            _store.Remove(bug);
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            foreach (var copy in copies)
            {
                try { ShotStore.Delete(copy); }
                catch (Exception inner) when (IsStorageProblem(inner)) { }
            }
            OpenReport();
            Show($"Không huỷ được {bug.Code}: {Services.Problem.Reason(ex)}");
            return;
        }

        var text = $"Đã huỷ {bug.Code}";
        var index = TakeOut(bug);
        if (copies.Count > 0)
        {
            Go(Screen.Queue);
            Queue.Receive(copies);
            text += $", {copies.Count} {(copies.All(s => s.IsVideo) ? "video" : copies.Any(s => s.IsVideo) ? "ảnh và video" : "ảnh")} về lại Kho media";
        }
        Show(text, new Removed(bug, index, copies));
    }

    private void UndoRemove()
    {
        if (_undo is { } undo)
        {
            HideNotice();
            undo();
            return;
        }
        if (_removed is not { } removed) return;
        try
        {
            _store!.Restore(removed.Bug);
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            Show($"Không khôi phục được {removed.Bug.Code}: {Services.Problem.Reason(ex)}", removed);
            return;
        }
        HideNotice();
        // Mục lấy lại ảnh của chính nó, nên bỏ các bản đã trả về Kho media
        Queue.Release(removed.Returned);
        Add(removed.Bug, Math.Min(removed.Index, Bugs.Count));
        CountChanged();
        if (removed.Returned.Count > 0) Go(Screen.List);
        Select(removed.Bug);
    }

    private void Show(string text, Removed? removed = null, Action? undo = null)
    {
        _removed = removed;
        _undo = undo;
        Raise(nameof(CanUndoRemove));
        Notice = text;
        _noticeTimer.Stop();
        _noticeTimer.Interval = removed is null && undo is null ? NoticeTime : UndoTime;
        _noticeTimer.Start();
    }

    private void HideNotice()
    {
        _noticeTimer.Stop();
        _removed = null;
        _undo = null;
        Raise(nameof(CanUndoRemove));
        Notice = "";
    }
}