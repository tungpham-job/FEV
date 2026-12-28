namespace Fev.PdfUtility.Models;

public enum DateStyle { Dot, Slash, Japanese }

/// <summary>
/// Dải che nội dung cũ ở mép trên hoặc mép dưới, chia 3 phần trái / giữa / phải.
/// <see cref="Color"/> dạng #RRGGBB, mặc định trắng; hút màu nền trang để dải che không lộ trên trang có màu.
/// </summary>
public sealed record MaskBand(bool On, double HeightMm, bool Left, bool Center, bool Right, string Color = MaskBand.White)
{
    public const string White = "#FFFFFF";

    /// <summary>Màu dạng (đỏ, xanh lá, xanh dương); mã sai thì là trắng.</summary>
    public (byte R, byte G, byte B) Rgb =>
        Color.Length == 7 && Color[0] == '#' && int.TryParse(Color[1..], System.Globalization.NumberStyles.HexNumber, null, out var v)
            ? ((byte)(v >> 16), (byte)(v >> 8), (byte)v)
            : ((byte)255, (byte)255, (byte)255);

    public bool Part(int third) => third switch { 0 => Left, 1 => Center, _ => Right };
}

/// <summary>
/// Header / Footer cho cả tài liệu. 6 ô: 0-2 là trên trái / giữa / phải, 3-5 là dưới trái / giữa / phải.
/// Trong ô có thể dùng mã {P} số trang, {N} tổng số trang, {D} ngày, {F} tên file nguồn.
/// </summary>
public sealed record HeaderFooter(
    bool Enabled,
    string[] Slots,
    double FontSize,
    int StartNumber,
    bool SkipFirst,
    DateStyle DateStyle,
    DateTime Date,
    MaskBand MaskTop,
    MaskBand MaskBottom)
{
    /// <summary>Font chính, đủ chữ tiếng Việt. Chữ Nhật dùng font sau trong <see cref="Services.TextRuns.Families"/>.</summary>
    public const string FontFamily = "Segoe UI";

    /// <summary>Khoảng cách chữ tới mép giấy.</summary>
    public const double MarginMm = 8;

    public static readonly string[] SlotNames = ["Trên trái", "Trên giữa", "Trên phải", "Dưới trái", "Dưới giữa", "Dưới phải"];

    public static HeaderFooter Default => new(false, ["", "", "", "", "{P} / {N}", ""], 12, 1, false, DateStyle.Dot, DateTime.Today,
        new MaskBand(false, 12, true, true, true), new MaskBand(false, 12, false, false, true));

    /// <summary>Trang thứ <paramref name="index"/> (từ 0) có header/footer không. Trang bìa bỏ qua thì không in và không đếm.</summary>
    public bool AppliesTo(int index) => Enabled && !(SkipFirst && index == 0);

    public string DateText => DateStyle switch
    {
        DateStyle.Slash => Date.ToString("yyyy/MM/dd"),
        DateStyle.Japanese => $"{Date.Year}年{Date.Month}月{Date.Day}日",
        _ => Date.ToString("yyyy.MM.dd"),
    };

    /// <summary>Chữ của 6 ô cho trang thứ <paramref name="index"/> trong <paramref name="count"/> trang.</summary>
    public string[] TextsFor(int index, int count, string fileName)
    {
        var number = index + (SkipFirst ? 0 : 1) + StartNumber - 1;
        var total = count - (SkipFirst ? 1 : 0) + StartNumber - 1;
        return Slots.Select(slot => slot
            .Replace("{P}", number.ToString())
            .Replace("{N}", total.ToString())
            .Replace("{D}", DateText)
            .Replace("{F}", fileName)).ToArray();
    }
}

/// <summary>Những gì vẽ thêm lên một trang: chữ 6 ô và dải che. <see cref="ShowMask"/> viền đỏ dải che, chỉ dùng khi xem trước.</summary>
public sealed record PageOverlay(string[] Texts, double FontSize, MaskBand Top, MaskBand Bottom, bool ShowMask = false);
