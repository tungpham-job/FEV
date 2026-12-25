using System.IO;
using System.Windows;
using System.Windows.Media;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

public sealed record TabItemView(string Id, string Name, bool IsSelected)
{
    public string AccessibleName => Id == LauncherView.FavoritesTabId ? "Yêu thích" : Name;
}

/// <param name="PinText">Tên mục ghim trong menu chuột phải; null thì không có mục này.</param>
/// <param name="IsOwn">Tool cá nhân, chính người dùng sửa và xóa được.</param>
public sealed record ToolItemView(CatalogTool Tool, FrameworkElement Icon, bool IsMissing, string? PinText, bool IsAdmin, bool IsOwn)
{
    public string Name => Tool.Name;
    public Visibility EditVisibility => IsAdmin || IsOwn ? Visibility.Visible : Visibility.Collapsed;
    public Visibility PinVisibility => PinText is null ? Visibility.Collapsed : Visibility.Visible;
}

/// <summary>Các ô tool có chung tiêu đề; tiêu đề null thì không hiện.</summary>
public sealed record ToolGroupView(string? Title, IReadOnlyList<ToolItemView> Tools)
{
    public Visibility TitleVisibility => Title is null ? Visibility.Collapsed : Visibility.Visible;
}

/// <summary>Dữ liệu hiển thị của cửa sổ, dựng lại mỗi khi danh mục hoặc tab đang chọn thay đổi.</summary>
public sealed class LauncherView
{
    public const string FavoritesTabId = Catalog.FavoritesTabId;
    public const double Gap = 8;
    private const double MinContentWidth = 240;

    public required IReadOnlyList<TabItemView> Tabs { get; init; }
    public required IReadOnlyList<ToolGroupView> Groups { get; init; }
    public IReadOnlyList<ToolItemView> Tools => [.. Groups.SelectMany(g => g.Tools)];
    public string? Message { get; init; }
    public Visibility PreviewNote { get; private init; }

    /// <summary>Dải báo bản mới; null thì không hiện.</summary>
    public string? NewsText { get; private init; }
    public Visibility NewsVisibility => NewsText is null ? Visibility.Collapsed : Visibility.Visible;
    public bool CanUpdate { get; private init; }
    public string UpdateLabel => CanUpdate ? "Cập nhật ngay" : "Đang cập nhật…";

    public int Columns { get; private init; }
    public int Rows { get; private init; }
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

        ToolItemView CreateItem(CatalogTool t)
        {
            FavoriteItem? favorite = settings.Favorites.Find(t.Id);
            bool isOwn = favorite is { IsOwn: true }, isDefault = catalog!.DefaultTools.Contains(t);
            // Admin ghim vào nhóm mặc định. Nhân viên không đổi được nhóm này nên không có mục ghim cho tool của nhóm
            string? pinText = isOwn || t.TabId == FavoritesTabId ? null
                : state.IsAdmin ? (isDefault ? "Bỏ khỏi nhóm mặc định" : "Thêm vào nhóm mặc định")
                : isDefault ? null
                : favorite is not null ? "Bỏ ghim khỏi yêu thích" : "Ghim vào yêu thích";
            // Không kiểm tra thư mục ở đây: ổ mạng mất kết nối sẽ làm cửa sổ hiện chậm. Khi bấm mới kiểm tra
            return new ToolItemView(t, ToolIcon.Create(t, iconFolders, look.IconSize), !t.IsFolder && !File.Exists(t.FullPath), pinText, state.IsAdmin, isOwn);
        }

        // Nhóm mặc định đứng đầu và không có tiêu đề; admin chỉ thấy nhóm này
        ToolGroupView[] FavoriteGroups() => [
            new ToolGroupView(null, [.. catalog!.DefaultTools.Select(CreateItem)]),
            .. state.IsAdmin ? [] : settings.Favorites.Groups.Select(g =>
                new ToolGroupView(g.Name, [.. g.Items.Select(state.FindFavorite).OfType<CatalogTool>().Select(CreateItem)]))];

        // Tool không còn trong danh mục và nhóm không có gì để hiện thì bỏ qua
        ToolGroupView[] groups = catalog is null ? []
            : isFavorites ? FavoriteGroups()
            : [new ToolGroupView(null, [.. catalog.Tools.Where(t => t.TabId == tabId).Select(CreateItem)])];
        groups = [.. groups.Where(g => g.Tools.Count > 0)];
        if (groups.Length == 1) groups[0] = groups[0] with { Title = null };

        Color background = ColorMath.Parse(look.BackgroundColor);
        Color text = ColorMath.TextOn(background);
        return new LauncherView
        {
            Tabs = catalog is null ? [] : [
                new TabItemView(FavoritesTabId, "★", isFavorites),
                .. catalog.Tabs.Select(t => new TabItemView(t.Id, t.Name, t.Id == tabId))],
            Groups = groups,
            Message = catalog is null
                ? $"Chưa có danh mục tool trên máy này.\nHãy vào Thiết lập, trang Giới thiệu, bấm Check for Update.\n\n{state.Store.CatalogPath}"
                : groups.Length > 0 ? null
                : isFavorites && state.IsAdmin ? "Nhóm mặc định chưa có tool. Bấm phải vào một tool để thêm,\nhoặc thêm ở Thiết lập, trang Cá nhân."
                : isFavorites ? "Chưa có tool yêu thích. Bấm phải vào một tool để ghim,\nhoặc thêm tool của bạn ở Thiết lập, trang Cá nhân."
                : "Tab này chưa có tool.",
            PreviewNote = state.IsAdmin ? Visibility.Visible : Visibility.Collapsed,
            NewsText = state.News is null ? null : "Có bản cập nhật mới.",
            CanUpdate = !state.IsUpdating,
            Columns = look.Columns,
            Rows = look.Rows,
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
