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

    public TrayIcon(LauncherWindow window, LauncherState state, Action<SettingsPage?> openSettings, Action exit)
    {
        using (var stream = Application.GetResourceStream(new Uri("pack://application:,,,/FuruToolLauncher;component/Assets/app.ico")).Stream)
            _image = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Mở", null, (_, _) => window.ShowNearTray(useCursorScreen: true));
        Forms.ToolStripItem settings = menu.Items.Add("Thiết lập", null, (_, _) => openSettings(null));
        Forms.ToolStripItem admin = menu.Items.Add("Đăng nhập Admin", null, (_, _) =>
        {
            if (state.IsAdmin) state.Logout();
            else openSettings(SettingsPage.About);
        });
        menu.Items.Add(new Forms.ToolStripSeparator());
        Forms.ToolStripItem quit = menu.Items.Add("Thoát", null, (_, _) => exit());
        menu.Opening += (_, _) =>
        {
            admin.Text = state.IsAdmin ? "Đăng xuất Admin" : "Đăng nhập Admin";
            // Đang mở hộp thoại thì không đổi trang hay đăng xuất; đang phát hành thì không thoát giữa chừng
            settings.Enabled = admin.Enabled = !ComponentDispatcher.IsThreadModal;
            quit.Enabled = !PublishDialog.IsPublishing;
        };

        foreach (Forms.ToolStripItem item in menu.Items)
            if (item is Forms.ToolStripMenuItem) item.Padding = new Forms.Padding(4, 5, 4, 5);
        WindowLook.Apply(menu);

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
