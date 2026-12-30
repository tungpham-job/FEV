using System.Globalization;
using System.IO;
using System.Text;
using Fev.BugReport.Models;

namespace Fev.BugReport.Services;

/// <summary>Một mục cần chép lên: mã thư mục và thư mục trên máy.</summary>
public sealed record UploadItem(string Id, string Folder);

/// <summary>
/// Thư mục dùng chung: Reports\&lt;Id&gt;\ chứa report.json và bugs\ (cùng cấu trúc với báo cáo trên máy), Log\ chứa nhật ký,
/// Delete\ chứa báo cáo đã xoá (chuyển vào, không xoá hẳn).
/// Báo cáo được chép vào thư mục tạm, kiểm tra đủ file rồi mới đổi tên thành thư mục thật,
/// nên người khác không bao giờ thấy báo cáo chép dở.
/// </summary>
public sealed class SharedReports(string root)
{
    /// <summary>Đặt biến này để chạy thử với thư mục khác, không đụng tới ổ E: thật.</summary>
    public const string RootVariable = "FEV_BUGREPORT_SHARED";

    public static string DefaultRoot =>
        System.Environment.GetEnvironmentVariable(RootVariable) is { Length: > 0 } other ? other : AppSettings.SharedRoot;

    public string Root => root;
    public string ReportsFolder => Path.Combine(root, "Reports");
    public string LogFolder => Path.Combine(root, "Log");
    public string DeleteFolder => Path.Combine(root, "Delete");

    /// <summary>
    /// Xoá báo cáo: chuyển cả thư mục báo cáo vào Delete\, không xoá hẳn. Trùng tên trong Delete thì thêm _2, _3…
    /// Trả về tên thư mục trong Delete, để hoàn tác.
    /// </summary>
    public string Delete(string id)
    {
        var folder = Path.Combine(ReportsFolder, id);
        if (id.Length == 0 || !Directory.Exists(folder)) throw new DirectoryNotFoundException($"Không còn báo cáo {id}");
        Directory.CreateDirectory(DeleteFolder);
        var name = id;
        for (var n = 2; Directory.Exists(Path.Combine(DeleteFolder, name)); n++) name = $"{id}_{n}";
        Directory.Move(folder, Path.Combine(DeleteFolder, name));
        return name;
    }

    /// <summary>Hoàn tác xoá: chuyển thư mục từ Delete\ về lại Reports\ với mã cũ.</summary>
    public void Restore(string deletedName, string id)
    {
        var target = Path.Combine(ReportsFolder, id);
        if (Directory.Exists(target)) throw new IOException($"Đã có báo cáo {id}");
        Directory.Move(Path.Combine(DeleteFolder, deletedName), target);
    }

    public bool Exists(string id) => id.Length > 0 && Directory.Exists(Path.Combine(ReportsFolder, id));

    /// <summary>Người phụ trách, Trạng thái chung của báo cáo trong thư mục này; chưa có hoặc hỏng thì mặc định (chưa phân công, Chưa xử lý).</summary>
    public static ReportTracking ReadTracking(string reportFolder)
    {
        var path = Path.Combine(reportFolder, ReportTracking.FileName);
        if (!File.Exists(path) && !File.Exists(path + ".bak")) return new ReportTracking();
        try
        {
            return JsonFile.Read<ReportTracking>(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return new ReportTracking();
        }
    }

    /// <summary>Người phụ trách, Trạng thái chung hiện tại của báo cáo có mã này.</summary>
    public ReportTracking TrackingOf(string id) => ReadTracking(Path.Combine(ReportsFolder, id));

    /// <summary>Ghi Người phụ trách, Trạng thái chung của một báo cáo (chỉ file status.json, không đụng nội dung báo cáo).</summary>
    public void WriteTracking(string id, ReportTracking tracking)
    {
        var folder = Path.Combine(ReportsFolder, id);
        if (id.Length == 0 || !Directory.Exists(folder)) throw new DirectoryNotFoundException($"Không còn báo cáo {id}");
        JsonFile.Write(Path.Combine(folder, ReportTracking.FileName), tracking);
    }

    /// <summary>
    /// Đọc mọi báo cáo đã lưu. Thư mục tạm (bắt đầu bằng dấu chấm) được bỏ qua; báo cáo không đọc được ghi vào <paramref name="broken"/>.
    /// Chưa có thư mục Reports thì danh sách trống; không vào được thư mục dùng chung thì báo lỗi.
    /// </summary>
    public List<SavedReportRow> List(out List<string> broken)
    {
        broken = [];
        var rows = new List<SavedReportRow>();
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException("Không truy cập được kho báo cáo");
        if (!Directory.Exists(ReportsFolder)) return rows;
        foreach (var folder in Directory.EnumerateDirectories(ReportsFolder))
        {
            var name = Path.GetFileName(folder);
            if (name.StartsWith('.')) continue;
            try
            {
                var info = JsonFile.Read<SavedReport>(Path.Combine(folder, "report.json"));
                rows.Add(new SavedReportRow(info with { Id = name }, new BugStore(folder, readOnly: true).LoadAll(out _), ReadTracking(folder)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                broken.Add(name);
            }
        }
        return rows;
    }

    /// <summary>Chép các mục của một báo cáo đã lưu về báo cáo đang sửa trên máy, giữ thứ tự. Bản trên thư mục dùng chung giữ nguyên.</summary>
    public (SavedReport Info, int Count) Download(string id, BugStore local)
    {
        var folder = Path.Combine(ReportsFolder, id);
        var info = JsonFile.Read<SavedReport>(Path.Combine(folder, "report.json")) with { Id = id };
        var shared = new BugStore(folder, readOnly: true);
        var imported = new List<string>();
        try
        {
            foreach (var item in shared.LoadAll(out _)) imported.Add(local.Import(shared.FolderOf(item.Id)));
        }
        catch
        {
            foreach (var done in imported) TryDelete(local.FolderOf(done));
            throw;
        }
        return (info, imported.Count);
    }

    /// <summary>
    /// Chép báo cáo lên. <paramref name="overwriteId"/> khác null là thay báo cáo đó (giữ nguyên mã),
    /// còn lại tạo báo cáo mới. Trả về mã báo cáo đã lưu. Lỗi thì không để lại gì và báo cáo cũ còn nguyên.
    /// </summary>
    public string Upload(SavedReport info, IReadOnlyList<UploadItem> items, string? overwriteId, string? assignee = null)
    {
        Directory.CreateDirectory(ReportsFolder);
        var temp = Path.Combine(ReportsFolder, $".tmp_{Guid.NewGuid():N}");
        try
        {
            var bugs = Path.Combine(temp, "bugs");
            Directory.CreateDirectory(bugs);
            foreach (var item in items) CopyTree(item.Folder, Path.Combine(bugs, item.Id));
            JsonFile.Write(Path.Combine(bugs, "order.json"), items.Select(i => i.Id).ToArray());
            foreach (var item in items) Verify(item.Folder, Path.Combine(bugs, item.Id));

            if (overwriteId is not null && Exists(overwriteId))
            {
                var final = Path.Combine(ReportsFolder, overwriteId);
                JsonFile.Write(Path.Combine(temp, "report.json"), info with { Id = overwriteId });
                // Lưu đè giữ nguyên Trạng thái chung; Người phụ trách theo ô ở Báo cáo đang sửa (null là giữ nguyên)
                WriteTrackingFile(temp, ReadTracking(final), assignee, info);
                var old = Path.Combine(ReportsFolder, $".old_{Guid.NewGuid():N}");
                Directory.Move(final, old);
                try
                {
                    Directory.Move(temp, final);
                }
                catch
                {
                    Directory.Move(old, final);
                    throw;
                }
                TryDelete(old);
                return overwriteId;
            }

            var id = NewId(info.SavedAt, info.Machine);
            JsonFile.Write(Path.Combine(temp, "report.json"), info with { Id = id });
            WriteTrackingFile(temp, new ReportTracking(), assignee, info);
            Directory.Move(temp, Path.Combine(ReportsFolder, id));
            return id;
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    /// <summary>Ghi status.json vào thư mục báo cáo sắp lưu: <paramref name="assignee"/> khác null thì đặt Người phụ trách theo nó.</summary>
    private static void WriteTrackingFile(string folder, ReportTracking tracking, string? assignee, SavedReport info)
    {
        if (assignee is not null && assignee.Trim() != tracking.Assignee)
            tracking = tracking with { Assignee = assignee.Trim(), ChangedBy = info.User, ChangedAt = info.SavedAt };
        // Báo cáo mới chưa phân công: không cần file, đọc vào là mặc định
        if (tracking == new ReportTracking()) return;
        JsonFile.Write(Path.Combine(folder, ReportTracking.FileName), tracking);
    }

    /// <summary>
    /// Ghi một dòng nhật ký. Mỗi máy một file (Log\&lt;tên máy&gt;.csv) ghi nối tiếp, để nhiều máy cùng ghi không giành file.
    /// CSV có BOM để mở bằng Excel không lỗi chữ. Trả về false khi không ghi được, việc chính vẫn coi là xong.
    /// <paramref name="detail"/> là cột Chi tiết (cột thứ 9); file của bản cũ có tiêu đề 8 cột vẫn được ghi tiếp.
    /// </summary>
    public bool Log(DateTimeOffset time, string machine, string user, string action, string id, string title, int count, string result, string detail = "")
    {
        try
        {
            Directory.CreateDirectory(LogFolder);
            var path = Path.Combine(LogFolder, $"{machine}.csv");
            var line = string.Join(",", new[]
            {
                time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), machine, user, action, id, title,
                count.ToString(CultureInfo.InvariantCulture), result, detail,
            }.Select(Csv)) + "\r\n";
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    var isNew = !File.Exists(path);
                    using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
                    var text = isNew ? LogHeader + "\r\n" + line : line;
                    var bytes = (isNew ? Encoding.UTF8.GetPreamble() : []).Concat(Encoding.UTF8.GetBytes(text)).ToArray();
                    stream.Write(bytes);
                    return true;
                }
                catch (IOException) when (attempt < 10)
                {
                    Thread.Sleep(50);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// Thư mục của báo cáo ở một dòng nhật ký, ở chỗ nó đang nằm bây giờ: Reports\&lt;mã&gt;; không có thì thư mục trong Delete
    /// ghi ở Chi tiết (dòng Xoá); không có nữa thì Delete\&lt;mã&gt;, &lt;mã&gt;_2… lấy bản sửa gần nhất. Không thấy thì null.
    /// Chỉ kiểm tra thư mục có hay không, không đọc gì trong đó.
    /// </summary>
    public (string Path, bool Deleted)? FolderOf(LogEntry entry)
    {
        var id = entry.ReportId.Trim();
        if (id.Length == 0 || id.StartsWith('(') || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id is "." or "..") return null;
        try
        {
            var live = Path.Combine(ReportsFolder, id);
            if (Directory.Exists(live)) return (live, false);
            const string marker = "Delete\\";
            var at = entry.Detail.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (at >= 0)
            {
                var name = entry.Detail[(at + marker.Length)..].Trim();
                if (name.Length > 0 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name is not ("." or "..")
                    && Directory.Exists(Path.Combine(DeleteFolder, name)))
                    return (Path.Combine(DeleteFolder, name), true);
            }
            if (!Directory.Exists(DeleteFolder)) return null;
            var deleted = Directory.EnumerateDirectories(DeleteFolder)
                .Where(d => Path.GetFileName(d) is var n && (n.Equals(id, StringComparison.OrdinalIgnoreCase)
                    || (n.StartsWith(id + "_", StringComparison.OrdinalIgnoreCase) && int.TryParse(n.AsSpan(id.Length + 1), out _))))
                .OrderByDescending(Directory.GetLastWriteTimeUtc)
                .FirstOrDefault();
            return deleted is null ? null : (deleted, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    public const string LogHeader = "Thời gian,Máy,Người dùng,Thao tác,Mã báo cáo,Tiêu đề,Số mục,Kết quả,Chi tiết";

    /// <summary>
    /// Đọc nhật ký của mọi máy (mọi file CSV trong Log\), gộp lại. Chỉ đọc: mở file cho phép máy khác ghi tiếp cùng lúc,
    /// không tạo thư mục hay file nào. Chưa có thư mục Log thì trống; file không đọc được ghi vào <paramref name="broken"/>,
    /// dòng hỏng (không đủ cột, sai ngày giờ) bỏ qua.
    /// </summary>
    public List<LogEntry> ReadLog(out List<string> broken)
    {
        broken = [];
        var entries = new List<LogEntry>();
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException("Không truy cập được kho báo cáo");
        if (!Directory.Exists(LogFolder)) return entries;
        foreach (var path in Directory.EnumerateFiles(LogFolder, "*.csv"))
        {
            string text;
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                text = reader.ReadToEnd();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                broken.Add(Path.GetFileName(path));
                continue;
            }
            foreach (var fields in ParseCsv(text))
            {
                if (fields.Count < 8 || fields[0] == "Thời gian") continue;
                if (!DateTime.TryParseExact(fields[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)) continue;
                _ = int.TryParse(fields[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out var count);
                entries.Add(new LogEntry(time, fields[1], fields[2], fields[3], fields[4], fields[5], count, fields[7], fields.Count > 8 ? fields[8] : ""));
            }
        }
        return entries;
    }

    /// <summary>Tách CSV thành từng dòng, từng ô; ô trong ngoặc kép có thể chứa dấu phẩy, ngoặc kép đôi, xuống dòng.</summary>
    public static List<List<string>> ParseCsv(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c != '"') cell.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = false;
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { row.Add(cell.ToString()); cell.Clear(); }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(cell.ToString());
                cell.Clear();
                if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
                row = [];
            }
            else cell.Append(c);
        }
        if (cell.Length > 0 || row.Count > 0)
        {
            row.Add(cell.ToString());
            rows.Add(row);
        }
        return rows;
    }

    private string NewId(DateTimeOffset time, string machine)
    {
        var stem = $"{time:yyyyMMdd_HHmmss}_{machine}";
        var id = stem;
        for (var n = 2; Exists(id); n++) id = $"{stem}_{n}";
        return id;
    }

    /// <summary>Chép cả thư mục, bỏ file tạm đang ghi dở.</summary>
    public static void CopyTree(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from).Where(f => !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)))
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (var folder in Directory.EnumerateDirectories(from)) CopyTree(folder, Path.Combine(to, Path.GetFileName(folder)));
    }

    /// <summary>Mỗi file trên máy phải có ở nơi chép tới, cùng kích thước. Thiếu thì dừng, không xoá gì trên máy.</summary>
    private static void Verify(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)))
        {
            var copy = Path.Combine(to, Path.GetRelativePath(from, file));
            if (!File.Exists(copy) || new FileInfo(copy).Length != new FileInfo(file).Length)
                throw new IOException($"Chép chưa đủ: {Path.GetRelativePath(from, file)}");
        }
    }

    private static void TryDelete(string folder)
    {
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Thư mục tạm bắt đầu bằng dấu chấm, danh sách bỏ qua; lần sau dọn cũng được
        }
    }

    private static string Csv(string value) =>
        value.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
}