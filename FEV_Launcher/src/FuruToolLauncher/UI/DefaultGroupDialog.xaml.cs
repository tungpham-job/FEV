using System.Windows;
using System.Windows.Controls;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>Chọn tool công ty để đưa vào nhóm mặc định, hoặc chuyển sang thêm file mới. Nơi gọi lưu vào bản nháp.</summary>
public partial class DefaultGroupDialog : Window
{
    public DefaultGroupDialog(LauncherState state)
    {
        InitializeComponent();
        WindowLook.Apply(this);

        Catalog catalog = state.Catalog!;
        IReadOnlyList<string> icons = state.IconFolders;
        foreach (CatalogTab tab in catalog.Tabs)
        {
            CatalogTool[] tools = [.. catalog.Tools.Where(t => t.TabId == tab.Id)];
            if (tools.Length == 0) continue;
            ToolPanel.Children.Add(new TextBlock { Text = tab.Name, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4) });
            foreach (CatalogTool tool in tools) ToolPanel.Children.Add(CreateRow(tool, catalog.DefaultTools.Contains(tool), icons));
        }
        if (ToolPanel.Children.Count == 0) ToolPanel.Children.Add(new TextBlock { Text = "Chưa có tool nào ở các tab.", Margin = new Thickness(0, 4, 0, 4) });
    }

    private static CheckBox CreateRow(CatalogTool tool, bool isAdded, IReadOnlyList<string> icons)
    {
        FrameworkElement icon = ToolIcon.Create(tool, icons);
        icon.Margin = new Thickness(0, 0, 9, 0);
        var name = new TextBlock { Text = tool.Name + (isAdded ? " (đã có)" : ""), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var content = new DockPanel { Children = { icon, name } };
        var box = new CheckBox { Tag = tool.Id, IsChecked = isAdded, IsEnabled = !isAdded, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 0, 4), Content = content };
        System.Windows.Automation.AutomationProperties.SetName(box, name.Text);
        return box;
    }

    /// <summary>Các tool vừa được chọn, không gồm tool đã có trong nhóm.</summary>
    public IReadOnlyList<string> Selected =>
        [.. ToolPanel.Children.OfType<CheckBox>().Where(b => b.IsEnabled && b.IsChecked == true).Select(b => (string)b.Tag)];

    /// <summary>Admin muốn thêm file mới thay vì chọn tool đã có.</summary>
    public bool WantsNewFile { get; private set; }

    private void OnNewFile(object sender, RoutedEventArgs e)
    {
        WantsNewFile = true;
        DialogResult = true;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (Selected.Count > 0) DialogResult = true;
        else ErrorText.Text = "Hãy chọn ít nhất một tool.";
    }
}
