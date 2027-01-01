using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shell;

namespace FevFastCopy
{
    // 1回のコピー指示 (再開・再試行で引き継ぐ)
    public class CopyJob
    {
        public string Id = Guid.NewGuid().ToString("N");
        public List<SourceItem> Items;
        public string Dest;
        public bool Overwrite, SkipExisting;
        public int Skipped;
        public double Elapsed;                 // コピーしていた時間の合計 (停止中は含めない)
        public long UntimedBytes;              // 時間を測れなかった分 (異常終了した実行)
        public DateTime Started;               // 直近の実行の開始
        public bool Clean = true;              // 直近の実行が、コピー先を確認して終わったか
        public List<PlannedFile> Planned;      // コピー対象すべて
        public List<PlannedFile> Remaining;    // 未完了
    }

    // コピーの実行、停止、再開、結果表示
    public partial class MainController
    {
        private CopyJob finished;       // 結果表示中の内容 (再試行、フォルダを開く)
        private Estimator estimator;
        private CopyStage shownStage;

        private void StartCopy(List<SourceItem> items, string dest, CheckResult plan, bool overwrite, bool skipExisting)
        {
            CopyJob job = new CopyJob { Items = items, Dest = dest, Overwrite = overwrite, SkipExisting = skipExisting };
            job.Planned = skipExisting ? plan.Planned.FindAll(delegate(PlannedFile f) { return !f.Exists; }) : plan.Planned;
            job.Remaining = job.Planned;
            job.Skipped = plan.Planned.Count - job.Planned.Count;
            if (settings.RecentCount > 0)
            {
                Storage.AddRecent(settings, dest);
                SaveSettings();
            }
            RunJob(job, false);
        }

        // ログ画面から保存済みの続きをコピーする
        private async void ResumeSession(LogEntry entry)
        {
            if (Busy) return;
            if (Session.IsRunning(entry.Id)) { Info("Phiên này đang được copy ở cửa sổ khác."); return; }

            CopyJob job = null;
            bool reachable = false;
            string problem = null;
            checking = new CancellationTokenSource();
            CancellationToken token = checking.Token;
            SetBusy(true);
            txtHint.Text = "Đang đọc phiên copy...";
            try
            {
                await Task.Run(delegate
                {
                    job = Session.Load(entry.Id);
                    reachable = job != null && Directory.Exists(Path.GetPathRoot(job.Dest));
                });
            }
            catch (Exception ex) { problem = Fmt.Error(ex); }
            finally
            {
                checking = null;
                SetBusy(false);
            }
            if (token.IsCancellationRequested) return;
            if (job == null) { Info("Không đọc được phiên copy đã lưu." + (problem == null ? "" : "\n" + problem)); return; }
            if (!reachable) { Info("Không truy cập được thư mục đích: " + job.Dest + "\nPhiên vẫn được giữ lại."); return; }

            FillForm(job.Items.ConvertAll(delegate(SourceItem s) { return s.FullPath; }), job.Dest);
            RunJob(job, true);
        }

        private async void RunJob(CopyJob job, bool resume)
        {
            if (Session.IsRunning(job.Id)) { Info("Phiên này đang được copy ở cửa sổ khác."); return; }

            List<PlannedFile> files = job.Remaining;
            long totalBytes = Bytes(job.Planned);
            long doneBytes = totalBytes - Bytes(files);
            int doneFiles = job.Planned.Count - files.Count;

            banner.Visibility = Visibility.Collapsed;
            finished = null;
            stopped = null;
            estimator = new Estimator(doneBytes, doneFiles);
            copying = new CancellationTokenSource();
            CancellationToken token = copying.Token;
            job.Started = DateTime.UtcNow;
            // 途中で終了しても履歴に残るように、開始時点で記録する
            Record(job, LogEntry.Running, doneFiles, 0, -1, totalBytes, new List<string>(), false);
            ShowProgress(job, doneFiles, doneBytes, totalBytes);
            SetBusy(true);

            CopyResult result = null;
            Session session = null;
            string sessionProblem = null;
            Action<CopyProgress> report = delegate(CopyProgress p)
            {
                Window.Dispatcher.BeginInvoke(new Action(delegate { if (copying != null) Draw(job, p); }));
            };
            Stopwatch watch = Stopwatch.StartNew();
            try
            {
                result = await Task.Factory.StartNew(delegate
                {
                    Network.KeepAwake(true);   // このスレッドが終わるまで有効
                    try { session = Session.Start(job); }
                    catch (IOException ex) { sessionProblem = Fmt.Error(ex); }
                    catch (UnauthorizedAccessException ex) { sessionProblem = Fmt.Error(ex); }

                    CopyRequest request = new CopyRequest
                    {
                        Items = job.Items, Dest = job.Dest, Overwrite = job.Overwrite, SkipExisting = job.SkipExisting,
                        Resume = resume, Files = files, DoneFiles = doneFiles, DoneBytes = doneBytes,
                        Options = settings.Robocopy, Report = report, Token = token
                    };
                    if (session != null) request.Confirmed = session.Done;
                    try { return RobocopyRunner.Run(request); }
                    finally { Network.KeepAwake(false); }
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            }
            catch (Exception ex)
            {
                // 実行できなかった場合も結果欄にエラーとして表示する
                result = new CopyResult();
                result.Remaining.AddRange(files);
                result.Errors.Add("Không copy được: " + Fmt.Error(ex));
            }
            finally
            {
                copying = null;
                job.Elapsed += Math.Max(0, watch.Elapsed.TotalSeconds - (result == null ? 0 : result.WaitedSeconds));
                SetBusy(false);
            }

            job.Remaining = result.Remaining;
            job.Clean = !result.Lost;
            if (session != null)
            {
                try { session.Finish(); }
                catch (IOException ex) { sessionProblem = Fmt.Error(ex); session.Dispose(); }
                catch (UnauthorizedAccessException ex) { sessionProblem = Fmt.Error(ex); session.Dispose(); }
            }
            if (sessionProblem != null) result.Errors.Add("Không lưu được phiên copy: " + sessionProblem);

            bool interrupted = result.Stopped && result.Remaining.Count > 0;
            List<string> details = new List<string>(result.Errors);
            foreach (string path in result.Incomplete) details.Add("Không xóa được file copy dở: " + path);
            string status = interrupted ? LogEntry.Stopped
                          : result.Remaining.Count > 0 || details.Count > 0 ? LogEntry.Failure : LogEntry.Done;
            LogEntry entry = Record(job, status, job.Planned.Count - result.Remaining.Count,
                                    interrupted ? 0 : result.Remaining.Count,
                                    totalBytes - Bytes(result.Remaining), totalBytes, details, interrupted && result.TimedOut);
            try { Storage.AppendText(entry); }
            catch (IOException ex) { Info("Không lưu được log: " + Fmt.Error(ex)); }
            catch (UnauthorizedAccessException ex) { Info("Không lưu được log: " + Fmt.Error(ex)); }

            if (closeAfterStop)
            {
                if (result.Incomplete.Count > 0) Info(IncompleteText(result.Incomplete));
                Window.Close();
                return;
            }
            ShowResult(job, result);
        }

        // ログの保存に失敗してもコピーは続ける
        private LogEntry Record(CopyJob job, string status, int copied, int failed, long doneBytes, long totalBytes,
                                List<string> messages, bool lost)
        {
            LogEntry entry = new LogEntry
            {
                Id = job.Id, Time = DateTime.Now.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture),
                Status = status, Dest = job.Dest, Files = copied, Skipped = job.Skipped, Failed = failed,
                Total = job.Planned.Count, Bytes = totalBytes,
                Seconds = status == LogEntry.Running ? -1 : job.Elapsed,
                DoneBytes = doneBytes < 0 ? -1 : Math.Max(0, doneBytes - job.UntimedBytes),
                Sources = job.Items.ConvertAll(delegate(SourceItem s) { return s.FullPath; }),
                Messages = messages, Lost = lost
            };
            try { Storage.SaveEntry(entry); }
            catch (IOException ex) { if (status != LogEntry.Running) Info("Không lưu được log: " + Fmt.Error(ex)); }
            catch (UnauthorizedAccessException ex) { if (status != LogEntry.Running) Info("Không lưu được log: " + Fmt.Error(ex)); }
            return entry;
        }

        private static long Bytes(List<PlannedFile> files)
        {
            long sum = 0;
            foreach (PlannedFile f in files) sum += f.Bytes;
            return sum;
        }

        private void ShowProgress(CopyJob job, int doneFiles, long doneBytes, long totalBytes)
        {
            progressCard.Visibility = Visibility.Visible;
            dropArea.Height = 74;    // 小さい画面でも収まるように一覧を縮める
            SetState("Đang đánh giá mạng...", "#2458E6", "#EAF0FF", "#1B46BD");
            shownStage = CopyStage.Measuring;
            Display("InfoBox", true);
            Find<TextBlock>("TxtInfo").Text = "Đang chọn số luồng...";
            Display("TxtCurrent", true);
            foreach (string name in new string[] { "Counts", "NoteBox", "ErrorBox" }) Display(name, false);
            txtCurrent.Text = "";
            txtLeft.Text = "Đang ước tính…";
            double ratio = doneFiles > 0 ? Estimator.Ratio(doneBytes, doneFiles, totalBytes, job.Planned.Count) : 0;
            bar.Value = ratio * 100;
            txtPercent.Text = Math.Floor(ratio * 100) + "%";
            Taskbar(TaskbarItemProgressState.Normal, ratio);
            Field(1, "Số file", Fmt.Count(doneFiles) + " / " + Fmt.Count(job.Planned.Count));
            Field(2, "Dung lượng", Fmt.Size(doneBytes) + " / " + Fmt.Size(totalBytes));
            Field(3, "Tốc độ", "-");
            Field(4, "Đã chạy", Fmt.Duration(Math.Floor(job.Elapsed)));
            Window.Dispatcher.BeginInvoke(new Action(delegate
            {
                double over = Window.Top + Window.ActualHeight - SystemParameters.WorkArea.Bottom;
                if (over > 0) Window.Top = Math.Max(SystemParameters.WorkArea.Top, Window.Top - over);
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        // 進捗欄を閉じる (コピー元・コピー先が変わったとき)。保存済みの続きはログに残る
        private void HideProgress()
        {
            if (Busy) return;
            stopped = null;
            finished = null;
            progressCard.Visibility = Visibility.Collapsed;
            dropArea.Height = 190;
            Taskbar(TaskbarItemProgressState.None, 0);
        }

        private void Taskbar(TaskbarItemProgressState state, double value)
        {
            Window.TaskbarItemInfo.ProgressState = state;
            Window.TaskbarItemInfo.ProgressValue = value;
        }

        private void Draw(CopyJob job, CopyProgress p)
        {
            double ratio = Estimator.Ratio(p.DoneBytes, p.DoneFiles, p.TotalBytes, p.TotalFiles);
            if (p.Stage == CopyStage.Copying) estimator.Add(p.Seconds, p.DoneBytes, p.DoneFiles);
            // 停止の指示後は「Đang dừng...」のままにする
            if (p.Stage != shownStage && !copying.IsCancellationRequested)
            {
                shownStage = p.Stage;
                if (p.Stage == CopyStage.Waiting) SetState("Mất kết nối, đang chờ mạng...", "#E8A800", "#FDF3D6", "#7A5800");
                else SetState(p.Stage == CopyStage.Measuring ? "Đang đánh giá mạng..."
                              : p.Stage == CopyStage.Checking ? "Đang kiểm tra kết quả..." : "Đang copy",
                              "#2458E6", "#EAF0FF", "#1B46BD");
            }
            if (p.Threads > 0) Find<TextBlock>("TxtInfo").Text = InfoText(p);
            bar.Value = ratio * 100;
            txtPercent.Text = Math.Floor(ratio * 100) + "%";
            Taskbar(p.Stage == CopyStage.Waiting ? TaskbarItemProgressState.Paused : TaskbarItemProgressState.Normal, ratio);
            Field(1, "Số file", Fmt.Count(p.DoneFiles) + " / " + Fmt.Count(p.TotalFiles));
            Field(2, "Dung lượng", Fmt.Size(p.DoneBytes) + " / " + Fmt.Size(p.TotalBytes));
            Field(3, "Tốc độ", Fmt.Speed(estimator.BytesPerSecond));
            Field(4, "Đã chạy", Fmt.Duration(Math.Floor(job.Elapsed + p.Seconds)));
            double? left = estimator.SecondsLeft(p.TotalBytes, p.TotalFiles);
            txtLeft.Text = left == null ? "Đang ước tính…" : "Còn khoảng " + Fmt.Duration(Math.Max(1, left.Value));
            if (p.Stage != CopyStage.Copying) txtLeft.Text = "";
            txtCurrent.Text = p.Stage == CopyStage.Waiting
                ? "Tự copy tiếp khi có mạng lại. Đã chờ " + Fmt.Duration(p.Waited) + " / " + WaitLimit() + "."
                : p.Current.Length > 0 ? "Đang copy: " + p.Current : "";
        }

        private static string WaitLimit()
        {
            int seconds = RobocopyRunner.WaitLimitSeconds;
            return seconds % 60 == 0 ? seconds / 60 + " phút" : seconds + " giây";
        }

        private static string InfoText(CopyProgress p)
        {
            string text = p.Threads + " luồng";
            if (p.Latency >= 0)
                text = "Độ trễ " + (p.Latency < 1 ? "dưới 1" : Fmt.Count((long)Math.Round(p.Latency))) + " ms · " + text + " (tự động)";
            return text + (p.Compress ? " · nén: bật" : "");
        }

        private void Field(int index, string name, string value)
        {
            Find<TextBlock>("Key" + index).Text = name;
            Find<TextBlock>("Val" + index).Text = value;
        }

        private void Display(string name, bool visible)
        {
            Find<FrameworkElement>(name).Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        // 状態名とバー・ラベルの色
        private void SetState(string text, string color, string soft, string ink)
        {
            txtState.Text = text;
            bar.Foreground = Paint(color);
            Find<Border>("Badge").Background = Paint(soft);
            txtState.Foreground = Paint(ink);
        }

        internal static Brush Paint(string color)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        }

        // 確認して停止
        private void ConfirmStop()
        {
            CancellationTokenSource running = copying;
            if (running == null || running.IsCancellationRequested) return;
            int choice = AppDialog.Ask(Window, "Dừng copy?",
                "Các file đã xong được giữ lại. File đang copy dở ở đích sẽ bị xóa, kể cả file cũ đang bị ghi đè dở.",
                0, "Dừng copy", "Copy tiếp");
            if (choice == 0 && copying == running) Stop();
        }

        private void Stop()
        {
            copying.Cancel();
            txtState.Text = "Đang dừng...";
            Refresh();
        }

        private void ShowResult(CopyJob job, CopyResult result)
        {
            int total = job.Planned.Count;
            int copied = total - result.Remaining.Count;
            long totalBytes = Bytes(job.Planned);
            long doneBytes = totalBytes - Bytes(result.Remaining);
            bool interrupted = result.Stopped && result.Remaining.Count > 0;
            int failed = interrupted ? 0 : result.Remaining.Count;
            bool problem = failed > 0 || result.Errors.Count > 0 || result.Incomplete.Count > 0;

            if (interrupted) SetState("Đã dừng", "#E8A800", "#FDF3D6", "#7A5800");
            else if (problem) SetState("Hoàn thành, có lỗi", "#D93025", "#FDECEB", "#A8221A");
            else SetState("Hoàn thành", "#1E9E55", "#E6F6EC", "#136B39");

            double ratio = Estimator.Ratio(doneBytes, copied, totalBytes, total);
            double percent = Math.Floor(ratio * 100);
            if (copied < total) percent = Math.Min(99, percent);   // 残りがある間は 100% にしない
            bar.Value = percent;
            txtPercent.Text = percent + "%";
            txtLeft.Text = "";
            Display("TxtCurrent", false);
            Taskbar(interrupted ? TaskbarItemProgressState.Paused
                    : problem ? TaskbarItemProgressState.Error : TaskbarItemProgressState.None, percent / 100);

            Field(1, "Tổng thời gian", Fmt.Duration(job.Elapsed));
            Field(2, interrupted ? "Dừng lúc" : "Hoàn thành lúc", DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
            Field(3, "Tốc độ trung bình", job.Elapsed > 0 ? Fmt.Speed((doneBytes - job.UntimedBytes) / job.Elapsed) : "-");
            Field(4, "Dung lượng", Fmt.Size(doneBytes) + " / " + Fmt.Size(totalBytes));

            Find<Run>("TxtCopied").Text = Fmt.Count(copied);
            Find<Run>("TxtSkipped").Text = Fmt.Count(job.Skipped);
            Run failedText = Find<Run>("TxtFailed");
            failedText.Text = Fmt.Count(failed);
            failedText.Foreground = Paint(failed > 0 ? "#A8221A" : "#1A1F2B");
            Display("Counts", true);
            Display("BtnOpenDest", !interrupted);

            Display("InfoBox", false);
            string note = interrupted && result.TimedOut
                ? "Mất kết nối quá " + WaitLimit() + ", phiên đã được lưu. Khi có mạng, bấm \"Copy tiếp\" để copy " + Fmt.Count(result.Remaining.Count) + " file còn lại."
                : interrupted
                ? "Các file đã xong được giữ lại. Bấm \"Copy tiếp\" để copy " + Fmt.Count(result.Remaining.Count) + " file còn lại."
                : total == 0 ? "Không có file nào cần copy." : null;
            Find<TextBlock>("TxtNote").Text = note ?? "";
            Display("NoteBox", note != null);

            List<string> messages = new List<string>(result.Errors);
            if (result.Incomplete.Count > 0) messages.Add(IncompleteText(result.Incomplete));
            ErrorText.Fill(Find<TextBlock>("TxtErrors"), messages,
                           job.Items.ConvertAll(delegate(SourceItem s) { return s.FullPath; }));
            Find<ScrollViewer>("ErrorScroll").ScrollToHome();
            Display("ErrorBox", messages.Count > 0);

            if (interrupted) stopped = job;
            else finished = job;
            Refresh();

            if (settings.OpenWhenDone && !problem && !interrupted) OpenFolder(job.Dest);
        }

        private void OpenFolder(string path)
        {
            if (!Directory.Exists(path)) { Info("Không tìm thấy thư mục: " + path); return; }
            Process.Start("explorer.exe", "\"" + path + "\"");
        }

        private static string IncompleteText(List<string> files)
        {
            const int shown = 6;
            string text = "Không xóa được các file copy dở sau, đừng sử dụng chúng:\n" +
                          string.Join("\n", files.GetRange(0, Math.Min(shown, files.Count)).ToArray());
            if (files.Count > shown) text += "\n... và " + Fmt.Count(files.Count - shown) + " file khác";
            return text;
        }
    }

    // エラー一覧の表示: コピー元からの相対パスを太字にして、次の行に理由
    public static class ErrorText
    {
        private const int Shown = 100;

        public static void Fill(TextBlock block, IList<string> messages, IList<string> sources)
        {
            block.Inlines.Clear();
            for (int i = 0; i < messages.Count && i < Shown; i++)
            {
                if (i > 0) block.Inlines.Add(new LineBreak());
                string message = messages[i];
                int split = message.IndexOf(": ", StringComparison.Ordinal);
                string path = split > 0 ? message.Substring(0, split) : "";
                if (path.IndexOf('\\') < 0) { block.Inlines.Add(new Run(message)); continue; }
                foreach (string source in sources)
                {
                    int slash = source.LastIndexOf('\\');
                    string parent = slash > 0 ? source.Substring(0, slash + 1) : "";
                    if (parent.Length == 0 || !path.StartsWith(source, StringComparison.OrdinalIgnoreCase)) continue;
                    path = path.Substring(parent.Length);
                    break;
                }
                block.Inlines.Add(new Bold(new Run(path)));
                block.Inlines.Add(new LineBreak());
                block.Inlines.Add(new Run(message.Substring(split + 2)));
            }
            if (messages.Count > Shown)
            {
                block.Inlines.Add(new LineBreak());
                block.Inlines.Add(new Run("... và " + Fmt.Count(messages.Count - Shown) + " lỗi khác (xem file log)"));
            }
        }
    }
}
