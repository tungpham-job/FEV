using System.Windows;
using Fev.BugReport.Models;

namespace Fev.BugReport.Views;

/// <summary>Hộp Phân công: mở ra là giá trị hiện tại của báo cáo; chưa đổi gì thì nút Xác nhận mờ.</summary>
public partial class AssignWindow : Window
{
    private readonly SavedReportRow _row;

    public AssignWindow(SavedReportRow row, IEnumerable<string> names, bool fromList)
    {
        InitializeComponent();
        _row = row;
        ReportText.Text = $"Báo cáo: {row.Title}" + (row.ToolName.Length > 0 ? $" · {row.ToolName}" : "") + $" · {row.ItemCount} mục";
        AssigneeBox.ItemsSource = names.ToList();
        // Có danh sách người phụ trách thì chỉ chọn trong đó
        AssigneeBox.IsReadOnly = fromList;
        AssigneeBox.Text = row.AssigneeText;
        StatusBox.ItemsSource = ReportTracking.StatusTexts;
        StatusBox.SelectedIndex = row.StatusIndex;
        Loaded += (_, _) => AssigneeBox.Focus();
    }

    /// <summary>Tên đã chọn hoặc gõ ("(chưa phân công)" và trống là bỏ phân công).</summary>
    public string Assignee => AssigneeBox.Text.Trim() is var name && name == ReportTracking.Unassigned ? "" : AssigneeBox.Text.Trim();

    public OverallStatus Status => (OverallStatus)Math.Max(0, StatusBox.SelectedIndex);

    private void Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || AcceptButton is null) return;
        // ComboBox đổi Text sau SelectionChanged: đọc lại khi xong
        Dispatcher.BeginInvoke(() => AcceptButton.IsEnabled = Assignee != _row.Assignee || Status != _row.Status);
    }

    private void Accept(object sender, RoutedEventArgs e) => DialogResult = true;
}
