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
    private const long MaxIconBytes = 1024 * 1024;
    private const double PreviewSize = 52;
    private const int ManyFiles = 300;
    private const long ManyBytes = 200L * 1024 * 1024;

    private readonly LauncherState _state;
    private readonly AdminSession _session;
    private readonly ToolDoc? _existing;
    private readonly string? _currentExe;
    private readonly BitmapSource? _currentImage;

    private string? _picked;
    private ToolImport? _import;
    private int _planVersion;
    private string _builtinId = IconLibrary.FallbackId;
    private string _builtinColor = IconLibrary.FallbackColor;
    private string? _iconFile;
    private BitmapSource? _iconImage;
    private bool _iconTouched;
    private bool _loading = true;
    private bool _busy;

    public ToolDialog(LauncherState state, ToolDoc? existing)
    {
        _state = state;
        _session = state.Session!;
        _existing = existing;
        InitializeComponent();
        WindowLook.Apply(this);

        Heading.Text = Title = existing is null ? "Thêm tool" : "Sửa tool";
        FileBox.Text = existing?.Path ?? "";
        if (existing is not null) PickButton.Content = "Thay file…";
        NameBox.Text = existing?.Name ?? "";
        TabBox.ItemsSource = _session.Tabs;
        TabBox.SelectedValue = existing?.TabId ?? _session.Tabs[0].Id;

        CatalogTool? current = existing is null ? null : state.Catalog!.Tools.FirstOrDefault(t => t.Id == existing.Id);
        string? path = current?.FullPath;
        if (path is not null && !File.Exists(path)) path = Catalog.ResolveToolPath(_session.SourceFolder, existing!.Path);
        _currentExe = path is not null && IsExe(path) && File.Exists(path) ? path : null;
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
        (existing is null ? (UIElement)PickButton : NameBox).Focus();
    }

    private static bool IsExe(string path) => Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase);

    /// <summary>File exe để lấy icon: file vừa chọn, hoặc file hiện tại của tool.</summary>
    private string? ExePath => _picked is not null ? (IsExe(_picked) ? _picked : null) : _currentExe;

    private void OnPickFile(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Chọn file tool", Filter = "Tool (*.exe;*.bat;*.hta)|*.exe;*.bat;*.hta", DereferenceLinks = true };
        if (dialog.ShowDialog(this) == true) _ = SetFileAsync(dialog.FileName);
    }

    public Task SetFileAsync(string file)
    {
        _picked = file;
        FileBox.Text = file;
        if (string.IsNullOrWhiteSpace(NameBox.Text)) NameBox.Text = Path.GetFileNameWithoutExtension(file);

        bool canCopyFolder = Catalog.IsToolFile(file) && ToolImport.CanCopyFolder(file, _session.AppFolder, _session.SourceFolder, _session.DataFolder);
        _loading = true;
        FolderScope.IsEnabled = canCopyFolder;
        FolderScope.IsChecked = canCopyFolder;
        FileScope.IsChecked = !canCopyFolder;
        // Tool mới: ưu tiên icon của exe; đang lấy icon từ exe mà đổi sang bat, hta thì về danh sách có sẵn
        if (_existing is null && !_iconTouched) (ExePath is not null ? ExeMode : BuiltinMode).IsChecked = true;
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
        SaveButton.IsEnabled = false;
        ErrorText.Text = "";
        ImportText.Text = "Đang kiểm tra file…";
        try
        {
            ToolImport import = await Task.Run(() => _session.PlanImport(file, wholeFolder, _existing));
            if (version != _planVersion) return;
            _import = import;
            ScopeForm.Visibility = import.CopyFrom is null ? Visibility.Collapsed : Visibility.Visible;
            ImportText.Text = import.CopyFrom is null
                ? $"File đã có ở thư mục nguồn ({import.ToolPath}), không cần chép."
                : $"Sẽ chép {import.Files.Count} file ({import.TotalBytes / 1048576.0:0.0} MB) vào {(import.TargetFolder.Length > 0 ? import.TargetFolder : "thư mục gốc")}.";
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
            if (version == _planVersion) SaveButton.IsEnabled = true;
        }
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
        ExeMode.Content = "Lấy icon từ file exe của tool" + (ExeMode.IsEnabled ? "" : " (cần chọn tool là file .exe)");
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
            IconHint.Text = image is null ? "File exe này không có icon." : "";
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
        ErrorText.Text = "";
        if (Path.GetExtension(file).ToLowerInvariant() is not (".ico" or ".png")) ErrorText.Text = "Chỉ dùng được file .ico hoặc .png.";
        else if (new FileInfo(file).Length > MaxIconBytes) ErrorText.Text = "File icon lớn hơn 1 MB.";
        else if (ToolIcon.LoadFile(file) is not { } image) ErrorText.Text = "Không đọc được file icon này.";
        else (_iconFile, _iconImage) = (file, image);
    }

    private async void OnSave(object sender, RoutedEventArgs e) => await SaveAsync();

    /// <summary>Trả về true nếu đã lưu vào bản nháp.</summary>
    public async Task<bool> SaveAsync()
    {
        if (_busy || !SaveButton.IsEnabled) return false;
        ErrorText.Text = "";
        if (_picked is not null && _import is null) return Fail("Hãy chọn lại file tool.");
        if (_picked is null && _existing is null) return Fail("Hãy chọn file tool.");
        if (string.IsNullOrWhiteSpace(NameBox.Text)) return Fail("Hãy nhập tên hiển thị.");

        ToolDoc tool = _existing?.Clone() ?? new ToolDoc { Id = AdminSession.NewId() };
        tool.Name = NameBox.Text;
        tool.TabId = TabBox.SelectedValue as string;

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
                        return Fail("Không lấy được icon từ file exe. Hãy chọn cách khác.");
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
            await Task.Run(() => _session.SaveTool(tool, import, newIcon, extension));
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
