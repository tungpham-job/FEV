using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fev.PdfUtility.Models;

namespace Fev.PdfUtility.Views;

/// <summary>
/// Chọn vùng in cho trang: vùng có sẵn (toàn trang, nửa trái / phải / trên / dưới) hoặc kéo khung tự do, và khổ giấy ra.
/// Toạ độ khung là point trên trang nguồn như khi xem (chưa xoay thêm).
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

    public RegionWindow(PageItem page, BitmapSource? image, IReadOnlyList<PageItem> selection, IReadOnlyList<PageItem> all)
    {
        InitializeComponent();
        _page = page;
        _selection = selection;
        _all = all;
        _size = page.State.SourceSize;
        _snap = Math.Max(_size.Width, _size.Height) * 0.015;
        var crop = page.State.Crop;
        _area = crop?.Area ?? new Rect(_size);
        _name = crop?.Name ?? CropSpec.Full;
        _output = crop?.Output;

        Title = $"Vùng in — Trang {page.Number} (khổ gốc {Papers.Describe(_size)})";
        Board.Width = _size.Width;
        Board.Height = _size.Height;
        Picture.Source = image;
        Picture.Width = _size.Width;
        Picture.Height = _size.Height;
        // Nét vẽ khung không phụ thuộc mức thu phóng của trang
        var unit = Math.Max(_size.Width, _size.Height) / 700;
        Box.StrokeThickness = 2.5 * unit;
        Handle.StrokeThickness = 1.5 * unit;
        Handle.Width = Handle.Height = 14 * unit;
        BoxLabelText.FontSize = 12 * unit;
        BoxLabel.Padding = new Thickness(4 * unit, 1 * unit, 4 * unit, 1 * unit);
        GuideV.X1 = GuideV.X2 = _size.Width / 2;
        GuideV.Y2 = _size.Height;
        GuideH.Y1 = GuideH.Y2 = _size.Height / 2;
        GuideH.X2 = _size.Width;
        GuideV.StrokeThickness = GuideH.StrokeThickness = unit;

        _mini = new PageItem(page.State) { Thumbnail = page.Thumbnail ?? image };
        Mini.Page = _mini;

        foreach (var (key, name) in PresetNames())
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
        };
        Refresh();
    }

    /// <summary>Vùng được chọn; null là bỏ vùng in (toàn trang, giữ khổ gốc).</summary>
    public CropSpec? Result { get; private set; }

    /// <summary>Các trang sẽ nhận vùng in (cùng khổ gốc với trang đang sửa).</summary>
    public IReadOnlyList<PageItem> Targets { get; private set; } = [];

    /// <summary>Số trang đang chọn bị bỏ qua vì khác khổ.</summary>
    public int Skipped { get; private set; }

    private bool Landscape => _size.Width >= _size.Height;

    private IEnumerable<(string Key, string Name)> PresetNames() => Landscape
        ? [("full", CropSpec.Full), ("left", "Nửa trái"), ("right", "Nửa phải")]
        : [("full", CropSpec.Full), ("top", "Nửa trên"), ("bottom", "Nửa dưới")];

    private Rect PresetArea(string key) => key switch
    {
        "left" => new Rect(0, 0, _size.Width / 2, _size.Height),
        "right" => new Rect(_size.Width / 2, 0, _size.Width / 2, _size.Height),
        "top" => new Rect(0, 0, _size.Width, _size.Height / 2),
        "bottom" => new Rect(0, _size.Height / 2, _size.Width, _size.Height / 2),
        _ => new Rect(_size),
    };

    private bool SameSize(PageItem page) =>
        Math.Abs(page.State.SourceSize.Width - _size.Width) < 1 && Math.Abs(page.State.SourceSize.Height - _size.Height) < 1;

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
        _area = PresetArea(key);
        _name = PresetNames().First(p => p.Key == key).Name;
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
            _name = MatchName();
        }
        Refresh();
    }

    private string MatchName()
    {
        foreach (var (key, name) in PresetNames())
        {
            var r = PresetArea(key);
            if (Math.Abs(r.X - _area.X) < 0.5 && Math.Abs(r.Y - _area.Y) < 0.5 && Math.Abs(r.Width - _area.Width) < 0.5 && Math.Abs(r.Height - _area.Height) < 0.5)
                return name;
        }
        return Custom;
    }

    private void StartDrag(MouseButtonEventArgs e, bool resize)
    {
        _drag = (resize, e.GetPosition(Board), _area);
        Board.CaptureMouse();
        e.Handled = true;
    }

    private double Snap(double value, params double[] targets)
    {
        foreach (var target in targets)
            if (Math.Abs(value - target) < _snap) return target;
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
        _name = MatchName();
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
        _mini.State = _page.State with { Rotation = 0, Crop = BuildCrop() };
    }

    private static void Place(FrameworkElement element, Rect area)
    {
        Canvas.SetLeft(element, area.X);
        Canvas.SetTop(element, area.Y);
        element.Width = Math.Max(0, area.Width);
        element.Height = Math.Max(0, area.Height);
    }

    /// <summary>Toàn trang và giữ khổ thì không cần vùng in.</summary>
    private CropSpec? BuildCrop() => _name == CropSpec.Full && _output is null ? null : new CropSpec(_area, _name, _output);

    private void Finish(CropSpec? result)
    {
        Result = result;
        if (ScopeSame.IsChecked == true) Targets = _all.Where(SameSize).ToList();
        else if (ScopeSelected.IsChecked == true)
        {
            Targets = _selection.Where(SameSize).ToList();
            Skipped = _selection.Count - Targets.Count;
        }
        else Targets = [_page];
        DialogResult = true;
    }

    private void OnApply(object sender, RoutedEventArgs e) => Finish(BuildCrop());
    private void OnClear(object sender, RoutedEventArgs e) => Finish(null);
}
