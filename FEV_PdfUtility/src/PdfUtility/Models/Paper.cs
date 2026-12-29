using System.Windows;

namespace Fev.PdfUtility.Models;

/// <summary>Khổ giấy chuẩn dùng để in.</summary>
public enum Paper { A4Portrait, A4Landscape, A3Portrait, A3Landscape }

public static class Papers
{
    /// <summary>Số point (1/72 inch) trong 1 mm. Mọi kích thước trang trong ứng dụng tính bằng point, như trong PDF.</summary>
    public const double Mm = 72 / 25.4;

    public static readonly Paper[] All = [Paper.A4Portrait, Paper.A4Landscape, Paper.A3Portrait, Paper.A3Landscape];

    public static Size SizeOf(Paper paper) => paper switch
    {
        Paper.A4Portrait => new Size(210 * Mm, 297 * Mm),
        Paper.A4Landscape => new Size(297 * Mm, 210 * Mm),
        Paper.A3Portrait => new Size(297 * Mm, 420 * Mm),
        _ => new Size(420 * Mm, 297 * Mm),
    };

    public static string Name(Paper paper) => paper switch
    {
        Paper.A4Portrait => "A4 dọc",
        Paper.A4Landscape => "A4 ngang",
        Paper.A3Portrait => "A3 dọc",
        _ => "A3 ngang",
    };

    /// <summary>
    /// Khổ giấy của trang tính trước khi xoay, nên trang xoay 90° / 270° thì khổ đang thấy là hướng kia (A4 dọc ↔ A4 ngang).
    /// Đổi khổ trước khi xoay → khổ đang thấy và ngược lại đều dùng hàm này.
    /// </summary>
    public static Paper Turned(Paper paper, int rotation) => rotation % 180 == 0 ? paper : paper switch
    {
        Paper.A4Portrait => Paper.A4Landscape,
        Paper.A4Landscape => Paper.A4Portrait,
        Paper.A3Portrait => Paper.A3Landscape,
        _ => Paper.A3Portrait,
    };

    /// <summary>Khổ A4 hoặc A3 cùng hướng với kích thước đã cho (rộng hơn cao là ngang).</summary>
    public static Paper Pick(bool a3, Size like) =>
        like.Width > like.Height ? (a3 ? Paper.A3Landscape : Paper.A4Landscape) : (a3 ? Paper.A3Portrait : Paper.A4Portrait);

    /// <summary>Khổ chuẩn trùng với kích thước (sai số 2%), hoặc null.</summary>
    public static Paper? Match(Size size)
    {
        foreach (var paper in All)
        {
            var s = SizeOf(paper);
            if (Math.Abs(s.Width - size.Width) <= s.Width * 0.02 && Math.Abs(s.Height - size.Height) <= s.Height * 0.02) return paper;
        }
        return null;
    }

    /// <summary>Tên khổ để hiện: "A4 dọc", hoặc "182×257 mm" khi không phải khổ chuẩn.</summary>
    public static string Describe(Size size) =>
        Match(size) is { } paper ? Name(paper) : $"{Math.Round(size.Width / Mm)}×{Math.Round(size.Height / Mm)} mm";

    /// <summary>Cạnh dài (mm) của các khổ A0–A5.</summary>
    private static readonly (string Name, double Long)[] Series = [("A0", 1189), ("A1", 841), ("A2", 594), ("A3", 420), ("A4", 297), ("A5", 210)];

    /// <summary>
    /// Khổ A gần nhất kèm hướng, để hiện ngắn gọn dưới trang: "A4 ngang".
    /// Không đúng khổ chuẩn (vd slide 16:9 339×190 mm) thì thêm "≈": "≈A4 ngang".
    /// </summary>
    public static string ShortName(Size size)
    {
        var longSide = Math.Max(size.Width, size.Height) / Mm;
        var shortSide = Math.Min(size.Width, size.Height) / Mm;
        var nearest = Series.MinBy(s => Math.Abs(s.Long - longSide));
        var exact = Math.Abs(nearest.Long - longSide) <= nearest.Long * 0.02
                    && Math.Abs(nearest.Long / Math.Sqrt(2) - shortSide) <= nearest.Long / Math.Sqrt(2) * 0.02;
        var orientation = Math.Abs(size.Width - size.Height) < 1 ? "vuông" : size.Width > size.Height ? "ngang" : "dọc";
        return $"{(exact ? "" : "≈")}{nearest.Name} {orientation}";
    }
}
