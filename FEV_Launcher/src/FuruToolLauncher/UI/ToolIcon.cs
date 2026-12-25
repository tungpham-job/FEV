using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FuruToolLauncher.Core;
using ShapePath = System.Windows.Shapes.Path;

namespace FuruToolLauncher.UI;

/// <summary>Tạo hình icon 28x28 của tool theo ba nguồn: có sẵn, file ảnh, hoặc lấy từ exe.</summary>
public static class ToolIcon
{
    private const double Size = 28;
    private static readonly FontFamily SymbolFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    // Kéo thanh trượt giao diện làm ô tool được dựng lại liên tục, nên không đọc lại file chưa đổi
    private static readonly Dictionary<string, (DateTime Time, BitmapSource? Image)> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static FrameworkElement Create(CatalogTool tool, IReadOnlyList<string> iconFolders)
    {
        BitmapSource? image = tool.IconSource switch
        {
            IconSource.File => LoadFromFolders(iconFolders, tool.Icon),
            // Ưu tiên file icon admin đã trích sẵn; chưa có thì lấy thẳng từ exe trên máy
            IconSource.Exe => LoadFromFolders(iconFolders, tool.Icon) ?? Cached(tool.FullPath, ExtractFromExe),
            _ => null,
        };
        if (image is not null) return CreateImage(image);
        return tool.IconSource == IconSource.Builtin
            ? CreateBuiltin(IconLibrary.Get(tool.Icon), tool.IconColor)
            : CreateBuiltin(IconLibrary.Get(null), null);
    }

    public static FrameworkElement CreateBuiltin(BuiltinIcon icon, string? color)
    {
        Color background = ColorMath.Parse(Catalog.IsColor(color) ? color! : IconLibrary.FallbackColor);
        Brush symbol = ColorMath.Frozen(ColorMath.SymbolOn(background));

        FrameworkElement content = icon.Path is not null
            ? new Viewbox
            {
                Width = 18,
                Height = 18,
                Child = new Canvas
                {
                    Width = 24,
                    Height = 24,
                    Children =
                    {
                        new ShapePath
                        {
                            Data = Geometry.Parse(icon.Path),
                            Stroke = symbol,
                            StrokeThickness = 1.9,
                            StrokeStartLineCap = PenLineCap.Round,
                            StrokeEndLineCap = PenLineCap.Round,
                            StrokeLineJoin = PenLineJoin.Round,
                        },
                    },
                },
            }
            : new TextBlock
            {
                Text = ((char)Convert.ToInt32(icon.Glyph, 16)).ToString(),
                FontFamily = SymbolFont,
                FontSize = 17,
                Foreground = symbol,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };

        return new Border
        {
            Width = Size,
            Height = Size,
            CornerRadius = new CornerRadius(6),
            Background = ColorMath.Frozen(background),
            Child = content,
        };
    }

    public static FrameworkElement CreateImage(BitmapSource image)
    {
        var element = new Image { Source = image, Width = Size, Height = Size, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(element, BitmapScalingMode.HighQuality);
        return element;
    }

    private static BitmapSource? LoadFromFolders(IReadOnlyList<string> folders, string? name)
    {
        // Chỉ nhận tên file, không nhận đường dẫn
        if (string.IsNullOrWhiteSpace(name) || Path.GetFileName(name) != name) return null;
        return folders.Select(f => Cached(Path.Combine(f, name), LoadFile)).FirstOrDefault(i => i is not null);
    }

    private static BitmapSource? Cached(string path, Func<string, BitmapSource?> load)
    {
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

    /// <summary>Trả về null nếu không đọc được file .ico hoặc .png.</summary>
    public static BitmapSource? LoadFile(string path)
    {
        try
        {
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            BitmapDecoder decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            // File .ico có nhiều cỡ: lấy cỡ nhỏ nhất vẫn đủ nét khi màn hình phóng to 200 %, không có thì lấy cỡ lớn nhất
            BitmapFrame frame = decoder.Frames.OrderBy(f => f.PixelWidth).ThenByDescending(f => f.Format.BitsPerPixel)
                .FirstOrDefault(f => f.PixelWidth >= Size * 2) ?? decoder.Frames.MaxBy(f => f.PixelWidth)!;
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

    /// <summary>Trả về null nếu exe không có icon.</summary>
    public static BitmapSource? ExtractFromExe(string path)
    {
        try
        {
            using System.Drawing.Icon? icon = System.Drawing.Icon.ExtractIcon(path, 0, 64) ?? System.Drawing.Icon.ExtractAssociatedIcon(path);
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
