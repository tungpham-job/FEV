using System.Globalization;
using System.IO;
using System.Text.Json;
using Fev.BugReport.Models;

namespace Fev.BugReport.Services;

/// <summary>Kho báo cáo: mỗi lỗi một thư mục &lt;gốc&gt;\bugs\BUG-001 chứa report.json (sau này thêm ảnh).</summary>
public sealed class BugStore
{
    private const string Prefix = "BUG-";
    private const string FileName = "report.json";
    private const string OrderFile = "order.json";
    private readonly string _root;
    private readonly string _bugs;
    private readonly string _deleted;

    /// <summary>
    /// Mở kho và thử ghi ngay, để báo lỗi sớm khi đường dẫn sai hoặc không có quyền.
    /// <paramref name="readOnly"/>: chỉ đọc (báo cáo trên thư mục dùng chung khi liệt kê, xem, xuất Excel, tải về):
    /// không tạo thư mục, không thử ghi, nên không đổi gì trên đó và người chỉ có quyền đọc vẫn đọc được.
    /// </summary>
    public BugStore(string root, bool readOnly = false)
    {
        if (!Path.IsPathFullyQualified(root))
            throw new IOException("Đường dẫn phải đầy đủ, ví dụ D:\\BugReport hoặc \\\\server\\QA\\BugReport");
        _root = root;
        _bugs = Path.Combine(root, "bugs");
        _deleted = Path.Combine(root, "deleted");
        if (readOnly) return;
        Directory.CreateDirectory(_bugs);
        using var probe = new FileStream(Path.Combine(_bugs, $".probe-{Guid.NewGuid():N}"), FileMode.CreateNew,
            FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
    }

    public string FolderOf(string id) => Path.Combine(_bugs, id);
    public string ImagesOf(string id) => Path.Combine(FolderOf(id), "images");

    /// <summary>
    /// Đọc mọi mục theo thứ tự người dùng đã kéo thả (bugs\order.json). Mục chưa có trong thứ tự đứng cuối,
    /// theo thứ tự tạo. Mục hỏng được bỏ qua và ghi vào <paramref name="broken"/>.
    /// </summary>
    public List<BugItem> LoadAll(out List<string> broken)
    {
        var items = new List<BugItem>();
        broken = [];
        // Kho chỉ đọc có thể chưa có thư mục bugs (báo cáo không có mục nào)
        if (!Directory.Exists(_bugs)) return items;
        foreach (var folder in Directory.EnumerateDirectories(_bugs, Prefix + "*"))
        {
            try
            {
                items.Add(JsonFile.Read<BugItem>(Path.Combine(folder, FileName)));
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                broken.Add(Path.GetFileName(folder));
            }
        }
        var rank = ReadOrder();
        return [.. items.OrderBy(b => rank.TryGetValue(b.Id, out var i) ? i : int.MaxValue).ThenBy(b => NumberOf(b.Id))];
    }

    /// <summary>
    /// Tạo báo cáo nháp với mã chưa ai dùng. FileMode.CreateNew chỉ cho một máy tạo được file,
    /// nên hai tester dùng chung thư mục không nhận trùng mã.
    /// </summary>
    public BugItem Create(DateTimeOffset now, EnvironmentSnapshot environment)
    {
        // Tính cả báo cáo đã xoá, để mã cũ đã gửi cho người khác không trỏ sang lỗi mới
        var folders = Directory.EnumerateDirectories(_bugs, Prefix + "*");
        if (Directory.Exists(_deleted)) folders = folders.Concat(Directory.EnumerateDirectories(_deleted, Prefix + "*"));
        var number = folders
            .Select(d => NumberOf(Path.GetFileName(d))).DefaultIfEmpty(0).Max();
        while (true)
        {
            number++;
            var item = new BugItem
            {
                Id = Prefix + number.ToString("000", CultureInfo.InvariantCulture),
                CreatedAt = now,
                Environment = environment,
            };
            Directory.CreateDirectory(FolderOf(item.Id));
            var path = Path.Combine(FolderOf(item.Id), FileName);
            FileStream stream;
            try
            {
                stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            }
            catch (IOException) when (File.Exists(path))
            {
                continue;
            }
            using (stream)
            {
                stream.Write(JsonFile.ToBytes(item));
                stream.Flush(flushToDisk: true);
            }
            return item;
        }
    }

    /// <summary>Bỏ báo cáo vừa tạo dở, chỉ dùng khi việc tạo không hoàn tất.</summary>
    public void Discard(BugItem item) => Directory.Delete(FolderOf(item.Id), recursive: true);

    /// <summary>Xoá báo cáo khỏi danh sách: chuyển cả thư mục sang &lt;gốc&gt;\deleted, không xoá file nào.</summary>
    public void Remove(BugItem item)
    {
        Directory.CreateDirectory(_deleted);
        Move(FolderOf(item.Id), Path.Combine(_deleted, item.Id));
    }

    public void Restore(BugItem item) => Move(Path.Combine(_deleted, item.Id), FolderOf(item.Id));

    /// <summary>
    /// Nhận một mục chép từ thư mục khác (báo cáo tải về). Trùng mã với mục đang có hoặc đã xoá thì đặt mã mới
    /// và sửa mã trong report.json. Trả về mã thư mục trên máy.
    /// </summary>
    public string Import(string folder)
    {
        var id = Path.GetFileName(folder);
        if (Directory.Exists(FolderOf(id)) || Directory.Exists(Path.Combine(_deleted, id)))
        {
            var folders = Directory.EnumerateDirectories(_bugs, Prefix + "*");
            if (Directory.Exists(_deleted)) folders = folders.Concat(Directory.EnumerateDirectories(_deleted, Prefix + "*"));
            id = Prefix + (folders.Select(d => NumberOf(Path.GetFileName(d))).DefaultIfEmpty(0).Max() + 1).ToString("000", CultureInfo.InvariantCulture);
        }
        SharedReports.CopyTree(folder, FolderOf(id));
        if (id != Path.GetFileName(folder))
        {
            var path = Path.Combine(FolderOf(id), FileName);
            var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllBytes(path))!;
            node["Id"] = id;
            File.WriteAllText(path, node.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            File.Delete(path + ".bak");
        }
        return id;
    }

    /// <summary>Xoá hẳn một mục đã lưu lên thư mục dùng chung. Ảnh vừa đóng có thể còn bị giữ trong chốc lát, nên thử lại vài lần.</summary>
    public void Delete(BugItem item)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (Directory.Exists(FolderOf(item.Id))) Directory.Delete(FolderOf(item.Id), recursive: true);
                return;
            }
            catch (Exception ex) when (attempt < 10 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(50);
            }
        }
    }

    /// <summary>Ảnh xem trước hoặc phần mềm diệt virus có thể đang mở file trong chốc lát, nên thử lại vài lần.</summary>
    private static void Move(string from, string to)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Move(from, to);
                return;
            }
            catch (Exception ex) when (attempt < 10 && ex is IOException or UnauthorizedAccessException && Directory.Exists(from) && !Directory.Exists(to))
            {
                Thread.Sleep(50);
            }
        }
    }

    public void Save(BugItem item) => JsonFile.Write(Path.Combine(FolderOf(item.Id), FileName), item);

    /// <summary>Thông tin chung của báo cáo, nằm ở thư mục gốc; null khi chưa có.</summary>
    public ReportInfo? LoadInfo()
    {
        var path = Path.Combine(_root, FileName);
        return File.Exists(path) || File.Exists(path + ".bak") ? JsonFile.Read<ReportInfo>(path) : null;
    }

    public void SaveInfo(ReportInfo info) => JsonFile.Write(Path.Combine(_root, FileName), info);

    /// <summary>Ghi thứ tự danh sách lỗi; Excel xuất sheet theo thứ tự này.</summary>
    public void SaveOrder(IEnumerable<BugItem> items) => JsonFile.Write(Path.Combine(_bugs, OrderFile), items.Select(b => b.Id).ToArray());

    private Dictionary<string, int> ReadOrder()
    {
        var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var path = Path.Combine(_bugs, OrderFile);
        if (!File.Exists(path) && !File.Exists(path + ".bak")) return rank;
        try
        {
            foreach (var id in JsonFile.Read<string[]>(path)) rank.TryAdd(id ?? "", rank.Count);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // Mất thứ tự thì về lại mới nhất trước, không mất lỗi nào
        }
        return rank;
    }

    private static int NumberOf(string id) =>
        id.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) &&
        int.TryParse(id.AsSpan(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
}
