using System.Windows;
using System.Windows.Controls;
using Fev.BugReport.ViewModels;

namespace Fev.BugReport.Views;

/// <summary>Ảnh đang sửa hoặc video đang xem, dùng chung cho hàng chờ và báo cáo.</summary>
public partial class ShotView : UserControl
{
    public ShotView() => InitializeComponent();

    /// <summary>Xem toàn màn hình ảnh đang sửa; ‹ › đi qua các ảnh, video cùng danh sách.</summary>
    private void FullScreenImage(object sender, RoutedEventArgs e)
    {
        if (DataContext is ShotListViewModel { Selected: { } shot } list)
            FullScreenWindow.Open(Window.GetWindow(this), [.. list.Items], shot);
    }

    /// <summary>Xem toàn màn hình video đang xem, tiếp tục đúng chỗ (đang phát thì phát tiếp).</summary>
    private void FullScreenVideo(object? sender, EventArgs e)
    {
        if (DataContext is ShotListViewModel { Selected: { } shot } list)
            FullScreenWindow.Open(Window.GetWindow(this), [.. list.Items], shot, Player);
    }
}
