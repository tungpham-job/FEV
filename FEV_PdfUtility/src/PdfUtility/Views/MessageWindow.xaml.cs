using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Fev.PdfUtility.Views;

public enum MessageKind { Question, Warning, Error }

/// <summary>
/// Hộp thông báo của ứng dụng, thay MessageBox của Windows: MessageBox dùng font hệ thống (thiếu chữ tiếng Việt trên máy Nhật)
/// và chữ trên nút theo ngôn ngữ của Windows.
/// </summary>
public partial class MessageWindow : Window
{
    private int _answer;

    internal MessageWindow(string text, MessageKind kind, string[] buttons)
    {
        InitializeComponent();
        Message.Text = text;
        Sign.Text = kind == MessageKind.Question ? "?" : "!";
        Badge.Background = kind switch
        {
            MessageKind.Question => (Brush)FindResource("Pick"),
            MessageKind.Warning => new SolidColorBrush(Color.FromRgb(0xB2, 0x5E, 0x00)),
            _ => (Brush)FindResource("Danger"),
        };
        for (var i = 0; i < buttons.Length; i++)
        {
            var answer = i;
            var button = new Button { Content = buttons[i], MinWidth = 76, Margin = new Thickness(i == 0 ? 0 : 8, 0, 0, 0), IsCancel = i == 0 };
            if (i == buttons.Length - 1) button.Style = (Style)FindResource("PrimaryButton");
            button.Click += (_, _) =>
            {
                _answer = answer;
                Close();
            };
            Choices.Children.Add(button);
        }
    }

    /// <summary>
    /// Hiện thông báo và trả về thứ tự nút đã bấm. Nút đầu là nút thôi (cũng là khi bấm Esc hoặc đóng hộp), nút cuối là việc chính.
    /// </summary>
    public static int Ask(string text, MessageKind kind, params string[] buttons)
    {
        var dialog = new MessageWindow(text, kind, buttons);
        ShowOver(dialog);
        return dialog._answer;
    }

    /// <summary>Mở hộp thoại giữa cửa sổ đang dùng.</summary>
    internal static void ShowOver(Window dialog)
    {
        var windows = Application.Current.Windows.OfType<Window>().Where(w => w != dialog && w.IsVisible).ToList();
        dialog.Owner = windows.FirstOrDefault(w => w.IsActive) ?? windows.LastOrDefault();
        dialog.WindowStartupLocation = dialog.Owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        // Đang chờ (mở file) mà phải hỏi thì trả lại con trỏ thường trong lúc hỏi
        var cursor = Mouse.OverrideCursor;
        Mouse.OverrideCursor = null;
        try
        {
            dialog.ShowDialog();
        }
        finally
        {
            Mouse.OverrideCursor = cursor;
        }
    }

    public static void Show(string text, MessageKind kind) => Ask(text, kind, "Đóng");
}
