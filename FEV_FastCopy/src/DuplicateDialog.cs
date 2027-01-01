using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace FevFastCopy
{
    public enum DuplicateChoice { Cancel, SkipAll, OverwriteAll }

    public class DuplicateDialog
    {
        public Window Window { get; private set; }
        public DuplicateChoice Choice { get; private set; }

        public DuplicateDialog(Window owner, CheckResult result)
        {
            using (Stream xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("DuplicateDialog.xaml"))
            {
                Window = (Window)XamlReader.Load(xaml);
            }
            Window.Owner = owner;
            Window.Title = "File trùng - FEV_FastCopy";
            // ボタンの見た目はメイン画面と共通
            Window.Resources.MergedDictionaries.Add(owner.Resources);

            ((TextBlock)Window.FindName("TxtHead")).Text =
                "Có " + Fmt.Count(result.Duplicates.Count) + " / " + Fmt.Count(result.Files) + " file đã tồn tại ở đích";
            ((ListView)Window.FindName("List")).ItemsSource = result.Duplicates;

            int newer = 0;
            foreach (Duplicate d in result.Duplicates) if (d.DestNewer) newer++;
            ((TextBlock)Window.FindName("TxtWarning")).Text =
                "\"Ghi đè tất cả\" thay các file ở đích và không khôi phục lại được." +
                (newer > 0 ? " Trong đó có " + Fmt.Count(newer) + " file ở đích mới hơn file nguồn." : "");

            Button skip = (Button)Window.FindName("BtnSkip");
            skip.Style = (Style)owner.FindResource("Primary");
            skip.Click += delegate { Finish(DuplicateChoice.SkipAll); };
            ((Button)Window.FindName("BtnOverwrite")).Click += delegate { Finish(DuplicateChoice.OverwriteAll); };
            ((Button)Window.FindName("BtnNone")).Click += delegate { Finish(DuplicateChoice.Cancel); };
        }

        private void Finish(DuplicateChoice choice)
        {
            Choice = choice;
            Window.Close();
        }
    }
}
