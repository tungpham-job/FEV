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
        BackgroundEditor.SetPresets(
            [("#1F2937", "Xám đậm"), ("#17413C", "Xanh rêu"), ("#4A2432", "Đỏ rượu"), ("#E9EDF0", "Xám sáng"), ("#F4E8D3", "Kem")]);
        for (int n = 1; n <= 4; n++)
        {
            int columns = n;
            var button = new RadioButton { Content = $"{n} cột", GroupName = "Columns", Margin = new Thickness(0, 0, 18, 0) };
            button.Checked += (_, _) => { if (!_loading) _state.SetLook(_state.Look with { Columns = columns }); };
            ColumnButtons.Children.Add(button);
        }
        ScopeText.Text = state.IsAdmin
            ? "Bạn đang sửa giao diện mặc định của toàn công ty. Thay đổi có hiệu lực sau khi phát hành."
            : "Chỉ áp dụng cho tài khoản của bạn và được lưu ngay.";
        ResetButton.Content = state.IsAdmin ? "Về giá trị ban đầu" : "Dùng giao diện mặc định của công ty";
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
        BackgroundSlider.Value = Math.Round(look.BackgroundOpacity * 100);
        ButtonSlider.Value = Math.Round(look.ButtonOpacity * 100);
        if (BackgroundEditor.Color != look.BackgroundColor.ToUpperInvariant()) BackgroundEditor.Color = look.BackgroundColor;
        _loading = false;
        UpdateTexts();
        ResetButton.IsEnabled = _state.IsAdmin ? look != Appearance.Default : _state.Settings.Appearance is not null;
    }

    private void UpdateTexts()
    {
        WidthSliderText.Text = $"{WidthSlider.Value:0} px";
        HeightSliderText.Text = $"{HeightSlider.Value:0} px";
        FontSliderText.Text = $"{FontSlider.Value:0} px";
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
            _ when sender == HeightSlider => look with { TileHeight = (int)HeightSlider.Value },
            _ when sender == FontSlider => look with { FontSize = (int)FontSlider.Value },
            _ when sender == BackgroundSlider => look with { BackgroundOpacity = Math.Round(BackgroundSlider.Value) / 100 },
            _ => look with { ButtonOpacity = Math.Round(ButtonSlider.Value) / 100 },
        });
    }

    private void OnBackgroundChanged(object? sender, EventArgs e) =>
        _state.SetLook(_state.Look with { BackgroundColor = BackgroundEditor.Color });

    private void OnReset(object sender, RoutedEventArgs e) => _state.ResetLook();
}
