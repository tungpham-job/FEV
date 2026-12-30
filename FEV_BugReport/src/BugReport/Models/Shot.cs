using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows.Media.Imaging;
using Fev.BugReport.Mvvm;
using Fev.BugReport.Services;

namespace Fev.BugReport.Models;

/// <summary>Ảnh đã đọc vào bộ nhớ, có thể nhỏ hơn cỡ gốc; Width và Height luôn là cỡ gốc.</summary>
public sealed record ShotImage(BitmapSource Bitmap, int Width, int Height);

/// <summary>Một ảnh đã chụp trên đĩa cùng phần sửa của nó.</summary>
public sealed class Shot : ObservableObject
{
    public const string TimeFormat = "yyyyMMdd-HHmmss-fff";
    private const int MaxHistory = 50;

    private readonly List<ShotState> _history = [];
    private readonly List<ShotState> _redo = [];
    private ShotState _state = ShotState.Empty;
    private ShotImage? _thumbnail;
    private string _title = "";
    private int _number;
    private bool _isTicked;

    public Shot(string path)
    {
        Path = path;
        Taken = DateTime.TryParseExact(System.IO.Path.GetFileNameWithoutExtension(path), TimeFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var taken) ? taken : File.GetLastWriteTime(path);
        ReadEdit();
        IsVideo = File.Exists(VideoPath);
        // Video không có vùng che, nên hỏng phần sửa chỉ mất tiêu đề và độ dài
        if (IsVideo) EditUnreadable = false;
    }

    public string Path { get; }
    public string EditPath => System.IO.Path.ChangeExtension(Path, ".json");
    public DateTime Taken { get; }

    /// <summary>Video nằm cạnh ảnh, cùng tên; ảnh PNG khi đó là khung hình đầu dùng làm ảnh đại diện.</summary>
    public string VideoPath => System.IO.Path.ChangeExtension(Path, ".mp4");
    public bool IsVideo { get; }
    public double VideoSeconds { get; private set; }
    public string VideoLength => TimeSpan.FromSeconds(Math.Max(1, Math.Round(VideoSeconds))).ToString(@"m\:ss", CultureInfo.InvariantCulture);

    /// <summary>True khi có file phần sửa mà không đọc được: vùng che có thể đã mất, phải báo người dùng.</summary>
    public bool EditUnreadable { get; private set; }

    public ShotState State
    {
        get => _state;
        private set
        {
            var turned = value.Rotation != _state.Rotation;
            if (!Set(ref _state, value) || !turned) return;
            // Xoay ảnh: ảnh nhỏ phải đọc lại theo chiều mới
            _thumbnail = null;
            Raise(nameof(Thumbnail));
        }
    }

    public string Title
    {
        get => _title;
        set { if (Set(ref _title, value ?? "")) Raise(nameof(Name)); }
    }

    /// <summary>Thứ tự trong danh sách, bắt đầu từ 1.</summary>
    public int Number
    {
        get => _number;
        set { if (Set(ref _number, value)) Raise(nameof(Name)); }
    }

    public string Name => string.IsNullOrWhiteSpace(Title) ? $"{Kind} {Number}" : Title;
    public string Kind => IsVideo ? "Video" : "Ảnh";
    public bool IsTicked { get => _isTicked; set => Set(ref _isTicked, value); }

    /// <summary>Ảnh nhỏ chưa có hình vẽ, đọc được từ luồng nền. Null khi file hỏng.</summary>
    public ShotImage? Thumbnail => _thumbnail ??= Load(360);

    public ShotImage? LoadFull() => Load(0);

    /// <summary>Video có phần sửa chưa lưu (bản nháp): danh sách hiện nhãn "chưa lưu".</summary>
    public bool HasVideoDraft => IsVideo && File.Exists(Video.VideoEditor.DraftPath(VideoPath));

    /// <summary>Bản nháp phần sửa video vừa được tạo hoặc xoá.</summary>
    public void DraftChanged() => Raise(nameof(HasVideoDraft));

    /// <summary>
    /// Video vừa được sửa và lưu: thay ảnh đại diện bằng khung hình đầu mới, cập nhật độ dài, báo giao diện vẽ lại ảnh nhỏ.
    /// Ảnh đại diện ghi ra file tạm rồi mới thay, nên không có lúc nào thiếu ảnh.
    /// </summary>
    public void VideoSaved(BitmapSource firstFrame, TimeSpan length)
    {
        var temp = Path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(firstFrame));
            encoder.Save(stream);
        }
        File.Move(temp, Path, overwrite: true);
        VideoSeconds = length.TotalSeconds;
        _thumbnail = null;
        SaveEdit();
        Raise(nameof(Thumbnail));
        Raise(nameof(VideoSeconds));
        Raise(nameof(VideoLength));
    }

    /// <summary>Đổi trạng thái và nhớ trạng thái cũ để hoàn tác.</summary>
    public void Apply(ShotState next)
    {
        _redo.Clear();
        _history.Add(State);
        if (_history.Count > MaxHistory) _history.RemoveAt(0);
        State = next;
    }

    /// <summary>
    /// Thay trạng thái bằng một dạng khác nhưng vẽ ra y hệt, không báo thay đổi nên không ghi file;
    /// lần sửa kế tiếp sẽ lưu luôn dạng mới.
    /// </summary>
    public void Upgrade(ShotState same) => _state = same;

    /// <summary>Đổi trạng thái mà không thêm bước hoàn tác, khi đang chỉnh tiếp đúng thứ vừa đổi (bấm giữ nút tăng số).</summary>
    public void Amend(ShotState next) => State = next;

    public bool CanUndo => _history.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public bool Undo()
    {
        if (_history.Count == 0) return false;
        var previous = _history[^1];
        _history.RemoveAt(_history.Count - 1);
        _redo.Add(State);
        State = previous;
        return true;
    }

    /// <summary>Làm lại bước vừa hoàn tác. Sửa thêm gì mới thì các bước này bị bỏ.</summary>
    public bool Redo()
    {
        if (_redo.Count == 0) return false;
        var next = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _history.Add(State);
        State = next;
        return true;
    }

    public void SaveEdit() => SaveEdit(EditPath);

    /// <summary>Ghi phần sửa đang có trong bộ nhớ ra một file khác, dùng khi chép ảnh.</summary>
    public void SaveEdit(string path) => JsonFile.Write(path, new ShotDocument(Title, State, [.. _history], [.. _redo], VideoSeconds));

    public override string ToString() => Name;

    private void ReadEdit()
    {
        if (!File.Exists(EditPath) && !File.Exists(EditPath + ".bak")) return;
        try
        {
            var saved = JsonFile.Read<ShotDocument>(EditPath);
            if (saved.State?.Marks is null || saved.History is null) throw new JsonException("Thiếu nội dung");
            _title = saved.Title ?? "";
            _state = saved.State;
            VideoSeconds = saved.VideoSeconds;
            _history.AddRange(saved.History);
            // File của bản cũ chưa có phần làm lại
            _redo.AddRange(saved.Redo ?? []);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            EditUnreadable = true;
        }
    }

    private ShotImage? Load(int width)
    {
        try
        {
            using var stream = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var header = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            int fullWidth = header.PixelWidth, fullHeight = header.PixelHeight;
            stream.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            if (width > 0 && width < fullWidth) image.DecodePixelWidth = width;
            // Ảnh đã xoay (nút Xoay): trả ra ảnh đúng chiều, cỡ theo chiều mới; file gốc không đổi
            var turn = Turn.Normalize(IsVideo ? 0 : _state.Rotation);
            image.Rotation = turn switch { 90 => Rotation.Rotate90, 180 => Rotation.Rotate180, 270 => Rotation.Rotate270, _ => Rotation.Rotate0 };
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            var (shownWidth, shownHeight) = Turn.Size(fullWidth, fullHeight, turn);
            return new ShotImage(image, shownWidth, shownHeight);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException)
        {
            return null;
        }
    }
}
