using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Fev.PdfUtility.Models;

namespace Fev.PdfUtility.Views;

/// <summary>
/// Bảng chọn màu: ô đậm nhạt, ống hút, ô tròn màu đang chọn, thanh sắc màu và 3 ô R G B (đổi được sang HEX).
/// Đổi tới đâu báo <see cref="Picked"/> tới đó.
/// </summary>
internal sealed class ColorPicker : Border
{
    private const double Inner = 254, SquareHeight = 150, HueWidth = 140;

    private readonly Rectangle _base = new() { Width = Inner, Height = SquareHeight };
    private readonly Ellipse _dot = new() { Width = 12, Height = 12, Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false };
    private readonly Ellipse _ring = new() { Width = 14, Height = 14, Stroke = Brushes.Black, StrokeThickness = 1, IsHitTestVisible = false };
    private readonly Ellipse _thumb = new() { Width = 16, Height = 16, Stroke = Brushes.White, StrokeThickness = 3, IsHitTestVisible = false };
    private readonly Ellipse _now = new() { Width = 34, Height = 34, Stroke = Brushes.Silver, StrokeThickness = 1 };
    private readonly TextBox[] _boxes = new TextBox[3];
    private readonly TextBlock[] _names = new TextBlock[3];
    private readonly StackPanel[] _columns = new StackPanel[3];

    // Sắc màu 0–360, độ đậm và độ sáng 0–1. Giữ riêng vì màu xám / đen không suy ngược ra sắc màu được
    private double _hue = 360, _saturation, _value = 1;
    private bool _showing;

    public event Action<string>? Picked;
    public event Action? EyeDrop;

    public string Color { get; private set; } = PageMask.White;
    internal bool Hex { get; private set; }
    internal TextBox[] Boxes => _boxes;

    public ColorPicker()
    {
        Width = Inner + 2;
        Background = Brushes.White;
        BorderBrush = (Brush)Application.Current.FindResource("Edge");
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(8);
        Focusable = true;

        var square = new Canvas { Width = Inner, Height = SquareHeight, ClipToBounds = true, Cursor = Cursors.Cross };
        square.Children.Add(_base);
        square.Children.Add(new Rectangle { Width = Inner, Height = SquareHeight, Fill = new LinearGradientBrush(Colors.Transparent, Colors.Black, 90) });
        square.Children.Add(_ring);
        square.Children.Add(_dot);
        Drag(square, at => PickShade(at.X / Inner, at.Y / SquareHeight));

        // Trái sang phải: đỏ, tím, xanh dương, xanh lơ, xanh lá, vàng, đỏ
        var rainbow = new GradientStopCollection();
        for (var i = 0; i <= 6; i++) rainbow.Add(new GradientStop(FromHsv(360 - i * 60, 1, 1), i / 6.0));
        var hue = new Canvas { Width = HueWidth, Height = 18, Background = Brushes.Transparent, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
        var track = new Rectangle { Width = HueWidth, Height = 12, RadiusX = 6, RadiusY = 6, Fill = new LinearGradientBrush(rainbow, 0) };
        Canvas.SetTop(track, 3);
        Canvas.SetTop(_thumb, 1);
        hue.Children.Add(track);
        hue.Children.Add(_thumb);
        Drag(hue, at => PickHue(at.X / HueWidth));

        var drop = new Button { Style = (Style)Application.Current.FindResource("IconChip"), BorderBrush = Brushes.Transparent };
        Glyph.SetData(drop, (Geometry)Application.Current.FindResource("IconDrop"));
        AutomationProperties.SetName(drop, "Hút màu trên màn hình");
        drop.ToolTip = "Hút màu trên màn hình";
        drop.Click += (_, _) => EyeDrop?.Invoke();

        var middle = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 10, 8, 10) };
        _now.Margin = new Thickness(6, 0, 10, 0);
        middle.Children.Add(drop);
        middle.Children.Add(_now);
        middle.Children.Add(hue);

        var fields = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 8, 10) };
        for (var i = 0; i < 3; i++)
        {
            var box = new TextBox { Style = (Style)Application.Current.FindResource("Field"), Width = 62, TextAlignment = TextAlignment.Center };
            box.TextChanged += (_, _) => Typed();
            // Gõ dở rồi bỏ đi thì ghi lại đúng màu đang dùng
            box.LostKeyboardFocus += (_, _) => Show(null);
            _boxes[i] = box;
            _names[i] = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0), FontSize = 12 };
            _columns[i] = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            _columns[i].Children.Add(box);
            _columns[i].Children.Add(_names[i]);
            fields.Children.Add(_columns[i]);
        }
        var mode = new Button { Content = "⇅", Style = (Style)Application.Current.FindResource("Chip"), Width = 24, Padding = new Thickness(0), Margin = new Thickness(0), BorderBrush = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Top, ToolTip = "Đổi RGB / HEX" };
        AutomationProperties.SetName(mode, "Đổi RGB / HEX");
        mode.Click += (_, _) => ToggleHex();
        fields.Children.Add(mode);

        var panel = new StackPanel();
        panel.Children.Add(square);
        panel.Children.Add(middle);
        panel.Children.Add(fields);
        Child = panel;
        Load(Color);
    }

    /// <summary>Đặt màu đang dùng khi mở bảng, không báo <see cref="Picked"/>.</summary>
    public void Load(string color)
    {
        var (r, g, b) = PageMask.ParseColor(color);
        Color = Text(r, g, b);
        (_hue, _saturation, _value) = ToHsv(r, g, b, _hue);
        Show(null);
    }

    /// <summary>Bấm trong ô lớn: ngang là độ đậm, dọc là độ tối (0–1).</summary>
    internal void PickShade(double x, double y)
    {
        _saturation = Math.Clamp(x, 0, 1);
        _value = 1 - Math.Clamp(y, 0, 1);
        FromSliders();
    }

    /// <summary>Bấm trên thanh sắc màu (0–1 từ trái).</summary>
    internal void PickHue(double x)
    {
        _hue = 360 * (1 - Math.Clamp(x, 0, 1));
        FromSliders();
    }

    internal void ToggleHex()
    {
        Hex = !Hex;
        Show(null);
    }

    private void FromSliders()
    {
        var c = FromHsv(_hue, _saturation, _value);
        Color = Text(c.R, c.G, c.B);
        Show(null);
        Picked?.Invoke(Color);
    }

    private void Typed()
    {
        if (_showing) return;
        string color;
        if (Hex)
        {
            var text = _boxes[0].Text.Trim().TrimStart('#');
            if (text.Length != 6 || !int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _)) return;
            color = "#" + text.ToUpperInvariant();
        }
        else
        {
            var parts = new byte[3];
            for (var i = 0; i < 3; i++)
                if (!byte.TryParse(_boxes[i].Text.Trim(), out parts[i])) return;
            color = Text(parts[0], parts[1], parts[2]);
        }
        var (r, g, b) = PageMask.ParseColor(color);
        Color = color;
        (_hue, _saturation, _value) = ToHsv(r, g, b, _hue);
        Show(Keyboard.FocusedElement as TextBox);
        Picked?.Invoke(Color);
    }

    /// <summary>Đưa màu đang dùng ra các phần của bảng; không ghi đè ô <paramref name="typing"/> đang gõ.</summary>
    private void Show(TextBox? typing)
    {
        _showing = true;
        var (r, g, b) = PageMask.ParseColor(Color);
        _base.Fill = new LinearGradientBrush(Colors.White, FromHsv(_hue, 1, 1), 0);
        Canvas.SetLeft(_dot, _saturation * Inner - 6);
        Canvas.SetTop(_dot, (1 - _value) * SquareHeight - 6);
        Canvas.SetLeft(_ring, _saturation * Inner - 7);
        Canvas.SetTop(_ring, (1 - _value) * SquareHeight - 7);
        _thumb.Fill = new SolidColorBrush(FromHsv(_hue, 1, 1));
        Canvas.SetLeft(_thumb, (1 - _hue / 360) * HueWidth - 8);
        _now.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));
        string[] names = Hex ? ["HEX", "", ""] : ["R", "G", "B"];
        string[] values = Hex ? [Color, "", ""] : [$"{r}", $"{g}", $"{b}"];
        for (var i = 0; i < 3; i++)
        {
            _columns[i].Visibility = names[i].Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            _names[i].Text = names[i];
            if (_boxes[i] != typing) _boxes[i].Text = values[i];
        }
        _boxes[0].Width = Hex ? 202 : 62;
        _showing = false;
    }

    private static void Drag(FrameworkElement area, Action<Point> at)
    {
        area.MouseLeftButtonDown += (_, e) =>
        {
            area.CaptureMouse();
            at(e.GetPosition(area));
            e.Handled = true;
        };
        area.MouseMove += (_, e) =>
        {
            if (area.IsMouseCaptured) at(e.GetPosition(area));
        };
        area.MouseLeftButtonUp += (_, _) => area.ReleaseMouseCapture();
    }

    private static string Text(byte r, byte g, byte b) => $"#{r:X2}{g:X2}{b:X2}";

    private static System.Windows.Media.Color FromHsv(double hue, double saturation, double value)
    {
        byte Part(double n)
        {
            var k = (n + hue / 60) % 6;
            return (byte)Math.Round(255 * (value - value * saturation * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1))));
        }
        return System.Windows.Media.Color.FromRgb(Part(5), Part(3), Part(1));
    }

    private static (double Hue, double Saturation, double Value) ToHsv(byte r, byte g, byte b, double keep)
    {
        double max = Math.Max(r, Math.Max(g, b)), span = max - Math.Min(r, Math.Min(g, b));
        var hue = span == 0 ? keep : 60 * (max == r ? ((g - b) / span + 6) % 6 : max == g ? (b - r) / span + 2 : (r - g) / span + 4);
        return (hue == 0 ? 360 : hue, max == 0 ? 0 : span / max, max / 255);
    }
}
