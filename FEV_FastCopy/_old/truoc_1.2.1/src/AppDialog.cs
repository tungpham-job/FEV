using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FevFastCopy
{
    // Windows の MessageBox はボタンが OS の言語になるため、独自のダイアログを使う
    public static class AppDialog
    {
        public static void Info(Window owner, string message)
        {
            Ask(owner, null, message, 0, "OK");
        }

        // 押されたボタンの番号。閉じた場合は最後のボタン扱い
        public static int Ask(Window owner, string title, string message, int primary, params string[] buttons)
        {
            Window window = new Window
            {
                Title = "FEV_FastCopy", Owner = owner, Width = buttons.Length > 2 ? 560 : 460,
                SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brushes.White,
                FontFamily = owner.FontFamily, FontSize = 13
            };
            window.Resources.MergedDictionaries.Add(owner.Resources);

            StackPanel body = new StackPanel { Margin = new Thickness(18, 16, 18, 14) };
            if (title != null)
                body.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.Bold, FontSize = 14, Margin = new Thickness(0, 0, 0, 6) });
            body.Children.Add(new ScrollViewer
            {
                MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap }
            });

            StackPanel row = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 16, 0, 0)
            };
            int choice = buttons.Length - 1;
            Button[] all = new Button[buttons.Length];
            for (int i = 0; i < buttons.Length; i++)
            {
                int number = i;
                Button button = new Button { Content = buttons[i], MinWidth = 90, Margin = new Thickness(8, 0, 0, 0) };
                if (i == primary)
                {
                    button.Style = (Style)owner.FindResource("Primary");
                    button.MinWidth = 90;
                    button.IsDefault = true;
                }
                button.IsCancel = buttons.Length > 1 && i == buttons.Length - 1;
                button.Click += delegate { choice = number; window.Close(); };
                row.Children.Add(button);
                all[i] = button;
            }
            body.Children.Add(row);
            window.Content = body;
            window.Tag = all;   // テストから押せるように
            window.ShowDialog();
            return choice;
        }
    }
}
