Imports System.IO
Imports System.Text

Namespace Core

    ''' <summary>Ghi file nhỏ (settings, manifest, recent) không nguyên tử thì crash hoặc mất điện giữa chừng làm hỏng file: ghi ra .tmp rồi thay.</summary>
    Public NotInheritable Class AtomicFile
        Private Sub New()
        End Sub

        Public Shared Sub WriteAllText(path As String, text As String, enc As Encoding)
            Dim tmp As String = path & ".tmp"
            File.WriteAllText(tmp, text, enc)
            Try
                If File.Exists(path) Then File.Replace(tmp, path, Nothing) Else File.Move(tmp, path)
            Catch ex As IOException
                ' Ổ mạng hoặc OneDrive không hỗ trợ Replace: chép đè rồi xóa bản tạm
                File.Copy(tmp, path, True)
                File.Delete(tmp)
            End Try
        End Sub

        ''' <summary>File không đọc được: giữ một bản sao .corrupt để lần ghi sau không làm mất hẳn nội dung.</summary>
        Public Shared Sub KeepCorrupt(path As String)
            Try
                If File.Exists(path) Then File.Copy(path, path & ".corrupt", True)
            Catch ex As Exception
                AppData.Log("Could not keep a copy of the unreadable file " & path & ": " & ex.Message)
            End Try
        End Sub
    End Class

End Namespace