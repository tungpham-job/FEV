using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace FevFastCopy
{
    public enum ResultChoice { Close, OpenFolder, Retry }

    // コピー結果ダイアログ
    public class ResultDialog
    {
        public Window Window { get; private set; }
        public ResultChoice Choice { get; private set; }

        public ResultDialog(Window owner, int copied, int skipped, int failed, IList<string> messages)
        {
            using (Stream xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("ResultDialog.xaml"))
            {
                Window = (Window)XamlReader.Load(xaml);
            }
            Window.Owner = owner;
            Window.Title = "Kết quả copy - FEV_FastCopy";
            Window.Resources.MergedDictionaries.Add(owner.Resources);

            Text("TxtCopied", copied.ToString());
            Text("TxtSkipped", skipped.ToString());
            Text("TxtFailed", failed.ToString());

            if (messages.Count > 0)
            {
                TextBox errors = (TextBox)Window.FindName("TxtErrors");
                errors.Text = string.Join(Environment.NewLine, new List<string>(messages).ToArray());
                errors.Visibility = Visibility.Visible;
            }

            Button retry = (Button)Window.FindName("BtnRetry");
            Button close = (Button)Window.FindName("BtnClose");
            if (failed > 0)
            {
                retry.Visibility = Visibility.Visible;
                retry.Style = (Style)owner.FindResource("Primary");
                retry.Click += delegate { Finish(ResultChoice.Retry); };
            }
            ((Button)Window.FindName("BtnOpen")).Click += delegate { Finish(ResultChoice.OpenFolder); };
            close.Click += delegate { Finish(ResultChoice.Close); };
        }

        private void Text(string name, string value)
        {
            ((TextBlock)Window.FindName(name)).Text = value;
        }

        private void Finish(ResultChoice choice)
        {
            Choice = choice;
            Window.Close();
        }
    }
}
