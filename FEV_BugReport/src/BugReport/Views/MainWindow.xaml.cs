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
        FitActions();
        _dragWatch.Tick += (_, _) => { _dragWatch.Stop(); DropOverlay.Visibility = Visibility.Collapsed; };
        model.AskOverwrite = AskOverwrite;
        model.AskAssign = AskAssign;
        model.AskCleanup = groups =>
        {
            var dialog = new CleanupWindow(groups) { Owner = this };
            return dialog.ShowDialog() == true ? dialog.Chosen : null;
        };
        model.AskDeleteSaved = title => new ConfirmWindow($"Xoá báo cáo \"{title}\"?",
            "Báo cáo không bị xoá hẳn, có thể Hoàn tác ngay sau khi xoá. Máy khác bấm Làm mới sẽ không thấy báo cáo này nữa.",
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
    /// Esc bỏ chọn mọi đối tượng đang chọn (hình trên ảnh, chú thích, đoạn video); không đóng cửa sổ.
    /// Delete xoá đối tượng đang chọn: hình vẽ thì hỏi lại như trên khung ảnh, đoạn hay chú thích trên dòng thời gian thì xoá ngay (có Hoàn tác).
    /// Ô chọn đang mở, ô chữ, chữ đang gõ trên ảnh tự nhận phím trước nên không tới đây.
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.IsRepeat || Keyboard.Modifiers != ModifierKeys.None) return;
        if (Keyboard.FocusedElement is TextBoxBase or PasswordBox or ComboBox { IsEditable: true }) return;
        if (e.Key == Key.Escape)
        {
            _model.Queue.PickNone();
            _model.ReportShots.PickNone();
            e.Handled = true;
        }
        else if (e.Key == Key.Delete)
        {
            e.Handled = Visible<ShotStage>().Any(s => s.TryDelete()) || Visible<VideoPlayer>().Any(p => p.DeleteSelection());
        }
    }

    private IEnumerable<T> Visible<T>() where T : UIElement => Descendants<T>(this).Where(e => e.IsVisible).ToList();

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is T hit) yield return hit;
            foreach (var deeper in Descendants<T>(child)) yield return deeper;
        }
    }

    /// <summary>Cột Thao tác hẹp lại khi chỉ còn nút Xem và Xuất Excel.</summary>
    private void FitActions()
    {
        double width = _model.CanManage ? 196 : 90; // 90: hai nút Xem, Xuất Excel
        // Đặt cả bề rộng tối thiểu: khi nới lại, bảng không được bóp cột này để chia chỗ cho cột khác
        ActionsColumn.MinWidth = width;
        ActionsColumn.Width = width;
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.CanManage)) FitActions();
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
        var dialog = new ConfirmWindow("Báo cáo này đã được gửi trước đó",
            $"\"{title}\" được tải về để sửa. Lưu đè bản cũ, hay lưu thành một báo cáo mới?",
            "Lưu đè", "Huỷ", "Lưu thành báo cáo mới") { Owner = this };
        if (dialog.ShowDialog() != true) return SaveChoice.Cancel;
        return dialog.OtherChosen ? SaveChoice.New : SaveChoice.Overwrite;
    }

    private DragDropEffects _dropEffect;

    // Còn đang kéo trên cửa sổ thì Windows báo liên tục; ngừng báo (kéo ra, Esc, thả chỗ không nhận) thì tắt khung xanh
    private readonly System.Windows.Threading.DispatcherTimer _dragWatch = new() { Interval = TimeSpan.FromMilliseconds(300) };

    private void WatchDrag()
    {
        _dragWatch.Stop();
        _dragWatch.Start();
    }

    /// <summary>Hộp Phân công cho một báo cáo đã lưu; null là bấm Huỷ.</summary>
    private (string, Models.OverallStatus)? AskAssign(SavedReportRow row)
    {
        var dialog = new AssignWindow(row, _model.AssigneeChoices, _model.AssigneeFromList) { Owner = this };
        return dialog.ShowDialog() == true ? (dialog.Assignee, dialog.Status) : null;
    }

    /// <summary>Nút Phân công trên dòng.</summary>
    private void AssignSaved(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row) _ = _model.AssignSavedAsync(row);
    }

    /// <summary>Nút Thêm từ file… ở Kho media.</summary>
    private void AddFromFiles(object sender, RoutedEventArgs e) => _ = _model.AddFromFilesAsync();

    /// <summary>Các file đang kéo vào (từ Explorer, Desktop); null khi không phải file (ví dụ kéo đổi thứ tự ảnh trong danh sách).</summary>
    private static string[]? DraggedFiles(DragEventArgs e) =>
        e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null;

    /// <summary>Kéo file vào bất kỳ đâu trên cửa sổ: hiện khung xanh, ghi số file sẽ nhận. Thả ở tab nào cũng vào Kho media.</summary>
    private void OnFileDragOver(object sender, DragEventArgs e)
    {
        if (DraggedFiles(e) is not { } files) return;
        e.Handled = true;
        // Chuột di chuyển thì giữ kết quả lần đầu, không đọc lại thư mục mỗi lần
        if (e.RoutedEvent != PreviewDragEnterEvent && DropOverlay.IsVisible)
        {
            e.Effects = _dropEffect;
            WatchDrag();
            return;
        }
        var accepted = _model.IsImporting ? [] : Services.MediaImport.Collect(files, out _);
        // File không hỗ trợ vẫn cho thả, để báo cho người dùng biết vì sao không thêm được
        e.Effects = _dropEffect = _model.IsImporting ? DragDropEffects.None : DragDropEffects.Copy;
        int videos = accepted.Count(Services.MediaImport.IsVideo), images = accepted.Count - videos;
        var kinds = string.Join(", ", new[] { images > 0 ? $"{images} ảnh" : "", videos > 0 ? $"{videos} video" : "" }.Where(s => s.Length > 0));
        DropTitle.Text = accepted.Count == 0 ? "Không có ảnh, video để thêm"
            : accepted.Count == 1 ? "Thả để thêm vào Kho media" : $"Thả để thêm {accepted.Count} file vào Kho media";
        DropDetail.Text = _model.IsImporting ? "Đang thêm file khác, chờ một chút"
            : accepted.Count == 0 ? "Chỉ nhận " + Services.MediaImport.Kinds
            : $"{kinds} · file gốc giữ nguyên" + (_model.IsQueue ? "" : " · sau khi thả sẽ mở tab Kho media");
        DropOverlay.Visibility = Visibility.Visible;
        WatchDrag();
    }

    private void OnFileDragLeave(object sender, DragEventArgs e)
    {
        if (DraggedFiles(e) is null) return;
        // Đi qua các phần tử con cũng sinh DragLeave: chỉ ẩn khi chuột ra hẳn khỏi cửa sổ
        var at = e.GetPosition(this);
        if (at.X <= 0 || at.Y <= 0 || at.X >= ActualWidth || at.Y >= ActualHeight) DropOverlay.Visibility = Visibility.Collapsed;
    }

    private void OnFileDrop(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
        if (DraggedFiles(e) is not { } files) return;
        e.Handled = true;
        Activate();
        _ = _model.ImportFilesAsync(files);
    }

    /// <summary>Nút Xem Log: cửa sổ Nhật ký báo cáo gộp mọi máy; nút Mở thư mục trong đó mở thư mục Log ra Explorer.</summary>
    private void OpenLog(object sender, RoutedEventArgs e) =>
        new LogWindow(_model.ViewLog(), _ => _model.OpenLog(), _model.RevealReportFolder) { Owner = this }.Show();

    private void ExportSaved(SavedReportRow? row, Window owner)
    {
        if (_model.PrepareExport(row) is { } export) new ExportWindow(export) { Owner = owner }.ShowDialog();
    }

    private static SavedReportRow? RowOf(object sender) => (sender as FrameworkElement)?.DataContext as SavedReportRow;

    /// <summary>Nút Xem trên dòng: mở cửa sổ chỉ xem (mở được nhiều cửa sổ cùng lúc).</summary>
    private void ViewSaved(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is not { } row || _model.ViewSaved(row) is not { } view) return;
        ReportViewWindow? window = null;
        window = new ReportViewWindow(view, export => ExportSaved(export, window!)) { Owner = this };
        window.Show();
    }

    /// <summary>Nút Xuất Excel trên dòng: máy nào cũng dùng được, như nút Xem.</summary>
    private void ExportRow(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row) ExportSaved(row, this);
    }

    private void EditSaved(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row) _ = _model.EditSavedAsync(row);
    }

    private void DeleteSaved(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row) _ = _model.DeleteSavedAsync(row);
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
