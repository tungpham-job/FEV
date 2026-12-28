using System.Windows;
using System.Windows.Controls;

namespace Fev.BugReport.Views;

/// <summary>Hàng công cụ sửa ảnh, dùng chung cho hàng chờ và màn hình viết báo cáo.</summary>
public partial class ShotToolbar : UserControl
{
    private const double FullWidth = 675;

    public static readonly DependencyProperty IsCompactProperty = DependencyProperty.Register(nameof(IsCompact), typeof(bool), typeof(ShotToolbar));

    public ShotToolbar() => InitializeComponent();

    public bool IsCompact { get => (bool)GetValue(IsCompactProperty); set => SetValue(IsCompactProperty, value); }

    private void FitLabels(object sender, SizeChangedEventArgs e) => IsCompact = e.NewSize.Width < FullWidth;
}
