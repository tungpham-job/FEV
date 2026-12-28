using System.Globalization;
using System.IO;
using System.Windows.Media.Imaging;
using Fev.BugReport.Capture;
using Fev.BugReport.Models;

namespace Fev.BugReport.Services;

/// <summary>
/// Các ảnh PNG trong một thư mục. Thứ tự người dùng xếp nằm trong order.json; ảnh chưa có trong đó
/// (vừa chụp, hoặc file thứ tự hỏng) đứng sau, theo thời điểm chụp.
/// </summary>
public static class ShotStore
{
    private const string OrderFile = "order.json";

    public static List<Shot> List(string folder) => [.. Paths(folder).Select(p => new Shot(p))];

    /// <summary>Ghi thứ tự ảnh của thư mục. File không còn thì tự bị bỏ qua khi đọc.</summary>
    public static void SaveOrder(string folder, IEnumerable<Shot> shots) => SaveNames(folder, shots.Select(s => Path.GetFileName(s.Path)));

    /// <summary>Đưa các ảnh vừa chép vào xuống cuối thư mục, theo đúng thứ tự được đưa vào.</summary>
    public static void Append(string folder, IReadOnlyList<Shot> added)
    {
        var names = added.Select(s => Path.GetFileName(s.Path)).ToList();
        var others = Paths(folder).Select(Path.GetFileName).Where(n => !names.Contains(n!, StringComparer.OrdinalIgnoreCase));
        SaveNames(folder, others.Concat(names)!);
    }

    private static List<string> Paths(string folder)
    {
        if (!Directory.Exists(folder)) return [];
        var rank = ReadOrder(folder);
        // OrderBy giữ nguyên thứ tự của các ảnh cùng hạng, nên ảnh chưa xếp vẫn theo thời điểm chụp
        // File đi kèm video (ảnh chèn <tên>.img1.png) có thêm phần đuôi sau dấu chấm, không phải ảnh của danh sách
        return [.. Directory.EnumerateFiles(folder, "*.png").Where(p => !Path.GetFileNameWithoutExtension(p).Contains('.')).Order(StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => rank.TryGetValue(Path.GetFileName(p), out var i) ? i : int.MaxValue)];
    }

    private static Dictionary<string, int> ReadOrder(string folder)
    {
        var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var path = Path.Combine(folder, OrderFile);
        if (!File.Exists(path) && !File.Exists(path + ".bak")) return rank;
        try
        {
            foreach (var name in JsonFile.Read<string[]>(path)) rank.TryAdd(name ?? "", rank.Count);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            // Mất thứ tự thì ảnh về lại thứ tự chụp, không mất ảnh nào
        }
        return rank;
    }

    private static void SaveNames(string folder, IEnumerable<string> names)
    {
        if (string.IsNullOrEmpty(folder)) return;
        Directory.CreateDirectory(folder);
        JsonFile.Write(Path.Combine(folder, OrderFile), names.ToArray());
    }

    /// <summary>
    /// Ghi ra file tạm rồi đổi tên, nên không bao giờ để lại file dở dang. Ảnh PNG được đặt tên sau cùng,
    /// vì danh sách tìm theo PNG: khi thấy ảnh thì video và phần kèm theo đã có đủ.
    /// </summary>
    public static Shot Add(string folder, BitmapSource image, DateTime now, RecordedVideo? video = null)
    {
        Directory.CreateDirectory(folder);
        var temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
        var tempVideo = temp + "v";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                encoder.Save(stream);
                stream.Flush(flushToDisk: true);
            }
            if (video is not null) File.Copy(video.Path, tempVideo);
            while (true)
            {
                var path = Path.Combine(folder, now.ToString(Shot.TimeFormat, CultureInfo.InvariantCulture) + ".png");
                var videoPath = Path.ChangeExtension(path, ".mp4");
                if (File.Exists(path) || File.Exists(videoPath))
                {
                    now = now.AddMilliseconds(1);
                    continue;
                }
                try
                {
                    if (video is not null)
                    {
                        File.Move(tempVideo, videoPath);
                        JsonFile.Write(Path.ChangeExtension(path, ".json"), new ShotDocument("", ShotState.Empty, [], VideoSeconds: video.Length.TotalSeconds));
                    }
                    File.Move(temp, path);
                    return new Shot(path);
                }
                catch (IOException) when (video is null && File.Exists(path))
                {
                    now = now.AddMilliseconds(1);
                }
                catch when (video is not null)
                {
                    foreach (var file in new[] { videoPath, Path.ChangeExtension(path, ".json") }) TryDelete(file);
                    throw;
                }
            }
        }
        catch
        {
            TryDelete(temp);
            TryDelete(tempVideo);
            throw;
        }
    }
    /// <summary>
    /// Chép ảnh và phần sửa sang thư mục khác, giữ thời điểm chụp. Phần sửa được chép trước,
    /// nên không có lúc nào ảnh nằm ở nơi mới mà thiếu vùng che.
    /// </summary>
    public static Shot Copy(Shot shot, string folder)
    {
        Directory.CreateDirectory(folder);
        var time = shot.Taken;
        string path;
        while (true)
        {
            path = Path.Combine(folder, time.ToString(Shot.TimeFormat, CultureInfo.InvariantCulture) + ".png");
            if (!File.Exists(path) && !File.Exists(Path.ChangeExtension(path, ".json")) && !File.Exists(Path.ChangeExtension(path, ".mp4"))) break;
            time = time.AddMilliseconds(1);
        }
        var temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
        var edit = Path.ChangeExtension(path, ".json");
        var video = Path.ChangeExtension(path, ".mp4");
        try
        {
            File.Copy(shot.Path, temp);
            if (shot.IsVideo)
            {
                File.Copy(shot.VideoPath, video);
                // Video đã sửa: chép kèm bản gốc và phần sửa để nơi mới vẫn sửa tiếp được
                foreach (var suffix in Video.VideoEditor.CompanionSuffixes(shot.VideoPath))
                {
                    var from = Video.VideoEditor.Companion(shot.VideoPath, suffix);
                    if (File.Exists(from)) File.Copy(from, Video.VideoEditor.Companion(video, suffix));
                }
            }
            // Ghi từ bộ nhớ chứ không chép file, vì file chính có thể hỏng và phần sửa đã được đọc từ bản .bak
            if (!shot.EditUnreadable) shot.SaveEdit(edit);
            else File.WriteAllText(edit, "");
            File.Move(temp, path);
            return new Shot(path);
        }
        catch
        {
            TryDelete(temp);
            TryDelete(edit);
            TryDelete(video);
            foreach (var suffix in Video.VideoEditor.CompanionSuffixes(video)) TryDelete(Video.VideoEditor.Companion(video, suffix));
            throw;
        }
    }

    /// <summary>Xoá hẳn ảnh trước rồi mới tới phần sửa, để nếu dở dang thì ảnh còn lại vẫn có vùng che.</summary>
    public static void Delete(Shot shot)
    {
        File.Delete(shot.Path);
        File.Delete(shot.EditPath);
        File.Delete(shot.EditPath + ".bak");
        File.Delete(shot.EditPath + ".tmp");
        if (!shot.IsVideo) return;
        // Trình phát vừa đóng có thể còn giữ file trong chốc lát
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Delete(shot.VideoPath);
                foreach (var suffix in Video.VideoEditor.CompanionSuffixes(shot.VideoPath)) File.Delete(Video.VideoEditor.Companion(shot.VideoPath, suffix));
                Video.VideoEditor.DeleteEdit(shot.VideoPath);
                Video.VideoEditor.DeleteDraft(shot.VideoPath);
                return;
            }
            catch (IOException) when (attempt < 20)
            {
                Thread.Sleep(50);
            }
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
