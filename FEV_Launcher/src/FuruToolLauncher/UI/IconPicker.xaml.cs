using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>Popup chọn icon có sẵn và màu nền. Chỉ áp dụng khi bấm Chọn.</summary>
public partial class IconPicker : Window
{
    private static readonly string[] Colors =
    [
        "#2F6D8C", "#0B5C99", "#4A5FA5", "#5B4B9A", "#7A5195", "#A0407A", "#A03E4F", "#B3261E",
        "#B0622B", "#8F6B00", "#5C7A1F", "#3B7A57", "#17706B", "#8A5A44", "#5D6873", "#22282E",
    ];
    // Màu của icon chưa được chọn trong danh sách
    private const string ListColor = "#3D4852";

    private const double ListSize = 34;

    private sealed record GroupItem(string Name, int Index, FrameworkElement Symbol);
    private sealed record Entry(BuiltinIcon Icon, string Search, ToggleButton Button);

    private readonly List<(StackPanel Panel, List<Entry> Entries)> _groups = [];

    private readonly double _previewSize;

    public string IconId { get; private set; }
    public string IconColor => ColorEditor.Color;

    public IconPicker(Appearance look, string toolName, string iconId, string color)
    {
        IconId = iconId;
        _previewSize = look.IconSize;
        InitializeComponent();
        WindowLook.Apply(this);
        ColorEditor.SetPresets(27, 6, Colors.Select(c => (c, c)));
        ColorEditor.Color = color;

        Color background = ColorMath.Parse(look.BackgroundColor), text = ColorMath.TextOn(background);
        PreviewPanel.Background = ColorMath.Frozen(background);
        PreviewTile.Background = ColorMath.Frozen(ColorMath.Mix(background, text, 0.14));
        PreviewTile.Height = look.TileHeight;
        PreviewName.Foreground = ColorMath.Frozen(text);
        PreviewName.FontSize = look.FontSize;
        PreviewName.Text = string.IsNullOrWhiteSpace(toolName) ? "Tên tool" : toolName.Trim();

        foreach (IconGroup group in IconLibrary.Groups) AddGroup(group);
        GroupList.ItemsSource = IconLibrary.Groups.Select((g, i) => NewGroupItem(g.Name, i, g.Icon)).Prepend(NewGroupItem("Tất cả", -1, "luoi")).ToArray();
        GroupList.SelectedIndex = 0;
        Paint(null);
        Loaded += (_, _) =>
        {
            SearchBox.Focus();
            Find(IconId)?.Button.BringIntoView();
        };
    }

    private static GroupItem NewGroupItem(string name, int index, string iconId) =>
        new(name, index, ToolIcon.CreateSymbol(IconLibrary.Get(iconId), null, 17));

    private void AddGroup(IconGroup group)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(new TextBlock { Text = group.Name, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        var wrap = new WrapPanel();
        var entries = new List<Entry>();
        foreach (BuiltinIcon icon in group.Icons)
        {
            var button = new ToggleButton
            {
                Content = ToolIcon.CreateBuiltin(icon, ListColor, ListSize),
                ToolTip = icon.Name,
            };
            button.SetResourceReference(StyleProperty, "Pick");
            AutomationProperties.SetName(button, icon.Name);
            button.Click += (_, _) => Select(icon.Id);
            wrap.Children.Add(button);
            entries.Add(new Entry(icon, Plain(icon.Name), button));
        }
        panel.Children.Add(wrap);
        IconList.Children.Add(panel);
        _groups.Add((panel, entries));
    }

    private Entry? Find(string id) => _groups.SelectMany(g => g.Entries).FirstOrDefault(e => e.Icon.Id == id);

    public void Select(string id)
    {
        string previous = IconId;
        IconId = id;
        Paint(previous);
    }

    private void Paint(string? previousId)
    {
        if (previousId is not null && previousId != IconId && Find(previousId) is { } old)
        {
            old.Button.IsChecked = false;
            old.Button.Content = ToolIcon.CreateBuiltin(old.Icon, ListColor, ListSize);
        }
        if (Find(IconId) is not { } entry) return;
        entry.Button.IsChecked = true;
        entry.Button.Content = ToolIcon.CreateBuiltin(entry.Icon, IconColor, ListSize);
        PreviewIcon.Content = ToolIcon.CreateBuiltin(entry.Icon, IconColor, _previewSize);
    }

    /// <summary>Bỏ dấu tiếng Việt và chữ hoa để tìm.</summary>
    public static string Plain(string text)
    {
        var result = new StringBuilder();
        foreach (char c in text.ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) result.Append(c);
        return result.ToString();
    }

    private void Filter()
    {
        int group = (GroupList.SelectedItem as GroupItem)?.Index ?? -1;
        string query = Plain(SearchBox.Text.Trim());
        bool any = false;
        for (int i = 0; i < _groups.Count; i++)
        {
            int shown = 0;
            foreach (Entry entry in _groups[i].Entries)
            {
                bool match = entry.Search.Contains(query, StringComparison.Ordinal);
                entry.Button.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                if (match) shown++;
            }
            bool visible = shown > 0 && (group < 0 || group == i);
            _groups[i].Panel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            any |= visible;
        }
        EmptyText.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnSearch(object sender, TextChangedEventArgs e) => Filter();

    private void OnGroupChanged(object sender, SelectionChangedEventArgs e)
    {
        Filter();
        Scroll.ScrollToTop();
    }

    private void OnColorChanged(object? sender, EventArgs e) => Paint(null);

    private void OnOk(object sender, RoutedEventArgs e)
    {
        // Enter trong ô mã màu có thể chưa kịp áp dụng
        ColorEditor.CommitHex();
        DialogResult = true;
    }
}
