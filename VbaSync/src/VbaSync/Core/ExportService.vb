Imports System.IO
Imports VbaSync.Hosts

Namespace Core

    Public NotInheritable Class ExportService
        Private Sub New()
        End Sub

        Public Class Plan
            Public Property TempDir As String
            Public Property OutDir As String
            Public Property SourceFile As String
            Public Property Components As List(Of ExportedComponent)
            ''' <summary>File trong thư mục code đã bị sửa (khác bản vừa export và khác manifest cũ).</summary>
            Public Property Overwrites As New List(Of String)
        End Class

        ''' <summary>Thư mục con của thư mục code chứa các file code (.bas .cls .frm .frx). Manifest, .vbasync_base và .vbasync_backup nằm ở thư mục code (cha của nó).</summary>
        Public Const ExportDirName As String = ".vbasync_export"
        ''' <summary>Thư mục trung gian chứa ExportDirName (v7.42.15): file code nằm ở &lt;code&gt;\.AllowedFolder\.vbasync_export\.</summary>
        Public Const AllowedFolderName As String = ".AllowedFolder"

        Public Shared Function CodeDirOf(rootDir As String) As String
            Return Path.Combine(rootDir, AllowedFolderName, ExportDirName)
        End Function

        Public Shared Function Prepare(sourceFile As String, tempDir As String, outDir As String,
                                       comps As List(Of ExportedComponent)) As Plan
            Dim plan As New Plan With {.TempDir = tempDir, .OutDir = outDir, .SourceFile = sourceFile, .Components = comps}
            Dim old As Manifest = Manifest.Load(outDir)
            Dim codeDir As String = CodeDirOf(outDir)

            For Each c As ExportedComponent In comps
                Dim existing As String = Path.Combine(codeDir, c.MainFile)
                If Not File.Exists(existing) Then Continue For

                Dim newHash As String = Normalizer.HashFile(Path.Combine(tempDir, c.MainFile))
                Dim curHash As String = Normalizer.HashFile(existing)
                If curHash = newHash Then Continue For

                ' File trong thư mục khác bản mới. Chỉ coi là người dùng đã sửa nếu khác cả hash trong manifest cũ
                Dim entry As ManifestEntry = If(old IsNot Nothing, old.Find(c.MainFile), Nothing)
                If entry IsNot Nothing AndAlso String.Equals(entry.Sha256, curHash, StringComparison.OrdinalIgnoreCase) Then Continue For

                plan.Overwrites.Add(c.MainFile)
            Next
            Return plan
        End Function

        Public Shared Sub Commit(plan As Plan)
            Dim codeDir As String = CodeDirOf(plan.OutDir)
            Directory.CreateDirectory(codeDir)

            Dim manifest As New Manifest With {
                .Host = "Excel", .SourceFile = plan.SourceFile,
                .ExportedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
            }

            For Each c As ExportedComponent In plan.Components
                Dim files As New List(Of String) From {c.MainFile}
                files.AddRange(c.ExtraFiles)
                For Each f As String In files
                    File.Copy(Path.Combine(plan.TempDir, f), Path.Combine(codeDir, f), True)
                Next

                Dim main As String = Path.Combine(codeDir, c.MainFile)
                Dim text As String = Normalizer.ReadNormalized(main)
                manifest.Entries.Add(New ManifestEntry With {
                    .Name = c.Name, .TypeName = c.TypeName, .File = c.MainFile,
                    .Sha256 = Normalizer.HashText(text), .Lines = Normalizer.CountLines(text)
                })
            Next

            manifest.Save(plan.OutDir)

            ' Bản "Cũ" cho cửa sổ so sánh; lỗi ở đây không làm hỏng export
            Try
                Dim snap As New List(Of KeyValuePair(Of String, Byte()))()
                For Each c As ExportedComponent In plan.Components
                    snap.Add(New KeyValuePair(Of String, Byte())(c.MainFile, File.ReadAllBytes(Path.Combine(plan.TempDir, c.MainFile))))
                    ' .frx của UserForm: để so sánh giao diện (dòng [Giao diện])
                    For Each x As String In c.ExtraFiles
                        If String.Equals(Path.GetExtension(x), ".frx", StringComparison.OrdinalIgnoreCase) Then
                            snap.Add(New KeyValuePair(Of String, Byte())(x, File.ReadAllBytes(Path.Combine(plan.TempDir, x))))
                        End If
                    Next
                Next
                SnapshotStore.ReplaceAll(plan.OutDir, snap)
            Catch ex As Exception
                AppData.Log("Could not save the old snapshot for compare: " & ex.Message)
            End Try
        End Sub

        Public Shared Sub CleanTemp(tempDir As String)
            Try
                If Directory.Exists(tempDir) Then Directory.Delete(tempDir, True)
            Catch ex As Exception
                AppData.Log("Could not delete temp folder " & tempDir & ": " & ex.Message)
            End Try
        End Sub

        ''' <summary>File code trong thư mục code không còn thuộc project VBA vừa export.</summary>
        Public Class StaleFile
            Public Property Name As String
            ''' <summary>File đi kèm (.frx của UserForm).</summary>
            Public Property Extra As New List(Of String)
            Public Property TypeName As String
            ''' <summary>True: có trong manifest của lần export trước (đã export trước đây, nay không còn trong project). False: chưa từng export, có thể file mới tạo để import.</summary>
            Public Property WasExported As Boolean
            ''' <summary>Ngày export (nhóm đã export) hoặc ngày sửa file (nhóm chưa từng export), dạng yyyy/MM/dd HH:mm:ss.</summary>
            Public Property Stamp As String
        End Class

        ''' <summary>Tìm .bas / .cls / .frm ở cấp trên cùng của thư mục code mà project VBA vừa export không có. .frx đi kèm .frm thừa; .frx lẻ không xét.</summary>
        Public Shared Function FindStale(outDir As String, comps As List(Of ExportedComponent)) As List(Of StaleFile)
            Dim list As New List(Of StaleFile)
            Dim codeDir As String = CodeDirOf(outDir)
            If Not Directory.Exists(codeDir) Then Return list
            Dim keep As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each c As ExportedComponent In comps
                keep.Add(c.MainFile)
            Next
            Dim old As Manifest = Manifest.Load(outDir)
            Dim exportedAt As String = ""
            Dim stamp As DateTime
            If old IsNot Nothing AndAlso DateTime.TryParse(old.ExportedAt, stamp) Then exportedAt = stamp.ToString("yyyy/MM/dd HH:mm:ss")

            For Each p As String In Directory.GetFiles(codeDir).OrderBy(Function(x) x, StringComparer.OrdinalIgnoreCase)
                Dim name As String = Path.GetFileName(p)
                Dim ext As String = Path.GetExtension(p).ToLowerInvariant()
                If Array.IndexOf(CodeExtensions, ext) < 0 OrElse keep.Contains(name) Then Continue For
                Dim s As New StaleFile With {
                    .Name = name,
                    .TypeName = If(ext = ".bas", "Module", If(ext = ".frm", "UserForm", "Class")),
                    .WasExported = old IsNot Nothing AndAlso old.Find(name) IsNot Nothing
                }
                s.Stamp = If(s.WasExported AndAlso exportedAt.Length > 0, exportedAt, File.GetLastWriteTime(p).ToString("yyyy/MM/dd HH:mm:ss"))
                If ext = ".frm" Then
                    Dim frx As String = Path.ChangeExtension(name, ".frx")
                    If File.Exists(Path.Combine(codeDir, frx)) AndAlso Not keep.Contains(frx) Then s.Extra.Add(frx)
                End If
                list.Add(s)
            Next
            Return list
        End Function

        ''' <summary>Chuyển các file thừa vào Thùng rác (khôi phục được). Trả về số file đã xóa; lỗi một file thì ghi log và bỏ qua file đó.</summary>
        Public Shared Function DeleteStale(outDir As String, files As IEnumerable(Of StaleFile)) As Integer
            Dim n As Integer = 0
            For Each s As StaleFile In files
                Dim all As New List(Of String) From {s.Name}
                all.AddRange(s.Extra)
                For Each f As String In all
                    Try
                        Dim p As String = Path.Combine(CodeDirOf(outDir), f)
                        If File.Exists(p) Then
                            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(p, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                                                                               Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin)
                        End If
                    Catch ex As Exception
                        AppData.Log("Could not delete stale file " & f & ": " & ex.Message)
                    End Try
                Next
                n += 1
            Next
            Return n
        End Function

        Private Shared ReadOnly CodeExtensions As String() = {".bas", ".cls", ".frm"}

        ''' <summary>
        ''' Thêm dòng giao diện (đọc từ .frx) ngay sau dòng .frm: Đã sửa nếu giao diện hiện tại khác bản .frx đã lưu lúc export/import gần nhất.
        ''' Chưa có bản .frx đã lưu (export bằng bản cũ) thì coi là Không đổi cho tới lần Export/Import kế tiếp.
        ''' </summary>
        Private Shared Sub AddLayoutEntry(list As List(Of FileEntry), dir As String, codeDir As String, frmFile As String)
            Dim frxPath As String = Path.Combine(codeDir, Path.ChangeExtension(frmFile, ".frx"))
            Dim cur As FrxLayoutResult = FrxLayout.TryReadFile(frxPath, Path.GetFileNameWithoutExtension(frmFile))
            If cur Is Nothing Then Return
            Dim old As FrxLayoutResult = SnapshotStore.ReadLayout(dir, frmFile)
            list.Add(New FileEntry With {
                .Name = FileEntry.LayoutName(frmFile), .LayoutOf = frmFile, .TypeName = FileEntry.LayoutTypeName,
                .Status = If(old Is Nothing OrElse String.Equals(old.Text, cur.Text, StringComparison.Ordinal), FileStatus.Unchanged, FileStatus.Modified),
                .ModifiedAt = File.GetLastWriteTime(frxPath).ToString("yyyy/MM/dd HH:mm:ss"), .Lines = cur.ControlCount
            })
        End Sub

        ''' <summary>So file trong thư mục với hash trong manifest: Không đổi, Đã sửa, Mới, Đã xóa. Không so với code trong Excel.</summary>
        Public Shared Function LoadEntries(dir As String) As List(Of FileEntry)
            Dim list As New List(Of FileEntry)()
            Dim m As Manifest = Manifest.Load(dir)
            If m Is Nothing Then Return list
            Dim codeDir As String = CodeDirOf(dir)

            Dim known As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each e As ManifestEntry In m.Entries
                known.Add(e.File)
                Dim p As String = Path.Combine(codeDir, e.File)
                Dim en As New FileEntry With {.Name = e.File, .TypeName = e.TypeName, .Lines = e.Lines}
                If Not File.Exists(p) Then
                    en.Status = FileStatus.Deleted
                    en.ModifiedAt = "—"
                Else
                    Dim text As String = Normalizer.ReadNormalized(p)
                    en.Lines = Normalizer.CountLines(text)
                    en.ModifiedAt = File.GetLastWriteTime(p).ToString("yyyy/MM/dd HH:mm:ss")
                    en.Status = If(String.Equals(Normalizer.HashText(text), e.Sha256, StringComparison.OrdinalIgnoreCase),
                                   FileStatus.Unchanged, FileStatus.Modified)
                End If
                list.Add(en)
                ' v1.2.0: dòng [Giao diện] không hiện ở Sync (chỉ giữ ở tab Compare); AddLayoutEntry giữ lại để dùng khi cần
            Next

            If Directory.Exists(codeDir) Then
                For Each p As String In Directory.GetFiles(codeDir).OrderBy(Function(x) x, StringComparer.OrdinalIgnoreCase)
                    Dim name As String = Path.GetFileName(p)
                    If known.Contains(name) Then Continue For
                    Dim ext As String = Path.GetExtension(p).ToLowerInvariant()
                    If Array.IndexOf(CodeExtensions, ext) < 0 Then Continue For
                    Dim text As String = Normalizer.ReadNormalized(p)
                    list.Add(New FileEntry With {
                        .Name = name, .Status = FileStatus.NewFile,
                        .TypeName = If(ext = ".bas", "Module", If(ext = ".frm", "UserForm", "Class")),
                        .ModifiedAt = File.GetLastWriteTime(p).ToString("yyyy/MM/dd HH:mm:ss"), .Lines = Normalizer.CountLines(text)
                    })
                Next
            End If
            Return list
        End Function
    End Class

End Namespace
