using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml.Linq;

namespace FevFastCopy
{
    // 未完了のコピーを残しておき、あとで続きをコピーできるようにする
    //   {id}.xml  : コピー指示と対象ファイル一覧 (実行前に書く)
    //   {id}.done : 完了を確認したファイルの番号を追記 (実行中は他から書けない = 実行中の印)
    public sealed class Session : IDisposable
    {
        private readonly CopyJob job;
        private readonly Dictionary<PlannedFile, int> index = new Dictionary<PlannedFile, int>();
        private StreamWriter done;

        private static string XmlFile(string id) { return Path.Combine(Storage.SessionFolder, id + ".xml"); }
        private static string DoneFile(string id) { return Path.Combine(Storage.SessionFolder, id + ".done"); }

        public static bool Exists(string id) { return id != null && File.Exists(XmlFile(id)); }

        // 別のウィンドウで実行中か
        public static bool IsRunning(string id)
        {
            if (id == null || !File.Exists(DoneFile(id))) return false;
            try { using (File.Open(DoneFile(id), FileMode.Open, FileAccess.Write, FileShare.Read)) return false; }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private Session(CopyJob job)
        {
            this.job = job;
            for (int i = 0; i < job.Planned.Count; i++) index[job.Planned[i]] = i;
        }

        // 実行開始。他で実行中なら IOException
        public static Session Start(CopyJob job)
        {
            Directory.CreateDirectory(Storage.SessionFolder);
            Session session = new Session(job);
            FileStream stream = new FileStream(DoneFile(job.Id), FileMode.Create, FileAccess.Write, FileShare.Read);
            try
            {
                session.done = new StreamWriter(stream, Encoding.ASCII);
                session.done.AutoFlush = true;
                HashSet<PlannedFile> remaining = new HashSet<PlannedFile>(job.Remaining);
                StringBuilder finished = new StringBuilder();
                for (int i = 0; i < job.Planned.Count; i++)
                    if (!remaining.Contains(job.Planned[i])) finished.AppendLine(i.ToString());
                session.done.Write(finished.ToString());
                session.Write(false, false);
                return session;
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        public void Done(PlannedFile f)
        {
            int i;
            if (done == null || !index.TryGetValue(f, out i)) return;
            try { done.WriteLine(i); }
            catch (IOException) { }
        }

        // 実行終了。残りがなければ削除、あれば「正常に止まった」状態で保存
        public void Finish()
        {
            if (job.Remaining.Count == 0)
            {
                Dispose();
                Delete(job.Id);
                return;
            }
            // 途中の記録ではなく、確定した結果で書き直す。
            // 切断したまま終わった場合 (Clean = false) は、コピー先に途中のファイルが残っている可能性がある
            Dispose();
            HashSet<PlannedFile> remaining = new HashSet<PlannedFile>(job.Remaining);
            StringBuilder finished = new StringBuilder();
            for (int i = 0; i < job.Planned.Count; i++)
                if (!remaining.Contains(job.Planned[i])) finished.AppendLine(i.ToString());
            File.WriteAllText(DoneFile(job.Id), finished.ToString(), Encoding.ASCII);
            Write(job.Clean, !job.Clean);
        }

        public void Dispose()
        {
            if (done != null) done.Dispose();
            done = null;
        }

        private void Write(bool clean, bool lost)
        {
            XElement root = new XElement("session",
                new XAttribute("clean", clean), new XAttribute("lost", lost), new XAttribute("dest", job.Dest),
                new XAttribute("overwrite", job.Overwrite), new XAttribute("skipExisting", job.SkipExisting),
                new XAttribute("skipped", job.Skipped), new XAttribute("started", job.Started.Ticks),
                new XAttribute("untimed", job.UntimedBytes),
                new XAttribute("elapsed", job.Elapsed.ToString(CultureInfo.InvariantCulture)));
            foreach (SourceItem s in job.Items)
                root.Add(new XElement("source", new XAttribute("folder", s.IsFolder), s.FullPath));
            foreach (PlannedFile f in job.Planned)
            {
                root.Add(new XElement("file",
                    new XAttribute("s", f.Source), new XAttribute("d", f.Dest), new XAttribute("b", f.Bytes),
                    new XAttribute("t", f.TimeUtc.Ticks), new XAttribute("e", f.Exists),
                    new XAttribute("db", f.DestBytes), new XAttribute("dt", f.DestTimeUtc.Ticks),
                    new XAttribute("x", f.Dirty)));
            }
            Storage.Save(root, XmlFile(job.Id));
        }

        // 読み込めなければ null。コピー先を実際に確認するので時間がかかることがある
        public static CopyJob Load(string id)
        {
            XElement root = Storage.Load(XmlFile(id));
            if (root == null) return null;
            bool clean = Storage.Flag(root, "clean", false);
            bool lost = Storage.Flag(root, "lost", false);      // 時間は記録済み
            CopyJob job = new CopyJob
            {
                Id = id,
                Dest = (string)root.Attribute("dest"),
                Overwrite = Storage.Flag(root, "overwrite", false),
                SkipExisting = Storage.Flag(root, "skipExisting", false),
                Skipped = (int)Storage.Number(root, "skipped", 0, 0, int.MaxValue),
                Started = new DateTime((long)root.Attribute("started"), DateTimeKind.Utc),
                Elapsed = Storage.Number(root, "elapsed", 0, 0, double.MaxValue),
                UntimedBytes = (long)Storage.Number(root, "untimed", 0, 0, long.MaxValue),
                Clean = clean,
                Items = new List<SourceItem>(),
                Planned = new List<PlannedFile>(),
                Remaining = new List<PlannedFile>()
            };
            foreach (XElement e in root.Elements("source"))
                job.Items.Add(SourceItem.Restore(e.Value, Storage.Flag(e, "folder", false)));

            HashSet<int> finished = new HashSet<int>();
            if (File.Exists(DoneFile(id)))
            {
                foreach (string line in File.ReadAllLines(DoneFile(id)))
                {
                    int i;
                    if (int.TryParse(line, out i)) finished.Add(i);
                }
            }
            List<PlannedFile> recorded = new List<PlannedFile>();
            foreach (XElement e in root.Elements("file"))
            {
                PlannedFile f = new PlannedFile
                {
                    Source = (string)e.Attribute("s"),
                    Dest = (string)e.Attribute("d"),
                    Bytes = (long)e.Attribute("b"),
                    TimeUtc = new DateTime((long)e.Attribute("t"), DateTimeKind.Utc),
                    Exists = Storage.Flag(e, "e", false),
                    DestBytes = (long)e.Attribute("db"),
                    DestTimeUtc = new DateTime((long)e.Attribute("dt"), DateTimeKind.Utc),
                    Dirty = Storage.Flag(e, "x", false)
                };
                bool isDone = finished.Contains(job.Planned.Count);
                job.Planned.Add(f);
                if (isDone) recorded.Add(f);
            }

            // 正常に止めた場合の完了分はそのまま。異常終了の場合は実物を確認する
            HashSet<PlannedFile> done = new HashSet<PlannedFile>(clean ? recorded : Listing.FindCopied(recorded));
            foreach (PlannedFile f in job.Planned)
            {
                if (done.Contains(f))
                {
                    if (!clean && !lost) job.UntimedBytes += f.Bytes;
                    continue;
                }
                // 異常終了 (再起動・停電など) の場合、未確認のファイルは中身を信用せず上書きする
                if (!clean) f.Dirty = true;
                job.Remaining.Add(f);
            }
            return job;
        }

        // 完了を記録した件数
        public static int DoneCount(string id)
        {
            HashSet<string> lines = new HashSet<string>();
            try
            {
                if (id == null || !File.Exists(DoneFile(id))) return 0;
                using (FileStream stream = new FileStream(DoneFile(id), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader reader = new StreamReader(stream))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null) if (line.Length > 0) lines.Add(line);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return lines.Count;
        }

        public static void Delete(string id)
        {
            if (id == null) return;
            try
            {
                File.Delete(XmlFile(id));
                File.Delete(DoneFile(id));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
