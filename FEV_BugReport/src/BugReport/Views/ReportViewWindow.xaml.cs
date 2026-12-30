using System.ComponentModel;
using System.Windows;
using Fev.BugReport.Models;
using Fev.BugReport.ViewModels;

namespace Fev.BugReport.Views;

/// <summary>
/// Cửa sổ Xem báo cáo đã lưu: chỉ xem, không sửa. Mở được nhiều cửa sổ cùng lúc để so sánh.
/// Sửa báo cáo và Xuất Excel giao lại cho cửa sổ chính.
/// </summary>
public partial class ReportViewWindow : Window
{
    private readonly ReportViewModel _model;
    private readonly Action<SavedReportRow>? _edit;
    private readonly Action<SavedReportRow> _export;

    public ReportViewWindow(ReportViewModel model, Action<SavedReportRow>? edit, Action<SavedReportRow> export)
    {
        InitializeComponent();
        DataContext = _model = model;
        _edit = edit;
        // Máy không được sửa báo cáo đã gửi thì không có nút Sửa
        if (edit is null) EditButton.Visibility = Visibility.Collapsed;
        _export = export;
        SetTitle();
        model.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(ReportViewModel.Title)) SetTitle(); };
    }

    private void SetTitle() => Title = $"Xem báo cáo · {_model.Title}";

    private void Refresh(object sender, RoutedEventArgs e) => _model.Reload();

    private void Export(object sender, RoutedEventArgs e) => _export(_model.Row);

    private void Edit(object sender, RoutedEventArgs e)
    {
        var row = _model.Row;
        Close();
        _edit?.Invoke(row);
    }

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();

    private string ContextOf() => _model.SelectedItem is { } item ? $"{item.Code} · {item.Title}" : "";

    /// <summary>Xem toàn màn hình ảnh đang xem; ‹ › đi qua các ảnh, video của mục.</summary>
    private void FullScreenImage(object sender, RoutedEventArgs e)
    {
        if (_model is { SelectedItem: { } item, SelectedShot: { } shot }) FullScreenWindow.Open(this, item.Shots, shot, context: ContextOf(), savedOnly: true);
    }

    /// <summary>Xem toàn màn hình video đang xem, tiếp tục đúng chỗ.</summary>
    private void FullScreenVideo(object? sender, EventArgs e)
    {
        if (_model is { SelectedItem: { } item, SelectedShot: { } shot }) FullScreenWindow.Open(this, item.Shots, shot, Player, ContextOf(), savedOnly: true);
    }

    /// <summary>Esc đóng cửa sổ Xem (người dùng yêu cầu). Chế độ toàn màn hình là cửa sổ riêng nên Esc ở đó chỉ thoát toàn màn hình.</summary>
    protected override void OnKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != System.Windows.Input.Key.Escape || e.IsRepeat) return;
        e.Handled = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Đóng file video đang phát để thư mục dùng chung không bị giữ
        Player.Shot = null;
        base.OnClosing(e);
    }
}
