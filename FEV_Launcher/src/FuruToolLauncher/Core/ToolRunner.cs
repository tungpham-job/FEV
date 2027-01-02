using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace FuruToolLauncher.Core;

public static class ToolRunner
{
    private const int ErrorCancelled = 1223;

    /// <summary>
    /// Thư mục làm việc là thư mục chứa tool, để tool dùng đường dẫn tương đối vẫn chạy đúng.
    /// Với shortcut, Windows dùng thư mục làm việc và tham số ghi trong shortcut.
    /// </summary>
    public static ProcessStartInfo CreateStartInfo(string fullPath)
    {
        var info = new ProcessStartInfo(fullPath) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(fullPath)! };
        if (Path.GetExtension(fullPath).Equals(".ps1", StringComparison.OrdinalIgnoreCase))
        {
            // Windows mở .ps1 bằng Notepad, nên phải gọi PowerShell. Bypass chỉ có tác dụng cho lần chạy này;
            // chính sách do công ty đặt bằng Group Policy vẫn được ưu tiên
            info.FileName = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            foreach (string argument in new[] { "-ExecutionPolicy", "Bypass", "-File", fullPath }) info.ArgumentList.Add(argument);
        }
        return info;
    }

    /// <summary>Dấu \ ở cuối để Windows chỉ hiểu là thư mục, không chạy nhầm file exe trùng tên nằm bên cạnh.</summary>
    public static ProcessStartInfo CreateFolderStartInfo(string folder) =>
        new(Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar) { UseShellExecute = true };

    /// <summary>Mở thư mục bằng Explorer. Có thể lâu khi ổ mạng mất kết nối, không gọi trên luồng giao diện.</summary>
    private static string? OpenFolder(string folder) => Directory.Exists(folder)
        ? Run(CreateFolderStartInfo(folder), folder)
        : "Không tìm thấy thư mục, hoặc máy này chưa kết nối được ổ đĩa đó.";

    /// <summary>Trả về null nếu mở được, hoặc nội dung lỗi để báo cho người dùng.</summary>
    public static string? Start(CatalogTool tool) => tool.IsFolder ? OpenFolder(tool.FullPath) : Start(tool.FullPath);

    /// <summary>Trả về null nếu mở được, hoặc nội dung lỗi để báo cho người dùng.</summary>
    public static string? Start(string fullPath)
    {
        // Shortcut mất file đích thì Windows không trả lỗi về, nên phải kiểm tra trước
        if (Shortcut.IsShortcut(fullPath) && Shortcut.Read(fullPath) is { IsWeb: false, Target.Length: > 0 } link && !Path.Exists(link.Target))
        {
            Log.Write($"Không mở được {fullPath}: không có {link.Target}");
            return $"Shortcut trỏ đến file không có trên máy này:\n{link.Target}";
        }

        // Với .ps1, chương trình được chạy là PowerShell nên Windows không báo thiếu file
        if (!File.Exists(fullPath)) return "Không tìm thấy file.";
        return Run(CreateStartInfo(fullPath), fullPath);
    }

    /// <summary>Chạy bản sao trong temp, giữ tham số của shortcut nếu có.</summary>
    public static ProcessStartInfo CreateStartInfo(CopyPlan plan)
    {
        ProcessStartInfo info = CreateStartInfo(plan.Copy);
        info.WorkingDirectory = plan.WorkingFolder;
        if (plan.Arguments.Length > 0)
        {
            // Tham số trong shortcut là một chuỗi sẵn, nên ghép với tham số đã có thành chuỗi
            string own = string.Join(" ", info.ArgumentList.Select(a => a.Contains(' ') ? $"\"{a}\"" : a));
            info.ArgumentList.Clear();
            info.Arguments = own.Length > 0 ? $"{own} {plan.Arguments}" : plan.Arguments;
        }
        return info;
    }

    /// <summary>Trả về null nếu mở được, hoặc nội dung lỗi để báo cho người dùng.</summary>
    public static string? Start(CopyPlan plan) => Run(CreateStartInfo(plan), plan.Copy);

    private static string? Run(ProcessStartInfo info, string fullPath)
    {
        try
        {
            using Process? process = Process.Start(info);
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
