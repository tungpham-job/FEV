using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Fev.BugReport.Models;
using Fev.BugReport.ViewModels;

namespace Fev.BugReport.Views;

/// <summary>
/// Xem và sửa video ngay trong khung video. Dưới video là hàng nút và dòng thời gian (hàng Video): tách, xoá đoạn, kéo đổi thứ tự, lưu.
/// Khi phát, trình phát đi lần lượt qua các đoạn theo phần sửa, nên xem được kết quả trước khi lưu.
/// File chỉ được mở khi phát hoặc nhảy tới, và đóng lại khi rời đi hay khi lưu, để xoá, chuyển hay ghi đè được.
/// </summary>
public partial class VideoPlayer : UserControl
{
    public static readonly DependencyProperty ShotProperty = DependencyProperty.Register(nameof(Shot), typeof(Shot), typeof(VideoPlayer),
        new PropertyMetadata(null, (sender, _) => ((VideoPlayer)sender).Reset()));

    /// <summary>False trong cửa sổ Xem báo cáo: bỏ dòng nhắc "Video không che được…" (chỉ có ích trước khi gửi).</summary>
    public static readonly DependencyProperty ShowsNoteProperty = DependencyProperty.Register(nameof(ShowsNote), typeof(bool), typeof(VideoPlayer),
        new PropertyMetadata(true, (sender, _) => ((VideoPlayer)sender).Refresh()));

    public bool ShowsNote { get => (bool)GetValue(ShowsNoteProperty); set => SetValue(ShowsNoteProperty, value); }

    /// <summary>
    /// Chỉ xem (chế độ toàn màn hình): không có công cụ sửa, dừng lại không mở khung vẽ, chú thích hiện cả khi dừng,
    /// có thanh thời gian để nhảy tới; video phóng vừa cả khung. Không ghi gì vào phần sửa.
    /// </summary>
    public static readonly DependencyProperty ViewOnlyProperty = DependencyProperty.Register(nameof(ViewOnly), typeof(bool), typeof(VideoPlayer),
        new PropertyMetadata(false, (sender, _) => ((VideoPlayer)sender).Reset()));

    public bool ViewOnly { get => (bool)GetValue(ViewOnlyProperty); set => SetValue(ViewOnlyProperty, value); }

    /// <summary>Bấm nút Xem toàn màn hình.</summary>
    public event EventHandler? FullScreenRequested;

    public bool IsPlaying => _playing;

    /// <summary>Vị trí đang xem, tính trên video đã sửa (hoặc trên file khi không sửa được).</summary>
    public TimeSpan CurrentPosition => Model?.Position ?? Media.Position;

    public void Play()
    {
        if (!_playing) PlayOrPause(this, new RoutedEventArgs());
    }

    public void Pause()
    {
        if (_playing) PlayOrPause(this, new RoutedEventArgs());
    }

    public static readonly DependencyProperty ModelProperty = DependencyProperty.Register(nameof(Model), typeof(VideoEditViewModel), typeof(VideoPlayer),
        new PropertyMetadata(null, (sender, e) => ((VideoPlayer)sender).Attach((VideoEditViewModel?)e.OldValue, (VideoEditViewModel?)e.NewValue)));

    private const string Usual = "Video không che được, hãy xem lại trước khi gửi để không lộ thông tin nhạy cảm";
    private static readonly TimeSpan Tolerance = TimeSpan.FromMilliseconds(40);
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private bool _playing;
    private bool _ended;
    private bool _folded;
    // Đoạn đang phát: file, vị trí bắt đầu, kết thúc đoạn trong file, và vị trí bắt đầu đoạn trên video đã sửa
    private string? _source;
    private TimeSpan _pieceFrom, _pieceEnd, _pieceAt;
    private TimeSpan? _pendingSeek;
    private readonly DispatcherTimer _seamTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    public VideoPlayer()
    {
        InitializeComponent();
        // Chưa có video: không để các phần này lấy nhầm dữ liệu của danh sách ảnh bên ngoài
        FrameTools.DataContext = FrameStage.DataContext = RangePart.DataContext = null;
        _timer.Tick += (_, _) => Follow();
        IsVisibleChanged += (_, _) => Reset();
        Timeline.Seeked += Seek;
        _pixelTimer.Tick += (_, _) => { _pixelTimer.Stop(); UpdatePixelMasks(); };
        _seamTimer.Tick += (_, _) => { _seamTimer.Stop(); SeamBox.Visibility = Visibility.Collapsed; };
        CommandManager.RequerySuggested += (_, _) => Refresh();
        // Chú thích video: không Cắt, không Chọn nhanh, có Ảnh; một cặp Hoàn tác, Làm lại cho cả vẽ chú thích lẫn sửa đoạn
        FrameTools.UseForVideo(
            new Mvvm.RelayCommand(() => Model?.Undo(), () => Model?.UndoCommand.CanExecute(null) == true),
            new Mvvm.RelayCommand(() => Model?.Redo(), () => Model?.RedoCommand.CanExecute(null) == true),
            new Mvvm.RelayCommand(() => Model?.Rotate(-90), () => Model?.RotateLeftCommand.CanExecute(null) == true),
            new Mvvm.RelayCommand(() => Model?.Rotate(90), () => Model?.RotateRightCommand.CanExecute(null) == true));
        FrameTools.ImageRequested += (_, _) => InsertImage();
        Root.LayoutUpdated += (_, _) => FitHeight();
    }

    /// <summary>Khung hình tối thiểu cao bao nhiêu; cửa sổ thấp hơn mức đó thì vùng video cuộn dọc.</summary>
    private const double MinStage = 140;

    /// <summary>Chiều cao tối thiểu = các hàng nút, dòng thời gian (theo nội dung thật) cộng khung hình tối thiểu.</summary>
    private void FitHeight()
    {
        double need = MinStage;
        foreach (UIElement child in Root.Children)
            if (child != StageBox && child.Visibility != Visibility.Collapsed) need += child.DesiredSize.Height;
        if (Math.Abs(Root.MinHeight - need) > 1) Root.MinHeight = need;
    }

    public Shot? Shot { get => (Shot?)GetValue(ShotProperty); set => SetValue(ShotProperty, value); }

    /// <summary>Phần sửa của video; null khi video không đọc được (khi đó chỉ xem, không sửa).</summary>
    public VideoEditViewModel? Model { get => (VideoEditViewModel?)GetValue(ModelProperty); set => SetValue(ModelProperty, value); }

    private void Attach(VideoEditViewModel? old, VideoEditViewModel? model)
    {
        if (old is not null)
        {
            old.PropertyChanged -= OnModelChanged;
            old.CloseFrame();
        }
        if (model is not null) model.PropertyChanged += OnModelChanged;
        Timeline.Model = model;
        FrameTools.DataContext = FrameStage.DataContext = model?.FrameEditor;
        RangePart.DataContext = model;
        _notesKey = null;
        Reset();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(VideoEditViewModel.IsSaving):
                // Đóng file trước khi dựng video mới, rồi mở lại ảnh đại diện mới khi xong
                Reset();
                break;
            case nameof(VideoEditViewModel.Progress):
                SavingBar.Value = Model!.Progress;
                SavingText.Text = Model.ProgressText;
                break;
            case nameof(VideoEditViewModel.Pieces):
                // Phần sửa đổi: đoạn đang phát có thể không còn, phát lại từ vị trí hiện tại
                if (_source is not null && _playing) Load(Model!.Position, keepPlaying: true);
                Refresh();
                break;
            case nameof(VideoEditViewModel.Rotation):
                // Xoay video: khung đổi cỡ, hình xoay theo; đang dừng thì mở lại khung vẽ theo chiều mới
                ApplyTurn();
                if (!_playing && !ViewOnly && IsVisible) Model!.OpenFrame();
                _notesKey = null;
                UpdateNotesView();
                Refresh();
                break;
            case nameof(VideoEditViewModel.Position):
            case nameof(VideoEditViewModel.NoteBars):
                UpdateNotesView();
                Refresh();
                break;
            default:
                Refresh();
                break;
        }
    }

    private void Reset()
    {
        _timer.Stop();
        _playing = _ended = false;
        _source = null;
        _pendingSeek = null;
        Media.Close();
        Media.Source = null;
        Media.Visibility = Visibility.Hidden;
        Poster.Visibility = Visibility.Visible;
        ShowPlay("Phát");
        PlayButton.IsEnabled = Model is not { IsSaving: true };
        var video = IsVisible && Shot is { IsVideo: true } shot ? shot : null;
        Poster.Source = video?.LoadFull()?.Bitmap;
        Model?.CloseFrame();
        if (Model is { IsSaving: false } model)
        {
            model.Position = TimeSpan.Zero;
            var (width, height) = model.FrameSize;
            ApplyTurn();
            if (ViewOnly)
            {
                // Chỉ xem: phóng vừa cả khung; hiện ngay khung hình đầu từ video nguồn (chú thích phủ lên như khi phát)
                FitWhole();
                if (IsVisible) Load(TimeSpan.Zero, keepPlaying: false);
            }
            else
            {
                MatchFrameStage(width, height);
                // Đang dừng: mở khung hình để vẽ chú thích
                if (IsVisible) model.OpenFrame();
            }
        }
        else
        {
            // Không có phần sửa (chỉ phát file đã lưu): file đã đúng chiều, không xoay gì
            SourceTurn.Angle = 0;
            PosterTurn.Angle = 0;
            SourceBox.ClearValue(WidthProperty);
            SourceBox.ClearValue(HeightProperty);
            if (Poster.Source is { } poster)
            {
                VideoArea.Width = poster.Width;
                VideoArea.Height = poster.Height;
            }
            // Chỉ xem (không sửa được): không có khung vẽ, video thu nhỏ vừa cả khung. Đang lưu thì giữ nguyên chỗ cũ
            if (Model is null)
            {
                FitWhole();
                // Toàn màn hình thì phóng vừa màn hình, còn lại chỉ thu nhỏ
                if (!ViewOnly) VideoBox.StretchDirection = StretchDirection.DownOnly;
            }
        }
        _notesKey = null;
        UpdateNotesView();
        Refresh();
    }

    /// <summary>
    /// Khung video lúc phát nằm đúng chỗ, đúng cỡ như khung vẽ lúc dừng: chừa cột thanh Màu, Nét bên trái,
    /// và cùng cách phóng (ảnh nhỏ dưới 500×300 phóng tối đa 2 lần, ảnh lớn chỉ thu nhỏ).
    /// </summary>
    /// <summary>
    /// Xoay hình theo phần sửa: khung (VideoArea) có cỡ của video đã xoay; trình phát phát file nguồn (chưa xoay) nên xoay cả lớp nguồn.
    /// Ảnh đại diện là khung đầu của video đã lưu (đã xoay theo lần lưu trước), nên chỉ xoay phần chênh lệch.
    /// </summary>
    private void ApplyTurn()
    {
        if (Model is not { } model) return;
        var (width, height) = model.FrameSize;
        if (width <= 0) return;
        VideoArea.Width = width;
        VideoArea.Height = height;
        // Lớp nguồn có cỡ video chưa xoay; xoay xong thì vừa khít khung
        (SourceBox.Width, SourceBox.Height) = Models.Turn.Size(width, height, model.Rotation);
        SourceTurn.Angle = model.Rotation;
        var saved = Shot is { IsVideo: true } shot ? SavedRotation(shot) : 0;
        // Ảnh đại diện nằm trong lớp nguồn (đã xoay model.Rotation): xoay ngược phần đã có sẵn trong ảnh
        PosterTurn.Angle = -saved;
        if (!ViewOnly) MatchFrameStage(width, height);
    }

    private static int SavedRotation(Shot shot)
    {
        try { return Video.VideoEditor.IsEdited(shot.VideoPath) || System.IO.File.Exists(Video.VideoEditor.EditPath(shot.VideoPath)) ? Video.VideoEditor.Load(shot.VideoPath).Rotation : 0; }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { return 0; }
    }

    /// <summary>Không có khung vẽ: video dùng cả khung, giữ tỉ lệ.</summary>
    private void FitWhole()
    {
        VideoBox.Margin = new Thickness(0);
        VideoBox.ClearValue(MaxWidthProperty);
        VideoBox.ClearValue(MaxHeightProperty);
        VideoBox.StretchDirection = StretchDirection.Both;
    }

    private void MatchFrameStage(int width, int height)
    {
        VideoBox.Margin = new Thickness(ShotStage.BarWidth, 0, 0, 0);
        VideoBox.StretchDirection = StretchDirection.Both;
        if (width <= 0) return;
        var limit = width < 500 && height < 300 ? 2 : 1;
        VideoBox.MaxWidth = width * limit;
        VideoBox.MaxHeight = height * limit;
    }

    // Nhóm chú thích đang vẽ trên lớp phủ khi phát, để chỉ vẽ lại khi nhóm đổi
    private string? _notesKey;

    /// <summary>Đang phát: phủ các chú thích đang hiện lên video; vùng che điểm ảnh làm ô vuông từ chính video (PixelLayer).</summary>
    private void UpdateNotesView()
    {
        // Chỉ xem: chú thích hiện cả khi dừng (không có khung vẽ thay chỗ)
        if (Model is not { } model || (!_playing && !ViewOnly))
        {
            NotesView.Visibility = PixelLayer.Visibility = Visibility.Hidden;
            return;
        }
        var shown = model.Edit.NotesAt(model.Position);
        // Đổi khi nhóm chú thích hay độ đậm (hiện dần, mờ dần) đổi
        var key = Video.NoteOverlay.KeyAt(shown, model.Position);
        NotesView.Visibility = PixelLayer.Visibility = shown.Count > 0 ? Visibility.Visible : Visibility.Hidden;
        if (key != _notesKey)
        {
            _notesKey = key;
            BuildNotes(model, shown);
        }
        UpdatePixelMasks();
    }

    private void BuildNotes(VideoEditViewModel model, IReadOnlyList<Video.VideoNote> shown)
    {
        PixelLayer.Children.Clear();
        _pixelMasks.Clear();
        var (width, height) = model.FrameSize;
        if (shown.Count == 0 || width <= 0)
        {
            NotesView.Source = null;
            return;
        }
        var group = new DrawingGroup();
        using (var context = group.Open())
        {
            // Hình trong suốt phủ cả khung để lớp phủ đúng cỡ khung video. Vùng che điểm ảnh không vẽ ở đây
            context.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, height));
            Video.NoteOverlay.Draw(context, shown, width, height, model.ImageOf, model.Position);
        }
        group.Freeze();
        NotesView.Source = new DrawingImage(group);
        // Mỗi vùng che điểm ảnh: một ảnh nhỏ phóng lên giữ cạnh ô vuông sắc nét (cỡ ô giống hệt video lưu ra)
        var unit = Editing.ShotPainter.UnitOf(width, height);
        foreach (var note in shown.Where(n => !n.IsImage && n.Mark is { Kind: Models.MarkKind.Mask, IsPixel: true }))
        {
            var area = Rect.Intersect(Editing.ShotPainter.BoundsOf(note.Mark, unit), new Rect(0, 0, width, height));
            if (area.IsEmpty || area.Width < 1 || area.Height < 1) continue;
            area = new Rect(Math.Floor(area.Left), Math.Floor(area.Top), Math.Ceiling(area.Right) - Math.Floor(area.Left), Math.Ceiling(area.Bottom) - Math.Floor(area.Top));
            // Hiện dần, mờ dần như các chú thích khác
            var view = new Image { Width = area.Width, Height = area.Height, Stretch = Stretch.Fill, Source = Gray, Opacity = note.OpacityAt(model.Position) };
            RenderOptions.SetBitmapScalingMode(view, BitmapScalingMode.NearestNeighbor);
            Canvas.SetLeft(view, area.Left);
            Canvas.SetTop(view, area.Top);
            PixelLayer.Children.Add(view);
            _pixelMasks.Add((view, area, (int)Math.Max(4, 16 * unit)));
        }
    }

    // Vùng che điểm ảnh đang hiện khi phát: ảnh trên lớp phủ, vùng (toạ độ khung video) và cỡ ô vuông
    private readonly List<(Image View, Rect Area, int Block)> _pixelMasks = [];

    /// <summary>Ô xám dự phòng khi không chụp được hình từ trình phát, để vùng che không bao giờ bị lộ.</summary>
    private static readonly BitmapSource Gray = MakeGray();

    private static BitmapSource MakeGray()
    {
        var image = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 0x9B, 0x91, 0x8A, 0xFF }, 4);
        image.Freeze();
        return image;
    }

    /// <summary>
    /// Đang phát: chụp phần video nằm dưới mỗi vùng che thành ảnh rất nhỏ (mỗi ô vuông một điểm ảnh, lấy màu trung bình)
    /// rồi để ảnh đó phóng lên đúng chỗ. Chỉ chạy khi có vùng che điểm ảnh đang hiện.
    /// </summary>
    private void UpdatePixelMasks()
    {
        if (_pixelMasks.Count == 0 || (!_playing && !ViewOnly)) return;
        var ready = Media.Visibility == Visibility.Visible && Media.ActualWidth > 0;
        // Chụp từ lớp nguồn (đã xoay) để vùng che điểm ảnh lấy đúng phần hình nằm dưới nó
        var offset = ready ? SourceBox.TranslatePoint(new Point(), VideoArea) : default;
        foreach (var (view, area, block) in _pixelMasks)
        {
            if (!ready)
            {
                view.Source = Gray;
                continue;
            }
            int w = Math.Max(1, (int)Math.Ceiling(area.Width / block)), h = Math.Max(1, (int)Math.Ceiling(area.Height / block));
            var brush = new VisualBrush(SourceBox)
            {
                Viewbox = new Rect(area.X - offset.X, area.Y - offset.Y, area.Width, area.Height),
                ViewboxUnits = BrushMappingMode.Absolute,
                Stretch = Stretch.Fill,
            };
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (var context = visual.RenderOpen()) context.DrawRectangle(brush, null, new Rect(0, 0, w, h));
            var shot = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            shot.Render(visual);
            // Không chụp được (trình phát chưa có hình, hoặc máy không cho chụp): giữ ô xám
            var pixels = new byte[w * h * 4];
            shot.CopyPixels(pixels, w * 4, 0);
            var any = false;
            for (var i = 3; i < pixels.Length && !any; i += 4) any = pixels[i] != 0;
            if (!any)
            {
                view.Source = Gray;
                continue;
            }
            shot.Freeze();
            view.Source = shot;
        }
    }

    /// <summary>Đang dừng thì hiện khung hình để vẽ chú thích; đang phát thì hiện video.</summary>
    private void ShowStage()
    {
        var stage = Model is { IsFrameOpen: true, IsSaving: false } && !_playing;
        FrameStage.Visibility = stage ? Visibility.Visible : Visibility.Collapsed;
        ((UIElement)VideoArea.Parent).Visibility = stage ? Visibility.Hidden : Visibility.Visible;
    }

    private void InsertImage()
    {
        if (Model is not { CanEdit: true } model) return;
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Chèn ảnh vào video",
            Filter = "Ảnh (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp",
            InitialDirectory = System.IO.Path.GetDirectoryName(model.Shot.Path),
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        model.AddImage(dialog.FileName);
    }

    /// <summary>Bật tắt nút theo phần sửa; hiện tiến độ khi đang lưu.</summary>
    private void Refresh()
    {
        var model = Model;
        var editable = model is not null && !ViewOnly;
        // Video không sửa được (không đọc được) vẫn có nút Mở thư mục video để mở bằng ứng dụng khác
        FrameToolsRow.Visibility = !ViewOnly && (editable || Shot is { IsVideo: true }) ? Visibility.Visible : Visibility.Collapsed;
        FullScreenButton.Visibility = !ViewOnly && Shot is { IsVideo: true } ? Visibility.Visible : Visibility.Collapsed;
        SeekBar.Visibility = ViewOnly ? Visibility.Visible : Visibility.Collapsed;
        StageBox.Background = ViewOnly ? Brushes.Transparent : (Brush)FindResource("Stage");
        FrameTools.Visibility = SaveButton.Visibility = editable ? Visibility.Visible : Visibility.Collapsed;
        ShowStage();
        EditButtons.Visibility = ViewPart.Visibility = editable ? Visibility.Visible : Visibility.Collapsed;
        TimelineBox.Visibility = editable && !_folded ? Visibility.Visible : Visibility.Collapsed;
        FoldButton.Content = _folded ? "Hiện dòng thời gian" : "Thu gọn";
        SavingBox.Visibility = model is { IsSaving: true } ? Visibility.Visible : Visibility.Collapsed;
        Note.Text = ViewOnly ? "" : model?.Note ?? (ShowsNote ? Usual : "");
        Note.Visibility = Note.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (model is null)
        {
            if (!_playing) Time.Text = Shot is { IsVideo: true } shot ? $@"{Media.Position:m\:ss} / {shot.VideoLength}" : "";
            UpdateSeekBar();
            return;
        }
        Time.Text = model.TimeText;
        if (ViewOnly)
        {
            DeleteSources.Visibility = RangePart.Visibility = RangeRow.Visibility = Visibility.Collapsed;
            PlayButton.IsEnabled = true;
            UpdateSeekBar();
            return;
        }
        DeleteSources.Visibility = model.IsJoin ? Visibility.Visible : Visibility.Collapsed;
        DeleteSources.IsChecked = model.DeleteSourcesAfterSave;
        DeleteSources.IsEnabled = !model.IsSaving;
        RangePart.Visibility = model.SelectedNote is not null ? Visibility.Visible : Visibility.Collapsed;
        RangeLabel.Text = model.SelectedNote?.Label ?? "";
        DeleteButton.ToolTip = model.DeleteTip;
        FitControls();
        SplitButton.IsEnabled = model.SplitCommand.CanExecute(null);
        DeleteButton.IsEnabled = model.DeleteCommand.CanExecute(null);
        SaveButton.IsEnabled = model.SaveCommand.CanExecute(null);
        // Nút chính là Lưu video khi có chỗ sửa chưa lưu
        SaveButton.Style = (Style)FindResource(model.IsDirty ? "Primary" : typeof(Button));
        PlayButton.IsEnabled = !model.IsSaving;
    }

    /// <summary>Phím Delete: xoá đoạn hoặc chú thích đang chọn trên dòng thời gian, như bấm nút Xoá.</summary>
    public bool DeleteSelection()
    {
        if (Model is not { } model || (model.SelectedNote is null && model.SelectedIndex < 0) || !model.DeleteCommand.CanExecute(null)) return false;
        model.DeleteSelected();
        return true;
    }

    /// <summary>Hàng công cụ thu gọn (chỉ biểu tượng) cần chừng này chỗ; ít hơn thì Ảnh, Hoàn tác, Làm lại bị khuất.</summary>
    private const double ToolsMinWidth = 520;

    private void TopRowSized(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged) FitTopRow();
    }

    /// <summary>
    /// Hàng trên: khung hẹp (tab Báo cáo đang sửa) thì Mở thư mục video rồi tới Lưu video chỉ còn biểu tượng
    /// (tên hiện khi rê chuột), để hàng công cụ vẽ không bị khuất.
    /// </summary>
    private void FitTopRow()
    {
        var width = TopRow.ActualWidth;
        if (width <= 0) return;
        var any = new Size(double.PositiveInfinity, double.PositiveInfinity);
        double Need(bool folderFull, bool saveFull)
        {
            Label(FolderButton, "Mở thư mục video", folderFull);
            Label(SaveButton, "Lưu video", saveFull);
            FolderButton.Measure(any);
            SaveButton.Measure(any);
            return ToolsMinWidth + FolderButton.DesiredSize.Width + SaveButton.DesiredSize.Width;
        }
        if (Need(true, true) <= width) return;
        if (Need(false, true) <= width) return;
        Need(false, false);
    }

    private void ControlRowSized(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged) FitControls();
    }

    /// <summary>
    /// Hàng nút dưới khung video. Ô "Hiện từ … đến …" của chú thích đang chọn nằm giữa hàng.
    /// Không đủ chỗ thì Tách, Xoá chỉ còn biểu tượng (tên hiện khi rê chuột); vẫn không đủ thì ô giờ xuống dòng riêng bên dưới.
    /// </summary>
    private void FitControls()
    {
        if (Model is not { } model) return;
        var width = ControlRow.ActualWidth;
        var any = new Size(double.PositiveInfinity, double.PositiveInfinity);
        double Need(bool full, bool range)
        {
            SetLabels(model, full);
            // Nút đổi cỡ chưa báo lên khung chứa cho tới lượt bố cục sau: đánh dấu đo lại để có cỡ mới ngay
            EditButtons.InvalidateMeasure();
            LeftPart.InvalidateMeasure();
            LeftPart.Measure(any);
            RightPart.Measure(any);
            RangePart.Measure(any);
            return LeftPart.DesiredSize.Width + RightPart.DesiredSize.Width + (range ? RangePart.DesiredSize.Width : 0);
        }
        var hasRange = RangePart.Visibility == Visibility.Visible;
        bool full, inRow;
        if (width <= 0) (full, inRow) = (true, false);
        else if (Need(true, hasRange) <= width) (full, inRow) = (true, false);
        else if (Need(false, hasRange) <= width) (full, inRow) = (false, false);
        else (full, inRow) = (hasRange && Need(true, false) <= width, hasRange);
        SetLabels(model, full);
        PlaceRange(inRow);
    }

    private const string DeleteText = "Xoá";

    private void SetLabels(VideoEditViewModel model, bool full)
    {
        Label(SplitButton, model.SplitLabel, full);
        Label(DeleteButton, DeleteText, full);
    }

    /// <summary>Đặt ô giờ vào giữa hàng nút hoặc xuống dòng riêng; chỉ chuyển khi đổi chỗ, để ô đang gõ không mất con trỏ.</summary>
    private void PlaceRange(bool inRow)
    {
        var target = inRow ? RangeRow : RangeSlot;
        var other = inRow ? RangeSlot : RangeRow;
        if (target.Child != RangePart)
        {
            other.Child = null;
            target.Child = RangePart;
        }
        RangeRow.Visibility = inRow && RangePart.Visibility == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void Label(Button button, string text, bool full)
    {
        System.Windows.Automation.AutomationProperties.SetName(button, text);
        if (full)
        {
            if (button.Content as string == text) return;
            button.Content = text;
            button.ClearValue(WidthProperty);
            button.ClearValue(PaddingProperty);
        }
        else
        {
            button.Content = null;
            button.Width = 40;
            button.Padding = new Thickness(0);
        }
    }

    private void PlayOrPause(object sender, RoutedEventArgs e)
    {
        if (Shot is null) return;
        if (_playing)
        {
            Media.Pause();
            _playing = false;
            _timer.Stop();
            // Dừng lại thì mở khung hình tại vạch đỏ để vẽ chú thích (chỉ xem thì không)
            if (!ViewOnly) Model?.OpenFrame();
        }
        else
        {
            if (Model is { } model)
            {
                model.CloseFrame();
                if (_ended || model.Position >= model.Length - Tolerance) model.Position = TimeSpan.Zero;
                Load(model.Position, keepPlaying: true);
            }
            else
            {
                if (Media.Source is null) Media.Source = new Uri(Shot.VideoPath);
                else if (_ended) Media.Position = TimeSpan.Zero;
                Media.Play();
            }
            _playing = true;
            _ended = false;
            _timer.Start();
        }
        ShowPlay(_playing ? "Tạm dừng" : "Phát");
        _notesKey = null;
        UpdateNotesView();
        Refresh();
    }

    /// <summary>Mở đúng file và vị trí của thời điểm <paramref name="time"/> trên video đã sửa.</summary>
    private void Load(TimeSpan time, bool keepPlaying)
    {
        if (Model is not { } model || model.Edit.Pieces.Count == 0) return;
        var (path, at, end, pieceAt) = model.SourceAt(time);
        _pieceAt = pieceAt;
        _pieceFrom = at - (time - pieceAt);
        _pieceEnd = end;
        if (_source != path)
        {
            _source = path;
            _pendingSeek = at;
            Media.Source = new Uri(path);
        }
        else Media.Position = at;
        if (keepPlaying) Media.Play();
        else Media.Pause();
    }

    /// <summary>Đang phát: cập nhật vạch đỏ; hết đoạn thì nhảy sang đoạn kế tiếp.</summary>
    private void Follow()
    {
        if (!_playing) return;
        if (Model is not { } model)
        {
            Time.Text = $@"{Media.Position:m\:ss} / {Shot?.VideoLength}";
            UpdateSeekBar();
            return;
        }
        if (_pendingSeek is not null) return;
        var inFile = Media.Position;
        // Trình phát của Windows đôi khi bỏ qua lệnh nhảy ngay sau khi mở hay bấm phát, rồi phát từ đầu file.
        // Vị trí trong file phải không sớm hơn chỗ vạch đỏ đang đứng; sớm hơn rõ rệt thì nhảy lại
        var expected = _pieceFrom + (model.Position - _pieceAt);
        if (inFile < expected - TimeSpan.FromMilliseconds(400))
        {
            Media.Position = expected;
            return;
        }
        if (inFile >= _pieceEnd - Tolerance) NextPiece();
        else model.Position = _pieceAt + (inFile - _pieceFrom);
    }

    private void NextPiece()
    {
        var model = Model!;
        var next = _pieceAt + (_pieceEnd - _pieceFrom);
        if (next >= model.Length - Tolerance)
        {
            Finish();
            return;
        }
        model.Position = next;
        Load(next, keepPlaying: true);
        ShowSeam(model, next);
    }

    /// <summary>Vừa phát qua chỗ nối giữa hai video khác nhau: hiện tên hai video trong 1 giây.</summary>
    private void ShowSeam(VideoEditViewModel model, TimeSpan at)
    {
        var seam = model.Seams.FirstOrDefault(s => Math.Abs((s.At - at).TotalMilliseconds) < 100);
        if (seam.From is null) return;
        SeamText.Text = $"Chỗ nối: {seam.From} → {seam.To}";
        SeamBox.Visibility = Visibility.Visible;
        _seamTimer.Stop();
        _seamTimer.Start();
    }

    private void DeleteSourcesChanged(object sender, RoutedEventArgs e)
    {
        if (Model is { } model) model.DeleteSourcesAfterSave = DeleteSources.IsChecked == true;
    }

    private void Finish()
    {
        Media.Pause();
        _playing = false;
        _ended = true;
        _timer.Stop();
        if (Model is { } model)
        {
            model.Position = model.Length;
            if (!ViewOnly) model.OpenFrame();
        }
        ShowPlay("Phát lại");
        UpdateNotesView();
        Refresh();
    }

    /// <summary>Nhảy tới thời điểm <paramref name="time"/> (dòng thời gian, thanh thời gian khi chỉ xem, hay mở toàn màn hình).</summary>
    public void Seek(TimeSpan time)
    {
        if (Model is not { } model)
        {
            // Không sửa được: nhảy thẳng trên file
            if (Shot is not { IsVideo: true } shot) return;
            if (Media.Source is null)
            {
                Media.Source = new Uri(shot.VideoPath);
                if (!_playing) Media.Pause();
            }
            Media.Position = time;
            _ended = false;
            Refresh();
            return;
        }
        model.Position = time;
        _ended = false;
        if (_playing)
        {
            Load(time, keepPlaying: true);
            return;
        }
        ShowPlay("Phát");
        if (ViewOnly)
        {
            // Chỉ xem: hiện khung hình tại chỗ mới; vùng che điểm ảnh chụp lại khi hình đã hiện
            Load(time, keepPlaying: false);
            _pixelTimer.Stop();
            _pixelTimer.Start();
        }
        // Đang dừng: mở khung hình tại vị trí mới để xem và vẽ chú thích
        else model.OpenFrame();
        Refresh();
    }

    private readonly DispatcherTimer _pixelTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool _settingSeek;

    /// <summary>Thanh thời gian (chỉ xem) theo vị trí đang xem.</summary>
    private void UpdateSeekBar()
    {
        if (!ViewOnly) return;
        var length = Model?.Length ?? (Media.NaturalDuration.HasTimeSpan ? Media.NaturalDuration.TimeSpan : TimeSpan.FromSeconds(Shot?.VideoSeconds ?? 0));
        _settingSeek = true;
        SeekBar.Maximum = Math.Max(0.1, length.TotalSeconds);
        SeekBar.Value = Math.Clamp(CurrentPosition.TotalSeconds, 0, SeekBar.Maximum);
        _settingSeek = false;
    }

    private void SeekBarChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_settingSeek || !ViewOnly) return;
        Seek(TimeSpan.FromSeconds(e.NewValue));
    }

    private void FullScreen(object sender, RoutedEventArgs e) => FullScreenRequested?.Invoke(this, EventArgs.Empty);

    private void ShowPlay(string label)
    {
        PlayButton.Content = label;
        Glyph.SetData(PlayButton, (Geometry)FindResource(_playing ? "IconPause" : "IconPlay"));
    }

    private void Opened(object sender, RoutedEventArgs e)
    {
        if (_pendingSeek is { } at)
        {
            Media.Position = at;
            _pendingSeek = null;
        }
        Media.Visibility = Visibility.Visible;
        Poster.Visibility = Visibility.Hidden;
    }

    private void Ended(object sender, RoutedEventArgs e)
    {
        if (Model is not null && _playing)
        {
            // Báo hết file có thể đến muộn, sau khi đã chuyển sang đoạn kế tiếp nằm giữa file: khi đó phát tiếp đoạn đó
            var length = Media.NaturalDuration.HasTimeSpan ? Media.NaturalDuration.TimeSpan : TimeSpan.MaxValue;
            if (_pieceEnd < length - TimeSpan.FromMilliseconds(500))
            {
                Media.Play();
                return;
            }
            // Hết file nguồn: coi như hết đoạn
            NextPiece();
            return;
        }
        Finish();
    }

    private void Broken(object? sender, ExceptionRoutedEventArgs e)
    {
        Reset();
        PlayButton.IsEnabled = false;
        Note.Text = $"Không phát được ở đây: {e.ErrorException.Message} Bấm Mở thư mục video để mở bằng ứng dụng khác";
        Note.Visibility = Visibility.Visible;
    }

    private void SplitHere(object sender, RoutedEventArgs e) => Model?.Split();
    private void DeleteSelected(object sender, RoutedEventArgs e) => Model?.DeleteSelected();
    private void SaveVideo(object sender, RoutedEventArgs e) => _ = Model?.SaveAsync();

    /// <summary>Mở Explorer ở thư mục chứa video đang xem, chọn sẵn file MP4 (bản đã lưu).</summary>
    private void OpenFolder(object sender, RoutedEventArgs e)
    {
        if (Shot is null) return;
        try
        {
            System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{Shot.VideoPath}\"")?.Dispose();
        }
        catch (Win32Exception ex)
        {
            Note.Text = $"Không mở được thư mục: {Services.Problem.Reason(ex)}";
        }
    }
    private void CancelSave(object sender, RoutedEventArgs e) => Model?.CancelSaveCommand.Execute(null);

    private void Fold(object sender, RoutedEventArgs e)
    {
        _folded = !_folded;
        Refresh();
    }
}
