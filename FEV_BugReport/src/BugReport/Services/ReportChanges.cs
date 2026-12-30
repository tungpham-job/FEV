using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Fev.BugReport.Models;

namespace Fev.BugReport.Services;

/// <summary>
/// Viết cột "Chi tiết" của nhật ký: số mục theo loại khi Lưu mới, và đã đổi gì khi Lưu sửa
/// (so với lúc bấm Sửa). Chỉ ghi mã mục, không chép nội dung báo cáo vào nhật ký.
/// </summary>
public static class ReportChanges
{
    /// <summary>File nhỏ hơn mức này được so cả nội dung; file lớn hơn (video) so kích thước và giờ sửa, vì chép file giữ nguyên giờ sửa.</summary>
    private const long HashLimit = 1 << 20;

    /// <summary>Mã hiển thị theo thứ tự, như <see cref="BugItem.Number"/>: BUG-001, BUG-002, SUG-001…</summary>
    public static List<string> Codes(IEnumerable<ReportKind> kinds)
    {
        int bugs = 0, suggestions = 0;
        return [.. kinds.Select(k => k == ReportKind.Suggestion ? $"SUG-{++suggestions:000}" : $"BUG-{++bugs:000}")];
    }

    /// <summary>Lưu mới: "BUG 2, SUG 1"; loại không có mục nào thì bỏ.</summary>
    public static string KindCounts(IEnumerable<ReportKind> kinds)
    {
        var list = kinds.ToList();
        var parts = new List<string>();
        var bugs = list.Count(k => k == ReportKind.Bug);
        var suggestions = list.Count(k => k == ReportKind.Suggestion);
        if (bugs > 0) parts.Add($"BUG {bugs}");
        if (suggestions > 0) parts.Add($"SUG {suggestions}");
        return string.Join(", ", parts);
    }

    /// <summary>Chụp lại báo cáo vừa tải về (mọi mục đang có trong kho trên máy), để lúc lưu so được.</summary>
    public static ReportSource Snapshot(SavedReport info, BugStore store, string assignee = "")
    {
        var items = store.LoadAll(out _);
        var codes = Codes(items.Select(b => b.Kind));
        return new ReportSource(info.Title, info.ToolName, info.ToolCode, info.Department, info.Proposer,
            [.. items.Select((b, i) => new SourceItem(b.Id, codes[i], Fingerprint(b, store.FolderOf(b.Id))))], assignee);
    }

    /// <summary>
    /// Dấu vân tay một mục: nội dung chữ, loại, mức độ, trạng thái, và mọi file ảnh, video, phần sửa trong thư mục mục.
    /// Bỏ qua file dự phòng (.bak), file đang ghi (.tmp) và bản nháp sửa video chưa lưu.
    /// </summary>
    public static string Fingerprint(BugItem bug, string folder)
    {
        var text = new StringBuilder();
        foreach (var value in new[] { bug.Title, bug.Steps, bug.Actual, bug.Expected, bug.Kind.ToString(), bug.Severity.ToString(), bug.Status.ToString() })
            text.Append(value).Append('\u001f');
        if (Directory.Exists(folder))
        {
            var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                .Select(f => (Path: f, Name: Path.GetRelativePath(folder, f)))
                .Where(f => !IsSkipped(f.Name))
                .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var (path, name) in files)
            {
                var file = new FileInfo(path);
                text.Append(name.ToUpperInvariant()).Append('|').Append(file.Length.ToString(CultureInfo.InvariantCulture)).Append('|');
                text.Append(file.Length <= HashLimit
                    ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))
                    : file.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture));
                text.Append('\u001e');
            }
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private static bool IsSkipped(string name) =>
        name.Equals("report.json", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".video.draft.json", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Lưu sửa: so báo cáo sắp lưu với lúc bấm Sửa. Ví dụ
    /// "Tiêu đề: "A" → "B"; thêm 1 mục (BUG-004); bớt 1 mục (SUG-003); sửa 1 mục (BUG-001)".
    /// Mục thêm, sửa ghi mã trong báo cáo mới; mục bớt ghi mã lúc tải về. Báo cáo tải về từ bản cũ (chưa chụp lại) thì trống.
    /// </summary>
    public static string Describe(ReportSource? before, SavedReport now, IReadOnlyList<BugItem> items, BugStore store, string assignee = "")
    {
        if (before is null) return "";
        var parts = new List<string>();
        void Field(string label, string from, string to)
        {
            if (from != to) parts.Add($"{label}: \"{from}\" → \"{to}\"");
        }
        Field("Tiêu đề", before.Title, now.Title);
        Field("Tên công cụ", before.ToolName, now.ToolName);
        Field("Mã công cụ", before.ToolCode, now.ToolCode);
        Field("Bộ phận", before.Department, now.Department);
        Field("Người đề xuất", before.Proposer, now.Proposer);
        Field("Người phụ trách", before.Assignee.Length > 0 ? before.Assignee : ReportTracking.Unassigned, assignee.Length > 0 ? assignee : ReportTracking.Unassigned);

        var codes = Codes(items.Select(b => b.Kind));
        var old = before.Items.GroupBy(i => i.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        List<string> added = [], changed = [];
        for (var i = 0; i < items.Count; i++)
        {
            if (!old.TryGetValue(items[i].Id, out var was)) added.Add(codes[i]);
            else if (was.Fingerprint != Fingerprint(items[i], store.FolderOf(items[i].Id))) changed.Add(codes[i]);
        }
        var kept = items.Select(b => b.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var removed = before.Items.Where(i => !kept.Contains(i.Id)).Select(i => i.Code).ToList();
        var orderBefore = before.Items.Where(i => kept.Contains(i.Id)).Select(i => i.Id);
        var orderNow = items.Where(b => old.ContainsKey(b.Id)).Select(b => b.Id);
        void Items(string verb, List<string> list)
        {
            if (list.Count > 0) parts.Add($"{verb} {list.Count} mục ({string.Join(", ", list)})");
        }
        Items("thêm", added);
        Items("bớt", removed);
        Items("sửa", changed);
        if (!orderBefore.SequenceEqual(orderNow, StringComparer.OrdinalIgnoreCase)) parts.Add("đổi thứ tự mục");
        return parts.Count == 0 ? "Không đổi nội dung" : string.Join("; ", parts);
    }
}
