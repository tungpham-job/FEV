using System.IO;
using System.Text;

namespace Fev.BugReport.Services;

/// <summary>Một người trong danh sách: họ tên, tên máy, bộ phận.</summary>
public sealed record Person(string Name, string Machine, string Department);

/// <summary>
/// Danh sách người dùng (cột NAME, PC, DEP) đọc từ file CSV dùng chung; người đang dùng được nhận ra theo tên máy.
/// Chỉ đọc. Không đọc được thì <see cref="Loaded"/> là false.
/// </summary>
public sealed class UserDirectory
{
    public const string DefaultPath = @"E:\EIGI\ベトナム設計センター\FEV_NameList.csv";
    /// <summary>Biến môi trường thay đường dẫn, để kiểm thử không đụng file thật.</summary>
    public const string PathVariable = "FEV_BUGREPORT_NAMELIST";
    public const string Design = "設計";
    public const string Development = "開発";
    public static string[] Departments { get; } = [Design, Development];

    private UserDirectory(IReadOnlyList<Person> people, bool loaded)
    {
        People = people;
        Loaded = loaded;
        Me = Find(System.Environment.MachineName);
    }

    public IReadOnlyList<Person> People { get; }
    public bool Loaded { get; }

    /// <summary>Người của máy đang dùng; null khi máy chưa có trong danh sách.</summary>
    public Person? Me { get; }

    public Person? Find(string machine) => People.FirstOrDefault(p => p.Machine.Equals(machine.Trim(), StringComparison.OrdinalIgnoreCase));

    public bool IsName(string name) => People.Any(p => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));

    public string[] NamesOf(string department) =>
        [.. People.Where(p => p.Department == department).Select(p => p.Name).Distinct().Order(StringComparer.CurrentCulture)];

    public static UserDirectory Load()
    {
        var path = System.Environment.GetEnvironmentVariable(PathVariable) is { Length: > 0 } other ? other : DefaultPath;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            return new UserDirectory(Parse(Decode(bytes.ToArray())), loaded: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new UserDirectory([], loaded: false);
        }
    }

    /// <summary>UTF-8; Excel lưu lại kiểu Shift-JIS thì vẫn đọc được mã máy và bộ phận.</summary>
    private static string Decode(byte[] bytes)
    {
        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('\uFEFF');
        }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(932).GetString(bytes);
        }
    }

    private static List<Person> Parse(string text)
    {
        var people = new List<Person>();
        // Dòng đầu là tên cột
        foreach (var line in text.Split('\n').Skip(1))
        {
            var cells = line.Split(',').Select(c => c.Trim().Trim('"').Trim().Normalize()).ToArray();
            if (cells.Length >= 3 && cells[0].Length > 0 && cells[1].Length > 0) people.Add(new Person(cells[0], cells[1], cells[2]));
        }
        return people;
    }
}
