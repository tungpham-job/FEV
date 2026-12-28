using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using Fev.PdfUtility.Models;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Fev.PdfUtility.Services;

/// <summary>Một trang cần ghi: trạng thái và phần vẽ thêm (header/footer, dải che) đúng như đang thấy trên màn hình.</summary>
public sealed record ExportPage(PageState State, PageOverlay? Overlay);

/// <summary>
/// Ghi tài liệu ra file PDF bằng PDFsharp.
/// Trang không đổi gì (hoặc chỉ xoay) được chép nguyên, giữ cả liên kết và ghi chú.
/// Trang có vùng in / đổi khổ / header-footer được dựng lại: nội dung gốc được bọc trong một phép biến đổi và vùng cắt,
/// nên nét vẽ và chữ vẫn là vector, không bị đổi thành ảnh.
/// </summary>
public static class PdfExport
{
    /// <summary>
    /// Ghi ra file tạm rồi mới thay file đích, nên lỗi giữa chừng không làm hỏng file cũ.
    /// <paramref name="backup"/>: giữ bản cũ của file đích thành &lt;tên&gt;.pdf.bak.
    /// <paramref name="progress"/> nhận số trang đã xong. Huỷ qua <paramref name="cancel"/> thì ném
    /// <see cref="OperationCanceledException"/> và file đích giữ nguyên như trước.
    /// <paramref name="passwordOf"/> cho mật khẩu của file nguồn; file ghi ra không có mật khẩu.
    /// </summary>
    public static void Save(IReadOnlyList<ExportPage> pages, string target, bool backup, IProgress<int>? progress = null, CancellationToken cancel = default,
        Func<string, string?>? passwordOf = null)
    {
        SystemFontResolver.Install();
        var sources = new Dictionary<string, PdfDocument>(StringComparer.OrdinalIgnoreCase);
        var folder = Path.GetDirectoryName(Path.GetFullPath(target))!;
        var temp = Path.Combine(folder, $"~{Path.GetFileNameWithoutExtension(target)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var output = new PdfDocument())
            {
                output.Info.Creator = "FEV PDF Utility";
                for (var i = 0; i < pages.Count; i++)
                {
                    cancel.ThrowIfCancellationRequested();
                    AddPage(output, sources, passwordOf, pages[i].State, pages[i].Overlay);
                    progress?.Report(i + 1);
                }
                output.Save(temp);
            }
            // Lần cuối còn huỷ được: sau dòng này file đích đã bị thay
            cancel.ThrowIfCancellationRequested();
            if (!File.Exists(target)) File.Move(temp, target);
            else File.Replace(temp, target, backup ? target + ".bak" : null);
        }
        finally
        {
            foreach (var source in sources.Values) source.Dispose();
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static void AddPage(PdfDocument output, Dictionary<string, PdfDocument> sources, Func<string, string?>? passwordOf, PageState state, PageOverlay? overlay)
    {
        var layout = PageLayout.Of(state);
        PdfPage page;
        if (state.IsBlank)
        {
            page = output.AddPage();
            page.MediaBox = new PdfRectangle(new XRect(0, 0, layout.Final.Width, layout.Final.Height));
        }
        else
        {
            var source = OpenSource(sources, state.SourcePath!, passwordOf?.Invoke(state.SourcePath!));
            if (state.SourceIndex >= source.PageCount)
                throw new InvalidDataException($"{Path.GetFileName(state.SourcePath)} không còn trang {state.SourceIndex + 1}. File có thể đã bị thay đổi sau khi mở.");
            page = output.AddPage(source.Pages[state.SourceIndex]);
            if (state.Reshaped || overlay is not null) Reshape(page, state, layout);
            else if (state.Rotation != 0) page.Elements.SetInteger("/Rotate", (RotationOf(page) + state.Rotation) % 360);
        }
        if (overlay is not null) DrawOverlay(page, layout.Final, overlay);
    }

    private static PdfDocument OpenSource(Dictionary<string, PdfDocument> sources, string path, string? password)
    {
        if (sources.TryGetValue(path, out var document)) return document;
        try
        {
            // Đọc hết vào bộ nhớ để không khoá file, vì có thể đang lưu đè lên chính nó
            document = Read(File.ReadAllBytes(path), password);
        }
        catch (Exception ex) when (ex is not IOException and not UnauthorizedAccessException)
        {
            throw new InvalidDataException($"Không đọc được {Path.GetFileName(path)} để ghi (file có thể bị khoá chỉnh sửa hoặc hỏng).\n{ex.Message}");
        }
        sources[path] = document;
        return document;
    }

    /// <summary>Đọc bằng PDFsharp để chép trang. Cũng dùng lúc mở file có mật khẩu, để biết ngay là sau này có lưu được không.</summary>
    internal static PdfDocument Read(byte[] bytes, string? password) => string.IsNullOrEmpty(password)
        ? PdfReader.Open(new MemoryStream(bytes), PdfDocumentOpenMode.Import)
        : PdfReader.Open(new MemoryStream(bytes), password, PdfDocumentOpenMode.Import);

    private static int RotationOf(PdfPage page) => ((page.Elements.GetInteger("/Rotate") % 360) + 360) % 360;

    /// <summary>Phần trang hiện ra khi xem: CropBox (nếu có) giao MediaBox, toạ độ PDF gốc dưới-trái.</summary>
    private static Rect VisibleBox(PdfPage page)
    {
        var media = ToRect(page.Elements.GetRectangle("/MediaBox"));
        if (!page.Elements.ContainsKey("/CropBox")) return media;
        var crop = ToRect(page.Elements.GetRectangle("/CropBox"));
        crop.Intersect(media);
        return crop.IsEmpty ? media : crop;
    }

    private static Rect ToRect(PdfRectangle r) =>
        new(new Point(r.X1, r.Y1), new Point(r.X2, r.Y2));

    /// <summary>
    /// Dựng lại trang theo <paramref name="layout"/>: trang mới có khổ Final, /Rotate = 0,
    /// nội dung gốc được biến đổi (xoay có sẵn → cắt → co giãn vào khổ giấy → xoay thêm) và cắt theo vùng nội dung.
    /// </summary>
    private static void Reshape(PdfPage page, PageState state, PageLayout layout)
    {
        var box = VisibleBox(page);
        var r0 = RotationOf(page);
        double w0 = box.Width, h0 = box.Height;
        var visual = r0 % 180 == 0 ? new Size(w0, h0) : new Size(h0, w0);
        // Kích thước Windows.Data.Pdf đọc được và PDFsharp đọc được phải như nhau; nếu lệch thì quy đổi theo tỉ lệ
        var kx = state.SourceSize.Width / visual.Width;
        var ky = state.SourceSize.Height / visual.Height;
        var height = layout.Final.Height;

        Point ToFinal(double x, double y)
        {
            double a = x - box.Left, b = box.Bottom - y;  // toạ độ trên-trái của trang chưa xoay
            var (u, v) = r0 switch
            {
                90 => (h0 - b, a),
                180 => (w0 - a, h0 - b),
                270 => (b, w0 - a),
                _ => (a, b),
            };
            var p = layout.Map(new Point(u * kx, v * ky));
            return new Point(p.X, height - p.Y);
        }

        var o = ToFinal(0, 0);
        var ex = ToFinal(1, 0);
        var ey = ToFinal(0, 1);
        double[] m = [ex.X - o.X, ex.Y - o.Y, ey.X - o.X, ey.Y - o.Y, o.X, o.Y];
        var clip = layout.Content;

        var prefix = $"q {N(clip.X)} {N(height - clip.Bottom)} {N(clip.Width)} {N(clip.Height)} re W n {string.Join(' ', m.Select(N))} cm\n";
        page.Contents.PrependContent().CreateStream(Encoding.ASCII.GetBytes(prefix));
        page.Contents.AppendContent().CreateStream(Encoding.ASCII.GetBytes("\nQ\n"));

        page.MediaBox = new PdfRectangle(new XRect(0, 0, layout.Final.Width, layout.Final.Height));
        foreach (var key in new[] { "/CropBox", "/BleedBox", "/TrimBox", "/ArtBox", "/Rotate" }) page.Elements.Remove(key);

        MoveAnnotations(page, m);
    }

    /// <summary>Dời ô của liên kết / ghi chú theo cùng phép biến đổi, để vẫn nằm đúng chỗ trên trang mới.</summary>
    private static void MoveAnnotations(PdfPage page, double[] m)
    {
        if (page.Elements.GetArray("/Annots") is not { } annots) return;
        foreach (var item in annots.Elements)
        {
            var annot = item is PdfSharp.Pdf.Advanced.PdfReference reference ? reference.Value as PdfDictionary : item as PdfDictionary;
            if (annot is null || !annot.Elements.ContainsKey("/Rect")) continue;
            var r = annot.Elements.GetRectangle("/Rect");
            var points = new[] { (r.X1, r.Y1), (r.X2, r.Y1), (r.X1, r.Y2), (r.X2, r.Y2) }
                .Select(p => new Point(m[0] * p.Item1 + m[2] * p.Item2 + m[4], m[1] * p.Item1 + m[3] * p.Item2 + m[5])).ToArray();
            annot.Elements["/Rect"] = new PdfRectangle(new XPoint(points.Min(p => p.X), points.Min(p => p.Y)), new XPoint(points.Max(p => p.X), points.Max(p => p.Y)));
        }
    }

    /// <summary>Vẽ dải che rồi chữ 6 ô lên trang (toạ độ trên-trái, khổ <paramref name="size"/>).</summary>
    private static void DrawOverlay(PdfPage page, Size size, PageOverlay overlay)
    {
        using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
        foreach (var (band, top) in new[] { (overlay.Top, true), (overlay.Bottom, false) })
        {
            if (!band.On) continue;
            var h = band.HeightMm * Papers.Mm;
            var (r, g, b) = band.Rgb;
            var brush = new XSolidBrush(XColor.FromArgb(r, g, b));
            for (var third = 0; third < 3; third++)
                if (band.Part(third))
                    gfx.DrawRectangle(brush, third * size.Width / 3, top ? 0 : size.Height - h, size.Width / 3 + 0.5, h);
        }

        if (overlay.Texts.All(string.IsNullOrEmpty)) return;
        var fonts = new Dictionary<string, XFont>();
        XFont FontOf(string family) => fonts.TryGetValue(family, out var f) ? f : fonts[family] = new XFont(family, overlay.FontSize);
        var main = FontOf(HeaderFooter.FontFamily);
        var ascent = overlay.FontSize * main.Metrics.Ascent / main.Metrics.UnitsPerEm;
        var descent = overlay.FontSize * main.Metrics.Descent / main.Metrics.UnitsPerEm;
        var margin = HeaderFooter.MarginMm * Papers.Mm;
        for (var i = 0; i < 6; i++)
        {
            if (string.IsNullOrEmpty(overlay.Texts[i])) continue;
            // Mỗi đoạn chữ có thể dùng font khác (chữ Nhật / tiếng Việt), nên vẽ từng đoạn trên cùng đường chân chữ
            var runs = TextRuns.Split(overlay.Texts[i]).Select(r => (r.Text, Font: FontOf(r.Family))).ToList();
            var widths = runs.Select(r => gfx.MeasureString(r.Text, r.Font).Width).ToList();
            var total = widths.Sum();
            var x = (i % 3) switch
            {
                0 => margin,
                1 => (size.Width - total) / 2,
                _ => size.Width - margin - total,
            };
            var baseline = i < 3 ? margin + ascent : size.Height - margin - descent;
            for (var r = 0; r < runs.Count; r++)
            {
                gfx.DrawString(runs[r].Text, runs[r].Font, XBrushes.Black, x, baseline, XStringFormats.BaseLineLeft);
                x += widths[r];
            }
        }
    }

    private static string N(double value) => Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture);
}
