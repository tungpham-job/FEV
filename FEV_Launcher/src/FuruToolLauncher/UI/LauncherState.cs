using System.IO;
using System.Windows.Threading;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>Một tool riêng bị trùng với một tool của nhóm mặc định.</summary>
public sealed record DuplicatePin(FavoriteItem Own, CatalogTool Default, string Reason);

/// <summary>Trạng thái dùng chung giữa launcher, icon khay và cửa sổ Thiết lập. Chỉ dùng trên luồng giao diện.</summary>
public sealed class LauncherState
{
    private static readonly TimeSpan SourceTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan NewsTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan CompareTimeout = TimeSpan.FromSeconds(60);

    private readonly DispatcherTimer _saveTimer;
    private Catalog? _preview;
    private bool _checkingNews;
    // Ổ mạng có thể treo lâu hơn thời gian chờ; chưa xong thì không mở thêm lần đọc mới
    private Task<UpdateCheck>? _sourceRead;

    public UserSettings Settings { get; }
    public string DataFolder { get; }
    public string SourceFolder { get; private set; }
    public CatalogStore Store { get; private set; }
    public AdminSession? Session { get; private set; }
    public bool IsAdmin => Session is not null;

    /// <summary>Số hàng launcher hiện được khi màn hình không đủ chỗ cho số hàng đã chọn; null nếu đủ chỗ.</summary>
    public int? FittingRows { get; set; }

    /// <summary>Màu chữ launcher đang dùng, để trang Giao diện báo chữ có dễ đọc không; null khi chưa có launcher.</summary>
    public TextLook? ShownText
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            ShownTextChanged?.Invoke();
        }
    }

    public event Action? ShownTextChanged;

    /// <summary>Lần lưu gần nhất của giao diện không thành công.</summary>
    public bool SaveFailed { get; private set; }

    /// <summary>Thay cho việc sao chép thật khi kiểm thử.</summary>
    public Func<Task<MirrorResult>>? RunUpdater { get; init; }

    /// <summary>File exe đang chạy; null khi kiểm thử.</summary>
    public string? ExePath { get; init; }

    /// <summary>Đường dẫn tương đối của launcher khi nó chạy ngay trong thư mục ứng dụng, nên được cập nhật cùng các tool.</summary>
    public string? LauncherExe => ExePath is not null && ToolImport.IsSameOrInside(ExePath, Store.AppFolder)
        ? Path.GetRelativePath(Store.AppFolder, ExePath) : null;

    /// <summary>Dùng bản launcher mới đã có trong thư mục ứng dụng; null nếu bản đang chạy không làm được.
    /// Trả về true khi launcher sắp thoát để được thay.</summary>
    public Func<Task<bool>>? InstallLauncher { get; set; }

    /// <summary>Bản mới ở thư mục nguồn, theo lần mở launcher gần nhất; null khi không có hoặc không kiểm tra được.</summary>
    public UpdateCheck? News { get; private set; }

    /// <summary>Đang sao chép từ thư mục nguồn về máy này.</summary>
    public bool IsUpdating { get; private set; }

    /// <summary>Tiến trình của lần cập nhật đang chạy; null khi chưa có báo cáo hoặc không cập nhật.</summary>
    public MirrorProgress? UpdateProgress { get; private set; }

    /// <summary>UpdateProgress vừa đổi; launcher và trang Giới thiệu cùng hiện một tiến trình.</summary>
    public event Action? UpdateProgressChanged;

    /// <summary>Ghi tiến trình của lần cập nhật đang chạy. Không cập nhật thì bỏ qua, vì báo cáo có thể đến sau khi đã xong.</summary>
    public void ReportUpdate(MirrorProgress progress)
    {
        if (!IsUpdating) return;
        UpdateProgress = progress;
        UpdateProgressChanged?.Invoke();
    }

    /// <summary>Gửi một báo cáo cho cả trạng thái chung và người gọi.</summary>
    private sealed class Both(IProgress<MirrorProgress> first, IProgress<MirrorProgress>? second) : IProgress<MirrorProgress>
    {
        public void Report(MirrorProgress value)
        {
            first.Report(value);
            second?.Report(value);
        }
    }

    /// <summary>News hoặc IsUpdating vừa đổi.</summary>
    public event Action? NewsChanged;

    public event Action? Changed;

    /// <summary>Đăng nhập hoặc đăng xuất.</summary>
    public event Action? SessionChanged;

    public LauncherState(UserSettings settings, string appFolder, string sourceFolder, string dataFolder)
    {
        Settings = settings;
        SourceFolder = sourceFolder;
        DataFolder = dataFolder;
        Store = new CatalogStore(appFolder, dataFolder);
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _saveTimer.Tick += (_, _) => FlushSave();
    }

    /// <summary>Admin thấy bản nháp, người khác thấy danh mục trên máy.</summary>
    public Catalog? Catalog => Session is null ? Store.Current : _preview ??= Session.Preview();

    public Appearance Look => Session is null
        ? Appearance.From(Settings.Appearance, Store.Current?.Appearance ?? Appearance.Default)
        : Catalog!.Appearance;

    /// <summary>Icon mới chỉ có trong bản nháp; icon vừa phát hành có thể chưa có trên máy này.</summary>
    public IReadOnlyList<string> IconFolders => Session is null
        ? [Store.IconFolder, Settings.IconFolder]
        : [Session.StagedIconFolder, Store.IconFolder, AdminSession.IconFolder(SourceFolder), Settings.IconFolder];

    /// <summary>Thông tin để hiện và mở tool yêu thích; null nếu tool công ty không còn trong danh mục
    /// hoặc đã hiện trong nhóm mặc định.</summary>
    public CatalogTool? FindFavorite(FavoriteItem item) => item.IsOwn
        ? new CatalogTool(item.Id, item.Name!, "", item.Path!, IconSource.File, item.Icon, null, item.IsFolder)
        : Catalog?.Tools.FirstOrDefault(t => t.Id == item.Id && !Catalog.DefaultTools.Contains(t));

    #region Tool riêng đã có trong nhóm mặc định

    /// <summary>Tool người dùng tự thêm mà nhóm mặc định cũng có. Trống khi đang đăng nhập admin, vì lúc đó tool riêng không hiện.</summary>
    public IReadOnlyList<DuplicatePin> DuplicatePins() => IsAdmin || Catalog is null ? []
        : [.. Settings.Favorites.Items.Where(i => i.IsOwn).Select(MatchDefault).OfType<DuplicatePin>()];

    // Cùng đường dẫn là chắc nhất, rồi đến cùng tên file (file admin thêm được chép sang chỗ khác), rồi cùng tên hiển thị
    private DuplicatePin? MatchDefault(FavoriteItem own)
    {
        IReadOnlyList<CatalogTool> defaults = Catalog!.DefaultTools;
        if (defaults.FirstOrDefault(t => Duplicates.SamePath(own.Path, t.FullPath)) is { } same) return new(own, same, "Cùng đường dẫn");
        if (!own.IsFolder && defaults.FirstOrDefault(t => !t.IsFolder && Duplicates.SameFileName(own.Path!, t.FullPath)) is { } file)
            return new(own, file, $"Cùng tên file {Path.GetFileName(own.Path)}");
        return defaults.FirstOrDefault(t => Duplicates.SameName(own.Name, t.Name)) is { } named ? new(own, named, "Cùng tên hiển thị") : null;
    }

    /// <summary>Bỏ mọi tool riêng bị trùng; phím tắt riêng chuyển sang tool mặc định nếu tool đó chưa có phím.
    /// Trả về số tool đã bỏ và có lưu được hay không.</summary>
    public (int Count, bool Saved) UnpinDuplicates()
    {
        IReadOnlyList<DuplicatePin> pins = DuplicatePins();
        foreach (DuplicatePin pin in pins)
        {
            if (Settings.ToolKeys.Remove(pin.Own.Id, out Hotkey? key) && !Settings.ToolKeys.ContainsKey(pin.Default.Id))
                Settings.ToolKeys[pin.Default.Id] = key;
            Settings.Favorites.Remove(pin.Own.Id);
        }
        bool saved = Settings.Save();
        NotifyChanged();
        ApplyToolKeys();
        return (pins.Count, saved);
    }

    #endregion

    #region Tool gần đây, phím tắt riêng

    /// <summary>Nơi đăng ký phím tắt toàn Windows; null khi kiểm thử.</summary>
    public HotkeyService? Hotkeys { get; set; }

    /// <summary>Tool để mở theo ID, kể cả tool chỉ có trong nhóm mặc định; null nếu không còn.</summary>
    public CatalogTool? FindTool(string id) => Settings.Favorites.Find(id) is { IsOwn: true } own
        ? FindFavorite(own)
        : Catalog?.Tools.FirstOrDefault(t => t.Id == id);

    /// <summary>Tool đang hiện ở tab ★ của người dùng: tool yêu thích riêng hoặc tool của nhóm mặc định.</summary>
    public bool IsFavorite(string id) => Settings.Favorites.Find(id) is { } item
        ? FindFavorite(item) is not null || Store.Current?.DefaultTools.Any(t => t.Id == id) == true
        : Store.Current?.DefaultTools.Any(t => t.Id == id) == true;

    /// <summary>Phím tắt riêng đang có hiệu lực của tool; null nếu không có.</summary>
    public Hotkey? ToolKeyOf(string id) => Settings.ToolKeys.TryGetValue(id, out Hotkey? key) && IsFavorite(id) ? key : null;

    private Dictionary<string, Hotkey> ActiveToolKeys => Settings.ToolKeys.Where(p => IsFavorite(p.Key)).ToDictionary();

    /// <summary>Đăng ký lại phím tắt riêng theo thiết lập; trả về tên các tool có phím bị ứng dụng khác chiếm.</summary>
    public IReadOnlyList<string> ApplyToolKeys() =>
        Hotkeys is null ? [] : [.. Hotkeys.SetToolKeys(ActiveToolKeys).Select(id => FindTool(id)?.Name ?? id)];

    /// <summary>Lý do không dùng được phím này cho tool; null nếu dùng được.</summary>
    public string? ToolKeyConflict(Hotkey key, string? toolId)
    {
        if (key == Settings.Hotkey) return "đang dùng để mở launcher";
        if (Settings.ToolOfKey(key) is { } other && other != toolId && IsFavorite(other)) return $"đang dùng cho tool {FindTool(other)?.Name ?? other}";
        if (key.KnownFunction is { } function) return $"bị trùng với chức năng {function}";
        if (Hotkeys is not null && !Hotkeys.IsFree(key)) return "bị trùng với phím tắt của Windows hoặc ứng dụng khác đang chạy";
        return null;
    }

    /// <summary>Đặt hoặc bỏ phím tắt riêng; chưa lưu. Phím của tool không còn trong tab ★ bị bỏ luôn.</summary>
    public void SetToolKey(string id, Hotkey? key)
    {
        foreach (string old in Settings.ToolKeys.Where(p => p.Value == key || !IsFavorite(p.Key)).Select(p => p.Key).ToList()) Settings.ToolKeys.Remove(old);
        if (key is null) Settings.ToolKeys.Remove(id);
        else Settings.ToolKeys[id] = key;
    }

    /// <summary>Bỏ phím của tool không còn trong tab ★. Chưa có danh mục thì giữ nguyên, vì chưa biết tool nào còn.</summary>
    public void PruneToolKeys()
    {
        if (Store.Current is null) return;
        foreach (string id in Settings.ToolKeys.Keys.Where(id => !IsFavorite(id)).ToList()) Settings.ToolKeys.Remove(id);
    }

    /// <summary>Ghi lại tool vừa mở thành công; không lưu được thì chỉ ghi log.</summary>
    public void RecordRecent(string id)
    {
        Settings.AddRecent(id, DateTime.Now);
        if (!Settings.Save()) Log.Write("Không lưu được danh sách tool gần đây");
    }

    /// <summary>Tối đa 10 tool mở gần đây còn trong danh mục hoặc trong yêu thích, kèm thời điểm mở.</summary>
    public IReadOnlyList<(CatalogTool Tool, DateTime At)> RecentTools() =>
        [.. Settings.Recent.Select(r => (Tool: FindTool(r.Id), r.At)).Where(r => r.Tool is not null).Select(r => (r.Tool!, r.At))];

    #endregion

    public void Refresh()
    {
        if (!Store.Refresh()) return;
        if (Session is null) Changed?.Invoke();
        // Danh mục mới vừa được chép về, từ launcher hoặc từ nơi khác
        if (News is not null) _ = CheckNewsAsync();
    }

    /// <summary>Gọi sau khi sửa bản nháp hoặc thiết lập có ảnh hưởng đến launcher.</summary>
    public void NotifyChanged()
    {
        _preview = null;
        Changed?.Invoke();
    }

    /// <summary>So từng file với thư mục nguồn; ổ mạng không phản hồi thì coi như không kết nối được.</summary>
    /// <exception cref="UserException">Danh mục ở nguồn không dùng được, hoặc không đủ an toàn để đồng bộ.</exception>
    /// <param name="progress">Nhận số file đã so.</param>
    public async Task<UpdateCheck> CheckUpdateAsync(IProgress<MirrorProgress>? progress = null)
    {
        Refresh();
        try
        {
            UpdateCheck result = await ReadSourceAsync().WaitAsync(SourceTimeout);
            return result.SourceReachable ? result with { Plan = await CompareAsync(progress) } : result;
        }
        catch (TimeoutException)
        {
            return new UpdateCheck(false, null, false);
        }
    }

    private async Task<MirrorPlan> CompareAsync(IProgress<MirrorProgress>? progress = null)
    {
        string source = SourceFolder, app = Store.AppFolder;
        try
        {
            return await Task.Run(() => FolderMirror.Compare(source, app, ExePath, progress)).WaitAsync(CompareTimeout);
        }
        catch (TimeoutException)
        {
            throw new UserException("Đọc thư mục nguồn quá lâu nên chưa kiểm tra được. Hãy thử lại sau.");
        }
    }

    private Task<UpdateCheck> ReadSourceAsync()
    {
        string source = SourceFolder;
        string? app = InstallLauncher is not null ? Store.AppFolder : null;
        string? exe = LauncherExe;
        int revision = Store.InstalledRevision;
        return _sourceRead = Task.Run(() => UpdateCheck.Run(source, revision, AppInfo.Version, app, exe));
    }

    /// <summary>Kiểm tra ngầm cho dải thông báo trên launcher; không kiểm tra được thì chỉ bỏ qua.</summary>
    public async Task CheckNewsAsync()
    {
        if (_checkingNews || _sourceRead is { IsCompleted: false }) return;
        _checkingNews = true;
        UpdateCheck? news = null;
        try
        {
            Refresh();
            UpdateCheck result = await ReadSourceAsync().WaitAsync(NewsTimeout);
            if (result.HasNews) news = result;
        }
        catch (TimeoutException)
        {
        }
        catch (Exception ex) when (ex is UserException or IOException or UnauthorizedAccessException)
        {
            Log.Write($"Không kiểm tra được bản mới: {ex.Message}");
        }
        finally
        {
            _checkingNews = false;
        }
        if (news == News) return;
        News = news;
        NewsChanged?.Invoke();
    }

    /// <summary>Sao chép mirror từ thư mục nguồn về thư mục ứng dụng, rồi kiểm tra lại dải thông báo.</summary>
    /// <param name="progress">Nhận số file đã so, rồi số file đã chép và xóa.</param>
    /// <exception cref="UserException">Không đồng bộ được, hoặc đang cập nhật rồi.</exception>
    public async Task<MirrorResult> UpdateDataAsync(IProgress<MirrorProgress>? progress = null)
    {
        if (IsUpdating) throw new UserException("Launcher đang cập nhật. Hãy đợi xong.");
        MirrorResult result;
        IsUpdating = true;
        UpdateProgress = null;
        NewsChanged?.Invoke();
        // Tạo trên luồng giao diện nên báo cáo từ luồng chép file quay về đây
        var both = new Both(new Progress<MirrorProgress>(ReportUpdate), progress);
        try
        {
            if (RunUpdater is not null) result = await RunUpdater();
            else
            {
                MirrorPlan plan = await CompareAsync(both);
                result = await Task.Run(() => FolderMirror.Run(plan, both));
            }
        }
        finally
        {
            IsUpdating = false;
            UpdateProgress = null;
            NewsChanged?.Invoke();
        }
        // Đọc danh mục mới cả khi thư mục nguồn vừa mất kết nối
        Refresh();
        await CheckNewsAsync();
        return result;
    }

    /// <summary>Bước hai của việc cập nhật: thư mục ứng dụng có launcher mới hơn thì dùng luôn.</summary>
    /// <returns>True khi launcher sắp thoát để được thay.</returns>
    public async Task<bool> InstallNewLauncherAsync() => InstallLauncher is not null && await InstallLauncher();

    #region Giao diện

    /// <summary>Admin sửa mặc định của công ty trong bản nháp, người khác sửa bản riêng. Hiện ngay, lưu sau khi ngừng kéo.</summary>
    public void SetLook(Appearance look)
    {
        if (Session is not null) Session.SetAppearance(look);
        else Settings.Appearance = look.ToDoc();
        SaveLater();
    }

    /// <summary>Luôn là thiết lập của người đang dùng, kể cả khi đăng nhập admin, nên không nằm trong bản nháp.
    /// Trả về false nếu không lưu được cho lần sau.</summary>
    public bool SetEffects(bool animations, bool acrylic)
    {
        Settings.Animations = animations;
        Settings.Acrylic = acrylic;
        bool saved = Settings.Save();
        NotifyChanged();
        return saved;
    }

    /// <summary>Admin: về giá trị ban đầu. Người khác: xóa bản riêng để dùng mặc định của công ty. Hiệu ứng thì bật lại.</summary>
    public void ResetLook()
    {
        if (!Settings.Animations || !Settings.Acrylic) SetEffects(true, true);
        if (Session is not null)
        {
            // Không tạo thay đổi trong bản nháp khi chỉ có hiệu ứng khác mặc định
            if (Look == Appearance.Default) return;
            Session.SetAppearance(Appearance.Default);
        }
        else Settings.Appearance = null;
        SaveLater();
    }

    /// <summary>Người dùng đang chỉnh kích thước ô, chữ hoặc icon: launcher hiện viền các ô một lúc.</summary>
    public event Action? SizePreview;

    public void PreviewSizes() => SizePreview?.Invoke();

    private void SaveLater()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
        NotifyChanged();
    }

    /// <summary>Ghi ngay thay đổi giao diện đang chờ, nếu có.</summary>
    public void FlushSave()
    {
        if (!_saveTimer.IsEnabled) return;
        _saveTimer.Stop();
        bool failed;
        try
        {
            if (Session is not null)
            {
                Session.Save();
                failed = false;
            }
            else failed = !Settings.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write("Không lưu được bản nháp", ex);
            failed = true;
        }
        if (failed == SaveFailed) return;
        SaveFailed = failed;
        Changed?.Invoke();
    }

    #endregion

    #region Quản trị

    /// <summary>Đọc thông tin đăng nhập; ổ mạng không phản hồi thì coi như không kết nối được.</summary>
    public async Task<LoginInfo> ReadLoginInfoAsync()
    {
        string source = SourceFolder, data = DataFolder;
        CatalogDoc? local = Store.Current?.Doc;
        try
        {
            return await Task.Run(() => AdminSession.ReadLoginInfo(source, local, data)).WaitAsync(SourceTimeout);
        }
        catch (TimeoutException)
        {
            return new LoginInfo(false, null, local, AdminPassword.IsSet(local?.Admin) ? local!.Admin : null);
        }
    }

    /// <summary>Trả về false nếu sai mật khẩu.</summary>
    public async Task<bool> LoginAsync(LoginInfo info, string password)
    {
        string app = Store.AppFolder, source = SourceFolder, data = DataFolder;
        AdminSession? session = await Task.Run(() => AdminSession.Login(info, password, app, source, data));
        if (session is null)
        {
            // Làm chậm việc dò mật khẩu
            await Task.Delay(1000);
            return false;
        }
        Open(session);
        return true;
    }

    public async Task SetupAsync(LoginInfo info, string newPassword)
    {
        string app = Store.AppFolder, source = SourceFolder, data = DataFolder;
        Open(await Task.Run(() => AdminSession.Setup(info, newPassword, app, source, data)));
    }

    private void Open(AdminSession session)
    {
        FlushSave();
        Session = session;
        NotifyChanged();
        SessionChanged?.Invoke();
    }

    /// <summary>Bản nháp vẫn được giữ trên máy này.</summary>
    public void Logout()
    {
        if (Session is null) return;
        FlushSave();
        Session.Close();
        Session = null;
        Store.Refresh();
        NotifyChanged();
        SessionChanged?.Invoke();
    }

    /// <summary>Đổi thư mục ứng dụng trên máy này. Trả về false nếu không lưu được cho lần sau.</summary>
    /// <exception cref="UserException">Thư mục không có danh mục.</exception>
    public bool ChangeAppFolder(string folder)
    {
        if (!File.Exists(AdminSession.CatalogPath(folder)))
            throw new UserException($"Thư mục này không có {Core.Catalog.LauncherFolder}\\catalog.json nên không dùng được.");
        // Phiên quản trị gắn với thư mục cũ
        Logout();
        Store = new CatalogStore(folder, DataFolder);
        Store.Refresh();
        Settings.AppFolder = folder;
        bool saved = Settings.Save();
        NotifyChanged();
        return saved;
    }

    /// <summary>
    /// Đổi thư mục nguồn và đăng xuất, vì thư mục mới có thể có mật khẩu khác.
    /// Trả về false nếu không lưu được cho lần sau.
    /// </summary>
    public bool ChangeSourceFolder(string folder)
    {
        Logout();
        SourceFolder = folder;
        Settings.SourceFolder = folder;
        return Settings.Save();
    }

    #endregion
}
