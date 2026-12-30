using System.IO;
using Fev.BugReport.Models;
using Fev.BugReport.Services;
using Fev.BugReport.ViewModels;

internal static partial class Program
{
    private static readonly (string Name, Action Run)[] UserTests =
    [
        ("Người dùng theo tên máy: máy 開発 đổi được, máy 設計 bị khoá, máy lạ không có nút quản lý", UserByMachine),
        ("Người dùng theo tên máy: nhật ký, người gửi ghi họ tên; Người phụ trách chỉ người 開発", UserNamesLogged),
        ("Mục mới mặc định Mức độ Nhẹ; lời lỗi không kèm đường dẫn", UserDefaults),
        ("Người phụ trách: có tên ngay khi mở ứng dụng", AssigneeNamesAtOpen),
    ];

    /// <summary>Danh sách giả: máy đang chạy kiểm thử thuộc <paramref name="department"/>; null thì không có máy này.</summary>
    private static void MakeNameList(string? department)
    {
        var lines = new List<string> { "NAME,PC,DEP", "Trần Bình,X00001,開発", "Lê Hoa,X00002,設計" };
        if (department is not null) lines.Add($"Phạm Dũng,{Environment.MachineName.ToLowerInvariant()},{department}");
        File.WriteAllLines(Environment.GetEnvironmentVariable(UserDirectory.PathVariable)!, lines, new System.Text.UTF8Encoding(true));
    }

    private static void UserByMachine()
    {
        MakeNameList("開発");
        var dev = Open();
        Equal(("開発", "Phạm Dũng", ""), (dev.Report.Department, dev.Report.Proposer, dev.UserNotice));
        True(dev.CanManage && dev.CanEditPeople && dev.CanChangeStatus && dev.ProposerFromList, "máy 開発");
        True(dev.Departments.SequenceEqual(["設計", "開発"]), string.Join(",", dev.Departments));
        dev.Report.Department = "設計";
        True(dev.Report.Proposer == "" && dev.ProposerNames.SequenceEqual(["Lê Hoa"]), $"{dev.Report.Proposer}|{string.Join(",", dev.ProposerNames)}");

        File.Delete(Path.Combine(_root, "data", "report", "info.json"));
        MakeNameList("設計");
        var design = Open();
        Equal(("設計", "Phạm Dũng"), (design.Report.Department, design.Report.Proposer));
        True(!design.CanManage && !design.CanEditPeople && !design.CanChangeStatus, "máy 設計");

        MakeNameList(null);
        var unknown = Open();
        True(!unknown.CanManage && unknown.CanEditPeople && !unknown.ProposerFromList && !unknown.CanSend, "máy lạ");
        Equal($"Máy {Environment.MachineName} chưa được đăng ký, chưa gửi được báo cáo", unknown.UserNotice);
        // Có đủ thông tin và một mục có nội dung vẫn không gửi được; đăng ký máy rồi đọc lại danh sách thì gửi được
        NewDraft(unknown);
        unknown.Selected!.Title = "Tổng tiền sai";
        unknown.Report.Title = "Đơn hàng";
        unknown.Report.Department = "設計";
        unknown.Report.Proposer = "Ai đó";
        True(!unknown.SaveCommand.CanExecute(null), "nút Gửi báo cáo phải khoá");
        unknown.SaveCommand.Execute(null);
        Equal((unknown.UserNotice, 0, 1), (unknown.Notice, unknown.SavedRows.Count, unknown.Bugs.Count));
        MakeNameList("設計");
        unknown.ReloadUsers();
        True(unknown.CanSend && unknown.SaveCommand.CanExecute(null), "đăng ký rồi thì gửi được");
        MakeNameList(null);
        File.Delete(Environment.GetEnvironmentVariable(UserDirectory.PathVariable)!);
        var offline = Open();
        Equal(("Chưa lấy được thông tin người dùng, chưa gửi được báo cáo", false), (offline.UserNotice, offline.CanSend));
    }

    private static void UserNamesLogged()
    {
        MakeNameList("開発");
        var model = ReadyReport();
        model.SaveCommand.Execute(null);
        var log = ReadLog()[^1];
        Equal("Phạm Dũng", log.User);
        var row = model.SavedRows.Single();
        Equal("Phạm Dũng", row.Info.User);
        True(model.AssigneeNames.SequenceEqual(["", "Phạm Dũng", "Trần Bình"]), string.Join(",", model.AssigneeNames));
        True(model.AssigneeChoices.SequenceEqual(["(chưa phân công)", "Phạm Dũng", "Trần Bình"]), string.Join(",", model.AssigneeChoices));

        // Cửa sổ Xem phải hiện Người phụ trách, Trạng thái chung như trên danh sách, cả sau khi Làm mới
        new SharedReports(SharedRoot).WriteTracking(row.Id, new ReportTracking("Trần Bình", OverallStatus.InProgress));
        var view = model.ViewSaved(row)!;
        Equal(("Trần Bình", OverallStatus.InProgress), (view.Row.Assignee, view.Row.Status));
        view.Reload();
        Equal(("Trần Bình", OverallStatus.InProgress), (view.Row.Assignee, view.Row.Status));

        // Dòng cũ ghi tên đăng nhập: cửa sổ Nhật ký hiện họ tên theo tên máy, máy lạ thì hiện tên máy
        var shared = new SharedReports(SharedRoot);
        shared.Log(DateTimeOffset.Now, "X00002", "WKSTN1", LogActions.Delete, "R9", "cũ", 1, "Thành công", "Chuyển vào Delete\\abc");
        shared.Log(DateTimeOffset.Now, "X99999", "WKSTN2", LogActions.Delete, "R8", "lạ", 1, "Thành công");
        var window = model.ViewLog();
        Equal("Lê Hoa", window.Entries.Single(e => e.Title == "cũ").User);
        Equal("X99999", window.Entries.Single(e => e.Title == "lạ").User);
        Equal("Chuyển vào abc", window.Entries.Single(e => e.Title == "cũ").ShownDetail);
    }

    private static void AssigneeNamesAtOpen()
    {
        MakeNameList("設計");
        var model = Open();
        // Vừa mở, chưa vào Danh sách báo cáo đã lưu, đã chọn được người 開発
        True(model.AssigneeNames.SequenceEqual(["", "Trần Bình"]), string.Join(",", model.AssigneeNames));
    }

    private static void UserDefaults()
    {
        var model = Open();
        NewDraft(model);
        Equal(Severity.Minor, model.Selected!.Severity);
        Equal("Không tìm thấy.", Problem.Reason(new IOException(@"Không tìm thấy 'E:\a b\c.csv'.")));
    }
}
