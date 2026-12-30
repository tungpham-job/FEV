namespace Fev.BugReport.Models;

/// <summary>Tên thao tác ghi ở cột "Thao tác" của nhật ký. Dòng của bản cũ có thể còn "Tải về", "Lưu đè".</summary>
public static class LogActions
{
    public const string SaveNew = "Lưu mới";
    public const string OpenToEdit = "Mở để sửa";
    public const string SaveEdit = "Lưu sửa";
    public const string SaveAsNew = "Lưu thành báo cáo mới";
    public const string Delete = "Xoá";
    public const string UndoDelete = "Hoàn tác xoá";
    public const string Assign = "Phân công";


    public static string[] All { get; } = [SaveNew, OpenToEdit, SaveEdit, SaveAsNew, Delete, UndoDelete, Assign];
}
