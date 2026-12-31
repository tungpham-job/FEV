using System.Windows;
using System.Windows.Media.Imaging;
using Fev.PdfUtility.Models;

namespace Fev.PdfUtility.Services;

/// <summary>
/// Vẽ trang nguồn cho màn hình. Trang có vùng "Xoá chữ" được dựng lại bằng đúng phần ghi PDF (chỉ xoá chữ) rồi mới vẽ,
/// nên chữ nào không xoá được (nằm trong ảnh) thì trên màn hình cũng vẫn thấy, như trong file sẽ lưu.
/// </summary>
public sealed class PageRender(PdfSource source)
{
    private readonly object _lock = new();
    private PdfExport.Session? _session;

    /// <summary>Quên các file đang giữ (khi mở tài liệu khác hoặc file nguồn đã đổi nội dung).</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _session?.Dispose();
            _session = null;
        }
    }

    /// <summary>Ảnh trang nguồn như khi xem, chưa cắt / xoay thêm, rộng <paramref name="width"/> pixel. Null khi vẽ lỗi.</summary>
    public async Task<BitmapSource?> SourceAsync(PageState state, int width)
    {
        if (state.SourcePath is not { } path) return null;
        if (state.EraseKey.Length == 0) return await source.RenderAsync(path, state.SourceIndex, width);
        var bytes = await ErasedAsync(state, state.Masks!.Where(m => m.Method == MaskMethod.EraseText).ToList());
        // Không dựng được thì hiện trang gốc (chữ chưa xoá), không giả như đã xoá
        return (bytes is null ? null : await PdfSource.RenderBytesAsync(bytes, width)) ?? await source.RenderAsync(path, state.SourceIndex, width);
    }

    /// <summary>
    /// Như <see cref="SourceAsync"/> nhưng chỉ vẽ phần <paramref name="area"/> (point, trang như khi xem), <paramref name="scale"/> điểm ảnh mỗi point.
    /// Phóng sâu thì vẽ riêng chỗ đang xem như vậy, vì ảnh cả trang đủ nét sẽ quá lớn.
    /// </summary>
    public async Task<BitmapSource?> SourceAreaAsync(PageState state, Rect area, double scale)
    {
        if (state.SourcePath is not { } path) return null;
        if (state.EraseKey.Length == 0) return await source.RenderAreaAsync(path, state.SourceIndex, area, scale);
        var bytes = await ErasedAsync(state, state.Masks!.Where(m => m.Method == MaskMethod.EraseText).ToList());
        return (bytes is null ? null : await PdfSource.RenderBytesAsync(bytes, area, scale)) ?? await source.RenderAreaAsync(path, state.SourceIndex, area, scale);
    }

    /// <summary>Trang nguồn đã xoá chữ, thành một file PDF trong bộ nhớ. Null khi không dựng được.</summary>
    private Task<byte[]?> ErasedAsync(PageState state, IReadOnlyList<PageMask> erase)
    {
        var plain = state with { Crop = null, Rotation = 0, Masks = erase };
        var password = source.PasswordOf(state.SourcePath!);
        return Task.Run(() =>
        {
            try
            {
                lock (_lock) return PdfExport.SaveToBytes(new ExportPage(plain, null), _ => password, _session ??= new PdfExport.Session());
            }
            catch (Exception)
            {
                return null;
            }
        });
    }

    /// <summary>
    /// Có comment nằm đè lên vùng không (khi lưu, comment vẫn hiện trên vùng che). Ô bao của comment thường rộng hơn nét thấy được,
    /// nên chạm ô bao rồi còn so hình vùng đó khi có và không có comment. Không so được thì coi là có đè.
    /// </summary>
    public async Task<bool> HasCommentAsync(PageState state, Rect area)
    {
        var (any, drawn) = await AskAsync(state, default, d => PdfExport.CommentAt(d, state.SourceIndex, state.SourceSize, area));
        if (!any || !drawn) return any;
        var seen = Rect.Intersect(area, new Rect(state.SourceSize));
        if (seen.IsEmpty) return false;
        if (await ErasedAsync(state, []) is not { } with) return true;
        try
        {
            var without = await Task.Run(() => PdfExport.WithoutComments(with));
            const double scale = 2;
            var (before, after) = await PairAsync(
                engine => PdfSource.RenderBytesAsync(with, seen, scale, engine),
                engine => PdfSource.RenderBytesAsync(without, seen, scale, engine));
            return before is null || after is null || Differs(before, after);
        }
        catch (Exception)
        {
            return true;
        }
    }
    /// <summary>
    /// Số đoạn chữ sẽ mất khỏi trang khi xoá chữ trong <paramref name="area"/> (trang nguồn như khi xem). 0 hoặc -1: không xoá được,
    /// vì vùng không có chữ, hay chữ chỉ là lớp ẩn để tìm kiếm còn số nhìn thấy nằm trong ảnh (bản scan đã nhận dạng chữ):
    /// xoá lớp ẩn thì hình trang vẫn y nguyên, nên phải so hình trước và sau khi xoá.
    /// </summary>
    public async Task<int> CountTextAsync(PageState state, Rect area)
    {
        var count = await AskAsync(state, -1, d => PdfExport.CountTextAt(d, state.SourceIndex, state.SourceSize, area));
        if (count <= 0) return count;
        var seen = Rect.Intersect(area, new Rect(state.SourceSize));
        if (seen.IsEmpty || await ErasedAsync(state, [new PageMask(0, area, MaskMethod.EraseText, default, PageMask.White, MaskScope.ThisPage)]) is not { } erased) return -1;
        const double scale = 2;
        var (before, after) = await PairAsync(
            engine => source.RenderAreaAsync(state.SourcePath!, state.SourceIndex, seen, scale, engine),
            engine => PdfSource.RenderBytesAsync(erased, seen, scale, engine));
        return before is not null && after is not null && Differs(before, after) ? count : 0;
    }

    /// <summary>Hai ảnh đem so phải do cùng một bộ vẽ: hai bộ vẽ cho màu và nét hơi khác nhau, so chéo sẽ tưởng là có thay đổi.</summary>
    private static async Task<(BitmapSource?, BitmapSource?)> PairAsync(Func<PdfEngine, Task<BitmapSource?>> first, Func<PdfEngine, Task<BitmapSource?>> second)
    {
        if (await first(PdfEngine.Pdfium) is { } a && await second(PdfEngine.Pdfium) is { } b) return (a, b);
        return (await first(PdfEngine.Windows), await second(PdfEngine.Windows));
    }

    private static bool Differs(BitmapSource a, BitmapSource b)
    {
        if (a.PixelWidth != b.PixelWidth || a.PixelHeight != b.PixelHeight) return true;
        byte[] x = Bytes(a), y = Bytes(b);
        for (var i = 0; i < x.Length; i++)
            if (Math.Abs(x[i] - y[i]) > 16) return true;
        return false;

        static byte[] Bytes(BitmapSource image)
        {
            var bgra = new FormatConvertedBitmap(image, System.Windows.Media.PixelFormats.Bgra32, null, 0);
            var data = new byte[bgra.PixelWidth * 4 * bgra.PixelHeight];
            bgra.CopyPixels(data, bgra.PixelWidth * 4, 0);
            return data;
        }
    }

    private Task<T> AskAsync<T>(PageState state, T unknown, Func<PdfSharp.Pdf.PdfDocument, T> ask)
    {
        if (state.SourcePath is not { } path) return Task.FromResult(unknown);
        var password = source.PasswordOf(path);
        return Task.Run(() =>
        {
            try
            {
                lock (_lock) return ask((_session ??= new PdfExport.Session()).Open(path, password));
            }
            catch (Exception)
            {
                return unknown;
            }
        });
    }
}
