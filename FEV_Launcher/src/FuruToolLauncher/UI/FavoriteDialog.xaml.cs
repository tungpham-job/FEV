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

    private bool _isFolder;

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
        FileHint.Text = $"File trong ổ C:\\ ({Catalog.ToolTypes}), hoặc thư mục ở ổ C:\\ hay ổ mạng. Launcher mở tại chỗ, không chép đi.";
        KeyPicker.Setup(state, existing?.Id, existing is null ? null : state.Settings.ToolKeys.GetValueOrDefault(existing.Id));

        if (existing is { IsOwn: false })
        {
            CatalogTool? tool = state.FindFavorite(existing);
            FileBox.Text = tool?.FullPath ?? "";
            NameBox.Text = tool?.Name ?? "";
            // Ô khóa không cuộn được, nên đường dẫn dài xem qua chú thích khi rê chuột
            FileBox.ToolTip = tool?.FullPath;
            FileBox.IsEnabled = NameBox.IsEnabled = false;
            PickButton.Visibility = FolderButton.Visibility = IconForm.Visibility = Visibility.Collapsed;
            FileHint.Text = "Tên và icon của tool công ty do Admin quản lý.";
            GroupBox.Focus();
            return;
        }

        _path = existing?.Path;
        _isFolder = existing is { IsFolder: true };
        FileBox.Text = _path ?? "";
        FileBox.ToolTip = _path;
        NameBox.Text = existing?.Name ?? "";
        if (_path is not null)
        {
            if (!_isFolder) PickButton.Content = "Thay file…";
            // Icon đang có không phải của chính tool thì do người dùng tự chọn
            _exePicked = existing is { IconSource: "exe", Icon: not null } && (_isFolder || !ToolIcon.HasIcon(_path));
        }
        BitmapSource? current = existing?.Icon is { } icon ? ToolIcon.LoadFile(Path.Combine(state.Settings.IconFolder, icon)) : null;
        bool usesFile = existing?.IconSource == "file";
        if (usesFile) _fileImage = current;
        else _exeImage = current;
        // Đang dùng ảnh riêng mà đổi sang lấy từ exe thì có sẵn icon của chính tool
        if (usesFile && !_isFolder && ToolIcon.HasIcon(_path!)) SetExeImage(_path!);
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
            InitialDirectory = _path is null || _isFolder ? "C:\\" : Path.GetDirectoryName(_path),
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
        SetPath(path, isFolder: false, Path.GetFileNameWithoutExtension(path));
    }

    private void OnPickFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Chọn thư mục" };
        if (_isFolder) dialog.InitialDirectory = _path;
        if (dialog.ShowDialog(this) == true) SetFolder(dialog.FolderName);
    }

    /// <summary>Nhận thư mục ở ổ bất kỳ, kể cả ổ mạng.</summary>
    public void SetFolder(string folder)
    {
        ErrorText.Text = "";
        if (Catalog.CheckFolder(folder) is { } path) SetPath(path, isFolder: true, Catalog.FolderName(path));
        else ErrorText.Text = "Không dùng được thư mục này.";
    }

    private void SetPath(string path, bool isFolder, string name)
    {
        (_path, _isFolder) = (path, isFolder);
        FileBox.Text = path;
        FileBox.ToolTip = path;
        if (string.IsNullOrWhiteSpace(NameBox.Text)) NameBox.Text = name;
        if (!_exePicked)
        {
            if (!isFolder && ToolIcon.HasIcon(path)) SetExeImage(path);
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
        IconPreview.Content = image is null ? ToolIcon.CreateDefault(_isFolder, PreviewSize) : ToolIcon.CreateImage(image, PreviewSize);
        IconButton.Content = usesFile ? "Chọn ảnh…" : "Chọn exe hoặc shortcut…";
        IconHint.Text = image is null ? "Đang dùng icon mặc định." : "";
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
            _state.SetToolKey(_existing.Id, KeyPicker.Value);
            return true;
        }
        if (_path is null) return Fail("Hãy chọn file hoặc thư mục.");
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
        string id = _existing?.Id ?? AdminSession.NewId();
        favorites.Put(new FavoriteItem(id, Catalog.CleanName(NameBox.Text), _path, source, icon, _isFolder), group);
        _state.SetToolKey(id, KeyPicker.Value);
        return true;
    }

    private bool Fail(string message)
    {
        ErrorText.Text = message;
        return false;
    }
}
