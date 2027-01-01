using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace FevFastCopy
{
    public class AppSettings
    {
        public const int MaxThreads = 32, MaxRetries = 5, MaxWaitSeconds = 10;
        public static readonly int[] RecentChoices = { 0, 5, 10, 15 };

        public bool OpenWhenDone = false;
        public int RecentCount = 5;            // 保存するコピー先の件数 (0 = 保存しない)
        public RobocopyOptions Robocopy = new RobocopyOptions();
        public List<string> Recent = new List<string>();

        public void TrimRecent()
        {
            if (Recent.Count > RecentCount) Recent.RemoveRange(RecentCount, Recent.Count - RecentCount);
        }
    }

    public class LogEntry
    {
        public const string Running = "Đang copy", Unfinished = "Chưa xong", Done = "Hoàn thành",
                            Failure = "Có lỗi", Stopped = "Đã dừng", Dropped = "Đã bỏ";

        public string Id;                      // 旧形式の履歴は null
        public string Time, Status, Dest;
        public int Files, Skipped, Failed, Total;
        public double Seconds = -1;            // 不明は -1
        public long Bytes = -1, DoneBytes = -1;
        public bool Lost;                      // 接続が戻らず停止した
        public List<string> Sources = new List<string>();
        public List<string> Messages = new List<string>();
    }

    // 設定と履歴の保存先: %LOCALAPPDATA%\FEV_FastCopy
    // (XmlSerializer は実行時に一時 DLL を作るため使わない)
    public static class Storage
    {
        private const int MaxHistory = 500;
        private const int KeepMonths = 12;
        private const int MaxMessages = 200;

        public static string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FEV_FastCopy");

        public static string LogFolder { get { return Path.Combine(Folder, "logs"); } }
        public static string SessionFolder { get { return Path.Combine(Folder, "sessions"); } }
        private static string SettingsFile { get { return Path.Combine(Folder, "settings.xml"); } }
        private static string HistoryFile { get { return Path.Combine(LogFolder, "history.xml"); } }

        // 読めない・壊れている場合は既定値
        public static AppSettings LoadSettings()
        {
            AppSettings s = new AppSettings();
            XElement root = Load(SettingsFile);
            if (root == null) return s;

            s.OpenWhenDone = Flag(root, "openWhenDone", s.OpenWhenDone);
            // 旧設定「履歴を覚えない」は 0 件として引き継ぐ
            if (root.Attribute("recentCount") == null && !Flag(root, "rememberRecent", true)) s.RecentCount = 0;
            int count = (int)Number(root, "recentCount", s.RecentCount, 0, 15);
            if (Array.IndexOf(AppSettings.RecentChoices, count) >= 0) s.RecentCount = count;
            // 旧版の "threads" は既定値 8 でも書かれていたため引き継がず、自動から始める
            s.Robocopy.Threads = (int)Number(root, "copyThreads", s.Robocopy.Threads, 0, AppSettings.MaxThreads);
            s.Robocopy.Compress = Flag(root, "compress", s.Robocopy.Compress);
            s.Robocopy.Retries = (int)Number(root, "retries", s.Robocopy.Retries, 0, AppSettings.MaxRetries);
            s.Robocopy.WaitSeconds = (int)Number(root, "wait", s.Robocopy.WaitSeconds, 0, AppSettings.MaxWaitSeconds);
            foreach (XElement e in root.Elements("recent")) s.Recent.Add(e.Value);
            s.TrimRecent();
            return s;
        }

        public static void SaveSettings(AppSettings s)
        {
            s.TrimRecent();
            XElement root = new XElement("settings",
                new XAttribute("openWhenDone", s.OpenWhenDone),
                new XAttribute("recentCount", s.RecentCount),
                new XAttribute("copyThreads", s.Robocopy.Threads),
                new XAttribute("compress", s.Robocopy.Compress),
                new XAttribute("retries", s.Robocopy.Retries),
                new XAttribute("wait", s.Robocopy.WaitSeconds));
            foreach (string path in s.Recent) root.Add(new XElement("recent", path));
            Save(root, SettingsFile);
        }

        public static void AddRecent(AppSettings s, string path)
        {
            s.Recent.RemoveAll(delegate(string p) { return string.Equals(p, path, StringComparison.OrdinalIgnoreCase); });
            s.Recent.Insert(0, path);
            s.TrimRecent();
        }

        // 新しい順
        public static List<LogEntry> LoadHistory()
        {
            List<LogEntry> list = new List<LogEntry>();
            XElement root = Load(HistoryFile);
            if (root == null) return list;
            foreach (XElement e in root.Elements("run"))
            {
                LogEntry entry = new LogEntry
                {
                    Id = (string)e.Attribute("id"),
                    Time = (string)e.Attribute("time"),
                    Status = (string)e.Attribute("status"),
                    Dest = (string)e.Attribute("dest"),
                    Files = (int)Number(e, "files", 0, 0, int.MaxValue),
                    Skipped = (int)Number(e, "skipped", 0, 0, int.MaxValue),
                    Failed = (int)Number(e, "failed", 0, 0, int.MaxValue),
                    Total = (int)Number(e, "total", 0, 0, int.MaxValue),
                    Seconds = Number(e, "seconds", -1, -1, long.MaxValue),
                    Bytes = (long)Number(e, "bytes", -1, -1, long.MaxValue),
                    DoneBytes = (long)Number(e, "doneBytes", -1, -1, long.MaxValue),
                    Lost = Flag(e, "lost", false)
                };
                foreach (XElement s in e.Elements("source")) entry.Sources.Add(s.Value);
                foreach (XElement m in e.Elements("message")) entry.Messages.Add(m.Value);
                list.Add(entry);
            }
            return list;
        }

        // 同じ id の行は置き換えて先頭へ移す
        public static void SaveEntry(LogEntry entry)
        {
            List<LogEntry> history = LoadHistory();
            history.RemoveAll(delegate(LogEntry h) { return h.Id != null && h.Id == entry.Id; });
            history.Insert(0, entry);
            while (history.Count > MaxHistory)
            {
                Session.Delete(history[history.Count - 1].Id);
                history.RemoveAt(history.Count - 1);
            }
            SaveHistory(history);
        }

        // 同じ id の行を、位置を変えずに置き換える
        public static void UpdateEntry(LogEntry entry)
        {
            List<LogEntry> history = LoadHistory();
            int i = history.FindIndex(delegate(LogEntry h) { return h.Id != null && h.Id == entry.Id; });
            if (i < 0) return;
            history[i] = entry;
            SaveHistory(history);
        }

        private static void SaveHistory(List<LogEntry> history)
        {
            XElement root = new XElement("history");
            foreach (LogEntry h in history)
            {
                XElement run = new XElement("run",
                    new XAttribute("time", h.Time ?? ""), new XAttribute("status", h.Status ?? ""),
                    new XAttribute("dest", h.Dest ?? ""), new XAttribute("files", h.Files),
                    new XAttribute("skipped", h.Skipped), new XAttribute("failed", h.Failed),
                    new XAttribute("total", h.Total), new XAttribute("seconds", h.Seconds),
                    new XAttribute("bytes", h.Bytes), new XAttribute("doneBytes", h.DoneBytes));
                if (h.Id != null) run.Add(new XAttribute("id", h.Id));
                if (h.Lost) run.Add(new XAttribute("lost", true));
                foreach (string source in h.Sources) run.Add(new XElement("source", source));
                for (int i = 0; i < h.Messages.Count && i < MaxMessages; i++) run.Add(new XElement("message", h.Messages[i]));
                root.Add(run);
            }
            Save(root, HistoryFile);
        }

        // 詳細を追記する月別テキスト
        public static void AppendText(LogEntry entry)
        {
            Directory.CreateDirectory(LogFolder);
            StringBuilder text = new StringBuilder();
            text.AppendLine("[" + entry.Time + "] " + entry.Status + " | copy " + entry.Files + ", bỏ qua " +
                            entry.Skipped + ", lỗi " + entry.Failed);
            foreach (string source in entry.Sources) text.AppendLine("  Nguồn: " + source);
            text.AppendLine("  Đích : " + entry.Dest);
            foreach (string message in entry.Messages) text.AppendLine("  ! " + message.Replace("\n", " "));
            string month = DateTime.Now.ToString("yyyyMM", CultureInfo.InvariantCulture);
            File.AppendAllText(Path.Combine(LogFolder, "FEV_FastCopy_" + month + ".txt"), text.ToString(), Encoding.UTF8);
        }

        // 12か月より古い月別テキストを削除
        public static void PurgeOldLogs()
        {
            if (!Directory.Exists(LogFolder)) return;
            DateTime limit = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1).AddMonths(-KeepMonths);
            foreach (string file in Directory.GetFiles(LogFolder, "FEV_FastCopy_??????.txt"))
            {
                DateTime month;
                string name = Path.GetFileNameWithoutExtension(file);
                if (!DateTime.TryParseExact(name.Substring(name.Length - 6), "yyyyMM", CultureInfo.InvariantCulture,
                                            DateTimeStyles.None, out month) || month >= limit) continue;
                try { File.Delete(file); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        // 書き込み中に電源が落ちても壊れないように、一時ファイルから置き換える
        internal static void Save(XElement root, string file)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp = file + ".tmp";
            root.Save(temp);
            if (File.Exists(file)) File.Replace(temp, file, null);
            else File.Move(temp, file);
        }

        internal static XElement Load(string file)
        {
            try { return File.Exists(file) ? XElement.Load(file) : null; }
            catch (XmlException) { return null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        internal static bool Flag(XElement e, string name, bool fallback)
        {
            bool value;
            return bool.TryParse((string)e.Attribute(name), out value) ? value : fallback;
        }

        internal static double Number(XElement e, string name, double fallback, double min, double max)
        {
            double value;
            if (!double.TryParse((string)e.Attribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                return fallback;
            return Math.Max(min, Math.Min(max, value));
        }
    }
}
