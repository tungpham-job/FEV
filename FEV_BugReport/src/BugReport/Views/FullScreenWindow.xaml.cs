using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Fev.BugReport.Models;
using Fev.BugReport.ViewModels;

namespace Fev.BugReport.Views;

/// <summary>
/// Xem toàn màn hình một ảnh hay video (chỉ xem): ảnh kèm hình đã vẽ, video kèm chú thích như video lưu ra.
/// ‹ › sang ảnh, video khác cùng danh sách; Esc hoặc Thoát để ra. Không ghi gì vào ảnh, video hay phần sửa.
/// </summary>
public partial class FullScreenWindow : Window
{
    private readonly IReadOnlyList<Shot> _shots;
    private readonly bool _savedOnly;
    private int _index;

    /// <param name="shots">Các ảnh, video cùng danh sách (để ‹ › đi qua).</param>
    /// <param name="index">Ảnh, video mở ra đầu tiên.</param>
    /// <param name="start">Video: mở ra tại thời điểm này (khung đang xem trước khi bấm).</param>
    /// <param name="play">Video: đang phát thì phát tiếp.</param>
    /// <param name="context">Ghi chú thêm ở hàng trên, ví dụ mã mục.</param>
    /// <param name="savedOnly">Video: chỉ phát file MP4 đã lưu, không đọc bản nháp (xem báo cáo đã lưu, giống cửa sổ Xem và Excel).</param>
    public FullScreenWindow(IReadOnlyList<Shot> shots, int index, TimeSpan start = default, bool play = false, string context = "", bool savedOnly = false)
    {
        InitializeComponent();
        _shots = shots;
        _savedOnly = savedOnly;
        ContextText.Text = context.Length > 0 ? "· " + context : "";
        Show(Math.Clamp(index, 0, Math.Max(0, shots.Count - 1)));
        Loaded += (_, _) =>
        {
            if (!Player.IsVisible) return;
            if (start > TimeSpan.Zero) Player.Seek(start);
            if (play) Player.Play();
        };
    }

    /// <summary>Video đang mở (để kiểm thử).</summary>
    public VideoPlayer VideoPlayer => Player;

    private void Show(int index)
    {
        if (_shots.Count == 0) return;
        _index = index;
        var shot = _shots[index];
        // Đóng video cũ trước, để file không bị giữ
        Player.Shot = null;
        Player.Model = null;
        NameText.Text = shot.Name;
        PositionText.Text = $"{index + 1} / {_shots.Count}";
        PrevButton.IsEnabled = index > 0;
        NextButton.IsEnabled = index < _shots.Count - 1;
        PrevButton.Visibility = NextButton.Visibility = _shots.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (shot.IsVideo)
        {
            Picture.Visibility = Visibility.Collapsed;
            Picture.Image = null;
            Player.Visibility = Visibility.Visible;
            // Báo cáo đã lưu: phát thẳng file MP4 (chú thích đã nằm trong file), bỏ qua bản nháp đi kèm
            Player.Model = _savedOnly ? null : ModelOf(shot);
            Player.Shot = shot;
        }
        else
        {
            Player.Visibility = Visibility.Collapsed;
            Picture.Visibility = Visibility.Visible;
            Picture.Image = shot.LoadFull();
            Picture.State = shot.State;
        }
    }

    /// <summary>Phần sửa của video (đọc bản nháp nếu có), để phát đúng như video sẽ lưu ra. Không đọc được thì phát thẳng file.</summary>
    private static VideoEditViewModel? ModelOf(Shot shot)
    {
        try
        {
            return new VideoEditViewModel(shot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private void Prev(object sender, RoutedEventArgs e) { if (_index > 0) Show(_index - 1); }

    private void Next(object sender, RoutedEventArgs e) { if (_index < _shots.Count - 1) Show(_index + 1); }

    private void Exit(object sender, RoutedEventArgs e) => Close();

    /// <summary>Chỉ có Esc để thoát; không thêm phím tắt khác.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape || e.IsRepeat) return;
        e.Handled = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        Player.Shot = null;
        Player.Model = null;
        base.OnClosing(e);
    }

    /// <summary>Mở toàn màn hình cho ảnh, video đang xem của một trình phát hoặc khung ảnh; trình phát đang phát thì tạm dừng.</summary>
    /// <param name="savedOnly">Video chỉ phát file MP4 đã lưu (cửa sổ Xem báo cáo đã lưu).</param>
    public static void Open(Window? owner, IReadOnlyList<Shot> shots, Shot current, VideoPlayer? from = null, string context = "", bool savedOnly = false)
    {
        var index = Math.Max(0, IndexOf(shots, current));
        var play = from?.IsPlaying == true;
        var start = from?.CurrentPosition ?? TimeSpan.Zero;
        from?.Pause();
        Present(new FullScreenWindow(shots, index, start, play, context, savedOnly) { Owner = owner });
    }

    /// <summary>Cách hiện cửa sổ; kiểm thử thay bằng hiện ngoài màn hình để không che màn hình người dùng.</summary>
    public static Action<FullScreenWindow> Present { get; set; } = window => window.Show();

    private static int IndexOf(IReadOnlyList<Shot> shots, Shot shot)
    {
        for (var i = 0; i < shots.Count; i++) if (ReferenceEquals(shots[i], shot)) return i;
        return -1;
    }
}
