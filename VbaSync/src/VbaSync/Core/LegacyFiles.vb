Imports System.IO

Namespace Core

    ''' <summary>
    ''' Định dạng nhị phân cũ (.xls Excel 97-2003, .doc Word 97-2003) ở tab Sync.
    ''' Giai đoạn 2 (v1.62.0): Export, Import và Khôi phục backup đều dùng chung luồng với .xlsm/.docm; Import làm trên bản sao tạm cùng đuôi (xem docs/spec/legacy-formats.md).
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

    End Module
End Namespace
