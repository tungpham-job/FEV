using System.IO;
using System.Windows;
using System.Windows.Controls;
using FuruToolLauncher.Core;
using FuruToolLauncher.UI;

// File tài liệu, và file ngoài ổ C phải chép về temp rồi mới mở (bản 1.36.0).
// "Ổ mạng" trong test là thư mục net trong thư mục thử.
internal static partial class Program
{
    private static void WorkCopyTests(string output, string work)
    {
        string root = Path.Combine(work, "copy"), net = Path.Combine(root, "net"), app = Path.Combine(root, "FURU_TOOLS", "_SysApps");
        string temp = WorkCopy.TempRoot(app);
        Check("temp folder is beside the app folder", temp == Path.Combine(root, "FURU_TOOLS", "temp")
            && WorkCopy.TempRoot(UserSettings.DefaultAppFolder + @"\") == @"C:\tool\FURU_TOOLS\temp");
        Check("only drive C is opened in place", !WorkCopy.DefaultIsOutside(@"c:\a.xlsx") && new[] { @"E:\a.xlsx", @"D:\a.exe", @"\\srv\share\a.pdf" }.All(WorkCopy.DefaultIsOutside));
        Check("new file types are accepted on any drive", new[] { @"C:\a.xlsx", @"E:\b.XLSM", @"\\srv\s\c.pdf", @"E:\d.docx", @"E:\e.dwg", @"E:\f.exe" }.All(p => Favorites.CheckPath(p) == p)
            && Favorites.CheckPath(@"E:\a.zip") is null && Catalog.IsDocument("a.PdF") && !Catalog.IsDocument("a.bat"));

        Directory.CreateDirectory(Path.Combine(net, "app", "lib"));
        string book = Path.Combine(net, "部品 一覧.xlsx"), tool = Path.Combine(net, "app", "run.bat"), lib = Path.Combine(net, "app", "lib", "data.txt");
        File.WriteAllText(book, "version 1");
        File.WriteAllText(tool, "@echo off");
        File.WriteAllText(lib, "data");
        File.SetAttributes(book, FileAttributes.ReadOnly);
        WorkCopy.IsOutside = p => p.StartsWith(net + @"\", StringComparison.OrdinalIgnoreCase);
        try
        {
            Check("a file on drive C needs no copy", WorkCopy.Plan(Path.Combine(root, "x.xlsx"), true, temp) is null);
            CopyPlan plan = WorkCopy.Plan(book, true, temp)!;
            Check("a document is one file in temp", !plan.WholeFolder && plan.Copy.StartsWith(temp + @"\fl-") && Path.GetFileName(plan.Copy) == "部品 一覧.xlsx");
            Check("nothing is there before the first download", WorkCopy.OldCopy(plan) is null);
            WorkCopy.Copy(plan, null, default);
            Check("the copy can be edited", File.ReadAllText(plan.Copy) == "version 1" && !File.GetAttributes(plan.Copy).HasFlag(FileAttributes.ReadOnly) && WorkCopy.OldCopy(plan) is not null);
            File.WriteAllText(plan.Copy, "edited here");
            WorkCopy.Copy(plan, null, default);
            Check("the next open overwrites the edited copy", File.ReadAllText(plan.Copy) == "version 1" && File.ReadAllText(book) == "version 1");

            File.SetAttributes(book, FileAttributes.Normal);
            File.WriteAllText(book, "version 2 longer");
            using (new FileStream(plan.Copy, FileMode.Open, FileAccess.Read, FileShare.Read))
                Check("a copy in use is reported, not replaced", CopyError(plan) is { IsBusy: true } busy && busy.Message.Contains("đóng file"));
            Check("no partial file is left", Directory.GetFiles(Path.GetDirectoryName(plan.Copy)!, "*.tmp~").Length == 0);
            using (new FileStream(book, FileMode.Open, FileAccess.Read, FileShare.None))
                Check("an unreadable source is not busy", CopyError(plan) is { IsBusy: false });
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            bool stopped = false;
            try { WorkCopy.Copy(plan, null, cancelled.Token); }
            catch (OperationCanceledException) { stopped = true; }
            Check("download can be cancelled", stopped);
            File.Delete(book);
            Check("offline keeps the old copy to offer", CopyError(plan) is { IsBusy: false } && WorkCopy.OldCopy(plan) is not null);

            CopyPlan program = WorkCopy.Plan(tool, true, temp)!;
            WorkCopy.Copy(program, null, default);
            Check("a program takes its folder", program.WholeFolder && File.Exists(Path.Combine(Path.GetDirectoryName(program.Copy)!, "lib", "data.txt")) && program.WorkingFolder == Path.GetDirectoryName(program.Copy));
            CopyPlan alone = WorkCopy.Plan(tool, false, temp)!;
            WorkCopy.Copy(alone, null, default);
            Check("a personal program is one file", !alone.WholeFolder && Directory.GetFiles(Path.GetDirectoryName(alone.Copy)!, "*", SearchOption.AllDirectories).Length == 2
                && Path.GetDirectoryName(alone.Copy) != Path.GetDirectoryName(program.Copy));

            // Shortcut trong ổ C trỏ ra ổ mạng
            string link = Path.Combine(root, "run.lnk");
            MakeShortcut(link, tool, "-a \"b c\"", Path.Combine(net, "app"));
            CopyPlan through = WorkCopy.Plan(link, true, temp)!;
            System.Diagnostics.ProcessStartInfo start = ToolRunner.CreateStartInfo(through);
            Check("shortcut to a program on the network runs the copy with its arguments", through.Source.Equals(tool, StringComparison.OrdinalIgnoreCase) && start.FileName == through.Copy
                && start.Arguments == "-a \"b c\"" && start.WorkingDirectory == Path.GetDirectoryName(through.Copy));
            MakeShortcut(link, Path.Combine(net, "app"), "", net);
            Check("shortcut to a network folder opens as it is", WorkCopy.Plan(link, true, temp) is null);
            MakeShortcut(link, Path.Combine(net, "gone.exe"), "", net);
            Check("shortcut to a missing network file is still not run directly", WorkCopy.Plan(link, true, temp) is { } gone && CopyError(gone) is not null);
            MakeShortcut(link, Path.Combine(Environment.SystemDirectory, "cmd.exe"), "", net);
            Check("shortcut to a program on drive C runs as it is", WorkCopy.Plan(link, true, temp) is null);

            string foreign = Path.Combine(temp, "fl-mine"), other = Path.Combine(temp, "keep");
            Directory.CreateDirectory(foreign);
            Directory.CreateDirectory(other);
            File.WriteAllText(Path.Combine(other, "a.txt"), "a");
            WorkCopy.Cleanup(temp, DateTime.Now.AddDays(6));
            Check("copies are kept for 7 days", File.Exists(program.Copy) && File.Exists(plan.Copy));
            WorkCopy.Cleanup(temp, DateTime.Now.AddDays(8));
            Check("old copies are removed, other folders are not touched", !File.Exists(program.Copy) && !File.Exists(plan.Copy)
                && Directory.Exists(foreign) && File.Exists(Path.Combine(other, "a.txt")));

            DownloadTests(output, net, temp);

            // Cửa sổ thêm tool riêng
            UserSettings settings = UserSettings.Load(Path.Combine(root, "user.json"));
            var state = new LauncherState(settings, app, Path.Combine(root, "no-source"), Path.Combine(root, "data"));
            var dialog = new FavoriteDialog(state, null, settings.Favorites.Groups[0].Id);
            File.WriteAllText(book, "x");
            dialog.SetFile(book);
            var note = (TextBlock)dialog.FindName("CopyNote");
            Check("adding a network file explains the copy", note.Visibility == Visibility.Visible && note.Text.StartsWith(@"Sẽ tải về ổ C:\ và mở từ bản sao này") && note.Text.EndsWith("Chương trình: chỉ chép 1 file"));
            Save(dialog, Path.Combine(output, "personal-network-file.png"));
            Check("and it can be saved", new FavoriteDialog(state, null, settings.Favorites.Groups[0].Id) is var second && AddNetworkTool(second, book)
                && state.FindFavorite(settings.Favorites.Items.Single()) is { CopyFolder: false } own && own.FullPath == book);
        }
        finally
        {
            WorkCopy.IsOutside = WorkCopy.DefaultIsOutside;
        }

        const string remote = """{"schemaVersion":1,"tabs":[{"id":"t","name":"T"}],"tools":[{"id":"a","name":"A","tabId":"t","path":"E:\\x\\a.xlsx","remote":true},{"id":"b","name":"B","tabId":"t","path":"E:\\x\\b.exe","remote":true,"copyFolder":false},{"id":"c","name":"C","tabId":"t","path":"E:\\x\\c.exe"}]}""";
        Catalog catalog = Catalog.Parse(remote, app);
        Check("company tools kept on the network are read", catalog.Tools.Count == 2 && catalog.Tools[0] is { FullPath: @"E:\x\a.xlsx", CopyFolder: true } && catalog.Tools[1] is { CopyFolder: false });
    }

    private static bool AddNetworkTool(FavoriteDialog dialog, string file)
    {
        dialog.SetFile(file);
        return dialog.Save();
    }

    private static CopyException? CopyError(CopyPlan plan)
    {
        try
        {
            WorkCopy.Copy(plan, null, default);
            return null;
        }
        catch (CopyException ex)
        {
            return ex;
        }
    }

    private static void DownloadTests(string output, string net, string temp)
    {
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        int result = 0;
        AdminTests.Wait(async () => result = await new DownloadNotice("部品一覧").RunAsync((_, _) => 5));
        Check("a quick download shows nothing and returns", result == 5);

        var notice = new DownloadNotice("部品一覧");
        var cancel = (Button)notice.FindName("CancelButton");
        bool stopped = false, shown = false;
        using var release = new ManualResetEventSlim();
        AdminTests.Wait(async () =>
        {
            Task<int> run = notice.RunAsync((progress, _) =>
            {
                progress.Report((4_700_000, 10_485_760));
                release.Wait();
                return 1;
            });
            await Task.Delay(700);
            shown = notice.IsVisible && ((TextBlock)notice.FindName("DetailText")).Text.Contains("MB");
            Save(notice, Path.Combine(output, "download.png"));
            cancel.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            try { await run; }
            catch (OperationCanceledException) { stopped = true; }
        });
        release.Set();
        SynchronizationContext.SetSynchronizationContext(context);
        Check("a slow download shows progress", shown);
        Check("cancel stops waiting at once, even when the drive hangs", stopped);
    }
}
