using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace FuruToolLauncher.Core;

/// <summary>Nội dung của file shortcut (.lnk). Chỉ để hiển thị và lấy icon; khi mở tool, Windows tự chạy shortcut.</summary>
/// <param name="Target">File hoặc thư mục được mở; rỗng với shortcut đặc biệt của Windows.</param>
/// <param name="IconFile">File chứa icon, mặc định là <paramref name="Target"/>.</param>
public sealed record Shortcut(string Target, string Arguments, string IconFile, int IconIndex)
{
    private const int MaxText = 1024;

    public static bool IsShortcut(string path) => Path.GetExtension(path).Equals(".lnk", StringComparison.OrdinalIgnoreCase);

    /// <summary>Trả về null nếu không đọc được.</summary>
    public static Shortcut? Read(string path)
    {
        object? link = null;
        try
        {
            link = new ShellLink();
            ((IPersistFile)link).Load(path, 0);
            var info = (IShellLinkW)link;
            var text = new StringBuilder(MaxText);
            info.GetPath(text, text.Capacity, IntPtr.Zero, 0);
            string target = text.ToString();
            info.GetArguments(text, text.Capacity);
            string arguments = text.ToString();
            info.GetIconLocation(text, text.Capacity, out int index);
            string icon = Environment.ExpandEnvironmentVariables(text.ToString());
            return new Shortcut(target, arguments, icon.Length > 0 ? icon : target, index);
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            Log.Write($"Không đọc được shortcut {path}: {ex.Message}");
            return null;
        }
        finally
        {
            if (link is not null) Marshal.FinalReleaseComObject(link);
        }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    // Thứ tự các hàm phải đúng như Windows quy định, kể cả hàm không dùng
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int size, IntPtr findData, uint flags);
        void GetIDList(out IntPtr idList);
        void SetIDList(IntPtr idList);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int size);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder folder, int size);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int size);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int command);
        void SetShowCmd(int command);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int size, out int index);
    }
}
