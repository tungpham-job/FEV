using System.IO;
using System.Windows.Threading;

namespace Fev.BugReport.Services;

/// <summary>
/// Tự lưu báo cáo hoặc ảnh đang sửa. Đồng hồ chạy từ lần sửa đầu tiên và không bị dời khi sửa tiếp,
/// nên tắt đột ngột mất nhiều nhất khoảng một giây nội dung.
/// </summary>
public sealed class AutoSaver<T> where T : class
{
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    private readonly HashSet<T> _dirty = [];
    private readonly DispatcherTimer _timer = new() { Interval = Delay };
    private readonly Action<T> _save;

    public AutoSaver(Action<T> save)
    {
        _save = save;
        _timer.Tick += (_, _) => Flush();
    }

    /// <summary>Báo kết quả sau mỗi lần lưu; null là thành công.</summary>
    public event Action<string?>? Saved;

    public void Touch(T item)
    {
        _dirty.Add(item);
        if (!_timer.IsEnabled) _timer.Start();
    }

    /// <summary>Bỏ phần chưa lưu, dùng khi chính đối tượng đó đã bị xoá.</summary>
    public void Forget(T item) => _dirty.Remove(item);

    /// <summary>Lưu ngay. Lưu không được thì giữ lại và tự thử tiếp. Trả về true khi không còn gì chưa lưu.</summary>
    public bool Flush()
    {
        _timer.Stop();
        if (_dirty.Count == 0) return true;

        string? error = null;
        foreach (var item in _dirty.ToArray())
        {
            try
            {
                _save(item);
                _dirty.Remove(item);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                error = ex.Message;
            }
        }

        _timer.Interval = error is null ? Delay : RetryDelay;
        if (error is not null) _timer.Start();
        Saved?.Invoke(error);
        return error is null;
    }
}
