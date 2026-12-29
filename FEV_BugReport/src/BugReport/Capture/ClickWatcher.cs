using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Fev.BugReport.Capture;

/// <summary>Một lần bấm chuột: lúc bấm (theo đồng hồ của <see cref="ClickWatcher"/>), vị trí trên màn hình, nút phải hay trái.</summary>
public readonly record struct MouseClick(TimeSpan At, int X, int Y, bool Right);

/// <summary>
/// Theo dõi click chuột trong lúc quay bằng cách hỏi Windows trạng thái nút chuột khoảng mỗi 10 mili giây,
/// trên luồng riêng. Không cài móc chuột toàn hệ thống, để phần mềm diệt virus không chặn.
/// Nút trái, phải theo cài đặt đổi nút chuột của Windows (người thuận tay trái).
/// </summary>
public sealed class ClickWatcher : IDisposable
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Func<(bool Left, bool Right)> _buttons;
    private readonly Func<(int X, int Y)> _position;
    private readonly List<MouseClick> _clicks = [];
    private readonly Lock _lock = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Thread? _thread;
    private bool _left, _right;

    /// <param name="buttons">Kiểm thử thay trạng thái nút; null là hỏi Windows và tự chạy luồng theo dõi.</param>
    public ClickWatcher(Func<(bool Left, bool Right)>? buttons = null, Func<(int X, int Y)>? position = null)
    {
        _buttons = buttons ?? ReadButtons;
        _position = position ?? ScreenGrabber.Cursor;
        if (buttons is not null) return;
        _thread = new Thread(Run) { IsBackground = true, Name = "FEV_BugReport_Clicks" };
        _thread.Start();
    }

    public TimeSpan Now => _clock.Elapsed;

    /// <summary>Hỏi trạng thái nút một lần; nút vừa chuyển sang được bấm thì ghi một lần click.</summary>
    public void Poll()
    {
        var (left, right) = _buttons();
        if ((left && !_left) || (right && !_right))
        {
            var (x, y) = _position();
            lock (_lock)
            {
                if (left && !_left) _clicks.Add(new MouseClick(Now, x, y, false));
                if (right && !_right) _clicks.Add(new MouseClick(Now, x, y, true));
            }
        }
        (_left, _right) = (left, right);
    }

    /// <summary>Các click còn đang hiện (chưa quá <paramref name="life"/>); click cũ hơn bị bỏ.</summary>
    public List<MouseClick> Recent(TimeSpan life)
    {
        var now = Now;
        lock (_lock)
        {
            _clicks.RemoveAll(c => now - c.At >= life);
            return [.. _clicks];
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _thread?.Join(500);
        _stop.Dispose();
    }

    private void Run()
    {
        while (!_stop.IsCancellationRequested)
        {
            Poll();
            _stop.Token.WaitHandle.WaitOne(10);
        }
    }

    private static (bool Left, bool Right) ReadButtons()
    {
        const int leftButton = 0x01, rightButton = 0x02, swapButton = 23;
        var left = GetAsyncKeyState(leftButton) < 0;
        var right = GetAsyncKeyState(rightButton) < 0;
        // Đổi nút chuột: nút vật lý trái là nút phải theo nghĩa của Windows
        return GetSystemMetrics(swapButton) != 0 ? (right, left) : (left, right);
    }

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
}
