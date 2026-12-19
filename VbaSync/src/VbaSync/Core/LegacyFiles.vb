Imports System.IO

Namespace Core

    ''' <summary>
    ''' Định dạng nhị phân cũ (.xls Excel 97-2003, .doc Word 97-2003) ở tab Sync.
    ''' Giai đoạn 1: chỉ Export. Import và Khôi phục backup bị chặn cho tới khi kiểm chứng xong (xem docs/spec/legacy-formats.md).
    ''' </summary>
    Public Module LegacyFiles

        ''' <summary>Đuôi .xls hoặc .doc.</summary>
        Public Function IsLegacy(path As String) As Boolean
            Dim e As String = IO.Path.GetExtension(path).ToLowerInvariant()
            Return e = ".xls" OrElse e = ".doc"
        End Function

        ''' <summary>Đuôi .xls (Excel). File tạm ~$ của Excel vẫn do bước mở file báo lỗi như .xlsm.</summary>
        Public Function IsXls(path As String) As Boolean
            Return String.Equals(IO.Path.GetExtension(path), ".xls", StringComparison.OrdinalIgnoreCase) AndAlso
                   Not IO.Path.GetFileName(path).StartsWith("~$", StringComparison.Ordinal)
        End Function

        ''' <summary>Lý do Import/Khôi phục chưa dùng được với .xls/.doc (chưa dịch).</summary>
        Public Const WriteBlockedMessage As String = "Import và Khôi phục backup chưa hỗ trợ file .xls/.doc, hãy lưu thành .xlsm/.docm"
    End Module
End Namespace
