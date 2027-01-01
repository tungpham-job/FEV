using System;
using System.Windows;

// 260 文字を超える長いパスを扱うために必要
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.6.2")]

namespace FevFastCopy
{
    public static class App
    {
        [STAThread]
        public static void Main()
        {
            Application app = new Application();
            app.DispatcherUnhandledException += delegate(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
            {
                MessageBox.Show(e.Exception.Message, "FEV_FastCopy", MessageBoxButton.OK, MessageBoxImage.Error);
                e.Handled = true;
            };
            app.Run(new MainController().Window);
        }
    }
}
