using System.Windows;
using Fev.BugReport.ViewModels;

namespace Fev.BugReport.Views;

/// <summary>Cửa sổ Nhật ký báo cáo (nút Xem Log): chỉ đọc. Không thêm phím tắt (người dùng chưa yêu cầu).</summary>
public partial class LogWindow : Window
{
    private readonly LogViewModel _model;
    private readonly Action<string> _openFolder;
    private readonly Action<string> _revealFolder;

    /// <param name="openFolder">Mở thư mục Log.</param>
    /// <param name="revealFolder">Mở Explorer tới thư mục báo cáo và chọn sẵn nó.</param>
    public LogWindow(LogViewModel model, Action<string> openFolder, Action<string> revealFolder)
    {
        InitializeComponent();
        DataContext = _model = model;
        // Màn hình nhỏ hoặc tỷ lệ lớn: cửa sổ không rộng quá vùng làm việc
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        _openFolder = openFolder;
        _revealFolder = revealFolder;
    }

    private void OpenReportFolder(object sender, RoutedEventArgs e)
    {
        if (_model.ReportFolder is { } folder) _revealFolder(folder);
    }

    public LogViewModel Model => _model;

    private void Refresh(object sender, RoutedEventArgs e) => _model.Reload();

    private void OpenFolder(object sender, RoutedEventArgs e) => _openFolder(_model.LogFolder);

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
}
