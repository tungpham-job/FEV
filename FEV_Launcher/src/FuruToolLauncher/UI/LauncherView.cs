using System.IO;
using System.Windows;
using System.Windows.Media;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

public sealed record TabItemView(string Id, string Name, bool IsSelected)
{
    public string AccessibleName => Id == LauncherView.FavoritesTabId ? "Yêu thích" : Name;
}

public sealed record ToolItemView(CatalogTool Tool, FrameworkElement Icon, bool IsMissing, bool IsFavorite, bool IsAdmin)
{
    public string Name => Tool.Name;
    public Visibility AdminVisibility => IsAdmin ? Visibility.Visible : Visibility.Collapsed;
    public string PinText => IsFavorite ? "Bỏ ghim khỏi yêu thích" : "Ghim vào yêu thích";
}

/// <summary>Dữ liệu hiển thị của cửa sổ, dựng lại mỗi khi danh mục hoặc tab đang chọn thay đổi.</summary>
public sealed class LauncherView
{
    /// <summary>ID của tab ★; ký tự $ để không trùng với ID tab trong danh mục.</summary>
    public const string FavoritesTabId = "$favorites";
    public const double Gap = 8;
    private const double MinContentWidth = 240;

    public required IReadOnlyList<TabItemView> Tabs { get; init; }
    public required IReadOnlyList<ToolItemView> Tools { get; init; }
    public string? Message { get; init; }
    public Visibility PreviewNote { get; private init; }

    public int Columns { get; private init; }
    public double TileHeight { get; private init; }
    public double FontSize { get; private init; }
    public double ContentWidth { get; private init; }
    public Brush PanelBrush { get; private init; } = Brushes.Transparent;
    public Brush TileBrush { get; private init; } = Brushes.Transparent;
    public Brush TextBrush { get; private init; } = Brushes.White;
    public Brush SolidBrush { get; private init; } = Brushes.Black;

    public static LauncherView Create(LauncherState state, string? selectedTabId)
    {
        Catalog? catalog = state.Catalog;
        UserSettings settings = state.Settings;
        IReadOnlyList<string> iconFolders = state.IconFolders;
        Appearance look = state.Look;
        bool isFavorites = selectedTabId == FavoritesTabId;
        string? tabId = isFavorites ? FavoritesTabId
            : catalog?.Tabs.FirstOrDefault(t => t.Id == selectedTabId)?.Id ?? catalog?.Tabs[0].Id;

        // Tab ★ theo thứ tự ghim; tool không còn trong danh mục thì không hiện
        IEnumerable<CatalogTool> shown = catalog is null ? []
            : isFavorites ? settings.Favorites.Select(id => catalog.Tools.FirstOrDefault(t => t.Id == id)).OfType<CatalogTool>()
            : catalog.Tools.Where(t => t.TabId == tabId);
        ToolItemView[] tools = shown
            .Select(t => new ToolItemView(t, ToolIcon.Create(t, iconFolders, look.IconSize), !File.Exists(t.FullPath), settings.IsFavorite(t.Id), state.IsAdmin))
            .ToArray();

        Color background = ColorMath.Parse(look.BackgroundColor);
        Color text = ColorMath.TextOn(background);
        return new LauncherView
        {
            Tabs = catalog is null ? [] : [
                new TabItemView(FavoritesTabId, "★", isFavorites),
                .. catalog.Tabs.Select(t => new TabItemView(t.Id, t.Name, t.Id == tabId))],
            Tools = tools,
            Message = catalog is null
                ? $"Chưa có danh mục tool trên máy này.\nHãy chạy FDIS-Update rồi mở lại launcher.\n\n{state.Store.CatalogPath}"
                : tools.Length > 0 ? null
                : isFavorites ? "Chưa có tool yêu thích. Bấm phải vào một tool để ghim."
                : "Tab này chưa có tool.",
            PreviewNote = state.IsAdmin ? Visibility.Visible : Visibility.Collapsed,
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
