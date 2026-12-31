using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Fev.PdfUtility.Models;
using Fev.PdfUtility.Services;
using Microsoft.Win32;

namespace Fev.PdfUtility.Views;

/// <summary>
/// Chụp một vùng của trang thành ảnh để dán vào Excel / mail: chọn vùng trên trang, chọn độ phân giải, rồi Copy hoặc Save PNG.
/// Toạ độ vùng là point trên trang kết quả (đang thấy). Trang PDF không bị sửa.
/// </summary>
public partial class SnapshotWindow : Window
{
    private const int MinPercent = 100, MaxPercent = 6400;
    private const double MaxZoom = 64;
    /// <summary>Hình mẫu và ô Xem thật không thấp hơn mức này; cửa sổ thấp quá thì cột phải cuộn.</summary>
    private const double MinOverHeight = 110, MinRealHeight = 200;
    /// <summary>Cỡ mảnh vẽ sẵn cho ô Xem thật (điểm ảnh): đủ rộng để dời chỗ xem mà không phải vẽ lại.</summary>
    private const double BlockWidth = 3200, BlockHeight = 2400;

    private enum Drag { None, Select }

    private readonly byte[] _pdf;
    private readonly Size _page;
    private readonly string _baseName;
    private readonly Func<string, bool> _isSource;
    private readonly DispatcherTimer _detailTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly DispatcherTimer _badgeTimer = new() { Interval = TimeSpan.FromMilliseconds(900) };

    private Rect _selection = Rect.Empty, _before = Rect.Empty;
    private Point _center;
    private Drag _drag;
    private Point _from;
    private Vector _offset;
    // Đã phóng thì đi lại bằng thanh cuộn, cuộn chuột (lên xuống) và Shift + cuộn (sang ngang)
    private double _zoom = 1;
    private double _basePixels;
    private double _overHeight = MinOverHeight;
    private int _percent = MinPercent;
    private int _detailRequest, _overRequest;
    private BitmapSource? _block;
    private Rect _blockArea;
    private double _blockScale;
    private bool _drawingBlock, _drawingDetail;
    private (Rect Area, double Scale) _overKey;
    private bool _updating, _busy;

    public SnapshotWindow(byte[] pdf, Size page, string fileName, int number, Func<string, bool> isSource)
    {
        InitializeComponent();
        _pdf = pdf;
        _page = page;
        _isSource = isSource;
        _baseName = $"{(fileName.Length == 0 ? "trang" : Path.GetFileNameWithoutExtension(fileName))}_trang{number}";
        Title = $"Chụp vùng — Trang {number}";

        foreach (var percent in new[] { 100, 400, 800, 1600, 3200, 6400 })
        {
            var chip = new RadioButton { Style = (Style)FindResource("Chip"), GroupName = "percent", Content = $"{percent}%", Tag = percent, Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 0, 4, 4) };
            chip.Click += (_, _) => Percent = percent;
            Quick.Children.Add(chip);
        }
        PercentSlider.ValueChanged += (_, e) =>
        {
            if (!_updating) SetPercent((int)Math.Round(Math.Pow(MaxPercent / MinPercent, e.NewValue / 1000) * MinPercent), moveSlider: false);
        };
        PercentBox.LostKeyboardFocus += (_, _) => ReadBox();
        PercentBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) ReadBox();
        };

        View.SizeChanged += (_, _) => Arrange();
        View.MouseWheel += OnWheel;
        HBar.Scroll += (_, e) =>
        {
            _offset.X = -e.NewValue;
            Arrange();
        };
        VBar.Scroll += (_, e) =>
        {
            _offset.Y = -e.NewValue;
            Arrange();
        };
        View.MouseDown += OnViewDown;
        View.MouseMove += OnViewMove;
        View.MouseUp += OnViewUp;
        View.LostMouseCapture += (_, _) => EndDrag();
        Over.MouseLeftButtonDown += (_, e) =>
        {
            Over.CaptureMouse();
            MoveCenter(e.GetPosition(Over));
        };
        Over.MouseMove += (_, e) =>
        {
            if (Over.IsMouseCaptured) MoveCenter(e.GetPosition(Over));
        };
        Over.MouseLeftButtonUp += (_, _) => Over.ReleaseMouseCapture();
        // Hình mẫu và ô Xem thật giãn theo cửa sổ; thanh cuộn hiện / ẩn làm đổi bề rộng cũng phải tính lại
        Side.SizeChanged += (_, _) => RefreshViewer();
        SidePanel.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged) RefreshViewer();
        };
        _detailTimer.Tick += (_, _) =>
        {
            _detailTimer.Stop();
            _ = LoadDetailAsync();
        };
        _badgeTimer.Tick += (_, _) =>
        {
            _badgeTimer.Stop();
            Badge.Visibility = Visibility.Collapsed;
        };
        Loaded += (_, _) => _ = LoadBaseAsync();
        SetPercent(MinPercent, moveSlider: true);
    }

    /// <summary>Độ phân giải đầu ra: 100% là 1 điểm ảnh mỗi point (72 dpi).</summary>
    internal int Percent { get => _percent; set => SetPercent(value, moveSlider: true); }

    /// <summary>Vùng đang chọn (point); rỗng khi chưa chọn.</summary>
    internal Rect Selection
    {
        get => _selection;
        set
        {
            _selection = Rect.Intersect(value, new Rect(_page));
            if (!_selection.IsEmpty) _center = new Point(_selection.X + _selection.Width / 2, _selection.Y + _selection.Height / 2);
            Draw();
            Refresh();
        }
    }

    internal double Zoom => _zoom;
    internal string FileName => $"{_baseName}_{_percent}%.png";
    private double Scale => _percent / 100.0;
    private double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX;
    private bool TooLarge => !_selection.IsEmpty && PageCapture.PixelsOf(_selection, Scale) is var (w, h) && (double)w * h > PageCapture.MaxPixels;

    // ---------- độ phân giải ----------

    private void ReadBox()
    {
        if (int.TryParse(PercentBox.Text.Trim().TrimEnd('%'), NumberStyles.Integer, CultureInfo.CurrentCulture, out var value)) Percent = value;
        else PercentBox.Text = _percent.ToString(CultureInfo.CurrentCulture);
    }

    private void SetPercent(int value, bool moveSlider)
    {
        _percent = Math.Clamp(value, MinPercent, MaxPercent);
        _updating = true;
        PercentBox.Text = _percent.ToString(CultureInfo.CurrentCulture);
        if (moveSlider) PercentSlider.Value = Math.Log((double)_percent / MinPercent) / Math.Log(MaxPercent / MinPercent) * 1000;
        foreach (var chip in Quick.Children.OfType<RadioButton>()) chip.IsChecked = (int)chip.Tag == _percent;
        _updating = false;
        Refresh();
    }

    /// <summary>Cập nhật thông tin ảnh, hai hình xem và các nút theo vùng chọn và độ phân giải.</summary>
    private void Refresh()
    {
        Status.Text = "";
        var chosen = !_selection.IsEmpty;
        Viewer.Visibility = chosen ? Visibility.Visible : Visibility.Collapsed;
        Warning.Visibility = TooLarge ? Visibility.Visible : Visibility.Collapsed;
        CopyButton.IsEnabled = SaveButton.IsEnabled = chosen && !TooLarge && !_busy;
        if (!chosen)
        {
            Info.Text = "Kéo chuột trên trang để chọn vùng cần chụp.";
            NameText.Text = "";
            return;
        }
        var (w, h) = PageCapture.PixelsOf(_selection, Scale);
        var kilobytes = Math.Max(1, (double)w * h * 3 / 18 / 1024);
        var size = kilobytes < 1024 ? $"{kilobytes:N0} KB" : $"{kilobytes / 1024:N1} MB";
        Info.Text = $"Vùng chọn: {_selection.Width / Papers.Mm:0} × {_selection.Height / Papers.Mm:0} mm\nẢnh: {w:N0} × {h:N0} điểm ({72 * Scale:N0} dpi)\nDung lượng PNG khoảng {size}";
        NameText.Text = $"Tên file: {FileName}";
        if (TooLarge)
        {
            var max = Math.Floor(Math.Sqrt(PageCapture.MaxPixels / (_selection.Width * _selection.Height)) * 100);
            Warning.Text = $"Ảnh quá lớn. Vùng này tối đa {max:0}%. Hãy giảm độ phân giải hoặc chọn vùng nhỏ hơn.";
        }
        RefreshViewer();
    }

    // ---------- hình xem bên phải ----------

    private void RefreshViewer()
    {
        if (_selection.IsEmpty) return;
        FitViewer();
        ShowReal();
        _ = LoadViewerAsync();
    }

    /// <summary>
    /// Chia chiều cao còn lại của cột phải: hình mẫu lấy trước, đủ chỗ cho nó lớn hết mức (vẫn chừa ô Xem thật),
    /// phần dư dồn hết cho ô Xem thật nằm ngay bên dưới.
    /// </summary>
    private void FitViewer()
    {
        Side.UpdateLayout();
        if (Side.ViewportHeight <= 0) return;
        var label = RealLabel.ActualHeight + RealLabel.Margin.Top + RealLabel.Margin.Bottom;
        // 2: viền trên dưới của hình mẫu
        var free = Side.ViewportHeight - Viewer.TranslatePoint(default, SidePanel).Y - label - 2;
        _overHeight = Math.Max(MinOverHeight, free - MinRealHeight);
        RealFrame.Height = Math.Max(MinRealHeight, Math.Floor(free - _selection.Height * OverScale));
        RealFrame.UpdateLayout();
    }

    /// <summary>Phần của vùng chọn đang xem thật: vừa khung, không lọt ra ngoài vùng chọn.</summary>
    internal Rect RealArea()
    {
        if (_selection.IsEmpty) return Rect.Empty;
        var dpi = Dpi;
        var room = new Size(RealFrame.ActualWidth > 2 ? RealFrame.ActualWidth - 2 : 366, RealFrame.Height - 2);
        double w = Math.Min(_selection.Width, room.Width * dpi / Scale), h = Math.Min(_selection.Height, room.Height * dpi / Scale);
        return new Rect(
            Math.Clamp(_center.X - w / 2, _selection.X, Math.Max(_selection.X, _selection.Right - w)),
            Math.Clamp(_center.Y - h / 2, _selection.Y, Math.Max(_selection.Y, _selection.Bottom - h)), w, h);
    }

    private double OverScale => Math.Min(((Viewer.ActualWidth > 0 ? Viewer.ActualWidth : 376) - 2) / _selection.Width, _overHeight / _selection.Height);

    private async Task LoadViewerAsync()
    {
        var scale = OverScale;
        Over.Width = OverImage.Width = _selection.Width * scale;
        Over.Height = OverImage.Height = _selection.Height * scale;
        DrawOverBox();
        var key = (_selection, scale);
        if (key == _overKey) return;
        // Cùng vùng chọn, chỉ đổi cỡ: giữ hình cũ (kéo giãn) trong lúc vẽ lại cho khỏi nháy
        var resized = _overKey.Area == _selection;
        _overKey = key;
        var request = ++_overRequest;
        // Ảnh cả trang đủ nét thì cắt từ đó ra ngay, không phải vẽ thêm (trang nặng vẽ mất vài giây)
        if (Base.Source is BitmapSource whole && scale * Dpi <= _basePixels * 1.5)
        {
            OverImage.Source = Crop(whole, _selection, default, _basePixels);
            return;
        }
        if (!resized) OverImage.Source = null;
        var small = await PdfSource.RenderBytesAsync(_pdf, _selection, scale * Dpi);
        if (request == _overRequest) OverImage.Source = small;
    }

    /// <summary>Phần <paramref name="area"/> của ảnh có góc trên trái ở <paramref name="origin"/>, <paramref name="scale"/> điểm ảnh mỗi point.</summary>
    private static CroppedBitmap Crop(BitmapSource image, Rect area, Point origin, double scale)
    {
        var x = Math.Clamp((int)Math.Round((area.X - origin.X) * scale), 0, image.PixelWidth - 1);
        var y = Math.Clamp((int)Math.Round((area.Y - origin.Y) * scale), 0, image.PixelHeight - 1);
        var width = Math.Clamp((int)Math.Round(area.Width * scale), 1, image.PixelWidth - x);
        var height = Math.Clamp((int)Math.Round(area.Height * scale), 1, image.PixelHeight - y);
        var part = new CroppedBitmap(image, new Int32Rect(x, y, width, height));
        part.Freeze();
        return part;
    }

    private bool BlockCovers(Rect area)
    {
        if (_block is null || _blockScale != Scale) return false;
        var room = _blockArea;
        room.Inflate(0.01, 0.01);
        return room.Contains(area);
    }

    /// <summary>Hiện chỗ đang xem từ mảnh đã vẽ; chưa có thì báo đang vẽ và vẽ (mỗi lúc chỉ một lệnh, không xếp hàng).</summary>
    private void ShowReal()
    {
        if (_selection.IsEmpty) return;
        var area = RealArea();
        if (!BlockCovers(area))
        {
            Real.Source = null;
            Waiting.Text = "Đang vẽ…";
            Waiting.Visibility = Visibility.Visible;
            if (!_drawingBlock) _ = DrawBlockAsync();
            return;
        }
        var image = Crop(_block!, area, _blockArea.TopLeft, _blockScale);
        Waiting.Visibility = Visibility.Collapsed;
        Real.Source = image;
        // Một điểm ảnh của ảnh xuất = một điểm của màn hình
        Real.LayoutTransform = new ScaleTransform(image.DpiX / 96 / Dpi, image.DpiY / 96 / Dpi);
    }

    private async Task DrawBlockAsync()
    {
        _drawingBlock = true;
        var failed = false;
        // Trong lúc vẽ người dùng có thể đã đổi chỗ xem: vẽ tiếp cho chỗ mới nhất
        while (!failed && !_selection.IsEmpty && !BlockCovers(RealArea()))
        {
            var scale = Scale;
            var seen = RealArea();
            double w = Math.Min(_selection.Width, Math.Max(seen.Width, BlockWidth / scale)), h = Math.Min(_selection.Height, Math.Max(seen.Height, BlockHeight / scale));
            var area = new Rect(
                Math.Clamp(_center.X - w / 2, _selection.X, Math.Max(_selection.X, _selection.Right - w)),
                Math.Clamp(_center.Y - h / 2, _selection.Y, Math.Max(_selection.Y, _selection.Bottom - h)), w, h);
            var image = await PdfSource.RenderBytesAsync(_pdf, area, scale);
            failed = image is null;
            if (image is not null) (_block, _blockArea, _blockScale) = (image, area, scale);
        }
        _drawingBlock = false;
        if (failed) Waiting.Text = "Không vẽ được vùng này.";
        else ShowReal();
    }
    private void DrawOverBox()
    {
        var scale = OverScale;
        var area = RealArea();
        OverBox.Width = Math.Max(5, area.Width * scale);
        OverBox.Height = Math.Max(5, area.Height * scale);
        Canvas.SetLeft(OverBox, (area.X - _selection.X) * scale);
        Canvas.SetTop(OverBox, (area.Y - _selection.Y) * scale);
    }

    private void MoveCenter(Point onThumb)
    {
        if (_selection.IsEmpty) return;
        var scale = OverScale;
        LookAt(new Point(_selection.X + onThumb.X / scale, _selection.Y + onThumb.Y / scale));
    }

    /// <summary>Xem thật quanh điểm này của trang.</summary>
    internal void LookAt(Point point)
    {
        _center = point;
        DrawOverBox();
        ShowReal();
    }

    // ---------- trang bên trái ----------

    private double FitScale => Math.Max(0.01, Math.Min(View.ActualWidth / _page.Width, View.ActualHeight / _page.Height) * 0.98);
    private double ViewScale => FitScale * _zoom;

    private Point ToPage(Point screen) => new(
        Math.Clamp((screen.X - _offset.X) / ViewScale, 0, _page.Width),
        Math.Clamp((screen.Y - _offset.Y) / ViewScale, 0, _page.Height));

    /// <summary>Trang nhỏ hơn khung thì nằm giữa; lớn hơn thì không cho kéo hở mép.</summary>
    private void Arrange()
    {
        double Fit(double offset, double view, double page) => page <= view ? (view - page) / 2 : Math.Clamp(offset, view - page, 0);
        _offset = new Vector(Fit(_offset.X, View.ActualWidth, _page.Width * ViewScale), Fit(_offset.Y, View.ActualHeight, _page.Height * ViewScale));
        Sync(HBar, View.ActualWidth, _page.Width * ViewScale, _offset.X);
        Sync(VBar, View.ActualHeight, _page.Height * ViewScale, _offset.Y);
        FitButton.IsEnabled = _zoom > 1;
        Draw();
        _detailTimer.Stop();
        _detailTimer.Start();

        // Ẩn mà vẫn giữ chỗ, để hiện / ẩn thanh cuộn không làm khung đổi cỡ
        static void Sync(ScrollBar bar, double view, double page, double offset)
        {
            bar.Visibility = page > view + 0.5 ? Visibility.Visible : Visibility.Hidden;
            bar.Maximum = Math.Max(0, page - view);
            bar.ViewportSize = bar.LargeChange = Math.Max(0, view);
            bar.SmallChange = 40;
            bar.Value = -offset;
        }
    }

    private void Draw()
    {
        var k = ViewScale;
        var page = new Rect(_offset.X, _offset.Y, _page.Width * k, _page.Height * k);
        Place(Paper, page);
        Place(Base, page);
        if (Detail.Tag is Rect area) Place(Detail, new Rect(_offset.X + area.X * k, _offset.Y + area.Y * k, area.Width * k, area.Height * k));
        if (_selection.IsEmpty)
        {
            Box.Visibility = Visibility.Collapsed;
            Shade.Data = null;
            return;
        }
        var box = new Rect(_offset.X + _selection.X * k, _offset.Y + _selection.Y * k, _selection.Width * k, _selection.Height * k);
        Box.Visibility = Visibility.Visible;
        Place(Box, box);
        Shade.Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(page), new RectangleGeometry(box));

        static void Place(FrameworkElement element, Rect at)
        {
            Canvas.SetLeft(element, at.X);
            Canvas.SetTop(element, at.Y);
            element.Width = at.Width;
            element.Height = at.Height;
        }
    }

    private async Task LoadBaseAsync()
    {
        var scale = Math.Min(2200 / Math.Max(_page.Width, _page.Height), 4);
        Base.Source = await PdfSource.RenderBytesAsync(_pdf, new Rect(_page), scale);
        _basePixels = scale;
    }

    /// <summary>Phóng sâu thì vẽ riêng phần đang thấy cho nét.</summary>
    private async Task LoadDetailAsync()
    {
        // Đang vẽ dở thì đợi xong rồi vẽ chỗ mới nhất, không xếp hàng
        if (_drawingDetail)
        {
            _detailTimer.Start();
            return;
        }
        var request = ++_detailRequest;
        var need = ViewScale * Dpi;
        var k = ViewScale;
        var seen = Rect.Intersect(new Rect(-_offset.X / k, -_offset.Y / k, View.ActualWidth / k, View.ActualHeight / k), new Rect(_page));
        if (need <= _basePixels * 1.1 || seen.IsEmpty)
        {
            Detail.Source = null;
            return;
        }
        _drawingDetail = true;
        var image = await PdfSource.RenderBytesAsync(_pdf, seen, need);
        _drawingDetail = false;
        if (request != _detailRequest) return;
        Detail.Source = image;
        Detail.Tag = seen;
        Draw();
    }

    /// <summary>Thu phóng, giữ nguyên chỗ đang nằm dưới <paramref name="at"/>.</summary>
    internal void ZoomTo(double zoom, Point at)
    {
        var under = new Point((at.X - _offset.X) / ViewScale, (at.Y - _offset.Y) / ViewScale);
        _zoom = Math.Clamp(zoom, 1, MaxZoom);
        _offset = new Vector(at.X - under.X * ViewScale, at.Y - under.Y * ViewScale);
        Arrange();
        BadgeText.Text = $"{Math.Round(_zoom * 100)}%";
        Badge.Visibility = Visibility.Visible;
        _badgeTimer.Stop();
        _badgeTimer.Start();
    }

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            ZoomTo(_zoom * Math.Pow(1.3, Math.Sign(e.Delta)), e.GetPosition(View));
            return;
        }
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) _offset.X += e.Delta;
        else _offset.Y += e.Delta;
        Arrange();
    }

    private void OnViewDown(object sender, MouseButtonEventArgs e)
    {
        if (_drag != Drag.None || e.ChangedButton != MouseButton.Left) return;
        _drag = Drag.Select;
        _from = ToPage(e.GetPosition(View));
        _before = _selection;
        View.CaptureMouse();
        e.Handled = true;
    }

    private void OnViewMove(object sender, MouseEventArgs e)
    {
        if (_drag != Drag.Select) return;
        _selection = new Rect(_from, ToPage(e.GetPosition(View)));
        Draw();
    }

    private void OnViewUp(object sender, MouseButtonEventArgs e)
    {
        if (_drag == Drag.Select && e.ChangedButton == MouseButton.Left) View.ReleaseMouseCapture();
    }

    private void EndDrag()
    {
        var drag = _drag;
        _drag = Drag.None;
        if (drag != Drag.Select) return;
        // Bấm mà không kéo thì giữ vùng cũ
        if (_selection.IsEmpty || _selection.Width * ViewScale < 4 || _selection.Height * ViewScale < 4)
        {
            _selection = _before;
            Draw();
        }
        else Selection = _selection;
    }

    private void OnFit(object sender, RoutedEventArgs e)
    {
        _zoom = 1;
        Arrange();
    }

    private void OnSelectPage(object sender, RoutedEventArgs e) => Selection = new Rect(_page);

    // ---------- Copy / Save ----------

    /// <summary>Ảnh của vùng đang chọn ở độ phân giải đang chọn.</summary>
    internal Task<BitmapSource> CaptureAsync() => PageCapture.RenderAsync(_pdf, _selection, Scale);

    private async void OnCopy(object sender, RoutedEventArgs e) => await DoAsync(image =>
    {
        Clipboard.SetImage(image);
        return $"Đã chép ảnh {image.PixelWidth:N0} × {image.PixelHeight:N0} điểm vào clipboard";
    }, "Không chép được ảnh vào clipboard");

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Title = "Lưu ảnh", Filter = "Ảnh PNG (*.png)|*.png", DefaultExt = ".png", AddExtension = true, FileName = FileName };
        if (dialog.ShowDialog(this) != true) return;
        var target = dialog.FileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? dialog.FileName : dialog.FileName + ".png";
        if (_isSource(target))
        {
            MessageWindow.Show("Không được lưu đè lên file gốc.\nHãy lưu với tên khác.", MessageKind.Error);
            return;
        }
        await DoAsync(image =>
        {
            PageCapture.SavePng(image, target);
            return $"Đã lưu {Path.GetFileName(target)}";
        }, "Không lưu được ảnh");
    }

    private async Task DoAsync(Func<BitmapSource, string> use, string failed)
    {
        if (_busy || _selection.IsEmpty || TooLarge) return;
        _busy = true;
        CopyButton.IsEnabled = SaveButton.IsEnabled = false;
        Mouse.OverrideCursor = Cursors.Wait;
        string? done = null;
        Exception? error = null;
        try
        {
            done = use(await CaptureAsync());
        }
        catch (Exception ex)
        {
            error = ex;
        }
        finally
        {
            Mouse.OverrideCursor = null;
            _busy = false;
            CopyButton.IsEnabled = SaveButton.IsEnabled = !_selection.IsEmpty && !TooLarge;
        }
        if (done is not null) Status.Text = done;
        else MessageWindow.Show($"{failed}.\n\n{error!.Message}", MessageKind.Error);
    }
}
