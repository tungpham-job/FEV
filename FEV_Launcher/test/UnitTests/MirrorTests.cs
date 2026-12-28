using System.Diagnostics;
using System.IO;
using FuruToolLauncher.Core;
using FuruToolLauncher.UI;

/// <summary>Kiểm tra sao chép mirror từ thư mục nguồn về thư mục ứng dụng. Mọi file đều nằm trong thư mục thử.</summary>
internal static partial class Program
{
    /// <summary>Nhận báo cáo ngay trên luồng đang chạy, không đợi luồng giao diện.</summary>
    private sealed class Collect<T>(List<T> list) : IProgress<T>
    {
        public void Report(T value)
        {
            lock (list) list.Add(value);
        }
    }

    private static void MirrorTests(string output, string root)
    {
        string exe = Path.Combine(Catalog.LauncherFolder, "FuruToolLauncher.exe");
        int count = 0;

        string Put(string folder, string path, string text)
        {
            string file = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
            return file;
        }
        void PutCatalog(string folder, int revision) =>
            Put(folder, Path.Combine(Catalog.LauncherFolder, "catalog.json"),
                Json("""{"id":"1","name":"図面一括印刷","tabId":"a","path":"no.exe","order":1}""").Replace("\"revision\":7", $"\"revision\":{revision}"));
        (string Source, string Target) New()
        {
            string folder = Path.Combine(root, $"m{++count}"), source = Path.Combine(folder, "source"), target = Path.Combine(folder, "app");
            PutCatalog(source, 2);
            PutCatalog(target, 1);
            // Hai danh mục cùng kích thước, ghi liền nhau có thể trùng giờ nên bị coi là giống nhau
            File.SetLastWriteTimeUtc(AdminSession.CatalogPath(target), DateTime.UtcNow.AddMinutes(-1));
            Put(source, @"図面\印刷 tool.bat", "new text");
            Put(target, @"図面\印刷 tool.bat", "old");
            Put(target, "extra.txt", "x");
            return (source, target);
        }
        string[] Tree(string folder) => [.. Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories)
            .Select(p => Path.GetRelativePath(folder, p) + (File.Exists(p) ? "=" + File.ReadAllText(p) : "")).Order()];
        // Kế hoạch bị từ chối thì máy này phải giữ nguyên từng file
        bool Refused(string source, string target, Action action)
        {
            string[] before = Directory.Exists(target) ? Tree(target) : [];
            return Throws<UserException>(action) && (Directory.Exists(target) ? Tree(target) : []).SequenceEqual(before);
        }

        (string source, string target) = New();
        Put(source, @"New\a\b.txt", "b");
        File.SetAttributes(Put(source, "ro.txt", "new ro"), FileAttributes.ReadOnly);
        File.SetAttributes(Put(target, "ro.txt", "old"), FileAttributes.ReadOnly);
        File.SetAttributes(Put(target, @"Old\deep\gone.dll", "x"), FileAttributes.ReadOnly);
        File.SetAttributes(Put(target, "hidden.ini", "x"), FileAttributes.Hidden);
        Directory.CreateDirectory(Path.Combine(source, "Empty"));
        MirrorPlan plan = FolderMirror.Compare(source, target);
        Check("mirror: plan lists what changes", plan.Copies.Count == 4 && plan.Deletes.Count == 3 && Tree(target).Contains("extra.txt=x"));
        MirrorResult result = FolderMirror.Run(plan);
        Check("mirror: both folders are the same", result is { Copied: 4, Deleted: 3, Failed.Count: 0 } && Tree(source).SequenceEqual(Tree(target)));
        // Để lần chạy test sau xóa được thư mục thử
        File.SetAttributes(Path.Combine(source, "ro.txt"), FileAttributes.Normal);
        Check("mirror: nothing left to do", FolderMirror.Compare(source, target).FileCount == 0);
        File.SetLastWriteTimeUtc(AdminSession.CatalogPath(target), DateTime.UtcNow.AddDays(-1));
        Check("mirror: same content with another time is not news", FolderMirror.Compare(source, target).FileCount == 0);

        (source, target) = New();
        Directory.Delete(target, recursive: true);
        FolderMirror.Run(FolderMirror.Compare(source, target));
        Check("mirror: missing app folder is created", Tree(source).SequenceEqual(Tree(target)));

        (source, target) = New();
        Check("mirror: missing source is refused", Refused(source, target, () => FolderMirror.Compare(source + "x", target)));
        Check("mirror: same or nested folders are refused", Refused(source, target, () => FolderMirror.Compare(target, target))
            && Refused(source, target, () => FolderMirror.Compare(source, Path.Combine(source, "x"))) && Refused(source, target, () => FolderMirror.Compare(Path.Combine(target, "x"), target)));
        File.Delete(AdminSession.CatalogPath(target));
        Check("mirror: folder that is not a tool folder is refused", Refused(source, target, () => FolderMirror.Compare(source, target)));
        PutCatalog(target, 1);
        string lockFile = Put(source, Path.Combine(Catalog.LauncherFolder, "publish.lock"), "");
        using (new FileStream(lockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Check("mirror: refused while an admin publishes", Refused(source, target, () => FolderMirror.Compare(source, target)));
        plan = FolderMirror.Compare(source, target);
        Check("mirror: left-over lock file is ignored", !plan.Copies.Any(c => c.EndsWith("publish.lock")));
        PutCatalog(source, 3);
        Check("mirror: change during the update stops before deleting", Throws<UserException>(() => FolderMirror.Run(plan))
            && File.Exists(Path.Combine(target, "extra.txt")) && AdminSession.ReadSource(target)!.Revision == 1);
        File.Delete(AdminSession.CatalogPath(source));
        Check("mirror: source without a catalog is refused", Refused(source, target, () => FolderMirror.Compare(source, target)));

        (source, target) = New();
        using (new FileStream(Path.Combine(target, @"図面\印刷 tool.bat"), FileMode.Open, FileAccess.Read, FileShare.Read))
            result = FolderMirror.Run(FolderMirror.Compare(source, target));
        Check("mirror: open tool keeps the old catalog and deletes nothing", result is { Deleted: 0, Failed: [@"図面\印刷 tool.bat"] }
            && AdminSession.ReadSource(target)!.Revision == 1 && File.Exists(Path.Combine(target, "extra.txt")) && AboutPage.DescribeFailure(result)!.Contains("tool.bat"));
        Check("mirror: works after closing the tool", FolderMirror.Run(FolderMirror.Compare(source, target)).Failed.Count == 0 && Tree(source).SequenceEqual(Tree(target)));

        (source, target) = New();
        plan = FolderMirror.Compare(source, target);
        Directory.Move(source, source + " offline");
        Check("mirror: lost connection deletes nothing", Refused(source, target, () => FolderMirror.Run(plan)));

        // Liên kết thư mục trên máy này trỏ ra nơi khác
        (source, target) = New();
        string outside = Put(Path.Combine(root, "outside"), "keep.txt", "keep");
        using (Process link = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.Combine(target, "link")}\" \"{Path.GetDirectoryName(outside)}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!)
            link.WaitForExit();
        FolderMirror.Run(FolderMirror.Compare(source, target));
        Check("mirror: files behind a folder link are kept", Directory.Exists(Path.Combine(target, "link")) && File.Exists(outside));
        Directory.Delete(Path.Combine(target, "link"));

        // Launcher đang chạy: Windows cho đổi tên nhưng không cho ghi đè hay xóa
        (source, target) = New();
        string running = Put(target, exe, "old exe");
        FolderMirror.Run(FolderMirror.Compare(source, target, running));
        Check("mirror: running launcher missing in the source is kept", File.Exists(running));
        Put(source, exe, "new exe!");
        using (Process self = Process.Start(new ProcessStartInfo(CopyPing(running)) { ArgumentList = { "-n", "30", "127.0.0.1" }, CreateNoWindow = true, UseShellExecute = false })!)
        {
            Check("mirror: running exe cannot be overwritten directly", IsLocked(running));
            result = FolderMirror.Run(FolderMirror.Compare(source, target, running));
            Check("mirror: running launcher is replaced", result.Failed.Count == 0 && File.ReadAllText(running) == "new exe!" && !self.HasExited);
            Check("mirror: old exe is not news", FolderMirror.Compare(source, target, running).FileCount == 0);
            FolderMirror.DeleteOldExe(running);
            self.Kill();
            self.WaitForExit();
        }
        FolderMirror.DeleteOldExe(running);
        Check("mirror: old exe is removed after the restart", !File.Exists(running + FolderMirror.OldSuffix));

        // Phiên bản launcher lấy từ chính file exe
        string built = typeof(AppInfo).Assembly.Location;
        File.Copy(built, Path.Combine(source, exe), overwrite: true);
        Check("launcher version comes from the exe in the source", UpdateCheck.Run(source, 2, "1.0.0", target, exe) is { PendingLauncher: null } found && found.LauncherVersion == AppInfo.Version);
        Check("same launcher version is not news", UpdateCheck.Run(source, 2, AppInfo.Version, target, exe) is { HasNews: false, PendingLauncher: null });
        File.Copy(built, running, overwrite: true);
        Check("copied launcher only needs a restart", UpdateCheck.Run(source, 2, "1.0.0", target, exe) is { HasNews: false } pending && pending.PendingLauncher == AppInfo.Version);

        // Qua LauncherState, không thay phần sao chép
        (source, target) = New();
        running = Put(target, exe, "exe");
        var state = new LauncherState(UserSettings.Load(Path.Combine(root, "user.json")), target, source, Path.Combine(root, "data")) { ExePath = running };
        Check("launcher knows it runs in the app folder", state.LauncherExe == exe);
        UpdateCheck check = null!;
        var scans = new List<MirrorProgress>();
        Wait(async () => check = await state.CheckUpdateAsync(new Collect<MirrorProgress>(scans)));
        Check("check for update compares the files", check is { NewCatalog: true, Plan.FileCount: 3 });
        Check($"comparing reports the files seen ({scans.Count})", scans.Count > 0 && scans.All(p => p.Total == 0 && p.Path is null) && scans[^1].Done == Directory.GetFiles(source, "*", SearchOption.AllDirectories).Length);
        Save(AboutPage.CreateUpdateDialog(check), Path.Combine(output, "mirrordialog.png"));
        var steps = new List<MirrorProgress>();
        MirrorProgress? shared = null;
        state.UpdateProgressChanged += () => shared = state.UpdateProgress ?? shared;
        Wait(async () => result = await state.UpdateDataAsync(new Collect<MirrorProgress>(steps)));
        Check($"progress is shared with the launcher ({shared})", shared is { Done: 3, Total: 3 } && state.UpdateProgress is null);
        var copying = steps.Where(p => p.Total > 0).ToList();
        Check($"update reports each file out of the total ({string.Join(" ", copying.Select(p => $"{p.Done}/{p.Total}"))})",
            copying.Select(p => p.Done).SequenceEqual([1, 2, 3]) && copying.All(p => p.Total == 3 && !string.IsNullOrEmpty(p.Path)) && steps.Any(p => p.Total == 0));
        Check("update copies and deletes", result is { Copied: 2, Deleted: 1 } && state.Store.Current!.Revision == 2 && !File.Exists(Path.Combine(target, "extra.txt")));
        Wait(async () => check = await state.CheckUpdateAsync());
        Check("then everything is up to date", !check.HasNews);

        // Nguồn bị mất danh mục nhưng máy admin còn giữ
        (source, target) = New();
        File.Delete(AdminSession.CatalogPath(source));
        Put(source, "no.exe", "tool");
        CatalogDoc local = AdminSession.ReadSource(target)!;
        local.Admin = AdminPassword.Create("password1");
        AdminSession session = AdminSession.Login(AdminSession.ReadLoginInfo(source, local, Path.Combine(root, "lost")), "password1", target, source, Path.Combine(root, "lost"))!;
        Check("lost catalog can be published again", session.Changes().Count > 0 && Publisher.Publish(session).Succeeded
            && File.Exists(Path.Combine(source, "FuruToolLauncher", "catalog.json")) && AdminSession.ReadSource(source) is { Tools.Count: 1, Admin: not null });

        static bool IsLocked(string path)
        {
            try { File.WriteAllText(path, "x"); return false; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
        }
        static string CopyPing(string to)
        {
            File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), to, overwrite: true);
            return to;
        }
        static void Wait(Func<Task> action)
        {
            Task task = action();
            for (int i = 0; i < 200 && !task.IsCompleted; i++) Pump(25);
            task.GetAwaiter().GetResult();
        }
    }
}
