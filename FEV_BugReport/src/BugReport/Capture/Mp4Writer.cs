using System.Runtime.InteropServices;

namespace Fev.BugReport.Capture;

/// <summary>
/// Ghi file MP4 (H.264) bằng Media Foundation có sẵn trong Windows, không cần thư viện ngoài.
/// Khung hình là BGR 32 bit, dòng dưới cùng nằm trước. Chỉ dùng trên một luồng.
/// </summary>
public sealed unsafe class Mp4Writer : IDisposable
{
    private static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    private static readonly Guid SubType = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    private static readonly Guid Bitrate = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
    private static readonly Guid Interlace = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
    private static readonly Guid FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");
    private static readonly Guid FrameRate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
    private static readonly Guid PixelAspect = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
    private static readonly Guid Video = new("73646976-0000-0010-8000-00aa00389b71");
    private static readonly Guid H264 = new("34363248-0000-0010-8000-00aa00389b71");
    private static readonly Guid Rgb32 = new("00000016-0000-0010-8000-00aa00389b71");

    private readonly bool _started;
    private nint _writer;
    private uint _stream;

    public Mp4Writer(string path, int width, int height, int framesPerSecond, int bitsPerSecond)
    {
        nint output = 0, input = 0;
        try
        {
            const int version = 0x20070;
            Check(MFStartup(version, 0));
            _started = true;
            Check(MFCreateSinkWriterFromURL(path, 0, 0, out _writer));

            output = NewType(H264, width, height, framesPerSecond);
            SetNumber(output, Bitrate, (uint)bitsPerSecond);
            uint stream;
            Check(((delegate* unmanaged[Stdcall]<nint, nint, uint*, int>)Method(_writer, 3))(_writer, output, &stream));
            _stream = stream;

            input = NewType(Rgb32, width, height, framesPerSecond);
            Check(((delegate* unmanaged[Stdcall]<nint, uint, nint, nint, int>)Method(_writer, 4))(_writer, _stream, input, 0));
            Check(((delegate* unmanaged[Stdcall]<nint, int>)Method(_writer, 5))(_writer));
        }
        catch
        {
            Dispose();
            throw;
        }
        finally
        {
            Release(ref input);
            Release(ref output);
        }
    }

    /// <summary>Thêm một khung hình; thời gian tính bằng 100 nano giây như TimeSpan.Ticks.</summary>
    public void Write(nint pixels, int bytes, long time, long duration)
    {
        nint buffer = 0, sample = 0;
        try
        {
            Check(MFCreateMemoryBuffer((uint)bytes, out buffer));
            byte* target;
            Check(((delegate* unmanaged[Stdcall]<nint, byte**, uint*, uint*, int>)Method(buffer, 3))(buffer, &target, null, null));
            Buffer.MemoryCopy((void*)pixels, target, bytes, bytes);
            Check(((delegate* unmanaged[Stdcall]<nint, int>)Method(buffer, 4))(buffer));
            Check(((delegate* unmanaged[Stdcall]<nint, uint, int>)Method(buffer, 6))(buffer, (uint)bytes));

            Check(MFCreateSample(out sample));
            Check(((delegate* unmanaged[Stdcall]<nint, nint, int>)Method(sample, 42))(sample, buffer));
            Check(((delegate* unmanaged[Stdcall]<nint, long, int>)Method(sample, 36))(sample, time));
            Check(((delegate* unmanaged[Stdcall]<nint, long, int>)Method(sample, 38))(sample, duration));
            Check(((delegate* unmanaged[Stdcall]<nint, uint, nint, int>)Method(_writer, 6))(_writer, _stream, sample));
        }
        finally
        {
            Release(ref sample);
            Release(ref buffer);
        }
    }

    /// <summary>Hoàn tất file. Không gọi thì file không xem được.</summary>
    public void Finish() => Check(((delegate* unmanaged[Stdcall]<nint, int>)Method(_writer, 11))(_writer));

    public void Dispose()
    {
        Release(ref _writer);
        if (_started) _ = MFShutdown();
    }

    private static nint NewType(Guid format, int width, int height, int framesPerSecond)
    {
        Check(MFCreateMediaType(out var type));
        try
        {
            SetGuid(type, MajorType, Video);
            SetGuid(type, SubType, format);
            SetNumber(type, Interlace, 2);
            SetPair(type, FrameSize, width, height);
            SetPair(type, FrameRate, framesPerSecond, 1);
            SetPair(type, PixelAspect, 1, 1);
            return type;
        }
        catch
        {
            Release(ref type);
            throw;
        }
    }

    // Số thứ tự hàm theo mfobjects.h và mfreadwrite.h, tính cả 3 hàm của IUnknown
    private static void* Method(nint item, int slot) => (*(void***)item)[slot];

    private static void SetNumber(nint type, Guid key, uint value) =>
        Check(((delegate* unmanaged[Stdcall]<nint, Guid*, uint, int>)Method(type, 21))(type, &key, value));

    private static void SetPair(nint type, Guid key, int high, int low) =>
        Check(((delegate* unmanaged[Stdcall]<nint, Guid*, ulong, int>)Method(type, 22))(type, &key, ((ulong)(uint)high << 32) | (uint)low));

    private static void SetGuid(nint type, Guid key, Guid value) =>
        Check(((delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, int>)Method(type, 24))(type, &key, &value));

    private static void Release(ref nint item)
    {
        if (item != 0) Marshal.Release(item);
        item = 0;
    }

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    [DllImport("mfplat.dll")] private static extern int MFStartup(int version, int flags);
    [DllImport("mfplat.dll")] private static extern int MFShutdown();
    [DllImport("mfplat.dll")] private static extern int MFCreateMediaType(out nint type);
    [DllImport("mfplat.dll")] private static extern int MFCreateSample(out nint sample);
    [DllImport("mfplat.dll")] private static extern int MFCreateMemoryBuffer(uint size, out nint buffer);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] private static extern int MFCreateSinkWriterFromURL(string path, nint stream, nint attributes, out nint writer);
}