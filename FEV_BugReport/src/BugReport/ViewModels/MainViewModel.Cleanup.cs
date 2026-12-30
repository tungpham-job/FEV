using Fev.BugReport.Mvvm;
using Fev.BugReport.Services;

namespace Fev.BugReport.ViewModels;

/// <summary>Nút Dọn dẹp: xoá Kho media và file tạm trên máy cá nhân, sau khi hỏi lại.</summary>
public sealed partial class MainViewModel
{
    private RelayCommand? _cleanUpCommand;

    /// <summary>Hỏi những nhóm cần dọn (hộp Dọn dẹp); null hoặc rỗng là bấm Huỷ. Kiểm thử thay bằng trả lời sẵn.</summary>
    public Func<IReadOnlyList<CleanupGroup>, IReadOnlyList<CleanupKind>?> AskCleanup { get; set; } = _ => null;

    /// <summary>Cách xoá một file, thư mục: mặc định chuyển vào Thùng rác của Windows. Kiểm thử thay bằng xoá thẳng.</summary>
    public Action<string> RemovePath { get; set; } = LocalCleanup.Recycle;

    /// <summary>Đang lưu báo cáo, lưu video, đọc danh sách hay đang thêm file thì chưa dọn được.</summary>
    public bool CanCleanUp => !IsSaving && !IsImporting && !IsLoadingSaved;

    public RelayCommand CleanUpCommand => _cleanUpCommand ??= new RelayCommand(() => _ = CleanUpAsync(), () => CanCleanUp);

    /// <summary>
    /// Hỏi rồi dọn các nhóm đã chọn: tất cả ảnh, video trong Kho media; file tạm khi sửa; mục đã xoá và file sót của Báo cáo đang sửa.
    /// Khung sửa đang mở được đóng trước để không giữ file. Không đụng thư mục dùng chung, không đụng các mục đang có trong báo cáo.
    /// </summary>
    public async Task CleanUpAsync()
    {
        if (!CanCleanUp) return;
        if (!Flush())
        {
            Show("Còn nội dung chưa lưu được trên máy, hãy thử lại");
            return;
        }
        var groups = LocalCleanup.Plan(Settings.QueuePath, Settings.ReportPath);
        if (AskCleanup(groups) is not { Count: > 0 } kinds) return;
        var chosen = groups.Where(g => kinds.Contains(g.Kind) && g.Paths.Count > 0).ToList();
        if (chosen.Count == 0)
        {
            Show("Không có gì để dọn");
            return;
        }

        // Đóng khung sửa video, khung vẽ chú thích để không giữ file; bỏ hoàn tác đang chờ (file của nó sắp bị dọn)
        var keep = Queue.Selected;
        Queue.CommitRemoval();
        Queue.Selected = null;
        ReportShots.Video?.CloseFrame();
        Show("Đang dọn dẹp…");
        IsImporting = true;
        (long Bytes, int Failed) result;
        try
        {
            var remove = RemovePath;
            result = ((long, int))(await RunInBackground(() => LocalCleanup.Run(chosen, remove)))!;
        }
        finally
        {
            IsImporting = false;
        }

        if (kinds.Contains(CleanupKind.Queue)) OpenQueue();
        else Queue.Selected = keep is not null && Queue.Items.Contains(keep) ? keep : Queue.Items.FirstOrDefault();
        var what = new List<string>();
        var queue = chosen.FirstOrDefault(g => g.Kind == CleanupKind.Queue);
        if (queue is not null) what.Add(queue.Detail.Split(" (")[0] + " trong Kho media");
        if (chosen.Any(g => g.Kind != CleanupKind.Queue)) what.Add("file tạm");
        var text = $"Đã dọn {LocalCleanup.SizeText(result.Bytes)}: {string.Join(", ", what)}. Đã chuyển vào Thùng rác";
        if (result.Failed > 0) text += $". Có {result.Failed} mục đang được dùng nên chưa xoá được";
        Show(text);
    }
}
