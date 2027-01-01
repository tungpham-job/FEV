using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace FevFastCopy
{
    public class RobocopyOptions
    {
        public int Threads = 0;         // 0 = 自動
        public bool Compress = false;
        public int Retries = 2;
        public int WaitSeconds = 5;
    }

    public enum CopyStage { Measuring, Copying, Waiting, Checking }

    public class CopyProgress
    {
        public CopyStage Stage;
        public int TotalFiles, DoneFiles;
        public long TotalBytes, DoneBytes;
        public double Seconds;
        public string Current = "";
        public double Waited;           // 接続待ちの経過秒
        public double Latency = -1;     // 自動でない場合は -1
        public int Threads;             // 0 = 未決定
        public bool Compress;

        public CopyProgress Copy() { return (CopyProgress)MemberwiseClone(); }
    }

    // 1回の実行の指示
    public class CopyRequest
    {
        public IList<SourceItem> Items;
        public string Dest;
        public bool Overwrite, SkipExisting;
        public bool Resume;                     // 再開・再試行
        public List<PlannedFile> Files;         // 今回コピーするファイル
        public int DoneFiles;                   // 以前の実行でコピー済みの分
        public long DoneBytes;
        public RobocopyOptions Options;
        public Action<CopyProgress> Report;
        public Action<PlannedFile> Confirmed;
        public CancellationToken Token;
    }

    public class CopyResult
    {
        public bool Stopped;
        public bool Lost;                       // 切断したまま終わった (コピー先を確認できていない)
        public bool TimedOut;                   // 接続待ちの時間切れ
        public double WaitedSeconds;
        public readonly List<PlannedFile> Remaining = new List<PlannedFile>();
        public readonly List<string> Incomplete = new List<string>();   // 削除できなかった途中ファイル
        public readonly List<string> Errors = new List<string>();
    }

    public class RobocopyCommand
    {
        public string Arguments;    // /MT とログ指定は起動時に付ける
        public int Files;
        public int Phase;           // 前の段階がすべて終わってから次へ進む
    }

    public static class RobocopyRunner
    {
        public static int WaitLimitSeconds = 180;   // 切断時に待つ時間
        private const int RetrySeconds = 5;
        private const int MaxArguments = 30000;
        private const int MaxProcesses = 8;
        private const int WholeFolders = 8;         // 残りがこれより多くのフォルダにまたがる場合はまとめて指定
        private static readonly TimeSpan TimeTolerance = TimeSpan.FromSeconds(2);

        // 出力の「サイズ <TAB> フルパス」行
        private static readonly Regex FileSegment = new Regex(@"\d+\t([^\t]+)");
        // エラー行 (言語に依存しないようエラーコードで判定)
        private static readonly Regex ErrorLine = new Regex(@"\(0x(?<code>[0-9A-Fa-f]{8})\)[^\\]*?(?<path>[A-Za-z]:\\.*|\\\\.*)$");

        // ---- 引数の作成 ----

        // フォルダは1件ずつ、ファイルは親フォルダごと
        private static List<RobocopyCommand> Build(CopyRequest r)
        {
            string common = Common(Mode(r.Overwrite, r.SkipExisting), r.Options);
            List<RobocopyCommand> commands = new List<RobocopyCommand>();
            Dictionary<string, List<string>> files = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<SourceItem, List<PlannedFile>> byItem = ByItem(r.Items, r.Files);

            foreach (SourceItem s in r.Items)
            {
                if (s.IsFolder)
                {
                    List<PlannedFile> inside;
                    byItem.TryGetValue(s, out inside);
                    commands.Add(FolderCommand(s, r.Dest, "", common, inside == null ? 0 : inside.Count, 0));
                    continue;
                }
                List<string> names;
                if (!files.TryGetValue(s.Parent, out names)) files[s.Parent] = names = new List<string>();
                names.Add(s.Name);
            }

            foreach (KeyValuePair<string, List<string>> group in files)
                AddFileCommands(commands, group.Key, r.Dest, group.Value, common, 0);
            return commands;
        }

        // 再開・再試行: 残りのファイルだけを指定し、フォルダ構成 (空フォルダ) も作り直す
        private static List<RobocopyCommand> BuildRetry(CopyRequest r, List<PlannedFile> remaining)
        {
            List<RobocopyCommand> commands = new List<RobocopyCommand>();
            HashSet<PlannedFile> covered = new HashSet<PlannedFile>();
            Dictionary<SourceItem, List<PlannedFile>> byItem = ByItem(r.Items, remaining);

            foreach (SourceItem s in r.Items)
            {
                if (!s.IsFolder || !Directory.Exists(s.FullPath)) continue;
                List<PlannedFile> inside;
                if (!byItem.TryGetValue(s, out inside)) inside = new List<PlannedFile>();
                List<PlannedFile> plain = inside.FindAll(delegate(PlannedFile f) { return !f.Dirty; });
                HashSet<string> folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (PlannedFile f in plain) folders.Add(Path.GetDirectoryName(f.Source));

                // 多くのフォルダに残っている場合は、コピー済みを飛ばす通常の指定の方が速い。
                // 強制上書きの分 (段階 0) が終わった後に実行し、同じファイルを同時に書かない
                if (!r.Overwrite && folders.Count > WholeFolders)
                {
                    commands.Add(FolderCommand(s, r.Dest, "", Common(Mode(false, r.SkipExisting), r.Options), plain.Count, 1));
                    covered.UnionWith(plain);
                }
                else commands.Add(FolderCommand(s, r.Dest, " /XF *", Common("/XO", r.Options), 0, 0));
            }

            // キー: 上書きが必要か | コピー元フォルダ | コピー先フォルダ
            Dictionary<string, List<string>> groups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (PlannedFile f in remaining)
            {
                if (f.Missing || covered.Contains(f)) continue;   // なくなった分は結果でエラーにする
                string key = (f.Dirty ? "1" : "0") + "|" + Path.GetDirectoryName(f.Source) + "|" + Path.GetDirectoryName(f.Dest);
                List<string> names;
                if (!groups.TryGetValue(key, out names)) groups[key] = names = new List<string>();
                names.Add(Path.GetFileName(f.Source));
            }
            foreach (KeyValuePair<string, List<string>> group in groups)
            {
                string[] parts = group.Key.Split('|');
                string mode = parts[0] == "1" ? ForceMode : Mode(r.Overwrite, r.SkipExisting);
                AddFileCommands(commands, parts[1], parts[2], group.Value, Common(mode, r.Options), 0);
            }
            return commands;
        }

        private static Dictionary<SourceItem, List<PlannedFile>> ByItem(IList<SourceItem> items, List<PlannedFile> files)
        {
            Dictionary<SourceItem, List<PlannedFile>> result = new Dictionary<SourceItem, List<PlannedFile>>();
            Dictionary<string, SourceItem> owners = new Dictionary<string, SourceItem>(StringComparer.OrdinalIgnoreCase);
            foreach (PlannedFile f in files)
            {
                string folder = Path.GetDirectoryName(f.Source);
                SourceItem owner;
                if (!owners.TryGetValue(folder, out owner))
                {
                    foreach (SourceItem s in items)
                    {
                        if (s.IsFolder && (folder + "\\").StartsWith(s.FullPath + "\\", StringComparison.OrdinalIgnoreCase)) { owner = s; break; }
                    }
                    owners[folder] = owner;
                }
                if (owner == null) continue;
                List<PlannedFile> list;
                if (!result.TryGetValue(owner, out list)) result[owner] = list = new List<PlannedFile>();
                list.Add(f);
            }
            return result;
        }

        private static RobocopyCommand FolderCommand(SourceItem s, string dest, string extra, string common, int files, int phase)
        {
            return new RobocopyCommand
            {
                Arguments = Quote(s.FullPath) + " " + Quote(Path.Combine(dest, s.Name)) + " /E" + extra + common, Files = files, Phase = phase
            };
        }

        private static readonly Lazy<string> help = new Lazy<string>(delegate
        {
            ProcessStartInfo info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "robocopy.exe"), "/?");
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            using (Process process = Process.Start(info))
            {
                string text = process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                return text;
            }
        });

        // 古い robocopy には /COMPRESS がない
        public static bool CanCompress
        {
            get { return Regex.IsMatch(help.Value, @"/COMPRESS\s*::"); }
        }

        // 上書き指定。サイズと日時が同じでも内部の変更日時が違うファイル (Modified) は
        // /IM がないと飛ばされる。古い robocopy には /IM がないので確認してから付ける
        private static string ForceMode
        {
            get { return Regex.IsMatch(help.Value, @"/IM\s*::") ? "/IS /IT /IM" : "/IS /IT"; }
        }

        private static string Mode(bool overwrite, bool skipExisting)
        {
            return overwrite ? ForceMode : skipExisting ? "/XC /XN /XO" : "/XO";
        }

        private static string Common(string mode, RobocopyOptions options)
        {
            return " /FFT /R:" + options.Retries + " /W:" + options.WaitSeconds +
                   " /NDL /COPY:DAT " + mode + (options.Compress && CanCompress ? " /COMPRESS" : "") +
                   " /BYTES /NP /FP /NC /NJH /NJS /XX";
        }

        private static void AddFileCommands(List<RobocopyCommand> commands, string sourceDir, string destDir,
                                            List<string> fileNames, string common, int phase)
        {
            string head = Quote(sourceDir) + " " + Quote(destDir);
            StringBuilder names = new StringBuilder();
            int count = 0;
            foreach (string name in fileNames)
            {
                // コマンドラインの長さ制限を超える前に分割
                if (count > 0 && head.Length + names.Length + name.Length + common.Length > MaxArguments)
                {
                    commands.Add(new RobocopyCommand { Arguments = head + names + common, Files = count, Phase = phase });
                    names.Length = 0;
                    count = 0;
                }
                names.Append(' ').Append(Quote(name));
                count++;
            }
            commands.Add(new RobocopyCommand { Arguments = head + names + common, Files = count, Phase = phase });
        }

        // 末尾の \ は引用符を打ち消すため二重にする
        private static string Quote(string path)
        {
            return "\"" + (path.EndsWith("\\") ? path + "\\" : path) + "\"";
        }

        // ---- 実行 ----

        // 実行中の robocopy 1つ
        private class Active
        {
            public Process Process;
            public RobocopyCommand Command;
            public bool Large;
            public string Log;
            public long Position;
            public readonly StringBuilder Rest = new StringBuilder();
            public readonly Decoder Decoder = Encoding.Unicode.GetDecoder();
            public string LastErrorPath;
        }

        private class State
        {
            public CopyRequest Request;
            public List<string> Roots;
            public DateTime Started = DateTime.UtcNow;
            public readonly Stopwatch Watch = Stopwatch.StartNew();
            public readonly CopyProgress Progress = new CopyProgress();
            public readonly CopyResult Result = new CopyResult();

            // 以下は1巡ごとに作り直す
            public Dictionary<string, PlannedFile> Files;
            public HashSet<PlannedFile> Pending, Seen, Sure;
            public Dictionary<string, int> ErrorCounts, ErrorCodes;
            public Dictionary<string, string> ErrorTexts;
            public List<string> OtherMessages;
            public bool Suspect;                // 切断の可能性があるエラーが出た
            public Task<List<PlannedFile>> Checking;
            public Stopwatch CheckWatch;
            public double NextCheck;
            public Stopwatch Quiet;

            public void Begin(List<PlannedFile> files)
            {
                Files = new Dictionary<string, PlannedFile>(StringComparer.OrdinalIgnoreCase);
                long bytes = 0, rest = 0;
                foreach (PlannedFile f in Request.Files) bytes += f.Bytes;
                foreach (PlannedFile f in files) { Files[f.Source] = f; rest += f.Bytes; }
                Pending = new HashSet<PlannedFile>();
                Seen = new HashSet<PlannedFile>();
                Sure = new HashSet<PlannedFile>();
                ErrorCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                ErrorCodes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                ErrorTexts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                OtherMessages = new List<string>();
                Suspect = false;
                Checking = null;
                NextCheck = 0;
                Quiet = Stopwatch.StartNew();
                Progress.TotalFiles = Request.DoneFiles + Request.Files.Count;
                Progress.TotalBytes = Request.DoneBytes + bytes;
                Progress.DoneFiles = Progress.TotalFiles - files.Count;
                Progress.DoneBytes = Progress.TotalBytes - rest;
                Progress.Current = "";
            }

            public void Report(CopyStage stage)
            {
                Progress.Stage = stage;
                Progress.Seconds = Watch.Elapsed.TotalSeconds;
                if (Request.Report != null) Request.Report(Progress.Copy());
            }
        }

        public static CopyResult Run(CopyRequest r)
        {
            State state = new State { Request = r, Roots = Network.Roots(r.Items, r.Dest) };
            CopyResult result = state.Result;
            List<PlannedFile> files = r.Files;
            List<RobocopyCommand> commands = null;
            bool resume = r.Resume;
            int fruitless = 0;
            Directory.CreateDirectory(LogFolder);

            state.Begin(files);
            state.Report(CopyStage.Measuring);
            if (!Network.Reachable(state.Roots, 10000) && !WaitForNetwork(state)) return Offline(files, state);
            Measure(state);

            while (true)
            {
                if (resume) Refresh(files, r.Dest);
                commands = resume ? BuildRetry(r, files) : Build(r);
                resume = true;
                state.Begin(files);
                bool lost = RunAll(commands, state);

                if (r.Token.IsCancellationRequested)
                {
                    result.Stopped = true;
                    List<PlannedFile> left = lost || !Network.Reachable(state.Roots, 10000) ? null : Settle(files, state, true, false);
                    if (left == null) return Offline(files, state);
                    result.Remaining.AddRange(left);
                    return result;
                }

                state.Progress.Current = "";
                if (!lost) state.Report(CopyStage.Checking);
                List<PlannedFile> rest = lost ? null : Settle(files, state, false, false);
                lost = rest == null;
                while (rest == null)
                {
                    if (!WaitForNetwork(state)) return Offline(files, state);
                    state.Report(CopyStage.Checking);
                    rest = Settle(files, state, true, true);
                }

                // 切断で失敗した分は、つながっていれば自動でやり直す。進まない場合は 3 回まで
                bool again = rest.Count > 0 && (lost || rest.Exists(delegate(PlannedFile f)
                {
                    int code;
                    return state.ErrorCodes.TryGetValue(f.Source, out code) && Network.IsNetworkError(code);
                }));
                fruitless = lost || rest.Count < files.Count ? 0 : fruitless + 1;
                if (!again || fruitless >= 3)
                {
                    result.Remaining.AddRange(rest);
                    Describe(rest, state);
                    return result;
                }
                files = rest;
            }
        }

        private static string LogFolder { get { return Path.Combine(Path.GetTempPath(), "FEV_FastCopy"); } }

        // コピー前に一度だけスレッド数を決め、終わるまで変えない
        private static void Measure(State state)
        {
            RobocopyOptions options = state.Request.Options;
            CopyProgress p = state.Progress;
            p.Compress = options.Compress && CanCompress;
            if (options.Threads > 0) { p.Threads = options.Threads; return; }
            long bytes = 0;
            foreach (PlannedFile f in state.Request.Files) bytes += f.Bytes;
            p.Latency = Network.Latency(state.Roots);
            p.Threads = Network.ChooseThreads(p.Latency, state.Request.Files.Count, bytes);
        }

        // つながったら true、時間切れか停止なら false
        private static bool WaitForNetwork(State state)
        {
            CancellationToken token = state.Request.Token;
            state.Watch.Stop();
            Stopwatch waited = Stopwatch.StartNew();
            Task<bool> probe = null;
            double next = 0;
            try
            {
                while (!token.IsCancellationRequested)
                {
                    if (probe != null && probe.IsCompleted)
                    {
                        if (!probe.IsFaulted && probe.Result) return true;
                        probe = null;
                        next = waited.Elapsed.TotalSeconds + RetrySeconds;
                    }
                    if (waited.Elapsed.TotalSeconds >= WaitLimitSeconds)
                    {
                        state.Result.TimedOut = true;
                        return false;
                    }
                    if (probe == null && waited.Elapsed.TotalSeconds >= next) probe = Network.Probe(state.Roots);
                    state.Progress.Waited = waited.Elapsed.TotalSeconds;
                    state.Report(CopyStage.Waiting);
                    Thread.Sleep(250);
                }
                return false;
            }
            finally
            {
                state.Result.WaitedSeconds += waited.Elapsed.TotalSeconds;
                state.Watch.Start();
            }
        }

        // 切断したまま終わる場合: 実行中に確認できた分だけを完了とし、残りは次回に上書きする
        private static CopyResult Offline(List<PlannedFile> files, State state)
        {
            CopyResult result = state.Result;
            result.Stopped = result.Lost = true;
            result.Incomplete.Clear();
            foreach (PlannedFile f in files)
            {
                if (state.Sure.Contains(f)) continue;
                f.Dirty = true;
                result.Remaining.Add(f);
            }
            return result;
        }

        // コマンドをすべて実行する。切断を検出したら robocopy を止めて true
        private static bool RunAll(List<RobocopyCommand> commands, State state)
        {
            CancellationToken token = state.Request.Token;
            int threads = state.Progress.Threads;
            List<RobocopyCommand> queue = new List<RobocopyCommand>();
            int[] slots = new int[2];   // 段階ごとの同時実行数。合計スレッド数が設定を超えないように分け合う
            // 段階順、同じ段階ではファイルの多いものを先に単独で実行
            foreach (int phase in new int[] { 0, 1 })
            {
                queue.AddRange(commands.FindAll(delegate(RobocopyCommand c) { return c.Phase == phase && IsLarge(c, threads); }));
                List<RobocopyCommand> small = commands.FindAll(delegate(RobocopyCommand c) { return c.Phase == phase && !IsLarge(c, threads); });
                slots[phase] = Math.Max(1, Math.Min(small.Count, Math.Min(MaxProcesses, threads)));
                queue.AddRange(small);
            }

            List<Active> active = new List<Active>();
            Task<bool> probe = null;
            Stopwatch probeWatch = null;
            int failures = 0;
            bool suspect = false;
            try
            {
                while (true)
                {
                    while (queue.Count > 0 && !token.IsCancellationRequested && CanStart(queue[0], active, threads, slots))
                    {
                        RobocopyCommand command = queue[0];
                        bool large = IsLarge(command, threads);
                        queue.RemoveAt(0);
                        active.Add(Start(command, large, large ? threads : threads / slots[command.Phase]));
                    }
                    if (active.Count == 0) break;

                    active[0].Process.WaitForExit(active.Count > 1 ? 100 : 300);
                    if (token.IsCancellationRequested)
                    {
                        foreach (Active a in active) Kill(a.Process);
                        foreach (Active a in active) ReadLog(a, state, true);
                        return false;
                    }
                    for (int i = active.Count - 1; i >= 0; i--)
                    {
                        Active a = active[i];
                        bool exited = a.Process.HasExited;
                        ReadLog(a, state, exited);
                        if (!exited) continue;
                        if (a.Process.ExitCode >= 16)
                        {
                            state.Suspect = true;
                            state.OtherMessages.Add("robocopy không chạy được (mã " + a.Process.ExitCode + ")");
                        }
                        Close(a);
                        active.RemoveAt(i);
                    }
                    UpdateProgress(state);

                    // 切断の確認: それらしいエラーが出たとき、または長く動きがないとき。2 回続けて失敗したら切断とみなす
                    suspect |= state.Suspect;
                    state.Suspect = false;
                    if (probe != null)
                    {
                        if (probe.IsCompleted)
                        {
                            bool ok = !probe.IsFaulted && probe.Result;
                            failures = ok ? 0 : failures + 1;
                            probe = null;
                            if (ok) suspect = false;
                            if (ok) state.Quiet.Restart();
                        }
                        else if (probeWatch.Elapsed.TotalSeconds > 30) failures = 2;
                    }
                    if (failures >= 2)
                    {
                        foreach (Active a in active) Kill(a.Process);
                        foreach (Active a in active) ReadLog(a, state, true);
                        return true;
                    }
                    if (probe == null && (suspect || failures > 0 || state.Quiet.Elapsed.TotalSeconds > 15))
                    {
                        probe = Network.Probe(state.Roots);
                        probeWatch = Stopwatch.StartNew();
                    }
                }
                // 確認が終わる前に robocopy が終了した場合
                return (suspect || failures > 0) && !Network.Reachable(state.Roots, 15000);
            }
            finally
            {
                foreach (Active a in active) Close(a);   // 例外時に robocopy を残さない
            }
        }

        private static bool IsLarge(RobocopyCommand c, int threads)
        {
            return c.Files >= threads * 4;
        }

        private static bool CanStart(RobocopyCommand next, List<Active> active, int threads, int[] slots)
        {
            if (active.Count == 0) return true;
            if (active[0].Command.Phase != next.Phase || active[0].Large || IsLarge(next, threads)) return false;
            return active.Count < slots[next.Phase];
        }

        private static Active Start(RobocopyCommand command, bool large, int threads)
        {
            Active a = new Active { Command = command, Large = large };
            a.Log = Path.Combine(LogFolder, Guid.NewGuid().ToString("N") + ".log");
            ProcessStartInfo info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "robocopy.exe"));
            // 日本語・ベトナム語のファイル名のため Unicode ログを読み取る
            info.Arguments = command.Arguments + " /MT:" + threads + " " + Quote("/UNILOG:" + a.Log);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            a.Process = Process.Start(info);
            ChildJob.Add(a.Process);   // このアプリが落ちたら robocopy も終了させる
            return a;
        }

        private static void Close(Active a)
        {
            Kill(a.Process);
            a.Process.Dispose();
            try { File.Delete(a.Log); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        private static void Kill(Process process)
        {
            try
            {
                // 切断中は終了に時間がかかることがあるので、待つ時間を限る
                if (!process.HasExited) { process.Kill(); process.WaitForExit(5000); }
            }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
        }

        // ---- 出力の解析と進捗 ----

        private static void ReadLog(Active a, State state, bool final)
        {
            if (!File.Exists(a.Log)) return;
            using (FileStream stream = new FileStream(a.Log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                stream.Position = a.Position;
                byte[] buffer = new byte[65536];
                char[] chars = new char[65536];
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    a.Rest.Append(chars, 0, a.Decoder.GetChars(buffer, 0, read, chars, 0));
                    a.Position += read;
                    state.Quiet.Restart();
                }
            }

            string text = a.Rest.ToString();
            int end = final ? text.Length : text.LastIndexOf('\n') + 1;
            if (end == 0) return;
            foreach (string line in text.Substring(0, end).Split('\n')) ParseLine(line.Trim('\r', '\uFEFF'), a, state);
            a.Rest.Remove(0, end);
        }

        private static void ParseLine(string line, Active a, State state)
        {
            if (line.Trim().Length == 0) return;
            PlannedFile file;

            Match match = ErrorLine.Match(line);
            if (match.Success)
            {
                // 全角空白で終わる名前があるため、改行だけを取り除く
                string shown = match.Groups["path"].Value.TrimEnd('\r', '\n');
                string path = Resolve(shown, state) ?? shown;
                int count;
                state.ErrorCounts.TryGetValue(path, out count);
                state.ErrorCounts[path] = count + 1;
                a.LastErrorPath = path;
                int code = unchecked((int)Convert.ToUInt32(match.Groups["code"].Value, 16));
                state.ErrorCodes[path] = code;
                // 割り当てドライブごと消えた場合は「見つからない」(2, 3) になる
                if (code == 2 || code == 3 || Network.IsNetworkError(code)) state.Suspect = true;
                if (!state.Files.ContainsKey(path)) state.OtherMessages.Add(path + ": " + Fmt.Error(code, null));
                return;
            }

            // 1行に複数のパスやメッセージが続くことがある (/MT の出力は混ざる)
            MatchCollection segments = FileSegment.Matches(line);
            if (segments.Count > 0)
            {
                a.LastErrorPath = null;
                foreach (Match segment in segments)
                {
                    string path = Resolve(segment.Groups[1].Value.TrimEnd('\r', '\n'), state);
                    if (path == null) continue;
                    file = state.Files[path];
                    if (!state.Seen.Add(file)) continue;
                    state.Pending.Add(file);
                    state.Progress.Current = file.Source;
                }
                return;
            }

            // エラー行の次の行が理由の説明
            if (a.LastErrorPath != null)
            {
                state.ErrorTexts[a.LastErrorPath] = line.Trim();
                a.LastErrorPath = null;
            }
        }

        // 出力の文字列から対象ファイルのパスを特定する。後ろに別のメッセージが付いた場合は前方一致 (最長)
        private static string Resolve(string text, State state)
        {
            if (state.Files.ContainsKey(text)) return text;
            string best = null;
            foreach (string key in state.Files.Keys)
            {
                if ((best == null || key.Length > best.Length) && text.StartsWith(key, StringComparison.OrdinalIgnoreCase))
                    best = key;
            }
            return best;
        }

        // コピー先の確認は裏で行い、停止ボタンや切断の検出を待たせない
        private static void UpdateProgress(State state)
        {
            double now = state.Watch.Elapsed.TotalSeconds;
            if (state.Checking != null && state.Checking.IsCompleted)
            {
                // 確認に時間がかかる相手ほど間隔を空ける
                double took = state.CheckWatch.Elapsed.TotalSeconds;
                state.NextCheck = now + Math.Max(state.Progress.Latency > 5 ? 2 : 0.3, took * 5);
                if (!state.Checking.IsFaulted)
                {
                    foreach (PlannedFile f in state.Checking.Result)
                    {
                        if (!state.Pending.Remove(f)) continue;
                        state.Quiet.Restart();
                        state.Progress.DoneFiles++;
                        state.Progress.DoneBytes += f.Bytes;
                        // 元から同じ内容のファイルは書き換え中でも一致するので、ここでは完了の記録をしない
                        bool sameBefore = f.Exists && f.DestBytes == f.Bytes &&
                                          (f.DestTimeUtc - f.TimeUtc).Duration() <= TimeTolerance;
                        if (sameBefore || f.Dirty) continue;
                        state.Sure.Add(f);
                        if (state.Request.Confirmed != null) state.Request.Confirmed(f);
                    }
                }
                else { Exception ignored = state.Checking.Exception; }
                state.Checking = null;
            }
            if (state.Checking == null && state.Pending.Count > 0 && now >= state.NextCheck)
            {
                List<PlannedFile> files = new List<PlannedFile>(state.Pending);
                state.CheckWatch = Stopwatch.StartNew();
                state.Checking = Task.Factory.StartNew(delegate { return Listing.FindCopied(files); });
            }
            state.Report(CopyStage.Copying);
        }

        // ---- 結果の確定 ----

        // コピー先を実際に確認し、未完了のファイルを返す。切断していれば null
        private static List<PlannedFile> Settle(List<PlannedFile> files, State state, bool interrupted, bool lost)
        {
            CopyRequest r = state.Request;
            Listing listing = new Listing(r.Dest);
            FileInfo[] found;
            bool[] known;
            listing.Lookup(files, delegate(PlannedFile f) { return f.Dest; }, out found, out known);
            if (listing.Lost) return null;

            state.Result.Incomplete.Clear();
            List<PlannedFile> rest = new List<PlannedFile>();
            for (int i = 0; i < files.Count; i++)
            {
                PlannedFile f = files[i];
                bool seen = state.Seen.Contains(f);
                // 一覧で確認できなかったものだけ個別に確かめる
                if (!known[i] || (seen && !interrupted && !Matches(f, found[i]))) found[i] = Listing.Stat(f.Dest);
                int errors;
                state.ErrorCounts.TryGetValue(f.Source, out errors);
                // 上書き対象は元から日時が一致することがあるため、robocopy が実際に処理した場合だけ完了とする
                if (errors <= (lost ? 0 : r.Options.Retries) && (!(f.Exists || f.Dirty) || seen) && Matches(f, found[i]))
                {
                    f.Dirty = false;
                    if (r.Confirmed != null) r.Confirmed(f);
                    continue;
                }
                rest.Add(f);
                if (IsPartial(f, found[i], seen, state.Started)) RemovePartial(f, seen, state.Started, state.Result);
            }
            return rest;
        }

        private static void Describe(List<PlannedFile> rest, State state)
        {
            CopyResult result = state.Result;
            foreach (PlannedFile f in rest)
            {
                string text;
                int code;
                state.ErrorTexts.TryGetValue(f.Source, out text);
                if (state.ErrorCodes.TryGetValue(f.Source, out code)) text = Fmt.Error(code, text);
                else text = !f.Missing && File.Exists(f.Source) ? "Không copy được." : "Không còn file nguồn.";
                result.Errors.Add(f.Source + ": " + text);
            }
            bool fatal = state.OtherMessages.Exists(delegate(string m) { return m.StartsWith("robocopy "); });
            if (result.Errors.Count > 0 || fatal) result.Errors.AddRange(state.OtherMessages);
        }

        // 再開前: コピー元の現在の状態を取り直し、コピー先にないファイルは強制上書きの対象から外す
        private static void Refresh(List<PlannedFile> files, string dest)
        {
            FileInfo[] found;
            bool[] known;
            Listing sources = new Listing(null);
            sources.Lookup(files, delegate(PlannedFile f) { return f.Source; }, out found, out known);
            if (!sources.Lost)
            {
                for (int i = 0; i < files.Count; i++)
                {
                    files[i].Missing = known[i] && found[i] == null;
                    if (found[i] == null) continue;
                    files[i].Bytes = found[i].Length;
                    files[i].TimeUtc = found[i].LastWriteTimeUtc;
                }
            }
            List<PlannedFile> dirty = files.FindAll(delegate(PlannedFile f) { return f.Dirty; });
            if (dirty.Count == 0) return;
            Listing dests = new Listing(dest);
            dests.Lookup(dirty, delegate(PlannedFile f) { return f.Dest; }, out found, out known);
            if (dests.Lost) return;
            for (int i = 0; i < dirty.Count; i++)
                if (known[i] && found[i] == null) dirty[i].Dirty = false;
        }

        // コピー途中のまま残っているファイルか
        private static bool IsPartial(PlannedFile f, FileInfo dest, bool seen, DateTime started)
        {
            if (dest == null || Matches(f, dest)) return false;
            // 走査時点から変わっていない既存ファイルは対象外
            if (f.Exists && dest.Length == f.DestBytes && dest.LastWriteTimeUtc == f.DestTimeUtc) return false;
            // 今回の robocopy が書いたと判断できないものは対象外
            // (NAS では途中ファイルが 0 バイトのままログにも出ないことがある。時刻差は 10 分まで許容)
            // NAS では停止直後、途中ファイルがコピー元の日時を持っていることもある (数秒後に現在時刻へ変わる)
            bool written = dest.Length <= f.Bytes &&
                           (dest.LastWriteTimeUtc >= started.AddMinutes(-10) ||
                            (dest.LastWriteTimeUtc - f.TimeUtc).Duration() <= TimeTolerance);
            return seen || written;
        }

        // 保存したセッションの、コピー先に残っている途中ファイル
        public static List<PlannedFile> FindPartial(CopyJob job)
        {
            FileInfo[] found;
            bool[] known;
            new Listing(job.Dest).Lookup(job.Remaining, delegate(PlannedFile f) { return f.Dest; }, out found, out known);
            List<PlannedFile> partial = new List<PlannedFile>();
            for (int i = 0; i < job.Remaining.Count; i++)
            {
                PlannedFile f = job.Remaining[i];
                // 正常に止めた場合、途中のファイルは削除済み (消せなかったものだけ残る)
                if (job.Clean ? f.Dirty && found[i] != null && !Matches(f, found[i])
                              : IsPartial(f, found[i], false, job.Started)) partial.Add(f);
            }
            return partial;
        }

        // コピー途中のファイルを削除する。途中でも容量は元と同じで日時は現在時刻になるため、
        // 残すと次回「新しいファイル」と判定されてしまう
        private static void RemovePartial(PlannedFile f, bool seen, DateTime started, CopyResult result)
        {
            try
            {
                FileInfo dest = Listing.Stat(f.Dest);   // 一覧は少し古いことがあるので直前に確かめる
                if (!IsPartial(f, dest, seen, started)) return;
                dest.IsReadOnly = false;
                dest.Delete();
                f.Dirty = false;
            }
            catch (IOException) { Incomplete(f, result); }
            catch (UnauthorizedAccessException) { Incomplete(f, result); }
        }

        private static void Incomplete(PlannedFile f, CopyResult result)
        {
            f.Dirty = true;
            result.Incomplete.Add(f.Dest);
        }

        // robocopy はコピー完了後に更新日時を設定するため、サイズと日時の一致で完了と判定
        internal static bool Matches(PlannedFile f, FileInfo dest)
        {
            return dest != null && dest.Length == f.Bytes &&
                   (dest.LastWriteTimeUtc - f.TimeUtc).Duration() <= TimeTolerance;
        }
    }
}
