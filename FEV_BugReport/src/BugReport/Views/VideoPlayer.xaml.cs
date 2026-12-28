using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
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
        Timeline.Seeked += SeekTo;
        _seamTimer.Tick += (_, _) => { _seamTimer.Stop(); SeamBox.Visibility = Visibility.Collapsed; };
        CommandManager.RequerySuggested += (_, _) => Refresh();
        // Cắt ảnh không dùng cho chú thích video; dòng Chọn nhanh bỏ đi để dành chỗ cho khung hình
        FrameTools.LayoutUpdated += (_, _) => TrimTools();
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

    private bool _toolsTrimmed;

    private void TrimTools()
    {
        if (_toolsTrimmed || !FrameTools.IsVisible) return;
        var crop = Descendants<System.Windows.Controls.Primitives.ToggleButton>(FrameTools).FirstOrDefault(t => t.Content as string == "Cắt");
        var quick = Descendants<TextBlock>(FrameTools).FirstOrDefault(t => t.Text == "Chọn nhanh:");
        if (crop is null || quick is null) return;
        crop.Visibility = Visibility.Collapsed;
        if (VisualTreeHelper.GetParent(quick) is FrameworkElement row) row.Visibility = Visibility.Collapsed;
        _toolsTrimmed = true;
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T hit) yield return hit;
            foreach (var deeper in Descendants<T>(child)) yield return deeper;
        }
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
            if (width > 0)
            {
                VideoArea.Width = width;
                VideoArea.Height = height;
            }
            // Đang dừng: mở khung hình để vẽ chú thích
            if (IsVisible) model.OpenFrame();
        }
        else if (Poster.Source is { } poster)
        {
            VideoArea.Width = poster.Width;
            VideoArea.Height = poster.Height;
        }
        _notesKey = null;
        UpdateNotesView();
        Refresh();
    }

    // Nhóm chú thích đang vẽ trên lớp phủ khi phát, để chỉ vẽ lại khi nhóm đổi
    private string? _notesKey;

    /// <summary>Đang phát: phủ các chú thích đang hiện lên video (vùng che điểm ảnh tạm vẽ thành ô xám).</summary>
    private void UpdateNotesView()
    {
        if (Model is not { } model || !_playing)
        {
            NotesView.Visibility = Visibility.Hidden;
            return;
        }
        var shown = model.Edit.NotesAt(model.Position);
        var key = string.Join("|", shown.Select(n => n.Id + n.Mark.GetHashCode()));
        NotesView.Visibility = shown.Count > 0 ? Visibility.Visible : Visibility.Hidden;
        if (key == _notesKey) return;
        _notesKey = key;
        var (width, height) = model.FrameSize;
        if (shown.Count == 0 || width <= 0)
        {
            NotesView.Source = null;
            return;
        }
        var preview = shown.Select(n => n.Mark is { Kind: Models.MarkKind.Mask, IsPixel: true } ? n with { Mark = n.Mark with { IsPixel = false, Color = "#8A919B" } } : n).ToList();
        var group = new DrawingGroup();
        using (var context = group.Open())
        {
            // Hình trong suốt phủ cả khung để lớp phủ đúng cỡ khung video
            context.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, height));
            Video.NoteOverlay.Draw(context, preview, width, height, model.ImageOf);
        }
        group.Freeze();
        NotesView.Source = new DrawingImage(group);
    }

    /// <summary>Đang dừng thì hiện khung hình để vẽ chú thích; đang phát thì hiện video.</summary>
    private void ShowStage()
    {
        var stage = Model is { IsFrameOpen: true, IsSaving: false } && !_playing;
        FrameStage.Visibility = stage ? Visibility.Visible : Visibility.Collapsed;
        ((UIElement)VideoArea.Parent).Visibility = stage ? Visibility.Hidden : Visibility.Visible;
    }

    private void InsertImage(object sender, RoutedEventArgs e)
    {
        if (Model is not { } model) return;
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
        var editable = model is not null;
        FrameToolsRow.Visibility = editable ? Visibility.Visible : Visibility.Collapsed;
        ShowStage();
        EditButtons.Visibility = ViewPart.Visibility = SaveManyButton.Visibility = SaveButton.Visibility =
            editable ? Visibility.Visible : Visibility.Collapsed;
        TimelineBox.Visibility = editable && !_folded ? Visibility.Visible : Visibility.Collapsed;
        FoldButton.Content = _folded ? "Hiện dòng thời gian" : "Thu gọn";
        SavingBox.Visibility = model is { IsSaving: true } ? Visibility.Visible : Visibility.Collapsed;
        Note.Text = model?.Note ?? Usual;
        if (model is null)
        {
            Time.Text = Shot is { IsVideo: true } shot ? $"0:00 / {shot.VideoLength}" : "";
            return;
        }
        Time.Text = model.TimeText;
        DeleteSources.Visibility = model.IsJoin ? Visibility.Visible : Visibility.Collapsed;
        DeleteSources.IsChecked = model.DeleteSourcesAfterSave;
        DeleteSources.IsEnabled = !model.IsSaving;
        SplitButton.Content = model.SplitLabel;
        DeleteButton.Content = model.DeleteLabel;
        RangePart.Visibility = model.SelectedNote is not null ? Visibility.Visible : Visibility.Collapsed;
        RangeLabel.Text = model.SelectedNote?.Label ?? "";
        ImageButton.IsEnabled = model.CanEdit;
        SplitButton.IsEnabled = model.SplitCommand.CanExecute(null);
        DeleteButton.IsEnabled = model.DeleteCommand.CanExecute(null);
        UndoButton.IsEnabled = model.UndoCommand.CanExecute(null);
        RedoButton.IsEnabled = model.RedoCommand.CanExecute(null);
        SaveButton.IsEnabled = model.SaveCommand.CanExecute(null);
        SaveManyButton.IsEnabled = model.SaveManyCommand.CanExecute(null);
        // Nút chính là Lưu video khi có chỗ sửa chưa lưu
        SaveButton.Style = (Style)FindResource(model.IsDirty ? "Primary" : typeof(Button));
        PlayButton.IsEnabled = !model.IsSaving;
    }

    private void PlayOrPause(object sender, RoutedEventArgs e)
    {
        if (Shot is null) return;
        if (_playing)
        {
            Media.Pause();
            _playing = false;
            _timer.Stop();
            // Dừng lại thì mở khung hình tại vạch đỏ để vẽ chú thích
            Model?.OpenFrame();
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
            model.OpenFrame();
        }
        ShowPlay("Phát lại");
        UpdateNotesView();
        Refresh();
    }

    private void SeekTo(TimeSpan time)
    {
        if (Model is not { } model) return;
        model.Position = time;
        _ended = false;
        if (_playing)
        {
            Load(time, keepPlaying: true);
            return;
        }
        // Đang dừng: mở khung hình tại vị trí mới để xem và vẽ chú thích
        ShowPlay("Phát");
        model.OpenFrame();
        Refresh();
    }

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
        Note.Text = $"Không phát được ở đây: {e.ErrorException.Message} Bấm Mở thư mục để mở bằng ứng dụng khác";
    }

    private void SplitHere(object sender, RoutedEventArgs e) => Model?.Split();
    private void DeleteSelected(object sender, RoutedEventArgs e) => Model?.DeleteSelected();
    private void UndoEdit(object sender, RoutedEventArgs e) => Model?.Undo();
    private void RedoEdit(object sender, RoutedEventArgs e) => Model?.Redo();
    private void SaveVideo(object sender, RoutedEventArgs e) => _ = Model?.SaveAsync();
    private void SaveMany(object sender, RoutedEventArgs e) => _ = Model?.SaveManyAsync();
    private void CancelSave(object sender, RoutedEventArgs e) => Model?.CancelSaveCommand.Execute(null);

    private void Fold(object sender, RoutedEventArgs e)
    {
        _folded = !_folded;
        Refresh();
    }

    private void OpenFolder(object sender, RoutedEventArgs e)
    {
        if (Shot is null) return;
        try
        {
            Process.Start("explorer.exe", $"/select,\"{Shot.VideoPath}\"")?.Dispose();
        }
        catch (Win32Exception ex)
        {
            Note.Text = $"Không mở được thư mục: {ex.Message}";
        }
    }
}
