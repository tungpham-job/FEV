using System.Globalization;
using System.Text;

namespace Fev.PdfUtility.Models;

/// <summary>Đọc danh sách số trang người dùng gõ, vd: "1-3, 6".</summary>
public static class PageNumbers
{
    /// <summary>Danh sách số trang viết gọn: 1, 2, 3, 6 → "1-3, 6".</summary>
    public static string Format(IEnumerable<int> pages)
    {
        var list = pages.Distinct().Order().ToList();
        var parts = new List<string>();
        for (var i = 0; i < list.Count; i++)
        {
            var end = i;
            while (end + 1 < list.Count && list[end + 1] == list[end] + 1) end++;
            parts.Add(end == i ? $"{list[i]}" : $"{list[i]}-{list[end]}");
            i = end;
        }
        return string.Join(", ", parts);
    }

    /// <summary>
    /// Các số trang (từ 1, tăng dần, không trùng), hoặc null khi gõ sai hoặc có số ngoài 1–<paramref name="count"/>.
    /// Nhận cả chữ số, dấu phẩy và gạch nối toàn góc của bộ gõ tiếng Nhật.
    /// </summary>
    public static IReadOnlyList<int>? Parse(string text, int count)
    {
        text = text.Normalize(NormalizationForm.FormKC).Replace('、', ',').Replace('ー', '-').Replace('–', '-').Replace('~', '-');
        var pages = new SortedSet<int>();
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var ends = part.Split('-', StringSplitOptions.TrimEntries);
            if (ends.Length > 2 || !Number(ends[0], out var from) || !Number(ends[^1], out var to)) return null;
            for (var i = Math.Min(from, to); i <= Math.Max(from, to); i++) pages.Add(i);
        }
        return pages.Count == 0 ? null : pages.ToList();

        bool Number(string s, out int value) =>
            int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= 1 && value <= count;
    }
}
