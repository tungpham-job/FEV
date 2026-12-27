using System.Globalization;
using System.Text;

namespace FuruToolLauncher.Core;

/// <summary>Tìm tool theo tên: không phân biệt hoa thường, không cần gõ dấu tiếng Việt, chữ Nhật nửa và đủ độ rộng như nhau.</summary>
public static class ToolSearch
{
    /// <summary>
    /// Chỉ bỏ dấu của chữ Latin, để "tủ điện" khớp với "tu dien"; dấu biến âm của kana (ガ, パ) vẫn giữ,
    /// nếu không "ガ" sẽ khớp nhầm với "カ".
    /// </summary>
    public static string Normalize(string text)
    {
        string decomposed = text.Normalize(NormalizationForm.FormKC).Normalize(NormalizationForm.FormD);
        var result = new StringBuilder(decomposed.Length);
        char lastBase = '\0';
        foreach (char c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                if (lastBase <= '\u024F') continue;
            }
            else lastBase = c;
            result.Append(c switch { 'đ' or 'Đ' => 'd', _ => c });
        }
        return result.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    /// <summary>Mọi từ trong câu tìm đều có trong tên, theo thứ tự bất kỳ.</summary>
    public static bool Matches(string name, string query)
    {
        string target = Normalize(name);
        return Words(query).All(target.Contains);
    }

    private static string[] Words(string query) => Normalize(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Tách tên ở những chỗ khớp với câu tìm; ghép các phần lại luôn được đúng tên ban đầu.</summary>
    public static IReadOnlyList<(string Text, bool IsMatch)> Split(string name, string query)
    {
        // Chuẩn hóa từng chữ để biết mỗi ký tự đã chuẩn hóa thuộc chữ nào trong tên
        var letters = new List<string>();
        var owner = new List<int>();
        var target = new StringBuilder();
        for (TextElementEnumerator e = StringInfo.GetTextElementEnumerator(name); e.MoveNext();)
        {
            string normal = Normalize(e.GetTextElement());
            target.Append(normal);
            owner.AddRange(Enumerable.Repeat(letters.Count, normal.Length));
            letters.Add(e.GetTextElement());
        }

        var hit = new bool[letters.Count];
        string all = target.ToString();
        foreach (string word in Words(query))
        {
            int at = all.IndexOf(word, StringComparison.Ordinal);
            for (int i = at; at >= 0 && i < at + word.Length; i++) hit[owner[i]] = true;
        }

        var parts = new List<(string Text, bool IsMatch)>();
        for (int i = 0; i < letters.Count; i++)
        {
            if (parts.Count > 0 && parts[^1].IsMatch == hit[i]) parts[^1] = (parts[^1].Text + letters[i], hit[i]);
            else parts.Add((letters[i], hit[i]));
        }
        return parts;
    }
}
