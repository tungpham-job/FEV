using System.IO;
using System.Windows.Media.Imaging;
using Fev.PdfUtility.Mvvm;

namespace Fev.PdfUtility.Models;

/// <summary>Một trang hiện trong danh sách: trạng thái hiện tại, ảnh thu nhỏ, số thứ tự và phần vẽ thêm.</summary>
public sealed class PageItem(PageState state) : ObservableObject
{
    private PageState _state = state;
    private BitmapSource? _thumbnail;
    private int _number;
    private PageOverlay? _overlay;

    public int Id => _state.Id;

    public PageState State
    {
        get => _state;
        set
        {
            if (!Set(ref _state, value)) return;
            // Vùng "xoá chữ" đổi thì ảnh nét cũ còn chữ đã xoá
            if (!SharpKey.StartsWith(value.EraseKey + "@", StringComparison.Ordinal)) Sharp = null;
            Raise(nameof(SizeName));
            Raise(nameof(Changes));
            Raise(nameof(Badge));
            Raise(nameof(Details));
        }
    }

    /// <summary>Ảnh trang nguồn như khi xem (chưa cắt, chưa xoay thêm). Null khi chưa vẽ xong hoặc là trang trắng.</summary>
    public BitmapSource? Thumbnail { get => _thumbnail; set => Set(ref _thumbnail, value); }

    /// <summary><see cref="PageState.EraseKey"/> lúc vẽ <see cref="Thumbnail"/>, để biết ảnh còn đúng không.</summary>
    public string ThumbnailKey { get; set; } = "";

    private BitmapSource? _sharp;

    /// <summary>Ảnh nét hơn <see cref="Thumbnail"/>, chỉ có cho trang đang thấy khi phóng to ở chế độ Lưới.</summary>
    public BitmapSource? Sharp { get => _sharp; set => Set(ref _sharp, value); }

    /// <summary>"EraseKey@độ rộng" lúc vẽ <see cref="Sharp"/>.</summary>
    public string SharpKey { get; set; } = "";

    public int Number { get => _number; set => Set(ref _number, value); }

    public PageOverlay? Overlay
    {
        get => _overlay;
        set
        {
            if (!Set(ref _overlay, value)) return;
            Raise(nameof(Changes));
            Raise(nameof(Details));
        }
    }

    private const string HeaderFooterChange = "Header/Footer";

    public string FileName => _state.SourcePath is { } path ? Path.GetFileNameWithoutExtension(path) : "";

    /// <summary>Dòng chữ nhỏ dưới trang: khổ của trang kết quả (A4 dọc, A3 ngang…).</summary>
    public string SizeName => (_state.IsBlank ? "Trắng · " : "") + Papers.ShortName(PageLayout.Of(_state).Final);

    /// <summary>Các thay đổi so với trang gốc, hiện thành nhãn trên góc trang: "Vùng in", "71%", "↻ 90°", "Header/Footer".</summary>
    public IReadOnlyList<string> Changes
    {
        get
        {
            var list = new List<string>();
            if (_state.Crop is { } crop)
            {
                if (!crop.IsFull) list.Add("Vùng in");
                var percent = Math.Round(PageLayout.Of(_state).Scale * 100);
                if (percent != 100) list.Add($"{percent}%");
                else if (crop.IsFull) list.Add("Đổi khổ");
            }
            if (_state.Rotation != 0) list.Add($"↻ {_state.Rotation}°");
            if (_state.HasMasks) list.Add("Che");
            // Trang có chữ Header / Footer, hoặc trang gốc đã thu nhỏ / dời / xoá mép
            if (_overlay is { } o && (o.Shift is not null || o.Texts.Any(t => t.Length > 0))) list.Add(HeaderFooterChange);
            return list;
        }
    }

    /// <summary>Mô tả đầy đủ khổ giấy, vùng in và góc xoay: "Nửa phải → A4 dọc · ↻90°".</summary>
    public string Badge
    {
        get
        {
            var source = Papers.ShortName(_state.SourceSize);
            var text = _state.Crop switch
            {
                null => source,
                { IsFull: true, Output: { } output } => $"{source.Split(' ')[0]} → {Papers.Name(output)}",
                { Output: { } output } c => $"{c.Name} → {Papers.Name(output)}",
                { } c => $"{c.Name} ({Papers.ShortName(c.Area.Size)})",
            };
            if (_state.IsBlank) text = "Trắng · " + text;
            return _state.Rotation == 0 ? text : $"{text} · ↻{_state.Rotation}°";
        }
    }

    /// <summary>Gợi ý khi rê chuột: kích thước thật của trang và file nguồn.</summary>
    public string Details =>
        (Changes.Any(c => c != HeaderFooterChange) ? Badge + "\n" : "") +
        $"Khổ gốc {Math.Round(_state.SourceSize.Width / Papers.Mm)}×{Math.Round(_state.SourceSize.Height / Papers.Mm)} mm" +
        (_state.SourcePath is { } path ? $"\nFile: {Path.GetFileName(path)}\nTrang {_state.SourceIndex + 1} trong file đó" : "\nTrang trắng");

    private string _sourceLabel = "";
    private string _sourceColor = "#00000000";

    /// <summary>Tên file nguồn, chỉ có khi tài liệu ghép từ nhiều file (một file thì để trống).</summary>
    public string SourceLabel { get => _sourceLabel; set { Set(ref _sourceLabel, value); Raise(nameof(HasSourceLabel)); } }

    public bool HasSourceLabel => _sourceLabel.Length > 0;

    /// <summary>Màu chấm phân biệt từng file nguồn.</summary>
    public string SourceColor { get => _sourceColor; set => Set(ref _sourceColor, value); }
}
