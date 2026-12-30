using System.IO;
using System.Text;
using Fev.BugReport.Models;
using Fev.BugReport.Services;
using Fev.BugReport.ViewModels;

internal static partial class Program
{
    private static readonly EnvironmentSnapshot Env = new("Windows 11", "1920 × 1080 ở 125%", "App", "1.0");
    private static string _root = "";

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        (string Name, Action Run)[] tests =
        [
            ("Lưu rồi đọc lại đúng chữ Việt và Nhật", RoundTrip),
            ("Mã tăng dần, mục mới xuống cuối", Ids),
            ("Nhiều máy tạo cùng lúc không trùng mã", ConcurrentIds),
            ("report.json hỏng thì dùng bản .bak", BackupUsed),
            ("Báo cáo hỏng hẳn được bỏ qua và báo tên", BrokenReported),
            ("File tạm sót lại không ảnh hưởng", LeftoverTemp),
            ("Đường dẫn không đầy đủ bị từ chối", RelativePath),
            ("Cài đặt hỏng thì dùng mặc định", BrokenSettings),
            ("Có nội dung là xong, chưa có là nháp; mở lại còn nguyên", DraftSurvives),
            ("Lưu báo cáo cần tiêu đề, bộ phận, người đề xuất và mục có nội dung", TitleRequired),
            ("Lưu thất bại thì giữ lại và lưu được sau đó", RetryAfterFailure),
            ("Đổi nơi lưu sai thì giữ nơi cũ", BadStorageKept),
            ("Nơi lưu mất lúc mở thì không sập", MissingStorage),
            .. CaptureTests,
            .. EditTests,
            .. ListTests,
            .. ExcelTests,
            .. VideoTests,
            .. VideoEditTests,
            .. SaveTests,
            .. RecordLookTests,
            .. ImportTests,
            .. RotateCleanTests,
            .. UserTests,
        ];

        // Chạy riêng: dotnet UnitTests.dll "từ khoá" [từ khoá…] chỉ chạy các test có tên chứa một trong các từ khoá
        if (args.Length > 0) tests = [.. tests.Where(t => args.Any(a => t.Name.Contains(a, StringComparison.CurrentCultureIgnoreCase)))];
        var failed = 0;
        foreach (var (name, run) in tests)
        {
            _root = Path.Combine(Path.GetTempPath(), "FEV_BugReport_test", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            // Thư mục dùng chung giả, không bao giờ đụng tới ổ E: thật
            Environment.SetEnvironmentVariable(SharedReports.RootVariable, Path.Combine(_root, "shared"));
            // Danh sách người dùng giả; mặc định không có file (máy chưa đăng ký)
            Environment.SetEnvironmentVariable(UserDirectory.PathVariable, Path.Combine(_root, "names.csv"));
            // Mặc định máy chạy kiểm thử đã đăng ký (tên người = tên máy), để gửi được báo cáo
            File.WriteAllLines(Path.Combine(_root, "names.csv"), ["NAME,PC,DEP", $"{Environment.MachineName},{Environment.MachineName},設計"]);
            try
            {
                run();
                Console.WriteLine($"OK    {name}");
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine($"FAIL  {name}: {ex.Message}");
            }
            finally
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        Console.WriteLine($"\n{tests.Length - failed}/{tests.Length} đạt");
        return failed == 0 ? 0 : 1;
    }

    private static void RoundTrip()
    {
        var store = new BugStore(_root);
        var bug = store.Create(DateTimeOffset.Now, Env);
        bug.Title = "Tổng tiền không cập nhật 合計金額が更新されない";
        bug.Steps = "1. Mở\n2. Đổi \"số lượng\"";
        bug.Severity = Severity.Critical;
        bug.Status = BugStatus.InProgress;
        store.Save(bug);
        var read = store.LoadAll(out var broken).Single();
        Equal(0, broken.Count);
        Equal(bug.Title, read.Title);
        Equal(bug.Steps, read.Steps);
        Equal(bug.Severity, read.Severity);
        Equal(bug.Status, read.Status);
        Equal(bug.CreatedAt, read.CreatedAt);
        Equal(Env, read.Environment);
        True(File.ReadAllText(ReportOf(bug.Id)).Contains("合計金額"), "chữ Nhật phải đọc được trong file");
    }

    private static void Ids()
    {
        var store = new BugStore(_root);
        for (var i = 0; i < 3; i++) store.Create(DateTimeOffset.Now, Env);
        Equal("BUG-001,BUG-002,BUG-003", string.Join(",", store.LoadAll(out _).Select(b => b.Id)));
    }

    private static void ConcurrentIds()
    {
        var ids = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, 40, new ParallelOptions { MaxDegreeOfParallelism = 8 },
            _ => ids.Add(new BugStore(_root).Create(DateTimeOffset.Now, Env).Id));
        Equal(40, ids.Distinct().Count());
    }

    private static void BackupUsed()
    {
        var store = new BugStore(_root);
        var bug = store.Create(DateTimeOffset.Now, Env);
        bug.Title = "bản một";
        store.Save(bug);
        bug.Title = "bản hai";
        store.Save(bug);
        File.WriteAllText(ReportOf(bug.Id), "{ \"Id\": ");
        Equal("bản một", store.LoadAll(out var broken).Single().Title);
        Equal(0, broken.Count);
    }

    private static void BrokenReported()
    {
        var store = new BugStore(_root);
        store.Create(DateTimeOffset.Now, Env);
        var bad = store.Create(DateTimeOffset.Now, Env);
        File.WriteAllText(ReportOf(bad.Id), "");
        Equal(1, store.LoadAll(out var broken).Count);
        Equal(bad.Id, broken.Single());
        Equal("BUG-003", store.Create(DateTimeOffset.Now, Env).Id);
    }

    private static void LeftoverTemp()
    {
        var store = new BugStore(_root);
        var bug = store.Create(DateTimeOffset.Now, Env);
        File.WriteAllText(ReportOf(bug.Id) + ".tmp", "rác");
        bug.Title = "mới";
        store.Save(bug);
        Equal("mới", store.LoadAll(out _).Single().Title);
    }

    private static void RelativePath()
    {
        try { _ = new BugStore("BugReport"); }
        catch (IOException) { return; }
        throw new Exception("phải báo lỗi");
    }

    private static void BrokenSettings()
    {
        File.WriteAllText(Path.Combine(_root, "settings.json"), "không phải json");
        Equal(new AppSettings(), new SettingsStore(_root).Load());
        // File của bản cũ còn các mục đã bỏ (CloseToTray, thư mục dùng chung, ứng dụng được test), phần còn lại vẫn đọc được
        File.WriteAllText(Path.Combine(_root, "settings.json"), """{ "AppName": "FEV Demo", "CloseToTray": true, "UseSharedFolder": true, "SharedPath": "D:\\chung", "LocalPath": "D:\\riêng" }""");
        var old = new SettingsStore(_root).Load();
        Equal(@"D:\riêng", old.LocalPath);
        Equal(@"D:\riêng\report", old.ReportPath);
        True(old.Departments.SequenceEqual(["配", "制分", "開発"]), "có sẵn ba bộ phận");
    }

    private static void DraftSurvives()
    {
        var model = Open();
        NewDraft(model);
        True(model.IsList, "phải mở Báo cáo đang sửa");
        Equal(BugStatus.Draft, model.Selected!.Status);
        model.Selected.Title = "Đang viết dở";
        Equal(BugStatus.New, model.Selected.Status);
        True(model.Flush(), "phải lưu được");

        var again = Open();
        True(again.IsQueue, "mở lại thì vào Kho media");
        Equal(("Đang viết dở", BugStatus.New), (again.Selected!.Title, again.Selected.Status));
        again.Selected.Title = " ";
        Equal(BugStatus.Draft, again.Selected.Status);
        again.Selected.Title = "lại có";
        again.Selected.Status = BugStatus.Fixed;
        again.Selected.Title = "";
        Equal(BugStatus.Fixed, again.Selected.Status);
    }

    private static void TitleRequired()
    {
        var model = Open();
        NewDraft(model);
        // Máy đã đăng ký được điền sẵn; xoá đi để thử nhắc thiếu ô
        model.Report.Department = model.Report.Proposer = "";
        model.SaveCommand.Execute(null);
        True(model.ReportTitleMissing && model.DepartmentMissing && model.ProposerMissing, "phải đánh dấu cả ba ô thiếu");
        Equal("Nhập Tiêu đề báo cáo / Tên công cụ, Bộ phận, Người đề xuất trước khi gửi", model.Notice);
        model.Report.Title = "Màn hình đơn hàng";
        True(!model.ReportTitleMissing && model.DepartmentMissing, "gõ tiêu đề thì chỉ bỏ báo lỗi ô đó");
        model.SaveCommand.Execute(null);
        Equal("Nhập Bộ phận, Người đề xuất trước khi gửi", model.Notice);
        model.Report.Department = "配";
        True(!model.DepartmentMissing && model.ProposerMissing, "chọn bộ phận thì bỏ báo lỗi ô đó");
        model.Report.Proposer = "  ";
        model.SaveCommand.Execute(null);
        True(model.ProposerMissing && model.Notice == "Nhập Người đề xuất trước khi gửi", "chỉ khoảng trắng vẫn là thiếu người đề xuất");
        model.Report.Proposer = "Nguyễn An";
        True(!model.ProposerMissing, "gõ người đề xuất thì bỏ báo lỗi");
        model.SaveCommand.Execute(null);
        Equal("Chưa có mục nào có nội dung báo cáo để lưu", model.Notice);
        model.Selected!.Title = "Tổng tiền sai";
        NewDraft(model);
        model.ShowListCommand.Execute(null);
        model.SaveCommand.Execute(null);
        Equal("Đã gửi \"Màn hình đơn hàng\": 1 mục, đã xoá bản trên máy. 1 mục nháp vẫn ở Báo cáo đang sửa", model.Notice);
        Equal(("", 1), (model.Report.Title, model.Bugs.Count));
        model.Report.Title = "  ";
        model.SaveCommand.Execute(null);
        True(model.ReportTitleMissing && !model.DepartmentMissing && !model.ProposerMissing, "chỉ có khoảng trắng cũng là thiếu; bộ phận, người đề xuất được điền sẵn như lần trước");
    }

    private static void RetryAfterFailure()
    {
        var model = Open();
        NewDraft(model);
        var path = Path.Combine(_root, "data", "report", "bugs", model.Selected!.Id, "report.json");
        model.Selected.Title = "quan trọng";
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            True(!model.Flush(), "file bị khoá thì phải báo chưa lưu được");
        True(model.Flush(), "hết khoá thì phải lưu được");
        Equal("quan trọng", Open().Selected!.Title);
    }

    private static void BadStorageKept()
    {
        var model = Open();
        var before = model.Settings;
        True(model.ApplySettings(before with { LocalPath = "chưa đủ đường dẫn" }) is not null, "phải báo lỗi");
        Equal(before.LocalPath, model.Settings.LocalPath);
        True(model.ApplySettings(before with { LocalPath = Path.Combine(_root, "other") }) is null, "đường dẫn đúng phải lưu được");
        Equal(Path.Combine(_root, "other"), new SettingsStore(_root).Load().LocalPath);
    }

    private static void MissingStorage()
    {
        // Dùng một file làm "thư mục" để chắc chắn không mở được
        var file = Path.Combine(_root, "file");
        File.WriteAllText(file, "");
        new SettingsStore(_root).Save(new AppSettings { LocalPath = Path.Combine(file, "data") });
        var model = new MainViewModel(new SettingsStore(_root));
        True(model.HasStorageError, "phải báo lỗi nơi lưu");
        True(!model.WriteReportCommand.CanExecute(null), "không cho tạo báo cáo");
        True(model.ApplySettings(model.Settings with { LocalPath = Path.Combine(_root, "data") }) is null, "chọn nơi khác phải được");
        True(!model.HasStorageError, "hết lỗi");
    }

    private static MainViewModel Open()
    {
        var settings = new SettingsStore(_root);
        if (!File.Exists(Path.Combine(_root, "settings.json")))
            settings.Save(new AppSettings { LocalPath = Path.Combine(_root, "data") });
        // Chép lên chạy ngay, để kiểm thử đọc được kết quả liền sau khi bấm
        return new MainViewModel(settings) { RunInBackground = work => Task.FromResult(work()) };
    }

    private static string ReportOf(string id) => Path.Combine(_root, "bugs", id, "report.json");

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"cần \"{expected}\", nhận \"{actual}\"");
    }

    private static void True(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
