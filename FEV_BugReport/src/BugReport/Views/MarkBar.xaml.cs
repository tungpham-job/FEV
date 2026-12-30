using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Fev.BugReport.Capture;
using Fev.BugReport.Editing;
using Fev.BugReport.Models;

namespace Fev.BugReport.Views;

/// <summary>
/// Thanh dọc đổi kiểu, màu, cỡ, viền và lớp của các hình đang chọn, cùng số bắt đầu khi làm việc với số.
/// Chọn khác loại thì chỉ còn phần Lớp; không chọn gì thì ẩn.
/// </summary>
public partial class MarkBar : UserControl
{
    private static readonly (string Name, string Color)[] LineColors =
        [("Đỏ", MarkColor.ToHex(MarkColor.Red)), ("Xanh dương", "#1F5FBF"), ("Xanh lá", "#1E8E3E")];
    private static readonly (string Name, string Color)[] MaskColors =
        [("Xám", MarkColor.ToHex(MarkColor.Gray)), ("Đen", MarkColor.ToHex(MarkColor.Black)), ("Trắng", "#FFFFFF")];

    private ShotEditorModel? _model;
    private bool _keepColor;

    public MarkBar()
    {
        InitializeComponent();
        foreach (var (button, edge) in new[] { (WhiteEdge, TextEdge.White), (BlackEdge, TextEdge.Black), (NoEdge, TextEdge.None) }) button.Content = EdgeIcon(edge);
        PickerPopup.PlacementTarget = this;
        Picker.Picked += color => _model?.Preview(color);
        Picker.Finished += keep =>
        {
            _keepColor = keep;
            PickerPopup.IsOpen = false;
        };
        DataContextChanged += (_, _) => Attach(DataContext as ShotEditorModel);
    }

    /// <summary>Xong một lựa chọn mở cửa sổ khác, trả tiêu điểm về vùng ảnh.</summary>
    public event Action? Finished;

    // Bấm vào chỗ trống trên thanh không được thành bấm lên ảnh
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) => e.Handled = true;

    private IEnumerable<ToggleButton> Swatches => Colors.Children.OfType<ToggleButton>().Take(3);

    private void Attach(ShotEditorModel? model)
    {
        if (_model is not null) _model.Changed -= Refresh;
        _model = model;
        if (_model is not null) _model.Changed += Refresh;
        Refresh();
    }

    private void Refresh()
    {
        var kind = _model?.StyleKind;
        var numbers = _model?.ShowsNumberStart == true;
        var layers = _model?.ShowsLayer == true;
        if (_model is null || (kind is null && !numbers && !layers))
        {
            Visibility = Visibility.Collapsed;
            PickerPopup.IsOpen = false;
            return;
        }
        Visibility = Visibility.Visible;
        var marks = _model.SelectedMarks;
        var isMask = kind == MarkKind.Mask;

        Show(LayerPart, layers);
        TopButton.IsEnabled = UpButton.IsEnabled = _model.CanRaise;
        DownButton.IsEnabled = BottomButton.IsEnabled = _model.CanLower;

        Show(StartPart, numbers);
        var start = _model.NumberStart;
        StartText.Text = start.ToString(CultureInfo.InvariantCulture);
        Minus.IsEnabled = start > 1;
        var next = _model.ContinueNumber;
        ContinueButton.IsEnabled = next is { } n && n != start;
        ContinueButton.ToolTip = next is null ? "Không có ảnh nào phía trước có số để nối tiếp" : $"Bắt đầu từ {next}, nối tiếp ảnh phía trước";

        Show(FillPart, isMask);
        SolidButton.IsChecked = marks.All(m => !m.IsPixel);
        PixelButton.IsChecked = marks.All(m => m.IsPixel);

        // Đang dùng công cụ Số mà chưa chọn số nào thì chỉ có số bắt đầu
        Show(ColorPart, kind is not null && !marks.All(m => m.IsPixel));
        var colors = marks.Select(m => MarkColor.ToHex(MarkColor.Of(m))).Distinct().ToList();
        var only = colors.Count == 1 ? colors[0] : null;
        var known = isMask ? MaskColors : LineColors;
        foreach (var (button, (name, color)) in Swatches.Zip(known))
        {
            button.ToolTip = name;
            button.Tag = color;
            button.IsChecked = only == color;
            MarkColor.TryParse(color, out var fill);
            ((Ellipse)button.Content).Fill = new SolidColorBrush(fill);
        }
        CustomButton.IsChecked = only is not null && known.All(c => c.Color != only);
        DropButton.IsChecked = false;

        Show(EdgePart, kind == MarkKind.Text);
        foreach (var button in new[] { WhiteEdge, BlackEdge, NoEdge })
            button.IsChecked = marks.All(m => EdgeOf(m).ToString() == (string)button.Tag);

        Show(SizePart, kind is MarkKind.Rect or MarkKind.Arrow or MarkKind.Text);
        var isText = kind == MarkKind.Text;
        SizeCaption.Text = isText ? "Cỡ chữ" : "Nét";
        Show(Letters, isText);
        Show(Strokes, !isText);
        foreach (var button in Letters.Children.OfType<ToggleButton>().Concat(Strokes.Children.OfType<ToggleButton>()))
            button.IsChecked = marks.All(m => Math.Abs(m.Size - SizeOf(button)) < 0.01);
    }

    private static void Show(UIElement part, bool visible) => part.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Chữ của bản cũ không ghi viền: chữ tối là viền trắng, chữ sáng có viền tối riêng nên không trùng ô nào.</summary>
    private static TextEdge EdgeOf(Mark mark) =>
        mark.Edge != TextEdge.Auto ? mark.Edge : MarkColor.IsLight(MarkColor.Of(mark)) ? TextEdge.Auto : TextEdge.White;

    /// <summary>Chữ A đỏ có viền như thật. Viền trắng đặt trên nền xám để nhìn thấy được.</summary>
    private FrameworkElement EdgeIcon(TextEdge edge)
    {
        var letter = new FormattedText("A", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.ExtraBold, FontStretches.Normal), 17, Brushes.Black, 1.25).BuildGeometry(new Point());
        var bounds = letter.Bounds;
        letter.Transform = new TranslateTransform(-bounds.X + 2, -bounds.Y + 2);
        var shape = new Grid { Width = bounds.Width + 4, Height = bounds.Height + 4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (edge != TextEdge.None)
            shape.Children.Add(new Path { Data = letter, Stroke = edge == TextEdge.White ? Brushes.White : new SolidColorBrush(MarkColor.Black), StrokeThickness = edge == TextEdge.White ? 3 : 1.6, StrokeLineJoin = PenLineJoin.Round });
        shape.Children.Add(new Path { Data = letter, Fill = new SolidColorBrush(MarkColor.Red) });
        var icon = new Grid { Width = 22, Height = 22 };
        if (edge == TextEdge.White) icon.Children.Add(new Border { Background = (Brush)FindResource("Muted"), CornerRadius = new CornerRadius(4) });
        icon.Children.Add(shape);
        return icon;
    }

    private static double SizeOf(object button) => double.Parse((string)((FrameworkElement)button).Tag, CultureInfo.InvariantCulture);

    // Bấm vào nút đang sáng sẽ làm nó tắt, nên luôn đọc lại từ hình sau khi bấm
    private void Apply(Action<ShotEditorModel> change)
    {
        if (_model is not null) change(_model);
        Refresh();
    }

    private void PickSolid(object sender, RoutedEventArgs e) => Apply(m => m.SetPixel(false));
    private void PickPixel(object sender, RoutedEventArgs e) => Apply(m => m.SetPixel(true));
    private void PickColor(object sender, RoutedEventArgs e) => Apply(m => m.SetColor((string)((FrameworkElement)sender).Tag));
    private void PickSize(object sender, RoutedEventArgs e) => Apply(m => m.SetSize(SizeOf(sender)));
    private void PickEdge(object sender, RoutedEventArgs e) => Apply(m => m.SetEdge(Enum.Parse<TextEdge>((string)((FrameworkElement)sender).Tag)));
    private void MoveLayer(object sender, RoutedEventArgs e) => Apply(m => m.MoveLayer(Enum.Parse<LayerMove>((string)((FrameworkElement)sender).Tag)));
    private void StepDown(object sender, RoutedEventArgs e) => Apply(m => m.SetNumberStart(m.NumberStart - 1));
    private void StepUp(object sender, RoutedEventArgs e) => Apply(m => m.SetNumberStart(m.NumberStart + 1));

    private void ContinueNumbers(object sender, RoutedEventArgs e) => Apply(m =>
    {
        if (m.ContinueNumber is { } start) m.SetNumberStart(start);
    });

    private void OpenPicker(object sender, RoutedEventArgs e)
    {
        Refresh();
        if (_model?.SelectedMarks.FirstOrDefault() is not { } mark) return;
        // Bấm ra ngoài để đóng cũng là lấy màu, chỉ Esc mới bỏ
        _keepColor = true;
        PickerPopup.IsOpen = true;
        Picker.Open(MarkColor.Of(mark));
    }

    private void PickerClosed(object? sender, EventArgs e)
    {
        _model?.EndPreview(_keepColor);
        Finished?.Invoke();
    }

    private void PickFromScreen(object sender, RoutedEventArgs e)
    {
        Refresh();
        var model = _model;
        var owner = Window.GetWindow(this);
        try
        {
            ColorDropWindow.Start(color =>
            {
                owner?.Activate();
                if (color is not null) model?.SetColor(color);
                Finished?.Invoke();
            });
        }
        catch (Win32Exception ex)
        {
            MessageBox.Show($"Không đọc được màu trên màn hình: {Services.Problem.Reason(ex)}", "Bug Report", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
