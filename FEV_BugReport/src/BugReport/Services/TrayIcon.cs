using System.Windows;
using Fev.BugReport.Capture;
using Forms = System.Windows.Forms;

namespace Fev.BugReport.Services;

/// <summary>Biểu tượng ở khay hệ thống, giữ ứng dụng sẵn sàng khi cửa sổ đã đóng.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;

    public TrayIcon(Action open, Action<CaptureMode> capture, Action exit)
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Chụp vùng", null, (_, _) => capture(CaptureMode.Region));
        menu.Items.Add("Chụp cửa sổ", null, (_, _) => capture(CaptureMode.Window));
        menu.Items.Add("Chụp toàn màn hình", null, (_, _) => capture(CaptureMode.Screen));
        menu.Items.Add("Quay video hoặc dừng quay", null, (_, _) => capture(CaptureMode.Video));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Mở Bug Report", null, (_, _) => open());
        menu.Items.Add("Thoát", null, (_, _) => exit());

        using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico")).Stream;
        _icon = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize),
            Text = "Bug Report",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) open(); };
        _icon.BalloonTipClicked += (_, _) => open();
    }

    public void Notify(string text, bool warning = false) =>
        _icon.ShowBalloonTip(5000, "Bug Report", text, warning ? Forms.ToolTipIcon.Warning : Forms.ToolTipIcon.Info);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
    }
}
