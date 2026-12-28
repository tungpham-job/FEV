using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Fev.BugReport.Views;

/// <summary>
/// Danh sách đổi thứ tự được bằng kéo thả: một vạch xanh cho biết mục sẽ rơi vào đâu, Esc khi đang kéo là thôi.
/// Chỉ nhận mục kéo từ chính danh sách này. Thả xong báo <see cref="Reordered"/> với vị trí mới trong danh sách đang hiện.
/// </summary>
public class ReorderListBox : ListBox
{
    public static readonly DependencyProperty CanReorderProperty =
        DependencyProperty.Register(nameof(CanReorder), typeof(bool), typeof(ReorderListBox), new PropertyMetadata(false));

    private const double ScrollEdge = 28;
    private Point? _press;
    private object? _pressed;
    private object? _dragging;
    private InsertLine? _line;

    public ReorderListBox() => AllowDrop = true;

    /// <summary>Mục vừa thả và vị trí mới của nó trong danh sách đang hiện.</summary>
    public event Action<object, int>? Reordered;

    public bool CanReorder { get => (bool)GetValue(CanReorderProperty); set => SetValue(CanReorderProperty, value); }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        _press = null;
        // Ô đánh dấu và các nút trong mục giữ nguyên việc bấm của chúng
        if (Up<ButtonBase>(e.OriginalSource) is not null) return;
        if (Up<ListBoxItem>(e.OriginalSource)?.DataContext is not { } item) return;
        _press = e.GetPosition(this);
        _pressed = item;
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        if (_press is not { } press || _pressed is not { } item || !CanReorder) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _press = null;
            return;
        }
        var moved = e.GetPosition(this) - press;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        _press = null;
        _dragging = item;
        var container = ItemContainerGenerator.ContainerFromItem(item) as UIElement;
        if (container is not null) container.Opacity = 0.4;
        try
        {
            DragDrop.DoDragDrop(this, new DataObject(typeof(ReorderListBox), item), DragDropEffects.Move);
        }
        finally
        {
            if (container is not null) container.Opacity = 1;
            _dragging = null;
            HideLine();
        }
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        e.Handled = true;
        if (_dragging is null)
        {
            e.Effects = DragDropEffects.None;
            return;
        }
        e.Effects = DragDropEffects.Move;
        var y = e.GetPosition(this).Y;
        if (ScrollHost() is { } scroll)
        {
            if (y < ScrollEdge) scroll.LineUp();
            else if (y > ActualHeight - ScrollEdge) scroll.LineDown();
        }
        ShowLine(SlotAt(y));
    }

    protected override void OnDragLeave(DragEventArgs e)
    {
        base.OnDragLeave(e);
        // Đi qua các phần tử con cũng sinh DragLeave, chỉ ẩn vạch khi chuột ra hẳn khỏi danh sách
        var at = e.GetPosition(this);
        if (at.X < 0 || at.Y < 0 || at.X >= ActualWidth || at.Y >= ActualHeight) HideLine();
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        e.Handled = true;
        if (_dragging is not { } item) return;
        var slot = SlotAt(e.GetPosition(this).Y);
        var from = Items.IndexOf(item);
        Reordered?.Invoke(item, slot > from ? slot - 1 : slot);
        Dispatcher.BeginInvoke(() => (ItemContainerGenerator.ContainerFromItem(item) as ListBoxItem)?.Focus(), DispatcherPriority.Input);
    }

    /// <summary>Vị trí chèn theo toạ độ dọc: 0 là trước mục đầu, số mục là sau mục cuối.</summary>
    private int SlotAt(double y)
    {
        var last = -1;
        for (var i = 0; i < Items.Count; i++)
        {
            if (ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement item || !item.IsVisible) continue;
            if (y < item.TranslatePoint(new Point(), this).Y + item.ActualHeight / 2) return i;
            last = i;
        }
        return last + 1;
    }

    /// <summary>Đặt vạch ở giữa khoảng trống giữa hai mục, nên hợp với mọi khoảng cách giữa các mục.</summary>
    private void ShowLine(int slot)
    {
        var next = ItemContainerGenerator.ContainerFromIndex(slot) as FrameworkElement;
        var previous = ItemContainerGenerator.ContainerFromIndex(slot - 1) as FrameworkElement;
        double? top = next is { IsVisible: true } ? next.TranslatePoint(new Point(), this).Y : null;
        double? bottom = previous is { IsVisible: true } ? previous.TranslatePoint(new Point(0, previous.ActualHeight), this).Y : null;
        var y = (top, bottom) switch
        {
            ({ } t, { } b) => (t + b) / 2 - 2,
            ({ } t, null) => t - 6,
            (null, { } b) => b + 2,
            _ => 0,
        };

        if (_line is null)
        {
            if (AdornerLayer.GetAdornerLayer(this) is not { } layer) return;
            _line = new InsertLine(this, (Brush)FindResource("Accent"));
            layer.Add(_line);
        }
        _line.Y = Math.Clamp(y, 0, Math.Max(0, ActualHeight - 4));
    }

    private void HideLine()
    {
        if (_line is null) return;
        AdornerLayer.GetAdornerLayer(this)?.Remove(_line);
        _line = null;
    }

    private ScrollViewer? ScrollHost()
    {
        DependencyObject at = this;
        while (VisualTreeHelper.GetChildrenCount(at) > 0)
        {
            at = VisualTreeHelper.GetChild(at, 0);
            if (at is ScrollViewer scroll) return scroll;
        }
        return null;
    }

    private T? Up<T>(object source) where T : DependencyObject
    {
        var at = source as DependencyObject;
        while (at is not null && at != this)
        {
            if (at is T hit) return hit;
            at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at);
        }
        return null;
    }

    /// <summary>Vạch xanh đậm nằm giữa hai mục, chỗ mục đang kéo sẽ rơi vào.</summary>
    private sealed class InsertLine : Adorner
    {
        private readonly Brush _brush;
        private double _y;

        public InsertLine(UIElement owner, Brush brush) : base(owner)
        {
            _brush = brush;
            IsHitTestVisible = false;
        }

        public double Y
        {
            get => _y;
            set { _y = value; InvalidateVisual(); }
        }

        protected override void OnRender(DrawingContext drawing) =>
            drawing.DrawRoundedRectangle(_brush, null, new Rect(2, Y, Math.Max(0, AdornedElement.RenderSize.Width - 4), 4), 2, 2);
    }
}