using System.Windows;
using System.Windows.Interop;
using FuruToolLauncher.Core;
using Forms = System.Windows.Forms;

namespace FuruToolLauncher.UI;

/// <summary>Ô ở góc dưới bên phải trong lúc chép file từ ổ mạng về; có nút hủy. Không lấy focus.</summary>
public partial class DownloadNotice : Window
{
    /// <summary>Chép xong nhanh hơn thì không hiện, để khỏi nháy.</summary>
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(300);

    private readonly CancellationTokenSource _cancel = new();

    public DownloadNotice(string toolName)
    {
        InitializeComponent();
        Theme.Attach(this);
        NameText.Text = Catalog.CleanName(toolName);
    }

    /// <summary>Chạy việc chép ở luồng khác. Bấm Hủy thì thôi chờ ngay, kể cả khi ổ mạng đang treo.</summary>
    /// <exception cref="OperationCanceledException">Người dùng hủy.</exception>
    public async Task<T> RunAsync<T>(Func<IProgress<(long Done, long Total)>, CancellationToken, T> work)
    {
        var progress = new Progress<(long Done, long Total)>(Report);
        CancellationToken token = _cancel.Token;
        Task<T> task = Task.Run(() => work(progress, token));
        try
        {
            if (await Task.WhenAny(task, Task.Delay(Delay)) != task) ShowInCorner();
            return await task.WaitAsync(token);
        }
        finally
        {
            Close();
        }
    }

    private void Report((long Done, long Total) value)
    {
        if (value.Total <= 0) return;
        Bar.IsIndeterminate = false;
        Bar.Value = (double)value.Done / value.Total;
        DetailText.Text = $"Đang tải từ ổ mạng… {value.Done / 1048576.0:0.0} / {value.Total / 1048576.0:0.0} MB";
    }

    private void OnCancel(object sender, RoutedEventArgs e) => _cancel.Cancel();

    private void ShowInCorner()
    {
        Opacity = 0;
        Show();
        IntPtr handle = new WindowInteropHelper(this).Handle;
        int style = NativeMethods.GetWindowLong(handle, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLong(handle, NativeMethods.GWL_EXSTYLE, style | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE);

        const uint move = NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE;
        System.Drawing.Rectangle area = Forms.Screen.PrimaryScreen!.WorkingArea;
        // Sang màn hình chính trước để Windows áp dụng đúng tỷ lệ phóng to, rồi mới đo kích thước
        NativeMethods.SetWindowPos(handle, IntPtr.Zero, area.Left, area.Top, 0, 0, move);
        UpdateLayout();
        if (NativeMethods.GetWindowRect(handle, out NativeMethods.RECT rect))
            NativeMethods.SetWindowPos(handle, IntPtr.Zero, area.Right - (rect.Right - rect.Left), area.Bottom - (rect.Bottom - rect.Top), 0, 0, move);
        Opacity = 1;
    }
}
