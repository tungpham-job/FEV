using System.IO;
using System.Text;
using System.Xml;
using ClosedXML.Excel;
using ClosedXML.Excel.Drawings;
using Fev.BugReport.Editing;
using Fev.BugReport.Models;

namespace Fev.BugReport.Services;

/// <summary>
/// Tạo file Excel cho một báo cáo đã lưu: sheet "Báo cáo" có thông tin chung ở các hàng đầu và bảng các mục từ hàng 10,
/// mỗi mục một sheet chi tiết (đặt tên theo mã) kèm ảnh đã cắt và đã che.
/// </summary>
public static class ExcelExport
{
    public const string ListSheet = "Báo cáo";

    /// <summary>Hàng tiêu đề của bảng các mục.</summary>
    public const int TableRow = 10;

    /// <summary>Tên file theo ngày giờ báo cáo được lưu lên thư mục dùng chung, để không trùng nhau.</summary>
    public static string FileNameFor(DateTimeOffset savedAt) => $"FEVReport_{savedAt:yyyyMMdd_HHmmss}.xlsx";

    private const int MaxCellText = 32767;
    private const int PictureLeft = 640;
    private const int PictureTop = 66;
    private const int MaxPictureWidth = 720;
    private const int MaxPictureHeight = 900;

    /// <summary>
    /// Ghi vào <paramref name="path"/> (hộp lưu đã hỏi ghi đè nếu có sẵn). Ghi ra file tạm cùng thư mục rồi mới thay,
    /// nên dừng giữa chừng hay lỗi không làm hỏng file cũ. Trả về số ảnh bị bỏ qua. Gọi trên luồng STA vì có vẽ ảnh bằng WPF.
    /// </summary>
    public static int Write(string path, SavedReport info, IReadOnlyList<BugItem> bugs, Func<BugItem, IReadOnlyList<Shot>> shotsOf,
        Action<int>? progress = null, CancellationToken cancel = default, ReportTracking? tracking = null)
    {
        // Báo ngay nếu file đang mở trong Excel, không để người dùng chờ xong mới biết
        if (File.Exists(path)) new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose();
        var folder = Path.GetDirectoryName(path)!;

        var skipped = 0;
        using var book = new XLWorkbook();
        AddList(book.AddWorksheet(ListSheet), info, bugs, tracking ?? new ReportTracking());
        for (var i = 0; i < bugs.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            skipped += AddDetail(book.AddWorksheet(bugs[i].Code), bugs[i], shotsOf(bugs[i]), cancel);
            progress?.Invoke(i + 1);
        }

        var temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                book.SaveAs(stream);
                stream.Flush(flushToDisk: true);
            }
            cancel.ThrowIfCancellationRequested();
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            try { File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
        return skipped;
    }

    private static void AddList(IXLWorksheet sheet, SavedReport info, IReadOnlyList<BugItem> bugs, ReportTracking tracking)
    {
        var heading = sheet.Cell(1, 1);
        heading.Value = "BÁO CÁO CẢI TIẾN VÀ LỖI";
        heading.Style.Font.Bold = true;
        heading.Style.Font.FontSize = 14;
        (string Label, XLCellValue Value)[] fields =
        [
            ("Tiêu đề báo cáo / Tên công cụ", Clean(info.Title)),
            ("Mã công cụ", Clean(info.ToolCode)),
            ("Bộ phận", Clean(info.Department)),
            ("Người đề xuất", Clean(info.Proposer)),
            ("Người phụ trách", Clean(tracking.Assignee.Length > 0 ? tracking.Assignee : ReportTracking.Unassigned)),
            ("Tiến độ", ReportTracking.TextOf(tracking.Status)),
            ("Ngày giờ gửi đề xuất", info.SavedAt.LocalDateTime),
        ];
        for (var i = 0; i < fields.Length; i++)
        {
            sheet.Cell(i + 2, 1).Value = fields[i].Label;
            sheet.Cell(i + 2, 2).Value = fields[i].Value;
        }
        sheet.Cell(fields.Length + 1, 2).Style.DateFormat.Format = "dd/mm/yyyy hh:mm";
        sheet.Cell(fields.Length + 1, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        var block = sheet.Range(2, 1, fields.Length + 1, 2);
        block.Style.Border.InsideBorder = block.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        block.Style.Border.InsideBorderColor = block.Style.Border.OutsideBorderColor = XLColor.FromHtml("#C3C8CF");
        block.Style.Alignment.WrapText = true;
        var names = sheet.Range(2, 1, fields.Length + 1, 1);
        names.Style.Font.Bold = true;
        names.Style.Fill.BackgroundColor = XLColor.FromHtml("#F3F4F6");

        string[] headers = ["Mã", "Nội dung", "Mức độ", "Trạng thái", "Thời gian Test"];
        double[] widths = [22, 70, 16, 14, 18];
        for (var i = 0; i < headers.Length; i++)
        {
            sheet.Cell(TableRow, i + 1).Value = headers[i];
            sheet.Column(i + 1).Width = widths[i];
        }
        for (var i = 0; i < bugs.Count; i++)
        {
            var (bug, row) = (bugs[i], TableRow + 1 + i);
            var id = sheet.Cell(row, 1);
            id.Value = bug.Code;
            id.SetHyperlink(new XLHyperlink($"'{bug.Code}'!A1"));
            sheet.Cell(row, 2).Value = Clean(bug.DisplayTitle);
            sheet.Cell(row, 3).Value = Labels.Of(bug.Severity);
            sheet.Cell(row, 4).Value = Labels.Of(bug.Status);
            sheet.Cell(row, 5).Value = bug.CreatedAt.DateTime;
            sheet.Cell(row, 5).Style.DateFormat.Format = "dd/mm/yyyy hh:mm";
        }

        var table = sheet.Range(TableRow, 1, TableRow + bugs.Count, headers.Length);
        table.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
        table.Style.Alignment.WrapText = true;
        table.Style.Border.InsideBorder = table.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        table.Style.Border.InsideBorderColor = table.Style.Border.OutsideBorderColor = XLColor.FromHtml("#C3C8CF");
        table.SetAutoFilter();
        var header = sheet.Range(TableRow, 1, TableRow, headers.Length);
        header.Style.Font.Bold = true;
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#1D6F42");
        sheet.SheetView.FreezeRows(TableRow);
        sheet.PageSetup.SetRowsToRepeatAtTop(TableRow, TableRow);
        FitToPage(sheet);
    }

    private static int AddDetail(IXLWorksheet sheet, BugItem bug, IReadOnlyList<Shot> shots, CancellationToken cancel)
    {
        sheet.Column(1).Width = 20;
        sheet.Column(2).Width = 60;
        sheet.Row(1).Height = 24;
        sheet.Row(2).Height = 18;
        var title = sheet.Cell(1, 1);
        title.Value = Clean($"{bug.Code} {bug.DisplayTitle}");
        title.Style.Font.Bold = true;
        title.Style.Font.FontSize = 14;
        var back = sheet.Cell(2, 1);
        back.Value = "Về báo cáo";
        back.SetHyperlink(new XLHyperlink($"'{ListSheet}'!A1"));

        var skipped = 0;
        var top = PictureTop;
        var names = new List<string>();
        var videos = new List<(string Text, string File)>();
        foreach (var shot in shots)
        {
            cancel.ThrowIfCancellationRequested();
            // Không đọc được phần sửa nghĩa là có thể thiếu vùng che, nên không đưa ảnh đó vào file
            if (shot.EditUnreadable || shot.LoadFull() is not { } full)
            {
                skipped++;
                continue;
            }
            var name = $"{shot.Kind} {names.Count + 1}" + (string.IsNullOrWhiteSpace(shot.Title) ? "" : $": {shot.Title}");
            if (shot.IsVideo)
            {
                name += $" ({shot.VideoLength}, ảnh bên phải là khung hình đầu)";
                videos.Add(($"Mở video {names.Count + 1}", shot.VideoPath));
            }
            names.Add(name);
            var flat = ShotPainter.Flatten(full, shot.State);
            var scale = Math.Min(1, Math.Min((double)MaxPictureWidth / flat.PixelWidth, (double)MaxPictureHeight / flat.PixelHeight));
            var width = Math.Max(1, (int)Math.Round(flat.PixelWidth * scale));
            var height = Math.Max(1, (int)Math.Round(flat.PixelHeight * scale));
            // Vị trí tuyệt đối, để chiều cao dòng chữ thay đổi không làm các ảnh đè lên nhau
            sheet.AddPicture(new MemoryStream(ReportCopy.ToPng(flat)), XLPictureFormat.Png, $"Anh {names.Count}")
                .WithPlacement(XLPicturePlacement.FreeFloating)
                .WithSize(width, height)
                .MoveTo(PictureLeft, top);
            top += height + 16;
        }
        if (skipped > 0) names.Add($"{skipped} ảnh không được xuất vì không đọc được ảnh hoặc vùng che");
        if (names.Count == 0) names.Add("Không có ảnh hoặc video");

        var suggestion = bug.Kind == ReportKind.Suggestion;
        (string Label, string Text)[] rows =
        [
            ("Loại", Labels.Of(bug.Kind)),
            ("Mức độ", Labels.Of(bug.Severity)),
            ("Trạng thái", Labels.Of(bug.Status)),
            (suggestion ? "Hiện nay" : "Bước tái hiện", bug.Steps),
            (suggestion ? "Vấn đề gặp phải" : "Kết quả thực tế", bug.Actual),
            (suggestion ? "Đề xuất" : "Kết quả mong đợi", bug.Expected),
            ("Môi trường", ReportCopy.EnvironmentOf(bug)),
            ("Ảnh và video", string.Join("\n", names)),
        ];
        for (var i = 0; i < rows.Length; i++)
        {
            sheet.Cell(i + 3, 1).Value = rows[i].Label;
            sheet.Cell(i + 3, 2).Value = Clean(rows[i].Text);
        }
        var last = rows.Length + 2;
        foreach (var (text, file) in videos)
        {
            last++;
            sheet.Cell(last, 1).Value = "File video";
            var link = sheet.Cell(last, 2);
            link.Value = $"{text}: {file}";
            // Video nằm trên thư mục dùng chung, file Excel lưu ở đâu cũng mở được
            link.SetHyperlink(new XLHyperlink(new Uri(file)));
        }
        var body = sheet.Range(3, 1, last, 2);
        body.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
        body.Style.Alignment.WrapText = true;
        body.Style.Border.InsideBorder = body.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        body.Style.Border.InsideBorderColor = body.Style.Border.OutsideBorderColor = XLColor.FromHtml("#C3C8CF");
        var labels = sheet.Range(3, 1, last, 1);
        labels.Style.Font.Bold = true;
        labels.Style.Fill.BackgroundColor = XLColor.FromHtml("#F3F4F6");
        FitToPage(sheet);
        return skipped;
    }

    private static void FitToPage(IXLWorksheet sheet)
    {
        sheet.PageSetup.PaperSize = XLPaperSize.A4Paper;
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.FitToPages(1, 0);
    }

    /// <summary>Bỏ ký tự điều khiển mà file Excel không chứa được và cắt theo giới hạn một ô.</summary>
    private static string Clean(string text)
    {
        var result = new StringBuilder(text.Length);
        var source = text.ReplaceLineEndings("\n").TrimEnd();
        for (var i = 0; i < source.Length; i++)
        {
            if (XmlConvert.IsXmlChar(source[i])) result.Append(source[i]);
            else if (i + 1 < source.Length && XmlConvert.IsXmlSurrogatePair(source[i + 1], source[i])) result.Append(source[i]).Append(source[++i]);
        }
        if (result.Length <= MaxCellText) return result.ToString();
        const string cut = "... (đã cắt bớt)";
        var keep = MaxCellText - cut.Length;
        if (char.IsHighSurrogate(result[keep - 1])) keep--;
        return result.ToString(0, keep) + cut;
    }
}