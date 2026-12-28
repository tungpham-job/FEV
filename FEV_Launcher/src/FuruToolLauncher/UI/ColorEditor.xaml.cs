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
            Sample.Background = ColorMath.Frozen(ColorMath.Parse(_color));
            MarkAll();
        }
    }

    /// <summary>Đang để tự động; <see cref="Color"/> khi đó là màu đang được dùng.</summary>
    public bool IsAuto { get; private set; }

    /// <summary>Hiện màu đang dùng mà không phát sự kiện. Đang gõ mã màu thì giữ nguyên chữ đang gõ.</summary>
    public void Show(string color, bool isAuto)
    {
        bool same = color.Equals(_color, StringComparison.OrdinalIgnoreCase);
        if (same && isAuto == IsAuto) return;
        IsAuto = isAuto;
        string typed = HexBox.Text;
        bool typing = HexBox.IsKeyboardFocusWithin && typed != _color;
        if (!same) Color = color;
        else MarkAll();
        if (typing) HexBox.Text = typed;
    }

    /// <summary>Có nút Tự động đứng đầu.</summary>
    public bool HasAuto
    {
        get => AutoButton.Visibility == Visibility.Visible;
        set
        {
            AutoButton.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            MarkAll();
        }
    }

    /// <summary>Đưa màu tùy ý lên cùng hàng với các màu có sẵn. Đặt trước <see cref="SetPresets"/>.</summary>
    public bool OneRow
    {
        get => Parts.Orientation == Orientation.Horizontal;
        set
        {
            if (!value) return;
            // Thu gọn vừa đủ để cả hàng, kể cả nút Tự động, nằm trong bề rộng trang Giao diện
            Parts.Orientation = Orientation.Horizontal;
            Custom.Margin = new Thickness(5, 0, 0, 0);
            LabelText.Margin = new Thickness(0, 0, 6, 0);
            ColorButton.Width = 40;
            HexBox.Width = 78;
            HexBox.Margin = PickButton.Margin = new Thickness(6, 0, 0, 0);
        }
    }

    private void OnAuto(object sender, RoutedEventArgs e) => ChooseAuto();

    public void ChooseAuto()
    {
        IsAuto = true;
        Color = _color;
        ColorChanged?.Invoke(this, EventArgs.Empty);
    }

    private void MarkAll()
    {
        AutoButton.SetResourceReference(StyleProperty, IsAuto ? "Primary" : typeof(Button));
        foreach (Border ring in Swatches.Children) MarkSelected(ring);
    }

    /// <summary>Chữ đứng trước ô màu tùy ý; không đặt thì không hiện.</summary>
    public string Label
    {
        get => LabelText.Text;
        set
        {
            LabelText.Text = value;
            LabelText.Visibility = Visibility.Visible;
        }
    }

    public void SetPresets(double size, double gap, IEnumerable<(string Hex, string Name)> presets)
    {
        Swatches.Children.Clear();
        // Viền chọn nằm ngoài ô màu 2 px, nên chừa sẵn chỗ và bù lại bằng lề âm
        Swatches.Margin = OneRow ? new Thickness(-3) : new Thickness(-3, -3, 0, 5);
        foreach ((string hex, string name) in presets)
        {
            var swatch = new Button { Tag = hex, Width = size, Height = size, Background = ColorMath.Frozen(ColorMath.Parse(hex)), ToolTip = name };
            swatch.SetResourceReference(StyleProperty, "Swatch");
            System.Windows.Automation.AutomationProperties.SetName(swatch, name);
            swatch.Click += (_, _) => Choose(hex);
            var ring = new Border { Child = swatch, Padding = new Thickness(1), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, gap - 6, gap - 6) };
            MarkSelected(ring);
            Swatches.Children.Add(ring);
        }
    }

    private void MarkSelected(Border ring)
    {
        if (!IsAuto && (string)((Button)ring.Child).Tag == _color) ring.SetResourceReference(Border.BorderBrushProperty, "AccentInk");
        else ring.BorderBrush = System.Windows.Media.Brushes.Transparent;
    }

    public void Choose(string hex)
    {
        IsAuto = false;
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
