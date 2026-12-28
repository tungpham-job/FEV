using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Fev.BugReport.ViewModels;

namespace Fev.BugReport.Views;

/// <summary>
/// Dòng thời gian dưới khung video: thước thời gian, hàng Video gồm các đoạn, vạch đỏ là vị trí đang xem.
/// Bấm thước hoặc chỗ trống để nhảy tới; bấm một đoạn để chọn; kéo đoạn sang trái, phải để đổi thứ tự.
/// Bên dưới là các hàng chú thích (Che; Khung, mũi tên; Chữ, số, ảnh), chỉ hiện hàng đang có chú thích:
/// kéo hai đầu thanh để đặt từ A đến B, kéo thân thanh để dời cả đoạn.
/// </summary>
public sealed class VideoTimeline : Grid
{
    public static readonly DependencyProperty ModelProperty = DependencyProperty.Register(nameof(Model), typeof(VideoEditViewModel), typeof(VideoTimeline),
        new PropertyMetadata(null, (sender, e) => ((VideoTimeline)sender).Attach((VideoEditViewModel?)e.OldValue, (VideoEditViewModel?)e.NewValue)));

    public static readonly DependencyProperty ZoomProperty = DependencyProperty.Register(nameof(Zoom), typeof(double), typeof(VideoTimeline),
        new PropertyMetadata(1.0, (sender, _) => ((VideoTimeline)sender).Rebuild()));

    private const double RulerHeight = 20, LaneHeight = 34, LabelWidth = 96;
    private static readonly Brush[] PieceColors = [Freeze("#1F4E8C"), Freeze("#3A6BAF")];
    // Video ghép: mỗi video gốc một màu
    private static readonly Brush[] SourceColors = [Freeze("#1F4E8C"), Freeze("#2E7D57"), Freeze("#8A5A1F"), Freeze("#6B3FA0"), Freeze("#A8473F"), Freeze("#2F7C8C")];
    private static readonly Brush Selected = Freeze("#E0A100");
    private static readonly Brush Muted = Freeze("#59626E");
    private static readonly Brush LineBrush = Freeze("#DCE0E6");
    private static readonly Brush Playhead = Freeze("#C42B1C");
    private static readonly (Video.NoteLane Lane, string Label, Brush Color)[] Lanes =
    [
        (Video.NoteLane.Mask, "Che", Freeze("#8A919B")),
        (Video.NoteLane.Shape, "Khung, mũi tên", Freeze("#C42B1C")),
        (Video.NoteLane.Label, "Chữ, số, ảnh", Freeze("#1B6B42")),
    ];
    private const double NoteHeight = 26, Edge = 7;
    private readonly StackPanel _labels = new();
    // Kéo thanh chú thích: thanh, cách kéo (-1 đầu trái, 1 đầu phải, 0 cả thanh), điểm bắt đầu, thời gian ban đầu
    private (Border Bar, string Id, int Mode, double X, TimeSpan Start, TimeSpan End)? _noteDrag;

    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
    private readonly Canvas _canvas = new() { Background = Brushes.Transparent, ClipToBounds = true };
    private readonly Rectangle _head = new() { Width = 2, Fill = Playhead, IsHitTestVisible = false };
    private readonly Rectangle _drop = new() { Width = 3, Fill = Freeze("#20242B"), IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private int _dragFrom = -1;
    private Point _dragStart;
    private bool _dragging;

    /// <summary>Người dùng bấm để xem tại thời điểm này (tính trên video đã sửa).</summary>
    public event Action<TimeSpan>? Seeked;

    public VideoTimeline()
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelWidth) });
        ColumnDefinitions.Add(new ColumnDefinition());
        Background = Brushes.White;
        Children.Add(_labels);
        _scroll.Content = _canvas;
        SetColumn(_scroll, 1);
        Children.Add(_scroll);
        _canvas.Height = RulerHeight + LaneHeight + 4;
        _canvas.MouseLeftButtonDown += (_, e) => Seek(e.GetPosition(_canvas).X);
        SizeChanged += (_, _) => Rebuild();
        AutomationProperties.SetName(this, "Dòng thời gian video");
    }

    public VideoEditViewModel? Model { get => (VideoEditViewModel?)GetValue(ModelProperty); set => SetValue(ModelProperty, value); }

    /// <summary>Thu phóng: 1 là vừa khung, lớn hơn thì dài ra và cuộn ngang được.</summary>
    public double Zoom { get => (double)GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }

    private double Scale => Model is { Length.TotalSeconds: > 0 } m ? _canvas.Width / m.Length.TotalSeconds : 0;

    private void Attach(VideoEditViewModel? old, VideoEditViewModel? model)
    {
        if (old is not null) old.PropertyChanged -= OnModelChanged;
        if (model is not null) model.PropertyChanged += OnModelChanged;
        Rebuild();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(VideoEditViewModel.Position)) PlaceHead();
        else if (e.PropertyName is nameof(VideoEditViewModel.Pieces) or nameof(VideoEditViewModel.SelectedIndex) or nameof(VideoEditViewModel.CanEdit)
                 or nameof(VideoEditViewModel.NoteBars) or nameof(VideoEditViewModel.SelectedNoteId)) Rebuild();
    }

    private void Rebuild()
    {
        _canvas.Children.Clear();
        _labels.Children.Clear();
        _labels.Children.Add(new Border { Height = RulerHeight });
        _labels.Children.Add(LaneLabel("Video", LaneHeight));
        var lanes = Model is null ? [] : Lanes.Where(l => Model.NoteBars.Any(n => n.Lane == l.Lane)).ToList();
        // Chú thích trùng giờ trong cùng hàng thì xếp xuống dòng dưới, hàng tự cao thêm
        var rows = new Dictionary<string, int>();
        var rowCount = new Dictionary<Video.NoteLane, int>();
        foreach (var lane in lanes)
        {
            var ends = new List<TimeSpan>();
            foreach (var note in Model!.NoteBars.Where(n => n.Lane == lane.Lane).OrderBy(n => n.Start))
            {
                var row = ends.FindIndex(end => end <= note.Start);
                if (row < 0) { row = ends.Count; ends.Add(note.End); } else ends[row] = note.End;
                rows[note.Id] = row;
            }
            rowCount[lane.Lane] = Math.Max(1, ends.Count);
        }
        foreach (var lane in lanes) _labels.Children.Add(LaneLabel(lane.Label, rowCount[lane.Lane] * NoteHeight + 4));
        _canvas.Height = RulerHeight + LaneHeight + lanes.Sum(l => rowCount[l.Lane] * NoteHeight + 4) + 4;
        var viewport = Math.Max(0, ActualWidth - LabelWidth - 2);
        _canvas.Width = Math.Max(viewport, viewport * Zoom);
        if (Model is not { } model || model.Length <= TimeSpan.Zero || viewport <= 0) return;
        var scale = Scale;
        _canvas.Children.Add(new Rectangle { Width = _canvas.Width, Height = 1, Fill = LineBrush, Margin = new Thickness(0, RulerHeight - 1, 0, 0) });
        // Vạch thước: chọn bước sao cho hai vạch cách nhau ít nhất 60 điểm ảnh
        var step = new[] { 1, 2, 5, 10, 15, 30, 60, 120, 300 }.FirstOrDefault(s => s * scale >= 60, 600);
        for (var s = 0; s <= model.Length.TotalSeconds + 0.001; s += step)
        {
            var x = s * scale;
            _canvas.Children.Add(new Rectangle { Width = 1, Height = 5, Fill = Muted, Margin = new Thickness(x, RulerHeight - 6, 0, 0) });
            var text = new TextBlock { Text = VideoEditViewModel.Clock(TimeSpan.FromSeconds(s)), FontSize = 11, Foreground = Muted };
            text.Margin = new Thickness(Math.Min(x + 3, Math.Max(0, _canvas.Width - 30)), 1, 0, 0);
            _canvas.Children.Add(text);
        }
        foreach (var piece in model.Pieces)
        {
            var box = new Border
            {
                Width = Math.Max(4, piece.Length.TotalSeconds * scale - 2),
                Height = LaneHeight - 6,
                Margin = new Thickness(piece.Start.TotalSeconds * scale + 1, RulerHeight + 3, 0, 0),
                CornerRadius = new CornerRadius(5),
                Background = model.IsJoin ? SourceColors[SourceIndex(model, piece.Source) % SourceColors.Length] : PieceColors[piece.Index % 2],
                BorderBrush = piece.Index == model.SelectedIndex ? Selected : Brushes.Transparent,
                BorderThickness = new Thickness(piece.Index == model.SelectedIndex ? 3 : 0),
                Cursor = model.CanEdit && model.Pieces.Count > 1 ? Cursors.SizeWE : Cursors.Hand,
                ToolTip = model.Pieces.Count > 1 ? "Bấm để chọn, kéo để đổi thứ tự" : "Bấm Tách để chia video thành nhiều đoạn",
                Child = new TextBlock { Text = piece.Label, Foreground = Brushes.White, FontSize = 11, Margin = new Thickness(7, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
                Tag = piece.Index,
            };
            AutomationProperties.SetName(box, piece.Label);
            box.MouseLeftButtonDown += PieceDown;
            box.MouseMove += PieceMove;
            box.MouseLeftButtonUp += PieceUp;
            _canvas.Children.Add(box);
            // Chỗ nối giữa hai video khác nhau: vạch đứng sẫm
            if (piece.Seam)
            {
                var seam = new Rectangle { Width = 2, Height = LaneHeight - 2, Fill = Freeze("#20242B"), IsHitTestVisible = false, ToolTip = "Chỗ nối" };
                Canvas.SetLeft(seam, piece.Start.TotalSeconds * scale - 1);
                Canvas.SetTop(seam, RulerHeight + 1);
                _canvas.Children.Add(seam);
            }
        }
        // Các hàng chú thích
        var top = RulerHeight + LaneHeight;
        foreach (var lane in lanes)
        {
            _canvas.Children.Add(new Rectangle { Width = _canvas.Width, Height = 1, Fill = LineBrush, Margin = new Thickness(0, top, 0, 0) });
            foreach (var note in model.NoteBars.Where(n => n.Lane == lane.Lane)) _canvas.Children.Add(NoteBar(model, note, lane.Color, top + 3 + rows[note.Id] * NoteHeight, scale));
            top += rowCount[lane.Lane] * NoteHeight + 4;
        }
        _head.Height = _canvas.Height;
        _canvas.Children.Add(_drop);
        _canvas.Children.Add(_head);
        PlaceHead();
    }

    private static TextBlock LaneLabel(string text, double height) =>
        new() { Text = text, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Muted, Height = height, Padding = new Thickness(8, height / 2 - 8, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };

    private Border NoteBar(VideoEditViewModel model, TimelineNote note, Brush color, double top, double scale)
    {
        var selected = note.Id == model.SelectedNoteId;
        var bar = new Border
        {
            Width = Math.Max(Edge * 2 + 2, (note.End - note.Start).TotalSeconds * scale),
            Height = NoteHeight - 4,
            Margin = new Thickness(note.Start.TotalSeconds * scale, top, 0, 0),
            CornerRadius = new CornerRadius(5),
            Background = color,
            BorderBrush = selected ? Selected : Brushes.Transparent,
            BorderThickness = new Thickness(selected ? 3 : 0),
            Cursor = Cursors.SizeAll,
            ToolTip = $"{note.Label}: {VideoEditViewModel.Clock(note.Start)} – {VideoEditViewModel.Clock(note.End)}. Kéo hai đầu để đặt thời gian, kéo thân để dời",
            Child = new TextBlock { Text = note.Label, Foreground = Brushes.White, FontSize = 11, Margin = new Thickness(Edge, 0, Edge, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
            Tag = note.Id,
        };
        AutomationProperties.SetName(bar, note.Label);
        bar.MouseMove += (_, e) =>
        {
            if (_noteDrag is { } drag && drag.Bar == bar) { DragNote(drag, e.GetPosition(_canvas).X); return; }
            var x = e.GetPosition(bar).X;
            bar.Cursor = x < Edge || x > bar.ActualWidth - Edge ? Cursors.SizeWE : Cursors.SizeAll;
        };
        bar.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            if (Model is not { CanEdit: true } m) return;
            var x = e.GetPosition(bar).X;
            var mode = x < Edge ? -1 : x > bar.ActualWidth - Edge ? 1 : 0;
            m.SelectedNoteId = note.Id;
            // Thanh mới vẽ lại khi chọn, nên bắt chuột ở thanh mới
            var current = _canvas.Children.OfType<Border>().FirstOrDefault(b => b.Tag as string == note.Id) ?? bar;
            _noteDrag = (current, note.Id, mode, e.GetPosition(_canvas).X, note.Start, note.End);
            current.CaptureMouse();
            // Vạch đỏ ngoài thanh thì nhảy về đầu thanh để thấy chú thích trên khung hình
            if (m.Position < note.Start || m.Position >= note.End) Seeked?.Invoke(note.Start);
        };
        bar.MouseLeftButtonUp += (_, e) =>
        {
            if (_noteDrag is not { } drag || drag.Bar != bar) return;
            bar.ReleaseMouseCapture();
            _noteDrag = null;
            var (start, end) = Dragged(drag, e.GetPosition(_canvas).X);
            if (start != drag.Start || end != drag.End)
            {
                if (drag.Mode == 0) Model?.MoveNote(drag.Id, start);
                else Model?.SetNoteRange(drag.Id, start, end);
            }
        };
        return bar;
    }

    /// <summary>Đang kéo: chỉ dời thanh trên màn hình, thả ra mới đổi chú thích (một bước hoàn tác).</summary>
    private void DragNote((Border Bar, string Id, int Mode, double X, TimeSpan Start, TimeSpan End) drag, double x)
    {
        var (start, end) = Dragged(drag, x);
        drag.Bar.Margin = new Thickness(start.TotalSeconds * Scale, drag.Bar.Margin.Top, 0, 0);
        drag.Bar.Width = Math.Max(Edge * 2 + 2, (end - start).TotalSeconds * Scale);
    }

    private (TimeSpan Start, TimeSpan End) Dragged((Border Bar, string Id, int Mode, double X, TimeSpan Start, TimeSpan End) drag, double x)
    {
        if (Model is not { } model || Scale <= 0) return (drag.Start, drag.End);
        var delta = TimeSpan.FromSeconds((x - drag.X) / Scale);
        var min = Video.VideoEdit.MinimumPiece;
        var length = drag.End - drag.Start;
        return drag.Mode switch
        {
            -1 => (Clamp(drag.Start + delta, TimeSpan.Zero, drag.End - min), drag.End),
            1 => (drag.Start, Clamp(drag.End + delta, drag.Start + min, model.Length)),
            _ => (Clamp(drag.Start + delta, TimeSpan.Zero, model.Length - length), Clamp(drag.Start + delta, TimeSpan.Zero, model.Length - length) + length),
        };
    }

    private static TimeSpan Clamp(TimeSpan value, TimeSpan min, TimeSpan max) => value < min ? min : value > max ? max : value;

    /// <summary>Thứ tự xuất hiện của video gốc trong phần sửa, để cùng video gốc luôn cùng màu.</summary>
    private static int SourceIndex(VideoEditViewModel model, string source)
    {
        var sources = model.Edit.Pieces.Select(p => p.Source).Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
        return Math.Max(0, sources.IndexOf(source));
    }

    private void PlaceHead()
    {
        if (Model is null) return;
        Canvas.SetLeft(_head, Math.Max(0, Model.Position.TotalSeconds * Scale - 1));
    }

    private void Seek(double x)
    {
        if (Model is null || Scale <= 0) return;
        Seeked?.Invoke(TimeSpan.FromSeconds(Math.Clamp(x / Scale, 0, Model.Length.TotalSeconds)));
    }

    private void PieceDown(object sender, MouseButtonEventArgs e)
    {
        if (Model is not { } model) return;
        e.Handled = true;
        var box = (Border)sender;
        _dragFrom = (int)box.Tag;
        _dragStart = e.GetPosition(_canvas);
        _dragging = false;
        model.SelectedIndex = _dragFrom;
        Seek(_dragStart.X);
        box = _canvas.Children.OfType<Border>().FirstOrDefault(b => (int)b.Tag == _dragFrom) ?? box;
        box.CaptureMouse();
    }

    private void PieceMove(object sender, MouseEventArgs e)
    {
        if (_dragFrom < 0 || Model is not { CanEdit: true } model || model.Pieces.Count < 2 || e.LeftButton != MouseButtonState.Pressed) return;
        var at = e.GetPosition(_canvas);
        if (!_dragging && Math.Abs(at.X - _dragStart.X) < 5) return;
        _dragging = true;
        var target = DropIndex(at.X);
        // Vạch đen chỉ chỗ đoạn sẽ được đặt vào
        var edges = model.Pieces.Select(p => p.Start.TotalSeconds * Scale).Append(model.Length.TotalSeconds * Scale).ToList();
        var slot = target > _dragFrom ? target + 1 : target;
        Canvas.SetLeft(_drop, Math.Clamp(edges[slot] - 1.5, 0, _canvas.Width - 3));
        Canvas.SetTop(_drop, RulerHeight);
        _drop.Height = LaneHeight;
        _drop.Visibility = Visibility.Visible;
    }

    private void PieceUp(object sender, MouseButtonEventArgs e)
    {
        ((UIElement)sender).ReleaseMouseCapture();
        _drop.Visibility = Visibility.Collapsed;
        if (_dragging && Model is { } model) model.Move(_dragFrom, DropIndex(e.GetPosition(_canvas).X));
        _dragFrom = -1;
        _dragging = false;
    }

    /// <summary>Vị trí mới của đoạn đang kéo: theo đoạn có điểm giữa gần chỗ thả nhất.</summary>
    private int DropIndex(double x)
    {
        if (Model is not { } model) return 0;
        var seconds = x / Scale;
        var others = model.Pieces.Where(p => p.Index != _dragFrom).ToList();
        var before = others.Count(p => (p.Start + p.Length / 2).TotalSeconds < seconds);
        return before;
    }

    private static Brush Freeze(string color)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFrom(color)!;
        brush.Freeze();
        return brush;
    }
}
