using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Fev.PdfUtility.Services;

/// <summary>Bộ vẽ dùng cho một lần vẽ trang.</summary>
public enum PdfEngine
{
    /// <summary>PDFium, gặp sự cố thì chuyển sang bộ vẽ của Windows.</summary>
    Auto,
    /// <summary>Chỉ PDFium: không vẽ được thì trả null.</summary>
    Pdfium,
    /// <summary>Chỉ bộ vẽ của Windows (Windows.Data.Pdf).</summary>
    Windows,
}

/// <summary>
/// Một tài liệu mở bằng PDFium (pdfium.dll). PDFium không chạy được trên nhiều luồng cùng lúc, kể cả với hai tài liệu khác nhau,
/// nên mọi lời gọi đều đi qua một khoá chung. Mọi lỗi báo được đều trả null để nơi gọi chuyển sang bộ vẽ của Windows.
/// Bộ vẽ của Windows chỉ để dự phòng, đừng gọi riêng cho một việc khi PDFium đang chạy tốt: đã gặp tiến trình sập
/// trong driver màn hình (atidxx64.dll) lúc thoát, khi Windows.Data.Pdf chỉ được dùng lẻ tẻ bên cạnh PDFium.
/// </summary>
internal sealed class PdfiumDocument(byte[] bytes, string? password) : IDisposable
{
    private const string Library = "pdfium";
    private const int DrawAnnotations = 0x01;

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static bool _initialized;
    /// <summary>Không nạp được pdfium.dll: thôi, không thử lại nữa.</summary>
    private static bool _missing;

    /// <summary>Bài thử tắt PDFium để kiểm tra đường dự phòng.</summary>
    internal static bool Disabled { get; set; }

    private GCHandle _pinned;
    private IntPtr _document, _form, _formInfo;
    /// <summary>Đã đóng, hoặc PDFium không mở được file này.</summary>
    private bool _closed;

    /// <summary>
    /// Vẽ trang. <paramref name="area"/> null: cả trang rộng <paramref name="value"/> pixel; khác null: riêng phần đó (point),
    /// <paramref name="value"/> pixel mỗi point. <paramref name="expected"/> là khổ trang mà phần còn lại của ứng dụng đang dùng;
    /// PDFium đọc ra khổ khác thì không vẽ, để hình không bị lệch so với vùng che, vùng in.
    /// </summary>
    public async Task<BitmapSource?> RenderAsync(int index, Size? expected, Rect? area, double value)
    {
        if (Disabled || _missing) return null;
        await Gate.WaitAsync().ConfigureAwait(false);
        try
        {
            return await Task.Run(() => Render(index, expected, area, value)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException) _missing = true;
            return null;
        }
        finally
        {
            Gate.Release();
        }
    }

    private bool Open()
    {
        if (_closed) return false;
        if (_document != IntPtr.Zero) return true;
        if (!_initialized)
        {
            FPDF_InitLibrary();
            _initialized = true;
        }
        _pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        _document = FPDF_LoadMemDocument64(_pinned.AddrOfPinnedObject(), (nuint)bytes.Length, password);
        if (_document == IntPtr.Zero)
        {
            Close();
            return false;
        }
        // Ô form phải vẽ riêng. Cấu trúc FPDF_FORMFILLINFO để trống (chỉ ghi số phiên bản 1) vì ở đây chỉ vẽ, không tương tác
        if (FPDF_GetFormType(_document) != 0)
        {
            const int size = 1024;
            _formInfo = Marshal.AllocHGlobal(size);
            for (var i = 0; i < size; i++) Marshal.WriteByte(_formInfo, i, 0);
            Marshal.WriteInt32(_formInfo, 1);
            _form = FPDFDOC_InitFormFillEnvironment(_document, _formInfo);
        }
        return true;
    }

    private BitmapSource? Render(int index, Size? expected, Rect? area, double value)
    {
        if (!Open()) return null;
        var page = FPDF_LoadPage(_document, index);
        if (page == IntPtr.Zero) return null;
        try
        {
            var read = new Size(FPDF_GetPageWidthF(page), FPDF_GetPageHeightF(page));
            var shown = expected ?? read;
            if (read.Width <= 0 || read.Height <= 0
                || Math.Abs(shown.Width - read.Width) > Math.Max(2, shown.Width * 0.01)
                || Math.Abs(shown.Height - read.Height) > Math.Max(2, shown.Height * 0.01)) return null;

            var part = area ?? new Rect(shown);
            var width = Math.Max(1, (int)Math.Round(area is null ? value : part.Width * value));
            var height = Math.Max(1, (int)Math.Round(area is null ? width * shown.Height / shown.Width : part.Height * value));
            double sx = width / part.Width, sy = height / part.Height;
            int x = (int)Math.Round(-part.X * sx), y = (int)Math.Round(-part.Y * sy);
            int fullWidth = (int)Math.Round(shown.Width * sx), fullHeight = (int)Math.Round(shown.Height * sy);

            var bitmap = FPDFBitmap_Create(width, height, 0);
            if (bitmap == IntPtr.Zero) return null;
            try
            {
                FPDFBitmap_FillRect(bitmap, 0, 0, width, height, 0xFFFFFFFF);
                FPDF_RenderPageBitmap(bitmap, page, x, y, fullWidth, fullHeight, 0, DrawAnnotations);
                if (_form != IntPtr.Zero)
                {
                    FORM_OnAfterLoadPage(page, _form);
                    FPDF_FFLDraw(_form, bitmap, page, x, y, fullWidth, fullHeight, 0, DrawAnnotations);
                    FORM_OnBeforeClosePage(page, _form);
                }
                var stride = FPDFBitmap_GetStride(bitmap);
                var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, FPDFBitmap_GetBuffer(bitmap), checked(stride * height), stride);
                image.Freeze();
                return image;
            }
            finally
            {
                FPDFBitmap_Destroy(bitmap);
            }
        }
        finally
        {
            FPDF_ClosePage(page);
        }
    }

    private void Close()
    {
        _closed = true;
        if (_form != IntPtr.Zero) FPDFDOC_ExitFormFillEnvironment(_form);
        if (_document != IntPtr.Zero) FPDF_CloseDocument(_document);
        if (_formInfo != IntPtr.Zero) Marshal.FreeHGlobal(_formInfo);
        if (_pinned.IsAllocated) _pinned.Free();
        _form = _document = _formInfo = IntPtr.Zero;
    }

    public void Dispose()
    {
        Gate.Wait();
        try
        {
            Close();
        }
        finally
        {
            Gate.Release();
        }
        GC.SuppressFinalize(this);
    }

    ~PdfiumDocument()
    {
        if (_document != IntPtr.Zero) Dispose();
    }

    [DllImport(Library)] private static extern void FPDF_InitLibrary();
    [DllImport(Library)] private static extern IntPtr FPDF_LoadMemDocument64(IntPtr data, nuint size, [MarshalAs(UnmanagedType.LPUTF8Str)] string? password);
    [DllImport(Library)] private static extern void FPDF_CloseDocument(IntPtr document);
    [DllImport(Library)] private static extern IntPtr FPDF_LoadPage(IntPtr document, int index);
    [DllImport(Library)] private static extern void FPDF_ClosePage(IntPtr page);
    [DllImport(Library)] private static extern float FPDF_GetPageWidthF(IntPtr page);
    [DllImport(Library)] private static extern float FPDF_GetPageHeightF(IntPtr page);
    [DllImport(Library)] private static extern IntPtr FPDFBitmap_Create(int width, int height, int alpha);
    [DllImport(Library)] private static extern int FPDFBitmap_FillRect(IntPtr bitmap, int left, int top, int width, int height, uint color);
    [DllImport(Library)] private static extern void FPDF_RenderPageBitmap(IntPtr bitmap, IntPtr page, int x, int y, int width, int height, int rotate, int flags);
    [DllImport(Library)] private static extern IntPtr FPDFBitmap_GetBuffer(IntPtr bitmap);
    [DllImport(Library)] private static extern int FPDFBitmap_GetStride(IntPtr bitmap);
    [DllImport(Library)] private static extern void FPDFBitmap_Destroy(IntPtr bitmap);
    [DllImport(Library)] private static extern int FPDF_GetFormType(IntPtr document);
    [DllImport(Library)] private static extern IntPtr FPDFDOC_InitFormFillEnvironment(IntPtr document, IntPtr info);
    [DllImport(Library)] private static extern void FPDFDOC_ExitFormFillEnvironment(IntPtr form);
    [DllImport(Library)] private static extern void FORM_OnAfterLoadPage(IntPtr page, IntPtr form);
    [DllImport(Library)] private static extern void FORM_OnBeforeClosePage(IntPtr page, IntPtr form);
    [DllImport(Library)] private static extern void FPDF_FFLDraw(IntPtr form, IntPtr bitmap, IntPtr page, int x, int y, int width, int height, int rotate, int flags);
}
