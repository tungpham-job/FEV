using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using Fev.PdfUtility.Models;
using Fev.PdfUtility.Mvvm;
using Fev.PdfUtility.Services;

namespace Fev.PdfUtility.ViewModels;

public enum ViewMode { Grid, Strip }

/// <summary>Đổi khổ giấy: A4 / A3 giữ hướng trang, một khổ cụ thể, hoặc về khổ gốc.</summary>
public enum SizeChange { A4, A3, Exact, Original }

/// <summary>Một file nguồn trên thanh "File nguồn": tên, màu chấm và số trang đang có trong tài liệu.</summary>
public sealed record SourceFile(string Path, string Name, string Color, int Count)
{
    public string Text => $"{Name} · {Count} trang";
    public string Hint => $"Chọn mọi trang của file này\n{Path}";
}

/// <summary>
/// Tài liệu đang sửa: danh sách trang, header/footer, hoàn tác / làm lại và các thao tác trên trang.
/// Mỗi thao tác chụp lại trạng thái trước đó (trạng thái trang là bất biến nên rất nhẹ).
/// </summary>
public sealed class MainViewModel : ObservableObject
{
    /// <summary>Độ rộng ảnh thu nhỏ (pixel). Đủ nét cho cỡ thu nhỏ lớn nhất.</summary>
    public const int ThumbWidth = 320;

    /// <summary>Số ảnh thu nhỏ giữ trong bộ nhớ, quanh chỗ đang xem. Trang A4 tốn khoảng 0,6 MB nên 400 trang là khoảng 230 MB.</summary>
    public const int ThumbLimit = 400;

    /// <summary>Cỡ ô lớn nhất ở chế độ Lưới.</summary>
    public const int MaxThumbSize = 600;

    /// <summary>Số điểm màn hình ứng với một đơn vị của cỡ ô (tỉ lệ hiển thị của Windows).</summary>
    public double PixelScale { get; set; } = 1;

    private sealed record Snapshot(PageState[] Pages, HeaderFooter HeaderFooter, int Version, PageState[] Originals);

    private readonly Dictionary<int, PageItem> _items = [];
    private readonly Dictionary<(string, int, string), System.Windows.Media.Imaging.BitmapSource> _thumbs = [];
    /// <summary>Trang vẽ lỗi, không thử lại mãi.</summary>
    private readonly HashSet<(string, int, string)> _failed = [];
    private (int First, int Last) _visible = (0, -1);
    /// <summary>Mọi file đã mở / chèn vào tài liệu này, kể cả file đã bị xoá hết trang: không được ghi đè lên chúng.</summary>
    private readonly HashSet<string> _sourceFiles = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Trang của các file PDF đúng như lúc mới chèn, theo thứ tự chèn. "Đặt lại" trả tài liệu về danh sách này.</summary>
    private PageState[] _originals = [];
    private readonly Stack<Snapshot> _undo = new();
    private readonly Stack<Snapshot> _redo = new();
    private HeaderFooter _headerFooter = HeaderFooter.Default;
    private IReadOnlyList<PageItem> _selection = [];
    private PageItem? _current;
    private ViewMode _view = ViewMode.Grid;
    private int _thumbSize = 150;
    private int _nextId = 1;
    private int _version;
    private int _lastVersion;
    private int _savedVersion;
    private bool _rendering;
    private string? _documentPath;

    public MainViewModel()
    {
        Render = new PageRender(Source);
        Pages.CollectionChanged += (_, _) => Raise(nameof(HasPages));
    }

    public PdfSource Source { get; } = new();

    /// <summary>Vẽ trang nguồn, đã xoá chữ ở các vùng che "Xoá chữ".</summary>
    public PageRender Render { get; }
    public ObservableCollection<PageItem> Pages { get; } = [];
    public HeaderFooter HeaderFooter => _headerFooter;
    public bool HasPages => Pages.Count > 0;
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public bool IsDirty => _version != _savedVersion;
    /// <summary>Có gì khác với lúc mới chèn file (trang, thứ tự, Header / Footer) để "Đặt lại".</summary>
    public bool CanReset => _headerFooter.Enabled || _headerFooter.Shift is not null
        // Che rồi bỏ che để lại danh sách rỗng, vẫn là trang gốc
        || !Pages.Select(p => p.State.HasMasks ? p.State : p.State with { Masks = null }).SequenceEqual(_originals);

    /// <summary>File đang mở hoặc vừa lưu, dùng để gợi ý thư mục và tên khi lưu.</summary>
    public string? DocumentPath { get => _documentPath; private set { Set(ref _documentPath, value); Raise(nameof(Title)); } }

    public string Title => (DocumentPath is { } path ? Path.GetFileName(path) + (IsDirty ? " *" : "") + " - " : "") + "FEV PDF Utility";

    public event Action<string>? Notified;

    public void Notify(string text) => Notified?.Invoke(text);

    // ---------- hiển thị ----------

    public ViewMode View
    {
        get => _view;
        set
        {
            if (!Set(ref _view, value)) return;
            Raise(nameof(TileSize));
            StartThumbnails();
        }
    }

    /// <summary>Cỡ ảnh thu nhỏ ở chế độ Lưới (100–600).</summary>
    public int ThumbSize
    {
        get => _thumbSize;
        set
        {
            if (!Set(ref _thumbSize, Math.Clamp(value, 100, MaxThumbSize))) return;
            Raise(nameof(TileSize));
            StartThumbnails();
        }
    }

    /// <summary>Cỡ ô trang đang dùng: chế độ Dải cố định 120.</summary>
    public int TileSize => _view == ViewMode.Strip ? 120 : _thumbSize;

    /// <summary>Các trang đang chọn, theo thứ tự trong tài liệu. Màn hình cập nhật khi chọn.</summary>
    public IReadOnlyList<PageItem> Selection
    {
        get => _selection;
        set
        {
            var chosen = value.ToHashSet();
            _selection = Pages.Where(chosen.Contains).ToList();
            Raise();
            Raise(nameof(HasSelection));
            Raise(nameof(StatusText));
        }
    }

    public bool HasSelection => _selection.Count > 0;

    /// <summary>Các file nguồn, theo thứ tự xuất hiện. Trống khi tài liệu chỉ từ một file.</summary>
    public IReadOnlyList<SourceFile> Sources { get; private set; } = [];

    public bool HasSeveralSources => Sources.Count > 0;

    /// <summary>Trang đang xem: trang bấm sau cùng. Chế độ Dải hiện trang này lớn bên phải.</summary>
    public PageItem? Current { get => _current; set => Set(ref _current, value); }

    public string StatusText =>
        $"{_selection.Count} trang đang chọn · Tổng {Pages.Count} trang" +
        (_headerFooter.Enabled ? " · có Header / Footer" : "") +
        (Pages.Count(p => p.State.HasMasks) is var masked and > 0 ? $" · che {masked} trang" : "") + (IsDirty ? " · chưa lưu" : "");

    // ---------- mở / chèn file ----------

    /// <summary>
    /// Mở các file PDF và chèn trang vào vị trí <paramref name="index"/>. <paramref name="replace"/>: thay cả tài liệu (Mở).
    /// Trả về các trang đã thêm; file lỗi được báo và bỏ qua.
    /// </summary>
    public async Task<IReadOnlyList<PageItem>> AddFilesAsync(IReadOnlyList<string> paths, int index, bool replace)
    {
        var added = new List<PageItem>();
        var errors = new List<string>();
        // Mỗi file chỉ có mặt một lần trong tài liệu: chèn lại file đã có (hay chọn trùng trong cùng lần) thì bỏ qua và báo.
        // Mở (thay cả tài liệu) thì không tính các trang đang có, vì chúng sẽ bị thay.
        var present = new HashSet<string>(replace ? [] : Pages.Select(p => p.State.SourcePath).OfType<string>(), StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            if (!string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add($"{Path.GetFileName(path)} không phải file PDF.");
                continue;
            }
            try
            {
                var full = Path.GetFullPath(path);
                if (!present.Add(full))
                {
                    errors.Add($"{Path.GetFileName(path)} đã có trong tài liệu, không chèn thêm.");
                    continue;
                }
                if (await OpenWithPasswordAsync(full) is not { } sizes) continue;
                // File có thể đã đổi nội dung từ lần mở trước
                Render.Clear();
                _failed.RemoveWhere(k => string.Equals(k.Item1, full, StringComparison.OrdinalIgnoreCase));
                for (var i = 0; i < sizes.Count; i++) added.Add(NewItem(new PageState(_nextId, full, i, sizes[i], 0, null)));
            }
            catch (PdfOpenException ex)
            {
                errors.Add(ex.Message);
            }
        }
        if (errors.Count > 0)
            ShowWarning(string.Join("\n\n", errors));
        if (added.Count == 0) return added;

        if (replace) _sourceFiles.Clear();
        _sourceFiles.UnionWith(added.Select(a => a.State.SourcePath!));
        if (replace)
        {
            Pages.Clear();
            foreach (var item in added) Pages.Add(item);
            _undo.Clear();
            _redo.Clear();
            _headerFooter = HeaderFooter.Default;
            _originals = added.Select(a => a.State).ToArray();
            _version = _savedVersion = ++_lastVersion;
            DocumentPath = added[0].State.SourcePath;
            Refresh();
        }
        else
        {
            index = Math.Clamp(index, 0, Pages.Count);
            Change(() =>
            {
                for (var i = 0; i < added.Count; i++) Pages.Insert(index + i, added[i]);
                // File đã xoá hết trang rồi chèn lại: chỉ giữ bản mới, không lấy lại hai lần
                var files = added.Select(a => a.State.SourcePath!).ToHashSet(StringComparer.OrdinalIgnoreCase);
                _originals = [.. _originals.Where(o => !files.Contains(o.SourcePath!)), .. added.Select(a => a.State)];
            });
            DocumentPath ??= added[0].State.SourcePath;
            Notify(Pages.Count == added.Count ? $"Đã mở {added.Count} trang"
                : index == 0 ? $"Đã chèn {added.Count} trang vào đầu"
                : index + added.Count == Pages.Count ? $"Đã chèn {added.Count} trang vào cuối"
                : $"Đã chèn {added.Count} trang sau trang {index}");
        }
        return added;
    }

    /// <summary>Mở file; có mật khẩu thì hỏi tới khi đúng. Null khi người dùng bấm Huỷ (bỏ qua file đó).</summary>
    private async Task<IReadOnlyList<Size>?> OpenWithPasswordAsync(string path)
    {
        // Đã nhập đúng trong lần chạy này thì không hỏi lại
        var password = Source.PasswordOf(path);
        var typed = false;
        while (true)
        {
            try
            {
                return await Source.OpenAsync(path, password);
            }
            catch (PdfPasswordException)
            {
                password = AskPassword(Path.GetFileName(path), typed);
                if (password is null) return null;
                typed = true;
            }
        }
    }

    /// <summary>Hỏi mật khẩu: tên file, vừa nhập sai hay không. Null là Huỷ. Bài thử thay bằng câu trả lời có sẵn.</summary>
    public Func<string, bool, string?> AskPassword { get; set; } = Views.PasswordWindow.Ask;

    /// <summary>Báo lỗi khi mở / chèn file. Bài thử thay bằng cách ghi lại câu báo.</summary>
    public Action<string> ShowWarning { get; set; } = text => Views.MessageWindow.Show(text, Views.MessageKind.Warning);

    private PageItem NewItem(PageState state)
    {
        state = state with { Id = _nextId++ };
        var item = new PageItem(state);
        _items[state.Id] = item;
        return item;
    }

    // ---------- ảnh thu nhỏ ----------

    /// <summary>Màn hình báo các ô đang thấy (số thứ tự từ 0) để vẽ ảnh của chúng trước.</summary>
    public void SetVisible(int first, int last)
    {
        _visible = (first, last);
        StartThumbnails();
    }

    /// <summary>Số ảnh thu nhỏ đã vẽ / cần vẽ quanh chỗ đang xem; bằng nhau là xong.</summary>
    public (int Done, int Total) Drawing { get; private set; }

    private void ReportDrawing()
    {
        int total = 0, waiting = 0;
        foreach (var item in Nearest())
        {
            if (item.State.IsBlank) continue;
            total++;
            if (NeedsThumbnail(item)) waiting++;
        }
        var drawing = (total - waiting, total);
        if (drawing == Drawing) return;
        Drawing = drawing;
        Raise(nameof(Drawing));
    }

    private void StartThumbnails()
    {
        // Trang đã cuộn khỏi tầm nhìn hoặc đã thu nhỏ lại thì bỏ ảnh nét, không giữ bộ nhớ
        for (var i = 0; i < Pages.Count; i++)
            if (Pages[i].Sharp is not null && (i < _visible.First || i > _visible.Last || SharpWidth(Pages[i].State) == 0)) Pages[i].Sharp = null;
        ReportDrawing();
        if (!_rendering) _ = RenderThumbnailsAsync();
    }

    /// <summary>Độ rộng ảnh trang nguồn cần để trang nét ở cỡ ô hiện tại; 0 khi ảnh thu nhỏ thường là đủ.</summary>
    internal int SharpWidth(PageState state)
    {
        if (state.IsBlank) return 0;
        var layout = PageLayout.Of(state);
        var need = state.SourceSize.Width * layout.Scale * TileSize / Math.Max(layout.Final.Width, layout.Final.Height) * PixelScale;
        // Làm tròn theo bậc 200 để kéo thanh trượt không phải vẽ lại liên tục
        return need <= ThumbWidth * 1.1 ? 0 : Math.Min(1600, (int)Math.Ceiling(need / 200) * 200);
    }

    /// <summary>Trang đang thấy còn thiếu ảnh nét.</summary>
    private PageItem? NextSharp()
    {
        for (var i = Math.Max(0, _visible.First); i <= _visible.Last && i < Pages.Count; i++)
        {
            var page = Pages[i];
            var width = SharpWidth(page.State);
            if (width > 0 && !_failed.Contains(SharpKeyOf(page.State, width)) && (page.Sharp is null || page.SharpKey != $"{page.State.EraseKey}@{width}"))
                return page;
        }
        return null;
    }

    private static (string, int, string) SharpKeyOf(PageState state, int width) => (state.SourcePath!, state.SourceIndex, $"{state.EraseKey}@{width}");

    /// <summary>
    /// Vẽ lần lượt từng ảnh. Sau mỗi ảnh mới chọn trang kế tiếp, nên cuộn tới đâu là chỗ đó được vẽ ngay,
    /// không phải chờ hết các trang phía trước.
    /// </summary>
    private async Task RenderThumbnailsAsync()
    {
        _rendering = true;
        try
        {
            while (true)
            {
                // Ảnh thường của trang đang thấy trước, rồi ảnh nét của chúng, sau cùng mới tới các trang ở xa
                var item = Nearest().FirstOrDefault(NeedsThumbnail);
                var near = item is not null && Pages.IndexOf(item) is var at && at >= _visible.First && at <= _visible.Last;
                if (!near && NextSharp() is { } sharp)
                {
                    var (wanted, width) = (sharp.State, SharpWidth(sharp.State));
                    if (await Render.SourceAsync(wanted, width) is not { } picture) _failed.Add(SharpKeyOf(wanted, width));
                    else if (sharp.State.EraseKey == wanted.EraseKey)
                    {
                        sharp.SharpKey = $"{wanted.EraseKey}@{width}";
                        sharp.Sharp = picture;
                    }
                    continue;
                }
                if (item is null) break;
                var state = item.State;
                var key = KeyOf(state);
                if (!_thumbs.TryGetValue(key, out var image))
                {
                    image = await Render.SourceAsync(state, ThumbWidth);
                    if (image is null)
                    {
                        _failed.Add(key);
                        ReportDrawing();
                        continue;
                    }
                    _thumbs[key] = image;
                    TrimThumbnails();
                }
                item.ThumbnailKey = key.Item3;
                item.Thumbnail = image;
                ReportDrawing();
            }
        }
        finally
        {
            _rendering = false;
        }
    }

    private bool NeedsThumbnail(PageItem item) =>
        !item.State.IsBlank && (item.Thumbnail is null || item.ThumbnailKey != item.State.EraseKey) && !_failed.Contains(KeyOf(item.State));

    private static (string, int, string) KeyOf(PageState state) => (state.SourcePath!, state.SourceIndex, state.EraseKey);

    /// <summary>Các trang nên có ảnh: các trang đang thấy trước, rồi lan dần ra hai phía, tối đa <see cref="ThumbLimit"/> trang.</summary>
    private IEnumerable<PageItem> Nearest()
    {
        var first = Math.Clamp(_visible.First, 0, Math.Max(0, Pages.Count - 1));
        var last = Math.Clamp(_visible.Last, first - 1, Pages.Count - 1);
        var left = ThumbLimit;
        for (var i = first; i <= last && left > 0; i++, left--) yield return Pages[i];
        for (int before = first - 1, after = last + 1; left > 0 && (before >= 0 || after < Pages.Count); before--, after++)
        {
            if (after < Pages.Count)
            {
                left--;
                yield return Pages[after];
            }
            if (before >= 0)
            {
                left--;
                yield return Pages[before];
            }
        }
    }

    /// <summary>File rất nhiều trang: bỏ ảnh của các trang ở xa để không tốn bộ nhớ; cuộn tới thì vẽ lại.</summary>
    private void TrimThumbnails()
    {
        // Để dư một ít rồi mới dọn, không phải dọn sau từng ảnh
        if (_thumbs.Count <= ThumbLimit * 5 / 4) return;
        var keep = Nearest().Where(p => !p.State.IsBlank).Select(p => KeyOf(p.State)).ToHashSet();
        foreach (var item in _items.Values)
            if (item.Thumbnail is not null && !item.State.IsBlank && !keep.Contains(KeyOf(item.State))) item.Thumbnail = null;
        foreach (var key in _thumbs.Keys.Where(k => !keep.Contains(k)).ToList()) _thumbs.Remove(key);
    }

    // ---------- thao tác trên trang ----------

    /// <summary>Chèn trang trắng cùng khổ (khổ đang thấy) sau trang <paramref name="after"/>.</summary>
    public PageItem? InsertBlankAfter(PageItem after)
    {
        var index = Pages.IndexOf(after);
        if (index < 0) return null;
        var layout = PageLayout.Of(after.State);
        var item = NewItem(new PageState(0, null, 0, layout.Final, 0, null));
        Change(() => Pages.Insert(index + 1, item));
        Notify($"Đã chèn trang trắng {Papers.Describe(layout.Final)} sau trang {index + 1}");
        return item;
    }

    public void Remove(IReadOnlyList<PageItem> items)
    {
        if (items.Count == 0) return;
        Change(() =>
        {
            foreach (var item in items) Pages.Remove(item);
        });
        Notify($"Đã xoá {items.Count} trang — bấm Hoàn tác để lấy lại");
    }

    public void Rotate(IReadOnlyList<PageItem> items, int degrees)
    {
        if (items.Count == 0) return;
        Change(() =>
        {
            foreach (var item in items) item.State = item.State with { Rotation = ((item.State.Rotation + degrees) % 360 + 360) % 360 };
        });
    }

    /// <summary>Chuyển các trang tới khe <paramref name="slot"/> (0 = trước trang đầu, số trang = sau trang cuối).</summary>
    public void Move(IReadOnlyList<PageItem> items, int slot)
    {
        var chosen = items.ToHashSet();
        var moving = Pages.Where(chosen.Contains).ToList();
        if (moving.Count == 0) return;
        var before = Pages.Take(slot).Count(p => !chosen.Contains(p));
        var rest = Pages.Where(p => !chosen.Contains(p)).ToList();
        rest.InsertRange(before, moving);
        if (rest.SequenceEqual(Pages)) return;
        Change(() =>
        {
            Pages.Clear();
            foreach (var item in rest) Pages.Add(item);
        });
        Notify($"Đã chuyển {moving.Count} trang");
    }

    /// <summary>Đặt vùng in cho các trang; <paramref name="cropOf"/> cho vùng của từng trang, null = bỏ vùng in, trang về khổ gốc.</summary>
    public void SetCrop(IReadOnlyList<PageItem> items, Func<PageItem, CropSpec?> cropOf)
    {
        if (items.Count == 0) return;
        Change(() =>
        {
            foreach (var item in items) item.State = item.State with { Crop = cropOf(item) };
        });
    }

    /// <summary>Đổi khổ giấy ra. Trang đã có vùng in thì giữ vùng, chỉ đổi khổ. <paramref name="exact"/> là khổ theo chiều đang thấy của từng trang.</summary>
    public void ChangeSize(IReadOnlyList<PageItem> items, SizeChange change, Paper exact = Paper.A4Portrait)
    {
        if (items.Count == 0) return;
        string? scale = null;
        Change(() =>
        {
            foreach (var item in items)
            {
                var state = item.State;
                if (change == SizeChange.Original)
                {
                    item.State = state with { Crop = null };
                    continue;
                }
                var current = state.Crop ?? new CropSpec(new Rect(state.SourceSize), CropSpec.Full, null);
                var shown = current.Output is { } o ? Papers.SizeOf(o) : current.Area.Size;
                var paper = change == SizeChange.Exact ? Papers.Turned(exact, state.Rotation) : Papers.Pick(change == SizeChange.A3, shown);
                var crop = current with { Output = paper };
                // Toàn trang mà khổ ra đúng bằng khổ gốc thì không cần dựng lại trang
                if (crop.IsFull && Papers.Match(state.SourceSize) == paper) crop = null;
                item.State = state with { Crop = crop };
                scale ??= $"{Papers.Name(Papers.Turned(paper, state.Rotation))} · tỉ lệ {Math.Round(PageLayout.Of(item.State).Scale * 100)}%";
            }
        });
        Notify(change == SizeChange.Original ? $"Đã trả {items.Count} trang về khổ gốc" : $"Đã đổi khổ {items.Count} trang → {scale}");
    }

    public void SetHeaderFooter(HeaderFooter headerFooter) => Change(() => _headerFooter = headerFooter);

    /// <summary>Phần vẽ thêm của trang thứ <paramref name="index"/> theo <paramref name="headerFooter"/>.</summary>
    public PageOverlay? OverlayFor(HeaderFooter headerFooter, int index)
    {
        if (!headerFooter.Enabled || index < 0 || index >= Pages.Count) return null;
        // Trang bỏ cả Header lẫn Footer vẫn thu nhỏ / dời trang gốc như các trang khác; trang trắng thì không có gì để dời
        var shift = Pages[index].State.IsBlank ? null : headerFooter.Shift;
        if (shift is null && !headerFooter.AppliesTo(index)) return null;
        return new PageOverlay(headerFooter.TextsFor(index, Pages.Count, Pages[index].FileName), headerFooter.FontSize, headerFooter.Margins, shift);
    }

    /// <summary>Đặt vùng che cho từng trang (theo Id trang); trang không có trong <paramref name="masks"/> thì bỏ che. Hoàn tác được.</summary>
    public void SetMasks(IReadOnlyDictionary<int, IReadOnlyList<PageMask>> masks)
    {
        var changes = Pages.Select(p => (Page: p, Masks: masks.TryGetValue(p.Id, out var m) && m.Count > 0 ? m : null))
            .Where(x => !SameMasks(x.Page.State.Masks, x.Masks)).ToList();
        if (changes.Count == 0) return;
        Change(() =>
        {
            foreach (var (page, list) in changes) page.State = page.State with { Masks = list };
        });
        var count = Pages.Count(p => p.State.HasMasks);
        Notify(count == 0 ? "Đã bỏ hết vùng che — bấm Hoàn tác để lấy lại" : $"Đã che {count} trang — bấm Hoàn tác để lấy lại");
    }

    private static bool SameMasks(IReadOnlyList<PageMask>? a, IReadOnlyList<PageMask>? b) =>
        (a is null || a.Count == 0) && (b is null || b.Count == 0) || a is not null && b is not null && a.SequenceEqual(b);

    // ---------- hoàn tác ----------

    private Snapshot Take() => new(Pages.Select(p => p.State).ToArray(), _headerFooter, _version, _originals);

    private void Change(Action action)
    {
        _undo.Push(Take());
        _redo.Clear();
        action();
        _version = ++_lastVersion;
        Refresh();
    }

    public void Undo()
    {
        if (!_undo.TryPop(out var snapshot)) return;
        _redo.Push(Take());
        Restore(snapshot);
        Notify("Đã hoàn tác");
    }

    public void Redo()
    {
        if (!_redo.TryPop(out var snapshot)) return;
        _undo.Push(Take());
        Restore(snapshot);
        Notify("Đã làm lại");
    }

    /// <summary>Bỏ mọi thay đổi: đủ trang của các file như lúc mới chèn, không trang trắng, không Header / Footer. Hoàn tác được.</summary>
    public void Reset()
    {
        if (!CanReset) return;
        Change(() =>
        {
            Show(_originals);
            _headerFooter = HeaderFooter.Default;
        });
        Notify("Đã đặt lại tài liệu — bấm Hoàn tác để lấy lại");
    }

    private void Show(PageState[] states)
    {
        Pages.Clear();
        foreach (var state in states)
        {
            var item = _items[state.Id];
            item.State = state;
            Pages.Add(item);
        }
    }

    private void Restore(Snapshot snapshot)
    {
        Show(snapshot.Pages);
        _originals = snapshot.Originals;
        _headerFooter = snapshot.HeaderFooter;
        _version = snapshot.Version;
        Refresh();
    }

    /// <summary>Đánh số lại, tính lại header/footer từng trang và các dòng trạng thái.</summary>
    /// <summary>Màu chấm cho từng file nguồn, theo thứ tự file xuất hiện trong tài liệu.</summary>
    private static readonly string[] SourceColors = ["#64B5F6", "#81C784", "#FFB74D", "#BA68C8", "#E57373", "#4DD0E1", "#F06292", "#AED581"];

    private void Refresh()
    {
        // Ghép từ nhiều file thì ghi tên file dưới từng trang để biết trang nào từ file nào
        var sources = Pages.Select(p => p.State.SourcePath).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var several = sources.Count > 1;
        for (var i = 0; i < Pages.Count; i++)
        {
            var page = Pages[i];
            page.Number = i + 1;
            page.Overlay = OverlayFor(_headerFooter, i);
            var source = page.State.SourcePath is { } path ? sources.FindIndex(s => string.Equals(s, path, StringComparison.OrdinalIgnoreCase)) : -1;
            page.SourceLabel = !several ? "" : source < 0 ? "(trang trắng)" : page.FileName;
            page.SourceColor = !several || source < 0 ? "#00000000" : SourceColors[source % SourceColors.Length];
        }
        Sources = !several ? [] : sources.Select((path, i) => new SourceFile(path, Path.GetFileName(path), SourceColors[i % SourceColors.Length],
            Pages.Count(p => string.Equals(p.State.SourcePath, path, StringComparison.OrdinalIgnoreCase)))).ToList();
        Raise(nameof(Sources));
        Raise(nameof(HasSeveralSources));
        var present = Pages.ToHashSet();
        _selection = _selection.Where(present.Contains).ToList();
        if (_current is not null && !present.Contains(_current)) Current = null;
        Raise(nameof(Selection));
        Raise(nameof(HasSelection));
        Raise(nameof(HeaderFooter));
        Raise(nameof(CanUndo));
        Raise(nameof(CanRedo));
        Raise(nameof(CanReset));
        Raise(nameof(IsDirty));
        Raise(nameof(Title));
        Raise(nameof(StatusText));
        // Thứ tự trang vừa đổi: các ô đang thấy có thể là trang khác, chưa có ảnh
        StartThumbnails();
    }

    // ---------- lưu ----------

    public IReadOnlyList<ExportPage> ExportPages(IEnumerable<PageItem> items) =>
        items.Select(item => new ExportPage(item.State, item.Overlay)).ToList();

    /// <summary>File gốc (đã mở hoặc chèn vào) thì không được ghi đè.</summary>
    public bool IsSource(string path) => _sourceFiles.Contains(Path.GetFullPath(path));

    /// <summary>Tên gợi ý khi lưu: tên tài liệu + <paramref name="suffix"/>, thêm số nếu trùng một file gốc.</summary>
    public string SuggestFileName(string suffix)
    {
        var name = DocumentPath is { } path ? Path.GetFileNameWithoutExtension(path) : "document";
        if (name.EndsWith("_編集")) name = name[..^3];
        var folder = Path.GetDirectoryName(DocumentPath) ?? "";
        var suggested = $"{name}{suffix}.pdf";
        for (var i = 2; folder.Length > 0 && IsSource(Path.Combine(folder, suggested)); i++) suggested = $"{name}{suffix}{i}.pdf";
        return suggested;
    }

    public void MarkSaved(string path)
    {
        _savedVersion = _version;
        DocumentPath = Path.GetFullPath(path);
        Refresh();
    }
}
