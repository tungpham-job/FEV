using System.IO;
using Fev.BugReport.Capture;
using Fev.BugReport.Models;
using Fev.BugReport.Services;

internal static partial class Program
{
    private static readonly (string Name, Action Run)[] RecordLookTests =
    [
        ("Cài đặt khi quay: mặc định như cũ, lưu và đọc lại được, file cài đặt cũ vẫn đọc được", RecordLookSettings),
        ("Vòng làm nổi con trỏ: viền vàng, tô nhạt dần vào trong, giữa trong suốt, ngoài vòng không đổi", RecordLookHighlight),
        ("Vòng click: trái đỏ, phải xanh, to dần và mờ dần, hết 0,5 giây thì không vẽ", RecordLookClick),
        ("Theo dõi click: ghi lúc nút vừa được bấm, giữ nút không ghi thêm, bỏ click cũ", RecordLookWatcher),
    ];

    private static void RecordLookSettings()
    {
        var fresh = new AppSettings();
        Equal((RecordCursor.Normal, false), (fresh.RecordCursor, fresh.RecordClicks));
        Equal(new RecordLook(), fresh.RecordLook);

        var folder = Path.Combine(_root, "home-look");
        var store = new SettingsStore(folder);
        store.Save(fresh with { RecordCursor = RecordCursor.Highlight, RecordClicks = true });
        var back = store.Load();
        Equal(new RecordLook(RecordCursor.Highlight, true), back.RecordLook);
        True(File.ReadAllText(Path.Combine(folder, "settings.json")).Contains("\"RecordCursor\": \"Highlight\""), "lưu bằng chữ để đọc được");

        // File cài đặt của bản cũ: không có hai mục mới thì dùng mặc định, giữ các mục khác
        File.WriteAllText(Path.Combine(folder, "settings.json"), "{ \"HotkeyRegion\": \"Ctrl+Alt+R\" }");
        File.Delete(Path.Combine(folder, "settings.json.bak"));
        var old = store.Load();
        Equal(("Ctrl+Alt+R", RecordCursor.Normal, false), (old.HotkeyRegion, old.RecordCursor, old.RecordClicks));
        Equal(3, RecordLook.CursorTexts.Length);
        Equal("Làm nổi (vòng vàng)", RecordLook.CursorTexts[(int)RecordCursor.Highlight]);
        Equal("Hiện vòng tròn khi click", RecordLook.ClickTexts[1]);
    }

    /// <summary>Khung hình nền một màu, 32 bit BGRX, dòng trên trước.</summary>
    private static byte[] Canvas(int size, byte gray)
    {
        var pixels = new byte[size * size * 4];
        Array.Fill(pixels, gray);
        return pixels;
    }

    private static (byte R, byte G, byte B) At(byte[] pixels, int size, int x, int y)
    {
        var i = (y * size + x) * 4;
        return (pixels[i + 2], pixels[i + 1], pixels[i]);
    }

    private static void RecordLookHighlight()
    {
        const int size = 80;
        var pixels = Canvas(size, 255);
        CursorPainter.Highlight(pixels, size, size, size * 4, 40, 40, radius: 20, border: 3);

        // Viền (cách tâm khoảng 18,5): vàng đặc
        Equal(CursorPainter.Ring, At(pixels, size, 40 + 18, 40));
        // Giữa (trong 40% bán kính) trong suốt: nền trắng giữ nguyên
        Equal(((byte)255, (byte)255, (byte)255), At(pixels, size, 40, 40));
        Equal(((byte)255, (byte)255, (byte)255), At(pixels, size, 40 + 7, 40));
        // Tô nhạt dần: sát viền vàng hơn ở giữa vòng
        var nearRing = At(pixels, size, 40 + 15, 40).B;
        var halfway = At(pixels, size, 40 + 11, 40).B;
        True(nearRing < halfway && halfway < 255, $"xanh dương giảm dần ra phía viền: {halfway} → {nearRing}");
        True(nearRing > 255 * (1 - CursorPainter.FillStrength) - 2, $"không tô đặc: {nearRing}");
        // Ngoài vòng không đổi
        Equal(((byte)255, (byte)255, (byte)255), At(pixels, size, 40 + 24, 40));
        Equal(((byte)255, (byte)255, (byte)255), At(pixels, size, 2, 2));

        // Sát mép khung hình: không lỗi, chỉ vẽ phần còn trong khung
        var edge = Canvas(size, 0);
        CursorPainter.Highlight(edge, size, size, size * 4, 2, 78, radius: 20, border: 3);
        Equal(CursorPainter.Ring, At(edge, size, 2 + 18, 78));
    }

    private static void RecordLookClick()
    {
        const int size = 80;
        var young = Canvas(size, 255);
        CursorPainter.Click(young, size, size, size * 4, 40, 40, radius: 24, border: 3, age: 0.1, right: false);
        var old = Canvas(size, 255);
        CursorPainter.Click(old, size, size, size * 4, 40, 40, radius: 24, border: 3, age: 0.8, right: false);
        var right = Canvas(size, 255);
        CursorPainter.Click(right, size, size, size * 4, 40, 40, radius: 24, border: 3, age: 0.1, right: true);

        // Vòng mới bấm nhỏ (30% + 7% bán kính ≈ 8,9), đỏ đậm; vòng sắp hết to gần đủ bán kính, nhạt
        var youngRing = At(young, size, 40 + 7, 40);
        True(youngRing.R > 200 && youngRing.G < 110, $"vòng mới đỏ đậm: {youngRing}");
        Equal(((byte)255, (byte)255, (byte)255), At(young, size, 40 + 20, 40));
        var oldRing = At(old, size, 40 + 19, 40);
        True(oldRing.G > youngRing.G && oldRing.G < 255, $"vòng sắp hết nhạt hơn: {oldRing}");
        Equal(((byte)255, (byte)255, (byte)255), At(old, size, 40 + 7, 40));
        var blue = At(right, size, 40 + 7, 40);
        True(blue.B > 200 && blue.R < 110, $"click phải màu xanh: {blue}");
        // Giữa vòng click không tô
        Equal(((byte)255, (byte)255, (byte)255), At(young, size, 40, 40));

        var done = Canvas(size, 255);
        CursorPainter.Click(done, size, size, size * 4, 40, 40, radius: 24, border: 3, age: 1, right: false);
        True(done.All(b => b == 255), "hết 0,5 giây thì không vẽ");
        Equal(TimeSpan.FromSeconds(0.5), CursorPainter.ClickLife);
    }

    private static void RecordLookWatcher()
    {
        (bool, bool) state = (false, false);
        var position = (10, 20);
        using var watcher = new ClickWatcher(() => state, () => position);
        watcher.Poll();
        Equal(0, watcher.Recent(TimeSpan.FromSeconds(1)).Count);
        state = (true, false);
        watcher.Poll();
        position = (99, 99);
        watcher.Poll();
        watcher.Poll();
        var clicks = watcher.Recent(TimeSpan.FromSeconds(1));
        True(clicks.Count == 1 && clicks[0] is { X: 10, Y: 20, Right: false }, "giữ nút chỉ là một click, ở chỗ vừa bấm");
        state = (false, false);
        watcher.Poll();
        state = (false, true);
        position = (5, 6);
        watcher.Poll();
        clicks = watcher.Recent(TimeSpan.FromSeconds(1));
        True(clicks.Count == 2 && clicks[1] is { X: 5, Y: 6, Right: true }, "click phải");
        System.Threading.Thread.Sleep(60);
        Equal(0, watcher.Recent(TimeSpan.FromMilliseconds(50)).Count);
    }
}
