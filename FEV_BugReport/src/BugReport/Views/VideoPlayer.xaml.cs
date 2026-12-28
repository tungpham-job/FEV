using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Fev.BugReport.Models;

namespace Fev.BugReport.Views;

/// <summary>Xem lại video đã quay. File chỉ được mở khi bấm Phát và đóng lại khi rời đi, để xoá hay chuyển được.</summary>
public partial class VideoPlayer : UserControl
{
    public static readonly DependencyProperty ShotProperty = DependencyProperty.Register(nameof(Shot), typeof(Shot), typeof(VideoPlayer),
        new PropertyMetadata(null, (sender, _) => ((VideoPlayer)sender).Reset()));

    private const string Usual = "Video không che được, hãy xem lại trước khi gửi để không lộ thông tin nhạy cảm";
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private bool _playing;
    private bool _moving;
    private bool _ended;

    public VideoPlayer()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => ShowTime();
        IsVisibleChanged += (_, _) => Reset();
    }

    public Shot? Shot { get => (Shot?)GetValue(ShotProperty); set => SetValue(ShotProperty, value); }

    private void Reset()
    {
        _timer.Stop();
        _playing = _ended = false;
        Media.Close();
        Media.Source = null;
        Media.Visibility = Visibility.Hidden;
        Poster.Visibility = Visibility.Visible;
        ShowPlay("Phát");
        PlayButton.IsEnabled = true;
        Position.IsEnabled = false;
        Move(0);
        Note.Text = Usual;
        var video = IsVisible && Shot is { IsVideo: true } shot ? shot : null;
        Poster.Source = video?.LoadFull()?.Bitmap;
        Time.Text = video is null ? "" : $"0:00 / {video.VideoLength}";
    }

    private void PlayOrPause(object sender, RoutedEventArgs e)
    {
        if (Shot is null) return;
        if (_playing)
        {
            Media.Pause();
            _playing = false;
        }
        else
        {
            if (Media.Source is null) Media.Source = new Uri(Shot.VideoPath);
            else if (_ended) Media.Position = TimeSpan.Zero;
            Media.Play();
            _playing = true;
            _ended = false;
            _timer.Start();
        }
        ShowPlay(_playing ? "Tạm dừng" : "Phát");
    }

    private void ShowPlay(string label)
    {
        PlayButton.Content = label;
        Glyph.SetData(PlayButton, (Geometry)FindResource(_playing ? "IconPause" : "IconPlay"));
    }

    private void Opened(object sender, RoutedEventArgs e)
    {
        // Trình phát của Windows làm tròn độ dài tới giây, nên ưu tiên độ dài đo lúc quay
        var natural = Media.NaturalDuration.HasTimeSpan ? Media.NaturalDuration.TimeSpan.TotalSeconds : 1;
        Position.Maximum = Shot is { VideoSeconds: > 0 } shot ? shot.VideoSeconds : natural;
        Position.IsEnabled = true;
        Media.Visibility = Visibility.Visible;
        Poster.Visibility = Visibility.Hidden;
    }

    private void Ended(object sender, RoutedEventArgs e)
    {
        Media.Pause();
        _playing = false;
        _ended = true;
        _timer.Stop();
        ShowPlay("Phát lại");
        Move(Position.Maximum);
    }

    private void Broken(object? sender, ExceptionRoutedEventArgs e)
    {
        Reset();
        PlayButton.IsEnabled = false;
        Note.Text = $"Không phát được ở đây: {e.ErrorException.Message} Bấm Mở thư mục để mở bằng ứng dụng khác";
    }

    private void Seek(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_moving || Media.Source is null) return;
        Media.Position = TimeSpan.FromSeconds(e.NewValue);
        _ended = false;
        ShowTime();
    }

    private void ShowTime()
    {
        Move(Media.Position.TotalSeconds);
        Time.Text = $@"{Media.Position:m\:ss} / {Shot?.VideoLength}";
    }

    private void Move(double seconds)
    {
        _moving = true;
        Position.Value = seconds;
        _moving = false;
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