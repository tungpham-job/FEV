using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Fev.PdfUtility.Models;
using PdfSharp.Fonts;

namespace Fev.PdfUtility.Services;

/// <summary>
/// Cho PDFsharp dùng mọi font đã cài trong Windows, kể cả font dạng bộ (.ttc) như Yu Gothic, Meiryo.
/// WPF cho biết file và số thứ tự font trong bộ; PDFsharp đọc file đó và nhúng phần chữ đã dùng vào PDF.
/// </summary>
public sealed class SystemFontResolver : IFontResolver
{
    private static readonly ConcurrentDictionary<string, byte[]> Files = new(StringComparer.OrdinalIgnoreCase);
    private static int _installed;

    /// <summary>Gắn vào PDFsharp, chỉ một lần cho cả ứng dụng.</summary>
    public static void Install()
    {
        if (Interlocked.Exchange(ref _installed, 1) == 0) GlobalFontSettings.FontResolver = new SystemFontResolver();
    }

    public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic)
    {
        var typeface = new Typeface(new FontFamily(familyName), italic ? FontStyles.Italic : FontStyles.Normal,
            bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
        if (!typeface.TryGetGlyphTypeface(out var glyph)) return null;
        var uri = glyph.FontUri;
        var index = int.TryParse(uri.Fragment.TrimStart('#'), out var n) ? n : 0;
        var simulateBold = bold && glyph.Weight.ToOpenTypeWeight() < 600;
        var simulateItalic = italic && glyph.Style == FontStyles.Normal;
        return new FontResolverInfo($"{uri.LocalPath}#{index}", simulateBold, simulateItalic);
    }

    public byte[]? GetFont(string faceName) => Files.GetOrAdd(faceName, name =>
    {
        var cut = name.LastIndexOf('#');
        var bytes = File.ReadAllBytes(name[..cut]);
        return IsCollection(bytes) ? Extract(bytes, int.Parse(name[(cut + 1)..])) : bytes;
    });

    private static bool IsCollection(byte[] data) => data.Length > 12 && data[0] == 't' && data[1] == 't' && data[2] == 'c' && data[3] == 'f';

    /// <summary>
    /// Tách font thứ <paramref name="index"/> trong bộ .ttc thành một file .ttf riêng (PDFsharp chưa đọc được .ttc):
    /// chép bảng mục lục của font đó và các bảng dữ liệu nó dùng, đặt lại vị trí từng bảng.
    /// </summary>
    private static byte[] Extract(byte[] data, int index)
    {
        static uint U32(byte[] d, int at) => (uint)(d[at] << 24 | d[at + 1] << 16 | d[at + 2] << 8 | d[at + 3]);
        static int U16(byte[] d, int at) => d[at] << 8 | d[at + 1];
        static void Put32(byte[] d, int at, uint v)
        {
            d[at] = (byte)(v >> 24);
            d[at + 1] = (byte)(v >> 16);
            d[at + 2] = (byte)(v >> 8);
            d[at + 3] = (byte)v;
        }

        var count = (int)U32(data, 8);
        if (index < 0 || index >= count) index = 0;
        var font = (int)U32(data, 12 + 4 * index);
        var tables = U16(data, font + 4);
        var header = 12 + 16 * tables;
        var size = header + Enumerable.Range(0, tables).Sum(t => ((int)U32(data, font + 12 + 16 * t + 12) + 3) & ~3);
        var result = new byte[size];
        Array.Copy(data, font, result, 0, header);
        var at = header;
        for (var t = 0; t < tables; t++)
        {
            var record = 12 + 16 * t;
            var offset = (int)U32(data, font + record + 8);
            var length = (int)U32(data, font + record + 12);
            Array.Copy(data, offset, result, at, length);
            Put32(result, record + 8, (uint)at);
            at += (length + 3) & ~3;
        }
        return result;
    }
}

/// <summary>
/// Chia chữ thành các đoạn theo font có đủ ký tự: mặc định dùng <see cref="HeaderFooter.FontFamily"/> (đủ tiếng Việt),
/// ký tự font đó không có thì lấy font đầu tiên trong <see cref="Families"/> có. Màn hình (WPF) cũng tự chuyển font theo cùng thứ tự.
/// </summary>
public static class TextRuns
{
    // Nhật, Hàn, Trung giản thể, Trung phồn thể, Thái, ký hiệu, emoji, chữ Hán hiếm. Font máy không có thì bỏ qua
    public static readonly string[] Families =
    [
        HeaderFooter.FontFamily, "Yu Gothic UI", "Malgun Gothic", "Microsoft YaHei UI", "Microsoft JhengHei UI", "Leelawadee UI",
        "Segoe UI Symbol", "Segoe UI Emoji", "SimSun-ExtB",
    ];
    private static readonly ConcurrentDictionary<string, IDictionary<int, ushort>?> Maps = new();

    public static IReadOnlyList<(string Text, string Family)> Split(string text)
    {
        var runs = new List<(string, string)>();
        var start = 0;
        string? family = null;
        // Đi theo từng ký tự Unicode: emoji và chữ Hán hiếm gồm 2 char, không được cắt đôi
        for (int i = 0, step; i < text.Length; i += step)
        {
            System.Text.Rune.DecodeFromUtf16(text.AsSpan(i), out var rune, out step);
            // Dấu ghép và ký tự nối đi theo chữ đứng trước
            var joins = System.Text.Rune.GetUnicodeCategory(rune) is System.Globalization.UnicodeCategory.NonSpacingMark
                or System.Globalization.UnicodeCategory.Format;
            var pick = joins && family is not null ? family : FamilyFor(rune);
            if (family is not null && pick != family)
            {
                runs.Add((text[start..i], family));
                start = i;
            }
            family = pick;
        }
        if (family is not null) runs.Add((text[start..], family));
        return runs;
    }

    private static string FamilyFor(System.Text.Rune rune)
    {
        if (System.Text.Rune.IsWhiteSpace(rune)) return Families[0];
        foreach (var family in Families)
            if (Map(family) is { } map && map.ContainsKey(rune.Value)) return family;
        return Families[0];
    }

    private static IDictionary<int, ushort>? Map(string family) => Maps.GetOrAdd(family, name =>
        new Typeface(name).TryGetGlyphTypeface(out var glyph) ? glyph.CharacterToGlyphMap : null);
}
