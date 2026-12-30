using System.IO;
using Fev.BugReport.Models;
using Fev.BugReport.Services;

namespace Fev.BugReport.Video;

/// <summary>
/// Một đoạn trên hàng Video: lấy từ <see cref="Source"/> khoảng [Start, End).
/// Source rỗng là video gốc của chính video đang sửa; khác rỗng là phần đuôi của file đi kèm, ví dụ "part1" là &lt;tên&gt;.part1.mp4 (video ghép).
/// Name là tên video gốc (Video 1, Video 2…) để dòng thời gian ghi đoạn lấy từ đâu; rỗng thì ghi "Đoạn n".
/// </summary>
public sealed record VideoPiece(string Source, TimeSpan Start, TimeSpan End, string Name = "")
{
    public TimeSpan Length => End > Start ? End - Start : TimeSpan.Zero;
}

/// <summary>Hàng chú thích trên dòng thời gian.</summary>
public enum NoteLane { Mask, Shape, Label }

/// <summary>
/// Một chú thích trên video: một hình vẽ (khung, mũi tên, chữ, số, che) hiện từ Start đến End, tính trên video đã sửa.
/// Toạ độ theo điểm ảnh của khung video lưu ra. Image khác rỗng là ảnh chèn (file đi kèm &lt;tên&gt;.&lt;Image&gt;.png), vẽ vào khung của Mark.
/// FadeSeconds là thời gian hiện dần ở đầu và mờ dần ở cuối (giây); phần sửa cũ chưa có thì lấy mặc định.
/// </summary>
public sealed record VideoNote(string Id, Mark Mark, TimeSpan Start, TimeSpan End, string Image = "", double FadeSeconds = VideoNote.DefaultFade)
{
    /// <summary>Thời gian hiện dần, mờ dần mặc định của chú thích mới.</summary>
    public const double DefaultFade = 0.3;

    /// <summary>Các thời gian hiệu ứng chọn được.</summary>
    public static readonly double[] FadeChoices = [0.1, 0.3, 0.5];

    public bool IsImage => Image.Length > 0;

    public NoteLane Lane => IsImage ? NoteLane.Label : Mark.Kind switch
    {
        MarkKind.Mask => NoteLane.Mask,
        MarkKind.Rect or MarkKind.Arrow => NoteLane.Shape,
        _ => NoteLane.Label,
    };

    public bool IsShownAt(TimeSpan time) => time >= Start && time < End;

    /// <summary>
    /// Độ đậm tại thời điểm <paramref name="time"/>: tăng từ 0 lên 1 trong FadeSeconds đầu, giảm về 0 trong FadeSeconds cuối.
    /// Chú thích ngắn hơn hai lần FadeSeconds thì mỗi đầu chiếm nửa khoảng hiện. Ngoài khoảng hiện là 0. Áp dụng cho mọi chú thích, kể cả vùng che.
    /// </summary>
    public double OpacityAt(TimeSpan time)
    {
        if (!IsShownAt(time)) return 0;
        var fade = Math.Min(FadeSeconds, (End - Start).TotalSeconds / 2);
        if (fade <= 0) return 1;
        var edge = Math.Min((time - Start).TotalSeconds, (End - time).TotalSeconds);
        return Math.Clamp(edge / fade, 0, 1);
    }
}

/// <summary>
/// Phần sửa của một video: các đoạn nối liền theo thứ tự, và các chú thích theo thời gian.
/// From là tên file ảnh của các video gốc đã ghép (để xoá chúng sau khi lưu nếu người dùng chọn).
/// </summary>
public sealed record VideoEdit(IReadOnlyList<VideoPiece> Pieces, IReadOnlyList<string>? From = null, IReadOnlyList<VideoNote>? Notes = null, int Rotation = 0)
{
    public IReadOnlyList<VideoNote> AllNotes => Notes ?? [];

    /// <summary>Các chú thích hiện tại thời điểm <paramref name="time"/>, theo thứ tự vẽ.</summary>
    public IReadOnlyList<VideoNote> NotesAt(TimeSpan time) => [.. AllNotes.Where(n => n.IsShownAt(time))];

    /// <summary>Video ghép: có đoạn lấy từ file đi kèm chứ không phải video gốc của chính nó.</summary>
    public bool IsJoin => Pieces.Any(p => p.Source.Length > 0);

    public TimeSpan Length => TimeSpan.FromTicks(Pieces.Sum(p => p.Length.Ticks));

    /// <summary>Chưa sửa gì: một đoạn là cả video gốc.</summary>
    public static VideoEdit Whole(TimeSpan length) => new([new VideoPiece("", TimeSpan.Zero, length)]);

    /// <summary>Tách đoạn chứa thời điểm <paramref name="at"/> (tính trên video đã sửa) thành hai. Không đổi gì nếu at nằm sát đầu hoặc cuối đoạn.</summary>
    public VideoEdit Split(TimeSpan at)
    {
        var list = new List<VideoPiece>();
        var start = TimeSpan.Zero;
        foreach (var piece in Pieces)
        {
            var end = start + piece.Length;
            var inside = at - start;
            if (at > start && at < end && inside >= MinimumPiece && piece.Length - inside >= MinimumPiece)
            {
                list.Add(piece with { End = piece.Start + inside });
                list.Add(piece with { Start = piece.Start + inside });
            }
            else list.Add(piece);
            start = end;
        }
        return this with { Pieces = list };
    }

    /// <summary>Bỏ đoạn thứ <paramref name="index"/>; phải còn ít nhất một đoạn. Chú thích nằm hẳn sau cuối video thì cắt bớt cho vừa.</summary>
    public VideoEdit Remove(int index)
    {
        if (Pieces.Count <= 1) return this;
        var next = this with { Pieces = [.. Pieces.Where((_, i) => i != index)] };
        return next.FitNotes();
    }

    /// <summary>Chú thích vượt quá cuối video thì kết thúc ở cuối; chú thích bắt đầu sau cuối video thì bỏ.</summary>
    public VideoEdit FitNotes()
    {
        if (Notes is null) return this;
        var length = Length;
        return this with { Notes = [.. Notes.Where(n => n.Start < length).Select(n => n.End > length ? n with { End = length } : n)] };
    }

    /// <summary>
    /// Xoay cả video thêm <paramref name="degrees"/> (bội số 90, chiều kim đồng hồ). <paramref name="width"/>×<paramref name="height"/>
    /// là khung đang hiển thị (đã xoay theo góc cũ); chú thích đổi toạ độ sang khung mới.
    /// </summary>
    public VideoEdit Rotated(int degrees, int width, int height)
    {
        if (Turn.Normalize(degrees) == 0) return this;
        var unit = Editing.ShotPainter.UnitOf(width, height);
        Mark Move(Mark mark)
        {
            var box = mark.Kind == MarkKind.Text ? Editing.ShotPainter.BoundsOf(mark, unit) : default;
            return Turn.Marked(mark, width, height, degrees, box.Width, box.Height);
        }
        return this with
        {
            Rotation = Turn.Normalize(Rotation + degrees),
            Notes = Notes is null ? null : [.. Notes.Select(n => n with { Mark = Move(n.Mark) })],
        };
    }

    /// <summary>Chuyển đoạn thứ <paramref name="from"/> tới vị trí <paramref name="to"/>.</summary>
    public VideoEdit Move(int from, int to)
    {
        var list = Pieces.ToList();
        var piece = list[from];
        list.RemoveAt(from);
        list.Insert(Math.Clamp(to, 0, list.Count), piece);
        return this with { Pieces = list };
    }

    /// <summary>Đoạn ngắn nhất được tách ra (một khung hình).</summary>
    public static readonly TimeSpan MinimumPiece = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / VideoRenderer.FramesPerSecond);
}

/// <summary>
/// Lưu và hoàn nguyên video đã sửa, giữ video gốc. Video đang dùng vẫn là &lt;tên&gt;.mp4 (để trình phát, Excel, sao chép, lưu báo cáo
/// không phải đổi gì); lần sửa đầu tiên chuyển bản gốc thành &lt;tên&gt;.orig.mp4, phần sửa ghi ở &lt;tên&gt;.video.json.
/// </summary>
public static class VideoEditor
{
    public static string OriginalPath(string videoPath) => Path.ChangeExtension(videoPath, ".orig.mp4");
    public static string EditPath(string videoPath) => Path.ChangeExtension(videoPath, ".video.json");

    /// <summary>Phần sửa chưa lưu (chưa bấm Lưu video), ghi tự động để rời đi rồi quay lại vẫn còn.</summary>
    public static string DraftPath(string videoPath) => Path.ChangeExtension(videoPath, ".video.draft.json");

    /// <summary>
    /// Phần đuôi các file đi kèm video đang có (bản gốc, phần sửa, bản nháp, các đoạn của video ghép), ví dụ ".orig.mp4", ".part1.mp4".
    /// Chép video sang chỗ khác thì chép theo đúng phần đuôi này, nên phần sửa vẫn trỏ đúng file.
    /// </summary>
    public static string[] CompanionSuffixes(string videoPath)
    {
        var name = Path.GetFileNameWithoutExtension(videoPath);
        var folder = Path.GetDirectoryName(videoPath)!;
        var parts = Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, name + ".part*.mp4").Select(f => Path.GetFileName(f)[name.Length..])
            : [];
        var images = Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, name + ".img*.png").Select(f => Path.GetFileName(f)[name.Length..])
            : [];
        return [".orig.mp4", ".video.json", ".video.draft.json", .. parts, .. images];
    }

    /// <summary>Đường dẫn file đi kèm theo phần đuôi.</summary>
    public static string Companion(string videoPath, string suffix) => Path.ChangeExtension(videoPath, suffix);

    /// <summary>File ảnh chèn vào video theo phần đuôi ("img1" là &lt;tên&gt;.img1.png).</summary>
    public static string ImagePath(string videoPath, string image) => Companion(videoPath, $".{Path.GetFileName(image)}.png");

    /// <summary>Tên phần đuôi (không có dấu chấm và .mp4) của đoạn thứ n trong video ghép: "part1", "part2"…</summary>
    public static string PartName(int number) => $"part{number}";

    /// <summary>
    /// Video ghép chưa từng bấm Lưu video: &lt;tên&gt;.mp4 khi đó chỉ là bản chép của video đầu, chưa phải video ghép thật.
    /// </summary>
    public static bool IsUnsavedJoin(string videoPath) =>
        !File.Exists(EditPath(videoPath)) && File.Exists(Companion(videoPath, $".{PartName(1)}.mp4"));

    /// <summary>Bản nháp nếu có, còn không là phần sửa đã lưu.</summary>
    public static (VideoEdit Edit, bool IsDraft) LoadWorking(string videoPath)
    {
        var draft = DraftPath(videoPath);
        if (File.Exists(draft))
        {
            try
            {
                if (JsonFile.Read<VideoEdit>(draft) is { Pieces.Count: > 0 } saved) return (saved, true);
            }
            catch (System.Text.Json.JsonException)
            {
                // Bản nháp hỏng: dùng phần sửa đã lưu
            }
        }
        return (Load(videoPath), false);
    }

    public static void SaveDraft(string videoPath, VideoEdit edit) => JsonFile.Write(DraftPath(videoPath), edit);

    public static void DeleteDraft(string videoPath)
    {
        var path = DraftPath(videoPath);
        foreach (var file in new[] { path, path + ".bak", path + ".tmp" }) File.Delete(file);
    }

    /// <summary>Video đã từng được sửa và lưu (còn bản gốc).</summary>
    public static bool IsEdited(string videoPath) => File.Exists(OriginalPath(videoPath));

    /// <summary>Phần sửa đã lưu; chưa sửa thì là cả video gốc.</summary>
    public static VideoEdit Load(string videoPath)
    {
        var path = EditPath(videoPath);
        if (File.Exists(path))
        {
            try
            {
                if (JsonFile.Read<VideoEdit>(path) is { Pieces.Count: > 0 } saved) return saved;
            }
            catch (System.Text.Json.JsonException)
            {
                // Phần sửa hỏng: coi như chưa sửa, bản gốc vẫn còn nên không mất gì
            }
        }
        using var reader = new Mp4Reader(SourceOf(videoPath, ""));
        return VideoEdit.Whole(reader.Length);
    }

    /// <summary>
    /// Dựng video theo phần sửa và thay &lt;tên&gt;.mp4. Bản gốc được giữ lại ở lần đầu. Lỗi hay bấm dừng thì video đang dùng còn nguyên.
    /// </summary>
    public static RenderedVideo Save(string videoPath, VideoEdit edit, Action<double>? progress = null, CancellationToken cancel = default, ExportQuality quality = ExportQuality.Compact)
    {
        var pieces = edit.Pieces.Select(p => new RenderPiece(SourceOf(videoPath, p.Source), p.Start, p.End)).ToList();
        var rendered = Path.ChangeExtension(videoPath, ".new.mp4");
        try
        {
            var result = VideoRenderer.Render(pieces, rendered, progress, cancel, edit.AllNotes, image => NoteOverlay.LoadImage(ImagePath(videoPath, image)), quality, edit.Rotation);
            var original = OriginalPath(videoPath);
            // Chỉ cần giữ bản gốc khi còn đoạn lấy từ chính video; video ghép lấy từ các file đoạn đi kèm
            if (!File.Exists(original) && edit.Pieces.Any(p => p.Source.Length == 0)) File.Move(videoPath, original);
            File.Move(rendered, videoPath, overwrite: true);
            JsonFile.Write(EditPath(videoPath), edit);
            DeleteDraft(videoPath);
            return result;
        }
        finally
        {
            try { File.Delete(rendered); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Bỏ mọi chỗ sửa: đưa bản gốc về làm video đang dùng.</summary>
    public static void Revert(string videoPath)
    {
        var original = OriginalPath(videoPath);
        if (!File.Exists(original)) return;
        File.Move(original, videoPath, overwrite: true);
        DeleteEdit(videoPath);
        DeleteDraft(videoPath);
    }

    /// <summary>Xoá phần sửa cùng bản dự phòng .bak, .tmp của nó, để lần sửa sau không đọc nhầm bản cũ.</summary>
    public static void DeleteEdit(string videoPath)
    {
        var path = EditPath(videoPath);
        foreach (var file in new[] { path, path + ".bak", path + ".tmp" }) File.Delete(file);
    }

    /// <summary>File nguồn của một đoạn: rỗng là video gốc (bản .orig nếu đã sửa, còn không là chính video), khác rỗng là file đi kèm &lt;tên&gt;.&lt;source&gt;.mp4.</summary>
    public static string SourceOf(string videoPath, string source)
    {
        if (source.Length > 0) return Companion(videoPath, $".{Path.GetFileName(source)}.mp4");
        var original = OriginalPath(videoPath);
        return File.Exists(original) ? original : videoPath;
    }
}
