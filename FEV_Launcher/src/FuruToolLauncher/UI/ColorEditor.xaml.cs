using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FuruToolLauncher.Core;
using Forms = System.Windows.Forms;

namespace FuruToolLauncher.UI;

/// <summary>Chọn màu theo ba cách: màu có sẵn, bảng màu hoặc mã #RRGGBB, và lấy màu trên màn hình.</summary>
public partial class ColorEditor : UserControl
{
    private string _color = "#000000";

    public ColorEditor() => InitializeComponent();

    /// <summary>Người dùng vừa chọn màu khác.</summary>
    public event EventHandler? ColorChanged;

    /// <summary>Mã #RRGGBB. Gán từ code không phát sự kiện.</summary>
    public string Color
    {
        get => _color;
        set
        {
            _color = value.ToUpperInvariant();
            HexBox.Text = _color;
            ErrorText.Text = "";
            foreach (Button swatch in Swatches.Children) MarkSelected(swatch);
        }
    }

    public void SetPresets(IEnumerable<(string Hex, string Name)> presets)
    {
        Swatches.Children.Clear();
        foreach ((string hex, string name) in presets)
        {
            var swatch = new Button
            {
                Tag = hex,
                Width = 26,
                Height = 26,
                Margin = new Thickness(0, 0, 6, 6),
                Background = ColorMath.Frozen(ColorMath.Parse(hex)),
                ToolTip = name,
            };
            System.Windows.Automation.AutomationProperties.SetName(swatch, name);
            swatch.Click += (_, _) => Choose(hex);
            MarkSelected(swatch);
            Swatches.Children.Add(swatch);
        }
    }

    private void MarkSelected(Button swatch)
    {
        bool selected = (string)swatch.Tag == _color;
        swatch.BorderBrush = ColorMath.Frozen(ColorMath.Parse(selected ? "#22282E" : "#AEB7BF"));
        swatch.BorderThickness = new Thickness(selected ? 3 : 1);
    }

    public void Choose(string hex)
    {
        Color = hex;
        ColorChanged?.Invoke(this, EventArgs.Empty);
    }

    public void CommitHex()
    {
        string text = "#" + HexBox.Text.Trim().TrimStart('#').ToUpperInvariant();
        if (text == _color)
        {
            Color = _color;
            return;
        }
        if (Catalog.IsColor(text))
        {
            Choose(text);
            return;
        }
        Color = _color;
        ErrorText.Text = "Mã màu cần có dạng #1F2937.";
    }

    private void OnHexCommit(object sender, KeyboardFocusChangedEventArgs e) => CommitHex();

    private void OnHexKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        CommitHex();
    }

    private void OnPalette(object sender, RoutedEventArgs e)
    {
        using var dialog = new Forms.ColorDialog { FullOpen = true, Color = System.Drawing.ColorTranslator.FromHtml(_color) };
        var owner = new Forms.NativeWindow();
        owner.AssignHandle(new System.Windows.Interop.WindowInteropHelper(Window.GetWindow(this)!).Handle);
        try
        {
            if (dialog.ShowDialog(owner) == Forms.DialogResult.OK)
                Choose($"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}");
        }
        finally
        {
            owner.ReleaseHandle();
        }
    }

    private void OnEyedropper(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ScreenColorPicker.Pick() is { } hex) Choose(hex);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or ArgumentException or System.Runtime.InteropServices.ExternalException)
        {
            Log.Write("Không chụp được màn hình để lấy màu", ex);
            ErrorText.Text = "Không lấy được màu trên màn hình.";
        }
        Window.GetWindow(this)?.Activate();
    }
}
