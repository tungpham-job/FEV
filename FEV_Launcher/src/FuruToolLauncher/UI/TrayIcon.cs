using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace FuruToolLauncher.UI;

/// <summary>Icon ở khay hệ thống: bấm trái để hiện hoặc ẩn launcher, bấm phải để mở menu.</summary>
public sealed class TrayIcon : IDisposable
{
    private const string AppName = "FURU Tool Launcher";

    private readonly Forms.NotifyIcon _icon;
    private readonly System.Drawing.Icon _image;
    private bool _wasOpen;

    public TrayIcon(LauncherWindow window, LauncherState state, Action openSettings, Action exit)
    {
        using (var stream = Application.GetResourceStream(new Uri("pack://application:,,,/FuruToolLauncher;component/Assets/app.ico")).Stream)
            _image = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Mở", null, (_, _) => window.ShowNearTray());
        Forms.ToolStripItem settings = menu.Items.Add("Thiết lập", null, (_, _) => openSettings());
        Forms.ToolStripItem logout = menu.Items.Add("Đăng xuất", null, (_, _) => state.Logout());
        menu.Items.Add(new Forms.ToolStripSeparator());
        Forms.ToolStripItem quit = menu.Items.Add("Thoát", null, (_, _) => exit());
        menu.Opening += (_, _) =>
        {
            logout.Available = state.IsAdmin;
            // Đang mở hộp thoại thì không đổi trang hay đăng xuất; đang phát hành thì không thoát giữa chừng
            settings.Enabled = logout.Enabled = !ComponentDispatcher.IsThreadModal;
            quit.Enabled = !PublishDialog.IsPublishing;
        };

        WindowLook.Apply(menu);

        _icon = new Forms.NotifyIcon { Icon = _image, Text = AppName, ContextMenuStrip = menu, Visible = true };

        // Bấm vào khay làm launcher mất focus và tự ẩn trước, nên phải nhớ trạng thái ngay lúc nhấn chuột
        _icon.MouseDown += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) _wasOpen = window.IsOpen || window.WasJustHidden;
        };
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button != Forms.MouseButtons.Left) return;
            if (_wasOpen) window.Dismiss();
            else window.ShowNearTray();
        };
    }

    public void Notify(string message, bool warning = true) =>
        _icon.ShowBalloonTip(8000, AppName, message, warning ? Forms.ToolTipIcon.Warning : Forms.ToolTipIcon.Info);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        _image.Dispose();
    }
}
