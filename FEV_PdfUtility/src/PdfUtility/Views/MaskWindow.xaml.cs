using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Fev.PdfUtility.Models;
using Fev.PdfUtility.Services;
using Fev.PdfUtility.ViewModels;

namespace Fev.PdfUtility.Views;

/// <summary>
/// Che nội dung cũ (số trang cũ…): nhiều vùng, mỗi vùng có cách che và phạm vi trang riêng.
/// Vùng được vẽ và lưu trong hộp thoại theo toạ độ trang kết quả (đang thấy); khi áp dụng thì đổi về toạ độ trang nguồn của từng trang.
/// </summary>
public partial class MaskWindow : Window
{
    private const double MinSize = 6;

    private static readonly (MaskMethod Method, string Name, string Note)[] Methods =
    [
        (MaskMethod.EraseText, "Xoá chữ trong vùng", "Xoá thật khỏi nội dung, nền giữ nguyên. Chỉ khi số là chữ."),
        (MaskMethod.FillAround, "Tô theo nền xung quanh", "Lấy màu ở mép vùng, tô chuyển màu mượt."),
        (MaskMethod.CopyNearby, "Lấy nền bên cạnh", "Chép nền trong khung nét đứt đè lên; kéo khung để chọn chỗ."),
        (MaskMethod.Color, "Màu phẳng", "Một màu, chọn hoặc hút màu."),
    ];

    /// <summary>Một vùng trong danh sách.</summary>
    private sealed class Region(int group)
    {
        public int Group { get; } = group;
        /// <summary>Vùng trên trang kết quả có khổ <see cref="Reference"/>.</summary>
        public Rect Area { get; set; }
        public Size Reference { get; set; }
        public MaskMethod Method { get; set; } = MaskMethod.FillAround;
        /// <summary>Khung lấy nền đặt sát phía này (đi theo cỡ vùng); null khi người dùng đã kéo tới chỗ khác.</summary>
        public MaskSide? Side { get; set; } = MaskSide.Left;
        /// <summary>Độ dời tới chỗ lấy nền trên trang kết quả, dùng khi <see cref="Side"/> là null.</summary>
        public Vector Offset { get; set; }
        public string Color { get; set; } = PageMask.White;
        public MaskScope Scope { get; set; }
        /// <summary>Trang (từ 0) của phạm vi "Chỉ trang này".</summary>
        public int Page { get; set; }
        /// <summary>Số trang người dùng gõ cho phạm vi "Các trang đang chọn".</summary>
        public string Range { get; set; } = "";
        /// <summary>
        /// Vùng đã lưu của từng trang (theo Id), dùng nguyên khi chưa dời / đổi cỡ: trang có thể đã bị xoay hay đổi vùng in
        /// sau lần che trước, tính lại từ một trang mẫu sẽ làm lệch vùng của các trang khác.
        /// </summary>
        public Dictionary<int, PageMask> Kept { get; } = [];
        public bool SourceChanged { get; set; }
    }

    private enum DragKind { New, Move, Size, Source }

    private sealed class DragState(DragKind kind, Point start)
    {
        public DragKind Kind { get; } = kind;
        public Point Start { get; } = start;
        public Region? Region { get; set; }
        public Rect From { get; init; }
        public bool West { get; init; }
        public bool North { get; init; }
        public bool Moved { get; set; }
    }

    private readonly MainViewModel _model;
    private readonly IReadOnlyList<PageItem> _pages;
    private readonly List<PageLayout> _layouts;
    private readonly List<int> _selected;
    private readonly List<Region> _regions = [];
    private readonly PageItem _preview;
    /// <summary>Kết quả dò trong từng vùng của từng trang: số đoạn chữ xoá được.</summary>
    private readonly Dictionary<(int Page, string Area), int> _texts = [];
    /// <summary>Vùng trên từng trang có đè lên comment không.</summary>
    private readonly Dictionary<(int Page, string Area), bool> _comments = [];
    private readonly Dictionary<Region, TextBlock> _icons = [];
    private Region? _current;
    private DragState? _drag;
    private Border? _warning;
    private TextBlock? _sizeText;
    private TextBlock? _rangeNote;
    private TextBlock? _sourceText;
    /// <summary>Đang kéo khung lấy nền và đã hít vào hàng / cột của vùng che.</summary>
    private bool _snapRow, _snapColumn;
    private int _index;
    private int _nextGroup = 1;
    private int _checkRequest;
    private int _imageRequest;
    private (int Index, string Key) _imageKey = (-1, "");
    private bool _original;
    private PageZoom? _zoomer;
    private (int Index, string Key) _detailKey = (-1, "");

    public MaskWindow(MainViewModel model, PageItem? start)
    {
        InitializeComponent();
        _model = model;
        _pages = model.Pages.ToList();
        _layouts = _pages.Select(p => PageLayout.Of(p.State)).ToList();
        _selected = model.Selection.Select(p => p.Number - 1).ToList();
        _index = start is null ? 0 : start.Number - 1;
        LoadRegions();
        _preview = new PageItem(_pages[_index].State);
        Preview.Page = _preview;
        Loaded += (_, _) => _ = CheckAsync();
        SetUpZoom();
        RefreshCards();
        RefreshPage();
    }

    /// <summary>Vùng che của từng trang, theo Id trang.</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<PageMask>>? Result { get; private set; }

    /// <summary>Câu báo các trang có vùng "Xoá chữ" mà không có chữ để xoá; rỗng khi không có.</summary>
    public string Missing { get; private set; } = "";

    /// <summary>Đang kiểm tra vùng (để bài thử biết khi nào xong).</summary>
    internal bool IsWorking { get; private set; }

    internal int RegionCount => _regions.Count;

    // ---------- vùng và trang ----------

    private void LoadRegions()
    {
        var groups = _pages.SelectMany((p, i) => (p.State.Masks ?? []).Select(m => (Index: i, Mask: m))).GroupBy(x => x.Mask.Group).OrderBy(g => g.Key);
        var full = _pages.Count(p => !p.State.IsBlank);
        foreach (var group in groups)
        {
            var (index, mask) = group.First();
            var region = new Region(group.Key)
            {
                Area = MaskGeometry.ToFinal(_layouts[index], mask.Area),
                Reference = _layouts[index].Final,
                Method = mask.Method,
                Color = mask.Color,
                Page = index,
                Range = PageNumbers.Format(group.Select(x => x.Index + 1)),
            };
            var offset = MaskGeometry.MapOffset(_layouts[index], mask.Offset, toSource: false);
            region.Offset = offset;
            region.Side = SideOf(region.Area.Size, offset);
            foreach (var (i, m) in group) region.Kept[_pages[i].Id] = m;
            // Tài liệu có thể đã thêm / bớt trang từ lần che trước: phạm vi hiện ra phải đúng với các trang đang bị che
            region.Scope = mask.Scope == MaskScope.All && region.Kept.Count == full ? MaskScope.All
                : mask.Scope == MaskScope.ThisPage && region.Kept.Count == 1 ? MaskScope.ThisPage : MaskScope.Pages;
            _regions.Add(region);
            _nextGroup = Math.Max(_nextGroup, group.Key + 1);
        }
    }

    /// <summary>Các trang (từ 0) mà vùng che; trang trắng không có gì để che nên bỏ. Rỗng khi số trang gõ sai.</summary>
    private List<int> PagesOf(Region region) => (region.Scope switch
    {
        MaskScope.ThisPage => [region.Page],
        MaskScope.All => Enumerable.Range(0, _pages.Count),
        _ => PageNumbers.Parse(region.Range, _pages.Count)?.Select(n => n - 1) ?? [],
    }).Where(i => !_pages[i].State.IsBlank).ToList();

    private bool Applies(Region region, int index) => PagesOf(region).Contains(index);

    private PageMask MaskOn(Region region, int index)
    {
        var layout = _layouts[index];
        region.Kept.TryGetValue(_pages[index].Id, out var kept);
        var final = MaskGeometry.Anchor(region.Area, region.Reference, layout.Final);
        var area = kept?.Area ?? MaskGeometry.ToSource(layout, final);
        var offset = kept is not null && !region.SourceChanged ? kept.Offset
            : MaskGeometry.MapOffset(layout, OffsetOf(region, kept is null ? final.Size : MaskGeometry.ToFinal(layout, area).Size), toSource: true);
        return new PageMask(region.Group, area, region.Method, offset, region.Color, region.Scope);
    }

    private static Vector OffsetOf(Region region, Size size) => region.Side is { } side ? PageMask.Beside(size, side) : region.Offset;

    /// <summary>Phía mà độ dời này đúng là sát cạnh, không thì null.</summary>
    private static MaskSide? SideOf(Size size, Vector offset) =>
        Enum.GetValues<MaskSide>().Cast<MaskSide?>().FirstOrDefault(s => (PageMask.Beside(size, s!.Value) - offset).Length < 0.5);

    /// <summary>Khung lấy nền trên trang kết quả của trang đang xem.</summary>
    private Rect SourceArea(Region region, int index) => MaskGeometry.ToFinal(_layouts[index], MaskOn(region, index).Source);

    /// <summary>Đặt khung lấy nền (cùng cỡ vùng che) theo góc trên-trái, giữ trong trang.</summary>
    private void SetSource(Region region, Point corner)
    {
        var area = FinalArea(region, _index);
        var x = Math.Clamp(corner.X, 0, Math.Max(0, Board.Width - area.Width));
        var y = Math.Clamp(corner.Y, 0, Math.Max(0, Board.Height - area.Height));
        region.Offset = new Point(x, y) - area.TopLeft;
        region.Side = SideOf(area.Size, region.Offset);
        region.SourceChanged = true;
    }

    private Rect FinalArea(Region region, int index) => MaskGeometry.ToFinal(_layouts[index], MaskOn(region, index).Area);

    /// <summary>Đặt lại vùng theo trang đang xem.</summary>
    private void SetArea(Region region, Rect area)
    {
        region.Area = area;
        region.Reference = _layouts[_index].Final;
        region.Kept.Clear();
        // Khung lấy nền đã kéo tự do đi theo vùng che, không để lọt ra ngoài trang
        if (region.Side is null && Applies(region, _index)) SetSource(region, area.TopLeft + region.Offset);
    }

    private List<PageMask>? MasksOn(int index) =>
        _regions.Where(r => Applies(r, index)).Select(r => MaskOn(r, index)).ToList() is { Count: > 0 } list ? list : null;

    private string NameOf(Region region) => $"Vùng {_regions.IndexOf(region) + 1}";

    // ---------- trang xem trước ----------

    private void RefreshPage()
    {
        var page = _pages[_index];
        var size = _layouts[_index].Final;
        Board.Width = size.Width;
        Board.Height = size.Height;
        var state = page.State with { Masks = _original ? null : MasksOn(_index) };
        _preview.Thumbnail = page.Thumbnail;
        _preview.State = state;
        // Sang trang khác hoặc chữ đã xoá khác đi thì ảnh nét đang đặt không còn đúng
        if (_detailKey != (_index, state.EraseKey))
        {
            _detailKey = (_index, state.EraseKey);
            _zoomer?.Invalidate();
        }
        DrawMarks();

        PreviousButton.IsEnabled = NextButton.IsEnabled = _pages.Count > 1;
        PageLabel.Text = $"Trang {_index + 1} / {_pages.Count}";
        var note = "Chưa chọn vùng";
        if (_current is { } region)
        {
            var pages = PagesOf(region);
            var at = pages.IndexOf(_index);
            note = at < 0 ? $"{NameOf(region)} không che trang này"
                : region.Scope == MaskScope.ThisPage ? $"{NameOf(region)} chỉ che trang này"
                : $"{at + 1} / {pages.Count} trang mà {NameOf(region)} che";
        }
        PageNote.Text = $"{(page.State.IsBlank ? "(trang trắng)" : page.FileName)} · {note}";

        UpdateApply();
        // Đang kéo thì chưa dựng lại trang, đợi nhả chuột
        if (_drag is null) _ = LoadImageAsync(state);
    }

    /// <summary>
    /// Che không áp dụng được cho comment, nên có vùng đè lên comment thì chưa cho áp dụng; dòng bên trái nút nói lý do.
    /// Chưa dò xong comment cũng phải đợi, để không lọt.
    /// </summary>
    private void UpdateApply()
    {
        var blocked = _regions.Select(r => (Region: r, Pages: CommentPages(r))).Where(x => x.Pages.Count > 0).ToList();
        var waiting = _regions.Any(r => PagesOf(r).Any(i => !_comments.ContainsKey(CheckKey(i, MaskOn(r, i).Area))));
        ClearButton.IsEnabled = _regions.Count > 0;
        ApplyButton.IsEnabled = blocked.Count == 0 && !waiting && _regions.All(r => PagesOf(r).Count > 0);
        Summary.Foreground = (Brush)FindResource(blocked.Count > 0 ? "Danger" : "Muted");
        if (blocked.Count > 0)
        {
            Summary.Text = $"Chưa áp dụng được: {string.Join(", ", blocked.Select(x => $"{NameOf(x.Region)} (trang {PageNumbers.Format(x.Pages)})"))} đè lên comment";
            return;
        }
        var masked = _regions.SelectMany(PagesOf).Distinct().Count();
        Summary.Text = _regions.Count == 0 ? "Chưa có vùng che"
            : $"{_regions.Count} vùng · che trên {masked} / {_pages.Count} trang" + (waiting && _drag is null ? " · đang kiểm tra comment…" : "");
    }

    /// <summary>Ảnh nét của trang, đã xoá chữ thật. Bỏ kết quả nếu trong lúc vẽ đã sang trang khác hoặc vùng đã đổi.</summary>
    private async Task LoadImageAsync(PageState state)
    {
        var key = (_index, state.EraseKey);
        if (key == _imageKey) return;
        if (_imageKey.Index != _index) Preview.Image = null;
        _imageKey = key;
        var request = ++_imageRequest;
        var image = await _model.Render.SourceAsync(state, 1600);
        if (request == _imageRequest) Preview.Image = image;
    }

    /// <summary>‹ › luôn chạy qua mọi trang, dù đang chọn vùng nào; vùng đang chọn vẫn giữ nguyên.</summary>
    private void Step(int direction)
    {
        _index = (_index + direction + _pages.Count) % _pages.Count;
        RefreshPage();
    }

    private void OnPrevious(object sender, RoutedEventArgs e) => Step(-1);
    private void OnNext(object sender, RoutedEventArgs e) => Step(1);
    private void OnFrames(object sender, RoutedEventArgs e) => DrawMarks();

    private void OnOriginalDown(object sender, MouseButtonEventArgs e) => ShowOriginal(true);
    private void OnOriginalUp(object sender, MouseEventArgs e) => ShowOriginal(false);

    internal void ShowOriginal(bool on)
    {
        if (_original == on) return;
        _original = on;
        RefreshPage();
    }

    /// <summary>Nét khung và chữ không phụ thuộc mức thu phóng của trang.</summary>
    private double Unit => Math.Max(Board.Width, Board.Height) / 800 / ZoomLevel;

    private void DrawMarks()
    {
        Marks.Children.Clear();
        if (_original || FramesBox.IsChecked != true) return;
        var unit = Unit;
        foreach (var region in _regions)
        {
            if (!Applies(region, _index)) continue;
            var area = FinalArea(region, _index);
            var on = region == _current;
            var problem = OnComment(region, _index) ? "đè lên comment" : Problem(region, _index);
            Brush brush = problem.Length > 0 ? (Brush)FindResource("Danger") : (Brush)FindResource("Pick");
            var frame = new Rectangle { Width = area.Width, Height = area.Height, Stroke = brush, StrokeThickness = (on ? 2.2 : 1.4) * unit };
            if (!on) frame.StrokeDashArray = [4, 3];
            Put(frame, area.X, area.Y);
            var label = new Border
            {
                Background = brush,
                CornerRadius = new CornerRadius(3 * unit),
                Padding = new Thickness(5 * unit, unit, 5 * unit, unit),
                Child = new TextBlock { Text = NameOf(region) + (problem.Length > 0 ? " · " + problem : ""), Foreground = Brushes.White, FontSize = 12 * unit, FontWeight = FontWeights.SemiBold },
            };
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var top = area.Y - label.DesiredSize.Height - 3 * unit;
            Put(label, Math.Max(0, Math.Min(area.X, Board.Width - label.DesiredSize.Width)), top >= 0 ? top : area.Bottom + 3 * unit);
            if (!on) continue;
            foreach (var corner in Corners(area))
                Put(new Rectangle { Width = 9 * unit, Height = 9 * unit, Fill = Brushes.White, Stroke = brush, StrokeThickness = 1.4 * unit }, corner.X - 4.5 * unit, corner.Y - 4.5 * unit);
        }

        if (_current is { Method: MaskMethod.CopyNearby } current && Applies(current, _index))
        {
            var area = FinalArea(current, _index);
            var from = SourceArea(current, _index);
            var orange = new SolidColorBrush(Color.FromRgb(0xD9, 0x48, 0x0F));
            Line Guide(double x1, double y1, double x2, double y2) =>
                new() { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = orange, StrokeThickness = unit, StrokeDashArray = [3, 4] };
            if (_snapRow) Put(Guide(0, area.Y + area.Height / 2, Board.Width, area.Y + area.Height / 2), 0, 0);
            if (_snapColumn) Put(Guide(area.X + area.Width / 2, 0, area.X + area.Width / 2, Board.Height), 0, 0);
            Put(new Rectangle { Width = from.Width, Height = from.Height, Stroke = orange, StrokeThickness = 2 * unit, StrokeDashArray = [4, 3] }, from.X, from.Y);
            var tag = new Border
            {
                Background = orange,
                CornerRadius = new CornerRadius(3 * unit),
                Padding = new Thickness(5 * unit, unit, 5 * unit, unit),
                Child = new TextBlock { Text = "Lấy nền", Foreground = Brushes.White, FontSize = 12 * unit, FontWeight = FontWeights.SemiBold },
            };
            // Nhãn nằm dưới khung, để không đè lên nhãn của vùng che khi hai khung ngang hàng
            tag.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var below = from.Bottom + 3 * unit;
            Put(tag, Math.Max(0, Math.Min(from.X, Board.Width - tag.DesiredSize.Width)), below + tag.DesiredSize.Height <= Board.Height ? below : from.Y - tag.DesiredSize.Height - 3 * unit);
        }

        void Put(UIElement element, double x, double y)
        {
            Canvas.SetLeft(element, x);
            Canvas.SetTop(element, y);
            Marks.Children.Add(element);
        }
    }

    private static Point[] Corners(Rect r) => [r.TopLeft, r.TopRight, r.BottomLeft, r.BottomRight];

    // ---------- phóng to để xem ----------

    private void SetUpZoom() => _zoomer = new PageZoom(Scroller, Zoomer, Preview, _model.Render, FitButton, Badge, BadgeText)
    {
        Busy = () => _drag is not null,
        // Nét khung và chữ giữ nguyên cỡ trên màn hình
        Changed = DrawMarks,
    };

    internal double Zoom => ZoomLevel;
    private double ZoomLevel => _zoomer?.Zoom ?? 1;

    /// <summary>Phóng to / thu nhỏ, giữ nguyên chỗ đang nằm dưới <paramref name="at"/> (trong khung xem).</summary>
    internal void ZoomTo(double zoom, Point at) => _zoomer?.ZoomTo(zoom, at);

    // ---------- chuột trên trang ----------

    private Point At(MouseEventArgs e)
    {
        var p = e.GetPosition(Board);
        return new Point(Math.Clamp(p.X, 0, Board.Width), Math.Clamp(p.Y, 0, Board.Height));
    }

    /// <summary>Góc của vùng đang chọn nằm dưới chuột: (phía trái, phía trên).</summary>
    private (bool West, bool North)? CornerAt(Point p)
    {
        if (_current is not { } region || !Applies(region, _index)) return null;
        var area = FinalArea(region, _index);
        foreach (var corner in Corners(area))
            if (Math.Abs(p.X - corner.X) <= 8 * Unit && Math.Abs(p.Y - corner.Y) <= 8 * Unit) return (corner.X == area.Left, corner.Y == area.Top);
        return null;
    }

    /// <summary>Chuột nằm trên khung lấy nền đang hiện của vùng đang chọn.</summary>
    private bool OnSource(Point p) => FramesBox.IsChecked == true && _current is { Method: MaskMethod.CopyNearby } region && Applies(region, _index)
        && SourceArea(region, _index).Contains(p);

    private Region? RegionAt(Point p) => _regions.LastOrDefault(r => Applies(r, _index) && FinalArea(r, _index).Contains(p));

    private void OnBoardDown(object sender, MouseButtonEventArgs e)
    {
        PointerDown(At(e));
        if (_drag is not null) Board.CaptureMouse();
        e.Handled = true;
    }

    private void OnBoardMove(object sender, MouseEventArgs e)
    {
        var p = At(e);
        if (_drag is not null) PointerMove(p);
        else
            Board.Cursor = CornerAt(p) is { } c ? (c.West == c.North ? Cursors.SizeNWSE : Cursors.SizeNESW) : OnSource(p) || RegionAt(p) is not null ? Cursors.SizeAll : Cursors.Cross;
    }

    private void OnBoardUp(object sender, MouseButtonEventArgs e)
    {
        PointerUp();
        Board.ReleaseMouseCapture();
    }

    private void OnBoardLost(object sender, MouseEventArgs e) => PointerUp();

    internal void PointerDown(Point p)
    {
        // Rời ô số trang đang gõ
        Focus();
        if (_pages[_index].State.IsBlank) return;
        if (CornerAt(p) is { } corner && _current is { } region)
        {
            _drag = new DragState(DragKind.Size, p) { Region = region, From = FinalArea(region, _index), West = corner.West, North = corner.North };
            return;
        }
        if (OnSource(p))
        {
            _drag = new DragState(DragKind.Source, p) { Region = _current, From = SourceArea(_current!, _index) };
            return;
        }
        if (RegionAt(p) is { } hit)
        {
            _drag = new DragState(DragKind.Move, p) { Region = hit, From = FinalArea(hit, _index) };
            Select(hit);
            return;
        }
        _drag = new DragState(DragKind.New, p);
    }

    internal void PointerMove(Point p)
    {
        if (_drag is not { } drag) return;
        double dx = p.X - drag.Start.X, dy = p.Y - drag.Start.Y, W = Board.Width, H = Board.Height;
        // Bấm chọn mà chuột hơi rung thì chưa coi là kéo
        if (!drag.Moved && Math.Abs(dx) < 3 * Unit && Math.Abs(dy) < 3 * Unit) return;
        drag.Moved = true;
        var from = drag.From;
        switch (drag.Kind)
        {
            case DragKind.New:
                if (drag.Region is null)
                {
                    var several = _selected.Count > 1 && _selected.Contains(_index);
                    drag.Region = new Region(_nextGroup++)
                    {
                        Page = _index,
                        Scope = several ? MaskScope.Pages : MaskScope.ThisPage,
                        Range = several ? PageNumbers.Format(_selected.Select(i => i + 1)) : "",
                    };
                    _regions.Add(drag.Region);
                    _current = drag.Region;
                    SetArea(drag.Region, new Rect(drag.Start, p));
                    RefreshCards();
                }
                SetArea(drag.Region, new Rect(drag.Start, p));
                break;
            case DragKind.Move:
                SetArea(drag.Region!, new Rect(Math.Clamp(from.X + dx, 0, Math.Max(0, W - from.Width)), Math.Clamp(from.Y + dy, 0, Math.Max(0, H - from.Height)), from.Width, from.Height));
                break;
            case DragKind.Source:
                // Gần ngang hàng / thẳng cột với vùng che thì hít vào, để đường kẻ và hoạ tiết không bị lệch
                var area = FinalArea(drag.Region!, _index);
                double x = from.X + dx, y = from.Y + dy;
                if (_snapRow = Math.Abs(y - area.Y) < 7 * Unit) y = area.Y;
                if (_snapColumn = Math.Abs(x - area.X) < 7 * Unit) x = area.X;
                SetSource(drag.Region!, new Point(x, y));
                break;
            default:
                double left = from.Left, top = from.Top, right = from.Right, bottom = from.Bottom;
                if (drag.West) left = Math.Min(right - MinSize / ZoomLevel, left + dx);
                else right = Math.Max(left + MinSize / ZoomLevel, right + dx);
                if (drag.North) top = Math.Min(bottom - MinSize / ZoomLevel, top + dy);
                else bottom = Math.Max(top + MinSize / ZoomLevel, bottom + dy);
                SetArea(drag.Region!, new Rect(new Point(left, top), new Point(right, bottom)));
                break;
        }
        if (_sizeText is not null && drag.Region == _current) _sizeText.Text = SizeText(drag.Region!);
        if (_sourceText is not null && drag.Region == _current) _sourceText.Text = SourceText(drag.Region!);
        RefreshPage();
    }

    internal void PointerUp()
    {
        if (_drag is not { } drag) return;
        _drag = null;
        _snapRow = _snapColumn = false;
        // Bỏ chọn các nút đặt nhanh khi khung đã ở chỗ khác
        if (drag.Kind == DragKind.Source) RefreshCards();
        if (drag.Kind == DragKind.New)
        {
            if (drag.Region is null) _current = null;
            else if (drag.Region.Area.Width < MinSize / ZoomLevel || drag.Region.Area.Height < MinSize / ZoomLevel)
            {
                _regions.Remove(drag.Region);
                _current = null;
            }
            RefreshCards();
        }
        RefreshPage();
        _ = CheckAsync();
    }

    // ---------- danh sách vùng ----------

    private void Select(Region region)
    {
        if (_current != region)
        {
            _current = region;
            RefreshCards();
        }
        ShowPageOf(region);
        RefreshPage();
    }

    /// <summary>Trang đang xem không thuộc vùng thì chuyển tới trang đầu của vùng.</summary>
    private void ShowPageOf(Region region)
    {
        if (!Applies(region, _index) && PagesOf(region) is { Count: > 0 } pages) _index = pages[0];
    }

    /// <summary>Sau khi đổi cách che / phạm vi của vùng: dựng lại thẻ, trang xem và kiểm tra lại.</summary>
    private void Changed(Region region)
    {
        ShowPageOf(region);
        RefreshCards();
        RefreshPage();
        _ = CheckAsync();
    }

    private static string SizeText(Region region)
    {
        static string Mm(double v) => Math.Round(v / Papers.Mm).ToString(CultureInfo.InvariantCulture);
        return $"X {Mm(region.Area.X)} · Y {Mm(region.Area.Y)} · {Mm(region.Area.Width)} × {Mm(region.Area.Height)} mm";
    }

    private string SourceText(Region region)
    {
        var offset = SourceArea(region, _index).TopLeft - FinalArea(region, _index).TopLeft;
        var parts = new List<string>();
        var x = Math.Round(offset.X / Papers.Mm);
        var y = Math.Round(offset.Y / Papers.Mm);
        if (x != 0) parts.Add($"{(x < 0 ? "trái" : "phải")} {Math.Abs(x)} mm");
        if (y != 0) parts.Add($"{(y < 0 ? "trên" : "dưới")} {Math.Abs(y)} mm");
        return $"Đang lấy nền: {(parts.Count > 0 ? string.Join(", ", parts) : "tại chỗ")} so với vùng che";
    }

    private string ScopeText(Region region) => region.Scope switch
    {
        MaskScope.ThisPage => $"Chỉ trang {region.Page + 1}",
        MaskScope.All => "Tất cả trang",
        _ => PagesOf(region) is { Count: > 0 } pages ? $"Trang {PageNumbers.Format(pages.Select(i => i + 1))}" : "Chưa có trang",
    };

    private TextBlock Text(string text, double size = 12, string brush = "Muted") =>
        new() { Text = text, FontSize = size, Foreground = (Brush)FindResource(brush), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

    private Button SmallButton(string text, Action click)
    {
        var button = new Button { Content = text, Style = (Style)FindResource("Chip") };
        button.Click += (_, _) => click();
        return button;
    }

    private RadioButton ChipRadio(string text, string group, bool on, Action pick)
    {
        var chip = new RadioButton { Content = text, GroupName = group, IsChecked = on, Style = (Style)FindResource("ChipRadio") };
        chip.Checked += (_, _) => pick();
        return chip;
    }

    private void RefreshCards()
    {
        Cards.Children.Clear();
        _icons.Clear();
        _warning = null;
        _sizeText = _rangeNote = _sourceText = null;
        if (_regions.Count == 0)
        {
            var empty = Text("Chưa có vùng che.\nKéo chuột trên trang bên trái để thêm vùng.", 13);
            empty.TextAlignment = TextAlignment.Center;
            Cards.Children.Add(new Border { BorderBrush = (Brush)FindResource("Edge"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(16), Child = empty });
            return;
        }
        foreach (var region in _regions)
        {
            var on = region == _current;
            var card = new Border
            {
                Tag = region.Group,
                Background = Brushes.White,
                BorderBrush = (Brush)FindResource(on ? "Accent" : "Line"),
                BorderThickness = new Thickness(on ? 2 : 1),
                CornerRadius = new CornerRadius(8),
                Padding = on ? new Thickness(9, 7, 9, 9) : new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 6),
            };
            var icon = new TextBlock { Text = " ⚠", Foreground = (Brush)FindResource("Danger"), FontWeight = FontWeights.Bold, ToolTip = "Có trang cần xem lại", VerticalAlignment = VerticalAlignment.Center };
            _icons[region] = icon;
            var head = new DockPanel();
            var name = new TextBlock { Text = NameOf(region), FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            head.Children.Add(name);
            head.Children.Add(icon);
            if (on)
            {
                var delete = SmallButton("Xoá vùng", () =>
                {
                    _regions.Remove(region);
                    _current = null;
                    RefreshCards();
                    RefreshPage();
                });
                DockPanel.SetDock(delete, Dock.Right);
                head.Children.Add(delete);
                _sizeText = Text(SizeText(region));
                _sizeText.Margin = new Thickness(8, 0, 0, 0);
                head.Children.Add(_sizeText);
                card.Child = OpenCard(region, head);
            }
            else
            {
                var summary = Text($"· {Methods.First(m => m.Method == region.Method).Name} · {ScopeText(region)}");
                summary.Margin = new Thickness(6, 0, 0, 0);
                head.Children.Add(summary);
                card.Child = head;
                card.Cursor = Cursors.Hand;
                card.MouseLeftButtonUp += (_, _) => Select(region);
            }
            Cards.Children.Add(card);
        }
        UpdateWarnings();
    }

    private StackPanel OpenCard(Region region, DockPanel head)
    {
        var body = new StackPanel();
        body.Children.Add(head);
        body.Children.Add(new TextBlock { Text = "Cách che", Style = (Style)FindResource("Label") });
        foreach (var (method, name, note) in Methods)
        {
            var content = new StackPanel();
            content.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold });
            content.Children.Add(Text(note));
            var choice = new RadioButton { Content = content, GroupName = "Method", IsChecked = region.Method == method, Margin = new Thickness(0, 3, 0, 3), Tag = method };
            System.Windows.Automation.AutomationProperties.SetName(choice, name);
            choice.Checked += (_, _) =>
            {
                region.Method = method;
                Changed(region);
            };
            body.Children.Add(choice);
            if (region.Method == method && Extra(region) is { } extra) body.Children.Add(extra);
        }

        body.Children.Add(new TextBlock { Text = "Áp dụng cho", Style = (Style)FindResource("Label") });
        var scopes = new WrapPanel();
        foreach (var (scope, name) in new[] { (MaskScope.ThisPage, "Chỉ trang này"), (MaskScope.Pages, "Các trang đang chọn"), (MaskScope.All, "Tất cả trang") })
            scopes.Children.Add(ChipRadio(name, "MaskScope", region.Scope == scope, () => SetScope(region, scope)));
        body.Children.Add(scopes);
        body.Children.Add(ScopeDetail(region));

        _warning = new Border { Background = new SolidColorBrush(Color.FromRgb(0xFB, 0xE3, 0xE1)), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 8, 0, 0), Child = Text("", 12, "Danger") };
        body.Children.Add(_warning);
        return body;
    }

    private WrapPanel? Extra(Region region)
    {
        var row = new WrapPanel { Margin = new Thickness(20, 2, 0, 4) };
        if (region.Method == MaskMethod.CopyNearby)
        {
            var label = Text("Đặt nhanh:");
            label.Margin = new Thickness(0, 0, 6, 0);
            row.Children.Add(label);
            foreach (var (side, name) in new[] { (MaskSide.Left, "← Trái"), (MaskSide.Right, "Phải →"), (MaskSide.Up, "↑ Trên"), (MaskSide.Down, "↓ Dưới") })
                row.Children.Add(ChipRadio(name, "MaskSide", region.Side == side, () =>
                {
                    region.Side = side;
                    region.SourceChanged = true;
                    Changed(region);
                }));
            _sourceText = Text(SourceText(region));
            _sourceText.Margin = new Thickness(0, 4, 0, 0);
            _sourceText.Width = 330;
            row.Children.Add(_sourceText);
            return row;
        }
        if (region.Method != MaskMethod.Color) return null;
        // Ba thao tác tách rời: ống hút, bảng chọn màu, trắng. Màu đang dùng là trắng thì viền ở nút Trắng, không thì ở ô Tuỳ chọn
        var white = string.Equals(region.Color, PageMask.White, StringComparison.OrdinalIgnoreCase);
        var (r, g, b) = PageMask.ParseColor(region.Color);
        const double gap = 28;

        var drop = new Button { Style = (Style)FindResource("IconChip") };
        Glyph.SetData(drop, (Geometry)FindResource("IconDrop"));
        drop.ToolTip = "Bấm rồi bấm vào chỗ bất kỳ trên màn hình để lấy màu";
        AutomationProperties.SetName(drop, "Hút màu");
        drop.Click += (_, _) => DropColor(region);
        row.Children.Add(drop);

        var custom = Text("Tuỳ chọn");
        custom.Margin = new Thickness(gap, 0, 8, 0);
        custom.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(custom);

        var swatch = new Border { Width = 18, Height = 16, Background = new SolidColorBrush(Color.FromRgb(r, g, b)), BorderBrush = (Brush)FindResource("Edge"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2) };
        _customColor = new Button { Content = swatch, Style = (Style)FindResource("Chip"), Width = 32, Padding = new Thickness(0), Margin = new Thickness(0), ToolTip = "Chọn màu khác" };
        AutomationProperties.SetName(_customColor, "Tuỳ chọn màu");
        _customColor.Click += (_, _) => TogglePicker(region);
        row.Children.Add(_customColor);

        var plain = SmallButton("Trắng", () => Use(region, PageMask.White));
        plain.Margin = new Thickness(gap, 0, 0, 0);
        plain.Background = Brushes.White;
        row.Children.Add(plain);

        var picked = white ? plain : _customColor;
        picked.BorderBrush = (Brush)FindResource("Pick");
        picked.BorderThickness = new Thickness(2);
        return row;
    }

    // ---------- chọn màu ----------

    private Button? _customColor;
    private Popup? _colorPopup;
    private ColorPicker? _picker;
    private Region? _coloring;

    internal ColorPicker? Picker => _picker;
    internal bool PickerOpen => _colorPopup?.IsOpen == true;

    private void Use(Region region, string color)
    {
        region.Color = color;
        Changed(region);
    }

    private void DropColor(Region region)
    {
        ClosePicker();
        ColorDropWindow.Start(color =>
        {
            if (color is not null && IsLoaded) Use(region, color);
        });
    }

    /// <summary>
    /// Bảng chọn màu nằm ngoài các thẻ vùng: mỗi lần đổi màu các thẻ được dựng lại, bảng phải còn nguyên để kéo tiếp.
    /// </summary>
    private void TogglePicker(Region region)
    {
        if (PickerOpen)
        {
            ClosePicker();
            return;
        }
        if (_colorPopup is null)
        {
            _picker = new ColorPicker();
            _picker.Picked += color =>
            {
                if (_coloring is { } target && _regions.Contains(target)) Use(target, color);
            };
            _picker.EyeDrop += () =>
            {
                if (_coloring is { } target) DropColor(target);
            };
            _colorPopup = new Popup { Child = _picker, AllowsTransparency = true, Placement = PlacementMode.Relative, StaysOpen = true };
            // Bấm ra ngoài, nhấn Esc, chuyển sang cửa sổ khác hay dời cửa sổ thì đóng bảng
            PreviewMouseDown += (_, e) =>
            {
                if (PickerOpen && !(e.OriginalSource is Visual source && _customColor is not null && (source == _customColor || _customColor.IsAncestorOf(source)))) ClosePicker();
            };
            PreviewKeyDown += OnPickerKey;
            _picker.PreviewKeyDown += OnPickerKey;
            Deactivated += (_, _) => ClosePicker();
            LocationChanged += (_, _) => ClosePicker();
            Closed += (_, _) => ClosePicker();
        }
        _coloring = region;
        _picker!.Load(region.Color);
        var button = _customColor!;
        _colorPopup.PlacementTarget = this;
        var at = button.TranslatePoint(new Point(0, button.ActualHeight + 4), this);
        (_colorPopup.HorizontalOffset, _colorPopup.VerticalOffset) = (at.X, at.Y);
        _colorPopup.IsOpen = true;
        _picker.Focus();
    }

    private void ClosePicker()
    {
        if (_colorPopup is not null) _colorPopup.IsOpen = false;
    }

    private void OnPickerKey(object sender, KeyEventArgs e)
    {
        // Esc đóng bảng màu trước, chưa đóng cửa sổ Che
        if (e.Key != Key.Escape || !PickerOpen) return;
        ClosePicker();
        e.Handled = true;
    }

    private void SetScope(Region region, MaskScope scope)
    {
        if (scope == MaskScope.ThisPage) region.Page = _index;
        // Chưa có danh sách trang thì lấy các trang đang chọn ở cửa sổ chính
        if (scope == MaskScope.Pages && PageNumbers.Parse(region.Range, _pages.Count) is null)
            region.Range = PageNumbers.Format((_selected.Count > 0 ? _selected : [_index]).Select(i => i + 1));
        region.Scope = scope;
        Changed(region);
    }

    private UIElement ScopeDetail(Region region)
    {
        if (region.Scope == MaskScope.ThisPage) return Text($"Chỉ che trang {region.Page + 1} ({_pages[region.Page].FileName}).");
        if (region.Scope == MaskScope.All) return Text($"Che cùng vị trí trên cả {PagesOf(region).Count} trang.");

        var panel = new StackPanel();
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
        var label = Text("Trang", 13, "Ink");
        label.Margin = new Thickness(0, 0, 6, 0);
        row.Children.Add(label);
        var box = new TextBox { Text = region.Range, Width = 190, Style = (Style)FindResource("Field") };
        System.Windows.Automation.AutomationProperties.SetName(box, "Các trang cần che");
        row.Children.Add(box);
        _rangeNote = Text("");
        _rangeNote.Margin = new Thickness(8, 0, 0, 0);
        row.Children.Add(_rangeNote);
        ShowRange(region);
        box.TextChanged += (_, _) =>
        {
            region.Range = box.Text;
            ShowRange(region);
            ShowPageOf(region);
            RefreshPage();
            _ = CheckAsync();
        };
        panel.Children.Add(row);

        void Use(IEnumerable<int> pages)
        {
            region.Range = PageNumbers.Format(pages.Select(i => i + 1));
            Changed(region);
        }
        var quick = new WrapPanel();
        foreach (var file in Files())
        {
            var chip = SmallButton(System.IO.Path.GetFileName(file.Path), () => Use(file.Pages));
            chip.ToolTip = "Che trên mọi trang của file này";
            quick.Children.Add(chip);
        }
        if (_selected.Count > 0) quick.Children.Add(SmallButton("Đang chọn ở cửa sổ chính", () => Use(_selected)));
        panel.Children.Add(quick);
        return panel;
    }

    private void ShowRange(Region region)
    {
        if (_rangeNote is null) return;
        var count = PagesOf(region).Count;
        _rangeNote.Text = count > 0 ? $"{count} trang" : $"Gõ số trang 1–{_pages.Count}, vd: 1-3, 6";
        _rangeNote.Foreground = (Brush)FindResource(count > 0 ? "Muted" : "Danger");
    }

    /// <summary>Các file nguồn theo thứ tự xuất hiện, và các trang (từ 0) của từng file.</summary>
    private List<(string Path, List<int> Pages)> Files() => Enumerable.Range(0, _pages.Count).Where(i => !_pages[i].State.IsBlank)
        .GroupBy(i => _pages[i].State.SourcePath!, StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, g.ToList())).ToList();

    // ---------- kiểm tra vùng ----------

    private static (int, string) CheckKey(int index, Rect area) => (index, area.ToString(CultureInfo.InvariantCulture));

    /// <summary>Lý do vùng không che được trên trang; rỗng khi che được (hoặc chưa kiểm tra xong).</summary>
    private string Problem(Region region, int index)
    {
        var mask = MaskOn(region, index);
        if (region.Method == MaskMethod.EraseText)
            return _texts.TryGetValue(CheckKey(index, mask.Area), out var text) && text <= 0 ? "không xoá được" : "";
        if (region.Method != MaskMethod.CopyNearby) return "";
        var page = new Rect(_pages[index].State.SourceSize);
        page.Inflate(0.5, 0.5);
        if (!page.Contains(mask.Source)) return OutsidePage;
        var shared = Rect.Intersect(mask.Source, mask.Area);
        return !shared.IsEmpty && shared.Width > 0.5 && shared.Height > 0.5 ? "khung lấy nền đè lên vùng" : "";
    }

    private const string OutsidePage = "mảng nền ra ngoài trang";

    private bool OnComment(Region region, int index) => _comments.TryGetValue(CheckKey(index, MaskOn(region, index).Area), out var on) && on;

    /// <summary>Các trang (từ 1) mà vùng đè lên comment, theo kết quả đã dò.</summary>
    private List<int> CommentPages(Region region) => PagesOf(region).Where(i => OnComment(region, i)).Select(i => i + 1).ToList();

    /// <summary>
    /// Dò từng vùng trên từng trang, trang đang xem trước. Dò comment cho hết các trang rồi mới dò chữ: nút Áp dụng đợi kết quả comment,
    /// còn dò chữ chậm hơn nhiều. Vùng đổi giữa chừng thì lần dò cũ dừng.
    /// </summary>
    private async Task CheckAsync()
    {
        var request = ++_checkRequest;
        IsWorking = true;
        var work = _regions.SelectMany(r => PagesOf(r).Select(i => (Index: i, MaskOn(r, i).Area))).OrderBy(w => w.Index == _index ? 0 : 1).ToList();
        if (!await Each(_comments, _model.Render.HasCommentAsync)) return;
        Show();
        if (!await Each(_texts, _model.Render.CountTextAsync)) return;
        IsWorking = false;
        Show();

        async Task<bool> Each<T>(Dictionary<(int, string), T> results, Func<PageState, Rect, Task<T>> ask)
        {
            foreach (var (index, area) in work)
            {
                var key = CheckKey(index, area);
                if (results.ContainsKey(key)) continue;
                results[key] = await ask(_pages[index].State, area);
                if (request != _checkRequest) return false;
                if (index == _index) Show();
            }
            return true;
        }

        void Show()
        {
            UpdateWarnings();
            DrawMarks();
            UpdateApply();
        }
    }
    private string WarningOf(Region region)
    {
        var pages = PagesOf(region);
        var lines = new List<string>();
        var bad = pages.Where(i => Problem(region, i).Length > 0).Select(i => i + 1).ToList();
        if (bad.Count > 0 && region.Method == MaskMethod.EraseText)
            lines.Add($"Trang {PageNumbers.Format(bad)}: không xoá được, vì vùng không có chữ hoặc số nằm trong ảnh. Chọn “Tô theo nền xung quanh”, hoặc tách các trang đó ra một vùng riêng.");
        else if (bad.Count > 0)
        {
            var outside = bad.Where(n => Problem(region, n - 1) == OutsidePage).ToList();
            if (outside.Count > 0)
                lines.Add($"Trang {PageNumbers.Format(outside)}: mảng nền lấy về nằm ngoài trang, sẽ tô theo nền xung quanh. Hãy kéo khung lấy nền vào trong trang.");
            if (bad.Except(outside).ToList() is { Count: > 0 } over)
                lines.Add($"Trang {PageNumbers.Format(over)}: khung lấy nền đè lên vùng che, nội dung cũ có thể bị chép lại. Hãy kéo khung ra chỗ nền trống.");
        }
        if (CommentPages(region) is { Count: > 0 } comments)
            lines.Add($"Trang {PageNumbers.Format(comments)}: vùng đè lên comment. Che không áp dụng được cho comment, nên chưa thể Áp dụng. Hãy dời, thu nhỏ hoặc xoá vùng" + (pages.Count > 1 ? ", hoặc bỏ các trang này khỏi vùng." : "."));
        return string.Join("\n", lines);
    }

    private void UpdateWarnings()
    {
        foreach (var (region, icon) in _icons)
        {
            var text = WarningOf(region);
            icon.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (region != _current || _warning is null) continue;
            _warning.Visibility = icon.Visibility;
            ((TextBlock)_warning.Child).Text = text;
        }
    }

    // ---------- kết thúc ----------

    private void OnClear(object sender, RoutedEventArgs e)
    {
        _regions.Clear();
        _current = null;
        RefreshCards();
        RefreshPage();
    }

    /// <summary>Vùng che của từng trang (theo Id trang) theo các vùng đang có.</summary>
    internal Dictionary<int, IReadOnlyList<PageMask>> Build()
    {
        var result = new Dictionary<int, IReadOnlyList<PageMask>>();
        for (var i = 0; i < _pages.Count; i++)
            if (MasksOn(i) is { } masks) result[_pages[i].Id] = masks;
        return result;
    }

    private void OnApply(object sender, RoutedEventArgs e)
    {
        var missing = _regions.Where(r => r.Method == MaskMethod.EraseText)
            .SelectMany(r => PagesOf(r).Where(i => Problem(r, i).Length > 0)).Select(i => i + 1).ToList();
        if (missing.Count > 0) Missing = $"Trang {PageNumbers.Format(missing)}: không xoá được chữ (số nằm trong ảnh), nội dung cũ vẫn còn";
        Result = Build();
        DialogResult = true;
    }
}
