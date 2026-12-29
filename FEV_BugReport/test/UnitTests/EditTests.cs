using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fev.BugReport.Capture;
using Fev.BugReport.Editing;
using Fev.BugReport.Models;
using Fev.BugReport.ViewModels;

internal static partial class Program
{
    private static readonly (string Name, Action Run)[] EditTests =
    [
        ("Vẽ khung, mũi tên; kéo quá ngắn thì bỏ qua", DrawShapes),
        ("Số tự tăng và tự đánh lại khi xoá", Numbers),
        ("Gõ, sửa, bỏ và xoá chữ trên ảnh", Typing),
        ("Chọn hình nhỏ nhất, di chuyển, xoá, hoàn tác nhiều bước", PickMoveDelete),
        ("Cắt ảnh giữ đúng vị trí hình, cắt lại và hoàn tác được", CropAndUndo),
        ("Vùng che phủ kín điểm ảnh, ảnh gốc không đổi", MaskCovers),
        ("Phần sửa và hoàn tác còn sau khi mở lại", EditsSurvive),
        ("Làm lại bước đã hoàn tác, còn sau khi mở lại", RedoSteps),
        ("Đang gõ chữ mà chụp thêm thì chữ vào đúng ảnh cũ", TypingWhileCapture),
        ("Xoá ảnh, hoàn tác, và xoá hẳn file khi hết hạn", RemoveShot),
        ("Gom nhiều ảnh vào một báo cáo, giữ phần sửa", WriteFromTicked),
        ("Thêm ảnh vào lỗi đã có", AddToExistingBug),
        ("Chuyển ảnh thất bại thì hàng chờ còn nguyên", MoveFails),
        ("Phần sửa hỏng: dùng bản .bak, hỏng cả hai thì báo", BrokenEdit),
        ("Sửa ngay mở đúng báo cáo dù đã chọn lỗi khác", OpenRightReport),
        ("Chọn nhanh mọi hình cùng loại, bỏ hình ngoài phần đã cắt", PickByKind),
        ("Chọn nhiều hình: giữ Ctrl, kéo cả nhóm, xoá cả nhóm", PickMany),
        ("Thanh sửa chỉ dùng cho hình cùng loại, mỗi lần đổi là một bước hoàn tác", Restyle),
        ("Kéo góc, đầu mũi tên và góc chữ để đổi cỡ", ResizeMarks),
        ("Xem thử màu: chốt, bỏ, và đổi ảnh giữa chừng", PreviewColor),
        ("Che pixel: mất chi tiết, không đè lên vùng tô kín", PixelMask),
        ("Màu và cỡ còn sau khi mở lại, file cũ và màu hỏng vẫn che kín", StylesSurvive),
        ("Lấy màu một điểm trên ảnh màn hình", ColorOfPoint),
        ("Số: đổi màu, số bắt đầu, nối tiếp ảnh trước", NumberStartAndColor),
        ("Chữ: viền trắng, viền đen, không viền; file cũ vẫn đọc được", TextEdges),
        ("Khung cắt: chỉnh góc, cạnh, dời, huỷ, cắt cả ảnh là bỏ cắt", CropFrame),
        ("Đổi lớp: lên, xuống, trên cùng, dưới cùng; số không đổi; vùng che an toàn", LayerOrder),
        ("Ảnh bản cũ: vùng che đưa xuống đáy, vẽ y như cũ", OldLayers),
        ("Xuất ảnh JPG (hỏi nơi lưu) và sao chép ảnh, đã cắt và che", SaveAndCopyImage),
    ];

    private static void NewDraft(MainViewModel model)
    {
        model.ShowQueueCommand.Execute(null);
        model.AddShot(Fake().Image);
        model.WriteReportCommand.Execute(null);
    }

    private static void NewShotIn(MainViewModel model, BugItem bug)
    {
        model.ShowQueueCommand.Execute(null);
        model.AddShot(Fake().Image);
        True(model.MoveToReport(bug, model.Queue.Picked), "phải thêm được");
    }

    private static MainViewModel WithShots(int count)
    {
        var model = Open();
        for (var i = 0; i < count; i++) model.AddShot(Fake().Image);
        model.ShowQueueCommand.Execute(null);
        return model;
    }

    private static void Drag(ShotEditorModel editor, Tool tool, double x1, double y1, double x2, double y2)
    {
        editor.Tool = tool;
        editor.Down(new Point(x1, y1));
        editor.Move(new Point((x1 + x2) / 2, (y1 + y2) / 2));
        editor.Up(new Point(x2, y2));
    }

    private static void Click(ShotEditorModel editor, double x, double y)
    {
        editor.Down(new Point(x, y));
        editor.Up(new Point(x, y));
    }

    private static Mark[] Marks(MainViewModel model) => model.Queue.Selected!.State.Marks;

    private static void CropTo(ShotEditorModel editor, double x1, double y1, double x2, double y2)
    {
        Drag(editor, Tool.Crop, x1, y1, x2, y2);
        editor.ConfirmCrop();
    }

    private static void DrawShapes()
    {
        var model = WithShots(1);
        var editor = model.Queue.Editor;
        Drag(editor, Tool.Rect, 20, 20, 60, 50);
        Drag(editor, Tool.Arrow, 100, 100, 150, 60);
        Drag(editor, Tool.Rect, 10, 10, 13, 12);
        Equal(2, Marks(model).Length);
        Equal(new Mark(MarkKind.Rect, 20, 20, 60, 50), Marks(model)[0]);
        True(editor.Tool == Tool.Rect, "vẽ xong vẫn giữ công cụ để vẽ tiếp");
        Drag(editor, Tool.Rect, 150, 100, 900, 900);
        Equal((200.0, 120.0), (Marks(model)[2].X2, Marks(model)[2].Y2));
        editor.Down(new Point(5, 5));
        editor.Move(new Point(80, 80));
        Equal(4, editor.Shown.Marks.Length);
        editor.Cancel();
        editor.Up(new Point(80, 80));
        Equal(3, Marks(model).Length);
    }

    private static void Numbers()
    {
        var model = WithShots(1);
        var editor = model.Queue.Editor;
        editor.Tool = Tool.Number;
        Click(editor, 30, 30);
        Click(editor, 80, 30);
        Click(editor, 130, 30);
        editor.Tool = Tool.Pick;
        Click(editor, 30, 30);
        True(editor.CanDeleteMark, "phải chọn được số 1");
        editor.DeleteMark();
        // Số vẽ theo thứ tự còn lại, nên 80 giờ là số 1
        Equal("80,130", string.Join(",", Marks(model).Select(m => m.X1)));
    }

    private static void Typing()
    {
        var model = WithShots(1);
        var editor = model.Queue.Editor;
        editor.Tool = Tool.Text;
        Click(editor, 20, 30);
        editor.TypeText("  Sai ở đây 合計 ");
        editor.EndTyping(keep: true);
        Equal("Sai ở đây 合計", Marks(model).Single().Text);
        Equal(Tool.Pick, editor.Tool);

        Click(editor, 25, 35);
        True(editor.Typing is not null, "bấm lại vào chữ đang chọn thì sửa được");
        Equal("Sai ở đây 合計", editor.Typing!.Value.Text);
        editor.TypeText("khác");
        editor.EndTyping(keep: false);
        Equal("Sai ở đây 合計", Marks(model).Single().Text);

        Click(editor, 25, 35);
        editor.TypeText("Đúng");
        editor.EndTyping(keep: true);
        Equal("Đúng", Marks(model).Single().Text);
        Click(editor, 25, 35);
        editor.TypeText("");
        editor.EndTyping(keep: true);
        Equal(0, Marks(model).Length);
        editor.Undo();
        Equal("Đúng", Marks(model).Single().Text);

        editor.Tool = Tool.Text;
        Click(editor, 100, 100);
        editor.EndTyping(keep: true);
        Equal(1, Marks(model).Length);
    }

    private static void PickMoveDelete()
    {
        var model = WithShots(1);
        var editor = model.Queue.Editor;
        Drag(editor, Tool.Rect, 10, 10, 190, 110);
        Drag(editor, Tool.Rect, 80, 50, 110, 70);
        editor.Tool = Tool.Pick;
        Click(editor, 95, 60);
        Equal(80.0, editor.SelectedMark!.X1);
        Drag(editor, Tool.Pick, 95, 60, 105, 65);
        Equal(new Mark(MarkKind.Rect, 90, 55, 120, 75), Marks(model)[1]);
        editor.DeleteMark();
        Equal(1, Marks(model).Length);
        editor.Undo();
        editor.Undo();
        Equal(80.0, Marks(model)[1].X1);
        editor.Undo();
        editor.Undo();
        editor.Undo();
        Equal(0, Marks(model).Length);
    }

    private static void CropAndUndo()
    {
        var model = WithShots(1);
        var editor = model.Queue.Editor;
        Drag(editor, Tool.Rect, 60, 60, 90, 80);
        var shot = model.Queue.Selected!;
        Drag(editor, Tool.Crop, 150, 100, 50, 40);
        True(shot.State.Crop is null && editor.CropArea == new Rect(50, 40, 100, 60) && editor.Tool == Tool.Crop, "thả chuột chưa cắt, chờ xác nhận");
        editor.ConfirmCrop();
        Equal(new PixelRect(50, 40, 100, 60), shot.State.Crop);
        Equal(Tool.Pick, editor.Tool);
        Equal(new PixelRect(50, 40, 100, 60), ShotPainter.Visible(editor.Image!, shot.State));
        Equal(60.0, Marks(model)[0].X1);
        // Cắt lại tính trên cả ảnh gốc, nên nới rộng ra được
        CropTo(editor, 0, 0, 100, 80);
        Equal(new PixelRect(0, 0, 100, 80), shot.State.Crop);
        editor.Undo();
        editor.Undo();
        True(shot.State.Crop is null && Marks(model).Length == 1, "hoàn tác phải trả lại cả ảnh");
    }

    private static void MaskCovers()
    {
        var model = WithShots(1);
        var editor = model.Queue.Editor;
        var before = File.ReadAllBytes(model.Queue.Selected!.Path);
        Drag(editor, Tool.Mask, 40, 30, 90, 60);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen()) ShotPainter.Draw(context, editor.Image!, model.Queue.Selected.State);
        var picture = new RenderTargetBitmap(200, 120, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        var pixels = new byte[200 * 120 * 4];
        picture.CopyPixels(pixels, 800, 0);
        for (var y = 30; y < 60; y++)
            for (var x = 40; x < 90; x++)
                True(pixels[y * 800 + x * 4] == 0x9B && pixels[y * 800 + x * 4 + 1] == 0x91 && pixels[y * 800 + x * 4 + 2] == 0x8A, $"điểm ({x},{y}) chưa được che bằng màu xám");
        Equal(39, pixels[30 * 800 + 39 * 4]);
        True(model.Flush(), "phải lưu được");
        True(before.SequenceEqual(File.ReadAllBytes(model.Queue.Selected.Path)), "ảnh gốc không được đổi");
    }

    private static void EditsSurvive()
    {
        var model = WithShots(1);
        var editor = model.Queue.Editor;
        model.Queue.Selected!.Title = "Cột đơn giá";
        Drag(editor, Tool.Rect, 20, 20, 60, 50);
        CropTo(editor, 10, 10, 110, 90);
        True(model.Flush(), "phải lưu được");
        var again = Open();
        var shot = again.Queue.Selected!;
        Equal("Cột đơn giá", shot.Name);
        Equal(new PixelRect(10, 10, 100, 80), shot.State.Crop);
        again.Queue.Editor.Undo();
        True(shot.State.Crop is null, "mở lại vẫn hoàn tác được");
        Equal(1, shot.State.Marks.Length);
    }

    private static void RedoSteps()
    {
        var model = WithShots(1);
        var editor = model.Queue.Editor;
        True(!editor.UndoCommand.CanExecute(null) && !editor.RedoCommand.CanExecute(null), "chưa sửa gì thì cả hai nút mờ");
        Drag(editor, Tool.Rect, 20, 20, 60, 50);
        CropTo(editor, 10, 10, 110, 90);
        editor.Undo();
        editor.Undo();
        True(!editor.UndoCommand.CanExecute(null) && editor.RedoCommand.CanExecute(null), "chỉ còn làm lại được");
        True(model.Flush(), "phải lưu được");

        var again = Open();
        var shot = again.Queue.Selected!;
        editor = again.Queue.Editor;
        editor.Redo();
        Equal((1, true), (shot.State.Marks.Length, shot.State.Crop is null));
        editor.Redo();
        Equal(new PixelRect(10, 10, 100, 80), shot.State.Crop);
        editor.Redo();
        editor.Undo();
        True(shot.State.Crop is null, "làm lại rồi vẫn hoàn tác được");
        Drag(editor, Tool.Mask, 70, 60, 100, 80);
        True(!editor.RedoCommand.CanExecute(null), "sửa mới thì bỏ các bước làm lại");

        // File của bản trước không có phần Redo
        File.WriteAllText(shot.EditPath, "{\"Title\":\"cũ\",\"State\":{\"Crop\":null,\"Marks\":[]},\"History\":[]}");
        var old = Open().Queue.Selected!;
        True(!old.EditUnreadable && old.Title == "cũ" && !old.CanRedo, "phải đọc được file cũ");
    }

    private static void TypingWhileCapture()
    {
        var model = WithShots(1);
        var first = model.Queue.Selected!;
        model.Queue.Editor.Tool = Tool.Text;
        Click(model.Queue.Editor, 20, 20);
        model.Queue.Editor.TypeText("dở dang");
        model.AddShot(Fake().Image);
        Equal("dở dang", first.State.Marks.Single().Text);
        Equal(0, Marks(model).Length);
    }

    private static void RemoveShot()
    {
        var model = WithShots(3);
        var queue = model.Queue;
        var second = queue.Items[1];
        queue.Selected = second;
        Drag(queue.Editor, Tool.Rect, 20, 20, 60, 50);
        model.Flush();
        queue.RemoveCommand.Execute(second);
        Equal("Kho media (2)", model.QueueTitle);
        Equal("Ảnh 2", queue.Selected!.Name);
        True(File.Exists(second.Path), "còn hoàn tác được thì chưa xoá file");
        queue.UndoRemoveCommand.Execute(null);
        True(queue.Items[1] == second && queue.Selected == second && second.State.Marks.Length == 1, "phải về đúng chỗ cũ");
        queue.RemoveCommand.Execute(second);
        queue.RemoveCommand.Execute(queue.Items[0]);
        True(!File.Exists(second.Path) && !File.Exists(second.EditPath), "xoá ảnh khác thì ảnh trước bị xoá hẳn");
        model.ShowListCommand.Execute(null);
        True(!queue.HasRemoved, "rời màn hình thì hết hoàn tác");
        Equal(1, Directory.GetFiles(Path.Combine(_root, "data", "queue")).Length);
        queue.RemoveCommand.Execute(queue.Items[0]);
        True(queue.IsEmpty && queue.Selected is null, "xoá ảnh cuối cùng");
    }

    private static void WriteFromTicked()
    {
        var model = WithShots(3);
        var queue = model.Queue;
        queue.Selected = queue.Items[2];
        Drag(queue.Editor, Tool.Mask, 20, 20, 60, 50);
        queue.Items[2].Title = "Sai tổng tiền";
        queue.Items[0].IsTicked = queue.Items[2].IsTicked = true;
        Equal("Viết báo cáo (2)", queue.WriteLabel);
        Equal(("Đã chọn 2/3", (bool?)null), (queue.Note, queue.AllTicked));
        queue.AllTicked = true;
        True(queue.Items.All(s => s.IsTicked) && queue.AllTicked == true && queue.Note == "Đã chọn 3/3" && queue.WriteLabel == "Viết báo cáo (3)", "chọn tất cả");
        queue.AllTicked = false;
        True(queue.Items.All(s => !s.IsTicked) && queue.AllTicked == false && queue.Note == "Chọn tất cả (3)", "bỏ chọn tất cả");
        queue.Items[1].IsTicked = true;
        queue.AllTicked = false;
        True(queue.Items.All(s => s.IsTicked), "đang chọn một phần mà bấm ô (ô gửi false) thì chọn hết");
        queue.AllTicked = false;
        queue.Items[0].IsTicked = queue.Items[2].IsTicked = true;
        var taken = queue.Items[0].Taken;
        model.WriteReportCommand.Execute(null);
        True(model.IsList, "phải mở Báo cáo đang sửa");
        Equal("Sai tổng tiền", model.Selected!.Title);
        Equal(taken, model.Selected.CreatedAt.LocalDateTime);
        Equal(2, model.ReportShots.Items.Count);
        Equal(MarkKind.Mask, model.ReportShots.Items[1].State.Marks.Single().Kind);
        Equal("Kho media (1)", model.QueueTitle);
        Equal("Viết báo cáo", queue.WriteLabel);
        Equal(1, Directory.GetFiles(Path.Combine(_root, "data", "queue")).Length);
        model.ReportShots.Selected = model.ReportShots.Items[1];
        model.ReportShots.Editor.Undo();
        Equal(0, model.ReportShots.Items[1].State.Marks.Length);
    }

    private static void AddToExistingBug()
    {
        var model = Open();
        NewDraft(model);
        var bug = model.Selected!;
        model.ShowQueueCommand.Execute(null);
        model.AddShot(Fake().Image);
        True(model.MoveToReport(bug, model.Queue.Picked), "phải thêm được");
        Equal(2, model.ReportShots.Items.Count);
        True(model.ReportShots.Selected == model.ReportShots.Items[1], "phải mở ảnh vừa thêm");
        True(model.Queue.IsEmpty, "ảnh đã rời hàng chờ");
        Equal(1, model.Bugs.Count);
    }

    private static void MoveFails()
    {
        var model = WithShots(2);
        foreach (var shot in model.Queue.Items) shot.IsTicked = true;
        // Khoá ảnh thứ hai: ảnh đầu đã chép xong thì vẫn phải dọn lại
        using (new FileStream(model.Queue.Items[1].Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            model.WriteReportCommand.Execute(null);
        True(model.IsQueue, "phải ở lại hàng chờ");
        Equal(2, model.Queue.Items.Count);
        Equal(0, model.Bugs.Count);
        Equal(0, Directory.GetDirectories(Path.Combine(_root, "data", "report", "bugs")).Length);
        model.WriteReportCommand.Execute(null);
        Equal(2, model.ReportShots.Items.Count);
    }

    private static void BrokenEdit()
    {
        var model = WithShots(1);
        Drag(model.Queue.Editor, Tool.Mask, 20, 20, 60, 50);
        model.Flush();
        Drag(model.Queue.Editor, Tool.Rect, 20, 20, 60, 50);
        model.Flush();
        var path = model.Queue.Selected!.EditPath;
        File.WriteAllText(path, "{");
        var fromBackup = Open().Queue.Selected!;
        Equal(MarkKind.Mask, fromBackup.State.Marks.Single().Kind);
        True(!fromBackup.EditUnreadable, "đọc được bản .bak thì không báo");
        File.WriteAllText(path + ".bak", "{");
        var broken = Open();
        True(broken.Queue.Selected!.EditUnreadable && broken.Message.Contains("vùng che"), "phải báo khi có thể mất vùng che");
    }

    private static void OpenRightReport()
    {
        var model = Open();
        NewDraft(model);
        NewDraft(model);
        NewShotIn(model, model.Bugs[1]);
        var shot = model.ReportShots.Items[^1];
        model.Selected = model.Bugs[0];
        model.ShowQueueCommand.Execute(null);
        model.ShowShot(shot);
        Equal("BUG-002", model.Selected!.Id);
        Equal(shot!.Path, model.ReportShots.Selected!.Path);
    }

    private static void PickByKind()
    {
        var model = WithShots(1);
        var editor = model.Queue.Editor;
        True(!editor.PickCommands[MarkKind.Rect].CanExecute(null), "chưa có khung thì nút mờ");
        Drag(editor, Tool.Rect, 10, 10, 40, 30);
        Drag(editor, Tool.Mask, 60, 10, 90, 30);
        Drag(editor, Tool.Rect, 120, 60, 160, 90);
        var focused = 0;
        editor.FocusWanted += () => focused++;
        editor.PickCommands[MarkKind.Rect].Execute(null);
        Equal((Tool.Pick, 2, 1), (editor.Tool, editor.SelectedMarks.Length, focused));
        True(editor.SelectedMarks.All(m => m.Kind == MarkKind.Rect), "chỉ chọn khung");
        Equal("Xoá 2 khung đang chọn?", editor.DeleteQuestion);
        True(!editor.PickCommands[MarkKind.Text].CanExecute(null), "không có chữ thì nút mờ");
        CropTo(editor, 0, 0, 100, 50);
        editor.PickKind(MarkKind.Rect);
        Equal(10.0, editor.SelectedMark!.X1);
        Equal("Xoá khung đang chọn?", editor.DeleteQuestion);
        model.AddShot(Fake().Image);
        True(!editor.CanDeleteMark && editor.SelectedMarks.Length == 0, "sang ảnh khác thì bỏ chọn");
    }

    private static void PickMany()
    {
        var model = WithShots(1);
        var editor = model.Queue.Editor;
        Drag(editor, Tool.Rect, 10, 10, 40, 30);
        Drag(editor, Tool.Mask, 60, 10, 90, 30);
        Drag(editor, Tool.Rect, 120, 60, 160, 90);
        editor.Tool = Tool.Pick;
        Click(editor, 25, 20);
        editor.Down(new Point(75, 20), more: true);
        editor.Up(new Point(75, 20));
        Equal(2, editor.SelectedMarks.Length);
        Equal("Xoá 2 hình đang chọn?", editor.DeleteQuestion);
        Equal(0, editor.Grips.Length);
        Drag2(editor, 25, 20, 35, 25);
        // Vùng che nằm dưới cùng nên đứng đầu danh sách
        Equal((70.0, 20.0, 120.0), (Marks(model)[0].X1, Marks(model)[1].X1, Marks(model)[2].X1));
        Equal(2, editor.SelectedMarks.Length);
        editor.Down(new Point(80, 25), more: true);
        editor.Up(new Point(80, 25));
        Equal(MarkKind.Rect, editor.SelectedMark!.Kind);
        editor.PickKind(MarkKind.Rect);
        editor.DeleteMark();
        Equal(MarkKind.Mask, Marks(model).Single().Kind);
        editor.Undo();
        Equal(3, Marks(model).Length);
        editor.PickKind(MarkKind.Rect);
        Click(editor, 35, 25);
        Equal(1, editor.SelectedMarks.Length);
        Click(editor, 195, 5);
        Equal(0, editor.SelectedMarks.Length);
    }

    /// <summary>Kéo mà không đặt lại công cụ, để giữ các hình đang chọn.</summary>
    private static void Drag2(ShotEditorModel editor, double x1, double y1, double x2, double y2)
    {
        editor.Down(new Point(x1, y1));
        editor.Move(new Point(x2, y2));
        editor.Up(new Point(x2, y2));
    }

    private static void Restyle()
    {
        var model = WithShots(1);
        var editor = model.Queue.Editor;
        Drag(editor, Tool.Rect, 10, 10, 40, 30);
        Drag(editor, Tool.Rect, 120, 60, 160, 90);
        Drag(editor, Tool.Mask, 60, 10, 90, 30);
        editor.PickKind(MarkKind.Rect);
        Equal((MarkKind?)MarkKind.Rect, editor.StyleKind);
        editor.SetColor("#1F5FBF");
        editor.SetSize(2);
        True(Marks(model).Skip(1).All(m => m is { Color: "#1F5FBF", Size: 2 }) && Marks(model)[0] == new Mark(MarkKind.Mask, 60, 10, 90, 30, Color: "#8A919B"), "đổi cả hai khung, không đụng vùng che");
        editor.SetSize(2);
        editor.Undo();
        Equal(1.0, Marks(model)[1].Size);
        Equal("#1F5FBF", Marks(model)[1].Color);
        editor.Undo();
        Equal(new Mark(MarkKind.Rect, 10, 10, 40, 30), Marks(model)[1]);

        Click(editor, 25, 20);
        editor.Down(new Point(75, 20), more: true);
        True(editor.StyleKind is null, "khác loại thì không có thanh sửa");
        editor.SetColor("#1F5FBF");
        True(Marks(model).Skip(1).All(m => m.Color == "") && Marks(model)[0].Color == "#8A919B", "khác loại thì không đổi được");

        editor.PickKind(MarkKind.Mask);
        editor.SetPixel(true);
        True(Marks(model)[0].IsPixel, "đổi sang pixel");
        editor.SetColor("#FFFFFF");
        True(Marks(model)[0] is { IsPixel: false, Color: "#FFFFFF" }, "chọn màu thì thành tô kín");

        editor.Tool = Tool.Number;
        Click(editor, 100, 100);
        editor.Tool = Tool.Pick;
        Click(editor, 100, 100);
        True(editor.CanDeleteMark && editor.StyleKind == MarkKind.Number && editor.Grips.Length == 0, "số đổi được màu, không có điểm kéo");
    }

    private static void ResizeMarks()
    {
        var model = WithShots(1);
        var editor = model.Queue.Editor;
        // Vẽ ngược từ phải dưới lên trái trên, các góc vẫn phải đúng
        Drag(editor, Tool.Rect, 90, 70, 50, 40);
        editor.Tool = Tool.Pick;
        Click(editor, 70, 55);
        Equal(4, editor.Grips.Length);
        Drag2(editor, 95, 75, 115, 95);
        Equal(new Mark(MarkKind.Rect, 110, 90, 50, 40), Marks(model)[0]);
        Drag2(editor, 45, 95, 15, 85);
        Equal(new Mark(MarkKind.Rect, 110, 80, 20, 40), Marks(model)[0]);
        Drag2(editor, 115, 85, 24, 45);
        Equal(110.0, Marks(model)[0].X1);
        Drag2(editor, 115, 85, 900, 900);
        Equal((200.0, 120.0), (Marks(model)[0].X1, Marks(model)[0].Y1));
        // Góc nằm sát mép ảnh, điểm kéo ở ngoài ảnh: nhích nhẹ không được làm hình giật
        editor.Down(new Point(204, 124));
        Equal(200.0, editor.Shown.Marks[0].X1);
        editor.Up(new Point(204, 124));
        Equal(200.0, Marks(model)[0].X1);

        Drag(editor, Tool.Arrow, 100, 20, 150, 20);
        editor.Tool = Tool.Pick;
        Click(editor, 125, 20);
        Equal(MarkKind.Arrow, editor.SelectedMark!.Kind);
        Drag2(editor, 150, 20, 160, 35);
        Equal(new Mark(MarkKind.Arrow, 100, 20, 160, 35), Marks(model)[1]);
        Drag2(editor, 100, 20, 90, 10);
        Equal(new Mark(MarkKind.Arrow, 90, 10, 160, 35), Marks(model)[1]);

        editor.Tool = Tool.Text;
        Click(editor, 10, 10);
        editor.TypeText("ABC");
        editor.EndTyping(keep: true);
        Click(editor, 15, 20);
        editor.EndTyping(keep: false);
        editor.Tool = Tool.Pick;
        Click(editor, 15, 20);
        var grip = editor.Grips.Single();
        Drag2(editor, grip.X, grip.Y, 10 + (grip.X - 10) * 2, 10 + (grip.Y - 10) * 2);
        True(Math.Abs(Marks(model)[2].Size - 2) < 0.01, $"kéo gấp đôi thì chữ to gấp đôi, đang là {Marks(model)[2].Size}");
        editor.Undo();
        Equal(1.0, Marks(model)[2].Size);
    }

    private static void PreviewColor()
    {
        var model = WithShots(1);
        var editor = model.Queue.Editor;
        var first = model.Queue.Selected!;
        Drag(editor, Tool.Rect, 10, 10, 40, 30);
        editor.PickKind(MarkKind.Rect);
        editor.Preview("#111111");
        editor.Preview("#222222");
        Equal(("#222222", ""), (editor.Shown.Marks[0].Color, Marks(model)[0].Color));
        editor.EndPreview(keep: false);
        Equal(("", ""), (editor.Shown.Marks[0].Color, Marks(model)[0].Color));
        editor.Preview("#333333");
        editor.EndPreview(keep: true);
        Equal("#333333", Marks(model)[0].Color);
        editor.Undo();
        Equal("", Marks(model)[0].Color);
        editor.PickKind(MarkKind.Rect);
        editor.Preview("#444444");
        model.AddShot(Fake().Image);
        Equal("#444444", first.State.Marks[0].Color);
        editor.EndPreview(keep: true);
        Equal(0, Marks(model).Length);
    }

    private static byte[] Render(ShotImage image, ShotState state)
    {
        var picture = ShotPainter.Flatten(image, state);
        var pixels = new byte[picture.PixelWidth * picture.PixelHeight * 4];
        picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
        return pixels;
    }

    private static void PixelMask()
    {
        // Ảnh kẻ sọc đen trắng từng điểm, chi tiết nhỏ nhất có thể có
        var stripes = new byte[200 * 120 * 4];
        for (var i = 0; i < 200 * 120; i++) stripes[i * 4] = stripes[i * 4 + 1] = stripes[i * 4 + 2] = (byte)(i % 2 * 255);
        var bitmap = BitmapSource.Create(200, 120, 96, 96, PixelFormats.Bgr32, null, stripes, 800);
        bitmap.Freeze();
        var image = new ShotImage(bitmap, 200, 120);
        var pixels = Render(image, new ShotState(null, [new Mark(MarkKind.Mask, 40, 30, 90, 62, IsPixel: true)]));
        for (var y = 30; y < 62; y++)
            for (var x = 40; x < 90; x++)
                True(pixels[(y * 200 + x) * 4] is > 110 and < 145, $"điểm ({x},{y}) còn thấy sọc: {pixels[(y * 200 + x) * 4]}");
        Equal((0, 255), (pixels[(30 * 200 + 38) * 4], pixels[(30 * 200 + 39) * 4]));

        // Vùng pixel vẽ sau vẫn không được làm lộ ảnh dưới vùng tô kín
        pixels = Render(image, new ShotState(null, [new Mark(MarkKind.Mask, 40, 30, 90, 62), new Mark(MarkKind.Mask, 50, 40, 120, 80, IsPixel: true)]));
        Equal(0x2B, pixels[(50 * 200 + 60) * 4]);

        // Ảnh nhỏ trong danh sách có ít điểm ảnh hơn, vẫn phải che được
        var small = new ShotImage(new TransformedBitmap(bitmap, new ScaleTransform(0.25, 0.25)), 200, 120);
        True(Render(small, new ShotState(null, [new Mark(MarkKind.Mask, 199, 119, 200, 120, IsPixel: true), new Mark(MarkKind.Mask, 0, 0, 200, 120, IsPixel: true)])).Length > 0, "vùng rất nhỏ ở mép không được lỗi");
    }

    private static void StylesSurvive()
    {
        var model = WithShots(1);
        var editor = model.Queue.Editor;
        Drag(editor, Tool.Mask, 40, 30, 90, 60);
        editor.PickKind(MarkKind.Mask);
        editor.SetPixel(true);
        Drag(editor, Tool.Arrow, 100, 100, 150, 60);
        editor.PickKind(MarkKind.Arrow);
        editor.SetColor("#1E8E3E");
        editor.SetSize(0.5);
        True(model.Flush(), "phải lưu được");
        var shot = Open().Queue.Selected!;
        True(shot.State.Marks[0].IsPixel && shot.State.Marks[1] is { Color: "#1E8E3E", Size: 0.5 }, "phải còn kiểu và màu");

        File.WriteAllText(shot.EditPath, "{\"Title\":\"cũ\",\"State\":{\"Crop\":null,\"Marks\":[{\"Kind\":\"Mask\",\"X1\":40,\"Y1\":30,\"X2\":90,\"Y2\":60,\"Text\":\"\"}]},\"History\":[]}");
        var old = Open().Queue;
        Equal(new Mark(MarkKind.Mask, 40, 30, 90, 60), old.Selected!.State.Marks[0]);
        foreach (var color in new[] { "", "#00FFFFFF", "Transparent", "#12345", "#GGGGGG", null! })
        {
            var pixels = Render(old.Editor.Image!, new ShotState(null, [new Mark(MarkKind.Mask, 40, 30, 90, 60, Color: color)]));
            Equal(0x2B, pixels[(45 * 200 + 60) * 4]);
        }
        Equal(0xBF, Render(old.Editor.Image!, new ShotState(null, [new Mark(MarkKind.Mask, 40, 30, 90, 60, Color: "#1F5FBF")]))[(45 * 200 + 60) * 4]);
    }

    private static void ColorOfPoint()
    {
        var pixels = new byte[4 * 2 * 4];
        (pixels[24], pixels[25], pixels[26]) = (0x01, 0x02, 0xAB);
        var bitmap = BitmapSource.Create(4, 2, 96, 96, PixelFormats.Bgr32, null, pixels, 16);
        // Màn hình phụ nằm bên trái có toạ độ âm
        var snapshot = new Snapshot(bitmap, new PixelRect(-2, 10, 4, 2), [], []);
        Equal("#AB0201", snapshot.ColorAt(0, 11));
        Equal("#000000", snapshot.ColorAt(-2, 10));
        True(snapshot.ColorAt(2, 10) is null, "ngoài màn hình thì không có màu");
    }

    private static void NumberStartAndColor()
    {
        var model = WithShots(3);
        var queue = model.Queue;
        var editor = queue.Editor;
        queue.Selected = queue.Items[0];
        editor.Tool = Tool.Number;
        True(editor.ShowsNumberStart && editor.StyleKind is null && editor.ContinueNumber is null, "công cụ Số: có số bắt đầu, ảnh đầu không có gì để nối tiếp");
        Click(editor, 20, 20);
        Equal((MarkKind?)MarkKind.Number, editor.StyleKind);
        editor.SetColor("#1F5FBF");
        Click(editor, 60, 20);
        Click(editor, 100, 20);
        True(Marks(model).All(m => m.Color == "#1F5FBF"), "số mới cùng màu số vừa đặt");

        foreach (var start in new[] { 5, 6, 7 }) editor.SetNumberStart(start);
        Equal(7, queue.Selected!.State.NumberStart);
        editor.Undo();
        Equal((1, 3), (queue.Selected.State.NumberStart, Marks(model).Length));
        editor.SetNumberStart(0);
        True(!editor.RedoCommand.CanExecute(null) || queue.Selected.State.NumberStart == 1, "không xuống dưới 1");
        Equal(1, queue.Selected.State.NumberStart);
        editor.SetNumberStart(2);

        // Ảnh thứ hai không có số: ảnh thứ ba nối tiếp ảnh đầu
        queue.Selected = queue.Items[2];
        Equal((int?)5, editor.ContinueNumber);
        editor.SetNumberStart(editor.ContinueNumber!.Value);
        Click(editor, 30, 30);
        Equal(("", 5), (Marks(model)[0].Color, queue.Selected.State.NumberStart));
        queue.Selected = queue.Items[0];
        Equal((int?)null, editor.ContinueNumber);
        True(model.Flush(), "phải lưu được");
        var again = Open().Queue.Items;
        Equal((2, 1, 5), (again[0].State.NumberStart, again[1].State.NumberStart, again[2].State.NumberStart));
        Equal("#1F5FBF", again[0].State.Marks[2].Color);
    }

    private static void TextEdges()
    {
        var model = WithShots(1);
        var editor = model.Queue.Editor;
        editor.Tool = Tool.Text;
        Click(editor, 20, 20);
        editor.TypeText("Sai");
        editor.EndTyping(keep: true);
        Equal(TextEdge.White, Marks(model)[0].Edge);
        editor.PickKind(MarkKind.Text);
        editor.SetEdge(TextEdge.Black);
        Equal(TextEdge.Black, Marks(model)[0].Edge);
        editor.SetEdge(TextEdge.None);
        editor.Undo();
        Equal(TextEdge.Black, Marks(model)[0].Edge);
        var image = editor.Image!;
        var none = Render(image, new ShotState(null, [Marks(model)[0] with { Edge = TextEdge.None }]));
        var white = Render(image, new ShotState(null, [Marks(model)[0] with { Edge = TextEdge.White }]));
        True(!none.SequenceEqual(white), "viền trắng phải khác không viền");

        // File của bản cũ không có viền và số bắt đầu
        var path = model.Queue.Selected!.EditPath;
        True(model.Flush(), "phải lưu được");
        File.WriteAllText(path, "{\"Title\":\"\",\"State\":{\"Crop\":null,\"Marks\":[{\"Kind\":\"Text\",\"X1\":5,\"Y1\":5,\"Text\":\"cũ\"},{\"Kind\":\"Number\",\"X1\":50,\"Y1\":50}]},\"History\":[]}");
        var old = new Shot(model.Queue.Selected.Path);
        Equal((false, TextEdge.Auto, 1), (old.EditUnreadable, old.State.Marks[0].Edge, old.State.NumberStart));
    }

    private static void CropFrame()
    {
        var model = WithShots(1);
        var editor = model.Queue.Editor;
        var shot = model.Queue.Selected!;
        Drag(editor, Tool.Mask, 40, 30, 90, 60);
        editor.Tool = Tool.Mask;
        editor.Down(new Point(100, 70));
        editor.Move(new Point(140, 100));
        Equal("#8A919B", editor.Shown.Marks[^1].Color);
        editor.Up(new Point(140, 100));
        CropTo(editor, 50, 40, 150, 100);

        editor.Tool = Tool.Crop;
        True(editor.CropArea == new Rect(50, 40, 100, 60) && editor.Shown.Crop is null, "hiện lại khung cũ trên cả ảnh");
        void Pull(double x1, double y1, double x2, double y2)
        {
            editor.Down(new Point(x1, y1));
            editor.Move(new Point(x2, y2));
            editor.Up(new Point(x2, y2));
        }
        Pull(150, 100, 190, 115);
        Equal(new Rect(50, 40, 140, 75), editor.CropArea!.Value);
        Pull(100, 70, 80, 60);
        Equal(new Rect(30, 30, 140, 75), editor.CropArea!.Value);
        Pull(100, 30, 100, -50);
        Equal(new Rect(30, 0, 140, 105), editor.CropArea!.Value);
        Pull(30, 50, 400, 50);
        Equal(new Rect(160, 0, 10, 105), editor.CropArea!.Value);
        Pull(160, 50, 0, 50);
        Pull(100, 50, 400, 300);
        Equal(new Rect(30, 15, 170, 105), editor.CropArea!.Value);
        True(shot.State.Crop == new PixelRect(50, 40, 100, 60), "chưa xác nhận thì ảnh chưa đổi");

        editor.Down(new Point(5, 5));
        editor.Up(new Point(5, 5));
        True(editor.CropArea is null, "bấm ra ngoài khung mà không kéo thì không còn khung");
        editor.ConfirmCrop();
        Equal(new PixelRect(50, 40, 100, 60), shot.State.Crop);
        editor.CancelCrop();
        True(editor.Tool == Tool.Pick && shot.State.Crop == new PixelRect(50, 40, 100, 60), "huỷ thì ảnh giữ nguyên");

        editor.Tool = Tool.Crop;
        editor.Down(new Point(150, 100));
        editor.Move(new Point(180, 110));
        True(editor.IsCropDragging, "đang kéo");
        editor.Cancel();
        True(editor.CropArea == new Rect(50, 40, 100, 60) && !editor.IsCropDragging, "mất chuột thì trả khung cũ");

        Pull(0, 0, 200, 120);
        editor.ConfirmCrop();
        True(shot.State.Crop is null && editor.Tool == Tool.Pick, "cắt cả ảnh là bỏ cắt");
        editor.Undo();
        Equal(new PixelRect(50, 40, 100, 60), shot.State.Crop);
        editor.Undo();
        editor.Undo();
        True(shot.State.Crop is null && Marks(model).Length == 1, "hoàn tác từng bước");
    }

    private static void LayerOrder()
    {
        var model = WithShots(1);
        var editor = model.Queue.Editor;
        var shot = model.Queue.Selected!;
        True(shot.State.Layered, "ảnh mới vẽ theo lớp");
        Drag(editor, Tool.Rect, 20, 20, 80, 60);
        Drag(editor, Tool.Arrow, 30, 90, 150, 40);
        Drag(editor, Tool.Mask, 40, 30, 120, 70);
        Equal("Mask,Rect,Arrow", string.Join(",", Marks(model).Select(m => m.Kind)));
        editor.PickKind(MarkKind.Mask);
        True(editor.ShowsLayer && editor.CanRaise && !editor.CanLower, "vùng che mới nằm dưới cùng");

        editor.MoveLayer(LayerMove.Up);
        Equal("Rect,Mask,Arrow", string.Join(",", Marks(model).Select(m => m.Kind)));
        Equal(MarkKind.Mask, editor.SelectedMark!.Kind);
        editor.MoveLayer(LayerMove.Top);
        Equal("Rect,Arrow,Mask", string.Join(",", Marks(model).Select(m => m.Kind)));
        True(!editor.CanRaise && editor.CanLower, "trên cùng thì không lên được nữa");
        var pixels = Render(editor.Image!, shot.State);
        Equal(0x9B, pixels[(60 * 200 + 50) * 4]);
        editor.MoveLayer(LayerMove.Bottom);
        Equal("Mask,Rect,Arrow", string.Join(",", Marks(model).Select(m => m.Kind)));
        editor.MoveLayer(LayerMove.Down);
        Equal("Mask,Rect,Arrow", string.Join(",", Marks(model).Select(m => m.Kind)));
        editor.Undo();
        Equal("Rect,Arrow,Mask", string.Join(",", Marks(model).Select(m => m.Kind)));

        // Chọn nhiều hình khác loại: đổi lớp cùng nhau, giữ thứ tự giữa chúng
        editor.PickKind(MarkKind.Rect);
        editor.Down(new Point(140, 45), more: true);
        Equal(2, editor.SelectedMarks.Length);
        editor.MoveLayer(LayerMove.Top);
        Equal("Mask,Rect,Arrow", string.Join(",", Marks(model).Select(m => m.Kind)));
        True(editor.ShowsLayer && editor.StyleKind is null && !editor.CanRaise, "khác loại vẫn đổi lớp được");

        // Số giữ nguyên số thứ tự khi đổi lớp
        editor.Tool = Tool.Number;
        Click(editor, 150, 100);
        Click(editor, 170, 100);
        Click(editor, 190, 100);
        editor.Tool = Tool.Pick;
        Click(editor, 190, 100);
        editor.MoveLayer(LayerMove.Bottom);
        var marks = shot.State.Marks;
        var labels = ShotPainter.NumberLabels(marks, shot.State.NumberStart);
        Equal(3, labels[0]);
        Equal("1,2", string.Join(",", Enumerable.Range(0, marks.Length).Where(i => i > 0 && marks[i].Kind == MarkKind.Number).Select(i => labels[i])));
        editor.Tool = Tool.Number;
        Click(editor, 120, 110);
        Equal(4, ShotPainter.NumberLabels(shot.State.Marks, 1)[shot.State.Marks.Length - 1]);

        // Vùng pixel đưa lên trên vẫn không làm lộ vùng che kín bên dưới
        var image = editor.Image!;
        var safe = Render(image, new ShotState(null, [new Mark(MarkKind.Mask, 40, 30, 90, 62, Color: "#8A919B"), new Mark(MarkKind.Mask, 20, 20, 120, 80, IsPixel: true)], Layered: true));
        for (var y = 32; y < 60; y += 7)
            for (var x = 42; x < 88; x += 9)
                Equal(0x9B, safe[(y * 200 + x) * 4]);
        True(model.Flush(), "phải lưu được");
        True(Open().Queue.Selected!.State.Layered, "còn sau khi mở lại");
    }

    private static void OldLayers()
    {
        var model = WithShots(1);
        var shot = model.Queue.Selected!;
        True(model.Flush(), "phải lưu được");
        File.WriteAllText(shot.EditPath, "{\"Title\":\"\",\"State\":{\"Crop\":null,\"Marks\":[{\"Kind\":\"Rect\",\"X1\":20,\"Y1\":20,\"X2\":100,\"Y2\":80},{\"Kind\":\"Mask\",\"X1\":40,\"Y1\":30,\"X2\":90,\"Y2\":60},{\"Kind\":\"Number\",\"X1\":150,\"Y1\":50},{\"Kind\":\"Number\",\"X1\":170,\"Y1\":50}]},\"History\":[]}");
        var old = new Shot(shot.Path);
        var image = old.LoadFull()!;
        var before = Render(image, old.State);
        var again = Open();
        var opened = again.Queue.Selected!;
        Equal((true, "Mask,Rect,Number,Number"), (opened.State.Layered, string.Join(",", opened.State.Marks.Select(m => m.Kind))));
        True(before.SequenceEqual(Render(image, opened.State)), "vẽ y như bản cũ");
        True(!again.Queue.Editor.UndoCommand.CanExecute(null), "đổi sang lớp không thành bước hoàn tác");
    }

    private static void SaveAndCopyImage()
    {
        var model = WithShots(2);
        var queue = model.Queue;
        var editor = queue.Editor;
        var desktop = Path.Combine(_root, "desktop");
        Directory.CreateDirectory(desktop);
        string? asked = null;
        var answer = (string? name) => name is null ? null : Path.Combine(desktop, name);
        queue.AskSavePath = name => answer(asked = name);
        queue.Clock = () => new DateTime(2026, 12, 28, 14, 5, 9);
        System.Windows.DataObject? copied = null;
        queue.PutOnClipboard = data => copied = data;

        queue.Selected = queue.Items[0];
        queue.Selected!.Title = "Cột: đơn/giá?";
        Drag(editor, Tool.Mask, 40, 30, 90, 60);
        CropTo(editor, 20, 20, 120, 80);
        editor.Tool = Tool.Text;
        Click(editor, 25, 70);
        editor.TypeText("chưa chốt");
        True(queue.SaveImageCommand.CanExecute(null), "có ảnh thì lưu được");
        queue.SaveImageCommand.Execute(null);
        Equal("Cột_ đơn_giá__20261228_140509.jpg", asked);
        Equal("Cột_ đơn_giá__20261228_140509.jpg", Path.GetFileName(Directory.GetFiles(desktop).Single()));
        Equal("Đã xuất ảnh: Cột_ đơn_giá__20261228_140509.jpg", model.Notice);
        True(queue.Selected.State.Marks.Any(m => m.Text == "chưa chốt"), "chữ đang gõ được chốt trước khi lưu");
        var jpg = BitmapFrame.Create(new Uri(Directory.GetFiles(desktop).Single()), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Equal((100, 60), (jpg.PixelWidth, jpg.PixelHeight));
        var pixel = new byte[4];
        new FormatConvertedBitmap(jpg, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(40, 20, 1, 1), pixel, 4, 0);
        True(Math.Abs(pixel[0] - 0x9B) < 14 && Math.Abs(pixel[1] - 0x91) < 14 && Math.Abs(pixel[2] - 0x8A) < 14, $"vùng che phải có trong ảnh lưu, nhận {pixel[2]},{pixel[1]},{pixel[0]}");

        // Chọn đúng file có sẵn (hộp lưu đã hỏi ghi đè): thay file, không để lại file tạm
        var before = new FileInfo(Directory.GetFiles(desktop).Single()).Length;
        queue.SaveImageCommand.Execute(null);
        Equal(1, Directory.GetFiles(desktop).Length);
        True(new FileInfo(Directory.GetFiles(desktop).Single()).Length > 0 && before > 0, "ghi đè được");
        // Bấm Huỷ ở hộp lưu thì không làm gì
        var notice = model.Notice;
        queue.AskSavePath = _ => null;
        queue.SaveImageCommand.Execute(null);
        True(Directory.GetFiles(desktop).Length == 1 && model.Notice == notice, "huỷ thì không lưu, không báo");
        queue.AskSavePath = name => answer(asked = name);

        queue.CopyImageCommand.Execute(null);
        True(copied is not null && copied.GetDataPresent(System.Windows.DataFormats.Bitmap) && copied.GetDataPresent("PNG"), "có dạng ảnh chuẩn và PNG");
        var clip = (BitmapSource)copied!.GetData(System.Windows.DataFormats.Bitmap);
        Equal((100, 60), (clip.PixelWidth, clip.PixelHeight));
        Equal("Đã sao chép ảnh, có thể dán vào chat, Word hoặc Excel", model.Notice);

        queue.PutOnClipboard = _ => throw new System.Runtime.InteropServices.COMException("bận");
        queue.CopyImageCommand.Execute(null);
        True(model.Notice.StartsWith("Chưa sao chép được"), "báo khi bộ nhớ tạm bận");

        queue.Selected = queue.Items[1];
        Equal("Ảnh 2_20261228_140509.jpg", Fev.BugReport.Services.ShotExport.FileName(queue.Selected!.Name, queue.Clock()));
        queue.AskSavePath = name => Path.Combine(_root, "không có", "desktop", name);
        queue.SaveImageCommand.Execute(null);
        True(model.Notice.StartsWith("Không xuất được ảnh:"), "báo khi không xuất được");
        Equal("Ảnh_20261228_140509.jpg", Fev.BugReport.Services.ShotExport.FileName(" .. ", queue.Clock()));
    }
}
