using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FuruToolLauncher.Core;

/// <summary>Thông tin cần cho đăng nhập, đọc từ thư mục nguồn và trên máy.</summary>
/// <param name="Password">Chuỗi băm dùng để kiểm tra; null khi công ty chưa đặt mật khẩu.</param>
public sealed record LoginInfo(bool SourceReachable, CatalogDoc? SourceDoc, CatalogDoc? LocalDoc, AdminDoc? Password)
{
    /// <summary>Lần đầu dùng: đọc được nguồn và chắc chắn chưa có mật khẩu ở đâu cả.</summary>
    public bool NeedsSetup => SourceReachable && Password is null;
}

/// <summary>File hoặc thư mục ở nguồn sẽ bị xóa khi phát hành.</summary>
public sealed record PendingDelete(string Path, bool IsFolder);

/// <summary>
/// Phiên làm việc của admin. Chỉ tạo được sau khi đăng nhập; mọi thay đổi nằm trong bản nháp trên máy này
/// cho đến khi phát hành.
/// </summary>
public sealed class AdminSession
{
    private sealed class DraftFile
    {
        public int BaseRevision { get; set; }
        public CatalogDoc Base { get; set; } = new();
        public CatalogDoc Draft { get; set; } = new();
        /// <summary>File mới của từng tool, theo ID tool.</summary>
        public Dictionary<string, List<string>> Staged { get; set; } = [];
        public List<PendingDelete> Deletes { get; set; } = [];
    }

    private readonly string _draftFolder;
    private DraftFile _data;
    private bool _closed;

    public string AppFolder { get; }
    public string SourceFolder { get; }
    public string DataFolder { get; }

    public CatalogDoc Draft => _data.Draft;
    public int BaseRevision => _data.BaseRevision;
    public IReadOnlyList<PendingDelete> Deletes => _data.Deletes;
    public string StagedFolder => Path.Combine(_draftFolder, "files");
    public string StagedIconFolder => Path.Combine(_draftFolder, "icons");

    /// <summary>Đang tiếp tục bản nháp chưa phát hành của lần trước.</summary>
    public bool Resumed { get; }

    public static string CatalogPath(string folder) => Path.Combine(folder, Catalog.LauncherFolder, "catalog.json");
    public static string IconFolder(string folder) => Path.Combine(folder, Catalog.LauncherFolder, "icons");

    #region Đăng nhập

    /// <summary>Có thể chờ lâu khi mất mạng, không gọi trên luồng giao diện.</summary>
    /// <exception cref="UserException">Danh mục ở nguồn bị hỏng hoặc cần launcher mới hơn.</exception>
    public static LoginInfo ReadLoginInfo(string sourceFolder, CatalogDoc? localDoc, string dataFolder)
    {
        bool reachable = Directory.Exists(sourceFolder);
        CatalogDoc? source = reachable ? ReadSource(sourceFolder) : null;
        AdminDoc? password = new[] { source?.Admin, localDoc?.Admin, ReadDraft(DraftFolder(sourceFolder, dataFolder))?.Draft.Admin }
            .FirstOrDefault(AdminPassword.IsSet);
        return new LoginInfo(reachable, source, localDoc, password);
    }

    /// <summary>Trả về null khi nguồn chưa có danh mục.</summary>
    public static CatalogDoc? ReadSource(string sourceFolder)
    {
        string path = CatalogPath(sourceFolder);
        try
        {
            return File.Exists(path) ? CatalogDoc.Parse(JsonFile.ReadShared(path)) : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            // Không coi là "chưa có", nếu không sẽ phát hành đè lên danh mục đang dùng
            throw new UserException($"Không dùng được danh mục ở thư mục nguồn: {ex.Message}");
        }
    }

    /// <summary>Trả về null nếu sai mật khẩu.</summary>
    public static AdminSession? Login(LoginInfo info, string password, string appFolder, string sourceFolder, string dataFolder) =>
        info.Password is not null && AdminPassword.Verify(password, info.Password)
            ? new AdminSession(info, appFolder, sourceFolder, dataFolder) : null;

    /// <summary>Tạo mật khẩu admin khi công ty chưa có danh mục nào.</summary>
    public static AdminSession Setup(LoginInfo info, string newPassword, string appFolder, string sourceFolder, string dataFolder)
    {
        if (!info.NeedsSetup) throw new InvalidOperationException("Đã có mật khẩu admin.");
        var session = new AdminSession(info, appFolder, sourceFolder, dataFolder);
        session.SetPassword(newPassword);
        return session;
    }

    private AdminSession(LoginInfo info, string appFolder, string sourceFolder, string dataFolder)
    {
        AppFolder = appFolder;
        SourceFolder = sourceFolder;
        DataFolder = dataFolder;
        _draftFolder = DraftFolder(sourceFolder, dataFolder);

        DraftFile? saved = ReadDraft(_draftFolder);
        if (saved is not null)
        {
            _data = saved;
            if (Changes().Count > 0)
            {
                Resumed = true;
                return;
            }
        }
        _data = NewDraft(info.SourceDoc ?? info.LocalDoc,
            info.SourceReachable ? info.SourceDoc?.Revision ?? 0 : info.LocalDoc?.Revision ?? 0);
        // Danh mục ở nguồn bị mất: coi mọi thứ máy này còn giữ là thay đổi, để phát hành lại được
        if (info is { SourceReachable: true, SourceDoc: null, LocalDoc: not null }) _data.Base = Normalize(CatalogDoc.CreateNew());
        DeleteDraftFolder();
    }

    private static DraftFile NewDraft(CatalogDoc? current, int baseRevision)
    {
        CatalogDoc start = Normalize((current ?? CatalogDoc.CreateNew()).Clone());
        return new DraftFile { BaseRevision = baseRevision, Base = start, Draft = start.Clone() };
    }

    /// <summary>Mỗi thư mục nguồn có bản nháp riêng, để dữ liệu thử không lẫn vào dữ liệu thật.</summary>
    private static string DraftFolder(string sourceFolder, string dataFolder) =>
        Path.Combine(dataFolder, "draft", PathKey(sourceFolder));

    public static string PathKey(string folder)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(Path.TrimEndingDirectorySeparator(folder).ToUpperInvariant()));
        return Convert.ToHexString(hash, 0, 4);
    }

    private static DraftFile? ReadDraft(string folder)
    {
        string path = Path.Combine(folder, "draft.json");
        try
        {
            if (!File.Exists(path)) return null;
            DraftFile? data = JsonSerializer.Deserialize<DraftFile>(File.ReadAllText(path), JsonFile.Options);
            if (data is null || data.Draft.Tabs is not { Count: > 0 }) return null;
            Normalize(data.Base);
            Normalize(data.Draft);
            return data;
        }
        catch (JsonException ex)
        {
            Log.Write("Bản nháp bị hỏng, bỏ qua", ex);
            return null;
        }
    }

    /// <summary>Đăng xuất. Bản nháp vẫn nằm trên máy.</summary>
    public void Close() => _closed = true;

    private void CheckOpen()
    {
        if (_closed) throw new InvalidOperationException("Phiên quản trị đã đóng.");
    }

    #endregion

    #region Danh mục

    /// <summary>Bỏ mục rỗng, bù ID thiếu và đánh số thứ tự lại từ 1 để so sánh được hai danh mục.</summary>
    private static CatalogDoc Normalize(CatalogDoc doc)
    {
        doc.Tabs = [.. (doc.Tabs ?? []).OfType<TabDoc>().OrderBy(t => t.Order)];
        doc.Tools = [.. (doc.Tools ?? []).OfType<ToolDoc>().OrderBy(t => t.Order)];
        foreach (TabDoc tab in doc.Tabs.OfType<TabDoc>()) if (string.IsNullOrWhiteSpace(tab.Id)) tab.Id = NewId();
        foreach (ToolDoc tool in doc.Tools.OfType<ToolDoc>()) if (string.IsNullOrWhiteSpace(tool.Id)) tool.Id = NewId();
        for (int i = 0; i < doc.Tabs.Count; i++) doc.Tabs[i]!.Order = i + 1;
        for (int i = 0; i < doc.Tools.Count; i++) doc.Tools[i]!.Order = i + 1;
        doc.DefaultGroup = [.. Catalog.DefaultGroupIds(doc)];
        return doc;
    }

    public static string NewId() => Guid.NewGuid().ToString("N");

    public IReadOnlyList<TabDoc> Tabs => [.. Draft.Tabs!.OfType<TabDoc>()];
    public IReadOnlyList<ToolDoc> Tools => [.. Draft.Tools!.OfType<ToolDoc>()];
    public ToolDoc? FindTool(string id) => Tools.FirstOrDefault(t => t.Id == id);

    /// <summary>Tool của nhóm mặc định trong tab ★, theo thứ tự hiện.</summary>
    public IReadOnlyList<ToolDoc> DefaultTools => [.. Catalog.DefaultGroupIds(Draft).Select(id => FindTool(id)!)];

    /// <summary>Danh mục nháp để xem trước; file mới lấy từ bản nháp.</summary>
    public Catalog Preview() => Catalog.FromDoc(Draft, AppFolder, path =>
        Catalog.ResolveInside(StagedFolder, path) is { } staged && File.Exists(staged) ? staged : null);

    /// <summary>Danh sách thay đổi so với bản đang phát hành.</summary>
    public IReadOnlyList<string> Changes()
    {
        CatalogDoc from = _data.Base, to = _data.Draft;
        var changes = new List<string>();
        ToolDoc[] oldTools = [.. from.Tools!.OfType<ToolDoc>()], newTools = [.. to.Tools!.OfType<ToolDoc>()];
        foreach (ToolDoc tool in newTools)
        {
            ToolDoc? old = oldTools.FirstOrDefault(t => t.Id == tool.Id);
            if (old is null) changes.Add($"Thêm tool: {tool.Name}");
            else if (!SameTool(old, tool)) changes.Add($"Sửa tool: {tool.Name}");
            else if (_data.Staged.ContainsKey(tool.Id!)) changes.Add($"Thay file của tool: {tool.Name}");
        }
        foreach (ToolDoc old in oldTools.Where(o => newTools.All(t => t.Id != o.Id)))
            changes.Add($"Xóa tool: {old.Name}");

        string[] Common(ToolDoc[] a, ToolDoc[] b) => [.. a.Where(t => b.Any(x => x.Id == t.Id)).Select(t => t.Id!)];
        if (!Common(oldTools, newTools).SequenceEqual(Common(newTools, oldTools))) changes.Add("Đổi thứ tự tool");
        if (!Catalog.DefaultGroupIds(from).SequenceEqual(Catalog.DefaultGroupIds(to))) changes.Add("Đổi nhóm mặc định của tab ★");
        if (Json(from.Tabs) != Json(to.Tabs)) changes.Add("Đổi danh sách tab");
        if (Appearance.From(from.Appearance, Appearance.Default) != Appearance.From(to.Appearance, Appearance.Default))
            changes.Add("Đổi giao diện mặc định toàn công ty");
        if (Json(from.Admin) != Json(to.Admin)) changes.Add("Đổi mật khẩu admin");
        return changes;
    }

    private static string Json(object? value) => JsonSerializer.Serialize(value, JsonFile.Options);

    private static bool SameTool(ToolDoc a, ToolDoc b)
    {
        b = b.Clone();
        b.Order = a.Order;
        return Json(a) == Json(b);
    }

    public void SetPassword(string password)
    {
        CheckOpen();
        if (password.Length < AdminPassword.MinLength) throw new UserException($"Mật khẩu cần ít nhất {AdminPassword.MinLength} ký tự.");
        Draft.Admin = AdminPassword.Create(password);
        Save();
    }

    /// <summary>Chưa ghi ra đĩa; người gọi tự gọi <see cref="Save"/> sau khi kéo thanh trượt xong.</summary>
    public void SetAppearance(Appearance look)
    {
        CheckOpen();
        AppearanceDoc doc = look.ToDoc();
        doc.Extra = Draft.Appearance?.Extra;
        Draft.Appearance = doc;
    }

    public void SaveTab(string? id, string name)
    {
        CheckOpen();
        name = Catalog.CleanName(name);
        if (name.Length == 0) throw new UserException("Hãy nhập tên tab.");
        if (Tabs.Any(t => t.Id != id && string.Equals(Catalog.CleanName(t.Name ?? ""), name, StringComparison.OrdinalIgnoreCase)))
            throw new UserException("Đã có tab trùng tên.");
        if (id is null) Draft.Tabs!.Add(new TabDoc { Id = NewId(), Name = name });
        else Tabs.Single(t => t.Id == id).Name = name;
        Save();
    }

    public bool CanDeleteTab(string id) => Tabs.Count > 1 && Tools.All(t => t.TabId != id);

    public void DeleteTab(string id)
    {
        CheckOpen();
        if (!CanDeleteTab(id)) throw new UserException("Chỉ xóa được tab không còn tool.");
        Draft.Tabs!.RemoveAll(t => t!.Id == id);
        Save();
    }

    public void MoveTab(string id, int delta)
    {
        CheckOpen();
        int i = Draft.Tabs!.FindIndex(t => t!.Id == id), j = i + delta;
        if (i < 0 || j < 0 || j >= Draft.Tabs.Count) return;
        (Draft.Tabs[i], Draft.Tabs[j]) = (Draft.Tabs[j], Draft.Tabs[i]);
        Save();
    }

    /// <summary>Đổi chỗ với tool liền kề trong cùng tab.</summary>
    public void MoveTool(string id, int delta)
    {
        CheckOpen();
        List<ToolDoc?> tools = Draft.Tools!;
        int i = tools.FindIndex(t => t!.Id == id), j = i + delta;
        if (i < 0) return;
        while (j >= 0 && j < tools.Count && tools[j]!.TabId != tools[i]!.TabId) j += delta;
        if (j < 0 || j >= tools.Count) return;
        (tools[i], tools[j]) = (tools[j], tools[i]);
        Save();
    }

    /// <summary>Thêm tool đã có trong danh mục vào cuối nhóm mặc định; tool vẫn ở tab của nó.</summary>
    public void AddToDefaultGroup(IEnumerable<string> ids)
    {
        CheckOpen();
        Draft.DefaultGroup = [.. Catalog.DefaultGroupIds(Draft).Union(ids)];
        Save();
    }

    /// <summary>Gỡ khỏi nhóm mặc định. Tool chỉ có trong nhóm này thì phải xóa hẳn bằng <see cref="DeleteTool"/>.</summary>
    public void RemoveFromDefaultGroup(string id)
    {
        CheckOpen();
        Draft.DefaultGroup = [.. Catalog.DefaultGroupIds(Draft).Where(i => i != id)];
        Save();
    }

    public void MoveInDefaultGroup(string id, int delta)
    {
        CheckOpen();
        List<string?> ids = [.. Catalog.DefaultGroupIds(Draft)];
        int i = ids.IndexOf(id), j = i + delta;
        if (i < 0 || j < 0 || j >= ids.Count) return;
        (ids[i], ids[j]) = (ids[j], ids[i]);
        Draft.DefaultGroup = ids;
        Save();
    }

    #endregion

    #region Tool và file

    /// <summary>Tính các file cần chép cho tool vừa chọn. Có thể lâu, không gọi trên luồng giao diện.</summary>
    /// <param name="existing">Tool đang được thay file; null khi thêm mới.</param>
    public ToolImport PlanImport(string pickedFile, bool wholeFolder, ToolDoc? existing)
    {
        string file = Path.GetFullPath(pickedFile);
        if (!Catalog.IsToolFile(file)) throw new UserException($"Chỉ dùng được các loại file: {Catalog.ToolTypes}.");
        if (!File.Exists(file)) throw new UserException("Không tìm thấy file đã chọn.");

        // File đã nằm trong thư mục ứng dụng hoặc thư mục nguồn thì giữ nguyên vị trí
        string? relative = RelativeTo(AppFolder, file) ?? RelativeTo(SourceFolder, file);
        bool fromSource = RelativeTo(SourceFolder, file) is not null;
        if (relative is not null)
        {
            if (ToolImport.IsSameOrInside(relative, Catalog.LauncherFolder))
                throw new UserException($"Thư mục {Catalog.LauncherFolder} dành riêng cho launcher.");
            if (!Directory.Exists(SourceFolder))
                throw new UserException("Cần kết nối được thư mục nguồn để dùng file trong thư mục ứng dụng.");
            if (fromSource || (existing is null && File.Exists(Path.Combine(SourceFolder, relative))))
                return new ToolImport(relative, null, [], Path.GetDirectoryName(relative) ?? "", 0);
        }

        string folder = Path.GetDirectoryName(file)!;
        // Shortcut trỏ đến đường dẫn đầy đủ nên các file nằm cạnh nó không cần thiết
        wholeFolder &= !Shortcut.IsShortcut(file) && ToolImport.CanCopyFolder(file, AppFolder, SourceFolder, DataFolder);
        string[] files = wholeFolder
            ? [.. Directory.EnumerateFiles(folder, "*", ToolImport.AllFiles).Select(f => Path.GetRelativePath(folder, f))]
            : [Path.GetFileName(file)];
        long bytes = files.Sum(f => new FileInfo(Path.Combine(folder, f)).Length);

        string target;
        if (relative is not null) target = Path.GetDirectoryName(relative) ?? "";
        else if (existing is not null && Path.GetDirectoryName(existing.Path) is { Length: > 0 } current
            && Catalog.ResolveInside(AppFolder, current) is not null) target = current;
        else target = NewFolderName(wholeFolder ? Path.GetFileName(folder) : Path.GetFileNameWithoutExtension(file));
        return new ToolImport(Path.Combine(target, Path.GetFileName(file)), folder, files, target, bytes);
    }

    private static string? RelativeTo(string folder, string file) =>
        ToolImport.IsSameOrInside(file, Path.GetFullPath(folder)) ? Path.GetRelativePath(folder, file) : null;

    private string NewFolderName(string wanted)
    {
        wanted = wanted.Trim().TrimEnd('.');
        if (wanted.Length == 0) wanted = "Tool";
        for (int n = 1; ; n++)
        {
            string name = n == 1 ? wanted : $"{wanted}_{n}";
            bool taken = name.Equals(Catalog.LauncherFolder, StringComparison.OrdinalIgnoreCase)
                || new[] { SourceFolder, AppFolder, StagedFolder }.Any(root => Path.Exists(Path.Combine(root, name)))
                || Tools.Any(t => t.Path is not null && ToolImport.IsSameOrInside(t.Path, name));
            if (!taken) return name;
        }
    }

    /// <summary>Lý do không dùng được tên này; null nếu chưa tool nào khác đặt.</summary>
    public string? FindSameName(string? id, string name) =>
        Tools.FirstOrDefault(t => t.Id != id && Duplicates.SameName(t.Name, name)) is { } other ? $"Đã có tool tên này ở {PlaceOf(other)}." : null;

    /// <summary>Lý do không lưu được vì file hoặc thư mục đã có trong danh mục; null nếu chưa có.</summary>
    /// <param name="import">File vừa chọn; null khi giữ nguyên file hoặc là thư mục.</param>
    public string? FindSameFile(ToolDoc tool, ToolImport? import)
    {
        bool isFolder = import is null && tool.IsFolder == true;
        string? path = import?.ToolPath ?? tool.Path;
        if (string.IsNullOrEmpty(path)) return null;
        // File chép từ ngoài vào được đặt thư mục mới, nên so nội dung. Chép cả thư mục thì file chính giống nhau chưa chắc là một tool
        string? picked = import is { CopyFrom: not null, Files.Count: 1 } ? Path.Combine(import.CopyFrom, import.Files[0]) : null;
        ToolDoc? other = Tools.FirstOrDefault(t => t.Id != tool.Id && (t.IsFolder == true) == isFolder && t.Path is not null
            && (t.Path.Equals(path, StringComparison.OrdinalIgnoreCase) || picked is not null && t.Remote != true && SameContent(picked, t.Path)));
        return other is null ? null : $"{(isFolder ? "Thư mục" : "File")} này đã có trong danh mục: \"{other.Name}\" ({PlaceOf(other)}).";
    }

    private bool SameContent(string picked, string relative)
    {
        if (!Duplicates.SameFileName(picked, relative)) return false;
        string? current = new[] { StagedFolder, AppFolder, SourceFolder }.Select(root => Path.Combine(root, relative)).FirstOrDefault(File.Exists);
        try
        {
            return current is not null && new FileInfo(current).Length == new FileInfo(picked).Length && File.ReadAllBytes(current).AsSpan().SequenceEqual(File.ReadAllBytes(picked));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private string PlaceOf(ToolDoc tool) => tool.TabId == Catalog.FavoritesTabId ? "nhóm Mặc định"
        : $"tab {Tabs.FirstOrDefault(t => t.Id == tool.TabId)?.Name}";

    /// <summary>Thêm hoặc sửa tool, chép file mới vào bản nháp. Có thể lâu, không gọi trên luồng giao diện.</summary>
    /// <param name="import">Null khi giữ nguyên file, hoặc khi tool là thư mục.</param>
    /// <param name="newIcon">Nội dung file icon mới; null khi giữ nguyên.</param>
    /// <param name="toDefaultGroup">Thêm cả vào nhóm mặc định của tab ★.</param>
    public void SaveTool(ToolDoc tool, ToolImport? import, byte[]? newIcon, string iconExtension = ".png", bool toDefaultGroup = false)
    {
        CheckOpen();
        tool = tool.Clone();
        tool.Name = tool.Name is null ? null : Catalog.CleanName(tool.Name);
        if (string.IsNullOrEmpty(tool.Name)) throw new UserException("Hãy nhập tên hiển thị.");
        if (tool.TabId != Catalog.FavoritesTabId && Tabs.All(t => t.Id != tool.TabId)) throw new UserException("Hãy chọn tab.");
        if (FindSameName(tool.Id, tool.Name) is { } sameName) throw new UserException(sameName);
        if (FindSameFile(tool, import) is { } sameFile) throw new UserException(sameFile);

        if (import is not null)
        {
            if (import.CopyFrom is not null)
            {
                Stage(tool.Id!, import);
                // Tool có sẵn từ trước vẫn là có sẵn khi chỉ thay file
                if (FindTool(tool.Id!) is null || tool.Path is null || !SameFolder(tool.Path, import.ToolPath)) tool.Managed = true;
            }
            else
            {
                Unstage(tool.Id!);
                tool.Managed = null;
            }
            tool.Path = import.ToolPath;
            tool.IsFolder = null;
            tool.Remote = null;
        }
        else if (tool.Remote == true)
        {
            // File giữ ở ổ mạng, nên bỏ file đã chép vào bản nháp nếu trước đó là bản chép
            Unstage(tool.Id!);
            tool.Managed = null;
            tool.IsFolder = null;
        }
        else if (tool.IsFolder == true)
        {
            // Thư mục được mở tại chỗ, nên bỏ file đã chép vào bản nháp nếu trước đó là file
            Unstage(tool.Id!);
            tool.Managed = null;
            tool.Remote = null;
        }
        if ((tool.IsFolder == true ? Catalog.CheckFolder(tool.Path)
            : tool.Remote == true ? Catalog.CheckFile(tool.Path) : Catalog.ResolveToolPath(AppFolder, tool.Path)) is null)
            throw new UserException("Hãy chọn file hoặc thư mục.");

        if (newIcon is not null)
        {
            // Mỗi lần đổi icon dùng tên mới, để máy nhân viên không trộn icon mới với danh mục cũ
            string name = NewId() + iconExtension;
            Directory.CreateDirectory(StagedIconFolder);
            File.WriteAllBytes(Path.Combine(StagedIconFolder, name), newIcon);
            tool.Icon = name;
        }

        int index = Draft.Tools!.FindIndex(t => t!.Id == tool.Id);
        if (index < 0) Draft.Tools.Add(tool);
        else Draft.Tools[index] = tool;
        if (toDefaultGroup) (Draft.DefaultGroup ??= []).Add(tool.Id);
        Save();
        RemoveUnusedIcons();
    }

    private static bool SameFolder(string a, string b) =>
        string.Equals(Path.GetDirectoryName(a), Path.GetDirectoryName(b), StringComparison.OrdinalIgnoreCase);

    private void Stage(string toolId, ToolImport import)
    {
        // Chép xong hết mới thay bản nháp cũ, để lỗi giữa chừng không làm mất file đã có
        string incoming = Path.Combine(_draftFolder, "incoming");
        if (Directory.Exists(incoming)) Directory.Delete(incoming, recursive: true);
        try
        {
            foreach (string file in import.Files)
            {
                string to = Path.Combine(incoming, file);
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(Path.Combine(import.CopyFrom!, file), to);
                File.SetAttributes(to, FileAttributes.Normal);
            }
            Unstage(toolId);
            var staged = new List<string>();
            foreach (string file in import.Files)
            {
                string relative = Path.Combine(import.TargetFolder, file);
                string to = Path.Combine(StagedFolder, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Move(Path.Combine(incoming, file), to, overwrite: true);
                staged.Add(relative);
            }
            _data.Staged[toolId] = staged;
        }
        finally
        {
            if (Directory.Exists(incoming)) Directory.Delete(incoming, recursive: true);
        }
    }

    private void Unstage(string toolId)
    {
        if (!_data.Staged.Remove(toolId, out List<string>? files)) return;
        foreach (string file in files.Except(StagedFiles(), StringComparer.OrdinalIgnoreCase))
        {
            string path = Path.Combine(StagedFolder, file);
            if (File.Exists(path)) File.Delete(path);
            // Dọn thư mục rỗng để tên thư mục dùng lại được
            for (string? dir = Path.GetDirectoryName(path); dir is not null && dir.Length > StagedFolder.Length; dir = Path.GetDirectoryName(dir))
            {
                if (!Directory.Exists(dir) || Directory.EnumerateFileSystemEntries(dir).Any()) break;
                Directory.Delete(dir);
            }
        }
    }

    public IReadOnlyList<string> StagedFiles() => [.. _data.Staged.Values.SelectMany(f => f).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// Phần sẽ bị xóa ở nguồn nếu gỡ tool kèm file: cả thư mục của tool, hoặc chỉ file tool khi thư mục còn tool khác.
    /// Trả về null với tool chưa từng phát hành.
    /// </summary>
    public PendingDelete? DeleteTarget(ToolDoc tool)
    {
        ToolDoc? published = _data.Base.Tools!.FirstOrDefault(t => t!.Id == tool.Id);
        if (published?.Path is null || Catalog.ResolveToolPath(SourceFolder, published.Path) is null) return null;
        string path = Path.GetRelativePath(SourceFolder, Catalog.ResolveToolPath(SourceFolder, published.Path)!);
        if (ToolImport.IsSameOrInside(path, Catalog.LauncherFolder)) return null;
        string folder = Path.GetDirectoryName(path) ?? "";
        var target = new PendingDelete(folder, true);
        if (folder.Length > 0 && !IsUsed(target, tool.Id)) return target;
        target = new PendingDelete(path, false);
        return IsUsed(target, tool.Id) ? null : target;
    }

    /// <summary>Có tool khác trong bản nháp đang dùng phần này.</summary>
    public bool IsUsed(PendingDelete target, string? exceptToolId = null) => Tools.Any(t =>
        t.Id != exceptToolId && Catalog.ResolveInside(SourceFolder, t.Path) is { } full
        && ToolImport.IsSameOrInside(full, Path.GetFullPath(Path.Combine(SourceFolder, target.Path))));

    public void DeleteTool(string id, bool deleteFiles)
    {
        CheckOpen();
        if (FindTool(id) is not { } tool) return;
        if (deleteFiles && DeleteTarget(tool) is { } target && !_data.Deletes.Contains(target)) _data.Deletes.Add(target);
        Unstage(id);
        Draft.Tools!.RemoveAll(t => t!.Id == id);
        Save();
        RemoveUnusedIcons();
    }

    #endregion

    #region Lưu nháp

    public void Save()
    {
        CheckOpen();
        Normalize(ReorderAsListed(Draft));
        JsonFile.WriteText(Path.Combine(_draftFolder, "draft.json"), JsonSerializer.Serialize(_data, JsonFile.Options));
    }

    private static CatalogDoc ReorderAsListed(CatalogDoc doc)
    {
        for (int i = 0; i < doc.Tabs!.Count; i++) doc.Tabs[i]!.Order = i;
        for (int i = 0; i < doc.Tools!.Count; i++) doc.Tools[i]!.Order = i;
        return doc;
    }

    private void RemoveUnusedIcons()
    {
        if (!Directory.Exists(StagedIconFolder)) return;
        foreach (string file in Directory.GetFiles(StagedIconFolder))
            if (Tools.All(t => t.Icon != Path.GetFileName(file))) File.Delete(file);
    }

    /// <summary>Icon của bản đang phát hành mà bản nháp không còn dùng.</summary>
    public IReadOnlyList<string> RemovedIcons() =>
        [.. _data.Base.Tools!.Where(t => t!.IconSource is "file" or "exe").Select(t => t!.Icon).OfType<string>()
            .Where(i => i.Length > 0 && Path.GetFileName(i) == i).Except(Tools.Select(t => t.Icon).OfType<string>())];

    /// <summary>Bỏ mọi thay đổi và lấy lại danh mục đang phát hành. Có thể lâu khi mất mạng.</summary>
    public void Discard()
    {
        CheckOpen();
        if (Directory.Exists(SourceFolder))
        {
            CatalogDoc? source = ReadSource(SourceFolder);
            _data = NewDraft(source, source?.Revision ?? 0);
        }
        else
        {
            _data = NewDraft(_data.Base, _data.BaseRevision);
        }
        DeleteDraftFolder();
    }

    /// <summary>Gọi sau khi phát hành thành công.</summary>
    internal void AcceptPublished(CatalogDoc published)
    {
        _data = NewDraft(published, published.Revision);
        DeleteDraftFolder();
    }

    private void DeleteDraftFolder()
    {
        try
        {
            if (Directory.Exists(_draftFolder)) Directory.Delete(_draftFolder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // File nháp có thể đang được mở để xem thử; draft.json phải mất trước để không bị dùng lại
            Log.Write("Không dọn hết được bản nháp", ex);
            try { File.Delete(Path.Combine(_draftFolder, "draft.json")); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("Không xóa được draft.json", e); }
        }
    }

    #endregion
}
