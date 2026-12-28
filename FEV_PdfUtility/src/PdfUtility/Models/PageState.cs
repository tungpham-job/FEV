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
/// </summary>
public sealed record PageState(int Id, string? SourcePath, int SourceIndex, Size SourceSize, int Rotation, CropSpec? Crop)
{
    public bool IsBlank => SourcePath is null;

    /// <summary>Có cần dựng lại trang khi lưu không (vùng in, đổi khổ). Chỉ xoay thì giữ nguyên trang, sửa /Rotate.</summary>
    public bool Reshaped => Crop is not null;
}
