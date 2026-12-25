using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using FuruToolLauncher.Core;
using Forms = System.Windows.Forms;

namespace FuruToolLauncher.UI;

/// <summary>Cửa sổ chính: hiện ở góc dưới bên phải của màn hình chính, tự ẩn khi mở tool, mất focus hoặc nhấn Esc.</summary>
public partial class LauncherWindow : Window
{
    private const double ScreenGap = 12;
    private const double ShadowMargin = 16;
    private const double PanelPadding = 10;
    private const double MaxToolAreaHeight = 440;

    private readonly LauncherState _state;
    private readonly DispatcherTimer _watch;
    private readonly IntPtr _handle;
    private long _hiddenAt = long.MinValue / 2;
    private string? _selectedTabId;
    private bool _dialogOpen;

    public LauncherWindow(LauncherState state)
    {
        _state = state;
        _selectedTabId = state.Settings.DefaultTabId;
        InitializeComponent();
        _handle = new WindowInteropHelper(this).EnsureHandle();

        // Không hiện trong Alt+Tab
        int style = NativeMethods.GetWindowLong(_handle, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLong(_handle, NativeMethods.GWL_EXSTYLE, style | NativeMethods.WS_EX_TOOLWINDOW);

        Deactivated += (_, _) => { if (!_dialogOpen && !KeepOpen) Hide(); };
        // Đợi Windows đổi xong kích thước cửa sổ rồi mới đặt lại vị trí
        SizeChanged += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { if (IsVisible) MoveToCorner(); });
        IsVisibleChanged += (_, _) => { if (!IsVisible) _hiddenAt = Environment.TickCount64; };
        Shadow.SizeChanged += (_, _) => CutShadowCenter();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Hide();
        };

        _state.Store.Refresh();
        UpdateView();
        _state.Changed += UpdateView;

        // Đồng bộ có thể chạy xong sau khi launcher khởi động, hoặc chép file trong lúc launcher đang chạy
        _watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _watch.Tick += (_, _) => _state.Refresh();
        _watch.Start();
    }

    /// <summary>Không tự ẩn khi mất focus, dùng trong lúc cửa sổ Thiết lập đang mở.</summary>
    public bool KeepOpen { get; set; }

    public event Action? SettingsRequested;
    public event Action<string>? EditRequested;
    public event Action<string>? DeleteRequested;

    /// <summary>Vừa tự ẩn trong tích tắc trước, do người dùng bấm sang chỗ khác.</summary>
    public bool WasJustHidden => Environment.TickCount64 - _hiddenAt < 300;

    public void Toggle()
    {
        if (IsVisible) Hide();
        else ShowNearTray();
    }

    /// <summary>Luôn dùng màn hình chính, dù con trỏ hay cửa sổ đang dùng nằm ở màn hình khác.</summary>
    private static System.Drawing.Rectangle ScreenArea => Forms.Screen.PrimaryScreen!.WorkingArea;

    public void ShowNearTray()
    {
        if (!IsVisible)
        {
            // Luôn dựng lại khi mở, vì file tool có thể vừa được đồng bộ dù danh mục không đổi
            _selectedTabId = _state.Settings.DefaultTabId;
            _state.Store.Refresh();
            UpdateView();

            // Đặt vị trí khi còn vô hình để không thấy cửa sổ nhảy chỗ
            Opacity = 0;
            Show();
            // Sang màn hình chính trước để Windows áp dụng đúng tỷ lệ phóng to, rồi mới đo kích thước
            System.Drawing.Rectangle area = ScreenArea;
            NativeMethods.SetWindowPos(_handle, IntPtr.Zero, area.Left, area.Top, 0, 0, MoveOnly);
            LimitSize();
            UpdateLayout();
            MoveToCorner();
            Opacity = 1;
        }
        Activate();
        NativeMethods.SetForegroundWindow(_handle);
        // Giữ focus ở cửa sổ để nhận Esc, không đặt vào ô tool vì thả phím tắt có Space sẽ mở nhầm tool
        Keyboard.Focus(this);
    }

    private const uint MoveOnly = NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE;

    /// <summary>Tính theo pixel thật để đúng cả khi các màn hình có tỷ lệ phóng to khác nhau.</summary>
    private void MoveToCorner()
    {
        if (!NativeMethods.GetWindowRect(_handle, out NativeMethods.RECT rect)) return;
        System.Drawing.Rectangle area = ScreenArea;
        int gap = (int)Math.Round((ScreenGap - ShadowMargin) * Scale);
        int x = Math.Max(area.Left, area.Right - (rect.Right - rect.Left) - gap);
        int y = Math.Max(area.Top, area.Bottom - (rect.Bottom - rect.Top) - gap);
        NativeMethods.SetWindowPos(_handle, IntPtr.Zero, x, y, 0, 0, MoveOnly);
    }

    private double Scale => NativeMethods.GetDpiForWindow(_handle) / 96.0;

    /// <summary>Không để launcher rộng hoặc cao hơn màn hình; nhiều tool hơn thì cuộn dọc.</summary>
    private void LimitSize()
    {
        System.Drawing.Rectangle area = ScreenArea;
        const double chrome = 2 * (ScreenGap + PanelPadding);
        const double tabArea = 60;
        Body.MaxWidth = Math.Max(200, area.Width / Scale - chrome);
        ToolScroll.MaxHeight = Math.Max(100, Math.Min(MaxToolAreaHeight, area.Height / Scale - chrome - tabArea));
    }

    private void UpdateView()
    {
        LauncherView view = LauncherView.Create(_state, _selectedTabId);
        _selectedTabId = view.Tabs.FirstOrDefault(t => t.IsSelected)?.Id;
        DataContext = view;
        MessageText.Visibility = view.Message is null ? Visibility.Collapsed : Visibility.Visible;
        ToolScroll.Visibility = view.Message is null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CutShadowCenter()
    {
        var size = new Rect(0, 0, Shadow.ActualWidth, Shadow.ActualHeight);
        var outer = new RectangleGeometry(Rect.Inflate(size, ShadowMargin, ShadowMargin));
        var geometry = new CombinedGeometry(GeometryCombineMode.Exclude, outer, new RectangleGeometry(size, 8, 8));
        geometry.Freeze();
        // Clip phải đặt ở phần tử cha, vì clip trên chính Border được áp dụng trước hiệu ứng bóng
        ShadowHost.Clip = geometry;
    }

    private void OnTabClick(object sender, RoutedEventArgs e)
    {
        _selectedTabId = ((TabItemView)((FrameworkElement)sender).DataContext).Id;
        UpdateView();
        ToolScroll.ScrollToTop();
        Keyboard.Focus(this);
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();

    private static CatalogTool ToolOf(object sender) => ((ToolItemView)((FrameworkElement)sender).DataContext).Tool;

    private void OnEditClick(object sender, RoutedEventArgs e) => EditRequested?.Invoke(ToolOf(sender).Id);

    private void OnDeleteClick(object sender, RoutedEventArgs e) => DeleteRequested?.Invoke(ToolOf(sender).Id);

    private void OnPinClick(object sender, RoutedEventArgs e)
    {
        if (_state.Session is { } session)
        {
            PinToDefaultGroup(session, ToolOf(sender).Id);
            return;
        }
        _state.Settings.Favorites.Toggle(ToolOf(sender).Id);
        bool saved = _state.Settings.Save();
        _state.NotifyChanged();
        if (!saved) ShowError("Không lưu được", "Tool yêu thích chưa được lưu. Thay đổi chỉ có hiệu lực đến khi thoát launcher.");
    }

    private void PinToDefaultGroup(AdminSession session, string id)
    {
        string? error = null;
        try
        {
            if (session.DefaultTools.Any(t => t.Id == id)) session.RemoveFromDefaultGroup(id);
            else session.AddToDefaultGroup([id]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write("Không lưu được bản nháp", ex);
            error = ex.Message;
        }
        _state.NotifyChanged();
        if (error is not null) ShowError("Không lưu được bản nháp", error);
    }

    private async void OnToolClick(object sender, RoutedEventArgs e)
    {
        var item = (ToolItemView)((FrameworkElement)sender).DataContext;
        CatalogTool tool = item.Tool;
        if (!File.Exists(tool.FullPath))
        {
            ShowError("Không tìm thấy file", item.IsOwn
                ? $"{tool.Name} không còn ở đường dẫn này. Bấm phải vào tool, chọn Sửa để chọn lại file.\n\n{tool.FullPath}"
                : $"{tool.Name} chưa có trên máy này.\n\nHãy chạy FDIS-Update để đồng bộ. Nếu vẫn lỗi, liên hệ người quản lý tool.\n\n{tool.FullPath}");
            return;
        }

        // Cho phép tool vừa mở hiện lên trước các cửa sổ khác
        NativeMethods.AllowSetForegroundWindow(NativeMethods.ASFW_ANY);
        // Admin đang xem trước thì giữ launcher lại để thử tiếp
        if (!KeepOpen) Hide();
        string? error = await Task.Run(() => ToolRunner.Start(tool.FullPath));
        if (error is null) return;

        ShowNearTray();
        ShowError($"Không mở được {tool.Name}", $"{error}\n\n{tool.FullPath}");
    }

    private void ShowError(string title, string message)
    {
        _dialogOpen = true;
        try
        {
            ConfirmDialog.ShowMessage(this, title, message);
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    /// <summary>Alt+F4 chỉ ẩn cửa sổ; thoát hẳn bằng menu ở khay hệ thống.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!Dispatcher.HasShutdownStarted)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }
}
