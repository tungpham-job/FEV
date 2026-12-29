using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Fev.BugReport.Editing;
using Fev.BugReport.Models;

namespace Fev.BugReport.Views;

/// <summary>Vùng sửa ảnh: chuyển chuột và phím thành lệnh cho ShotEditorModel, rồi đặt khung chọn, nút ✕ và ô chữ lên ảnh.</summary>
public partial class ShotStage : UserControl
{
    /// <summary>Bề rộng cột chừa sẵn cho thanh Màu, Nét bên trái ảnh (cột đầu trong ShotStage.xaml).</summary>
    public const double BarWidth = 86;

    private ShotEditorModel? _model;
    private bool _typing;

    public ShotStage()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as ShotEditorModel);
        SizeChanged += (_, _) => Dispatcher.BeginInvoke(Refresh, DispatcherPriority.Render);
        LostMouseCapture += (_, _) => _model?.Cancel();
        Bar.Finished += TakeFocus;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (_model is null || Picture.ToView is null) return;
        var wasTyping = _model.Typing is not null;
        // Lấy tiêu điểm trước, để ô chữ đang gõ tự chốt nội dung
        Focus();
        if (wasTyping) return;
        CaptureMouse();
        _model.Down(ToImage(e), more: (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_model is null || Picture.ToView is null) return;
        if (IsMouseCaptured) _model.Move(ToImage(e));
        else if (_model.Tool == Tool.Pick) Cursor = CursorAt(ToImage(e));
        else if (_model.Tool == Tool.Crop) Cursor = CropCursor(_model.CropHandleAt(ToImage(e)));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!IsMouseCaptured) return;
        _model?.Up(ToImage(e));
        ReleaseMouseCapture();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // Chỉ có Delete và Esc; không tự thêm phím tắt khác
        if (_model is null || _model.Typing is not null) return;
        if (e.Key == Key.Delete && _model.CanDeleteMark) AskDelete();
        else if (e.Key == Key.Escape && IsMouseCaptured) ReleaseMouseCapture();
        // Esc khi đang cắt chỉ bỏ khung cắt, không ẩn cửa sổ
        else if (e.Key == Key.Escape && _model.Tool == Tool.Crop) _model.CancelCrop();
        else return;
        e.Handled = true;
    }

    private void Attach(ShotEditorModel? model)
    {
        if (_model is not null)
        {
            _model.Changed -= Refresh;
            _model.FocusWanted -= TakeFocus;
        }
        _model = model;
        if (_model is not null)
        {
            _model.Changed += Refresh;
            _model.FocusWanted += TakeFocus;
        }
        Refresh();
    }

    private void TakeFocus() => Focus();

    /// <summary>Phím Delete khi khung ảnh không giữ tiêu điểm: có hình đang chọn thì hỏi lại rồi xoá.</summary>
    public bool TryDelete()
    {
        if (_model is null || _model.Typing is not null || !_model.CanDeleteMark) return false;
        AskDelete();
        return true;
    }

    /// <summary>Hỏi lại rồi mới xoá, vì có thể đang chọn nhiều hình.</summary>
    private void AskDelete()
    {
        var model = _model!;
        if (new ConfirmWindow(model.DeleteQuestion, "Nếu xoá nhầm, bấm nút Hoàn tác để lấy lại.", "Xoá", "Huỷ") { Owner = Window.GetWindow(this) }.ShowDialog() == true) model.DeleteMark();
        Focus();
    }

    private Cursor CursorAt(Point point)
    {
        var index = _model!.GripAt(point);
        if (index < 0) return Cursors.Arrow;
        var grips = _model.Grips;
        if (grips.Length == 2) return Cursors.Cross;
        if (grips.Length == 1) return Cursors.SizeNWSE;
        var fromCenter = grips[index] - new Point((grips[0].X + grips[3].X) / 2, (grips[0].Y + grips[3].Y) / 2);
        return fromCenter.X * fromCenter.Y > 0 ? Cursors.SizeNWSE : Cursors.SizeNESW;
    }

    private static Cursor CropCursor(int handle) => handle switch
    {
        0 or 4 => Cursors.SizeNWSE,
        2 or 6 => Cursors.SizeNESW,
        1 or 5 => Cursors.SizeNS,
        3 or 7 => Cursors.SizeWE,
        8 => Cursors.SizeAll,
        _ => Cursors.Cross,
    };

    private Point ToImage(MouseEventArgs e) => ToImage(e.GetPosition(Picture));

    private Point ToImage(Point onPicture)
    {
        var matrix = Picture.ToView ?? Matrix.Identity;
        matrix.Invert();
        return matrix.Transform(onPicture);
    }

    private void Refresh()
    {
        if (_model is null) return;
        Picture.Image = _model.Image;
        Picture.State = _model.Shown;
        var view = Picture.ToView;
        // Đang kéo thì giữ con trỏ lúc bắt đầu kéo
        if (!IsMouseCaptured)
        {
            Cursor = _model.Tool switch
            {
                Tool.Pick => Cursors.Arrow,
                Tool.Crop => CropCursor(view is null ? -1 : _model.CropHandleAt(ToImage(Mouse.GetPosition(Picture)))),
                _ => Cursors.Cross,
            };
        }
        if (view is { } matrix) _model.ViewScale = matrix.M11;

        var boxes = view is null ? [] : _model.Outlines.Select(b => Rect.Transform(b, view.Value)).ToArray();
        for (var i = 0; i < boxes.Length; i++) boxes[i].Inflate(5, 5);
        // Một mũi tên thì hai điểm kéo đã đủ chỉ ra hình đang chọn
        var framed = _model.Tool == Tool.Pick && _model.SelectedMark?.Kind == MarkKind.Arrow ? [] : boxes;
        Outline.Data = Shapes(framed);
        ShowCrop(view);
        Grips.Data = Shapes(view is null ? [] : _model.Grips.Select(g => view.Value.Transform(g)).Select(g => new Rect(g.X - 5, g.Y - 5, 10, 10)));

        // Chọn nhiều hình thì xoá bằng phím Delete, có hỏi lại
        DeleteButton.Visibility = boxes.Length == 1 && _model.CanDeleteMark ? Visibility.Visible : Visibility.Collapsed;
        if (boxes.Length == 1) PlaceDelete(boxes[0]);

        ShowTyping(view);
    }

    /// <summary>Khung cắt đang chờ: làm tối phần ngoài, vẽ khung mảnh, tay nắm và hai nút ✓ ✕ ở dưới góc phải.</summary>
    private void ShowCrop(Matrix? view)
    {
        if (view is not { } matrix || _model!.CropArea is not { } area || _model.Image is not { } image)
        {
            CropShade.Data = CropFrame.Data = CropGrips.Data = null;
            CropButtons.Visibility = Visibility.Collapsed;
            return;
        }
        var whole = Rect.Transform(new Rect(0, 0, image.Width, image.Height), matrix);
        var box = Rect.Transform(area, matrix);
        var shade = new GeometryGroup { FillRule = FillRule.EvenOdd };
        shade.Children.Add(new RectangleGeometry(whole));
        shade.Children.Add(new RectangleGeometry(box));
        CropShade.Data = shade;
        CropFrame.Data = new RectangleGeometry(box);
        CropGrips.Data = CropGripShapes(box);

        CropButtons.Visibility = _model.IsCropDragging ? Visibility.Collapsed : Visibility.Visible;
        if (_model.IsCropDragging) return;
        CropButtons.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = CropButtons.DesiredSize;
        double x = box.Right - size.Width, y = box.Bottom + 10;
        // Khung sát mép dưới thì đưa nút vào trong khung để không bị khuất
        if (y + size.Height > Layer.ActualHeight) y = box.Bottom - size.Height - 10;
        Place(CropButtons, Within(x, Layer.ActualWidth - size.Width), Within(y, Layer.ActualHeight - size.Height));
    }

    /// <summary>Bốn góc hình chữ L và bốn vạch giữa cạnh, nằm ngay ngoài khung để không che phần ảnh được giữ.</summary>
    private static Geometry CropGripShapes(Rect box)
    {
        const double gap = 2;
        var length = Math.Min(18, Math.Min(box.Width, box.Height) / 3);
        double left = box.Left - gap, top = box.Top - gap, right = box.Right + gap, bottom = box.Bottom + gap;
        double middleX = box.Left + box.Width / 2, middleY = box.Top + box.Height / 2;
        var shapes = new StreamGeometry();
        using (var context = shapes.Open())
        {
            void Line(params Point[] points)
            {
                context.BeginFigure(points[0], false, false);
                context.PolyLineTo(points[1..], true, true);
            }
            Line(new(left, top + length), new(left, top), new(left + length, top));
            Line(new(right - length, top), new(right, top), new(right, top + length));
            Line(new(right, bottom - length), new(right, bottom), new(right - length, bottom));
            Line(new(left + length, bottom), new(left, bottom), new(left, bottom - length));
            Line(new(middleX - length / 2, top), new(middleX + length / 2, top));
            Line(new(right, middleY - length / 2), new(right, middleY + length / 2));
            Line(new(middleX - length / 2, bottom), new(middleX + length / 2, bottom));
            Line(new(left, middleY - length / 2), new(left, middleY + length / 2));
        }
        shapes.Freeze();
        return shapes;
    }

    private void ConfirmCrop(object sender, RoutedEventArgs e)
    {
        _model?.ConfirmCrop();
        Focus();
    }

    private void CancelCrop(object sender, RoutedEventArgs e)
    {
        _model?.CancelCrop();
        Focus();
    }

    private static Geometry Shapes(IEnumerable<Rect> boxes)
    {
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };
        foreach (var box in boxes) group.Children.Add(new RectangleGeometry(box));
        return group;
    }

    /// <summary>Đặt nút ✕ cạnh góc phải trên, tránh điểm kéo ở góc và không ra ngoài khung.</summary>
    private void PlaceDelete(Rect box)
    {
        double x = box.Right + 8, y = box.Top - 30;
        if (x > Layer.ActualWidth - DeleteButton.Width) x = box.Right - 40;
        if (y < 0) y = box.Top + 10;
        Place(DeleteButton, Within(x, Layer.ActualWidth - DeleteButton.Width), Within(y, Layer.ActualHeight - DeleteButton.Height));
    }

    private void ShowTyping(Matrix? view)
    {
        var typing = view is null ? null : _model!.Typing;
        if (typing is null)
        {
            _typing = false;
            TypeBox.Visibility = Visibility.Collapsed;
            return;
        }
        var at = view!.Value.Transform(typing.Value.At);
        Place(TypeBox, Within(at.X, Layer.ActualWidth - TypeBox.Width), Within(at.Y, Layer.ActualHeight - TypeBox.Height));
        if (_typing) return;
        _typing = true;
        TypeBox.Text = typing.Value.Text;
        TypeBox.Visibility = Visibility.Visible;
        // Chờ xử lý xong lần nhả chuột, nếu không tiêu điểm sẽ bị lấy lại
        Dispatcher.BeginInvoke(() =>
        {
            if (!_typing) return;
            TypeBox.Focus();
            TypeBox.SelectAll();
        }, DispatcherPriority.Input);
    }

    private static void Place(UIElement element, double x, double y)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
    }

    private static double Within(double value, double limit) => Math.Max(0, Math.Min(value, limit));

    private void DeleteMark(object sender, RoutedEventArgs e)
    {
        _model?.DeleteMark();
        Focus();
    }

    private void TextTyped(object sender, TextChangedEventArgs e)
    {
        if (_typing) _model?.TypeText(TypeBox.Text);
    }

    private void TypeKey(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape)) return;
        e.Handled = true;
        _model?.EndTyping(keep: e.Key == Key.Enter);
        Focus();
    }

    private void TypeLeft(object sender, KeyboardFocusChangedEventArgs e) => _model?.EndTyping(keep: true);
}
