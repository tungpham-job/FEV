using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using Fev.PdfUtility.Models;

namespace Fev.PdfUtility.Services;

/// <summary>Số trang cũ tìm được trên các trang của một file: vùng trên trang kết quả của trang mẫu, chữ đọc được, có phải chữ thật không.</summary>
public sealed record FoundNumber(Rect Area, Size Reference, string Sample, bool IsText);

/// <summary>Các việc của chức năng Che cần vẽ trang: ảnh nền khi lưu, trang xem trước, tìm số trang cũ.</summary>
public static partial class MaskWork
{
    /// <summary>Độ phân giải lấy nền khi lưu: khoảng 200 dpi.</summary>
    public const double SaveScale = 200.0 / 72;

    /// <summary>
    /// Điểm ảnh che của từng vùng trên trang (cùng thứ tự với <see cref="PageState.Masks"/>), lấy từ phần trang quanh vùng được vẽ lại
    /// ở <paramref name="scale"/> điểm ảnh mỗi point. Null khi trang không có vùng cần ảnh.
    /// </summary>
    public static async Task<IReadOnlyList<MaskPixels?>?> ImagesAsync(PdfSource source, PageState state, double scale = SaveScale)
    {
        if (state.Masks is not { } masks || state.SourcePath is not { } path || !masks.Any(m => m.NeedsPixels)) return null;
        var list = new List<MaskPixels?>();
        foreach (var mask in masks)
        {
            if (!mask.NeedsPixels)
            {
                list.Add(null);
                continue;
            }
            var need = mask.Method == MaskMethod.CopyNearby ? Rect.Union(mask.Area, PageMask.Nearby(mask.Area, mask.Side)) : mask.Area;
            need.Inflate(3, 3);
            need.Intersect(new Rect(state.SourceSize));
            // Vùng nằm hẳn ngoài trang thì không có gì để che
            if (need.IsEmpty)
            {
                list.Add(MaskPixels.Nothing);
                continue;
            }
            var image = await source.RenderAreaAsync(path, state.SourceIndex, need, scale)
                ?? throw new InvalidDataException($"Không vẽ được nền để che trang {state.SourceIndex + 1} của {Path.GetFileName(path)}.");
            list.Add(MaskPaint.Paint(image, need, mask) ?? MaskPixels.Nothing);
        }
        return list;
    }

    /// <summary>
    /// Lấy nền cho mọi trang có vùng "Tô theo nền" / "Lấy nền bên cạnh" trước khi ghi file. <paramref name="progress"/> nhận số trang đã xong.
    /// </summary>
    public static async Task<IReadOnlyList<ExportPage>> WithImagesAsync(PdfSource source, IReadOnlyList<ExportPage> pages, Action<int>? progress, CancellationToken cancel)
    {
        if (!pages.Any(p => p.Images is null && p.State.Masks?.Any(m => m.NeedsPixels) == true)) return pages;
        var list = new List<ExportPage>(pages.Count);
        foreach (var page in pages)
        {
            cancel.ThrowIfCancellationRequested();
            list.Add(page.Images is null ? page with { Images = await ImagesAsync(source, page.State) } : page);
            progress?.Invoke(list.Count);
        }
        return list;
    }

    /// <summary>
    /// Số trang cũ dạng: 3 · 3 / 16 · 3/16 · - 3 - · P.3 · Page 3 · 3 of 16. Nhóm 1 là số trang.
    /// </summary>
    [GeneratedRegex(@"^(?:[-–—]\s*)?(?:(?:P|p|Page|page|PAGE|ページ|頁)\.?\s*)?(\d{1,4})(?:\s*(?:/|／|of|OF)\s*\d{1,4})?(?:\s*[-–—])?$")]
    private static partial Regex NumberPattern();

    /// <summary>Phần trên / dưới của trang kết quả nơi thường đặt số trang.</summary>
    private const double Band = 0.18;

    /// <summary>
    /// Tìm số trang cũ trên các trang <paramref name="pages"/> (cùng một file, theo thứ tự trong tài liệu) bằng nhận dạng chữ trên vài
    /// trang mẫu: chỗ có số ở phần trên / dưới trang, cùng vị trí trên các trang mẫu và số tăng đúng theo trang.
    /// <paramref name="countText"/> đếm chữ thật trong một vùng, để biết số đó xoá được hay nằm trong ảnh. Null khi không tìm thấy.
    /// </summary>
    public static async Task<FoundNumber?> FindNumberAsync(PdfSource source, IReadOnlyList<PageState> pages, Func<PageState, Rect, Task<int>> countText)
    {
        if (pages.Count == 0 || pages[0].SourcePath is not { } path) return null;
        var picks = new[] { 0, 1, pages.Count / 2, pages.Count - 1 }.Where(i => i < pages.Count).Distinct().ToList();
        var samples = new List<(PageState State, PageLayout Layout, List<(int Number, Rect Area, string Text)> Found)>();
        foreach (var pick in picks)
        {
            var state = pages[pick];
            var layout = PageLayout.Of(state);
            var lines = await source.RecognizeAsync(path, state.SourceIndex, new Rect(state.SourceSize), 2.6);
            samples.Add((state, layout, Candidates(lines, layout)));
        }
        // Trang đầu có thể là bìa không có số, hoặc nhận dạng sót: trang mẫu nào cũng được lấy làm gốc để so
        (int Score, List<(int, Rect, string)> Match, int Reference)? best = null;
        for (var at = 0; at < samples.Count; at++)
        foreach (var first in samples[at].Found)
        {
            var origin = samples[at];
            var final = origin.Layout.Final;
            var match = new List<(int, Rect, string)> { first };
            foreach (var other in samples.Where((_, i) => i != at))
            {
                var delta = other.State.SourceIndex - origin.State.SourceIndex;
                var hit = other.Found
                    .Select(c => (c.Number, Area: MaskGeometry.Anchor(c.Area, other.Layout.Final, final), c.Text))
                    .Where(c => c.Number - first.Number == delta && Math.Abs(Center(c.Area).X - Center(first.Area).X) < 30 && Math.Abs(Center(c.Area).Y - Center(first.Area).Y) < 15)
                    .Cast<(int, Rect, string)?>().FirstOrDefault();
                if (hit is { } h) match.Add(h);
            }
            // Số trang của trang mẫu đầu khớp với thứ tự trang trong file thì cộng thêm điểm
            var score = match.Count * 2 + (first.Number == origin.State.SourceIndex + 1 ? 1 : 0);
            if (best is null || score > best.Value.Score) best = (score, match, at);
        }
        // Nhiều trang thì phải khớp ở ít nhất 2 trang mẫu; một trang thì số phải đúng thứ tự trang trong file (để không nhầm ngày, mã…)
        if (best is not { } chosen) return null;
        var reference = samples[chosen.Reference];
        var size = reference.Layout.Final;
        if (samples.Count > 1 ? chosen.Match.Count < 2 : chosen.Match[0].Item1 != reference.State.SourceIndex + 1) return null;
        var area = chosen.Match.Select(m => m.Item2).Aggregate(Rect.Union);
        // Chừa chỗ cho số nhiều chữ số hơn ở trang sau
        area.Inflate(area.Height * 0.6, Math.Max(2, area.Height * 0.15));
        area.Intersect(new Rect(size));
        var isText = await countText(reference.State, MaskGeometry.ToSource(reference.Layout, area)) > 0;
        return new FoundNumber(area, size, chosen.Match[0].Item3, isText);
    }

    private static Point Center(Rect r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);

    /// <summary>Các cụm từ (1–4 từ liền nhau trên một dòng) có dạng số trang, nằm ở phần trên / dưới trang kết quả.</summary>
    private static List<(int Number, Rect Area, string Text)> Candidates(IReadOnlyList<IReadOnlyList<(string Text, Rect Box)>> lines, PageLayout layout)
    {
        var size = layout.Final;
        var found = new List<(int, Rect, string)>();
        foreach (var line in lines)
        {
            var words = line.Select(w => (w.Text, Box: MaskGeometry.ToFinal(layout, w.Box))).ToList();
            for (var start = 0; start < words.Count; start++)
            {
                for (var count = 1; count <= 4 && start + count <= words.Count; count++)
                {
                    var part = words.GetRange(start, count);
                    var text = string.Join(" ", part.Select(w => w.Text));
                    var match = NumberPattern().Match(text);
                    if (!match.Success || !int.TryParse(match.Groups[1].Value, out var number)) continue;
                    var box = part.Select(w => w.Box).Aggregate(Rect.Union);
                    var y = Center(box).Y;
                    if (y > size.Height * Band && y < size.Height * (1 - Band)) continue;
                    // Cụm phải là cả một nhóm tách riêng: hai bên không dính chữ khác
                    var left = start > 0 ? words[start - 1].Box : (Rect?)null;
                    var right = start + count < words.Count ? words[start + count].Box : (Rect?)null;
                    var gap = box.Height * 1.2;
                    if (left is { } l && box.Left - l.Right < gap || right is { } r && r.Left - box.Right < gap) continue;
                    found.Add((number, box, text));
                }
            }
        }
        return found;
    }
}
