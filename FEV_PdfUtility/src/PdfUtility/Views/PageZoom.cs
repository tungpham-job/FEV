using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Fev.PdfUtility.Services;

namespace Fev.PdfUtility.Views;

/// <summary>
/// Thu phóng hình xem trang trong các cửa sổ Che, Header/Footer, Vùng in: Ctrl + cuộn, nút "Vừa trang", nhãn mức phóng,
/// và vẽ nét riêng phần đang thấy khi phóng sâu. Nội dung rộng bằng khung nhân mức phóng; 100% thì vừa khung, không có thanh cuộn.
/// Đã phóng thì đi lại bằng thanh cuộn, cuộn chuột (lên xuống) và Shift + cuộn (sang ngang).
/// </summary>
internal sealed class PageZoom
{
    public const double Max = 32;

    private readonly ScrollViewer _scroller;
    private readonly FrameworkElement _content;
    private readonly PageView _view;
    private readonly PageRender? _render;
    private readonly Button _fit;
    private readonly FrameworkElement _badge;
    private readonly TextBlock _badgeText;
    private readonly DispatcherTimer _detailTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly DispatcherTimer _badgeTimer = new() { Interval = TimeSpan.FromMilliseconds(900) };
    private int _request;

    public PageZoom(ScrollViewer scroller, FrameworkElement content, PageView view, PageRender? render, Button fit, FrameworkElement badge, TextBlock badgeText)
    {
        (_scroller, _content, _view, _render, _fit, _badge, _badgeText) = (scroller, content, view, render, fit, badge, badgeText);
        scroller.SizeChanged += (_, _) => Resize();
        scroller.ScrollChanged += (_, _) => Schedule();
        scroller.PreviewMouseWheel += OnWheel;
        fit.IsEnabled = false;
        fit.Click += (_, _) => ZoomTo(1, default);
        _detailTimer.Tick += (_, _) =>
        {
            _detailTimer.Stop();
            _ = LoadDetailAsync();
        };
        _badgeTimer.Tick += (_, _) =>
        {
            _badgeTimer.Stop();
            _badge.Visibility = Visibility.Collapsed;
        };
    }

    public double Zoom { get; private set; } = 1;

    /// <summary>Đang kéo dở (vùng che, vạch lề, khung) thì không đổi mức phóng.</summary>
    public Func<bool> Busy { get; set; } = () => false;

    /// <summary>Mức phóng vừa đổi: cửa sổ vẽ lại các nét cần giữ nguyên cỡ trên màn hình.</summary>
    public Action Changed { get; set; } = () => { };

    /// <summary>Phóng to / thu nhỏ, giữ nguyên chỗ đang nằm dưới <paramref name="at"/> (trong khung xem).</summary>
    public void ZoomTo(double zoom, Point at)
    {
        var under = _scroller.TranslatePoint(at, _content);
        double fx = under.X / Math.Max(1, _content.ActualWidth), fy = under.Y / Math.Max(1, _content.ActualHeight);
        Zoom = Math.Clamp(zoom, 1, Max);
        Resize();
        _scroller.UpdateLayout();
        var now = _content.TranslatePoint(new Point(fx * _content.ActualWidth, fy * _content.ActualHeight), _scroller);
        _scroller.ScrollToHorizontalOffset(_scroller.HorizontalOffset + now.X - at.X);
        _scroller.ScrollToVerticalOffset(_scroller.VerticalOffset + now.Y - at.Y);
        _fit.IsEnabled = Zoom > 1;
        Changed();
        _badgeText.Text = $"{Math.Round(Zoom * 100)}%";
        _badge.Visibility = Visibility.Visible;
        _badgeTimer.Stop();
        _badgeTimer.Start();
    }

    /// <summary>Đổi sang trang khác hoặc nội dung trang đổi: bỏ ảnh nét đang đặt, vẽ lại phần đang thấy.</summary>
    public void Invalidate()
    {
        _view.ShowDetail(null);
        _request++;
        Schedule();
    }

    public void Schedule()
    {
        _detailTimer.Stop();
        _detailTimer.Start();
    }

    private void Resize()
    {
        var edge = _content.Margin;
        _content.Width = Math.Max(0, _scroller.ActualWidth * Zoom - edge.Left - edge.Right);
        _content.Height = Math.Max(0, _scroller.ActualHeight * Zoom - edge.Top - edge.Bottom);
        _scroller.HorizontalScrollBarVisibility = _scroller.VerticalScrollBarVisibility = Zoom > 1 ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden;
        Schedule();
    }

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            e.Handled = true;
            if (!Busy()) ZoomTo(Zoom * Math.Pow(1.25, Math.Sign(e.Delta)), e.GetPosition(_scroller));
        }
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            e.Handled = true;
            _scroller.ScrollToHorizontalOffset(_scroller.HorizontalOffset - e.Delta);
        }
    }

    private async Task LoadDetailAsync()
    {
        var request = ++_request;
        var port = new Rect(0, 0, _scroller.ViewportWidth, _scroller.ViewportHeight);
        var dpi = VisualTreeHelper.GetDpi(_view).DpiScaleX;
        if (_render is null || Zoom <= 1 || _view.Page?.State is not { } state || _view.Image is not { } whole
            || _view.VisibleSource(_scroller, port) is not var (area, scale) || scale * dpi <= whole.PixelWidth / state.SourceSize.Width * 1.1)
        {
            _view.ShowDetail(null);
            return;
        }
        var image = await _render.SourceAreaAsync(state, area, scale * dpi);
        if (request == _request) _view.ShowDetail(image, area);
    }
}
