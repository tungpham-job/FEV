using System.Windows;
using Fev.BugReport.Capture;
using Fev.BugReport.Models;
using Fev.BugReport.Mvvm;

namespace Fev.BugReport.Editing;

public enum Tool { Pick, Rect, Arrow, Text, Number, Mask, Crop }

public enum LayerMove { Top, Up, Down, Bottom }

/// <summary>Logic sửa ảnh, không phụ thuộc giao diện. Mọi điểm truyền vào là điểm ảnh của ảnh gốc.</summary>
public sealed class ShotEditorModel : ObservableObject
{
    private Shot? _shot;
    private ShotImage? _image;
    private Tool _tool = Tool.Pick;
    private int[] _picked = [];
    private int[] _pickedBefore = [];
    private int _hit = -1;
    private int _grip = -1;
    private Point? _from;
    private Point _to;
    private string? _preview;
    private (bool Undo, bool Redo, int Kinds) _can;
    private bool _startStreak;
    private Rect? _cropBox;
    private (int Handle, Point From, Rect Box)? _cropDrag;

    /// <summary>Khung cắt nhỏ nhất, tính bằng điểm ảnh của ảnh gốc.</summary>
    public const double MinCrop = 10;

    /// <summary>Tay nắm khung cắt: 0-7 là góc trái trên rồi theo chiều kim đồng hồ, 8 là dời cả khung, 9 là đang vẽ khung mới.</summary>
    private const int MoveBox = 8, NewBox = 9;

    public ShotEditorModel()
    {
        UndoCommand = new RelayCommand(Undo, () => Typing is not null || _shot?.CanUndo == true);
        RedoCommand = new RelayCommand(Redo, () => Typing is null && _shot?.CanRedo == true);
        PickCommands = Enum.GetValues<MarkKind>().ToDictionary(k => k, k => new RelayCommand(() => PickKind(k), () => OfKind(k).Length > 0));
        RotateLeftCommand = new RelayCommand(() => Rotate(-90), () => _image is not null);
        RotateRightCommand = new RelayCommand(() => Rotate(90), () => _image is not null);
    }

    /// <summary>Xoay cả ảnh 90° ngược, cùng chiều kim đồng hồ (nút Xoay trái, Xoay phải).</summary>
    public RelayCommand RotateLeftCommand { get; }
    public RelayCommand RotateRightCommand { get; }

    /// <summary>Có gì cần vẽ lại.</summary>
    public event Action? Changed;

    /// <summary>Vừa chọn hình bằng nút ngoài ảnh, vùng ảnh cần nhận phím để Delete có tác dụng.</summary>
    public event Action? FocusWanted;

    public RelayCommand UndoCommand { get; }
    public RelayCommand RedoCommand { get; }

    /// <summary>Chọn hết các hình cùng loại; nút mờ khi ảnh không có hình loại đó.</summary>
    public Dictionary<MarkKind, RelayCommand> PickCommands { get; }

    public ShotImage? Image => _image;
    public bool HasImage => _image is not null;

    /// <summary>Số điểm trên màn hình ứng với một điểm ảnh, để độ nhạy của chuột không đổi khi ảnh bị thu nhỏ.</summary>
    public double ViewScale { get; set; } = 1;

    public Tool Tool
    {
        get => _tool;
        set
        {
            EndTyping(keep: true);
            EndPreview(keep: true);
            _from = null;
            _picked = [];
            _startStreak = false;
            Set(ref _tool, value);
            ResetCrop();
            Refresh();
        }
    }

    /// <summary>Hình đang chọn; null khi không chọn hoặc chọn nhiều hình.</summary>
    public Mark? SelectedMark => _picked.Length == 1 ? _shot!.State.Marks[_picked[0]] : null;

    /// <summary>Các hình đang chọn, đúng như đang hiển thị.</summary>
    public Mark[] SelectedMarks
    {
        get
        {
            if (Typing is not null || _picked.Length == 0) return [];
            var marks = Shown.Marks;
            return [.. _picked.Select(i => marks[i])];
        }
    }

    /// <summary>Loại hình mà thanh sửa đang phục vụ. Null khi không chọn gì hoặc chọn khác loại.</summary>
    public MarkKind? StyleKind
    {
        get
        {
            var kinds = SelectedMarks.Select(m => m.Kind).Distinct().ToList();
            return kinds.Count == 1 ? kinds[0] : null;
        }
    }

    /// <summary>Câu hỏi trước khi xoá các hình đang chọn.</summary>
    public string DeleteQuestion
    {
        get
        {
            var kinds = SelectedMarks.Select(m => m.Kind).Distinct().ToList();
            var name = kinds.Count != 1 ? "hình" : kinds[0] switch
            {
                MarkKind.Rect => "khung",
                MarkKind.Arrow => "mũi tên",
                MarkKind.Text => "chữ",
                MarkKind.Number => "số",
                _ => "vùng che",
            };
            return _picked.Length == 1 ? $"Xoá {name} đang chọn?" : $"Xoá {_picked.Length} {name} đang chọn?";
        }
    }

    /// <summary>Đang gõ chữ trên ảnh: vị trí ô nhập và nội dung hiện tại. Index -1 là chữ mới.</summary>
    public (int Index, Point At, string Text)? Typing { get; private set; }

    /// <summary>Trạng thái để hiển thị, gồm cả hình đang kéo dở.</summary>
    public ShotState Shown
    {
        get
        {
            if (_shot is null) return ShotState.Empty;
            var state = _shot.State;
            // Đang cắt thì hiện cả ảnh gốc, để nới rộng được phần đã cắt trước đó
            if (Tool == Tool.Crop) return state with { Crop = null };
            if (Typing is { Index: >= 0 } typing) return state with { Marks = Without(state.Marks, typing.Index) };
            if (_preview is { } color) return state with { Marks = Restyled(state.Marks, m => Painted(m, color)) };
            if (_from is not { } from) return state;
            if (Tool == Tool.Pick) return state with { Marks = Dragged(state.Marks, from) };
            return DragKind is { } kind ? state with { Marks = Inserted(state, NewMark(kind, from, _to)) } : state;
        }
    }

    /// <summary>Khung cắt đang chờ xác nhận, toạ độ ảnh gốc. Chỉ cắt thật khi gọi ConfirmCrop.</summary>
    public Rect? CropArea => Tool == Tool.Crop ? _cropBox : null;

    /// <summary>Đang kéo khung cắt; lúc này ẩn nút xác nhận để không vướng tay.</summary>
    public bool IsCropDragging => _cropDrag is not null;

    public static Point[] CropHandles(Rect box) =>
    [
        box.TopLeft, new(box.X + box.Width / 2, box.Top), box.TopRight, new(box.Right, box.Y + box.Height / 2),
        box.BottomRight, new(box.X + box.Width / 2, box.Bottom), box.BottomLeft, new(box.Left, box.Y + box.Height / 2),
    ];

    /// <summary>Tay nắm khung cắt dưới chuột: góc trước, rồi tới bất kỳ chỗ nào trên cạnh, bên trong là dời khung; -1 là ngoài khung.</summary>
    public int CropHandleAt(Point point)
    {
        if (CropArea is not { } box) return -1;
        var reach = 10 / ViewScale;
        // Khung hẹp thì hai cạnh cùng trong tầm với: lấy cạnh gần chuột hơn
        double toLeft = Math.Abs(point.X - box.Left), toRight = Math.Abs(point.X - box.Right);
        double toTop = Math.Abs(point.Y - box.Top), toBottom = Math.Abs(point.Y - box.Bottom);
        bool left = toLeft <= reach && toLeft <= toRight, right = toRight <= reach && toRight < toLeft;
        bool top = toTop <= reach && toTop <= toBottom, bottom = toBottom <= reach && toBottom < toTop;
        bool acrossX = point.X >= box.Left - reach && point.X <= box.Right + reach, acrossY = point.Y >= box.Top - reach && point.Y <= box.Bottom + reach;
        if (top && left) return 0;
        if (top && right) return 2;
        if (bottom && right) return 4;
        if (bottom && left) return 6;
        if (top && acrossX) return 1;
        if (right && acrossY) return 3;
        if (bottom && acrossX) return 5;
        if (left && acrossY) return 7;
        return box.Contains(point) ? MoveBox : -1;
    }

    /// <summary>Cắt theo khung đang chờ rồi quay về công cụ Chọn. Khung bằng cả ảnh là bỏ cắt.</summary>
    public void ConfirmCrop()
    {
        if (_shot is null || _image is null || CropArea is not { } box) return;
        int left = (int)Math.Round(box.Left), top = (int)Math.Round(box.Top);
        var crop = new PixelRect(left, top, (int)Math.Round(box.Right) - left, (int)Math.Round(box.Bottom) - top);
        PixelRect? next = crop == new PixelRect(0, 0, _image.Width, _image.Height) ? null : crop;
        _cropBox = null;
        _cropDrag = null;
        if (next != _shot.State.Crop) Commit(_shot.State with { Crop = next });
        Set(ref _tool, Tool.Pick, nameof(Tool));
        Refresh();
    }

    /// <summary>Bỏ khung cắt, ảnh giữ nguyên, quay về công cụ Chọn.</summary>
    public void CancelCrop()
    {
        if (Tool == Tool.Crop) Tool = Tool.Pick;
    }

    /// <summary>Thanh sửa hiện phần Lớp: khi đang chọn một hay nhiều hình, kể cả khác loại.</summary>
    public bool ShowsLayer => Tool == Tool.Pick && Typing is null && _picked.Length > 0;

    /// <summary>Còn hình chưa chọn nằm trên một hình đang chọn.</summary>
    public bool CanRaise => ShowsLayer && _picked.Any(i => Enumerable.Range(i + 1, _shot!.State.Marks.Length - i - 1).Any(j => !_picked.Contains(j)));

    /// <summary>Còn hình chưa chọn nằm dưới một hình đang chọn.</summary>
    public bool CanLower => ShowsLayer && _picked.Any(i => Enumerable.Range(0, i).Any(j => !_picked.Contains(j)));

    /// <summary>Đổi lớp các hình đang chọn, giữ nguyên thứ tự giữa chúng. Số thứ tự của các số không đổi.</summary>
    public void MoveLayer(LayerMove move)
    {
        if (_shot is null || !(move is LayerMove.Top or LayerMove.Up ? CanRaise : CanLower)) return;
        EndPreview(keep: true);
        var state = _shot.State;
        var labels = ShotPainter.NumberLabels(state.Marks, 1);
        // Ghi lại thứ tự đặt số trước khi đổi chỗ, để số hiện trên ảnh không đổi theo lớp
        var items = state.Marks.Select((m, i) => (Mark: m.Kind == MarkKind.Number ? m with { Seq = labels[i] } : m, Picked: _picked.Contains(i))).ToList();
        switch (move)
        {
            case LayerMove.Top:
                items = [.. items.Where(x => !x.Picked), .. items.Where(x => x.Picked)];
                break;
            case LayerMove.Bottom:
                items = [.. items.Where(x => x.Picked), .. items.Where(x => !x.Picked)];
                break;
            case LayerMove.Up:
                for (var i = items.Count - 2; i >= 0; i--)
                    if (items[i].Picked && !items[i + 1].Picked) (items[i], items[i + 1]) = (items[i + 1], items[i]);
                break;
            default:
                for (var i = 1; i < items.Count; i++)
                    if (items[i].Picked && !items[i - 1].Picked) (items[i], items[i - 1]) = (items[i - 1], items[i]);
                break;
        }
        Commit(state with { Marks = [.. items.Select(x => x.Mark)] });
        _picked = [.. Enumerable.Range(0, items.Count).Where(i => items[i].Picked)];
        Refresh();
    }

    /// <summary>Số bắt đầu của ảnh đang sửa.</summary>
    public int NumberStart => _shot?.State.NumberStart ?? 1;

    /// <summary>Số cuối cùng của ảnh đứng trước có số, do danh sách ảnh cung cấp.</summary>
    public Func<int?>? PreviousNumber { get; set; }

    /// <summary>Số bắt đầu để nối tiếp ảnh đứng trước; null khi phía trước không có ảnh nào có số.</summary>
    public int? ContinueNumber => PreviousNumber?.Invoke() is { } last ? last + 1 : null;

    /// <summary>Thanh sửa hiện phần số bắt đầu: khi đang dùng công cụ Số hoặc đang chọn số.</summary>
    public bool ShowsNumberStart => _shot is not null && Typing is null && (Tool == Tool.Number || (Tool == Tool.Pick && StyleKind == MarkKind.Number));

    /// <summary>Đổi số bắt đầu. Bấm liên tiếp chỉ thành một bước hoàn tác.</summary>
    public void SetNumberStart(int start)
    {
        if (_shot is null) return;
        start = Math.Clamp(start, 1, 999);
        if (start == _shot.State.NumberStart) return;
        var next = _shot.State with { NumberStart = start };
        if (_startStreak) _shot.Amend(next);
        else
        {
            _shot.Apply(next);
            _startStreak = true;
        }
        Refresh();
    }

    /// <summary>Khung nét đứt quanh từng hình đang chọn.</summary>
    public Rect[] Outlines => [.. SelectedMarks.Select(m => ShotPainter.BoundsOf(m, Unit))];

    /// <summary>
    /// Các điểm kéo để đổi cỡ, chỉ có khi chọn đúng một hình. Khung và vùng che: bốn góc; mũi tên: hai đầu;
    /// chữ: góc phải dưới; số thì không có. Trừ mũi tên, các điểm nằm ngoài hình một chút để không che nội dung.
    /// </summary>
    public Point[] Grips
    {
        get
        {
            if (Tool != Tool.Pick || SelectedMarks is not [var mark]) return [];
            var gap = 5 / ViewScale;
            double left = mark.X1 <= mark.X2 ? -gap : gap, top = mark.Y1 <= mark.Y2 ? -gap : gap;
            switch (mark.Kind)
            {
                case MarkKind.Number:
                    return [];
                case MarkKind.Arrow:
                    return [new(mark.X1, mark.Y1), new(mark.X2, mark.Y2)];
                case MarkKind.Text:
                    return [ShotPainter.BoundsOf(mark, Unit).BottomRight + new Vector(gap, gap)];
                default:
                    return [new(mark.X1 + left, mark.Y1 + top), new(mark.X2 - left, mark.Y1 + top), new(mark.X1 + left, mark.Y2 - top), new(mark.X2 - left, mark.Y2 - top)];
            }
        }
    }

    /// <summary>Điểm kéo tại vị trí này, hoặc -1. Bên trong hình thì luôn là di chuyển, để hình nhỏ vẫn kéo đi được.</summary>
    public int GripAt(Point point)
    {
        var grips = Grips;
        if (grips.Length == 0) return -1;
        var reach = 9 / ViewScale;
        if (SelectedMark!.Kind == MarkKind.Arrow) reach = Math.Min(reach, (grips[1] - grips[0]).Length / 3);
        else if (ShotPainter.BoundsOf(SelectedMark, Unit).Contains(point)) return -1;
        return Array.FindIndex(grips, g => (g - point).Length <= reach);
    }

    public bool CanDeleteMark => Typing is null && _from is null && _picked.Length > 0;

    private double Unit => _image is null ? 1 : ShotPainter.UnitOf(_image.Width, _image.Height);

    private MarkKind? DragKind => Tool switch
    {
        Tool.Rect => MarkKind.Rect,
        Tool.Arrow => MarkKind.Arrow,
        Tool.Mask => MarkKind.Mask,
        _ => null,
    };

    /// <summary>Đổi sang ảnh khác. Chữ đang gõ dở được giữ lại ở ảnh cũ.</summary>
    public void Open(Shot? shot, ShotImage? image)
    {
        EndTyping(keep: true);
        EndPreview(keep: true);
        _shot = image is null ? null : shot;
        _image = image;
        _imageRotation = _shot?.State.Rotation ?? 0;
        _picked = [];
        _from = null;
        _startStreak = false;
        UseLayers();
        ResetCrop();
        Raise(nameof(HasImage));
        Refresh();
    }

    /// <summary>Nhấn chuột. <paramref name="more"/> là đang giữ Ctrl hoặc Shift để chọn thêm hay bỏ bớt hình.</summary>
    public void Down(Point point, bool more = false)
    {
        if (_shot is null || Typing is not null) return;
        EndPreview(keep: true);
        _startStreak = false;
        if (Tool == Tool.Crop)
        {
            var handle = CropHandleAt(point);
            if (handle < 0)
            {
                point = ClampToImage(point);
                _cropBox = new Rect(point, point);
                handle = NewBox;
            }
            _cropDrag = (handle, point, _cropBox!.Value);
            Refresh();
            return;
        }
        _pickedBefore = _picked;
        _grip = Tool == Tool.Pick && !more ? GripAt(point) : -1;
        // Điểm kéo có thể nằm ngoài mép ảnh, nên giữ vị trí thật để hình không bị giật khi bắt đầu kéo
        if (_grip < 0) point = Clamp(point);
        if (Tool != Tool.Pick) _picked = [];
        else if (_grip < 0)
        {
            _hit = Hit(point);
            if (more)
            {
                if (_hit >= 0) _picked = _picked.Contains(_hit) ? [.. _picked.Where(i => i != _hit)] : [.. _picked, _hit];
                Refresh();
                return;
            }
            // Kéo một hình trong nhóm đang chọn là di chuyển cả nhóm
            if (!_picked.Contains(_hit)) _picked = _hit < 0 ? [] : [_hit];
        }
        _from = _to = point;
        Refresh();
    }

    public void Move(Point point)
    {
        if (_cropDrag is { } drag)
        {
            _cropBox = Dragged(drag, point);
            Refresh();
            return;
        }
        if (_from is null) return;
        _to = _grip < 0 ? Clamp(point) : point;
        Refresh();
    }

    /// <summary>Bỏ thao tác kéo dở, ví dụ khi cửa sổ khác chiếm chuột.</summary>
    public void Cancel()
    {
        if (_cropDrag is { } drag)
        {
            _cropDrag = null;
            _cropBox = drag.Handle == NewBox ? null : drag.Box;
            Refresh();
            return;
        }
        if (_from is null) return;
        _from = null;
        Refresh();
    }

    public void Up(Point point)
    {
        if (_cropDrag is { } drag)
        {
            _cropBox = Dragged(drag, point);
            _cropDrag = null;
            // Bấm mà không kéo thì không có khung; khung quá nhỏ thì giữ khung cũ
            if (_cropBox is { } box && (box.Width < MinCrop || box.Height < MinCrop)) _cropBox = drag.Handle == NewBox ? null : drag.Box;
            Refresh();
            return;
        }
        if (_shot is null || _from is not { } from) return;
        var to = _to = _grip < 0 ? Clamp(point) : point;
        _from = null;
        var marks = _shot.State.Marks;
        var far = (to - from).Length * ViewScale;
        double width = Math.Abs(to.X - from.X), height = Math.Abs(to.Y - from.Y);
        switch (Tool)
        {
            case Tool.Text:
                Typing = (-1, to, "");
                break;
            case Tool.Number:
                // Số mới cùng màu với số vừa đặt trên ảnh này, và đứng sau mọi số đã có
                var numbers = marks.Where(m => m.Kind == MarkKind.Number).ToList();
                Add(new Mark(MarkKind.Number, to.X, to.Y, Color: numbers.LastOrDefault()?.Color ?? "", Seq: numbers.Select(m => m.Seq).DefaultIfEmpty(0).Max() + 1));
                break;
            case Tool.Pick when _picked.Length > 0:
                if (far > 3)
                {
                    var moved = Dragged(marks, from);
                    if (_grip < 0 || IsLargeEnough(moved[_picked[0]])) Commit(_shot.State with { Marks = moved });
                }
                else if (_grip < 0)
                {
                    _picked = [_hit];
                    if (_pickedBefore is [var before] && before == _hit && marks[_hit] is { Kind: MarkKind.Text } mark) Typing = (_hit, new Point(mark.X1, mark.Y1), mark.Text);
                }
                break;

            case Tool.Arrow when far > 8:
            case Tool.Rect or Tool.Mask when far > 8 && width >= 3 && height >= 3:
                Add(NewMark(DragKind!.Value, from, to));
                break;
        }
        Refresh();
    }

    public void TypeText(string text)
    {
        if (Typing is { } typing) Typing = typing with { Text = text };
    }

    /// <summary>Kết thúc gõ chữ. Để trống khi sửa chữ cũ nghĩa là xoá chữ đó.</summary>
    public void EndTyping(bool keep)
    {
        if (_shot is null || Typing is not { } typing) return;
        Typing = null;
        _picked = typing.Index < 0 ? [] : [typing.Index];
        var text = typing.Text.Trim();
        var marks = _shot.State.Marks;
        if (keep && typing.Index < 0 && text.Length > 0) Add(new Mark(MarkKind.Text, typing.At.X, typing.At.Y, Text: text, Edge: TextEdge.White));
        else if (keep && typing.Index >= 0 && text.Length == 0) DeleteMark();
        else if (keep && typing.Index >= 0 && text != marks[typing.Index].Text)
            Commit(_shot.State with { Marks = Replace(marks, typing.Index, marks[typing.Index] with { Text = text }) });
        Set(ref _tool, Tool.Pick, nameof(Tool));
        Refresh();
    }

    public void DeleteMark()
    {
        if (_shot is null || _picked.Length == 0) return;
        _preview = null;
        Commit(_shot.State with { Marks = [.. _shot.State.Marks.Where((_, i) => !_picked.Contains(i))] });
        _picked = [];
        Refresh();
    }

    /// <summary>Bỏ chọn mọi hình (phím Esc, hoặc khi chọn sang đối tượng khác như đoạn video).</summary>
    public void PickNone()
    {
        if (_picked.Length == 0) return;
        _picked = [];
        Refresh();
    }

    /// <summary>Chọn đúng một hình (chuyển sang công cụ Chọn để sửa được ngay).</summary>
    public void PickOnly(int index)
    {
        if (_shot is null || index < 0 || index >= _shot.State.Marks.Length) return;
        if (Tool != Tool.Pick) Tool = Tool.Pick;
        if (_picked is [var only] && only == index) return;
        _picked = [index];
        Refresh();
    }

    /// <summary>Chọn mọi hình cùng loại còn nhìn thấy trên ảnh; hình nằm hẳn ngoài phần đã cắt thì bỏ qua.</summary>
    public void PickKind(MarkKind kind)
    {
        if (_shot is null) return;
        Tool = Tool.Pick;
        _picked = OfKind(kind);
        Refresh();
        FocusWanted?.Invoke();
    }

    /// <summary>Đổi màu các hình đang chọn. Vùng pixel được đổi màu thì thành vùng tô kín.</summary>
    public void SetColor(string color) => Restyle(m => Painted(m, color));

    public void SetSize(double size) => Restyle(m => m with { Size = size });

    public void SetPixel(bool isPixel) => Restyle(m => m with { IsPixel = isPixel });

    public void SetEdge(TextEdge edge) => Restyle(m => m with { Edge = edge });

    /// <summary>Cho xem thử màu khi còn đang kéo trong bảng màu; chỉ thành một bước hoàn tác khi chốt.</summary>
    public void Preview(string color)
    {
        if (StyleKind is null) return;
        _preview = color;
        Refresh();
    }

    public void EndPreview(bool keep)
    {
        if (_preview is not { } color) return;
        _preview = null;
        if (keep) SetColor(color);
        else Refresh();
    }

    /// <summary>
    /// Xoay cả ảnh 90° (dương là chiều kim đồng hồ). Hình vẽ, vùng che, khung cắt xoay theo; một bước hoàn tác.
    /// Ảnh đang sửa được đọc lại theo chiều mới, file gốc không đổi.
    /// </summary>
    public void Rotate(int degrees)
    {
        if (_shot is null || _image is null) return;
        EndTyping(keep: true);
        EndPreview(keep: true);
        _from = null;
        _picked = [];
        var state = _shot.State;
        int width = _image.Width, height = _image.Height;
        var unit = Unit;
        Mark Move(Mark mark)
        {
            var box = mark.Kind == MarkKind.Text ? ShotPainter.BoundsOf(mark, unit) : default;
            return Turn.Marked(mark, width, height, degrees, box.Width, box.Height);
        }
        Commit(state with
        {
            Rotation = Turn.Normalize(state.Rotation + degrees),
            Marks = [.. state.Marks.Select(Move)],
            Crop = state.Crop is { } crop ? Turn.Crop(crop, width, height, degrees) : null,
        });
        SyncImage();
        ResetCrop();
        Refresh();
    }

    /// <summary>Ảnh đang sửa phải theo đúng góc xoay của trạng thái (sau khi xoay, hoàn tác, làm lại).</summary>
    private void SyncImage()
    {
        if (_shot is null || _image is null) return;
        if (_shot.State.Rotation == _imageRotation) return;
        _image = _shot.LoadFull() ?? _image;
        _imageRotation = _shot.State.Rotation;
        Raise(nameof(Image));
    }

    private int _imageRotation;

    public void Undo()
    {
        EndTyping(keep: false);
        EndPreview(keep: false);
        _from = null;
        _picked = [];
        _startStreak = false;
        _shot?.Undo();
        SyncImage();
        UseLayers();
        ResetCrop();
        Refresh();
    }

    public void Redo()
    {
        if (_shot is null || Typing is not null) return;
        EndPreview(keep: false);
        _from = null;
        _picked = [];
        _startStreak = false;
        _shot.Redo();
        SyncImage();
        UseLayers();
        ResetCrop();
        Refresh();
    }

    private void Commit(ShotState next)
    {
        _startStreak = false;
        _shot!.Apply(next);
    }

    /// <summary>Vùng che mới có màu xám; hình khác để trống màu là màu mặc định của loại.</summary>
    private static Mark NewMark(MarkKind kind, Point from, Point to) =>
        new(kind, from.X, from.Y, to.X, to.Y, Color: kind == MarkKind.Mask ? MarkColor.ToHex(MarkColor.Gray) : "");

    /// <summary>Vào công cụ Cắt khi ảnh đã cắt thì hiện lại khung cũ để chỉnh tiếp.</summary>
    private void ResetCrop()
    {
        _cropDrag = null;
        _cropBox = Tool == Tool.Crop && _shot?.State.Crop is not null && _image is not null && ShotPainter.Visible(_image, _shot.State) is var area
            ? new Rect(area.X, area.Y, area.Width, area.Height)
            : null;
    }

    private Rect Dragged((int Handle, Point From, Rect Box) drag, Point point)
    {
        var whole = new Rect(0, 0, _image!.Width, _image.Height);
        var box = drag.Box;
        double dx = point.X - drag.From.X, dy = point.Y - drag.From.Y;
        switch (drag.Handle)
        {
            case NewBox:
                return new Rect(drag.From, ClampToImage(point));
            case MoveBox:
                return new Rect(Math.Clamp(box.X + dx, 0, whole.Width - box.Width), Math.Clamp(box.Y + dy, 0, whole.Height - box.Height), box.Width, box.Height);
        }
        double left = box.Left, top = box.Top, right = box.Right, bottom = box.Bottom;
        var handle = drag.Handle;
        if (handle is 0 or 6 or 7) left = Math.Clamp(box.Left + dx, 0, right - MinCrop);
        if (handle is 2 or 3 or 4) right = Math.Clamp(box.Right + dx, left + MinCrop, whole.Right);
        if (handle is 0 or 1 or 2) top = Math.Clamp(box.Top + dy, 0, bottom - MinCrop);
        if (handle is 4 or 5 or 6) bottom = Math.Clamp(box.Bottom + dy, top + MinCrop, whole.Bottom);
        return new Rect(new Point(left, top), new Point(right, bottom));
    }

    private Point ClampToImage(Point point) => new(Math.Clamp(point.X, 0, _image!.Width), Math.Clamp(point.Y, 0, _image.Height));

    private void Add(Mark mark)
    {
        var state = _shot!.State;
        var at = InsertIndex(state, mark);
        Commit(state with { Marks = Inserted(state, mark) });
        _picked = [at];
    }

    /// <summary>Vùng che mới nằm ngay trên các vùng che ở đáy, dưới mọi hình vẽ; hình khác lên trên cùng.</summary>
    private static int InsertIndex(ShotState state, Mark mark) =>
        mark.Kind == MarkKind.Mask && state.Layered ? state.Marks.TakeWhile(m => m.Kind == MarkKind.Mask).Count() : state.Marks.Length;

    private static Mark[] Inserted(ShotState state, Mark mark)
    {
        var at = InsertIndex(state, mark);
        return [.. state.Marks[..at], mark, .. state.Marks[at..]];
    }

    /// <summary>
    /// Ảnh của bản cũ vẽ vùng che trước mọi hình. Đưa vùng che xuống đầu danh sách để vẽ theo lớp mà vẫn y như cũ.
    /// Không tính là một bước hoàn tác và không tự ghi file. Phần sửa không đọc được thì để nguyên.
    /// </summary>
    private void UseLayers()
    {
        if (_shot is not { EditUnreadable: false, State.Layered: false } shot) return;
        var marks = shot.State.Marks;
        shot.Upgrade(shot.State with
        {
            Layered = true,
            Marks = [.. marks.Where(m => m is { Kind: MarkKind.Mask, IsPixel: true }), .. marks.Where(m => m is { Kind: MarkKind.Mask, IsPixel: false }), .. marks.Where(m => m.Kind != MarkKind.Mask)],
        });
    }

    private void Restyle(Func<Mark, Mark> change)
    {
        if (_shot is null || StyleKind is null) return;
        _preview = null;
        var marks = Restyled(_shot.State.Marks, change);
        if (!marks.SequenceEqual(_shot.State.Marks)) Commit(_shot.State with { Marks = marks });
        Refresh();
    }

    private Mark[] Restyled(Mark[] marks, Func<Mark, Mark> change) => [.. marks.Select((m, i) => _picked.Contains(i) ? change(m) : m)];

    /// <summary>Màu mặc định thì để trống, giống hình vừa vẽ.</summary>
    private static Mark Painted(Mark mark, string color) =>
        mark with { Color = color == MarkColor.ToHex(MarkColor.DefaultOf(mark.Kind)) ? "" : color, IsPixel = false };

    private int[] OfKind(MarkKind kind)
    {
        if (_shot is null) return [];
        var area = ShotPainter.Visible(_image!, _shot.State);
        var visible = new Rect(area.X, area.Y, area.Width, area.Height);
        var marks = _shot.State.Marks;
        return [.. Enumerable.Range(0, marks.Length).Where(i => marks[i].Kind == kind && ShotPainter.BoundsOf(marks[i], Unit).IntersectsWith(visible))];
    }

    /// <summary>Các hình sau khi kéo từ điểm bắt đầu đến vị trí chuột hiện tại.</summary>
    private Mark[] Dragged(Mark[] marks, Point from)
    {
        var way = _to - from;
        return Restyled(marks, m => _grip < 0 ? m.Shift(way.X, way.Y) : Resized(m, from));
    }

    private Mark Resized(Mark mark, Point from)
    {
        if (mark.Kind == MarkKind.Text)
        {
            var origin = new Point(mark.X1, mark.Y1);
            var old = from - origin;
            return mark with { Size = Math.Clamp(mark.Size * Vector.Multiply(_to - origin, old) / old.LengthSquared, 0.5, 6) };
        }
        var isArrow = mark.Kind == MarkKind.Arrow;
        bool right = (_grip & 1) != 0, bottom = isArrow ? right : (_grip & 2) != 0;
        var corner = Clamp(new Point(right ? mark.X2 : mark.X1, bottom ? mark.Y2 : mark.Y1) + (_to - from));
        mark = right ? mark with { X2 = corner.X } : mark with { X1 = corner.X };
        return bottom ? mark with { Y2 = corner.Y } : mark with { Y1 = corner.Y };
    }

    /// <summary>Hình bị kéo nhỏ quá sẽ không thấy và không chọn lại được, nên bỏ lần kéo đó.</summary>
    private bool IsLargeEnough(Mark mark)
    {
        double width = Math.Abs(mark.X2 - mark.X1), height = Math.Abs(mark.Y2 - mark.Y1);
        return mark.Kind switch
        {
            MarkKind.Text => true,
            MarkKind.Arrow => new Vector(width, height).Length * ViewScale > 8,
            _ => width >= 3 && height >= 3,
        };
    }

    /// <summary>Hình nhỏ nhất tại điểm này, để chọn được hình nằm trong khung lớn.</summary>
    private int Hit(Point point)
    {
        var best = -1;
        var size = double.PositiveInfinity;
        var slack = 8 / ViewScale;
        for (var i = 0; i < _shot!.State.Marks.Length; i++)
        {
            var bounds = ShotPainter.BoundsOf(_shot.State.Marks[i], Unit);
            var area = bounds.Width * bounds.Height;
            bounds.Inflate(slack, slack);
            if (!bounds.Contains(point) || area > size) continue;
            best = i;
            size = area;
        }
        return best;
    }

    private Point Clamp(Point point)
    {
        var area = ShotPainter.Visible(_image!, _shot!.State);
        return new Point(Math.Clamp(point.X, area.X, area.Right), Math.Clamp(point.Y, area.Y, area.Bottom));
    }

    private void Refresh()
    {
        Changed?.Invoke();
        // WPF chỉ tự hỏi lại nút khi có chuột hoặc phím, còn ảnh có thể vào bằng phím tắt toàn hệ thống
        var kinds = PickCommands.Where(p => p.Value.CanExecute(null)).Sum(p => 1 << (int)p.Key);
        var can = (UndoCommand.CanExecute(null), RedoCommand.CanExecute(null), kinds);
        if (can == _can) return;
        _can = can;
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    private static Mark[] Replace(Mark[] marks, int index, Mark mark)
    {
        var copy = (Mark[])marks.Clone();
        copy[index] = mark;
        return copy;
    }

    private static Mark[] Without(Mark[] marks, int index) => [.. marks[..index], .. marks[(index + 1)..]];
}
