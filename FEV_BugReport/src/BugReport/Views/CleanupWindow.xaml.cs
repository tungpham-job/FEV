using System.Windows;
using Fev.BugReport.Mvvm;
using Fev.BugReport.Services;

namespace Fev.BugReport.Views;

/// <summary>Hộp hỏi của nút Dọn dẹp: chọn nhóm cần xoá, xem dung lượng, bấm Xoá hoặc Huỷ.</summary>
public partial class CleanupWindow : Window
{
    /// <summary>Một dòng trong hộp: nhóm sẽ dọn và ô đánh dấu.</summary>
    public sealed class Row(CleanupGroup group, Action changed) : ObservableObject
    {
        private bool _isChecked = group.Paths.Count > 0;

        public CleanupGroup Group => group;
        public string Title => group.Title;
        public string Detail => group.Detail;
        public bool HasItems => group.Paths.Count > 0;
        public string SizeText => LocalCleanup.SizeText(group.Bytes);

        public bool IsChecked
        {
            get => _isChecked;
            set { if (Set(ref _isChecked, value)) changed(); }
        }
    }

    private readonly List<Row> _rows;

    public CleanupWindow(IReadOnlyList<CleanupGroup> groups)
    {
        InitializeComponent();
        _rows = [.. groups.Select(g => new Row(g, Update))];
        Groups.ItemsSource = _rows;
        Update();
    }

    /// <summary>Các nhóm đã chọn khi bấm Xoá; rỗng khi bấm Huỷ.</summary>
    public IReadOnlyList<CleanupKind> Chosen { get; private set; } = [];

    public IReadOnlyList<Row> Rows => _rows;

    private void Update()
    {
        var bytes = _rows.Where(r => r.IsChecked).Sum(r => r.Group.Bytes);
        var any = _rows.Any(r => r.IsChecked);
        RemoveButton.Content = any ? $"Xoá {LocalCleanup.SizeText(bytes)}" : "Xoá";
        RemoveButton.IsEnabled = any;
    }

    private void Remove(object sender, RoutedEventArgs e)
    {
        Chosen = [.. _rows.Where(r => r.IsChecked).Select(r => r.Group.Kind)];
        DialogResult = true;
    }
}
