using System.IO;
using Fev.BugReport.Editing;
using Fev.BugReport.Models;
using Fev.BugReport.Services;
using Fev.BugReport.ViewModels;

internal static partial class Program
{
    private static readonly (string Name, Action Run)[] SaveTests =
    [
        ("Lưu báo cáo: chép lên thư mục dùng chung, ghi nhật ký, xoá trên máy, nháp ở lại", SaveUploads),
        ("Báo cáo tải về lưu lại: Lưu đè giữ mã, Lưu mới thêm báo cáo, Huỷ không làm gì", SaveOverwrite),
        ("Không vào được thư mục dùng chung thì báo cáo còn nguyên trên máy", SaveUnavailable),
        ("Danh sách đã lưu: đủ cột, Ưu tiên cộng điểm, lọc, tìm, bỏ thư mục tạm và báo cáo hỏng", SavedList),
        ("Sửa báo cáo: tải về, lưu lại được hỏi Lưu đè; đang có báo cáo dở thì không mở", SavedDownload),
        ("Xoá báo cáo đã lưu: hỏi lại, chuyển vào Delete, ghi nhật ký, hoàn tác được", SavedDelete),
        ("Tải về trùng mã với mục đã xoá trên máy thì đặt mã mới", SavedDownloadIdClash),
        ("Xem báo cáo đã lưu: đủ thông tin, mục, ảnh; không tải về, không đổi gì; Làm mới; nút Sửa, Xoá trên dòng", SavedView),
        ("Nhật ký Lưu sửa: cột Chi tiết ghi tiêu đề đổi, mục thêm, bớt, sửa, đổi thứ tự; không sửa gì thì ghi Không đổi nội dung", LogEditDetail),
        ("Nhật ký: Lưu thành báo cáo mới, Xoá, Hoàn tác xoá (cả khi lỗi) có Chi tiết", LogOtherDetail),
        ("Cửa sổ Nhật ký: gộp mọi máy, đọc file bản cũ 8 cột, lọc thao tác, máy, dòng lỗi, tìm; chỉ đọc", LogWindowModel),
        ("Nhật ký: Mở thư mục lưu báo cáo tìm đúng chỗ báo cáo đang nằm (Reports, Delete), không có thì nút mờ", LogReportFolder),
        ("Người phụ trách, Trạng thái chung: hộp Phân công ghi status.json và một dòng nhật ký; ô Người phụ trách ở Báo cáo đang sửa; lọc; lỗi thì trả lại", SavedTracking),
    ];

    private static void SavedTracking()
    {
        var day = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.FromHours(7));
        MakeSaved("R1", "Đơn hàng", day, (ReportKind.Bug, Severity.Medium, BugStatus.New, "a"));
        MakeSaved("R2", "Tìm kiếm", day.AddDays(1), (ReportKind.Suggestion, Severity.Minor, BugStatus.New, "b"));
        var model = Open();
        model.ShowSavedCommand.Execute(null);
        SavedReportRow Row(MainViewModel m, string id) => m.SavedRows.Single(r => r.Id == id);
        var r1 = Row(model, "R1");
        Equal(("(chưa phân công)", "Chưa xử lý"), (r1.AssigneeText, r1.StatusText));
        True(model.AssigneeChoices.SequenceEqual(["(chưa phân công)", "Trần Bình"]), string.Join(",", model.AssigneeChoices));

        // Hộp Phân công: Huỷ hoặc không đổi gì thì không ghi gì
        var logCount = ReadLog().Count;
        model.AskAssign = _ => null;
        model.AssignSavedAsync(r1).GetAwaiter().GetResult();
        model.AskAssign = _ => ("(chưa phân công)", OverallStatus.NotStarted);
        model.AssignSavedAsync(r1).GetAwaiter().GetResult();
        True(ReadLog().Count == logCount && !File.Exists(Path.Combine(SharedRoot, "Reports", "R1", "status.json")), "Huỷ, không đổi: không ghi");

        // Xác nhận: một dòng nhật ký Phân công, chỉ ghi phần đã đổi
        model.AskAssign = _ => (" Phạm Dũng ", OverallStatus.InProgress);
        model.AssignSavedAsync(r1).GetAwaiter().GetResult();
        Equal(("Phạm Dũng", "Đang xử lý"), (r1.AssigneeText, r1.StatusText));
        Equal("Đã phân công \"Đơn hàng\": Phạm Dũng, Đang xử lý", model.Notice);
        var saved = JsonFile.Read<ReportTracking>(Path.Combine(SharedRoot, "Reports", "R1", "status.json"));
        True(saved.Assignee == "Phạm Dũng" && saved.Status == OverallStatus.InProgress && saved.ChangedBy == Environment.MachineName, $"{saved}");
        var log = ReadLog();
        Equal(logCount + 1, log.Count);
        Equal(("Phân công", "Người phụ trách: (chưa phân công) → Phạm Dũng; Tiến độ: Chưa xử lý → Đang xử lý"), (log[^1].Action, log[^1].Detail));
        model.AskAssign = _ => ("Phạm Dũng", OverallStatus.Waiting);
        model.AssignSavedAsync(r1).GetAwaiter().GetResult();
        Equal("Tiến độ: Đang xử lý → Chờ xác nhận", ReadLog()[^1].Detail);
        model.AskAssign = _ => ("Phạm Dũng", OverallStatus.InProgress);
        model.AssignSavedAsync(r1).GetAwaiter().GetResult();
        True(model.AssigneeFilters.SequenceEqual(["Mọi người phụ trách", "(chưa phân công)", "Phạm Dũng"]), string.Join(",", model.AssigneeFilters));
        True(model.AssigneeChoices.Contains("Phạm Dũng") && model.AssigneeChoices.Contains("Trần Bình"), "gợi ý gồm người đã phân công và người đề xuất");

        // Lọc
        model.StatusFilter = "Đang xử lý";
        Equal("R1", string.Join(",", model.SavedView.Cast<SavedReportRow>().Select(r => r.Id)));
        model.StatusFilter = MainViewModel.AllStatuses;
        model.AssigneeFilter = "(chưa phân công)";
        Equal("R2", string.Join(",", model.SavedView.Cast<SavedReportRow>().Select(r => r.Id)));
        model.AssigneeFilter = MainViewModel.AllAssignees;
        model.SavedSearch = "phạm dũng";
        Equal("R1", string.Join(",", model.SavedView.Cast<SavedReportRow>().Select(r => r.Id)));
        model.SavedSearch = "";

        // Máy khác đọc lại thấy giá trị mới; Lưu đè giữ nguyên, Lưu thành báo cáo mới thì mặc định
        var other = Open();
        other.ShowSavedCommand.Execute(null);
        Equal(("Phạm Dũng", OverallStatus.InProgress), (Row(other, "R1").Assignee, Row(other, "R1").Status));
        // Sửa: ô Người phụ trách điền sẵn; Lưu đè không đổi ô thì giữ nguyên cả hai
        other.EditSavedAsync(Row(other, "R1")).GetAwaiter().GetResult();
        Equal("Phạm Dũng", other.Report.Assignee);
        other.Bugs[0].Title = "a sửa";
        other.AskOverwrite = _ => SaveChoice.Overwrite;
        other.SaveCommand.Execute(null);
        Equal(("Phạm Dũng", OverallStatus.InProgress), (Row(other, "R1").Assignee, Row(other, "R1").Status));
        True(!ReadLog()[^1].Detail.Contains("Người phụ trách"), ReadLog()[^1].Detail);
        // Lưu đè đổi ô: Người phụ trách theo ô, Trạng thái giữ nguyên, nhật ký ghi đã đổi
        other.EditSavedAsync(Row(other, "R1")).GetAwaiter().GetResult();
        other.Report.Assignee = "Lê Hoa";
        other.SaveCommand.Execute(null);
        Equal(("Lê Hoa", OverallStatus.InProgress), (Row(other, "R1").Assignee, Row(other, "R1").Status));
        True(ReadLog()[^1].Detail.Contains("Người phụ trách: \"Phạm Dũng\" → \"Lê Hoa\""), ReadLog()[^1].Detail);
        // Lưu thành báo cáo mới: Người phụ trách theo ô, Trạng thái về Chưa xử lý
        other.EditSavedAsync(Row(other, "R1")).GetAwaiter().GetResult();
        other.AskOverwrite = _ => SaveChoice.New;
        other.SaveCommand.Execute(null);
        var copy = other.SavedRows.Single(r => r.Id != "R1" && r.Id != "R2");
        Equal(("Lê Hoa", OverallStatus.NotStarted), (copy.Assignee, copy.Status));
        Equal("", other.Report.Assignee);
        True(other.AssigneeNames.Contains("Lê Hoa") && !other.AssigneeNames.Contains("(chưa phân công)"), string.Join(",", other.AssigneeNames));

        // Báo cáo mới nhập Người phụ trách
        var fresh = ReadyReport();
        fresh.Report.Title = "Mới"; fresh.Report.Assignee = "Trần Bình";

        fresh.SaveCommand.Execute(null);
        fresh.ShowSavedCommand.Execute(null);
        var made = fresh.SavedRows.Single(r => r.Title == "Mới");
        Equal(("Trần Bình", OverallStatus.NotStarted), (made.Assignee, made.Status));

        // Bỏ phân công
        r1 = Row(model, "R1");
        model.AskAssign = _ => ("(chưa phân công)", OverallStatus.InProgress);
        model.AssignSavedAsync(r1).GetAwaiter().GetResult();
        Equal("", JsonFile.Read<ReportTracking>(Path.Combine(SharedRoot, "Reports", "R1", "status.json")).Assignee);

        // Báo cáo vừa bị máy khác xoá: báo lỗi, trả lại giá trị cũ
        var r2 = Row(model, "R2");
        Directory.Move(Path.Combine(SharedRoot, "Reports", "R2"), Path.Combine(_root, "R2-khac"));
        model.AskAssign = _ => ("", OverallStatus.Done);
        model.AssignSavedAsync(r2).GetAwaiter().GetResult();
        True(r2.Status == OverallStatus.NotStarted && model.Notice.StartsWith("Không lưu được thay đổi"), model.Notice);
        Equal(6, LogActions.All.Length);
    }

    private static void LogReportFolder()
    {
        var day = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.FromHours(7));
        MakeSaved("R1", "Còn", day, (ReportKind.Bug, Severity.Medium, BugStatus.New, "a"));
        MakeSaved("R2", "Đã xoá", day, (ReportKind.Bug, Severity.Medium, BugStatus.New, "b"));
        var model = Open();
        model.ShowSavedCommand.Execute(null);
        model.AskDeleteSaved = _ => true;
        model.SelectedSaved = model.SavedRows.Single(r => r.Id == "R2");
        model.DeleteSavedCommand.Execute(null);
        var shared = new SharedReports(SharedRoot);
        shared.Log(day, "MAY", "u", LogActions.SaveNew, "R1", "Còn", 1, "Thành công", "BUG 1");
        shared.Log(day, "MAY", "u", LogActions.SaveNew, "R2", "Đã xoá", 1, "Thành công", "BUG 1");
        shared.Log(day, "MAY", "u", LogActions.SaveNew, "(chưa cấp mã)", "Lỗi", 1, "Lỗi: mất mạng", "BUG 1");
        shared.Log(day, "MAY", "u", LogActions.SaveNew, "R9", "Mất", 1, "Thành công", "BUG 1");
        shared.Log(day, "MAY", "u", LogActions.Delete, "..", "Lạ", 1, "Thành công", "Chuyển vào Delete\\..");

        var log = model.ViewLog();
        LogEntry Row(string id, string action) => log.Entries.First(e => e.ReportId == id && e.Action == action);
        True(!log.HasReportFolder && log.FolderNote == "", "chưa chọn dòng: nút mờ");
        log.SelectedEntry = Row("R1", LogActions.SaveNew);
        True(log.HasReportFolder && log.ReportFolder == Path.Combine(SharedRoot, "Reports", "R1") && log.FolderNote == "", log.FolderNote);
        // Dòng Xoá: đúng thư mục ghi ở Chi tiết
        log.SelectedEntry = Row("R2", LogActions.Delete);
        True(log.ReportFolder == Path.Combine(SharedRoot, "Delete", "R2") && log.FolderNote == "Báo cáo này đã xoá", log.FolderNote);
        // Dòng Lưu mới của báo cáo đã xoá: chỗ đang nằm bây giờ
        log.SelectedEntry = Row("R2", LogActions.SaveNew);
        Equal(Path.Combine(SharedRoot, "Delete", "R2"), log.ReportFolder);
        // Không có mã, không còn thư mục, mã lạ: nút mờ
        foreach (var (id, action) in new[] { ("(chưa cấp mã)", LogActions.SaveNew), ("R9", LogActions.SaveNew), ("..", LogActions.Delete) })
        {
            log.SelectedEntry = Row(id, action);
            True(!log.HasReportFolder && log.FolderNote == "Không còn báo cáo này", $"{id}: {log.FolderNote}");
        }
        // Hoàn tác xoá: báo cáo về lại Reports, nút mở tới đó
        model.UndoRemoveCommand.Execute(null);
        log.SelectedEntry = null;
        log.SelectedEntry = Row("R2", LogActions.SaveNew);
        Equal(Path.Combine(SharedRoot, "Reports", "R2"), log.ReportFolder);

        // Bấm nút: mở Explorer chọn sẵn thư mục; thư mục vừa bị chuyển đi thì báo, không mở
        string? revealed = null;
        model.RevealFolder = f => revealed = f;
        model.RevealReportFolder(log.ReportFolder!);
        Equal(Path.Combine(SharedRoot, "Reports", "R2"), revealed);
        revealed = null;
        model.RevealReportFolder(Path.Combine(SharedRoot, "Reports", "R9"));
        True(revealed is null && model.Notice.StartsWith("Không còn thư mục"), model.Notice);
    }

    private static List<LogEntry> ReadLog() => new SharedReports(SharedRoot).ReadLog(out _);

    private static void LogEditDetail()
    {
        var day = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.FromHours(7));
        MakeSaved("R1", "Lỗi xuất CSV", day, (ReportKind.Bug, Severity.Medium, BugStatus.New, "Mất dấu"),
            (ReportKind.Suggestion, Severity.Minor, BugStatus.New, "Thêm nút"), (ReportKind.Bug, Severity.Minor, BugStatus.New, "Chữ nhỏ"));
        var model = Open();
        model.AskOverwrite = _ => SaveChoice.Overwrite;
        void Download()
        {
            model.ShowSavedCommand.Execute(null);
            model.SelectedSaved = model.SavedRows.Single();
            model.DownloadCommand.Execute(null);
        }

        // Mở để sửa rồi lưu ngay (có ảnh): không đổi gì
        Download();
        True(model.Report.Source is { Items.Count: 3 }, "tải về thì chụp lại báo cáo");
        Equal("BUG-001,SUG-001,BUG-002", string.Join(",", model.Report.Source!.Items.Select(i => i.Code)));
        True(Open().Report.Source is { Items.Count: 3 }, "mở lại tool vẫn còn ảnh chụp");
        model.SaveCommand.Execute(null);
        Equal(("Lưu sửa", "Không đổi nội dung"), (ReadLog().Last().Action, ReadLog().Last().Detail));

        // Đổi tiêu đề, công cụ; sửa nội dung BUG-001; bớt SUG-001; thêm một mục; BUG-002 giữ nguyên
        Download();
        model.Report.Title = "Lỗi xuất CSV (2)";
        model.Report.ToolCode = "FK";
        model.Bugs[0].Title = "Mất dấu chấm";
        model.Selected = model.Bugs[1];
        model.RemoveCommand.Execute(null);
        NewDraft(model);
        model.Selected!.Title = "Mục mới";
        model.ShowListCommand.Execute(null);
        var added = model.Bugs.Single(b => b.Title == "Mục mới").Code;
        var edited = model.Bugs.Single(b => b.Title == "Mất dấu chấm").Code;
        model.SaveCommand.Execute(null);
        var line = ReadLog().Last();
        Equal(("Lưu sửa", "R1", "Lỗi xuất CSV (2)", 3), (line.Action, line.ReportId, line.Title, line.Count));
        Equal($"Tiêu đề: \"Lỗi xuất CSV\" → \"Lỗi xuất CSV (2)\"; Mã công cụ: \"FO\" → \"FK\"; thêm 1 mục ({added}); bớt 1 mục (SUG-001); sửa 1 mục ({edited})", line.Detail);

        // Sửa ảnh (vẽ thêm vùng che) cũng là sửa mục; kéo đổi thứ tự thì ghi đổi thứ tự
        Download();
        var first = model.Bugs.First(b => b.Title == "Mất dấu chấm");
        model.Selected = first;
        model.ShowListCommand.Execute(null);
        Drag(model.ReportShots.Editor, Tool.Mask, 10, 10, 40, 40);
        model.Flush();
        model.Selected = null;
        model.MoveBug(model.Bugs.Single(b => b.Title == "Chữ nhỏ"), 0);
        model.SaveCommand.Execute(null);
        line = ReadLog().Last();
        True(line.Detail.StartsWith("sửa 1 mục (") && line.Detail.EndsWith("; đổi thứ tự mục"), line.Detail);
        True(!line.Detail.Contains("thêm") && !line.Detail.Contains("bớt"), line.Detail);
    }

    private static void LogOtherDetail()
    {
        var day = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.FromHours(7));
        MakeSaved("R1", "Lỗi xuất CSV", day, (ReportKind.Bug, Severity.Medium, BugStatus.New, "a"), (ReportKind.Suggestion, Severity.Minor, BugStatus.New, "b"));
        var model = Open();
        model.ShowSavedCommand.Execute(null);
        model.SelectedSaved = model.SavedRows.Single();
        model.DownloadCommand.Execute(null);
        model.AskOverwrite = _ => SaveChoice.New;
        model.SaveCommand.Execute(null);
        var line = ReadLog().Last();
        True(line.Action == "Lưu mới" && line.ReportId != "R1" && line.Detail == "Sửa từ báo cáo R1", $"{line.Action} {line.ReportId} {line.Detail}");

        model.ShowSavedCommand.Execute(null);
        model.SelectedSaved = model.SavedRows.Single(r => r.Id == "R1");
        model.AskDeleteSaved = _ => true;
        model.DeleteSavedCommand.Execute(null);
        Equal(("Xoá", "R1", "Chuyển vào Delete\\R1"), (ReadLog().Last().Action, ReadLog().Last().ReportId, ReadLog().Last().Detail));
        model.UndoRemoveCommand.Execute(null);
        Equal(("Hoàn tác xoá", "Thành công", "Chuyển về lại Reports"), (ReadLog().Last().Action, ReadLog().Last().Result, ReadLog().Last().Detail));

        // Hoàn tác không được (đã có báo cáo cùng mã) cũng ghi
        model.SelectedSaved = model.SavedRows.Single(r => r.Id == "R1");
        model.DeleteSavedCommand.Execute(null);
        Directory.CreateDirectory(Path.Combine(SharedRoot, "Reports", "R1"));
        model.UndoRemoveCommand.Execute(null);
        line = ReadLog().Last();
        True(line is { Action: "Hoàn tác xoá", IsError: true, Detail: "Delete\\R1" }, $"{line.Action} {line.Result} {line.Detail}");
    }

    private static void LogWindowModel()
    {
        var empty = new LogViewModel(SharedRoot);
        Directory.CreateDirectory(SharedRoot);
        empty.Reload();
        True(!empty.HasFolder && empty.Entries.Count == 0 && empty.Note == "Chưa có nhật ký nào", empty.Note);

        var shared = new SharedReports(SharedRoot);
        Directory.CreateDirectory(shared.LogFolder);
        // File của bản cũ: tiêu đề 8 cột, dòng cũ 8 cột, rồi bản mới ghi tiếp dòng 9 cột
        File.WriteAllText(Path.Combine(shared.LogFolder, "MAY-CU.csv"),
            "Thời gian,Máy,Người dùng,Thao tác,Mã báo cáo,Tiêu đề,Số mục,Kết quả\r\n2026-12-01 08:00:00,MAY-CU,an,Tải về,R0,Cũ,1,Thành công\r\nhỏng\r\n",
            new System.Text.UTF8Encoding(true));
        var at = new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.FromHours(7));
        True(shared.Log(at, "MAY-CU", "an", "Xoá", "R0", "Cũ", 1, "Thành công", "Chuyển vào Delete\\R0"), "ghi tiếp file cũ");
        shared.Log(at.AddHours(1), "MAY-MOI", "binh", "Lưu sửa", "R5", "Có, dấu \"phẩy\"", 2, "Thành công", "Tiêu đề: \"a\" → \"b\"; thêm 1 mục (BUG-002)");
        shared.Log(at.AddHours(2), "MAY-MOI", "binh", "Lưu mới", "(chưa cấp mã)", "Mất mạng", 1, "Lỗi: Không vào được\r\nthư mục", "BUG 1");

        string Snapshot() => string.Join("|", Directory.GetFiles(SharedRoot, "*", SearchOption.AllDirectories).Order()
            .Select(f => $"{f}:{new FileInfo(f).Length}:{File.GetLastWriteTimeUtc(f).Ticks}")
            .Concat(Directory.GetDirectories(SharedRoot, "*", SearchOption.AllDirectories).Select(d => $"{d}:{Directory.GetLastWriteTimeUtc(d).Ticks}")));
        System.Threading.Thread.Sleep(50);
        var before = Snapshot();
        var model = new LogViewModel(SharedRoot);
        Equal(before, Snapshot());
        True(model.HasFolder && model.Note.StartsWith("Cập nhật lúc"), model.Note);
        Equal("Lưu mới,Lưu sửa,Xoá,Tải về", string.Join(",", model.View.Select(e => e.Action)));
        Equal("4 dòng · 2 máy", model.Summary);
        var edit = model.Entries.Single(e => e.Action == "Lưu sửa");
        Equal(("Có, dấu \"phẩy\"", "Tiêu đề: \"a\" → \"b\"; thêm 1 mục (BUG-002)"), (edit.Title, edit.Detail));
        Equal(("", "Lỗi: Không vào được\r\nthư mục"), (model.Entries.Single(e => e.Action == "Tải về").Detail, model.Entries.Single(e => e.IsError).Result));
        True(model.Actions.Take(1 + LogActions.All.Length).SequenceEqual([LogViewModel.AllActions, .. LogActions.All]) && model.Actions.Contains("Tải về"), string.Join(",", model.Actions));
        Equal($"{LogViewModel.AllMachines},MAY-CU,MAY-MOI", string.Join(",", model.Machines));

        model.ActionFilter = "Xoá";
        Equal("1 dòng · 1 máy", model.Summary);
        model.ActionFilter = LogViewModel.AllActions;
        model.MachineFilter = "MAY-MOI";
        Equal(2, model.View.Count);
        model.OnlyErrors = true;
        Equal("Mất mạng", model.View.Single().Title);
        model.OnlyErrors = false;
        model.MachineFilter = LogViewModel.AllMachines;
        model.Search = "bug-002";
        Equal("R5", model.View.Single().ReportId);
        model.Search = "không có";
        True(model.IsEmpty && model.Summary == "0 dòng · 0 máy", model.Summary);
        model.Search = "";

        // Máy khác vừa ghi: Làm mới thì thấy, bộ lọc giữ nguyên
        model.MachineFilter = "MAY-CU";
        shared.Log(at.AddHours(3), "MAY-CU", "an", "Mở để sửa", "R0", "Cũ", 1, "Thành công");
        model.Reload();
        Equal(("MAY-CU", 3), (model.MachineFilter, model.View.Count));

        // Chia trang: 50 dòng một trang; lọc, tìm, sắp xếp tính trên toàn bộ
        for (var i = 1; i <= 117; i++) shared.Log(at.AddDays(1).AddMinutes(i), "MAY-NHIEU", "an", "Lưu mới", $"N{i:000}", $"Bài {i:000}", i, "Thành công");
        model.MachineFilter = LogViewModel.AllMachines;
        model.Reload();
        Equal((50, "Trang 1/3 · dòng 1–50", "122 dòng · 3 máy"), (model.View.Count, model.PageText, model.Summary));
        Equal(("N117", false, true), (model.View[0].ReportId, model.CanPrevious, model.CanNext));
        model.Next();
        model.Next();
        Equal((22, "Trang 3/3 · dòng 101–122", true, false), (model.View.Count, model.PageText, model.CanPrevious, model.CanNext));
        model.Next();
        Equal(3, model.Page);
        model.Previous();
        Equal(2, model.Page);
        model.Search = "Bài 003";
        Equal((1, "Trang 1/1 · dòng 1–1", "1 dòng · 1 máy"), (model.Page, model.PageText, model.Summary));
        model.Search = "";
        model.Next();
        model.Sort(nameof(LogEntry.Count), System.ComponentModel.ListSortDirection.Ascending);
        Equal(1, model.Page);
        True(model.View.Select(e => e.Count).SequenceEqual(model.Entries.Select(e => e.Count).Order().Take(50)), "sắp xếp trên toàn bộ");
        model.Next();
        model.Reload();
        Equal(1, model.Page);
    }

    private static void SavedView()
    {
        var day = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.FromHours(7));
        MakeSaved("R1", "Lỗi xuất CSV", day, (ReportKind.Bug, Severity.Critical, BugStatus.New, "Mất dấu"), (ReportKind.Suggestion, Severity.Minor, BugStatus.New, "Thêm nút"));
        MakeSaved("R2", "Góp ý", day.AddDays(1), (ReportKind.Suggestion, Severity.Minor, BugStatus.New, "b"));
        var model = Open();
        model.ShowSavedCommand.Execute(null);
        // Cả file lẫn thư mục: tạo rồi xoá file tạm (thử quyền ghi) cũng làm đổi giờ sửa của thư mục
        string Snapshot() => string.Join("|", Directory.GetFiles(SharedRoot, "*", SearchOption.AllDirectories).Order()
            .Select(f => $"{Path.GetRelativePath(SharedRoot, f)}:{new FileInfo(f).Length}:{File.GetLastWriteTimeUtc(f).Ticks}")
            .Concat(Directory.GetDirectories(SharedRoot, "*", SearchOption.AllDirectories).Order().Select(d => $"{Path.GetRelativePath(SharedRoot, d)}:{Directory.GetLastWriteTimeUtc(d).Ticks}")));
        System.Threading.Thread.Sleep(50);
        model.RefreshSavedCommand.Execute(null);
        var before = Snapshot();
        model.RefreshSavedCommand.Execute(null);
        Equal(before, Snapshot());

        var row = model.SavedRows.Single(r => r.Id == "R1");
        var view = model.ViewSaved(row)!;
        True(view is not null && model.SelectedSaved == row, "bấm Xem thì chọn dòng đó và mở được");
        Equal(("Lỗi xuất CSV", "Cao"), (view!.Title, view.Priority));
        Equal("BUG-001,SUG-001", string.Join(",", view.Items.Select(i => i.Code)));
        Equal(("Mất dấu", "Báo lỗi", "Mới", "Nghiêm trọng"), (view.SelectedItem!.Title, view.SelectedItem.KindText, view.SelectedItem.Status, view.SelectedItem.Severity));
        True(view.SelectedShot is { IsVideo: false } && view.ShowsImage && !view.ShowsVideo && view.Image is not null, "mục đầu có ảnh: hiện ảnh đầy đủ");
        view.SelectedItem = view.Items[1];
        Equal(("Thêm nút", "Cải tiến"), (view.SelectedItem.Title, view.SelectedItem.KindText));
        True(view.Note.StartsWith("2 mục"), view.Note);

        // Chỉ xem: không tải về máy, không ghi gì lên thư mục dùng chung (kể cả nhật ký)
        Equal(0, model.Bugs.Count);
        Equal(before, Snapshot());

        // Làm mới: giữ mục đang xem; báo cáo bị máy khác xoá thì báo lỗi, không đổ
        view.Reload();
        Equal("SUG-001", view.SelectedItem!.Code);
        Directory.Move(Path.Combine(SharedRoot, "Reports", "R2"), Path.Combine(_root, "R2-di-cho-khac"));
        var gone = new ReportViewModel(model.SavedRows.Single(r => r.Id == "R2"), Path.Combine(SharedRoot, "Reports", "R2"));
        True(gone.Items.Count == 0 && gone.Note.StartsWith("Không đọc được báo cáo"), gone.Note);
        True(model.ViewSaved(model.SavedRows.Single(r => r.Id == "R2")) is null && model.Notice.StartsWith("Không đọc được báo cáo"), model.Notice);
        Directory.Move(Path.Combine(_root, "R2-di-cho-khac"), Path.Combine(SharedRoot, "Reports", "R2"));

        // Nút Xoá trên dòng: xoá đúng báo cáo của dòng đó, kể cả khi đang chọn dòng khác
        model.SelectedSaved = model.SavedRows.Single(r => r.Id == "R1");
        string? asked = null;
        model.AskDeleteSaved = title => { asked = title; return false; };
        model.DeleteSavedAsync(model.SavedRows.Single(r => r.Id == "R2")).GetAwaiter().GetResult();
        Equal("Góp ý", asked);
        // Nút Sửa trên dòng (hoặc trong cửa sổ Xem): mở đúng báo cáo đó ở Báo cáo đang sửa
        model.EditSavedAsync(row).GetAwaiter().GetResult();
        True(model.IsList && model.Report.SourceId == "R1" && model.Bugs.Count == 2, model.Notice);
    }

    private static string SharedRoot => Path.Combine(_root, "shared");

    private static string[] SharedIds() =>
        Directory.Exists(Path.Combine(SharedRoot, "Reports"))
            ? [.. Directory.GetDirectories(Path.Combine(SharedRoot, "Reports")).Select(Path.GetFileName).Order()!]
            : [];

    /// <summary>Báo cáo có tiêu đề, một mục có nội dung (có vùng che) và một mục nháp.</summary>
    private static MainViewModel ReadyReport()
    {
        var model = Open();
        NewDraft(model);
        model.Selected!.Title = "Tổng tiền sai";
        model.Selected.Kind = ReportKind.Suggestion;
        Drag(model.ReportShots.Editor, Tool.Mask, 20, 20, 60, 50);
        NewDraft(model);
        model.ShowListCommand.Execute(null);
        model.Report.Title = "Màn hình đơn hàng";
        model.Report.Department = "配";
        model.Report.Proposer = "Nguyễn An";
        return model;
    }

    private static void SaveUploads()
    {
        var model = ReadyReport();
        var ready = model.Bugs[0];
        var draft = model.Bugs[1];
        model.SaveCommand.Execute(null);

        var id = SharedIds().Single();
        True(id.EndsWith("_" + Environment.MachineName) && id.Length == 16 + Environment.MachineName.Length, $"mã báo cáo: {id}");
        var folder = Path.Combine(SharedRoot, "Reports", id);
        var info = JsonFile.Read<SavedReport>(Path.Combine(folder, "report.json"));
        Equal((id, "Màn hình đơn hàng", "配", "Nguyễn An", Environment.MachineName), (info.Id, info.Title, info.Department, info.Proposer, info.Machine));

        // Bên thư mục dùng chung đọc lại được như một báo cáo bình thường, đủ ảnh và vùng che
        var store = new BugStore(folder);
        var item = store.LoadAll(out var broken).Single();
        Equal((0, "Tổng tiền sai", ReportKind.Suggestion), (broken.Count, item.Title, item.Kind));
        var shot = ShotStore.List(store.ImagesOf(item.Id)).Single();
        Equal(MarkKind.Mask, shot.State.Marks.Single().Kind);
        True(!Directory.GetDirectories(Path.Combine(SharedRoot, "Reports")).Any(d => Path.GetFileName(d).StartsWith('.')), "không còn thư mục tạm");

        // Trên máy: mục đã lưu bị xoá hẳn, mục nháp ở lại; thông tin báo cáo giữ công cụ, bỏ tiêu đề
        True(!Directory.Exists(Path.Combine(_root, "data", "report", "bugs", ready.Id)), "mục đã lưu phải bị xoá trên máy");
        True(Directory.Exists(Path.Combine(_root, "data", "report", "bugs", draft.Id)), "mục nháp ở lại");
        Equal(1, model.Bugs.Count);
        Equal("BUG-001", model.Bugs[0].Code);
        Equal(("", "", Environment.MachineName), (model.Report.Title, model.Report.ToolCode, model.Report.Proposer));
        True(model.Notice.StartsWith("Đã gửi \"Màn hình đơn hàng\": 1 mục, đã xoá bản trên máy"), model.Notice);
        True(model.IsSaved && model.SelectedSaved?.Id == id && model.SavedRows.Count == 1, "lưu xong thì sang Danh sách báo cáo đã lưu, chọn báo cáo vừa lưu");
        var again = Open();
        Equal((1, "", ""), (again.Bugs.Count, again.Report.Title, again.Report.ToolCode));

        // Nhật ký: mỗi máy một file mỗi tháng
        var log = Directory.GetFiles(Path.Combine(SharedRoot, "Log")).Single();
        Equal($"{Environment.MachineName}.csv", Path.GetFileName(log));
        var lines = File.ReadAllLines(log);
        Equal(SharedReports.LogHeader, lines[0]);
        True(lines[1].EndsWith($",Lưu mới,{id},Màn hình đơn hàng,1,Thành công,SUG 1"), lines[1]);
        True(File.ReadAllBytes(log)[0] == 0xEF, "có BOM để Excel đọc đúng chữ");
    }

    private static void SaveOverwrite()
    {
        var model = ReadyReport();
        model.SaveCommand.Execute(null);
        var first = SharedIds().Single();

        // Giả như báo cáo này được tải về để sửa (bước sau làm nút Tải báo cáo)
        model.Report.SourceId = first;
        model.Report.Title = "Màn hình đơn hàng (sửa)";
        model.Bugs[0].Title = "Thiếu nút in";
        string? asked = null;
        model.AskOverwrite = title => { asked = title; return SaveChoice.Cancel; };
        model.SaveCommand.Execute(null);
        Equal("Màn hình đơn hàng (sửa)", asked);
        Equal((1, 1), (SharedIds().Length, model.Bugs.Count));

        model.AskOverwrite = _ => SaveChoice.Overwrite;
        model.SaveCommand.Execute(null);
        Equal(first, SharedIds().Single());
        var store = new BugStore(Path.Combine(SharedRoot, "Reports", first));
        Equal("Thiếu nút in", store.LoadAll(out _).Single().Title);
        Equal("Màn hình đơn hàng (sửa)", JsonFile.Read<SavedReport>(Path.Combine(SharedRoot, "Reports", first, "report.json")).Title);
        True(model.Notice.StartsWith("Đã gửi đè"), model.Notice);
        Equal(0, model.Bugs.Count);

        NewDraft(model);
        model.Selected!.Title = "Mục mới";
        model.ShowListCommand.Execute(null);
        model.Report.SourceId = first;
        model.Report.Title = "Bản khác";
        model.AskOverwrite = _ => SaveChoice.New;
        model.SaveCommand.Execute(null);
        Equal(2, SharedIds().Length);
        Equal("Thiếu nút in", store.LoadAll(out _).Single().Title);
        var log = File.ReadAllLines(Directory.GetFiles(Path.Combine(SharedRoot, "Log")).Single());
        Equal("Lưu mới,Lưu sửa,Lưu mới", string.Join(",", log.Skip(1).Select(l => l.Split(',')[3])));
    }

    private static void SaveUnavailable()
    {
        var model = ReadyReport();
        // Một file trùng tên làm thư mục dùng chung không mở được, giống ổ E: chưa kết nối
        File.WriteAllText(SharedRoot, "");
        model.SaveCommand.Execute(null);
        True(model.Notice == "Không gửi được. Kiểm tra mạng rồi thử lại; báo cáo vẫn còn trên máy", model.Notice);
        Equal((2, "Màn hình đơn hàng"), (model.Bugs.Count, model.Report.Title));
        True(Directory.Exists(Path.Combine(_root, "data", "report", "bugs", model.Bugs[0].Id)), "không xoá gì trên máy");
        True(!model.IsSaving && model.SaveCommand.CanExecute(null), "lưu lại được");
        File.Delete(SharedRoot);
        model.SaveCommand.Execute(null);
        Equal(1, SharedIds().Length);
    }

    /// <summary>Tạo sẵn một báo cáo đã lưu trên thư mục dùng chung giả, mỗi mục là (loại, mức độ, trạng thái, nội dung).</summary>
    private static string MakeSaved(string id, string title, DateTimeOffset savedAt, params (ReportKind Kind, Severity Severity, BugStatus Status, string Title)[] items)
    {
        var folder = Path.Combine(SharedRoot, "Reports", id);
        var store = new BugStore(folder);
        foreach (var (kind, severity, status, text) in items)
        {
            var bug = store.Create(savedAt, Env);
            bug.Kind = kind;
            bug.Severity = severity;
            bug.Status = status;
            bug.Title = text;
            store.Save(bug);
            ShotStore.Add(store.ImagesOf(bug.Id), Fake().Image, savedAt.LocalDateTime);
        }
        JsonFile.Write(Path.Combine(folder, "report.json"), new SavedReport(id, savedAt, "MAY-KHAC", "khac", title, "FO", "制分", "Trần Bình"));
        return id;
    }

    private static void SavedList()
    {
        var day = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.FromHours(7));
        MakeSaved("A", "Lỗi xuất CSV", day, (ReportKind.Bug, Severity.Medium, BugStatus.Fixed, "Mất dấu"), (ReportKind.Bug, Severity.Critical, BugStatus.New, "Treo máy"));
        MakeSaved("B", "Góp ý màn hình tìm kiếm", day.AddDays(1), (ReportKind.Suggestion, Severity.Minor, BugStatus.New, "Nhớ từ khoá"),
            (ReportKind.Suggestion, Severity.Minor, BugStatus.InProgress, "Không phân biệt dấu"), (ReportKind.Suggestion, Severity.Minor, BugStatus.New, "Lọc theo ngày"));
        MakeSaved("C", "Gợi ý khi rê chuột", day.AddDays(2), (ReportKind.Suggestion, Severity.Minor, BugStatus.New, "Hiện gợi ý"));
        MakeSaved("D", "Chỉnh chữ màn hình in", day.AddDays(3), (ReportKind.Bug, Severity.Critical, BugStatus.Closed, "Sai chính tả"));
        Directory.CreateDirectory(Path.Combine(SharedRoot, "Reports", ".tmp_dang_chep"));
        Directory.CreateDirectory(Path.Combine(SharedRoot, "Reports", "HONG"));
        File.WriteAllText(Path.Combine(SharedRoot, "Reports", "HONG", "report.json"), "{");

        var model = Open();
        model.ShowSavedCommand.Execute(null);
        True(model.IsSaved && model.SavedRows.Count == 4, "đọc đủ 4 báo cáo, bỏ thư mục tạm và báo cáo hỏng");
        True(model.SavedNote.Contains("Không đọc được 1 báo cáo: HONG"), model.SavedNote);
        True(System.Text.RegularExpressions.Regex.IsMatch(model.SavedNote, @"^Cập nhật lúc \d\d:\d\d:\d\d\. ") && !model.SavedNote.Contains(SharedRoot), model.SavedNote);
        Equal("D,C,B,A", string.Join(",", model.SavedView.Cast<SavedReportRow>().Select(r => r.Id)));

        var rows = model.SavedRows.ToDictionary(r => r.Id);
        Equal(("Cao", 5), (rows["A"].Priority, rows["A"].Score));
        Equal(("Trung bình", 3), (rows["B"].Priority, rows["B"].Score));
        Equal(("Thấp", 1), (rows["C"].Priority, rows["C"].Score));
        Equal(("Đã xong", 0), (rows["D"].Priority, rows["D"].Score));
        Equal("BUG-002 Nghiêm trọng = 5 → 5 điểm", rows["A"].Detail);
        Equal("SUG-001,SUG-002,SUG-003", string.Join(",", rows["B"].Items.Select(i => i.Code)));
        Equal(("Không phân biệt dấu", "Đang sửa", "Nhẹ"), (rows["B"].Items[1].Title, rows["B"].Items[1].Status, rows["B"].Items[1].Severity));
        Equal(("FO", "制分", "Trần Bình", "MAY-KHAC"), (rows["A"].ToolCode, rows["A"].Department, rows["A"].Proposer, rows["A"].Machine));
        True(rows["A"].PrioritySort > rows["B"].PrioritySort && rows["B"].PrioritySort > rows["C"].PrioritySort && rows["C"].PrioritySort > rows["D"].PrioritySort, "sắp xếp Ưu tiên: Cao trước");

        model.PriorityFilter = "Cao";
        Equal("A", string.Join(",", model.SavedView.Cast<SavedReportRow>().Select(r => r.Id)));
        model.PriorityFilter = MainViewModel.AllPriorities;
        model.SavedSearch = "khong phan biet dau";
        Equal("B", string.Join(",", model.SavedView.Cast<SavedReportRow>().Select(r => r.Id)));
        model.SavedSearch = "trần bình";
        Equal(4, model.SavedView.Count);
        model.SavedSearch = "không có";
        True(model.HasNoSavedMatch && model.SelectedSaved is null && !model.DownloadCommand.CanExecute(null), "không khớp thì không chọn gì");
        model.SavedSearch = "";

        // Máy khác vừa lưu thêm: Làm mới thì thấy
        MakeSaved("E", "Mới thêm", day.AddDays(4), (ReportKind.Bug, Severity.Medium, BugStatus.New, "x"));
        model.SelectedSaved = model.SavedRows.Single(r => r.Id == "B");
        model.RefreshSavedCommand.Execute(null);
        Equal((5, "B"), (model.SavedRows.Count, model.SelectedSaved!.Id));

        // Không vào được thư mục dùng chung
        Environment.SetEnvironmentVariable(SharedReports.RootVariable, Path.Combine(_root, "không có"));
        model.RefreshSavedCommand.Execute(null);
        True(model.SavedNote.StartsWith("Không đọc được danh sách báo cáo"), model.SavedNote);
        Equal(5, model.SavedRows.Count);
    }

    private static void SavedDownload()
    {
        var day = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.FromHours(7));
        MakeSaved("R1", "Lỗi xuất CSV", day, (ReportKind.Bug, Severity.Medium, BugStatus.Fixed, "Mất dấu"), (ReportKind.Suggestion, Severity.Critical, BugStatus.New, "Thêm nút"));
        var model = Open();
        NewDraft(model);
        model.ShowSavedCommand.Execute(null);
        model.SelectedSaved = model.SavedRows.Single();
        int? asked = null;
        model.AskDraftFirst = count => { asked = count; return true; };
        model.DownloadCommand.Execute(null);
        True(asked == 1 && model.IsList && model.Bugs.Count == 1, "đang có báo cáo dở thì không tải, mở báo cáo đang sửa");
        model.CancelReport();
        Equal(0, model.Bugs.Count);

        model.ShowSavedCommand.Execute(null);
        model.SelectedSaved = model.SavedRows.Single();
        model.DownloadCommand.Execute(null);
        True(model.IsList && model.Notice.StartsWith("Đã mở \"Lỗi xuất CSV\" ở Báo cáo đang sửa: 2 mục"), model.Notice);
        Equal("BUG-001,SUG-001", string.Join(",", model.Bugs.Select(b => b.Code)));
        Equal(("Mất dấu", BugStatus.Fixed), (model.Bugs[0].Title, model.Bugs[0].Status));
        Equal(1, model.ReportShots.Items.Count);
        Equal(("Lỗi xuất CSV", "R1"), (model.Report.Title, model.Report.SourceId));
        True(Directory.Exists(Path.Combine(SharedRoot, "Reports", "R1", "bugs")), "bản trên thư mục dùng chung giữ nguyên");
        var again = Open();
        Equal((2, "R1"), (again.Bugs.Count, again.Report.SourceId));

        // Sửa rồi lưu lại: được hỏi, Lưu đè thì thay đúng báo cáo R1
        model.Bugs[0].Status = BugStatus.Closed;
        model.AskOverwrite = _ => SaveChoice.Overwrite;
        model.SaveCommand.Execute(null);
        Equal("R1", Directory.GetDirectories(Path.Combine(SharedRoot, "Reports")).Select(Path.GetFileName).Single());
        var row = model.SavedRows.Single();
        Equal((BugStatus.Closed.ToString(), "Đóng"), (BugStatus.Closed.ToString(), row.Items[0].Status));
        Equal(("Cao", 5), (row.Priority, row.Score));
        var log = File.ReadAllLines(Directory.GetFiles(Path.Combine(SharedRoot, "Log")).Single());
        Equal("Mở để sửa,Lưu sửa", string.Join(",", log.Skip(1).Select(l => l.Split(',')[3])));
        True(log[1].Contains(",Mở để sửa,R1,Lỗi xuất CSV,2,Thành công"), log[1]);
    }

    private static void SavedDelete()
    {
        var day = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.FromHours(7));
        MakeSaved("R1", "Lỗi xuất CSV", day, (ReportKind.Bug, Severity.Medium, BugStatus.New, "a"));
        MakeSaved("R2", "Góp ý", day.AddDays(1), (ReportKind.Suggestion, Severity.Minor, BugStatus.New, "b"));
        var model = Open();
        model.ShowSavedCommand.Execute(null);
        True(!model.DeleteSavedCommand.CanExecute(null), "chưa chọn thì không xoá được");
        model.SelectedSaved = model.SavedRows.Single(r => r.Id == "R1");
        string? asked = null;
        model.AskDeleteSaved = title => { asked = title; return false; };
        model.DeleteSavedCommand.Execute(null);
        True(asked == "Lỗi xuất CSV" && model.SavedRows.Count == 2 && Directory.Exists(Path.Combine(SharedRoot, "Reports", "R1")), "bấm Huỷ thì không xoá");
        model.AskDeleteSaved = _ => true;
        model.DeleteSavedCommand.Execute(null);
        Equal("R2", string.Join(",", model.SavedRows.Select(r => r.Id)));
        True(!Directory.Exists(Path.Combine(SharedRoot, "Reports", "R1")) && File.Exists(Path.Combine(SharedRoot, "Delete", "R1", "report.json")), "phải chuyển vào Delete, không xoá hẳn");
        True(model.CanUndoRemove && model.Notice.StartsWith("Đã xoá \"Lỗi xuất CSV\""), model.Notice);
        model.UndoRemoveCommand.Execute(null);
        True(Directory.Exists(Path.Combine(SharedRoot, "Reports", "R1")) && !Directory.Exists(Path.Combine(SharedRoot, "Delete", "R1")), "hoàn tác thì chuyển về lại");
        Equal(("R1,R2", "R1"), (string.Join(",", model.SavedRows.Select(r => r.Id).Order()), model.SelectedSaved?.Id));
        // Xoá lại: Delete đã có R1 cũ thì đặt R1_2, không đè
        Directory.CreateDirectory(Path.Combine(SharedRoot, "Delete", "R1"));
        model.DeleteSavedCommand.Execute(null);
        True(File.Exists(Path.Combine(SharedRoot, "Delete", "R1_2", "report.json")), "trùng tên trong Delete thì thêm _2");
        var log = File.ReadAllLines(Path.Combine(SharedRoot, "Log", $"{Environment.MachineName}.csv"));
        Equal("Xoá,Hoàn tác xoá,Xoá", string.Join(",", log.Skip(1).Select(l => l.Split(',')[3])));
        Open().ShowSavedCommand.Execute(null);
        var fresh = ReadyReport();
        fresh.ShowSavedCommand.Execute(null);
        Equal("R2", string.Join(",", fresh.SavedRows.Select(r => r.Id)));
    }

    private static void SavedDownloadIdClash()
    {
        var day = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.FromHours(7));
        MakeSaved("R1", "Báo cáo", day, (ReportKind.Bug, Severity.Medium, BugStatus.New, "Từ thư mục chung"));
        var model = Open();
        NewDraft(model);
        model.RemoveCommand.Execute(null);
        model.ShowSavedCommand.Execute(null);
        model.SelectedSaved = model.SavedRows.Single();
        model.DownloadCommand.Execute(null);
        Equal(("BUG-002", "Từ thư mục chung"), (model.Bugs.Single().Id, model.Bugs.Single().Title));
        var again = Open();
        Equal(("BUG-002", "Từ thư mục chung"), (again.Bugs.Single().Id, again.Bugs.Single().Title));
    }
}
