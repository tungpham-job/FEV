using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>Trang Giao diện: admin sửa mặc định của công ty, người khác sửa bản riêng. Launcher đổi theo ngay.</summary>
public partial class AppearancePage : UserControl, IRefreshable
{
    private readonly LauncherState _state;
    private bool _loading = true;

    public AppearancePage(LauncherState state)
    {
        _state = state;
        InitializeComponent();
        BackgroundEditor.SetPresets(30, 6,
            [("#1F2937", "Xám đậm"), ("#17413C", "Xanh rêu"), ("#4A2432", "Đỏ rượu"), ("#E9EDF0", "Xám sáng"), ("#F4E8D3", "Kem")]);
        TextEditor.SetPresets(30, 6,
            [("#FFFFFF", "Trắng"), ("#FFE9A8", "Vàng nhạt"), ("#BFE3FF", "Xanh nhạt"), ("#22282E", "Đen"), ("#0B2A5B", "Xanh đậm")]);
        AddTextEffects();
        AddChoices(ColumnButtons, [1, 2, 3, 4, 5], "cột", n => _state.Look with { Columns = n });
        AddChoices(RowButtons, Appearance.RowChoices, "hàng", n => _state.Look with { Rows = n });
        AddSizes();
        ScopeText.Text = state.IsAdmin
            ? "Bạn đang sửa giao diện mặc định của toàn công ty. Thay đổi có hiệu lực sau khi phát hành."
            : "Chỉ áp dụng cho tài khoản của bạn và được lưu ngay.";
        // Hiệu ứng không thuộc giao diện của công ty nên admin cũng chỉ bật tắt cho mình
        string scope = state.IsAdmin ? " (chỉ cho tài khoản của bạn)" : "";
        AnimationBox.Content = "Hiệu ứng chuyển động" + scope;
        AcrylicBox.Content = "Hiệu ứng mờ nền Acrylic" + scope;
        // Admin: về giá trị gốc của ứng dụng; nhân viên: về giao diện mặc định của công ty
        foreach (Slider slider in new[] { WidthSlider, HeightSlider, FontSlider, IconSlider }) slider.PreviewMouseLeftButtonDown += (_, _) => _state.PreviewSizes();
        ResetButton.Content = "Khôi phục giao diện mặc định";
        Refresh();
        // Phía sau launcher thay đổi thì màu chữ tự động và dòng báo dễ đọc đổi theo
        Loaded += (_, _) => _state.ShownTextChanged += ShowText;
        Unloaded += (_, _) => _state.ShownTextChanged -= ShowText;
    }

    private void AddTextEffects()
    {
        (TextEffectKind Effect, string Name)[] effects = [(TextEffectKind.None, "Không"), (TextEffectKind.Shadow, "Bóng"), (TextEffectKind.Outline, "Viền")];
        foreach ((TextEffectKind effect, string name) in effects)
        {
            var button = new RadioButton { Content = name, Tag = effect, GroupName = "hiệu ứng chữ", Padding = new Thickness(16, 6, 16, 6), Margin = new Thickness(effect == TextEffectKind.None ? 0 : -1, 0, 0, 0) };
            AutomationProperties.SetName(button, $"Hiệu ứng chữ: {name}");
            button.SetResourceReference(StyleProperty, "Segment");
            button.SetValue(Border.CornerRadiusProperty, effect == TextEffectKind.None ? new CornerRadius(4, 0, 0, 4) : effect == TextEffectKind.Outline ? new CornerRadius(0, 4, 4, 0) : new CornerRadius(0));
            button.Checked += (_, _) => { if (!_loading) _state.SetLook(_state.Look with { TextEffect = effect }); };
            TextEffectButtons.Children.Add(button);
        }
    }

    private void ShowText()
    {
        Appearance look = _state.Look;
        TextLook shown = _state.ShownText ?? TextLook.Choose(look, null);
        TextEditor.Show($"#{shown.Text.R:X2}{shown.Text.G:X2}{shown.Text.B:X2}", look.TextColor is null);
        string helper = look.TextEffect == TextEffectKind.Outline ? "viền" : "bóng";
        (string text, string color) = shown.Score switch
        {
            >= TextLook.Readable => ("Chữ dễ đọc.", "Good"),
            null when look.TextColor is null => ("Chữ tự đổi trắng hoặc đen theo nền phía sau launcher.", "Muted"),
            _ when look.TextEffect != TextEffectKind.None => ($"Có chỗ màu chữ gần giống nền; {helper} giúp chữ tách khỏi nền.", "Muted"),
            null => ($"Nền quá nhạt: chữ sẽ khó đọc khi phía sau là cửa sổ {Hard(look, shown)}.", "Warn"),
            _ => ("Chữ khó đọc trên nền hiện tại.", "Warn"),
        };
        TextStatus.Text = text;
        TextStatus.SetResourceReference(TextBlock.ForegroundProperty, color);
    }

    private static string Hard(Appearance look, TextLook shown)
    {
        System.Windows.Media.Color background = ColorMath.Parse(look.BackgroundColor);
        bool light = ColorMath.HardOn(background, look.BackgroundOpacity, shown.Text, System.Windows.Media.Colors.White);
        bool dark = ColorMath.HardOn(background, look.BackgroundOpacity, shown.Text, System.Windows.Media.Colors.Black);
        return light && dark ? "sáng hoặc tối" : light ? "sáng" : "tối";
    }

    private void AddChoices(StackPanel panel, IReadOnlyList<int> values, string unit, Func<int, Appearance> change)
    {
        for (int i = 0; i < values.Count; i++)
        {
            int value = values[i];
            var button = new RadioButton { Content = value, Tag = value, GroupName = unit, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(i == 0 ? 0 : -1, 0, 0, 0) };
            AutomationProperties.SetName(button, $"{value} {unit}");
            button.SetResourceReference(StyleProperty, "Segment");
            // Chỉ bo góc ở hai đầu dãy nút
            button.SetValue(Border.CornerRadiusProperty, i == 0 ? new CornerRadius(4, 0, 0, 4) : i == values.Count - 1 ? new CornerRadius(0, 4, 4, 0) : new CornerRadius(0));
            button.Checked += (_, _) => { if (!_loading) _state.SetLook(change(value)); };
            panel.Children.Add(button);
        }
    }

    /// <summary>Các bộ kích thước ô, chữ và icon hợp nhau; "Vừa" là giá trị mặc định của ứng dụng.</summary>
    private static readonly (string Name, int Width, int Height, int Font, int Icon)[] Sizes =
    [
        ("Gọn", 180, 40, 14, 28),
        ("Vừa", Appearance.Default.TileWidth, Appearance.Default.TileHeight, Appearance.Default.FontSize, Appearance.Default.IconSize),
        ("Lớn", 248, 60, 18, 46),
    ];

    private void AddSizes()
    {
        for (int i = 0; i < Sizes.Length; i++)
        {
            var size = Sizes[i];
            var button = new RadioButton { Content = size.Name, GroupName = "cỡ", Margin = new Thickness(i == 0 ? 0 : -1, 0, 0, 0) };
            AutomationProperties.SetName(button, $"Kích thước {size.Name}");
            button.SetResourceReference(StyleProperty, "Segment");
            button.SetValue(Border.CornerRadiusProperty, i == 0 ? new CornerRadius(4, 0, 0, 4) : i == Sizes.Length - 1 ? new CornerRadius(0, 4, 4, 0) : new CornerRadius(0));
            button.Checked += (_, _) =>
            {
                if (_loading) return;
                _state.SetLook(_state.Look with { TileWidth = size.Width, TileHeight = size.Height, FontSize = size.Font, IconSize = size.Icon });
                _state.PreviewSizes();
            };
            SizeButtons.Children.Add(button);
        }
    }

    private static void Choose(StackPanel panel, int value) =>
        panel.Children.OfType<RadioButton>().First(b => (int)b.Tag == value).IsChecked = true;

    public void Refresh()
    {
        Appearance look = _state.Look;
        _loading = true;
        Choose(ColumnButtons, look.Columns);
        Choose(RowButtons, look.Rows);
        for (int i = 0; i < Sizes.Length; i++)
            ((RadioButton)SizeButtons.Children[i]).IsChecked = (Sizes[i].Width, Sizes[i].Height, Sizes[i].Font, Sizes[i].Icon) == (look.TileWidth, look.TileHeight, look.FontSize, look.IconSize);
        TextEffectButtons.Children.OfType<RadioButton>().First(b => (TextEffectKind)b.Tag == look.TextEffect).IsChecked = true;
        ShowText();
        RowHint.Text = _state.FittingRows is { } rows ? $"Màn hình này chỉ đủ chỗ cho {rows} hàng (thay đổi chiều cao ô để tăng giảm số hàng)" : "";
        WidthSlider.Value = look.TileWidth;
        HeightSlider.Value = look.TileHeight;
        FontSlider.Value = look.FontSize;
        IconSlider.Value = look.IconSize;
        BackgroundSlider.Value = Math.Round(look.BackgroundOpacity * 100);
        if (BackgroundEditor.Color != look.BackgroundColor.ToUpperInvariant()) BackgroundEditor.Color = look.BackgroundColor;
        _loading = false;
        UpdateTexts();
        AnimationBox.IsChecked = _state.Settings.Animations;
        AcrylicBox.IsChecked = _state.Settings.Acrylic;
        ResetButton.IsEnabled = !_state.Settings.Animations || !_state.Settings.Acrylic
            || (_state.IsAdmin ? look != Appearance.Default : _state.Settings.Appearance is not null);
    }

    private void UpdateTexts()
    {
        WidthSliderText.Text = $"{WidthSlider.Value:0} px";
        HeightSliderText.Text = $"{HeightSlider.Value:0} px";
        FontSliderText.Text = $"{FontSlider.Value:0} px";
        IconSliderText.Text = $"{IconSlider.Value:0} px";
        BackgroundSliderText.Text = $"{BackgroundSlider.Value:0} %";
    }

    private void OnSlider(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        Appearance look = _state.Look;
        // Chỉ đổi mục đang kéo, để giá trị lẻ của mục khác không bị làm tròn theo nấc
        _state.SetLook(sender switch
        {
            _ when sender == WidthSlider => look with { TileWidth = (int)WidthSlider.Value },
            _ when sender == HeightSlider => look.WithTileHeight((int)HeightSlider.Value),
            _ when sender == FontSlider => look with { FontSize = (int)FontSlider.Value },
            _ when sender == IconSlider => look.WithIconSize((int)IconSlider.Value),
            _ => look with { BackgroundOpacity = Math.Round(BackgroundSlider.Value) / 100 },
        });
        if (sender != BackgroundSlider) _state.PreviewSizes();
    }

    private void OnBackgroundChanged(object? sender, EventArgs e) =>
        _state.SetLook(_state.Look with { BackgroundColor = BackgroundEditor.Color });

    private void OnTextColorChanged(object? sender, EventArgs e) =>
        _state.SetLook(_state.Look with { TextColor = TextEditor.IsAuto ? null : TextEditor.Color });

    private void OnEffects(object sender, RoutedEventArgs e)
    {
        if (_state.SetEffects(AnimationBox.IsChecked == true, AcrylicBox.IsChecked == true)) return;
        ConfirmDialog.ShowMessage(Window.GetWindow(this), "Không lưu được", "Thay đổi chỉ có hiệu lực đến khi thoát launcher.");
    }

    private void OnReset(object sender, RoutedEventArgs e) => _state.ResetLook();
}
