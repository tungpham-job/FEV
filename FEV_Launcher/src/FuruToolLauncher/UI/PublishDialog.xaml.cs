using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>Chạy phát hành và hiện từng bước. Không đóng được khi đang chạy.</summary>
public partial class PublishDialog : Window
{
    private readonly AdminSession _session;
    private bool _running = true;

    /// <summary>Đang ghi vào thư mục nguồn; không được thoát ứng dụng lúc này.</summary>
    public static bool IsPublishing { get; private set; }

    public PublishDialog(AdminSession session)
    {
        _session = session;
        InitializeComponent();
        WindowLook.Apply(this);
        foreach (string step in Publisher.Steps) StepList.Children.Add(new TextBlock { Margin = new Thickness(0, 3, 0, 3), Tag = step });
        ShowSteps(0, failed: false);
        Loaded += async (_, _) => await RunAsync();
    }

    private void ShowSteps(int done, bool failed)
    {
        for (int i = 0; i < StepList.Children.Count; i++)
        {
            var text = (TextBlock)StepList.Children[i];
            string mark = i < done ? "✓" : i == done && failed ? "✗" : i == done ? "…" : "   ";
            text.Text = $"{mark}  {text.Tag}";
            text.Foreground = ColorMath.Frozen(ColorMath.Parse(
                i == done && failed ? "#B3261E" : i <= done ? "#22282E" : "#8B949C"));
            text.FontWeight = i == done && failed ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    private async Task RunAsync()
    {
        int done = 0;
        var progress = new Progress<int>(n =>
        {
            done = n;
            if (_running) ShowSteps(n, failed: false);
        });
        PublishResult result;
        IsPublishing = true;
        try
        {
            result = await Task.Run(() => Publisher.Publish(_session, progress));
            // Đợi các báo cáo tiến độ còn trong hàng đợi
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        }
        catch (Exception ex)
        {
            Log.Write("Lỗi ngoài dự kiến khi phát hành", ex);
            result = new PublishResult(0, ex.Message, false, []);
        }
        finally
        {
            IsPublishing = false;
            _running = false;
        }

        if (result.Succeeded)
        {
            Heading.Text = "Đã phát hành";
            ShowSteps(Publisher.Steps.Length, failed: false);
            ResultText.Text = $"Đã phát hành bản {result.Revision}. Nhân viên nhận thay đổi sau khi bấm Check for Update hoặc khởi động lại máy."
                + (result.Warnings.Count == 0 ? "" : "\n\nCần chú ý:\n" + string.Join("\n", result.Warnings.Select(w => "•  " + w)));
        }
        else
        {
            Heading.Text = "Chưa phát hành được";
            ShowSteps(done, failed: true);
            ResultText.Text = result.Error + "\n\nBản nháp vẫn được giữ.";
            if (result.Conflict) ReloadButton.Visibility = Visibility.Visible;
        }
        CloseButton.IsEnabled = true;
        CloseButton.Focus();
    }

    private async void OnReload(object sender, RoutedEventArgs e)
    {
        IsEnabled = false;
        bool ok = await Dialogs.RunAsync(this, () => Task.Run(_session.Discard));
        IsEnabled = true;
        if (ok) Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_running) e.Cancel = true;
        base.OnClosing(e);
    }
}
