Imports System.IO
Imports VbaSync.Hosts

Namespace Core

    ''' <summary>Đưa kết quả export (thư mục tạm) vào thư mục code, kiểm tra ghi đè, ghi manifest.</summary>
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
        End Sub

        Public Shared Sub CleanTemp(tempDir As String)
            Try
                If Directory.Exists(tempDir) Then Directory.Delete(tempDir, True)
            Catch ex As Exception
                AppData.Log("Không xóa được thư mục tạm " & tempDir & ": " & ex.Message)
            End Try
        End Sub

        ''' <summary>Danh sách file cho màn hình chính, đọc từ manifest. Giai đoạn 2 chưa tính trạng thái nên đều là Không đổi.</summary>
        Public Shared Function LoadEntries(dir As String) As List(Of FileEntry)
            Dim list As New List(Of FileEntry)()
            Dim m As Manifest = Manifest.Load(dir)
            If m Is Nothing Then Return list
            For Each e As ManifestEntry In m.Entries
                Dim p As String = Path.Combine(dir, e.File)
                If Not File.Exists(p) Then Continue For
                list.Add(New FileEntry With {
                    .Name = e.File, .TypeName = e.TypeName, .Status = FileStatus.Unchanged,
                    .ModifiedAt = File.GetLastWriteTime(p).ToString("HH:mm"), .Lines = e.Lines
                })
            Next
            Return list
        End Function
    End Class

End Namespace
