using System.Windows;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>Đặt nhanh phím tắt riêng cho tool, mở từ menu chuột phải ở tab ★. Nơi gọi lưu khi hộp thoại trả về true.</summary>
public partial class ToolKeyDialog : Window
{
    public ToolKeyDialog(LauncherState state, CatalogTool tool)
    {
        InitializeComponent();
        WindowLook.Apply(this);
        ToolName.Text = tool.Name;
        IconHost.Content = ToolIcon.Create(tool, state.IconFolders, 28);
        Picker.Setup(state, tool.Id, state.ToolKeyOf(tool.Id));
    }

    private void OnSave(object sender, RoutedEventArgs e) => DialogResult = true;
}
