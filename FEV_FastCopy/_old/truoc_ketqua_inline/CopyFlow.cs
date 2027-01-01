using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace FevFastCopy
{
    // 1回のコピー指示 (再開・再試行で引き継ぐ)
    public class CopyJob
    {
        public List<SourceItem> Items;
        public string Dest;
        public bool Overwrite, SkipExisting;
        public int Skipped;
        public List<PlannedFile> Planned;      // コピー対象すべて
        public List<PlannedFile> Remaining;    // 未完了
    }

    // コピーの実行、停止、再開、結果表示
    public partial class MainController
    {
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

            copying = new CancellationTokenSource();
            CancellationToken token = copying.Token;
            ShowProgress(job.Planned.Count, resume);
            SetBusy(true);

            CopyResult result = null;
            string failure = null;
            CopyProgress last = null;
            Action<CopyProgress> report = delegate(CopyProgress p)
            {
                last = p;
                Window.Dispatcher.BeginInvoke(new Action(delegate { if (copying != null) Draw(p); }));
            };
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
                    long doneBytes = 0;
                    foreach (PlannedFile f in job.Planned) doneBytes += f.Bytes;
                    foreach (PlannedFile f in files) doneBytes -= f.Bytes;
                    return RobocopyRunner.Run(files, commands, options.Retries, job.Planned.Count - files.Count,
                                              doneBytes, report, token);
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            }
            catch (Exception ex) { failure = ex.Message; }
            finally
            {
                copying = null;
                SetBusy(false);
            }

            if (failure != null)
            {
                WriteLog(job, "Có lỗi", job.Planned.Count - job.Remaining.Count, job.Remaining.Count,
                         new List<string> { failure });
                if (closeAfterStop) { Window.Close(); return; }
                txtState.Text = "Lỗi";
                Info("Không copy được: " + failure);
                return;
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
            ShowResult(job, result, last);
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

        private void ShowProgress(int files, bool resume)
        {
            progressCard.Visibility = Visibility.Visible;
            dropArea.Height = 120;   // 小さい画面でも収まるように一覧を縮める
            txtState.Text = "Đang copy";
            txtCurrent.Text = "";
            txtSpeed.Text = txtLeft.Text = "-";
            if (!resume)
            {
                bar.Value = 0;
                txtPercent.Text = "0%";
                txtFiles.Text = "0 / " + files;
                txtBytes.Text = "-";
            }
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
            progressCard.Visibility = Visibility.Collapsed;
            dropArea.Height = 190;
        }

        private void Draw(CopyProgress p)
        {
            double ratio = p.TotalBytes > 0 ? (double)p.DoneBytes / p.TotalBytes
                         : p.TotalFiles > 0 ? (double)p.DoneFiles / p.TotalFiles : 0;
            bar.Value = ratio * 100;
            txtPercent.Text = Math.Floor(ratio * 100) + "%";
            txtFiles.Text = p.DoneFiles + " / " + p.TotalFiles;
            txtBytes.Text = SourceItem.FormatSize(p.DoneBytes) + " / " + SourceItem.FormatSize(p.TotalBytes);
            double speed = p.Seconds > 0 ? (p.DoneBytes - p.BaseBytes) / p.Seconds : 0;
            txtSpeed.Text = speed > 0 ? SourceItem.FormatSize((long)speed) + "/s" : "-";
            txtLeft.Text = speed > 0 ? Duration((p.TotalBytes - p.DoneBytes) / speed) : "-";
            txtCurrent.Text = p.Current.Length > 0 ? "Đang copy: " + p.Current : "";
        }

        private static string Duration(double seconds)
        {
            TimeSpan t = TimeSpan.FromSeconds(Math.Ceiling(seconds));
            return t.TotalMinutes < 1 ? t.Seconds + " giây"
                 : t.TotalHours < 1 ? t.Minutes + " phút " + t.Seconds + " giây"
                 : (int)t.TotalHours + " giờ " + t.Minutes + " phút";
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

        private void ShowResult(CopyJob job, CopyResult result, CopyProgress last)
        {
            int total = job.Planned.Count;
            int copied = total - result.Remaining.Count;
            txtCurrent.Text = "";
            txtSpeed.Text = txtLeft.Text = "-";
            txtFiles.Text = copied + " / " + total;

            if (result.Stopped && result.Remaining.Count > 0)
            {
                stopped = job;
                txtState.Text = "Đã dừng";
                Refresh();
                string text = "Đã dừng. Đã copy " + copied + " / " + total + " file.\n\nBấm \"Copy tiếp\" để copy phần còn lại.";
                if (result.Incomplete.Count > 0) text += "\n\n" + IncompleteText(result.Incomplete);
                Info(text);
                return;
            }

            int failed = result.Remaining.Count;
            if (failed == 0)
            {
                bar.Value = 100;
                txtPercent.Text = "100%";
                if (last != null)
                    txtBytes.Text = SourceItem.FormatSize(last.TotalBytes) + " / " + SourceItem.FormatSize(last.TotalBytes);
            }
            bool problem = failed > 0 || result.Errors.Count > 0;
            txtState.Text = problem ? "Hoàn thành, có lỗi" : "Hoàn thành";

            List<string> messages = new List<string>(result.Errors);
            if (result.Incomplete.Count > 0) messages.Add(IncompleteText(result.Incomplete));
            if (settings.OpenWhenDone && !problem) OpenFolder(job.Dest);
            ResultDialog dialog = new ResultDialog(Window, copied, job.Skipped, failed, messages);
            dialog.Window.ShowDialog();
            if (dialog.Choice == ResultChoice.OpenFolder)
                OpenFolder(job.Dest);
            else if (dialog.Choice == ResultChoice.Retry)
                RunJob(job, true);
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
