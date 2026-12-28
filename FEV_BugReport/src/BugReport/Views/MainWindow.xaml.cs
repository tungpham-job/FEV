using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Fev.BugReport.Models;
using Fev.BugReport.ViewModels;

namespace Fev.BugReport.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _model;
    private readonly Action _capture;
    private readonly Action _record;
    private readonly Action _settings;
    private readonly Action _close;

    public MainWindow(MainViewModel model, Action capture, Action record, Action settings, Action close)
    {
        InitializeComponent();
        DataContext = _model = model;
        _capture = capture;
        _record = record;
        _settings = settings;
        _close = close;
        // Màn hình nhỏ hoặc tỷ lệ lớn: cửa sổ không bao giờ to hơn vùng làm việc
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        model.PropertyChanged += OnModelChanged;
        model.AskOverwrite = AskOverwrite;
        model.AskDeleteSaved = title => new ConfirmWindow($"Xoá báo cáo \"{title}\"?",
            $"Báo cáo được chuyển vào thư mục {System.IO.Path.Combine(Services.SharedReports.DefaultRoot, "Delete")}, không bị xoá hẳn. Máy khác bấm Làm mới sẽ không thấy báo cáo này nữa.",
            "Xoá", "Huỷ") { Owner = this }.ShowDialog() == true;
        model.AskDraftFirst = count => new ConfirmWindow("Đang có báo cáo chưa lưu",
            $"Báo cáo đang sửa có {count} mục. Lưu hoặc huỷ các mục đó trước khi sửa báo cáo khác.",
            "Mở báo cáo đang sửa", "Để sau", danger: false) { Owner = this }.ShowDialog() == true;
        // Mục vừa tạo từ Kho media: gõ ngay nội dung báo cáo
        model.WroteItem += () => Dispatcher.BeginInvoke(() => TitleBox.Focus(), System.Windows.Threading.DispatcherPriority.Input);
        BugList.Reordered += (item, index) => _model.MoveBug((BugItem)item, index);
    }

    /// <summary>True khi đang thoát hẳn; bình thường nút đóng chỉ ẩn cửa sổ xuống khay hệ thống.</summary>
    public bool AllowClose { get; set; }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (AllowClose) return;
        e.Cancel = true;
        // Không được ẩn cửa sổ ngay trong lúc đang xử lý lệnh đóng
        Dispatcher.BeginInvoke(_close);
    }

    /// <summary>
    /// Esc cũng ẩn cửa sổ. Ô chọn đang mở hoặc chữ đang gõ trên ảnh tự nhận Esc trước nên không tới đây;
    /// giữ phím thì bỏ qua, để một lần nhấn không vừa bỏ việc dở vừa ẩn cửa sổ.
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape || e.IsRepeat || Keyboard.Modifiers != ModifierKeys.None) return;
        e.Handled = true;
        _close();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Thiếu ô bắt buộc: đưa con trỏ vào ô thiếu đầu tiên
        if (e.PropertyName is nameof(MainViewModel.ReportTitleMissing) or nameof(MainViewModel.DepartmentMissing) or nameof(MainViewModel.ProposerMissing))
        {
            Control? first = _model.ReportTitleMissing ? ReportTitleBox : _model.DepartmentMissing ? DepartmentBox : _model.ProposerMissing ? ProposerBox : null;
            if (first is not null) Dispatcher.BeginInvoke(() => first.Focus(), System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    private void OpenSettings(object sender, RoutedEventArgs e) => _settings();

    private void Capture(object sender, RoutedEventArgs e) => _capture();

    private void Record(object sender, RoutedEventArgs e) => _record();


    private void AddToExisting(object sender, RoutedEventArgs e)
    {
        // Chốt danh sách ảnh trước khi mở hộp thoại, vì phím tắt vẫn có thể chụp thêm ảnh
        var shots = _model.Queue.Picked;
        var dialog = new PickBugWindow(_model.Bugs, shots.Count) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.Chosen is { } bug) _model.MoveToReport(bug, shots);
    }

    /// <summary>Báo cáo tải về được lưu lại: lưu đè bản cũ hay lưu thành báo cáo mới.</summary>
    private SaveChoice AskOverwrite(string title)
    {
        var dialog = new ConfirmWindow("Báo cáo này đã có trên thư mục dùng chung",
            $"\"{title}\" được tải về từ thư mục dùng chung. Lưu đè bản cũ, hay lưu thành một báo cáo mới?",
            "Lưu đè", "Huỷ", "Lưu thành báo cáo mới") { Owner = this };
        if (dialog.ShowDialog() != true) return SaveChoice.Cancel;
        return dialog.OtherChosen ? SaveChoice.New : SaveChoice.Overwrite;
    }

    private void ExportExcel(object sender, RoutedEventArgs e)
    {
        if (_model.PrepareExport() is { } export) new ExportWindow(export) { Owner = this }.ShowDialog();
    }

    private void CancelReport(object sender, RoutedEventArgs e)
    {
        if (_model.HasDraftText)
        {
            var count = _model.ReportShots.Items.Count;
            var detail = count > 0
                ? $"Nội dung đã nhập sẽ bị bỏ. {count} ảnh hoặc video sẽ về lại Kho media, giữ nguyên các hình đã vẽ và vùng che."
                : "Nội dung đã nhập sẽ bị bỏ.";
            if (new ConfirmWindow($"Huỷ {_model.Selected!.Code}?", detail, "Huỷ báo cáo", "Viết tiếp") { Owner = this }.ShowDialog() != true) return;
        }
        _model.CancelReport();
    }

    private void OpenMenu(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        // Menu nằm ngoài cây giao diện, phải tự đưa dữ liệu vào để lệnh còn hiệu lực cả lúc menu đang đóng
        button.ContextMenu.DataContext = _model;
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.Placement = PlacementMode.Bottom;
        button.ContextMenu.IsOpen = true;
    }

    private void ScrollToSelected(object sender, SelectionChangedEventArgs e)
    {
        if (BugList.SelectedItem is { } bug) BugList.ScrollIntoView(bug);
    }
}
