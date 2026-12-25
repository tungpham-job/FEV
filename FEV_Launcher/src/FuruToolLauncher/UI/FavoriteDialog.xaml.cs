using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using FuruToolLauncher.Core;
using Microsoft.Win32;

namespace FuruToolLauncher.UI;

/// <summary>
/// Thêm hoặc sửa tool trong giao diện yêu thích. Với tool công ty chỉ đổi được nhóm.
/// Chỉ sửa trong bộ nhớ; nơi gọi lưu thiết lập sau khi hộp thoại trả về true.
/// </summary>
public partial class FavoriteDialog : Window
{
    private const double PreviewSize = 52;

    private readonly LauncherState _state;
    private readonly FavoriteItem? _existing;
    private string? _path;

    // Mỗi cách chọn icon giữ hình riêng, để đổi qua lại không mất hình đã chọn
    private BitmapSource? _fileImage;
    private BitmapSource? _exeImage;
    private string? _iconFile;
    private bool _exeChanged;
    /// <summary>Icon lấy từ exe do người dùng tự chỉ định, nên đổi file tool vẫn giữ.</summary>
    private bool _exePicked;

    /// <param name="existing">null khi thêm tool mới.</param>
    /// <param name="groupId">Nhóm chọn sẵn.</param>
    public FavoriteDialog(LauncherState state, FavoriteItem? existing, string groupId)
    {
        _state = state;
        _existing = existing;
        InitializeComponent();
        WindowLook.Apply(this);
        Heading.Text = Title = existing is null ? "Thêm tool" : "Sửa tool";
        GroupBox.ItemsSource = state.Settings.Favorites.Groups;
        GroupBox.SelectedValue = groupId;
        FileHint.Text = $"Chọn file trong ổ C:\\ ({Catalog.ToolTypes}). Launcher mở file tại chỗ, không chép đi.";

        if (existing is { IsOwn: false })
        {
            CatalogTool? tool = state.FindFavorite(existing);
            FileBox.Text = tool?.FullPath ?? "";
            NameBox.Text = tool?.Name ?? "";
            NameBox.IsEnabled = false;
            PickButton.Visibility = IconForm.Visibility = Visibility.Collapsed;
            FileHint.Text = "Tên và icon của tool công ty do Admin quản lý.";
            GroupBox.Focus();
            return;
        }

        _path = existing?.Path;
        FileBox.Text = _path ?? "";
        NameBox.Text = existing?.Name ?? "";
        if (_path is not null)
        {
            PickButton.Content = "Thay file…";
            _exePicked = !ToolIcon.HasIcon(_path);
        }
        BitmapSource? current = existing?.Icon is { } icon ? ToolIcon.LoadFile(Path.Combine(state.Settings.IconFolder, icon)) : null;
        bool usesFile = existing?.IconSource == "file";
        if (usesFile) _fileImage = current;
        else _exeImage = current;
        // Đang dùng ảnh riêng mà đổi sang lấy từ exe thì có sẵn icon của chính tool
        if (usesFile && ToolIcon.HasIcon(_path!)) SetExeImage(_path!);
        (usesFile ? FileMode : ExeMode).IsChecked = true;
        UpdateIcon();
        (existing is null ? (UIElement)PickButton : NameBox).Focus();
    }

    private void OnPickFile(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Chọn file tool",
            Filter = Catalog.ToolFilter,
            InitialDirectory = _path is null ? "C:\\" : Path.GetDirectoryName(_path),
            // Lấy chính file shortcut; nếu để Windows đổi sang file đích thì mất tham số như -r
            DereferenceLinks = false,
        };
        if (dialog.ShowDialog(this) == true) SetFile(dialog.FileName);
    }

    public void SetFile(string file)
    {
        ErrorText.Text = "";
        if (Favorites.CheckPath(file) is not { } path)
        {
            ErrorText.Text = Catalog.IsToolFile(file) ? "Chỉ thêm được file nằm trong ổ C:\\." : $"Chỉ dùng được các loại file: {Catalog.ToolTypes}.";
            return;
        }
        _path = path;
        FileBox.Text = path;
        if (string.IsNullOrWhiteSpace(NameBox.Text)) NameBox.Text = Path.GetFileNameWithoutExtension(path);
        if (!_exePicked)
        {
            if (ToolIcon.HasIcon(path)) SetExeImage(path);
            else (_exeImage, _exeChanged) = (null, true);
        }
        UpdateIcon();
    }

    private void SetExeImage(string file) => (_exeImage, _exeChanged) = (ToolIcon.ExtractFromExe(file), true);

    private void OnIconMode(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = "";
        UpdateIcon();
    }

    private void UpdateIcon()
    {
        bool usesFile = FileMode.IsChecked == true;
        BitmapSource? image = usesFile ? _fileImage : _exeImage;
        IconPreview.Content = image is null ? ToolIcon.CreateBuiltin(IconLibrary.Get(null), null, PreviewSize) : ToolIcon.CreateImage(image, PreviewSize);
        IconButton.Content = usesFile ? "Chọn ảnh…" : "Chọn exe hoặc shortcut…";
        IconHint.Text = image is null ? "Chưa có icon, sẽ dùng icon mặc định." : "";
    }

    private void OnPickIcon(object sender, RoutedEventArgs e)
    {
        bool usesFile = FileMode.IsChecked == true;
        var dialog = new OpenFileDialog
        {
            Title = "Chọn file icon",
            Filter = usesFile ? "Icon (*.ico;*.png)|*.ico;*.png" : "Exe hoặc shortcut|*.exe;*.scr;*.lnk;*.url",
            DereferenceLinks = false,
        };
        if (dialog.ShowDialog(this) == true) SetIconFile(dialog.FileName);
    }

    /// <summary>Nhận ảnh hoặc exe, shortcut tùy theo cách đang chọn.</summary>
    public void SetIconFile(string file)
    {
        ErrorText.Text = "";
        if (FileMode.IsChecked == true)
        {
            if (ToolIcon.LoadUserFile(file, out string error) is { } image) (_iconFile, _fileImage) = (file, image);
            else ErrorText.Text = error;
        }
        else if (ToolIcon.HasIcon(file) && ToolIcon.ExtractFromExe(file) is { } image) (_exeImage, _exeChanged, _exePicked) = (image, true, true);
        else ErrorText.Text = "File này không có icon.";
        UpdateIcon();
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (Save()) DialogResult = true;
    }

    /// <summary>Trả về false và hiện lỗi nếu còn thiếu thông tin.</summary>
    public bool Save()
    {
        Favorites favorites = _state.Settings.Favorites;
        string group = (string)GroupBox.SelectedValue;
        if (_existing is { IsOwn: false })
        {
            favorites.Put(_existing, group);
            return true;
        }
        if (_path is null) return Fail("Hãy chọn file tool.");
        if (string.IsNullOrWhiteSpace(NameBox.Text)) return Fail("Hãy nhập tên hiển thị.");

        string source = FileMode.IsChecked == true ? "file" : "exe";
        string? icon = _existing?.IconSource == source ? _existing.Icon : null;
        try
        {
            if (source == "file" && _iconFile is not null)
                icon = _state.Settings.AddIcon(File.ReadAllBytes(_iconFile), Path.GetExtension(_iconFile).ToLowerInvariant());
            else if (source == "exe" && (_exeChanged || icon is null))
                icon = _exeImage is null ? null : _state.Settings.AddIcon(ToolIcon.ToPng(_exeImage), ".png");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail(ex.Message);
        }
        favorites.Put(new FavoriteItem(_existing?.Id ?? AdminSession.NewId(), NameBox.Text.Trim(), _path, source, icon), group);
        return true;
    }

    private bool Fail(string message)
    {
        ErrorText.Text = message;
        return false;
    }
}
