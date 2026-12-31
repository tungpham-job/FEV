using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Fev.PdfUtility.Models;
using Fev.PdfUtility.Services;
using Fev.PdfUtility.ViewModels;
using Microsoft.Win32;

namespace Fev.PdfUtility.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _model;
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    // Vẽ lâu hơn 1 giây mới hiện tiến độ, để file nhẹ không bị nhấp nháy
    private readonly DispatcherTimer _drawingDelay = new() { Interval = TimeSpan.FromSeconds(1) };
    private int _previewRequest;
    private bool _closingConfirmed;
    private int _previewWidth;
    private string _previewKey = "";
    private double _zoom = 1;
    private CancellationTokenSource? _busy;

    public MainWindow(MainViewModel model, IReadOnlyList<string> files)
    {
        InitializeComponent();
        WindowIcon.Attach(this);
        // Không cho kéo cửa sổ hẹp tới mức thanh công cụ bị che (xem FitToolbar)
        LayoutUpdated += (_, _) => FitToolbar();
        _model = model;
        DataContext = model;
        Loaded += (_, _) => model.PixelScale = System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX;
        DpiChanged += (_, e) => model.PixelScale = e.NewDpi.DpiScaleX;
        List.MoveRequested += OnMoveRequested;
        List.FilesDropped += OnFilesDropped;
        List.VisibleChanged += model.SetVisible;
        model.Notified += ShowToast;
        model.PropertyChanged += OnModelChanged;
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            Toast.Visibility = Visibility.Collapsed;
        };
        _drawingDelay.Tick += (_, _) =>
        {
            _drawingDelay.Stop();
            Drawing.Visibility = Visibility.Visible;
        };
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.Drawing)) ShowDrawing();
        };
        PreviewKeyDown += OnWindowKey;
        Drop += OnWindowDrop;
        // Danh sách tự xử lý kéo thả trên nó (đánh dấu Handled); tới được đây là chuột đang ở ngoài danh sách
        DragOver += (_, _) => List.HideDropLine();
        DragLeave += (_, _) => List.HideDropLine();
        Closing += OnClosing;
        Loaded += async (_, _) =>
        {
            if (files.Count > 0) await OpenFilesAsync(files, 0, replace: true);
        };
        UpdateState();
    }

    private IReadOnlyList<PageItem> Selected => _model.Selection;

    /// <summary>Khoảng trống tối thiểu giữa nhóm nút bên trái và nút Hướng dẫn bên phải.</summary>
    private const double ToolbarGap = 16;

    /// <summary>
    /// Độ rộng tối thiểu của cửa sổ = độ rộng thật của thanh công cụ (đủ mọi nút) + khung cửa sổ.
    /// Tính từ cỡ từng nút nên đúng với mọi font và tỉ lệ màn hình. Chỉ tăng, không giảm: lúc chưa mở file
    /// thanh công cụ ngắn hơn, nhưng mở file xong phải còn đủ chỗ, nên giữ mức lớn nhất đã gặp.
    /// </summary>
    private void FitToolbar()
    {
        static double Natural(Panel panel) =>
            panel.Visibility == Visibility.Visible ? panel.Children.OfType<UIElement>().Sum(child => child.DesiredSize.Width) : 0;
        if (Content is not FrameworkElement content || content.ActualWidth <= 0) return;
        var frame = ActualWidth - content.ActualWidth;
        var padding = ToolBarBox.Padding.Left + ToolBarBox.Padding.Right + ToolBarBox.BorderThickness.Left + ToolBarBox.BorderThickness.Right;
        var needed = Math.Ceiling(Natural(ToolLeft) + HelpButton.DesiredSize.Width + ToolbarGap + padding + frame);
        if (needed > MinWidth) MinWidth = needed;
    }

    // ---------- trạng thái màn hình ----------

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Phóng to / thu nhỏ ở Lưới: giữ trang đang chọn đầu tiên ở giữa khung. Đợi bố cục theo cỡ mới xong rồi mới cuộn
        if (e.PropertyName == nameof(MainViewModel.ThumbSize) && _model is { View: ViewMode.Grid, Selection.Count: > 0 })
            Dispatcher.BeginInvoke(() =>
            {
                if (_model.Selection.Count > 0) List.CenterOn(_model.Selection[0].Number - 1);
            }, DispatcherPriority.Loaded);
        if (e.PropertyName is nameof(MainViewModel.HasPages) or nameof(MainViewModel.StatusText) or nameof(MainViewModel.Current)) UpdateState();
    }

    /// <summary>Ô "Đến trang", gợi ý khi chưa mở file và trang xem lớn của chế độ Dải.</summary>
    private void UpdateState()
    {
        EmptyHint.Visibility = _model.HasPages ? Visibility.Collapsed : Visibility.Visible;
        GotoTotal.Text = $"/ {_model.Pages.Count}";
        var current = CurrentPage;
        if (!GotoBox.IsKeyboardFocused) GotoBox.Text = current is null ? "" : current.Number.ToString();
        UpdatePreview();
    }

    /// <summary>Trang đang xem: trang bấm sau cùng, không có thì trang đầu.</summary>
    private PageItem? CurrentPage => _model.Current ?? Selected.FirstOrDefault() ?? _model.Pages.FirstOrDefault();

    private async void UpdatePreview()
    {
        if (_model.View != ViewMode.Strip) return;
        var page = CurrentPage;
        PreviewLabel.Text = page is null ? "" : $"Trang {page.Number} / {_model.Pages.Count}";
        PreviewBadge.Text = page is null ? "" : string.Join(" · ", [page.SizeName, .. page.Changes, .. page.HasSourceLabel ? new[] { page.SourceLabel } : []]);
        // Vùng "Xoá chữ" đổi thì ảnh của trang cũng đổi, phải vẽ lại
        var key = page?.State.EraseKey ?? "";
        if (Preview.Page != page || key != _previewKey)
        {
            _previewKey = key;
            Preview.Page = page;
            Preview.Image = null;
            _previewWidth = 0;
            _previewRequest++;
            PreviewScroll.ScrollToHome();
            ClearDetail();
        }
        ApplyZoom();
        QueueDetail();
        if (page is null || page.State.IsBlank) return;
        // Vẽ lại nét hơn, đủ cho mức phóng đang xem; bỏ kết quả cũ nếu người dùng đã chuyển sang trang khác
        var width = PreviewPixels(page);
        if (width <= _previewWidth) return;
        _previewWidth = width;
        var request = ++_previewRequest;
        var image = await _model.Render.SourceAsync(page.State, width);
        if (request == _previewRequest && Preview.Page == page && image is not null) Preview.Image = image;
    }

    // ---------- phóng to trang xem lớn (chế độ Dải) ----------

    private const double MaxZoom = 32;

    /// <summary>Một nấc con lăn phóng thêm (hoặc bớt) bấy nhiêu lần.</summary>
    private const double WheelZoom = 1.2;

    private DispatcherTimer? _zoomBadgeTimer;

    // Vẽ nét phần đang xem sau khi ngừng phóng / cuộn một chút, không vẽ ở từng nấc
    private DispatcherTimer? _detailTimer;
    private int _detailRequest;
    private (PageItem Page, Rect Area, double Scale)? _detailShown;

    /// <summary>Chỗ bắt đầu giữ chuột và vị trí cuộn lúc đó; null khi không kéo.</summary>
    private (Point Mouse, double X, double Y)? _pan;

    /// <summary>Độ rộng ảnh cần vẽ cho cả trang nguồn. Chỉ hai mức để không vẽ lại ở mỗi nấc phóng; sâu hơn nữa thì <see cref="UpdateDetail"/> vẽ riêng phần đang xem.</summary>
    private int PreviewPixels(PageItem page)
    {
        var layout = PageLayout.Of(page.State);
        var shown = double.IsNaN(Preview.Width) ? 0 : Preview.Width / layout.Final.Width;
        var needed = page.State.SourceSize.Width * layout.Scale * shown * System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX;
        return needed <= 1600 ? 1600 : 3200;
    }

    /// <summary>Đặt cỡ trang xem lớn: 100% là vừa cả trang trong khung. Giữ nguyên chỗ đang xem ở giữa khung.</summary>
    private void ApplyZoom()
    {
        ZoomFitButton.IsEnabled = _zoom > 1;
        // Chừa 2 điểm ảnh để ở mức 100% không bị hiện thanh cuộn do làm tròn
        double w = PreviewScroll.ActualWidth - 2, h = PreviewScroll.ActualHeight - 2;
        if (Preview.Page is not { } page || w <= 0 || h <= 0) return;
        var size = PageLayout.Of(page.State).Final;
        var fit = Math.Min(w / size.Width, h / size.Height) * _zoom;
        double width = size.Width * fit, height = size.Height * fit;
        if (Preview.Width == width && Preview.Height == height) return;

        var s = PreviewScroll;
        var x = s.ExtentWidth > s.ViewportWidth ? (s.HorizontalOffset + s.ViewportWidth / 2) / s.ExtentWidth : 0.5;
        var y = s.ExtentHeight > s.ViewportHeight ? (s.VerticalOffset + s.ViewportHeight / 2) / s.ExtentHeight : 0.5;
        Preview.Width = width;
        Preview.Height = height;
        s.UpdateLayout();
        s.ScrollToHorizontalOffset(x * s.ExtentWidth - s.ViewportWidth / 2);
        s.ScrollToVerticalOffset(y * s.ExtentHeight - s.ViewportHeight / 2);
    }

    private void OnPreviewScrolled(object sender, ScrollChangedEventArgs e) => QueueDetail();

    private void QueueDetail()
    {
        if (_detailTimer is null)
        {
            _detailTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _detailTimer.Tick += (_, _) =>
            {
                _detailTimer.Stop();
                UpdateDetail();
            };
        }
        _detailTimer.Stop();
        _detailTimer.Start();
    }

    private void ClearDetail()
    {
        _detailRequest++;
        _detailShown = null;
        Preview.ShowDetail(null);
    }

    /// <summary>Ảnh cả trang (tối đa 3200 điểm ảnh) không đủ nét cho mức phóng này thì vẽ riêng phần đang nhìn thấy.</summary>
    private async void UpdateDetail()
    {
        if (_model.View != ViewMode.Strip || Preview.Page is not { } page || page.State.IsBlank) return;
        var view = new Rect(0, 0, PreviewScroll.ViewportWidth, PreviewScroll.ViewportHeight);
        if (view.Width <= 0 || view.Height <= 0 || Preview.VisibleSource(PreviewScroll, view) is not var (area, shown)) return;
        var scale = shown * System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (page.State.SourceSize.Width * scale <= PreviewPixels(page))
        {
            ClearDetail();
            return;
        }
        if (_detailShown == (page, area, scale)) return;
        var request = ++_detailRequest;
        var image = await _model.Render.SourceAreaAsync(page.State, area, scale);
        if (request != _detailRequest || Preview.Page != page || image is null) return;
        _detailShown = (page, area, scale);
        Preview.ShowDetail(image, area);
    }

    private void OnZoomFit(object sender, RoutedEventArgs e)
    {
        _zoom = 1;
        UpdatePreview();
    }

    /// <summary>
    /// Phóng quanh điểm <paramref name="anchor"/> (toạ độ trong khung xem): chỗ của trang đang nằm dưới con trỏ vẫn ở đó.
    /// Trang còn nhỏ hơn khung theo chiều nào thì chiều đó luôn nằm giữa.
    /// </summary>
    internal void ZoomAt(double zoom, Point anchor)
    {
        zoom = Math.Clamp(zoom, 1, MaxZoom);
        if (zoom < 1.03) zoom = 1;
        if (zoom == _zoom || Preview.Page is null || double.IsNaN(Preview.Width)) return;
        var on = PreviewScroll.TranslatePoint(anchor, Preview);
        double fx = on.X / Preview.Width, fy = on.Y / Preview.Height;
        _zoom = zoom;
        UpdatePreview();
        PreviewScroll.UpdateLayout();
        var moved = Preview.TranslatePoint(new Point(fx * Preview.Width, fy * Preview.Height), PreviewScroll);
        PreviewScroll.ScrollToHorizontalOffset(PreviewScroll.HorizontalOffset + moved.X - anchor.X);
        PreviewScroll.ScrollToVerticalOffset(PreviewScroll.VerticalOffset + moved.Y - anchor.Y);
        ShowZoom();
    }

    private void ShowZoom()
    {
        ZoomText.Text = $"{Math.Round(_zoom * 100)}%";
        ZoomBadge.Visibility = Visibility.Visible;
        if (_zoomBadgeTimer is null)
        {
            _zoomBadgeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _zoomBadgeTimer.Tick += (_, _) =>
            {
                _zoomBadgeTimer.Stop();
                ZoomBadge.Visibility = Visibility.Collapsed;
            };
        }
        _zoomBadgeTimer.Stop();
        _zoomBadgeTimer.Start();
    }

    private void OnPreviewWheel(object sender, MouseWheelEventArgs e)
    {
        // Không giữ Ctrl thì con lăn vẫn cuộn như thường
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
        ZoomAt(_zoom * Math.Pow(WheelZoom, e.Delta / 120.0), e.GetPosition(PreviewScroll));
        e.Handled = true;
    }

    private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        var mouse = e.GetPosition(PreviewScroll);
        // Bấm trên thanh cuộn thì để thanh cuộn xử lý; trang chưa tràn khung thì không có gì để kéo
        if (mouse.X >= PreviewScroll.ViewportWidth || mouse.Y >= PreviewScroll.ViewportHeight) return;
        if (PreviewScroll.ScrollableWidth <= 0 && PreviewScroll.ScrollableHeight <= 0) return;
        StartPan(mouse);
        PreviewScroll.CaptureMouse();
        e.Handled = true;
    }

    private void OnPreviewMouseMove(object sender, MouseEventArgs e)
    {
        // Chỉ kéo khi chuột trái còn đang giữ
        if (e.LeftButton == MouseButtonState.Pressed) MovePan(e.GetPosition(PreviewScroll));
    }

    private void OnPreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || _pan is null) return;
        EndPan();
        PreviewScroll.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void OnPreviewLostCapture(object sender, MouseEventArgs e) => EndPan();

    internal void StartPan(Point mouse)
    {
        _pan = (mouse, PreviewScroll.HorizontalOffset, PreviewScroll.VerticalOffset);
        PreviewScroll.Cursor = Cursors.SizeAll;
    }

    internal void MovePan(Point mouse)
    {
        if (_pan is not { } pan) return;
        PreviewScroll.ScrollToHorizontalOffset(pan.X - (mouse.X - pan.Mouse.X));
        PreviewScroll.ScrollToVerticalOffset(pan.Y - (mouse.Y - pan.Mouse.Y));
    }

    internal void EndPan()
    {
        _pan = null;
        PreviewScroll.Cursor = null;
    }

    private void OnPreviewSizeChanged(object sender, SizeChangedEventArgs e) => UpdatePreview();

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _model.Selection = List.SelectedItems.Cast<PageItem>().ToList();
        if (e.AddedItems.Count > 0) _model.Current = (PageItem)e.AddedItems[^1]!;
        else if (_model.Current is { } current && !List.SelectedItems.Contains(current)) _model.Current = Selected.FirstOrDefault();
        UpdateState();
    }

    /// <summary>Chọn các trang trên màn hình (sau khi chèn, chuyển, hoàn tác…) và cuộn tới trang đầu.</summary>
    private void Select(IEnumerable<PageItem> items)
    {
        var present = _model.Pages.ToHashSet();
        var list = items.Where(present.Contains).ToList();
        List.SelectOnly(list);
        if (list.Count == 0) return;
        _model.Current = list[0];
        List.ScrollIntoView(list[0]);
        FocusPage(list[0]);
    }

    private void FocusPage(PageItem item) =>
        Dispatcher.BeginInvoke(() => (List.ItemContainerGenerator.ContainerFromItem(item) as ListBoxItem)?.Focus(), DispatcherPriority.Input);

    private void GoTo(int index)
    {
        if (_model.Pages.Count == 0) return;
        var item = _model.Pages[Math.Clamp(index, 0, _model.Pages.Count - 1)];
        Select([item]);
    }

    private void ShowToast(string text)
    {
        ToastText.Text = text;
        Toast.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void ShowDrawing()
    {
        var (done, total) = _model.Drawing;
        if (done >= total)
        {
            _drawingDelay.Stop();
            Drawing.Visibility = Visibility.Collapsed;
            return;
        }
        DrawingText.Text = $"Đang vẽ ảnh {done}/{total}";
        DrawingBar.Maximum = total;
        DrawingBar.Value = done;
        if (Drawing.Visibility != Visibility.Visible && !_drawingDelay.IsEnabled) _drawingDelay.Start();
    }

    // ---------- hướng dẫn ----------

    /// <summary>File hướng dẫn đặt cùng chỗ với bản cài trên máy người dùng.</summary>
    internal const string ManualPath = @"C:\tool\FURU_TOOLS\_SysApps\FEV_PdfUtility\Manual.html";

    private void OnHelp(object sender, RoutedEventArgs e) => OpenManual(ManualPath);

    /// <summary>Mở bằng trình duyệt mặc định; thiếu file hoặc không mở được thì báo, không làm dừng ứng dụng.</summary>
    internal void OpenManual(string path)
    {
        if (!File.Exists(path))
        {
            ShowToast($"Không thấy file hướng dẫn: {path}");
            return;
        }
        try
        {
            using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            ShowToast($"Không mở được file hướng dẫn: {ex.Message}");
        }
    }

    // ---------- chế độ xem ----------

    private void OnViewChanged(object sender, RoutedEventArgs e)
    {
        // Lúc đang dựng cửa sổ, nút Lưới được tích trước khi có nút Dải
        if (StripMode is null) return;
        var strip = StripMode.IsChecked == true;
        _model.View = strip ? ViewMode.Strip : ViewMode.Grid;
        List.Vertical = strip;
        List.ItemsPanel = (ItemsPanelTemplate)FindResource(strip ? "StripPanel" : "GridPanel");
        ListColumn.Width = strip ? new GridLength(196) : new GridLength(1, GridUnitType.Star);
        PreviewColumn.Width = strip ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        PreviewPane.Visibility = strip ? Visibility.Visible : Visibility.Collapsed;
        ZoomPanel.Visibility = strip ? Visibility.Collapsed : Visibility.Visible;
        Preview.Page = null;
        UpdateState();
        if (CurrentPage is { } page) Dispatcher.BeginInvoke(() => List.ScrollIntoView(page), DispatcherPriority.Loaded);
    }

    private void OnPreviewPrevious(object sender, RoutedEventArgs e) => GoTo((CurrentPage?.Number ?? 1) - 2);
    private void OnPreviewNext(object sender, RoutedEventArgs e) => GoTo(CurrentPage?.Number ?? 0);

    /// <summary>Một nấc của nút − / +: cỡ nhỏ nhích 20, từ 240 trở lên nhích 60. Thanh trượt tự giữ trong giới hạn.</summary>
    private void StepThumbs(int direction)
    {
        var size = ThumbSlider.Value;
        ThumbSlider.Value = size + direction * ((direction > 0 ? size >= 240 : size > 240) ? 60 : 20);
    }

    private void OnThumbSmaller(object sender, RoutedEventArgs e) => StepThumbs(-1);
    private void OnThumbLarger(object sender, RoutedEventArgs e) => StepThumbs(1);

    private void OnListWheel(object sender, MouseWheelEventArgs e)
    {
        // Không giữ Ctrl (hoặc đang ở chế độ Dải) thì con lăn vẫn cuộn như thường
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || _model.View != ViewMode.Grid) return;
        ZoomThumbs(e.Delta);
        e.Handled = true;
    }

    /// <summary>Ctrl + cuộn ở Lưới: lăn lên thì trang thu nhỏ to hơn, mỗi nấc như bấm − / +.</summary>
    internal void ZoomThumbs(int delta) => StepThumbs(Math.Sign(delta));

    private void OnGotoFocus(object sender, RoutedEventArgs e) => GotoBox.SelectAll();

    private void OnGotoKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            List.Focus();
            e.Handled = true;
            return;
        }
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        if (!int.TryParse(GotoBox.Text.Trim(), out var number) || number < 1 || number > _model.Pages.Count)
        {
            ShowToast(_model.Pages.Count == 0 ? "Chưa có trang nào" : $"Nhập số trang từ 1 đến {_model.Pages.Count}");
            GotoBox.SelectAll();
            return;
        }
        // Rời ô nhập để phím mũi tên chuyển trang tiếp
        GoTo(number - 1);
    }

    // ---------- phím tắt ----------

    private void OnWindowKey(object sender, KeyEventArgs e)
    {
        if (_busy is not null)
        {
            // Đang lưu thì chỉ nút Huỷ nhận phím
            e.Handled = !BusyCancel.IsKeyboardFocused || e.Key is not (Key.Space or Key.Enter);
            if (e.Key == Key.Tab) BusyCancel.Focus();
            return;
        }
        // Bảng Chọn là Popup (vì có ô gõ) nên không tự đóng bằng Esc như các menu
        if (e.Key == Key.Escape && SelectMenu.IsOpen)
        {
            SelectMenu.IsOpen = false;
            e.Handled = true;
            return;
        }
        if (e.Key != Key.A || Keyboard.Modifiers is not (ModifierKeys.Control or (ModifierKeys.Control | ModifierKeys.Shift))) return;
        if (Keyboard.FocusedElement is TextBox) return;
        List.SelectAll();
        e.Handled = true;
    }

    private void OnListKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && Selected.Count > 0)
        {
            Remove();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && Selected.Count > 0)
        {
            OnRegion(sender, e);
            e.Handled = true;
        }
    }

    private void OnListDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(List, source) is ListBoxItem) OnHeaderFooter(sender, e);
    }

    // ---------- mở / chèn ----------

    private async void OnOpen(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscard()) return;
        if (PickFiles("Mở file PDF") is { } files) await OpenFilesAsync(files, 0, replace: true);
    }

    private string[]? PickFiles(string title)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = "PDF (*.pdf)|*.pdf",
            Multiselect = true,
            InitialDirectory = _model.DocumentPath is { } path ? Path.GetDirectoryName(path) : "",
        };
        return dialog.ShowDialog(this) == true ? dialog.FileNames : null;
    }

    private async Task OpenFilesAsync(IReadOnlyList<string> files, int index, bool replace)
    {
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            var added = await _model.AddFilesAsync(files, index, replace);
            if (added.Count > 0) Select(replace ? [added[0]] : added);
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
    }

    private void OnInsertMenu(object sender, RoutedEventArgs e)
    {
        var after = Selected.LastOrDefault();
        var number = after?.Number;
        var menu = new ContextMenu { PlacementTarget = InsertButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        menu.Items.Add(MenuNote("Chèn file PDF"));
        menu.Items.Add(MenuEntry("Vào đầu tài liệu", true, () => InsertFiles(0), "IconToTop"));
        menu.Items.Add(MenuEntry("Vào cuối tài liệu", true, () => InsertFiles(_model.Pages.Count), "IconToEnd"));
        menu.Items.Add(MenuEntry(number is null ? "Sau trang đang chọn" : $"Sau trang đang chọn (trang {number})", after is not null,
            () => InsertFiles(after!.Number), "IconAfter"));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuEntry("Trang trắng sau trang đang chọn", after is not null, () =>
        {
            if (_model.InsertBlankAfter(after!) is { } blank) Select([blank]);
        }, "IconBlank", after is null ? "" : Papers.Describe(PageLayout.Of(after.State).Final)));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuNote("Hoặc kéo thả file PDF vào giữa 2 trang"));
        OpenMenu = menu;
        menu.IsOpen = true;
    }

    /// <summary>Menu vừa mở, để bài thử giao diện chụp lại.</summary>
    internal ContextMenu? OpenMenu { get; private set; }

    private MenuItem MenuNote(string text) => new() { Header = text, Style = (Style)FindResource("MenuNote") };

    /// <summary>Một dòng menu: biểu tượng <paramref name="icon"/> bên trái (null thì để trống), chữ phụ <paramref name="note"/> bên phải.</summary>
    private MenuItem MenuEntry(string text, bool enabled, Action action, string? icon = null, string note = "")
    {
        var item = new MenuItem { Header = text, IsEnabled = enabled, InputGestureText = note };
        if (icon is not null) Glyph.SetData(item, (System.Windows.Media.Geometry)FindResource(icon));
        item.Click += (_, _) => action();
        return item;
    }

    private async void InsertFiles(int index)
    {
        if (PickFiles("Chèn file PDF") is { } files) await OpenFilesAsync(files, index, replace: !_model.HasPages);
    }

    private async void OnFilesDropped(string[] files, int slot) => await OpenFilesAsync(files, slot, replace: !_model.HasPages);

    private async void OnWindowDrop(object sender, DragEventArgs e)
    {
        List.HideDropLine();
        if (e.Handled || _busy is not null || e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        e.Handled = true;
        await OpenFilesAsync(files, _model.Pages.Count, replace: !_model.HasPages);
    }

    // ---------- thao tác trang ----------

    private void OnUndo(object sender, RoutedEventArgs e)
    {
        _model.Undo();
        AfterHistory();
    }

    private void OnRedo(object sender, RoutedEventArgs e)
    {
        _model.Redo();
        AfterHistory();
    }

    /// <summary>Hoàn tác dựng lại danh sách, chọn lại các trang đang chọn nếu còn.</summary>
    private void AfterHistory()
    {
        var keep = Selected.ToList();
        Select(keep);
        UpdateState();
    }

    /// <summary>Hỏi trước khi đặt lại; bài thử thay bằng câu trả lời sẵn.</summary>
    internal Func<bool> ConfirmReset { get; set; } = () => MessageWindow.Ask(
        "Đặt lại tài liệu?\nMọi thay đổi (xoay, vùng in, khổ giấy, che, Header / Footer, thứ tự, trang đã xoá, trang trắng đã chèn) sẽ bị bỏ.\nBấm Hoàn tác để lấy lại.",
        MessageKind.Warning, "Huỷ", "Đặt lại") == 1;

    private void OnReset(object sender, RoutedEventArgs e)
    {
        if (!_model.CanReset || !ConfirmReset()) return;
        _model.Reset();
        AfterHistory();
    }

    private void OnRemove(object sender, RoutedEventArgs e) => Remove();

    /// <summary>Hỏi trước khi xoá trang (nhận số trang sẽ xoá); bài thử thay bằng câu trả lời sẵn.</summary>
    internal Func<int, bool> ConfirmRemove { get; set; } =
        count => MessageWindow.Ask($"Xoá {count} trang đang chọn?", MessageKind.Warning, "Huỷ", "Xoá") == 1;

    private void Remove()
    {
        if (Selected.Count == 0 || !ConfirmRemove(Selected.Count)) return;
        var index = Selected.Count > 0 ? Selected[0].Number - 1 : 0;
        _model.Remove(Selected.ToList());
        if (_model.Pages.Count > 0) GoTo(Math.Min(index, _model.Pages.Count - 1));
    }

    private void OnRotateLeft(object sender, RoutedEventArgs e) => _model.Rotate(Selected, -90);
    private void OnRotateRight(object sender, RoutedEventArgs e) => _model.Rotate(Selected, 90);

    // ---------- chọn trang ----------

    private void OnSelectMenu(object sender, RoutedEventArgs e)
    {
        RangeError.Visibility = Visibility.Collapsed;
        SelectMenu.IsOpen = true;
    }

    private void OnSelectAll(object sender, RoutedEventArgs e)
    {
        SelectMenu.IsOpen = false;
        List.SelectAll();
    }

    private void OnSelectOdd(object sender, RoutedEventArgs e) => SelectWhere(p => p.Number % 2 == 1, "Không có trang lẻ");
    private void OnSelectEven(object sender, RoutedEventArgs e) => SelectWhere(p => p.Number % 2 == 0, "Không có trang chẵn");
    private void OnSelectA3(object sender, RoutedEventArgs e) =>
        SelectWhere(p => Papers.Match(PageLayout.Of(p.State).Final) is Paper.A3Portrait or Paper.A3Landscape, "Không có trang khổ A3");

    private void OnSelectInverse(object sender, RoutedEventArgs e)
    {
        SelectMenu.IsOpen = false;
        var selected = Selected.ToHashSet();
        Select(_model.Pages.Where(p => !selected.Contains(p)).ToList());
    }

    private void OnSelectRange(object sender, RoutedEventArgs e)
    {
        if (PageNumbers.Parse(RangeBox.Text, _model.Pages.Count) is not { } numbers)
        {
            RangeError.Text = $"Nhập số từ 1 đến {_model.Pages.Count}, vd: 1-3, 6";
            RangeError.Visibility = Visibility.Visible;
            RangeBox.Focus();
            RangeBox.SelectAll();
            return;
        }
        var set = numbers.ToHashSet();
        SelectWhere(p => set.Contains(p.Number), "");
    }

    private void OnSelectSource(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is SourceFile file)
            SelectWhere(p => string.Equals(p.State.SourcePath, file.Path, StringComparison.OrdinalIgnoreCase), "");
    }

    /// <summary>Chọn các trang thoả điều kiện thay cho lựa chọn cũ. Không có trang nào thì báo và giữ lựa chọn cũ.</summary>
    private void SelectWhere(Func<PageItem, bool> match, string none)
    {
        SelectMenu.IsOpen = false;
        var pages = _model.Pages.Where(match).ToList();
        if (pages.Count > 0) Select(pages);
        else ShowToast(none);
    }

    // ---------- đổi thứ tự, khổ giấy, vùng in, header/footer ----------

    private void OnMoveRequested(int slot)
    {
        var moving = Selected.ToList();
        _model.Move(moving, slot);
        Select(moving);
    }

    private void OnSizeMenu(object sender, RoutedEventArgs e)
    {
        if (Selected.FirstOrDefault() is not { } first) return;
        var layout = PageLayout.Of(first.State);
        // Tên khổ trong menu theo chiều đang thấy, kể cả khi trang đã xoay
        var current = layout.Final;
        string Percent(Paper paper)
        {
            var target = Papers.SizeOf(Papers.Turned(paper, first.State.Rotation));
            return $"{Math.Round(Math.Min(target.Width / layout.Crop.Width, target.Height / layout.Crop.Height) * 100)}%";
        }

        var menu = new ContextMenu { PlacementTarget = SizeButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        menu.Items.Add(MenuNote($"Khổ hiện tại: {Papers.Describe(current)}" + (Selected.Count > 1 ? $" · {Selected.Count} trang" : "")));
        menu.Items.Add(MenuEntry("Đổi sang A4 (giữ hướng trang)", true, () => _model.ChangeSize(Selected, SizeChange.A4), null, Percent(Papers.Pick(false, current))));
        menu.Items.Add(MenuEntry("Đổi sang A3 (giữ hướng trang)", true, () => _model.ChangeSize(Selected, SizeChange.A3), null, Percent(Papers.Pick(true, current))));
        menu.Items.Add(new Separator());
        foreach (var paper in Papers.All)
            menu.Items.Add(MenuEntry(Papers.Name(paper), true, () => _model.ChangeSize(Selected, SizeChange.Exact, paper),
                Papers.Match(current) == paper ? "IconCheck" : null, Percent(paper)));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuEntry("Về khổ gốc (bỏ vùng in)", true, () => _model.ChangeSize(Selected, SizeChange.Original), "IconUndo"));
        OpenMenu = menu;
        menu.IsOpen = true;
    }

    private async void OnRegion(object sender, RoutedEventArgs e)
    {
        if (Selected.Count == 0) return;
        var page = _model.Current is { } current && Selected.Contains(current) ? current : Selected[0];
        var image = page.State.IsBlank ? null : await _model.Render.SourceAsync(page.State, 1800);
        var dialog = new RegionWindow(page, image ?? page.Thumbnail, Selected, _model.Pages, _model.Render) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Targets.Count == 0) return;
        _model.SetCrop(dialog.Targets, dialog.CropOf);
        ShowToast(dialog.Result is null
            ? $"Đã bỏ vùng in của {dialog.Targets.Count} trang"
            : $"Đã đặt vùng in “{dialog.Result.Name}”" + (dialog.Result.Output is { } o ? $" → {Papers.Name(o)}" : "") + $" cho {dialog.Targets.Count} trang"
              + (dialog.Skipped > 0 ? $" (bỏ qua {dialog.Skipped} trang khác khổ hoặc khác chiều)" : ""));
    }

    private void OnHeaderFooter(object sender, RoutedEventArgs e)
    {
        var dialog = new HeaderFooterWindow(_model, CurrentPage) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Result is not { } result) return;
        // Đang không có gì mà áp dụng cũng không có gì thì không đánh dấu tài liệu đã sửa
        if (!result.Enabled && !_model.HeaderFooter.Enabled) return;
        _model.SetHeaderFooter(result);
        ShowToast(result.Enabled ? "Đã áp dụng Header / Footer cho cả tài liệu" : "Đã bỏ Header / Footer");
    }

    private async void OnSnapshot(object sender, RoutedEventArgs e)
    {
        if (await SnapshotAsync() is { } dialog) dialog.ShowDialog();
    }

    /// <summary>Cửa sổ Chụp vùng cho trang đang chọn; null khi chưa chọn trang hoặc không dựng được trang.</summary>
    internal async Task<SnapshotWindow?> SnapshotAsync()
    {
        if (Selected.Count == 0) return null;
        var page = _model.Current is { } current && Selected.Contains(current) ? current : Selected[0];
        var size = PageLayout.Of(page.State).Final;
        var (name, number) = (page.FileName, page.Number);
        byte[] pdf;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            pdf = await PageCapture.BuildAsync(_model.Source, _model.ExportPages([page])[0]);
        }
        catch (Exception ex)
        {
            Mouse.OverrideCursor = null;
            MessageWindow.Show($"Không chụp được trang {number}.\n\n{ex.Message}", MessageKind.Error);
            return null;
        }
        Mouse.OverrideCursor = null;
        return new SnapshotWindow(pdf, size, name, number, _model.IsSource) { Owner = this };
    }

    private void OnMask(object sender, RoutedEventArgs e)
    {
        if (!_model.HasPages) return;
        var dialog = new MaskWindow(_model, CurrentPage) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Result is not { } result) return;
        _model.SetMasks(result);
        if (dialog.Missing.Length > 0) ShowToast(dialog.Missing);
    }

    // ---------- lưu / xuất ----------

    private async void OnSave(object sender, RoutedEventArgs e) => await SaveAsync();

    private SaveFileDialog SaveDialog(string title, string fileName) => new()
    {
        Title = title,
        Filter = "File PDF (*.pdf)|*.pdf",
        DefaultExt = ".pdf",
        AddExtension = true,
        // Tự hỏi ghi đè, để file gốc thì chỉ báo không được chứ không hỏi "thay thế?" trước
        OverwritePrompt = false,
        FileName = fileName,
        InitialDirectory = _model.DocumentPath is { } path ? Path.GetDirectoryName(path) : "",
    };

    /// <summary>Hỏi tên file để ghi, hỏi lại tới khi không phải file gốc. Null khi người dùng thôi.</summary>
    private string? AskTarget(string title, string suffix)
    {
        var fileName = _model.SuggestFileName(suffix);
        while (true)
        {
            var dialog = SaveDialog(title, fileName);
            if (dialog.ShowDialog(this) != true) return null;
            var target = dialog.FileName;
            if (_model.IsSource(target))
                MessageWindow.Show($"Không được lưu đè lên file gốc {Path.GetFileName(target)}.\nHãy lưu với tên khác.", MessageKind.Warning);
            else if (!File.Exists(target) || MessageWindow.Ask($"{Path.GetFileName(target)} đã có.\nBạn muốn ghi đè không?", MessageKind.Question, "Không", "Ghi đè") == 1)
                return target;
        }
    }

    /// <summary>Lưu cả tài liệu thành file mới, mặc định &lt;tên&gt;_編集.pdf. File gốc không bao giờ bị ghi đè.</summary>
    private async Task<bool> SaveAsync()
    {
        if (!_model.HasPages || AskTarget("Lưu file PDF", "_編集") is not { } target) return false;
        if (!await ExportAsync(_model.ExportPages(_model.Pages), target, backup: false, "Đang lưu")) return false;
        _model.MarkSaved(target);
        ShowToast($"Đã lưu {Path.GetFileName(target)} ({_model.Pages.Count} trang)");
        return true;
    }

    private async void OnExtract(object sender, RoutedEventArgs e)
    {
        var pages = Selected.ToList();
        if (pages.Count == 0 || AskTarget($"Xuất {pages.Count} trang đang chọn", "_抜粋") is not { } target) return;
        if (await ExportAsync(_model.ExportPages(pages), target, backup: false, "Đang xuất"))
            ShowToast($"Đã xuất {pages.Count} trang thành {Path.GetFileName(target)}");
    }

    /// <summary>
    /// Ghi PDF trên một luồng STA riêng (PDFsharp bản WPF dùng font của WPF) để cửa sổ không bị treo.
    /// Trong lúc ghi, cửa sổ bị chặn; ghi lâu hơn 0,3 giây thì hiện tiến trình và nút Huỷ. Trả về false khi lỗi hoặc bị huỷ.
    /// </summary>
    internal async Task<bool> ExportAsync(IReadOnlyList<ExportPage> pages, string target, bool backup, string title)
    {
        if (_busy is not null) return false;
        using var cancel = new CancellationTokenSource();
        _busy = cancel;
        BusyTitle.Text = $"{title} {Path.GetFileName(target)}";
        BusyBar.Maximum = pages.Count;
        BusyCancel.IsEnabled = true;
        ShowProgress(0, pages.Count);
        BusyPanel.Visibility = Visibility.Collapsed;
        Busy.Visibility = Visibility.Visible;
        var progress = new Progress<int>(done => ShowProgress(done, pages.Count));
        var delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        delay.Tick += (_, _) =>
        {
            delay.Stop();
            BusyPanel.Visibility = Visibility.Visible;
        };
        delay.Start();
        try
        {
            pages = await MaskWork.WithImagesAsync(_model.Source, pages, count => BusyText.Text = $"Lấy nền vùng che: trang {count} / {pages.Count}", cancel.Token);
            var done = new TaskCompletionSource();
            var thread = new Thread(() =>
            {
                try
                {
                    PdfExport.Save(pages, target, backup, progress, cancel.Token, _model.Source.PasswordOf);
                    done.SetResult();
                }
                catch (Exception ex)
                {
                    done.SetException(ex);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            await done.Task;
            return true;
        }
        catch (OperationCanceledException)
        {
            ShowToast("Đã huỷ, chưa ghi file nào");
            return false;
        }
        catch (Exception ex)
        {
            delay.Stop();
            // Bỏ lớp chặn trước khi báo, không thì bàn phím bị khoá trong lúc hộp đang mở
            Busy.Visibility = Visibility.Collapsed;
            MessageWindow.Show($"Không lưu được {Path.GetFileName(target)}.\n\n{ex.Message}", MessageKind.Error);
            return false;
        }
        finally
        {
            delay.Stop();
            _busy = null;
            Busy.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowProgress(int done, int total)
    {
        if (_busy is null || _busy.IsCancellationRequested) return;
        BusyBar.Value = done;
        // Dựng xong mọi trang vẫn còn bước ghi ra đĩa
        BusyText.Text = done < total ? $"Trang {done + 1} / {total}" : "Đang ghi ra file…";
    }

    private void OnBusyCancel(object sender, RoutedEventArgs e)
    {
        _busy?.Cancel();
        BusyCancel.IsEnabled = false;
        BusyText.Text = "Đang huỷ…";
    }

    /// <summary>Có thay đổi chưa lưu thì hỏi: Lưu / Không lưu / Huỷ. Trả về true khi được phép bỏ tài liệu hiện tại.</summary>
    private bool ConfirmDiscard()
    {
        if (!_model.IsDirty) return true;
        var answer = MessageWindow.Ask("Tài liệu có thay đổi chưa lưu.\nLưu trước khi tiếp tục?", MessageKind.Question, "Huỷ", "Không lưu", "Lưu");
        if (answer == 0) return false;
        if (answer == 1) return true;
        // Lưu chạy bất đồng bộ; chờ xong ngay tại đây để biết có lưu được không
        var task = SaveAsync();
        var frame = new DispatcherFrame();
        task.ContinueWith(_ => frame.Continue = false, TaskScheduler.FromCurrentSynchronizationContext());
        Dispatcher.PushFrame(frame);
        return task.Result;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_closingConfirmed) return;
        // Đang ghi file thì chưa cho đóng; muốn dừng thì bấm Huỷ
        if (_busy is not null)
        {
            e.Cancel = true;
            return;
        }
        if (!ConfirmDiscard()) e.Cancel = true;
        else _closingConfirmed = true;
    }
}
