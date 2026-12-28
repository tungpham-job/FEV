using System.Windows;
using System.Windows.Media;

namespace Fev.BugReport.Views;

/// <summary>Biểu tượng của một nút, đặt trong XAML bằng v:Glyph.Data. Mẫu nút trong Theme.xaml sẽ vẽ nó trước phần chữ.</summary>
public static class Glyph
{
    public static readonly DependencyProperty DataProperty = DependencyProperty.RegisterAttached("Data", typeof(Geometry), typeof(Glyph));
    public static readonly DependencyProperty IsFilledProperty = DependencyProperty.RegisterAttached("IsFilled", typeof(bool), typeof(Glyph));

    public static Geometry? GetData(DependencyObject target) => (Geometry?)target.GetValue(DataProperty);
    public static void SetData(DependencyObject target, Geometry? value) => target.SetValue(DataProperty, value);
    public static bool GetIsFilled(DependencyObject target) => (bool)target.GetValue(IsFilledProperty);
    public static void SetIsFilled(DependencyObject target, bool value) => target.SetValue(IsFilledProperty, value);
}
