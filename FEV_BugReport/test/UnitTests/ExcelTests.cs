using System.IO;
using System.Windows.Media.Imaging;
using ClosedXML.Excel;
using Fev.BugReport.Editing;
using Fev.BugReport.Models;
using Fev.BugReport.Services;
using Fev.BugReport.ViewModels;

internal static partial class Program
{
    private static readonly (string Name, Action Run)[] ExcelTests =
    [
        ("Excel: thông tin báo cáo, bảng từ hàng 10, liên kết và sheet từng mã", ExcelSheets),
        ("Excel: ảnh đã cắt và che, không đè nhau", ExcelPictures),
        ("Excel: chữ giống công thức, ký tự lạ, chữ quá dài", ExcelOddText),
        ("Excel: ảnh mất vùng che không được xuất", ExcelSkipsUnmasked),
        ("Excel: file đang mở thì báo, xuất lại được, không để file tạm", ExcelLocked),
        ("Excel: dừng giữa chừng không tạo file", ExcelCancelled),
        ("Excel: chỉ xuất báo cáo đang chọn, tên theo giờ lưu, bấm Huỷ thì thôi", ExcelChoice),
    ];

    private static string ExcelOut => Path.Combine(_root, "out");
    private static string ExcelPath => Directory.GetFiles(ExcelOut, "*.xlsx").Single();

    /// <summary>Lưu báo cáo lên thư mục dùng chung giả (nếu còn mục có nội dung), rồi xuất báo cáo đang chọn ở tab 3.</summary>
    private static ExportViewModel Export(MainViewModel model, bool run = true)
    {
        if (model.Bugs.Any(b => b.HasTitle))
        {
            if (model.Report.Title.Trim().Length == 0) model.Report.Title = "Báo cáo thử";
            if (model.Report.Department.Trim().Length == 0) model.Report.Department = "配";
            if (model.Report.Proposer.Trim().Length == 0) model.Report.Proposer = "Người thử";
            model.ShowListCommand.Execute(null);
            model.SaveCommand.Execute(null);
        }
        Directory.CreateDirectory(ExcelOut);
        model.AskExcelPath = name => Path.Combine(ExcelOut, name);
        var export = model.PrepareExport()!;
        if (run) export.ExportAsync().GetAwaiter().GetResult();
        return export;
    }

    private static void ExcelSheets()
    {
        var model = WithBugs("Tổng tiền sai 合計", "hai");
        model.Bugs[0].Severity = Severity.Critical;
        model.Bugs[0].Steps = "1. Mở\r\n2. Bấm";
        model.Bugs[1].Kind = ReportKind.Suggestion;
        model.Bugs[1].Steps = "Phải vào menu";
        var created = model.Bugs[0].CreatedAt;
        NewDraft(model);
        model.Report.Title = "Màn hình đơn hàng";
        model.Report.ToolName = "FEV Order";
        model.Report.ToolCode = "FO";
        model.Report.Department = "制分";
        model.Report.Proposer = "Nguyễn An";
        True(Export(model).IsDone, "phải xuất được");
        var row = model.SelectedSaved!;
        Equal(ExcelExport.FileNameFor(row.SavedAt), Path.GetFileName(ExcelPath));
        True(System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(ExcelPath), @"^FEVReport_\d{8}_\d{6}\.xlsx$"), ExcelPath);

        using var book = new XLWorkbook(ExcelPath);
        Equal("Báo cáo,BUG-001,SUG-001", string.Join(",", book.Worksheets.Select(s => s.Name)));
        var list = book.Worksheet(1);
        Equal("BÁO CÁO CẢI TIẾN VÀ LỖI", list.Cell(1, 1).GetString());
        Equal("Tiêu đề báo cáo=Màn hình đơn hàng|Tên công cụ=FEV Order|Mã công cụ=FO|Bộ phận=制分|Người đề xuất=Nguyễn An",
            string.Join("|", Enumerable.Range(2, 5).Select(r => $"{list.Cell(r, 1).GetString()}={list.Cell(r, 2).GetString()}")));
        Equal(("Ngày giờ gửi đề xuất", row.SavedAt.LocalDateTime.ToString("yyyyMMddHHmm")), (list.Cell(7, 1).GetString(), list.Cell(7, 2).GetDateTime().ToString("yyyyMMddHHmm")));
        Equal("Mã|Nội dung|Mức độ|Trạng thái|Thời gian Test", string.Join("|", Enumerable.Range(1, 5).Select(c => list.Cell(10, c).GetString())));
        Equal("BUG-001|Tổng tiền sai 合計|Nghiêm trọng|Mới", string.Join("|", Enumerable.Range(1, 4).Select(c => list.Cell(11, c).GetString())));
        Equal("SUG-001|hai", $"{list.Cell(12, 1).GetString()}|{list.Cell(12, 2).GetString()}");
        Equal(12, list.LastRowUsed()!.RowNumber());
        Equal(created.DateTime.ToString("yyyyMMddHHmm"), list.Cell(11, 5).GetDateTime().ToString("yyyyMMddHHmm"));
        Equal("'BUG-001'!A1", list.Cell(11, 1).GetHyperlink().InternalAddress);

        var detail = book.Worksheet("BUG-001");
        Equal("'Báo cáo'!A1", detail.Cell(2, 1).GetHyperlink().InternalAddress);
        Equal(("Loại", "Báo lỗi"), (detail.Cell(3, 1).GetString(), detail.Cell(3, 2).GetString()));
        Equal(("Bước tái hiện", "1. Mở\n2. Bấm"), (detail.Cell(6, 1).GetString(), detail.Cell(6, 2).GetString()));
        Equal("Môi trường", detail.Cell(9, 1).GetString());
        True(detail.Cell(9, 2).GetString().Contains($"Tên máy: {Environment.MachineName}"), detail.Cell(9, 2).GetString());
        Equal(1, detail.Pictures.Count);
        var suggestion = book.Worksheet("SUG-001");
        Equal(("Cải tiến", "Hiện nay", "Phải vào menu", "Đề xuất"), (suggestion.Cell(3, 2).GetString(), suggestion.Cell(6, 1).GetString(), suggestion.Cell(6, 2).GetString(), suggestion.Cell(8, 1).GetString()));
    }

    private static void ExcelPictures()
    {
        var model = WithBugs("một");
        Drag(model.ReportShots.Editor, Tool.Mask, 40, 30, 90, 60);
        CropTo(model.ReportShots.Editor, 30, 20, 130, 80);
        NewShotIn(model, model.Selected!);
        Export(model);
        using var book = new XLWorkbook(ExcelPath);
        var pictures = book.Worksheet("BUG-001").Pictures.OrderBy(p => p.Top).ToList();
        Equal(2, pictures.Count);
        True(pictures[1].Top >= pictures[0].Top + pictures[0].Height, "ảnh không được đè nhau");
        pictures[0].ImageStream.Position = 0;
        var frame = BitmapFrame.Create(pictures[0].ImageStream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Equal((100, 60), (frame.PixelWidth, frame.PixelHeight));
        var pixels = new byte[100 * 60 * 4];
        new FormatConvertedBitmap(frame, System.Windows.Media.PixelFormats.Bgra32, null, 0).CopyPixels(pixels, 400, 0);
        for (var y = 10; y < 40; y++)
            for (var x = 10; x < 60; x++)
                Equal((0x9B, 0x91, 0x8A), (pixels[y * 400 + x * 4], pixels[y * 400 + x * 4 + 1], pixels[y * 400 + x * 4 + 2]));
    }

    private static void ExcelOddText()
    {
        var model = WithBugs("=1+1");
        model.Selected!.Steps = "a\u0001b 😀";
        model.Selected.Actual = new string('x', 40000);
        model.Report.Title = "=SUM(A1)";
        Export(model);
        using var book = new XLWorkbook(ExcelPath);
        True(!book.Worksheet(1).Cell(11, 2).HasFormula && !book.Worksheet(1).Cell(2, 2).HasFormula, "không được thành công thức");
        Equal(("=1+1", "=SUM(A1)"), (book.Worksheet(1).Cell(11, 2).GetString(), book.Worksheet(1).Cell(2, 2).GetString()));
        Equal("ab 😀", book.Worksheet(2).Cell(6, 2).GetString());
        Equal(32767, book.Worksheet(2).Cell(7, 2).GetString().Length);
    }

    private static void ExcelSkipsUnmasked()
    {
        var model = WithBugs("một");
        File.WriteAllText(ShotStore.List(ImagesOf("BUG-001")).Single().EditPath, "{");
        True(Export(model).Status.Contains("Bỏ qua 1 ảnh"), "phải báo");
        using var book = new XLWorkbook(ExcelPath);
        Equal(0, book.Worksheet("BUG-001").Pictures.Count);
        True(book.Worksheet("BUG-001").Cell(10, 2).GetString().Contains("1 ảnh không được xuất"), "trong file cũng phải ghi");
    }

    private static void ExcelLocked()
    {
        var model = WithBugs("một");
        Export(model);
        var path = ExcelPath;
        var before = File.ReadAllBytes(path);
        ExportViewModel export;
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) export = Export(model);
        True(!export.IsDone && export.CanExport && export.Status.Contains("đang mở"), "phải báo file đang mở");
        True(before.SequenceEqual(File.ReadAllBytes(path)), "file cũ phải còn nguyên");
        export.ExportAsync().GetAwaiter().GetResult();
        True(export.IsDone, "đóng file rồi thì xuất được");
        Equal(path, ExcelPath);
        Equal(0, Directory.GetFiles(ExcelOut, "*.tmp").Length);
    }

    private static void ExcelCancelled()
    {
        var model = WithBugs("một");
        var export = Export(model, run: false);
        export.Cancel();
        export.ExportAsync().GetAwaiter().GetResult();
        True(!export.IsDone && Directory.GetFiles(ExcelOut).Length == 0, "đã dừng thì không có file");
    }

    private static void ExcelChoice()
    {
        var day = new DateTimeOffset(2026, 12, 20, 9, 5, 7, TimeSpan.FromHours(7));
        MakeSaved("R1", "Một", day, (ReportKind.Bug, Severity.Medium, BugStatus.New, "a"));
        MakeSaved("R2", "Hai", day.AddDays(1), (ReportKind.Bug, Severity.Medium, BugStatus.New, "b"), (ReportKind.Suggestion, Severity.Minor, BugStatus.Fixed, "c"));
        var model = Open();
        model.ShowSavedCommand.Execute(null);
        True(model.PrepareExport() is null && !model.HasSelectedSaved, "chưa chọn thì không xuất");
        model.SelectedSaved = model.SavedRows.Single(r => r.Id == "R1");
        string? asked = null;
        model.AskExcelPath = name => { asked = name; return null; };
        True(model.PrepareExport() is null, "bấm Huỷ ở hộp lưu thì thôi");
        Equal($"FEVReport_{day.LocalDateTime:yyyyMMdd_HHmmss}.xlsx", asked);
        model.SelectedSaved = model.SavedRows.Single(r => r.Id == "R2");
        Directory.CreateDirectory(ExcelOut);
        model.AskExcelPath = name => Path.Combine(ExcelOut, name);
        var export = model.PrepareExport()!;
        Equal(2, export.Items.Count);
        True(export.Note.Contains("\"Hai\" (2 mục)"), export.Note);
        export.ExportAsync().GetAwaiter().GetResult();
        using var book = new XLWorkbook(ExcelPath);
        Equal(("Báo cáo,BUG-001,SUG-001", "Hai"), (string.Join(",", book.Worksheets.Select(s => s.Name)), book.Worksheet(1).Cell(2, 2).GetString()));
    }
}