using System.Windows;

namespace Fev.PdfUtility.Views;

/// <summary>Hỏi mật khẩu của một file PDF.</summary>
public partial class PasswordWindow : Window
{
    private string? _answer;

    internal PasswordWindow(string fileName, bool wrong)
    {
        InitializeComponent();
        FileText.Text = $"Nhập mật khẩu để mở {fileName}";
        ErrorText.Visibility = wrong ? Visibility.Visible : Visibility.Collapsed;
        Loaded += (_, _) => Password.Focus();
    }

    /// <summary>Trả về mật khẩu đã nhập, null khi bấm Huỷ. <paramref name="wrong"/>: lần nhập trước không đúng.</summary>
    public static string? Ask(string fileName, bool wrong)
    {
        var dialog = new PasswordWindow(fileName, wrong);
        MessageWindow.ShowOver(dialog);
        return dialog._answer;
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        OpenButton.IsEnabled = Password.SecurePassword.Length > 0;
        ErrorText.Visibility = Visibility.Collapsed;
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        _answer = Password.Password;
        Close();
    }
}
