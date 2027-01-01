using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace FevFastCopy
{
    // 多数のファイルの有無・容量・日時を、1件ずつではなくフォルダ単位の一覧で調べる
    // (VPN 越しではサーバーへの問い合わせ回数がそのまま待ち時間になるため)
    internal sealed class Listing
    {
        private const int Workers = 8;
        private const int Few = 3;          // この件数までは一覧より個別確認の方が軽い

        private class Folder
        {
            public readonly Dictionary<string, FileInfo> Files = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
            public readonly HashSet<string> Folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        private static readonly Folder Missing = new Folder();

        private readonly string root;
        private readonly ConcurrentDictionary<string, Lazy<Folder>> folders =
            new ConcurrentDictionary<string, Lazy<Folder>>(StringComparer.OrdinalIgnoreCase);
        private volatile bool lost;

        // 途中で接続が切れた (結果は信用できない)
        public bool Lost { get { return lost; } }

        // root より下は、親の一覧になければ存在しないと判断する。null なら各フォルダを直接調べる
        public Listing(string root)
        {
            this.root = root;
        }

        // found[i]: 見つかったファイル (なければ null)、known[i]: 調べられたか
        public void Lookup(IList<PlannedFile> files, Func<PlannedFile, string> path, out FileInfo[] found, out bool[] known)
        {
            FileInfo[] infos = new FileInfo[files.Count];
            bool[] checkedFiles = new bool[files.Count];
            Dictionary<string, List<int>> groups = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Count; i++)
            {
                string folder = Path.GetDirectoryName(path(files[i]));
                List<int> group;
                if (!groups.TryGetValue(folder, out group)) groups[folder] = group = new List<int>();
                group.Add(i);
            }

            Parallel.ForEach(groups, new ParallelOptions { MaxDegreeOfParallelism = Workers }, delegate(KeyValuePair<string, List<int>> group)
            {
                if (lost) return;
                if (group.Value.Count <= Few && IsTop(group.Key))
                {
                    foreach (int i in group.Value)
                    {
                        infos[i] = Stat(path(files[i]));
                        checkedFiles[i] = true;
                    }
                    return;
                }
                Folder folder = Get(group.Key);
                if (folder == null) return;
                foreach (int i in group.Value)
                {
                    folder.Files.TryGetValue(Path.GetFileName(path(files[i])), out infos[i]);
                    checkedFiles[i] = true;
                }
            });

            // 切断中は「存在しない」と区別できないため、最後に接続を確かめる
            HashSet<string> drives = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string folder in groups.Keys) drives.Add(Path.GetPathRoot(folder));
            foreach (string drive in drives) if (!lost && !Directory.Exists(drive)) lost = true;
            found = infos;
            known = checkedFiles;
        }

        public static FileInfo Stat(string path)
        {
            try
            {
                FileInfo info = new FileInfo(path);
                return info.Exists ? info : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        private bool IsTop(string folder)
        {
            return root == null || folder.Length <= root.Length;
        }

        private Folder Get(string path)
        {
            return folders.GetOrAdd(path, delegate(string p) { return new Lazy<Folder>(delegate { return Read(p); }); }).Value;
        }

        // 調べられなければ null
        private Folder Read(string path)
        {
            if (lost) return null;
            if (!IsTop(path))
            {
                string parent = Path.GetDirectoryName(path);
                if (!IsTop(parent))
                {
                    Folder above = Get(parent);
                    if (above == null) return null;
                    if (!above.Folders.Contains(Path.GetFileName(path))) return Missing;
                }
            }
            try
            {
                Folder folder = new Folder();
                foreach (FileSystemInfo info in new DirectoryInfo(path).EnumerateFileSystemInfos())
                {
                    FileInfo file = info as FileInfo;
                    if (file != null) folder.Files[file.Name] = file;
                    else folder.Folders.Add(info.Name);
                }
                return folder;
            }
            catch (UnauthorizedAccessException) { return null; }
            catch (IOException ex)
            {
                if (!Directory.Exists(Path.GetPathRoot(path))) { lost = true; return null; }
                return ex is DirectoryNotFoundException ? Missing : null;
            }
        }

        // コピーが終わったファイルを返す (進捗表示用。失敗は次回に回す)
        public static List<PlannedFile> FindCopied(IList<PlannedFile> files)
        {
            FileInfo[] found;
            bool[] known;
            new Listing(null).Lookup(files, delegate(PlannedFile f) { return f.Dest; }, out found, out known);
            List<PlannedFile> copied = new List<PlannedFile>();
            for (int i = 0; i < files.Count; i++)
                if (RobocopyRunner.Matches(files[i], found[i])) copied.Add(files[i]);
            return copied;
        }
    }
}
