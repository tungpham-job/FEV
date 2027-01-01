using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace FevFastCopy
{
    // コピー履歴ダイアログ
    public class LogDialog
    {
        public Window Window { get; private set; }

        public LogDialog(Window owner)
        {
            using (Stream xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("LogDialog.xaml"))
            {
                Window = (Window)XamlReader.Load(xaml);
            }
            Window.Owner = owner;
            Window.Title = "Lịch sử copy - FEV_FastCopy";
            Window.Resources.MergedDictionaries.Add(owner.Resources);

            List<LogEntry> history = Storage.LoadHistory();
            ((ListView)Window.FindName("List")).ItemsSource = history;
            ((TextBlock)Window.FindName("TxtEmpty")).Visibility =
                history.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ((Button)Window.FindName("BtnFolder")).Click += delegate { OpenLogFolder(Window); };
            ((Button)Window.FindName("BtnClose")).Click += delegate { Window.Close(); };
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
                MessageBox.Show(owner, "Không mở được thư mục log: " + ex.Message, "FEV_FastCopy",
                                MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
