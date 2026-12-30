using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fev.BugReport.Editing;
using Fev.BugReport.Models;
using Fev.BugReport.Video;

namespace Fev.BugReport.ViewModels;

/// <summary>Một chú thích trên dòng thời gian: hàng, từ A đến B, và nhãn ngắn.</summary>
public sealed record TimelineNote(string Id, NoteLane Lane, TimeSpan Start, TimeSpan End, string Label);

/// <summary>
/// Chú thích từ A đến B. Khi video đang dừng, khung hình tại vạch đỏ được mở như một ảnh tạm trong bộ vẽ của phần sửa ảnh
/// (FrameEditor), chỉ gồm các chú thích đang hiện ở thời điểm đó. Vẽ thêm hình nào thì thêm chú thích (mặc định 5 giây từ vạch đỏ);
/// sửa, xoá hình nào thì sửa, xoá chú thích tương ứng.
/// </summary>
public sealed partial class VideoEditViewModel
{
    /// <summary>Chú thích mới hiện trong bao lâu.</summary>
    public static readonly TimeSpan DefaultNoteLength = TimeSpan.FromSeconds(5);

    private string _frameFolder = "";
    private Shot? _frame;
    private TimeSpan _frameTime;
    // Chú thích đang có trên ảnh tạm, cùng thứ tự với hình vẽ, và hình vẽ lần trước để so khi bộ vẽ đổi
    private List<(string Id, Mark Mark)> _frameNotes = [];
    private bool _syncing;
    private string? _selectedNoteId;
    private (int Width, int Height)? _canvas;

    /// <summary>Cỡ khung video lưu ra (lớn nhất trong các video nguồn, theo góc xoay); (0, 0) khi không đọc được video.</summary>
    public (int Width, int Height) FrameSize
    {
        get
        {
            try { var (w, h) = _canvas ??= VideoRenderer.CanvasSize(RenderPieces().Select(p => p.Path)); return w > 0 ? Turn.Size(w, h, Edit.Rotation) : (0, 0); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { return (0, 0); }
        }
    }

    /// <summary>Bộ vẽ cho khung hình đang dừng (dùng chung với phần sửa ảnh).</summary>
    public ShotEditorModel FrameEditor { get; } = new();

    /// <summary>Đang mở khung hình để vẽ chú thích (video đang dừng).</summary>
    public bool IsFrameOpen => _frame is not null;

    public IReadOnlyList<TimelineNote> NoteBars => [.. Edit.AllNotes.Select(n => new TimelineNote(n.Id, n.Lane, n.Start, n.End, LabelOf(n)))];

    public TimelineNote? SelectedNote => _selectedNoteId is null ? null : NoteBars.FirstOrDefault(n => n.Id == _selectedNoteId);

    public string? SelectedNoteId
    {
        get => _selectedNoteId;
        set
        {
            if (_selectedNoteId == value) return;
            var next = value is not null && Edit.AllNotes.Any(n => n.Id == value) ? value : null;
            if (_selectedNoteId == next) return;
            _selectedNoteId = next;
            if (_selectedNoteId is not null) SelectedIndex = -1;
            // Hình trên khung hình đi theo thanh đang chọn (trừ khi chính bộ vẽ vừa chọn)
            if (!_pickingFromEditor) ShowSelectionOnFrame();
            Raise(nameof(SelectedNoteId));
            Raise(nameof(SelectedNote));
            Raise(nameof(NoteFromText));
            Raise(nameof(NoteToText));
            Raise(nameof(NoteFadeText));
            Raise(nameof(DeleteTip));
            Requery();
        }
    }

    /// <summary>Chú thích của nút Xoá (tên nút luôn là "Xoá"): nói rõ đang xoá chú thích hay đoạn video.</summary>
    public string DeleteTip => SelectedNote is not null
        ? $"Xoá chú thích đang chọn ({SelectedNote.Label}) trên dòng thời gian"
        : "Xoá đoạn video đang chọn (viền vàng) trên dòng thời gian";

    /// <summary>Ô "Từ" của chú thích đang chọn (m:ss hoặc m:ss.f); gõ giờ mới để đổi.</summary>
    public string NoteFromText
    {
        get => SelectedNote is { } note ? Exact(note.Start) : "";
        set { if (SelectedNote is { } note && ParseTime(value) is { } time) SetNoteRange(note.Id, time, note.End); }
    }

    public string NoteToText
    {
        get => SelectedNote is { } note ? Exact(note.End) : "";
        set { if (SelectedNote is { } note && ParseTime(value) is { } time) SetNoteRange(note.Id, note.Start, time); }
    }

    /// <summary>Các lựa chọn thời gian hiệu ứng, hiện kiểu "0,3 giây".</summary>
    public static IReadOnlyList<string> FadeTexts { get; } = [.. VideoNote.FadeChoices.Select(FadeText)];

    private static string FadeText(double seconds) => seconds.ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")) + " giây";

    /// <summary>Ô "Hiệu ứng" của chú thích đang chọn: thời gian hiện dần, mờ dần; đổi thì có Hoàn tác.</summary>
    public string NoteFadeText
    {
        get => SelectedNote is { } selected && Edit.AllNotes.FirstOrDefault(n => n.Id == selected.Id) is { } note ? FadeText(note.FadeSeconds) : "";
        set
        {
            var index = FadeTexts.ToList().IndexOf(value);
            if (index >= 0 && SelectedNote is { } note) SetNoteFade(note.Id, VideoNote.FadeChoices[index]);
        }
    }

    /// <summary>Đặt thời gian hiện dần, mờ dần của một chú thích.</summary>
    public void SetNoteFade(string id, double seconds)
    {
        var notes = Edit.AllNotes.ToList();
        var index = notes.FindIndex(n => n.Id == id);
        if (index < 0 || Math.Abs(notes[index].FadeSeconds - seconds) < 0.001) return;
        notes[index] = notes[index] with { FadeSeconds = seconds };
        Change(Edit with { Notes = notes });
    }

    private void InitNotes()
    {
        FrameEditor.Changed += SyncSelectionFromEditor;
    }

    /// <summary>Mở khung hình tại vạch đỏ để vẽ chú thích. Lỗi đọc video thì không mở (chỉ xem).</summary>
    public void OpenFrame()
    {
        if (IsSaving || Length <= TimeSpan.Zero) return;
        CloseFrame();
        // Ở đúng cuối video thì dùng khung cuối, để chú thích mới vẫn nằm trong video
        var time = Position >= Length ? Length - VideoEdit.MinimumPiece : Position;
        if (time < TimeSpan.Zero) time = TimeSpan.Zero;
        try
        {
            var pieces = RenderPieces();
            var (pixels, width, height) = VideoRenderer.FrameAt(pieces, time, Edit.Rotation);
            _canvas = (width, height);
            var shown = Edit.NotesAt(time);
            var image = Compose(Mp4Reader.ToImage(pixels, width, height), shown.Where(n => n.IsImage).ToList(), width, height);
            _frameFolder = Path.Combine(FramesRoot, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_frameFolder);
            var path = Path.Combine(_frameFolder, "frame.png");
            using (var stream = File.Create(path))
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                encoder.Save(stream);
            }
            var frame = new Shot(path);
            _frameNotes = [.. shown.Select(n => (n.Id, n.Mark))];
            _syncing = true;
            frame.Amend(new ShotState(null, [.. _frameNotes.Select(n => n.Mark)]));
            _syncing = false;
            frame.PropertyChanged += OnFrameChanged;
            _frame = frame;
            _frameTime = time;
            // Mở ảnh mới thì bộ vẽ chưa chọn gì: không coi đó là bỏ chọn, rồi chọn lại hình của chú thích đang chọn
            _opening = true;
            try { FrameEditor.Open(frame, new ShotImage(image, width, height)); }
            finally { _opening = false; }
            ShowSelectionOnFrame();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            CloseFrame();
        }
        Raise(nameof(IsFrameOpen));
    }

    private static string FramesRoot => Path.Combine(Path.GetTempPath(), "FEV_BugReport_frames");

    /// <summary>Xoá khung hình tạm còn sót từ lần chạy trước (thoát ngang lúc đang dừng ở một video). Chừa thư mục mới để không đụng bản đang mở.</summary>
    public static void CleanUpFrames()
    {
        try
        {
            if (!Directory.Exists(FramesRoot)) return;
            foreach (var folder in Directory.EnumerateDirectories(FramesRoot))
                if (Directory.GetLastWriteTimeUtc(folder) < DateTime.UtcNow.AddHours(-1)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Đóng khung hình đang vẽ (khi phát, lưu, rời video). Chữ đang gõ dở được giữ.</summary>
    public void CloseFrame()
    {
        if (_frame is { } frame)
        {
            FrameEditor.EndTyping(keep: true);
            frame.PropertyChanged -= OnFrameChanged;
            _frame = null;
            FrameEditor.Open(null, null);
            Raise(nameof(IsFrameOpen));
        }
        if (_frameFolder.Length > 0)
        {
            try { Directory.Delete(_frameFolder, recursive: true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            _frameFolder = "";
        }
    }

    /// <summary>Đặt thời gian hiện của chú thích; giữ trong video và dài ít nhất một khung hình.</summary>
    public void SetNoteRange(string id, TimeSpan start, TimeSpan end)
    {
        var notes = Edit.AllNotes.ToList();
        var index = notes.FindIndex(n => n.Id == id);
        if (index < 0) return;
        var min = VideoEdit.MinimumPiece;
        start = Clamp(start, TimeSpan.Zero, Length - min);
        end = Clamp(end, start + min, Length);
        if (notes[index].Start == start && notes[index].End == end) return;
        notes[index] = notes[index] with { Start = start, End = end };
        Change(Edit with { Notes = notes });
    }

    /// <summary>Dời cả chú thích, giữ nguyên độ dài.</summary>
    public void MoveNote(string id, TimeSpan start)
    {
        if (Edit.AllNotes.FirstOrDefault(n => n.Id == id) is not { } note) return;
        var length = note.End - note.Start;
        start = Clamp(start, TimeSpan.Zero, Length - length);
        SetNoteRange(id, start, start + length);
    }

    public void DeleteNote(string id)
    {
        if (Edit.AllNotes.All(n => n.Id != id)) return;
        Change(Edit with { Notes = [.. Edit.AllNotes.Where(n => n.Id != id)] });
        SelectedNoteId = null;
    }

    /// <summary>
    /// Chèn ảnh vào video từ vạch đỏ, mặc định 5 giây, nằm giữa khung và rộng chừng một phần ba khung.
    /// Ảnh được chép thành file đi kèm video, nên xoá ảnh gốc vẫn không mất.
    /// </summary>
    public void AddImage(string file)
    {
        try
        {
            var picture = NoteOverlay.LoadImage(file) ?? throw new IOException("Không đọc được file ảnh này");
            var (width, height) = FrameSize;
            var n = 1;
            while (File.Exists(VideoEditor.ImagePath(Shot.VideoPath, $"img{n}"))) n++;
            var name = $"img{n}";
            File.Copy(file, VideoEditor.ImagePath(Shot.VideoPath, name));
            var w = Math.Min(width / 3.0, picture.PixelWidth);
            var h = w * picture.PixelHeight / Math.Max(1, picture.PixelWidth);
            if (h > height * 0.6) { h = height * 0.6; w = h * picture.PixelWidth / Math.Max(1, picture.PixelHeight); }
            var x = (width - w) / 2;
            var y = (height - h) / 2;
            var mark = new Mark(MarkKind.Rect, x, y, x + w, y + h, Color: "#9AA3AE", Size: 0.4);
            var (start, end) = NewRange();
            var note = new VideoNote(Guid.NewGuid().ToString("N"), mark, start, end, name);
            Change(Edit with { Notes = [.. Edit.AllNotes, note] });
            SelectedNoteId = note.Id;
            Told?.Invoke("Đã chèn ảnh. Kéo khung trên khung hình để đặt chỗ, kéo hai đầu thanh để đặt thời gian");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Told?.Invoke($"Không chèn được ảnh: {Services.Problem.Reason(ex)}");
        }
    }

    /// <summary>Phần sửa đổi: vẽ lại thanh chú thích; nếu đổi không phải từ bộ vẽ thì mở lại khung hình cho khớp.</summary>
    private void NotesReplaced(bool notesChanged)
    {
        Raise(nameof(NoteBars));
        Raise(nameof(SelectedNote));
        Raise(nameof(NoteFromText));
        Raise(nameof(NoteToText));
        Raise(nameof(NoteFadeText));
        if (_selectedNoteId is not null && Edit.AllNotes.All(n => n.Id != _selectedNoteId)) SelectedNoteId = null;
        if (!_syncing && IsFrameOpen && (notesChanged || Position != _frameTime)) OpenFrame();
    }

    /// <summary>Bộ vẽ vừa đổi hình trên khung hình: cập nhật chú thích tương ứng.</summary>
    private void OnFrameChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_syncing || e.PropertyName != nameof(Shot.State) || _frame is not { } frame) return;
        var now = frame.State.Marks;
        var old = _frameNotes;
        var matched = new string?[now.Length];
        var used = new bool[old.Count];
        // Hình không đổi giữ nguyên chú thích (kể cả khi đổi lớp)
        for (var i = 0; i < now.Length; i++)
            for (var j = 0; j < old.Count; j++)
                if (!used[j] && old[j].Mark == now[i]) { matched[i] = old[j].Id; used[j] = true; break; }
        // Hình bị sửa (di chuyển, đổi cỡ, đổi màu): ghép theo thứ tự với các chú thích chưa ghép
        var spare = new Queue<string>(old.Where((_, j) => !used[j]).Select(o => o.Id));
        var changedCount = now.Length - matched.Count(m => m is not null);
        var removed = spare.Count - Math.Min(spare.Count, changedCount);
        var notes = Edit.AllNotes.ToList();
        var (start, end) = NewRange();
        var image = false;
        for (var i = 0; i < now.Length; i++)
        {
            if (matched[i] is not null) continue;
            if (spare.Count > removed)
            {
                var id = spare.Dequeue();
                matched[i] = id;
                var index = notes.FindIndex(n => n.Id == id);
                if (index >= 0)
                {
                    image |= notes[index].IsImage;
                    notes[index] = notes[index] with { Mark = now[i] };
                }
            }
            else
            {
                var note = new VideoNote(Guid.NewGuid().ToString("N"), now[i], start, end);
                notes.Add(note);
                matched[i] = note.Id;
            }
        }
        // Các chú thích còn lại không còn hình: đã bị xoá
        var gone = spare.ToHashSet();
        image |= notes.Any(n => gone.Contains(n.Id) && n.IsImage);
        notes.RemoveAll(n => gone.Contains(n.Id));
        _frameNotes = [.. now.Select((m, i) => (matched[i]!, m))];
        _syncing = true;
        try { Change(Edit with { Notes = notes }); }
        finally { _syncing = false; }
        // Ảnh chèn nằm sẵn trong ảnh tạm, nên di chuyển hay xoá ảnh thì phải vẽ lại khung hình
        if (image) Application.Current?.Dispatcher.BeginInvoke(OpenFrame);
    }

    private bool _pickingFromEditor;
    private bool _opening;

    /// <summary>
    /// Chọn hình trên khung hình thì chọn thanh chú thích tương ứng; bỏ chọn hết trên khung hình
    /// thì bỏ chọn thanh đang chọn nếu thanh đó có hình trên khung hình.
    /// </summary>
    private void SyncSelectionFromEditor()
    {
        if (_opening || _frame is not { } frame) return;
        string? id;
        switch (FrameEditor.SelectedMarks)
        {
            case [var mark]:
                var index = Array.IndexOf(frame.State.Marks, mark);
                if (index < 0 || index >= _frameNotes.Count) return;
                id = _frameNotes[index].Id;
                break;
            case []:
                if (_selectedNoteId is null || _frameNotes.All(n => n.Id != _selectedNoteId)) return;
                id = null;
                break;
            default:
                return;
        }
        _pickingFromEditor = true;
        try { SelectedNoteId = id; }
        finally { _pickingFromEditor = false; }
    }

    /// <summary>Chọn đúng hình của chú thích đang chọn trên khung hình (nếu đang hiện), không thì bỏ chọn hình.</summary>
    private void ShowSelectionOnFrame()
    {
        if (_frame is null) return;
        var index = _selectedNoteId is null ? -1 : _frameNotes.FindIndex(n => n.Id == _selectedNoteId);
        if (index >= 0) FrameEditor.PickOnly(index);
        else FrameEditor.PickNone();
    }

    /// <summary>Bỏ chọn mọi thứ: hình trên khung hình, thanh chú thích, đoạn video (phím Esc).</summary>
    public void PickNone()
    {
        SelectedIndex = -1;
        SelectedNoteId = null;
        FrameEditor.PickNone();
    }

    /// <summary>Thời gian của chú thích mới: 5 giây từ vạch đỏ, không vượt cuối video.</summary>
    private (TimeSpan Start, TimeSpan End) NewRange()
    {
        var start = IsFrameOpen ? _frameTime : Position;
        if (start >= Length) start = Length - VideoEdit.MinimumPiece;
        if (start < TimeSpan.Zero) start = TimeSpan.Zero;
        var end = start + DefaultNoteLength > Length ? Length : start + DefaultNoteLength;
        return (start, end);
    }

    private List<RenderPiece> RenderPieces() =>
        [.. Edit.Pieces.Select(p => new RenderPiece(VideoEditor.SourceOf(Shot.VideoPath, p.Source), p.Start, p.End))];

    /// <summary>Khung hình kèm các ảnh chèn đang hiện (ảnh chèn không phải hình vẽ nên phải vẽ sẵn vào ảnh tạm).</summary>
    private BitmapSource Compose(BitmapSource frame, IReadOnlyList<VideoNote> images, int width, int height)
    {
        if (images.Count == 0) return frame;
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawImage(frame, new Rect(0, 0, width, height));
            NoteOverlay.Draw(context, images, width, height, ImageOf);
        }
        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();
        return target;
    }

    /// <summary>Ảnh chèn của video theo tên phần đuôi.</summary>
    public BitmapSource? ImageOf(string name) => NoteOverlay.LoadImage(VideoEditor.ImagePath(Shot.VideoPath, name));

    private static string LabelOf(VideoNote note) => note.IsImage ? "Ảnh" : note.Mark.Kind switch
    {
        MarkKind.Mask => note.Mark.IsPixel ? "Che (điểm ảnh)" : "Che",
        MarkKind.Rect => "Khung",
        MarkKind.Arrow => "Mũi tên",
        MarkKind.Number => "Số",
        _ => string.IsNullOrWhiteSpace(note.Mark.Text) ? "Chữ" : $"Chữ: {note.Mark.Text}",
    };

    private static TimeSpan Clamp(TimeSpan value, TimeSpan min, TimeSpan max) => value < min ? min : value > max ? max : value;

    /// <summary>Giờ có một chữ số lẻ của giây, ví dụ 0:08.5.</summary>
    private static string Exact(TimeSpan time)
    {
        var tenths = (long)Math.Round(time.TotalSeconds * 10);
        return $"{tenths / 600}:{tenths / 10 % 60:00}{(tenths % 10 == 0 ? "" : $".{tenths % 10}")}";
    }

    /// <summary>Đọc giờ dạng m:ss, m:ss.f hoặc số giây.</summary>
    public static TimeSpan? ParseTime(string text)
    {
        text = text.Trim().Replace(',', '.');
        var parts = text.Split(':');
        if (parts.Length == 1 && double.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds))
            return seconds >= 0 ? TimeSpan.FromSeconds(seconds) : null;
        if (parts.Length == 2 && int.TryParse(parts[0], out var minutes)
            && double.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var rest) && rest is >= 0 and < 60 && minutes >= 0)
            return TimeSpan.FromSeconds(minutes * 60 + rest);
        return null;
    }
}
