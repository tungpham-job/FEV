Namespace Hosts

    Public Class HostException
        Inherits Exception

        Public Sub New(message As String)
            MyBase.New(message)
        End Sub
    End Class

    Public Class ExportedComponent
        Public Property Name As String
        Public Property TypeName As String
        Public Property MainFile As String
        Public Property ExtraFiles As New List(Of String)
    End Class

    Public Class ImportItem
        ''' <summary>Tên component (không có phần mở rộng).</summary>
        Public Property Name As String
        Public Property TypeName As String
        ''' <summary>Tên file trong thư mục code.</summary>
        Public Property FileName As String
        ''' <summary>File đã đổi sang CP932 và CRLF, dùng cho Module, Class, UserForm.</summary>
        Public Property PreparedPath As String = ""
        ''' <summary>Code không kèm header, dùng cho Document.</summary>
        Public Property Body As String = ""
        Public ReadOnly Property IsDocument As Boolean
            Get
                Return TypeName = "Document"
            End Get
        End Property
    End Class

    Public Interface IVbaHost
        ''' <summary>Export mọi component vào thư mục tạm. Không ghi vào file gốc.</summary>
        ''' <param name="passwordProvider">Gọi khi project bị khóa, nhận số lần thử, trả về mật khẩu hoặc Nothing nếu hủy. Mật khẩu không được lưu hay ghi log.</param>
        Function Export(filePath As String, tempDir As String, progress As Action(Of String),
                        Optional passwordProvider As Func(Of Integer, String) = Nothing) As List(Of ExportedComponent)

        ''' <summary>Import vào bản sao tạm của file trong workDir, lưu rồi trả về đường dẫn bản sao. Không ghi vào file gốc.</summary>
        Function Import(filePath As String, workDir As String, items As List(Of ImportItem), progress As Action(Of String),
                        Optional passwordProvider As Func(Of Integer, String) = Nothing) As String
    End Interface

End Namespace
