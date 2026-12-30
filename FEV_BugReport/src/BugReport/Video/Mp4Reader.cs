using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Fev.BugReport.Video;

/// <summary>
/// Đọc lần lượt từng khung hình của file MP4 bằng Media Foundation có sẵn trong Windows, không cần thư viện ngoài.
/// Khung hình đưa ra là BGR 32 bit, dòng dưới cùng nằm trước (cùng thứ tự Mp4Writer cần). Chỉ dùng trên một luồng.
/// </summary>
public sealed unsafe class Mp4Reader : IDisposable
{
    private static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    private static readonly Guid SubType = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    private static readonly Guid FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");
    private static readonly Guid FrameRate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
    private static readonly Guid DefaultStride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
    private static readonly Guid VideoType = new("73646976-0000-0010-8000-00aa00389b71");
    private static readonly Guid Rgb32 = new("00000016-0000-0010-8000-00aa00389b71");
    private static readonly Guid EnableVideoProcessing = new("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d");
    private static readonly Guid Duration = new("6c990d33-bb8e-477a-8598-0d5d96fcd88a");
    private static readonly Guid DisplayAperture = new("d7388766-18fe-48c6-a177-ee894867c8c4");
    private static readonly Guid GeometricAperture = new("66758743-7e5f-400d-980a-aa8596c85696");

    private const uint FirstVideoStream = 0xFFFFFFFC;
    private const uint AllStreams = 0xFFFFFFFE;
    private const uint MediaSource = 0xFFFFFFFF;
    private const uint EndOfStream = 0x2;
    private const uint TypeChanged = 0x20;

    private readonly bool _started;
    private nint _reader;
    private int _stride;
    // Khung hình Windows trả ra được đệm lên bội số 16; phần thấy được nằm ở (_left, _top), cỡ Width x Height
    private int _codedWidth, _codedHeight, _left, _top;

    public Mp4Reader(string path)
    {
        nint attributes = 0;
        try
        {
            const int version = 0x20070;
            Check(MFStartup(version, 0));
            _started = true;
            Check(MFCreateAttributes(out attributes, 1));
            // Cho Windows tự đổi H.264 sang RGB 32 bit
            var key = EnableVideoProcessing;
            Check(((delegate* unmanaged[Stdcall]<nint, Guid*, uint, int>)Method(attributes, 21))(attributes, &key, 1));
            Check(MFCreateSourceReaderFromURL(path, attributes, out _reader));
            Check(((delegate* unmanaged[Stdcall]<nint, uint, int, int>)Method(_reader, 4))(_reader, AllStreams, 0));
            Check(((delegate* unmanaged[Stdcall]<nint, uint, int, int>)Method(_reader, 4))(_reader, FirstVideoStream, 1));
            UseRgb();
            Length = ReadDuration();
        }
        catch
        {
            Dispose();
            throw;
        }
        finally
        {
            if (attributes != 0) Marshal.Release(attributes);
        }
    }

    /// <summary>Số khung hình mỗi giây ghi trong file; không có thì 15.</summary>
    public double FramesPerSecond { get; private set; } = 15;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public TimeSpan Length { get; }

    /// <summary>Khung hình vừa đọc, Width * Height * 4 byte, dòng dưới cùng nằm trước.</summary>
    public byte[] Pixels { get; private set; } = [];

    /// <summary>Nhảy tới gần vị trí <paramref name="time"/>. Windows nhảy tới khung hình khoá ở trước, nên khung hình đọc ra có thể sớm hơn một chút.</summary>
    public void Seek(TimeSpan time)
    {
        var empty = Guid.Empty;
        // PROPVARIANT kiểu VT_I8 (20), giá trị ở byte thứ 8
        var value = stackalloc byte[24];
        new Span<byte>(value, 24).Clear();
        *(ushort*)value = 20;
        *(long*)(value + 8) = time.Ticks;
        Check(((delegate* unmanaged[Stdcall]<nint, Guid*, void*, int>)Method(_reader, 8))(_reader, &empty, value));
    }

    /// <summary>Đọc khung hình kế tiếp vào <see cref="Pixels"/>. False khi hết video.</summary>
    public bool Read(out TimeSpan time)
    {
        time = TimeSpan.Zero;
        while (true)
        {
            uint stream, flags;
            long stamp;
            nint sample;
            Check(((delegate* unmanaged[Stdcall]<nint, uint, uint, uint*, uint*, long*, nint*, int>)Method(_reader, 9))(_reader, FirstVideoStream, 0, &stream, &flags, &stamp, &sample));
            try
            {
                if ((flags & TypeChanged) != 0) UseRgb(read: true);
                if ((flags & EndOfStream) != 0) return false;
                if (sample == 0) continue;
                time = TimeSpan.FromTicks(stamp);
                CopyFrame(sample);
                return true;
            }
            finally
            {
                if (sample != 0) Marshal.Release(sample);
            }
        }
    }

    /// <summary>Khung hình vừa đọc thành ảnh WPF (dòng trên cùng nằm trước).</summary>
    public BitmapSource ToImage() => ToImage(Pixels, Width, Height);

    public static BitmapSource ToImage(byte[] bottomUp, int width, int height)
    {
        var stride = width * 4;
        var rows = new byte[stride * height];
        for (var y = 0; y < height; y++) Buffer.BlockCopy(bottomUp, (height - 1 - y) * stride, rows, y * stride, stride);
        var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, rows, stride);
        image.Freeze();
        return image;
    }

    public void Dispose()
    {
        if (_reader != 0) Marshal.Release(_reader);
        _reader = 0;
        if (_started) _ = MFShutdown();
    }

    /// <summary>Đặt kiểu ra là RGB 32 bit, rồi đọc kích thước và chiều dòng thật.</summary>
    private void UseRgb(bool read = false)
    {
        nint type = 0;
        try
        {
            if (!read)
            {
                Check(MFCreateMediaType(out type));
                var major = MajorType; var video = VideoType; var sub = SubType; var rgb = Rgb32;
                Check(((delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, int>)Method(type, 24))(type, &major, &video));
                Check(((delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, int>)Method(type, 24))(type, &sub, &rgb));
                Check(((delegate* unmanaged[Stdcall]<nint, uint, nint, nint, int>)Method(_reader, 7))(_reader, FirstVideoStream, 0, type));
                Marshal.Release(type);
                type = 0;
            }
            Check(((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Method(_reader, 6))(_reader, FirstVideoStream, &type));
            var sizeKey = FrameSize;
            ulong size;
            Check(((delegate* unmanaged[Stdcall]<nint, Guid*, ulong*, int>)Method(type, 8))(type, &sizeKey, &size));
            _codedWidth = (int)(size >> 32);
            _codedHeight = (int)(size & 0xFFFFFFFF);
            // Số khung hình mỗi giây (tử số << 32 | mẫu số); không ghi thì coi như 15 như video quay
            var rateKey = FrameRate;
            ulong rate;
            if (((delegate* unmanaged[Stdcall]<nint, Guid*, ulong*, int>)Method(type, 8))(type, &rateKey, &rate) == 0 && (rate & 0xFFFFFFFF) != 0)
                FramesPerSecond = (double)(rate >> 32) / (rate & 0xFFFFFFFF);
            var strideKey = DefaultStride;
            uint stride;
            // Không ghi chiều dòng thì RGB của Windows mặc định là dòng dưới cùng trước
            _stride = ((delegate* unmanaged[Stdcall]<nint, Guid*, uint*, int>)Method(type, 7))(type, &strideKey, &stride) == 0 ? (int)stride : -_codedWidth * 4;
            (_left, _top, Width, Height) = (0, 0, _codedWidth, _codedHeight);
            if ((Aperture(type, DisplayAperture) ?? Aperture(type, GeometricAperture)) is { } area)
            {
                _left = Math.Clamp(area.Left, 0, _codedWidth - 1);
                _top = Math.Clamp(area.Top, 0, _codedHeight - 1);
                Width = Math.Clamp(area.Width, 1, _codedWidth - _left);
                Height = Math.Clamp(area.Height, 1, _codedHeight - _top);
            }
            Pixels = new byte[Width * Height * 4];
        }
        finally
        {
            if (type != 0) Marshal.Release(type);
        }
    }

    private void CopyFrame(nint sample)
    {
        nint buffer = 0;
        Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Method(sample, 41))(sample, &buffer));
        try
        {
            byte* data;
            uint max, length;
            Check(((delegate* unmanaged[Stdcall]<nint, byte**, uint*, uint*, int>)Method(buffer, 3))(buffer, &data, &max, &length));
            try
            {
                var row = Width * 4;
                var pitch = Math.Abs(_stride);
                var stored = (int)Math.Min(_codedHeight, length / (uint)Math.Max(1, pitch));
                fixed (byte* target = Pixels)
                {
                    // Dòng thứ ty (tính từ trên) của phần thấy được
                    for (var ty = 0; ty < Height; ty++)
                    {
                        var codedRow = _top + ty;
                        var memoryRow = _stride < 0 ? _codedHeight - 1 - codedRow : codedRow;
                        if (memoryRow < 0 || memoryRow >= stored) continue;
                        Buffer.MemoryCopy(data + (long)memoryRow * pitch + _left * 4, target + (long)(Height - 1 - ty) * row, row, row);
                    }
                }
            }
            finally
            {
                _ = ((delegate* unmanaged[Stdcall]<nint, int>)Method(buffer, 4))(buffer);
            }
        }
        finally
        {
            Marshal.Release(buffer);
        }
    }

    /// <summary>Vùng thấy được (MFVideoArea: OffsetX, OffsetY dạng MFOffset 4 byte, rồi cx, cy). Null khi tệp không ghi.</summary>
    private static (int Left, int Top, int Width, int Height)? Aperture(nint type, Guid key)
    {
        var area = stackalloc byte[16];
        uint size;
        if (((delegate* unmanaged[Stdcall]<nint, Guid*, byte*, uint, uint*, int>)Method(type, 15))(type, &key, area, 16, &size) != 0 || size < 16) return null;
        // MFOffset: 2 byte phần lẻ rồi 2 byte phần nguyên
        return (*(short*)(area + 2), *(short*)(area + 6), *(int*)(area + 8), *(int*)(area + 12));
    }

    private TimeSpan ReadDuration()
    {
        var key = Duration;
        var value = stackalloc byte[24];
        new Span<byte>(value, 24).Clear();
        if (((delegate* unmanaged[Stdcall]<nint, uint, Guid*, void*, int>)Method(_reader, 12))(_reader, MediaSource, &key, value) != 0) return TimeSpan.Zero;
        return TimeSpan.FromTicks(*(long*)(value + 8));
    }

    // Số thứ tự hàm theo mfobjects.h và mfreadwrite.h, tính cả 3 hàm của IUnknown
    private static void* Method(nint item, int slot) => (*(void***)item)[slot];

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    [DllImport("mfplat.dll")] private static extern int MFStartup(int version, int flags);
    [DllImport("mfplat.dll")] private static extern int MFShutdown();
    [DllImport("mfplat.dll")] private static extern int MFCreateAttributes(out nint attributes, uint size);
    [DllImport("mfplat.dll")] private static extern int MFCreateMediaType(out nint type);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] private static extern int MFCreateSourceReaderFromURL(string url, nint attributes, out nint reader);
}
