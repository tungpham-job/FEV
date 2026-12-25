using System.Windows;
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
        BackgroundEditor.SetPresets(30, 8,
            [("#1F2937", "Xám đậm"), ("#17413C", "Xanh rêu"), ("#4A2432", "Đỏ rượu"), ("#E9EDF0", "Xám sáng"), ("#F4E8D3", "Kem")]);
        for (int n = 1; n <= 4; n++)
        {
            int columns = n;
            var button = new RadioButton { Content = $"{n} cột", GroupName = "Columns", Margin = new Thickness(n == 1 ? 0 : -1, 0, 0, 0) };
            button.SetResourceReference(StyleProperty, "Segment");
            // Chỉ bo góc ở hai đầu dãy nút
            button.SetValue(Border.CornerRadiusProperty, n == 1 ? new CornerRadius(4, 0, 0, 4) : n == 4 ? new CornerRadius(0, 4, 4, 0) : new CornerRadius(0));
            button.Checked += (_, _) => { if (!_loading) _state.SetLook(_state.Look with { Columns = columns }); };
            ColumnButtons.Children.Add(button);
        }
        ScopeText.Text = state.IsAdmin
            ? "Bạn đang sửa giao diện mặc định của toàn công ty. Thay đổi có hiệu lực sau khi phát hành."
            : "Chỉ áp dụng cho tài khoản của bạn và được lưu ngay.";
        // Hiệu ứng không thuộc giao diện của công ty nên admin cũng chỉ bật tắt cho mình
        string scope = state.IsAdmin ? " (chỉ cho tài khoản của bạn)" : "";
        AnimationBox.Content = "Hiệu ứng chuyển động" + scope;
        AcrylicBox.Content = "Hiệu ứng mờ nền Acrylic" + scope;
        // Admin: về giá trị gốc của ứng dụng; nhân viên: về giao diện mặc định của công ty
        ResetButton.Content = "Khôi phục mặc định";
        Refresh();
    }

    public void Refresh()
    {
        Appearance look = _state.Look;
        _loading = true;
        ((RadioButton)ColumnButtons.Children[look.Columns - 1]).IsChecked = true;
        WidthSlider.Value = look.TileWidth;
        HeightSlider.Value = look.TileHeight;
        FontSlider.Value = look.FontSize;
        IconSlider.Value = look.IconSize;
        BackgroundSlider.Value = Math.Round(look.BackgroundOpacity * 100);
        ButtonSlider.Value = Math.Round(look.ButtonOpacity * 100);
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
        ButtonSliderText.Text = $"{ButtonSlider.Value:0} %";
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
            _ when sender == BackgroundSlider => look with { BackgroundOpacity = Math.Round(BackgroundSlider.Value) / 100 },
            _ => look with { ButtonOpacity = Math.Round(ButtonSlider.Value) / 100 },
        });
    }

    private void OnBackgroundChanged(object? sender, EventArgs e) =>
        _state.SetLook(_state.Look with { BackgroundColor = BackgroundEditor.Color });

    private void OnEffects(object sender, RoutedEventArgs e)
    {
        if (_state.SetEffects(AnimationBox.IsChecked == true, AcrylicBox.IsChecked == true)) return;
        ConfirmDialog.ShowMessage(Window.GetWindow(this), "Không lưu được", "Thay đổi chỉ có hiệu lực đến khi thoát launcher.");
    }

    private void OnReset(object sender, RoutedEventArgs e) => _state.ResetLook();
}
