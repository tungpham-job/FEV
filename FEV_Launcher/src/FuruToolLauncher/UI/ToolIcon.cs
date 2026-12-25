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

    public static FrameworkElement Create(CatalogTool tool, string iconFolder)
    {
        ImageSource? image = tool.IconSource switch
        {
            IconSource.File => LoadFile(iconFolder, tool.Icon),
            // Ưu tiên file icon admin đã trích sẵn; chưa có thì lấy thẳng từ exe trên máy
            IconSource.Exe => LoadFile(iconFolder, tool.Icon) ?? ExtractFromExe(tool.FullPath),
            _ => null,
        };
        if (image is not null)
        {
            var element = new Image { Source = image, Width = Size, Height = Size, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(element, BitmapScalingMode.HighQuality);
            return element;
        }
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

    private static ImageSource? LoadFile(string folder, string? name)
    {
        // Chỉ nhận tên file, không nhận đường dẫn
        if (string.IsNullOrWhiteSpace(name) || Path.GetFileName(name) != name) return null;
        try
        {
            string path = Path.Combine(folder, name);
            if (!File.Exists(path)) return null;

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
            Log.Write($"Không đọc được icon {name}: {ex.Message}");
            return null;
        }
    }

    private static ImageSource? ExtractFromExe(string path)
    {
        if (!File.Exists(path)) return null;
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
