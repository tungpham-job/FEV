using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;

namespace FevFastCopy
{
    public enum LogAction { None, Resume, Again }

    // 履歴1行の表示内容
    public class LogRow
    {
        public LogEntry Entry { get; set; }
        public string Time { get; set; }
        public string Status { get; set; }
        public string Color { get; set; }
        public string Dest { get; set; }
        public string Files { get; set; }
        public string Skipped { get; set; }
        public string Failed { get; set; }
        public string Duration { get; set; }
        public string Speed { get; set; }

        public static LogRow From(LogEntry e)
        {
            string status = e.Status;
            int files = e.Files;
            // 「コピー中」のまま実行者がいない = 途中で終了した
            if (status == LogEntry.Running && !Session.IsRunning(e.Id))
            {
                status = LogEntry.Unfinished;
                files = Math.Max(files, Session.DoneCount(e.Id));
            }
            bool running = status == LogEntry.Running;
            bool unknown = running || status == LogEntry.Unfinished;
            e.Files = files;
            return new LogRow
            {
                Entry = e, Time = e.Time, Status = status, Dest = e.Dest,
                Color = status == LogEntry.Done ? "#136B39" : status == LogEntry.Failure ? "#A8221A"
                      : status == LogEntry.Stopped ? "#7A5800" : status == LogEntry.Dropped ? "#5D6678" : "#1B46BD",
                Files = running ? "-" : Fmt.Count(files),
                Skipped = Fmt.Count(e.Skipped),
                Failed = unknown ? "-" : Fmt.Count(e.Failed),
                Duration = e.Seconds < 0 || unknown ? "-" : Fmt.Duration(e.Seconds),
                Speed = e.Seconds > 0 && e.DoneBytes >= 0 && !unknown ? Fmt.Speed(e.DoneBytes / e.Seconds) : "-"
            };
        }
    }

    // コピー履歴ダイアログ
    public class LogDialog
    {
        public Window Window { get; private set; }
        public LogAction Action { get; private set; }
        public LogEntry Entry { get; private set; }

        private readonly bool busy;
        private readonly ListView list;
        private readonly StackPanel buttons;

        public LogDialog(Window owner, bool busy)
        {
            this.busy = busy;
            using (Stream xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("LogDialog.xaml"))
            {
                Window = (Window)XamlReader.Load(xaml);
            }
            Window.Owner = owner;
            Window.Title = "Lịch sử copy - FEV_FastCopy";
            Window.Resources.MergedDictionaries.Add(owner.Resources);

            list = Find<ListView>("List");
            buttons = Find<StackPanel>("Actions");
            list.SelectionChanged += delegate { ShowDetail(); };
            Find<Button>("BtnOpenDest").Click += delegate { OpenDest(); };
            Find<Button>("BtnClose").Click += delegate { Window.Close(); };
            Reload(0);
        }

        private T Find<T>(string name) where T : class
        {
            T element = Window.FindName(name) as T;
            if (element == null) throw new InvalidOperationException("XAML element not found: " + name);
            return element;
        }

        private void Reload(int select)
        {
            List<LogRow> rows = Storage.LoadHistory().ConvertAll(LogRow.From);
            list.ItemsSource = rows;
            Find<TextBlock>("TxtEmpty").Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (select < rows.Count) list.SelectedIndex = select;
            ShowDetail();
        }

        private void ShowDetail()
        {
            LogRow row = list.SelectedItem as LogRow;
            Find<Border>("Detail").Visibility = row == null ? Visibility.Collapsed : Visibility.Visible;
            if (row == null) return;
            LogEntry e = row.Entry;

            Find<TextBlock>("TxtSource").Text = e.Sources.Count == 0 ? "-" : string.Join("\n", e.Sources.ToArray());
            Find<TextBlock>("TxtDest").Text = e.Dest;
            Find<TextBlock>("TxtSize").Text = e.Bytes < 0 ? "-" : Fmt.Size(e.Bytes);

            int rest = Math.Max(0, e.Total - e.Files);
            string note = row.Status == LogEntry.Unfinished
                    ? "Bị ngắt giữa chừng (tắt máy hoặc đóng đột ngột). Còn " + Fmt.Count(rest) + " file."
                : row.Status == LogEntry.Stopped ? "Bạn đã bấm Dừng. Còn " + Fmt.Count(rest) + " file." : null;
            Find<TextBlock>("TxtNote").Text = note ?? "";
            Find<Border>("NoteBox").Visibility = note == null ? Visibility.Collapsed : Visibility.Visible;

            ErrorText.Fill(Find<TextBlock>("TxtErrors"), e.Messages, e.Sources);
            Find<Border>("ErrorBox").Visibility = e.Messages.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

            buttons.Children.Clear();
            if (row.Status == LogEntry.Running || e.Sources.Count == 0) return;
            bool saved = Session.Exists(e.Id);
            bool unfinished = saved && (row.Status == LogEntry.Unfinished || row.Status == LogEntry.Stopped);
            bool failed = saved && row.Status == LogEntry.Failure;
            if (unfinished) Add("Bỏ phiên", false, false, delegate { Drop(row); });
            Add("Copy lại từ đầu", false, busy, delegate { Finish(LogAction.Again, e); });
            if (unfinished) Add("▶ Copy tiếp", true, busy, delegate { Finish(LogAction.Resume, e); });
            if (failed) Add("▶ Thử lại file lỗi", true, busy, delegate { Finish(LogAction.Resume, e); });
        }

        private void Add(string text, bool primary, bool disabled, Action click)
        {
            Button button = new Button { Content = text, Margin = new Thickness(8, 0, 0, 0), IsEnabled = !disabled };
            if (primary) button.Style = (Style)Window.FindResource("Primary");
            if (disabled)
            {
                button.ToolTip = "Đang copy, hãy đợi xong hoặc bấm Dừng.";
                ToolTipService.SetShowOnDisabled(button, true);
            }
            button.Click += delegate { click(); };
            buttons.Children.Add(button);
        }

        private void Finish(LogAction action, LogEntry entry)
        {
            Action = action;
            Entry = entry;
            Window.Close();
        }

        // 保存した続きを破棄する。コピー済みのファイルとコピー元には触れない
        private async void Drop(LogRow row)
        {
            LogEntry e = row.Entry;
            if (Session.IsRunning(e.Id)) { AppDialog.Info(Window, "Phiên này đang được copy ở cửa sổ khác."); return; }

            // NAS では確認に時間がかかるため裏で行う
            bool reachable = false;
            CopyJob job = null;
            List<PlannedFile> partial = null;
            string problem = null;
            Window.IsEnabled = false;
            Window.Cursor = Cursors.Wait;
            try
            {
                await Task.Run(delegate
                {
                    reachable = Directory.Exists(Path.GetPathRoot(e.Dest));
                    if (!reachable) return;
                    job = Session.Load(e.Id);
                    if (job != null) partial = job.Remaining.FindAll(delegate(PlannedFile f) { return Partial(job, f); });
                });
            }
            catch (Exception ex) { problem = Fmt.Error(ex); }
            finally
            {
                Window.IsEnabled = true;
                Window.Cursor = null;
            }
            if (!Window.IsVisible) return;
            if (problem != null) { AppDialog.Info(Window, "Không kiểm tra được phiên: " + problem); return; }
            if (!reachable)
            {
                AppDialog.Info(Window, "Không truy cập được thư mục đích nên chưa kiểm tra được file copy dở.\nPhiên vẫn được giữ lại.");
                return;
            }
            if (job == null) { AppDialog.Info(Window, "Không đọc được phiên copy đã lưu."); return; }

            if (partial.Count == 0)
            {
                if (AppDialog.Ask(Window, "Bỏ phiên này?",
                        "Sẽ không copy tiếp được nữa. Các file đã copy xong ở đích được giữ lại, nguồn không bị đụng tới.",
                        1, "Bỏ phiên", "Không bỏ") != 0) return;
            }
            else
            {
                const int shown = 8;
                string names = string.Join("\n", partial.GetRange(0, Math.Min(shown, partial.Count))
                                                        .ConvertAll(delegate(PlannedFile f) { return f.Dest; }).ToArray());
                if (partial.Count > shown) names += "\n... và " + Fmt.Count(partial.Count - shown) + " file khác";
                int choice = AppDialog.Ask(Window, "Bỏ phiên này?",
                    "Ở đích còn " + Fmt.Count(partial.Count) + " file copy dở, không dùng được. Bản cũ bị ghi đè dở không khôi phục được.\n\n" + names,
                    2, "Xóa file dở rồi bỏ phiên", "Giữ lại file rồi bỏ phiên", "Không bỏ");
                if (choice == 2) return;
                if (choice == 0 && !Remove(partial)) return;
            }

            e.Status = LogEntry.Dropped;
            try
            {
                Storage.UpdateEntry(e);
                Session.Delete(e.Id);
            }
            catch (IOException ex) { AppDialog.Info(Window, "Không lưu được log: " + Fmt.Error(ex)); }
            catch (UnauthorizedAccessException ex) { AppDialog.Info(Window, "Không lưu được log: " + Fmt.Error(ex)); }
            Reload(list.SelectedIndex);
        }

        private static bool Partial(CopyJob job, PlannedFile f)
        {
            try
            {
                // 正常に止めた場合、途中のファイルは削除済み (消せなかったものだけ残る)
                if (job.Clean) return f.Dirty && File.Exists(f.Dest) && !RobocopyRunner.IsCopied(f);
                return RobocopyRunner.IsPartial(f, false, job.Started);
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        // 削除できないものがあればセッションを残す
        private bool Remove(List<PlannedFile> files)
        {
            List<string> failed = new List<string>();
            foreach (PlannedFile f in files)
            {
                try
                {
                    FileInfo info = new FileInfo(f.Dest);
                    if (!info.Exists) continue;
                    info.IsReadOnly = false;
                    info.Delete();
                }
                catch (IOException ex) { failed.Add(f.Dest + ": " + Fmt.Error(ex)); }
                catch (UnauthorizedAccessException ex) { failed.Add(f.Dest + ": " + Fmt.Error(ex)); }
            }
            if (failed.Count == 0) return true;
            AppDialog.Info(Window, "Không xóa được, phiên vẫn được giữ lại:\n\n" + string.Join("\n", failed.ToArray()));
            return false;
        }

        private void OpenDest()
        {
            LogRow row = list.SelectedItem as LogRow;
            if (row == null) return;
            if (!Directory.Exists(row.Dest)) { AppDialog.Info(Window, "Không tìm thấy thư mục: " + row.Dest); return; }
            Process.Start("explorer.exe", "\"" + row.Dest + "\"");
        }

        public static void OpenLogFolder(Window owner)
        {
            try
            {
                Directory.CreateDirectory(Storage.LogFolder);
                Process.Start("explorer.exe", "\"" + Storage.LogFolder + "\"");
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException || ex is Win32Exception)) throw;
                AppDialog.Info(owner, "Không mở được thư mục log: " + Fmt.Error(ex));
            }
        }
    }
}
