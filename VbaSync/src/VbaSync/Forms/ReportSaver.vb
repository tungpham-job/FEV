Imports System.IO
Imports System.Text
Imports System.Windows.Forms
Imports VbaSync.Core

Namespace Forms

    ''' <summary>Hộp thoại Lưu báo cáo HTML (mặc định Desktop, tên Compare_tênfile_yyyyMMdd_HHmmss.html).</summary>
    Friend NotInheritable Class ReportSaver
        Private Sub New()
        End Sub

        ''' <summary>Trả về đường dẫn đã lưu, hoặc Nothing nếu hủy hoặc lỗi (lỗi đã báo).</summary>
        Public Shared Function Save(owner As IWin32Window, baseName As String, html As String) As String
            Dim safe As String = baseName
            For Each c As Char In Path.GetInvalidFileNameChars()
                safe = safe.Replace(c, "_"c)
            Next
            Using dlg As New SaveFileDialog()
                dlg.Title = Loc.T("Xuất báo cáo HTML")
                dlg.Filter = "HTML (*.html)|*.html"
                dlg.DefaultExt = "html"
                dlg.AddExtension = True
                dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
                dlg.FileName = "Compare_" & safe & "_" & DateTime.Now.ToString("yyyyMMdd_HHmmss") & ".html"
                dlg.OverwritePrompt = True
                If dlg.ShowDialog(owner) <> DialogResult.OK Then Return Nothing
                Try
                    File.WriteAllText(dlg.FileName, html, New UTF8Encoding(True))
                    AppData.Log("Exported HTML report: " & dlg.FileName)
                    ' Mở báo cáo ngay bằng ứng dụng mặc định của .html (thường là trình duyệt); không mở được thì chỉ ghi log, file vẫn đã lưu (v1.55.2)
                    Dim openErr As String = ShellActions.OpenFile(dlg.FileName)
                    If openErr IsNot Nothing Then AppData.Log("Report saved but not opened: " & openErr)
                    Return dlg.FileName
                Catch ex As Exception
                    AppData.Log("Could not write HTML report " & dlg.FileName & ": " & ex.Message)
                    MessageDialog.Show(owner, ex.Message, "Không lưu được báo cáo", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                    Return Nothing
                End Try
            End Using
        End Function
    End Class

    ''' <summary>Dựng báo cáo gộp từ các dòng đang chọn ở màn hình chính (dùng các ô Bỏ qua đã lưu).</summary>
    Friend NotInheritable Class ReportFactory
        Private Sub New()
        End Sub

        Public Shared Function SavedOptions() As DiffOptions
            Dim s As AppSettings = AppSettings.Current
            Return New DiffOptions With {.IgnoreSpace = s.IgnoreSpace, .IgnoreCase = s.IgnoreCase, .IgnoreBlank = s.IgnoreBlank}
        End Function

        Private Shared Function WrittenAt(path As String) As DateTime?
            Try
                If File.Exists(path) Then Return File.GetLastWriteTime(path)
                If Directory.Exists(path) Then Return Directory.GetLastWriteTime(path)
            Catch ex As Exception
                AppData.Log("Could not read LastWriteTime of " & path & ": " & ex.Message)
            End Try
            Return Nothing
        End Function

        Private Shared Function Count(r As DiffResult, old As Boolean) As Integer
            Dim n As Integer = 0
            For Each row As DiffRow In r.Rows
                If (old AndAlso row.OldNo > 0) OrElse (Not old AndAlso row.NewNo > 0) Then n += 1
            Next
            Return n
        End Function

        ''' <summary>Tab Compare: các component đã chọn (mất thứ tự chọn, giữ thứ tự danh sách).</summary>
        Public Shared Function ForCompare(items As IEnumerable(Of CompareItem), fileA As String, fileB As String) As String
            ' Tab Compare dùng Tùy chọn so sánh đã lưu; kiểu chú thích theo từng file
            Dim opt As DiffOptions = CompareOptions.FromSettings().Diff()
            Dim files As New List(Of ReportFile)()
            For Each it As CompareItem In items
                files.Add(New ReportFile With {
                    .Name = it.Name, .TypeName = it.TypeName, .LinesA = it.LinesA, .LinesB = it.LinesB,
                    .StatusNote = If(it.Status = CmpStatus.OnlyA, "Chỉ có ở A", If(it.Status = CmpStatus.OnlyB, "Chỉ có ở B", "")),
                    .Note = it.Note,
                    .Result = DwgCompare.ResultOf(it, it.TextA, it.TextB, If(CompareService.IsWorkbookPart(it.TypeName) OrElse it.TypeName = DwgCompare.TypeName, Nothing, opt.ForFile(it.Name)))
                })
            Next
            Dim info As New ReportInfo With {
                .NameA = Path.GetFileName(fileA), .DirA = Path.GetDirectoryName(fileA), .TimeA = WrittenAt(fileA),
                .NameB = Path.GetFileName(fileB), .DirB = Path.GetDirectoryName(fileB), .TimeB = WrittenAt(fileB),
                .IgnoreNote = ReportBuilder.DescribeIgnore(opt)
            }
            Return ReportBuilder.Build(info, files)
        End Function

        ''' <summary>Tab Sync: Cũ lấy từ bản lưu .vbasync_base, Mới là file trong thư mục code. Trả về Nothing và err nếu chưa có bản lưu.</summary>
        Public Shared Function ForSync(entries As IEnumerable(Of FileEntry), filePath As String, dirPath As String, ByRef err As String) As String
            If Not SnapshotStore.HasAny(dirPath) Then
                err = "Chưa có bản lưu code trong file VBA, hãy Export hoặc mở so sánh một lần trước"
                Return Nothing
            End If
            Dim snap As Dictionary(Of String, SnapshotFile) = SnapshotStore.ReadAll(dirPath)
            Dim opt As DiffOptions = SavedOptions()
            Dim files As New List(Of ReportFile)()
            For Each en As FileEntry In entries
                Dim oldText As String = ""
                Dim sf As SnapshotFile = Nothing
                Dim hasOld As Boolean = snap.TryGetValue(en.Name, sf)
                If hasOld Then oldText = sf.Text
                Dim newPath As String = Path.Combine(ExportService.CodeDirOf(dirPath), en.Name)
                Dim newText As String = ""
                Dim hasNew As Boolean = File.Exists(newPath)
                If hasNew Then
                    Try
                        newText = Normalizer.ReadNormalized(newPath)
                    Catch ex As Exception
                        hasNew = False
                        AppData.Log("Report: could not read " & newPath & ": " & ex.Message)
                    End Try
                End If
                Dim res As DiffResult = DiffEngine.Compare(oldText, newText, opt)
                files.Add(New ReportFile With {
                    .Name = en.Name, .TypeName = en.TypeName, .Result = res,
                    .LinesA = Count(res, True), .LinesB = Count(res, False),
                    .WrittenB = If(hasNew, WrittenAt(newPath), CType(Nothing, DateTime?)),
                    .StatusNote = If(Not hasNew, "Không có file", If(Not hasOld, "Không có trong file VBA", ""))
                })
            Next
            Dim info As New ReportInfo With {
                .CaptionA = "Cũ · code trong file VBA", .NameA = Path.GetFileName(filePath), .DirA = Path.GetDirectoryName(filePath), .TimeA = WrittenAt(filePath),
                .CaptionB = "Mới · file trong thư mục code", .NameB = Path.GetFileName(dirPath.TrimEnd("\"c, "/"c)), .DirB = Path.GetDirectoryName(dirPath.TrimEnd("\"c, "/"c)),
                .IgnoreNote = ReportBuilder.DescribeIgnore(opt)
            }
            Return ReportBuilder.Build(info, files)
        End Function
    End Class

End Namespace
