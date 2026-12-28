using System.Runtime.InteropServices;
using Fev.BugReport.Models;
using Microsoft.Win32;

namespace Fev.BugReport.Services;

/// <summary>Lấy thông tin máy để điền sẵn vào báo cáo.</summary>
public static partial class EnvironmentProbe
{
    public static EnvironmentSnapshot Capture() => new(WindowsName(), PrimaryDisplay(), "", "", System.Environment.MachineName);

    private static string WindowsName()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        var name = key?.GetValue("ProductName") as string ?? "Windows";
        var build = System.Environment.OSVersion.Version.Build;
        // Registry vẫn ghi "Windows 10" trên Windows 11
        if (build >= 22000) name = name.Replace("Windows 10", "Windows 11");
        var version = key?.GetValue("DisplayVersion") as string;
        return string.IsNullOrEmpty(version) ? $"{name} (build {build})" : $"{name} {version} (build {build})";
    }

    private static string PrimaryDisplay()
    {
        var screen = GetDC(0);
        try
        {
            const int desktopHorzRes = 118, desktopVertRes = 117;
            var scale = (int)Math.Round(GetDpiForSystem() / 96.0 * 100);
            return $"{GetDeviceCaps(screen, desktopHorzRes)} × {GetDeviceCaps(screen, desktopVertRes)} ở {scale}%";
        }
        finally
        {
            _ = ReleaseDC(0, screen);
        }
    }

    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
    [DllImport("gdi32.dll")] private static extern int GetDeviceCaps(nint dc, int index);
}
