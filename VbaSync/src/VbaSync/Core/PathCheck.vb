Imports System.IO

Namespace Core

    ''' <summary>Kiểm tra trước đường dẫn dài nhất sẽ tạo (code, backup, snapshot) có vượt giới hạn 260 ký tự của Windows không, để báo rõ thay vì lỗi giữa chừng (C-21).</summary>
    Public NotInheritable Class PathCheck
        Private Sub New()
        End Sub

        Public Const MaxPath As Integer = 259
        ' Tên backup "yyyyMMdd_HHmmss" + ".part" lúc đang dựng, ".vbasync_backup\" và "\" trước tên file
        Private Const BackupExtra As Integer = 15 + 1 + 15 + 5 + 1

        ''' <summary>Nothing nếu ổn; ngược lại là thông báo tiếng Việt nêu đường dẫn dài nhất và số ký tự vượt.</summary>
        Public Shared Function Check(rootDir As String, vbaFile As String, withBackup As Boolean) As String
            Try
                Dim worst As String = ""
                Dim worstLen As Integer = 0
                Dim consider =
                    Sub(p As String)
                        If p.Length > worstLen Then
                            worstLen = p.Length
                            worst = p
                        End If
                    End Sub
                Dim codeDir As String = ExportService.CodeDirOf(rootDir)
                Dim longestName As Integer = 40
                If Directory.Exists(codeDir) Then
                    For Each f As String In Directory.EnumerateFiles(codeDir)
                        longestName = Math.Max(longestName, Path.GetFileName(f).Length)
                    Next
                End If
                consider(Path.Combine(codeDir, New String("x"c, longestName)))
                consider(Path.Combine(rootDir, SnapshotStore.DirName, New String("x"c, longestName)))
                If withBackup AndAlso vbaFile IsNot Nothing Then
                    Dim fileName As String = Path.GetFileName(vbaFile)
                    consider(Path.Combine(rootDir, BackupService.DirName, New String("x"c, 15 + 5), fileName))
                End If
                If worstLen <= MaxPath Then Return Nothing
                Return "Đường dẫn quá dài (" & worstLen & " ký tự, Windows cho tối đa " & MaxPath & "), ví dụ:" & vbCrLf & worst & vbCrLf & vbCrLf &
                       "Hãy chọn thư mục code ngắn hơn (rút ít nhất " & (worstLen - MaxPath) & " ký tự) rồi thử lại"
            Catch
                Return Nothing
            End Try
        End Function
    End Class

End Namespace