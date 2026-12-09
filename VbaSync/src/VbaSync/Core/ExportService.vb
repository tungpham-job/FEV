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

        Public Shared Function Prepare(sourceFile As String, tempDir As String, outDir As String,
                                       comps As List(Of ExportedComponent)) As Plan
            Dim plan As New Plan With {.TempDir = tempDir, .OutDir = outDir, .SourceFile = sourceFile, .Components = comps}
            Dim old As Manifest = Manifest.Load(outDir)

            For Each c As ExportedComponent In comps
                Dim existing As String = Path.Combine(outDir, c.MainFile)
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
            Directory.CreateDirectory(plan.OutDir)

            Dim manifest As New Manifest With {
                .Host = "Excel", .SourceFile = plan.SourceFile,
                .ExportedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
            }

            For Each c As ExportedComponent In plan.Components
                Dim files As New List(Of String) From {c.MainFile}
                files.AddRange(c.ExtraFiles)
                For Each f As String In files
                    File.Copy(Path.Combine(plan.TempDir, f), Path.Combine(plan.OutDir, f), True)
                Next

                Dim main As String = Path.Combine(plan.OutDir, c.MainFile)
                Dim text As String = Normalizer.ReadNormalized(main)
                manifest.Entries.Add(New ManifestEntry With {
                    .Name = c.Name, .TypeName = c.TypeName, .File = c.MainFile,
                    .Sha256 = Normalizer.HashText(text), .Lines = Normalizer.CountLines(text)
                })
            Next

            manifest.Save(plan.OutDir)

            ' Bản "Cũ" cho cửa sổ so sánh; lỗi ở đây không làm hỏng export
            Try
                SnapshotStore.ReplaceAll(plan.OutDir, plan.Components.Select(
                    Function(c) New KeyValuePair(Of String, Byte())(c.MainFile, File.ReadAllBytes(Path.Combine(plan.TempDir, c.MainFile)))).ToList())
            Catch ex As Exception
                AppData.Log("Không lưu được bản Cũ cho so sánh: " & ex.Message)
            End Try
        End Sub

        Public Shared Sub CleanTemp(tempDir As String)
            Try
                If Directory.Exists(tempDir) Then Directory.Delete(tempDir, True)
            Catch ex As Exception
                AppData.Log("Không xóa được thư mục tạm " & tempDir & ": " & ex.Message)
            End Try
        End Sub

        Private Shared ReadOnly CodeExtensions As String() = {".bas", ".cls", ".frm"}

        ''' <summary>So file trong thư mục với hash trong manifest: Không đổi, Đã sửa, Mới, Đã xóa. Không so với code trong Excel.</summary>
        Public Shared Function LoadEntries(dir As String) As List(Of FileEntry)
            Dim list As New List(Of FileEntry)()
            Dim m As Manifest = Manifest.Load(dir)
            If m Is Nothing Then Return list

            Dim known As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each e As ManifestEntry In m.Entries
                known.Add(e.File)
                Dim p As String = Path.Combine(dir, e.File)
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
            Next

            If Directory.Exists(dir) Then
                For Each p As String In Directory.GetFiles(dir).OrderBy(Function(x) x, StringComparer.OrdinalIgnoreCase)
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
