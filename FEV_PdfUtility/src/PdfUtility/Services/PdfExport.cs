using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using Fev.PdfUtility.Models;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace Fev.PdfUtility.Services;

/// <summary>
/// Một trang cần ghi: trạng thái và header/footer đúng như đang thấy trên màn hình.
/// <see cref="Images"/>: điểm ảnh che của từng vùng trong <see cref="PageState.Masks"/> (cùng thứ tự; null với vùng không cần ảnh).
/// </summary>
public sealed record ExportPage(PageState State, PageOverlay? Overlay, IReadOnlyList<MaskPixels?>? Images = null);

/// <summary>
/// Ghi tài liệu ra file PDF bằng PDFsharp.
/// Trang không đổi gì (hoặc chỉ xoay) được chép nguyên, giữ cả liên kết và ghi chú.
/// Trang có vùng in / đổi khổ / header-footer được dựng lại: nội dung gốc được bọc trong một phép biến đổi và vùng cắt,
/// nên nét vẽ và chữ vẫn là vector, không bị đổi thành ảnh.
/// </summary>
public static class PdfExport
{
    /// <summary>Xoá thật nội dung ngoài vùng in. Chỉ bài thử tắt đi để so hình với cách chỉ che.</summary>
    internal static bool CutContent { get; set; } = true;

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
        var folder = Path.GetDirectoryName(Path.GetFullPath(target))!;
        var temp = Path.Combine(folder, $"~{Path.GetFileNameWithoutExtension(target)}.{Guid.NewGuid():N}.tmp");
        try
        {
            Write(pages, output => output.Save(temp), progress, cancel, passwordOf, null);
            // Lần cuối còn huỷ được: sau dòng này file đích đã bị thay
            cancel.ThrowIfCancellationRequested();
            if (!File.Exists(target)) File.Move(temp, target);
            else File.Replace(temp, target, backup ? target + ".bak" : null);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    /// <summary>File nguồn đã đọc và chuẩn bị sẵn, để dựng nhiều lần từng trang xem trước mà không phải đọc lại cả file.</summary>
    internal sealed class Session : IDisposable
    {
        internal Dictionary<string, PdfDocument> Sources { get; } = new(StringComparer.OrdinalIgnoreCase);
        internal PdfKeep Keep { get; } = new();

        public PdfDocument Open(string path, string? password) => OpenSource(Sources, Keep, path, password);

        public void Dispose()
        {
            foreach (var source in Sources.Values) source.Dispose();
            Sources.Clear();
        }
    }

    /// <summary>Dựng một trang thành file PDF trong bộ nhớ, để xem trước đúng như khi lưu (vd. kết quả xoá chữ).</summary>
    internal static byte[] SaveToBytes(ExportPage page, Func<string, string?>? passwordOf, Session session)
    {
        using var stream = new MemoryStream();
        Write([page], output => output.Save(stream, closeStream: false), null, default, passwordOf, session);
        return stream.ToArray();
    }

    private static void Write(IReadOnlyList<ExportPage> pages, Action<PdfDocument> save, IProgress<int>? progress, CancellationToken cancel,
        Func<string, string?>? passwordOf, Session? session)
    {
        SystemFontResolver.Install();
        var sources = session?.Sources ?? new Dictionary<string, PdfDocument>(StringComparer.OrdinalIgnoreCase);
        var placed = new HashSet<PdfDictionary>();
        // Trang xem trước: chuẩn bị file nguồn bằng bản gốc của phiên, ghi nhận trang bằng bản riêng của lần này
        if (session is not null)
            foreach (var path in pages.Select(p => p.State.SourcePath).OfType<string>()) session.Open(path, passwordOf?.Invoke(path));
        var keep = session?.Keep.Next() ?? new PdfKeep();
        try
        {
            using var output = new PdfDocument();
            output.Info.Creator = "FEV PDF Utility";
            for (var i = 0; i < pages.Count; i++)
            {
                cancel.ThrowIfCancellationRequested();
                AddPage(output, sources, placed, keep, passwordOf, pages[i]);
                progress?.Report(i + 1);
            }
            keep.Finish(output);
            // PDFsharp sửa /P của comment mỗi lần chép lại trang nguồn, kể cả comment đã nằm trên trang trước: đặt lại ở cuối
            foreach (var page in output.Pages)
                foreach (var annot in (page.Elements.GetArray("/Annots")?.Elements ?? Enumerable.Empty<PdfItem>()).Select(Target).OfType<PdfDictionary>())
                    if (annot.Elements.ContainsKey("/P")) annot.Elements["/P"] = page.Reference!;
            save(output);
        }
        finally
        {
            if (session is null)
                foreach (var source in sources.Values) source.Dispose();
        }
    }

    /// <summary>
    /// Số đoạn chữ nằm trong <paramref name="area"/> (trang nguồn như khi xem, point) của trang <paramref name="index"/>:
    /// để biết vùng che có chữ để xoá hay chỉ là ảnh. -1 khi không đọc được.
    /// </summary>
    internal static int CountTextAt(PdfDocument document, int index, Size sourceSize, Rect area)
    {
        if (index < 0 || index >= document.PageCount) return -1;
        var page = document.Pages[index];
        var view = PdfToView(page, sourceSize);
        if (!view.HasInverse) return -1;
        view.Invert();
        return ContentCut.CountText(document, page, [Bounds(view, area)]);
    }

    /// <summary>
    /// Có comment / ô nhập liệu đang hiện mà ô bao của nó chạm vào <paramref name="area"/> không: chúng nằm trên nội dung trang nên không bị che khi lưu.
    /// Drawn = true: chỉ chạm các comment có hình vẽ sẵn, ô bao thường rộng hơn nét (tô sáng, nét vẽ, khung rỗng), nên phải xem hình mới biết có đè thật không.
    /// </summary>
    internal static (bool Any, bool Drawn) CommentAt(PdfDocument document, int index, Size sourceSize, Rect area)
    {
        if (index < 0 || index >= document.PageCount) return default;
        var page = document.Pages[index];
        var view = PdfToView(page, sourceSize);
        var hit = (page.Elements.GetArray("/Annots")?.Elements ?? Enumerable.Empty<PdfItem>()).Select(Target).OfType<PdfDictionary>().Where(a =>
            a.Elements.GetName("/Subtype") is not ("/Popup" or "/Link")
            // Ẩn (2) hoặc không hiện trên màn hình (32); trả lời của comment khác không có hình trên trang
            && (a.Elements.GetInteger("/F") & 34) == 0 && !(a.Elements.GetName("/Subtype") == "/Text" && a.Elements.ContainsKey("/IRT"))
            && a.Elements.ContainsKey("/Rect") && Bounds(view, ToRect(a.Elements.GetRectangle("/Rect"))).IntersectsWith(area)).ToList();
        return (hit.Count > 0, hit.All(a => a.Elements.ContainsKey("/AP") && a.Elements.GetName("/Subtype") is
            "/Highlight" or "/Underline" or "/StrikeOut" or "/Squiggly" or "/Ink" or "/Square" or "/Circle" or "/Line" or "/PolyLine" or "/Polygon" or "/FreeText" or "/Stamp"));
    }

    /// <summary>File một trang trong bộ nhớ, bỏ hết comment.</summary>
    internal static byte[] WithoutComments(byte[] pdf)
    {
        using var document = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Modify);
        document.Pages[0].Elements.Remove("/Annots");
        using var stream = new MemoryStream();
        document.Save(stream, closeStream: false);
        return stream.ToArray();
    }
    private static Rect Bounds(System.Windows.Media.Matrix m, Rect r)
    {
        var points = new[] { r.TopLeft, r.TopRight, r.BottomLeft, r.BottomRight }.Select(m.Transform).ToList();
        return new Rect(new Point(points.Min(p => p.X), points.Min(p => p.Y)), new Point(points.Max(p => p.X), points.Max(p => p.Y)));
    }

    /// <summary>
    /// Phép biến đổi từ toạ độ PDF của trang nguồn (gốc dưới-trái) sang trang như khi xem (gốc trên-trái, đã tính /Rotate có sẵn,
    /// cùng kích thước <paramref name="sourceSize"/> mà Windows.Data.Pdf đọc được).
    /// </summary>
    private static System.Windows.Media.Matrix PdfToView(PdfPage page, Size sourceSize)
    {
        var box = VisibleBox(page);
        var r0 = RotationOf(page);
        double w0 = box.Width, h0 = box.Height;
        var visual = r0 % 180 == 0 ? new Size(w0, h0) : new Size(h0, w0);
        // Kích thước Windows.Data.Pdf đọc được và PDFsharp đọc được phải như nhau; nếu lệch thì quy đổi theo tỉ lệ
        var kx = sourceSize.Width / visual.Width;
        var ky = sourceSize.Height / visual.Height;
        Point Map(double x, double y)
        {
            double a = x - box.Left, b = box.Bottom - y;  // toạ độ trên-trái của trang chưa xoay
            var (u, v) = r0 switch
            {
                90 => (h0 - b, a),
                180 => (w0 - a, h0 - b),
                270 => (b, w0 - a),
                _ => (a, b),
            };
            return new Point(u * kx, v * ky);
        }
        var o = Map(0, 0);
        var ex = Map(1, 0);
        var ey = Map(0, 1);
        return new System.Windows.Media.Matrix(ex.X - o.X, ex.Y - o.Y, ey.X - o.X, ey.Y - o.Y, o.X, o.Y);
    }

    /// <param name="placed">Comment và hình của comment đã nằm trên trang trước, để trang dùng lại cùng trang nguồn có bản riêng.</param>
    private static void AddPage(PdfDocument output, Dictionary<string, PdfDocument> sources, HashSet<PdfDictionary> placed, PdfKeep keep,
        Func<string, string?>? passwordOf, ExportPage export)
    {
        var (state, overlay) = (export.State, export.Overlay);
        var layout = PageLayout.Of(state);
        PdfPage page;
        if (state.IsBlank)
        {
            page = output.AddPage();
            page.MediaBox = new PdfRectangle(new XRect(0, 0, layout.Final.Width, layout.Final.Height));
            keep.Placed(page, null, -1, null);
        }
        else
        {
            var source = OpenSource(sources, keep, state.SourcePath!, passwordOf?.Invoke(state.SourcePath!));
            if (state.SourceIndex >= source.PageCount)
                throw new InvalidDataException($"{Path.GetFileName(state.SourcePath)} không còn trang {state.SourceIndex + 1}. File có thể đã bị thay đổi sau khi mở.");
            page = output.AddPage(source.Pages[state.SourceIndex]);
            var reshape = state.Reshaped || overlay is not null;
            OwnAnnotations(output, page, placed, copyAll: reshape);
            double[]? matrix = null;
            if (reshape) matrix = Reshape(output, page, state, layout, export.Images, overlay);
            else if (state.Rotation != 0) page.Elements.SetInteger("/Rotate", (RotationOf(page) + state.Rotation) % 360);
            keep.Placed(page, state.SourcePath, state.SourceIndex, matrix);
        }
        if (overlay is not null) DrawOverlay(page, layout.Final, overlay);
    }

    private static PdfDocument OpenSource(Dictionary<string, PdfDocument> sources, PdfKeep keep, string path, string? password)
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
        keep.Prepare(path, document);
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
    /// Có vùng in thì nội dung ngoài vùng bị xoá thật (<see cref="ContentCut"/>), không chỉ bị che.
    /// Trả về phép biến đổi từ toạ độ trang nguồn sang trang mới.
    /// </summary>
    private static double[] Reshape(PdfDocument output, PdfPage page, PageState state, PageLayout layout, IReadOnlyList<MaskPixels?>? images,
        PageOverlay? overlay)
    {
        var view = PdfToView(page, state.SourceSize);
        var height = layout.Final.Height;
        // Thu nhỏ / dời trang gốc, tính trên trang kết quả
        var shift = overlay?.Shift;
        var move = shift?.Transform(layout.Final) ?? System.Windows.Media.Matrix.Identity;

        Point ToFinal(double x, double y)
        {
            var p = move.Transform(layout.Map(view.Transform(new Point(x, y))));
            return new Point(p.X, height - p.Y);
        }

        var o = ToFinal(0, 0);
        var ex = ToFinal(1, 0);
        var ey = ToFinal(0, 1);
        double[] m = [ex.X - o.X, ex.Y - o.Y, ey.X - o.X, ey.Y - o.Y, o.X, o.Y];
        // Đổi sang toạ độ PDF (gốc dưới-trái) sau khi thu nhỏ / dời, cắt theo mép giấy
        Rect Placed(Rect r)
        {
            if (shift is not null && !r.IsEmpty)
            {
                r = Bounds(move, r);
                r.Intersect(new Rect(layout.Final));
            }
            return r.IsEmpty ? new Rect(0, 0, 0, 0) : new Rect(r.X, height - r.Bottom, r.Width, r.Height);
        }
        var content = Placed(shift?.Kept(layout.Content, layout.Final, overlay!.Margins) ?? layout.Content);
        // Vùng in xoá thật theo cả khung nội dung; "Xoá trắng ngoài vùng lề" chỉ che, không xoá
        var full = Placed(layout.Content);

        if (state.Crop is { IsFull: false } && CutContent)
        {
            // Vùng in theo toạ độ trang nguồn (phép biến đổi chỉ xoay bội 90°, co giãn và dời nên vẫn là hình chữ nhật)
            var back = new System.Windows.Media.Matrix(m[0], m[1], m[2], m[3], m[4], m[5]);
            if (back.HasInverse)
            {
                back.Invert();
                var corners = new[] { full.TopLeft, full.TopRight, full.BottomLeft, full.BottomRight }.Select(back.Transform).ToList();
                var region = new Rect(new Point(corners.Min(p => p.X), corners.Min(p => p.Y)), new Point(corners.Max(p => p.X), corners.Max(p => p.Y)));
                ContentCut.Apply(output, page, region);
            }
        }

        var masks = state.Masks ?? [];
        string? cover = null;
        if (masks.Count > 0 && view.HasInverse)
        {
            var back = view;
            back.Invert();
            // Xoá chữ: theo toạ độ PDF của trang nguồn
            var erase = masks.Where(k => k.Method == MaskMethod.EraseText).Select(k => Bounds(back, k.Area)).ToList();
            if (erase.Count > 0) ContentCut.EraseText(output, page, erase);
            cover = CoverContent(output, page, masks, images, back);
        }

        var prefix = $"q {N(content.X)} {N(content.Y)} {N(content.Width)} {N(content.Height)} re W n {string.Join(' ', m.Select(N))} cm\n";
        // Vùng che vẽ sau nội dung gốc, trong cùng phép biến đổi và vùng cắt. Nội dung gốc bọc thêm q … Q để trạng thái vẽ của nó
        // (màu, phép biến đổi chưa trả lại…) không ảnh hưởng tới vùng che
        if (cover is not null) prefix += "q\n";
        page.Contents.PrependContent().CreateStream(Encoding.ASCII.GetBytes(prefix));
        page.Contents.AppendContent().CreateStream(Encoding.ASCII.GetBytes(cover is null ? "\nQ\n" : "\nQ\n" + cover + "Q\n"));

        page.MediaBox = new PdfRectangle(new XRect(0, 0, layout.Final.Width, layout.Final.Height));
        foreach (var key in new[] { "/CropBox", "/BleedBox", "/TrimBox", "/ArtBox", "/Rotate" }) page.Elements.Remove(key);

        MoveAnnotations(output, page, m, content);
        return m;
    }

    private static PdfDictionary? Target(PdfItem? item) => item is PdfReference reference ? reference.Value as PdfDictionary : item as PdfDictionary;

    /// <summary>
    /// Mỗi trang ghi ra phải có comment của riêng nó. PDFsharp chép trang nguồn một lần cho mỗi file, nên khi cùng một trang nguồn
    /// được dùng 2 lần (chèn lại, cắt đôi trang A3) thì 2 trang dùng chung một comment: Acrobat chỉ hiện ở một trang, sửa trang này
    /// thì trang kia đổi theo. Comment nào đã nằm trên trang trước thì chép thành bản mới, và nối lại popup / trả lời trong trang.
    /// <paramref name="copyAll"/>: trang sắp được dựng lại sẽ dời comment, nên chép hết, để comment gốc vẫn nguyên cho trang khác dùng.
    /// </summary>
    private static void OwnAnnotations(PdfDocument output, PdfPage page, HashSet<PdfDictionary> placed, bool copyAll)
    {
        if (page.Elements.GetArray("/Annots") is not { } annots) return;
        var copies = new Dictionary<PdfDictionary, PdfDictionary>();
        var list = new PdfArray(output);
        foreach (var item in annots.Elements)
        {
            if (Target(item) is not { } annot) continue;
            var own = annot;
            if (copyAll || !placed.Add(annot))
            {
                own = (PdfDictionary)annot.Clone();
                output.Internals.AddObject(own);
                copies[annot] = own;
            }
            list.Elements.Add(own.Reference is { } reference ? reference : own);
        }
        foreach (var item in list.Elements)
        {
            if (Target(item) is not { } annot) continue;
            foreach (var key in new[] { "/Popup", "/Parent", "/IRT" })
                if (Target(annot.Elements[key]) is { } linked && copies.TryGetValue(linked, out var copy)) annot.Elements[key] = copy.Reference!;
        }
        page.Elements["/Annots"] = list;
    }

    /// <summary>
    /// Đặt lại comment theo phép biến đổi <paramref name="m"/> của trang (cắt, co giãn, xoay):
    /// ô, các điểm của nét vẽ / tô sáng / đa giác, và hình vẽ sẵn của comment (xoay theo trang, không bị kéo giãn).
    /// Comment nằm hẳn ngoài vùng in thì bỏ, cùng popup và trả lời của nó, vì phần trang đó không còn.
    /// </summary>
    private static void MoveAnnotations(PdfDocument output, PdfPage page, double[] m, Rect content)
    {
        if (page.Elements.GetArray("/Annots") is not { } annots) return;
        Point Map(double x, double y) => new(m[0] * x + m[2] * y + m[4], m[1] * x + m[3] * y + m[5]);
        Rect MapRect(PdfRectangle r)
        {
            var points = new[] { Map(r.X1, r.Y1), Map(r.X2, r.Y1), Map(r.X1, r.Y2), Map(r.X2, r.Y2) };
            return new Rect(new Point(points.Min(p => p.X), points.Min(p => p.Y)), new Point(points.Max(p => p.X), points.Max(p => p.Y)));
        }
        static PdfRectangle Box(Rect r) => new(new XPoint(r.Left, r.Top), new XPoint(r.Right, r.Bottom));
        void MapPoints(PdfArray points)
        {
            for (var i = 0; i + 1 < points.Elements.Count; i += 2)
            {
                var p = Map(points.Elements.GetReal(i), points.Elements.GetReal(i + 1));
                points.Elements[i] = new PdfReal(Math.Round(p.X, 4));
                points.Elements[i + 1] = new PdfReal(Math.Round(p.Y, 4));
            }
        }
        // Góc xoay của trang (ngược chiều kim đồng hồ, như /Rotate của comment) và phần xoay / co giãn của phép biến đổi
        var turn = ((int)Math.Round(Math.Atan2(m[1], m[0]) * 180 / Math.PI / 90) * 90 % 360 + 360) % 360;

        var all = annots.Elements.Select(Target).OfType<PdfDictionary>().ToList();
        var gone = new HashSet<PdfDictionary>();
        foreach (var annot in all)
        {
            if (annot.Elements.GetName("/Subtype") == "/Popup" || !annot.Elements.ContainsKey("/Rect")) continue;
            var area = MapRect(annot.Elements.GetRectangle("/Rect"));
            area.Intersect(content);
            if (area.IsEmpty || area.Width <= 0 || area.Height <= 0) gone.Add(annot);
        }
        // Popup và trả lời đi theo comment chính
        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var annot in all)
                if (!gone.Contains(annot) && (Target(annot.Elements["/Parent"]) is { } parent && gone.Contains(parent) || Target(annot.Elements["/IRT"]) is { } reply && gone.Contains(reply)))
                    changed = gone.Add(annot);
        }

        var order = new List<(PdfItem Item, PdfDictionary? Annot, List<PdfDictionary> Extra)>();
        foreach (var item in annots.Elements)
        {
            var extra = new List<PdfDictionary>();
            var annot = Target(item);
            order.Add((item, annot, extra));
            if (annot is null || gone.Contains(annot) || !annot.Elements.ContainsKey("/Rect")) continue;
            var old = annot.Elements.GetRectangle("/Rect");
            var rect = MapRect(old);
            if (annot.Elements.GetName("/Subtype") == "/Popup")
            {
                // Cửa sổ popup giữ cỡ, chỉ dời chỗ theo góc trên-trái
                annot.Elements["/Rect"] = Box(new Rect(rect.Left, rect.Bottom - old.Height, old.Width, old.Height));
                continue;
            }
            // /RD: khoảng thụt vào từ mép ô (mây, khung). Tính lại từ ô bên trong sau biến đổi
            if (annot.Elements.GetArray("/RD") is { Elements.Count: 4 } rd)
            {
                var inner = MapRect(new PdfRectangle(new XPoint(old.X1 + rd.Elements.GetReal(0), old.Y1 + rd.Elements.GetReal(1)),
                    new XPoint(old.X2 - rd.Elements.GetReal(2), old.Y2 - rd.Elements.GetReal(3))));
                annot.Elements["/RD"] = new PdfArray(output, new PdfReal(inner.Left - rect.Left), new PdfReal(inner.Top - rect.Top),
                    new PdfReal(rect.Right - inner.Right), new PdfReal(rect.Bottom - inner.Bottom));
            }
            annot.Elements["/Rect"] = Box(rect);
            foreach (var key in new[] { "/QuadPoints", "/Vertices", "/L", "/CL" })
                if (annot.Elements.GetArray(key) is { } points) MapPoints(points);
            if (annot.Elements.GetArray("/InkList") is { } ink)
                foreach (var stroke in ink.Elements.Select(e => e as PdfArray ?? (e as PdfReference)?.Value as PdfArray).OfType<PdfArray>()) MapPoints(stroke);
            // Chữ trong ô (FreeText…): Acrobat dựng lại hình theo /Rotate khi sửa chữ
            if (turn != 0 && annot.Elements.ContainsKey("/Rotate"))
                annot.Elements.SetInteger("/Rotate", (annot.Elements.GetInteger("/Rotate") + turn) % 360);
            // Vắt qua mép vùng in: cắt bỏ phần ngoài (khung, nét vẽ, tô sáng…), hình vẽ sẵn được vẽ lại theo phần còn lại
            var cut = AnnotCut.Result.Unchanged;
            if (AnnotCut.CanCut(annot) && !content.Contains(rect)) cut = AnnotCut.Apply(output, annot, content, extra);
            if (cut == AnnotCut.Result.Removed) gone.Add(annot);
            else if (cut == AnnotCut.Result.Unchanged)
            {
                TurnAppearance(output, annot, m);
                // Loại không cắt nét được (con dấu, hộp chữ, mây…) mà vắt qua mép: cắt hình vẽ theo mép
                var allowed = Rect.Inflate(content, 0.5, 0.5);
                if (!allowed.Contains(rect)) ClipToContent(output, annot, rect, content);
            }
        }
        // Comment bị cắt hết thì popup và trả lời của nó cũng bỏ
        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var annot in all)
                if (!gone.Contains(annot) && (Target(annot.Elements["/Parent"]) is { } parent && gone.Contains(parent) || Target(annot.Elements["/IRT"]) is { } reply && gone.Contains(reply)))
                    changed = gone.Add(annot);
        }
        var kept = new PdfArray(output);
        foreach (var (item, annot, extra) in order)
        {
            if (annot is not null && gone.Contains(annot)) continue;
            kept.Elements.Add(item);
            foreach (var piece in extra) kept.Elements.Add(piece.Reference!);
        }
        page.Elements["/Annots"] = kept;
    }

    /// <summary>
    /// Thu ô comment về phần nằm trong <paramref name="content"/> và cắt hình vẽ sẵn theo đó (không bóp méo): hình cũ được bọc
    /// trong một hình mới có /BBox là phần còn lại. Ghi chú dán (/Text) chỉ là biểu tượng nên dời hẳn vào trong.
    /// </summary>
    private static void ClipToContent(PdfDocument output, PdfDictionary annot, Rect rect, Rect content)
    {
        static PdfRectangle Box(Rect r) => new(new XPoint(r.Left, r.Top), new XPoint(r.Right, r.Bottom));
        if (annot.Elements.GetName("/Subtype") == "/Text")
        {
            var x = Math.Max(content.Left, Math.Min(rect.Left, content.Right - rect.Width));
            var y = Math.Max(content.Top, Math.Min(rect.Top, content.Bottom - rect.Height));
            annot.Elements["/Rect"] = Box(new Rect(x, y, rect.Width, rect.Height));
            return;
        }
        var inside = Rect.Intersect(rect, content);
        if (inside.IsEmpty) return;
        annot.Elements["/Rect"] = Box(inside);
        if (annot.Elements.GetArray("/RD") is { Elements.Count: 4 } rd)
        {
            double Inset(double value) => Math.Max(0, value);
            annot.Elements["/RD"] = new PdfArray(output,
                new PdfReal(Inset(rect.Left + rd.Elements.GetReal(0) - inside.Left)), new PdfReal(Inset(inside.Bottom - (rect.Bottom - rd.Elements.GetReal(1)))),
                new PdfReal(Inset(inside.Right - (rect.Right - rd.Elements.GetReal(2)))), new PdfReal(Inset(rect.Top + rd.Elements.GetReal(3) - inside.Top)));
        }
        if (Target(annot.Elements["/AP"]) is not { } ap) return;
        var appearances = new PdfDictionary(output);
        foreach (var key in ap.Elements.Keys) appearances.Elements[key] = ap.Elements[key];
        annot.Elements["/AP"] = appearances;
        foreach (var kind in new[] { "/N", "/R", "/D" })
        {
            switch (appearances.Elements[kind])
            {
                case PdfReference { Value: PdfDictionary { Stream: not null } form }:
                    appearances.Elements[kind] = Clipped(form).Reference!;
                    break;
                case var states when Target(states) is { Stream: null } dict:
                    var copy = new PdfDictionary(output);
                    foreach (var state in dict.Elements.Keys)
                        copy.Elements[state] = dict.Elements[state] is PdfReference { Value: PdfDictionary { Stream: not null } f } ? Clipped(f).Reference! : dict.Elements[state];
                    appearances.Elements[kind] = copy;
                    break;
            }
        }

        PdfDictionary Clipped(PdfDictionary form)
        {
            var b = form.Elements.GetRectangle("/BBox");
            var o = form.Elements.GetArray("/Matrix") is { Elements.Count: 6 } matrix
                ? Enumerable.Range(0, 6).Select(matrix.Elements.GetReal).ToArray()
                : [1, 0, 0, 1, 0, 0];
            var corners = new[] { (b.X1, b.Y1), (b.X2, b.Y1), (b.X1, b.Y2), (b.X2, b.Y2) }
                .Select(p => (X: o[0] * p.Item1 + o[2] * p.Item2 + o[4], Y: o[1] * p.Item1 + o[3] * p.Item2 + o[5])).ToList();
            double left = corners.Min(p => p.X), bottom = corners.Min(p => p.Y);
            double width = corners.Max(p => p.X) - left, height = corners.Max(p => p.Y) - bottom;
            if (width <= 0 || height <= 0) return form;
            // Cách trình xem đặt hình cũ vào ô cũ
            double sx = rect.Width / width, sy = rect.Height / height;

            var wrapper = new PdfDictionary(output);
            output.Internals.AddObject(wrapper);
            wrapper.Elements["/Type"] = new PdfName("/XObject");
            wrapper.Elements["/Subtype"] = new PdfName("/Form");
            wrapper.Elements["/BBox"] = new PdfArray(output, new PdfReal(inside.Left), new PdfReal(inside.Top), new PdfReal(inside.Right), new PdfReal(inside.Bottom));
            var xobjects = new PdfDictionary(output);
            xobjects.Elements["/FevA"] = form.Reference!;
            var resources = new PdfDictionary(output);
            resources.Elements["/XObject"] = xobjects;
            wrapper.Elements["/Resources"] = resources;
            wrapper.CreateStream(Encoding.ASCII.GetBytes($"q {N(sx)} 0 0 {N(sy)} {N(rect.Left - left * sx)} {N(rect.Top - bottom * sy)} cm /FevA Do Q"));
            return wrapper;
        }
    }

    /// <summary>
    /// Trình xem đặt hình vẽ sẵn (/AP) của comment vừa khít vào ô, chỉ co giãn chứ không xoay. Nhân thêm phần xoay / co giãn vào
    /// /Matrix của hình để nó xoay đúng theo trang. Luôn sửa trên bản chép, vì hình gốc có thể còn được trang khác dùng.
    /// </summary>
    private static void TurnAppearance(PdfDocument output, PdfDictionary annot, double[] m)
    {
        if (Target(annot.Elements["/AP"]) is not { } ap) return;
        var appearances = new PdfDictionary(output);
        foreach (var key in ap.Elements.Keys) appearances.Elements[key] = ap.Elements[key];
        annot.Elements["/AP"] = appearances;
        foreach (var kind in new[] { "/N", "/R", "/D" })
        {
            switch (appearances.Elements[kind])
            {
                case PdfReference { Value: PdfDictionary { Stream: not null } form }:
                    appearances.Elements[kind] = Turned(form).Reference!;
                    break;
                case var states when Target(states) is { Stream: null } dict:
                    var copy = new PdfDictionary(output);
                    foreach (var state in dict.Elements.Keys)
                        copy.Elements[state] = dict.Elements[state] is PdfReference { Value: PdfDictionary { Stream: not null } f } ? Turned(f).Reference! : dict.Elements[state];
                    appearances.Elements[kind] = copy;
                    break;
            }
        }

        PdfDictionary Turned(PdfDictionary form)
        {
            form = (PdfDictionary)form.Clone();
            output.Internals.AddObject(form);
            var o = form.Elements.GetArray("/Matrix") is { Elements.Count: 6 } matrix
                ? Enumerable.Range(0, 6).Select(matrix.Elements.GetReal).ToArray()
                : [1, 0, 0, 1, 0, 0];
            double[] n =
            [
                o[0] * m[0] + o[1] * m[2], o[0] * m[1] + o[1] * m[3],
                o[2] * m[0] + o[3] * m[2], o[2] * m[1] + o[3] * m[3],
                o[4] * m[0] + o[5] * m[2], o[4] * m[1] + o[5] * m[3],
            ];
            form.Elements["/Matrix"] = new PdfArray(output, n.Select(v => (PdfItem)new PdfReal(Math.Round(v, 6))).ToArray());
            return form;
        }
    }

    /// <summary>
    /// Lệnh vẽ các vùng che màu phẳng / ảnh nền, theo toạ độ trang nguồn như khi xem (<paramref name="viewToPdf"/> đưa về toạ độ PDF).
    /// Ảnh nền được thêm vào bảng tài nguyên riêng của trang. Null khi không có gì để vẽ.
    /// </summary>
    private static string? CoverContent(PdfDocument output, PdfPage page, IReadOnlyList<PageMask> masks, IReadOnlyList<MaskPixels?>? images,
        System.Windows.Media.Matrix viewToPdf)
    {
        var text = new StringBuilder();
        PdfDictionary? xobjects = null;
        var count = 0;
        for (var i = 0; i < masks.Count; i++)
        {
            var mask = masks[i];
            if (mask.Method == MaskMethod.Color)
            {
                var (r, g, b) = mask.Rgb;
                var a = mask.Area;
                text.Append($"{N(r / 255.0)} {N(g / 255.0)} {N(b / 255.0)} rg {N(a.X)} {N(a.Y)} {N(a.Width)} {N(a.Height)} re f\n");
                continue;
            }
            if (!mask.NeedsPixels) continue;
            // Thà báo lỗi còn hơn lưu ra file mà chỗ cần che vẫn hiện
            if (images is null || i >= images.Count || images[i] is not { } pixels) throw new InvalidDataException("Chưa lấy được nền để che một vùng trên trang.");
            if (pixels.Width == 0) continue;
            if (xobjects is null)
            {
                var resources = Target(page.Elements["/Resources"]) is { } old ? (PdfDictionary)old.Clone() : new PdfDictionary(output);
                xobjects = Target(resources.Elements["/XObject"]) is { } ox ? (PdfDictionary)ox.Clone() : new PdfDictionary(output);
                resources.Elements["/XObject"] = xobjects;
                page.Elements["/Resources"] = resources;
            }
            var image = new PdfDictionary(output);
            image.Elements["/Type"] = new PdfName("/XObject");
            image.Elements["/Subtype"] = new PdfName("/Image");
            image.Elements.SetInteger("/Width", pixels.Width);
            image.Elements.SetInteger("/Height", pixels.Height);
            image.Elements["/ColorSpace"] = new PdfName("/DeviceRGB");
            image.Elements.SetInteger("/BitsPerComponent", 8);
            image.CreateStream(pixels.Rgb());
            image.Stream!.Zip();
            output.Internals.AddObject(image);
            var name = $"/FevMask{++count}";
            while (xobjects.Elements.ContainsKey(name)) name = $"/FevMask{++count}";
            xobjects.Elements[name] = image.Reference!;
            // Toạ độ khi xem có trục y hướng xuống: hàng đầu của ảnh nằm ở cạnh trên của vùng
            var p = pixels.Area;
            text.Append($"q {N(p.Width)} 0 0 {N(-p.Height)} {N(p.X)} {N(p.Bottom)} cm {name} Do Q\n");
        }
        if (text.Length == 0) return null;
        var v = viewToPdf;
        return $"q {N(v.M11)} {N(v.M12)} {N(v.M21)} {N(v.M22)} {N(v.OffsetX)} {N(v.OffsetY)} cm\n{text}Q\n";
    }

    /// <summary>Vẽ chữ 6 ô lên trang (toạ độ trên-trái, khổ <paramref name="size"/>).</summary>
    private static void DrawOverlay(PdfPage page, Size size, PageOverlay overlay)
    {
        if (overlay.Texts.All(string.IsNullOrEmpty)) return;
        using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
        var fonts = new Dictionary<string, XFont>();
        XFont FontOf(string family) => fonts.TryGetValue(family, out var f) ? f : fonts[family] = new XFont(family, overlay.FontSize);
        var main = FontOf(HeaderFooter.FontFamily);
        var ascent = overlay.FontSize * main.Metrics.Ascent / main.Metrics.UnitsPerEm;
        var descent = overlay.FontSize * main.Metrics.Descent / main.Metrics.UnitsPerEm;
        double top = overlay.Margins.Top * Papers.Mm, bottom = overlay.Margins.Bottom * Papers.Mm;
        double left = overlay.Margins.Left * Papers.Mm, right = overlay.Margins.Right * Papers.Mm;
        for (var i = 0; i < 6; i++)
        {
            if (string.IsNullOrEmpty(overlay.Texts[i])) continue;
            // Mỗi đoạn chữ có thể dùng font khác (chữ Nhật / tiếng Việt), nên vẽ từng đoạn trên cùng đường chân chữ
            var runs = TextRuns.Split(overlay.Texts[i]).Select(r => (r.Text, Font: FontOf(r.Family))).ToList();
            var widths = runs.Select(r => gfx.MeasureString(r.Text, r.Font).Width).ToList();
            var total = widths.Sum();
            var x = (i % 3) switch
            {
                0 => left,
                1 => (left + size.Width - right - total) / 2,
                _ => size.Width - right - total,
            };
            var baseline = i < 3 ? top + ascent : size.Height - bottom - descent;
            for (var r = 0; r < runs.Count; r++)
            {
                gfx.DrawString(runs[r].Text, runs[r].Font, XBrushes.Black, x, baseline, XStringFormats.BaseLineLeft);
                x += widths[r];
            }
        }
    }

    private static string N(double value) => Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture);
}
