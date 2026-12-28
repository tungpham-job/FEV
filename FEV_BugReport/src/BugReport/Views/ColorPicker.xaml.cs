using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Fev.BugReport.Editing;

namespace Fev.BugReport.Views;

/// <summary>Bảng chọn màu tuỳ ý: ô độ đậm nhạt, dải màu và ô nhập mã #RRGGBB.</summary>
public partial class ColorPicker : UserControl
{
    // Giữ riêng ba thành phần: đi qua màu đen hay xám thì dải màu vẫn ở đúng chỗ
    private double _hue;
    private double _saturation;
    private double _value;
    private bool _showing;

    public ColorPicker() => InitializeComponent();

    /// <summary>Người dùng vừa đổi sang màu này, dạng #RRGGBB.</summary>
    public event Action<string>? Picked;

    /// <summary>Đóng bảng màu; true là lấy màu đang chọn.</summary>
    public event Action<bool>? Finished;

    public void Open(Color color)
    {
        Read(color);
        Show(updateCode: true);
        Code.Focus();
        Code.SelectAll();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // Phím gõ trong bảng màu không được thành lệnh xoá hình hay hoàn tác của vùng ảnh
        if (e.Key is Key.Enter or Key.Escape) Finished?.Invoke(e.Key == Key.Enter);
        else if (e.Key != Key.Delete && Keyboard.Modifiers != ModifierKeys.Control) return;
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) => e.Handled = true;

    private void Read(Color color)
    {
        double red = color.R / 255.0, green = color.G / 255.0, blue = color.B / 255.0;
        double most = Math.Max(red, Math.Max(green, blue)), range = most - Math.Min(red, Math.Min(green, blue));
        _value = most;
        _saturation = most > 0 ? range / most : 0;
        if (range <= 0) return;
        _hue = 60 * (most == red ? ((green - blue) / range + 6) % 6 : most == green ? (blue - red) / range + 2 : (red - green) / range + 4);
    }

    private static Color Make(double hue, double saturation, double value)
    {
        byte Part(int offset)
        {
            var k = (offset + hue / 60) % 6;
            return (byte)Math.Round(255 * (value - value * saturation * Math.Clamp(Math.Min(k, 4 - k), 0, 1)));
        }
        return Color.FromRgb(Part(5), Part(3), Part(1));
    }

    private void Show(bool updateCode)
    {
        var color = Make(_hue, _saturation, _value);
        Base.Background = new SolidColorBrush(Make(_hue, 1, 1));
        Sample.Fill = new SolidColorBrush(color);
        // Phần trong của bảng rộng 210: 232 trừ viền và lề hai bên
        Canvas.SetLeft(ShadeSpot, _saturation * 210);
        Canvas.SetTop(ShadeSpot, (1 - _value) * Shades.Height);
        Canvas.SetLeft(HueSpot, _hue / 360 * 210);
        if (!updateCode) return;
        _showing = true;
        Code.Text = MarkColor.ToHex(color);
        _showing = false;
    }

    private void StartDrag(object sender, MouseButtonEventArgs e)
    {
        ((UIElement)sender).CaptureMouse();
        Drag(sender, e);
        e.Handled = true;
    }

    private void Drag(object sender, MouseEventArgs e)
    {
        var area = (FrameworkElement)sender;
        if (!area.IsMouseCaptured) return;
        var at = e.GetPosition(area);
        double x = Math.Clamp(at.X / area.ActualWidth, 0, 1), y = Math.Clamp(at.Y / area.ActualHeight, 0, 1);
        if (area == Hues) _hue = Math.Min(359.9, x * 360);
        else (_saturation, _value) = (x, 1 - y);
        Show(updateCode: true);
        Picked?.Invoke(MarkColor.ToHex(Make(_hue, _saturation, _value)));
    }

    private void StopDrag(object sender, MouseButtonEventArgs e) => ((UIElement)sender).ReleaseMouseCapture();

    private void CodeTyped(object sender, TextChangedEventArgs e)
    {
        if (_showing || !MarkColor.TryParse(Code.Text, out var color)) return;
        Read(color);
        Show(updateCode: false);
        Picked?.Invoke(MarkColor.ToHex(color));
    }

    private void Finish(object sender, RoutedEventArgs e) => Finished?.Invoke(true);
}
