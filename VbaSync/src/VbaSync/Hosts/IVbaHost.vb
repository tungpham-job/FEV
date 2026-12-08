Namespace Hosts

    ''' <summary>Lỗi có thông báo tiếng Việt dành cho người dùng.</summary>
    Public Class HostException
        Inherits Exception

        Public Sub New(message As String)
            MyBase.New(message)
        End Sub
    End Class

    Public Class ExportedComponent
        Public Property Name As String
        Public Property TypeName As String
        ''' <summary>File chính (.bas / .cls / .frm).</summary>
        Public Property MainFile As String
        ''' <summary>Các file kèm theo (.frx).</summary>
        Public Property ExtraFiles As New List(Of String)
    End Class

    Public Interface IVbaHost
        ''' <summary>Export mọi component vào thư mục tạm. Không ghi vào file gốc.</summary>
        ''' <param name="passwordProvider">Gọi khi project bị khóa. Nhận số lần thử (1, 2, 3), trả về mật khẩu hoặc Nothing nếu người dùng hủy.
        ''' Mật khẩu chỉ dùng một lần, không được lưu hay ghi log.</param>
        Function Export(filePath As String, tempDir As String, progress As Action(Of String),
                        Optional passwordProvider As Func(Of Integer, String) = Nothing) As List(Of ExportedComponent)
    End Interface

End Namespace
