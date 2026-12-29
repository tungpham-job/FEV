using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Fev.BugReport.Capture;
using Fev.BugReport.Models;
using Microsoft.Win32;

namespace Fev.BugReport.Views;

public partial class SettingsWindow : Window
{
    /// <summary>Nơi thư mục công cụ của công ty được đồng bộ về mỗi máy.</summary>
    private const string ManualPath = @"C:\tool\FURU_TOOLS\_SysApps\FEV_BugReport\Manual.html";

    private readonly Func<AppSettings, string?> _apply;
    private readonly AppSettings _settings;

    public SettingsWindow(AppSettings settings, Func<AppSettings, string?> apply)
    {
        _apply = apply;
        _settings = settings;
        InitializeComponent();
        PathBox.Text = settings.LocalPath;
        SharedBox.Text = AppSettings.SharedRoot;
        SharedState.Text = Directory.Exists(AppSettings.SharedRoot) ? "● Đã kết nối" : "○ Chưa kết nối";
        SharedNote.Text = $"Cố định, không đổi được. Nhật ký lưu, sửa, xoá báo cáo ghi ở {System.IO.Path.Combine(AppSettings.SharedRoot, "Log")}.";
        RegionBox.Text = settings.HotkeyRegion;
        WindowBox.Text = settings.HotkeyWindow;
        ScreenBox.Text = settings.HotkeyScreen;
        VideoBox.Text = settings.HotkeyVideo;
        CursorBox.ItemsSource = RecordLook.CursorTexts;
        CursorBox.SelectedIndex = Math.Clamp((int)settings.RecordCursor, 0, RecordLook.CursorTexts.Length - 1);
        ClickBox.ItemsSource = RecordLook.ClickTexts;
        ClickBox.SelectedIndex = settings.RecordClicks ? 1 : 0;
    }

    private void CatchHotkey(object sender, KeyEventArgs e)
    {
        var key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            _ => e.Key,
        };
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
            return;
        var box = (TextBox)sender;
        var modifiers = Keyboard.Modifiers;
        if (modifiers is ModifierKeys.None or ModifierKeys.Shift && key is Key.Tab or Key.Escape or Key.Enter) return;

        e.Handled = true;
        if (modifiers == ModifierKeys.None && key is Key.Delete or Key.Back)
        {
            box.Text = "";
            ShowError(null);
            return;
        }
        var hotkey = new Hotkey(modifiers, key);
        if (hotkey.IsAllowed) box.Text = hotkey.ToString();
        ShowError(hotkey.IsAllowed ? null : Hotkey.Rule);
    }

    private void ShowError(string? text)
    {
        ErrorText.Text = text ?? "";
        ErrorText.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
    }


    private void Browse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Chọn nơi lưu báo cáo" };
        if (Directory.Exists(PathBox.Text)) dialog.InitialDirectory = PathBox.Text;
        if (dialog.ShowDialog(this) == true) PathBox.Text = dialog.FolderName;
    }

    private void OpenManual(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(ManualPath))
        {
            ShowError($"Không tìm thấy hướng dẫn ở {ManualPath}");
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(ManualPath) { UseShellExecute = true })?.Dispose();
            ShowError(null);
        }
        catch (Win32Exception ex)
        {
            ShowError($"Không mở được hướng dẫn: {ex.Message}");
        }
    }

    private void Save(object sender, RoutedEventArgs e)
    {
        // Giữ nguyên các thông tin báo cáo đã nhớ, chỉ đổi những gì có trên cửa sổ này
        var error = _apply(_settings with
        {
            LocalPath = PathBox.Text.Trim(),
            HotkeyRegion = RegionBox.Text,
            HotkeyWindow = WindowBox.Text,
            HotkeyScreen = ScreenBox.Text,
            HotkeyVideo = VideoBox.Text,
            RecordCursor = (RecordCursor)Math.Max(0, CursorBox.SelectedIndex),
            RecordClicks = ClickBox.SelectedIndex == 1,
        });
        if (error is null)
        {
            DialogResult = true;
            return;
        }
        ShowError(error);
    }
}
