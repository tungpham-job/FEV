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
    }

    public class CheckResult
    {
        public readonly List<PlannedFile> Planned = new List<PlannedFile>();
        public int Files;
        public long Bytes;
        public long DuplicateBytes;
        public readonly List<Duplicate> Duplicates = new List<Duplicate>();
        public readonly List<string> Errors = new List<string>();
    }

    public static class Scanner
    {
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
            CheckResult result = new CheckResult();
            Walk(folder, null, Path.GetFileName(folder), null, result, null, token);
            return result;
        }

        // コピー元を走査し、貼り付け先の同名ファイルを調べる
        public static CheckResult Check(IList<SourceItem> sources, string dest, Action<int> progress, CancellationToken token)
        {
            CheckResult result = new CheckResult();
            foreach (SourceItem s in sources)
            {
                token.ThrowIfCancellationRequested();
                string target = Path.Combine(dest, s.Name);
                if (s.IsFolder)
                {
                    if (!Directory.Exists(s.FullPath)) { result.Errors.Add("Không còn thư mục: " + s.FullPath); continue; }
                    if (File.Exists(target)) { result.Errors.Add("Đích đang là file, nguồn là thư mục: " + target); continue; }
                    Walk(s.FullPath, Directory.Exists(target) ? target : null, s.Name, dest, result, progress, token);
                }
                else
                {
                    FileInfo source = new FileInfo(s.FullPath);
                    if (!source.Exists) { result.Errors.Add("Không còn file: " + s.FullPath); continue; }
                    if (Directory.Exists(target)) { result.Errors.Add("Đích đang là thư mục, nguồn là file: " + target); continue; }
                    FileInfo existing = new FileInfo(target);
                    AddFile(result, source, existing.Exists ? existing : null, target, s.Name);
                }
            }
            return result;
        }

        private static void Walk(string sourceRoot, string destRoot, string displayRoot, string planBase,
                                 CheckResult result, Action<int> progress, CancellationToken token)
        {
            // 各要素: コピー元, 貼り付け先 (なければ null), 表示用パス, 貼り付け先の予定パス
            Stack<string[]> pending = new Stack<string[]>();
            string plannedRoot = planBase == null ? "" : Path.Combine(planBase, displayRoot);
            pending.Push(new string[] { sourceRoot, destRoot, displayRoot, plannedRoot });

            while (pending.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                string[] current = pending.Pop();

                Dictionary<string, FileSystemInfo> existing = null;
                if (current[1] != null)
                {
                    existing = new Dictionary<string, FileSystemInfo>(StringComparer.OrdinalIgnoreCase);
                    foreach (FileSystemInfo info in List(current[1], result, token)) existing[info.Name] = info;
                }

                foreach (FileSystemInfo info in List(current[0], result, token))
                {
                    string display = current[2] + "\\" + info.Name;
                    FileSystemInfo other = null;
                    if (existing != null) existing.TryGetValue(info.Name, out other);

                    if (info is DirectoryInfo)
                    {
                        if (other is FileInfo) { result.Errors.Add("Đích đang là file, nguồn là thư mục: " + other.FullName); continue; }
                        pending.Push(new string[] { info.FullName, other == null ? null : other.FullName, display,
                                                    current[3] + "\\" + info.Name });
                    }
                    else
                    {
                        if (other is DirectoryInfo) { result.Errors.Add("Đích đang là thư mục, nguồn là file: " + other.FullName); continue; }
                        AddFile(result, (FileInfo)info, (FileInfo)other, current[3] + "\\" + info.Name, display);
                        if (progress != null && result.Files % 200 == 0) progress(result.Files);
                    }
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
