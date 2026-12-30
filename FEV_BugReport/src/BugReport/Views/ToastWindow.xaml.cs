using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Fev.BugReport.Views;

/// <summary>Thông báo nhỏ ở góc phải dưới sau khi chụp, tự đóng và không lấy tiêu điểm của ứng dụng đang test.</summary>
public partial class ToastWindow : Window
{
    private readonly Action _open;
    private readonly Action _write;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };

    /// <param name="open">Sửa ngay: mở ảnh, video ở Kho media.</param>
    /// <param name="write">Viết báo cáo ngay: tạo mục mới chứa ảnh, video đó.</param>
    public ToastWindow(string text, BitmapSource? picture, Action open, Action write)
    {
        _open = open;
        _write = write;
        InitializeComponent();
        Text.Text = text;
        Picture.Source = picture;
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

    private void Write(object sender, RoutedEventArgs e)
    {
        Close();
        _write();
    }
}
