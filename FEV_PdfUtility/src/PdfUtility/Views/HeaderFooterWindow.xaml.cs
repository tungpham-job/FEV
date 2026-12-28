using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Fev.PdfUtility.Models;
using Fev.PdfUtility.ViewModels;

namespace Fev.PdfUtility.Views;

/// <summary>Đặt header/footer cho cả tài liệu, xem trước ngay trên từng trang (có viền đỏ cho dải che).</summary>
public partial class HeaderFooterWindow : Window
{
    private static readonly double[] Sizes = [8, 9, 10, 11, 12, 14, 16, 18];
    private readonly MainViewModel _model;
    private readonly TextBox[] _slots;
    private readonly PageItem _preview;
    private TextBox _focused;
    private DateStyle _dateStyle;
    private string _topColor;
    private string _bottomColor;
    private int _index;
    private int _imageRequest;
    private bool _loading = true;

    public HeaderFooterWindow(MainViewModel model, PageItem? start)
    {
        InitializeComponent();
        _model = model;
        _slots = [Slot0, Slot1, Slot2, Slot3, Slot4, Slot5];
        _focused = Slot4;
        _index = start is null ? Math.Min(1, model.Pages.Count - 1) : start.Number - 1;
        _preview = new PageItem(model.Pages[_index].State);
        Preview.Page = _preview;

        var hf = model.HeaderFooter;
        RemoveButton.IsEnabled = hf.Enabled;
        for (var i = 0; i < 6; i++)
        {
            var slot = _slots[i];
            slot.Text = hf.Slots[i];
            slot.ToolTip = HeaderFooter.SlotNames[i];
            slot.GotKeyboardFocus += (_, _) => _focused = slot;
            slot.TextChanged += (_, _) => Refresh();
        }
        foreach (var size in Sizes) FontSizeBox.Items.Add(size.ToString(CultureInfo.InvariantCulture));
        FontSizeBox.Text = hf.FontSize.ToString(CultureInfo.InvariantCulture);
        FontSizeBox.SelectionChanged += (_, _) => Dispatcher.BeginInvoke(Refresh);
        FontSizeBox.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => Refresh()));

        _dateStyle = hf.DateStyle;
        foreach (var style in new[] { DateStyle.Dot, DateStyle.Slash, DateStyle.Japanese })
            DateStyles.Children.Add(Chip((hf with { DateStyle = style }).DateText, "date", style == _dateStyle, () => _dateStyle = style));

        StartBox.Text = hf.StartNumber.ToString();
        SkipFirstBox.IsChecked = hf.SkipFirst;
        DateBox.SelectedDate = hf.Date;
        LoadMask(hf.MaskTop, MaskTopOn, MaskTopHeight, MaskTopL, MaskTopC, MaskTopR);
        LoadMask(hf.MaskBottom, MaskBottomOn, MaskBottomHeight, MaskBottomL, MaskBottomC, MaskBottomR);
        _topColor = hf.MaskTop.Color;
        _bottomColor = hf.MaskBottom.Color;

        StartBox.TextChanged += (_, _) => Refresh();
        SkipFirstBox.Click += (_, _) => Refresh();
        DateBox.SelectedDateChanged += (_, _) => Refresh();
        foreach (var box in new[] { MaskTopOn, MaskBottomOn }) box.Click += (_, _) => Refresh();
        foreach (var box in new[] { MaskTopHeight, MaskBottomHeight }) box.TextChanged += (_, _) => Refresh();
        foreach (var toggle in new[] { MaskTopL, MaskTopC, MaskTopR, MaskBottomL, MaskBottomC, MaskBottomR }) toggle.Click += (_, _) => Refresh();
        MaskTopPick.Click += (_, _) => PickColor(color => _topColor = color);
        MaskBottomPick.Click += (_, _) => PickColor(color => _bottomColor = color);
        MaskTopWhite.Click += (_, _) => { _topColor = MaskBand.White; Refresh(); };
        MaskBottomWhite.Click += (_, _) => { _bottomColor = MaskBand.White; Refresh(); };

        _loading = false;
        Loaded += (_, _) => Slot4.Focus();
        Refresh();
        LoadSharpImage();
    }

    /// <summary>Header/footer đã chọn; Enabled = false khi bấm "Bỏ Header / Footer".</summary>
    public HeaderFooter? Result { get; private set; }

    private RadioButton Chip(string text, string group, bool on, Action pick)
    {
        var chip = new RadioButton { Content = text, GroupName = group, IsChecked = on, Style = (Style)FindResource("ChipRadio"), Focusable = false };
        chip.Checked += (_, _) =>
        {
            pick();
            Refresh();
        };
        return chip;
    }

    private static void LoadMask(MaskBand band, CheckBox on, TextBox height, ToggleButton left, ToggleButton center, ToggleButton right)
    {
        on.IsChecked = band.On;
        height.Text = band.HeightMm.ToString("0.#");
        left.IsChecked = band.Left;
        center.IsChecked = band.Center;
        right.IsChecked = band.Right;
    }

    private static MaskBand ReadMask(CheckBox on, TextBox height, ToggleButton left, ToggleButton center, ToggleButton right,
        string color, Border swatch, Button pick, Button white)
    {
        var h = double.TryParse(height.Text.Trim(), out var mm) ? Math.Clamp(mm, 3, 60) : 12;
        var enabled = on.IsChecked == true;
        foreach (var part in new Control[] { height, left, center, right, pick, white }) part.IsEnabled = enabled;
        var band = new MaskBand(enabled, h, left.IsChecked == true, center.IsChecked == true, right.IsChecked == true, color);
        var (r, g, b) = band.Rgb;
        swatch.Background = new SolidColorBrush(Color.FromRgb(r, g, b));
        swatch.ToolTip = color;
        swatch.Opacity = enabled ? 1 : 0.4;
        return band;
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
        SkipFirstBox.IsChecked == true,
        _dateStyle,
        DateBox.SelectedDate ?? DateTime.Today,
        ReadMask(MaskTopOn, MaskTopHeight, MaskTopL, MaskTopC, MaskTopR, _topColor, MaskTopSwatch, MaskTopPick, MaskTopWhite),
        ReadMask(MaskBottomOn, MaskBottomHeight, MaskBottomL, MaskBottomC, MaskBottomR, _bottomColor, MaskBottomSwatch, MaskBottomPick, MaskBottomWhite));

    private void Refresh()
    {
        if (_loading) return;
        var page = _model.Pages[_index];
        _preview.State = page.State;
        _preview.Thumbnail = page.Thumbnail;
        _preview.Overlay = _model.OverlayFor(Read(), _index, showMask: true);
        PreviewLabel.Text = $"Trang {_index + 1} / {_model.Pages.Count}";
    }

    /// <summary>Ảnh thu nhỏ hơi mờ khi xem lớn: vẽ lại trang ở độ phân giải cao, bỏ kết quả nếu đã chuyển trang khác.</summary>
    private async void LoadSharpImage()
    {
        Preview.Image = null;
        var page = _model.Pages[_index];
        if (page.State.SourcePath is not { } path) return;
        var request = ++_imageRequest;
        var image = await _model.Source.RenderAsync(path, page.State.SourceIndex, 1600);
        if (request == _imageRequest) Preview.Image = image;
    }

    /// <summary>Ống hút: bấm vào chỗ bất kỳ trên màn hình (kể cả trang xem trước) để lấy màu cho dải che.</summary>
    private void PickColor(Action<string> use) => ColorDropWindow.Start(color =>
    {
        Activate();
        if (color is null) return;
        use(color);
        Refresh();
    });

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
        _focused.Text = (string)((Button)sender).Tag;
        _focused.CaretIndex = _focused.Text.Length;
        _focused.Focus();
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
