using System.Windows;
using Fev.BugReport.ViewModels;

namespace Fev.BugReport.Views;

/// <summary>Cửa sổ Nhật ký báo cáo (nút Xem Log): chỉ đọc. Không thêm phím tắt (người dùng chưa yêu cầu).</summary>
public partial class LogWindow : Window
{
    private readonly LogViewModel _model;
    private readonly Action<string> _openFolder;

    public LogWindow(LogViewModel model, Action<string> openFolder)
    {
        InitializeComponent();
        DataContext = _model = model;
        _openFolder = openFolder;
    }

    public LogViewModel Model => _model;

    private void Refresh(object sender, RoutedEventArgs e) => _model.Reload();

    private void OpenFolder(object sender, RoutedEventArgs e) => _openFolder(_model.LogFolder);

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
}
