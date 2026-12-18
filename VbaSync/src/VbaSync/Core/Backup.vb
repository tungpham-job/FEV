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
            Dim existing As List(Of BackupInfo) = List(dir)
            If Directory.Exists(RootOf(dir)) Then
                For Each leftover As String In Directory.GetDirectories(RootOf(dir), "*" & PartSuffix)
                    Try : Directory.Delete(leftover, True) : Catch : End Try
                Next
            End If
            Dim prev As BackupInfo = existing.FirstOrDefault()
            ' Tên luôn lớn hơn mọi bản hiện có, kể cả sau khi Prune xóa bớt, để bản mới không bị coi là cũ nhất rồi xóa ngay
            Dim t As DateTime = DateTime.Now
            If prev IsNot Nothing AndAlso t <= prev.Time Then t = prev.Time.AddSeconds(1)
            Dim folder As String = Path.Combine(RootOf(dir), t.ToString(StampFormat))
            While Directory.Exists(folder)
                t = t.AddSeconds(1)
                folder = Path.Combine(RootOf(dir), t.ToString(StampFormat))
            End While
            ' Dựng trong thư mục .part rồi đổi tên: lỗi giữa chừng không để lại bản backup dở
            Dim stage As String = folder & PartSuffix
            Try
                If Directory.Exists(stage) Then Directory.Delete(stage, True)
                Directory.CreateDirectory(stage)
                File.Copy(sourceFile, Path.Combine(stage, Path.GetFileName(sourceFile)))
                Dim mp As String = Manifest.PathIn(dir)
                If File.Exists(mp) Then File.Copy(mp, Path.Combine(stage, Manifest.FileName))
                SnapshotStore.CopyInto(dir, stage)
                If meta IsNot Nothing Then
                    meta.SourceFile = sourceFile
                    meta.CodeDir = dir
                    BackupSummary.Write(stage, meta)
                End If
                Directory.Move(stage, folder)
            Catch
                Try : Directory.Delete(stage, True) : Catch : End Try
                Throw
            End Try

            ' Import lỗi sớm nhiều lần sinh các bản y hệt nhau: giữ một bản, không để chúng đẩy các bản khác nội dung ra khỏi giới hạn
            Dim isSafety As Boolean = meta IsNot Nothing AndAlso meta.IsSafety
            If prev IsNot Nothing AndAlso Not isSafety AndAlso Not prev.Summary.IsSafety AndAlso SameContent(prev.Folder, folder) Then
                Try
                    Directory.Delete(prev.Folder, True)
                Catch ex As Exception
                    AppData.Log("Could not delete duplicate backup " & prev.Folder & ": " & ex.Message)
                End Try
            End If
            Prune(dir, keep)
            Return folder
        End Function

        Private Const PartSuffix As String = ".part"

        Private Shared Function SameContent(a As String, b As String) As Boolean
            Try
                Dim fa As String = Directory.GetFiles(a).FirstOrDefault(Function(f) IsMainFile(f))
                Dim fb As String = Directory.GetFiles(b).FirstOrDefault(Function(f) IsMainFile(f))
                If fa Is Nothing OrElse fb Is Nothing OrElse Not String.Equals(Path.GetFileName(fa), Path.GetFileName(fb), StringComparison.OrdinalIgnoreCase) Then Return False
                If Not FilesEqual(fa, fb) Then Return False
                Dim ma As String = Path.Combine(a, Manifest.FileName)
                Dim mb As String = Path.Combine(b, Manifest.FileName)
                If File.Exists(ma) <> File.Exists(mb) Then Return False
                Return Not File.Exists(ma) OrElse FilesEqual(ma, mb)
            Catch
                Return False
            End Try
        End Function

        Private Shared Function IsMainFile(f As String) As Boolean
            Dim n As String = Path.GetFileName(f)
            Return Not String.Equals(n, Manifest.FileName, StringComparison.OrdinalIgnoreCase) AndAlso Not String.Equals(n, BackupSummary.FileName, StringComparison.OrdinalIgnoreCase)
        End Function

        Private Shared Function FilesEqual(a As String, b As String) As Boolean
            If New FileInfo(a).Length <> New FileInfo(b).Length Then Return False
            Return File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b))
        End Function

        Public Shared Function List(dir As String) As List(Of BackupInfo)
            Dim result As New List(Of BackupInfo)()
            Dim root As String = RootOf(dir)
            If String.IsNullOrEmpty(dir) OrElse Not Directory.Exists(root) Then Return result

            For Each folder As String In Directory.GetDirectories(root)
                If folder.EndsWith(PartSuffix, StringComparison.OrdinalIgnoreCase) Then Continue For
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
            ' Bản backup an toàn mới nhất (phao hoàn tác Khôi phục) không bị xóa theo tuổi
            Dim newestSafety As BackupInfo = all.FirstOrDefault(Function(b) b.Summary.IsSafety)
            For i As Integer = keep To all.Count - 1
                If protect IsNot Nothing AndAlso String.Equals(all(i).Folder, protect, StringComparison.OrdinalIgnoreCase) Then Continue For
                If newestSafety IsNot Nothing AndAlso String.Equals(all(i).Folder, newestSafety.Folder, StringComparison.OrdinalIgnoreCase) Then Continue For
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

            ' Chép sang tên tạm trước, thay manifest rồi mới thay file: bước nào lỗi thì các thứ đã thay được trả lại, file/manifest không lệch nhau
            Dim bm As String = Path.Combine(info.Folder, Manifest.FileName)
            Dim mp As String = Manifest.PathIn(dir)
            Dim fileTmp As String = targetFile & ".vbasync_restore"
            Dim manTmp As String = mp & ".vbasync_restore"
            Dim oldManifest As Byte() = If(File.Exists(mp), File.ReadAllBytes(mp), Nothing)
            Dim manifestSwapped As Boolean = False
            Try
                File.Copy(src, fileTmp, True)
                If File.Exists(bm) Then File.Copy(bm, manTmp, True)
                If File.Exists(manTmp) Then
                    SwapIn(manTmp, mp)
                    manifestSwapped = True
                End If
                SwapIn(fileTmp, targetFile)
            Catch
                If manifestSwapped AndAlso oldManifest IsNot Nothing Then
                    Try : File.WriteAllBytes(mp, oldManifest) : Catch : End Try
                End If
                Throw
            Finally
                Try : If File.Exists(fileTmp) Then File.Delete(fileTmp)
                Catch : End Try
                Try : If File.Exists(manTmp) Then File.Delete(manTmp)
                Catch : End Try
            End Try
            SnapshotStore.RestoreFrom(dir, info.Folder)

            Prune(dir, keep, safety)
            Return safety
        End Function

        ''' <summary>Thay dst bằng tmp: File.Replace, không dùng được thì chép đè. Lỗi khóa file thì ném, dst giữ nguyên.</summary>
        Private Shared Sub SwapIn(tmp As String, dst As String)
            If Not File.Exists(dst) Then
                File.Move(tmp, dst)
                Return
            End If
            Try
                File.Replace(tmp, dst, Nothing)
            Catch ex As IOException
                Throw
            Catch ex As Exception
                AppData.Log("File.Replace failed, falling back to copy: " & ex.Message)
                File.Copy(tmp, dst, True)
            End Try
        End Sub
    End Class

End Namespace
