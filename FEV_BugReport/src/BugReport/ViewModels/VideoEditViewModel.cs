using System.IO;
using System.Runtime.InteropServices;
using Fev.BugReport.Capture;
using Fev.BugReport.Models;
using Fev.BugReport.Mvvm;
using Fev.BugReport.Video;

namespace Fev.BugReport.ViewModels;

/// <summary>
/// Một đoạn trên hàng Video của dòng thời gian: vị trí bắt đầu và độ dài tính trên video đã sửa.
/// Source cho biết đoạn lấy từ video nào (tô màu theo nguồn); Seam là đoạn bắt đầu ở chỗ nối giữa hai video khác nhau.
/// </summary>
public sealed record TimelinePiece(int Index, TimeSpan Start, TimeSpan Length, string Label, string Source = "", bool Seam = false);

/// <summary>
/// Sửa một video ngay trong khung video: tách, xoá đoạn, kéo đổi thứ tự, hoàn tác, lưu.
/// Phần sửa chưa lưu được ghi tự động thành bản nháp; bấm Lưu video mới dựng ra video mới (giữ bản gốc).
/// </summary>
public sealed partial class VideoEditViewModel : ObservableObject
{
    private const int MaxHistory = 50;
    private readonly List<VideoEdit> _history = [];
    private readonly List<VideoEdit> _redo = [];
    private VideoEdit _edit;
    private TimeSpan _position;
    private int _selectedIndex = -1;
    private bool _isDirty;
    private bool _deleteSources;
    private bool _isSaving;
    private double _progress;
    private CancellationTokenSource? _cancel;

    public VideoEditViewModel(Shot shot)
    {
        Shot = shot;
        (_edit, _isDirty) = VideoEditor.LoadWorking(shot.VideoPath);
        SplitCommand = new RelayCommand(Split, () => CanEdit && CanSplit);
        DeleteCommand = new RelayCommand(DeleteSelected, () => CanEdit && (SelectedNote is not null || (SelectedIndex >= 0 && Edit.Pieces.Count > 1)));
        InitNotes();
        UndoCommand = new RelayCommand(Undo, () => CanEdit && _history.Count > 0);
        RedoCommand = new RelayCommand(Redo, () => CanEdit && _redo.Count > 0);
        SaveCommand = new RelayCommand(() => _ = SaveAsync(), () => CanEdit);
        SaveManyCommand = new RelayCommand(() => _ = SaveManyAsync(), () => CanEdit && Edit.Pieces.Count > 1);
        CancelSaveCommand = new RelayCommand(() => _cancel?.Cancel(), () => IsSaving);
    }

    public Shot Shot { get; }

    /// <summary>Đặt các video mới (Lưu thành nhiều video) vào danh sách ngay sau video đang sửa. Danh sách ảnh gán khi tạo.</summary>
    public Action<IReadOnlyList<RecordedVideo>>? AddVideos { get; set; }

    /// <summary>Chạy việc dựng video ở luồng nền để cửa sổ không đứng; kiểm thử thay bằng chạy ngay.</summary>
    /// <summary>Dựng video có vẽ chú thích (WPF) nên chạy trên một luồng STA riêng.</summary>
    public Func<Func<object?>, Task<object?>> RunInBackground { get; set; } = RunOnSta;

    private static Task<object?> RunOnSta(Func<object?> work)
    {
        var done = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { done.SetResult(work()); }
            catch (Exception ex) { done.SetException(ex); }
        }) { IsBackground = true, Name = "Dựng video" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    /// <summary>Báo kết quả (đã lưu, lỗi), hiện bằng thông báo nổi.</summary>
    public event Action<string>? Told;

    /// <summary>Đã lưu video ghép và người dùng chọn xoá các video gốc: tên file ảnh của các video gốc.</summary>
    public event Action<IReadOnlyList<string>>? SourcesDone;

    public RelayCommand SplitCommand { get; }
    public RelayCommand DeleteCommand { get; }
    public RelayCommand UndoCommand { get; }
    public RelayCommand RedoCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand SaveManyCommand { get; }
    public RelayCommand CancelSaveCommand { get; }

    public VideoEdit Edit => _edit;
    public TimeSpan Length => Edit.Length;

    public IReadOnlyList<TimelinePiece> Pieces
    {
        get
        {
            var list = new List<TimelinePiece>();
            var start = TimeSpan.Zero;
            for (var i = 0; i < Edit.Pieces.Count; i++)
            {
                var piece = Edit.Pieces[i];
                // Độ dài làm tròn tới giây (đoạn 0,99 giây vẫn ghi 0:01). Video ghép ghi tên video gốc của đoạn
                var name = piece.Name.Length > 0 ? piece.Name : $"Đoạn {i + 1}";
                var seam = i > 0 && Edit.Pieces[i - 1].Source != piece.Source;
                list.Add(new TimelinePiece(i, start, piece.Length, $"{name} · {Clock(TimeSpan.FromSeconds(Math.Round(piece.Length.TotalSeconds)))}", piece.Source, seam));
                start += piece.Length;
            }
            return list;
        }
    }

    /// <summary>Vị trí đang xem, tính trên video đã sửa.</summary>
    public TimeSpan Position
    {
        get => _position;
        set
        {
            var clamped = value < TimeSpan.Zero ? TimeSpan.Zero : value > Length ? Length : value;
            if (!Set(ref _position, clamped)) return;
            Raise(nameof(SplitLabel));
            Raise(nameof(TimeText));
            Requery();
        }
    }

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if (!Set(ref _selectedIndex, value >= 0 && value < Edit.Pieces.Count ? value : -1)) return;
            Requery();
        }
    }

    /// <summary>Có chỗ sửa chưa lưu thành video.</summary>
    public bool IsDirty
    {
        get => _isDirty;
        private set
        {
            if (!Set(ref _isDirty, value)) return;
            Raise(nameof(Note));
            Shot.DraftChanged();
        }
    }

    /// <summary>Video ghép (có đoạn lấy từ video khác).</summary>
    public bool IsJoin => Edit.IsJoin;

    /// <summary>Video ghép chưa từng lưu: file MP4 chưa phải video ghép thật.</summary>
    public bool IsUnsavedJoin => VideoEditor.IsUnsavedJoin(Shot.VideoPath);

    /// <summary>Ô "Xoá các video gốc sau khi lưu" của video ghép; mặc định tắt.</summary>
    public bool DeleteSourcesAfterSave { get => _deleteSources; set => Set(ref _deleteSources, value); }

    /// <summary>Thời điểm bắt đầu các chỗ nối giữa hai video khác nhau, và tên hai video ở hai bên.</summary>
    public IReadOnlyList<(TimeSpan At, string From, string To)> Seams =>
        [.. Pieces.Where(p => p.Seam).Select(p => (p.Start, Edit.Pieces[p.Index - 1].Name, Edit.Pieces[p.Index].Name))];

    public bool IsSaving
    {
        get => _isSaving;
        private set
        {
            if (!Set(ref _isSaving, value)) return;
            Raise(nameof(CanEdit));
            Requery();
        }
    }

    public double Progress { get => _progress; private set { if (Set(ref _progress, value)) Raise(nameof(ProgressText)); } }
    public string ProgressText => $"Đang lưu video… {Progress:0%}";
    public bool CanEdit => !IsSaving;

    public string SplitLabel => $"Tách tại {Clock(Position)}";
    public string TimeText => $"{Clock(Position)} / {Clock(Length)}";

    public string Note => IsUnsavedJoin
        ? "Video ghép chưa lưu: bấm Lưu video để tạo file MP4. Các video gốc vẫn giữ nguyên"
        : IsDirty
        ? "Đã sửa, chưa lưu. Bấm Lưu video để ghi ra video mới; video gốc vẫn được giữ"
        : "Video không che được, hãy xem lại trước khi gửi để không lộ thông tin nhạy cảm";

    private bool CanSplit
    {
        get
        {
            var (index, inside) = Locate(Position);
            return index >= 0 && inside >= VideoEdit.MinimumPiece && Edit.Pieces[index].Length - inside >= VideoEdit.MinimumPiece;
        }
    }

    /// <summary>Đoạn chứa thời điểm <paramref name="time"/> (tính trên video đã sửa) và khoảng cách từ đầu đoạn.</summary>
    public (int Index, TimeSpan Inside) Locate(TimeSpan time)
    {
        var start = TimeSpan.Zero;
        for (var i = 0; i < Edit.Pieces.Count; i++)
        {
            var length = Edit.Pieces[i].Length;
            if (time < start + length || i == Edit.Pieces.Count - 1) return (i, time - start);
            start += length;
        }
        return (-1, TimeSpan.Zero);
    }

    /// <summary>File và vị trí trong file cần phát tại thời điểm <paramref name="time"/>, kèm thời điểm hết đoạn đó trong file.</summary>
    public (string Path, TimeSpan At, TimeSpan End, TimeSpan PieceStart) SourceAt(TimeSpan time)
    {
        var (index, inside) = Locate(time);
        var piece = Edit.Pieces[Math.Max(0, index)];
        var start = Pieces[Math.Max(0, index)].Start;
        return (VideoEditor.SourceOf(Shot.VideoPath, piece.Source), piece.Start + inside, piece.End, start);
    }

    public void Split()
    {
        if (!CanSplit) return;
        var (index, _) = Locate(Position);
        Change(Edit.Split(Position));
        SelectedIndex = index + 1;
    }

    public void DeleteSelected()
    {
        if (SelectedNote is { } note)
        {
            DeleteNote(note.Id);
            return;
        }
        if (SelectedIndex < 0 || Edit.Pieces.Count < 2) return;
        Change(Edit.Remove(SelectedIndex));
        SelectedIndex = -1;
    }

    /// <summary>Kéo đoạn tới vị trí mới.</summary>
    public void Move(int from, int to)
    {
        if (from < 0 || from >= Edit.Pieces.Count) return;
        to = Math.Clamp(to, 0, Edit.Pieces.Count - 1);
        if (from == to) return;
        Change(Edit.Move(from, to));
        SelectedIndex = to;
    }

    public void Undo()
    {
        if (_history.Count == 0) return;
        _redo.Add(Edit);
        Replace(_history[^1]);
        _history.RemoveAt(_history.Count - 1);
    }

    public void Redo()
    {
        if (_redo.Count == 0) return;
        _history.Add(Edit);
        Replace(_redo[^1]);
        _redo.RemoveAt(_redo.Count - 1);
    }

    /// <summary>Dựng video theo phần sửa và thay video đang dùng; video gốc được giữ. Trả về false khi lỗi hoặc bấm Dừng.</summary>
    public async Task<bool> SaveAsync()
    {
        if (IsSaving) return false;
        var edit = Edit;
        var path = Shot.VideoPath;
        var (cancel, report) = BeginSave();
        try
        {
            var result = (RenderedVideo)(await RunInBackground(() => VideoEditor.Save(path, edit, report, cancel.Token)))!;
            Shot.VideoSaved(result.FirstFrame, result.Length);
            var join = edit.IsJoin;
            IsDirty = false;
            Raise(nameof(Note));
            var length = Clock(TimeSpan.FromSeconds(Math.Round(result.Length.TotalSeconds)));
            if (join && DeleteSourcesAfterSave && edit.From is { Count: > 0 } from)
            {
                SourcesDone?.Invoke(from);
                Told?.Invoke($"Đã lưu video ghép ({length})");
            }
            else Told?.Invoke(join
                ? $"Đã lưu video ghép ({length}). Các video gốc vẫn giữ nguyên"
                : $"Đã lưu video ({length}). Video gốc vẫn được giữ, mở lại sửa tiếp được");
            return true;
        }
        catch (OperationCanceledException)
        {
            Told?.Invoke("Đã dừng lưu video, video cũ còn nguyên");
        }
        catch (Exception ex) when (IsVideoProblem(ex))
        {
            Told?.Invoke($"Không lưu được video: {ex.Message}");
        }
        finally
        {
            EndSave(cancel);
        }
        return false;
    }

    /// <summary>Lưu mỗi đoạn trên hàng Video thành một video riêng, đặt ngay sau video đang sửa. Video đang sửa giữ nguyên.</summary>
    public async Task<bool> SaveManyAsync()
    {
        if (IsSaving || Edit.Pieces.Count < 2) return false;
        var pieces = Edit.Pieces.Select(p => new RenderPiece(VideoEditor.SourceOf(Shot.VideoPath, p.Source), p.Start, p.End)).ToList();
        var (cancel, report) = BeginSave();
        var made = new List<RecordedVideo>();
        try
        {
            Directory.CreateDirectory(ScreenRecorder.TempFolder);
            for (var i = 0; i < pieces.Count; i++)
            {
                var at = i;
                var output = Path.Combine(ScreenRecorder.TempFolder, Guid.NewGuid().ToString("N") + ".mp4");
                var result = (RenderedVideo)(await RunInBackground(() => VideoRenderer.Render([pieces[at]], output,
                    p => report((at + p) / pieces.Count), cancel.Token)))!;
                made.Add(new RecordedVideo(output, result.FirstFrame, result.Length));
            }
            AddVideos?.Invoke(made);
            Told?.Invoke($"Đã lưu {made.Count} video riêng, đặt ngay sau video này");
            return true;
        }
        catch (OperationCanceledException)
        {
            Told?.Invoke("Đã dừng, chưa thêm video nào");
        }
        catch (Exception ex) when (IsVideoProblem(ex))
        {
            Told?.Invoke($"Không lưu được video: {ex.Message}");
        }
        finally
        {
            foreach (var video in made) TryDelete(video.Path);
            EndSave(cancel);
        }
        return false;
    }

    private (CancellationTokenSource Cancel, Action<double> Report) BeginSave()
    {
        var cancel = _cancel = new CancellationTokenSource();
        Progress = 0;
        IsSaving = true;
        var context = SynchronizationContext.Current;
        void Report(double value)
        {
            if (context is null) Progress = value;
            else context.Post(_ => Progress = Math.Max(Progress, value), null);
        }
        return (cancel, Report);
    }

    private void EndSave(CancellationTokenSource cancel)
    {
        IsSaving = false;
        cancel.Dispose();
        if (_cancel == cancel) _cancel = null;
    }

    private void Change(VideoEdit next)
    {
        _history.Add(Edit);
        if (_history.Count > MaxHistory) _history.RemoveAt(0);
        _redo.Clear();
        Replace(next);
    }

    private void Replace(VideoEdit next)
    {
        var notesChanged = !ReferenceEquals(_edit.Notes, next.Notes);
        _edit = next;
        IsDirty = true;
        try
        {
            VideoEditor.SaveDraft(Shot.VideoPath, next);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Told?.Invoke($"Chưa ghi được bản nháp phần sửa video: {ex.Message}");
        }
        if (SelectedIndex >= next.Pieces.Count) SelectedIndex = -1;
        if (Position > Length) Position = Length;
        Raise(nameof(Edit));
        Raise(nameof(Pieces));
        Raise(nameof(IsJoin));
        Raise(nameof(Length));
        Raise(nameof(TimeText));
        NotesReplaced(notesChanged);
        Requery();
    }

    private static void Requery() => System.Windows.Input.CommandManager.InvalidateRequerySuggested();

    private static bool IsVideoProblem(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or COMException or InvalidOperationException or ArgumentException;

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Giờ dạng m:ss. Cộng thêm 0,05 giây trước khi bỏ phần lẻ, vì độ dài video thường hụt vài phần vạn giây (7,9999 giây vẫn là 0:08).</summary>
    public static string Clock(TimeSpan time)
    {
        var seconds = (int)Math.Floor(Math.Max(0, time.TotalSeconds) + 0.05);
        return $"{seconds / 60}:{seconds % 60:00}";
    }
}
