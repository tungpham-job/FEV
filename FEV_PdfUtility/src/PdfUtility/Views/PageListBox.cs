using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Fev.PdfUtility.Views;

/// <summary>
/// Danh sách trang kéo thả được, cho cả bố cục Lưới (nhiều hàng) và Dải (một cột).
/// Kéo các trang đang chọn để đổi thứ tự; kéo file PDF từ Explorer vào để chèn.
/// Vạch vàng cho biết chỗ sẽ thả. Báo vị trí bằng "khe": 0 là trước trang đầu, số trang là sau trang cuối.
/// </summary>
public sealed class PageListBox : ListBox
{
    private const string PagesFormat = "FevPdfUtility.Pages";
    private const double ScrollEdge = 36;
    private Point? _press;
    private ListBoxItem? _pressed;
    private bool _keepSelection;
    private DropLine? _line;
    private (int First, int Last) _visible = (0, -1);

    /// <summary>Các ô đang thấy đã đổi (cuộn, đổi cỡ, thêm trang): số thứ tự ô đầu và ô cuối, từ 0.</summary>
    public event Action<int, int>? VisibleChanged;

    public PageListBox()
    {
        AllowDrop = true;
        SelectionMode = SelectionMode.Extended;
    }

    /// <summary>Các trang đang chọn được thả vào khe này.</summary>
    public event Action<int>? MoveRequested;

    /// <summary>File được thả vào khe này.</summary>
    public event Action<string[], int>? FilesDropped;

    /// <summary>Bố cục Dải: các trang xếp một cột, vạch thả nằm ngang.</summary>
    public bool Vertical { get; set; }

    /// <summary>Thay cả lựa chọn trong một lần, chỉ báo SelectionChanged một lần dù chọn nhiều trang.</summary>
    public void SelectOnly(IEnumerable<object> items) => SetSelectedItems(items);

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        _press = null;
        _keepSelection = false;
        if (Up<ListBoxItem>(e.OriginalSource) is { } item && Up<ButtonBase>(e.OriginalSource) is null)
        {
            _press = e.GetPosition(this);
            _pressed = item;
            // Bấm vào một trang trong nhóm đang chọn: giữ nguyên nhóm để kéo được cả nhóm
            if (item.IsSelected && SelectedItems.Count > 1 && Keyboard.Modifiers == ModifierKeys.None)
            {
                _keepSelection = true;
                item.Focus();
                e.Handled = true;
            }
        }
        base.OnPreviewMouseLeftButtonDown(e);
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonUp(e);
        // Bấm rồi thả mà không kéo: chỉ chọn trang đó
        if (_keepSelection && _pressed is { } item)
        {
            SelectedItems.Clear();
            item.IsSelected = true;
        }
        _keepSelection = false;
        _press = null;
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        if (_press is not { } press || _pressed is null) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _press = null;
            return;
        }
        var moved = e.GetPosition(this) - press;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        _press = null;
        _keepSelection = false;
        if (!_pressed.IsSelected)
        {
            SelectedItems.Clear();
            _pressed.IsSelected = true;
        }
        var dragged = SelectedItems.Cast<object>().Select(i => ItemContainerGenerator.ContainerFromItem(i)).OfType<UIElement>().ToList();
        foreach (var container in dragged) container.Opacity = 0.35;
        try
        {
            DragDrop.DoDragDrop(this, new DataObject(PagesFormat, true), DragDropEffects.Move);
        }
        finally
        {
            foreach (var container in dragged) container.Opacity = 1;
            HideLine();
        }
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        e.Handled = true;
        var pages = e.Data.GetDataPresent(PagesFormat);
        if (!pages && !e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.None;
            return;
        }
        e.Effects = pages ? DragDropEffects.Move : DragDropEffects.Copy;
        // Chưa có trang nào thì không có chỗ chèn để chỉ
        if (Items.Count == 0)
        {
            HideLine();
            return;
        }
        var at = e.GetPosition(this);
        if (ScrollHost() is { } scroll)
        {
            if (at.Y < ScrollEdge) scroll.LineUp();
            else if (at.Y > ActualHeight - ScrollEdge) scroll.LineDown();
        }
        ShowLine(SlotAt(at));
    }

    protected override void OnDragLeave(DragEventArgs e)
    {
        base.OnDragLeave(e);
        var at = e.GetPosition(this);
        if (at.X < 0 || at.Y < 0 || at.X >= ActualWidth || at.Y >= ActualHeight) HideLine();
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        e.Handled = true;
        HideLine();
        var slot = SlotAt(e.GetPosition(this));
        if (e.Data.GetDataPresent(PagesFormat)) MoveRequested?.Invoke(slot);
        else if (e.Data.GetData(DataFormats.FileDrop) is string[] files) FilesDropped?.Invoke(files, slot);
    }

    /// <summary>
    /// Khe theo vị trí chuột. Dải: theo nửa trên / dưới của trang. Lưới: trong cùng hàng thì theo nửa trái / phải,
    /// ở khoảng giữa hai hàng thì là trước trang đầu hàng dưới.
    /// </summary>
    private int SlotAt(Point at)
    {
        // Chỉ các ô đang dựng mới có vị trí; luôn có dư một hàng dưới vùng đang thấy nên không hụt khe ở cuối khung
        if (Tiles() is not { } tiles) return Items.Count;
        var (first, last) = tiles.Realized;
        for (var i = first; i <= last; i++)
        {
            if (Bounds(i) is not { } r) continue;
            if (Vertical)
            {
                if (at.Y < r.Top + r.Height / 2) return i;
            }
            else if (at.Y < r.Top || (at.Y < r.Bottom && at.X < r.Left + r.Width / 2)) return i;
        }
        return Math.Min(Items.Count, last + 1);
    }

    /// <summary>Cuộn để trang <paramref name="index"/> nằm giữa khung (trang cao hơn khung thì thấy từ mép trên).</summary>
    public void CenterOn(int index) => Tiles()?.CenterOn(index);

    private TilePanel? Tiles() =>
        ScrollHost()?.Content is ItemsPresenter host && VisualTreeHelper.GetChildrenCount(host) > 0 ? VisualTreeHelper.GetChild(host, 0) as TilePanel : null;

    /// <summary>TilePanel gọi khi đang đo; báo ra ngoài sau khi bố cục xong, vì người nhận có thể đổi ảnh của các ô.</summary>
    internal void ReportVisible(int first, int last)
    {
        if (_visible == (first, last)) return;
        _visible = (first, last);
        Dispatcher.BeginInvoke(() =>
        {
            if (_visible == (first, last)) VisibleChanged?.Invoke(first, last);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private Rect? Bounds(int index)
    {
        if (ItemContainerGenerator.ContainerFromIndex(index) is not FrameworkElement item || !item.IsVisible) return null;
        var margin = item.Margin;
        var topLeft = item.TranslatePoint(new Point(-margin.Left, -margin.Top), this);
        return new Rect(topLeft, new Size(item.ActualWidth + margin.Left + margin.Right, item.ActualHeight + margin.Top + margin.Bottom));
    }

    private void ShowLine(int slot)
    {
        Rect line;
        if (Bounds(slot) is { } next)
            line = Vertical ? new Rect(next.Left + 8, next.Top - 2, next.Width - 16, 4) : new Rect(next.Left - 2, next.Top + 6, 4, next.Height - 12);
        else if (Bounds(slot - 1) is { } previous)
            line = Vertical ? new Rect(previous.Left + 8, previous.Bottom - 2, previous.Width - 16, 4) : new Rect(previous.Right - 2, previous.Top + 6, 4, previous.Height - 12);
        else line = new Rect(8, 8, Vertical ? Math.Max(0, ActualWidth - 16) : 4, Vertical ? 4 : 100);

        if (_line is null)
        {
            if (AdornerLayer.GetAdornerLayer(this) is not { } layer) return;
            _line = new DropLine(this, (Brush)FindResource("Drop"));
            layer.Add(_line);
        }
        _line.Area = line;
    }

    /// <summary>
    /// Ẩn vạch thả. Cửa sổ gọi khi chuột kéo sang phần khác (vd: ô gợi ý "Kéo thả file PDF vào đây" nằm đè lên danh sách)
    /// hoặc khi thả ở ngoài danh sách, vì lúc đó danh sách không nhận được sự kiện rời / thả.
    /// </summary>
    public void HideDropLine() => HideLine();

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

    private sealed class DropLine : Adorner
    {
        private readonly Brush _brush;
        private Rect _area;

        public DropLine(UIElement owner, Brush brush) : base(owner)
        {
            _brush = brush;
            IsHitTestVisible = false;
        }

        public Rect Area
        {
            get => _area;
            set { _area = value; InvalidateVisual(); }
        }

        protected override void OnRender(DrawingContext drawing) => drawing.DrawRoundedRectangle(_brush, null, _area, 2, 2);
    }
}
