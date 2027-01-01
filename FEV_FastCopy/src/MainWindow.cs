using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shell;
using Microsoft.Win32;

namespace FevFastCopy
{
    public partial class MainController
    {
        public Window Window { get; private set; }

        private readonly ObservableCollection<SourceItem> sources = new ObservableCollection<SourceItem>();
        private readonly TextBox txtDest;
        private readonly TextBlock txtDestHint, txtHint, txtSummary;
        private readonly Button btnCopy, btnClear;
        private readonly Border chip, dropArea;
        private readonly UIElement emptyState;
        private readonly ItemsControl sourceList;
        private CancellationTokenSource checking, copying;
        private bool closeAfterStop;
        private CopyJob stopped;   // 「Copy tiếp」で再開する内容
        private AppSettings settings;
        private Border progressCard, banner;
        private System.Windows.Controls.Primitives.Popup recentPopup;
        private bool recentWasOpen;
        private ProgressBar bar;
        private TextBlock txtPercent, txtState, txtLeft, txtCurrent;

        private bool Busy { get { return checking != null || copying != null; } }

        public MainController()
        {
            using (Stream xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("MainWindow.xaml"))
            {
                Window = (Window)XamlReader.Load(xaml);
            }

            txtDest = Find<TextBox>("TxtDest");
            txtDestHint = Find<TextBlock>("TxtDestHint");
            txtHint = Find<TextBlock>("TxtHint");
            txtSummary = Find<TextBlock>("TxtSummary");
            btnCopy = Find<Button>("BtnCopy");
            btnClear = Find<Button>("BtnClear");
            chip = Find<Border>("Chip");
            dropArea = Find<Border>("DropArea");
            emptyState = Find<StackPanel>("EmptyState");
            progressCard = Find<Border>("ProgressCard");
            bar = Find<ProgressBar>("Bar");
            txtPercent = Find<TextBlock>("TxtPercent");
            txtState = Find<TextBlock>("TxtState");
            txtLeft = Find<TextBlock>("TxtLeft");
            txtCurrent = Find<TextBlock>("TxtCurrent");
            banner = Find<Border>("Banner");
            Window.TaskbarItemInfo = new TaskbarItemInfo();
            Find<Button>("BtnBanner").Click += delegate { OpenLog(); };
            Find<Button>("BtnOpenDest").Click += delegate { if (finished != null) OpenFolder(finished.Dest); };

            ItemsControl list = Find<ItemsControl>("SourceList");
            list.ItemsSource = sources;
            // 各行の「×」ボタン
            list.AddHandler(Button.ClickEvent, new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                SourceItem item = ((FrameworkElement)e.OriginalSource).DataContext as SourceItem;
                if (item != null) { item.Removed.Cancel(); sources.Remove(item); }
                Refresh();
            }));
            sourceList = list;

            Find<Button>("BtnAddFile").Click += delegate { PickFiles(); };
            Find<Button>("BtnAddFolder").Click += delegate { AddAndReport(FolderPicker.Show(Window, "Chọn thư mục nguồn", true)); };
            Find<Button>("BtnDest").Click += delegate { PickDestination(); };
            btnClear.Click += delegate
            {
                foreach (SourceItem s in sources) s.Removed.Cancel();
                sources.Clear();
                Refresh();
            };
            btnCopy.Click += delegate { Primary(); };
            Find<Button>("BtnSettings").Click += delegate { ShowSettings(); };
            Find<Button>("BtnLog").Click += delegate { OpenLog(); };
            Window.MaxHeight = SystemParameters.WorkArea.Height;
            Find<Button>("BtnCancel").Click += delegate { Window.Close(); };
            // コピー中に閉じる場合は確認し、robocopy を停止してから閉じる
            Window.Closing += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                if (copying == null || closeAfterStop) { e.Cancel = copying != null; return; }
                e.Cancel = true;
                Window.Dispatcher.BeginInvoke(new Action(ConfirmClose));
            };
            Window.Closed += delegate
            {
                if (checking != null) checking.Cancel();
                foreach (SourceItem s in sources) s.Removed.Cancel();
            };
            Find<Button>("BtnClose").Click += delegate { Window.Close(); };
            Find<Button>("BtnMin").Click += delegate { Window.WindowState = WindowState.Minimized; };
            txtDest.TextChanged += delegate { HideProgress(); Refresh(); };
            sources.CollectionChanged += delegate { HideProgress(); };

            dropArea.DragOver += delegate(object s, DragEventArgs e)
            {
                bool ok = !Busy && e.Data.GetDataPresent(DataFormats.FileDrop);
                e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
                Highlight(ok);
                e.Handled = true;
            };
            dropArea.DragLeave += delegate { Highlight(false); };
            dropArea.Drop += delegate(object s, DragEventArgs e)
            {
                Highlight(false);
                string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths == null || Busy) return;
                // ドロップ元 (エクスプローラー) を止めないように後で処理する
                Window.Dispatcher.BeginInvoke(new Action(delegate { AddAndReport(paths); }));
            };

            Window.SourceInitialized += delegate { RoundCorners(); };
            settings = Storage.LoadSettings();
            recentPopup = Find<System.Windows.Controls.Primitives.Popup>("RecentPopup");
            Button arrow = Find<Button>("BtnRecent");
            arrow.PreviewMouseLeftButtonDown += delegate { recentWasOpen = recentPopup.IsOpen; };
            arrow.Click += delegate
            {
                if (recentWasOpen) recentPopup.IsOpen = false;
                else ShowRecent();
                recentWasOpen = false;
            };
            try { Storage.PurgeOldLogs(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            ShowBanner();
            Refresh();
        }

        private void Primary()
        {
            if (copying != null) ConfirmStop();
            else if (checking != null)
            {
                checking.Cancel();
                txtHint.Text = "Đang dừng kiểm tra...";
            }
            else if (stopped != null) RunJob(stopped, true);
            else if (finished != null && finished.Remaining.Count > 0) RunJob(finished, true);
            else CheckAndAsk();
        }

        private void ConfirmClose()
        {
            if (copying == null) { Window.Close(); return; }
            int choice = AppDialog.Ask(Window, "Đang copy. Đóng chương trình?",
                "Phiên copy được lưu. Mở lại bằng nút ☰ để copy tiếp.", 1, "Thu nhỏ, copy tiếp", "Dừng và đóng", "Không đóng");
            if (choice == 0) Window.WindowState = WindowState.Minimized;
            if (choice != 1) return;
            if (copying == null) { Window.Close(); return; }
            closeAfterStop = true;
            if (!copying.IsCancellationRequested) Stop();
        }

        // 起動時に、途中で終了したコピーがあれば知らせる
        private void ShowBanner()
        {
            List<LogRow> unfinished = Storage.LoadHistory().ConvertAll(LogRow.From)
                .FindAll(delegate(LogRow r) { return r.Status == LogEntry.Unfinished && Session.Exists(r.Entry.Id); });
            if (unfinished.Count == 0) return;
            string text = "Lần trước còn " + unfinished.Count + " phiên chưa xong";
            if (unfinished.Count == 1)
                text += " (đã copy " + Fmt.Count(unfinished[0].Entry.Files) + " / " + Fmt.Count(unfinished[0].Entry.Total) + " file)";
            Find<TextBlock>("TxtBanner").Text = text + ".";
            banner.Visibility = Visibility.Visible;
        }

        private void OpenLog()
        {
            banner.Visibility = Visibility.Collapsed;
            LogDialog dialog = new LogDialog(Window, Busy);
            dialog.Window.ShowDialog();
            if (Busy) return;
            if (dialog.Action == LogAction.Resume) ResumeSession(dialog.Entry);
            else if (dialog.Action == LogAction.Again)
            {
                List<string> errors = FillForm(dialog.Entry.Sources, dialog.Entry.Dest);
                if (errors.Count > 0) Info(string.Join("\n", errors.ToArray()));
                else CheckAndAsk();
            }
        }

        // 画面のコピー元とコピー先を置き換える
        private List<string> FillForm(List<string> paths, string dest)
        {
            foreach (SourceItem s in sources) s.Removed.Cancel();
            sources.Clear();
            List<string> errors = AddPaths(paths);
            txtDest.Text = dest;
            HideProgress();
            Refresh();
            return errors;
        }

        private T Find<T>(string name) where T : class
        {
            T element = Window.FindName(name) as T;
            if (element == null) throw new InvalidOperationException("XAML element not found: " + name);
            return element;
        }

        // 追加できなかった理由の一覧を返す
        public List<string> AddPaths(IEnumerable<string> paths)
        {
            List<string> errors = new List<string>();
            foreach (string path in paths)
            {
                string error;
                SourceItem item = SourceItem.Create(path, out error);
                if (item == null) { errors.Add(error); continue; }

                SourceItem same = null;
                foreach (SourceItem s in sources)
                {
                    if (string.Equals(s.Name, item.Name, StringComparison.OrdinalIgnoreCase)) { same = s; break; }
                }
                if (same != null)
                {
                    // 同じパスは無視、同じ名前は貼り付け先で混ざるため追加しない
                    if (!string.Equals(same.FullPath, item.FullPath, StringComparison.OrdinalIgnoreCase))
                        errors.Add("Trùng tên \"" + item.Name + "\", không thêm: " + item.FullPath);
                    continue;
                }
                item.Icon = (Geometry)Window.FindResource(item.IsFolder ? "IcoFolder" : "IcoFile");
                sources.Add(item);
                if (item.IsFolder) CountFolder(item);
            }
            Refresh();
            return errors;
        }

        private void AddAndReport(IEnumerable<string> paths)
        {
            List<string> errors = AddPaths(paths);
            if (errors.Count > 0) Info(string.Join("\n", errors.ToArray()));
        }

        private void PickFiles()
        {
            OpenFileDialog dialog = new OpenFileDialog();
            dialog.Title = "Chọn file nguồn";
            dialog.Multiselect = true;
            dialog.DereferenceLinks = false;
            if (dialog.ShowDialog(Window) == true) AddAndReport(dialog.FileNames);
        }

        private void PickDestination()
        {
            List<string> picked = FolderPicker.Show(Window, "Chọn thư mục đích", false);
            if (picked.Count > 0) txtDest.Text = picked[0];
        }

        // 一覧に表示するフォルダの件数・容量を裏で集計
        private void CountFolder(SourceItem item)
        {
            CancellationToken token = item.Removed.Token;
            Task.Factory.StartNew(delegate { return Scanner.Count(item.FullPath, token); }, token,
                                  TaskCreationOptions.LongRunning, TaskScheduler.Default)
                .ContinueWith(delegate(Task<CheckResult> task)
                {
                    Exception error = task.Exception;   // 例外は必ず参照する
                    if (task.IsCanceled) return;
                    Window.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (error != null) item.SetFolderTotal(0, 0, true);
                        else item.SetFolderTotal(task.Result.Files, task.Result.Bytes, task.Result.Errors.Count > 0);
                        Refresh();
                    }));
                });
        }

        // コピー前の走査と同名ファイルの確認
        private async void CheckAndAsk()
        {
            HideProgress();   // 前回の結果を消す
            List<SourceItem> items = new List<SourceItem>(sources);
            string typed = txtDest.Text;
            CheckResult result = null;
            string dest = null, problem = null;

            checking = new CancellationTokenSource();
            CancellationToken token = checking.Token;
            SetBusy(true);
            txtHint.Text = "Đang kiểm tra file trùng...";
            Action<int> progress = delegate(int files)
            {
                Window.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (checking != null && !token.IsCancellationRequested)
                        txtHint.Text = "Đang kiểm tra file trùng... " + Fmt.Count(files) + " file";
                }));
            };

            try
            {
                await Task.Run(delegate
                {
                    problem = Scanner.ValidateDestination(items, typed, out dest);
                    if (problem == null) result = Scanner.Check(items, dest, progress, token);
                }, token);
                token.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { problem = "Không kiểm tra được: " + Fmt.Error(ex); }
            finally
            {
                checking = null;
                SetBusy(false);
            }

            if (problem != null) { Info(problem); return; }
            if (result.Errors.Count > 0 && !ContinueWithErrors(result.Errors)) return;

            DuplicateChoice choice = DuplicateChoice.SkipAll;
            if (result.Duplicates.Count > 0)
            {
                DuplicateDialog dialog = new DuplicateDialog(Window, result);
                dialog.Window.ShowDialog();
                choice = dialog.Choice;
                if (choice == DuplicateChoice.Cancel) return;
            }

            bool overwrite = result.Duplicates.Count > 0 && choice == DuplicateChoice.OverwriteAll;
            bool skipExisting = result.Duplicates.Count > 0 && choice == DuplicateChoice.SkipAll;
            StartCopy(items, dest, result, overwrite, skipExisting);
        }

        private bool ContinueWithErrors(List<string> errors)
        {
            const int shown = 8;
            string text = string.Join("\n", errors.GetRange(0, Math.Min(shown, errors.Count)).ToArray());
            if (errors.Count > shown) text += "\n... và " + Fmt.Count(errors.Count - shown) + " mục khác";
            return AppDialog.Ask(Window, "Có " + Fmt.Count(errors.Count) + " mục không kiểm tra được",
                                 text + "\n\nVẫn tiếp tục?", 1, "Vẫn tiếp tục", "Không copy") == 0;
        }

        private void SetBusy(bool busy)
        {
            recentPopup.IsOpen = false;
            foreach (string name in new string[] { "BtnAddFile", "BtnAddFolder", "BtnDest", "BtnRecent", "BtnClear", "BtnSettings" })
                Find<Button>(name).IsEnabled = !busy;
            sourceList.IsEnabled = !busy;
            txtDest.IsEnabled = !busy;
            Refresh();
        }

        private void ShowSettings()
        {
            // 別のウィンドウで保存された設定を表示する (読めなければ手元の値のまま)
            try { settings = Storage.ReloadSettings(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            SettingsDialog dialog = new SettingsDialog(Window, settings);
            dialog.Window.ShowDialog();
            if (dialog.Saved) SaveChange(delegate { Storage.SaveSettings(settings); });
        }

        private void SaveChange(Action save)
        {
            try { save(); }
            catch (IOException ex) { Info("Không lưu được cài đặt: " + Fmt.Error(ex)); }
            catch (UnauthorizedAccessException ex) { Info("Không lưu được cài đặt: " + Fmt.Error(ex)); }
        }

        // 最近使ったコピー先の一覧を開く
        private void ShowRecent()
        {
            StackPanel panel = Find<StackPanel>("RecentList");
            panel.Children.Clear();
            panel.Width = Find<Grid>("DestBox").ActualWidth;
            if (settings.Recent.Count == 0)
            {
                panel.Children.Add(new TextBlock
                {
                    Text = settings.RecentCount == 0 ? "Không lưu thư mục gần đây" : "Chưa có thư mục gần đây",
                    Margin = new Thickness(12, 5, 12, 5), Foreground = (Brush)Window.FindResource("Muted")
                });
            }
            foreach (string item in settings.Recent)
            {
                string path = item;
                // TextBlock を使う (文字列のままだと _ がアクセスキー扱いになる)
                Button row = new Button
                {
                    Content = new TextBlock { Text = path, TextTrimming = TextTrimming.CharacterEllipsis },
                    ToolTip = path, Style = (Style)Window.FindResource("Row")
                };
                row.Click += delegate
                {
                    txtDest.Text = path;
                    recentPopup.IsOpen = false;
                };
                panel.Children.Add(row);
            }
            recentPopup.IsOpen = true;
        }

        private void Refresh()
        {
            int files = 0;
            long bytes = 0;
            bool counting = false;
            foreach (SourceItem s in sources)
            {
                files += s.Files;
                bytes += s.Bytes;
                counting |= s.IsCounting;
            }
            bool any = sources.Count > 0;
            bool hasDest = txtDest.Text.Trim().Length > 0;

            string summary = sources.Count + " mục · " +
                (counting ? "đang đếm..." : Fmt.Count(files) + " file · " + Fmt.Size(bytes));
            txtSummary.Text = summary;
            chip.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            btnClear.Visibility = any ? Visibility.Visible : Visibility.Hidden;
            emptyState.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            txtDestHint.Visibility = txtDest.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

            // 主ボタンは状態に合わせて切り替える
            CancellationTokenSource running = copying ?? checking;
            btnCopy.IsEnabled = running != null ? !running.IsCancellationRequested : any && hasDest;
            Find<System.Windows.Shapes.Path>("CopyIcon").Data = (Geometry)Window.FindResource(running != null ? "IcoStop" : "IcoPlay");
            Find<TextBlock>("TxtCopy").Text = running != null ? "Dừng"
                : stopped != null ? "Copy tiếp"
                : finished != null && finished.Remaining.Count > 0 ? "Thử lại file lỗi" : "Copy";

            // 確認中はヒント欄に進捗を表示するので上書きしない
            if (copying != null) txtHint.Text = "";
            else if (checking == null)
                txtHint.Text = !any ? "Chưa chọn nguồn" : !hasDest ? "Chưa chọn thư mục đích" : "";
        }

        private void Highlight(bool on)
        {
            dropArea.BorderBrush = (Brush)Window.FindResource(on ? "Accent" : "Line");
            dropArea.Background = on ? (Brush)Window.FindResource("Soft") : Brushes.White;
        }

        private void Info(string message)
        {
            AppDialog.Info(Window, message);
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        // Windows 11 の角丸 (非対応の OS では何もしない)
        private void RoundCorners()
        {
            int round = 2;
            DwmSetWindowAttribute(new WindowInteropHelper(Window).Handle, 33, ref round, sizeof(int));
        }
    }
}
