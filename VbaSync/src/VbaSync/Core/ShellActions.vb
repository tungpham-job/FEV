Imports System.Diagnostics
Imports System.IO
Imports System.Windows.Forms

Namespace Core

    ''' <summary>Thao tác với file trên đĩa từ menu chuột phải: mở bằng ứng dụng mặc định, hiện trong Explorer, sao chép đường dẫn. Trả về thông báo lỗi (Nothing nếu thành công).</summary>
    Public Module ShellActions

        Public Function OpenFile(path As String) As String
            If Not File.Exists(path) Then Return "File không còn trên đĩa"
            Try
                Process.Start(New ProcessStartInfo(path) With {.UseShellExecute = True})
                Return Nothing
            Catch ex As Exception
                AppData.Log("Không mở được " & path & ": " & ex.Message)
                Return "Không mở được file, máy chưa có ứng dụng mặc định cho loại này"
            End Try
        End Function

        ''' <summary>Mở Explorer và chọn sẵn file; file không còn thì mở thư mục chứa nó nếu thư mục còn.</summary>
        Public Function RevealFile(path As String) As String
            Try
                If File.Exists(path) Then
                    Process.Start("explorer.exe", "/select,""" & path & """")
                    Return Nothing
                End If
                Dim dir As String = Core.ShellActions.ParentOf(path)
                If dir.Length > 0 AndAlso Directory.Exists(dir) Then
                    Process.Start("explorer.exe", """" & dir & """")
                    Return Nothing
                End If
            Catch ex As Exception
                AppData.Log("Không mở được thư mục chứa " & path & ": " & ex.Message)
            End Try
            Return "Không mở được thư mục chứa file"
        End Function

        Public Function CopyPath(path As String) As String
            Try
                Clipboard.SetText(path)
                Return Nothing
            Catch ex As Exception
                AppData.Log("Không sao chép được đường dẫn: " & ex.Message)
                Return "Không sao chép được đường dẫn"
            End Try
        End Function

        Private Function ParentOf(path As String) As String
            Try
                Return If(IO.Path.GetDirectoryName(path), "")
            Catch
                Return ""
            End Try
        End Function

    End Module

End Namespace
