using System.IO;
using System.Text.Json.Serialization;

namespace FuruToolLauncher.Core;

/// <summary>
/// Một tool trong giao diện yêu thích. Tool công ty chỉ lưu ID, phần còn lại lấy từ danh mục;
/// tool cá nhân lưu đủ thông tin và mở file tại chỗ.
/// </summary>
/// <param name="IconSource">Cách người dùng đã chọn icon: "file" hoặc "exe".</param>
/// <param name="Icon">Tên file trong thư mục icon cá nhân; null thì dùng icon mặc định.</param>
/// <param name="IsFolder">Mục này là một thư mục.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Skip)]
public sealed record FavoriteItem(
    string Id,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Name = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Path = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? IconSource = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Icon = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool IsFolder = false)
{
    /// <summary>Tool do người dùng tự thêm từ máy của mình.</summary>
    [JsonIgnore]
    public bool IsOwn => Path is not null;
}

/// <summary>Cấu trúc một nhóm trong user.json.</summary>
public sealed class FavoriteGroupDoc
{
    public string? Name { get; set; }
    public List<FavoriteItem?>? Tools { get; set; }
}

public sealed class FavoriteGroup(string name)
{
    internal readonly List<FavoriteItem> List = [];

    /// <summary>Chỉ để nhận ra nhóm khi launcher đang chạy, không lưu vào file.</summary>
    public string Id { get; } = Guid.NewGuid().ToString("N");
    public string Name { get; internal set; } = name;
    public IReadOnlyList<FavoriteItem> Items => List;
}

/// <summary>Các nhóm của tab ★. Luôn có ít nhất một nhóm, mỗi tool chỉ nằm trong một nhóm.</summary>
public sealed class Favorites
{
    public const int MaxGroupName = 30;
    private const string DefaultGroup = "Chung";
    private const string AllowedDrive = @"C:\";

    private readonly List<FavoriteGroup> _groups = [new(DefaultGroup)];

    public IReadOnlyList<FavoriteGroup> Groups => _groups;
    public IEnumerable<FavoriteItem> Items => _groups.SelectMany(g => g.Items);

    public FavoriteItem? Find(string id) => Items.FirstOrDefault(i => i.Id == id);
    public FavoriteGroup? GroupOf(string id) => _groups.FirstOrDefault(g => g.Items.Any(i => i.Id == id));

    /// <summary>Đường dẫn đầy đủ; null nếu không nằm trong ổ C hoặc không phải loại file dùng được.</summary>
    public static string? CheckPath(string? path)
    {
        if (!System.IO.Path.IsPathFullyQualified(path ?? "")) return null;
        try
        {
            string full = System.IO.Path.GetFullPath(path!);
            return full.StartsWith(AllowedDrive, StringComparison.OrdinalIgnoreCase) && Catalog.IsToolFile(full) ? full : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>Đọc từ user.json. Mục sai lẻ bị bỏ qua và ghi vào log.</summary>
    internal void Load(IEnumerable<FavoriteGroupDoc?> docs)
    {
        _groups.Clear();
        var ids = new HashSet<string>();
        foreach (FavoriteGroupDoc doc in docs.OfType<FavoriteGroupDoc>())
        {
            var group = new FavoriteGroup(string.IsNullOrWhiteSpace(doc.Name) ? DefaultGroup : Catalog.CleanName(doc.Name));
            foreach (FavoriteItem item in (doc.Tools ?? []).OfType<FavoriteItem>())
            {
                if (string.IsNullOrWhiteSpace(item.Id) || (item.IsOwn && ((item.IsFolder ? Catalog.CheckFolder(item.Path) : CheckPath(item.Path)) is null || string.IsNullOrWhiteSpace(item.Name))))
                    Log.Write($"Bỏ qua tool yêu thích không hợp lệ: {item.Id} {item.Name} ({item.Path})");
                else if (ids.Add(item.Id))
                    // Icon chỉ được là tên file, để không đọc hay xóa nhầm file ở nơi khác
                    group.List.Add((item.Icon is not null && System.IO.Path.GetFileName(item.Icon) != item.Icon ? item with { Icon = null } : item) is var kept && kept.Name is not null
                        ? kept with { Name = Catalog.CleanName(kept.Name) } : kept);
            }
            _groups.Add(group);
        }
        if (_groups.Count == 0) _groups.Add(new FavoriteGroup(DefaultGroup));
    }

    internal List<FavoriteGroupDoc> ToDocs() => [.. _groups.Select(g => new FavoriteGroupDoc { Name = g.Name, Tools = [.. g.Items] })];

    /// <summary>Ghim tool công ty vào nhóm đầu tiên, hoặc bỏ ghim.</summary>
    public void Toggle(string toolId)
    {
        if (!Remove(toolId)) _groups[0].List.Add(new FavoriteItem(toolId));
    }

    public bool Remove(string id) => _groups.Any(g => g.List.RemoveAll(i => i.Id == id) > 0);

    /// <summary>Thêm hoặc sửa. Đổi nhóm thì tool nằm cuối nhóm mới, cùng nhóm thì giữ nguyên vị trí.</summary>
    public void Put(FavoriteItem item, string groupId)
    {
        FavoriteGroup group = GetGroup(groupId);
        int index = group.List.FindIndex(i => i.Id == item.Id);
        if (index >= 0)
        {
            group.List[index] = item;
            return;
        }
        Remove(item.Id);
        group.List.Add(item);
    }

    /// <summary>Đổi chỗ hai tool trong cùng một nhóm.</summary>
    public void Swap(string id, string otherId)
    {
        if (GroupOf(id) is not { } group) return;
        int a = group.List.FindIndex(i => i.Id == id), b = group.List.FindIndex(i => i.Id == otherId);
        if (b >= 0) (group.List[a], group.List[b]) = (group.List[b], group.List[a]);
    }

    /// <param name="id">null khi thêm nhóm mới.</param>
    /// <exception cref="UserException">Tên trống hoặc trùng.</exception>
    public FavoriteGroup SaveGroup(string? id, string name)
    {
        name = Catalog.CleanName(name);
        if (name.Length == 0) throw new UserException("Hãy nhập tên nhóm.");
        if (_groups.Any(g => g.Id != id && g.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) throw new UserException("Đã có nhóm tên này.");
        if (id is not null)
        {
            FavoriteGroup existing = GetGroup(id);
            existing.Name = name;
            return existing;
        }
        var group = new FavoriteGroup(name);
        _groups.Add(group);
        return group;
    }

    public void MoveGroup(string id, int delta)
    {
        int index = _groups.IndexOf(GetGroup(id)), target = index + delta;
        if (target >= 0 && target < _groups.Count) (_groups[index], _groups[target]) = (_groups[target], _groups[index]);
    }

    /// <summary>Xóa nhóm cùng các tool trong nhóm; file gốc không bị đụng đến.</summary>
    public void DeleteGroup(string id)
    {
        if (_groups.Count > 1) _groups.Remove(GetGroup(id));
    }

    private FavoriteGroup GetGroup(string id) => _groups.First(g => g.Id == id);
}
