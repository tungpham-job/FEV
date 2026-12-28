using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Fev.BugReport.Views;

/// <summary>Thông báo nhỏ ở góc phải dưới sau khi chụp, tự đóng và không lấy tiêu điểm của ứng dụng đang test.</summary>
public partial class ToastWindow : Window
{
    private readonly Action _open;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };

    public ToastWindow(string text, BitmapSource? picture, string label, Action open)
    {
        _open = open;
        InitializeComponent();
        Text.Text = text;
        Picture.Source = picture;
        OpenButton.Content = label;
        _timer.Tick += (_, _) => Close();
        MouseEnter += (_, _) => _timer.Stop();
        MouseLeave += (_, _) => _timer.Start();
        Closed += (_, _) => _timer.Stop();
        Loaded += (_, _) =>
        {
            Left = SystemParameters.WorkArea.Right - ActualWidth - 16;
            Top = SystemParameters.WorkArea.Bottom - ActualHeight - 16;
            _timer.Start();
        };
    }

    private void Open(object sender, RoutedEventArgs e)
    {
        Close();
        _open();
    }
}
