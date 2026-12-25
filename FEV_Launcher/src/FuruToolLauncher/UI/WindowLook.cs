using System.Windows;
using System.Windows.Interop;
using FuruToolLauncher.Core;
using Forms = System.Windows.Forms;

namespace FuruToolLauncher.UI;

/// <summary>Phần giao diện do Windows vẽ: thanh tiêu đề và menu ở khay hệ thống.</summary>
public static class WindowLook
{
    /// <summary>Đổi màu thanh tiêu đề cho cùng tông với cửa sổ. Windows 10 không hỗ trợ và bỏ qua.</summary>
    public static void Apply(Window window) => window.SourceInitialized += (_, _) =>
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        int caption = System.Drawing.ColorTranslator.ToWin32(Soft), text = System.Drawing.ColorTranslator.ToWin32(Ink);
        _ = NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_CAPTION_COLOR, ref caption, sizeof(int));
        _ = NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_TEXT_COLOR, ref text, sizeof(int));
    };

    private static readonly System.Drawing.Color Soft = System.Drawing.ColorTranslator.FromHtml("#F2F4F6");
    private static readonly System.Drawing.Color Ink = System.Drawing.ColorTranslator.FromHtml("#22282E");
    private static readonly System.Drawing.Color Line = System.Drawing.ColorTranslator.FromHtml("#D8DDE2");

    public static void Apply(Forms.ContextMenuStrip menu)
    {
        menu.ShowImageMargin = false;
        menu.Renderer = new Forms.ToolStripProfessionalRenderer(new MenuColors()) { RoundedEdges = false };
        menu.BackColor = System.Drawing.Color.White;
        menu.ForeColor = Ink;
        menu.Font = new System.Drawing.Font("Arial", 10.5f);
        menu.HandleCreated += (_, _) =>
        {
            int corner = NativeMethods.DWMWCP_ROUNDSMALL;
            _ = NativeMethods.DwmSetWindowAttribute(menu.Handle, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
        };
    }

    private sealed class MenuColors : Forms.ProfessionalColorTable
    {
        public override System.Drawing.Color ToolStripDropDownBackground => System.Drawing.Color.White;
        public override System.Drawing.Color MenuBorder => Line;
        public override System.Drawing.Color MenuItemBorder => Soft;
        public override System.Drawing.Color MenuItemSelected => Soft;
        public override System.Drawing.Color MenuItemSelectedGradientBegin => Soft;
        public override System.Drawing.Color MenuItemSelectedGradientEnd => Soft;
        public override System.Drawing.Color SeparatorDark => Line;
        public override System.Drawing.Color SeparatorLight => System.Drawing.Color.White;
    }
}
