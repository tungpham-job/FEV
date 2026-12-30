using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fev.PdfUtility.Models;
using Fev.PdfUtility.Services;
using PdfSharp.Pdf;

/// <summary>Chữ Header / Footer nhiều thứ tiếng, và comment vắt qua mép vùng in / vùng xoá trắng.</summary>
internal static partial class Program
{
    private static void ManyScripts()
    {
        foreach (var text in new[] { "Bản vẽ Đà Nẵng", "図面①②㎜～髙﨑", "简体图纸设计", "繁體圖紙", "한글 도면", "ไทย", "Φ12 ±0.5 ℃ ✓ ☐ ➀", "A 😀 B", "𠮷野家" })
        {
            var runs = TextRuns.Split(text);
            Check(string.Concat(runs.Select(x => x.Text)) == text, "chia đoạn mất chữ: " + text);
            foreach (var (part, family) in runs)
            {
                Check(new Typeface(family).TryGetGlyphTypeface(out var glyph), "không có font " + family);
                foreach (var rune in part.EnumerateRunes())
                    Check(Rune.IsWhiteSpace(rune) || glyph!.CharacterToGlyphMap.ContainsKey(rune.Value), $"{family} không có chữ {rune} trong “{text}”");
            }
            var path = Path.Combine(_root, "script.pdf");
            PdfExport.Save([new ExportPage(new PageState(1, null, 0, A4P, 0, null), new PageOverlay(["", text, "", "", "", ""], 28, PageMargins.Default))], path, false);
            var reader = new PdfSource();
            Wait(reader.OpenAsync(path));
            var saved = Wait(reader.RenderAsync(path, 0, (int)A4P.Width * 2))!;
            Check(Ink(saved, 2).Width > 30, "không thấy chữ trong file lưu: " + text);
            var keep = new PngBitmapEncoder();
            keep.Frames.Add(BitmapFrame.Create(new CroppedBitmap(saved, new Int32Rect(0, 0, saved.PixelWidth, 140))));
            var shots = Path.Combine(Path.GetTempPath(), "FEV_PdfUtility_scripts");
            Directory.CreateDirectory(shots);
            using var file = File.Create(Path.Combine(shots, $"{(int)text[0]}.png"));
            keep.Save(file);
        }
    }

    private static void CommentsAtEdge()
    {
        var source = Path.Combine(_root, "edge.pdf");
        using (var doc = new PdfDocument())
        {
            var page = doc.AddPage();
            page.MediaBox = new PdfRectangle(new PdfSharp.Drawing.XRect(0, 0, 400, 600));
            var list = new PdfArray(doc);
            // Con dấu và hộp chữ xanh vắt qua x = 200, ghi chú dán vắt qua cùng mép
            foreach (var (type, y) in new[] { ("/Stamp", 450.0), ("/FreeText", 300.0), ("/Text", 150.0) })
            {
                var form = new PdfDictionary(doc);
                doc.Internals.AddObject(form);
                form.Elements["/Type"] = new PdfName("/XObject");
                form.Elements["/Subtype"] = new PdfName("/Form");
                form.Elements["/BBox"] = new PdfArray(doc, new PdfInteger(0), new PdfInteger(0), new PdfInteger(120), new PdfInteger(40));
                form.CreateStream(Encoding.ASCII.GetBytes("0 0.7 0 rg 0 0 120 40 re f"));
                var note = new PdfDictionary(doc);
                doc.Internals.AddObject(note);
                note.Elements["/Type"] = new PdfName("/Annot");
                note.Elements["/Subtype"] = new PdfName(type);
                note.Elements.SetRectangle("/Rect", new PdfRectangle(new PdfSharp.Drawing.XPoint(140, y), new PdfSharp.Drawing.XPoint(260, y + 40)));
                var ap = new PdfDictionary(doc);
                ap.Elements["/N"] = form.Reference;
                note.Elements["/AP"] = ap;
                list.Elements.Add(note.Reference!);
            }
            page.Elements["/Annots"] = list;
            doc.Save(source);
        }
        var reader = new PdfSource();
        var size = Wait(reader.OpenAsync(source))[0];
        // Lấy nửa trái, ra giấy ngang nên hai bên còn lề trắng
        var state = new PageState(1, source, 0, size, 0, new CropSpec(new Rect(0, 0, 200, 600), "x", Paper.A4Landscape));
        var target = Path.Combine(_root, "edge_out.pdf");
        PdfExport.Save([new ExportPage(state, null)], target, false);
        var layout = PageLayout.Of(state);
        var output = new PdfSource();
        Wait(output.OpenAsync(target));
        var image = new FormatConvertedBitmap(Wait(output.RenderAsync(target, 0, (int)layout.Final.Width))!, PixelFormats.Bgra32, null, 0);
        bool Green(double x, double y)
        {
            var at = layout.Map(new Point(x, y));
            var k = image.PixelWidth / layout.Final.Width;
            var pixel = new byte[4];
            image.CopyPixels(new Int32Rect((int)(at.X * k), (int)(at.Y * k), 1, 1), pixel, 4, 0);
            return pixel[1] > 120 && pixel[2] < 100;
        }
        foreach (var (name, y) in new[] { ("con dấu", 130.0), ("hộp chữ", 280.0) })
            Check(Green(170, y) && !Green(215, y) && !Green(245, y), name + " chưa được cắt theo mép vùng in");
        using var saved = Load(target);
        var content = layout.Content;
        foreach (var item in saved.Pages[0].Elements.GetArray("/Annots")!.Elements)
        {
            var rect = Deref(item).Elements.GetRectangle("/Rect");
            Check(rect.X1 >= content.Left - 0.6 && rect.X2 <= content.Right + 0.6, $"ô comment còn lấn ra ngoài: {rect.X1:0} - {rect.X2:0}, vùng {content.Left:0} - {content.Right:0}");
        }
    }
}