using System.IO;
using System.Windows;
using System.Windows.Media;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

public sealed record TabItemView(string Id, string Name, bool IsSelected);

public sealed record ToolItemView(CatalogTool Tool, FrameworkElement Icon, bool IsMissing)
{
    public string Name => Tool.Name;
}

/// <summary>Dữ liệu hiển thị của cửa sổ, dựng lại mỗi khi danh mục hoặc tab đang chọn thay đổi.</summary>
public sealed class LauncherView
{
    public const double Gap = 8;
    private const double MinContentWidth = 240;

    public required IReadOnlyList<TabItemView> Tabs { get; init; }
    public required IReadOnlyList<ToolItemView> Tools { get; init; }
    public string? Message { get; init; }

    public int Columns { get; private init; }
    public double TileHeight { get; private init; }
    public double FontSize { get; private init; }
    public double ContentWidth { get; private init; }
    public Brush PanelBrush { get; private init; } = Brushes.Transparent;
    public Brush TileBrush { get; private init; } = Brushes.Transparent;
    public Brush TextBrush { get; private init; } = Brushes.White;
    public Brush SolidBrush { get; private init; } = Brushes.Black;

    public static LauncherView Create(Catalog? catalog, string? selectedTabId, CatalogStore store)
    {
        Appearance look = catalog?.Appearance ?? Appearance.Default;
        string? tabId = catalog?.Tabs.FirstOrDefault(t => t.Id == selectedTabId)?.Id ?? catalog?.Tabs[0].Id;

        ToolItemView[] tools = catalog is null ? [] : catalog.Tools
            .Where(t => t.TabId == tabId)
            .Select(t => new ToolItemView(t, ToolIcon.Create(t, store.IconFolder), !File.Exists(t.FullPath)))
            .ToArray();

        Color background = ColorMath.Parse(look.BackgroundColor);
        Color text = ColorMath.TextOn(background);
        return new LauncherView
        {
            Tabs = catalog?.Tabs.Select(t => new TabItemView(t.Id, t.Name, t.Id == tabId)).ToArray() ?? [],
            Tools = tools,
            Message = catalog is null
                ? $"Chưa có danh mục tool trên máy này.\nHãy chạy FDIS-Update rồi mở lại launcher.\n\n{store.CatalogPath}"
                : tools.Length == 0 ? "Tab này chưa có tool." : null,
            Columns = look.Columns,
            TileHeight = look.TileHeight,
            FontSize = look.FontSize,
            ContentWidth = Math.Max(MinContentWidth, look.Columns * look.TileWidth + (look.Columns - 1) * Gap),
            PanelBrush = ColorMath.Frozen(ColorMath.WithOpacity(background, look.BackgroundOpacity)),
            TileBrush = ColorMath.Frozen(ColorMath.WithOpacity(ColorMath.Mix(background, text, 0.14), look.ButtonOpacity)),
            TextBrush = ColorMath.Frozen(text),
            SolidBrush = ColorMath.Frozen(background),
        };
    }
}
