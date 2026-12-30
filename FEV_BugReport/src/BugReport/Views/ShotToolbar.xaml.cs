using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace Fev.BugReport.Views;

/// <summary>Hàng công cụ sửa ảnh, dùng chung cho hàng chờ và màn hình viết báo cáo.</summary>
public partial class ShotToolbar : UserControl
{
    private const double FullWidth = 900;

    public static readonly DependencyProperty IsCompactProperty = DependencyProperty.Register(nameof(IsCompact), typeof(bool), typeof(ShotToolbar));

    public ShotToolbar() => InitializeComponent();

    public bool IsCompact { get => (bool)GetValue(IsCompactProperty); set => SetValue(IsCompactProperty, value); }

    /// <summary>Bấm công cụ Ảnh (chỉ có khi vẽ chú thích lên video).</summary>
    public event EventHandler? ImageRequested;

    /// <summary>
    /// Dùng để vẽ chú thích lên video: bỏ Cắt và dòng Chọn nhanh, thêm công cụ Ảnh sau Che,
    /// và Hoàn tác, Làm lại dùng lịch sử sửa của cả video (<paramref name="undo"/>, <paramref name="redo"/>) thay cho lịch sử của ảnh.
    /// </summary>
    public void UseForVideo(ICommand undo, ICommand redo, ICommand rotateLeft, ICommand rotateRight)
    {
        CropTool.Visibility = QuickRow.Visibility = Visibility.Collapsed;
        ImageTool.Visibility = Visibility.Visible;
        foreach (var button in new[] { UndoTool, RedoTool, RotateLeftTool, RotateRightTool }) BindingOperations.ClearBinding(button, Button.CommandProperty);
        UndoTool.Command = undo;
        RedoTool.Command = redo;
        // Xoay cả video (mọi đoạn), không phải chỉ khung hình đang dừng
        RotateLeftTool.Command = rotateLeft;
        RotateRightTool.Command = rotateRight;
        RotateLeftTool.ToolTip = "Xoay cả video 90° ngược chiều kim đồng hồ; chú thích xoay theo. Bấm Lưu video để ghi ra file";
        RotateRightTool.ToolTip = "Xoay cả video 90° theo chiều kim đồng hồ; chú thích xoay theo. Bấm Lưu video để ghi ra file";
    }

    private void ImageToolClick(object sender, RoutedEventArgs e) => ImageRequested?.Invoke(this, EventArgs.Empty);

    private void FitLabels(object sender, SizeChangedEventArgs e) => IsCompact = e.NewSize.Width < FullWidth;
}
