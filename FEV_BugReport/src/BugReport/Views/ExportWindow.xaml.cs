using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using Fev.BugReport.ViewModels;

namespace Fev.BugReport.Views;

public partial class ExportWindow : Window
{
    private readonly ExportViewModel _model;

    public ExportWindow(ExportViewModel model)
    {
        InitializeComponent();
        DataContext = _model = model;
        // Đã chọn nơi lưu rồi, nên xuất luôn khi mở hộp
        Loaded += async (_, _) => await _model.ExportAsync();
    }

    /// <summary>Đóng trong lúc đang xuất là dừng xuất; file cũ chưa bị đụng tới.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        _model.Cancel();
    }

    private async void Export(object sender, RoutedEventArgs e) => await _model.ExportAsync();

    private void OpenFile(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(_model.FilePath) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception ex)
        {
            MessageBox.Show(this, $"Không mở được file: {Services.Problem.Reason(ex)}\n\n{_model.FilePath}", "Bug Report", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}