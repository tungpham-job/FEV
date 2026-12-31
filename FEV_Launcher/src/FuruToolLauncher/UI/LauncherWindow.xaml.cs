using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
    private const double RecentGap = 10;
    /// <summary>Quãng trượt khi mở và ẩn; không quá ShadowMargin, nếu không sẽ bị mép cửa sổ cắt.</summary>
    private const double SlideDistance = 16;
    /// <summary>Thời gian trượt lên khi mở, và thời gian rõ dần hoặc mờ đi; tính bằng mili giây.</summary>
    private const int SlideTime = 150, FadeTime = 100;
    private const double TabSlideDistance = 24;

    private readonly LauncherState _state;
    private readonly DispatcherTimer _watch;
    private readonly IntPtr _handle;
    private long _hiddenAt = long.MinValue / 2;
    private string? _selectedTabId;
    private bool _dialogOpen;
    // Phần cao của khung ngoài vùng tool; số đầu là ước lượng, được đo lại mỗi khi hiện
    private double _aroundTools = 54;
    private bool _closing;
    private readonly TranslateTransform _slide = new();
    private readonly OpeningNotice _notice = new();

    public LauncherWindow(LauncherState state)
    {
        _state = state;
        _selectedTabId = state.Settings.DefaultTabId;
        InitializeComponent();
        // Menu chuột phải và chú thích; màu nền launcher vẫn theo thiết lập
        Theme.Attach(this);
        Root.RenderTransform = _slide;
        _handle = new WindowInteropHelper(this).EnsureHandle();

        // Không hiện trong Alt+Tab
        int style = NativeMethods.GetWindowLong(_handle, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLong(_handle, NativeMethods.GWL_EXSTYLE, style | NativeMethods.WS_EX_TOOLWINDOW);

        Deactivated += (_, _) => { if (!_dialogOpen && !KeepOpen) Dismiss(); };
        // Đợi Windows đổi xong kích thước cửa sổ rồi mới đặt lại vị trí
        SizeChanged += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { if (IsVisible) MoveToCorner(); });
        IsVisibleChanged += (_, _) =>
        {
            _backdropTimer.IsEnabled = IsVisible;
            if (!IsVisible) OnHidden();
        };
        _backdropTimer.Tick += (_, _) => FollowBackdrop();
        Shadow.SizeChanged += (_, _) => CutShadowCenter();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            // Esc lần đầu thoát ô tìm, lần sau mới ẩn launcher
            if (IsSearching) CloseSearch();
            else Dismiss();
        };
        // Gõ chữ khi launcher đang mở là tìm luôn, không cần bấm kính lúp
        PreviewTextInput += (_, e) =>
        {
            if (IsSearching || e.OriginalSource is TextBox || string.IsNullOrWhiteSpace(e.Text) || e.Text.Any(char.IsControl)) return;
            if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0 || DataContext is LauncherView { Tabs.Count: 0 }) return;
            e.Handled = true;
            OpenSearch(e.Text);
        };
        Body.SizeChanged += (_, _) => FitRecentPanel();

        _state.Store.Refresh();
        UpdateView();
        _state.Changed += UpdateView;
        _state.NewsChanged += UpdateView;
        _state.UpdateProgressChanged += PaintNews;
        _duplicateTimer.Tick += (_, _) =>
        {
            _duplicateTimer.Stop();
            _duplicateNote = null;
            PaintDuplicates();
        };
        _noteTimer.Tick += (_, _) =>
        {
            _noteTimer.Stop();
            _updateNote = null;
            PaintNews();
        };
        _state.SizePreview += ShowGuide;
        _guideTimer.Tick += (_, _) => EndGuide();
        ToolList.SizeChanged += (_, _) => DrawGuide();
        ToolArea.SizeChanged += (_, _) => DrawGuide();
        ToolScroll.ScrollChanged += (_, _) => DrawGuide();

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

    /// <summary>Đang hiện và không phải đang chạy hiệu ứng ẩn.</summary>
    public bool IsOpen => IsVisible && !_closing;

    /// <summary>Vừa tự ẩn trong tích tắc trước, do người dùng bấm sang chỗ khác.</summary>
    public bool WasJustHidden => Environment.TickCount64 - _hiddenAt < 300;

    public void Toggle()
    {
        if (IsOpen) Dismiss();
        else ShowNearTray();
    }

    /// <summary>Ẩn, có hiệu ứng nếu đang bật.</summary>
    public void Dismiss()
    {
        if (!IsOpen) return;
        if (!_state.Settings.Animations)
        {
            Hide();
            return;
        }
        _closing = true;
        _hiddenAt = Environment.TickCount64;
        // Không để bấm nhầm mở tool lần nữa trong lúc đang mờ đi
        Root.IsHitTestVisible = false;
        Motion.Play(_slide, TranslateTransform.YProperty, null, SlideDistance, FadeTime);
        // Mở lại giữa chừng thì _closing đã tắt
        Motion.Play(Root, OpacityProperty, null, 0, FadeTime, done: () => { if (_closing) Hide(); });
    }

    private void OnHidden()
    {
        if (!_closing) _hiddenAt = Environment.TickCount64;
        StopClosing();
        _slide.BeginAnimation(TranslateTransform.YProperty, null);
        Root.BeginAnimation(OpacityProperty, null);
        BackdropImage.Source = _behind = null;
        // Lần mở sau nhắc lại
        _duplicateLater = false;
        _duplicateNote = null;
        _duplicateTimer.Stop();
        _guideTimer.Stop();
        Guide.Visibility = Visibility.Collapsed;
    }

    private void StopClosing()
    {
        _closing = false;
        Root.IsHitTestVisible = true;
    }

    /// <summary>Dựng sẵn cửa sổ lúc khởi động, khi còn vô hình và không lấy focus, để lần mở đầu không phải chờ.</summary>
    public void Warm()
    {
        if (IsVisible) return;
        _selectedTabId = _state.Settings.DefaultTabId;
        UpdateView();
        bool activate = ShowActivated;
        ShowActivated = false;
        // Gần như trong suốt chứ không phải 0, để WPF vẽ thật một khung: bóng đổ, ảnh mờ, chữ đều được chuẩn bị
        Opacity = 0.01;
        Cloak(true);
        Show();
        LimitSize();
        FitBackdrop();
        UpdateLayout();
        MoveToCorner();
        // Lần chụp màn hình đầu tiên cũng chậm hơn các lần sau
        if (NeedsBehind) SetBehind(Backdrop.Capture(ScreenArea, _handle));
        // Chỉ xử lý việc vẽ, chưa nhận phím hay chuột trong lúc này
        Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
        Hide();
        Cloak(false);
        Opacity = 1;
        ShowActivated = activate;
        // Không tính là vừa bị ẩn, để bấm icon khay ngay sau đó vẫn mở
        _hiddenAt = 0;
    }

    /// <summary>Luôn dùng màn hình chính, dù con trỏ hay cửa sổ đang dùng nằm ở màn hình khác.</summary>
    private static System.Drawing.Rectangle ScreenArea => Forms.Screen.PrimaryScreen!.WorkingArea;

    public void ShowNearTray()
    {
        _notice.Finish();
        if (!IsOpen)
        {
            // Luôn dựng lại khi mở, vì file tool có thể vừa được đồng bộ dù danh mục không đổi
            _selectedTabId = _state.Settings.DefaultTabId;
            ResetPanels();
            _state.Store.Refresh();
            UpdateView();

            if (IsVisible)
            {
                // Đang ẩn dở thì hiện lại từ chỗ đang dừng
                StopClosing();
                PlayOpen(null, null);
            }
            else ShowInCorner();
        }
        // Vừa đóng cửa sổ Thiết lập: phía sau có thể đã khác
        else if (NeedsBehind) ShowBackdrop();
        Activate();
        NativeMethods.SetForegroundWindow(_handle);
        _ = _state.CheckNewsAsync();
        // Giữ focus ở cửa sổ để nhận Esc, không đặt vào ô tool vì thả phím tắt có Space sẽ mở nhầm tool
        Keyboard.Focus(this);
    }

    private void ShowInCorner()
    {
        // Chụp song song trong lúc cửa sổ còn vô hình, để mở không chậm đi và không chụp phải chính launcher
        System.Drawing.Rectangle behind = ScreenArea;
        Task<BitmapSource?>? capture = NeedsBehind ? Task.Run(() => Backdrop.Capture(behind, IntPtr.Zero)) : null;
        // Đặt vị trí khi còn vô hình để không thấy cửa sổ nhảy chỗ. Che ở mức Windows chứ không chỉ Opacity:
        // lúc vừa hiện, Windows còn vẽ lại hình của lần trước, và cửa sổ phải đi qua góc trên bên trái trước khi về đúng chỗ
        Cloak(true);
        Opacity = 0;
        Show();
        // Sang màn hình chính trước để Windows áp dụng đúng tỷ lệ phóng to, rồi mới đo kích thước
        System.Drawing.Rectangle area = ScreenArea;
        NativeMethods.SetWindowPos(_handle, IntPtr.Zero, area.Left, area.Top, 0, 0, MoveOnly);
        LimitSize();
        FitBackdrop();
        UpdateLayout();
        MoveToCorner();
        SetBehind(capture?.Result);
        if (_state.Settings.Animations) PlayOpen(SlideDistance, 0);
        Opacity = 1;
        // Chỉ cho thấy sau khi đã vẽ xong khung đầu ở đúng chỗ
        Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
        _ = NativeMethods.DwmFlush();
        Cloak(false);
    }

    private void Cloak(bool hidden)
    {
        int value = hidden ? 1 : 0;
        _ = NativeMethods.DwmSetWindowAttribute(new WindowInteropHelper(this).EnsureHandle(), NativeMethods.DWMWA_CLOAK, ref value, sizeof(int));
    }

    /// <summary>Chụp lại khi launcher đang hiện.</summary>
    private void ShowBackdrop()
    {
        SetBehind(Backdrop.Capture(ScreenArea, _handle));
        FitBackdrop();
    }

    /// <summary>Ảnh mờ của màn hình phía sau, dùng làm nền và để chọn màu chữ.</summary>
    private BitmapSource? _behind;

    /// <summary>Tắt nền mờ thì vẫn phải nhìn phía sau khi nền trong đến mức ảnh hưởng đến màu chữ.</summary>
    private bool NeedsBehind
    {
        get
        {
            if (_state.Settings.Acrylic) return true;
            Appearance look = _state.Look;
            Color background = ColorMath.Parse(look.BackgroundColor), text = look.TextColor is { } own ? ColorMath.Parse(own) : ColorMath.TextOn(background);
            // Màu chữ do người dùng chọn thì chỉ cần để trang Giao diện báo chữ có dễ đọc không
            return (look.TextColor is null || KeepOpen) && ColorMath.IsTooFaint(background, look.BackgroundOpacity, text);
        }
    }

    private void SetBehind(BitmapSource? image)
    {
        _behind = image;
        BackdropImage.Source = _state.Settings.Acrylic ? image : null;
        var view = (LauncherView)DataContext;
        TextLook colors = ChooseText();
        _state.ShownText = colors;
        if (colors.LooksLike(view.Colors)) return;
        // Chữ khớp với câu tìm mang màu riêng nên phải dựng lại
        if (IsSearching && colors.Text != view.Colors.Text) UpdateView();
        else view.Paint(colors);
    }

    private TextLook ChooseText() => TextLook.Choose(_state.Look, BehindPanel(), (DataContext as LauncherView)?.Colors.Text);

    /// <summary>Các điểm màu nằm ngay phía sau launcher; null khi chưa chụp hoặc chưa biết kích thước.</summary>
    private List<Color>? BehindPanel()
    {
        if (_behind is not { } image || Root.ActualWidth <= 0) return null;
        // Ảnh phủ cả vùng làm việc, launcher nằm ở góc dưới bên phải
        double scale = Scale * image.PixelHeight / ScreenArea.Height;
        int right = image.PixelWidth - (int)(ScreenGap * scale), bottom = image.PixelHeight - (int)(ScreenGap * scale);
        int left = Math.Max(0, right - (int)(Root.ActualWidth * scale)), top = Math.Max(0, bottom - (int)(Root.ActualHeight * scale));
        if (right <= left || bottom <= top) return null;
        int stride = (right - left) * 4;
        var pixels = new byte[stride * (bottom - top)];
        image.CopyPixels(new Int32Rect(left, top, right - left, bottom - top), pixels, stride, 0);
        // Ảnh đã làm mờ nên các điểm sát nhau gần như giống nhau, chừng một nghìn điểm là đủ
        int step = Math.Max(1, pixels.Length / 4 / 1000);
        var result = new List<Color>();
        for (int i = 0; i < pixels.Length; i += 4 * step) result.Add(Color.FromRgb(pixels[i + 2], pixels[i + 1], pixels[i]));
        return result;
    }

    /// <summary>Nhịp xem các cửa sổ phía sau có thay đổi không.</summary>
    private readonly DispatcherTimer _backdropTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(60) };
    /// <summary>Nội dung bên trong một cửa sổ (video, trang web) đổi thì không có dấu hiệu nào, nên cứ chừng này lại chụp một lần.
    /// Không chụp dày hơn, vì trong lúc chụp launcher không có trong ảnh chụp màn hình của người dùng.</summary>
    private const int ContentInterval = 1000;
    private int _layoutBehind;
    private long _capturedAt;
    private bool _capturing;

    /// <summary>Nền đổi theo những gì đang ở phía sau. Chụp ở luồng khác để launcher và cửa sổ Thiết lập không bị khựng.</summary>
    private async void FollowBackdrop()
    {
        if (_capturing || !IsOpen || !NeedsBehind) return;
        int layout = Backdrop.WindowLayout(_handle);
        if (_behind is not null && layout == _layoutBehind && Environment.TickCount64 - _capturedAt < ContentInterval) return;
        _capturing = true;
        try
        {
            System.Drawing.Rectangle area = ScreenArea;
            BitmapSource? image = await Task.Run(() => Backdrop.Capture(area, _handle));
            _layoutBehind = layout;
            _capturedAt = Environment.TickCount64;
            // Trong lúc chụp launcher có thể đã ẩn hoặc hiệu ứng đã bị tắt; chụp không được thì giữ ảnh cũ
            if (image is null || !IsOpen || !NeedsBehind || Backdrop.SamePixels(image, _behind)) return;
            SetBehind(image);
            FitBackdrop();
        }
        finally
        {
            _capturing = false;
        }
    }

    private void FitBackdrop()
    {
        System.Drawing.Rectangle area = ScreenArea;
        BackdropImage.Width = area.Width / Scale;
        BackdropImage.Height = area.Height / Scale;
    }

    private void PlayOpen(double? fromY, double? fromOpacity)
    {
        Motion.Play(_slide, TranslateTransform.YProperty, fromY, 0, SlideTime);
        Motion.Play(Root, OpacityProperty, fromOpacity, 1, FadeTime, linear: true);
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

    /// <summary>Không để launcher rộng hoặc cao hơn màn hình.</summary>
    private void LimitSize()
    {
        Body.MaxWidth = AvailableWidth;
        // Luôn rộng đủ cho cả Tools gần đây, phần thừa trong suốt và bấm xuyên qua được. Nếu để cửa sổ co lại khi thu danh sách,
        // Windows giữ mép trái rồi mới dời về góc phải, nên có một khung hình bị hụt bên phải
        double content = ((LauncherView)DataContext).ContentWidth + LauncherView.RecentWidthOf(_state.Look) + RecentGap;
        MinWidth = Math.Min(content, ScreenArea.Width / Scale - 2 * (ScreenGap + PanelPadding)) + 2 * (PanelPadding + ShadowMargin);
        FitRows();
    }

    /// <summary>Chỗ còn lại trên màn hình cho phần tool, đã trừ danh sách Gần đây nếu đang mở.</summary>
    private double AvailableWidth => Math.Max(200, ScreenArea.Width / Scale - 2 * (ScreenGap + PanelPadding)
        - (_recentOpen ? LauncherView.RecentWidthOf(_state.Look) + RecentGap : 0));

    /// <summary>Mọi tab cao bằng nhau, đúng số hàng đã chọn; nhiều tool hơn hoặc màn hình thấp hơn thì cuộn dọc.</summary>
    private void FitRows()
    {
        var view = (LauncherView)DataContext;
        double row = view.TileHeight + LauncherView.Gap;
        double Room() => Math.Max(100, ScreenArea.Height / Scale - 2 * (ScreenGap + PanelPadding) - _aroundTools);
        ToolArea.Height = Math.Min(view.Rows * row, Room());
        if (IsVisible)
        {
            // Hàng tab có thể cao hơn khi đổi cỡ chữ hoặc xuống dòng
            UpdateLayout();
            _aroundTools = Body.ActualHeight - ToolArea.ActualHeight;
            ToolArea.Height = Math.Min(view.Rows * row, Room());
        }
        // Lề dưới 4 px của ô cuối không cần thấy
        int fitting = (int)((Room() + LauncherView.Gap / 2) / row);
        _state.FittingRows = fitting < view.Rows ? fitting : null;
    }

    private void UpdateView()
    {
        if (!NeedsBehind) _behind = null;
        TextLook colors = ChooseText();
        LauncherView view = LauncherView.Create(_state, _selectedTabId, IsSearching ? SearchBox.Text : null, maxWidth: AvailableWidth, colors: colors);
        _selectedTabId = view.Tabs.FirstOrDefault(t => t.IsSelected)?.Id ?? _selectedTabId;
        DataContext = view;
        _state.ShownText = colors;
        MessagePanel.Visibility = view.Message is null ? Visibility.Collapsed : Visibility.Visible;
        ToolScroll.Visibility = view.Message is null ? Visibility.Visible : Visibility.Collapsed;
        if (!view.CanShowRecent) _recentOpen = false;
        RecentPanel.Visibility = _recentOpen ? Visibility.Visible : Visibility.Collapsed;
        RecentEmpty.Visibility = view.RecentItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RecentButton.Content = _recentOpen ? "> Gần đây" : "< Gần đây";
        AutomationProperties.SetName(RecentButton, _recentOpen ? "Ẩn Tools gần đây" : "Hiện Tools gần đây");
        LimitSize();
        if (IsSearching) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, MarkSelection);
        // Vừa bật hoặc tắt nút gạt trong lúc launcher đang hiện
        if (!_state.Settings.Acrylic) BackdropImage.Source = null;
        else if (IsOpen && BackdropImage.Source is null) ShowBackdrop();
        if (!_state.Settings.Acrylic && IsOpen && _behind is null && NeedsBehind) ShowBackdrop();
        PaintNews();
        PaintDuplicates();
        DrawGuide();
    }

    #region Tool riêng đã có trong nhóm mặc định

    /// <summary>Đã bấm Đóng: không nhắc nữa cho đến lần mở launcher sau.</summary>
    private bool _duplicateLater;
    private string? _duplicateNote;
    private readonly DispatcherTimer _duplicateTimer = new() { Interval = TimeSpan.FromSeconds(3) };

    private void PaintDuplicates()
    {
        bool here = _selectedTabId == LauncherView.FavoritesTabId && !IsSearching;
        int count = here && !_duplicateLater ? _state.DuplicatePins().Count : 0;
        DuplicateBar.Visibility = here && (_duplicateNote is not null || count > 0) ? Visibility.Visible : Visibility.Collapsed;
        DuplicateButton.Visibility = _duplicateNote is null ? Visibility.Visible : Visibility.Collapsed;
        DuplicateLine.Inlines.Clear();
        if (_duplicateNote is not null) DuplicateLine.Inlines.Add(new Run(_duplicateNote) { FontWeight = FontWeights.SemiBold });
        else
        {
            DuplicateLine.Inlines.Add(new Run($"{count} tool riêng đã có ở Mặc định.") { FontWeight = FontWeights.SemiBold });
            DuplicateLine.Inlines.Add(new Run(" Bỏ ghim để khỏi hiện hai lần."));
        }
    }

    /// <summary>Hộp liệt kê tool bị trùng, với hai nút Đóng và Bỏ ghim.</summary>
    public static ConfirmDialog CreateDuplicateDialog(LauncherState state)
    {
        IEnumerable<string> lines = state.DuplicatePins().Select(p =>
        {
            string line = $"•  {p.Own.Name}  →  Mặc định: {p.Default.Name}\n     {p.Reason}";
            if (state.Settings.ToolKeys.TryGetValue(p.Own.Id, out Hotkey? key))
                line += state.Settings.ToolKeys.ContainsKey(p.Default.Id) ? $"\n     Phím {key} của tool riêng sẽ bỏ" : $"\n     Phím {key} được chuyển sang tool Mặc định";
            return line;
        });
        // Bỏ ghim không hoàn lại được nên Enter không kích hoạt ngay
        var dialog = new ConfirmDialog("Tool đã có ở Mặc định", "Các tool riêng dưới đây đã có trong Mặc định. File trên máy không bị xóa.\n\n"
            + string.Join("\n\n", lines), "Bỏ ghim", danger: true);
        dialog.CloseLabel = "Đóng";
        return dialog;
    }

    private void OnDuplicateClick(object sender, RoutedEventArgs e)
    {
        _dialogOpen = true;
        bool unpin;
        try
        {
            ConfirmDialog dialog = CreateDuplicateDialog(_state);
            dialog.Owner = this;
            dialog.Topmost = Topmost;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            unpin = dialog.ShowDialog() == true;
        }
        finally
        {
            _dialogOpen = false;
        }
        if (unpin) RemoveDuplicates();
        else
        {
            _duplicateLater = true;
            PaintDuplicates();
        }
    }

    public void RemoveDuplicates()
    {
        _duplicateTimer.Stop();
        (int count, bool saved) = _state.UnpinDuplicates();
        _duplicateNote = $"Đã bỏ ghim {count} tool.";
        PaintDuplicates();
        _duplicateTimer.Start();
        if (!saved) ShowError("Không lưu được", "Thay đổi chỉ có hiệu lực đến khi thoát launcher.");
    }

    #endregion

    #region Dải cập nhật

    /// <summary>Kết quả lần cập nhật vừa rồi, hiện trên dải; lỗi thì giữ đến lần thử sau, xong thì tự mất.</summary>
    private (string Text, bool IsError)? _updateNote;
    private readonly DispatcherTimer _noteTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private bool _installing;

    /// <summary>Dải một dòng khi báo bản mới hoặc kết quả, thêm dòng thứ hai có thanh tiến trình trong lúc cập nhật.</summary>
    private void PaintNews()
    {
        bool busy = _state.IsUpdating || _installing;
        if (!busy && _updateNote is null && _state.News is null)
        {
            NewsBar.Visibility = Visibility.Collapsed;
            return;
        }
        NewsBar.Visibility = Visibility.Visible;
        NewsProgress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        UpdateButton.Visibility = busy || _updateNote is { IsError: false } ? Visibility.Collapsed : Visibility.Visible;
        UpdateButton.Content = _updateNote is { IsError: true } ? "Thử lại" : "Cập nhật";
        NewsLine.Inlines.Clear();
        if (busy)
        {
            MirrorProgress? p = _state.UpdateProgress;
            (string line, double? done, string count, string detail) = _installing
                ? ("Đang chuẩn bị mở launcher bản mới…", (double?)null, "", "Launcher sẽ đóng rồi tự mở lại.")
                : p is { Total: > 0 }
                    ? ($"Đang cập nhật {p.Done}/{p.Total} file", (double)p.Done / p.Total, $"{p.Done * 100 / p.Total} %", p.Path ?? "")
                    : ("Đang kiểm tra thư mục nguồn…", null, p is null ? "" : $"Đã so {p.Done} file", "Đóng các phần mềm đang chạy từ Launcher.");
            NewsLine.Inlines.Add(new Run(line) { FontWeight = FontWeights.SemiBold });
            NewsProgressBar.IsIndeterminate = done is null;
            NewsProgressBar.Value = done ?? 0;
            NewsCount.Text = count;
            NewsDetail.Text = detail;
        }
        else if (_updateNote is { } note)
        {
            var run = new Run(note.Text) { FontWeight = FontWeights.SemiBold };
            // Lỗi dùng màu cảnh báo của launcher, đổi theo nền như các màu khác
            if (note.IsError) run.SetBinding(TextElement.ForegroundProperty, new Binding(nameof(LauncherView.WarningBrush)));
            NewsLine.Inlines.Add(run);
        }
        else
        {
            NewsLine.Inlines.Add(new Run("Có bản cập nhật mới.") { FontWeight = FontWeights.SemiBold });
            NewsLine.Inlines.Add(new Run(" Đóng các phần mềm đang chạy từ Launcher."));
        }
    }

    #endregion

    private void CutShadowCenter()
    {
        var size = new Rect(0, 0, Shadow.ActualWidth, Shadow.ActualHeight);
        var outer = new RectangleGeometry(Rect.Inflate(size, ShadowMargin, ShadowMargin));
        var panel = new RectangleGeometry(size, 8, 8);
        panel.Freeze();
        var geometry = new CombinedGeometry(GeometryCombineMode.Exclude, outer, panel);
        geometry.Freeze();
        BackdropHost.Clip = panel;
        // Clip phải đặt ở phần tử cha, vì clip trên chính Border được áp dụng trước hiệu ứng bóng
        ShadowHost.Clip = geometry;
    }

    #region Viền ô khi chỉnh kích thước

    /// <summary>Viền còn hiện thêm chừng này sau lần chỉnh cuối.</summary>
    private readonly DispatcherTimer _guideTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    private void ShowGuide()
    {
        if (!IsOpen) return;
        Guide.BeginAnimation(OpacityProperty, null);
        Guide.Opacity = 1;
        Guide.Visibility = Visibility.Visible;
        DrawGuide();
        _guideTimer.Stop();
        _guideTimer.Start();
    }

    private void EndGuide()
    {
        // Còn giữ chuột ở thanh trượt thì vẫn hiện
        if (Mouse.LeftButton == MouseButtonState.Pressed) return;
        _guideTimer.Stop();
        if (!_state.Settings.Animations) Guide.Visibility = Visibility.Collapsed;
        // Chỉnh tiếp giữa chừng thì đồng hồ đã chạy lại
        else Motion.Play(Guide, OpacityProperty, null, 0, 300, done: () => { if (!_guideTimer.IsEnabled) Guide.Visibility = Visibility.Collapsed; });
    }

    private void DrawGuide()
    {
        if (Guide.Visibility != Visibility.Visible) return;
        var view = (LauncherView)DataContext;
        double width = (ToolScroll.IsVisible ? ToolList.ActualWidth : ToolArea.ActualWidth) / view.Columns, height = view.TileHeight + LauncherView.Gap;
        const double margin = LauncherView.Gap / 2;
        Rect Cell(int column, double top) => new(column * width + margin, top, Math.Max(0, width - LauncherView.Gap), view.TileHeight);

        // Gom theo hàng; hàng thiếu tool và các hàng còn lại đến đáy là ô trống
        var used = new List<Rect>();
        var empty = new List<Rect>();
        double next = margin;
        if (ToolScroll.IsVisible)
        {
            foreach (var row in Tiles().Select(t => t.TranslatePoint(new Point(0, 0), ToolList)).GroupBy(p => Math.Round(p.Y)))
            {
                double top = row.Key - ToolScroll.VerticalOffset;
                int count = row.Count();
                for (int i = 0; i < view.Columns; i++) (i < count ? used : empty).Add(Cell(i, top));
                next = top + height;
            }
        }
        for (; next + view.TileHeight <= ToolArea.ActualHeight + 1; next += height)
            for (int i = 0; i < view.Columns; i++) empty.Add(Cell(i, next));
        Guide.Draw(used, empty, $"{_state.Look.TileWidth} × {_state.Look.TileHeight} px", view);
    }

    #endregion

    #region Tools gần đây, tìm nhanh

    private bool _recentOpen;
    private int _selection;

    public bool IsSearching => SearchBox.Visibility == Visibility.Visible;

    /// <summary>Mỗi lần mở launcher: đóng ô tìm và danh sách gần đây.</summary>
    private void ResetPanels()
    {
        _recentOpen = false;
        if (!IsSearching) return;
        SearchBox.Visibility = Visibility.Collapsed;
        SearchBox.Text = "";
        TabList.Visibility = Visibility.Visible;
        SearchGlyph.Text = "\uE721";
    }

    private void OnRecentClick(object sender, RoutedEventArgs e) => ToggleRecent();

    /// <summary>Mở hoặc thu danh sách gần đây. Launcher rộng thêm về bên trái, chiều cao giữ nguyên; cửa sổ không đổi kích thước và vị trí.</summary>
    public void ToggleRecent()
    {
        _recentOpen = !_recentOpen;
        UpdateView();
        RecentScroll.ScrollToTop();
        if (_recentOpen) FitRecentPanel();
    }

    public bool IsRecentOpen => _recentOpen;

    private void FitRecentPanel()
    {
        RecentPanel.Height = Body.ActualHeight;
        RecentTitle.Height = Math.Max(0, TabRow.ActualHeight);
        if (SearchButton.ActualHeight > 4) SearchBox.Height = SearchButton.ActualHeight;
    }

    private void OnSearchClick(object sender, RoutedEventArgs e)
    {
        if (IsSearching) CloseSearch();
        else OpenSearch("");
    }

    /// <summary>Ô tìm thay chỗ hàng tab; tìm ở mọi tab.</summary>
    public void OpenSearch(string text)
    {
        _recentOpen = false;
        if (SearchButton.ActualHeight > 4) SearchBox.Height = SearchButton.ActualHeight;
        TabList.Visibility = Visibility.Collapsed;
        SearchBox.Visibility = Visibility.Visible;
        SearchGlyph.Text = "\uE711";
        AutomationProperties.SetName(SearchButton, "Đóng ô tìm");
        _selection = 0;
        SearchBox.Text = text;
        SearchBox.CaretIndex = text.Length;
        UpdateView();
        SearchBox.Focus();
    }

    public void CloseSearch()
    {
        SearchBox.Visibility = Visibility.Collapsed;
        TabList.Visibility = Visibility.Visible;
        SearchGlyph.Text = "\uE721";
        AutomationProperties.SetName(SearchButton, "Tìm tool");
        SearchBox.Text = "";
        UpdateView();
        Keyboard.Focus(this);
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsSearching) return;
        _selection = 0;
        UpdateView();
        ToolScroll.ScrollToTop();
    }

    private void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(SearchBox.Text)) return;
        switch (e.Key)
        {
            case Key.Enter:
                e.Handled = true;
                if (Tiles().ElementAtOrDefault(_selection) is { DataContext: ToolItemView item }) _ = OpenAsync(item.Tool, item.IsOwn);
                break;
            case Key.Up or Key.Down or Key.Left or Key.Right:
                // Trái, phải thì đi trong ô tìm khi con trỏ chưa ở mép chữ
                if (e.Key == Key.Left && SearchBox.CaretIndex > 0) return;
                if (e.Key == Key.Right && SearchBox.CaretIndex < SearchBox.Text.Length) return;
                e.Handled = true;
                MoveSelection(e.Key);
                break;
        }
    }

    /// <summary>Các ô tool đang hiện, theo thứ tự từ trên xuống, trái sang phải.</summary>
    private List<Button> Tiles()
    {
        var result = new List<Button>();
        void Walk(DependencyObject node)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(node, i);
                if (child is Button { Name: "Tile" } tile) result.Add(tile);
                else Walk(child);
            }
        }
        Walk(ToolList);
        return result;
    }

    /// <summary>Đánh dấu ô đang chọn bằng phím mũi tên.</summary>
    private void MarkSelection()
    {
        List<Button> tiles = Tiles();
        _selection = tiles.Count == 0 ? 0 : Math.Clamp(_selection, 0, tiles.Count - 1);
        bool show = IsSearching && !string.IsNullOrWhiteSpace(SearchBox.Text);
        for (int i = 0; i < tiles.Count; i++) tiles[i].Tag = show && i == _selection ? "Selected" : null;
        if (show && tiles.Count > 0) tiles[_selection].BringIntoView();
    }

    /// <summary>Lên, xuống chọn ô ở hàng gần nhất phía trên hoặc dưới, kể cả khi qua nhóm khác.</summary>
    private void MoveSelection(Key key)
    {
        List<Button> tiles = Tiles();
        if (tiles.Count == 0) return;
        if (key is Key.Left or Key.Right) _selection = (_selection + (key == Key.Right ? 1 : -1) + tiles.Count) % tiles.Count;
        else
        {
            Point Position(Button b) => b.TranslatePoint(new Point(0, 0), ToolList);
            Point current = Position(tiles[_selection]);
            int direction = key == Key.Down ? 1 : -1;
            int next = tiles.Select((b, i) => (Index: i, At: Position(b)))
                .Where(t => (t.At.Y - current.Y) * direction > 2)
                .OrderBy(t => Math.Abs(t.At.Y - current.Y)).ThenBy(t => Math.Abs(t.At.X - current.X))
                .Select(t => t.Index).DefaultIfEmpty(_selection).First();
            _selection = next;
        }
        MarkSelection();
    }

    #endregion

    private void OnTabClick(object sender, RoutedEventArgs e)
    {
        // Hàng tab vừa được dựng lại giữa lúc bấm: nút cũ không còn dữ liệu
        if (((FrameworkElement)sender).DataContext is not TabItemView tab) return;
        int before = SelectedTabIndex;
        _selectedTabId = tab.Id;
        _recentOpen = false;
        UpdateView();
        ToolScroll.ScrollToTop();
        Keyboard.Focus(this);
        int direction = Math.Sign(SelectedTabIndex - before);
        if (direction != 0 && _state.Settings.Animations) PlayTabChange(direction);
    }

    private int SelectedTabIndex => ((LauncherView)DataContext).Tabs.ToList().FindIndex(t => t.IsSelected);

    /// <summary>Nội dung tab mới trượt vào từ phía tab vừa bấm.</summary>
    private void PlayTabChange(int direction)
    {
        FrameworkElement content = MessagePanel.IsVisible ? MessagePanel : ToolList;
        var slide = new TranslateTransform();
        content.RenderTransform = slide;
        Motion.Play(slide, TranslateTransform.XProperty, TabSlideDistance * direction, 0, 200);
        Motion.Play(content, OpacityProperty, 0, 1, 200);
    }

    private void OnTileEnter(object sender, MouseEventArgs e)
    {
        if (!_state.Settings.Animations) return;
        var tile = (Button)sender;
        // Mỗi bên chỉ nở tối đa 4 px, bằng lề của ô, để ô rộng không bị cắt ở mép
        Hover(tile, Math.Min(1.04, 1 + 8 / tile.ActualWidth), lifted: true);
    }

    private void OnTileLeave(object sender, MouseEventArgs e) => Hover((Button)sender, 1, lifted: false);

    /// <summary>Icon nhấc lên chừng này khi rê chuột.</summary>
    private const double IconLift = 2;

    /// <summary>Nền ô nở ra, icon nhấc lên và đậm bóng. Chữ và icon không bị phóng: thứ có bóng mà bị phóng
    /// thì WPF kéo giãn nó như một ảnh, nét mờ đi.</summary>
    private static void Hover(Button tile, double scale, bool lifted)
    {
        if (tile.Template?.FindName("Grow", tile) is FrameworkElement background)
        {
            if (background.RenderTransform is not ScaleTransform grow && lifted)
            {
                background.RenderTransformOrigin = new Point(0.5, 0.5);
                background.RenderTransform = new ScaleTransform();
            }
            if (background.RenderTransform is ScaleTransform transform)
            {
                Motion.Play(transform, ScaleTransform.ScaleXProperty, null, scale, 120);
                Motion.Play(transform, ScaleTransform.ScaleYProperty, null, scale, 120);
            }
        }
        if ((tile.DataContext as ToolItemView)?.Icon is not { } icon) return;
        if (icon.RenderTransform is not TranslateTransform slide)
        {
            if (!lifted) return;
            icon.RenderTransform = slide = new TranslateTransform();
        }
        // Dịch trọn điểm ảnh, kể cả khi Windows phóng 125 % hay 150 %, để nét không bị chia đôi
        double dpi = VisualTreeHelper.GetDpi(tile).DpiScaleY;
        Motion.Play(slide, TranslateTransform.YProperty, null, lifted ? -Math.Round(IconLift * dpi) / dpi : 0, 120);
        ToolIcon.Lift(icon, lifted);
    }

    /// <summary>Phần nền nở ra khi rê chuột, để kiểm thử.</summary>
    public static FrameworkElement? GrowingPart(Button tile) => tile.Template?.FindName("Grow", tile) as FrameworkElement;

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
        // Bỏ ghim thì phím tắt riêng của tool cũng bị bỏ
        _state.PruneToolKeys();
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
        if (((FrameworkElement)sender).DataContext is not ToolItemView item) return;
        await OpenAsync(item.Tool, item.IsOwn);
    }

    /// <summary>Mở tool bằng phím tắt riêng, không cần hiện launcher.</summary>
    public void OpenById(string id)
    {
        if (_state.FindTool(id) is not { } tool) return;
        _ = OpenAsync(tool, _state.Settings.Favorites.Find(id) is { IsOwn: true });
    }

    private async Task OpenAsync(CatalogTool tool, bool isOwn)
    {
        if (!tool.IsFolder && !File.Exists(tool.FullPath))
        {
            // Mở bằng phím tắt riêng thì launcher có thể đang ẩn
            if (!IsOpen) ShowNearTray();
            if (isOwn) ShowError("Không tìm thấy file", $"{tool.Name} không còn ở đường dẫn này. Bấm phải vào tool, chọn Sửa để chọn lại file.\n\n{tool.FullPath}");
            else if (AskToUpdate(tool)) await RunUpdaterAsync();
            return;
        }

        // Cho phép tool vừa mở hiện lên trước các cửa sổ khác
        NativeMethods.AllowSetForegroundWindow(NativeMethods.ASFW_ANY);
        // Admin đang xem trước thì giữ launcher lại để thử tiếp
        if (!KeepOpen)
        {
            _notice.Start(tool.Name);
            Dismiss();
        }
        string? error = await Task.Run(() => ToolRunner.Start(tool));
        if (error is null)
        {
            _state.RecordRecent(tool.Id);
            if (IsOpen) UpdateView();
            return;
        }

        ShowNearTray();
        ShowError($"Không mở được {tool.Name}", $"{error}\n\n{tool.FullPath}");
    }

    private void OnSetKeyClick(object sender, RoutedEventArgs e)
    {
        CatalogTool tool = ToolOf(sender);
        _dialogOpen = true;
        try
        {
            var dialog = new ToolKeyDialog(_state, tool) { Owner = this, Topmost = Topmost };
            if (dialog.ShowDialog() != true) return;
            _state.SetToolKey(tool.Id, dialog.Picker.Value);
            bool saved = _state.Settings.Save();
            _state.NotifyChanged();
            if (!saved) ShowError("Không lưu được", "Phím tắt chưa được lưu. Thay đổi chỉ có hiệu lực đến khi thoát launcher.");
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    private bool AskToUpdate(CatalogTool tool)
    {
        _dialogOpen = true;
        try
        {
            ConfirmDialog dialog = CreateMissingDialog(tool);
            dialog.Owner = this;
            dialog.Topmost = Topmost;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return dialog.ShowDialog() == true;
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    /// <summary>Ô báo "Đang mở…" ở góc màn hình.</summary>
    public OpeningNotice Notice => _notice;

    public static ConfirmDialog CreateMissingDialog(CatalogTool tool) => new("Không tìm thấy file",
        $"{tool.Name} chưa có trên máy này.\n\nHãy cập nhật để lấy file từ thư mục nguồn. Nếu vẫn lỗi, liên hệ người quản lý tool.\n\n{tool.FullPath}",
        "Cập nhật ngay", danger: false);

    private async void OnUpdateClick(object sender, RoutedEventArgs e) => await RunUpdaterAsync();

    private async Task RunUpdaterAsync()
    {
        string? error;
        _noteTimer.Stop();
        _updateNote = null;
        try
        {
            MirrorResult result = await _state.UpdateDataAsync();
            error = AboutPage.DescribeFailure(result);
            if (error is null)
            {
                _installing = true;
                PaintNews();
                try
                {
                    await _state.InstallNewLauncherAsync();
                }
                finally
                {
                    _installing = false;
                }
            }
        }
        catch (UserException ex)
        {
            error = ex.Message;
        }
        // Dải chỉ có chỗ cho câu đầu; hộp báo lỗi có đủ danh sách file
        _updateNote = error is null ? ("Đã cập nhật xong.", false) : (error.Split('\n')[0], true);
        PaintNews();
        if (error is null)
        {
            _noteTimer.Start();
            return;
        }
        ShowNearTray();
        ShowError("Chưa cập nhật được", error);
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
            Dismiss();
        }
        base.OnClosing(e);
    }
}
