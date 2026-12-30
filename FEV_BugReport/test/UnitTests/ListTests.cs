using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media.Imaging;
using Fev.BugReport.Capture;
using Fev.BugReport.Editing;
using Fev.BugReport.Models;
using Fev.BugReport.Services;
using Fev.BugReport.ViewModels;

internal static partial class Program
{
    private static readonly (string Name, Action Run)[] ListTests =
    [
        ("Tìm theo mã hoặc tiêu đề, không cần gõ dấu", SearchBugs),
        ("Lọc trạng thái, đổi trạng thái không làm lỗi biến mất", FilterBugs),
        ("Mở lỗi đang bị ẩn thì tự bỏ lọc", HiddenBugRevealed),
        ("Trạng thái đổi ở danh sách được lưu", StatusSaved),
        ("Nhân bản kèm ảnh và phần sửa, bản gốc không đổi", DuplicateBug),
        ("Nhân bản thất bại thì không để lại báo cáo dở", DuplicateFails),
        ("Xoá rồi hoàn tác về đúng chỗ, còn đủ ảnh", RemoveAndUndoBug),
        ("Mã của lỗi đã xoá không bị dùng lại", DeletedIdNotReused),
        ("Xoá không được thì lỗi vẫn trong danh sách", RemoveBugFails),
        ("Xoá trong lúc ảnh vừa được mở xem", RemoveWhileReading),
        ("Huỷ báo cáo nháp: ảnh về hàng chờ, giữ hình vẽ, hoàn tác được", CancelDraft),
        ("Huỷ: chỉ hỏi khi đã gõ, chỉ dùng cho nháp", CancelRules),
        ("Huỷ không được thì báo cáo và hàng chờ còn nguyên", CancelFails),
        ("Đổi thứ tự ảnh của báo cáo: đánh số lại, lưu, ảnh nhỏ, sao chép", ReorderReport),
        ("Đổi thứ tự hàng chờ, viết báo cáo theo thứ tự đã xếp", ReorderQueue),
        ("File thứ tự hỏng hoặc thiếu thì ảnh về thứ tự chụp", OrderFileBroken),
        ("Kéo thả đổi thứ tự mục, kể cả khi lọc; lưu lại, mã đánh theo thứ tự", ReorderBugs),
        ("Mã BUG-/SUG- theo loại và thứ tự, tự đánh lại", KindCodes),
        ("Thông tin báo cáo lưu lại, lần sau điền sẵn như lần trước", ReportInfoRemembered),
        ("Báo cáo mới ở thư mục report, lỗi của bản cũ để nguyên; có tên máy", OldBugsKept),
        ("Sao chép: chữ đủ mục, ảnh đã cắt và che", CopyReport),
        ("Sao chép bỏ ảnh mất vùng che, báo khi clipboard bận", CopyProblems),
        ("Khung HTML của clipboard đúng vị trí byte", HtmlOffsets),
        ("Chép ảnh có phần sửa đọc từ bản .bak vẫn giữ vùng che", CopyKeepsBackupMask),
        ("Ảnh nhỏ ở danh sách", PreviewShown),
        ("Ảnh nhỏ đổi theo phần vừa sửa", PreviewFollowsEdit),
        ("Chọn lỗi là mở ảnh của lỗi đó, phần sửa được lưu", SelectOpensShots),
        ("Ảnh chụp luôn vào Kho media, kể cả khi đang viết", ShotsGoToWritingOnly),
        ("Nút chụp là nút chính khi chưa có gì", CaptureIsPrimary),
    ];

    private static MainViewModel WithBugs(params string[] titles)
    {
        var model = Open();
        foreach (var title in titles)
        {
            NewDraft(model);
            model.Selected!.Title = title;
            model.SaveCommand.Execute(null);
        }
        return model;
    }

    private static string Shown(MainViewModel model) => string.Join(",", model.BugsView.Cast<BugItem>().Select(b => b.Id[^1]));

    private static void SearchBugs()
    {
        var model = WithBugs("Tổng tiền sai", "Đăng nhập lỗi", "合計金額 ERROR");
        Equal("1,2,3", Shown(model));
        model.Search = " tong TIEN ";
        Equal("1", Shown(model));
        Equal("BUG-001", model.Selected!.Id);
        model.Search = "dang nhap";
        Equal("2", Shown(model));
        model.Search = "bug-003";
        Equal("3", Shown(model));
        model.Search = "合計";
        Equal("3", Shown(model));
        model.Search = "không có";
        True(model.HasNoMatch && model.Selected is null, "không khớp thì báo và không chọn gì");
        True(!model.RemoveCommand.CanExecute(null) && !model.CopyCommand.CanExecute(null), "không chọn thì khoá nút");
        model.Search = "";
        Equal("1,2,3", Shown(model));
        True(model.Selected is not null, "bỏ tìm thì chọn lại");
    }

    private static void FilterBugs()
    {
        var model = WithBugs("một", "hai", "ba");
        model.Bugs[2].Status = BugStatus.Closed;
        model.Filter = MainViewModel.Filters.Single(f => f.Value == BugStatus.New);
        Equal("1,2", Shown(model));
        model.Bugs[1].Status = BugStatus.Fixed;
        Equal("1,2", Shown(model));
        model.Search = "một";
        Equal("1", Shown(model));
        model.Search = "";
        Equal("1", Shown(model));
        Equal(3, model.Bugs.Count);
        Equal("Mọi trạng thái,Nháp,Mới,Đang sửa,Đã sửa,Đóng", string.Join(",", MainViewModel.Filters.Select(f => f.Label)));
    }

    private static void HiddenBugRevealed()
    {
        var model = WithBugs("một", "hai");
        model.Search = "hai";
        NewDraft(model);
        Equal("BUG-003", model.Selected!.Id);
        Equal("", model.Search);
        model.ShowListCommand.Execute(null);
        model.Search = "một";
        model.ShowQueueCommand.Execute(null);
        model.AddShot(Fake().Image);
        True(model.MoveToReport(model.Bugs[1], model.Queue.Picked), "phải thêm được");
        Equal("BUG-002", model.Selected!.Id);
        Equal("1,2,3", Shown(model));
    }

    private static void StatusSaved()
    {
        var model = WithBugs("một");
        model.Selected!.Status = BugStatus.Fixed;
        model.Flush();
        Equal(BugStatus.Fixed, Open().Selected!.Status);
    }

    private static void DuplicateBug()
    {
        var model = WithBugs("một", "hai");
        model.Selected = model.Bugs[0];
        Drag(model.ReportShots.Editor, Tool.Mask, 20, 20, 60, 50);
        var source = model.Selected!;
        source.Steps = "1. Mở";
        source.Severity = Severity.Critical;
        source.Status = BugStatus.Fixed;
        model.ShowListCommand.Execute(null);
        model.DuplicateCommand.Execute(null);
        var copy = model.Selected!;
        Equal("BUG-003", copy.Id);
        Equal(("một (bản sao)", "1. Mở", Severity.Critical, BugStatus.New), (copy.Title, copy.Steps, copy.Severity, copy.Status));
        Equal(BugStatus.Fixed, source.Status);
        True(model.HasNotice && !model.CanUndoRemove, "phải báo đã nhân bản");
        model.ReportShots.Editor.Undo();
        model.Flush();
        Equal(0, model.ReportShots.Items.Single().State.Marks.Length);
        Equal(1, ShotStore.List(ImagesOf("BUG-001")).Single().State.Marks.Length);
        Equal("một (bản sao)", Open().Bugs[^1].Title);
    }

    private static void DuplicateFails()
    {
        var model = WithBugs("một");
        using (new FileStream(ShotStore.List(ImagesOf("BUG-001")).Single().Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            model.DuplicateCommand.Execute(null);
        Equal(1, model.Bugs.Count);
        True(model.Notice.StartsWith("Không tạo được mục mới"), "phải báo lỗi");
        Equal(1, Directory.GetDirectories(Path.Combine(_root, "data", "report", "bugs")).Length);
    }

    private static void RemoveAndUndoBug()
    {
        var model = WithBugs("một", "hai", "ba");
        var bug = model.Bugs[1];
        model.Selected = bug;
        bug.Actual = "vừa gõ";
        model.RemoveCommand.Execute(null);
        Equal("1,3", Shown(model));
        Equal("BUG-003", model.Selected!.Id);
        True(model.CanUndoRemove, "phải hoàn tác được");
        Equal(2, Open().Bugs.Count);
        model.UndoRemoveCommand.Execute(null);
        Equal("1,2,3", Shown(model));
        True(model.Selected == bug && !model.HasNotice, "phải chọn lại lỗi vừa khôi phục");
        Equal("vừa gõ", Open().Bugs[1].Actual);
        Equal(1, ShotStore.List(ImagesOf("BUG-002")).Count);
        bug.Actual = "sửa tiếp";
        model.Flush();
        Equal("sửa tiếp", Open().Bugs[1].Actual);

        foreach (var _ in Enumerable.Range(0, 3)) model.RemoveCommand.Execute(null);
        True(model.IsEmpty && model.Selected is null && !model.HasNoMatch, "xoá hết thì danh sách trống");
        model.ShowQueueCommand.Execute(null);
        True(!model.CanUndoRemove, "rời màn hình thì hết hoàn tác");
        Equal(3, Directory.GetDirectories(Path.Combine(_root, "data", "report", "deleted")).Length);
    }

    private static void DeletedIdNotReused()
    {
        var model = WithBugs("một", "hai");
        model.RemoveCommand.Execute(null);
        NewDraft(model);
        Equal("BUG-003", model.Selected!.Id);
    }

    private static void RemoveBugFails()
    {
        var model = WithBugs("một");
        using (new FileStream(Path.Combine(_root, "data", "report", "bugs", "BUG-001", "giữ.txt"), FileMode.Create, FileAccess.Write, FileShare.None))
            model.RemoveCommand.Execute(null);
        Equal(1, model.Bugs.Count);
        True(model.Notice.StartsWith("Không xoá được") && !model.CanUndoRemove, "phải báo lỗi");
        model.Selected!.Title = "vẫn lưu được";
        True(model.Flush(), "phải lưu được");
        model.RemoveCommand.Execute(null);
        True(model.IsEmpty, "hết khoá thì xoá được");
    }

    private static void RemoveWhileReading()
    {
        var model = WithBugs("một");
        var file = new FileStream(ShotStore.List(ImagesOf("BUG-001")).Single().Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var release = Task.Run(async () => { await Task.Delay(120); file.Dispose(); });
        model.RemoveCommand.Execute(null);
        release.Wait();
        True(model.IsEmpty, "phải chờ đọc xong rồi xoá");
    }

    private static void CopyReport()
    {
        var model = WithBugs("Sai <tổng> & 合計");
        DataObject? got = null;
        model.PutOnClipboard = data => got = data;
        model.Selected!.Steps = "1. Mở\r\n2. Bấm";
        Drag(model.ReportShots.Editor, Tool.Mask, 40, 30, 90, 60);
        CropTo(model.ReportShots.Editor, 30, 20, 130, 80);
        model.CopyCommand.Execute(null);
        var text = (string)got!.GetData(DataFormats.UnicodeText)!;
        foreach (var part in new[] { "[BUG-001] Sai <tổng> & 合計", "Mức độ: Nhẹ", "Trạng thái: Mới", "1. Mở\r\n2. Bấm", "Môi trường: Windows" })
            True(text.Contains(part), $"thiếu \"{part}\"");
        var html = (string)got.GetData(DataFormats.Html)!;
        True(html.Contains("&lt;t") && html.Contains("1. M") && html.Contains("<br>2. B"), "HTML phải mã hoá ký tự và xuống dòng");
        var frame = PngIn(html);
        Equal((100, 60), (frame.PixelWidth, frame.PixelHeight));
        var pixels = new byte[100 * 60 * 4];
        new FormatConvertedBitmap(frame, System.Windows.Media.PixelFormats.Bgra32, null, 0).CopyPixels(pixels, 400, 0);
        for (var y = 10; y < 40; y++)
            for (var x = 10; x < 60; x++)
                Equal((0x9B, 0x91, 0x8A), (pixels[y * 400 + x * 4], pixels[y * 400 + x * 4 + 1], pixels[y * 400 + x * 4 + 2]));
        // Ảnh giả ghi toạ độ vào màu, nên kiểm được phần cắt không lệch điểm nào
        Equal((39, 29), (pixels[9 * 400 + 9 * 4], pixels[9 * 400 + 9 * 4 + 1]));

        model.ShowListCommand.Execute(null);
        model.CopyCommand.Execute(null);
        Equal(100, PngIn((string)got.GetData(DataFormats.Html)!).PixelWidth);
        Equal("Đã sao chép BUG-001 kèm 1 ảnh", model.Notice);
    }

    private static BitmapFrame PngIn(string html)
    {
        var data = Regex.Matches(html, "base64,([^\"]+)\"").Single().Groups[1].Value;
        return BitmapFrame.Create(new MemoryStream(Convert.FromBase64String(data)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
    }

    private static void CopyProblems()
    {
        var model = WithBugs("một");
        DataObject? got = null;
        model.PutOnClipboard = data => got = data;
        File.WriteAllText(ShotStore.List(ImagesOf("BUG-001")).Single().EditPath, "{");
        model = Open();
        model.PutOnClipboard = data => got = data;
        model.CopyCommand.Execute(null);
        True(!((string)got!.GetData(DataFormats.Html)!).Contains("<img"), "không được gửi ảnh có thể thiếu vùng che");
        True(model.Notice.Contains("Bỏ qua 1 ảnh"), "phải báo ảnh bị bỏ");
        model.PutOnClipboard = _ => throw new COMException("bận");
        model.CopyCommand.Execute(null);
        True(model.Notice.StartsWith("Chưa sao chép được"), "phải báo clipboard bận");
    }

    private static void HtmlOffsets()
    {
        var bytes = Encoding.UTF8.GetBytes(ReportCopy.WrapHtml("<p>Lỗi 合計</p>"));
        var head = Encoding.UTF8.GetString(bytes);
        int At(string name) => int.Parse(Regex.Match(head, name + ":(\\d+)").Groups[1].Value);
        Equal("<p>Lỗi 合計</p>", Encoding.UTF8.GetString(bytes[At("StartFragment")..At("EndFragment")]));
        True(Encoding.UTF8.GetString(bytes[At("StartHTML")..At("EndHTML")]).StartsWith("<html>"), "StartHTML sai");
        Equal(bytes.Length, At("EndHTML"));
    }

    private static void CopyKeepsBackupMask()
    {
        var model = WithShots(1);
        Drag(model.Queue.Editor, Tool.Mask, 20, 20, 60, 50);
        model.Flush();
        model.Queue.Selected!.Title = "x";
        model.Flush();
        File.WriteAllText(model.Queue.Selected.EditPath, "{");
        var again = Open();
        again.WriteReportCommand.Execute(null);
        var shot = again.ReportShots.Items.Single();
        True(!shot.EditUnreadable && shot.State.Marks.Single().Kind == MarkKind.Mask, "vùng che phải còn");
    }

    private static void PreviewShown()
    {
        var model = WithBugs("một");
        Equal(200, model.Selected!.Preview!.Image!.Width);
        File.WriteAllText(ShotStore.List(ImagesOf("BUG-001")).Single().EditPath, "{");
        True(Open().Selected!.Preview!.Image is null, "mất vùng che thì không hiện ảnh gốc");
        Directory.Delete(ImagesOf("BUG-001"), recursive: true);
        True(Open().Selected!.Preview!.Image is null, "chưa có ảnh");
    }

    private static void PreviewFollowsEdit()
    {
        var model = WithBugs("một", "hai");
        var bug = model.Selected!;
        var raised = 0;
        bug.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(BugItem.Preview)) raised++; };
        model.Selected = model.Bugs[0];
        model.Selected = bug;
        Equal(0, raised);
        Drag(model.ReportShots.Editor, Tool.Mask, 20, 20, 60, 50);
        model.Selected = model.Bugs[0];
        Equal(1, raised);
        Equal(MarkKind.Mask, bug.Preview!.State.Marks.Single().Kind);
        model.Selected = bug;
        model.ReportShots.Remove(model.ReportShots.Items.Single());
        model.Flush();
        True(bug.Preview!.Image is null, "xoá ảnh thì ảnh nhỏ cũng hết");
    }

    private static void SelectOpensShots()
    {
        var model = WithBugs("một", "hai");
        NewShotIn(model, model.Bugs[0]);
        Equal(("BUG-001", 2), (model.Selected!.Id, model.ReportShots.Items.Count));
        Drag(model.ReportShots.Editor, Tool.Mask, 20, 20, 60, 50);
        model.Selected = model.Bugs[1];
        Equal(1, model.ReportShots.Items.Count);
        Equal(0, model.ReportShots.Items[0].State.Marks.Length);
        Equal(1, ShotStore.List(ImagesOf("BUG-001"))[1].State.Marks.Length);
        model.Search = "không có";
        True(model.ReportShots.IsEmpty && !model.ReportShots.HasSelected, "không chọn lỗi thì không còn ảnh");
        model.Search = "";
        Equal(("BUG-001", 2), (model.Selected!.Id, model.ReportShots.Items.Count));
    }

    private static void ShotsGoToWritingOnly()
    {
        var model = WithBugs("một", "hai");
        Equal("Đã đưa ảnh vào Kho media", model.AddShot(Fake().Image).Text);
        NewShotIn(model, model.Bugs[1]);
        Equal(2, model.ReportShots.Items.Count);
        Equal("Đã đưa ảnh vào Kho media", model.AddShot(Fake().Image).Text);
        Equal((2, 2), (model.ReportShots.Items.Count, model.Queue.Items.Count));
    }

    private static void CaptureIsPrimary()
    {
        var model = Open();
        True(model.CaptureFirst, "chưa có lỗi");
        model.AddShot(Fake().Image);
        model.ShowQueueCommand.Execute(null);
        True(!model.CaptureFirst, "hàng chờ có ảnh thì nút chính là Viết báo cáo");
        model.WriteReportCommand.Execute(null);
        True(!model.CaptureFirst, "đang viết thì nút chính là Lưu báo cáo");
        model.RemoveCommand.Execute(null);
        True(model.CaptureFirst, "xoá hết lỗi");
    }

    private static string ImagesOf(string id) => Path.Combine(_root, "data", "report", "bugs", id, "images");

    private static void CancelDraft()
    {
        var model = WithBugs("một");
        NewDraft(model);
        Drag(model.ReportShots.Editor, Tool.Mask, 20, 20, 60, 50);
        NewShotIn(model, model.Selected!);
        var bug = model.Selected!;
        bug.Actual = "vừa gõ";
        model.ShowQueueCommand.Execute(null);
        model.AddShot(Fake().Image);
        var waiting = model.Queue.Items.Single();
        waiting.IsTicked = true;
        model.ShowListCommand.Execute(null);

        model.CancelReport();
        True(model.IsQueue, "phải mở Kho media");
        Equal(3, model.Queue.Items.Count);
        True(model.Queue.Items[0] == waiting && waiting.IsTicked, "ảnh cũ trong hàng chờ không đổi, ảnh trả về xuống cuối");
        True(model.Queue.Selected == model.Queue.Items[1], "mở ảnh vừa trả về");
        Equal(MarkKind.Mask, model.Queue.Items[1].State.Marks.Single().Kind);
        Equal("Đã huỷ BUG-002, 2 ảnh về lại Kho media", model.Notice);
        Equal("1", Shown(model));
        var again = Open();
        Equal((1, 3), (again.Bugs.Count, again.Queue.Items.Count));
        Equal(MarkKind.Mask, again.Queue.Items[1].State.Marks.Single().Kind);

        True(model.CanUndoRemove, "phải hoàn tác được");
        model.UndoRemoveCommand.Execute(null);
        True(model.IsList && model.Selected == bug && !model.HasNotice, "phải mở lại báo cáo");
        Equal((2, 1), (model.ReportShots.Items.Count, model.Queue.Items.Count));
        Equal(1, model.ReportShots.Items[0].State.Marks.Length);
        again = Open();
        Equal(("vừa gõ", 1), (again.Bugs[^1].Actual, again.Queue.Items.Count));

        // Dùng ảnh vừa trả về viết báo cáo khác thì không còn hoàn tác, để ảnh không bị rút khỏi báo cáo mới
        model.CancelReport();
        model.WriteReportCommand.Execute(null);
        True(!model.CanUndoRemove && model.Selected!.Id == "BUG-003", "hết hoàn tác khi đã viết tiếp");
    }

    private static void CancelRules()
    {
        var model = Open();
        NewDraft(model);
        True(!model.HasDraftText, "bước 1 để sẵn không tính là đã gõ");
        model.Selected!.Steps = "1. Mở";
        True(model.HasDraftText, "đã gõ bước");
        model.Selected.Steps = "";
        model.Selected.Title = "Sai tiền";
        True(model.HasDraftText, "đã gõ tiêu đề");
        model.ReportShots.Items[0].Title = "Sai tiền";
        True(!model.HasDraftText, "tiêu đề lấy từ tên ảnh thì không mất gì");
        // Mục đã có nội dung vẫn huỷ được: mọi mục còn ở máy cho tới khi lưu báo cáo
        Equal(BugStatus.New, model.Selected.Status);
        model.CancelReport();
        Equal((0, 1), (model.Bugs.Count, model.Queue.Items.Count));
        model.UndoRemoveCommand.Execute(null);
        Equal((1, 0), (model.Bugs.Count, model.Queue.Items.Count));

        NewDraft(model);
        model.ReportShots.RemoveCommand.Execute(model.ReportShots.Items[0]);
        model.CancelReport();
        True(model.IsList && model.Queue.IsEmpty && model.Notice == "Đã huỷ BUG-002", "không còn ảnh thì ở lại danh sách");
        model.UndoRemoveCommand.Execute(null);
        Equal("1,2", Shown(model));
    }

    private static void CancelFails()
    {
        var model = Open();
        NewDraft(model);
        NewShotIn(model, model.Selected!);
        var queue = Path.Combine(_root, "data", "queue");
        using (new FileStream(model.ReportShots.Items[1].Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) model.CancelReport();
        True(model.IsList && model.Notice.StartsWith("Không huỷ được BUG-001") && !model.CanUndoRemove, "phải báo lỗi");
        Equal((1, 2, 0), (model.Bugs.Count, model.ReportShots.Items.Count, Directory.GetFiles(queue).Length));

        // Chép xong ảnh nhưng không chuyển được thư mục báo cáo thì cũng phải dọn bản chép
        using (new FileStream(Path.Combine(_root, "data", "report", "bugs", "BUG-001", "giữ.txt"), FileMode.Create, FileAccess.Write, FileShare.None)) model.CancelReport();
        Equal((1, 2, 0), (model.Bugs.Count, model.ReportShots.Items.Count, Directory.GetFiles(queue).Length));
        model.CancelReport();
        Equal((0, 2), (model.Bugs.Count, model.Queue.Items.Count));
    }

    private static string Names(ShotListViewModel list) => string.Join("|", list.Items.Select(s => s.Name));

    private static void ReorderReport()
    {
        var model = Open();
        NewDraft(model);
        NewShotIn(model, model.Selected!);
        NewShotIn(model, model.Selected!);
        var bug = model.Selected!;
        var shots = model.ReportShots;
        shots.Items[2].Title = "ba";
        var first = shots.Items[0];
        shots.Selected = first;
        Drag(shots.Editor, Tool.Mask, 20, 20, 60, 50);

        shots.Move(shots.Items[2], 0);
        Equal("ba|Ảnh 2|Ảnh 3", Names(shots));
        True(shots.Selected == shots.Items[0] && shots.Items[1] == first, "giữ ảnh vừa kéo đang mở");
        shots.Move(shots.Items[0], 0);
        shots.Move(first, 99);
        Equal("ba|Ảnh 2|Ảnh 3", Names(shots));
        True(shots.Items[2] == first, "kéo quá cuối thì nằm cuối");
        model.Flush();
        True(bug.Preview!.State.Marks.Length == 0, "ảnh nhỏ ở danh sách là ảnh đầu mới");

        // Mở lại là vào Kho media; ảnh của mục chỉ mở khi sang Báo cáo đang sửa
        var again = Open();
        again.ShowListCommand.Execute(null);
        again.Selected = again.Bugs[0];
        Equal("ba|Ảnh 2|Ảnh 3", Names(again.ReportShots));
        Equal(1, again.ReportShots.Items[2].State.Marks.Length);
        Equal("ba", ShotStore.List(ImagesOf("BUG-001"))[0].Title);

        // Tạo mục mới theo đúng thứ tự đã xếp
        model.DuplicateCommand.Execute(null);
        Equal("ba|Ảnh 2|Ảnh 3", Names(model.ReportShots));
        Equal(1, model.ReportShots.Items[2].State.Marks.Length);

        // Ảnh chụp thêm luôn xuống cuối
        model.Selected = bug;
        model.ShowShot(model.ReportShots.Items[0]);
        NewShotIn(model, bug);
        Equal("ba|Ảnh 2|Ảnh 3|Ảnh 4", Names(model.ReportShots));
        again = Open();
        again.ShowListCommand.Execute(null);
        again.Selected = again.Bugs.Single(b => b.Id == bug.Id);
        Equal("ba|Ảnh 2|Ảnh 3|Ảnh 4", Names(again.ReportShots));
    }

    private static void ReorderQueue()
    {
        var model = Open();
        model.ShowQueueCommand.Execute(null);
        for (var i = 0; i < 4; i++) model.AddShot(Fake().Image);
        var queue = model.Queue;
        var (a, b, c, d) = (queue.Items[0], queue.Items[1], queue.Items[2], queue.Items[3]);
        queue.Move(d, 0);
        queue.Move(b, 3);
        True(queue.Items.SequenceEqual([d, a, c, b]), "thứ tự sau khi kéo");
        Equal("Ảnh 1|Ảnh 2|Ảnh 3|Ảnh 4", Names(queue));

        // Xoá rồi đổi chỗ trong lúc còn hoàn tác: mở lại vẫn đúng
        queue.RemoveCommand.Execute(a);
        queue.Move(b, 0);
        queue.UndoRemoveCommand.Execute(null);
        True(queue.Items.SequenceEqual([b, a, d, c]), "hoàn tác về đúng chỗ");
        Equal(4, Open().Queue.Items.Count);
        True(Open().Queue.Items.Select(s => s.Path).SequenceEqual(queue.Items.Select(s => s.Path)), "mở lại vẫn đúng thứ tự");

        c.IsTicked = true;
        b.IsTicked = true;
        model.WriteReportCommand.Execute(null);
        True(model.ReportShots.Items.Select(s => s.Taken).SequenceEqual([b.Taken, c.Taken]), "báo cáo theo thứ tự hàng chờ");
        True(model.Queue.Items.SequenceEqual([a, d]), "hàng chờ còn lại giữ thứ tự");
        Equal(2, Open().Queue.Items.Count);
        True(Open().Queue.Items[0].Path == a.Path, "hàng chờ mở lại vẫn đúng");

        // Thêm vào lỗi đã có: ảnh mới xuống cuối báo cáo
        var bug = model.Selected!;
        model.ShowQueueCommand.Execute(null);
        True(model.MoveToReport(bug, [d]), "phải thêm được");
        True(model.ReportShots.Items.Select(s => s.Taken).SequenceEqual([b.Taken, c.Taken, d.Taken]), "ảnh thêm vào cuối");
    }

    private static void OrderFileBroken()
    {
        var model = Open();
        model.ShowQueueCommand.Execute(null);
        for (var i = 0; i < 3; i++) model.AddShot(Fake().Image);
        var times = model.Queue.Items.Select(s => s.Taken).ToList();
        model.Queue.Move(model.Queue.Items[2], 0);
        var order = Path.Combine(_root, "data", "queue", "order.json");
        File.WriteAllText(order, "{");
        File.Delete(order + ".bak");
        True(Open().Queue.Items.Select(s => s.Taken).SequenceEqual(times), "hỏng thì về thứ tự chụp");
        File.WriteAllText(order, "[\"không có.png\", null, \"" + Path.GetFileName(model.Queue.Items[2].Path) + "\"]");
        Equal(times[1], Open().Queue.Items[0].Taken);
        File.Delete(order);
        Equal(3, Open().Queue.Items.Count);
        using (new FileStream(order, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            model.Queue.Move(model.Queue.Items[0], 2);
            True(model.Message.StartsWith("Không lưu được thứ tự ảnh"), "báo khi không lưu được");
        }
    }

    private static void ReorderBugs()
    {
        var model = WithBugs("một", "hai", "ba");
        True(model.CanReorderBugs, "từ hai lỗi thì kéo được");
        Equal("1,2,3", Shown(model));
        model.MoveBug(model.Bugs[2], 0);
        Equal("3,1,2", Shown(model));
        True(model.Selected!.Id == "BUG-003", "giữ lỗi vừa kéo đang chọn");
        Equal("BUG-001,BUG-002,BUG-003", string.Join(",", model.Bugs.Select(b => b.Code)));
        Equal("ba", model.Bugs[0].Title);
        model.MoveBug(model.Bugs[0], 99);
        Equal("1,2,3", Shown(model));
        model.MoveBug(model.Bugs[2], 0);
        Equal("3,1,2", Open().Bugs.Select(b => b.Id[^1]).Aggregate("", (s, c) => s.Length == 0 ? $"{c}" : $"{s},{c}"));

        // Đang tìm: chỉ thấy "hai" và "ba", kéo "hai" lên trước "ba"
        model.Search = "a";
        Equal("3,2", Shown(model));
        model.MoveBug(model.Bugs.Single(b => b.Id == "BUG-002"), 0);
        Equal("2,3", Shown(model));
        model.Search = "";
        Equal("2,3,1", Shown(model));
        model.Search = "một";
        True(!model.CanReorderBugs, "chỉ một lỗi đang hiện thì không kéo");
        model.Search = "";

        // Lỗi mới đứng trên cùng, cả khi mở lại
        NewDraft(model);
        model.Selected!.Title = "bốn";
        model.SaveCommand.Execute(null);
        Equal("2,3,1,4", Shown(model));
        True(model.Flush(), "phải lưu được");
        var store = new BugStore(Path.Combine(_root, "data", "report"));
        Equal("BUG-002,BUG-003,BUG-001,BUG-004", string.Join(",", store.LoadAll(out _).Select(b => b.Id)));

        // Xoá rồi hoàn tác vẫn về đúng chỗ
        model.Selected = model.Bugs.Single(b => b.Id == "BUG-002");
        model.RemoveCommand.Execute(null);
        model.UndoRemoveCommand.Execute(null);
        Equal("2,3,1,4", Shown(model));

        // Hỏng file thứ tự thì về thứ tự tạo
        var order = Path.Combine(_root, "data", "report", "bugs", "order.json");
        File.WriteAllText(order, "{");
        File.Delete(order + ".bak");
        Equal("1,2,3,4", Shown(Open()));
        using (new FileStream(order, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            model.MoveBug(model.Bugs[3], 0);
            True(model.Notice.StartsWith("Không lưu được thứ tự lỗi"), "báo khi không lưu được");
        }
    }

    private static string Codes(MainViewModel model) => string.Join(",", model.Bugs.Select(b => b.Code));

    private static void KindCodes()
    {
        var model = WithBugs("một", "hai", "ba");
        Equal("BUG-001,BUG-002,BUG-003", Codes(model));
        model.Bugs[1].Kind = ReportKind.Suggestion;
        Equal("BUG-001,SUG-001,BUG-002", Codes(model));
        model.Bugs[0].Kind = ReportKind.Suggestion;
        Equal("SUG-001,SUG-002,BUG-001", Codes(model));
        True(model.Flush(), "phải lưu được");
        var again = Open();
        Equal("SUG-001,SUG-002,BUG-001", Codes(again));
        Equal(ReportKind.Suggestion, again.Bugs[1].Kind);

        model.MoveBug(model.Bugs[2], 0);
        Equal("BUG-001,SUG-001,SUG-002", Codes(model));
        model.Search = "sug-002";
        Equal("hai", model.Selected!.Title);
        model.Search = "";
        model.Selected = model.Bugs[1];
        model.RemoveCommand.Execute(null);
        Equal("Đã xoá SUG-001", model.Notice);
        Equal("BUG-001,SUG-001", Codes(model));
        model.UndoRemoveCommand.Execute(null);
        Equal("BUG-001,SUG-001,SUG-002", Codes(model));

        // Tạo mục mới từ mục cải tiến thì cũng là cải tiến, xuống cuối
        model.Selected = model.Bugs[1];
        model.DuplicateCommand.Execute(null);
        Equal("BUG-001,SUG-001,SUG-002,SUG-003", Codes(model));
        Equal("Đã tạo SUG-003 từ SUG-001", model.Notice);
        Equal(("Báo lỗi", "Cải tiến"), (Labels.Of(ReportKind.Bug), Labels.Of(ReportKind.Suggestion)));
    }

    private static void ReportInfoRemembered()
    {
        // Máy 開発: giữ Bộ phận, Người đề xuất đã chọn khi mở lại
        MakeNameList("開発");
        var model = Open();
        var report = model.Report;
        Equal(("", "開発", "Phạm Dũng"), (report.Title, report.Department, report.Proposer));
        report.Title = "Màn hình đơn hàng";
        report.ToolName = "FEV Order";
        report.ToolCode = "FO";
        report.Department = "品証";
        report.Proposer = "Nguyễn An";
        Equal("Tên công cụ: FEV Order", model.ProjectName);
        True(model.Flush(), "phải lưu được");

        var again = Open();
        Equal(("Màn hình đơn hàng", "FEV Order", "FO", "品証", "Nguyễn An"), (again.Report.Title, again.Report.ToolName, again.Report.ToolCode, again.Report.Department, again.Report.Proposer));
        var settings = new SettingsStore(_root).Load();
        Equal(("FEV Order", "FO", "品証", "Nguyễn An"), (settings.LastToolName, settings.LastToolCode, settings.LastDepartment, settings.LastProposer));
        Equal("配,制分,開発,品証", string.Join(",", settings.Departments));
        Equal("FEV Order", string.Join(",", settings.ToolNames));

        // Báo cáo mới (chưa có thông tin) thì điền sẵn như lần trước, tiêu đề để trống
        File.Delete(Path.Combine(_root, "data", "report", "report.json"));
        File.Delete(Path.Combine(_root, "data", "report", "report.json.bak"));
        var fresh = Open();
        Equal(("", "FEV Order", "FO", "品証", "Nguyễn An"), (fresh.Report.Title, fresh.Report.ToolName, fresh.Report.ToolCode, fresh.Report.Department, fresh.Report.Proposer));

        // Đổi cài đặt không làm mất thông tin đã nhớ
        True(fresh.ApplySettings(fresh.Settings with { HotkeyVideo = "" }) is null, "phải lưu được");
        Equal("品証", new SettingsStore(_root).Load().LastDepartment);

        File.WriteAllText(Path.Combine(_root, "data", "report", "report.json"), "{");
        var broken = Open();
        Equal("FEV Order", broken.Report.ToolName);
        True(broken.Message.StartsWith("Không đọc được thông tin báo cáo"), "báo khi file hỏng");
    }

    private static void OldBugsKept()
    {
        var old = Path.Combine(_root, "data", "bugs", "BUG-001");
        Directory.CreateDirectory(old);
        File.WriteAllText(Path.Combine(old, "report.json"), "{\"Id\":\"BUG-001\",\"CreatedAt\":\"2026-12-01T10:00:00+07:00\",\"Environment\":{\"Windows\":\"Windows 11\",\"Display\":\"1920 × 1080\",\"AppName\":\"FEV\",\"AppVersion\":\"1.0\"},\"Title\":\"lỗi cũ\"}");
        var model = Open();
        True(model.Bugs.Count == 0 && model.IsEmpty, "không mở lỗi của bản cũ");
        NewDraft(model);
        True(Directory.Exists(Path.Combine(_root, "data", "report", "bugs", model.Selected!.Id)), "mục mới ở thư mục report");
        Equal("lỗi cũ", JsonFile.Read<BugItem>(Path.Combine(old, "report.json")).Title);
        Equal(Environment.MachineName, model.Selected.Environment.Machine);
        Equal("", JsonFile.Read<BugItem>(Path.Combine(old, "report.json")).Environment.Machine);
        model.Selected.Title = "mới";
        var text = (string)ReportCopy.Build(model.Selected, [], out _).GetData(DataFormats.UnicodeText);
        True(text.Contains($"Tên máy: {Environment.MachineName}") && text.Contains("[BUG-001] mới"), "sao chép có mã và tên máy");
    }
}
