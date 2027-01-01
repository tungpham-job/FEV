using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>Hộp thoại nhỏ: hỏi xác nhận, có thể kèm một ô chọn, hoặc nhập một tên.</summary>
public partial class ConfirmDialog : Window
{
    private Action<string>? _saveName;

    public ConfirmDialog(string title, string body, string okLabel, bool danger, string? option = null, bool optionChecked = false)
    {
        InitializeComponent();
        WindowLook.Apply(this);
        Heading.Text = title;
        Body.Text = body;
        OkButton.Content = okLabel;
        OkButton.Style = (Style)FindResource("Primary");
        // Việc không hoàn lại được thì Enter không kích hoạt ngay
        if (danger) CancelButton.Focus();
        else OkButton.IsDefault = true;
        Option.Content = option;
        Option.IsChecked = option is not null && optionChecked;
        Option.Visibility = option is null ? Visibility.Collapsed : Visibility.Visible;
        NameForm.Visibility = Visibility.Collapsed;
    }

    /// <summary>Chữ của nút không làm gì; mặc định là Hủy.</summary>
    public string CloseLabel
    {
        set => CancelButton.Content = value;
    }

    /// <summary>Đường dẫn để trong phần Chi tiết, gập sẵn; null thì không có phần này.</summary>
    public string? DetailPath
    {
        set
        {
            DetailText.Text = value;
            DetailPart.Visibility = value is null ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>Cách chép ra clipboard; test thay bằng cách khác để không đụng clipboard thật.</summary>
    public Action<string> CopyText { get; set; } = Clipboard.SetText;

    /// <summary>Tiêu đề khi hỏi xóa một ô trên launcher.</summary>
    public static string DeleteTitle(bool isFolder) => isFolder ? "Xóa folder?" : "Xóa tool?";

    public static bool Ask(Window owner, string title, string body, string okLabel, bool danger = false) =>
        new ConfirmDialog(title, body, okLabel, danger) { Owner = owner }.ShowDialog() == true;

    /// <summary>Thông báo chỉ có nút Đóng.</summary>
    public static ConfirmDialog CreateMessage(string title, string body)
    {
        var dialog = new ConfirmDialog(title, body, "", danger: false);
        dialog.OkButton.Visibility = Visibility.Collapsed;
        dialog.CancelButton.Content = "Đóng";
        dialog.CancelButton.IsDefault = true;
        dialog.CancelButton.Focus();
        return dialog;
    }

    public static void ShowMessage(Window owner, string title, string body, string? detailPath = null)
    {
        ConfirmDialog dialog = CreateMessage(title, body);
        dialog.DetailPath = detailPath;
        dialog.Owner = owner;
        dialog.Topmost = owner.Topmost;
        // Launcher nằm sát góc màn hình, căn theo nó thì hộp thoại có thể tràn ra ngoài
        if (owner is LauncherWindow) dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        dialog.ShowDialog();
    }

    public static (bool Ok, bool OptionChecked) AskWithOption(Window owner, string title, string body, string okLabel, string? option, bool optionChecked)
    {
        var dialog = new ConfirmDialog(title, body, okLabel, danger: true, option, optionChecked) { Owner = owner };
        bool ok = dialog.ShowDialog() == true;
        return (ok, ok && dialog.Option.IsChecked == true);
    }

    /// <param name="save">Lưu tên; lỗi <see cref="UserException"/> được hiện ngay trong hộp thoại.</param>
    public static bool EditName(Window owner, string title, string label, int maxLength, string okLabel, string name, Action<string> save)
    {
        var dialog = new ConfirmDialog(title, "", okLabel, danger: false) { Owner = owner, _saveName = save };
        dialog.BodyScroll.Visibility = Visibility.Collapsed;
        dialog.NameForm.Visibility = Visibility.Visible;
        dialog.NameLabel.Content = label;
        dialog.NameBox.MaxLength = maxLength;
        dialog.NameBox.Text = name;
        dialog.NameBox.SelectAll();
        dialog.NameBox.Focus();
        return dialog.ShowDialog() == true;
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        try
        {
            CopyText(DetailText.Text);
            CopyButton.Content = "Đã sao chép";
        }
        catch (ExternalException ex)
        {
            // Ứng dụng khác đang giữ clipboard
            Log.Write("Không sao chép được đường dẫn", ex);
            CopyButton.Content = "Chưa sao chép được, bấm lại";
        }
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        try
        {
            _saveName?.Invoke(NameBox.Text);
            DialogResult = true;
        }
        catch (Exception ex) when (ex is UserException or IOException or UnauthorizedAccessException)
        {
            ErrorText.Text = ex.Message;
        }
    }
}
