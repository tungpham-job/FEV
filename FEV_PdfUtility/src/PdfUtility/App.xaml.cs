using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using Fev.PdfUtility.ViewModels;
using Fev.PdfUtility.Views;

namespace Fev.PdfUtility;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var vietnamese = CultureInfo.GetCultureInfo("vi-VN");
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(vietnamese.IetfLanguageTag)));

        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            var text = $"Ứng dụng gặp lỗi:\n\n{args.Exception.Message}";
            try
            {
                MessageWindow.Show(text, MessageKind.Error);
            }
            catch (Exception)
            {
                // Giao diện hỏng tới mức không mở được hộp của ứng dụng thì vẫn phải báo được lỗi
                MessageBox.Show(text, "FEV PDF Utility", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        };

        // Mở các file truyền vào (kéo file lên biểu tượng, hoặc "Mở bằng")
        var files = e.Args.Where(File.Exists).ToList();
        var window = new MainWindow(new MainViewModel(), files);
        MainWindow = window;
        window.Show();
    }
}
