using System.IO;
using System.Windows;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace Fev.PdfUtility.Services;

/// <summary>
/// Giữ những phần của file gốc nằm ngoài từng trang: mục lục (bookmark), tiêu đề / tác giả, link nhảy trang, ô nhập liệu (form)
/// và lớp (layer) của bản vẽ CAD. PDFsharp chỉ chép trang, nên các phần này phải dựng lại cho file ghi ra.
/// </summary>
internal sealed class PdfKeep
{
    // Khoá riêng gắn tạm vào comment / bảng tài nguyên của trang nguồn, để PDFsharp chép kèm khi chép trang; xoá hết trước khi ghi.
    // (PDFsharp chỉ chép các khoá chuẩn của trang, nên không gắn thẳng vào trang được.)
    private const string DestKey = "/FevDest";
    private const string FormKey = "/FevForm";
    private const string LayersKey = "/FevLayers";

    private readonly Dictionary<string, Source> _sources;
    private readonly List<(PdfPage Page, string? Path, int Index, double[]? Matrix)> _pages = [];
    private readonly List<string> _ids;

    public PdfKeep()
    {
        _sources = new(StringComparer.OrdinalIgnoreCase);
        _ids = [];
    }

    private PdfKeep(PdfKeep prepared)
    {
        _sources = prepared._sources;
        _ids = prepared._ids;
    }

    /// <summary>Bản dùng cho một file ghi ra khác, lấy lại các file nguồn đã chuẩn bị (mỗi file nguồn chỉ được chuẩn bị một lần).</summary>
    public PdfKeep Next() => new(this);

    private sealed class Source(PdfDocument document)
    {
        public PdfDocument Document { get; } = document;
        public Dictionary<PdfObjectID, int> PageIndex { get; } = [];
    }

    private PdfDictionary Catalog(PdfDocument document) => document.Internals.Catalog;

    // ---------- chuẩn bị file nguồn ----------

    /// <summary>Chuẩn bị file nguồn ngay sau khi đọc, trước khi chép trang nào.</summary>
    public void Prepare(string path, PdfDocument document)
    {
        var source = new Source(document);
        _sources[path] = source;
        for (var i = 0; i < document.PageCount; i++)
            if (document.Pages[i].Reference is { } reference) source.PageIndex[reference.ObjectID] = i;

        // Link nhảy trang: đổi đích thành "số thứ tự trang trong file nguồn", vì PDFsharp chép đích thành một bản sao trang
        // nằm ngoài tài liệu (bấm vào không đi đâu). Cuối cùng mới đổi lại thành trang thật của file ghi ra.
        foreach (var page in document.Pages)
            foreach (var annot in Annots(page))
            {
                if (annot.Elements.GetName("/Subtype") != "/Link") continue;
                var action = Target(annot.Elements["/A"]);
                var dest = annot.Elements["/Dest"] ?? (action?.Elements.GetName("/S") == "/GoTo" ? action.Elements["/D"] : null);
                if (dest is null) continue;
                annot.Elements.Remove("/Dest");
                if (action?.Elements.GetName("/S") == "/GoTo") annot.Elements.Remove("/A");
                if (Resolve(source, dest) is not { } found) continue;
                annot.Elements[DestKey] = Marker(document, path, found.Index, found.Tail);
            }

        // Form và lớp: gắn bản không có danh sách ô (chỉ font, kiểu chữ mặc định…) vào bảng tài nguyên của trang để được chép kèm
        var catalog = Catalog(document);
        if (Target(catalog.Elements["/AcroForm"]) is { } form)
        {
            var copy = new PdfDictionary(document);
            foreach (var key in form.Elements.Keys.Where(k => k is not "/Fields" and not "/XFA")) copy.Elements[key] = form.Elements[key];
            document.Internals.AddObject(copy);
            foreach (var page in document.Pages) PageResources(page)?.Elements.SetValue(FormKey, copy.Reference!);
        }
        if (Target(catalog.Elements["/OCProperties"]) is { } layers)
        {
            var copy = (PdfDictionary)layers.Clone();
            document.Internals.AddObject(copy);
            foreach (var page in document.Pages) PageResources(page)?.Elements.SetValue(LayersKey, copy.Reference!);
        }
    }

    /// <summary>Bảng tài nguyên của trang, kể cả khi thừa hưởng từ nút cha trong cây trang.</summary>
    private static PdfDictionary? PageResources(PdfDictionary page)
    {
        var node = page;
        for (var depth = 0; node is not null && depth < 32; depth++)
        {
            if (Target(node.Elements["/Resources"]) is { } resources) return resources;
            node = Target(node.Elements["/Parent"]);
        }
        return null;
    }

    /// <summary>Lấy rồi xoá khoá tạm trong bảng tài nguyên của trang ghi ra.</summary>
    private static PdfDictionary? Take(PdfPage page, string key)
    {
        if (Target(page.Elements["/Resources"]) is not { } resources) return null;
        var value = Target(resources.Elements[key]);
        resources.Elements.Remove(key);
        return value;
    }

    /// <summary>Ghi nhận trang vừa thêm vào file ghi ra. <paramref name="matrix"/>: phép biến đổi nếu trang được dựng lại.</summary>
    public void Placed(PdfPage page, string? path, int index, double[]? matrix) => _pages.Add((page, path, index, matrix));

    private PdfArray Marker(PdfDocument document, string path, int index, List<PdfItem> rest)
    {
        var id = _ids.IndexOf(path);
        if (id < 0)
        {
            id = _ids.Count;
            _ids.Add(path);
        }
        var marker = new PdfArray(document, new PdfInteger(id), new PdfInteger(index));
        foreach (var item in rest) marker.Elements.Add(item);
        return marker;
    }

    /// <summary>Đích của link / mục lục → số thứ tự trang trong file nguồn và phần còn lại (/XYZ trái trên phóng…).</summary>
    private static (int Index, List<PdfItem> Tail)? Resolve(Source source, PdfItem dest, int depth = 0)
    {
        if (depth > 4) return null;
        switch (dest)
        {
            case PdfReference { Value: PdfArray array }:
                return Resolve(source, array, depth + 1);
            case PdfReference { Value: PdfDictionary dict } when dict.Elements["/D"] is { } inner:
                return Resolve(source, inner, depth + 1);
            case PdfDictionary dict when dict.Elements["/D"] is { } inner:
                return Resolve(source, inner, depth + 1);
            case PdfArray { Elements.Count: > 0 } array:
                if (array.Elements[0] is not PdfReference page || !source.PageIndex.TryGetValue(page.ObjectID, out var index)) return null;
                return (index, array.Elements.Skip(1).Select(e => e is PdfReal or PdfInteger or PdfName or PdfNull ? e : PdfNull.Value as PdfItem).ToList());
            case PdfString text:
                return Named(source, text.Value) is { } found ? Resolve(source, found, depth + 1) : null;
            case PdfName name:
                return Named(source, name.Value.TrimStart('/')) is { } byName ? Resolve(source, byName, depth + 1) : null;
            default:
                return null;
        }
    }

    /// <summary>Đích có tên: tìm trong /Dests (PDF 1.1) và cây /Names /Dests.</summary>
    private static PdfItem? Named(Source source, string name)
    {
        var catalog = source.Document.Internals.Catalog;
        if (Target(catalog.Elements["/Dests"]) is { } old && old.Elements["/" + name] is { } direct) return direct;
        return Target(catalog.Elements["/Names"]) is { } names && Target(names.Elements["/Dests"]) is { } tree ? FindInTree(tree, name, 0) : null;
    }

    private static PdfItem? FindInTree(PdfDictionary node, string name, int depth)
    {
        if (depth > 32) return null;
        if (node.Elements.GetArray("/Names") is { } pairs)
            for (var i = 0; i + 1 < pairs.Elements.Count; i += 2)
                if (pairs.Elements[i] is PdfString key && key.Value == name) return pairs.Elements[i + 1];
        if (node.Elements.GetArray("/Kids") is { } kids)
            foreach (var kid in kids.Elements.Select(Target).OfType<PdfDictionary>())
                if (FindInTree(kid, name, depth + 1) is { } found) return found;
        return null;
    }

    // ---------- hoàn tất file ghi ra ----------

    /// <summary>Dựng lại link, form, lớp, mục lục và thông tin file; xoá các khoá tạm.</summary>
    public void Finish(PdfDocument output)
    {
        FixLinks(output);
        KeepForm(output);
        KeepLayers(output);
        KeepOutlines(output);
        KeepInfo(output);
    }

    /// <summary>Trang đầu tiên của file ghi ra lấy từ trang nguồn này, và phép biến đổi của nó.</summary>
    private (PdfPage Page, double[]? Matrix)? Find(string path, int index)
    {
        foreach (var placed in _pages)
            if (placed.Index == index && string.Equals(placed.Path, path, StringComparison.OrdinalIgnoreCase)) return (placed.Page, placed.Matrix);
        return null;
    }

    /// <summary>Đích theo trang mới: toạ độ (/XYZ, /FitH…) đổi theo phép biến đổi nếu trang được dựng lại.</summary>
    private static PdfArray Destination(PdfDocument output, PdfPage page, double[]? m, IReadOnlyList<PdfItem> rest)
    {
        var dest = new PdfArray(output, page.Reference!);
        var kind = rest.Count > 0 && rest[0] is PdfName n ? n.Value : "/Fit";
        double? Num(int i) => i < rest.Count ? rest[i] switch { PdfReal r => r.Value, PdfInteger k => k.Value, _ => null } : null;
        Point Map(double x, double y) => m is null ? new Point(x, y) : new Point(m[0] * x + m[2] * y + m[4], m[1] * x + m[3] * y + m[5]);
        PdfItem Val(double? v) => v is { } d ? new PdfReal(Math.Round(d, 3)) : PdfNull.Value;
        dest.Elements.Add(new PdfName(kind));
        switch (kind)
        {
            case "/XYZ":
            {
                var p = Map(Num(2) ?? 0, Num(3) ?? 0);
                dest.Elements.Add(Num(2) is null ? PdfNull.Value : Val(p.X));
                dest.Elements.Add(Num(3) is null ? PdfNull.Value : Val(p.Y));
                dest.Elements.Add(Val(Num(4)));
                break;
            }
            case "/FitH" or "/FitBH":
                dest.Elements.Add(Num(2) is { } top ? Val(Map(0, top).Y) : PdfNull.Value);
                break;
            case "/FitV" or "/FitBV":
                dest.Elements.Add(Num(2) is { } left ? Val(Map(left, 0).X) : PdfNull.Value);
                break;
            case "/FitR":
            {
                var a = Map(Num(2) ?? 0, Num(3) ?? 0);
                var b = Map(Num(4) ?? 0, Num(5) ?? 0);
                dest.Elements.Add(Val(Math.Min(a.X, b.X)));
                dest.Elements.Add(Val(Math.Min(a.Y, b.Y)));
                dest.Elements.Add(Val(Math.Max(a.X, b.X)));
                dest.Elements.Add(Val(Math.Max(a.Y, b.Y)));
                break;
            }
        }
        return dest;
    }

    /// <summary>Link nhảy tới trang còn trong file ghi ra thì trỏ vào trang đó; trang đã bỏ thì xoá link (bấm vào không còn tác dụng).</summary>
    private void FixLinks(PdfDocument output)
    {
        foreach (var page in output.Pages)
        {
            if (page.Elements.GetArray("/Annots") is not { } annots) continue;
            for (var i = annots.Elements.Count - 1; i >= 0; i--)
            {
                if (Target(annots.Elements[i]) is not { } annot || annot.Elements.GetArray(DestKey) is not { Elements.Count: >= 2 } marker) continue;
                annot.Elements.Remove(DestKey);
                var id = marker.Elements.GetInteger(0);
                var found = id >= 0 && id < _ids.Count ? Find(_ids[id], marker.Elements.GetInteger(1)) : null;
                if (found is not { } target)
                {
                    annots.Elements.RemoveAt(i);
                    continue;
                }
                annot.Elements["/Dest"] = Destination(output, target.Page, target.Matrix, marker.Elements.Skip(2).ToList());
            }
        }
    }

    /// <summary>Form: danh sách ô gồm các ô (gốc) có ô con nằm trên trang của file ghi ra; ô con đã bỏ thì gỡ khỏi ô cha.</summary>
    private static void KeepForm(PdfDocument output)
    {
        PdfDictionary? form = null;
        var widgets = new HashSet<PdfDictionary>();
        // Lấy khoá tạm ở mọi trang trước (kể cả khi không có ô nào), để không sót lại trong file
        foreach (var page in output.Pages)
        {
            if (Take(page, FormKey) is { } f) form ??= f;
            foreach (var annot in Annots(page))
                if (annot.Elements.GetName("/Subtype") == "/Widget") widgets.Add(annot);
        }
        if (form is null || widgets.Count == 0) return;

        var roots = new List<PdfDictionary>();
        var used = new HashSet<PdfDictionary>(widgets);
        foreach (var widget in widgets)
        {
            var field = widget;
            for (var depth = 0; depth < 32 && Target(field.Elements["/Parent"]) is { } parent; depth++)
            {
                used.Add(parent);
                field = parent;
            }
            if (!roots.Contains(field)) roots.Add(field);
        }
        // Ô cha chỉ còn các ô con có mặt (ô con trên trang đã bỏ sẽ không bị chép theo)
        foreach (var field in used)
            if (field.Elements.GetArray("/Kids") is { } kids)
            {
                var keep = new PdfArray(output);
                foreach (var kid in kids.Elements)
                    if (Target(kid) is { } k && used.Contains(k)) keep.Elements.Add(kid);
                field.Elements["/Kids"] = keep;
            }
        var fields = new PdfArray(output);
        foreach (var root in roots)
        {
            if (root.Reference is null) output.Internals.AddObject(root);
            fields.Elements.Add(root.Reference!);
        }
        form.Elements["/Fields"] = fields;
        if (form.Reference is null) output.Internals.AddObject(form);
        output.Internals.Catalog.Elements["/AcroForm"] = form.Reference!;
    }

    /// <summary>Lớp (layer): gộp danh sách lớp của các file nguồn; cấu hình hiện / ẩn mặc định lấy của file đầu.</summary>
    private static void KeepLayers(PdfDocument output)
    {
        var all = new List<PdfDictionary>();
        foreach (var page in output.Pages)
        {
            if (Take(page, LayersKey) is { } layers && !all.Contains(layers)) all.Add(layers);
        }
        if (all.Count == 0) return;
        var result = all[0];
        if (all.Count > 1)
        {
            var groups = result.Elements.GetArray("/OCGs") ?? new PdfArray(output);
            var config = Target(result.Elements["/D"]);
            foreach (var other in all.Skip(1))
            {
                foreach (var group in other.Elements.GetArray("/OCGs")?.Elements ?? Enumerable.Empty<PdfItem>())
                    if (!groups.Elements.Any(g => Target(g) == Target(group))) groups.Elements.Add(group);
                if (config is null || Target(other.Elements["/D"]) is not { } more) continue;
                foreach (var key in new[] { "/Order", "/OFF", "/ON", "/Locked" })
                {
                    if (more.Elements.GetArray(key) is not { } items) continue;
                    var into = config.Elements.GetArray(key);
                    if (into is null) config.Elements[key] = into = new PdfArray(output);
                    foreach (var item in items.Elements) into.Elements.Add(item);
                }
            }
            result.Elements["/OCGs"] = groups;
        }
        if (result.Reference is null) output.Internals.AddObject(result);
        output.Internals.Catalog.Elements["/OCProperties"] = result.Reference!;
    }

    /// <summary>
    /// Mục lục: mỗi mục trỏ vào trang đầu tiên của file ghi ra lấy từ trang đích; trang đích đã bỏ thì bỏ mục, đưa các mục con lên.
    /// Ghép nhiều file đều có mục lục thì gom mục lục của mỗi file vào một mục mang tên file.
    /// </summary>
    private void KeepOutlines(PdfDocument output)
    {
        var order = _pages.Where(p => p.Path is not null).Select(p => p.Path!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var trees = new List<(string Path, List<Item> Items)>();
        foreach (var path in order)
        {
            if (!_sources.TryGetValue(path, out var source)) continue;
            var items = Read(source, path, Target(Catalog(source.Document).Elements["/Outlines"])?.Elements["/First"], 0);
            if (items.Count > 0) trees.Add((path, items));
        }
        if (trees.Count == 0) return;
        foreach (var (path, items) in trees)
        {
            var into = output.Outlines;
            if (trees.Count > 1 && Find(path, Enumerable.Range(0, _sources[path].Document.PageCount).First(i => Find(path, i) is not null)) is { } first)
            {
                var group = into.Add(Path.GetFileNameWithoutExtension(path), first.Page, true);
                into = group.Outlines;
            }
            foreach (var item in items) Add(output, into, item);
        }
        output.PageMode = PdfPageMode.UseOutlines;
    }

    private sealed record Item(string Title, PdfPage? Page, double[]? Matrix, List<PdfItem> Rest, bool Opened, int Style, XColor? Color, List<Item> Children);

    private List<Item> Read(Source source, string path, PdfItem? first, int depth)
    {
        var list = new List<Item>();
        var seen = new HashSet<PdfDictionary>();
        for (var node = Target(first); node is not null && depth < 32 && seen.Add(node); node = Target(node.Elements["/Next"]))
        {
            var children = Read(source, path, node.Elements["/First"], depth + 1);
            var action = Target(node.Elements["/A"]);
            var dest = node.Elements["/Dest"] ?? (action?.Elements.GetName("/S") == "/GoTo" ? action.Elements["/D"] : null);
            var found = dest is null ? null : Resolve(source, dest);
            var target = found is { } f ? Find(path, f.Index) : null;
            if (target is null)
            {
                // Trang đích không còn: đưa mục con lên thay
                list.AddRange(children);
                continue;
            }
            XColor? color = node.Elements.GetArray("/C") is { Elements.Count: 3 } c
                ? XColor.FromArgb((int)(c.Elements.GetReal(0) * 255), (int)(c.Elements.GetReal(1) * 255), (int)(c.Elements.GetReal(2) * 255))
                : null;
            list.Add(new Item(node.Elements.GetString("/Title"), target.Value.Page, target.Value.Matrix, found!.Value.Tail,
                node.Elements.GetInteger("/Count") > 0, node.Elements.GetInteger("/F"), color, children));
        }
        return list;
    }

    private static void Add(PdfDocument output, PdfOutlineCollection into, Item item)
    {
        var outline = item.Color is { } color
            ? into.Add(item.Title, item.Page!, item.Opened, (PdfOutlineStyle)(item.Style & 3), color)
            : into.Add(item.Title, item.Page!, item.Opened, (PdfOutlineStyle)(item.Style & 3));
        var dest = Destination(output, item.Page!, item.Matrix, item.Rest);
        double? Num(int i) => i < dest.Elements.Count ? dest.Elements[i] switch { PdfReal r => r.Value, _ => null } : null;
        switch (dest.Elements[1] is PdfName n ? n.Value : "/Fit")
        {
            case "/XYZ":
                outline.PageDestinationType = PdfPageDestinationType.Xyz;
                outline.Left = Num(2);
                outline.Top = Num(3);
                outline.Zoom = Num(4) is { } z && z > 0 ? z : null;
                break;
            case "/FitH":
                outline.PageDestinationType = PdfPageDestinationType.FitH;
                outline.Top = Num(2);
                break;
            case "/FitV":
                outline.PageDestinationType = PdfPageDestinationType.FitV;
                outline.Left = Num(2);
                break;
            case "/FitR":
                outline.PageDestinationType = PdfPageDestinationType.FitR;
                outline.Left = Num(2);
                outline.Bottom = Num(3) ?? 0;
                outline.Right = Num(4) ?? 0;
                outline.Top = Num(5);
                break;
            default:
                outline.PageDestinationType = PdfPageDestinationType.Fit;
                break;
        }
        foreach (var child in item.Children) Add(output, outline.Outlines, child);
    }

    /// <summary>Tiêu đề, tác giả, chủ đề, từ khoá, phần mềm tạo và ngày tạo: lấy của file nguồn của trang đầu.</summary>
    private void KeepInfo(PdfDocument output)
    {
        var path = _pages.Select(p => p.Path).FirstOrDefault(p => p is not null);
        if (path is null || !_sources.TryGetValue(path, out var source)) return;
        var info = source.Document.Info;
        if (!string.IsNullOrEmpty(info.Title)) output.Info.Title = info.Title;
        if (!string.IsNullOrEmpty(info.Author)) output.Info.Author = info.Author;
        if (!string.IsNullOrEmpty(info.Subject)) output.Info.Subject = info.Subject;
        if (!string.IsNullOrEmpty(info.Keywords)) output.Info.Keywords = info.Keywords;
        if (!string.IsNullOrEmpty(info.Creator)) output.Info.Creator = info.Creator;
        if (info.CreationDate != default) output.Info.CreationDate = info.CreationDate;
        output.Info.ModificationDate = DateTime.Now;
        if (Catalog(source.Document).Elements["/Lang"] is PdfString lang) output.Internals.Catalog.Elements["/Lang"] = new PdfString(lang.Value);
    }

    private static PdfDictionary? Target(PdfItem? item) => item is PdfReference reference ? reference.Value as PdfDictionary : item as PdfDictionary;

    private static IEnumerable<PdfDictionary> Annots(PdfPage page) =>
        (page.Elements.GetArray("/Annots")?.Elements ?? Enumerable.Empty<PdfItem>()).Select(Target).OfType<PdfDictionary>().ToList();
}
