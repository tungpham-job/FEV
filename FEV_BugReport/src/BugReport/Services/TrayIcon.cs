using System.Windows;
using Fev.BugReport.Capture;
using Fev.BugReport.Models;
using Forms = System.Windows.Forms;

namespace Fev.BugReport.Services;

/// <summary>Biểu tượng ở khay hệ thống, giữ ứng dụng sẵn sàng khi cửa sổ đã đóng.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Dictionary<CaptureMode, Forms.ToolStripMenuItem> _captureItems = [];

    public TrayIcon(Action open, Action<CaptureMode> capture, Action exit)
    {
        var menu = new Forms.ContextMenuStrip();
        foreach (var (mode, text) in new[]
        {
            (CaptureMode.Region, "Chụp vùng"),
            (CaptureMode.Window, "Chụp cửa sổ"),
            (CaptureMode.Screen, "Chụp toàn màn hình"),
            (CaptureMode.Video, "Quay/Dừng quay"),
        })
        {
            var item = new Forms.ToolStripMenuItem(text, null, (_, _) => capture(mode)) { ShowShortcutKeys = true };
            _captureItems[mode] = item;
            menu.Items.Add(item);
        }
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

    /// <summary>Menu của các mục quay chụp, để kiểm thử.</summary>
    public IReadOnlyDictionary<CaptureMode, Forms.ToolStripMenuItem> CaptureItems => _captureItems;

    /// <summary>
    /// Hiện phím tắt bên phải các mục quay chụp, theo Cài đặt. Phím để trống (đã tắt) thì không hiện;
    /// phím Windows không cho đăng ký (ứng dụng khác đang dùng, hoặc không hợp lệ) thì kèm "(không dùng được)".
    /// </summary>
    public void ShowHotkeys(AppSettings settings, Func<CaptureMode, bool> isActive)
    {
        foreach (var (mode, item) in _captureItems)
        {
            var key = (mode switch
            {
                CaptureMode.Region => settings.HotkeyRegion,
                CaptureMode.Window => settings.HotkeyWindow,
                CaptureMode.Screen => settings.HotkeyScreen,
                _ => settings.HotkeyVideo,
            } ?? "").Trim();
            item.ShortcutKeyDisplayString = key.Length == 0 ? "" : isActive(mode) ? key : $"{key} (không dùng được)";
        }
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
