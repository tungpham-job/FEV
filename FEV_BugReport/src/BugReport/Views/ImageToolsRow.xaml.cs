using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Fev.BugReport.Views;

/// <summary>Hàng công cụ sửa ảnh (Kho media, Báo cáo đang sửa): công cụ vẽ, rồi Sao chép ảnh, Xuất ảnh ở cuối hàng.</summary>
public partial class ImageToolsRow : UserControl
{
    /// <summary>Hàng công cụ vẽ thu gọn (chỉ biểu tượng) cần chừng này chỗ; ít hơn thì Hoàn tác, Làm lại bị khuất.</summary>
    private const double ToolsMinWidth = 420;

    public ImageToolsRow() => InitializeComponent();

    private void RowSized(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged) Fit();
    }

    /// <summary>Khung hẹp thì Sao chép ảnh rồi tới Xuất ảnh chỉ còn biểu tượng (tên hiện khi rê chuột).</summary>
    private void Fit()
    {
        var width = Row.ActualWidth;
        if (width <= 0) return;
        var any = new Size(double.PositiveInfinity, double.PositiveInfinity);
        double Need(bool copyFull, bool saveFull)
        {
            Label(CopyButton, "Sao chép ảnh", copyFull);
            Label(SaveButton, "Xuất ảnh", saveFull);
            CopyButton.Measure(any);
            SaveButton.Measure(any);
            return ToolsMinWidth + CopyButton.DesiredSize.Width + SaveButton.DesiredSize.Width + 24;
        }
        if (Need(true, true) <= width) return;
        if (Need(false, true) <= width) return;
        Need(false, false);
    }

    private static void Label(Button button, string text, bool full)
    {
        AutomationProperties.SetName(button, text);
        if (full)
        {
            if (button.Content as string == text) return;
            button.Content = text;
            button.ClearValue(WidthProperty);
            button.ClearValue(PaddingProperty);
        }
        else
        {
            button.Content = null;
            button.Width = 40;
            button.Padding = new Thickness(0);
        }
    }
}
