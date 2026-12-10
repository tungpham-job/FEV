Imports System.Reflection

Namespace Core

    ''' <summary>Phiên bản và ngày build của ứng dụng (số phiên bản khai báo một chỗ: thẻ Version trong VbaSync.vbproj).</summary>
    Public NotInheritable Class AppInfo
        Private Sub New()
        End Sub

        ''' <summary>Ví dụ "7.30" (thêm số thứ ba khi khác 0, ví dụ "7.30.1").</summary>
        Public Shared Function VersionText() As String
            Dim v As Version = Assembly.GetExecutingAssembly().GetName().Version
            Return v.ToString(If(v.Build > 0, 3, 2))
        End Function

        ''' <summary>Ngày build lấy từ ngày ghi của file .exe, dạng yyyy/MM/dd.</summary>
        Public Shared Function BuildDateText() As String
            Try
                Return IO.File.GetLastWriteTime(Assembly.GetExecutingAssembly().Location).ToString("yyyy/MM/dd", Globalization.CultureInfo.InvariantCulture)
            Catch ex As Exception
                Return ""
            End Try
        End Function
    End Class

End Namespace