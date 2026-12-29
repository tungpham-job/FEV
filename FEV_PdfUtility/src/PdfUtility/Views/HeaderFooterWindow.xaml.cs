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
    private int _selected = 4;
    private DateStyle _dateStyle;
    private int[] _skipHeader, _skipFooter;
    private int _index;
    private int _imageRequest;
    private bool _loading = true;

    public HeaderFooterWindow(MainViewModel model, PageItem? start)
    {
        InitializeComponent();
        _model = model;
        _slots = [Slot0, Slot1, Slot2, Slot3, Slot4, Slot5];
        _adds = [AddPageTotal, AddPage, AddDash, AddP, AddDate, AddFile];
        _index = start is null ? Math.Min(1, model.Pages.Count - 1) : start.Number - 1;
        _preview = new PageItem(model.Pages[_index].State);
        Preview.Page = _preview;

        var hf = model.HeaderFooter;
        RemoveButton.IsEnabled = hf.Enabled;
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

        _marginBoxes = [TopBox, BottomBox, LeftBox, RightBox];
        _margins = [hf.Margins.Top, hf.Margins.Bottom, hf.Margins.Left, hf.Margins.Right];
        _zones = Enumerable.Range(0, 6).Select(MakeZone).ToArray();
        _lines = Enumerable.Range(0, 4).Select(MakeLine).ToArray();
        ShowMargins();
        DefaultMarginsButton.ToolTip = $"Trái {PageMargins.Default.Left} mm, ba cạnh còn lại {PageMargins.Default.Top} mm";
        foreach (var box in _marginBoxes) box.TextChanged += (_, _) => Refresh();
        PreviewHost.SizeChanged += (_, _) => PlaceLines();

        StartBox.TextChanged += (_, _) => Refresh();
        SkipHeaderBox.TextChanged += (_, _) => Refresh();
        SkipFooterBox.TextChanged += (_, _) => Refresh();
        DateBox.SelectedDateChanged += (_, _) =>
        {
            ShowDateStyles();
            Refresh();
        };

        _loading = false;
        Loaded += (_, _) => Slot4.Focus();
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
        new PageMargins(_margins[0], _margins[1], _margins[2], _margins[3]));

    private void Refresh()
    {
        if (_loading) return;
        var wrongMargins = ReadMargins();
        var wrongSkips = ReadSkips();
        ApplyButton.IsEnabled = wrongMargins.Count + wrongSkips.Count == 0;
        var hf = Read();
        var page = _model.Pages[_index];
        _preview.State = page.State;
        _preview.Thumbnail = page.Thumbnail;
        _preview.Overlay = _model.OverlayFor(hf, _index);
        PreviewLabel.Text = $"Trang {_index + 1} / {_model.Pages.Count} · {_preview.SizeName}";
        DateSet.Opacity = hf.Slots.Any(s => s.Contains("{D}")) ? 1 : 0.55;
        ShowNote(hf, wrongMargins, wrongSkips);
        ShowSelection();
        PlaceLines();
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
            : ("Bấm vào vị trí trên trang để chọn ô, kéo vạch xanh để đổi lề.", (Brush)FindResource("Muted"));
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
        SelectedName.Text = HeaderFooter.SlotNames[_selected];
        ClearButton.IsEnabled = _slots[_selected].Text.Length > 0;

        // Header và Footer đếm số riêng nhau; trang đang bỏ thì ghi như khi không bỏ
        var hf = Read();
        var skip = hf.Skips(_selected >= 3, _index) ? [] : _selected >= 3 ? hf.SkipFooter : hf.SkipHeader;
        var texts = (hf with { Slots = _adds.Select(b => (string)b.Tag).ToArray(), SkipHeader = skip, SkipFooter = skip })
            .TextsFor(_index, _model.Pages.Count, _model.Pages[_index].FileName);
        for (var i = 0; i < 6; i++)
        {
            _adds[i].Content = texts[i];
            _adds[i].ToolTip = $"Thay nội dung ô {HeaderFooter.SlotNames[_selected]} bằng: {texts[i]}";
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
        var page = _model.Pages[_index];
        if (page.State.IsBlank) return;
        var request = ++_imageRequest;
        var image = await _model.Render.SourceAsync(page.State, 1600);
        if (request == _imageRequest) Preview.Image = image;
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
        Result = Read();
        DialogResult = true;
    }

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        Result = _model.HeaderFooter with { Enabled = false };
        DialogResult = true;
    }
}
