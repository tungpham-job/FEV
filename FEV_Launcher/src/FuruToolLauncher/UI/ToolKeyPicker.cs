using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>
/// Chọn phím tắt riêng cho tool: luôn là Ctrl+Alt và một chữ cái hoặc chữ số. Phím đã dùng bị gạch ngang;
/// bấm vào phím đó thì hiện lý do. Chỉ giữ lựa chọn, nơi dùng tự lưu.
/// </summary>
public sealed class ToolKeyPicker : UserControl
{
    // Tên màu trong Theme.cs
    private const string Normal = "Muted", Error = "Bad", Success = "Good";
    private const string Hint = "Phím gạch ngang là phím đã được dùng. Để trống nếu không cần.";

    private readonly DockPanel _row = new();
    private readonly Run _current = new("…") { FontWeight = FontWeights.SemiBold };
    private readonly Button _clear;
    private readonly UniformGrid _grid = new() { Columns = 12, Margin = new Thickness(0, 8, 0, 0) };
    private readonly TextBlock _message = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), MinHeight = 19 };
    private readonly Dictionary<Hotkey, string?> _conflicts = [];

    public ToolKeyPicker()
    {
        _clear = new Button { Content = "Xóa phím", Margin = new Thickness(12, 0, 0, 0) };
        _clear.Click += (_, _) => Clear();
        AutomationProperties.SetLiveSetting(_message, AutomationLiveSetting.Polite);
        DockPanel row = _row;
        row.Children.Add(new TextBlock(new Run("Ctrl + Alt + ")) { VerticalAlignment = VerticalAlignment.Center });
        ((TextBlock)row.Children[0]).Inlines.Add(_current);
        row.Children.Add(_clear);
        DockPanel.SetDock(row.Children[0], Dock.Left);
        _clear.HorizontalAlignment = HorizontalAlignment.Left;
        Content = new StackPanel { Children = { row, _grid, _message } };
    }

    /// <summary>Phím đang chọn; null là không có phím.</summary>
    public Hotkey? Value
    {
        get => _value;
        private set
        {
            _value = value;
            Paint();
        }
    }

    private Hotkey? _value;

    /// <summary>Nơi dùng tự hiện phím đang chọn và nút xóa, nên ẩn dòng đầu của bảng.</summary>
    public bool Compact
    {
        set => _row.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Vừa chọn được một phím dùng được.</summary>
    public event Action? Chosen;

    public void Clear()
    {
        Value = null;
        Show("Đã bỏ phím. Bấm Lưu để áp dụng.", Normal);
    }

    /// <param name="toolId">Tool đang đặt phím; null khi đang thêm tool mới.</param>
    public void Setup(LauncherState state, string? toolId, Hotkey? value)
    {
        if (TryFindResource("Small") is Style small) _clear.Style = small;
        _conflicts.Clear();
        _grid.Children.Clear();
        foreach (Hotkey key in Hotkey.ToolKeys)
        {
            _conflicts[key] = state.ToolKeyConflict(key, toolId);
            var text = new TextBlock { Text = key.KeyText, HorizontalAlignment = HorizontalAlignment.Center };
            var button = new Button { Content = text, Tag = key, Padding = new Thickness(0), MinHeight = 0, Height = 28, Margin = new Thickness(2) };
            AutomationProperties.SetName(button, _conflicts[key] is { } why ? $"{key}, {why}" : key.ToString());
            button.ToolTip = _conflicts[key] is { } reason ? $"{key} {reason}" : key.ToString();
            button.Click += (_, _) => Pick(key);
            _grid.Children.Add(button);
        }
        Value = value;
        Show(Hint, Normal);
    }

    private void Pick(Hotkey key)
    {
        if (_conflicts[key] is { } reason)
        {
            Show($"{key} {reason}. {(Value is null ? "Hãy chọn phím khác." : $"Vẫn giữ {Value}.")}", Error);
            return;
        }
        Value = key;
        Show($"{key} dùng được. Bấm Lưu để áp dụng.", Success);
        Chosen?.Invoke();
    }

    private void Paint()
    {
        _current.Text = Value?.KeyText ?? "…";
        _clear.IsEnabled = Value is not null;
        foreach (Button button in _grid.Children.OfType<Button>())
        {
            var key = (Hotkey)button.Tag;
            var text = (TextBlock)button.Content;
            bool used = _conflicts.GetValueOrDefault(key) is not null, chosen = key == Value;
            button.ClearValue(BackgroundProperty);
            button.ClearValue(BorderBrushProperty);
            button.ClearValue(ForegroundProperty);
            text.TextDecorations = used ? TextDecorations.Strikethrough : null;
            if (chosen)
            {
                button.SetResourceReference(BackgroundProperty, "Accent");
                button.SetResourceReference(BorderBrushProperty, "Accent");
                button.Foreground = Brushes.White;
            }
            else if (used)
            {
                button.SetResourceReference(BackgroundProperty, "LockedBack");
                button.SetResourceReference(ForegroundProperty, Normal);
            }
        }
    }

    private void Show(string text, string color)
    {
        _message.Text = text;
        _message.SetResourceReference(TextBlock.ForegroundProperty, color);
    }

    /// <summary>Lời nhắn đang hiện, dùng khi kiểm thử.</summary>
    public string Message => _message.Text;

    /// <summary>Bấm như người dùng, dùng khi kiểm thử.</summary>
    public void Press(Hotkey key) => Pick(key);
}
