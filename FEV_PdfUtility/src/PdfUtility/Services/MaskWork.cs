using System.IO;
using System.Windows;
using Fev.PdfUtility.Models;

namespace Fev.PdfUtility.Services;

/// <summary>Các việc của chức năng Che cần vẽ trang: ảnh nền khi lưu, trang xem trước.</summary>
public static class MaskWork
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
}
