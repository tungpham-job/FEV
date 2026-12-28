using System.IO;
using Fev.BugReport.Services;

namespace Fev.BugReport.Models;

/// <summary>Ảnh nhỏ của báo cáo, hiện ở danh sách. Image là null khi chưa có ảnh hoặc không chắc còn đủ vùng che.</summary>
public sealed record BugPreview(ShotImage? Image, ShotState State)
{
    /// <summary>Đọc từ đĩa, gọi được từ luồng nền. Lỗi đọc thì để trống, không ném ra ngoài.</summary>
    public static BugPreview Load(string folder)
    {
        try
        {
            return ShotStore.List(folder).FirstOrDefault() is { } shot ? Of(shot, shot.State) : new BugPreview(null, ShotState.Empty);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new BugPreview(null, ShotState.Empty);
        }
    }

    public static BugPreview Of(Shot shot, ShotState state) => new(shot.EditUnreadable ? null : shot.Thumbnail, state);
}
