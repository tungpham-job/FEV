Imports System.Globalization
Imports System.IO

Namespace Core

    Public Class BackupInfo
        Public Property Folder As String
        Public Property Time As DateTime
        Public Property FileName As String
        Public Property SizeBytes As Long
        ''' <summary>Nội dung summary.txt (Exists = False với bản backup cũ).</summary>
        Public Property Summary As New BackupSummaryInfo()
    End Class

    ''' <summary>Backup file Excel và manifest vào thư mục con của thư mục code, mỗi lần một thư mục theo ngày giờ.</summary>
    Public NotInheritable Class BackupService
        Private Sub New()
        End Sub

        Public Const DirName As String = ".vbasync_backup"
        Public Const DefaultKeep As Integer = 10
        Private Const StampFormat As String = "yyyyMMdd_HHmmss"

        Public Shared Function RootOf(dir As String) As String
            Return Path.Combine(dir, DirName)
        End Function

        Public Shared Function Create(dir As String, sourceFile As String, keep As Integer, Optional meta As BackupMeta = Nothing) As String
            ' Trùng giây thì dời sang giây kế tiếp để tên luôn duy nhất và xếp đúng thứ tự thời gian
            Dim t As DateTime = DateTime.Now
            Dim folder As String = Path.Combine(RootOf(dir), t.ToString(StampFormat))
            While Directory.Exists(folder)
                t = t.AddSeconds(1)
                folder = Path.Combine(RootOf(dir), t.ToString(StampFormat))
            End While
            Directory.CreateDirectory(folder)
            File.Copy(sourceFile, Path.Combine(folder, Path.GetFileName(sourceFile)))
            Dim mp As String = Manifest.PathIn(dir)
            If File.Exists(mp) Then File.Copy(mp, Path.Combine(folder, Manifest.FileName))
            SnapshotStore.CopyInto(dir, folder)
            If meta IsNot Nothing Then
                meta.SourceFile = sourceFile
                meta.CodeDir = dir
                BackupSummary.Write(folder, meta)
            End If
            Prune(dir, keep)
            Return folder
        End Function

        Public Shared Function List(dir As String) As List(Of BackupInfo)
            Dim result As New List(Of BackupInfo)()
            Dim root As String = RootOf(dir)
            If String.IsNullOrEmpty(dir) OrElse Not Directory.Exists(root) Then Return result

            For Each folder As String In Directory.GetDirectories(root)
                Dim main As String = Directory.GetFiles(folder).
                    FirstOrDefault(Function(f) Not String.Equals(Path.GetFileName(f), Manifest.FileName, StringComparison.OrdinalIgnoreCase) AndAlso Not String.Equals(Path.GetFileName(f), BackupSummary.FileName, StringComparison.OrdinalIgnoreCase))
                If main Is Nothing Then Continue For

                Dim name As String = Path.GetFileName(folder)
                Dim t As DateTime
                If name.Length < 15 OrElse Not DateTime.TryParseExact(name.Substring(0, 15), StampFormat,
                        CultureInfo.InvariantCulture, DateTimeStyles.None, t) Then
                    t = Directory.GetCreationTime(folder)
                End If
                result.Add(New BackupInfo With {
                    .Folder = folder, .Time = t, .FileName = Path.GetFileName(main), .SizeBytes = New FileInfo(main).Length,
                    .Summary = BackupSummary.Read(folder)
                })
            Next
            Return result.OrderByDescending(Function(b) b.Time).ThenByDescending(Function(b) b.Folder).ToList()
        End Function

        ''' <summary>Giữ lại các bản mới nhất, xóa bản cũ hơn.</summary>
        Public Shared Sub Prune(dir As String, keep As Integer, Optional protect As String = Nothing)
            If keep <= 0 Then Return
            Dim all As List(Of BackupInfo) = List(dir)
            For i As Integer = keep To all.Count - 1
                If protect IsNot Nothing AndAlso String.Equals(all(i).Folder, protect, StringComparison.OrdinalIgnoreCase) Then Continue For
                Try
                    Directory.Delete(all(i).Folder, True)
                Catch ex As Exception
                    AppData.Log("Could not delete old backup " & all(i).Folder & ": " & ex.Message)
                End Try
            Next
        End Sub

        ''' <summary>Ghi đè file bằng bản backup. Trạng thái hiện tại được backup trước nên khôi phục nhầm vẫn quay lại được.</summary>
        Public Shared Function Restore(dir As String, info As BackupInfo, targetFile As String, keep As Integer) As String
            Dim src As String = Path.Combine(info.Folder, info.FileName)
            If Not File.Exists(src) Then Throw New IOException("Không còn file backup: " & src)

            Dim safety As String = Nothing
            If File.Exists(targetFile) Then
                ' File đang mở thì dừng ngay, tránh tạo backup an toàn thừa
                Using fs As New FileStream(targetFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None)
                End Using
                safety = Create(dir, targetFile, Integer.MaxValue, New BackupMeta With {
                    .IsSafety = True, .Note = "Trước khi khôi phục bản " & info.Time.ToString("HH:mm:ss"), .RestoredFrom = Path.GetFileName(info.Folder)})
            End If

            File.Copy(src, targetFile, True)
            Dim bm As String = Path.Combine(info.Folder, Manifest.FileName)
            If File.Exists(bm) Then File.Copy(bm, Manifest.PathIn(dir), True)
            SnapshotStore.RestoreFrom(dir, info.Folder)

            Prune(dir, keep, safety)
            Return safety
        End Function
    End Class

End Namespace
