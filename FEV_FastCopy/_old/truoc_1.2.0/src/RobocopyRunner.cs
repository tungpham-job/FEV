using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace FevFastCopy
{
    public class RobocopyOptions
    {
        public int Threads = 8;
        public int Retries = 2;
        public int WaitSeconds = 5;
    }

    public class CopyProgress
    {
        public int TotalFiles, DoneFiles;
        public long TotalBytes, DoneBytes;
        public long BaseBytes;          // 今回の実行前にコピー済みの容量 (速度計算用)
        public double Seconds;
        public string Current = "";
    }

    public class CopyResult
    {
        public bool Stopped;
        public readonly List<PlannedFile> Remaining = new List<PlannedFile>();
        public readonly List<string> Incomplete = new List<string>();   // 削除できなかった途中ファイル
        public readonly List<string> Errors = new List<string>();
    }

    public static class RobocopyRunner
    {
        private const int MaxArguments = 30000;
        private static readonly TimeSpan TimeTolerance = TimeSpan.FromSeconds(2);

        // 出力の「サイズ <TAB> フルパス」行
        private static readonly Regex FileSegment = new Regex(@"\d+\t([^\t]+)");
        // エラー行 (言語に依存しないようエラーコードで判定)
        private static readonly Regex ErrorLine = new Regex(@"\(0x(?<code>[0-9A-Fa-f]{8})\)[^\\]*?(?<path>[A-Za-z]:\\.*|\\\\.*)$");

        // robocopy の引数一覧を作成 (フォルダは1件ずつ、ファイルは親フォルダごと)
        public static List<string> BuildArguments(IList<SourceItem> sources, string dest, bool overwrite,
                                                  bool skipExisting, RobocopyOptions options)
        {
            string common = Common(Mode(overwrite, skipExisting), options);
            List<string> commands = new List<string>();
            Dictionary<string, List<string>> files = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            foreach (SourceItem s in sources)
            {
                if (s.IsFolder)
                {
                    commands.Add(Quote(s.FullPath) + " " + Quote(Path.Combine(dest, s.Name)) + " /E" + common);
                    continue;
                }
                List<string> names;
                if (!files.TryGetValue(s.Parent, out names)) files[s.Parent] = names = new List<string>();
                names.Add(s.Name);
            }

            foreach (KeyValuePair<string, List<string>> group in files)
                AddFileCommands(commands, group.Key, dest, group.Value, common);
            return commands;
        }

        // 再開・再試行: 残りのファイルだけを指定し、フォルダ構成 (空フォルダ) も作り直す
        public static List<string> BuildRetryArguments(IList<SourceItem> sources, IList<PlannedFile> remaining, string dest,
                                                       bool overwrite, bool skipExisting, RobocopyOptions options)
        {
            List<string> commands = new List<string>();
            // キー: 上書きが必要か | コピー元フォルダ | コピー先フォルダ
            Dictionary<string, List<string>> groups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (PlannedFile f in remaining)
            {
                string key = (f.Dirty ? "1" : "0") + "|" + Path.GetDirectoryName(f.Source) + "|" + Path.GetDirectoryName(f.Dest);
                List<string> names;
                if (!groups.TryGetValue(key, out names)) groups[key] = names = new List<string>();
                names.Add(Path.GetFileName(f.Source));
            }
            foreach (KeyValuePair<string, List<string>> group in groups)
            {
                string[] parts = group.Key.Split('|');
                if (!Directory.Exists(parts[1])) continue;   // なくなった分は結果でエラーにする
                string mode = parts[0] == "1" ? ForceMode : Mode(overwrite, skipExisting);
                AddFileCommands(commands, parts[1], parts[2], group.Value, Common(mode, options));
            }
            foreach (SourceItem s in sources)
            {
                if (s.IsFolder && Directory.Exists(s.FullPath))
                    commands.Add(Quote(s.FullPath) + " " + Quote(Path.Combine(dest, s.Name)) + " /E /XF *" + Common("/XO", options));
            }
            return commands;
        }

        private static string forceMode;

        // 上書き指定。サイズと日時が同じでも内部の変更日時が違うファイル (Modified) は
        // /IM がないと飛ばされる。古い robocopy には /IM がないので確認してから付ける
        private static string ForceMode
        {
            get
            {
                if (forceMode == null)
                {
                    ProcessStartInfo info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "robocopy.exe"), "/?");
                    info.UseShellExecute = false;
                    info.CreateNoWindow = true;
                    info.RedirectStandardOutput = true;
                    using (Process process = Process.Start(info))
                    {
                        string help = process.StandardOutput.ReadToEnd();
                        process.WaitForExit();
                        forceMode = Regex.IsMatch(help, @"/IM\s*::") ? "/IS /IT /IM" : "/IS /IT";
                    }
                }
                return forceMode;
            }
        }

        private static string Mode(bool overwrite, bool skipExisting)
        {
            return overwrite ? ForceMode : skipExisting ? "/XC /XN /XO" : "/XO";
        }

        private static string Common(string mode, RobocopyOptions options)
        {
            return " /MT:" + options.Threads + " /FFT /R:" + options.Retries + " /W:" + options.WaitSeconds +
                   " /NDL /COPY:DAT " + mode + " /BYTES /NP /FP /NC /NJH /NJS /XX";
        }

        private static void AddFileCommands(List<string> commands, string sourceDir, string destDir,
                                            List<string> fileNames, string common)
        {
            string head = Quote(sourceDir) + " " + Quote(destDir);
            StringBuilder names = new StringBuilder();
            foreach (string name in fileNames)
            {
                // コマンドラインの長さ制限を超える前に分割
                if (names.Length > 0 && head.Length + names.Length + name.Length + common.Length > MaxArguments)
                {
                    commands.Add(head + names + common);
                    names.Length = 0;
                }
                names.Append(' ').Append(Quote(name));
            }
            commands.Add(head + names + common);
        }

        // 末尾の \ は引用符を打ち消すため二重にする
        private static string Quote(string path)
        {
            return "\"" + (path.EndsWith("\\") ? path + "\\" : path) + "\"";
        }

        private class State
        {
            public CopyProgress Progress = new CopyProgress();
            public Dictionary<string, PlannedFile> Files = new Dictionary<string, PlannedFile>(StringComparer.OrdinalIgnoreCase);
            public List<PlannedFile> Pending = new List<PlannedFile>();
            public HashSet<PlannedFile> Seen = new HashSet<PlannedFile>();
            public Dictionary<string, int> ErrorCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, string> ErrorTexts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, int> ErrorCodes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            public List<string> OtherMessages = new List<string>();
            public Action<PlannedFile> Confirmed;
            public string LastErrorPath;
        }

        // doneFiles / doneBytes は以前の実行でコピー済みの分
        public static CopyResult Run(IList<PlannedFile> planned, IList<string> commands, int retries,
                                     int doneFiles, long doneBytes,
                                     Action<CopyProgress> report, CancellationToken token,
                                     Action<PlannedFile> confirmed)
        {
            DateTime started = DateTime.UtcNow;
            State state = new State();
            state.Confirmed = confirmed;
            state.Progress.DoneFiles = doneFiles;
            state.Progress.DoneBytes = state.Progress.BaseBytes = state.Progress.TotalBytes = doneBytes;
            foreach (PlannedFile f in planned)
            {
                state.Files[f.Source] = f;
                state.Progress.TotalBytes += f.Bytes;
            }
            state.Progress.TotalFiles = doneFiles + planned.Count;

            CopyResult result = new CopyResult();
            Stopwatch watch = Stopwatch.StartNew();
            string logFolder = Path.Combine(Path.GetTempPath(), "FEV_FastCopy");
            Directory.CreateDirectory(logFolder);

            foreach (string arguments in commands)
            {
                if (token.IsCancellationRequested) break;
                string log = Path.Combine(logFolder, Guid.NewGuid().ToString("N") + ".log");
                int exitCode = RunOne(arguments, log, state, watch, report, token);
                if (exitCode >= 16 && !token.IsCancellationRequested)
                    result.Errors.Add("robocopy không chạy được (mã " + exitCode + ")");
                try { File.Delete(log); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }

            result.Stopped = token.IsCancellationRequested;
            // 貼り付け先を実際に確認して結果を確定する
            foreach (PlannedFile f in planned)
            {
                int errors;
                state.ErrorCounts.TryGetValue(f.Source, out errors);
                // 上書き対象は元から日時が一致することがあるため、robocopy が実際に処理した場合だけ完了とする
                if (errors <= retries && (!(f.Exists || f.Dirty) || state.Seen.Contains(f)) && IsCopied(f))
                {
                    f.Dirty = false;
                    if (confirmed != null) confirmed(f);
                    continue;
                }
                result.Remaining.Add(f);
                RemovePartial(f, state.Seen.Contains(f), started, result);
                if (result.Stopped) continue;
                string text;
                int code;
                state.ErrorTexts.TryGetValue(f.Source, out text);
                if (state.ErrorCodes.TryGetValue(f.Source, out code)) text = Fmt.Error(code, text);
                else text = File.Exists(f.Source) ? "Không copy được." : "Không còn file nguồn.";
                result.Errors.Add(f.Source + ": " + text);
            }
            if (result.Errors.Count > 0) result.Errors.AddRange(state.OtherMessages);
            return result;
        }

        private static int RunOne(string arguments, string log, State state, Stopwatch watch,
                                  Action<CopyProgress> report, CancellationToken token)
        {
            ProcessStartInfo info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "robocopy.exe"));
            // 日本語・ベトナム語のファイル名のため Unicode ログを読み取る
            info.Arguments = arguments + " " + Quote("/UNILOG:" + log);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;

            using (Process process = Process.Start(info))
            {
                ChildJob.Add(process);   // このアプリが落ちたら robocopy も終了させる
                long position = 0;
                StringBuilder rest = new StringBuilder();
                Decoder decoder = Encoding.Unicode.GetDecoder();
                try
                {
                    bool exited = false;
                    while (!exited)
                    {
                        exited = process.WaitForExit(300);
                        if (!exited && token.IsCancellationRequested)
                        {
                            Kill(process);
                            exited = true;
                        }
                        ReadLog(log, ref position, decoder, rest, state, exited);
                        UpdateProgress(state, watch, report);
                    }
                    return process.ExitCode;
                }
                finally
                {
                    Kill(process);   // 例外時に robocopy を残さない
                }
            }
        }

        private static void Kill(Process process)
        {
            try
            {
                if (!process.HasExited) { process.Kill(); process.WaitForExit(); }
            }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
        }

        private static void ReadLog(string log, ref long position, Decoder decoder, StringBuilder rest,
                                    State state, bool final)
        {
            if (!File.Exists(log)) return;
            using (FileStream stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                stream.Position = position;
                byte[] buffer = new byte[65536];
                char[] chars = new char[65536];
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    rest.Append(chars, 0, decoder.GetChars(buffer, 0, read, chars, 0));
                    position += read;
                }
            }

            string text = rest.ToString();
            int end = final ? text.Length : text.LastIndexOf('\n') + 1;
            if (end == 0) return;
            foreach (string line in text.Substring(0, end).Split('\n')) ParseLine(line.Trim('\r', '﻿'), state);
            rest.Remove(0, end);
        }

        private static void ParseLine(string line, State state)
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
                state.LastErrorPath = path;
                int code = unchecked((int)Convert.ToUInt32(match.Groups["code"].Value, 16));
                state.ErrorCodes[path] = code;
                if (!state.Files.ContainsKey(path)) state.OtherMessages.Add(path + ": " + Fmt.Error(code, null));
                return;
            }

            // 1行に複数のパスやメッセージが続くことがある (/MT の出力は混ざる)
            MatchCollection segments = FileSegment.Matches(line);
            if (segments.Count > 0)
            {
                state.LastErrorPath = null;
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
            if (state.LastErrorPath != null)
            {
                state.ErrorTexts[state.LastErrorPath] = line.Trim();
                state.LastErrorPath = null;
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

        private static void UpdateProgress(State state, Stopwatch watch, Action<CopyProgress> report)
        {
            for (int i = state.Pending.Count - 1; i >= 0; i--)
            {
                PlannedFile f = state.Pending[i];
                if (!IsCopied(f)) continue;
                state.Progress.DoneFiles++;
                state.Progress.DoneBytes += f.Bytes;
                state.Pending.RemoveAt(i);
                // 元から同じ内容のファイルは書き換え中でも一致するので、ここでは完了の記録をしない
                bool sameBefore = f.Exists && f.DestBytes == f.Bytes &&
                                  (f.DestTimeUtc - f.TimeUtc).Duration() <= TimeTolerance;
                if (state.Confirmed != null && !sameBefore && !f.Dirty) state.Confirmed(f);
            }
            state.Progress.Seconds = watch.Elapsed.TotalSeconds;
            if (report == null) return;
            CopyProgress p = state.Progress;
            report(new CopyProgress
            {
                TotalFiles = p.TotalFiles, DoneFiles = p.DoneFiles, TotalBytes = p.TotalBytes,
                DoneBytes = p.DoneBytes, BaseBytes = p.BaseBytes, Seconds = p.Seconds, Current = p.Current
            });
        }

        // コピー途中のまま残っているファイルか
        public static bool IsPartial(PlannedFile f, bool seen, DateTime started)
        {
            FileInfo dest = new FileInfo(f.Dest);
            if (!dest.Exists || IsCopied(f)) return false;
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

        // コピー途中のファイルを削除する。途中でも容量は元と同じで日時は現在時刻になるため、
        // 残すと次回「新しいファイル」と判定されてしまう
        private static void RemovePartial(PlannedFile f, bool seen, DateTime started, CopyResult result)
        {
            try
            {
                if (!IsPartial(f, seen, started)) return;
                FileInfo dest = new FileInfo(f.Dest);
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
        public static bool IsCopied(PlannedFile f)
        {
            try
            {
                FileInfo dest = new FileInfo(f.Dest);
                return dest.Exists && dest.Length == f.Bytes &&
                       (dest.LastWriteTimeUtc - f.TimeUtc).Duration() <= TimeTolerance;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }
}
