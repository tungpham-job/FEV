using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FuruToolLauncher.UI;

/// <summary>Dòng kéo thả được.</summary>
public interface IDragRow
{
    string Id { get; }
    bool CanMove { get; }
}

/// <summary>Kéo thả để đổi thứ tự các dòng tool, tab và nhóm. Mẫu dòng phải có phần tử gốc là Border tên "Row".</summary>
internal static class RowDrag
{
    private const string Format = "FuruToolRow";
    /// <summary>Kéo đến gần mép vùng cuộn chừng này thì danh sách tự cuộn.</summary>
    private const double ScrollEdge = 30, ScrollStep = 12;

    /// <param name="move">Đưa dòng thứ nhất đến chỗ của dòng thứ hai.</param>
    public static void Attach(ItemsControl list, Action<string, string> move)
    {
        IDragRow? pressed = null;
        Point start = default;
        Border? marked = null;
        list.AllowDrop = true;

        void Unmark()
        {
            if (marked is null) return;
            // Bỏ giá trị riêng thì Border trở về như trong mẫu dòng
            marked.ClearValue(Border.BorderBrushProperty);
            marked.ClearValue(Border.BorderThicknessProperty);
            marked.ClearValue(FrameworkElement.MarginProperty);
            marked = null;
        }

        list.PreviewMouseLeftButtonDown += (_, e) =>
        {
            // Bấm vào nút Sửa, Xóa thì không phải bắt đầu kéo
            pressed = Find<System.Windows.Controls.Primitives.ButtonBase>(e.OriginalSource) is null ? RowAt(list, e.OriginalSource)?.Row : null;
            start = e.GetPosition(list);
        };
        list.PreviewMouseMove += (_, e) =>
        {
            if (pressed is not { } row || e.LeftButton != MouseButtonState.Pressed || !row.CanMove) return;
            if (Math.Abs(e.GetPosition(list).Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            pressed = null;
            // Bấm vào một tab thì danh sách được dựng lại, nên tìm theo Id chứ không theo dòng lúc bấm
            var container = list.ItemContainerGenerator.ContainerFromIndex(IndexOf(list, row.Id)) as UIElement;
            if (container is not null) container.Opacity = 0.4;
            DragDrop.DoDragDrop(list, new DataObject(Format, row.Id), DragDropEffects.Move);
            if (container is not null) container.Opacity = 1;
            Unmark();
        };
        list.DragOver += (_, e) =>
        {
            e.Handled = true;
            e.Effects = DragDropEffects.None;
            Unmark();
            Scroll(list, e);
            // Dòng của danh sách khác, hoặc dòng không đổi chỗ được, thì không thả vào
            if (e.Data.GetData(Format) is not string id || IndexOf(list, id) < 0) return;
            if (RowAt(list, e.OriginalSource) is not { } target || target.Row.Id == id || !target.Row.CanMove) return;
            e.Effects = DragDropEffects.Move;
            // Kéo xuống thì dòng đang kéo nằm sau dòng đích, kéo lên thì nằm trước
            bool down = IndexOf(list, id) < IndexOf(list, target.Row.Id);
            marked = target.Border;
            marked.SetResourceReference(Border.BorderBrushProperty, "AccentInk");
            marked.BorderThickness = down ? new Thickness(0, 0, 0, 2) : new Thickness(0, 2, 0, list is ListBox ? 0 : 1);
            // Dòng tab không có sẵn đường kẻ: lấn vào lề của dòng để danh sách không xô lệch
            if (list is ListBox) marked.Margin = down ? new Thickness(0, 0, 0, -2) : new Thickness(0, -2, 0, 0);
        };
        list.DragLeave += (_, _) => Unmark();
        list.Drop += (_, e) =>
        {
            e.Handled = true;
            Unmark();
            if (e.Data.GetData(Format) is string id && IndexOf(list, id) >= 0 && RowAt(list, e.OriginalSource) is { } target && target.Row.Id != id && target.Row.CanMove) move(id, target.Row.Id);
        };
    }

    private static int IndexOf(ItemsControl list, string id) => list.Items.Cast<IDragRow>().ToList().FindIndex(r => r.Id == id);

    /// <summary>Tìm theo cả vùng của dòng, vì dòng tab có lề quanh Border "Row".</summary>
    private static (IDragRow Row, Border Border)? RowAt(ItemsControl list, object source)
    {
        for (var d = source as DependencyObject; d is not null && d != list; d = Parent(d))
            if (ItemsControl.ItemsControlFromItemContainer(d) == list)
                return list.ItemContainerGenerator.ItemFromContainer(d) is IDragRow row && Inside<Border>(d, b => b.Name == "Row") is { } border ? (row, border) : null;
        return null;
    }

    private static T? Inside<T>(DependencyObject root, Func<T, bool> match) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T found && match(found)) return found;
            if (Inside(child, match) is { } deeper) return deeper;
        }
        return null;
    }

    private static T? Find<T>(object source) where T : DependencyObject
    {
        for (var d = source as DependencyObject; d is not null; d = Parent(d))
            if (d is T found) return found;
        return null;
    }

    // Chữ trong TextBlock không phải là Visual nên phải đi theo cây logic
    private static DependencyObject? Parent(DependencyObject d) => d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);

    private static void Scroll(ItemsControl list, DragEventArgs e)
    {
        // Danh sách tab tự cuộn bên trong; danh sách tool nằm trong vùng cuộn của trang
        if ((list is ListBox ? Inside<ScrollViewer>(list, _ => true) : Find<ScrollViewer>(list)) is not { } viewer) return;
        double y = e.GetPosition(viewer).Y;
        if (y < ScrollEdge) viewer.ScrollToVerticalOffset(viewer.VerticalOffset - ScrollStep);
        else if (y > viewer.ActualHeight - ScrollEdge) viewer.ScrollToVerticalOffset(viewer.VerticalOffset + ScrollStep);
    }
}
