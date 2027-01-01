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
using Microsoft.Win32;

namespace FevFastCopy
{
    public partial class MainController
    {
        private const string AppTitle = "FEV_FastCopy";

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
        private Border progressCard;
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
            Find<Button>("BtnViewLog").Click += delegate { new LogDialog(Window).Window.ShowDialog(); };
            Find<Button>("BtnOpenDest").Click += delegate { if (finished != null) OpenFolder(finished.Dest); };
            Find<Button>("BtnRetry").Click += delegate { if (!Busy && finished != null) RunJob(finished, true); };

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
            btnCopy.Click += delegate { if (stopped != null) Resume(); else CheckAndAsk(); };
            Find<Button>("BtnSettings").Click += delegate { ShowSettings(); };
            Find<Button>("BtnLog").Click += delegate { new LogDialog(Window).Window.ShowDialog(); };
            Window.MaxHeight = SystemParameters.WorkArea.Height;
            // 確認中の「Hủy」は確認だけを中止する
            Find<Button>("BtnCancel").Click += delegate
            {
                if (copying != null) { ConfirmStop(); return; }
                if (checking == null) { Window.Close(); return; }
                checking.Cancel();
                txtHint.Text = "Đang dừng kiểm tra...";
            };
            // コピー中に閉じる場合は robocopy を停止してから閉じる
            Window.Closing += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                if (copying == null) return;
                e.Cancel = true;
                if (ConfirmStop()) closeAfterStop = true;
                if (copying == null && closeAfterStop)
                    Window.Dispatcher.BeginInvoke(new Action(Window.Close));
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
            ShowRecent();
            Refresh();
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
                        txtHint.Text = "Đang kiểm tra file trùng... " + files + " file";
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
            catch (Exception ex) { problem = "Không kiểm tra được: " + ex.Message; }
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
            if (errors.Count > shown) text += "\n... và " + (errors.Count - shown) + " mục khác";
            return MessageBox.Show(Window,
                "Có " + errors.Count + " mục không kiểm tra được:\n\n" + text + "\n\nVẫn tiếp tục?",
                AppTitle, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        private void SetBusy(bool busy)
        {
            Find<WrapPanel>("Recent").IsEnabled = !busy;
            foreach (string name in new string[] { "BtnAddFile", "BtnAddFolder", "BtnDest", "BtnClear", "BtnSettings" })
                Find<Button>(name).IsEnabled = !busy;
            sourceList.IsEnabled = !busy;
            txtDest.IsEnabled = !busy;
            Refresh();
        }

        private void ShowSettings()
        {
            SettingsDialog dialog = new SettingsDialog(Window, settings);
            dialog.Window.ShowDialog();
            if (!dialog.Saved) return;
            SaveSettings();
            ShowRecent();
        }

        private void SaveSettings()
        {
            try { Storage.SaveSettings(settings); }
            catch (IOException ex) { Info("Không lưu được cài đặt: " + ex.Message); }
            catch (UnauthorizedAccessException ex) { Info("Không lưu được cài đặt: " + ex.Message); }
        }

        // 最近使ったコピー先 (新しい順に3件)
        private void ShowRecent()
        {
            WrapPanel panel = Find<WrapPanel>("Recent");
            panel.Children.Clear();
            if (!settings.RememberRecent || settings.Recent.Count == 0) return;

            panel.Children.Add(new TextBlock
            {
                Text = "Gần đây:", FontSize = 12, Margin = new Thickness(0, 8, 6, 0),
                VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)Window.FindResource("Muted")
            });
            for (int i = 0; i < Math.Min(3, settings.Recent.Count); i++)
            {
                string path = settings.Recent[i];
                // TextBlock を使う (文字列のままだと _ がアクセスキー扱いになる)
                Button chip = new Button
                {
                    // 長いパスは末尾を残す (先頭は似ていて区別できないため)
                    Content = new TextBlock { Text = path.Length > 40 ? "..." + path.Substring(path.Length - 37) : path },
                    ToolTip = path, FontWeight = FontWeights.Normal, FontSize = 12, MinHeight = 26,
                    Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 8, 6, 0)
                };
                chip.Click += delegate { txtDest.Text = path; };
                panel.Children.Add(chip);
            }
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
                (counting ? "đang đếm..." : files + " file · " + SourceItem.FormatSize(bytes));
            txtSummary.Text = summary;
            chip.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            btnClear.Visibility = any ? Visibility.Visible : Visibility.Hidden;
            emptyState.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            txtDestHint.Visibility = txtDest.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            btnCopy.IsEnabled = any && hasDest && !Busy;
            // 結果を表示している間は「Đóng」
            Find<Button>("BtnCancel").Content = !Busy && progressCard.Visibility == Visibility.Visible ? "Đóng" : "Hủy";
            Find<TextBlock>("TxtCopy").Text = copying != null ? "Đang copy" : stopped != null ? "Copy tiếp" : "Copy";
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
            MessageBox.Show(Window, message, AppTitle, MessageBoxButton.OK, MessageBoxImage.Information);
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
