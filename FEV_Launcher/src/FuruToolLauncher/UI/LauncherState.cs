using System.IO;
using System.Windows.Threading;
using FuruToolLauncher.Core;

namespace FuruToolLauncher.UI;

/// <summary>Trạng thái dùng chung giữa launcher, icon khay và cửa sổ Thiết lập. Chỉ dùng trên luồng giao diện.</summary>
public sealed class LauncherState
{
    private static readonly TimeSpan SourceTimeout = TimeSpan.FromSeconds(8);

    private readonly DispatcherTimer _saveTimer;
    private Catalog? _preview;

    public UserSettings Settings { get; }
    public string DataFolder { get; }
    public string SourceFolder { get; private set; }
    public CatalogStore Store { get; private set; }
    public AdminSession? Session { get; private set; }
    public bool IsAdmin => Session is not null;

    /// <summary>Số hàng launcher hiện được khi màn hình không đủ chỗ cho số hàng đã chọn; null nếu đủ chỗ.</summary>
    public int? FittingRows { get; set; }

    /// <summary>Lần lưu gần nhất của giao diện không thành công.</summary>
    public bool SaveFailed { get; private set; }

    /// <summary>Chạy FDIS-Update và chờ xong; thay được khi kiểm thử.</summary>
    public Func<Task> RunUpdater { get; init; } = UpdateCheck.RunUpdaterAsync;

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
        ? new CatalogTool(item.Id, item.Name!, "", item.Path!, IconSource.File, item.Icon, null)
        : Catalog?.Tools.FirstOrDefault(t => t.Id == item.Id && !Catalog.DefaultTools.Contains(t));

    public void Refresh()
    {
        if (Store.Refresh() && Session is null) Changed?.Invoke();
    }

    /// <summary>Gọi sau khi sửa bản nháp hoặc thiết lập có ảnh hưởng đến launcher.</summary>
    public void NotifyChanged()
    {
        _preview = null;
        Changed?.Invoke();
    }

    /// <summary>So với thư mục nguồn; ổ mạng không phản hồi thì coi như không kết nối được.</summary>
    /// <exception cref="UserException">Danh mục ở nguồn không dùng được.</exception>
    public async Task<UpdateCheck> CheckUpdateAsync()
    {
        Refresh();
        string source = SourceFolder;
        int revision = Store.Current?.Revision ?? 0;
        try
        {
            return await Task.Run(() => UpdateCheck.Run(source, revision, AppInfo.Version)).WaitAsync(SourceTimeout);
        }
        catch (TimeoutException)
        {
            return new UpdateCheck(false, null, false);
        }
    }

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
