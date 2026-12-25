using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace FuruToolLauncher.Core;

public static class ToolRunner
{
    private const int ErrorCancelled = 1223;

    /// <summary>Thư mục làm việc là thư mục chứa tool, để tool dùng đường dẫn tương đối vẫn chạy đúng.</summary>
    public static ProcessStartInfo CreateStartInfo(string fullPath) => new(fullPath)
    {
        UseShellExecute = true,
        WorkingDirectory = Path.GetDirectoryName(fullPath)!,
    };

    /// <summary>Trả về null nếu mở được, hoặc nội dung lỗi để báo cho người dùng.</summary>
    public static string? Start(string fullPath)
    {
        try
        {
            using Process? process = Process.Start(CreateStartInfo(fullPath));
            return null;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            // Người dùng tự hủy ở hộp thoại xin quyền của Windows
            return null;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException)
        {
            Log.Write($"Không mở được {fullPath}", ex);
            return ex.Message;
        }
    }
}
