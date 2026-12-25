using System.Windows;
using Forms = System.Windows.Forms;

namespace FuruToolLauncher.UI;

/// <summary>Icon ở khay hệ thống: bấm trái để hiện hoặc ẩn launcher, bấm phải để mở menu.</summary>
public sealed class TrayIcon : IDisposable
{
    private const string AppName = "FURU Tool Launcher";

    private readonly Forms.NotifyIcon _icon;
    private readonly System.Drawing.Icon _image;
    private bool _wasOpen;

    public TrayIcon(LauncherWindow window, Action exit)
    {
        using (var stream = Application.GetResourceStream(new Uri("pack://application:,,,/FuruToolLauncher;component/Assets/app.ico")).Stream)
            _image = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Mở", null, (_, _) => window.ShowNearTray(useCursorScreen: true));
        // Hai mục này sẽ bật khi có cửa sổ Thiết lập (bước 3 và 4)
        menu.Items.Add(new Forms.ToolStripMenuItem("Thiết lập") { Enabled = false });
        menu.Items.Add(new Forms.ToolStripMenuItem("Đăng nhập Admin") { Enabled = false });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Thoát", null, (_, _) => exit());

        _icon = new Forms.NotifyIcon { Icon = _image, Text = AppName, ContextMenuStrip = menu, Visible = true };

        // Bấm vào khay làm launcher mất focus và tự ẩn trước, nên phải nhớ trạng thái ngay lúc nhấn chuột
        _icon.MouseDown += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) _wasOpen = window.IsVisible || window.WasJustHidden;
        };
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button != Forms.MouseButtons.Left) return;
            if (_wasOpen) window.Hide();
            else window.ShowNearTray(useCursorScreen: true);
        };
    }

    public void Notify(string message) => _icon.ShowBalloonTip(8000, AppName, message, Forms.ToolTipIcon.Warning);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        _image.Dispose();
    }
}
