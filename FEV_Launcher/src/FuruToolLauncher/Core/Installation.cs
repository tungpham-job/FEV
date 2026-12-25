using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace FuruToolLauncher.Core;

/// <summary>Bản launcher do bộ cài đặt vào máy; bản chạy từ thư mục build thì không tự khởi động và không tự cập nhật.</summary>
public static class Installation
{
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    /// <summary>Phải khớp với installer\FuruToolLauncher.iss.</summary>
    public const string RunValue = "FuruToolLauncher";

    public static string Folder { get; } = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);

    /// <summary>Nơi bộ cài đặt launcher; phải khớp với DefaultDirName trong installer\FuruToolLauncher.iss.</summary>
    public static string DefaultFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "FuruToolLauncher");

    /// <summary>Bộ cài luôn để file gỡ cài đặt cạnh file exe.</summary>
    public static bool IsInstalled => File.Exists(Path.Combine(Folder, "unins000.exe"));

    /// <summary>
    /// Đăng ký chạy cùng Windows cho tài khoản này, hoặc sửa lại nếu mục đó bị mất hay sai đường dẫn.
    /// Không đụng đến lựa chọn tắt trong Task Manager, vì đó là ý của người dùng.
    /// </summary>
    public static void EnsureRunsAtLogon(string exePath, string keyPath = RunKey)
    {
        try
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(keyPath);
            string command = $"\"{exePath}\"";
            if (key.GetValue(RunValue) as string == command) return;
            key.SetValue(RunValue, command);
            Log.Write($"Đã đăng ký chạy cùng Windows: {command}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Log.Write("Không đăng ký được chạy cùng Windows", ex);
        }
    }

    /// <summary>Chờ các tiến trình khác chạy từ cùng file exe kết thúc, để bộ cài thay được file.</summary>
    public static void WaitForOthers(TimeSpan timeout)
    {
        var clock = Stopwatch.StartNew();
        using Process self = Process.GetCurrentProcess();
        foreach (Process other in Process.GetProcessesByName(self.ProcessName))
        {
            using (other)
            {
                try
                {
                    if (other.Id == self.Id || other.SessionId != self.SessionId) continue;
                    if (!string.Equals(other.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) continue;
                    TimeSpan left = timeout - clock.Elapsed;
                    if (left > TimeSpan.Zero) other.WaitForExit(left);
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // Tiến trình vừa kết thúc
                }
            }
        }
    }
}