using System.IO;
using Fev.BugReport.Models;
using Fev.BugReport.Mvvm;
using Fev.BugReport.Services;

namespace Fev.BugReport.ViewModels;

/// <summary>Hộp thoại xuất Excel cho một báo cáo đã lưu. Các mục được đọc mới từ thư mục dùng chung.</summary>
public sealed class ExportViewModel : ObservableObject
{
    private readonly BugStore _store;
    private readonly SavedReport _info;
    private readonly CancellationTokenSource _cancel = new();
    private string _status = "";
    private bool _isRunning;
    private bool _isDone;

    /// <param name="folder">Thư mục của báo cáo trên thư mục dùng chung.</param>
    /// <param name="path">Nơi lưu file Excel người dùng đã chọn.</param>
    private readonly ReportTracking _tracking;

    public ExportViewModel(SavedReport info, string folder, string path)
    {
        _info = info;
        _store = new BugStore(folder, readOnly: true);
        _tracking = SharedReports.ReadTracking(folder);
        FilePath = path;
        var all = _store.LoadAll(out var broken);
        BugItem.Number(all);
        Items = all;

        var note = new List<string> { Items.Count == 0 ? "Báo cáo này không có mục nào để xuất" : $"Sẽ xuất \"{info.Title}\" ({Items.Count} mục) vào {FilePath}" };
        if (broken.Count > 0) note.Add($"Không đọc được {string.Join(", ", broken)} nên không xuất");
        if (Items.Count > 0) note.Add("Vùng che được ghép cứng vào ảnh, không khôi phục được từ file Excel");
        Note = string.Join("\n", note);
    }

    public IReadOnlyList<BugItem> Items { get; }
    public string FilePath { get; }
    public string Note { get; }
    public string Status { get => _status; private set => Set(ref _status, value); }
    public bool IsRunning { get => _isRunning; private set { if (Set(ref _isRunning, value)) Raise(nameof(CanExport)); } }
    public bool IsDone { get => _isDone; private set { if (Set(ref _isDone, value)) Raise(nameof(CanExport)); } }
    public bool CanExport => Items.Count > 0 && !IsRunning && !IsDone;

    public void Cancel() => _cancel.Cancel();

    public async Task ExportAsync()
    {
        if (!CanExport) return;
        IsRunning = true;
        Status = "Đang tạo file";
        var progress = new Progress<int>(done => { if (IsRunning) Status = $"Đang tạo file: {done}/{Items.Count} mục"; });
        try
        {
            var skipped = await RunSta(() => ExcelExport.Write(FilePath, _info, Items, b => ShotStore.List(_store.ImagesOf(b.Id)),
                ((IProgress<int>)progress).Report, _cancel.Token, _tracking));
            IsRunning = false;
            IsDone = true;
            Status = skipped == 0 ? $"Đã xuất {Items.Count} mục vào {Path.GetFileName(FilePath)}" : $"Đã xuất {Items.Count} mục. Bỏ qua {skipped} ảnh vì không đọc được ảnh hoặc vùng che";
        }
        catch (OperationCanceledException)
        {
            IsRunning = false;
            Status = "Đã dừng, file cũ giữ nguyên";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            IsRunning = false;
            // 32 là mã Windows cho file đang được chương trình khác mở
            Status = (ex.HResult & 0xFFFF) == 32
                ? $"{Path.GetFileName(FilePath)} đang mở ở chương trình khác. Đóng file rồi xuất lại"
                : $"Không xuất được: {Services.Problem.Reason(ex)}";
        }
    }

    /// <summary>Vẽ ảnh bằng WPF cần luồng STA riêng để không làm đứng cửa sổ.</summary>
    private static Task<T> RunSta<T>(Func<T> work)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { result.SetResult(work()); }
            catch (Exception ex) { result.SetException(ex); }
            finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task;
    }
}