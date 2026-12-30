using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Fev.PdfUtility.Views;

/// <summary>
/// Xếp các ô trang thành lưới (chế độ Lưới) hoặc một cột (chế độ Dải) và chỉ dựng các ô đang thấy, cộng một hàng trên và dưới.
/// WrapPanel của WPF dựng mọi ô nên file vài trăm trang mở rất lâu. Mọi ô phải cùng kích thước: nhờ vậy tính được
/// vị trí của ô chưa dựng.
/// </summary>
public sealed class TilePanel : VirtualizingPanel, IScrollInfo
{
    private const double LineStep = 16;
    private const double WheelStep = 48;

    private Size _cell;
    private Size _viewport;
    private int _columns = 1;
    private double _offset;
    /// <summary>Ô cần cuộn tới. Để tới lúc đo mới tính, vì ngay sau khi chèn trang thì cỡ ô và số cột có thể còn đổi.</summary>
    private int? _bring;

    /// <summary>Chế độ Dải: một cột, ô rộng hết cột.</summary>
    public bool OneColumn { get; set; }

    /// <summary>Khoảng trống quanh các ô, cuộn cùng nội dung.</summary>
    public Thickness Inset { get; set; }

    /// <summary>Khoảng các ô đang được dựng (gồm hàng dự phòng); Last nhỏ hơn First khi chưa có trang.</summary>
    public (int First, int Last) Realized { get; private set; } = (0, -1);

    private int Count => ItemsControl.GetItemsOwner(this)?.Items.Count ?? 0;
    private double Extent => Inset.Top + Inset.Bottom + (Count + _columns - 1) / _columns * _cell.Height;
    private double MaxOffset => Math.Max(0, Extent - _viewport.Height);

    // ---------- đo và dựng ô ----------

    protected override Size MeasureOverride(Size available)
    {
        // Phải chạm InternalChildren trước thì ItemContainerGenerator mới sẵn sàng
        _ = InternalChildren;
        var count = Count;
        _viewport = new Size(double.IsInfinity(available.Width) ? 0 : available.Width, double.IsInfinity(available.Height) ? 1000 : available.Height);
        (int First, int Last) visible = (0, -1);
        if (count == 0)
        {
            _offset = 0;
            _bring = null;
            Realized = (0, -1);
        }
        else
        {
            // Cỡ ô chỉ biết sau khi đo ô thật, nên có thể phải tính lại vài lượt (lần đầu mở, đổi cỡ trang thu nhỏ)
            for (var pass = 0; pass < 4; pass++)
            {
                Fit(_cell);
                if (_bring is { } index) _offset = OffsetToShow(Math.Min(index, count - 1));
                _offset = Math.Clamp(_offset, 0, MaxOffset);
                visible = RowsAt(_offset, _offset + _viewport.Height, count);
                Realized = (Math.Max(0, visible.First - _columns), Math.Min(count - 1, visible.Last + _columns));
                var cell = Realize(Realized.First, Realized.Last);
                if (cell == _cell) break;
                Fit(cell);
            }
            _bring = null;
        }
        RemoveOthers();
        ScrollOwner?.InvalidateScrollInfo();
        (ItemsControl.GetItemsOwner(this) as PageListBox)?.ReportVisible(visible.First, visible.Last);
        return new Size(_viewport.Width, double.IsInfinity(available.Height) ? Extent : _viewport.Height);
    }

    /// <summary>Nhận cỡ ô mới và tính lại số cột; giữ hàng đang ở trên cùng để không bị nhảy tới trang khác.</summary>
    private void Fit(Size cell)
    {
        var columns = OneColumn || cell.Width <= 0 ? 1 : Math.Max(1, (int)((_viewport.Width - Inset.Left - Inset.Right) / cell.Width));
        if (cell == _cell && columns == _columns) return;
        if (_cell.Height > 0 && _offset > 0)
        {
            var row = Math.Max(0, (int)((_offset - Inset.Top) / _cell.Height));
            var inside = (_offset - Inset.Top - row * _cell.Height) / _cell.Height;
            _offset = Inset.Top + (row * _columns / columns + inside) * cell.Height;
        }
        _cell = cell;
        _columns = columns;
    }

    private (int First, int Last) RowsAt(double top, double bottom, int count)
    {
        if (_cell.Height <= 0) return (0, 0);
        var first = Math.Max(0, (int)((top - Inset.Top) / _cell.Height));
        var last = Math.Max(first, (int)Math.Ceiling((bottom - Inset.Top) / _cell.Height) - 1);
        return (Math.Min(count - 1, first * _columns), Math.Min(count - 1, (last + 1) * _columns - 1));
    }

    /// <summary>Dựng và đo các ô từ <paramref name="first"/> tới <paramref name="last"/>, trả về cỡ ô.</summary>
    private Size Realize(int first, int last)
    {
        var room = Room();
        var sizes = new List<Size>();
        var generator = ItemContainerGenerator;
        var start = generator.GeneratorPositionFromIndex(first);
        var at = start.Offset == 0 ? start.Index : start.Index + 1;
        using (generator.StartAt(start, GeneratorDirection.Forward, allowStartAtRealizedItem: true))
        {
            for (var i = first; i <= last; i++, at++)
            {
                if (generator.GenerateNext(out var isNew) is not UIElement child) break;
                if (isNew)
                {
                    if (at >= InternalChildren.Count) AddInternalChild(child);
                    else InsertInternalChild(at, child);
                    generator.PrepareItemContainer(child);
                }
                child.Measure(room);
                sizes.Add(child.DesiredSize);
            }
        }
        // Ô vừa dựng chưa nhận được cỡ trang thu nhỏ (WPF gán sau lần đo đầu) nên đo ra to bằng cả trang giấy. Tính cả ô đó thì
        // cỡ ô nhảy qua lại giữa hai số và lưới có thể dừng lúc mới dựng 2 ô. Bỏ qua nó: nhận được cỡ rồi thì ô tự báo đo lại.
        return new Size(OneColumn ? room.Width : Common(sizes.Select(s => s.Width)), Common(sizes.Select(s => s.Height)));
    }

    /// <summary>Số lớn nhất trong các số gần bằng nhau, không tính những số lớn hẳn.</summary>
    private static double Common(IEnumerable<double> values)
    {
        var list = values.ToList();
        if (list.Count == 0) return 0;
        var limit = list.Min() * 1.25;
        return list.Where(v => v <= limit).Max();
    }

    private Size Room() => new(OneColumn ? Math.Max(0, _viewport.Width - Inset.Left - Inset.Right) : double.PositiveInfinity, double.PositiveInfinity);

    /// <summary>Bỏ các ô ngoài vùng. Giữ ô đang có con trỏ bàn phím, không thì phím mũi tên mất tác dụng sau khi cuộn.</summary>
    private void RemoveOthers()
    {
        for (var i = InternalChildren.Count - 1; i >= 0; i--)
        {
            var position = new GeneratorPosition(i, 0);
            var index = ItemContainerGenerator.IndexFromGeneratorPosition(position);
            if (index >= Realized.First && index <= Realized.Last) continue;
            var child = InternalChildren[i];
            if (index >= 0 && child.IsKeyboardFocusWithin)
            {
                child.Measure(Room());
                continue;
            }
            ItemContainerGenerator.Remove(position, 1);
            RemoveInternalChildRange(i, 1);
        }
    }

    protected override Size ArrangeOverride(Size final)
    {
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var index = ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0));
            if (index < 0) continue;
            InternalChildren[i].Arrange(new Rect(
                Inset.Left + index % _columns * _cell.Width, Inset.Top + index / _columns * _cell.Height - _offset, _cell.Width, _cell.Height));
        }
        return final;
    }

    protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
    {
        // Reset thì lớp cha đã xoá hết ô
        var position = args.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Move ? args.OldPosition : args.Position;
        if (args.Action is System.Collections.Specialized.NotifyCollectionChangedAction.Remove
                or System.Collections.Specialized.NotifyCollectionChangedAction.Replace
                or System.Collections.Specialized.NotifyCollectionChangedAction.Move && args.ItemUICount > 0)
            RemoveInternalChildRange(position.Index, args.ItemUICount);
        InvalidateMeasure();
    }

    // ---------- cuộn ----------

    private double OffsetToShow(int index)
    {
        var top = Inset.Top + index / _columns * _cell.Height;
        // Ô cao hơn khung thì ưu tiên thấy phần trên
        if (top < _offset || _cell.Height > _viewport.Height) return index < _columns ? 0 : top;
        var bottom = top + _cell.Height - _viewport.Height;
        return bottom > _offset ? bottom : _offset;
    }

    /// <summary>Đặt ô <paramref name="index"/> vào giữa khung; ô cao hơn khung thì đặt mép trên ô ở đầu khung.</summary>
    public void CenterOn(int index)
    {
        if (index < 0 || index >= Count || _cell.Height <= 0) return;
        var top = Inset.Top + index / _columns * _cell.Height;
        SetVerticalOffset(index < _columns && _cell.Height > _viewport.Height ? 0 : top - Math.Max(0, (_viewport.Height - _cell.Height) / 2));
    }

    protected override void BringIndexIntoView(int index)
    {
        _bring = index;
        InvalidateMeasure();
    }

    public Rect MakeVisible(Visual visual, Rect rectangle)
    {
        DependencyObject? at = visual;
        while (at is not null && VisualTreeHelper.GetParent(at) != this) at = VisualTreeHelper.GetParent(at);
        var child = at is UIElement element ? InternalChildren.IndexOf(element) : -1;
        if (child < 0) return Rect.Empty;
        var index = ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(child, 0));
        if (index >= 0) BringIndexIntoView(index);
        return rectangle;
    }

    public void SetVerticalOffset(double offset)
    {
        offset = double.IsNaN(offset) ? 0 : Math.Clamp(offset, 0, MaxOffset);
        _bring = null;
        if (offset == _offset) return;
        _offset = offset;
        InvalidateMeasure();
        ScrollOwner?.InvalidateScrollInfo();
    }

    public void SetHorizontalOffset(double offset) { }

    public ScrollViewer? ScrollOwner { get; set; }
    public bool CanHorizontallyScroll { get; set; }
    public bool CanVerticallyScroll { get; set; }
    public double ExtentWidth => _viewport.Width;
    public double ExtentHeight => Extent;
    public double ViewportWidth => _viewport.Width;
    public double ViewportHeight => _viewport.Height;
    public double HorizontalOffset => 0;
    public double VerticalOffset => _offset;

    public void LineUp() => SetVerticalOffset(_offset - LineStep);
    public void LineDown() => SetVerticalOffset(_offset + LineStep);
    public void PageUp() => SetVerticalOffset(_offset - _viewport.Height);
    public void PageDown() => SetVerticalOffset(_offset + _viewport.Height);
    public void MouseWheelUp() => SetVerticalOffset(_offset - WheelStep);
    public void MouseWheelDown() => SetVerticalOffset(_offset + WheelStep);
    public void LineLeft() { }
    public void LineRight() { }
    public void PageLeft() { }
    public void PageRight() { }
    public void MouseWheelLeft() { }
    public void MouseWheelRight() { }
}
