using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using Fev.BugReport.Models;
using Fev.BugReport.Capture;

namespace Fev.BugReport.Video;

/// <summary>Một đoạn cần đưa vào video mới: file MP4 và khoảng thời gian [Start, End) trong file đó.</summary>
public sealed record RenderPiece(string Path, TimeSpan Start, TimeSpan End);

/// <summary>Video vừa dựng: khung hình đầu (làm ảnh đại diện), độ dài và kích thước.</summary>
public sealed record RenderedVideo(BitmapSource FirstFrame, TimeSpan Length, int Width, int Height);

/// <summary>
/// Dựng một video MP4 mới từ nhiều đoạn của các video khác: cắt đoạn, nối liền nhau.
/// Video khác cỡ được đặt giữa khung bằng video lớn nhất, phần thừa là nền xám.
/// Ghi ra file tạm rồi mới đổi tên, nên lỗi hay bấm dừng giữa chừng thì không để lại file dở.
/// </summary>
public static class VideoRenderer
{
    public const int FramesPerSecond = 15;
    /// <summary>Màu nền xám quanh video nhỏ hơn khung (B, G, R).</summary>
    public static readonly (byte B, byte G, byte R) Background = (0x90, 0x88, 0x80);

    /// <summary>Cỡ khung video dựng ra: lớn nhất trong các video nguồn, cạnh chẵn để H.264 nhận.</summary>
    public static (int Width, int Height) CanvasSize(IEnumerable<string> paths)
    {
        int width = 0, height = 0;
        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            using var probe = new Mp4Reader(path);
            width = Math.Max(width, probe.Width);
            height = Math.Max(height, probe.Height);
        }
        return (Math.Max(ScreenRecorder.SmallestSide, width + (width & 1)), Math.Max(ScreenRecorder.SmallestSide, height + (height & 1)));
    }

    /// <summary>
    /// Khung hình tại thời điểm <paramref name="time"/> (tính trên video dựng ra), đặt giữa khung dựng như khi lưu, chưa có chú thích.
    /// Dùng để vẽ chú thích lên khung hình đang dừng.
    /// </summary>
    public static (byte[] Pixels, int Width, int Height) FrameAt(IReadOnlyList<RenderPiece> pieces, TimeSpan time, int rotation = 0)
    {
        var (pixels, width, height) = FrameAtUnturned(pieces, time);
        if (Turn.Normalize(rotation) == 0) return (pixels, width, height);
        var (ow, oh) = Turn.Size(width, height, rotation);
        var turned = new byte[pixels.Length];
        Turn.Pixels(pixels, width, height, turned, rotation);
        return (turned, ow, oh);
    }

    /// <summary>
    /// Số khung hình mỗi giây và bitrate khi dựng: Nhỏ gọn là 15 khung, 1–6 Mbps (như video quay);
    /// Giữ như file gốc là số khung lớn nhất của các video nguồn (15–60), bitrate theo độ phân giải (2–40 Mbps).
    /// </summary>
    public static (int Fps, int Bits) Encoding(IEnumerable<string> paths, int width, int height, Models.ExportQuality quality)
    {
        if (quality == Models.ExportQuality.Compact)
            return (FramesPerSecond, Math.Clamp((int)(width * (long)height * FramesPerSecond / 8), 1_000_000, 6_000_000));
        var fps = FramesPerSecond;
        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            using var probe = new Mp4Reader(path);
            fps = Math.Max(fps, (int)Math.Round(probe.FramesPerSecond));
        }
        fps = Math.Clamp(fps, FramesPerSecond, 60);
        return (fps, (int)Math.Clamp(width * (long)height * fps * 0.12, 2_000_000, 40_000_000));
    }

    private static (byte[] Pixels, int Width, int Height) FrameAtUnturned(IReadOnlyList<RenderPiece> pieces, TimeSpan time)
    {
        var (width, height) = CanvasSize(pieces.Select(p => p.Path));
        var canvas = new byte[width * height * 4];
        Fill(canvas, width, height);
        var start = TimeSpan.Zero;
        foreach (var piece in pieces)
        {
            var length = piece.End > piece.Start ? piece.End - piece.Start : TimeSpan.Zero;
            if (time < start + length || piece == pieces[^1])
            {
                var at = piece.Start + (time - start);
                using var reader = new Mp4Reader(piece.Path);
                if (at > TimeSpan.Zero) reader.Seek(at);
                var have = false;
                while (reader.Read(out var frameTime))
                {
                    if (have && frameTime > at) break;
                    Place(reader.Pixels, reader.Width, reader.Height, canvas, width, height, (width - reader.Width) / 2, (height - reader.Height) / 2);
                    have = true;
                    if (frameTime >= at) break;
                }
                break;
            }
            start += length;
        }
        return (canvas, width, height);
    }

    /// <param name="notes">Chú thích theo thời gian (tính trên video dựng ra); có chú thích thì phải gọi trên luồng STA.</param>
    /// <param name="imageOf">Đọc ảnh chèn theo tên phần đuôi.</param>
    /// <param name="quality">Nhỏ gọn hay giữ như file gốc (số khung hình, bitrate). Video dựng ra không có tiếng.</param>
    /// <param name="rotation">Xoay cả video theo chiều kim đồng hồ (0, 90, 180, 270); chú thích tính trên khung đã xoay.</param>
    public static RenderedVideo Render(IReadOnlyList<RenderPiece> pieces, string output, Action<double>? progress = null, CancellationToken cancel = default,
        IReadOnlyList<VideoNote>? notes = null, Func<string, BitmapSource?>? imageOf = null,
        Models.ExportQuality quality = Models.ExportQuality.Compact, int rotation = 0)
    {
        if (pieces.Count == 0) throw new ArgumentException("Không có đoạn video nào để dựng", nameof(pieces));
        var (sourceWidth, sourceHeight) = CanvasSize(pieces.Select(p => p.Path));
        rotation = Turn.Normalize(rotation);
        var (width, height) = Turn.Size(sourceWidth, sourceHeight, rotation);
        notes ??= [];
        var images = new Dictionary<string, BitmapSource?>();
        BitmapSource? Image(string name) => images.TryGetValue(name, out var found) ? found : images[name] = imageOf?.Invoke(name);
        // Khung có chú thích được vẽ vào bản sao, để khung nguồn giữ sạch cho các khung sau
        var marked = new byte[width * height * 4];
        var markedHandle = GCHandle.Alloc(marked, GCHandleType.Pinned);
        // Khung nguồn đặt giữa khung chưa xoay; xoay thì chép sang khung đã xoay rồi mới phủ chú thích
        var turned = new byte[width * height * 4];
        var turnedHandle = GCHandle.Alloc(turned, GCHandleType.Pinned);
        NoteOverlay.Layer? layer = null;
        var layerKey = "";
        var total = pieces.Sum(p => Math.Max(0, (p.End - p.Start).Ticks));
        var (fps, bits) = Encoding(pieces.Select(p => p.Path), width, height, quality);
        var frameTicks = TimeSpan.TicksPerSecond / fps;

        var folder = Path.GetDirectoryName(Path.GetFullPath(output))!;
        // Media Foundation chọn kiểu file theo đuôi, nên file tạm cũng phải là .mp4
        var temp = Path.Combine(folder, $".render_{Guid.NewGuid():N}.mp4");
        var canvas = new byte[sourceWidth * sourceHeight * 4];
        var handle = GCHandle.Alloc(canvas, GCHandleType.Pinned);
        // Khung đưa vào bộ ghi: chính khung nguồn khi không xoay, còn lại là bản đã xoay
        var frame = rotation == 0 ? canvas : turned;
        var frameHandle = rotation == 0 ? handle : turnedHandle;
        BitmapSource? first = null;
        long written = 0;
        try
        {
            using (var writer = new Mp4Writer(temp, width, height, fps, bits))
            {
                long done = 0;
                foreach (var piece in pieces)
                {
                    if (piece.End <= piece.Start) continue;
                    using var reader = new Mp4Reader(piece.Path);
                    Fill(canvas, sourceWidth, sourceHeight);
                    var x0 = (sourceWidth - reader.Width) / 2;
                    var y0 = (sourceHeight - reader.Height) / 2;
                    if (piece.Start > TimeSpan.Zero) reader.Seek(piece.Start);
                    // Mỗi khung hình ra cách nhau đúng 1/fps giây và lấy khung nguồn mới nhất không muộn hơn mốc đó.
                    // Nhảy vị trí rơi về khung hình khoá ở trước, nên các khung sớm hơn điểm bắt đầu chỉ được đọc qua.
                    var more = reader.Read(out var time);
                    var last = time;
                    var have = false;
                    // Đếm theo số khung (1/fps giây không chia hết cho đơn vị thời gian, cộng dồn sẽ dư khung)
                    var count = (long)Math.Round((piece.End - piece.Start).Ticks * (double)fps / TimeSpan.TicksPerSecond);
                    for (var k = 0L; k < count; k++)
                    {
                        var next = piece.Start.Ticks + k * TimeSpan.TicksPerSecond / fps;
                        cancel.ThrowIfCancellationRequested();
                        while (more && time.Ticks <= next)
                        {
                            Place(reader.Pixels, reader.Width, reader.Height, canvas, sourceWidth, sourceHeight, x0, y0);
                            have = true;
                            last = time;
                            more = reader.Read(out time);
                        }
                        if (!have)
                        {
                            // Video bắt đầu muộn hơn điểm cắt một chút: dùng luôn khung đầu tiên
                            if (!more) break;
                            Place(reader.Pixels, reader.Width, reader.Height, canvas, sourceWidth, sourceHeight, x0, y0);
                            have = true;
                        }
                        // Hết khung nguồn thì dừng ở cuối khung cuối, không kéo dài hình đứng yên
                        if (!more && next >= last.Ticks + frameTicks) break;
                        if (rotation != 0) Turn.Pixels(canvas, sourceWidth, sourceHeight, turned, rotation);
                        var at = TimeSpan.FromTicks(written * TimeSpan.TicksPerSecond / fps);
                        var shown = notes.Count == 0 ? [] : notes.Where(n => n.IsShownAt(at)).ToList();
                        if (shown.Count == 0) Emit(writer, frameHandle, frame, ref written, frameTicks, fps, ref first, width, height);
                        else
                        {
                            // Nhóm chú thích hay độ đậm (lúc hiện dần, mờ dần) đổi thì mới vẽ lại lớp phủ
                            var key = NoteOverlay.KeyAt(shown, at);
                            if (key != layerKey || layer is null)
                            {
                                layer = NoteOverlay.Build(shown, width, height, Image, at);
                                layerKey = key;
                            }
                            Buffer.BlockCopy(frame, 0, marked, 0, frame.Length);
                            NoteOverlay.Apply(layer, marked);
                            Emit(writer, markedHandle, marked, ref written, frameTicks, fps, ref first, width, height);
                        }
                        done += frameTicks;
                        progress?.Invoke(Math.Min(1, (double)done / Math.Max(1, total)));
                    }
                }
                if (written == 0) throw new InvalidOperationException("Các đoạn đã chọn không có khung hình nào");
                writer.Finish();
            }
            File.Move(temp, output, overwrite: true);
            progress?.Invoke(1);
            return new RenderedVideo(first!, TimeSpan.FromTicks(written * TimeSpan.TicksPerSecond / fps), width, height);
        }
        catch
        {
            try { File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
        finally
        {
            handle.Free();
            markedHandle.Free();
            turnedHandle.Free();
        }
    }

    private static void Emit(Mp4Writer writer, GCHandle handle, byte[] canvas, ref long written, long frameTicks, int fps, ref BitmapSource? first, int width, int height)
    {
        writer.Write(handle.AddrOfPinnedObject(), canvas.Length, written * TimeSpan.TicksPerSecond / fps, frameTicks);
        first ??= Mp4Reader.ToImage(canvas, width, height);
        written++;
    }

    private static void Fill(byte[] canvas, int width, int height)
    {
        for (var i = 0; i < width * height * 4; i += 4)
        {
            canvas[i] = Background.B;
            canvas[i + 1] = Background.G;
            canvas[i + 2] = Background.R;
            canvas[i + 3] = 255;
        }
    }

    /// <summary>Đặt khung nguồn vào giữa khung ra (cả hai đều dòng dưới cùng trước).</summary>
    private static void Place(byte[] source, int sw, int sh, byte[] canvas, int width, int height, int x0, int y0)
    {
        if (sw == width && sh == height)
        {
            Buffer.BlockCopy(source, 0, canvas, 0, canvas.Length);
            return;
        }
        // Dòng dưới cùng trước: đặt giữa theo chiều dọc thì phần đệm dưới bằng phần đệm trên (lệch tối đa 1 dòng)
        var bottom = height - sh - y0;
        for (var y = 0; y < sh; y++)
            Buffer.BlockCopy(source, y * sw * 4, canvas, ((bottom + y) * width + x0) * 4, sw * 4);
    }
}
