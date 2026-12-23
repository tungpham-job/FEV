Imports System.Drawing
Imports System.IO
Imports VbaSync.Controls

Namespace Core

    Public Enum DropZoneState
        Hot
        Idle
        Bad
    End Enum

    Public Enum DropZoneIcon
        UploadFile
        Folder
    End Enum

    ''' <summary>Nội dung một vùng thả trên thẻ khi đang kéo file: sáng (nhận), mờ (không phải đích) hoặc đỏ (từ chối).</summary>
    Public NotInheritable Class DropZoneInfo
        Public Property State As DropZoneState
        Public Property Title As String = ""
        Public Property Subtitle As String = ""
        Public Property Icon As DropZoneIcon = DropZoneIcon.UploadFile
        Public Property Accent As Color = Color.Empty
    End Class

    ''' <summary>Kết quả phân tích những gì đang kéo: có nhận được không, thẻ trái và thẻ phải hiển thị gì.</summary>
    Public NotInheritable Class DropPlan
        Public Property Accept As Boolean
        Public Property LeftZone As DropZoneInfo
        Public Property RightZone As DropZoneInfo
        ''' <summary>Chữ giữa hai thẻ (chỉ Compare khi kéo 2 mục hợp lệ), rỗng thì không hiện.</summary>
        Public Property Pill As String = ""
    End Class

    ''' <summary>
    ''' Phân tích danh sách đường dẫn đang kéo (đọc được ngay lúc kéo, trước khi thả) để hiển thị đúng vùng thả.
    ''' Các quy tắc nhận/từ chối khớp với MainForm.HandleSyncDrop và ComparePanel.HandleDrop/SetFile.
    ''' </summary>
    Public NotInheritable Class DropPlanner
        Private Sub New()
        End Sub

        Private Shared Function NameOf_(p As String) As String
            Dim t As String = If(p.Length > 3, p.TrimEnd("\"c), p)
            Dim n As String = Path.GetFileName(t)
            Return If(n.Length > 0, n, p)
        End Function

        Private Shared Function Zone(state As DropZoneState, icon As DropZoneIcon, accent As Color, title As String, subtitle As String) As DropZoneInfo
            Return New DropZoneInfo() With {.State = state, .Icon = icon, .Accent = accent, .Title = title, .Subtitle = subtitle}
        End Function

        Private Shared Function CountText(files As Integer, dirs As Integer, total As Integer) As String
            If dirs = 0 AndAlso files = total Then Return String.Format(Loc.T("Bạn đang kéo {0} file"), total)
            If files = 0 AndAlso dirs = total Then Return String.Format(Loc.T("Bạn đang kéo {0} thư mục"), total)
            Return String.Format(Loc.T("Bạn đang kéo {0} mục"), total)
        End Function

        Private Shared Function UnsupportedTitle(p As String) As String
            Dim ext As String = Path.GetExtension(p)
            Return If(ext.Length > 0, String.Format(Loc.T("Không hỗ trợ file {0}"), ext), Loc.T("Không hỗ trợ file này"))
        End Function

#Region "Sync"

        Private Shared Function SyncFileOk(p As String) As Boolean
            Dim ext As String = Path.GetExtension(p).ToLowerInvariant()
            Return ext = ".xlsm" OrElse ext = ".xlam" OrElse LegacyFiles.IsXls(p) OrElse ext = ".dvb" OrElse WordFiles.IsWordVba(p)
        End Function

        Private Shared Function SyncFileZone(p As String) As DropZoneInfo
            Dim ext As String = Path.GetExtension(p).ToLowerInvariant()
            If SyncFileOk(p) Then
                Dim cad As Boolean = (ext = ".dvb")
                Dim word As Boolean = WordFiles.HasWordMacroExt(p)
                Return Zone(DropZoneState.Hot, DropZoneIcon.UploadFile, If(cad, Palette.Cad, If(word, Palette.Word, Palette.Green)),
                            String.Format(Loc.T("Thả để chọn {0}"), NameOf_(p)),
                            Loc.T(If(cad, "File CAD (.dvb)", If(word, "File Word có VBA (.docm, .dotm, .doc)", "File Excel có VBA (.xlsm, .xlam, .xls)"))))
            End If
            Dim wt As String = "", ws As String = ""
            If WordFiles.Reject(p, wt, ws) Then
                Return Zone(DropZoneState.Bad, DropZoneIcon.UploadFile, Color.Empty, Loc.T(wt), Loc.T(ws))
            End If
            Return Zone(DropZoneState.Bad, DropZoneIcon.UploadFile, Color.Empty, UnsupportedTitle(p), Loc.T("Chỉ nhận .xlsm · .xlam · .xls · .docm · .dotm · .doc · .dvb"))
        End Function

        Private Shared Function SyncDirZone(p As String) As DropZoneInfo
            Return Zone(DropZoneState.Hot, DropZoneIcon.Folder, Palette.Orange, Loc.T("Thả để chọn thư mục"), NameOf_(p))
        End Function

        ''' <summary>Tab Sync: nhận 1 file (.xlsm .xlam .xls .docm .dotm .doc .dvb), 1 thư mục, hoặc 1 file cùng 1 thư mục.</summary>
        Public Shared Function ForSync(paths As String()) As DropPlan
            Dim plan As New DropPlan()
            Dim files As New List(Of String)()
            Dim dirs As New List(Of String)()
            For Each p As String In paths
                If File.Exists(p) Then
                    files.Add(p)
                ElseIf Directory.Exists(p) Then
                    dirs.Add(p)
                End If
            Next
            Dim total As Integer = paths.Length
            If files.Count + dirs.Count <> total OrElse total = 0 Then
                plan.LeftZone = Zone(DropZoneState.Bad, DropZoneIcon.UploadFile, Color.Empty, Loc.T("Không đọc được mục đang kéo"), "")
                plan.RightZone = Zone(DropZoneState.Idle, DropZoneIcon.Folder, Color.Empty, Loc.T("Thư mục code"), "")
                Return plan
            End If

            Dim idleFile As DropZoneInfo = Zone(DropZoneState.Idle, DropZoneIcon.UploadFile, Color.Empty, Loc.T("File VBA"), Loc.T("Thư mục sẽ vào thẻ Thư mục code"))
            Dim idleDir As DropZoneInfo = Zone(DropZoneState.Idle, DropZoneIcon.Folder, Color.Empty, Loc.T("Thư mục code"), Loc.T("File sẽ vào thẻ File VBA"))

            If total = 1 AndAlso files.Count = 1 Then
                plan.LeftZone = SyncFileZone(files(0))
                plan.RightZone = idleDir
                plan.Accept = SyncFileOk(files(0))
            ElseIf total = 1 Then
                plan.LeftZone = idleFile
                plan.RightZone = SyncDirZone(dirs(0))
                plan.Accept = True
            ElseIf total = 2 AndAlso files.Count = 1 AndAlso dirs.Count = 1 Then
                plan.LeftZone = SyncFileZone(files(0))
                If SyncFileOk(files(0)) Then
                    plan.RightZone = SyncDirZone(dirs(0))
                    plan.Accept = True
                Else
                    plan.RightZone = Zone(DropZoneState.Idle, DropZoneIcon.Folder, Color.Empty, Loc.T("Thư mục code"), Loc.T("Cả hai mục phải hợp lệ"))
                End If
            Else
                Dim sub1 As String = CountText(files.Count, dirs.Count, total)
                plan.LeftZone = Zone(DropZoneState.Bad, DropZoneIcon.UploadFile, Color.Empty, Loc.T("Chỉ nhận 1 mục mỗi lần"), sub1)
                plan.RightZone = Zone(DropZoneState.Bad, DropZoneIcon.Folder, Color.Empty, Loc.T("Chỉ nhận 1 mục mỗi lần"), sub1)
            End If
            Return plan
        End Function

#End Region

#Region "Compare"

        Private Shared Function BadZones(plan As DropPlan, title As String, subtitle As String) As DropPlan
            plan.LeftZone = Zone(DropZoneState.Bad, DropZoneIcon.UploadFile, Color.Empty, title, subtitle)
            plan.RightZone = Zone(DropZoneState.Bad, DropZoneIcon.UploadFile, Color.Empty, title, subtitle)
            plan.Accept = False
            Return plan
        End Function

        ''' <summary>Lỗi khi đặt p cạnh other (other rỗng nếu thẻ kia chưa có). Nothing nếu hợp lệ. Cùng quy tắc với ComparePanel.SetFile.</summary>
        Private Shared Function PairError(p As String, other As String, ByRef subtitle As String) As String
            Dim isDir As Boolean = CompareService.IsDir(p)
            If other.Length > 0 AndAlso isDir <> CompareService.IsDir(other) Then
                subtitle = Loc.T("Hai thẻ phải cùng loại")
                Return Loc.T("Không thể so sánh file với thư mục")
            End If
            If Not isDir Then
                If Not CompareService.IsSupported(p) Then
                    Dim wt As String = "", ws As String = ""
                    If WordFiles.CompareReject(p, wt, ws) Then
                        subtitle = Loc.T(ws)
                        Return Loc.T(wt)
                    End If
                    subtitle = Loc.T("Hỗ trợ .xlsm, .xlam, .xlsx, .xls, .docm, .dotm, .doc, .docx, .dotx, .dvb, .dwg và file text")
                    Return UnsupportedTitle(p)
                End If
                If other.Length > 0 AndAlso Not CompareService.Compatible(p, other) Then
                    subtitle = Loc.T("Excel, Word, .dvb, .dwg hoặc file text cùng đuôi")
                    Return Loc.T("Hai file phải cùng loại")
                End If
            End If
            Return Nothing
        End Function

        Private Shared Function AccentFor(p As String) As Color
            ' Cùng bảng màu loại file với thẻ File ở tab Compare: thư mục cam, text tím, .dvb hồng mận, .dwg xanh ngọc, Word xanh dương, Excel xanh lục
            If CompareService.IsDir(p) Then Return Palette.Orange
            If CompareService.IsText(p) Then Return Palette.Violet
            If DwgCompare.IsDrawing(p) Then Return Palette.Dwg
            If CompareService.IsCad(p) Then Return Palette.Cad
            Return If(WordFiles.IsCompareWord(p), Palette.Word, Palette.Green)
        End Function

        Private Shared Function Stamp(p As String) As String
            Dim t As DateTime = If(Directory.Exists(p), Directory.GetLastWriteTime(p), File.GetLastWriteTime(p))
            Return String.Format(Loc.T("Sửa lúc {0}"), t.ToString("yyyy/MM/dd HH:mm"))
        End Function

        ''' <param name="curA">File/thư mục đang ở thẻ A (rỗng nếu chưa có).</param>
        ''' <param name="hover">0: chưa rê vào thẻ nào; 1: đang rê vào thẻ A; 2: thẻ B.</param>
        Public Shared Function ForCompare(paths As String(), curA As String, curB As String, hover As Integer) As DropPlan
            Dim plan As New DropPlan()
            curA = If(curA, "")
            curB = If(curB, "")
            If paths.Length = 0 OrElse Not paths.All(Function(p) File.Exists(p) OrElse Directory.Exists(p)) Then
                Return BadZones(plan, Loc.T("Không đọc được mục đang kéo"), "")
            End If
            If paths.Length > 2 Then
                Return BadZones(plan, Loc.T("Chỉ nhận tối đa 2 mục"), String.Format(Loc.T("Bạn đang kéo {0} mục"), paths.Length))
            End If
            Dim green As Color = Palette.Green

            If paths.Length = 2 Then
                Dim sub2 As String = ""
                Dim err As String = Nothing
                If CompareService.IsDir(paths(0)) <> CompareService.IsDir(paths(1)) Then
                    err = Loc.T("Không thể so sánh file với thư mục")
                    sub2 = Loc.T("Hai thẻ phải cùng loại")
                Else
                    For Each p As String In paths
                        If Not CompareService.IsDir(p) AndAlso Not CompareService.IsSupported(p) Then
                            Dim wt As String = "", ws As String = ""
                            If WordFiles.CompareReject(p, wt, ws) Then
                                err = Loc.T(wt)
                                sub2 = Loc.T(ws)
                            Else
                                err = UnsupportedTitle(p)
                                sub2 = Loc.T("Hỗ trợ .xlsm, .xlam, .xlsx, .xls, .docm, .dotm, .doc, .docx, .dotx, .dvb, .dwg và file text")
                            End If
                            Exit For
                        End If
                    Next
                    If err Is Nothing AndAlso Not CompareService.IsDir(paths(0)) AndAlso Not CompareService.Compatible(paths(0), paths(1)) Then
                        err = Loc.T("Hai file phải cùng loại")
                        sub2 = Loc.T("Excel, Word, .dvb, .dwg hoặc file text cùng đuôi")
                    End If
                End If
                If err IsNot Nothing Then Return BadZones(plan, err, sub2)
                Dim older As String = paths(0)
                Dim newer As String = paths(1)
                Dim t0 As DateTime = If(Directory.Exists(older), Directory.GetLastWriteTime(older), File.GetLastWriteTime(older))
                Dim t1 As DateTime = If(Directory.Exists(newer), Directory.GetLastWriteTime(newer), File.GetLastWriteTime(newer))
                If t1 < t0 Then
                    older = paths(1)
                    newer = paths(0)
                End If
                Dim ic As DropZoneIcon = If(CompareService.IsDir(older), DropZoneIcon.Folder, DropZoneIcon.UploadFile)
                plan.LeftZone = Zone(DropZoneState.Hot, ic, AccentFor(older), String.Format(Loc.T("File A (cũ): {0}"), NameOf_(older)), Stamp(older))
                plan.RightZone = Zone(DropZoneState.Hot, ic, AccentFor(newer), String.Format(Loc.T("File B (mới): {0}"), NameOf_(newer)), Stamp(newer))
                plan.Pill = Loc.T("Tự xếp theo ngày sửa:" & vbLf & "cũ vào A, mới vào B")
                plan.Accept = True
                Return plan
            End If

            ' Một mục: thả ở ngoài thẻ thì vào thẻ A nếu A trống, không thì thay thẻ B; rê vào một thẻ thì vào thẻ đó
            Dim item As String = paths(0)
            Dim defaultIsA As Boolean = (curA.Length = 0)
            Dim targetIsA As Boolean = If(hover = 1, True, If(hover = 2, False, defaultIsA))
            Dim existing As String = If(targetIsA, curA, curB)
            Dim other As String = If(targetIsA, curB, curA)
            Dim side As String = If(targetIsA, "A", "B")
            Dim errSub As String = ""
            Dim errTitle As String = PairError(item, other, errSub)
            Dim icon As DropZoneIcon = If(CompareService.IsDir(item), DropZoneIcon.Folder, DropZoneIcon.UploadFile)

            Dim target As DropZoneInfo
            If errTitle IsNot Nothing Then
                target = Zone(DropZoneState.Bad, icon, Color.Empty, errTitle, errSub)
            Else
                Dim title As String
                If existing.Length > 0 Then
                    title = Loc.T("Thả để thay File " & side)
                Else
                    title = Loc.T(If(targetIsA, "Thả để đặt làm File A (cũ)", "Thả để đặt làm File B (mới)"))
                End If
                Dim subt As String = If(existing.Length > 0, String.Format(Loc.T("{0} thay cho {1}"), NameOf_(item), NameOf_(existing)), NameOf_(item))
                target = Zone(DropZoneState.Hot, icon, AccentFor(item), title, subt)
                plan.Accept = True
            End If

            Dim otherOccupied As Boolean = other.Length > 0
            Dim otherSide As String = If(targetIsA, "B", "A")
            Dim idle As DropZoneInfo = Zone(DropZoneState.Idle, DropZoneIcon.UploadFile, Color.Empty,
                                            Loc.T(If(otherOccupied, "Rê vào đây để thay File " & otherSide, "Rê vào đây để đặt làm File " & otherSide)),
                                            Loc.T(If(defaultIsA, "Thả ở ngoài thẻ: vào File A", "Thả ở ngoài thẻ: thay File B")))
            If targetIsA Then
                plan.LeftZone = target
                plan.RightZone = idle
            Else
                plan.LeftZone = idle
                plan.RightZone = target
            End If
            Return plan
        End Function

#End Region

    End Class

End Namespace