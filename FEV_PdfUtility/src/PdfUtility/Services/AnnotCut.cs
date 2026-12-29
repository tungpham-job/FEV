using System.Globalization;
using System.Text;
using System.Windows;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace Fev.PdfUtility.Services;

/// <summary>
/// Cắt comment vắt qua mép vùng in: bỏ phần nằm ngoài, phần còn lại vẫn là comment (chọn, kéo, sửa được trong Acrobat).
/// <list type="bullet">
/// <item>Khung chữ nhật, hình tròn, đa giác, đường gấp khúc (không tô nền): thành đường gấp khúc (PolyLine) gồm phần nét còn lại;
/// bị cắt thành nhiều đoạn rời thì mỗi đoạn là một comment.</item>
/// <item>Hình có tô nền: thành đa giác (Polygon) theo phần còn lại.</item>
/// <item>Nét vẽ tay (Ink): giữ trong cùng một comment, chỉ bỏ phần nét ngoài vùng.</item>
/// <item>Đường thẳng (Line): rút ngắn tới mép vùng.</item>
/// <item>Tô sáng / gạch chân / gạch ngang / lượn sóng: cắt từng vùng chữ theo mép.</item>
/// </list>
/// Comment khác (chữ, ghi chú, dấu, ô nhập…) không cắt được, và khung kiểu mây (cắt sẽ mất kiểu mây): vắt qua mép thì giữ nguyên.
/// Hình vẽ sẵn (/AP) được vẽ lại theo phần còn lại.
/// </summary>
internal static class AnnotCut
{
    public enum Result { Unchanged, Changed, Removed }

    private static readonly HashSet<string> Shapes = ["/Square", "/Circle", "/Polygon", "/PolyLine", "/Line", "/Ink"];
    private static readonly HashSet<string> Marks = ["/Highlight", "/Underline", "/StrikeOut", "/Squiggly"];

    public static bool CanCut(PdfDictionary annot) => annot.Elements.GetName("/Subtype") is var s && (Shapes.Contains(s) || Marks.Contains(s));

    /// <summary>
    /// Cắt <paramref name="annot"/> (toạ độ đã ở trang mới) theo <paramref name="content"/>.
    /// Các mảnh thêm (khi bị cắt thành nhiều đoạn) được đưa vào <paramref name="extra"/>.
    /// </summary>
    public static Result Apply(PdfDocument output, PdfDictionary annot, Rect content, List<PdfDictionary> extra)
    {
        var subtype = annot.Elements.GetName("/Subtype");
        if (Marks.Contains(subtype)) return CutMarks(output, annot, content);
        if (!Shapes.Contains(subtype)) return Result.Unchanged;

        var width = Width(annot);
        var filled = subtype is "/Square" or "/Circle" or "/Polygon" && annot.Elements.GetArray("/IC") is { Elements.Count: > 0 };
        List<List<Point>> lines;
        var closed = false;
        switch (subtype)
        {
            case "/Square" or "/Circle":
            {
                var r = annot.Elements.GetRectangle("/Rect");
                double l = r.X1, b = r.Y1, rt = r.X2, t = r.Y2;
                if (annot.Elements.GetArray("/RD") is { Elements.Count: 4 } rd)
                {
                    l += rd.Elements.GetReal(0); b += rd.Elements.GetReal(1); rt -= rd.Elements.GetReal(2); t -= rd.Elements.GetReal(3);
                }
                l += width / 2; b += width / 2; rt -= width / 2; t -= width / 2;
                var ring = new List<Point>();
                if (subtype == "/Square") ring.AddRange([new(l, b), new(rt, b), new(rt, t), new(l, t)]);
                else
                    for (var k = 0; k < 72; k++)
                    {
                        var a = 2 * Math.PI * k / 72;
                        ring.Add(new Point((l + rt) / 2 + (rt - l) / 2 * Math.Cos(a), (b + t) / 2 + (t - b) / 2 * Math.Sin(a)));
                    }
                lines = [ring];
                closed = true;
                break;
            }
            case "/Polygon":
                lines = [Points(annot.Elements.GetArray("/Vertices"))];
                closed = true;
                break;
            case "/PolyLine":
                lines = [Points(annot.Elements.GetArray("/Vertices"))];
                break;
            case "/Line":
                lines = [Points(annot.Elements.GetArray("/L"))];
                break;
            default:
                lines = (annot.Elements.GetArray("/InkList")?.Elements ?? Enumerable.Empty<PdfItem>())
                    .Select(e => Points(e as PdfArray ?? (e as PdfReference)?.Value as PdfArray)).ToList();
                break;
        }
        if (lines.All(l => l.Count == 0)) return Result.Unchanged;
        // Khung kiểu mây: cắt sẽ mất kiểu mây, nên giữ nguyên cả khung (phần thò ra ngoài vùng in vẫn hiện)
        if (Target(annot.Elements["/BE"]) is { } effect && effect.Elements.GetName("/S") == "/C") return Result.Unchanged;
        // Đã nằm gọn trong vùng thì không đụng tới (chỉ ô bao vắt qua mép vì nét dày / mây)
        if (lines.All(l => l.All(p => Inside(p, content)))) return Result.Unchanged;

        if (filled)
        {
            var polygon = ClipPolygon(lines[0], content);
            if (polygon.Count < 3) return Result.Removed;
            annot.Elements.SetName("/Subtype", "/Polygon");
            annot.Elements["/Vertices"] = Numbers(output, polygon);
            Forget(annot, "/RD", "/BE", "/Path");
            Draw(output, annot, [polygon], closed: true);
            return Result.Changed;
        }

        var pieces = lines.SelectMany(line => ClipLine(line, closed, content)).Where(p => p.Count >= 2).ToList();
        if (pieces.Count == 0) return Result.Removed;
        switch (subtype)
        {
            case "/Ink":
            {
                var ink = new PdfArray(output);
                foreach (var piece in pieces) ink.Elements.Add(Numbers(output, piece));
                annot.Elements["/InkList"] = ink;
                Draw(output, annot, pieces, closed: false);
                return Result.Changed;
            }
            case "/Line":
            {
                var line = lines[0];
                var piece = pieces[0];
                if (annot.Elements.GetArray("/LE") is { Elements.Count: 2 } ends)
                {
                    // Đầu bị cắt thì bỏ mũi tên ở đầu đó
                    if ((piece[0] - line[0]).Length > 0.01) ends.Elements[0] = new PdfName("/None");
                    if ((piece[^1] - line[^1]).Length > 0.01) ends.Elements[1] = new PdfName("/None");
                }
                annot.Elements["/L"] = Numbers(output, [piece[0], piece[^1]]);
                Forget(annot, "/LL", "/LLE", "/LLO", "/Cap", "/CO", "/CP");
                Draw(output, annot, [piece], closed: false);
                return Result.Changed;
            }
        }
        // Khung / tròn / đa giác / đường gấp khúc: mỗi đoạn còn lại là một đường gấp khúc
        var original = subtype;
        for (var k = 0; k < pieces.Count; k++)
        {
            var target = annot;
            if (k > 0)
            {
                target = (PdfDictionary)annot.Clone();
                output.Internals.AddObject(target);
                target.Elements["/NM"] = new PdfString(Guid.NewGuid().ToString());
                Forget(target, "/Popup", "/IRT");
                extra.Add(target);
            }
            target.Elements.SetName("/Subtype", "/PolyLine");
            target.Elements["/Vertices"] = Numbers(output, pieces[k]);
            Forget(target, "/RD", "/BE", "/Path");
            if (original != "/PolyLine") Forget(target, "/IC", "/LE");
            else if (target.Elements.GetArray("/LE") is { Elements.Count: 2 } ends)
            {
                var line = lines[0];
                if ((pieces[k][0] - line[0]).Length > 0.01) ends.Elements[0] = new PdfName("/None");
                if ((pieces[k][^1] - line[^1]).Length > 0.01) ends.Elements[1] = new PdfName("/None");
            }
            Draw(output, target, [pieces[k]], closed: false);
        }
        return Result.Changed;
    }

    private static void Forget(PdfDictionary annot, params string[] keys)
    {
        foreach (var key in keys) annot.Elements.Remove(key);
    }

    private static bool Inside(Point p, Rect r) => p.X >= r.Left - 0.01 && p.X <= r.Right + 0.01 && p.Y >= r.Top - 0.01 && p.Y <= r.Bottom + 0.01;

    private static List<Point> Points(PdfArray? array)
    {
        var list = new List<Point>();
        if (array is null) return list;
        for (var i = 0; i + 1 < array.Elements.Count; i += 2) list.Add(new Point(array.Elements.GetReal(i), array.Elements.GetReal(i + 1)));
        return list;
    }

    private static PdfArray Numbers(PdfDocument output, IEnumerable<Point> points)
    {
        var array = new PdfArray(output);
        foreach (var p in points)
        {
            array.Elements.Add(new PdfReal(Math.Round(p.X, 4)));
            array.Elements.Add(new PdfReal(Math.Round(p.Y, 4)));
        }
        return array;
    }

    private static double Width(PdfDictionary annot)
    {
        if (Target(annot.Elements["/BS"]) is { } bs && bs.Elements.ContainsKey("/W")) return bs.Elements.GetReal("/W");
        if (annot.Elements.GetArray("/Border") is { Elements.Count: >= 3 } border) return border.Elements.GetReal(2);
        return 1;
    }

    private static PdfDictionary? Target(PdfItem? item) => item is PdfReference reference ? reference.Value as PdfDictionary : item as PdfDictionary;

    /// <summary>Đường gấp khúc (khép kín nếu <paramref name="closed"/>) → các đoạn nằm trong vùng (Liang–Barsky từng cạnh, nối liền).</summary>
    private static List<List<Point>> ClipLine(List<Point> line, bool closed, Rect r)
    {
        var pieces = new List<List<Point>>();
        if (line.Count < 2) return pieces;
        var points = closed ? line.Append(line[0]).ToList() : line;
        List<Point>? current = null;
        for (var k = 0; k + 1 < points.Count; k++)
        {
            if (Clip(points[k], points[k + 1], r) is not { } seg)
            {
                current = null;
                continue;
            }
            if (current is not null && (current[^1] - seg.A).Length < 1e-6) current.Add(seg.B);
            else
            {
                current = [seg.A, seg.B];
                pieces.Add(current);
            }
            if ((seg.B - points[k + 1]).Length > 1e-6) current = null;
        }
        // Hình khép kín bị cắt: đoạn cuối và đoạn đầu nối nhau ở điểm bắt đầu thì gộp lại
        if (closed && pieces.Count > 1 && (pieces[^1][^1] - pieces[0][0]).Length < 1e-6)
        {
            var last = pieces[^1];
            last.AddRange(pieces[0].Skip(1));
            pieces.RemoveAt(0);
        }
        return pieces;
    }

    private static (Point A, Point B)? Clip(Point a, Point b, Rect r)
    {
        double t0 = 0, t1 = 1, dx = b.X - a.X, dy = b.Y - a.Y;
        foreach (var (p, q) in new[] { (-dx, a.X - r.Left), (dx, r.Right - a.X), (-dy, a.Y - r.Top), (dy, r.Bottom - a.Y) })
        {
            if (Math.Abs(p) < 1e-12)
            {
                if (q < 0) return null;
                continue;
            }
            var t = q / p;
            if (p < 0) { if (t > t1) return null; if (t > t0) t0 = t; }
            else { if (t < t0) return null; if (t < t1) t1 = t; }
        }
        if (t1 - t0 < 1e-9) return null;
        return (new Point(a.X + dx * t0, a.Y + dy * t0), new Point(a.X + dx * t1, a.Y + dy * t1));
    }

    private static List<Point> ClipPolygon(List<Point> polygon, Rect r)
    {
        double l = r.Left, rt = r.Right, b = r.Top, t = r.Bottom;
        var result = polygon;
        result = Edge(result, p => p.X >= l, (p, q) => new Point(l, p.Y + (q.Y - p.Y) * (l - p.X) / (q.X - p.X)));
        result = Edge(result, p => p.X <= rt, (p, q) => new Point(rt, p.Y + (q.Y - p.Y) * (rt - p.X) / (q.X - p.X)));
        result = Edge(result, p => p.Y >= b, (p, q) => new Point(p.X + (q.X - p.X) * (b - p.Y) / (q.Y - p.Y), b));
        result = Edge(result, p => p.Y <= t, (p, q) => new Point(p.X + (q.X - p.X) * (t - p.Y) / (q.Y - p.Y), t));
        return result;

        static List<Point> Edge(List<Point> input, Func<Point, bool> inside, Func<Point, Point, Point> cross)
        {
            var output = new List<Point>();
            for (var k = 0; k < input.Count; k++)
            {
                var cur = input[k];
                var prev = input[(k + input.Count - 1) % input.Count];
                bool ci = inside(cur), pi = inside(prev);
                if (ci)
                {
                    if (!pi) output.Add(cross(prev, cur));
                    output.Add(cur);
                }
                else if (pi) output.Add(cross(prev, cur));
            }
            return output;
        }
    }

    /// <summary>Tô sáng / gạch chân…: cắt từng vùng chữ (4 điểm) theo vùng in, bỏ vùng nằm ngoài.</summary>
    private static Result CutMarks(PdfDocument output, PdfDictionary annot, Rect content)
    {
        if (annot.Elements.GetArray("/QuadPoints") is not { } quads) return Result.Unchanged;
        var boxes = new List<Rect>();
        var changed = false;
        for (var i = 0; i + 7 < quads.Elements.Count; i += 8)
        {
            var pts = Enumerable.Range(0, 4).Select(k => new Point(quads.Elements.GetReal(i + 2 * k), quads.Elements.GetReal(i + 2 * k + 1))).ToList();
            var box = new Rect(new Point(pts.Min(p => p.X), pts.Min(p => p.Y)), new Point(pts.Max(p => p.X), pts.Max(p => p.Y)));
            var cut = Rect.Intersect(box, content);
            if (cut.IsEmpty || cut.Width <= 0 || cut.Height <= 0) { changed = true; continue; }
            if (cut != box) changed = true;
            boxes.Add(cut);
        }
        if (boxes.Count == 0) return Result.Removed;
        if (!changed) return Result.Unchanged;
        var array = new PdfArray(output);
        foreach (var b in boxes)
            foreach (var v in new[] { b.Left, b.Bottom, b.Right, b.Bottom, b.Left, b.Top, b.Right, b.Top })
                array.Elements.Add(new PdfReal(Math.Round(v, 4)));
        annot.Elements["/QuadPoints"] = array;
        DrawMarks(output, annot, boxes);
        return Result.Changed;
    }

    // ---------- vẽ lại hình của comment ----------

    private static string F(double v) => Math.Round(v, 4).ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>Lệnh màu theo /C hoặc /IC: 1 số xám, 3 số RGB, 4 số CMYK. Mảng rỗng = không màu.</summary>
    private static string? Color(PdfArray? c, bool stroke)
    {
        if (c is null || c.Elements.Count == 0) return null;
        var values = string.Join(' ', Enumerable.Range(0, c.Elements.Count).Select(i => F(c.Elements.GetReal(i))));
        return c.Elements.Count switch
        {
            1 => $"{values} {(stroke ? "G" : "g")}",
            3 => $"{values} {(stroke ? "RG" : "rg")}",
            4 => $"{values} {(stroke ? "K" : "k")}",
            _ => null,
        };
    }

    private static void Draw(PdfDocument output, PdfDictionary annot, List<List<Point>> lines, bool closed)
    {
        var width = Width(annot);
        var subtype = annot.Elements.GetName("/Subtype");
        var stroke = Color(annot.Elements.GetArray("/C"), true) ?? (subtype == "/Ink" ? "0 G" : null);
        var fill = subtype == "/Polygon" ? Color(annot.Elements.GetArray("/IC"), false) : null;
        var text = new StringBuilder();
        if (stroke is not null) text.Append(stroke).Append('\n');
        if (fill is not null) text.Append(fill).Append('\n');
        text.Append(F(width)).Append(" w\n");
        if (subtype == "/Ink") text.Append("1 J 1 j\n");
        if (Target(annot.Elements["/BS"]) is { } bs && bs.Elements.GetName("/S") == "/D")
        {
            var dash = bs.Elements.GetArray("/D") is { } d ? string.Join(' ', Enumerable.Range(0, d.Elements.Count).Select(i => F(d.Elements.GetReal(i)))) : "3";
            text.Append('[').Append(dash).Append("] 0 d\n");
        }
        foreach (var line in lines)
        {
            text.Append(F(line[0].X)).Append(' ').Append(F(line[0].Y)).Append(" m\n");
            foreach (var p in line.Skip(1)) text.Append(F(p.X)).Append(' ').Append(F(p.Y)).Append(" l\n");
            if (closed) text.Append("h\n");
        }
        text.Append(fill is not null ? (stroke is not null ? "B\n" : "f\n") : stroke is not null ? "S\n" : "n\n");
        // Mũi tên ở hai đầu (đường thẳng / gấp khúc)
        if (annot.Elements.GetArray("/LE") is { Elements.Count: 2 } ends && lines.Count == 1 && lines[0].Count >= 2 && stroke is not null)
        {
            var line = lines[0];
            Arrow(text, ends.Elements[0] is PdfName a ? a.Value : "", line[0], line[1], width);
            Arrow(text, ends.Elements[1] is PdfName b ? b.Value : "", line[^1], line[^2], width);
        }
        var pad = width / 2 + (annot.Elements.ContainsKey("/LE") ? width * 6 + 4 : 1);
        var all = lines.SelectMany(l => l).ToList();
        var box = new Rect(new Point(all.Min(p => p.X) - pad, all.Min(p => p.Y) - pad), new Point(all.Max(p => p.X) + pad, all.Max(p => p.Y) + pad));
        SetAppearance(output, annot, box, text.ToString(), blend: false);
    }

    private static void Arrow(StringBuilder text, string kind, Point tip, Point from, double width)
    {
        if (kind is not ("/OpenArrow" or "/ClosedArrow")) return;
        var dir = tip - from;
        if (dir.Length < 1e-9) return;
        dir.Normalize();
        var size = Math.Max(4, width * 6);
        var left = tip - size * Rotate(dir, Math.PI / 6);
        var right = tip - size * Rotate(dir, -Math.PI / 6);
        text.Append($"[] 0 d {F(left.X)} {F(left.Y)} m {F(tip.X)} {F(tip.Y)} l {F(right.X)} {F(right.Y)} l {(kind == "/ClosedArrow" ? "h B" : "S")}\n");

        static Vector Rotate(Vector v, double a) => new(v.X * Math.Cos(a) - v.Y * Math.Sin(a), v.X * Math.Sin(a) + v.Y * Math.Cos(a));
    }

    private static void DrawMarks(PdfDocument output, PdfDictionary annot, List<Rect> boxes)
    {
        var subtype = annot.Elements.GetName("/Subtype");
        var color = annot.Elements.GetArray("/C");
        var text = new StringBuilder();
        if (subtype == "/Highlight")
        {
            text.Append(Color(color, false) ?? "1 1 0 rg").Append('\n');
            foreach (var b in boxes) text.Append($"{F(b.Left)} {F(b.Top)} {F(b.Width)} {F(b.Height)} re\n");
            text.Append("f\n");
        }
        else
        {
            text.Append(Color(color, true) ?? "0 G").Append('\n');
            foreach (var b in boxes)
            {
                var w = Math.Max(0.5, b.Height / 14);
                text.Append(F(w)).Append(" w\n");
                var y = subtype == "/StrikeOut" ? b.Top + b.Height / 2 : b.Top + w * 1.5;
                if (subtype == "/Squiggly")
                {
                    // Lượn sóng: răng cưa nhỏ dọc chân chữ
                    var step = Math.Max(2, b.Height / 6);
                    text.Append($"{F(b.Left)} {F(y)} m\n");
                    var up = true;
                    for (var x = b.Left + step; x <= b.Right; x += step, up = !up) text.Append($"{F(x)} {F(y + (up ? step : 0))} l\n");
                }
                else text.Append($"{F(b.Left)} {F(y)} m {F(b.Right)} {F(y)} l\n");
                text.Append("S\n");
            }
        }
        var all = Rect.Empty;
        foreach (var b in boxes) all.Union(b);
        all.Inflate(1, 1);
        SetAppearance(output, annot, all, text.ToString(), blend: subtype == "/Highlight");
    }

    /// <summary>Đặt ô và hình vẽ sẵn mới cho comment (toạ độ trang, nên /BBox = ô và không cần /Matrix).</summary>
    private static void SetAppearance(PdfDocument output, PdfDictionary annot, Rect box, string drawing, bool blend)
    {
        annot.Elements["/Rect"] = new PdfRectangle(new XPoint(box.Left, box.Top), new XPoint(box.Right, box.Bottom));
        var form = new PdfDictionary(output);
        form.Elements.SetName("/Type", "/XObject");
        form.Elements.SetName("/Subtype", "/Form");
        form.Elements["/BBox"] = new PdfRectangle(new XPoint(box.Left, box.Top), new XPoint(box.Right, box.Bottom));
        var opacity = annot.Elements.ContainsKey("/CA") ? annot.Elements.GetReal("/CA") : 1;
        if (opacity < 1 || blend)
        {
            var gs = new PdfDictionary(output);
            gs.Elements.SetName("/Type", "/ExtGState");
            gs.Elements["/CA"] = new PdfReal(opacity);
            gs.Elements["/ca"] = new PdfReal(opacity);
            if (blend) gs.Elements.SetName("/BM", "/Multiply");
            var states = new PdfDictionary(output);
            states.Elements["/GS0"] = gs;
            var resources = new PdfDictionary(output);
            resources.Elements["/ExtGState"] = states;
            form.Elements["/Resources"] = resources;
            drawing = "/GS0 gs\n" + drawing;
        }
        form.CreateStream(Encoding.ASCII.GetBytes(drawing));
        output.Internals.AddObject(form);
        var ap = new PdfDictionary(output);
        ap.Elements["/N"] = form.Reference!;
        annot.Elements["/AP"] = ap;
    }
}
