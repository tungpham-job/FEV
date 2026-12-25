using System.IO;
using System.Windows;
using System.Windows.Controls;
using FuruToolLauncher.Core;
using Microsoft.Win32;

namespace FuruToolLauncher.UI;

/// <summary>Trang Hệ thống: chạy cùng Windows, các thư mục trên máy này và mật khẩu admin.</summary>
public partial class SystemPage : UserControl, IRefreshable
{
    private readonly LauncherState _state;

    public SystemPage(LauncherState state)
    {
        _state = state;
        InitializeComponent();
        Refresh();
    }

    public void Refresh()
    {
        StartupBox.IsChecked = _state.Session?.Draft.RunAtStartup ?? true;
        AppFolderBox.Text = _state.Store.AppFolder;
        SourceFolderBox.Text = _state.SourceFolder;
    }

    private void OnStartup(object sender, RoutedEventArgs e)
    {
        _state.FlushSave();
        if (Dialogs.Run(this, () => _state.Session?.SetRunAtStartup(StartupBox.IsChecked == true))) _state.NotifyChanged();
    }

    private void OnPickAppFolder(object sender, RoutedEventArgs e)
    {
        Window owner = Window.GetWindow(this)!;
        if (PickFolder(owner, "Chọn thư mục ứng dụng", _state.Store.AppFolder) is not { } folder || folder == _state.Store.AppFolder) return;
        bool saved = true;
        if (Dialogs.Run(this, () => saved = _state.ChangeAppFolder(folder)) && !saved) ShowNotSaved(owner);
    }

    private void OnPickSourceFolder(object sender, RoutedEventArgs e) => PickSourceFolder(Window.GetWindow(this)!, _state);

    /// <summary>Trả về true nếu đã đổi thư mục nguồn.</summary>
    public static bool PickSourceFolder(Window owner, LauncherState state)
    {
        if (PickFolder(owner, "Chọn thư mục nguồn", state.SourceFolder) is not { } folder || folder == state.SourceFolder) return false;
        if (!state.ChangeSourceFolder(folder)) ShowNotSaved(owner);
        return true;
    }

    private static void ShowNotSaved(Window owner) =>
        Dialogs.ShowError(owner, "Đã đổi thư mục nhưng không lưu được. Thay đổi chỉ có hiệu lực đến khi thoát launcher.");

    private static string? PickFolder(Window owner, string title, string current)
    {
        var dialog = new OpenFolderDialog { Title = title };
        if (Directory.Exists(current)) dialog.InitialDirectory = current;
        return dialog.ShowDialog(owner) == true ? Path.TrimEndingDirectorySeparator(dialog.FolderName) : null;
    }

    private async void OnChangePassword(object sender, RoutedEventArgs e)
    {
        if (_state.Session is not { } session) return;
        string password = NewPassword.Password;
        PasswordError.Text = password != RepeatPassword.Password ? "Hai mật khẩu không giống nhau."
            : password.Length < AdminPassword.MinLength ? $"Mật khẩu cần ít nhất {AdminPassword.MinLength} ký tự." : "";
        if (PasswordError.Text.Length > 0) return;

        _state.FlushSave();
        Window owner = Window.GetWindow(this)!;
        owner.IsEnabled = false;
        bool ok = await Dialogs.RunAsync(this, () => Task.Run(() => session.SetPassword(password)));
        owner.IsEnabled = true;
        if (!ok) return;
        NewPassword.Clear();
        RepeatPassword.Clear();
        PasswordHint.Text = "Đã đổi mật khẩu trong bản nháp. Mật khẩu mới có hiệu lực sau khi phát hành.";
        _state.NotifyChanged();
    }
}
