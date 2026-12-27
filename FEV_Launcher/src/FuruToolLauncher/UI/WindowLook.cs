using System.Windows;
using System.Windows.Interop;
using FuruToolLauncher.Core;
using Forms = System.Windows.Forms;

namespace FuruToolLauncher.UI;

/// <summary>Phần giao diện do Windows vẽ: thanh tiêu đề và menu ở khay hệ thống.</summary>
public static class WindowLook
{
    /// <summary>Cho cửa sổ theo chế độ sáng tối của Windows, kể cả thanh tiêu đề. Windows 10 không đổi được màu riêng của thanh tiêu đề, chỉ đổi sáng tối.</summary>
    public static void Apply(Window window)
    {
        Theme.Attach(window, () => PaintCaption(window));
        window.SourceInitialized += (_, _) => PaintCaption(window);
    }

    private static void PaintCaption(Window window)
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        int dark = Theme.IsDark ? 1 : 0;
        int caption = System.Drawing.ColorTranslator.ToWin32(Get("Caption")), text = System.Drawing.ColorTranslator.ToWin32(Get("Ink"));
        _ = NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        _ = NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_CAPTION_COLOR, ref caption, sizeof(int));
        _ = NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_TEXT_COLOR, ref text, sizeof(int));
    }

    private static System.Drawing.Color Get(string key)
    {
        System.Windows.Media.Color color = Theme.Get(key);
        return System.Drawing.Color.FromArgb(color.R, color.G, color.B);
    }

    /// <summary>Gọi sau khi đã thêm đủ mục.</summary>
    public static void Apply(Forms.ContextMenuStrip menu)
    {
        menu.ShowImageMargin = false;
        menu.Renderer = new MenuRenderer();
        void Paint() => (menu.BackColor, menu.ForeColor) = (Get("CardBack"), Get("Ink"));
        Paint();
        Theme.Changed += Paint;
        menu.Disposed += (_, _) => Theme.Changed -= Paint;
        menu.Font = new System.Drawing.Font("Arial", 10.5f);
        menu.Padding = new Forms.Padding(0, 4, 0, 4);
        foreach (Forms.ToolStripItem item in menu.Items)
            if (item is Forms.ToolStripMenuItem) item.Padding = new Forms.Padding(8, 6, 8, 6);
        menu.HandleCreated += (_, _) =>
        {
            int corner = NativeMethods.DWMWCP_ROUNDSMALL;
            _ = NativeMethods.DwmSetWindowAttribute(menu.Handle, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
        };
    }

    /// <summary>Tự vẽ để chữ nằm giữa dòng và mục đang chọn giống menu chuột phải trên tool.</summary>
    private sealed class MenuRenderer : Forms.ToolStripRenderer
    {
        private static int Scale(Forms.ToolStripItem item, int value) => value * item.Owner!.DeviceDpi / 96;

        /// <summary>Mục có thể rộng hơn menu, nên canh lề phải theo menu.</summary>
        private static int VisibleWidth(Forms.ToolStripItem item) => Math.Min(item.Width, item.Owner!.Width - item.Bounds.X);

        protected override void OnRenderToolStripBackground(Forms.ToolStripRenderEventArgs e) => e.Graphics.Clear(Get("CardBack"));

        protected override void OnRenderToolStripBorder(Forms.ToolStripRenderEventArgs e)
        {
            using var pen = new System.Drawing.Pen(Get("Line"));
            e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(Forms.ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            int gap = Scale(e.Item, 4), size = Scale(e.Item, 8);
            int right = VisibleWidth(e.Item) - gap - size - 1, bottom = e.Item.Height - size - 1;
            using var path = new System.Drawing.Drawing2D.GraphicsPath();
            path.AddArc(gap, 0, size, size, 180, 90);
            path.AddArc(right, 0, size, size, 270, 90);
            path.AddArc(right, bottom, size, size, 0, 90);
            path.AddArc(gap, bottom, size, size, 90, 90);
            path.CloseFigure();
            using var brush = new System.Drawing.SolidBrush(Get("Soft"));
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.FillPath(brush, path);
        }

        protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
        {
            int left = Scale(e.Item, 16);
            e.TextRectangle = new System.Drawing.Rectangle(left, 0, e.Item.Width - left, e.Item.Height);
            e.TextFormat = Forms.TextFormatFlags.Left | Forms.TextFormatFlags.VerticalCenter | Forms.TextFormatFlags.SingleLine | Forms.TextFormatFlags.NoPadding;
            // Mục đang tắt: tự chọn màu, vì màu xám của Windows khó đọc trên nền tối
            Forms.TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, Get(e.Item.Enabled ? "Ink" : "Faint"), e.TextFormat);
        }

        protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e)
        {
            int gap = Scale(e.Item, 8), y = e.Item.Height / 2;
            using var pen = new System.Drawing.Pen(Get("Line"));
            e.Graphics.DrawLine(pen, gap, y, VisibleWidth(e.Item) - gap, y);
        }
    }
}
