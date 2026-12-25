using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>Trang Cá nhân. Mọi thay đổi có hiệu lực và được lưu ngay.</summary>
public partial class PersonalPage : UserControl, IRefreshable
{
    private const string HotkeyHint = "Bấm vào ô rồi nhấn tổ hợp phím mới, ví dụ Ctrl+Alt+L.";
    private static readonly Brush Normal = ColorMath.Frozen(ColorMath.Parse("#5D6873"));
    private static readonly Brush Error = ColorMath.Frozen(ColorMath.Parse("#B3261E"));

    private readonly LauncherState _state;
    private readonly Func<Hotkey, bool> _registerHotkey;
    private bool _loading;

    public PersonalPage(LauncherState state, Func<Hotkey, bool> registerHotkey)
    {
        _state = state;
        _registerHotkey = registerHotkey;
        InitializeComponent();
        HotkeyBox.Text = Settings.Hotkey.ToString();
        ShowHotkeyMessage(HotkeyHint, isError: false);
        Refresh();
    }

    private UserSettings Settings => _state.Settings;

    public void Refresh()
    {
        Catalog? catalog = _state.Catalog;
        CatalogTab[] tabs = [new(LauncherView.FavoritesTabId, "★ Yêu thích"), .. catalog?.Tabs ?? []];
        _loading = true;
        TabBox.ItemsSource = tabs;
        // Tab đã chọn có thể đã bị admin xóa; khi đó launcher mở tab đầu tiên của danh mục
        TabBox.SelectedValue = tabs.Any(t => t.Id == Settings.DefaultTabId) ? Settings.DefaultTabId : catalog?.Tabs[0].Id;
        TabBox.IsEnabled = catalog is not null;
        _loading = false;
    }

    public bool IsCapturing => HotkeyBox.IsKeyboardFocused;

    /// <summary>Windows chuyển phím tắt đang dùng thẳng cho launcher, nên ô nhập không tự nhận được phím này.</summary>
    public void OnCurrentHotkeyPressed() => ShowHotkeyMessage($"Bạn đang dùng phím tắt {Settings.Hotkey}.", isError: false);

    public void ApplyHotkey(ModifierKeys modifiers, Key key)
    {
        if (!Hotkey.TryCreate(modifiers, key, out Hotkey? hotkey, out string? error))
        {
            ShowHotkeyMessage(error, isError: true);
            return;
        }
        if (!_registerHotkey(hotkey))
        {
            ShowHotkeyMessage($"{hotkey} đã được Windows hoặc ứng dụng khác dùng. Vẫn giữ {Settings.Hotkey}.", isError: true);
            return;
        }
        Settings.Hotkey = hotkey;
        HotkeyBox.Text = hotkey.ToString();
        ShowHotkeyMessage($"Đã đổi phím tắt thành {hotkey}.", isError: false);
        Save();
    }

    private void OnHotkeyKeyDown(object sender, KeyEventArgs e)
    {
        Key key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            _ => e.Key,
        };
        ModifierKeys modifiers = Keyboard.Modifiers;
        // Keyboard.Modifiers không tính phím Windows
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) modifiers |= ModifierKeys.Windows;

        // Vẫn dùng Tab để sang ô khác, Alt+F4 và Esc để đóng cửa sổ
        if (key == Key.Tab || (key == Key.F4 && modifiers == ModifierKeys.Alt) || (key == Key.Escape && modifiers == ModifierKeys.None)) return;
        e.Handled = true;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        ApplyHotkey(modifiers, key);
    }

    private void OnTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || TabBox.SelectedValue is not string id) return;
        Settings.DefaultTabId = id;
        Save();
    }

    private void Save()
    {
        bool saved = Settings.Save();
        SaveMessage.Text = saved
            ? "Đã lưu. Thiết lập chỉ áp dụng cho tài khoản Windows của bạn."
            : "Không lưu được thiết lập. Thay đổi chỉ có hiệu lực đến khi thoát launcher.";
        SaveMessage.Foreground = saved ? Normal : Error;
    }

    private void ShowHotkeyMessage(string text, bool isError)
    {
        HotkeyMessage.Text = text;
        HotkeyMessage.Foreground = isError ? Error : Normal;
    }
}
