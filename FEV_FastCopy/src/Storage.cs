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
        public const int MinThreads = 1, MaxThreads = 16, MaxRetries = 5, MaxWaitSeconds = 10;

        public bool OpenWhenDone = false;
        public bool RememberRecent = true;
        public bool SaveLog = true;
        public RobocopyOptions Robocopy = new RobocopyOptions();
        public List<string> Recent = new List<string>();
    }

    public class LogEntry
    {
        public string Time { get; set; }
        public string Status { get; set; }
        public string Dest { get; set; }
        public int Files { get; set; }
        public int Skipped { get; set; }
        public int Failed { get; set; }
    }

    // 設定と履歴の保存先: %LOCALAPPDATA%\FEV_FastCopy
    // (XmlSerializer は実行時に一時 DLL を作るため使わない)
    public static class Storage
    {
        private const int MaxRecent = 8;
        private const int MaxHistory = 50;

        public static string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FEV_FastCopy");

        public static string LogFolder { get { return Path.Combine(Folder, "logs"); } }
        private static string SettingsFile { get { return Path.Combine(Folder, "settings.xml"); } }
        private static string HistoryFile { get { return Path.Combine(LogFolder, "history.xml"); } }

        // 読めない・壊れている場合は既定値
        public static AppSettings LoadSettings()
        {
            AppSettings s = new AppSettings();
            XElement root = Load(SettingsFile);
            if (root == null) return s;

            s.OpenWhenDone = Flag(root, "openWhenDone", s.OpenWhenDone);
            s.RememberRecent = Flag(root, "rememberRecent", s.RememberRecent);
            s.SaveLog = Flag(root, "saveLog", s.SaveLog);
            s.Robocopy.Threads = Number(root, "threads", s.Robocopy.Threads, AppSettings.MinThreads, AppSettings.MaxThreads);
            s.Robocopy.Retries = Number(root, "retries", s.Robocopy.Retries, 0, AppSettings.MaxRetries);
            s.Robocopy.WaitSeconds = Number(root, "wait", s.Robocopy.WaitSeconds, 0, AppSettings.MaxWaitSeconds);
            foreach (XElement e in root.Elements("recent")) s.Recent.Add(e.Value);
            return s;
        }

        public static void SaveSettings(AppSettings s)
        {
            XElement root = new XElement("settings",
                new XAttribute("openWhenDone", s.OpenWhenDone),
                new XAttribute("rememberRecent", s.RememberRecent),
                new XAttribute("saveLog", s.SaveLog),
                new XAttribute("threads", s.Robocopy.Threads),
                new XAttribute("retries", s.Robocopy.Retries),
                new XAttribute("wait", s.Robocopy.WaitSeconds));
            foreach (string path in s.Recent) root.Add(new XElement("recent", path));
            Directory.CreateDirectory(Folder);
            root.Save(SettingsFile);
        }

        public static void AddRecent(AppSettings s, string path)
        {
            s.Recent.RemoveAll(delegate(string p) { return string.Equals(p, path, StringComparison.OrdinalIgnoreCase); });
            s.Recent.Insert(0, path);
            if (s.Recent.Count > MaxRecent) s.Recent.RemoveRange(MaxRecent, s.Recent.Count - MaxRecent);
        }

        // 新しい順
        public static List<LogEntry> LoadHistory()
        {
            List<LogEntry> list = new List<LogEntry>();
            XElement root = Load(HistoryFile);
            if (root == null) return list;
            foreach (XElement e in root.Elements("run"))
            {
                list.Add(new LogEntry
                {
                    Time = (string)e.Attribute("time"),
                    Status = (string)e.Attribute("status"),
                    Dest = (string)e.Attribute("dest"),
                    Files = Number(e, "files", 0, 0, int.MaxValue),
                    Skipped = Number(e, "skipped", 0, 0, int.MaxValue),
                    Failed = Number(e, "failed", 0, 0, int.MaxValue)
                });
            }
            return list;
        }

        // 一覧用の履歴と、詳細を追記する月別テキストの両方に残す
        public static void AddLog(LogEntry entry, IEnumerable<string> sources, IEnumerable<string> messages)
        {
            Directory.CreateDirectory(LogFolder);

            StringBuilder text = new StringBuilder();
            text.AppendLine("[" + entry.Time + "] " + entry.Status + " | copy " + entry.Files + ", bỏ qua " +
                            entry.Skipped + ", lỗi " + entry.Failed);
            foreach (string source in sources) text.AppendLine("  Nguồn: " + source);
            text.AppendLine("  Đích : " + entry.Dest);
            foreach (string message in messages) text.AppendLine("  ! " + message);
            string month = DateTime.Now.ToString("yyyyMM", CultureInfo.InvariantCulture);
            File.AppendAllText(Path.Combine(LogFolder, "FEV_FastCopy_" + month + ".txt"), text.ToString(), Encoding.UTF8);

            List<LogEntry> history = LoadHistory();
            history.Insert(0, entry);
            if (history.Count > MaxHistory) history.RemoveRange(MaxHistory, history.Count - MaxHistory);
            XElement root = new XElement("history");
            foreach (LogEntry h in history)
            {
                root.Add(new XElement("run",
                    new XAttribute("time", h.Time ?? ""), new XAttribute("status", h.Status ?? ""),
                    new XAttribute("dest", h.Dest ?? ""), new XAttribute("files", h.Files),
                    new XAttribute("skipped", h.Skipped), new XAttribute("failed", h.Failed)));
            }
            root.Save(HistoryFile);
        }

        private static XElement Load(string file)
        {
            try { return File.Exists(file) ? XElement.Load(file) : null; }
            catch (XmlException) { return null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        private static bool Flag(XElement e, string name, bool fallback)
        {
            bool value;
            return bool.TryParse((string)e.Attribute(name), out value) ? value : fallback;
        }

        private static int Number(XElement e, string name, int fallback, int min, int max)
        {
            int value;
            if (!int.TryParse((string)e.Attribute(name), out value)) return fallback;
            return Math.Max(min, Math.Min(max, value));
        }
    }
}
