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

        private readonly CheckBox open, recent, log;
        private readonly ComboBox threads, retries, wait;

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
            recent = (CheckBox)Window.FindName("ChkRecent");
            log = (CheckBox)Window.FindName("ChkLog");
            threads = Fill("CboThreads", AppSettings.MinThreads, AppSettings.MaxThreads);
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
                settings.RememberRecent = recent.IsChecked == true;
                settings.SaveLog = log.IsChecked == true;
                settings.Robocopy.Threads = (int)threads.SelectedItem;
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
            recent.IsChecked = s.RememberRecent;
            log.IsChecked = s.SaveLog;
            threads.SelectedItem = s.Robocopy.Threads;
            retries.SelectedItem = s.Robocopy.Retries;
            wait.SelectedItem = s.Robocopy.WaitSeconds;
        }
    }
}
