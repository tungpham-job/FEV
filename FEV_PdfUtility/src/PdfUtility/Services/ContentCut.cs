using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace Fev.PdfUtility.Services;

/// <summary>
/// Xoá thật phần nội dung trang nằm ngoài vùng in (trước đây chỉ che bằng vùng cắt, nội dung vẫn còn trong file).
/// <list type="bullet">
/// <item>Nét vẽ (đường, khung, cung) cắt qua mép vùng: bỏ phần ngoài, phần trong giữ nguyên là một nét vẽ riêng, vẫn chọn và
/// kéo được trong phần mềm sửa PDF. Đường cong được tách đúng tại mép nên giữ nguyên hình.</item>
/// <item>Hình tô màu cắt qua mép: cắt theo mép vùng.</item>
/// <item>Chữ, ảnh, khối vẽ (Form) nằm hẳn ngoài vùng: xoá. Nằm vắt qua mép: giữ và vẫn bị che như cũ (không cắt đôi chữ / ảnh);
/// khối vẽ vắt qua mép thì cắt tiếp bên trong khối.</item>
/// <item>Phần nằm hẳn trong vùng: giữ nguyên từng byte.</item>
/// </list>
/// Gặp nội dung không đọc được thì không cắt gì (trang vẫn đúng như khi xem, chỉ là phần ngoài vùng còn trong file).
/// </summary>
internal sealed class ContentCut
{
    private const double Eps = 0.01;
    private readonly PdfDocument _output;
    private readonly Rect _region;
    private int _names;
    /// <summary>Tên ảnh / khối vẽ đã được thay bằng bản cắt, theo bảng tài nguyên chứa nó.</summary>
    private readonly List<(PdfDictionary XObjects, string Name)> _replaced = [];

    /// <summary>Chế độ xoá chữ (vùng che): các vùng, toạ độ trang nguồn. Null là chế độ cắt theo vùng in.</summary>
    private readonly IReadOnlyList<Rect>? _erase;
    /// <summary>Chỉ đếm chữ sẽ bị xoá, không sửa gì.</summary>
    private readonly bool _dry;
    private int _erased;

    private ContentCut(PdfDocument output, Rect region)
    {
        _output = output;
        _region = region;
    }

    private ContentCut(PdfDocument output, IReadOnlyList<Rect> erase, bool dry)
    {
        _output = output;
        _region = Rect.Empty;
        _erase = erase;
        _dry = dry;
    }

    /// <summary>
    /// Xoá thật các đoạn chữ nằm quá nửa trong một trong các vùng <paramref name="regions"/> (toạ độ trang nguồn).
    /// Chữ còn lại giữ đúng chỗ (đoạn bị xoá được thay bằng một bước dời tương đương). Hình, đường kẻ, ảnh giữ nguyên.
    /// Trả về số đoạn chữ đã xoá; -1 khi không đọc được nội dung.
    /// </summary>
    public static int EraseText(PdfDocument output, PdfPage page, IReadOnlyList<Rect> regions)
    {
        try
        {
            LastSkip = null;
            if (regions.Count == 0) return 0;
            if (ReadContents(page) is not { } data)
            {
                LastSkip = "không giải nén được nội dung trang";
                return -1;
            }
            var probe = new ContentCut(output, regions, dry: true);
            probe.Run(data, Matrix.Identity, Target(page.Elements["/Resources"]) ?? new PdfDictionary(output), 0);
            if (probe._erased == 0) return 0;
            var cut = new ContentCut(output, regions, dry: false);
            var resources = cut.OwnResources(page.Elements, page.Elements["/Resources"]);
            var result = cut.Run(data, Matrix.Identity, resources, 0);
            cut.Unused(result, resources);
            var stream = new PdfDictionary(output);
            stream.CreateStream(result);
            stream.Stream!.Zip();
            output.Internals.AddObject(stream);
            page.Elements["/Contents"] = new PdfArray(output, stream.Reference!);
            return cut._erased;
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or ArgumentException or IndexOutOfRangeException or OverflowException)
        {
            LastSkip = ex.Message;
            return -1;
        }
    }

    /// <summary>Số đoạn chữ sẽ bị xoá trong các vùng (không sửa trang). Dùng để biết vùng có chữ hay là ảnh.</summary>
    public static int CountText(PdfDocument document, PdfPage page, IReadOnlyList<Rect> regions)
    {
        try
        {
            if (ReadContents(page) is not { } data) return -1;
            var probe = new ContentCut(document, regions, dry: true);
            probe.Run(data, Matrix.Identity, Target(page.Elements["/Resources"]) ?? new PdfDictionary(document), 0);
            return probe._erased;
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or ArgumentException or IndexOutOfRangeException or OverflowException)
        {
            return -1;
        }
    }

    /// <summary>Lý do lần gần nhất không cắt được (để bài thử báo rõ). Null khi cắt được.</summary>
    internal static string? LastSkip { get; private set; }

    /// <summary>Cắt nội dung <paramref name="page"/> theo <paramref name="region"/> (toạ độ của trang nguồn). Trả về false nếu không cắt được.</summary>
    public static bool Apply(PdfDocument output, PdfPage page, Rect region)
    {
        try
        {
            LastSkip = null;
            if (ReadContents(page) is not { } data)
            {
                LastSkip = "không giải nén được nội dung trang";
                return false;
            }
            var cut = new ContentCut(output, region);
            var resources = cut.OwnResources(page.Elements, page.Elements["/Resources"]);
            var result = cut.Run(data, Matrix.Identity, resources, 0);
            cut.Unused(result, resources);
            // Mảng nội dung mới riêng cho trang này: mảng / luồng cũ có thể đang dùng chung với trang khác lấy từ cùng trang nguồn
            var stream = new PdfDictionary(output);
            stream.CreateStream(result);
            stream.Stream!.Zip();
            output.Internals.AddObject(stream);
            page.Elements["/Contents"] = new PdfArray(output, stream.Reference!);
            return true;
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or ArgumentException or IndexOutOfRangeException or OverflowException)
        {
            LastSkip = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Bỏ khỏi bảng tài nguyên các ảnh / khối đã thay bằng bản cắt mà nội dung không còn gọi tới, để bản gốc (cả phần ngoài vùng)
    /// không còn nằm trong file.
    /// </summary>
    private void Unused(byte[] content, PdfDictionary resources)
    {
        var used = Parse(content).Where(op => op.Name == "Do" && op.Args.Count > 0).Select(op => op.Args[0].Text).ToHashSet();
        foreach (var (xobjects, name) in _replaced)
            if (xobjects == Target(resources.Elements["/XObject"]) && !used.Contains(name)) xobjects.Elements.Remove(name);
    }

    private static readonly HashSet<string> Filters = ["/FlateDecode", "/LZWDecode", "/ASCIIHexDecode", "/ASCII85Decode", "/Fl", "/LZW", "/AHx", "/A85"];

    private static byte[]? Decode(PdfDictionary stream)
    {
        if (stream.Stream is null) return null;
        var filter = stream.Elements["/Filter"];
        var names = filter switch
        {
            null => [],
            PdfName n => [n.Value],
            PdfArray a => a.Elements.OfType<PdfName>().Select(n => n.Value).ToArray(),
            _ => new[] { "?" },
        };
        if (names.Any(n => !Filters.Contains(n))) return null;
        if (stream.Elements.ContainsKey("/DecodeParms") && names.Length > 0) return null;
        return names.Length == 0 ? stream.Stream.Value : stream.Stream.UnfilteredValue;
    }

    private static byte[]? ReadContents(PdfPage page)
    {
        // Đọc thẳng /Contents (không qua page.Contents, vì PDFsharp nhớ sẵn đối tượng đó và sẽ không thấy mảng mới)
        var parts = new List<byte[]>();
        var contents = page.Elements["/Contents"];
        var items = contents is PdfReference { Value: PdfArray a } ? a.Elements.ToList() : contents is PdfArray arr ? arr.Elements.ToList() : contents is null ? [] : [contents];
        foreach (var item in items)
        {
            if (Target(item) is not { } stream || Decode(stream) is not { } bytes) return null;
            parts.Add(bytes);
        }
        var all = new List<byte>();
        foreach (var part in parts)
        {
            all.AddRange(part);
            all.Add((byte)'\n');
        }
        return all.ToArray();
    }

    private static PdfDictionary? Target(PdfItem? item) => item is PdfReference reference ? reference.Value as PdfDictionary : item as PdfDictionary;

    /// <summary>Bảng tài nguyên riêng (chép nông) để thêm khối vẽ đã cắt mà không ảnh hưởng trang / khối khác dùng chung.</summary>
    private PdfDictionary OwnResources(PdfDictionary.DictionaryElements owner, PdfItem? item)
    {
        var copy = Target(item) is { } old ? (PdfDictionary)old.Clone() : new PdfDictionary(_output);
        if (Target(copy.Elements["/XObject"]) is { } xobjects) copy.Elements["/XObject"] = (PdfDictionary)xobjects.Clone();
        owner["/Resources"] = copy;
        return copy;
    }

    // ---------- đọc nội dung ----------

    private enum Kind { Number, Name, String, Other, Operator }

    private readonly record struct Token(Kind Kind, int Start, int End, double Number = 0, string Text = "");

    private sealed class Lexer(byte[] data)
    {
        public int Pos;

        private static bool Space(byte b) => b is 0 or 9 or 10 or 12 or 13 or 32;
        private static bool Delim(byte b) => b is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';

        public Token? Next()
        {
            while (Pos < data.Length)
            {
                if (Space(data[Pos])) Pos++;
                else if (data[Pos] == '%') { while (Pos < data.Length && data[Pos] != '\n' && data[Pos] != '\r') Pos++; }
                else break;
            }
            if (Pos >= data.Length) return null;
            var start = Pos;
            var b = data[Pos];
            switch (b)
            {
                case (byte)'/':
                    Pos++;
                    while (Pos < data.Length && !Space(data[Pos]) && !Delim(data[Pos])) Pos++;
                    return new Token(Kind.Name, start, Pos, Text: Encoding.Latin1.GetString(data, start, Pos - start));
                case (byte)'(':
                {
                    var depth = 0;
                    var count = 0;
                    while (Pos < data.Length)
                    {
                        var c = data[Pos++];
                        if (c == '\\') { Pos++; count++; continue; }
                        if (c == '(') depth++;
                        else if (c == ')' && --depth == 0) break;
                        count++;
                    }
                    return new Token(Kind.String, start, Pos, Number: Math.Max(0, count - 1));
                }
                case (byte)'<' when Pos + 1 < data.Length && data[Pos + 1] == '<':
                    SkipNested("<<", ">>");
                    return new Token(Kind.Other, start, Pos);
                case (byte)'<':
                {
                    var digits = 0;
                    Pos++;
                    while (Pos < data.Length && data[Pos] != '>') { if (!Space(data[Pos])) digits++; Pos++; }
                    Pos++;
                    return new Token(Kind.String, start, Pos, Number: (digits + 1) / 2);
                }
                case (byte)'[':
                    SkipNested("[", "]");
                    return new Token(Kind.Other, start, Pos);
                case (byte)']' or (byte)'>' or (byte)')' or (byte)'{' or (byte)'}':
                    Pos++;
                    return new Token(Kind.Other, start, Pos);
            }
            while (Pos < data.Length && !Space(data[Pos]) && !Delim(data[Pos])) Pos++;
            var text = Encoding.Latin1.GetString(data, start, Pos - start);
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) return new Token(Kind.Number, start, Pos, number, text);
            return new Token(Kind.Operator, start, Pos, Text: text);
        }

        /// <summary>Bỏ qua mảng / từ điển lồng nhau, kể cả chuỗi bên trong.</summary>
        private void SkipNested(string open, string close)
        {
            var depth = 0;
            while (Pos < data.Length)
            {
                if (data[Pos] == '(')
                {
                    var save = Pos;
                    Next();
                    if (Pos <= save) Pos = save + 1;
                    continue;
                }
                if (Match(open)) { depth++; Pos += open.Length; continue; }
                if (Match(close)) { Pos += close.Length; if (--depth == 0) return; continue; }
                if (open == "[" && data[Pos] == '<' && Pos + 1 < data.Length && data[Pos + 1] != '<')
                {
                    while (Pos < data.Length && data[Pos] != '>') Pos++;
                }
                Pos++;
            }
        }

        private bool Match(string s)
        {
            if (Pos + s.Length > data.Length) return false;
            for (var i = 0; i < s.Length; i++) if (data[Pos + i] != s[i]) return false;
            return true;
        }

        /// <summary>Sau BI … ID: dữ liệu ảnh nằm liền tới EI (EI đứng riêng, trước và sau là khoảng trắng).</summary>
        public void SkipInlineImage()
        {
            Pos++;
            while (Pos + 1 < data.Length)
            {
                if (data[Pos] == 'E' && data[Pos + 1] == 'I' && Pos > 0 && Space(data[Pos - 1]) && (Pos + 2 >= data.Length || Space(data[Pos + 2])))
                {
                    Pos += 2;
                    return;
                }
                Pos++;
            }
            throw new FormatException("Ảnh trong nội dung không có EI");
        }

        public string Raw(int start, int end) => Encoding.Latin1.GetString(data, start, end - start);
    }

    /// <summary>Một lệnh trong nội dung: tên, các toán hạng và vị trí byte (từ toán hạng đầu tới hết tên lệnh).</summary>
    private sealed record Op(string Name, List<Token> Args, int Start, int End)
    {
        public double N(int i) => Args[i].Kind == Kind.Number ? Args[i].Number : throw new FormatException("Cần số");
    }

    private static List<Op> Parse(byte[] data)
    {
        var lexer = new Lexer(data);
        var ops = new List<Op>();
        var args = new List<Token>();
        var start = -1;
        while (lexer.Next() is { } token)
        {
            if (start < 0) start = token.Start;
            if (token.Kind != Kind.Operator)
            {
                args.Add(token);
                continue;
            }
            if (token.Text == "BI")
            {
                // Ảnh nhỏ nằm ngay trong nội dung: BI <từ điển> ID <dữ liệu> EI
                while (lexer.Next() is { } t && !(t.Kind == Kind.Operator && t.Text == "ID")) { }
                lexer.SkipInlineImage();
                ops.Add(new Op("BI", [], start, lexer.Pos));
            }
            else ops.Add(new Op(token.Text, args, start, token.End));
            args = [];
            start = -1;
        }
        return ops;
    }

    // ---------- trạng thái vẽ ----------

    private sealed class State
    {
        public Matrix Ctm = Matrix.Identity;
        public double FontSize, CharSpace, WordSpace, Scale = 1, Leading, Rise;
        public int Render;
        public string Font = "";
        public State Copy() => (State)MemberwiseClone();
    }

    private readonly record struct Seg(Point A, Point B, Point C, Point D, bool Curve);

    private sealed class Sub
    {
        public List<Seg> Segs { get; } = [];
        public Point Start;
        public bool Closed;
    }

    private static readonly HashSet<string> Paint = ["S", "s", "f", "F", "f*", "B", "B*", "b", "b*", "n"];
    private static readonly HashSet<string> Build = ["m", "l", "c", "v", "y", "h", "re"];
    private static readonly HashSet<string> Shows = ["Tj", "TJ", "'", "\""];

    private byte[] Run(byte[] data, Matrix start, PdfDictionary resources, int depth)
    {
        var ops = Parse(data);
        var lexer = new Lexer(data);
        var output = new StringBuilder();
        var state = new State { Ctm = start };
        var stack = new Stack<State>();
        void Raw(Op op) => output.Append(lexer.Raw(op.Start, op.End)).Append('\n');

        for (var i = 0; i < ops.Count; i++)
        {
            var op = ops[i];
            // Xoá chữ: hình vẽ và ảnh nhỏ giữ nguyên từng byte
            if (_erase is not null && (Build.Contains(op.Name) || op.Name == "BI"))
            {
                Raw(op);
                continue;
            }
            switch (op.Name)
            {
                case "q":
                    stack.Push(state.Copy());
                    Raw(op);
                    continue;
                case "Q":
                    if (stack.Count > 0) state = stack.Pop();
                    Raw(op);
                    continue;
                case "cm":
                    state.Ctm = new Matrix(op.N(0), op.N(1), op.N(2), op.N(3), op.N(4), op.N(5)) * state.Ctm;
                    Raw(op);
                    continue;
                case "Tf":
                    state.Font = op.Args[0].Text;
                    state.FontSize = op.N(1);
                    Raw(op);
                    continue;
                case "Tc": state.CharSpace = op.N(0); Raw(op); continue;
                case "Tw": state.WordSpace = op.N(0); Raw(op); continue;
                case "Tz": state.Scale = op.N(0) / 100; Raw(op); continue;
                case "TL": state.Leading = op.N(0); Raw(op); continue;
                case "Ts": state.Rise = op.N(0); Raw(op); continue;
                case "Tr": state.Render = (int)op.N(0); Raw(op); continue;
                case "BT":
                {
                    var end = i + 1;
                    while (end < ops.Count && ops[end].Name != "ET") end++;
                    if (_erase is not null) EraseBlock(ops, i, Math.Min(end, ops.Count - 1), state, resources, lexer, output);
                    else TextBlock(ops, i, Math.Min(end, ops.Count - 1), state, resources, lexer, output);
                    i = Math.Min(end, ops.Count - 1);
                    continue;
                }
                case "Do":
                    Draw(op, state, resources, lexer, output, depth);
                    continue;
                case "BI":
                    if (Outside(Box(new Rect(0, 0, 1, 1), state.Ctm))) continue;
                    Raw(op);
                    continue;
            }
            if (Build.Contains(op.Name))
            {
                var buildEnd = i;
                while (buildEnd < ops.Count && Build.Contains(ops[buildEnd].Name)) buildEnd++;
                // Đường dẫn: các lệnh dựng hình, có thể W / W*, rồi lệnh tô / vẽ
                var next = buildEnd;
                var clip = next < ops.Count && ops[next].Name is "W" or "W*" ? ops[next++] : null;
                var paint = next < ops.Count && Paint.Contains(ops[next].Name) ? ops[next++] : null;
                PathObject(ops.GetRange(i, buildEnd - i), clip, paint, state, lexer, output);
                i = next - 1;
                continue;
            }
            Raw(op);
        }
        return Encoding.Latin1.GetBytes(output.ToString());
    }

    // Rect của WPF: Top là y nhỏ, Bottom là y lớn; với toạ độ PDF (gốc dưới-trái) vẫn dùng được vì chỉ so sánh
    private bool Outside(Rect box) => box.Right < _region.Left - Eps || box.Left > _region.Right + Eps || box.Bottom < _region.Top - Eps || box.Top > _region.Bottom + Eps;

    private bool Inside(Rect box) => box.Left >= _region.Left - Eps && box.Right <= _region.Right + Eps && box.Top >= _region.Top - Eps && box.Bottom <= _region.Bottom + Eps;

    private bool Inside(Point p) => p.X >= _region.Left - Eps && p.X <= _region.Right + Eps && p.Y >= _region.Top - Eps && p.Y <= _region.Bottom + Eps;

    private static Rect Box(Rect r, Matrix m)
    {
        var pts = new[] { m.Transform(r.TopLeft), m.Transform(r.TopRight), m.Transform(r.BottomLeft), m.Transform(r.BottomRight) };
        return new Rect(new Point(pts.Min(p => p.X), pts.Min(p => p.Y)), new Point(pts.Max(p => p.X), pts.Max(p => p.Y)));
    }

    // ---------- chữ ----------

    /// <summary>
    /// Khối chữ BT … ET: chia thành từng đoạn, mỗi đoạn bắt đầu bằng một lệnh đặt vị trí (Tm, Td, TD, T*, ', ") và gồm các lệnh in
    /// chữ liền sau. Xoá một đoạn không làm lệch các đoạn sau, vì đoạn sau tự đặt lại vị trí. Đoạn nào nằm hẳn ngoài vùng thì xoá
    /// (ước lượng rộng tay, thà giữ còn hơn xoá nhầm). Giữ lại các lệnh đặt font, khoảng cách… vì chúng còn hiệu lực về sau.
    /// </summary>
    private void TextBlock(List<Op> ops, int begin, int end, State state, PdfDictionary resources, Lexer lexer, StringBuilder output)
    {
        var s = state.Copy();
        var tm = Matrix.Identity;
        var line = Matrix.Identity;
        var keepAll = false;
        var drop = new HashSet<int>();
        var run = new List<int>();
        Rect? box = null;
        void Close()
        {
            if (run.Count > 0 && box is { } b && Outside(b)) drop.UnionWith(run);
            run = [];
            box = null;
        }
        for (var i = begin + 1; i < end && !keepAll; i++)
        {
            var op = ops[i];
            switch (op.Name)
            {
                case "Tf": s.Font = op.Args[0].Text; s.FontSize = op.N(1); break;
                case "Tc": s.CharSpace = op.N(0); break;
                case "Tw": s.WordSpace = op.N(0); break;
                case "Tz": s.Scale = op.N(0) / 100; break;
                case "TL": s.Leading = op.N(0); break;
                case "Ts": s.Rise = op.N(0); break;
                case "Tr": s.Render = (int)op.N(0); break;
                case "Tm": Close(); tm = line = new Matrix(op.N(0), op.N(1), op.N(2), op.N(3), op.N(4), op.N(5)); break;
                case "Td": Close(); line = new Matrix(1, 0, 0, 1, op.N(0), op.N(1)) * line; tm = line; break;
                case "TD": Close(); s.Leading = -op.N(1); line = new Matrix(1, 0, 0, 1, op.N(0), op.N(1)) * line; tm = line; break;
                case "T*": Close(); line = new Matrix(1, 0, 0, 1, 0, -s.Leading) * line; tm = line; break;
                case "cm" or "q" or "Q" or "Do" or "BI" or "d0" or "d1": keepAll = true; break;
            }
            if (!Shows.Contains(op.Name)) continue;
            if (op.Name is "'" or "\"")
            {
                Close();
                if (op.Name == "\"") { s.WordSpace = op.N(0); s.CharSpace = op.N(1); }
                line = new Matrix(1, 0, 0, 1, 0, -s.Leading) * line;
                tm = line;
            }
            // Chữ dùng làm vùng cắt, font Type3 (đơn vị riêng) hay chưa đặt cỡ chữ: không đoán được vị trí, giữ nguyên khối
            if (s.Render >= 4 || s.FontSize == 0 || IsType3(resources, s.Font)) { keepAll = true; break; }
            double bytes = 0, adjust = 0;
            foreach (var arg in op.Args)
            {
                if (arg.Kind == Kind.String) bytes += arg.Number;
                else if (arg.Kind == Kind.Other)
                {
                    // Mảng của TJ: đếm byte chữ và cộng các khoảng dịch
                    var inner = new Lexer(Encoding.Latin1.GetBytes(lexer.Raw(arg.Start + 1, arg.End - 1)));
                    while (inner.Next() is { } t)
                    {
                        if (t.Kind == Kind.String) bytes += t.Number;
                        else if (t.Kind == Kind.Number) adjust += Math.Abs(t.Number);
                    }
                }
            }
            var size = Math.Abs(s.FontSize);
            var width = (bytes * (size + Math.Abs(s.CharSpace) + Math.Abs(s.WordSpace)) + adjust / 1000 * size) * Math.Abs(s.Scale);
            // Rộng tay: mỗi byte coi như 1 chữ rộng bằng cỡ chữ, thêm 1 cỡ chữ mỗi bên; cao từ dưới chân chữ tới trên đầu chữ
            var glyphs = new Rect(new Point(-size, -size * 0.5 + s.Rise - Math.Abs(s.Rise)), new Point(width + size, size * 1.3 + s.Rise + Math.Abs(s.Rise)));
            var device = Box(glyphs, tm * s.Ctm);
            box = box is { } u ? Rect.Union(u, device) : device;
            run.Add(i);
            tm = new Matrix(1, 0, 0, 1, width, 0) * tm;
        }
        Close();
        if (keepAll) drop.Clear();
        for (var i = begin; i <= end; i++)
        {
            var op = ops[i];
            if (!drop.Contains(i))
            {
                output.Append(lexer.Raw(op.Start, op.End)).Append('\n');
                continue;
            }
            // Bỏ lệnh in chữ; ' và " còn việc xuống dòng (và đặt khoảng cách) nên giữ phần đó
            if (op.Name == "'") output.Append("T*\n");
            else if (op.Name == "\"")
                output.Append(lexer.Raw(op.Args[0].Start, op.Args[0].End)).Append(" Tw ")
                    .Append(lexer.Raw(op.Args[1].Start, op.Args[1].End)).Append(" Tc T*\n");
        }
        ApplyTextState(ops, begin, end, state);
    }
    /// <summary>Các thông số chữ đặt trong khối còn hiệu lực sau ET.</summary>
    private static void ApplyTextState(List<Op> ops, int begin, int end, State state)
    {
        for (var i = begin; i <= end; i++)
        {
            var op = ops[i];
            switch (op.Name)
            {
                case "Tf": state.Font = op.Args[0].Text; state.FontSize = op.N(1); break;
                case "Tc": state.CharSpace = op.N(0); break;
                case "Tw": state.WordSpace = op.N(0); break;
                case "Tz": state.Scale = op.N(0) / 100; break;
                case "TL": state.Leading = op.N(0); break;
                case "TD": state.Leading = -op.N(1); break;
                case "Ts": state.Rise = op.N(0); break;
                case "Tr": state.Render = (int)op.N(0); break;
                case "\"": state.WordSpace = op.N(0); state.CharSpace = op.N(1); break;
            }
        }
    }

    private static bool IsType3(PdfDictionary resources, string font) =>
        Target(resources.Elements["/Font"]) is { } fonts && Target(fonts.Elements[font]) is { } f && f.Elements.GetName("/Subtype") == "/Type3";

    // ---------- xoá chữ trong vùng che ----------

    /// <summary>Phần chữ nằm trong một vùng che: diện tích giao trên diện tích khung chữ.</summary>
    private bool InErase(Rect box)
    {
        if (box.Width <= 0 || box.Height <= 0) return false;
        foreach (var region in _erase!)
        {
            var cross = Rect.Intersect(box, region);
            if (!cross.IsEmpty && cross.Width * cross.Height >= 0.5 * box.Width * box.Height) return true;
        }
        return false;
    }

    /// <summary>
    /// Khối chữ ở chế độ xoá: từng lệnh in chữ được tính khung theo độ rộng chữ của font. Lệnh nào nằm quá nửa trong vùng che thì
    /// thay bằng một bước dời đúng bằng độ rộng của nó, nên chữ phía sau trên cùng dòng không bị lệch.
    /// </summary>
    private void EraseBlock(List<Op> ops, int begin, int end, State state, PdfDictionary resources, Lexer lexer, StringBuilder output)
    {
        var s = state.Copy();
        var tm = Matrix.Identity;
        var line = Matrix.Identity;
        var keepAll = false;
        var drop = new Dictionary<int, double>();
        for (var i = begin + 1; i < end && !keepAll; i++)
        {
            var op = ops[i];
            switch (op.Name)
            {
                case "Tf": s.Font = op.Args[0].Text; s.FontSize = op.N(1); break;
                case "Tc": s.CharSpace = op.N(0); break;
                case "Tw": s.WordSpace = op.N(0); break;
                case "Tz": s.Scale = op.N(0) / 100; break;
                case "TL": s.Leading = op.N(0); break;
                case "Ts": s.Rise = op.N(0); break;
                case "Tr": s.Render = (int)op.N(0); break;
                case "Tm": tm = line = new Matrix(op.N(0), op.N(1), op.N(2), op.N(3), op.N(4), op.N(5)); break;
                case "Td": line = new Matrix(1, 0, 0, 1, op.N(0), op.N(1)) * line; tm = line; break;
                case "TD": s.Leading = -op.N(1); line = new Matrix(1, 0, 0, 1, op.N(0), op.N(1)) * line; tm = line; break;
                case "T*": line = new Matrix(1, 0, 0, 1, 0, -s.Leading) * line; tm = line; break;
                case "cm" or "q" or "Q" or "Do" or "BI" or "d0" or "d1": keepAll = true; break;
            }
            if (!Shows.Contains(op.Name)) continue;
            if (op.Name is "'" or "\"")
            {
                if (op.Name == "\"") { s.WordSpace = op.N(0); s.CharSpace = op.N(1); }
                line = new Matrix(1, 0, 0, 1, 0, -s.Leading) * line;
                tm = line;
            }
            if (s.Render >= 4 || s.FontSize == 0 || IsType3(resources, s.Font)) { keepAll = true; break; }
            var font = FontOf(resources, s.Font);
            double advance = 0;
            // Lệnh chỉ có bước dời, không có chữ (vd. chỗ đã xoá trước đó) thì không tính là chữ
            var hasText = false;
            foreach (var arg in op.Name == "\"" ? op.Args.Skip(2) : op.Args)
            {
                if (arg.Kind == Kind.String)
                {
                    var text = StringBytes(lexer.Raw(arg.Start, arg.End));
                    hasText |= text.Length > 0;
                    advance += Advance(font, text, s);
                }
                else if (arg.Kind == Kind.Other)
                {
                    var raw = Encoding.Latin1.GetBytes(lexer.Raw(arg.Start + 1, arg.End - 1));
                    var inner = new Lexer(raw);
                    while (inner.Next() is { } t)
                    {
                        if (t.Kind == Kind.String)
                        {
                            var text = StringBytes(inner.Raw(t.Start, t.End));
                            hasText |= text.Length > 0;
                            advance += Advance(font, text, s);
                        }
                        else if (t.Kind == Kind.Number) advance -= t.Number / 1000 * s.FontSize * s.Scale;
                    }
                }
            }
            // Khung chữ: từ chân chữ (dưới đường chân 0,22 cỡ chữ) tới đầu chữ (0,78 cỡ chữ)
            var size = s.FontSize;
            var glyphs = new Rect(new Point(Math.Min(0, advance), s.Rise - 0.22 * size), new Point(Math.Max(0, advance), s.Rise + 0.78 * size));
            if (hasText && InErase(Box(glyphs, tm * s.Ctm))) drop[i] = advance;
            tm = new Matrix(1, 0, 0, 1, advance, 0) * tm;
        }
        if (keepAll) drop.Clear();
        _erased += drop.Count;
        for (var i = begin; i <= end; i++)
        {
            var op = ops[i];
            if (!drop.TryGetValue(i, out var advance))
            {
                output.Append(lexer.Raw(op.Start, op.End)).Append('\n');
                continue;
            }
            if (op.Name == "'") output.Append("T*\n");
            else if (op.Name == "\"")
                output.Append(lexer.Raw(op.Args[0].Start, op.Args[0].End)).Append(" Tw ")
                    .Append(lexer.Raw(op.Args[1].Start, op.Args[1].End)).Append(" Tc T*\n");
            // Dời đúng độ rộng của đoạn đã xoá: TJ chỉ có số dời vị trí -n/1000 × cỡ chữ × giãn ngang
            var unit = StateAt(ops, begin, i, state);
            if (Math.Abs(unit) > 1e-9 && Math.Abs(advance) > 1e-9) output.Append('[').Append(F(-advance * 1000 / unit)).Append("] TJ\n");
        }
        ApplyTextState(ops, begin, end, state);
    }

    /// <summary>Cỡ chữ × giãn ngang đang có hiệu lực ngay trước lệnh <paramref name="at"/> trong khối chữ.</summary>
    private static double StateAt(List<Op> ops, int begin, int at, State state)
    {
        double size = state.FontSize, scale = state.Scale;
        for (var i = begin; i < at; i++)
        {
            if (ops[i].Name == "Tf") size = ops[i].N(1);
            else if (ops[i].Name == "Tz") scale = ops[i].N(0) / 100;
        }
        return size * scale;
    }

    /// <summary>Độ rộng font cần để tính khung chữ: font 2 byte (Type0) và bảng độ rộng (phần nghìn cỡ chữ).</summary>
    private sealed class FontInfo
    {
        public bool TwoByte;
        public double Default = 500;
        public readonly Dictionary<int, double> Widths = [];
    }

    private readonly Dictionary<(PdfDictionary, string), FontInfo> _fonts = [];

    private FontInfo FontOf(PdfDictionary resources, string name)
    {
        if (_fonts.TryGetValue((resources, name), out var known)) return known;
        var info = new FontInfo();
        _fonts[(resources, name)] = info;
        if (Target(resources.Elements["/Font"]) is not { } fonts || Target(fonts.Elements[name]) is not { } font) return info;
        if (font.Elements.GetName("/Subtype") == "/Type0")
        {
            info.TwoByte = font.Elements["/Encoding"] is PdfName { Value: "/Identity-H" or "/Identity-V" } || font.Elements["/Encoding"] is not PdfName;
            var descendants = font.Elements["/DescendantFonts"] is PdfReference { Value: PdfArray ra } ? ra : font.Elements.GetArray("/DescendantFonts");
            if (descendants is { Elements.Count: > 0 } && Target(descendants.Elements[0]) is { } cid)
            {
                info.Default = cid.Elements.ContainsKey("/DW") ? cid.Elements.GetReal("/DW") : 1000;
                var w = cid.Elements["/W"] is PdfReference { Value: PdfArray rw } ? rw : cid.Elements.GetArray("/W");
                var items = w?.Elements.Select(e => e is PdfReference r ? r.Value : e).ToList() ?? [];
                for (var k = 0; k < items.Count;)
                {
                    if (items[k] is not (PdfInteger or PdfReal)) break;
                    var first = (int)Number(items[k]);
                    if (k + 1 < items.Count && items[k + 1] is PdfArray list)
                    {
                        for (var j = 0; j < list.Elements.Count; j++) info.Widths[first + j] = Number(list.Elements[j]);
                        k += 2;
                    }
                    else if (k + 2 < items.Count)
                    {
                        var last = (int)Number(items[k + 1]);
                        var width = Number(items[k + 2]);
                        for (var c = first; c <= last && c - first < 65536; c++) info.Widths[c] = width;
                        k += 3;
                    }
                    else break;
                }
            }
            return info;
        }
        var firstChar = font.Elements.GetInteger("/FirstChar");
        var widths = font.Elements["/Widths"] is PdfReference { Value: PdfArray rws } ? rws : font.Elements.GetArray("/Widths");
        if (widths is not null)
            for (var j = 0; j < widths.Elements.Count; j++) info.Widths[firstChar + j] = Number(widths.Elements[j]);
        if (Target(font.Elements["/FontDescriptor"]) is { } descriptor && descriptor.Elements.ContainsKey("/MissingWidth"))
            info.Default = descriptor.Elements.GetReal("/MissingWidth");
        return info;
    }

    private static double Number(PdfItem? item) => item switch
    {
        PdfInteger i => i.Value,
        PdfReal r => r.Value,
        PdfReference { Value: PdfIntegerObject ri } => ri.Value,
        PdfReference { Value: PdfRealObject rr } => rr.Value,
        _ => 0,
    };

    /// <summary>Độ dời sau khi in chuỗi <paramref name="bytes"/> (đơn vị không gian chữ, đã nhân cỡ chữ, khoảng cách, giãn ngang).</summary>
    private static double Advance(FontInfo font, byte[] bytes, State s)
    {
        double total = 0;
        var step = font.TwoByte ? 2 : 1;
        for (var k = 0; k + step - 1 < bytes.Length; k += step)
        {
            var code = font.TwoByte ? bytes[k] << 8 | bytes[k + 1] : bytes[k];
            var w = font.Widths.TryGetValue(code, out var known) ? known : font.Default;
            total += (w / 1000 * s.FontSize + s.CharSpace + (!font.TwoByte && code == 32 ? s.WordSpace : 0)) * s.Scale;
        }
        return total;
    }

    /// <summary>Byte của một chuỗi PDF: (…) có ký tự thoát, hoặc &lt;…&gt; dạng hex.</summary>
    private static byte[] StringBytes(string raw)
    {
        var bytes = new List<byte>();
        if (raw.StartsWith('<'))
        {
            var hex = new string(raw.Where(Uri.IsHexDigit).ToArray());
            if (hex.Length % 2 == 1) hex += "0";
            for (var k = 0; k < hex.Length; k += 2) bytes.Add(Convert.ToByte(hex.Substring(k, 2), 16));
            return bytes.ToArray();
        }
        var end = raw.EndsWith(')') ? raw.Length - 1 : raw.Length;
        for (var k = 1; k < end; k++)
        {
            var c = raw[k];
            if (c != '\\')
            {
                bytes.Add((byte)c);
                continue;
            }
            if (++k >= end) break;
            c = raw[k];
            switch (c)
            {
                case 'n': bytes.Add(10); break;
                case 'r': bytes.Add(13); break;
                case 't': bytes.Add(9); break;
                case 'b': bytes.Add(8); break;
                case 'f': bytes.Add(12); break;
                case '\r': if (k + 1 < end && raw[k + 1] == '\n') k++; break;
                case '\n': break;
                case >= '0' and <= '7':
                {
                    var value = 0;
                    var digits = 0;
                    while (digits < 3 && k < end && raw[k] is >= '0' and <= '7')
                    {
                        value = value * 8 + (raw[k] - '0');
                        k++;
                        digits++;
                    }
                    k--;
                    bytes.Add((byte)value);
                    break;
                }
                default: bytes.Add((byte)c); break;
            }
        }
        return bytes.ToArray();
    }

    /// <summary>Khối vẽ / ảnh ở chế độ xoá chữ: ảnh giữ nguyên; khối vẽ chạm vùng che và có chữ cần xoá thì chép khối và xoá bên trong.</summary>
    private void EraseForm(Op op, PdfDictionary x, string subtype, State state, PdfDictionary resources, PdfDictionary xobjects, Lexer lexer, StringBuilder output, int depth)
    {
        void Raw() => output.Append(lexer.Raw(op.Start, op.End)).Append('\n');
        if (subtype != "/Form" || depth >= 8 || x.Elements.GetArray("/BBox") is not { Elements.Count: 4 } bbox || Decode(x) is not { } data)
        {
            Raw();
            return;
        }
        var matrix = x.Elements.GetArray("/Matrix") is { Elements.Count: 6 } mx
            ? new Matrix(mx.Elements.GetReal(0), mx.Elements.GetReal(1), mx.Elements.GetReal(2), mx.Elements.GetReal(3), mx.Elements.GetReal(4), mx.Elements.GetReal(5))
            : Matrix.Identity;
        var ctm = matrix * state.Ctm;
        var box = Box(new Rect(new Point(bbox.Elements.GetReal(0), bbox.Elements.GetReal(1)), new Point(bbox.Elements.GetReal(2), bbox.Elements.GetReal(3))), ctm);
        if (_erase is not { } regions || !regions.Any(r => r.IntersectsWith(box)))
        {
            Raw();
            return;
        }
        var formResources = Target(x.Elements["/Resources"]) ?? resources;
        var probe = new ContentCut(_output, regions, dry: true);
        probe.Run(data, ctm, formResources, depth + 1);
        if (probe._erased == 0)
        {
            Raw();
            return;
        }
        if (_dry)
        {
            _erased += probe._erased;
            Raw();
            return;
        }
        var copy = (PdfDictionary)x.Clone();
        _output.Internals.AddObject(copy);
        var inner = copy.Elements["/Resources"] is null ? resources : OwnResources(copy.Elements, copy.Elements["/Resources"]);
        var result = Run(data, ctm, inner, depth + 1);
        copy.Elements.Remove("/Filter");
        copy.Elements.Remove("/DecodeParms");
        copy.Stream!.Value = result;
        copy.Stream.Zip();
        var name = $"/FevCut{++_names}";
        while (xobjects.Elements.ContainsKey(name)) name = $"/FevCut{++_names}";
        xobjects.Elements[name] = copy.Reference!;
        _replaced.Add((xobjects, op.Args[0].Text));
        if (inner != resources) Unused(result, inner);
        output.Append(name).Append(" Do\n");
    }

    // ---------- ảnh và khối vẽ ----------

    private void Draw(Op op, State state, PdfDictionary resources, Lexer lexer, StringBuilder output, int depth)
    {
        void Raw() => output.Append(lexer.Raw(op.Start, op.End)).Append('\n');
        if (op.Args.Count == 0 || Target(resources.Elements["/XObject"]) is not { } xobjects || Target(xobjects.Elements[op.Args[0].Text]) is not { } x)
        {
            Raw();
            return;
        }
        var subtype = x.Elements.GetName("/Subtype");
        if (_erase is not null)
        {
            EraseForm(op, x, subtype, state, resources, xobjects, lexer, output, depth);
            return;
        }
        if (subtype == "/Image")
        {
            var area = Box(new Rect(0, 0, 1, 1), state.Ctm);
            if (Outside(area)) return;
            if (Inside(area) || CropImage(x, state.Ctm, xobjects) is not { } cropped)
            {
                Raw();
                return;
            }
            _replaced.Add((xobjects, op.Args[0].Text));
            output.Append(cropped).Append('\n');
            return;
        }
        if (subtype != "/Form" || x.Elements.GetArray("/BBox") is not { Elements.Count: 4 } bbox)
        {
            Raw();
            return;
        }
        var matrix = x.Elements.GetArray("/Matrix") is { Elements.Count: 6 } mx
            ? new Matrix(mx.Elements.GetReal(0), mx.Elements.GetReal(1), mx.Elements.GetReal(2), mx.Elements.GetReal(3), mx.Elements.GetReal(4), mx.Elements.GetReal(5))
            : Matrix.Identity;
        var ctm = matrix * state.Ctm;
        var b = new Rect(new Point(bbox.Elements.GetReal(0), bbox.Elements.GetReal(1)), new Point(bbox.Elements.GetReal(2), bbox.Elements.GetReal(3)));
        var box = Box(b, ctm);
        if (Outside(box)) return;
        if (Inside(box) || depth >= 8 || Decode(x) is not { } data)
        {
            Raw();
            return;
        }
        // Khối vẽ vắt qua mép vùng: chép khối, cắt nội dung bên trong, đặt tên mới trong bảng tài nguyên của trang / khối này
        var copy = (PdfDictionary)x.Clone();
        _output.Internals.AddObject(copy);
        var inner = copy.Elements["/Resources"] is null ? resources : OwnResources(copy.Elements, copy.Elements["/Resources"]);
        var result = Run(data, ctm, inner, depth + 1);
        copy.Elements.Remove("/Filter");
        copy.Elements.Remove("/DecodeParms");
        copy.Stream!.Value = result;
        copy.Stream.Zip();
        var name = $"/FevCut{++_names}";
        while (xobjects.Elements.ContainsKey(name)) name = $"/FevCut{++_names}";
        xobjects.Elements[name] = copy.Reference!;
        _replaced.Add((xobjects, op.Args[0].Text));
        if (depth == 0 || inner != resources) Unused(result, inner);
        output.Append(name).Append(" Do\n");
    }

    /// <summary>
    /// Ảnh vắt qua mép vùng: cắt bỏ các hàng / cột điểm ảnh nằm ngoài (chừa 2 điểm ảnh), giữ nguyên giá trị từng điểm ảnh còn lại.
    /// Chỉ làm với ảnh nén Flate (không mất dữ liệu), 8 bit mỗi kênh, đặt thẳng (không xoay nghiêng). Ảnh JPEG… nén lại sẽ giảm
    /// chất lượng nên giữ nguyên (vẫn bị che như cũ). Trả về lệnh vẽ thay thế, null nếu không cắt.
    /// </summary>
    private string? CropImage(PdfDictionary image, Matrix ctm, PdfDictionary xobjects)
    {
        if (Math.Abs(ctm.M12) > 1e-9 || Math.Abs(ctm.M21) > 1e-9 || !ctm.HasInverse) return null;
        if (ImagePixels(image) is not { } pixels) return null;
        var (w, h, bpp, data) = pixels;
        PdfDictionary? mask = null;
        (int W, int H, int Bpp, byte[] Data)? maskPixels = null;
        if (Target(image.Elements["/SMask"]) is { } smask)
        {
            maskPixels = ImagePixels(smask);
            if (maskPixels is not { } mp || mp.W != w || mp.H != h) return null;
            mask = smask;
        }
        if (image.Elements["/Mask"] is PdfReference) return null;
        // Vùng in theo toạ độ ảnh (hình vuông đơn vị: u sang phải, v lên trên; hàng 0 của ảnh nằm trên cùng)
        var back = ctm;
        back.Invert();
        var p0 = back.Transform(new Point(_region.Left, _region.Top));
        var p1 = back.Transform(new Point(_region.Right, _region.Bottom));
        double u0 = Math.Max(0, Math.Min(p0.X, p1.X)), u1 = Math.Min(1, Math.Max(p0.X, p1.X));
        double v0 = Math.Max(0, Math.Min(p0.Y, p1.Y)), v1 = Math.Min(1, Math.Max(p0.Y, p1.Y));
        var x0 = Math.Max(0, (int)Math.Floor(u0 * w) - 2);
        var x1 = Math.Min(w, (int)Math.Ceiling(u1 * w) + 2);
        var y0 = Math.Max(0, (int)Math.Floor((1 - v1) * h) - 2);
        var y1 = Math.Min(h, (int)Math.Ceiling((1 - v0) * h) + 2);
        if (x1 - x0 <= 0 || y1 - y0 <= 0) return null;
        if (x1 - x0 == w && y1 - y0 == h) return null;
        var copy = CroppedImage(image, data, w, bpp, x0, y0, x1, y1);
        // Nén lại mà to hơn ảnh gốc thì giữ ảnh gốc (vẫn bị che như cũ), không để file phình ra
        if (copy.Stream!.Value.Length >= image.Stream!.Value.Length) return null;
        _output.Internals.AddObject(copy);
        if (mask is not null && maskPixels is { } m)
        {
            var cutMask = CroppedImage(mask, m.Data, w, m.Bpp, x0, y0, x1, y1);
            _output.Internals.AddObject(cutMask);
            copy.Elements["/SMask"] = cutMask.Reference!;
        }
        var name = $"/FevCut{++_names}";
        while (xobjects.Elements.ContainsKey(name)) name = $"/FevCut{++_names}";
        xobjects.Elements[name] = copy.Reference!;
        // Ảnh mới chiếm đúng phần hình vuông đơn vị tương ứng các hàng / cột còn lại
        double nu0 = (double)x0 / w, nu1 = (double)x1 / w, nv0 = 1 - (double)y1 / h, nv1 = 1 - (double)y0 / h;
        return $"q {F(nu1 - nu0)} 0 0 {F(nv1 - nv0)} {F(nu0)} {F(nv0)} cm {name} Do Q";
    }

    /// <summary>Điểm ảnh đã giải nén của ảnh Flate 8 bit (bỏ bộ lọc dự đoán PNG nếu có). Null nếu không hỗ trợ.</summary>
    private static (int W, int H, int Bpp, byte[] Data)? ImagePixels(PdfDictionary image)
    {
        if (image.Stream is null || image.Elements.GetBoolean("/ImageMask")) return null;
        var filter = image.Elements["/Filter"] is PdfArray { Elements.Count: 1 } one ? one.Elements[0] : image.Elements["/Filter"];
        if (filter is not PdfName { Value: "/FlateDecode" or "/Fl" }) return null;
        if (image.Elements.GetInteger("/BitsPerComponent") != 8) return null;
        int w = image.Elements.GetInteger("/Width"), h = image.Elements.GetInteger("/Height");
        var colors = Components(image.Elements["/ColorSpace"]);
        if (w <= 0 || h <= 0 || colors <= 0) return null;
        var parmsItem = image.Elements["/DecodeParms"] is PdfArray { Elements.Count: 1 } pa ? pa.Elements[0] : image.Elements["/DecodeParms"];
        var parms = Target(parmsItem);
        var predictor = parms?.Elements.GetInteger("/Predictor") ?? 1;
        if (predictor == 0) predictor = 1;
        if (predictor is not (1 or >= 10)) return null;
        if (parms is not null && parms.Elements.ContainsKey("/Colors") && parms.Elements.GetInteger("/Colors") != colors) return null;
        if (parms is not null && parms.Elements.ContainsKey("/BitsPerComponent") && parms.Elements.GetInteger("/BitsPerComponent") != 8) return null;
        byte[] raw;
        using (var input = new System.IO.MemoryStream(image.Stream.Value))
        using (var z = new System.IO.Compression.ZLibStream(input, System.IO.Compression.CompressionMode.Decompress))
        using (var outStream = new System.IO.MemoryStream())
        {
            z.CopyTo(outStream);
            raw = outStream.ToArray();
        }
        var stride = w * colors;
        if (predictor == 1) return raw.Length >= stride * h ? (w, h, colors, raw) : null;
        // Bộ lọc dự đoán PNG: mỗi hàng có 1 byte cho biết kiểu lọc
        if (raw.Length < (stride + 1) * h) return null;
        var data = new byte[stride * h];
        for (var y = 0; y < h; y++)
        {
            var type = raw[y * (stride + 1)];
            var src = y * (stride + 1) + 1;
            var dst = y * stride;
            for (var i = 0; i < stride; i++)
            {
                int left = i >= colors ? data[dst + i - colors] : 0;
                int up = y > 0 ? data[dst - stride + i] : 0;
                int corner = y > 0 && i >= colors ? data[dst - stride + i - colors] : 0;
                int value = raw[src + i];
                data[dst + i] = (byte)(type switch
                {
                    1 => value + left,
                    2 => value + up,
                    3 => value + (left + up) / 2,
                    4 => value + Paeth(left, up, corner),
                    _ => value,
                });
            }
        }
        return (w, h, colors, data);
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static int Components(PdfItem? space) => space switch
    {
        PdfName { Value: "/DeviceGray" or "/G" } => 1,
        PdfName { Value: "/DeviceRGB" or "/RGB" } => 3,
        PdfName { Value: "/DeviceCMYK" or "/CMYK" } => 4,
        PdfReference r => Components(r.Value),
        PdfArray { Elements.Count: >= 2 } a when a.Elements[0] is PdfName { Value: "/ICCBased" } => Target(a.Elements[1]) is { } icc ? icc.Elements.GetInteger("/N") : 0,
        PdfArray { Elements.Count: >= 1 } a when a.Elements[0] is PdfName { Value: "/Indexed" or "/I" } => 1,
        PdfArray { Elements.Count: >= 1 } a when a.Elements[0] is PdfName { Value: "/CalRGB" or "/Lab" } => 3,
        PdfArray { Elements.Count: >= 1 } a when a.Elements[0] is PdfName { Value: "/CalGray" } => 1,
        null => 1,
        _ => 0,
    };

    /// <summary>Ảnh mới gồm các hàng / cột [x0, x1) × [y0, y1), nén Flate với bộ lọc PNG Paeth (không mất dữ liệu).</summary>
    private PdfDictionary CroppedImage(PdfDictionary image, byte[] data, int w, int bpp, int x0, int y0, int x1, int y1)
    {
        int nw = x1 - x0, nh = y1 - y0, stride = nw * bpp, srcStride = w * bpp;
        var filtered = new byte[(stride + 1) * nh];
        for (var y = 0; y < nh; y++)
        {
            var row = (y0 + y) * srcStride + x0 * bpp;
            var prev = row - srcStride;
            var dst = y * (stride + 1);
            // Như PNG: thử 5 kiểu lọc, chọn kiểu cho tổng trị tuyệt đối nhỏ nhất (thường nén được nhỏ nhất)
            var best = 0;
            long bestScore = long.MaxValue;
            for (var type = 0; type <= 4; type++)
            {
                long score = 0;
                for (var i = 0; i < stride && score < bestScore; i++) score += Math.Abs((int)(sbyte)Filter(type, i));
                if (score < bestScore) { bestScore = score; best = type; }
            }
            filtered[dst] = (byte)best;
            for (var i = 0; i < stride; i++) filtered[dst + 1 + i] = Filter(best, i);

            byte Filter(int type, int i)
            {
                int left = i >= bpp ? data[row + i - bpp] : 0;
                int up = y > 0 ? data[prev + i] : 0;
                int corner = y > 0 && i >= bpp ? data[prev + i - bpp] : 0;
                return (byte)(data[row + i] - type switch { 1 => left, 2 => up, 3 => (left + up) / 2, 4 => Paeth(left, up, corner), _ => 0 });
            }
        }
        byte[] packed;
        using (var outStream = new System.IO.MemoryStream())
        {
            using (var z = new System.IO.Compression.ZLibStream(outStream, System.IO.Compression.CompressionLevel.SmallestSize, true)) z.Write(filtered);
            packed = outStream.ToArray();
        }
        var copy = (PdfDictionary)image.Clone();
        copy.Elements.SetInteger("/Width", nw);
        copy.Elements.SetInteger("/Height", nh);
        copy.Elements.SetName("/Filter", "/FlateDecode");
        var parms = new PdfDictionary(_output);
        parms.Elements.SetInteger("/Predictor", 15);
        parms.Elements.SetInteger("/Colors", bpp);
        parms.Elements.SetInteger("/BitsPerComponent", 8);
        parms.Elements.SetInteger("/Columns", nw);
        copy.Elements["/DecodeParms"] = parms;
        copy.Elements.Remove("/SMask");
        copy.Stream!.Value = packed;
        return copy;
    }


    // ---------- đường dẫn ----------

    private void PathObject(List<Op> build, Op? clip, Op? paint, State state, Lexer lexer, StringBuilder output)
    {
        void Raw()
        {
            foreach (var op in build) output.Append(lexer.Raw(op.Start, op.End)).Append('\n');
            if (clip is not null) output.Append(lexer.Raw(clip.Start, clip.End)).Append('\n');
            if (paint is not null) output.Append(lexer.Raw(paint.Start, paint.End)).Append('\n');
        }
        var subs = Geometry(build, state.Ctm);
        var points = subs.SelectMany(s => s.Segs.SelectMany(g => new[] { g.A, g.B, g.C, g.D }).Append(s.Start)).ToList();
        if (points.Count == 0 || paint is null)
        {
            Raw();
            return;
        }
        var box = new Rect(new Point(points.Min(p => p.X), points.Min(p => p.Y)), new Point(points.Max(p => p.X), points.Max(p => p.Y)));
        if (Inside(box) || paint.Name == "n" || !state.Ctm.HasInverse)
        {
            Raw();
            return;
        }
        if (Outside(box))
        {
            // Hẳn ngoài vùng: bỏ, nhưng nếu dùng làm vùng cắt thì giữ (nó ảnh hưởng tới phần vẽ sau)
            if (clip is not null)
            {
                foreach (var op in build) output.Append(lexer.Raw(op.Start, op.End)).Append('\n');
                output.Append(lexer.Raw(clip.Start, clip.End)).Append(" n\n");
            }
            return;
        }
        var back = state.Ctm;
        back.Invert();
        var fill = paint.Name is "f" or "F" or "f*" or "B" or "B*" or "b" or "b*";
        var stroke = paint.Name is "S" or "s" or "B" or "B*" or "b" or "b*";
        var closeStroke = paint.Name is "s" or "b" or "b*";
        var evenOdd = paint.Name is "f*" or "B*" or "b*";
        if (fill)
        {
            var text = new StringBuilder();
            foreach (var sub in subs)
            {
                var polygon = ClipPolygon(Flatten(sub));
                if (polygon.Count < 3) continue;
                text.Append(P(back.Transform(polygon[0]))).Append(" m\n");
                foreach (var p in polygon.Skip(1)) text.Append(P(back.Transform(p))).Append(" l\n");
                text.Append("h\n");
            }
            if (text.Length > 0) output.Append(text).Append(evenOdd ? "f*\n" : "f\n");
        }
        if (stroke)
        {
            var text = new StringBuilder();
            foreach (var sub in subs)
            {
                var segs = sub.Segs.ToList();
                if (closeStroke && !sub.Closed && segs.Count > 0 && segs[^1].D != sub.Start)
                    segs.Add(Line(segs[^1].D, sub.Start));
                Point? last = null;
                foreach (var seg in segs)
                    foreach (var piece in ClipSegment(seg))
                    {
                        if (last is not { } at || (at - piece.A).Length > 1e-6) text.Append(P(back.Transform(piece.A))).Append(" m\n");
                        if (piece.Curve) text.Append(P(back.Transform(piece.B))).Append(' ').Append(P(back.Transform(piece.C))).Append(' ').Append(P(back.Transform(piece.D))).Append(" c\n");
                        else text.Append(P(back.Transform(piece.D))).Append(" l\n");
                        last = piece.D;
                    }
            }
            if (text.Length > 0) output.Append(text).Append("S\n");
        }
        // W trước lệnh tô: tô xong mới cắt, nên đặt vùng cắt (đường gốc) sau phần đã tô
        if (clip is not null)
        {
            foreach (var op in build) output.Append(lexer.Raw(op.Start, op.End)).Append('\n');
            output.Append(lexer.Raw(clip.Start, clip.End)).Append(" n\n");
        }
    }

    private static string P(Point p) => $"{F(p.X)} {F(p.Y)}";
    private static string F(double v) => Math.Round(v, 4).ToString("0.####", CultureInfo.InvariantCulture);

    private static Seg Line(Point a, Point b) => new(a, a, b, b, false);

    /// <summary>Các đoạn của đường dẫn, đổi sang toạ độ trang (đã nhân phép biến đổi hiện tại).</summary>
    private static List<Sub> Geometry(List<Op> build, Matrix ctm)
    {
        var subs = new List<Sub>();
        Sub? sub = null;
        var at = new Point();
        Point T(double x, double y) => ctm.Transform(new Point(x, y));
        Sub Current()
        {
            if (sub is null || sub.Closed)
            {
                sub = new Sub { Start = at };
                subs.Add(sub);
            }
            return sub;
        }
        foreach (var op in build)
        {
            switch (op.Name)
            {
                case "m":
                    at = T(op.N(0), op.N(1));
                    sub = new Sub { Start = at };
                    subs.Add(sub);
                    break;
                case "l":
                {
                    var p = T(op.N(0), op.N(1));
                    Current().Segs.Add(Line(at, p));
                    at = p;
                    break;
                }
                case "c":
                {
                    var d = T(op.N(4), op.N(5));
                    Current().Segs.Add(new Seg(at, T(op.N(0), op.N(1)), T(op.N(2), op.N(3)), d, true));
                    at = d;
                    break;
                }
                case "v":
                {
                    var d = T(op.N(2), op.N(3));
                    Current().Segs.Add(new Seg(at, at, T(op.N(0), op.N(1)), d, true));
                    at = d;
                    break;
                }
                case "y":
                {
                    var d = T(op.N(2), op.N(3));
                    Current().Segs.Add(new Seg(at, T(op.N(0), op.N(1)), d, d, true));
                    at = d;
                    break;
                }
                case "h":
                    if (sub is { Closed: false })
                    {
                        if (sub.Segs.Count > 0 && (sub.Segs[^1].D - sub.Start).Length > 1e-9) sub.Segs.Add(Line(sub.Segs[^1].D, sub.Start));
                        sub.Closed = true;
                        at = sub.Start;
                    }
                    break;
                case "re":
                {
                    double x = op.N(0), y = op.N(1), w = op.N(2), h = op.N(3);
                    var r = new Sub { Start = T(x, y), Closed = true };
                    var pts = new[] { T(x, y), T(x + w, y), T(x + w, y + h), T(x, y + h) };
                    for (var k = 0; k < 4; k++) r.Segs.Add(Line(pts[k], pts[(k + 1) % 4]));
                    subs.Add(r);
                    sub = r;
                    at = pts[0];
                    break;
                }
            }
        }
        return subs;
    }

    private static Point At(Seg s, double t)
    {
        if (!s.Curve) return s.A + (s.D - s.A) * t;
        var u = 1 - t;
        return new Point(
            u * u * u * s.A.X + 3 * u * u * t * s.B.X + 3 * u * t * t * s.C.X + t * t * t * s.D.X,
            u * u * u * s.A.Y + 3 * u * u * t * s.B.Y + 3 * u * t * t * s.C.Y + t * t * t * s.D.Y);
    }

    /// <summary>Phần đường cong từ t0 tới t1 (chia de Casteljau), vẫn là một đường cong bậc 3.</summary>
    private static Seg Part(Seg s, double t0, double t1)
    {
        if (!s.Curve) return Line(At(s, t0), At(s, t1));
        static (Seg Left, Seg Right) Split(Seg c, double t)
        {
            Point L(Point a, Point b) => a + (b - a) * t;
            var ab = L(c.A, c.B); var bc = L(c.B, c.C); var cd = L(c.C, c.D);
            var abc = L(ab, bc); var bcd = L(bc, cd); var mid = L(abc, bcd);
            return (new Seg(c.A, ab, abc, mid, true), new Seg(mid, bcd, cd, c.D, true));
        }
        var right = t0 <= 0 ? s : Split(s, t0).Right;
        if (t1 >= 1) return right;
        return Split(right, (t1 - t0) / (1 - t0)).Left;
    }

    /// <summary>Phần của một đoạn nằm trong vùng: tách tại các điểm cắt mép vùng, giữ phần có điểm giữa nằm trong.</summary>
    private List<Seg> ClipSegment(Seg s)
    {
        var cuts = new List<double> { 0, 1 };
        foreach (var (value, horizontal) in new[] { (_region.Left, true), (_region.Right, true), (_region.Top, false), (_region.Bottom, false) })
        {
            double F(double t) => (horizontal ? At(s, t).X : At(s, t).Y) - value;
            if (!s.Curve)
            {
                double f0 = F(0), f1 = F(1);
                if (f0 * f1 < 0) cuts.Add(f0 / (f0 - f1));
                continue;
            }
            // Đường cong có thể cắt một mép tới 3 lần: dò dấu theo từng khoảng nhỏ rồi chia đôi
            const int steps = 48;
            var prev = F(0);
            for (var k = 1; k <= steps; k++)
            {
                var t = (double)k / steps;
                var cur = F(t);
                if (prev * cur < 0)
                {
                    double lo = (double)(k - 1) / steps, hi = t;
                    for (var n = 0; n < 50; n++)
                    {
                        var mid = (lo + hi) / 2;
                        if (F(lo) * F(mid) <= 0) hi = mid; else lo = mid;
                    }
                    cuts.Add((lo + hi) / 2);
                }
                prev = cur;
            }
        }
        cuts = cuts.Distinct().OrderBy(t => t).ToList();
        // Gộp các khoảng liền nhau đều nằm trong vùng
        var ranges = new List<(double From, double To)>();
        for (var k = 0; k + 1 < cuts.Count; k++)
        {
            double t0 = cuts[k], t1 = cuts[k + 1];
            if (t1 - t0 < 1e-9 || !Inside(At(s, (t0 + t1) / 2))) continue;
            if (ranges.Count > 0 && Math.Abs(ranges[^1].To - t0) < 1e-12) ranges[^1] = (ranges[^1].From, t1);
            else ranges.Add((t0, t1));
        }
        return ranges.Select(r => r.From <= 0 && r.To >= 1 ? s : Part(s, r.From, r.To)).ToList();
    }

    /// <summary>Đường dẫn khép kín thành đa giác (đường cong chia nhỏ, sai lệch dưới 0,05 điểm).</summary>
    private static List<Point> Flatten(Sub sub)
    {
        var list = new List<Point> { sub.Start };
        foreach (var seg in sub.Segs)
        {
            if (!seg.Curve) { list.Add(seg.D); continue; }
            var length = (seg.B - seg.A).Length + (seg.C - seg.B).Length + (seg.D - seg.C).Length;
            var steps = Math.Clamp((int)Math.Ceiling(Math.Sqrt(length / 0.05) * 1.5), 4, 400);
            for (var k = 1; k <= steps; k++) list.Add(At(seg, (double)k / steps));
        }
        return list;
    }

    /// <summary>Cắt đa giác theo vùng (Sutherland–Hodgman, vùng là hình chữ nhật).</summary>
    private List<Point> ClipPolygon(List<Point> polygon)
    {
        double l = _region.Left, r = _region.Right, b = _region.Top, t = _region.Bottom;
        var result = polygon;
        result = Edge(result, p => p.X >= l, (p, q) => new Point(l, p.Y + (q.Y - p.Y) * (l - p.X) / (q.X - p.X)));
        result = Edge(result, p => p.X <= r, (p, q) => new Point(r, p.Y + (q.Y - p.Y) * (r - p.X) / (q.X - p.X)));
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
}
