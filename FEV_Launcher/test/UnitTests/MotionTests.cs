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

        window.ShowNearTray();
        Check("the launcher background is solid", ((LauncherView)window.DataContext).PanelBrush is SolidColorBrush { Color.A: 255 });
        window.Hide();

        settings.Animations = false;
        window.ShowNearTray();
        frames = Frames(200, () => root.Opacity);
        Check("no animation when turned off: open", frames.All(o => o == 1));
        window.Dismiss();
        Check("no animation when turned off: close", !window.IsVisible);
    }
}