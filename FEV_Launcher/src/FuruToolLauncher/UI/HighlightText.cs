using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace FuruToolLauncher.UI;

/// <param name="Brush">Màu của phần chữ này; null thì theo màu chữ xung quanh.</param>
public sealed record TextPart(string Text, Brush? Brush);

/// <summary>Cho phép gắn dữ liệu cho TextBlock có nhiều màu chữ, vì Inlines không gắn trực tiếp được.</summary>
public static class HighlightText
{
    public static readonly DependencyProperty PartsProperty = DependencyProperty.RegisterAttached(
        "Parts", typeof(IReadOnlyList<TextPart>), typeof(HighlightText), new PropertyMetadata(null, OnChanged));

    public static IReadOnlyList<TextPart>? GetParts(TextBlock block) => (IReadOnlyList<TextPart>?)block.GetValue(PartsProperty);

    public static void SetParts(TextBlock block, IReadOnlyList<TextPart>? value) => block.SetValue(PartsProperty, value);

    private static void OnChanged(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        var block = (TextBlock)target;
        block.Inlines.Clear();
        foreach (TextPart part in (IReadOnlyList<TextPart>?)e.NewValue ?? [])
        {
            var run = new Run(part.Text);
            if (part.Brush is not null)
            {
                run.Foreground = part.Brush;
                run.FontWeight = FontWeights.Bold;
            }
            block.Inlines.Add(run);
        }
    }
}
