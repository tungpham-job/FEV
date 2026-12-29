using System.Windows;
using System.Windows.Media;

namespace Fev.PdfUtility.Views;

/// <summary>Biểu tượng gắn vào nút: <c>v:Glyph.Data="{StaticResource IconSave}"</c>.</summary>
public static class Glyph
{
    public static readonly DependencyProperty DataProperty =
        DependencyProperty.RegisterAttached("Data", typeof(Geometry), typeof(Glyph), new FrameworkPropertyMetadata(null));

    public static Geometry? GetData(DependencyObject target) => (Geometry?)target.GetValue(DataProperty);
    public static void SetData(DependencyObject target, Geometry? value) => target.SetValue(DataProperty, value);

    /// <summary>Nút mở menu: vẽ thêm mũi tên nhỏ sau chữ.</summary>
    public static readonly DependencyProperty MenuProperty =
        DependencyProperty.RegisterAttached("Menu", typeof(bool), typeof(Glyph), new FrameworkPropertyMetadata(false));

    public static bool GetMenu(DependencyObject target) => (bool)target.GetValue(MenuProperty);
    public static void SetMenu(DependencyObject target, bool value) => target.SetValue(MenuProperty, value);

    /// <summary>Chấm cam ở góc nút thanh công cụ (Lưu: còn thay đổi chưa lưu).</summary>
    public static readonly DependencyProperty BadgeProperty =
        DependencyProperty.RegisterAttached("Badge", typeof(bool), typeof(Glyph), new FrameworkPropertyMetadata(false));

    public static bool GetBadge(DependencyObject target) => (bool)target.GetValue(BadgeProperty);
    public static void SetBadge(DependencyObject target, bool value) => target.SetValue(BadgeProperty, value);

    /// <summary>Góc bo của nút nằm trong nhóm nút liền nhau (Lưới / Dải), để khớp với góc bo của khung ngoài.</summary>
    public static readonly DependencyProperty CornerProperty =
        DependencyProperty.RegisterAttached("Corner", typeof(CornerRadius), typeof(Glyph), new FrameworkPropertyMetadata(new CornerRadius(0)));

    public static CornerRadius GetCorner(DependencyObject target) => (CornerRadius)target.GetValue(CornerProperty);
    public static void SetCorner(DependencyObject target, CornerRadius value) => target.SetValue(CornerProperty, value);
}
