using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Fev.BugReport.Capture;
using Fev.BugReport.Editing;
using Fev.BugReport.Models;
using Fev.BugReport.Mvvm;
using Fev.BugReport.Services;

namespace Fev.BugReport.ViewModels;

/// <summary>Dãy ảnh của Kho media hoặc của một mục trong báo cáo, kèm ảnh đang mở để sửa.</summary>
public sealed class ShotListViewModel : ObservableObject
{
    private static readonly TimeSpan UndoTime = TimeSpan.FromSeconds(8);

    private readonly AutoSaver<Shot> _saver;
    private readonly DispatcherTimer _undoTimer = new() { Interval = UndoTime };
    private string _folder = "";
    private Shot? _selected;
    private (Shot Shot, int Index)? _removed;

    public ShotListViewModel(bool isQueue, AutoSaver<Shot> saver)
    {
        IsQueue = isQueue;
        _saver = saver;
        RemoveCommand = new RelayCommand<Shot>(Remove);
        SaveImageCommand = new RelayCommand(SaveImage, CanExport);
        CopyImageCommand = new RelayCommand(CopyImage, CanExport);
        UndoRemoveCommand = new RelayCommand(UndoRemove);
        _undoTimer.Tick += (_, _) => CommitRemoval();
        Editor.PreviousNumber = LastNumberBefore;
    }

    public event Action<string>? Problem;

    /// <summary>Báo kết quả lưu hoặc sao chép ảnh, hiện bằng thông báo nổi.</summary>
    public event Action<string>? Told;

    public bool IsQueue { get; }
    public ObservableCollection<Shot> Items { get; } = [];
    public ShotEditorModel Editor { get; } = new();
    public RelayCommand<Shot> RemoveCommand { get; }
    public RelayCommand UndoRemoveCommand { get; }

    /// <summary>Lưu ảnh đang mở thành JPG, đã cắt và đã che; hỏi nơi lưu mỗi lần, mặc định Desktop.</summary>
    public RelayCommand SaveImageCommand { get; }

    /// <summary>Chép ảnh đang mở vào bộ nhớ tạm để dán vào chat, Word, Excel.</summary>
    public RelayCommand CopyImageCommand { get; }

    /// <summary>Hỏi nơi lưu với tên gợi ý; trả về đường dẫn đã chọn, null khi bấm Huỷ. Kiểm thử thay bằng thư mục tạm.</summary>
    public Func<string, string?> AskSavePath { get; set; } = AskJpegPath;

    private static string? AskJpegPath(string fileName)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Lưu ảnh",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            FileName = fileName,
            DefaultExt = ".jpg",
            Filter = "Ảnh JPG (*.jpg)|*.jpg",
            AddExtension = true,
            OverwritePrompt = true,
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public Func<DateTime> Clock { get; set; } = () => DateTime.Now;

    public Action<System.Windows.DataObject> PutOnClipboard { get; set; } = data => System.Windows.Clipboard.SetDataObject(data, copy: true);

    public string EmptyText => IsQueue
        ? "Kho media trống. Bấm Chụp màn hình, Quay video hoặc phím tắt, ảnh và video sẽ tự vào đây"
        : "Mục này chưa có ảnh. Chụp màn hình rồi bấm Thêm vào mục đã có trong Kho media";

    public bool IsEmpty => Items.Count == 0;
    public bool HasItems => Items.Count > 0;
    public bool CanReorder => Items.Count > 1;
    public bool HasRemoved => _removed is not null;
    public string RemovedText => $"Đã xoá {(_removed?.Shot.IsVideo == true ? "video" : "ảnh")} khỏi {(IsQueue ? "Kho media" : "mục")}";

    public string Note
    {
        get
        {
            if (!IsQueue) return "";
            var ticked = Items.Count(s => s.IsTicked);
            return ticked > 0 ? $"Đã chọn {ticked}/{Items.Count}" : $"Chọn tất cả ({Items.Count})";
        }
    }

    /// <summary>
    /// Ô Chọn tất cả của Kho media: true khi đã chọn hết, false khi chưa chọn ảnh nào, null khi chọn một phần.
    /// Bấm khi đã chọn hết thì bỏ chọn hết, còn lại thì chọn hết.
    /// </summary>
    public bool? AllTicked
    {
        get
        {
            var ticked = Items.Count(s => s.IsTicked);
            return ticked == 0 ? false : ticked == Items.Count ? true : null;
        }
        set
        {
            // Ô gửi false khi bấm lúc đang chọn một phần; theo mockup lúc đó là chọn hết
            var tick = value == true || (value == false && AllTicked is null);
            foreach (var shot in Items) shot.IsTicked = tick;
        }
    }

    /// <summary>Các ảnh đã đánh dấu, hoặc ảnh đang mở nếu chưa đánh dấu ảnh nào.</summary>
    public IReadOnlyList<Shot> Picked
    {
        get
        {
            var ticked = Items.Where(s => s.IsTicked).ToList();
            return ticked.Count > 0 ? ticked : Selected is null ? [] : [Selected];
        }
    }

    public string WriteLabel => Picked.Count > 1 ? $"Viết báo cáo ({Picked.Count})" : "Viết báo cáo";

    public Shot? Selected
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value)) return;
            // Video không vẽ hay che được, nên không mở trong phần sửa ảnh
            Editor.Open(value, value is { IsVideo: false } ? value.LoadFull() : null);
            Raise(nameof(IsVideo));
            Raise(nameof(HasSelected));
            Raise(nameof(IsBroken));
            // Ảnh có thể vào bằng phím tắt toàn hệ thống, khi chưa có chuột hay phím nào để WPF tự hỏi lại nút Lưu, Sao chép
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool HasSelected => Selected is not null;
    public bool IsVideo => Selected is { IsVideo: true };
    public bool IsBroken => Selected is { IsVideo: false } && Editor.Image is null;

    public void Open(string folder)
    {
        CommitRemoval();
        _folder = folder;
        Selected = null;
        foreach (var shot in Items) shot.PropertyChanged -= OnShotChanged;
        Items.Clear();
        CountChanged();
        foreach (var shot in ShotStore.List(folder)) Insert(Items.Count, shot);
        Selected = Items.FirstOrDefault();
        CountChanged();

        var unreadable = Items.Count(s => s.EditUnreadable);
        if (unreadable > 0) Problem?.Invoke($"Không đọc được phần sửa của {unreadable} ảnh. Hãy kiểm tra lại vùng che trước khi gửi");
    }

    public Shot Add(BitmapSource image, RecordedVideo? video = null)
    {
        var shot = ShotStore.Add(_folder, image, DateTime.Now, video);
        Insert(Items.Count, shot);
        Selected = shot;
        CountChanged();
        return shot;
    }

    /// <summary>Bỏ ảnh khỏi danh sách; file chỉ bị xoá khi hết thời gian hoàn tác.</summary>
    public void Remove(Shot shot)
    {
        var index = Items.IndexOf(shot);
        if (index < 0) return;
        CommitRemoval();
        TakeOut(shot);
        _removed = (shot, index);
        _undoTimer.Start();
        Raise(nameof(RemovedText));
        Raise(nameof(HasRemoved));
    }

    public void UndoRemove()
    {
        if (_removed is not { } removed) return;
        _undoTimer.Stop();
        _removed = null;
        Insert(Math.Min(removed.Index, Items.Count), removed.Shot);
        Selected = removed.Shot;
        CountChanged();
        Raise(nameof(HasRemoved));
    }

    public void CommitRemoval()
    {
        if (_removed is not { } removed) return;
        _undoTimer.Stop();
        _removed = null;
        Raise(nameof(HasRemoved));
        Erase(removed.Shot);
    }

    /// <summary>Nhận các ảnh vừa được chép vào thư mục này, đặt xuống cuối rồi mở ảnh đầu tiên.</summary>
    public void Receive(IReadOnlyList<Shot> shots)
    {
        foreach (var shot in shots) Insert(Items.Count, shot);
        CountChanged();
        SaveOrder();
        Selected = shots[0];
    }

    /// <summary>Đưa ảnh tới vị trí mới rồi lưu thứ tự. Ảnh chưa đặt tên được đánh số lại theo vị trí.</summary>
    public void Move(Shot shot, int index)
    {
        var from = Items.IndexOf(shot);
        index = Math.Clamp(index, 0, Items.Count - 1);
        if (from < 0 || from == index) return;
        Items.Move(from, index);
        CountChanged();
        Selected = shot;
        SaveOrder();
    }

    /// <summary>Số cuối của ảnh gần nhất phía trước có số, để ảnh đang mở nối tiếp. Null khi không có.</summary>
    private int? LastNumberBefore()
    {
        var at = Selected is null ? -1 : Items.IndexOf(Selected);
        for (var i = at - 1; i >= 0; i--)
        {
            var state = Items[i].State;
            var count = state.Marks.Count(m => m.Kind == MarkKind.Number);
            if (count > 0) return state.NumberStart + count - 1;
        }
        return null;
    }

    private bool CanExport() => Selected is { IsVideo: false } && Editor.Image is not null;

    /// <summary>Ảnh đang mở sau khi ghép phần sửa đã chốt; chữ đang gõ dở được chốt trước.</summary>
    private BitmapSource? Flattened()
    {
        if (!CanExport()) return null;
        Editor.EndTyping(keep: true);
        Editor.EndPreview(keep: true);
        return ShotPainter.Flatten(Editor.Image!, Selected!.State);
    }

    private void SaveImage()
    {
        if (Flattened() is not { } image) return;
        if (AskSavePath(ShotExport.FileName(Selected!.Name, Clock())) is not { } path) return;
        try
        {
            ShotExport.SaveJpeg(image, path);
            Told?.Invoke($"Đã lưu ảnh: {Path.GetFileName(path)}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            Told?.Invoke($"Không lưu được ảnh: {ex.Message}");
        }
    }

    private void CopyImage()
    {
        if (Flattened() is not { } image) return;
        try
        {
            PutOnClipboard(ShotExport.ClipboardData(image));
            Told?.Invoke("Đã sao chép ảnh, có thể dán vào chat, Word hoặc Excel");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            Told?.Invoke("Chưa sao chép được vì ứng dụng khác đang giữ bộ nhớ tạm, hãy thử lại");
        }
    }

    private void SaveOrder()
    {
        var order = Items.ToList();
        // Ảnh đang chờ hoàn tác xoá vẫn còn trên đĩa, giữ chỗ của nó để hoàn tác xong mở lại vẫn đúng
        if (_removed is { } removed) order.Insert(Math.Min(removed.Index, order.Count), removed.Shot);
        try
        {
            ShotStore.SaveOrder(_folder, order);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Problem?.Invoke($"Không lưu được thứ tự ảnh: {ex.Message}");
        }
    }

    /// <summary>Bỏ hẳn các ảnh đã chép sang nơi khác.</summary>
    public void Release(IEnumerable<Shot> shots)
    {
        foreach (var shot in shots)
        {
            TakeOut(shot);
            Erase(shot);
        }
    }

    private void Erase(Shot shot)
    {
        _saver.Forget(shot);
        try
        {
            ShotStore.Delete(shot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Problem?.Invoke($"Không xoá được file ảnh {Path.GetFileName(shot.Path)}: {ex.Message}");
        }
    }

    private void TakeOut(Shot shot)
    {
        var index = Items.IndexOf(shot);
        if (index < 0) return;
        if (shot == Selected) Selected = Items.Count == 1 ? null : Items[index == Items.Count - 1 ? index - 1 : index + 1];
        shot.IsTicked = false;
        shot.PropertyChanged -= OnShotChanged;
        Items.RemoveAt(index);
        CountChanged();
    }

    private void Insert(int index, Shot shot)
    {
        shot.PropertyChanged += OnShotChanged;
        Items.Insert(index, shot);
    }

    private void CountChanged()
    {
        for (var i = 0; i < Items.Count; i++) Items[i].Number = i + 1;
        Raise(nameof(IsEmpty));
        Raise(nameof(HasItems));
        Raise(nameof(CanReorder));
        TicksChanged();
    }

    private void TicksChanged()
    {
        Raise(nameof(Note));
        Raise(nameof(AllTicked));
        Raise(nameof(WriteLabel));
    }

    private void OnShotChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Shot.State) or nameof(Shot.Title)) _saver.Touch((Shot)sender!);
        else if (e.PropertyName == nameof(Shot.IsTicked)) TicksChanged();
    }
}
