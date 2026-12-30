using System.Windows;
using System.Windows.Media;

namespace Fev.PdfUtility.Models;

public enum DateStyle { Dot, Slash, Japanese }

/// <summary>
/// Header / Footer cho cả tài liệu. 6 ô: 0-2 là trên trái / giữa / phải, 3-5 là dưới trái / giữa / phải.
/// Trong ô có thể dùng mã {P} số trang, {N} tổng số trang, {D} ngày, {F} tên file nguồn.
/// SkipHeader / SkipFooter: vị trí trang (từ 1, tăng dần) không in và không đếm header / footer. Hai bên bỏ trang và đếm số riêng nhau.
/// Che số trang cũ là chức năng riêng (<see cref="PageMask"/>), không nằm ở đây.
/// </summary>
public sealed record HeaderFooter(
    bool Enabled,
    string[] Slots,
    double FontSize,
    int StartNumber,
    int[] SkipHeader,
    int[] SkipFooter,
    DateStyle DateStyle,
    DateTime Date,
    PageMargins Margins,
    PageShift? Shift = null)
{
    /// <summary>Font chính, đủ chữ tiếng Việt. Chữ Nhật dùng font sau trong <see cref="Services.TextRuns.Families"/>.</summary>
    public const string FontFamily = "Segoe UI";

    public static readonly string[] SlotNames = ["Header trái", "Header giữa", "Header phải", "Footer trái", "Footer giữa", "Footer phải"];

    public static HeaderFooter Default => new(false, ["", "", "", "", "{P} / {N}", ""], 12, 1, [], [], DateStyle.Dot, DateTime.Today, PageMargins.Default);

    /// <summary>Trang thứ <paramref name="index"/> (từ 0) có header hoặc footer không.</summary>
    public bool AppliesTo(int index) => Enabled && !(Skips(false, index) && Skips(true, index));

    /// <summary>Trang thứ <paramref name="index"/> (từ 0) có bị bỏ header (hoặc <paramref name="footer"/>) không.</summary>
    public bool Skips(bool footer, int index) => Array.BinarySearch(SkipOf(footer), index + 1) >= 0;

    private int[] SkipOf(bool footer) => footer ? SkipFooter : SkipHeader;

    public string DateText => DateStyle switch
    {
        DateStyle.Slash => Date.ToString("yyyy/MM/dd"),
        DateStyle.Japanese => $"{Date.Year}年{Date.Month}月{Date.Day}日",
        _ => Date.ToString("yyyy.MM.dd"),
    };

    /// <summary>Chữ của 6 ô cho trang thứ <paramref name="index"/> trong <paramref name="count"/> trang. Hàng bị bỏ ở trang này thì để trống.</summary>
    public string[] TextsFor(int index, int count, string fileName)
    {
        return [.. Row(false), .. Row(true)];

        IEnumerable<string> Row(bool footer)
        {
            var slots = Slots.Skip(footer ? 3 : 0).Take(3);
            if (Skips(footer, index)) return slots.Select(_ => "");
            var skip = SkipOf(footer);
            var number = index + StartNumber - skip.Count(p => p <= index);
            var total = count + StartNumber - 1 - skip.Count(p => p <= count);
            return slots.Select(slot => slot
                .Replace("{P}", number.ToString())
                .Replace("{N}", total.ToString())
                .Replace("{D}", DateText)
                .Replace("{F}", fileName));
        }
    }
}

/// <summary>Chữ 6 ô của header/footer vẽ thêm lên một trang.</summary>
public sealed record PageOverlay(string[] Texts, double FontSize, PageMargins Margins, PageShift? Shift = null);

/// <summary>
/// Thu nhỏ và dời nội dung trang gốc trên trang kết quả (khổ giấy giữ nguyên). <see cref="Scale"/> thu vào giữa trang,
/// <see cref="X"/> / <see cref="Y"/> là mm dời sang phải / xuống dưới. <see cref="Wipe"/>: che phần nằm ngoài lề trước khi thu nhỏ.
/// </summary>
public sealed record PageShift(double Scale, double X, double Y, bool Wipe)
{
    public const double MinScale = 0.5, MaxMove = 200;

    /// <summary>Phép biến đổi trên trang khổ <paramref name="page"/> (gốc trên-trái, point).</summary>
    public Matrix Transform(Size page) =>
        new(Scale, 0, 0, Scale, page.Width * (1 - Scale) / 2 + X * Papers.Mm, page.Height * (1 - Scale) / 2 + Y * Papers.Mm);

    /// <summary>Phần của <paramref name="content"/> còn giữ lại (trước khi thu nhỏ). Rỗng khi lề che hết.</summary>
    public Rect Kept(Rect content, Size page, PageMargins margins)
    {
        if (!Wipe) return content;
        double left = margins.Left * Papers.Mm, top = margins.Top * Papers.Mm;
        content.Intersect(new Rect(left, top, Math.Max(0, page.Width - left - margins.Right * Papers.Mm), Math.Max(0, page.Height - top - margins.Bottom * Papers.Mm)));
        return content;
    }
}

/// <summary>Khoảng cách (mm) từ mép giấy tới chữ header/footer, tính trên trang kết quả.</summary>
public sealed record PageMargins(double Top, double Bottom, double Left, double Right)
{
    public const double Max = 50;

    /// <summary>Cạnh trái rộng hơn để chừa chỗ đóng gáy, bấm lỗ.</summary>
    public static readonly PageMargins Default = new(8, 8, 20, 8);

    /// <summary>Số mm gõ trong ô (nhận dấu phẩy thập phân và chữ số toàn góc), hoặc null khi sai hoặc ngoài 0–<see cref="Max"/>.</summary>
    public static double? Parse(string text)
    {
        text = text.Normalize(System.Text.NormalizationForm.FormKC).Trim().Replace(',', '.');
        return double.TryParse(text, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var mm) && mm <= Max ? mm : null;
    }

    public static string Format(double mm) => mm.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
}
