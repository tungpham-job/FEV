using System.Windows;

namespace Fev.PdfUtility.Models;

/// <summary>
/// Vùng in của một trang: phần <see cref="Area"/> của trang nguồn (toạ độ như khi xem, gốc trên-trái, point)
/// được đặt vừa và giữa khổ <see cref="Output"/>. Output null là trang mới giữ đúng kích thước vùng.
/// </summary>
public sealed record CropSpec(Rect Area, string Name, Paper? Output)
{
    public const string Full = "Toàn trang";
    public bool IsFull => Name == Full;
}

/// <summary>
/// Trạng thái một trang trong tài liệu đang sửa. Bất biến, nên hoàn tác chỉ cần giữ lại danh sách cũ.
/// Trang nguồn là trang <see cref="SourceIndex"/> (từ 0) của file <see cref="SourcePath"/>; trang trắng không có file.
/// <see cref="SourceSize"/> là kích thước trang nguồn như khi xem (đã tính /Rotate có sẵn trong file).
/// <see cref="Rotation"/> là góc người dùng xoay thêm, theo chiều kim đồng hồ: 0, 90, 180, 270.
/// <see cref="Masks"/> là các vùng che trên trang (toạ độ trang nguồn); null khi không che.
/// </summary>
public sealed record PageState(int Id, string? SourcePath, int SourceIndex, Size SourceSize, int Rotation, CropSpec? Crop, IReadOnlyList<PageMask>? Masks = null)
{
    public bool IsBlank => SourcePath is null;

    public bool HasMasks => Masks is { Count: > 0 };

    /// <summary>
    /// Dấu của các vùng "Xoá chữ" trên trang; rỗng khi không có. Khác nhau thì ảnh trang phải vẽ lại,
    /// vì chữ bị xoá nằm ngay trong nội dung trang.
    /// </summary>
    public string EraseKey => Masks is null ? "" : string.Join(";", Masks.Where(m => m.Method == MaskMethod.EraseText)
        .Select(m => m.Area.ToString(System.Globalization.CultureInfo.InvariantCulture)));

    /// <summary>Có cần dựng lại trang khi lưu không (vùng in, đổi khổ, che). Chỉ xoay thì giữ nguyên trang, sửa /Rotate.</summary>
    public bool Reshaped => Crop is not null || HasMasks;
}
