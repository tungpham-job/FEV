using System.Windows;
using System.Windows.Controls;

namespace Fev.BugReport.Views;

/// <summary>
/// Cột Width="Auto" luôn rộng đủ nội dung: khi bảng thiếu chỗ, DataGrid tự bóp cột Auto làm cụt chữ,
/// nên lấy bề rộng nội dung đã đo làm bề rộng tối thiểu (thiếu chỗ thì bảng cuộn ngang).
/// </summary>
public static class FitColumns
{
    public static readonly DependencyProperty EnabledProperty =
        DependencyProperty.RegisterAttached("Enabled", typeof(bool), typeof(FitColumns), new PropertyMetadata(false, OnEnabled));

    public static bool GetEnabled(DataGrid grid) => (bool)grid.GetValue(EnabledProperty);

    public static void SetEnabled(DataGrid grid, bool value) => grid.SetValue(EnabledProperty, value);

    private static void OnEnabled(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DataGrid grid && e.NewValue is true) grid.LayoutUpdated += (_, _) => Apply(grid);
    }

    private static void Apply(DataGrid grid)
    {
        foreach (var column in grid.Columns)
        {
            if (!column.Width.IsAuto) continue;
            var wanted = Math.Min(Math.Ceiling(column.Width.DesiredValue), column.MaxWidth);
            if (wanted > column.MinWidth) column.MinWidth = wanted;
        }
    }
}
