using System.Collections;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>
/// Bọc quanh chữ của launcher để thêm bóng hoặc viền theo thiết lập. Hai thuộc tính đặt một lần ở phần tử gốc và truyền xuống mọi chỗ.
/// WPF không có sẵn viền chữ: bốn bóng cứng 1 px lồng nhau theo bốn hướng tạo thành viền kín.
/// </summary>
[ContentProperty(nameof(Child))]
public sealed class TextHalo : FrameworkElement
{
    private const int Depth = 4;

    public static readonly DependencyProperty KindProperty = DependencyProperty.RegisterAttached("Kind", typeof(TextEffectKind), typeof(TextHalo),
        new FrameworkPropertyMetadata(TextEffectKind.None, FrameworkPropertyMetadataOptions.Inherits, OnChanged));
    public static readonly DependencyProperty IsLightTextProperty = DependencyProperty.RegisterAttached("IsLightText", typeof(bool), typeof(TextHalo),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.Inherits, OnChanged));

    public static TextEffectKind GetKind(DependencyObject o) => (TextEffectKind)o.GetValue(KindProperty);
    public static void SetKind(DependencyObject o, TextEffectKind value) => o.SetValue(KindProperty, value);
    public static bool GetIsLightText(DependencyObject o) => (bool)o.GetValue(IsLightTextProperty);
    public static void SetIsLightText(DependencyObject o, bool value) => o.SetValue(IsLightTextProperty, value);

    // Mỗi lớp mang một hiệu ứng; lớp ngoài cùng đứng đầu
    private readonly ContainerVisual[] _layers = [.. Enumerable.Range(0, Depth).Select(_ => new ContainerVisual())];
    private UIElement? _child;

    public TextHalo()
    {
        for (int i = 1; i < Depth; i++) _layers[i - 1].Children.Add(_layers[i]);
        AddVisualChild(_layers[0]);
        Paint();
    }

    public UIElement? Child
    {
        get => _child;
        set
        {
            if (_child == value) return;
            if (_child is not null)
            {
                _layers[^1].Children.Clear();
                RemoveLogicalChild(_child);
            }
            _child = value;
            if (value is not null)
            {
                AddLogicalChild(value);
                _layers[^1].Children.Add(value);
            }
            InvalidateMeasure();
        }
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _layers[0];
    protected override IEnumerator LogicalChildren => (_child is null ? Array.Empty<UIElement>() : [_child]).GetEnumerator();

    protected override Size MeasureOverride(Size available)
    {
        _child?.Measure(available);
        return _child?.DesiredSize ?? default;
    }

    protected override Size ArrangeOverride(Size size)
    {
        _child?.Arrange(new Rect(size));
        return size;
    }

    private static void OnChanged(DependencyObject o, DependencyPropertyChangedEventArgs e) => (o as TextHalo)?.Paint();

    private void Paint()
    {
        Effect[] effects = Effects(GetKind(this), GetIsLightText(this));
        for (int i = 0; i < Depth; i++) _layers[i].Effect = i < effects.Length ? effects[i] : null;
    }

    // Chữ sáng thì bóng và viền tối, chữ tối thì ngược lại
    private static readonly Effect[] DarkShadow = Shadow(Colors.Black), LightShadow = Shadow(Colors.White);
    private static readonly Effect[] DarkOutline = Outline(Colors.Black), LightOutline = Outline(Colors.White);

    private static Effect[] Effects(TextEffectKind kind, bool isLight) => kind switch
    {
        TextEffectKind.Shadow => isLight ? DarkShadow : LightShadow,
        TextEffectKind.Outline => isLight ? DarkOutline : LightOutline,
        _ => [],
    };

    private static Effect[] Shadow(Color color) => [Create(color, 0, 0, 5, 0.6), Create(color, 270, 1, 3, 0.95)];

    private static Effect[] Outline(Color color) => [.. new[] { 270, 90, 180, 0 }.Select(d => Create(color, d, 1, 0, 0.8))];

    private static Effect Create(Color color, double direction, double depth, double blur, double opacity)
    {
        var effect = new DropShadowEffect { Color = color, Direction = direction, ShadowDepth = depth, BlurRadius = blur, Opacity = opacity };
        effect.Freeze();
        return effect;
    }
}
