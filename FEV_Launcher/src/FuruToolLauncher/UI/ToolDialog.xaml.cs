using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using FuruToolLauncher.Core;
using Microsoft.Win32;

namespace FuruToolLauncher.UI;

/// <summary>Thêm hoặc sửa một tool trong bản nháp.</summary>
public partial class ToolDialog : Window
{
    private const double PreviewSize = 52;
    private const int ManyFiles = 300;
    private const long ManyBytes = 200L * 1024 * 1024;

    private readonly LauncherState _state;
    private readonly AdminSession _session;
    private readonly ToolDoc? _existing;
    private readonly bool _toDefaultGroup;
    private readonly string? _currentExe;
    private readonly BitmapSource? _currentImage;

    /// <summary>File của tool đang sửa mà danh mục trỏ tới; có thể nằm trong bản nháp.</summary>
    private readonly string? _currentFile;
    private string? _picked;
    /// <summary>Thư mục vừa chọn; launcher chỉ mở nên không có gì để chép.</summary>
    private string? _folder;
    private ToolImport? _import;
    private int _planVersion;
    private string _builtinId = IconLibrary.FallbackId;
    private string _builtinColor = IconLibrary.FallbackColor;
    private string? _iconFile;
    private BitmapSource? _iconImage;
    private bool _iconTouched;
    private bool _loading = true;
    private bool _busy;

    /// <param name="tabId">Tab chọn sẵn khi thêm tool mới. Tab ★ nghĩa là thêm vào nhóm mặc định, chọn thêm tab khác được.</param>
    public ToolDialog(LauncherState state, ToolDoc? existing, string? tabId = null)
    {
        _state = state;
        _session = state.Session!;
        _existing = existing;
        _toDefaultGroup = existing is null && tabId == Catalog.FavoritesTabId;
        InitializeComponent();
        WindowLook.Apply(this);

        Heading.Text = Title = existing is null ? "Thêm tool" : "Sửa tool";
        FileBox.Text = existing?.Path ?? "";
        FileBox.ToolTip = existing?.Path;
        if (existing is { IsFolder: true }) ImportText.Text = FolderNote(existing.Path!);
        else if (existing is not null) PickButton.Content = "Thay file…";
        NameBox.Text = existing?.Name ?? "";
        TabBox.ItemsSource = _toDefaultGroup || existing?.TabId == Catalog.FavoritesTabId
            ? [new TabDoc { Id = Catalog.FavoritesTabId, Name = "★ Chỉ ở nhóm mặc định" }, .. _session.Tabs]
            : _session.Tabs;
        if (existing is not null && existing.TabId != Catalog.FavoritesTabId && _session.DefaultTools.Any(t => t.Id == existing.Id))
            TabHint.Visibility = Visibility.Visible;
        TabBox.SelectedValue = existing?.TabId ?? tabId;
        if (TabBox.SelectedValue is null) TabBox.SelectedIndex = 0;

        CatalogTool? current = existing is null ? null : state.Catalog!.Tools.FirstOrDefault(t => t.Id == existing.Id);
        _currentFile = current is { IsFolder: false } ? current.FullPath : null;
        if (existing is not null) ShowCurrent(existing, current);
        string? path = current is { IsFolder: false } ? current.FullPath : null;
        if (path is not null && !File.Exists(path)) path = Catalog.ResolveToolPath(_session.SourceFolder, existing!.Path);
        _currentExe = path is not null && ToolIcon.HasIcon(path) && File.Exists(path) ? path : null;
        if (current is { IconSource: not IconSource.Builtin })
            _currentImage = state.IconFolders.Select(f => Path.Combine(f, Path.GetFileName(current.Icon ?? "") is { Length: > 0 } n ? n : "?"))
                .Where(File.Exists).Select(ToolIcon.LoadFile).FirstOrDefault(i => i is not null);
        if (existing is not null && current?.IconSource == IconSource.Builtin)
        {
            _builtinId = IconLibrary.Get(existing.Icon).Id;
            if (Catalog.IsColor(existing.IconColor)) _builtinColor = existing.IconColor!;
        }

        (current?.IconSource switch
        {
            IconSource.File => FileMode,
            IconSource.Exe => ExeMode,
            _ => BuiltinMode,
        }).IsChecked = true;
        _loading = false;
        UpdateIcon();
        CheckDuplicates();
        (existing is null ? (UIElement)PickButton : NameBox).Focus();
    }

    private bool _planning;

    private void OnNameChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (!_loading) CheckDuplicates();
    }

    /// <summary>Tên hoặc file đã có ở tool khác thì báo ngay dưới ô và không cho lưu.</summary>
    private void CheckDuplicates()
    {
        string name = Catalog.CleanName(NameBox.Text);
        NameCheck.Text = name.Length == 0 ? "" : _session.FindSameName(_existing?.Id, name) ?? "";
        ToolDoc tool = _existing?.Clone() ?? new ToolDoc { Id = "" };
        if (_folder is not null) (tool.Path, tool.IsFolder) = (_folder, true);
        else if (_picked is not null) tool.IsFolder = null;
        // Đang kiểm tra file vừa chọn thì chưa biết nó sẽ nằm ở đâu
        FileCheck.Text = _picked is not null && _import is null ? "" : _session.FindSameFile(tool, _import) ?? "";
        SaveButton.IsEnabled = !_planning && NameCheck.Text.Length == 0 && FileCheck.Text.Length == 0;
    }

    private void ShowCurrent(ToolDoc existing, CatalogTool? current)
    {
        CurrentCard.Visibility = Visibility.Visible;
        CurrentIcon.Content = current is null ? ToolIcon.CreateDefault(existing.IsFolder == true, PreviewSize)
            : ToolIcon.Create(current, _state.IconFolders, PreviewSize);
        string? tab = existing.TabId == Catalog.FavoritesTabId ? "★ Chỉ ở nhóm mặc định"
            : _session.Tabs.FirstOrDefault(t => t.Id == existing.TabId)?.Name;
        CurrentTitle.Text = "Đang dùng" + (tab is null ? "" : $" · tab {tab}");
        CurrentName.Text = existing.Name;
        if (existing.IsFolder == true)
        {
            CurrentPath.Text = existing.Path;
            // Ổ mạng có thể treo nên không kiểm tra
            CurrentNote.Text = ToolIcon.IsRemote(existing.Path!) || Directory.Exists(existing.Path) ? "" : "Không tìm thấy thư mục trên máy này.";
            return;
        }
        string installed = Path.Combine(_session.AppFolder, existing.Path ?? "");
        CurrentPath.Text = installed;
        CurrentNote.Text = File.Exists(installed) ? ""
            : File.Exists(_currentFile) && !_currentFile!.Equals(installed, StringComparison.OrdinalIgnoreCase) ? "Chưa có trên máy này; file đang ở bản nháp hoặc thư mục nguồn."
            : "Không tìm thấy file trên máy này.";
    }

    /// <summary>Thư mục mà hộp chọn file, thư mục mở ra, và file được chọn sẵn: theo lựa chọn mới nhất,
    /// chưa chọn gì thì theo tool đang sửa. Trống khi thêm tool mới.</summary>
    public (string Folder, string FileName) PickStart()
    {
        if (_picked is not null) return (Path.GetDirectoryName(_picked) ?? "", Path.GetFileName(_picked));
        if (_folder is not null) return (_folder, "");
        if (_existing?.Path is not { Length: > 0 } path) return ("", "");
        if (_existing.IsFolder == true) return (path, "");
        string installed = Path.Combine(_session.AppFolder, path);
        string file = new[] { installed, Path.Combine(_session.SourceFolder, path), _currentFile }.FirstOrDefault(File.Exists) ?? installed;
        return (Path.GetDirectoryName(file) ?? "", Path.GetFileName(file));
    }

    /// <summary>File exe hoặc shortcut để lấy icon: file vừa chọn, hoặc file hiện tại của tool.</summary>
    private string? ExePath => _folder is not null ? null : _picked is not null ? (ToolIcon.HasIcon(_picked) ? _picked : null) : _currentExe;

    private void OnPickFile(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Chọn file tool",
            Filter = Catalog.ToolFilter,
            // Lấy chính file shortcut; nếu để Windows đổi sang file đích thì mất tham số như -r
            DereferenceLinks = false,
        };
        (string folder, string name) = PickStart();
        if (folder.Length > 0 && Directory.Exists(folder)) (dialog.InitialDirectory, dialog.FileName) = (folder, name);
        if (dialog.ShowDialog(this) == true) _ = SetFileAsync(dialog.FileName);
    }

    private void OnPickFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Chọn thư mục" };
        if (PickStart().Folder is { Length: > 0 } current) dialog.InitialDirectory = current;
        if (dialog.ShowDialog(this) == true) SetFolder(dialog.FolderName);
    }

    /// <summary>Nhận thư mục ở ổ bất kỳ, kể cả ổ mạng.</summary>
    public void SetFolder(string folder)
    {
        if (Catalog.CheckFolder(folder) is not { } path)
        {
            ErrorText.Text = "Không dùng được thư mục này.";
            return;
        }
        // Bỏ kết quả kiểm tra của file chọn trước đó, kể cả khi đang chạy
        _planVersion++;
        (_folder, _picked, _import) = (path, null, null);
        FileBox.Text = path;
        FileBox.ToolTip = path;
        ErrorText.Text = "";
        ScopeForm.Visibility = Visibility.Collapsed;
        _planning = false;
        ImportText.Text = FolderNote(path);
        if (string.IsNullOrWhiteSpace(NameBox.Text)) NameBox.Text = Catalog.FolderName(path);
        if ((_existing is null && !_iconTouched) || ExeMode.IsChecked == true)
        {
            (_builtinId, _builtinColor) = (IconLibrary.FolderId, IconLibrary.FolderColor);
            _loading = true;
            BuiltinMode.IsChecked = true;
            _loading = false;
        }
        UpdateIcon();
        CheckDuplicates();
    }

    private static string FolderNote(string folder) =>
        "Launcher chỉ mở thư mục này, không chép file. Máy nhân viên phải mở được đúng đường dẫn trên, kể cả chữ ổ đĩa."
        + (ToolImport.IsSameOrInside(folder, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))
            ? "\nThư mục này nằm trong tài khoản Windows của bạn, máy khác sẽ không mở được." : "");

    public Task SetFileAsync(string file)
    {
        (_picked, _folder) = (file, null);
        FileBox.Text = file;
        FileBox.ToolTip = file;
        if (string.IsNullOrWhiteSpace(NameBox.Text)) NameBox.Text = Path.GetFileNameWithoutExtension(file);

        bool canCopyFolder = Catalog.IsToolFile(file) && !Shortcut.IsShortcut(file) && ToolImport.CanCopyFolder(file, _session.AppFolder, _session.SourceFolder, _session.DataFolder);
        _loading = true;
        // Vừa đổi từ thư mục sang file thì không giữ icon thư mục đã tự chọn
        if (_existing is null && !_iconTouched) (_builtinId, _builtinColor) = (IconLibrary.FallbackId, IconLibrary.FallbackColor);
        FolderScope.IsEnabled = canCopyFolder;
        // Mặc định chỉ chép file đã chọn; chép cả thư mục dễ kéo theo nhiều file không thuộc tool
        FileScope.IsChecked = true;
        // Tool mới: ưu tiên icon của exe, shortcut; đang dùng cách đó mà đổi sang loại file khác thì về danh sách có sẵn
        if (_existing is null && !_iconTouched) (ExePath is not null && ToolIcon.ExtractFromExe(ExePath) is not null ? ExeMode : BuiltinMode).IsChecked = true;
        else if (ExePath is null && ExeMode.IsChecked == true) BuiltinMode.IsChecked = true;
        _loading = false;
        UpdateIcon();
        return PlanAsync();
    }

    private void OnScopeChanged(object sender, RoutedEventArgs e)
    {
        if (!_loading) _ = PlanAsync();
    }

    private async Task PlanAsync()
    {
        int version = ++_planVersion;
        string file = _picked!;
        bool wholeFolder = FolderScope.IsChecked == true;
        _import = null;
        _planning = true;
        SaveButton.IsEnabled = false;
        FileCheck.Text = "";
        ErrorText.Text = "";
        ImportText.Text = "Đang kiểm tra file…";
        try
        {
            (ToolImport import, string note) = await Task.Run(() => (_session.PlanImport(file, wholeFolder, _existing), ShortcutNote(file)));
            if (version != _planVersion) return;
            _import = import;
            ScopeForm.Visibility = import.CopyFrom is null ? Visibility.Collapsed : Visibility.Visible;
            ImportText.Text = import.CopyFrom is null
                ? $"File đã có ở thư mục nguồn ({import.ToolPath}), không cần chép."
                : $"Sẽ chép {import.Files.Count} file ({import.TotalBytes / 1048576.0:0.0} MB) vào {(import.TargetFolder.Length > 0 ? import.TargetFolder : "thư mục gốc")}.";
            ImportText.Text += note;
        }
        catch (Exception ex) when (ex is UserException or IOException or UnauthorizedAccessException)
        {
            if (version != _planVersion) return;
            ScopeForm.Visibility = Visibility.Visible;
            ImportText.Text = "";
            ErrorText.Text = ex.Message;
        }
        finally
        {
            if (version == _planVersion)
            {
                _planning = false;
                CheckDuplicates();
            }
        }
    }

    /// <summary>Cho admin thấy shortcut chạy gì, vì file đích không được chép theo.</summary>
    private static string ShortcutNote(string file)
    {
        if (!Shortcut.IsShortcut(file)) return "";
        if (Shortcut.Read(file) is not { Target.Length: > 0 } link) return "\nKhông đọc được đường dẫn trong shortcut này.";
        if (link.IsWeb) return $"\nShortcut mở: {link.Target}";
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return $"\nShortcut chạy: {link.Target} {link.Arguments}".TrimEnd() + (ToolImport.IsSameOrInside(link.Target, profile)
            ? "\nĐường dẫn này nằm trong tài khoản Windows của bạn, máy khác sẽ không mở được."
            : "\nChỉ chép shortcut. Máy nhân viên phải có sẵn file này ở đúng đường dẫn trên.");
    }

    private void OnIconMode(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _iconTouched = true;
        ErrorText.Text = "";
        UpdateIcon();
    }

    private void UpdateIcon()
    {
        ExeMode.IsEnabled = ExePath is not null || ExeMode.IsChecked == true;
        ExeMode.Content = "Lấy icon từ file exe hoặc shortcut" + (ExeMode.IsEnabled ? "" : " (tool này không phải loại đó)");
        IconButton.Visibility = ExeMode.IsChecked == true ? Visibility.Collapsed : Visibility.Visible;
        IconButton.Content = BuiltinMode.IsChecked == true ? "Chọn icon…" : "Chọn file…";
        if (BuiltinMode.IsChecked == true)
        {
            IconPreview.Content = ToolIcon.CreateBuiltin(IconLibrary.Get(_builtinId), _builtinColor, PreviewSize);
            IconHint.Text = "";
        }
        else if (FileMode.IsChecked == true)
        {
            BitmapSource? image = _iconImage ?? (KeepsIcon("file") ? _currentImage : null);
            IconPreview.Content = image is null ? null : ToolIcon.CreateImage(image, PreviewSize);
            IconHint.Text = "Tối đa 1 MB. Nên dùng ảnh vuông.";
        }
        else
        {
            BitmapSource? image = _picked is null && KeepsIcon("exe") && _currentImage is not null ? _currentImage
                : ExePath is { } exe ? ToolIcon.ExtractFromExe(exe) : null;
            IconPreview.Content = image is null ? null : ToolIcon.CreateImage(image, PreviewSize);
            IconHint.Text = image is null ? "File này không có icon." : "";
        }
    }

    private bool KeepsIcon(string source) => _existing?.Icon is { Length: > 0 } && string.Equals(_existing.IconSource, source, StringComparison.OrdinalIgnoreCase);

    private void OnPickIcon(object sender, RoutedEventArgs e)
    {
        if (BuiltinMode.IsChecked == true)
        {
            var picker = new IconPicker(_state.Look, NameBox.Text, _builtinId, _builtinColor) { Owner = this };
            if (picker.ShowDialog() == true) (_builtinId, _builtinColor) = (picker.IconId, picker.IconColor);
        }
        else
        {
            var dialog = new OpenFileDialog { Title = "Chọn file icon", Filter = "Icon (*.ico;*.png)|*.ico;*.png" };
            if (dialog.ShowDialog(this) == true) SetIconFile(dialog.FileName);
        }
        _iconTouched = true;
        UpdateIcon();
    }

    public void SetIconFile(string file)
    {
        if (ToolIcon.LoadUserFile(file, out string error) is { } image) (_iconFile, _iconImage) = (file, image);
        ErrorText.Text = error;
    }

    private async void OnSave(object sender, RoutedEventArgs e) => await SaveAsync();

    /// <summary>Trả về true nếu đã lưu vào bản nháp.</summary>
    public async Task<bool> SaveAsync()
    {
        if (_busy || !SaveButton.IsEnabled) return false;
        ErrorText.Text = "";
        if (_picked is not null && _import is null) return Fail("Hãy chọn lại file tool.");
        if (_picked is null && _folder is null && _existing is null) return Fail("Hãy chọn file hoặc thư mục.");
        if (string.IsNullOrWhiteSpace(NameBox.Text)) return Fail("Hãy nhập tên hiển thị.");

        ToolDoc tool = _existing?.Clone() ?? new ToolDoc { Id = AdminSession.NewId() };
        tool.Name = NameBox.Text;
        tool.TabId = TabBox.SelectedValue as string;
        if (_folder is not null) (tool.Path, tool.IsFolder) = (_folder, true);

        byte[]? newIcon = null;
        string extension = ".png";
        try
        {
            if (BuiltinMode.IsChecked == true)
            {
                (tool.IconSource, tool.Icon, tool.IconColor) = ("builtin", _builtinId, _builtinColor);
            }
            else if (FileMode.IsChecked == true)
            {
                if (_iconFile is not null)
                {
                    newIcon = File.ReadAllBytes(_iconFile);
                    extension = Path.GetExtension(_iconFile).ToLowerInvariant();
                }
                else if (!KeepsIcon("file")) return Fail("Hãy chọn file icon .ico hoặc .png.");
                (tool.IconSource, tool.IconColor) = ("file", null);
            }
            else
            {
                if (_picked is not null || !KeepsIcon("exe"))
                {
                    if (ExePath is null || ToolIcon.ExtractFromExe(ExePath) is not { } image)
                        return Fail("Không lấy được icon từ file tool. Hãy chọn cách khác.");
                    newIcon = ToolIcon.ToPng(image);
                }
                (tool.IconSource, tool.IconColor) = ("exe", null);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail(ex.Message);
        }

        if (_import is { CopyFrom: not null } big && (big.Files.Count > ManyFiles || big.TotalBytes > ManyBytes)
            && !ConfirmDialog.Ask(this, "Chép nhiều file?",
                $"Thư mục này có {big.Files.Count} file, {big.TotalBytes / 1048576.0:0} MB. Toàn bộ sẽ được chép đến máy của mọi nhân viên.\n\n{big.CopyFrom}", "Vẫn chép"))
            return false;

        _busy = true;
        Form.IsEnabled = false;
        SaveButton.Content = "Đang lưu…";
        try
        {
            ToolImport? import = _import;
            await Task.Run(() => _session.SaveTool(tool, import, newIcon, extension, _toDefaultGroup));
            _busy = false;
            if (IsLoaded) DialogResult = true;
            return true;
        }
        catch (Exception ex) when (ex is UserException or IOException or UnauthorizedAccessException)
        {
            return Fail(ex.Message);
        }
        finally
        {
            _busy = false;
            Form.IsEnabled = true;
            SaveButton.Content = "Lưu vào nháp";
        }
    }

    private bool Fail(string message)
    {
        ErrorText.Text = message;
        return false;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_busy) e.Cancel = true;
        base.OnClosing(e);
    }
}
