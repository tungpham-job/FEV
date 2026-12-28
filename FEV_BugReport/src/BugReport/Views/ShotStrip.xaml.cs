using System.Windows;
using Fev.BugReport.Models;
using Fev.BugReport.ViewModels;

namespace Fev.BugReport.Views;

/// <summary>Dãy ảnh nhỏ của hàng chờ hoặc của báo cáo đang mở. Kéo thả để đổi thứ tự.</summary>
public partial class ShotStrip : ReorderListBox
{
    public static readonly DependencyProperty PictureHeightProperty =
        DependencyProperty.Register(nameof(PictureHeight), typeof(double), typeof(ShotStrip), new PropertyMetadata(62.0));

    public ShotStrip()
    {
        InitializeComponent();
        Reordered += (item, index) => (DataContext as ShotListViewModel)?.Move((Shot)item, index);
    }

    public double PictureHeight { get => (double)GetValue(PictureHeightProperty); set => SetValue(PictureHeightProperty, value); }
}