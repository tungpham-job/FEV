using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FevFastCopy
{
    // 1回のコピー指示 (再開・再試行で引き継ぐ)
    public class CopyJob
    {
        public List<SourceItem> Items;
        public string Dest;
        public bool Overwrite, SkipExisting;
        public int Skipped;
        public double Elapsed;                 // コピーしていた時間の合計 (停止中は含めない)
        public List<PlannedFile> Planned;      // コピー対象すべて
        public List<PlannedFile> Remaining;    // 未完了
    }

    // コピーの実行、停止、再開、結果表示
    public partial class MainController
    {
        private CopyJob finished;       // 結果表示中の内容 (再試行、フォルダを開く)
        private Estimator estimator;

        private void StartCopy(List<SourceItem> items, string dest, CheckResult plan, bool overwrite, bool skipExisting)
        {
            CopyJob job = new CopyJob { Items = items, Dest = dest, Overwrite = overwrite, SkipExisting = skipExisting };
            job.Planned = skipExisting ? plan.Planned.FindAll(delegate(PlannedFile f) { return !f.Exists; }) : plan.Planned;
            job.Remaining = job.Planned;
            job.Skipped = plan.Planned.Count - job.Planned.Count;
            if (settings.RememberRecent)
            {
                Storage.AddRecent(settings, dest);
                SaveSettings();
                ShowRecent();
            }
            RunJob(job, false);
        }

        private void Resume()
        {
            CopyJob job = stopped;
            stopped = null;
            RunJob(job, true);
        }

        private async void RunJob(CopyJob job, bool resume)
        {
            RobocopyOptions options = settings.Robocopy;
            List<PlannedFile> files = job.Remaining;
            long totalBytes = Bytes(job.Planned);
            long doneBytes = totalBytes - Bytes(files);
            int doneFiles = job.Planned.Count - files.Count;

            finished = null;
            estimator = new Estimator(doneBytes, doneFiles);
            copying = new CancellationTokenSource();
            CancellationToken token = copying.Token;
            ShowProgress(job, doneFiles, doneBytes, totalBytes, resume);
            SetBusy(true);

            CopyResult result = null;
            Action<CopyProgress> report = delegate(CopyProgress p)
            {
                Window.Dispatcher.BeginInvoke(new Action(delegate { if (copying != null) Draw(job, p); }));
            };
            Stopwatch watch = Stopwatch.StartNew();
            try
            {
                result = await Task.Factory.StartNew(delegate
                {
                    List<string> commands;
                    if (resume)
                    {
                        RefreshSources(files);
                        commands = RobocopyRunner.BuildRetryArguments(job.Items, files, job.Dest,
                                                                      job.Overwrite, job.SkipExisting, options);
                    }
                    else
                    {
                        commands = RobocopyRunner.BuildArguments(job.Items, job.Dest,
                                                                 job.Overwrite, job.SkipExisting, options);
                    }
                    return RobocopyRunner.Run(files, commands, options.Retries, doneFiles, doneBytes, report, token);
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            }
            catch (Exception ex)
            {
                // 実行できなかった場合も結果欄にエラーとして表示する
                result = new CopyResult();
                result.Remaining.AddRange(files);
                result.Errors.Add("Không copy được: " + ex.Message);
            }
            finally
            {
                copying = null;
                job.Elapsed += watch.Elapsed.TotalSeconds;
                SetBusy(false);
            }

            job.Remaining = result.Remaining;

            bool interrupted = result.Stopped && result.Remaining.Count > 0;
            List<string> details = new List<string>(result.Errors);
            foreach (string path in result.Incomplete) details.Add("Không xóa được file copy dở: " + path);
            WriteLog(job, interrupted ? "Đã dừng" : result.Remaining.Count > 0 || details.Count > 0 ? "Có lỗi" : "Hoàn thành",
                     job.Planned.Count - result.Remaining.Count, interrupted ? 0 : result.Remaining.Count, details);
            if (closeAfterStop)
            {
                if (result.Incomplete.Count > 0) Info(IncompleteText(result.Incomplete));
                Window.Close();
                return;
            }
            ShowResult(job, result);
        }

        private static long Bytes(List<PlannedFile> files)
        {
            long sum = 0;
            foreach (PlannedFile f in files) sum += f.Bytes;
            return sum;
        }

        // 停止後にコピー元が更新されていた場合に備えて取り直す
        private static void RefreshSources(List<PlannedFile> files)
        {
            foreach (PlannedFile f in files)
            {
                FileInfo source = new FileInfo(f.Source);
                if (!source.Exists) continue;
                f.Bytes = source.Length;
                f.TimeUtc = source.LastWriteTimeUtc;
            }
        }

        private void ShowProgress(CopyJob job, int doneFiles, long doneBytes, long totalBytes, bool resume)
        {
            progressCard.Visibility = Visibility.Visible;
            dropArea.Height = 74;    // 小さい画面でも収まるように一覧を縮める
            SetState("Đang copy", "#2458E6", "#EAF0FF", "#1B46BD");
            Show("TxtCurrent", true);
            foreach (string name in new string[] { "Counts", "NoteBox", "ErrorBox", "ResultActions" }) Show(name, false);
            txtCurrent.Text = "";
            txtLeft.Text = "Đang ước tính…";
            if (!resume)
            {
                bar.Value = 0;
                txtPercent.Text = "0%";
            }
            Field(1, "Số file", doneFiles + " / " + job.Planned.Count);
            Field(2, "Dung lượng", SourceItem.FormatSize(doneBytes) + " / " + SourceItem.FormatSize(totalBytes));
            Field(3, "Tốc độ", "-");
            Field(4, "Đã chạy", Duration(Math.Floor(job.Elapsed)));
            Window.Dispatcher.BeginInvoke(new Action(delegate
            {
                double over = Window.Top + Window.ActualHeight - SystemParameters.WorkArea.Bottom;
                if (over > 0) Window.Top = Math.Max(SystemParameters.WorkArea.Top, Window.Top - over);
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        // 進捗欄を閉じ、再開情報も破棄する (コピー元・コピー先が変わったとき)
        private void HideProgress()
        {
            if (Busy) return;
            stopped = null;
            finished = null;
            progressCard.Visibility = Visibility.Collapsed;
            dropArea.Height = 190;
        }

        private void Draw(CopyJob job, CopyProgress p)
        {
            double ratio = Estimator.Ratio(p.DoneBytes, p.DoneFiles, p.TotalBytes, p.TotalFiles);
            estimator.Add(p.Seconds, p.DoneBytes, p.DoneFiles);
            bar.Value = ratio * 100;
            txtPercent.Text = Math.Floor(ratio * 100) + "%";
            Field(1, "Số file", p.DoneFiles + " / " + p.TotalFiles);
            Field(2, "Dung lượng", SourceItem.FormatSize(p.DoneBytes) + " / " + SourceItem.FormatSize(p.TotalBytes));
            double speed = estimator.BytesPerSecond;
            Field(3, "Tốc độ", speed > 0 ? SourceItem.FormatSize((long)speed) + "/s" : "-");
            Field(4, "Đã chạy", Duration(Math.Floor(job.Elapsed + p.Seconds)));
            double? left = estimator.SecondsLeft(p.TotalBytes, p.TotalFiles);
            txtLeft.Text = left == null ? "Đang ước tính…" : "Còn khoảng " + Duration(Math.Max(1, left.Value));
            txtCurrent.Text = p.Current.Length > 0 ? "Đang copy: " + p.Current : "";
        }

        private static string Duration(double seconds)
        {
            TimeSpan t = TimeSpan.FromSeconds(Math.Ceiling(seconds));
            return t.TotalMinutes < 1 ? t.Seconds + " giây"
                 : t.TotalHours < 1 ? t.Minutes + " phút " + t.Seconds + " giây"
                 : (int)t.TotalHours + " giờ " + t.Minutes + " phút";
        }

        private void Field(int index, string name, string value)
        {
            Find<TextBlock>("Key" + index).Text = name;
            Find<TextBlock>("Val" + index).Text = value;
        }

        private void Show(string name, bool visible)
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

        private static Brush Paint(string color)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        }

        // 確認して停止。停止を指示した場合は true
        private bool ConfirmStop()
        {
            CancellationTokenSource running = copying;
            if (running == null) return false;
            if (running.IsCancellationRequested) return true;
            bool stop = MessageBox.Show(Window,
                "Dừng copy?\n\nCác file đã xong được giữ lại. File đang copy dở ở đích sẽ bị xóa " +
                "(kể cả file cũ đang bị ghi đè dở).",
                AppTitle, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
            if (stop && copying == running)
            {
                running.Cancel();
                txtState.Text = "Đang dừng...";
            }
            return stop;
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
            Show("TxtCurrent", false);

            Field(1, "Tổng thời gian", Duration(job.Elapsed));
            Field(2, interrupted ? "Dừng lúc" : "Hoàn thành lúc", DateTime.Now.ToString("HH:mm:ss"));
            Field(3, "Tốc độ trung bình", doneBytes > 0 && job.Elapsed > 0
                  ? SourceItem.FormatSize((long)(doneBytes / job.Elapsed)) + "/s" : "-");
            Field(4, "Dung lượng", SourceItem.FormatSize(doneBytes) + " / " + SourceItem.FormatSize(totalBytes));

            Find<TextBlock>("TxtCopied").Text = "Đã copy " + copied;
            Find<TextBlock>("TxtSkipped").Text = "Bỏ qua " + job.Skipped;
            Find<TextBlock>("TxtFailed").Text = "Lỗi " + failed;
            Find<Border>("FailedChip").Background = failed > 0 ? Paint("#FDEEED") : Brushes.White;
            Show("Counts", true);

            string note = interrupted
                ? "Các file đã xong được giữ lại. Bấm \"Copy tiếp\" để copy " + result.Remaining.Count + " file còn lại."
                : total == 0 ? "Không có file nào cần copy." : null;
            Find<TextBlock>("TxtNote").Text = note ?? "";
            Show("NoteBox", note != null);

            List<string> messages = new List<string>(result.Errors);
            if (result.Incomplete.Count > 0) messages.Add(IncompleteText(result.Incomplete));
            TextBox errors = Find<TextBox>("TxtErrors");
            errors.Text = string.Join(Environment.NewLine, messages.ToArray());
            errors.ScrollToHome();
            Show("ErrorBox", messages.Count > 0);

            Show("ResultActions", !interrupted);
            Show("BtnRetry", failed > 0);
            if (interrupted) stopped = job;
            else finished = job;
            Refresh();

            if (settings.OpenWhenDone && !problem && !interrupted) OpenFolder(job.Dest);
        }

        private static void OpenFolder(string path)
        {
            System.Diagnostics.Process.Start("explorer.exe", "\"" + path + "\"");
        }

        // ログの保存に失敗してもコピー結果の表示は続ける
        private void WriteLog(CopyJob job, string status, int copied, int failed, List<string> messages)
        {
            if (!settings.SaveLog) return;
            LogEntry entry = new LogEntry
            {
                Time = DateTime.Now.ToString("yyyy/MM/dd HH:mm:ss"), Status = status, Dest = job.Dest,
                Files = copied, Skipped = job.Skipped, Failed = failed
            };
            List<string> sources = job.Items.ConvertAll(delegate(SourceItem s) { return s.FullPath; });
            try { Storage.AddLog(entry, sources, messages); }
            catch (IOException ex) { Info("Không lưu được log: " + ex.Message); }
            catch (UnauthorizedAccessException ex) { Info("Không lưu được log: " + ex.Message); }
        }

        private static string IncompleteText(List<string> files)
        {
            const int shown = 6;
            string text = "Không xóa được các file copy dở sau, đừng sử dụng chúng:\n" +
                          string.Join("\n", files.GetRange(0, Math.Min(shown, files.Count)).ToArray());
            if (files.Count > shown) text += "\n... và " + (files.Count - shown) + " file khác";
            return text;
        }
    }
}
