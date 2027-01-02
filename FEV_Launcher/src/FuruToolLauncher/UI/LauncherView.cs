using System.ComponentModel;
using System.Globalization;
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
    public Visibility EditVisibility => ShowEdit && (IsAdmin || IsOwn) ? Visibility.Visible : Visibility.Collapsed;
    public Visibility PinVisibility => PinText is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Dòng chữ nhỏ dưới tên: phím tắt riêng ở tab ★, thời điểm mở trong danh sách gần đây.</summary>
    public string? Note { get; init; }
    public Visibility NoteVisibility => Note is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary><see cref="Note"/> là phím tắt riêng, hiện trong khung.</summary>
    public bool IsKeyNote { get; init; }

    /// <summary>Tool riêng đã có trong nhóm mặc định: ô có viền nét đứt.</summary>
    public bool IsDuplicate { get; init; }
    public Visibility DuplicateVisibility => IsDuplicate ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Tên tool, tách ở chỗ khớp với chữ đang tìm để tô màu.</summary>
    public IReadOnlyList<TextPart> NameParts { get; init; } = [new(Tool.Name, null)];
    public double NameFontSize { get; init; } = 14;
    public TextWrapping NameWrapping { get; init; } = TextWrapping.NoWrap;
    public double NameMaxHeight { get; init; } = double.PositiveInfinity;
    /// <summary>Tên đầy đủ khi rê chuột; null nếu ô đã hiện đủ ở cỡ chữ thường.</summary>
    public string? FullNameTip { get; init; }

    /// <summary>Có mục Đặt phím tắt trong menu chuột phải; chỉ ở tab ★, không khi đang tìm.</summary>
    public bool CanSetKey { get; init; }
    public Visibility SetKeyVisibility => CanSetKey ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Mục ghim bấm được; tắt khi tool đã có sẵn trong tab ★ và không bỏ ghim được.</summary>
    public bool PinEnabled { get; init; } = true;

    /// <summary>Có mục Sửa, Xóa; danh sách gần đây không có.</summary>
    public bool ShowEdit { get; init; } = true;
}

/// <summary>Các ô tool có chung tiêu đề; tiêu đề null thì không hiện.</summary>
public sealed record ToolGroupView(string? Title, IReadOnlyList<ToolItemView> Tools)
{
    public Visibility TitleVisibility => Title is null ? Visibility.Collapsed : Visibility.Visible;
}

/// <summary>Dữ liệu hiển thị của cửa sổ, dựng lại mỗi khi danh mục hoặc tab đang chọn thay đổi.</summary>
public sealed class LauncherView : INotifyPropertyChanged
{
    public const string FavoritesTabId = Catalog.FavoritesTabId;
    public const double Gap = 8;
    private const double MinContentWidth = 240;
    /// <summary>Ô thấp hơn thì phím tắt riêng không có khung, để không bị cắt.</summary>
    private const int MinKeyBoxHeight = 42;

    public required IReadOnlyList<TabItemView> Tabs { get; init; }
    public required IReadOnlyList<ToolGroupView> Groups { get; init; }
    public IReadOnlyList<ToolItemView> Tools => [.. Groups.SelectMany(g => g.Tools)];
    public string? Message { get; init; }
    /// <summary>Hình và dòng đậm phía trên <see cref="Message"/>; null thì không có.</summary>
    public string? MessageGlyph { get; private init; }
    public string? MessageTitle { get; private init; }
    public Visibility MessageGlyphVisibility => MessageGlyph is null ? Visibility.Collapsed : Visibility.Visible;
    public Visibility MessageTitleVisibility => MessageTitle is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Nút làm tiếp ở màn hình trống: cập nhật khi máy chưa có danh mục, hoặc sang tab <see cref="ActionTabId"/>. Null thì không có.</summary>
    public string? ActionText { get; private init; }
    public string? ActionTabId { get; private init; }
    public bool CanAddOwn { get; private init; }
    public Visibility ActionVisibility => ActionText is null && !CanAddOwn ? Visibility.Collapsed : Visibility.Visible;
    public Visibility AddVisibility => CanAddOwn ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>Dòng chữ nhỏ dưới nút.</summary>
    public string? MessageNote { get; private init; }
    public Visibility MessageNoteVisibility => MessageNote is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Đang mở ô tìm: có dòng gợi ý phím ở dưới.</summary>
    public Visibility SearchTipVisibility { get; private init; } = Visibility.Collapsed;
    /// <summary>Nút thêm tool riêng ở góc dưới; admin không có tool riêng.</summary>
    public Visibility AddToolVisibility { get; private init; } = Visibility.Collapsed;
    public Visibility PreviewNote { get; private init; }

    /// <summary>Dải báo bản mới; null thì không hiện.</summary>
    public string? NewsText { get; private init; }

    public int Columns { get; private init; }
    public int Rows { get; private init; }
    public double TileHeight { get; private init; }
    public double FontSize { get; private init; }
    public double ContentWidth { get; private init; }
    public Brush PanelBrush { get; private init; } = Brushes.Transparent;
    public Brush TileBrush { get; private set; } = Brushes.Transparent;
    /// <summary>Nền khi rê chuột hoặc đang chọn; ô tool bình thường không có nền.</summary>
    public Brush HoverBrush { get; private set; } = Brushes.Transparent;
    /// <summary>Màu cam của công ty, hoặc màu chữ khi nền làm màu cam khó thấy.</summary>
    public Brush HighlightBrush { get; private set; } = Brushes.White;
    public Brush WarningBrush { get; private set; } = Brushes.White;
    public Brush OutlineBrush { get; private set; } = Brushes.White;
    /// <summary>Phần chưa chạy của thanh tiến trình.</summary>
    public Brush TrackBrush { get; private set; } = Brushes.Gray;
    /// <summary>Rãnh quanh các tab, và nền, viền của tab đang chọn.</summary>
    public Brush SegmentBrush { get; private set; } = Brushes.Transparent;
    public Brush SegmentFaceBrush { get; private set; } = Brushes.Transparent;
    public Brush SegmentLineBrush { get; private set; } = Brushes.Transparent;
    public Brush TextBrush { get; private set; } = Brushes.White;
    public TextEffectKind TextEffect { get; private init; }
    public bool IsLightText { get; private set; } = true;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Các màu đi theo màu chữ.</summary>
    private void Paint(TextLook colors)
    {
        Color text = colors.Text, surface = colors.Surface;
        IsLightText = ColorMath.IsLight(text);
        TileBrush = ColorMath.Frozen(ColorMath.Raise(surface, text, 0.14));
        HoverBrush = ColorMath.Frozen(ColorMath.Raise(surface, text, 0.22));
        HighlightBrush = ColorMath.Frozen(Accent(colors, "#FFA36B", "#A94F1D", 3));
        WarningBrush = ColorMath.Frozen(Accent(colors, "#FFD27A", "#7A4B00", 4.5));
        OutlineBrush = ColorMath.Frozen(ColorMath.WithOpacity(text, 0.45));
        TrackBrush = ColorMath.Frozen(ColorMath.WithOpacity(text, 0.22));
        SegmentBrush = ColorMath.Frozen(ColorMath.WithOpacity(System.Windows.Media.Colors.Black, IsLightText ? 0.28 : 0.08));
        SegmentFaceBrush = ColorMath.Frozen(IsLightText ? ColorMath.Raise(surface, text, 0.22) : ColorMath.WithOpacity(System.Windows.Media.Colors.White, 0.85));
        SegmentLineBrush = ColorMath.Frozen(ColorMath.WithOpacity(text, 0.25));
        TextBrush = ColorMath.Frozen(text);
        foreach (string name in new[] { nameof(IsLightText), nameof(TileBrush), nameof(HoverBrush), nameof(HighlightBrush), nameof(WarningBrush), nameof(OutlineBrush), nameof(TrackBrush), nameof(SegmentBrush), nameof(SegmentFaceBrush), nameof(SegmentLineBrush), nameof(TextBrush) })
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>Màu nhấn hợp với màu chữ; đổi sang chính màu chữ nếu khó thấy trên nền.</summary>
    private static Color Accent(TextLook colors, string onDark, string onLight, double contrast)
    {
        Color color = ColorMath.Parse(ColorMath.IsLight(colors.Text) ? onDark : onLight);
        return ColorMath.Contrast(color, colors.Surface) >= contrast ? color : colors.Text;
    }

    /// <summary>Đang ở tab ★ và không tìm: có nút Tools gần đây.</summary>
    public bool CanShowRecent { get; private init; }
    public Visibility RecentButtonVisibility => CanShowRecent ? Visibility.Visible : Visibility.Hidden;
    public IReadOnlyList<ToolItemView> RecentItems { get; private init; } = [];
    public double RecentWidth { get; private init; }
    public static double RecentWidthOf(Appearance look) => Math.Max(200, look.TileWidth) + 11;
    public double NoteFontSize => NoteSize(FontSize);

    private const string MissingNote = "Chưa có file trên máy";
    private const double IconGap = 10, TilePadding = 9, TileBorder = 1, NoteLineScale = 1.3;
    /// <summary>Cỡ chữ so với bình thường khi tên phải xuống 2 dòng.</summary>
    private const double WrappedScale = 0.82;

    private static double NoteSize(double fontSize) => Math.Max(10, Math.Round(fontSize * 0.78));

    /// <summary>Tên không vừa một dòng thì thu chữ và xuống 2 dòng; ô quá thấp thì giữ một dòng, rê chuột mới thấy đủ.</summary>
    private static ToolItemView FitName(ToolItemView item, Appearance look, double tileWidth)
    {
        var fonts = new FontFamily("Arial, BIZ UDPGothic, Meiryo UI, Yu Gothic UI");
        double room = tileWidth - look.IconSize - IconGap - 2 * (TilePadding + TileBorder);
        FormattedText Measure(double size) => new(item.Name, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(fonts, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, Brushes.Black, 1);
        if (Measure(look.FontSize).WidthIncludingTrailingWhitespace <= room) return item with { NameFontSize = look.FontSize };

        double small = Math.Min(look.FontSize, Math.Max(12, Math.Round(look.FontSize * WrappedScale)));
        FormattedText wrapped = Measure(small);
        wrapped.MaxTextWidth = Math.Max(1, room);
        wrapped.MaxLineCount = 2;
        double note = item.Note is null ? 0 : NoteSize(look.FontSize) * NoteLineScale + (item.IsKeyNote ? 3 : 1);
        double height = Math.Ceiling(wrapped.Height);
        return height + note > look.TileHeight - 2 * TileBorder
            ? item with { NameFontSize = look.FontSize, FullNameTip = item.Name }
            : item with { NameFontSize = small, NameWrapping = TextWrapping.Wrap, NameMaxHeight = height + 1, FullNameTip = item.Name };
    }

    /// <param name="query">Chữ đang tìm; null hoặc trống khi không tìm.</param>
    public static LauncherView Create(LauncherState state, string? selectedTabId, string? query = null, DateTime? now = null, double maxWidth = double.PositiveInfinity)
    {
        Catalog? catalog = state.Catalog;
        UserSettings settings = state.Settings;
        IReadOnlyList<string> iconFolders = state.IconFolders;
        Appearance look = state.Look;
        bool isSearch = !string.IsNullOrWhiteSpace(query);
        bool isFavorites = selectedTabId == FavoritesTabId;
        string? tabId = isFavorites ? FavoritesTabId
            : catalog?.Tabs.FirstOrDefault(t => t.Id == selectedTabId)?.Id ?? catalog?.Tabs[0].Id;
        bool inFavoritesTab = isFavorites && !isSearch;

        double contentWidth = Math.Max(MinContentWidth, look.Columns * look.TileWidth + (look.Columns - 1) * Gap);
        // Màn hình hẹp hơn launcher thì các ô bị thu lại, tên phải xuống dòng theo chiều rộng thật
        double tileWidth = (Math.Min(contentWidth, maxWidth) - (look.Columns - 1) * Gap) / look.Columns;
        Color background = ColorMath.Parse(look.BackgroundColor);
        TextLook colors = TextLook.Choose(look);
        Brush highlight = ColorMath.Frozen(Accent(colors, "#FFA36B", "#A94F1D", 3));

        ToolItemView CreateItem(CatalogTool t) => FitName(CreateRaw(t), look, tileWidth);

        HashSet<string> duplicates = [.. state.DuplicatePins().Select(p => p.Own.Id)];

        ToolItemView CreateRaw(CatalogTool t)
        {
            FavoriteItem? favorite = settings.Favorites.Find(t.Id);
            bool isOwn = favorite is { IsOwn: true }, isDefault = catalog!.DefaultTools.Contains(t);
            // Admin ghim vào nhóm mặc định. Nhân viên không đổi được nhóm này nên không có mục ghim cho tool của nhóm
            string? pinText = isOwn || t.TabId == FavoritesTabId ? null
                : state.IsAdmin ? (isDefault ? "Bỏ khỏi nhóm mặc định" : "Thêm vào nhóm mặc định")
                : isDefault ? null
                : favorite is not null ? "Bỏ ghim khỏi yêu thích" : "Ghim vào yêu thích";
            bool canSetKey = inFavoritesTab && !state.IsAdmin && state.IsFavorite(t.Id);
            // Không kiểm tra thư mục ở đây: ổ mạng mất kết nối sẽ làm cửa sổ hiện chậm. Khi bấm mới kiểm tra
            // File ngoài ổ C không kiểm tra ở đây: ổ mạng mất thì đứng giao diện, và lúc mở còn bản sao đã tải
            bool isMissing = !t.IsFolder && !WorkCopy.IsOutside(t.FullPath) && !File.Exists(t.FullPath);
            string? key = canSetKey ? state.ToolKeyOf(t.Id)?.ToString() : null;
            bool isDuplicate = isOwn && duplicates.Contains(t.Id);
            return new ToolItemView(t, ToolIcon.Raise(ToolIcon.Create(t, iconFolders, look.IconSize)), isMissing, pinText, state.IsAdmin, isOwn)
            {
                IsDuplicate = isDuplicate,
                CanSetKey = canSetKey,
                Note = isMissing ? (isOwn ? "Không tìm thấy file" : MissingNote) : isDuplicate ? "Đã có ở Mặc định" : key,
                IsKeyNote = !isMissing && !isDuplicate && key is not null && look.TileHeight >= MinKeyBoxHeight,
                NameParts = isSearch ? [.. ToolSearch.Split(t.Name, query!).Select(p => new TextPart(p.Text, p.IsMatch ? highlight : null))] : [new(t.Name, null)],
            };
        }

        // Nhóm mặc định đứng đầu và không có tiêu đề; admin chỉ thấy nhóm này
        ToolGroupView[] FavoriteGroups() => [
            new ToolGroupView(null, [.. catalog!.DefaultTools.Select(CreateItem)]),
            .. state.IsAdmin ? [] : settings.Favorites.Groups.Select(g =>
                new ToolGroupView(g.Name, [.. g.Items.Select(state.FindFavorite).OfType<CatalogTool>().Select(CreateItem)]))];

        // Tìm ở mọi tab; tool chỉ có trong nhóm mặc định và tool cá nhân nằm ở nhóm ★
        ToolGroupView[] SearchGroups()
        {
            IEnumerable<CatalogTool> own = state.IsAdmin ? [] : settings.Favorites.Items.Where(i => i.IsOwn).Select(state.FindFavorite).OfType<CatalogTool>();
            return [
                new ToolGroupView("★ Yêu thích", [.. catalog!.Tools.Where(t => t.TabId == FavoritesTabId).Concat(own).Where(t => ToolSearch.Matches(t.Name, query!)).Select(CreateItem)]),
                .. catalog.Tabs.Select(tab => new ToolGroupView(tab.Name,
                    [.. catalog.Tools.Where(t => t.TabId == tab.Id && ToolSearch.Matches(t.Name, query!)).Select(CreateItem)]))];
        }

        // Tool không còn trong danh mục và nhóm không có gì để hiện thì bỏ qua
        ToolGroupView[] groups = catalog is null ? []
            : isSearch ? SearchGroups()
            : isFavorites ? FavoriteGroups()
            : [new ToolGroupView(null, [.. catalog.Tools.Where(t => t.TabId == tabId).Select(CreateItem)])];
        groups = [.. groups.Where(g => g.Tools.Count > 0)];
        // Khi tìm luôn ghi tab của tool
        if (groups.Length == 1 && !isSearch) groups[0] = groups[0] with { Title = null };

        DateTime time = now ?? DateTime.Now;
        ToolItemView RecentItem((CatalogTool Tool, DateTime At) r)
        {
            ToolItemView item = CreateRaw(r.Tool);
            bool already = item.IsOwn || r.Tool.TabId == FavoritesTabId || (!state.IsAdmin && catalog!.DefaultTools.Contains(r.Tool));
            return FitName(item with
            {
                Note = item.IsMissing ? item.Note : look.TileHeight >= 44 ? Ago(time - r.At) : null,
                IsKeyNote = false,
                IsDuplicate = false,
                CanSetKey = false,
                ShowEdit = false,
                PinText = already && !state.IsAdmin ? "Đã có trong yêu thích" : item.PinText,
                PinEnabled = !already || state.IsAdmin,
            }, look, Math.Max(200, look.TileWidth));
        }

        bool emptyFavorites = catalog is not null && groups.Length == 0 && inFavoritesTab && !state.IsAdmin;
        bool nothingFound = catalog is not null && groups.Length == 0 && isSearch;
        CatalogTab? firstTab = emptyFavorites ? catalog!.Tabs.FirstOrDefault(tab => catalog.Tools.Any(t => t.TabId == tab.Id)) : null;
        var view = new LauncherView
        {
            Tabs = catalog is null ? [] : [
                new TabItemView(FavoritesTabId, "★", isFavorites),
                .. catalog.Tabs.Select(t => new TabItemView(t.Id, t.Name, t.Id == tabId))],
            Groups = groups,
            Message = catalog is null
                ? "Bấm Cập nhật để lấy về từ máy chủ công ty."
                : groups.Length > 0 ? null
                : isSearch ? "Thử gõ ít chữ hơn."
                : isFavorites && state.IsAdmin ? "Nhóm mặc định chưa có tool. Bấm phải vào một tool để thêm,\nhoặc thêm ở Thiết lập, trang Cá nhân."
                : isFavorites ? "Mở một tab, bấm phải vào tool rồi chọn Ghim vào yêu thích."
                : "Tab này chưa có tool.",
            MessageGlyph = emptyFavorites ? "\uE734" : nothingFound ? "\uE721" : null,
            MessageTitle = catalog is null ? "Máy này chưa có danh sách tool" : emptyFavorites ? "Chưa có tool yêu thích" : nothingFound ? $"Không có tool nào khớp \"{query!.Trim()}\"" : null,
            ActionText = catalog is null ? "Cập nhật" : firstTab is not null ? $"Xem tool ở {firstTab.Name}" : null,
            ActionTabId = firstTab?.Id,
            CanAddOwn = emptyFavorites,
            MessageNote = catalog is null ? "Vẫn lỗi? Hãy báo người quản lý tool." : null,
            SearchTipVisibility = query is null ? Visibility.Collapsed : Visibility.Visible,
            AddToolVisibility = query is null && !state.IsAdmin && catalog is not null ? Visibility.Visible : Visibility.Collapsed,
            PreviewNote = state.IsAdmin ? Visibility.Visible : Visibility.Collapsed,
            NewsText = state.News is null ? null : "Có bản cập nhật mới.",
                Columns = look.Columns,
            Rows = look.Rows,
            TileHeight = look.TileHeight,
            FontSize = look.FontSize,
            ContentWidth = contentWidth,
            CanShowRecent = inFavoritesTab && catalog is not null,
            RecentItems = inFavoritesTab && catalog is not null ? [.. state.RecentTools().Select(RecentItem)] : [],
            // Một cột ô cùng chiều rộng với ô trên launcher, cộng lề và đường kẻ ngăn
            RecentWidth = RecentWidthOf(look),
            PanelBrush = ColorMath.Frozen(background),
            TextEffect = look.TextEffect,
        };
        view.Paint(colors);
        return view;
    }

    /// <summary>Thời gian kể từ lần mở, ví dụ "10 phút trước".</summary>
    public static string Ago(TimeSpan span) => span.TotalMinutes < 1 ? "Vừa xong"
        : span.TotalHours < 1 ? $"{(int)span.TotalMinutes} phút trước"
        : span.TotalDays < 1 ? $"{(int)span.TotalHours} giờ trước"
        : span.TotalDays < 2 ? "Hôm qua"
        : $"{(int)span.TotalDays} ngày trước";
}
