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
        return Normalize(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).All(target.Contains);
    }
}
