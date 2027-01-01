using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text.RegularExpressions;
using System.Threading;

namespace FevFastCopy
{
    // 貼り付け先に同名ファイルがある場合の1件
    public class Duplicate
    {
        public string RelativePath { get; set; }
        public string SourceText { get; set; }
        public string DestText { get; set; }
        public string Status { get; set; }
        public long Bytes { get; set; }
        public bool DestNewer { get; set; }
    }

    // コピー対象の1ファイル
    public class PlannedFile
    {
        public string Source;
        public string Dest;
        public long Bytes;
        public DateTime TimeUtc;
        public bool Exists;     // 貼り付け先に同名ファイルあり
        public long DestBytes;          // 走査時点の貼り付け先 (Exists の場合)
        public DateTime DestTimeUtc;
        public bool Dirty;      // 途中のファイルを削除できなかった
        public bool Missing;    // コピー元がなくなった (再開前の確認)
    }

    public class CheckResult
    {
        public readonly List<PlannedFile> Planned = new List<PlannedFile>();
        public int Files;
        public long Bytes;
        public long DuplicateBytes;
        public readonly List<Duplicate> Duplicates = new List<Duplicate>();
        public readonly List<string> Errors = new List<string>();

        public void Add(CheckResult part)
        {
            Planned.AddRange(part.Planned);
            Files += part.Files;
            Bytes += part.Bytes;
            DuplicateBytes += part.DuplicateBytes;
            Duplicates.AddRange(part.Duplicates);
            Errors.AddRange(part.Errors);
        }
    }

    public static class Scanner
    {
        private const int Workers = 8;

        // robocopy /FFT と同じ 2 秒の許容差
        private static readonly TimeSpan TimeTolerance = TimeSpan.FromSeconds(2);

        // 問題があればメッセージを返す。なければ null で fullDest を設定
        public static string ValidateDestination(IEnumerable<SourceItem> sources, string dest, out string fullDest)
        {
            fullDest = null;
            string text = dest.Trim();
            if (!Regex.IsMatch(text, @"^([A-Za-z]:\\|\\\\[^\\]+\\[^\\]+)"))
                return "Thư mục đích phải là đường dẫn đầy đủ, ví dụ D:\\Backup hoặc \\\\server\\share.";
            try
            {
                string full = Path.GetFullPath(text);
                if (File.Exists(full)) return "Thư mục đích đang là một file: " + full;
                if (!Directory.Exists(Path.GetPathRoot(full)))
                    return "Không truy cập được ổ đĩa hoặc thư mục chia sẻ: " + Path.GetPathRoot(full);

                string destDir = WithSlash(full);
                foreach (SourceItem s in sources)
                {
                    if (string.Equals(Path.Combine(full, s.Name), s.FullPath, StringComparison.OrdinalIgnoreCase))
                        return "Nguồn đã nằm sẵn trong thư mục đích: " + s.FullPath;
                    if (s.IsFolder && destDir.StartsWith(WithSlash(s.FullPath), StringComparison.OrdinalIgnoreCase))
                        return "Thư mục đích nằm bên trong nguồn: " + s.FullPath;
                }
                fullDest = full;
                return null;
            }
            catch (Exception ex)
            {
                return "Đường dẫn đích không hợp lệ: " + Fmt.Error(ex);
            }
        }

        // フォルダ内のファイル数と容量 (一覧表示用)
        public static CheckResult Count(string folder, CancellationToken token)
        {
            return Walk(new Node[] { new Node { Source = folder, Display = Path.GetFileName(folder), IsFolder = true } }, null, token);
        }

        // コピー元を走査し、貼り付け先の同名ファイルを調べる
        public static CheckResult Check(IList<SourceItem> sources, string dest, Action<int> progress, CancellationToken token)
        {
            List<Node> roots = new List<Node>();
            foreach (SourceItem s in sources)
                roots.Add(new Node { Source = s.FullPath, Dest = Path.Combine(dest, s.Name), Display = s.Name, IsFolder = s.IsFolder, IsRoot = true });
            CheckResult result = Walk(roots, progress, token);
            // 並列に調べると順番が決まらないため、表示用に並べ直す
            result.Duplicates.Sort(delegate(Duplicate a, Duplicate b)
            {
                return string.Compare(a.RelativePath, b.RelativePath, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        // 調べる場所 1 つ
        private class Node
        {
            public string Source, Dest, Display;    // Dest は予定パス (件数だけ数える場合は null)
            public bool DestExists;
            public bool IsFolder, IsRoot;
        }

        // 複数のフォルダを同時に調べる (VPN 越しでは 1 フォルダごとに応答待ちがあるため)
        private static CheckResult Walk(IEnumerable<Node> roots, Action<int> progress, CancellationToken token)
        {
            CheckResult result = new CheckResult();
            Stack<Node> pending = new Stack<Node>(roots);
            object gate = new object();
            int working = 0;
            Exception problem = null;

            ThreadStart work = delegate
            {
                while (true)
                {
                    Node node;
                    lock (gate)
                    {
                        while (pending.Count == 0 && working > 0 && problem == null) Monitor.Wait(gate);
                        if (pending.Count == 0 || problem != null) return;
                        node = pending.Pop();
                        working++;
                    }
                    CheckResult part = new CheckResult();
                    List<Node> children = new List<Node>();
                    Exception error = null;
                    try
                    {
                        token.ThrowIfCancellationRequested();
                        Visit(node, part, children, token);
                    }
                    catch (Exception ex) { error = ex; }

                    int files = -1;
                    lock (gate)
                    {
                        working--;
                        if (error != null && problem == null) problem = error;
                        foreach (Node child in children) pending.Push(child);
                        int before = result.Files / 200;
                        result.Add(part);
                        if (result.Files / 200 != before) files = result.Files;
                        Monitor.PulseAll(gate);
                    }
                    if (files >= 0 && progress != null) progress(files);
                }
            };

            List<Thread> threads = new List<Thread>();
            for (int i = 0; i < Workers; i++)
            {
                Thread thread = new Thread(work);
                thread.IsBackground = true;
                thread.Start();
                threads.Add(thread);
            }
            foreach (Thread thread in threads) thread.Join();
            token.ThrowIfCancellationRequested();
            if (problem != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(problem).Throw();
            return result;
        }

        private static void Visit(Node node, CheckResult result, List<Node> children, CancellationToken token)
        {
            if (!node.IsFolder)
            {
                FileInfo source = new FileInfo(node.Source);
                if (!source.Exists) { result.Errors.Add("Không còn file: " + node.Source); return; }
                if (Directory.Exists(node.Dest)) { result.Errors.Add("Đích đang là thư mục, nguồn là file: " + node.Dest); return; }
                FileInfo target = new FileInfo(node.Dest);
                AddFile(result, source, target.Exists ? target : null, node.Dest, node.Display);
                return;
            }
            if (node.IsRoot)
            {
                if (!Directory.Exists(node.Source)) { result.Errors.Add("Không còn thư mục: " + node.Source); return; }
                if (File.Exists(node.Dest)) { result.Errors.Add("Đích đang là file, nguồn là thư mục: " + node.Dest); return; }
                node.DestExists = Directory.Exists(node.Dest);
            }

            Dictionary<string, FileSystemInfo> existing = new Dictionary<string, FileSystemInfo>(StringComparer.OrdinalIgnoreCase);
            if (node.DestExists)
                foreach (FileSystemInfo info in List(node.Dest, result, token)) existing[info.Name] = info;

            foreach (FileSystemInfo info in List(node.Source, result, token))
            {
                string display = node.Display + "\\" + info.Name;
                string dest = node.Dest == null ? info.Name : node.Dest + "\\" + info.Name;
                FileSystemInfo other;
                existing.TryGetValue(info.Name, out other);

                if (info is DirectoryInfo)
                {
                    if (other is FileInfo) { result.Errors.Add("Đích đang là file, nguồn là thư mục: " + other.FullName); continue; }
                    children.Add(new Node
                    {
                        Source = info.FullName, Dest = node.Dest == null ? null : dest, Display = display,
                        DestExists = other != null, IsFolder = true
                    });
                }
                else
                {
                    if (other is DirectoryInfo) { result.Errors.Add("Đích đang là thư mục, nguồn là file: " + other.FullName); continue; }
                    AddFile(result, (FileInfo)info, (FileInfo)other, dest, display);
                }
            }
        }

        // 読めないフォルダは Errors に記録して続行
        private static List<FileSystemInfo> List(string folder, CheckResult result, CancellationToken token)
        {
            List<FileSystemInfo> entries = new List<FileSystemInfo>();
            try
            {
                foreach (FileSystemInfo info in new DirectoryInfo(folder).EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    entries.Add(info);
                }
            }
            catch (UnauthorizedAccessException) { result.Errors.Add("Không có quyền đọc: " + folder); }
            catch (SecurityException) { result.Errors.Add("Không có quyền đọc: " + folder); }
            catch (IOException ex) { result.Errors.Add("Không đọc được: " + folder + " - " + Fmt.Error(ex)); }
            return entries;
        }

        private static void AddFile(CheckResult result, FileInfo source, FileInfo dest, string destPath, string display)
        {
            result.Files++;
            result.Bytes += source.Length;
            result.Planned.Add(new PlannedFile
            {
                Source = source.FullName,
                Dest = destPath,
                Bytes = source.Length,
                TimeUtc = source.LastWriteTimeUtc,
                Exists = dest != null,
                DestBytes = dest == null ? 0 : dest.Length,
                DestTimeUtc = dest == null ? DateTime.MinValue : dest.LastWriteTimeUtc
            });
            if (dest == null) return;

            TimeSpan diff = dest.LastWriteTimeUtc - source.LastWriteTimeUtc;
            bool sameTime = diff.Duration() <= TimeTolerance;
            string status = !sameTime ? (diff > TimeSpan.Zero ? "Đích mới hơn" : "Đích cũ hơn")
                          : source.Length == dest.Length ? "Giống nhau" : "Khác dung lượng";

            result.DuplicateBytes += source.Length;
            result.Duplicates.Add(new Duplicate
            {
                RelativePath = display,
                SourceText = Describe(source),
                DestText = Describe(dest),
                Status = status,
                Bytes = source.Length,
                DestNewer = !sameTime && diff > TimeSpan.Zero
            });
        }

        private static string Describe(FileInfo file)
        {
            return file.LastWriteTime.ToString("yyyy/MM/dd HH:mm") + " · " + FormatBytes(file.Length);
        }

        private static string FormatBytes(long bytes)
        {
            return bytes < 1048576 ? Fmt.Count((long)Math.Ceiling(bytes / 1024.0)) + " KB" : SourceItem.FormatSize(bytes);
        }

        private static string WithSlash(string path)
        {
            return path.EndsWith("\\") ? path : path + "\\";
        }
    }
}
