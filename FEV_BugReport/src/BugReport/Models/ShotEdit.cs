using Fev.BugReport.Capture;

namespace Fev.BugReport.Models;

public enum MarkKind { Rect, Arrow, Text, Number, Mask }

/// <summary>Viền quanh chữ. Auto là cách của bản cũ: viền trắng, chữ màu sáng thì viền tối.</summary>
public enum TextEdge { Auto, White, Black, None }

/// <summary>
/// Một hình vẽ trên ảnh, toạ độ theo điểm ảnh của ảnh gốc. Chữ dùng (X1, Y1) làm góc trái trên, số dùng làm tâm.
/// Số thứ tự không lưu mà tính từ Seq (thứ tự đặt số), rồi tới vị trí trong danh sách, cộng số bắt đầu của ảnh;
/// nên xoá một số thì các số sau tự đánh lại, còn đổi lớp thì số không đổi.
/// Color dạng #RRGGBB, để trống là màu mặc định của loại hình; Size là hệ số nhân nét hoặc cỡ chữ.
/// Các mục có sẵn giá trị mặc định để đọc được file của bản cũ.
/// </summary>
public sealed record Mark(MarkKind Kind, double X1, double Y1, double X2 = 0, double Y2 = 0, string Text = "",
    string Color = "", double Size = 1, bool IsPixel = false, TextEdge Edge = TextEdge.Auto, int Seq = 0)
{
    public Mark Shift(double x, double y) => this with { X1 = X1 + x, Y1 = Y1 + y, X2 = X2 + x, Y2 = Y2 + y };
}

/// <summary>
/// Trạng thái sửa của ảnh tại một thời điểm; Crop null là giữ cả ảnh. Không sửa mảng tại chỗ.
/// Layered: hình vẽ theo đúng thứ tự trong Marks (cuối danh sách nằm trên cùng). Bản cũ là false: vùng che luôn vẽ trước.
/// Rotation: ảnh xoay theo chiều kim đồng hồ (0, 90, 180, 270); hình vẽ và khung cắt tính trên ảnh đã xoay. File ảnh gốc không đổi.
/// </summary>
public sealed record ShotState(PixelRect? Crop, Mark[] Marks, int NumberStart = 1, bool Layered = false, int Rotation = 0)
{
    public static ShotState Empty { get; } = new(null, []);
}

/// <summary>Nội dung file .json cạnh ảnh. Ảnh PNG gốc không bao giờ bị ghi đè.</summary>
public sealed record ShotDocument(string Title, ShotState State, ShotState[] History, ShotState[]? Redo = null, double VideoSeconds = 0);
