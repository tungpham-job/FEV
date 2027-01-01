using System;
using System.Windows;

// 260 文字を超える長いパスを扱うために必要
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.6.2")]
[assembly: System.Reflection.AssemblyTitle("FEV_FastCopy")]
[assembly: System.Reflection.AssemblyVersion("1.2.1.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.2.1.0")]

namespace FevFastCopy
{
    public static class App
    {
        [STAThread]
        public static void Main()
        {
            // 応答待ちの確認を同時に行うため、最初から使えるスレッドを増やしておく
            System.Threading.ThreadPool.SetMinThreads(32, 32);
            Application app = new Application();
            app.DispatcherUnhandledException += delegate(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
            {
                MessageBox.Show(Fmt.Error(e.Exception), "FEV_FastCopy", MessageBoxButton.OK, MessageBoxImage.Error);
                e.Handled = true;
            };
            app.Run(new MainController().Window);
        }
    }
}
