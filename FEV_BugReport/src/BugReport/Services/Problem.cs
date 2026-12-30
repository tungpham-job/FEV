using System.Text.RegularExpressions;

namespace Fev.BugReport.Services;

/// <summary>Lời lỗi đưa lên giao diện: bỏ đường dẫn file, thư mục khỏi thông báo của Windows.</summary>
public static partial class Problem
{
    [GeneratedRegex(@"\s*['""]?(?:[A-Za-z]:\\|\\\\)[^'""\r\n]*['""]?")]
    private static partial Regex Paths();

    public static string Reason(Exception ex) => Paths().Replace(ex.Message, "").Trim();
}
