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
    // Bốn mục dưới đọc từ đĩa, có thể là ổ mạng: xem ReadCurrentAsync
    private string? _currentExe;
    private BitmapSource? _currentExeImage;
    private BitmapSource? _currentImage;
    /// <summary>File hiện tại của tool ở chỗ tìm thấy đầu tiên, để hộp chọn file mở đúng thư mục.</summary>
    private string? _found;
    private bool _reading;
    /// <summary>Lý do trùng của file vừa chọn; tính cùng lúc kiểm tra file vì có thể phải đọc ổ mạng.</summary>
    private string? _sameFile;

    /// <summary>Ổ trên máy đọc xong trong chừng này, nên cửa sổ hiện ra đã đủ thông tin.</summary>
    private static readonly TimeSpan Instant = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan ReadLimit = TimeSpan.FromSeconds(8);

    /// <summary>Kiểm tra file có hay không; tách ra để thử được trường hợp ổ mạng chậm.</summary>
    public static Func<string, bool> FileExists { get; set; } = File.Exists;

    /// <summary>Xong khi đã đọc xong các file của tool đang sửa, hoặc đã thôi chờ.</summary>
    public Task Reading { get; private set; } = Task.CompletedTask;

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
    /// <summary>File vừa chọn nằm ngoài ổ C và được giữ ở đó.</summary>
    private bool _keepRemote;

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
        if (existing is { Remote: true })
        {
            RemoteForm.Visibility = Visibility.Visible;
            RemoteKeep.IsChecked = true;
            ImportText.Text = RemoteNote;
        }
        _loading = false;
        if (existing is not null) Reading = ReadCurrentAsync(existing, current);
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
        FileCheck.Text = _picked is null ? _session.FindSameFile(tool, null) ?? "" : _import is null && !_keepRemote ? "" : _sameFile ?? "";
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
        CurrentPath.Text = Path.Combine(_session.AppFolder, existing.Path ?? "");
    }

    private sealed record CurrentFiles(string? Note, string? Exe, BitmapSource? ExeImage, BitmapSource? Icon, string? Found, ProgramInfo? Program);

    private const string RemoteNote = "Máy nhân viên phải đọc được đường dẫn này.";
    private const int MaxFolderFiles = 2000;

    /// <summary>Chương trình ở ngoài ổ C mà tool sẽ chạy, và cỡ thư mục chứa nó.</summary>
    private sealed record ProgramInfo(bool CanCopyFolder, string Summary, bool TooBig);

    /// <summary>Null nếu tool không chạy chương trình nào ở ngoài ổ C. Đọc đĩa, gọi ở luồng khác.</summary>
    private static ProgramInfo? ReadProgram(string file)
    {
        string program = file;
        if (Shortcut.IsShortcut(file))
        {
            if (Shortcut.Read(file) is not { IsWeb: false, Target.Length: > 0 } link || !Path.IsPathFullyQualified(link.Target)
                || Directory.Exists(link.Target)) return null;
            program = link.Target;
        }
        if (!WorkCopy.IsOutside(program) || Catalog.IsDocument(program) || Shortcut.IsShortcut(program)) return null;
        if (!ToolImport.CanCopyFolder(program)) return new(false, "Không chép cả thư mục được ở vị trí này.", false);

        string folder = Path.GetDirectoryName(Path.GetFullPath(program))!;
        int count = 0;
        long bytes = 0;
        try
        {
            foreach (FileInfo info in new DirectoryInfo(folder).EnumerateFiles("*", ToolImport.AllFiles))
            {
                (count, bytes) = (count + 1, bytes + info.Length);
                // Đủ để cảnh báo, không đếm tiếp
                if (count > MaxFolderFiles || bytes > ManyBytes) break;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(true, $"Chưa đọc được hết thư mục {folder}.", true);
        }
        return count > MaxFolderFiles || bytes > ManyBytes
            ? new(true, $"{folder} lớn hơn 200 MB hoặc 2.000 file: lần mở đầu sẽ lâu.", true)
            : new(true, $"{folder} · {count} file, {bytes / 1048576.0:0.#} MB", false);
    }

    private void ShowProgram(ProgramInfo? program, bool wholeFolder)
    {
        WhatForm.Visibility = program is null ? Visibility.Collapsed : Visibility.Visible;
        if (program is null) return;
        WhatFolder.IsEnabled = program.CanCopyFolder;
        (wholeFolder && program.CanCopyFolder ? WhatFolder : WhatFile).IsChecked = true;
        WhatText.Text = program.Summary;
        WhatText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, program.TooBig ? "Warn" : "Muted");
    }

    private void OnRemoteChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        // Tool đang giữ ở ổ mạng chuyển sang chép một bản: kiểm tra chính file đó
        if (_picked is null && _existing is { Remote: true, Path: { } path })
        {
            if (RemoteCopy.IsChecked == true) _ = SetFileAsync(path, keepRemote: false);
        }
        else if (_picked is not null) _ = PlanAsync();
    }

    /// <summary>Đọc file của tool đang sửa ở luồng khác, để mất ổ mạng không làm cửa sổ đứng.</summary>
    private async Task ReadCurrentAsync(ToolDoc existing, CatalogTool? current)
    {
        bool isFolder = existing.IsFolder == true;
        string installed = Path.Combine(_session.AppFolder, existing.Path ?? ""), source = _session.SourceFolder;
        string[] icons = current is { IconSource: not IconSource.Builtin } && Path.GetFileName(current.Icon ?? "") is { Length: > 0 } name
            ? [.. _state.IconFolders.Select(f => Path.Combine(f, name))] : [];
        string? file = _currentFile;
        Func<string, bool> exists = FileExists;
        bool readProgram = !isFolder && file is not null && (existing.Remote == true || Shortcut.IsShortcut(file));

        Task<CurrentFiles> read = Task.Run(() =>
        {
            BitmapSource? icon = icons.Where(exists).Select(ToolIcon.LoadFile).FirstOrDefault(i => i is not null);
            if (isFolder) return new CurrentFiles(null, null, null, icon, null, null);
            bool here = exists(installed), known = file is not null && exists(file);
            string note = here ? ""
                : known && !file!.Equals(installed, StringComparison.OrdinalIgnoreCase) ? "Chưa có trên máy này; file đang ở bản nháp hoặc thư mục nguồn."
                : "Không tìm thấy file trên máy này.";
            string? exe = known ? file : current is { IsFolder: false } ? Catalog.ResolveToolPath(source, existing.Path) : null;
            if (exe is not null && (!ToolIcon.HasIcon(exe) || !exists(exe))) exe = null;
            string? found = here ? installed : new[] { Path.Combine(source, existing.Path ?? ""), file }.OfType<string>().FirstOrDefault(exists);
            ProgramInfo? program = readProgram && known ? ReadProgram(file!) : null;
            return new CurrentFiles(note, exe, exe is null ? null : ToolIcon.ExtractFromExe(exe), icon, found, program);
        });

        _reading = true;
        try
        {
            if (Task.WaitAny([read], Instant) < 0 && !isFolder) CurrentNote.Text = "Đang đọc file…";
            CurrentFiles files = await read.WaitAsync(ReadLimit);
            _reading = false;
            if (files.Note is not null) CurrentNote.Text = files.Note;
            (_currentExe, _currentExeImage, _currentImage, _found) = (files.Exe, files.ExeImage, files.Icon, files.Found);
            if (_picked is null && _folder is null) ShowProgram(files.Program, existing.CopyFolder ?? true);
        }
        catch (TimeoutException)
        {
            _reading = false;
            if (!isFolder) CurrentNote.Text = "Ổ mạng không trả lời nên chưa đọc được file.";
        }
        UpdateIcon();
    }

    /// <summary>Icon của file hiện tại đã lấy sẵn; file vừa chọn thì lấy lúc này.</summary>
    private BitmapSource? ExeImage(string exe) => exe == _currentExe ? _currentExeImage : ToolIcon.ExtractFromExe(exe);

    /// <summary>Thư mục mà hộp chọn file, thư mục mở ra, và file được chọn sẵn: theo lựa chọn mới nhất,
    /// chưa chọn gì thì theo tool đang sửa. Trống khi thêm tool mới.</summary>
    public (string Folder, string FileName) PickStart()
    {
        if (_picked is not null) return (Path.GetDirectoryName(_picked) ?? "", Path.GetFileName(_picked));
        if (_folder is not null) return (_folder, "");
        if (_existing?.Path is not { Length: > 0 } path) return ("", "");
        if (_existing.IsFolder == true) return (path, "");
        string file = _found ?? Path.Combine(_session.AppFolder, path);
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
        if (folder.Length > 0 && Reachable(folder)) (dialog.InitialDirectory, dialog.FileName) = (folder, name);
        if (dialog.ShowDialog(this) == true) _ = SetFileAsync(dialog.FileName);
    }

    private void OnPickFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Chọn thư mục" };
        if (PickStart().Folder is { Length: > 0 } current && Reachable(current)) dialog.InitialDirectory = current;
        if (dialog.ShowDialog(this) == true) SetFolder(dialog.FolderName);
    }

    /// <summary>Không chờ lâu: ổ mạng mất thì hộp chọn mở ở chỗ mặc định của Windows.</summary>
    private static bool Reachable(string folder)
    {
        Task<bool> check = Task.Run(() => Directory.Exists(folder));
        return Task.WaitAny([check], TimeSpan.FromSeconds(1)) == 0 && check.Result;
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
        (_folder, _picked, _import, _keepRemote) = (path, null, null, false);
        RemoteForm.Visibility = WhatForm.Visibility = Visibility.Collapsed;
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

    public Task SetFileAsync(string file) => SetFileAsync(file, keepRemote: true);

    private Task SetFileAsync(string file, bool keepRemote)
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
        // File ngoài ổ C mà không nằm trong thư mục ứng dụng hay nguồn thì mặc định giữ ở đó
        bool outside = WorkCopy.IsOutside(file) && !ToolImport.IsSameOrInside(file, Path.GetFullPath(_session.AppFolder))
            && !ToolImport.IsSameOrInside(file, Path.GetFullPath(_session.SourceFolder));
        RemoteForm.Visibility = outside ? Visibility.Visible : Visibility.Collapsed;
        (keepRemote ? RemoteKeep : RemoteCopy).IsChecked = true;
        WhatForm.Visibility = Visibility.Collapsed;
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
        _keepRemote = false;
        bool keep = RemoteForm.Visibility == Visibility.Visible && RemoteKeep.IsChecked == true;
        if (keep) ScopeForm.Visibility = Visibility.Collapsed;
        _planning = true;
        SaveButton.IsEnabled = false;
        FileCheck.Text = "";
        ErrorText.Text = "";
        ImportText.Text = "Đang kiểm tra file…";
        try
        {
            ToolDoc edited = _existing?.Clone() ?? new ToolDoc { Id = "" };
            edited.IsFolder = null;
            if (keep)
            {
                (bool found, string? duplicate, ProgramInfo? program) = await Task.Run(() =>
                {
                    edited.Path = file;
                    return (File.Exists(file), _session.FindSameFile(edited, null), ReadProgram(file));
                });
                if (version != _planVersion) return;
                if (!found || Catalog.CheckFile(file) is null) throw new UserException(found ? $"Chỉ dùng được các loại file: {Catalog.ToolTypes}." : "Không tìm thấy file đã chọn.");
                (_keepRemote, _sameFile) = (true, duplicate);
                ImportText.Text = RemoteNote;
                ShowProgram(program, _existing?.CopyFolder ?? true);
                return;
            }
            (ToolImport import, string? same, string note, ProgramInfo? target) = await Task.Run(() =>
            {
                ToolImport plan = _session.PlanImport(file, wholeFolder, _existing);
                // Chỉ chép shortcut vào bộ tool; chương trình nó trỏ đến ở ổ mạng thì máy nhân viên vẫn phải tải về
                return (plan, _session.FindSameFile(edited, plan), ShortcutNote(file), Shortcut.IsShortcut(file) ? ReadProgram(file) : null);
            });
            if (version != _planVersion) return;
            (_import, _sameFile) = (import, same);
            ShowProgram(target, _existing?.CopyFolder ?? true);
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
            : WorkCopy.IsOutside(link.Target) ? "\nKhi mở, máy nhân viên tải file đích về rồi chạy bản sao."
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
                : ExePath is { } exe ? ExeImage(exe) : null;
            IconPreview.Content = image is null ? null : ToolIcon.CreateImage(image, PreviewSize);
            IconHint.Text = image is null && !_reading ? "File này không có icon." : "";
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
        if (_picked is not null && _import is null && !_keepRemote) return Fail("Hãy chọn lại file tool.");
        if (_picked is null && _folder is null && _existing is null) return Fail("Hãy chọn file hoặc thư mục.");
        if (string.IsNullOrWhiteSpace(NameBox.Text)) return Fail("Hãy nhập tên hiển thị.");

        ToolDoc tool = _existing?.Clone() ?? new ToolDoc { Id = AdminSession.NewId() };
        tool.Name = NameBox.Text;
        tool.TabId = TabBox.SelectedValue as string;
        if (_folder is not null) (tool.Path, tool.IsFolder, tool.Remote) = (_folder, true, null);
        else if (_keepRemote) (tool.Path, tool.IsFolder, tool.Remote) = (Path.GetFullPath(_picked!), null, true);
        // Không có mục chọn thì giữ giá trị cũ, trừ khi vừa đổi file
        if (WhatForm.Visibility == Visibility.Visible) tool.CopyFolder = WhatFolder.IsChecked == true;
        else if (_picked is not null || _folder is not null) tool.CopyFolder = null;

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
                    if (ExePath is null || ExeImage(ExePath) is not { } image)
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
