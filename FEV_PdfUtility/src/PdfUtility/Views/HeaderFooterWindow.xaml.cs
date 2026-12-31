using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Fev.PdfUtility.Models;
using Fev.PdfUtility.ViewModels;

namespace Fev.PdfUtility.Views;

/// <summary>Đặt header/footer cho cả tài liệu, xem trước ngay trên từng trang.</summary>
public partial class HeaderFooterWindow : Window
{
    private static readonly string[] SideNames = ["Trên", "Dưới", "Trái", "Phải"];
    private static readonly Brush LongText = new SolidColorBrush(Color.FromRgb(0x8A, 0x4B, 0x00));
    private static readonly Brush ZoneOn = new SolidColorBrush(Color.FromArgb(0x24, 0x1F, 0x6F, 0xEB));
    private static readonly double[] Sizes = [8, 9, 10, 11, 12, 14, 16, 18];
    private readonly MainViewModel _model;
    private readonly TextBox[] _slots;
    private readonly PageItem _preview;
    /// <summary>Bốn ô số và bốn vạch lề, cùng thứ tự <see cref="SideNames"/>.</summary>
    private readonly TextBox[] _marginBoxes;
    private readonly MarginLine[] _lines;
    private readonly double[] _margins;
    private int _drag = -1;
    /// <summary>6 vị trí trên hình trang, bấm vào là chọn ô.</summary>
    private readonly Border[] _zones;
    /// <summary>Sáu nút đưa nội dung vào ô; Tag là mẫu, chữ trên nút là kết quả ở trang đang xem.</summary>
    private readonly Button[] _adds;
    /// <summary>-1: chưa chọn ô nào (lúc mới mở cửa sổ).</summary>
    private int _selected = -1;
    private DateStyle _dateStyle;
    private int[] _skipHeader, _skipFooter;
    private int _index;
    private int _imageRequest;
    private PageZoom? _zoomer;
    internal double Zoom => _zoomer?.Zoom ?? 1;
    internal void ZoomTo(double zoom, Point at) => _zoomer?.ZoomTo(zoom, at);
    private bool _loading = true;

    public HeaderFooterWindow(MainViewModel model, PageItem? start)
    {
        InitializeComponent();
        // Màn hình thấp thì không để hàng nút cuối nằm ngoài màn hình; cột phải tự cuộn
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        _model = model;
        _slots = [Slot0, Slot1, Slot2, Slot3, Slot4, Slot5];
        _adds = [AddPageTotal, AddPage, AddDash, AddP, AddDate, AddFile];
        _index = start is null ? Math.Min(1, model.Pages.Count - 1) : start.Number - 1;
        _preview = new PageItem(model.Pages[_index].State);
        Preview.Page = _preview;

        var hf = model.HeaderFooter;
        for (var i = 0; i < 6; i++)
        {
            var slot = _slots[i];
            slot.Text = hf.Slots[i];
            slot.ToolTip = HeaderFooter.SlotNames[i] + ": gõ chữ bất kỳ, kèm mã {P} số trang · {N} tổng trang · {D} ngày · {F} tên file";
            var index = i;
            slot.GotKeyboardFocus += (_, _) => Select(index);
            slot.TextChanged += (_, _) => Refresh();
        }
        foreach (var size in Sizes) FontSizeBox.Items.Add(size.ToString(CultureInfo.InvariantCulture));
        FontSizeBox.Text = hf.FontSize.ToString(CultureInfo.InvariantCulture);
        FontSizeBox.SelectionChanged += (_, _) => Dispatcher.BeginInvoke(Refresh);
        FontSizeBox.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => Refresh()));

        _dateStyle = hf.DateStyle;
        StartBox.Text = hf.StartNumber.ToString();
        // Bớt trang sau khi đặt thì bỏ các số nay đã vượt quá số trang, để ô không báo sai ngay khi mở
        _skipHeader = hf.SkipHeader.Where(p => p <= model.Pages.Count).ToArray();
        _skipFooter = hf.SkipFooter.Where(p => p <= model.Pages.Count).ToArray();
        SkipHeaderBox.Text = PageNumbers.Format(_skipHeader);
        SkipFooterBox.Text = PageNumbers.Format(_skipFooter);
        DateBox.SelectedDate = hf.Date;
        ShowDateStyles();
        DateStyleBox.SelectionChanged += (_, _) =>
        {
            if (_loading || DateStyleBox.SelectedIndex < 0) return;
            _dateStyle = (DateStyle)DateStyleBox.SelectedIndex;
            Refresh();
        };

        ShowFileNames();
        FileBox.SelectionChanged += (_, _) =>
        {
            // Dòng đầu: mỗi trang in tên file của chính nó ({F}); các dòng sau: ghi đúng tên đã chọn
            AddFile.Tag = FileBox.SelectedIndex > 0 ? (string)FileBox.SelectedItem : PerPageCode;
            if (!_loading) ShowSelection();
        };

        _marginBoxes = [TopBox, BottomBox, LeftBox, RightBox];
        _margins = [hf.Margins.Top, hf.Margins.Bottom, hf.Margins.Left, hf.Margins.Right];
        _zones = Enumerable.Range(0, 6).Select(MakeZone).ToArray();
        _lines = Enumerable.Range(0, 4).Select(MakeLine).ToArray();
        ShowMargins();
        DefaultMarginsButton.ToolTip = $"Trái {PageMargins.Default.Left} mm, ba cạnh còn lại {PageMargins.Default.Top} mm";
        foreach (var box in _marginBoxes) box.TextChanged += (_, _) => Refresh();
        PreviewHost.SizeChanged += (_, _) => PlaceLines();
        // Cuộn / thu phóng mà chuột đứng yên vẫn phải đổi con trỏ
        Scroller.ScrollChanged += (_, _) => UpdateMoveCursor(Mouse.GetPosition(PreviewHost));
        _zoomer = new PageZoom(Scroller, PreviewHost, Preview, model.Render, ZoomFitButton, Badge, BadgeText)
        {
            Busy = () => _drag >= 0 || _grab is not null,
        };

        StartBox.TextChanged += (_, _) => Refresh();
        SkipHeaderBox.TextChanged += (_, _) => Refresh();
        SkipFooterBox.TextChanged += (_, _) => Refresh();
        DateBox.SelectedDateChanged += (_, _) =>
        {
            ShowDateStyles();
            Refresh();
        };

        InitShift(hf.Shift);

        _loading = false;
        Refresh();
        LoadSharpImage();
    }

    /// <summary>Header/footer đã chọn; Enabled = false khi bấm "Bỏ Header / Footer".</summary>
    public HeaderFooter? Result { get; private set; }

    /// <summary>Danh sách kiểu ngày ghi theo ngày đang chọn, cùng thứ tự <see cref="DateStyle"/>.</summary>
    private void ShowDateStyles()
    {
        var loading = _loading;
        _loading = true;
        var hf = HeaderFooter.Default with { Date = DateBox.SelectedDate ?? DateTime.Today };
        DateStyleBox.Items.Clear();
        foreach (var style in Enum.GetValues<DateStyle>()) DateStyleBox.Items.Add((hf with { DateStyle = style }).DateText);
        DateStyleBox.SelectedIndex = (int)_dateStyle;
        _loading = loading;
    }

    private const string PerPageCode = "{F}";
    private const string PerPageChoice = "Theo từng trang (tự đổi)";

    /// <summary>Danh sách của dòng Tên file: theo từng trang, rồi tên các file đang được chèn (theo thứ tự trang).</summary>
    private void ShowFileNames()
    {
        FileBox.Items.Add(PerPageChoice);
        foreach (var name in _model.Pages.Select(p => p.FileName).Where(n => n.Length > 0).Distinct()) FileBox.Items.Add(name);
        FileBox.SelectedIndex = 0;
    }

    private double ReadFontSize()
    {
        var text = FontSizeBox.Text.Trim().Replace(',', '.');
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var size) ? Math.Clamp(size, 5, 72) : 12;
    }

    private HeaderFooter Read() => new(
        true,
        _slots.Select(s => s.Text).ToArray(),
        ReadFontSize(),
        int.TryParse(StartBox.Text.Trim(), out var start) && start >= 1 ? start : 1,
        _skipHeader,
        _skipFooter,
        _dateStyle,
        DateBox.SelectedDate ?? DateTime.Today,
        new PageMargins(_margins[0], _margins[1], _margins[2], _margins[3]),
        ReadShift());

    private void Refresh()
    {
        if (_loading) return;
        var wrongMargins = ReadMargins();
        var wrongSkips = ReadSkips();
        var wrongScale = !ReadScale();
        ApplyButton.IsEnabled = wrongMargins.Count + wrongSkips.Count == 0 && !wrongScale;
        var hf = Read();
        var page = _model.Pages[_index];
        _preview.State = page.State;
        _preview.Thumbnail = page.Thumbnail;
        _preview.Overlay = _model.OverlayFor(hf, _index);
        PreviewLabel.Text = $"Trang {_index + 1} / {_model.Pages.Count} · {_preview.SizeName}{MoveText()}";
        CenterButton.IsEnabled = _moveX != 0 || _moveY != 0;
        DateSet.Opacity = hf.Slots.Any(s => s.Contains("{D}")) ? 1 : 0.55;
        // Như Kiểu ngày: mờ khi chưa ô nào có tên file (mã {F} hoặc một tên trong danh sách), vẫn chọn được trước khi bấm +
        FileBox.Opacity = hf.Slots.Any(s => s.Contains(PerPageCode) || FileBox.Items.Cast<string>().Skip(1).Any(s.Contains)) ? 1 : 0.55;
        ShowNote(hf, wrongMargins, wrongSkips);
        if (wrongScale) (NoteText.Text, NoteText.Foreground) = ("Tỷ lệ trang gốc: gõ số từ 50 đến 100", (Brush)FindResource("Danger"));
        ShowSelection();
        PlaceLines();
        // Dời / thu trang gốc khi đang phóng sâu: phần đang thấy đã khác
        _zoomer?.Schedule();
    }

    /// <summary>Một dòng ở cuối hộp thoại: lỗi gõ sai trước, rồi cảnh báo, rồi gợi ý.</summary>
    private void ShowNote(HeaderFooter hf, List<string> wrongMargins, List<string> wrongSkips)
    {
        var rows = new[] { "Header", "Footer" };
        var size = PageLayout.Of(_preview.State).Final;
        var longer = _preview.Overlay is { } overlay ? rows.Where((_, i) => PageView.TooLong(overlay, i == 1, size)).ToList() : [];
        var none = rows.Where((_, i) => hf.Skips(i == 1, _index)).ToList();

        var errors = new List<string>();
        if (wrongMargins.Count > 0) errors.Add($"Lề {string.Join(", ", wrongMargins)}: gõ số từ 0 đến {PageMargins.Max}");
        if (wrongSkips.Count > 0) errors.Add($"{string.Join(" và ", wrongSkips)}: số trang bỏ không đúng (1–{_model.Pages.Count}), vd 1-5, 7");
        (NoteText.Text, NoteText.Foreground) =
            errors.Count > 0 ? (string.Join("   |   ", errors), (Brush)FindResource("Danger"))
            : longer.Count > 0 ? ($"⚠ {string.Join(" và ", longer)}: chữ dài hơn phạm vi ở trang này, sẽ đè lên nhau hoặc tràn ra ngoài", LongText)
            : none.Count > 0 ? ($"{string.Join(" và ", none)}: không in trang này", (Brush)FindResource("Muted"))
            : ("", (Brush)FindResource("Muted"));
    }

    /// <summary>Đọc hai ô "Bỏ trên trang", trả về tên hàng gõ sai. Đang gõ dở hoặc gõ sai thì hình xem trước giữ danh sách đúng gần nhất.</summary>
    private List<string> ReadSkips()
    {
        var wrong = new List<string>();
        _skipHeader = One(SkipHeaderBox, "Header", _skipHeader);
        _skipFooter = One(SkipFooterBox, "Footer", _skipFooter);
        return wrong;

        int[] One(TextBox box, string name, int[] last)
        {
            var pages = string.IsNullOrWhiteSpace(box.Text) ? [] : PageNumbers.Parse(box.Text, _model.Pages.Count)?.ToArray();
            Mark(box, pages is null);
            if (pages is null) wrong.Add(name);
            return pages ?? last;
        }
    }

    /// <summary>Viền đỏ cho ô gõ sai.</summary>
    private void Mark(TextBox box, bool wrong)
    {
        if (wrong) box.BorderBrush = (Brush)FindResource("Danger");
        else box.ClearValue(BorderBrushProperty);
    }

    // ---------- chọn ô ----------

    internal void Select(int slot)
    {
        _selected = slot;
        if (!_loading) ShowSelection();
    }

    /// <summary>Ô đang chọn: tô ở bảng và trên trang, và nút đưa nội dung ghi đúng chữ sẽ in vào ô đó.</summary>
    private void ShowSelection()
    {
        var pick = (Brush)FindResource("Pick");
        for (var i = 0; i < 6; i++)
        {
            var on = i == _selected;
            if (on) _slots[i].BorderBrush = pick;
            else _slots[i].ClearValue(BorderBrushProperty);
            _zones[i].BorderBrush = on ? pick : Brushes.Transparent;
            _zones[i].Background = on ? ZoneOn : Brushes.Transparent;
        }
        var picked = _selected >= 0;
        SelectedName.Text = picked ? HeaderFooter.SlotNames[_selected] : "(chưa chọn)";
        ClearButton.IsEnabled = picked && _slots[_selected].Text.Length > 0;
        // Chữ trên nút + khi chưa chọn ô: theo Footer giữa
        var slot = picked ? _selected : 4;

        // Header và Footer đếm số riêng nhau; trang đang bỏ thì ghi như khi không bỏ
        var hf = Read();
        var skip = hf.Skips(slot >= 3, _index) ? [] : slot >= 3 ? hf.SkipFooter : hf.SkipHeader;
        var texts = (hf with { Slots = _adds.Select(b => (string)b.Tag).ToArray(), SkipHeader = skip, SkipFooter = skip })
            .TextsFor(_index, _model.Pages.Count, _model.Pages[_index].FileName);
        for (var i = 0; i < 6; i++)
        {
            _adds[i].Content = texts[i];
            _adds[i].IsEnabled = picked;
            _adds[i].ToolTip = picked ? $"Thay nội dung ô {HeaderFooter.SlotNames[_selected]} bằng: {texts[i]}" : null;
        }
    }

    private Border MakeZone(int slot)
    {
        var zone = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Cursor = Cursors.Hand, ToolTip = HeaderFooter.SlotNames[slot] };
        zone.MouseLeftButtonDown += (_, e) =>
        {
            Select(slot);
            _slots[slot].Focus();
            e.Handled = true;
        };
        MarginLayer.Children.Add(zone);
        return zone;
    }
    // ---------- trang gốc: thu nhỏ, dời, xoá trắng ngoài lề ----------

    private int _percent = 100;
    private double _moveX, _moveY;
    private Point? _grab;
    private Point _grabbed;
    private Rectangle? _kept;

    private void InitShift(PageShift? shift)
    {
        _percent = (int)Math.Round((shift?.Scale ?? 1) * 100);
        (_moveX, _moveY) = (shift?.X ?? 0, shift?.Y ?? 0);
        WipeBox.IsChecked = shift?.Wipe ?? false;
        ScaleSlider.Value = _percent;
        ScaleBox.Text = _percent.ToString(CultureInfo.InvariantCulture);
        ScaleSlider.ValueChanged += (_, _) =>
        {
            // Số đang gõ vào ô đã đẩy thanh trượt tới đây thì không ghi đè lại
            if (!_loading && (int)ScaleSlider.Value != _percent) ScaleBox.Text = ((int)ScaleSlider.Value).ToString(CultureInfo.InvariantCulture);
        };
        ScaleBox.TextChanged += (_, _) => Refresh();
    }

    /// <summary>Đọc ô tỷ lệ. Gõ sai hoặc đang gõ dở thì viền đỏ và giữ số đúng gần nhất.</summary>
    private bool ReadScale()
    {
        var text = ScaleBox.Text.Normalize(System.Text.NormalizationForm.FormKC).Trim();
        var ok = int.TryParse(text, out var percent) && percent is >= (int)(PageShift.MinScale * 100) and <= 100;
        Mark(ScaleBox, !ok);
        if (!ok) return false;
        _percent = percent;
        ScaleSlider.Value = percent;
        return true;
    }

    private PageShift? ReadShift()
    {
        var wipe = WipeBox.IsChecked == true;
        return _percent == 100 && _moveX == 0 && _moveY == 0 && !wipe ? null : new PageShift(_percent / 100.0, _moveX, _moveY, wipe);
    }

    private string MoveText() => _moveX == 0 && _moveY == 0 ? ""
        : $" · lệch {(_moveX < 0 ? "trái" : "phải")} {Math.Abs(_moveX)} mm, {(_moveY < 0 ? "lên" : "xuống")} {Math.Abs(_moveY)} mm";

    private void OnWipe(object sender, RoutedEventArgs e) => Refresh();

    private void OnFullSize(object sender, RoutedEventArgs e) => ScaleBox.Text = "100";

    private void OnCenter(object sender, RoutedEventArgs e) => MoveTo(0, 0);

    /// <summary>Thu trang gốc vào giữa trang sao cho không chạm dòng chữ Header / Footer và hai lề bên.</summary>
    private void OnFit(object sender, RoutedEventArgs e)
    {
        var size = PageLayout.Of(_preview.State).Final;
        var line = ReadFontSize() * 1.35;
        var tall = Math.Max(_margins[0], _margins[1]) * Papers.Mm + line;
        var wide = Math.Max(_margins[2], _margins[3]) * Papers.Mm;
        var scale = Math.Min((size.Height - 2 * tall) / size.Height, (size.Width - 2 * wide) / size.Width);
        (_moveX, _moveY) = (0, 0);
        ScaleBox.Text = Math.Clamp((int)Math.Floor(scale * 100), (int)(PageShift.MinScale * 100), 100).ToString(CultureInfo.InvariantCulture);
        Refresh();
    }

    private void MoveTo(double x, double y)
    {
        x = Math.Clamp(Math.Round(x), -PageShift.MaxMove, PageShift.MaxMove);
        y = Math.Clamp(Math.Round(y), -PageShift.MaxMove, PageShift.MaxMove);
        if (x == _moveX && y == _moveY) return;
        (_moveX, _moveY) = (x, y);
        Refresh();
    }

    // Kéo chỗ trống trên trang: vị trí chọn ô và vạch lề tự nhận chuột của chúng nên không tới đây
    private void OnMoveStart(object sender, MouseButtonEventArgs e)
    {
        var at = e.GetPosition(PreviewHost);
        if (_preview.State.IsBlank || !PreviewRect().Contains(at) || !CanMove || !PreviewHost.CaptureMouse()) return;
        StartMove(at);
        e.Handled = true;
    }

    private void OnMoveDrag(object sender, MouseEventArgs e)
    {
        var at = e.GetPosition(PreviewHost);
        UpdateMoveCursor(at);
        if (e.LeftButton == MouseButtonState.Pressed) DragMove(at);
    }

    /// <summary>Phóng to tới mức không còn thấy vạch lề nào thì không cho dời trang gốc, tránh dời nhầm khi chỉ định xem.</summary>
    internal bool CanMove
    {
        get
        {
            if (Zoom <= 1 || !PreviewHost.IsDescendantOf(Scroller)) return true;
            var view = ((Visual)PreviewHost).TransformToAncestor(Scroller).Inverse.TransformBounds(new Rect(0, 0, Scroller.ViewportWidth, Scroller.ViewportHeight));
            var page = PreviewRect();
            var seen = Rect.Intersect(view, page);
            if (seen.IsEmpty) return false;
            var mm = page.Width / (PageLayout.Of(_preview.State).Final.Width / Papers.Mm);
            // Vạch chạy suốt trang: thấy một đoạn bất kỳ là được
            return In(page.Top + _margins[0] * mm, seen.Top, seen.Bottom) || In(page.Bottom - _margins[1] * mm, seen.Top, seen.Bottom)
                || In(page.Left + _margins[2] * mm, seen.Left, seen.Right) || In(page.Right - _margins[3] * mm, seen.Left, seen.Right);

            static bool In(double at, double from, double to) => at >= from && at <= to;
        }
    }

    private void UpdateMoveCursor(Point at) =>
        PreviewHost.Cursor = !_preview.State.IsBlank && PreviewRect().Contains(at) && CanMove ? Cursors.SizeAll : null;

    private void OnMoveStop(object sender, MouseButtonEventArgs e) => PreviewHost.ReleaseMouseCapture();

    private void OnMoveLost(object sender, MouseEventArgs e)
    {
        // Vạch lề mất bắt chuột cũng báo lên đây
        if (e.OriginalSource == PreviewHost) _grab = null;
    }

    internal void StartMove(Point at)
    {
        _grab = at;
        _grabbed = new Point(_moveX, _moveY);
    }

    internal void DragMove(Point at)
    {
        if (_grab is not { } from) return;
        var page = PreviewRect();
        if (page.Width <= 0) return;
        var mm = page.Width / (PageLayout.Of(_preview.State).Final.Width / Papers.Mm);
        MoveTo(_grabbed.X + (at.X - from.X) / mm, _grabbed.Y + (at.Y - from.Y) / mm);
    }

    internal void EndMove() => _grab = null;

    /// <summary>Khung đỏ đứt nét: phần trang gốc còn giữ lại khi xoá trắng ngoài vùng lề.</summary>
    internal Rectangle KeptFrame
    {
        get
        {
            if (_kept is not null) return _kept;
            _kept = new Rectangle { Stroke = (Brush)FindResource("Danger"), StrokeThickness = 1, StrokeDashArray = [3, 3], IsHitTestVisible = false };
            MarginLayer.Children.Add(_kept);
            return _kept;
        }
    }

    private void PlaceKept()
    {
        var frame = KeptFrame;
        var view = PreviewRect();
        var layout = PageLayout.Of(_preview.State);
        var shift = _preview.Overlay?.Shift;
        var kept = shift is { Wipe: true } ? shift.Kept(layout.Content, layout.Final, _preview.Overlay!.Margins) : Rect.Empty;
        frame.Visibility = kept.IsEmpty || view.Width <= 0 ? Visibility.Collapsed : Visibility.Visible;
        if (frame.Visibility != Visibility.Visible) return;
        var placed = Rect.Transform(kept, shift!.Transform(layout.Final));
        var k = view.Width / layout.Final.Width;
        Canvas.SetLeft(frame, view.Left + placed.X * k);
        Canvas.SetTop(frame, view.Top + placed.Y * k);
        (frame.Width, frame.Height) = (placed.Width * k, placed.Height * k);
    }

    // ---------- lề ----------

    /// <summary>Đọc 4 ô lề, trả về tên lề gõ sai. Ô gõ sai thì hình xem trước giữ số đúng gần nhất.</summary>
    private List<string> ReadMargins()
    {
        var wrong = new List<string>();
        for (var i = 0; i < 4; i++)
        {
            var mm = PageMargins.Parse(_marginBoxes[i].Text);
            Mark(_marginBoxes[i], mm is null);
            if (mm is null) wrong.Add(SideNames[i]);
            _margins[i] = mm ?? _margins[i];
        }
        DefaultMarginsButton.IsEnabled = wrong.Count > 0 || Read().Margins != PageMargins.Default;
        return wrong;
    }
    /// <summary>Đưa số lề ra 4 ô mà không vẽ lại từng ô một.</summary>
    private void ShowMargins()
    {
        var loading = _loading;
        _loading = true;
        for (var i = 0; i < 4; i++) _marginBoxes[i].Text = PageMargins.Format(_margins[i]);
        _loading = loading;
    }

    private void OnDefaultMargins(object sender, RoutedEventArgs e)
    {
        var d = PageMargins.Default;
        (_margins[0], _margins[1], _margins[2], _margins[3]) = (d.Top, d.Bottom, d.Left, d.Right);
        ShowMargins();
        Refresh();
    }

    /// <summary>Một vạch lề: vùng bắt chuột rộng hơn vạch, thanh kéo nằm phía ngoài để không che chữ, nhãn và dải lề chỉ hiện lúc kéo.</summary>
    private sealed record MarginLine(Canvas Area, Line Line, Border Grip, Rectangle Shade, Border Tip);

    private const double Reach = 7;

    private MarginLine MakeLine(int side)
    {
        var flat = side < 2;
        var pick = (Brush)FindResource("Pick");
        var shade = new Rectangle { Fill = pick, Opacity = 0.12, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        var line = new Line { Stroke = pick, StrokeThickness = 1, StrokeDashArray = [4, 3], IsHitTestVisible = false };
        var grip = new Border { Background = pick, CornerRadius = new CornerRadius(2.5), Width = flat ? 36 : 5, Height = flat ? 5 : 36, IsHitTestVisible = false };
        var area = new Canvas { Background = Brushes.Transparent, Cursor = flat ? Cursors.SizeNS : Cursors.SizeWE, ToolTip = $"Kéo để đổi lề {SideNames[side]}" };
        area.Children.Add(line);
        area.Children.Add(grip);
        var tip = new Border
        {
            Background = pick, CornerRadius = new CornerRadius(3), Padding = new Thickness(5, 1, 5, 1), IsHitTestVisible = false, Visibility = Visibility.Collapsed,
            Child = new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White },
        };
        Panel.SetZIndex(tip, 2);
        Panel.SetZIndex(area, 1);
        MarginLayer.Children.Add(shade);
        MarginLayer.Children.Add(area);
        MarginLayer.Children.Add(tip);
        area.MouseLeftButtonDown += (_, e) =>
        {
            if (!area.CaptureMouse()) return;
            StartDrag(side);
            e.Handled = true;
        };
        area.MouseMove += (_, e) => DragTo(e.GetPosition(MarginLayer));
        area.MouseLeftButtonUp += (_, _) => area.ReleaseMouseCapture();
        area.LostMouseCapture += (_, _) => EndDrag();
        return new MarginLine(area, line, grip, shade, tip);
    }

    /// <summary>Chỗ trang đang xem trên lớp vạch lề.</summary>
    internal Rect PreviewRect() => Preview.PageRect(new Size(PreviewHost.ActualWidth, PreviewHost.ActualHeight), PageLayout.Of(_preview.State).Final);

    internal void StartDrag(int side)
    {
        _drag = side;
        // Ô đang gõ sai thì lấy lại số đúng gần nhất khi bắt đầu kéo
        _marginBoxes[side].Text = PageMargins.Format(_margins[side]);
        _marginBoxes[side].Background = (Brush)FindResource("AccentSoft");
        PlaceLines();
    }

    /// <summary>Kéo theo nấc 1 mm; số lẻ thì gõ vào ô.</summary>
    internal void DragTo(Point at)
    {
        if (_drag < 0) return;
        var page = PreviewRect();
        if (page.Width <= 0) return;
        var mm = page.Width / (PageLayout.Of(_preview.State).Final.Width / Papers.Mm);
        var distance = _drag switch { 0 => at.Y - page.Top, 1 => page.Bottom - at.Y, 2 => at.X - page.Left, _ => page.Right - at.X };
        // Chưa rời khỏi nấc cũ thì thôi, không vẽ lại trang
        _marginBoxes[_drag].Text = PageMargins.Format(Math.Clamp(Math.Round(distance / mm), 0, PageMargins.Max));
    }

    internal void EndDrag()
    {
        if (_drag < 0) return;
        _marginBoxes[_drag].ClearValue(BackgroundProperty);
        _drag = -1;
        PlaceLines();
    }

    private void PlaceLines()
    {
        PlaceKept();
        var page = PreviewRect();
        MarginLayer.Visibility = page.Width > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (page.Width <= 0) return;
        var mm = page.Width / (PageLayout.Of(_preview.State).Final.Width / Papers.Mm);
        // Mỗi vị trí rộng một phần ba khoảng giữa hai lề, cao hơn dòng chữ một chút để dễ bấm
        var third = Math.Max(0, page.Width - (_margins[2] + _margins[3]) * mm) / 3;
        var tall = Math.Max(20, ReadFontSize() / Papers.Mm * mm * 1.5);
        for (var i = 0; i < 6; i++)
        {
            (_zones[i].Width, _zones[i].Height) = (third, tall);
            Put(_zones[i], page.Left + _margins[2] * mm + third * (i % 3), i < 3 ? page.Top + _margins[0] * mm : page.Bottom - _margins[1] * mm - tall);
        }
        for (var side = 0; side < 4; side++)
        {
            var (area, line, grip, shade, tip) = _lines[side];
            var flat = side < 2;
            var depth = _margins[side] * mm;
            var at = side switch { 0 => page.Top + depth, 1 => page.Bottom - depth, 2 => page.Left + depth, _ => page.Right - depth };
            var length = flat ? page.Width : page.Height;
            area.Width = flat ? length : 2 * Reach;
            area.Height = flat ? 2 * Reach : length;
            Put(area, flat ? page.Left : at - Reach, flat ? at - Reach : page.Top);
            (line.X1, line.Y1, line.X2, line.Y2) = flat ? (0.0, Reach, length, Reach) : (Reach, 0.0, Reach, length);
            line.StrokeThickness = _drag == side ? 2 : 1;
            var outer = side is 0 or 2 ? 0 : 2 * Reach - 5;
            Put(grip, flat ? length / 2 - 18 : outer, flat ? outer : length / 2 - 18);

            shade.Visibility = tip.Visibility = _drag == side ? Visibility.Visible : Visibility.Collapsed;
            if (_drag != side) continue;
            shade.Width = flat ? page.Width : depth;
            shade.Height = flat ? depth : page.Height;
            Put(shade, side == 3 ? at : page.Left, side == 1 ? at : page.Top);
            ((TextBlock)tip.Child).Text = $"{SideNames[side]} {PageMargins.Format(_margins[side])} mm";
            tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var size = tip.DesiredSize;
            Put(tip,
                side switch { 2 => at + 9, 3 => at - 9 - size.Width, _ => page.Left + length / 2 + 24 },
                side switch { 0 => at + 9, 1 => at - 9 - size.Height, _ => page.Top + length / 2 + 24 });
        }

        static void Put(UIElement element, double x, double y)
        {
            Canvas.SetLeft(element, x);
            Canvas.SetTop(element, y);
        }
    }

    /// <summary>Ảnh thu nhỏ hơi mờ khi xem lớn: vẽ lại trang ở độ phân giải cao, bỏ kết quả nếu đã chuyển trang khác.</summary>
    private async void LoadSharpImage()
    {
        Preview.Image = null;
        _zoomer?.Invalidate();
        var page = _model.Pages[_index];
        if (page.State.IsBlank) return;
        var request = ++_imageRequest;
        var image = await _model.Render.SourceAsync(page.State, 1600);
        if (request != _imageRequest) return;
        Preview.Image = image;
        _zoomer?.Schedule();
    }

    private void OnPrevious(object sender, RoutedEventArgs e) => Show(_index - 1);
    private void OnNext(object sender, RoutedEventArgs e) => Show(_index + 1);

    private void Show(int index)
    {
        _index = (index + _model.Pages.Count) % _model.Pages.Count;
        Refresh();
        LoadSharpImage();
    }

    /// <summary>Thay cả ô đang chọn bằng mẫu.</summary>
    private void OnTemplate(object sender, RoutedEventArgs e)
    {
        var slot = _slots[_selected];
        slot.Text = (string)((Button)sender).Tag;
        slot.CaretIndex = slot.Text.Length;
        slot.Focus();
    }

    private void OnApply(object sender, RoutedEventArgs e)
    {
        var hf = Read();
        // Không còn gì để in hay đổi thì là bỏ Header / Footer
        Result = hf.Shift is null && hf.Slots.All(s => s.Length == 0) ? hf with { Enabled = false } : hf;
        DialogResult = true;
    }

    /// <summary>Đưa mọi thiết lập trong cửa sổ về trống / mặc định. Cửa sổ vẫn mở; tài liệu chỉ đổi khi bấm Áp dụng.</summary>
    private void OnRemove(object sender, RoutedEventArgs e)
    {
        var d = HeaderFooter.Default;
        _loading = true;
        foreach (var slot in _slots) slot.Text = "";
        SkipHeaderBox.Text = SkipFooterBox.Text = "";
        (_skipHeader, _skipFooter) = ([], []);
        FontSizeBox.Text = d.FontSize.ToString(CultureInfo.InvariantCulture);
        StartBox.Text = d.StartNumber.ToString(CultureInfo.InvariantCulture);
        _dateStyle = d.DateStyle;
        DateBox.SelectedDate = d.Date;
        ShowDateStyles();
        FileBox.SelectedIndex = 0;
        (_margins[0], _margins[1], _margins[2], _margins[3]) = (d.Margins.Top, d.Margins.Bottom, d.Margins.Left, d.Margins.Right);
        ShowMargins();
        _percent = 100;
        (_moveX, _moveY) = (0, 0);
        ScaleBox.Text = "100";
        ScaleSlider.Value = 100;
        WipeBox.IsChecked = false;
        _loading = false;
        Refresh();
    }
}
