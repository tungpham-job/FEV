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
    ];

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
        model.Report.ToolName = "FEV Order";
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
        Equal((id, "Màn hình đơn hàng", "FEV Order", "配", "Nguyễn An", Environment.MachineName), (info.Id, info.Title, info.ToolName, info.Department, info.Proposer, info.Machine));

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
        Equal(("", "FEV Order", "Nguyễn An"), (model.Report.Title, model.Report.ToolName, model.Report.Proposer));
        True(model.Notice.StartsWith("Đã lưu \"Màn hình đơn hàng\" lên thư mục dùng chung: 1 mục, đã xoá bản trên máy"), model.Notice);
        True(model.IsSaved && model.SelectedSaved?.Id == id && model.SavedRows.Count == 1, "lưu xong thì sang Danh sách báo cáo đã lưu, chọn báo cáo vừa lưu");
        var again = Open();
        Equal((1, "", "FEV Order"), (again.Bugs.Count, again.Report.Title, again.Report.ToolName));

        // Nhật ký: mỗi máy một file mỗi tháng
        var log = Directory.GetFiles(Path.Combine(SharedRoot, "Log")).Single();
        Equal($"{Environment.MachineName}.csv", Path.GetFileName(log));
        var lines = File.ReadAllLines(log);
        Equal("Thời gian,Máy,Người dùng,Thao tác,Mã báo cáo,Tiêu đề,Số mục,Kết quả", lines[0]);
        True(lines[1].Contains($",Lưu mới,{id},Màn hình đơn hàng,1,Thành công"), lines[1]);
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
        True(model.Notice.StartsWith("Đã lưu đè"), model.Notice);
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
        Equal("Lưu mới,Lưu đè,Lưu mới", string.Join(",", log.Skip(1).Select(l => l.Split(',')[3])));
    }

    private static void SaveUnavailable()
    {
        var model = ReadyReport();
        // Một file trùng tên làm thư mục dùng chung không mở được, giống ổ E: chưa kết nối
        File.WriteAllText(SharedRoot, "");
        model.SaveCommand.Execute(null);
        True(model.Notice.StartsWith("Không lưu được lên thư mục dùng chung") && model.Notice.EndsWith("Báo cáo vẫn còn nguyên trên máy"), model.Notice);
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
        JsonFile.Write(Path.Combine(folder, "report.json"), new SavedReport(id, savedAt, "MAY-KHAC", "khac", title, "FEV Order", "FO", "制分", "Trần Bình"));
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
        Equal(("FEV Order", "FO", "制分", "Trần Bình", "MAY-KHAC"), (rows["A"].ToolName, rows["A"].ToolCode, rows["A"].Department, rows["A"].Proposer, rows["A"].Machine));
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
        True(model.SavedNote.StartsWith("Không đọc được thư mục dùng chung"), model.SavedNote);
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
        Equal(("Lỗi xuất CSV", "FEV Order", "R1"), (model.Report.Title, model.Report.ToolName, model.Report.SourceId));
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
        Equal("Tải về,Lưu đè", string.Join(",", log.Skip(1).Select(l => l.Split(',')[3])));
        True(log[1].Contains(",Tải về,R1,Lỗi xuất CSV,2,Thành công"), log[1]);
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
        True(model.CanUndoRemove && model.Notice.StartsWith("Đã xoá \"Lỗi xuất CSV\", chuyển vào thư mục Delete"), model.Notice);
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
        var fresh = Open();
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
