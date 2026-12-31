using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fev.PdfUtility.Models;
using Fev.PdfUtility.Services;

namespace Fev.PdfUtility.Views;

/// <summary>
/// Chọn vùng in cho trang: vùng có sẵn (toàn trang, nửa trái / phải / trên / dưới) hoặc kéo khung tự do, và khổ giấy ra.
/// Trang hiện đúng chiều đang xoay, nên khung, tên vùng và khổ giấy trong cửa sổ đều theo chiều đang thấy;
/// khi áp dụng, <see cref="CropOf"/> đổi về trang nguồn (chưa xoay thêm) theo góc xoay của từng trang.
/// </summary>
public partial class RegionWindow : Window
{
    private const string Custom = "Tự chọn";
    private readonly PageItem _page;
    private readonly IReadOnlyList<PageItem> _selection;
    private readonly IReadOnlyList<PageItem> _all;
    private readonly Size _size;
    private readonly PageItem _mini;
    private readonly double _snap;
    private Rect _area;
    private string _name;
    private Paper? _output;
    private (bool Resize, Point Start, Rect From)? _drag;
    private bool _updating;
    private readonly PageZoom _zoomer;

    public RegionWindow(PageItem page, BitmapSource? image, IReadOnlyList<PageItem> selection, IReadOnlyList<PageItem> all, PageRender? render = null)
    {
        InitializeComponent();
        _page = page;
        _selection = selection;
        _all = all;
        var view = ViewOf(page);
        _size = view.Final;
        _snap = Math.Max(_size.Width, _size.Height) * 0.015;
        var crop = page.State.Crop;
        _area = crop is null ? new Rect(_size) : MaskGeometry.ToFinal(view, crop.Area);
        // Tên lưu theo trang nguồn; trang có thể đã xoay từ lần trước nên đặt tên lại theo chiều đang thấy
        _name = NameOf(_area, _size);
        _output = crop?.Output is { } saved ? Papers.Turned(saved, page.State.Rotation) : null;

        Title = $"Vùng in — Trang {page.Number} ({(page.State.Rotation == 0 ? "khổ gốc " : "")}{Papers.Describe(_size)}{(page.State.Rotation == 0 ? "" : $", đang xoay {page.State.Rotation}°")})";
        Board.Width = _size.Width;
        Board.Height = _size.Height;
        Picture.Page = new PageItem(page.State with { Crop = null }) { Thumbnail = page.Thumbnail };
        Picture.Image = image;
        Picture.Width = _size.Width;
        Picture.Height = _size.Height;
        GuideV.X1 = GuideV.X2 = _size.Width / 2;
        GuideV.Y2 = _size.Height;
        GuideH.Y1 = GuideH.Y2 = _size.Height / 2;
        GuideH.X2 = _size.Width;
        StyleMarks(1);
        _zoomer = new PageZoom(Scroller, Zoomer, Picture, render, ZoomFitButton, Badge, BadgeText)
        {
            Busy = () => _drag is not null,
            Changed = () =>
            {
                StyleMarks(_zoomer!.Zoom);
                Refresh();
            },
        };

        _mini = new PageItem(page.State) { Thumbnail = page.Thumbnail ?? image };
        Mini.Page = _mini;

        foreach (var (key, name) in PresetNames(_size))
            Presets.Children.Add(Chip(name, "preset", () => UsePreset(key)));
        // Chỉ hiện khi khung đã được kéo khác các vùng có sẵn (xem Refresh)
        Presets.Children.Add(Chip(Custom, "preset", () => { }));
        foreach (var paper in Papers.All)
            Outputs.Children.Add(Chip(Papers.Name(paper), "output", () => UseOutput(paper)));
        Outputs.Children.Add(Chip("Giữ kích thước vùng", "output", () => UseOutput(null)));

        var sameSize = all.Count(p => SameSize(p));
        ScopeThis.Content = "Chỉ trang này";
        ScopeSelected.Content = $"Các trang đang chọn ({selection.Count})";
        ScopeSame.Content = $"Tất cả trang {Papers.Describe(_size)} ({sameSize})";
        ScopeSelected.IsEnabled = selection.Count > 1;
        (selection.Count > 1 ? ScopeSelected : ScopeThis).IsChecked = true;

        Box.MouseLeftButtonDown += (_, e) => StartDrag(e, resize: false);
        Handle.MouseLeftButtonDown += (_, e) => StartDrag(e, resize: true);
        Board.MouseMove += OnDragMove;
        Board.MouseLeftButtonUp += (_, _) =>
        {
            _drag = null;
            Board.ReleaseMouseCapture();
            UpdateMoveCursor();
        };
        Scroller.ScrollChanged += (_, _) => UpdateMoveCursor();
        Refresh();
    }

    /// <summary>Nét vẽ khung giữ nguyên cỡ trên màn hình, không phụ thuộc cỡ trang và mức phóng.</summary>
    private void StyleMarks(double zoom)
    {
        var unit = Math.Max(_size.Width, _size.Height) / 700 / zoom;
        Box.StrokeThickness = 2.5 * unit;
        Handle.StrokeThickness = 1.5 * unit;
        Handle.Width = Handle.Height = 14 * unit;
        BoxLabelText.FontSize = 12 * unit;
        BoxLabel.Padding = new Thickness(4 * unit, 1 * unit, 4 * unit, 1 * unit);
        GuideV.StrokeThickness = GuideH.StrokeThickness = unit;
    }

    internal double Zoom => _zoomer.Zoom;
    internal void ZoomTo(double zoom, Point at) => _zoomer.ZoomTo(zoom, at);

    /// <summary>Vùng được chọn, theo chiều đang thấy; null là bỏ vùng in (toàn trang, giữ khổ gốc).</summary>
    public CropSpec? Result { get; private set; }

    /// <summary>Vùng in của <paramref name="page"/> trên trang nguồn, để trang đó hiện ra đúng vùng và khổ đã chọn.</summary>
    public CropSpec? CropOf(PageItem page) => ToSource(Result, page);

    private static CropSpec? ToSource(CropSpec? seen, PageItem page)
    {
        if (seen is null) return null;
        var size = page.State.SourceSize;
        var area = page.State.Rotation == 0 ? seen.Area : Rect.Intersect(MaskGeometry.ToSource(ViewOf(page), seen.Area), new Rect(size));
        return new CropSpec(area, NameOf(area, size), seen.Output is { } paper ? Papers.Turned(paper, page.State.Rotation) : null);
    }

    /// <summary>Cả trang, chưa cắt, theo chiều đang xoay.</summary>
    private static PageLayout ViewOf(PageItem page) => PageLayout.Of(page.State with { Crop = null });

    /// <summary>Các trang sẽ nhận vùng in (cùng khổ và chiều đang thấy với trang đang sửa).</summary>
    public IReadOnlyList<PageItem> Targets { get; private set; } = [];

    /// <summary>Số trang đang chọn bị bỏ qua vì khác khổ hoặc khác chiều.</summary>
    public int Skipped { get; private set; }

    private static IEnumerable<(string Key, string Name)> PresetNames(Size size) => size.Width >= size.Height
        ? [("full", CropSpec.Full), ("left", "Nửa trái"), ("right", "Nửa phải")]
        : [("full", CropSpec.Full), ("top", "Nửa trên"), ("bottom", "Nửa dưới")];

    private static Rect PresetArea(string key, Size size) => key switch
    {
        "left" => new Rect(0, 0, size.Width / 2, size.Height),
        "right" => new Rect(size.Width / 2, 0, size.Width / 2, size.Height),
        "top" => new Rect(0, 0, size.Width, size.Height / 2),
        "bottom" => new Rect(0, size.Height / 2, size.Width, size.Height / 2),
        _ => new Rect(size),
    };

    private bool SameSize(PageItem page)
    {
        var size = ViewOf(page).Final;
        return Math.Abs(size.Width - _size.Width) < 1 && Math.Abs(size.Height - _size.Height) < 1;
    }

    private RadioButton Chip(string text, string group, Action action)
    {
        var chip = new RadioButton { Content = text, GroupName = group, Style = (Style)FindResource("ChipRadio"), Tag = text };
        chip.Checked += (_, _) =>
        {
            if (!_updating) action();
        };
        return chip;
    }

    private void UsePreset(string key)
    {
        _area = PresetArea(key, _size);
        _name = NameOf(_area, _size);
        // Nửa trang: in ra A4 cùng hướng với nửa đó (nửa A3 ngang → A4 dọc 100%). Toàn trang: giữ khổ
        _output = key == "full" ? null : (_area.Width <= _area.Height ? Paper.A4Portrait : Paper.A4Landscape);
        Refresh();
    }

    private void UseOutput(Paper? paper)
    {
        _output = paper;
        // Khung tự chọn đổi theo tỉ lệ khổ giấy mới, giữ tâm
        if (_name == Custom && paper is { } p)
        {
            var ratio = Papers.SizeOf(p).Width / Papers.SizeOf(p).Height;
            var center = new Point(_area.X + _area.Width / 2, _area.Y + _area.Height / 2);
            double w = _area.Width, h = w / ratio;
            if (h > _size.Height) { h = _size.Height; w = h * ratio; }
            if (w > _size.Width) { w = _size.Width; h = w / ratio; }
            _area = new Rect(Math.Clamp(center.X - w / 2, 0, _size.Width - w), Math.Clamp(center.Y - h / 2, 0, _size.Height - h), w, h);
            _name = NameOf(_area, _size);
        }
        Refresh();
    }

    /// <summary>Tên vùng có sẵn trùng với <paramref name="area"/> trên trang khổ <paramref name="size"/>, hoặc "Tự chọn".</summary>
    private static string NameOf(Rect area, Size size)
    {
        foreach (var (key, name) in PresetNames(size))
        {
            var r = PresetArea(key, size);
            if (Math.Abs(r.X - area.X) < 0.5 && Math.Abs(r.Y - area.Y) < 0.5 && Math.Abs(r.Width - area.Width) < 0.5 && Math.Abs(r.Height - area.Height) < 0.5)
                return name;
        }
        return Custom;
    }

    /// <summary>Phóng to tới mức không còn thấy cạnh nào của khung xanh thì không cho dời, tránh dời nhầm mà không biết.</summary>
    internal bool CanMove
    {
        get
        {
            if (_zoomer.Zoom <= 1 || !Board.IsDescendantOf(Scroller)) return true;
            var view = ((Visual)Board).TransformToAncestor(Scroller).Inverse.TransformBounds(new Rect(0, 0, Scroller.ViewportWidth, Scroller.ViewportHeight));
            // Nét khung vẽ phía trong khung: lọt vào trong cả nét thì mới là không thấy
            var inner = Rect.Inflate(_area, -Math.Min(Box.StrokeThickness, _area.Width / 2), -Math.Min(Box.StrokeThickness, _area.Height / 2));
            return !(view.Left > inner.Left && view.Top > inner.Top && view.Right < inner.Right && view.Bottom < inner.Bottom);
        }
    }

    private void UpdateMoveCursor()
    {
        // Đang kéo dở thì giữ con trỏ
        if (_drag is null) Box.Cursor = CanMove ? Cursors.SizeAll : Cursors.Arrow;
    }

    private void StartDrag(MouseButtonEventArgs e, bool resize)
    {
        if (!resize && !CanMove) return;
        _drag = (resize, e.GetPosition(Board), _area);
        Board.CaptureMouse();
        e.Handled = true;
    }

    private double Snap(double value, params double[] targets)
    {
        foreach (var target in targets)
            if (Math.Abs(value - target) < _snap / _zoomer.Zoom) return target;
        return value;
    }

    private void OnDragMove(object sender, MouseEventArgs e)
    {
        if (_drag is not { } drag) return;
        var at = e.GetPosition(Board);
        double dx = at.X - drag.Start.X, dy = at.Y - drag.Start.Y;
        var from = drag.From;
        double W = _size.Width, H = _size.Height;
        if (!drag.Resize)
        {
            var x = Snap(Math.Clamp(from.X + dx, 0, W - from.Width), 0, W / 2, W - from.Width, W / 2 - from.Width);
            var y = Snap(Math.Clamp(from.Y + dy, 0, H - from.Height), 0, H / 2, H - from.Height, H / 2 - from.Height);
            _area = new Rect(x, y, from.Width, from.Height);
        }
        else
        {
            var min = Math.Max(W, H) * 0.05;
            double? ratio = _output is { } p ? Papers.SizeOf(p).Width / Papers.SizeOf(p).Height : null;
            var w = Snap(from.X + Math.Max(min, from.Width + dx), W / 2, W) - from.X;
            var h = ratio is { } r ? w / r : Snap(from.Y + Math.Max(min, from.Height + dy), H / 2, H) - from.Y;
            if (from.X + w > W) { w = W - from.X; if (ratio is { } r1) h = w / r1; }
            if (from.Y + h > H) { h = H - from.Y; if (ratio is { } r2) w = h * r2; }
            _area = new Rect(from.X, from.Y, w, h);
        }
        _name = NameOf(_area, _size);
        Refresh();
    }

    private void Refresh()
    {
        double W = _size.Width, H = _size.Height;
        var outer = new RectangleGeometry(new Rect(0, 0, W, H));
        Shade.Data = new CombinedGeometry(GeometryCombineMode.Exclude, outer, new RectangleGeometry(_area));
        Place(Box, _area);
        Place(Handle, new Rect(_area.Right - Handle.Width / 2, _area.Bottom - Handle.Height / 2, Handle.Width, Handle.Height));
        Canvas.SetLeft(BoxLabel, _area.X);
        Canvas.SetTop(BoxLabel, _area.Y);
        BoxLabelText.Text = $"{_name} · {Math.Round(_area.Width / Papers.Mm)}×{Math.Round(_area.Height / Papers.Mm)} mm";

        _updating = true;
        foreach (RadioButton chip in Presets.Children)
        {
            chip.IsChecked = (string)chip.Tag == _name;
            if ((string)chip.Tag == Custom) chip.Visibility = _name == Custom ? Visibility.Visible : Visibility.Collapsed;
        }
        foreach (RadioButton chip in Outputs.Children)
            chip.IsChecked = (string)chip.Tag == (_output is { } o ? Papers.Name(o) : "Giữ kích thước vùng");
        _updating = false;

        var text = $"Vùng chọn: {Math.Round(_area.Width / Papers.Mm)} × {Math.Round(_area.Height / Papers.Mm)} mm";
        if (_output is { } paper)
        {
            var target = Papers.SizeOf(paper);
            var scale = Math.Min(target.Width / _area.Width, target.Height / _area.Height);
            text += $"\nTrang mới: {Papers.Name(paper)} · tỉ lệ {Math.Round(scale * 100)}%";
            if (Math.Abs(target.Width / target.Height / (_area.Width / _area.Height) - 1) > 0.02) text += "\nTỉ lệ vùng khác khổ giấy → có lề trắng";
        }
        else text += "\nTrang mới: giữ kích thước vùng";
        ResultText.Text = text;
        _mini.State = _page.State with { Crop = ToSource(BuildCrop(), _page) };
        UpdateMoveCursor();
    }

    private static void Place(FrameworkElement element, Rect area)
    {
        Canvas.SetLeft(element, area.X);
        Canvas.SetTop(element, area.Y);
        element.Width = Math.Max(0, area.Width);
        element.Height = Math.Max(0, area.Height);
    }

    /// <summary>Toàn trang và giữ khổ thì không cần vùng in.</summary>
    internal CropSpec? BuildCrop() => _name == CropSpec.Full && _output is null ? null : new CropSpec(_area, _name, _output);

    /// <summary>Ghi nhận vùng và các trang áp dụng.</summary>
    internal void Choose(CropSpec? result)
    {
        Result = result;
        if (ScopeSame.IsChecked == true) Targets = _all.Where(SameSize).ToList();
        else if (ScopeSelected.IsChecked == true)
        {
            Targets = _selection.Where(SameSize).ToList();
            Skipped = _selection.Count - Targets.Count;
        }
        else Targets = [_page];
    }

    private void Finish(CropSpec? result)
    {
        Choose(result);
        DialogResult = true;
    }

    private void OnApply(object sender, RoutedEventArgs e) => Finish(BuildCrop());
    private void OnClear(object sender, RoutedEventArgs e) => Finish(null);
}
