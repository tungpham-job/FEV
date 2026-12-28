using System.Windows;

namespace Fev.BugReport.Views;

/// <summary>Hỏi lại trước khi bỏ một thứ gì đó. Phải bấm nút để đồng ý, Enter không tự đồng ý; Esc là thôi.</summary>
public partial class ConfirmWindow : Window
{
    /// <param name="other">Nút thứ ba ở giữa, ví dụ "Lưu thành báo cáo mới"; null là không có.</param>
    /// <param name="danger">Nút đồng ý màu đỏ (xoá, ghi đè); false là nút chính màu xanh.</param>
    public ConfirmWindow(string question, string detail, string accept, string keep, string? other = null, bool danger = true)
    {
        InitializeComponent();
        Question.Text = question;
        Detail.Text = detail;
        AcceptButton.Content = accept;
        KeepButton.Content = keep;
        if (!danger) AcceptButton.Style = (Style)FindResource("Primary");
        if (other is not null)
        {
            OtherButton.Content = other;
            OtherButton.Visibility = Visibility.Visible;
            // Ba nút cần rộng hơn, để nút Huỷ không bị cắt
            Width = 500;
        }
    }

    /// <summary>Đã bấm nút thứ ba.</summary>
    public bool OtherChosen { get; private set; }

    private void Accept(object sender, RoutedEventArgs e) => DialogResult = true;

    private void ChooseOther(object sender, RoutedEventArgs e)
    {
        OtherChosen = true;
        DialogResult = true;
    }
}
