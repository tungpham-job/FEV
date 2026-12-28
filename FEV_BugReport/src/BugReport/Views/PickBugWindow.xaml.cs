using System.Windows;
using Fev.BugReport.Models;

namespace Fev.BugReport.Views;

/// <summary>Chọn mục sẽ nhận các ảnh từ Kho media. Bấm một dòng là xong.</summary>
public partial class PickBugWindow : Window
{
    public PickBugWindow(IEnumerable<BugItem> bugs, int shotCount)
    {
        InitializeComponent();
        Summary.Text = shotCount > 1 ? $"Chọn mục để thêm {shotCount} ảnh đã đánh dấu" : "Chọn mục để thêm ảnh này";
        List.ItemsSource = bugs;
    }

    public BugItem? Chosen { get; private set; }

    private void Pick(object sender, RoutedEventArgs e)
    {
        Chosen = (BugItem)((FrameworkElement)sender).DataContext;
        DialogResult = true;
    }
}