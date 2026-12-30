using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Fev.BugReport.Capture;
using Fev.BugReport.Models;
using Fev.BugReport.Services;
using Fev.BugReport.ViewModels;

internal static partial class Program
{
    private static readonly (string Name, Action Run)[] CaptureTests =
    [
        ("Vùng kéo ngược chiều và phần giao đúng", Rectangles),
        ("Cắt ảnh đúng điểm ảnh khi có màn hình bên trái", CropPixels),
        ("Chọn cửa sổ trên cùng tại con trỏ", TopWindow),
        ("Đọc và kiểm tra phím tắt", HotkeyText),
        ("Phím trùng hoặc bị chiếm được báo, phím khác vẫn chạy", HotkeyConflict),
        ("Phím tắt gọi đúng kiểu chụp", HotkeyFires),
        ("Ảnh chụp cùng lúc không đè nhau, còn sau khi mở lại", QueueKept),
        ("Ảnh chụp luôn vào Kho media, Sửa ngay mở đúng chỗ", ShotIntoReport),
        ("Thư mục ảnh của mục hỏng vẫn chụp được vào Kho media", ShotFallback),
        ("Đổi nơi lưu trên máy: kho media mở ở nơi mới", QueueStaysLocal),
        ("Cửa sổ Bug Report không lọt vào ảnh", OwnWindowHidden),
        ("Lớp phủ khớp màn hình, chọn vùng ra đúng cỡ", OverlayRegion),
        ("Huỷ và bấm nhầm một điểm thì không có ảnh", OverlayCancel),
        ("Toàn màn hình ra đúng cỡ màn hình", WholeScreen),
    ];

    private static void Rectangles()
    {
        Equal(new PixelRect(-5, 2, 16, 9), PixelRect.Between(10, 10, -5, 2));
        Equal(new PixelRect(0, 0, 5, 5), new PixelRect(-5, -5, 10, 10).Intersect(new PixelRect(0, 0, 100, 100)));
        True(new PixelRect(0, 0, 5, 5).Intersect(new PixelRect(50, 50, 5, 5)).IsEmpty, "không giao nhau phải rỗng");
    }

    /// <summary>Màn hình ảo bắt đầu ở (-100, -20); màu mỗi điểm mã hoá vị trí của nó.</summary>
    private static Snapshot Fake(params PixelRect[] windows)
    {
        var bounds = new PixelRect(-100, -20, 200, 120);
        var pixels = new byte[bounds.Width * bounds.Height * 4];
        for (var y = 0; y < bounds.Height; y++)
            for (var x = 0; x < bounds.Width; x++)
            {
                pixels[(y * bounds.Width + x) * 4] = (byte)x;
                pixels[(y * bounds.Width + x) * 4 + 1] = (byte)y;
            }
        var image = BitmapSource.Create(bounds.Width, bounds.Height, 96, 96, PixelFormats.Bgr32, null, pixels, bounds.Width * 4);
        return new Snapshot(image, bounds, [new PixelRect(0, 0, 100, 100), new PixelRect(-100, -20, 100, 120)], windows);
    }

    private static void CropPixels()
    {
        var crop = Fake().Crop(new PixelRect(-90, -10, 30, 20))!;
        Equal((30, 20), (crop.PixelWidth, crop.PixelHeight));
        Equal((10, 10), At(crop, 0, 0));
        Equal((39, 29), At(crop, 29, 19));
        var clipped = Fake().Crop(new PixelRect(90, 90, 50, 50))!;
        Equal((10, 10), (clipped.PixelWidth, clipped.PixelHeight));
        True(Fake().Crop(new PixelRect(500, 500, 10, 10)) is null, "ngoài màn hình phải là null");
    }

    private static void TopWindow()
    {
        var top = new PixelRect(10, 10, 20, 20);
        var under = new PixelRect(0, 0, 500, 50);
        var snapshot = Fake(top, under);
        Equal(top, snapshot.WindowAt(15, 15));
        Equal(new PixelRect(0, 0, 100, 50), snapshot.WindowAt(5, 5));
        True(snapshot.WindowAt(-50, 5) is null, "chỗ trống không có cửa sổ");
        Equal(-100, snapshot.MonitorAt(-50, 5).X);
    }

    private static void HotkeyText()
    {
        foreach (var text in new[] { "Ctrl+Shift+1", "Ctrl+Alt+K", "Ctrl+F9", "Shift+Alt+0" })
        {
            True(Hotkey.TryParse(text, out var parsed), $"{text} phải hợp lệ");
            Equal(text, parsed.ToString());
        }
        foreach (var text in new[] { "", "1", "Ctrl+C", "Shift+A", "Alt+F4", "F5", "Ctrl+Shift+", "Ctrl+Shift+Enter", "Ctrl+Shift+49", "Win+Shift+S", "Ctrl+Shift+-1" })
            True(!Hotkey.TryParse(text, out _), $"\"{text}\" phải bị từ chối");
    }

    private static AppSettings Keys(string region, string window, string screen) =>
        new() { HotkeyRegion = region, HotkeyWindow = window, HotkeyScreen = screen, HotkeyVideo = "" };

    private static void HotkeyConflict()
    {
        using var other = new HotkeySet();
        using var mine = new HotkeySet();
        True(other.Register(Keys("Ctrl+Shift+Alt+F9", "", "")) is null, "phím thử phải còn trống");
        var problem = mine.Register(Keys("Ctrl+Shift+Alt+F9", "Ctrl+Shift+Alt+F10", "Ctrl+Shift+Alt+F10"));
        True(problem!.Contains("F9 đang bị ứng dụng khác dùng"), problem);
        True(problem.Contains("F10 bị dùng hai lần"), problem);
        True(other.Register(Keys("Ctrl+Shift+Alt+F10", "", "")) is not null, "phím không trùng phải đã được đăng ký");
        mine.Clear();
        True(other.Register(Keys("Ctrl+Shift+Alt+F10", "", "")) is null, "nhả phím thì dùng lại được");
    }

    private static void HotkeyFires()
    {
        using var keys = new HotkeySet();
        var pressed = new List<CaptureMode>();
        keys.Pressed += pressed.Add;
        var window = FindWindowEx(-3, 0, null, "FEV_BugReport_Hotkeys");
        True(window != 0, "không thấy cửa sổ nhận phím");
        SendMessage(window, 0x0312, 2, 0);
        SendMessage(window, 0x0312, 0, 0);
        Equal("Screen,Region", string.Join(",", pressed));
    }

    private static void QueueKept()
    {
        var model = Open();
        for (var i = 0; i < 5; i++) True(model.AddShot(Fake().Image).Shot is not null, "phải lưu được");
        Equal("Kho media (5)", model.QueueTitle);
        var again = Open();
        Equal("Kho media (5)", again.QueueTitle);
        Equal(200, again.Queue.Editor.Image!.Width);
        Equal(0, Directory.GetFiles(Path.Combine(_root, "data", "queue"), "*.tmp").Length);
    }

    private static void ShotIntoReport()
    {
        var model = Open();
        NewDraft(model);
        var (text, shot) = model.AddShot(Fake().Image);
        Equal("Đã đưa ảnh vào Kho media", text);
        True(File.Exists(Path.Combine(_root, "data", "queue", Path.GetFileName(shot!.Path))), "ảnh phải nằm trong Kho media");
        Equal(("Kho media (1)", 1), (model.QueueTitle, model.ReportShots.Items.Count));
        model.ShowShot(shot);
        True(model.IsQueue && model.Queue.Selected!.Path == shot.Path, "Sửa ngay mở ảnh trong Kho media");
        model.ShowListCommand.Execute(null);
        var inReport = model.ReportShots.Items[0];
        model.ShowQueueCommand.Execute(null);
        model.ShowShot(inReport);
        True(model.IsList && model.ReportShots.Selected!.Path == inReport.Path, "ảnh của mục thì mở Báo cáo đang sửa");

        // Viết báo cáo ngay: thêm mục mới chỉ chứa ảnh đó, mục đang sửa giữ nguyên
        var items = model.Bugs.Count;
        model.WriteReportFor(shot);
        True(model.IsList && model.Bugs.Count == items + 1 && model.ReportShots.Items.Count == 1 && model.Queue.Items.Count == 0, "tạo mục mới từ ảnh vừa chụp");
        // Bấm lại khi ảnh đã vào báo cáo: chỉ mở nơi đang chứa
        model.ShowQueueCommand.Execute(null);
        model.WriteReportFor(model.ReportShots.Items[0]);
        True(model.IsList && model.Bugs.Count == items + 1, "không tạo mục trùng");
    }

    private static void ShotFallback()
    {
        var model = Open();
        NewDraft(model);
        // Một file trùng tên làm thư mục ảnh không tạo được
        Directory.Delete(Path.Combine(_root, "data", "report", "bugs", "BUG-001", "images"), recursive: true);
        File.WriteAllText(Path.Combine(_root, "data", "report", "bugs", "BUG-001", "images"), "");
        True(model.AddShot(Fake().Image).Shot is not null, "ảnh không được mất");
        Equal("Kho media (1)", model.QueueTitle);
    }

    private static void QueueStaysLocal()
    {
        var model = Open();
        model.AddShot(Fake().Image);
        True(model.ApplySettings(model.Settings with { LocalPath = Path.Combine(_root, "other") }) is null, "phải đổi được");
        Equal("Kho media (0)", model.QueueTitle);
        model.AddShot(Fake().Image);
        Equal(1, Directory.GetFiles(Path.Combine(_root, "other", "queue"), "*.png").Length);
        Equal(1, Directory.GetFiles(Path.Combine(_root, "data", "queue"), "*.png").Length);
    }

    private static void OwnWindowHidden()
    {
        EnsureApp();
        var under = Block(Colors.Blue, 300);
        var over = Block(Colors.Red, 300);
        try
        {
            Pump(400);
            var handle = new WindowInteropHelper(over).Handle;
            GetWindowRect(handle, out var r);
            var area = new PixelRect(r.Left + 100, r.Top + 100, 20, 20);
            Equal("#FF0000FF", ColorOf(ScreenGrabber.Grab([handle]).Crop(area)!));
            Pump(200);
            Equal("#FFFF0000", ColorOf(ScreenGrabber.Grab([]).Crop(area)!));
        }
        finally
        {
            over.Close();
            under.Close();
        }
    }

    private static void OverlayRegion()
    {
        EnsureApp();
        var capture = new CaptureController();
        BitmapSource? image = null;
        capture.Captured += i => image = i;
        capture.Start(CaptureMode.Region);
        Pump(300);
        True(capture.Overlays.Count > 0, "phải có lớp phủ");
        foreach (var each in capture.Overlays)
        {
            GetWindowRect(new WindowInteropHelper(each).Handle, out var r);
            Equal(each.Monitor, new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top));
        }
        var overlay = capture.Overlays[0];
        var (x, y) = (overlay.Monitor.X, overlay.Monitor.Y);
        overlay.PointerDown(x + 300, y + 200);
        overlay.PointerMove(x + 150, y + 150);
        overlay.PointerUp(x + 101, y + 101);
        Equal((200, 100), (image!.PixelWidth, image.PixelHeight));
        Equal(0, capture.Overlays.Count);

        // Kéo quá mép thì dừng ở mép màn hình
        capture.Start(CaptureMode.Region);
        overlay = capture.Overlays[0];
        overlay.PointerDown(overlay.Monitor.Right - 50, overlay.Monitor.Bottom - 40);
        overlay.PointerUp(overlay.Monitor.Right + 500, overlay.Monitor.Bottom + 500);
        Equal((50, 40), (image.PixelWidth, image.PixelHeight));
    }

    private static void OverlayCancel()
    {
        EnsureApp();
        var capture = new CaptureController();
        var count = 0;
        capture.Captured += _ => count++;
        capture.Start(CaptureMode.Region);
        var overlay = capture.Overlays[0];
        overlay.PointerDown(overlay.Monitor.X + 50, overlay.Monitor.Y + 50);
        overlay.PointerUp(overlay.Monitor.X + 51, overlay.Monitor.Y + 50);
        True(capture.Overlays.Count > 0, "bấm một điểm phải cho chọn lại");
        capture.Start(CaptureMode.Screen);
        Equal(0, count);
        overlay.Close();
        Equal(0, capture.Overlays.Count);
        Equal(0, count);
        capture.Suspended = true;
        capture.Start(CaptureMode.Screen);
        Equal(0, count);
    }

    private static void WholeScreen()
    {
        EnsureApp();
        var capture = new CaptureController();
        BitmapSource? image = null;
        capture.Captured += i => image = i;
        capture.Start(CaptureMode.Screen);
        var (x, y) = ScreenGrabber.Cursor();
        var monitor = ScreenGrabber.Grab([]).MonitorAt(x, y);
        Equal((monitor.Width, monitor.Height), (image!.PixelWidth, image.PixelHeight));
    }

    private static void EnsureApp()
    {
        if (Application.Current is not null) return;
        SetProcessDpiAwarenessContext(-4);
        // Không tạo App thật: nó sẽ khởi động với cài đặt và dữ liệu thật của người dùng
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/FEV_BugReport;component/Views/Theme.xaml") });
    }

    private static Window Block(Color color, double size)
    {
        var window = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true,
            Left = 100, Top = 100, Width = size, Height = size, Background = new SolidColorBrush(color),
        };
        window.Show();
        return window;
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static (int, int) At(BitmapSource image, int x, int y)
    {
        var pixel = new byte[3];
        image.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 3, 0);
        return (pixel[0], pixel[1]);
    }

    private static string ColorOf(BitmapSource image)
    {
        var pixel = new byte[3];
        image.CopyPixels(new Int32Rect(5, 5, 1, 1), pixel, 3, 0);
        return Color.FromRgb(pixel[2], pixel[1], pixel[0]).ToString();
    }

    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(nint context);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out NativeRect area);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindowEx(nint parent, nint after, string? type, string? title);
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, int message, nint first, nint second);
}
