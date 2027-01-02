using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FuruToolLauncher.Core;
using ShapePath = System.Windows.Shapes.Path;

namespace FuruToolLauncher.UI;

/// <summary>Tạo hình icon của tool, mặc định 28x28, theo ba nguồn: có sẵn, file ảnh, hoặc lấy từ exe.</summary>
public static class ToolIcon
{
    private const double Size = 28;
    // Đủ nét cho cỡ icon lớn nhất (80) hoặc khi màn hình phóng to
    private const int SourcePixels = 128;
    private const long MaxUserFileBytes = 1024 * 1024;
    private static readonly FontFamily SymbolFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    // Kéo thanh trượt giao diện làm ô tool được dựng lại liên tục, nên không đọc lại file chưa đổi
    private static readonly Dictionary<string, (DateTime Time, BitmapSource? Image)> Cache = new(StringComparer.OrdinalIgnoreCase);

    // Ổ mạng mất kết nối có thể chờ hàng chục giây, nên đọc ngầm và tạm dùng icon mặc định
    private const long RecheckRemoteAfter = 30_000;
    private static readonly Dictionary<string, RemoteIcon> RemoteCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, (DateTime Time, Shortcut? Link)> Links = new(StringComparer.OrdinalIgnoreCase);

    private sealed class RemoteIcon
    {
        public DateTime Time;
        public BitmapSource? Image;
        public bool IsLoading;
        public long NextCheck;
    }

    /// <summary>Vừa đọc xong một icon ở ổ mạng; nơi hiển thị cần dựng lại.</summary>
    public static event Action? IconArrived;

    /// <summary>File có nằm ở ổ mạng không. Chỉ thay khi kiểm thử.</summary>
    public static Func<string, bool> IsRemote { get; set; } = path =>
        Path.GetPathRoot(path) is { Length: > 0 } root
        && (root.StartsWith(@"\\") || new DriveInfo(root).DriveType is DriveType.Network or DriveType.NoRootDirectory);

    public static FrameworkElement Create(CatalogTool tool, IReadOnlyList<string> iconFolders, double size = Size)
    {
        BitmapSource? image = tool.IconSource switch
        {
            IconSource.File => LoadFromFolders(iconFolders, tool.Icon),
            // Ưu tiên file icon admin đã trích sẵn; chưa có thì lấy thẳng từ exe trên máy
            IconSource.Exe => LoadFromFolders(iconFolders, tool.Icon) ?? FromExe(tool.FullPath),
            _ => null,
        };
        if (image is not null) return CreateImage(image, size);
        if (tool.IconSource == IconSource.Builtin) return CreateBuiltin(IconLibrary.Get(tool.Icon), tool.IconColor, size);
        return !tool.IsFolder && Catalog.IsDocument(tool.FullPath) ? CreateBadge(tool.FullPath, size) : CreateDefault(tool.IsFolder, size);
    }

    /// <summary>Icon mặc định của file tài liệu: ô màu theo loại, ghi phần mở rộng.</summary>
    public static FrameworkElement CreateBadge(string path, double size = Size)
    {
        string type = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        string color = type switch
        {
            "XLSX" or "XLSM" or "XLS" or "XLSB" or "CSV" => "#1F7A45",
            "DOCX" or "DOC" => "#2B5FB3",
            "PPTX" or "PPT" => "#B7521E",
            "PDF" => "#B3362C",
            _ => "#5D6775",
        };
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(Math.Round(size * 0.2)),
            Background = ColorMath.Frozen(ColorMath.Parse(color)),
            Child = new TextBlock
            {
                Text = type.Length > 3 ? type[..3] : type,
                Foreground = Brushes.White,
                FontSize = size * 0.3,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
    }

    /// <summary>Icon khi người dùng chưa chọn icon nào.</summary>
    public static FrameworkElement CreateDefault(bool isFolder, double size = Size) => isFolder
        ? CreateBuiltin(IconLibrary.Get(IconLibrary.FolderId), IconLibrary.FolderColor, size)
        : CreateBuiltin(IconLibrary.Get(null), null, size);

    public static FrameworkElement CreateBuiltin(BuiltinIcon icon, string? color, double size = Size)
    {
        Color background = ColorMath.Parse(Catalog.IsColor(color) ? color! : IconLibrary.FallbackColor);
        Brush symbol = ColorMath.Frozen(ColorMath.SymbolOn(background));

        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(Math.Round(size * 0.2)),
            Background = ColorMath.Frozen(background),
            Child = CreateSymbol(icon, symbol, size / Size * 18),
        };
    }

    private static readonly System.Windows.Media.Effects.DropShadowEffect IconShadow = CreateShadow(7, 2, 0.45);
    // Bóng của icon đang được nhấc lên khi rê chuột
    private static readonly System.Windows.Media.Effects.DropShadowEffect LiftedShadow = CreateShadow(10, 4, 0.55);

    private static System.Windows.Media.Effects.DropShadowEffect CreateShadow(double blur, double depth, double opacity)
    {
        var shadow = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = blur, ShadowDepth = depth, Direction = 270, Opacity = opacity };
        shadow.Freeze();
        return shadow;
    }

    /// <summary>Làm icon nổi lên khỏi nền launcher: bóng đổ, và ánh sáng từ trên xuống với icon có sẵn.</summary>
    public static FrameworkElement Raise(FrameworkElement icon)
    {
        icon.Effect = IconShadow;
        if (icon is Border { Background: SolidColorBrush { Color: var color } } box)
        {
            var light = new LinearGradientBrush(ColorMath.Mix(color, Colors.White, 0.16), ColorMath.Mix(color, Colors.Black, 0.12), 90);
            light.Freeze();
            box.Background = light;
        }
        return icon;
    }

    /// <summary>Đậm bóng khi icon được nhấc lên, trả lại khi hạ xuống. Icon không có bóng thì giữ nguyên.</summary>
    public static void Lift(FrameworkElement icon, bool lifted)
    {
        if (icon.Effect == IconShadow || icon.Effect == LiftedShadow) icon.Effect = lifted ? LiftedShadow : IconShadow;
    }

    /// <summary>Chỉ phần nét vẽ, không có ô nền. Không truyền màu thì theo màu chữ xung quanh.</summary>
    public static FrameworkElement CreateSymbol(BuiltinIcon icon, Brush? brush, double size)
    {
        if (icon.Path is null)
        {
            var text = new TextBlock
            {
                Text = ((char)Convert.ToInt32(icon.Glyph, 16)).ToString(),
                FontFamily = SymbolFont,
                FontSize = size * 17 / 18,
                FontWeight = FontWeights.Normal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            if (brush is not null) text.Foreground = brush;
            return text;
        }

        var shape = new ShapePath
        {
            Data = Geometry.Parse(icon.Path),
            StrokeThickness = 1.9,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
        };
        if (brush is not null) shape.Stroke = brush;
        else shape.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding
        {
            Path = new PropertyPath(TextElement.ForegroundProperty),
            RelativeSource = System.Windows.Data.RelativeSource.Self,
        });
        return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 24, Height = 24, Children = { shape } } };
    }

    public static FrameworkElement CreateImage(BitmapSource image, double size = Size)
    {
        var element = new Image { Source = image, Width = size, Height = size, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(element, BitmapScalingMode.HighQuality);
        return element;
    }

    private static BitmapSource? LoadFromFolders(IReadOnlyList<string> folders, string? name)
    {
        // Chỉ nhận tên file, không nhận đường dẫn
        if (string.IsNullOrWhiteSpace(name) || Path.GetFileName(name) != name) return null;
        return folders.Select(f => Cached(Path.Combine(f, name), LoadFile)).FirstOrDefault(i => i is not null);
    }

    /// <summary>Shortcut nằm trên máy vẫn có thể lấy icon từ ổ mạng.</summary>
    private static BitmapSource? FromExe(string path)
    {
        if (!Shortcut.IsShortcut(path) || IsRemote(path)) return Cached(path, ExtractFromExe);
        if (!File.Exists(path)) return null;
        DateTime time = File.GetLastWriteTimeUtc(path);
        if (!Links.TryGetValue(path, out var known) || known.Time != time) Links[path] = known = (time, Shortcut.Read(path));
        return known.Link is { IconFile.Length: > 0 } link && IsRemote(link.IconFile)
            ? CachedRemote($"{link.IconFile},{link.IconIndex}", link.IconFile, file => Extract(file, link.IconIndex))
            : Cached(path, ExtractFromExe);
    }

    /// <summary>Không chờ: trả về hình đã đọc lần trước, hoặc null nếu chưa có.</summary>
    private static BitmapSource? CachedRemote(string key, string path, Func<string, BitmapSource?> load)
    {
        if (!RemoteCache.TryGetValue(key, out RemoteIcon? entry)) RemoteCache[key] = entry = new RemoteIcon();
        if (!entry.IsLoading && Environment.TickCount64 >= entry.NextCheck) _ = LoadRemoteAsync(entry, path, load);
        return entry.Image;
    }

    private static async Task LoadRemoteAsync(RemoteIcon entry, string path, Func<string, BitmapSource?> load)
    {
        entry.IsLoading = true;
        DateTime known = entry.Time;
        (DateTime time, BitmapSource? image) = await Task.Run(() =>
        {
            if (!File.Exists(path)) return (known, null);
            DateTime found = File.GetLastWriteTimeUtc(path);
            return (found, found == known ? null : load(path));
        });
        entry.IsLoading = false;
        entry.NextCheck = Environment.TickCount64 + RecheckRemoteAfter;
        // Mất kết nối hoặc file chưa đổi: giữ hình đang có
        if (image is null) return;
        (entry.Time, entry.Image) = (time, image);
        IconArrived?.Invoke();
    }

    private static BitmapSource? Cached(string path, Func<string, BitmapSource?> load)
    {
        if (IsRemote(path)) return CachedRemote(path, path, load);
        if (!File.Exists(path)) return null;
        DateTime time = File.GetLastWriteTimeUtc(path);
        if (Cache.TryGetValue(path, out var entry) && entry.Time == time) return entry.Image;
        BitmapSource? image = load(path);
        Cache[path] = (time, image);
        return image;
    }

    public static byte[] ToPng(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    /// <summary>Kiểm tra và đọc file icon do người dùng chọn. Trả về null kèm lỗi để hiện nếu không dùng được.</summary>
    public static BitmapSource? LoadUserFile(string file, out string error)
    {
        error = "";
        if (Path.GetExtension(file).ToLowerInvariant() is not (".ico" or ".png")) error = "Chỉ dùng được file .ico hoặc .png.";
        else if (new FileInfo(file) is not { Exists: true, Length: <= MaxUserFileBytes }) error = "File icon không có hoặc lớn hơn 1 MB.";
        else if (LoadFile(file) is { } image) return image;
        else error = "Không đọc được file icon này.";
        return null;
    }

    /// <summary>Trả về null nếu không đọc được file .ico hoặc .png.</summary>
    public static BitmapSource? LoadFile(string path)
    {
        try
        {
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            BitmapDecoder decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            // File .ico có nhiều cỡ: lấy cỡ nhỏ nhất vẫn đủ nét, không có thì lấy cỡ lớn nhất
            BitmapFrame frame = decoder.Frames.OrderBy(f => f.PixelWidth).ThenByDescending(f => f.Format.BitsPerPixel)
                .FirstOrDefault(f => f.PixelWidth >= SourcePixels) ?? decoder.Frames.MaxBy(f => f.PixelWidth)!;
            frame.Freeze();
            return frame;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException
            or FileFormatException or ArgumentException or COMException or OverflowException)
        {
            Log.Write($"Không đọc được icon {path}: {ex.Message}");
            return null;
        }
    }

    /// <summary>Loại file có thể chứa icon riêng: exe, scr và shortcut.</summary>
    public static bool HasIcon(string path) => Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".scr" || Shortcut.IsShortcut(path);

    /// <summary>Nhận file có <see cref="HasIcon"/>. Trả về null nếu không có icon.</summary>
    public static BitmapSource? ExtractFromExe(string path)
    {
        if (!Shortcut.IsShortcut(path)) return Extract(path, 0);
        return Shortcut.Read(path) is { IconFile.Length: > 0 } link ? Extract(link.IconFile, link.IconIndex) : null;
    }

    private static BitmapSource? Extract(string path, int index)
    {
        try
        {
            using System.Drawing.Icon? icon = System.Drawing.Icon.ExtractIcon(path, index, SourcePixels) ?? System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon is null) return null;
            BitmapSource source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or ExternalException)
        {
            Log.Write($"Không lấy được icon từ {path}: {ex.Message}");
            return null;
        }
    }
}
