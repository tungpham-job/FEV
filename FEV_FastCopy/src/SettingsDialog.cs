using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace FevFastCopy
{
    // 設定ダイアログ (「Lưu」で settings を書き換え、Saved を true にする)
    public class SettingsDialog
    {
        public Window Window { get; private set; }
        public bool Saved { get; private set; }

        private readonly CheckBox open, compress;
        private readonly ComboBox recent, threads, retries, wait;

        public SettingsDialog(Window owner, AppSettings settings)
        {
            using (Stream xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("SettingsDialog.xaml"))
            {
                Window = (Window)XamlReader.Load(xaml);
            }
            Window.Owner = owner;
            Window.Title = "Cài đặt - FEV_FastCopy";
            Window.Resources.MergedDictionaries.Add(owner.Resources);

            open = (CheckBox)Window.FindName("ChkOpen");
            recent = (ComboBox)Window.FindName("CboRecent");
            foreach (int count in AppSettings.RecentChoices) recent.Items.Add(count);
            threads = (ComboBox)Window.FindName("CboThreads");
            threads.Items.Add("Tự động");       // 位置 0 = 自動、それ以外は位置がスレッド数
            Fill("CboThreads", 1, AppSettings.MaxThreads);
            compress = (CheckBox)Window.FindName("ChkCompress");
            if (!RobocopyRunner.CanCompress)
            {
                compress.IsEnabled = false;
                compress.ToolTip = "Robocopy trên máy này không hỗ trợ nén (cần Windows 11).";
                ToolTipService.SetShowOnDisabled(compress, true);
            }
            retries = Fill("CboRetries", 0, AppSettings.MaxRetries);
            wait = Fill("CboWait", 0, AppSettings.MaxWaitSeconds);
            Show(settings);

            Button openLog = new Button { Content = "Mở thư mục log" };
            openLog.Click += delegate { LogDialog.OpenLogFolder(Window); };
            ((StackPanel)Window.FindName("LogRow")).Children.Add(openLog);

            // 「Mặc định」は画面の値だけ戻し、「Lưu」で確定する
            ((Button)Window.FindName("BtnDefault")).Click += delegate { Show(new AppSettings()); };
            ((Button)Window.FindName("BtnClose")).Click += delegate { Window.Close(); };
            Button save = (Button)Window.FindName("BtnSave");
            save.Style = (Style)owner.FindResource("Primary");
            save.Click += delegate
            {
                settings.OpenWhenDone = open.IsChecked == true;
                settings.RecentCount = (int)recent.SelectedItem;
                settings.Robocopy.Threads = threads.SelectedIndex;
                settings.Robocopy.Compress = compress.IsChecked == true;
                settings.Robocopy.Retries = (int)retries.SelectedItem;
                settings.Robocopy.WaitSeconds = (int)wait.SelectedItem;
                Saved = true;
                Window.Close();
            };
        }

        private ComboBox Fill(string name, int min, int max)
        {
            ComboBox box = (ComboBox)Window.FindName(name);
            for (int i = min; i <= max; i++) box.Items.Add(i);
            return box;
        }

        private void Show(AppSettings s)
        {
            open.IsChecked = s.OpenWhenDone;
            recent.SelectedItem = s.RecentCount;
            threads.SelectedIndex = s.Robocopy.Threads;
            compress.IsChecked = s.Robocopy.Compress && RobocopyRunner.CanCompress;
            retries.SelectedItem = s.Robocopy.Retries;
            wait.SelectedItem = s.Robocopy.WaitSeconds;
        }
    }
}
