using System.Windows.Media.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using FuruToolLauncher.Core;
using FuruToolLauncher.UI;

/// <summary>Hiệu ứng mở, ẩn, chuyển tab và rê chuột của launcher.</summary>
internal static partial class Program
{
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(milliseconds), DispatcherPriority.Normal, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    /// <summary>Ghi giá trị ở từng khung hình được vẽ, tức là đúng những gì người dùng thấy.</summary>
    private static List<double> Frames(int milliseconds, Func<double> value)
    {
        var values = new List<double>();
        void Sample(object? sender, EventArgs e) => values.Add(value());
        CompositionTarget.Rendering += Sample;
        Pump(milliseconds);
        CompositionTarget.Rendering -= Sample;
        return values;
    }

    private static void MotionTests(string work)
    {
        UserSettings settings = NewSettings(work);
        settings.Animations = true;
        var state = new LauncherState(settings, FindSample(), Path.Combine(work, "no-source"), Path.Combine(work, "cache"));
        // KeepOpen để cửa sổ khác giành focus không làm hỏng phép thử
        var window = new LauncherWindow(state) { KeepOpen = true };
        var root = (Grid)window.FindName("Root");
        var slide = (TranslateTransform)root.RenderTransform;

        window.ShowNearTray();
        List<double> frames = Frames(500, () => root.Opacity);
        Check($"opening fades in from the first frame ({frames.Count} frames)", window.IsOpen && frames[0] < 0.5 && frames.Zip(frames.Skip(1)).All(f => f.First <= f.Second));
        Check("open ends in place", slide.Y == 0 && root.Opacity == 1 && window.Opacity == 1);

        var list = (ItemsControl)window.FindName("ToolList");
        double height = window.ActualHeight;
        bool sameHeight = true;
        Click(root, b => b.DataContext is TabItemView { Id: "dev" });
        frames = Frames(400, () => ((TranslateTransform)list.RenderTransform).X);
        sameHeight &= window.ActualHeight == height;
        Check("tab to the right slides in from the right", frames[0] > 0 && frames[^1] == 0);
        Click(root, b => b.DataContext is TabItemView { Id: "design" });
        frames = Frames(400, () => ((TranslateTransform)list.RenderTransform).X);
        Check("tab to the left slides in from the left", frames[0] < 0 && frames[^1] == 0 && list.Opacity == 1);

        Click(root, b => b.DataContext is TabItemView { Id: LauncherView.FavoritesTabId });
        window.UpdateLayout();
        sameHeight &= window.ActualHeight == height && ((LauncherView)window.DataContext).Message is not null;
        Click(root, b => b.DataContext is TabItemView { Id: "design" });
        Pump(300);
        Check("every tab has the same height, empty ones too", sameHeight);

        Button tile = Descendants(root).OfType<Button>().First(b => b.DataContext is ToolItemView);
        void Mouse(RoutedEvent what) => tile.RaiseEvent(new MouseEventArgs(InputManager.Current.PrimaryMouseDevice, 0) { RoutedEvent = what });
        FrameworkElement grow = LauncherWindow.GrowingPart(tile)!, icon = ((ToolItemView)tile.DataContext).Icon;
        // Icon có sẵn cũng vẽ bằng chữ; tên tool là dòng chữ nằm ngoài icon
        TextBlock tileName = Descendants(tile).OfType<TextBlock>().First(t => t.IsVisible && t.ActualWidth > 0 && !t.IsDescendantOf(icon));
        Matrix NameOnScreen() => ((MatrixTransform)tileName.TransformToAncestor(window)).Matrix;
        Matrix before = NameOnScreen();
        Mouse(System.Windows.Input.Mouse.MouseEnterEvent);
        Pump(250);
        Check("hovered tile background grows, at most 4 px a side", grow.RenderTransform is ScaleTransform { ScaleX: > 1.01 } big && (big.ScaleX - 1) * tile.ActualWidth <= 8.01);
        double lift = icon.RenderTransform is TranslateTransform up ? up.Y : 0, zoom = VisualTreeHelper.GetDpi(window).DpiScaleY;
        var shadow = (System.Windows.Media.Effects.DropShadowEffect)icon.Effect;
        Check($"the icon lifts by whole pixels with a deeper shadow, without being scaled ({lift:0.00})",
            lift < 0 && Math.Abs(lift * zoom - Math.Round(lift * zoom)) < 0.001 && shadow.ShadowDepth == 4
            && ((MatrixTransform)icon.TransformToAncestor(window)).Matrix is { M11: 1, M22: 1 });
        // Chữ phóng cùng ô thì bị kéo giãn như ảnh khi có bóng hoặc viền, nên nhòe
        Check($"the name keeps its size and place, so it stays sharp ({NameOnScreen()})", NameOnScreen() == before && NameOnScreen().M11 == 1);
        Mouse(System.Windows.Input.Mouse.MouseLeaveEvent);
        Pump(250);
        Check("tile shrinks back and the icon comes down", grow.RenderTransform is ScaleTransform { ScaleX: 1, ScaleY: 1 } && icon.RenderTransform is TranslateTransform { Y: 0 }
            && icon.Effect is System.Windows.Media.Effects.DropShadowEffect { ShadowDepth: 2 });

        Button old = Descendants(root).OfType<Button>().First(b => b.DataContext is TabItemView { Id: "dev" });
        state.NotifyChanged();
        window.UpdateLayout();
        old.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Check("click on a tab that was just rebuilt is harmless", window.IsOpen);

        window.Dismiss();
        Check("closing counts as closed but is still on screen", !window.IsOpen && window.IsVisible && !root.IsHitTestVisible && window.WasJustHidden);
        Pump(60);
        window.Toggle();
        Check("reopened while closing", window.IsOpen && root.IsHitTestVisible);
        Pump(500);
        Check("and it stays open", window.IsOpen && slide.Y == 0 && root.Opacity == 1);
        window.Dismiss();
        Pump(500);
        Check("closed for real, ready for the next open", !window.IsVisible && slide.Y == 0 && root.Opacity == 1 && root.IsHitTestVisible);

        window.Hide();
        var warmed = new LauncherWindow(state);
        warmed.Warm();
        Check("warming up leaves the launcher hidden, ready and not just closed", !warmed.IsVisible && !warmed.IsActive && !warmed.IsOpen && !warmed.WasJustHidden
            && warmed.ShowActivated && warmed.Opacity == 1 && ((LauncherView)warmed.DataContext).Tools.Count > 0);
        warmed.ShowNearTray();
        _ = DwmGetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(warmed).Handle, 14, out int cloaked, sizeof(int));
        Check("the launcher is no longer covered once it has opened", warmed.IsVisible && cloaked == 0);
        warmed.Close();

        var backdrop = (Image)window.FindName("BackdropImage");
        window.ShowNearTray();
        Check("no backdrop when acrylic is off", backdrop.Source is null);
        state.SetEffects(true, true);
        Check("backdrop appears when switched on while open", backdrop.Source is { Height: <= 130 });
        Pump(500);
        System.Drawing.Rectangle area = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
        Point corner = backdrop.PointToScreen(new Point(backdrop.ActualWidth, backdrop.ActualHeight));
        Check("backdrop lines up with the screen", Math.Abs(corner.X - area.Right) < 2 && Math.Abs(corner.Y - area.Bottom) < 2);
        // Cửa sổ màu phủ phía sau launcher: nền phải đổi theo khi nó hiện, đổi màu, và biến mất
        window.Topmost = true;
        Color Behind()
        {
            var image = (System.Windows.Media.Imaging.BitmapSource)backdrop.Source!;
            var pixel = new byte[4];
            image.CopyPixels(new Int32Rect(image.PixelWidth - 25, image.PixelHeight - 25, 1, 1), pixel, 4, 0);
            return Color.FromRgb(pixel[2], pixel[1], pixel[0]);
        }
        var cover = new Window { WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false, Topmost = true, Background = Brushes.Red };
        double dpi = VisualTreeHelper.GetDpi(window).DpiScaleX;
        (cover.Width, cover.Height) = (700, 600);
        (cover.Left, cover.Top) = (area.Right / dpi - 700, area.Bottom / dpi - 600);
        cover.Show();
        window.Topmost = false;
        window.Topmost = true;
        Pump(600);
        Color seen = Behind();
        Check($"backdrop follows a window shown behind ({seen})", seen.R > 200 && seen.G < 60 && seen.B < 60);
        cover.Background = Brushes.Blue;
        Pump(1700);
        seen = Behind();
        Check($"backdrop follows content that changes in place ({seen})", seen.B > 200 && seen.R < 60);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 10; i++) Backdrop.Capture(area, new System.Windows.Interop.WindowInteropHelper(window).Handle);
        Console.WriteLine($"INFO capture {clock.ElapsedMilliseconds / 10.0:0} ms, screen {area.Width}x{area.Height}");
        clock.Restart();
        for (int i = 0; i < 100; i++) Backdrop.WindowLayout(IntPtr.Zero);
        Console.WriteLine($"INFO window layout {clock.Elapsed.TotalMilliseconds / 100:0.00} ms");
        // Phía sau không đổi thì không thay ảnh, để launcher không phải vẽ lại mỗi giây
        Pump(1500);
        object still = backdrop.Source!;
        var load = new List<string>();
        for (int i = 0; i < 4; i++)
        {
            TimeSpan cpu = System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime;
            Pump(1000);
            load.Add($"{(System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds / 10:0}");
        }
        Console.WriteLine($"INFO cpu each second, % of one core: {string.Join(" ", load)}; same image: {ReferenceEquals(still, backdrop.Source)}");
        BitmapSource shot = Backdrop.Capture(area, IntPtr.Zero)!;
        Check("same pixels are recognised", Backdrop.SamePixels(shot, shot.Clone()) && !Backdrop.SamePixels(shot, null)
            && !Backdrop.SamePixels(shot, new TransformedBitmap(shot, new ScaleTransform(-1, 1))));
        // Nền trong: chữ tự đổi trắng hoặc đen theo cửa sổ phía sau, cả khi tắt nền mờ
        Appearance normal = state.Look;
        Color TextNow() => ((LauncherView)window.DataContext).TextBrush is SolidColorBrush { Color: var c } ? c : default;
        state.SetLook(normal with { BackgroundOpacity = 0.2 });
        foreach (bool blurred in new[] { true, false })
        {
            state.SetEffects(true, blurred);
            foreach ((Brush brush, Color text, string name) in new[] { (Brushes.White, ColorMath.Dark, "white"), (Brushes.Black, Colors.White, "black") })
            {
                cover.Background = brush;
                Pump(1900);
                Check($"text colour follows a {name} window behind, acrylic {blurred} ({TextNow()})", TextNow() == text && state.ShownText is { Score: >= TextLook.Readable });
            }
            Check($"image is only shown with acrylic {blurred}", backdrop.Source is not null == blurred);
        }
        object view = window.DataContext;
        cover.Background = Brushes.White;
        Pump(1900);
        Check("changing the text colour does not rebuild the tiles", ReferenceEquals(view, window.DataContext) && TextNow() == ColorMath.Dark);
        state.SetLook(normal);
        state.SetEffects(true, true);
        cover.Close();
        Pump(500);
        seen = Behind();
        Check($"backdrop follows when the window behind closes ({seen})", !(seen.B > 200 && seen.R < 60 && seen.G < 60));
        window.Topmost = false;
        state.SetEffects(true, false);
        Pump(300);
        Check("backdrop goes away when switched off", backdrop.Source is null);
        settings.Acrylic = true;
        window.Hide();
        window.ShowNearTray();
        Check("backdrop is there from the start", backdrop.Source is not null);
        window.Hide();
        Check("backdrop is released when hidden", backdrop.Source is null);
        settings.Acrylic = false;

        settings.Animations = false;
        window.ShowNearTray();
        frames = Frames(200, () => root.Opacity);
        Check("no animation when turned off: open", frames.All(o => o == 1));
        window.Dismiss();
        Check("no animation when turned off: close", !window.IsVisible);
    }
}