Imports System.IO

Namespace Core

    Public Class SnapshotFile
        Public Property Text As String
        ''' <summary>Lúc bản lưu này được ghi (export, import hoặc đọc từ file VBA).</summary>
        Public Property SavedAt As DateTime
    End Class

    ''' <summary>
    ''' Bản sao code "Cũ" (code trong file VBA lúc export/import gần nhất), lưu trong thư mục con của thư mục code
    ''' để cửa sổ so sánh không phải mở lại Excel và hỏi mật khẩu.
    ''' </summary>
    Public NotInheritable Class SnapshotStore
        Private Sub New()
        End Sub

        Public Const DirName As String = ".vbasync_base"
        Private Const InBackup As String = "base"

        Public Shared Function RootOf(dir As String) As String
            Return Path.Combine(dir, DirName)
        End Function

        Public Shared Function HasAny(dir As String) As Boolean
            If String.IsNullOrEmpty(dir) Then Return False
            Dim r As String = RootOf(dir)
            Return Directory.Exists(r) AndAlso Directory.GetFiles(r).Length > 0
        End Function

        ''' <summary>Thay toàn bộ bản sao bằng danh sách mới (tên file, nội dung thô).</summary>
        Public Shared Sub ReplaceAll(dir As String, files As IEnumerable(Of KeyValuePair(Of String, Byte())))
            Dim r As String = RootOf(dir)
            ' Ghi ra thư mục tạm rồi mới thay: lỗi giữa chừng (tên sai, đầy đĩa, crash) thì bản "Cũ" hiện có còn nguyên
            Dim stage As String = r & ".new"
            If Directory.Exists(stage) Then Directory.Delete(stage, True)
            Directory.CreateDirectory(stage)
            Try
                For Each kv As KeyValuePair(Of String, Byte()) In files
                    File.WriteAllBytes(Path.Combine(stage, kv.Key), kv.Value)
                Next
            Catch
                Try
                    Directory.Delete(stage, True)
                Catch
                End Try
                Throw
            End Try
            If Directory.Exists(r) Then Directory.Delete(r, True)
            Directory.Move(stage, r)
        End Sub

        Public Shared Sub Put(dir As String, fileName As String, bytes As Byte())
            Dim r As String = RootOf(dir)
            Directory.CreateDirectory(r)
            File.WriteAllBytes(Path.Combine(r, fileName), bytes)
        End Sub

        Public Shared Function ReadAll(dir As String) As Dictionary(Of String, SnapshotFile)
            Dim result As New Dictionary(Of String, SnapshotFile)(StringComparer.OrdinalIgnoreCase)
            Dim r As String = RootOf(dir)
            If Not Directory.Exists(r) Then Return result
            For Each f As String In Directory.GetFiles(r)
                result(Path.GetFileName(f)) = New SnapshotFile With {
                    .Text = Normalizer.ReadNormalized(f), .SavedAt = File.GetLastWriteTime(f)
                }
            Next
            Return result
        End Function

        ''' <summary>Chép bản sao vào thư mục backup để khôi phục backup trả cả code "Cũ" về đúng thời điểm đó.</summary>
        Public Shared Sub CopyInto(dir As String, backupFolder As String)
            Dim r As String = RootOf(dir)
            If Not Directory.Exists(r) Then Return
            Dim dest As String = Path.Combine(backupFolder, InBackup)
            Directory.CreateDirectory(dest)
            For Each f As String In Directory.GetFiles(r)
                File.Copy(f, Path.Combine(dest, Path.GetFileName(f)), True)
            Next
        End Sub

        Public Shared Sub RestoreFrom(dir As String, backupFolder As String)
            Dim src As String = Path.Combine(backupFolder, InBackup)
            If Not Directory.Exists(src) Then Return
            ReplaceAll(dir, Directory.GetFiles(src).Select(
                Function(f) New KeyValuePair(Of String, Byte())(Path.GetFileName(f), File.ReadAllBytes(f))).ToList())
        End Sub
    End Class

End Namespace
