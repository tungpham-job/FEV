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
        FileHint.Text = $"File ({Catalog.ToolTypes}) hoặc thư mục, ở ổ C:\\ hay ổ mạng.";
        KeyPicker.Setup(state, existing?.Id, existing is null ? null : state.Settings.ToolKeys.GetValueOrDefault(existing.Id));
        KeyPicker.Chosen += () =>
        {
            KeyPicker.Visibility = Visibility.Collapsed;
            ShowKey();
        };
        ShowKey();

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
        if (usesFile && !_isFolder && !WorkCopy.IsOutside(_path!) && ToolIcon.HasIcon(_path!)) SetExeImage(_path!);
        (usesFile ? FileMode : ExeMode).IsChecked = true;
        ShowCopyNote();
        UpdateIcon();
        CheckDuplicates();
        (existing is null ? (UIElement)PickButton : NameBox).Focus();
    }

    /// <summary>Đường dẫn bấm được dưới ô file: mở tool riêng đã có, hoặc ghim tool công ty thay vì thêm mới.</summary>
    private Action? _fileAction;

    private void OnFileLink(object sender, RoutedEventArgs e) => _fileAction?.Invoke();

    private void OnNameChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => CheckDuplicates();

    /// <summary>File hoặc tên đã có thì báo ngay dưới ô và không cho lưu. Chỉ cùng tên file với tool mặc định thì nhắc.</summary>
    private void CheckDuplicates()
    {
        // Lúc InitializeComponent các ô chưa đủ; tool công ty thì tên và file bị khóa
        if (SaveButton is null || _existing is { IsOwn: false }) return;
        Favorites favorites = _state.Settings.Favorites;
        string id = _existing?.Id ?? "";
        IReadOnlyList<CatalogTool> company = _state.Catalog?.Tools ?? [];
        IReadOnlyList<CatalogTool> defaults = _state.Catalog?.DefaultTools ?? [];
        string error = "", warning = "", link = "";
        _fileAction = null;

        if (_path is not null && favorites.Items.FirstOrDefault(i => i.IsOwn && i.Id != id && Duplicates.SamePath(i.Path, _path)) is { } own)
        {
            error = $"File này đã có ở nhóm {favorites.GroupOf(own.Id)!.Name} với tên \"{own.Name}\".";
            (link, _fileAction) = ($"Mở tool \"{own.Name}\" để sửa", () => EditInstead(own));
        }
        else if (_path is not null && company.FirstOrDefault(t => Duplicates.SamePath(t.FullPath, _path)) is { } tool)
        {
            if (defaults.Contains(tool)) error = $"File này đã có ở Mặc định với tên \"{tool.Name}\", không cần thêm.";
            else
            {
                error = $"Đây là tool công ty \"{tool.Name}\" ở tab {_state.Catalog!.Tabs.FirstOrDefault(t => t.Id == tool.TabId)?.Name}.";
                if (favorites.Find(tool.Id) is null) (link, _fileAction) = ("Ghim tool công ty vào ★ thay vì thêm mới", () => PinInstead(tool.Id));
            }
        }
        else if (_path is not null && !_isFolder && defaults.FirstOrDefault(t => !t.IsFolder && Duplicates.SameFileName(t.FullPath, _path)) is { } similar)
            warning = $"Mặc định đã có tool \"{similar.Name}\" dùng file cùng tên {Path.GetFileName(_path)}.";

        string name = Catalog.CleanName(NameBox.Text), nameError = "";
        if (name.Length > 0 && favorites.Items.FirstOrDefault(i => i.IsOwn && i.Id != id && Duplicates.SameName(i.Name, name)) is { } named)
            nameError = $"Đã có tool tên này (nhóm {favorites.GroupOf(named.Id)!.Name}). Hãy đặt tên khác.";
        else if (name.Length > 0 && company.FirstOrDefault(t => Duplicates.SameName(t.Name, name)) is { } companyNamed)
            nameError = $"Đã có tool công ty tên này{(defaults.Contains(companyNamed) ? " (Mặc định)" : "")}. Hãy đặt tên khác.";

        FileCheck.Text = error.Length > 0 ? error : warning;
        FileCheck.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, error.Length > 0 ? "Bad" : "Warn");
        NameCheck.Text = nameError;
        FileLinkText.Text = link;
        FileLinkLine.Visibility = link.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        SaveButton.IsEnabled = error.Length == 0 && nameError.Length == 0;
    }

    private void EditInstead(FavoriteItem item)
    {
        var next = new FavoriteDialog(_state, item, _state.Settings.Favorites.GroupOf(item.Id)!.Id) { Owner = this };
        if (next.ShowDialog() == true) DialogResult = true;
    }

    private void PinInstead(string id)
    {
        _state.Settings.Favorites.Put(new FavoriteItem(id), (string)GroupBox.SelectedValue);
        DialogResult = true;
    }

    private void ShowKey()
    {
        bool open = KeyPicker.Visibility == Visibility.Visible;
        KeyNow.Text = KeyPicker.Value?.ToString() ?? "Không đặt";
        KeyToggle.Content = open ? "Đóng bảng phím" : KeyPicker.Value is null ? "Đặt phím…" : "Đổi phím…";
        KeyClear.Visibility = KeyPicker.Value is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnKeyToggle(object sender, RoutedEventArgs e)
    {
        KeyPicker.Visibility = KeyPicker.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        ShowKey();
    }

    private void OnKeyClear(object sender, RoutedEventArgs e)
    {
        KeyPicker.Clear();
        ShowKey();
    }

    private void OnPickFile(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Chọn file tool",
            Filter = Catalog.ToolFilter,
            InitialDirectory = _path is null || _isFolder || WorkCopy.IsOutside(_path) ? "C:\\" : Path.GetDirectoryName(_path),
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
            ErrorText.Text = $"Chỉ dùng được các loại file: {Catalog.ToolTypes}.";
            return;
        }
        SetPath(path, isFolder: false, Path.GetFileNameWithoutExtension(path));
        CheckDuplicates();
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
        CheckDuplicates();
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
        ShowCopyNote();
        UpdateIcon();
    }

    private void ShowCopyNote() =>
        CopyNote.Visibility = _path is not null && !_isFolder && WorkCopy.IsOutside(_path) ? Visibility.Visible : Visibility.Collapsed;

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
        IconPreview.Content = image is not null ? ToolIcon.CreateImage(image, PreviewSize)
            : _path is not null && !_isFolder && Catalog.IsDocument(_path) ? ToolIcon.CreateBadge(_path, PreviewSize)
            : ToolIcon.CreateDefault(_isFolder, PreviewSize);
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
        CheckDuplicates();
        // Lý do đã hiện dưới ô tương ứng
        if (!SaveButton.IsEnabled) return false;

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
