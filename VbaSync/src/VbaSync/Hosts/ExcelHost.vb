' File này làm việc với COM bằng late binding nên tắt Option Strict
Option Strict Off

Imports System.IO
Imports System.Runtime.InteropServices

Namespace Hosts

    Public Class ExcelHost
        Implements IVbaHost

        <DllImport("user32.dll")>
        Private Shared Function GetWindowThreadProcessId(hWnd As IntPtr, ByRef processId As Integer) As Integer
        End Function

        Private Const msoAutomationSecurityForceDisable As Integer = 3
        Private Const vbextProtectionLocked As Integer = 1

        Public ReadOnly Property LastCompile As CompileResult Implements IVbaHost.LastCompile

        ''' <summary>Hỏi mật khẩu mở file khi file Excel đặt mật khẩu (nhận số lần thử, trả về mật khẩu hoặc Nothing nếu hủy). Không có thì báo lỗi như trước.</summary>
        Public Property OpenPasswordProvider As Func(Of Integer, String)

        Private Const MaxOpenTries As Integer = 3

        ''' <summary>Mở file chỉ đọc; nếu không mở được vì mật khẩu mở file (file OOXML không phải ZIP, hoặc .xls) thì hỏi mật khẩu tối đa 3 lần.</summary>
        Friend Shared Function OpenWorkbook(wbs As Object, filePath As String, provider As Func(Of Integer, String), progress As Action(Of String),
                                          Optional readOnlyMode As Boolean = True) As Object
            Dim firstErr As Exception = Nothing
            ' File đã biết là đặt mật khẩu mở thì hỏi ngay (mở không mật khẩu sẽ treo ở hộp thoại ẩn của Excel)
            Dim encrypted As Boolean = Core.FileProbe.IsEncryptedWorkbook(filePath)
            If encrypted AndAlso provider Is Nothing Then
                Throw New HostException("File Excel đặt mật khẩu mở file nên không mở được (chưa có hộp nhập mật khẩu).")
            End If
            If Not encrypted Then
                Try
                    Return wbs.Open(filePath, 0, readOnlyMode)
                Catch ex As Exception
                    firstErr = ex
                End Try
            End If
            If provider Is Nothing OrElse (Not encrypted AndAlso Core.FileProbe.IsZip(filePath)) Then
                Throw New HostException("Không mở được file bằng Excel (file hỏng, hoặc đặt mật khẩu mở file)." & vbCrLf & If(firstErr Is Nothing, "", firstErr.Message))
            End If
            For attempt As Integer = 1 To MaxOpenTries
                progress("File đặt mật khẩu mở, chờ nhập mật khẩu")
                Dim pw As String = provider(attempt)
                If pw Is Nothing Then
                    Core.AppData.Log("User cancelled workbook open password entry")
                    Throw New HostException("Đã hủy: file đặt mật khẩu mở và chưa nhập mật khẩu")
                End If
                Try
                    Dim wb As Object = wbs.Open(filePath, 0, readOnlyMode, Type.Missing, pw)
                    pw = Nothing
                    Return wb
                Catch ex As Exception
                    pw = Nothing
                    Core.AppData.Log("Open workbook with password failed, attempt " & attempt)
                End Try
            Next
            Throw New HostException("Nhập sai mật khẩu mở file " & MaxOpenTries & " lần, hoặc file bị hỏng")
        End Function

        ''' <summary>Kết quả kiểm tra Reference lần gần nhất (v1.59.0): danh sách đầy đủ và số Reference MISSING (-1 = chưa kiểm hoặc không đọc được).</summary>
        Friend Shared LastRefs As List(Of RefInfo)
        Friend Shared LastMissingCount As Integer = -1

        Friend Shared Function TakeRefCount() As Integer
            Dim n As Integer = LastMissingCount
            LastMissingCount = -1
            Return n
        End Function

        ''' <summary>Có Reference MISSING thì hỏi người dùng (nếu có callback), không đồng ý thì hủy.</summary>
        Friend Shared Sub CheckReferences(proj As Object, confirm As Func(Of List(Of String), Boolean), cancelMessage As String)
            Dim missing As List(Of String) = VbeCompiler.MissingReferences(proj)
            LastRefs = VbeCompiler.ReadReferences(proj)
            LastMissingCount = If(LastRefs Is Nothing, -1, missing.Count)
            If missing.Count = 0 Then Return
            Core.AppData.Log("Missing references: " & String.Join(" | ", missing))
            If confirm IsNot Nothing AndAlso Not confirm(missing) Then
                Throw New HostCancelException(cancelMessage)
            End If
        End Sub

        Public Function Export(filePath As String, tempDir As String, progress As Action(Of String),
                               Optional passwordProvider As Func(Of Integer, String) = Nothing,
                               Optional confirmMissingRefs As Func(Of List(Of String), Boolean) = Nothing) _
            As List(Of ExportedComponent) Implements IVbaHost.Export

            If Not File.Exists(filePath) Then
                Throw New HostException("Không tìm thấy file: " & filePath)
            End If
            CheckNotOpenElsewhere(filePath)
            Directory.CreateDirectory(tempDir)

            Dim result As New List(Of ExportedComponent)()
            Dim xl As Object = Nothing
            Dim wbs As Object = Nothing
            Dim wb As Object = Nothing
            Dim proj As Object = Nothing
            Dim comps As Object = Nothing
            Dim pid As Integer = 0

            Try
                progress("Đang mở Excel")
                Dim pidsBefore As HashSet(Of Integer) = ExcelHost.ExcelPidsNow()
                Try
                    xl = CreateObject("Excel.Application")
                Catch ex As Exception
                    Throw New HostException("Không khởi tạo được Excel. Máy đã cài Excel chưa?" & vbCrLf & ex.Message)
                End Try
                pid = ResolvePid(xl, pidsBefore)
                CancelSource.RegisterPid(pid)

                xl.Visible = False
                xl.DisplayAlerts = False
                xl.AutomationSecurity = msoAutomationSecurityForceDisable
                xl.EnableEvents = False

                CancelSource.Check()
                progress("Đang mở file (chỉ đọc)")
                Try
                    wbs = xl.Workbooks
                    wb = OpenWorkbook(wbs, filePath, OpenPasswordProvider, progress)
                Catch ex As HostException
                    Throw
                Catch ex As Exception
                    ThrowIfExcelLost(ex)
                    Throw New HostException("Không mở được file bằng Excel (file hỏng, hoặc đặt mật khẩu mở file)." & vbCrLf & ex.Message)
                End Try

                Try
                    proj = wb.VBProject
                    Dim unused As Integer = CInt(proj.Protection)
                Catch ex As Exception
                    ThrowIfExcelLost(ex)
                    Throw New HostException(
                        "Chưa cho phép truy cập project VBA từ bên ngoài." & vbCrLf &
                        "Trong Excel: File > Options > Trust Center > Trust Center Settings > Macro Settings, " &
                        "bật 'Trust access to the VBA project object model', rồi thử lại.")
                End Try

                If CInt(proj.Protection) = vbextProtectionLocked Then
                    If passwordProvider Is Nothing Then
                        Throw New HostException(
                            "Project VBA đang khóa bằng mật khẩu nên không export được." & vbCrLf &
                            "Mở khóa trong VBA IDE (Tools > VBAProject Properties > Protection), lưu thành bản sao rồi thử lại.")
                    End If
                    UnlockProject(xl, proj, pid, passwordProvider, progress)
                End If

                CheckReferences(proj, confirmMissingRefs, "Đã hủy export")

                comps = proj.VBComponents
                Dim count As Integer = CInt(comps.Count)
                For i As Integer = 1 To count
                    CancelSource.Check()
                    Dim comp As Object = comps.Item(i)
                    Try
                        Dim name As String = CStr(comp.Name)
                        Dim kind As Integer = CInt(comp.Type)
                        Dim ext As String, typeName As String
                        Select Case kind
                            Case 1 : ext = ".bas" : typeName = "Module"
                            Case 2 : ext = ".cls" : typeName = "Class"
                            Case 3 : ext = ".frm" : typeName = "UserForm"
                            Case 100 : ext = ".cls" : typeName = "Document"
                            Case Else : ext = ".cls" : typeName = "Khác"
                        End Select

                        progress("Đang export " & name & " (" & i & "/" & count & ")")
                        comp.Export(Path.Combine(tempDir, name & ext))

                        Dim ec As New ExportedComponent With {.Name = name, .TypeName = typeName, .MainFile = name & ext}
                        If kind = 3 AndAlso File.Exists(Path.Combine(tempDir, name & ".frx")) Then
                            ec.ExtraFiles.Add(name & ".frx")
                        End If
                        result.Add(ec)
                    Finally
                        ReleaseCom(comp)
                    End Try
                Next
            Catch ex As HostException
                Throw
            Catch ex As Exception
                Throw New HostException("Lỗi khi export: " & ex.Message)
            Finally
                progress("Đang đóng Excel")
                CloseExcel(xl, wbs, wb, proj, comps, pid)
            End Try

            Return result
        End Function

        Public Function Import(filePath As String, workDir As String, items As List(Of ImportItem), progress As Action(Of String),
                               Optional passwordProvider As Func(Of Integer, String) = Nothing,
                               Optional confirmMissingRefs As Func(Of List(Of String), Boolean) = Nothing) As String _
            Implements IVbaHost.Import

            _LastCompile = Nothing
            If Not File.Exists(filePath) Then
                Throw New HostException("Không tìm thấy file: " & filePath)
            End If
            CheckNotOpenElsewhere(filePath)
            Directory.CreateDirectory(workDir)
            Dim copyPath As String = Path.Combine(workDir, Path.GetFileName(filePath))
            File.Copy(filePath, copyPath, True)

            Dim xl As Object = Nothing
            Dim wbs As Object = Nothing
            Dim wb As Object = Nothing
            Dim proj As Object = Nothing
            Dim comps As Object = Nothing
            Dim pid As Integer = 0

            Try
                progress("Đang mở Excel")
                Dim pidsBefore As HashSet(Of Integer) = ExcelHost.ExcelPidsNow()
                Try
                    xl = CreateObject("Excel.Application")
                Catch ex As Exception
                    Throw New HostException("Không khởi tạo được Excel. Máy đã cài Excel chưa?" & vbCrLf & ex.Message)
                End Try
                pid = ResolvePid(xl, pidsBefore)
                CancelSource.RegisterPid(pid)

                xl.Visible = False
                xl.DisplayAlerts = False
                xl.AutomationSecurity = msoAutomationSecurityForceDisable
                xl.EnableEvents = False

                CancelSource.Check()
                progress("Đang mở bản sao tạm của file")
                Try
                    wbs = xl.Workbooks
                    wb = OpenWorkbook(wbs, copyPath, OpenPasswordProvider, progress, False)
                Catch ex As HostException
                    Throw
                Catch ex As Exception
                    ThrowIfExcelLost(ex)
                    Throw New HostException("Không mở được file bằng Excel (file hỏng, hoặc đặt mật khẩu mở file)." & vbCrLf & ex.Message)
                End Try

                Try
                    proj = wb.VBProject
                    Dim unused As Integer = CInt(proj.Protection)
                Catch ex As Exception
                    ThrowIfExcelLost(ex)
                    Throw New HostException(
                        "Chưa cho phép truy cập project VBA từ bên ngoài." & vbCrLf &
                        "Trong Excel: File > Options > Trust Center > Trust Center Settings > Macro Settings, " &
                        "bật 'Trust access to the VBA project object model', rồi thử lại.")
                End Try

                If CInt(proj.Protection) = vbextProtectionLocked Then
                    If passwordProvider Is Nothing Then
                        Throw New HostException("Project VBA đang khóa bằng mật khẩu nên không import được.")
                    End If
                    UnlockProject(xl, proj, pid, passwordProvider, progress)
                End If

                CheckReferences(proj, confirmMissingRefs, "Đã hủy import")

                comps = proj.VBComponents
                For i As Integer = 0 To items.Count - 1
                    CancelSource.Check()
                    Dim item As ImportItem = items(i)
                    progress("Đang import " & item.Name & " (" & (i + 1) & "/" & items.Count & ")")
                    If item.IsDocument Then
                        ReplaceDocument(comps, item)
                    Else
                        ReplaceComponent(comps, item, i)
                    End If
                Next

                CancelSource.Check()
                progress("Đang compile")
                _LastCompile = VbeCompiler.Compile(xl.VBE, proj, pid, True)
                Core.AppData.Log("Compile: " & If(_LastCompile.Ran, If(_LastCompile.HasError, "errors: " & _LastCompile.Message.Replace(vbCrLf, " ") & " @ " & _LastCompile.Location.Replace(vbCrLf, " "), "OK"), "not run: " & _LastCompile.Note))

                CancelSource.Check()
                progress("Đang lưu")
                wb.Save()
            Catch ex As HostException
                Throw
            Catch ex As Exception
                Throw New HostException("Lỗi khi import: " & ex.Message)
            Finally
                progress("Đang đóng Excel")
                CloseExcel(xl, wbs, wb, proj, comps, pid)
            End Try

            Return copyPath
        End Function

        Friend Shared Function TryItem(comps As Object, name As String) As Object
            Try
                Return comps.Item(name)
            Catch
                Return Nothing
            End Try
        End Function

        ''' <summary>Document (ThisWorkbook, Sheet) không xóa/import được nên thay nội dung code.</summary>
        Friend Shared Sub ReplaceDocument(comps As Object, item As ImportItem)
            Dim comp As Object = TryItem(comps, item.Name)
            If comp Is Nothing Then
                Throw New HostException("Trong file VBA không có " & item.Name & " nên không thay được nội dung")
            End If
            Dim cm As Object = Nothing
            Try
                cm = comp.CodeModule
                Dim n As Integer = CInt(cm.CountOfLines)
                If n > 0 Then cm.DeleteLines(1, n)
                If item.Body.Length > 0 Then cm.AddFromString(item.Body)
            Finally
                ReleaseCom(cm)
                ReleaseCom(comp)
            End Try
        End Sub

        ''' <summary>Đổi tên component cũ, import bản mới rồi xóa bản cũ để không sinh tên kiểu Module11.</summary>
        Friend Shared Sub ReplaceComponent(comps As Object, item As ImportItem, index As Integer)
            Dim old As Object = TryItem(comps, item.Name)
            Dim added As Object = Nothing
            Try
                If old IsNot Nothing Then
                    If CInt(old.Type) = 100 Then
                        Throw New HostException(item.Name & " là Document trong file VBA nên không import như module")
                    End If
                    old.Name = "zzOld" & index
                End If

                Try
                    added = comps.Import(item.PreparedPath)
                Catch ex As Exception
                    Throw New HostException("Excel không import được " & item.FileName & ":" & vbCrLf & ex.Message & ReadVbeLog(item.PreparedPath))
                End Try
                Dim got As String = CStr(added.Name)
                If Not String.Equals(got, item.Name, StringComparison.OrdinalIgnoreCase) Then
                    Throw New HostException("Import " & item.FileName & " ra tên " & got & " thay vì " & item.Name &
                                            " (kiểm tra dòng Attribute VB_Name trong file)")
                End If

                If old IsNot Nothing Then comps.Remove(old)
            Finally
                ReleaseCom(added)
                ReleaseCom(old)
            End Try
        End Sub

        ''' <summary>Khi import lỗi, VBE ghi chi tiết vào file .log cạnh file đã import.</summary>
        Private Shared Function ReadVbeLog(importedFile As String) As String
            Try
                Dim p As String = Path.ChangeExtension(importedFile, ".log")
                If File.Exists(p) Then
                    Dim t As String = File.ReadAllText(p, Core.Normalizer.Cp932).Trim()
                    If t.Length > 600 Then t = t.Substring(0, 600) & "..."
                    If t.Length > 0 Then Return vbCrLf & vbCrLf & "Chi tiết từ VBE:" & vbCrLf & t
                End If
            Catch
            End Try
            Return ""
        End Function

        Private Const MaxPasswordTries As Integer = 3

        Private Shared Sub UnlockProject(xl As Object, proj As Object, pid As Integer,
                                         passwordProvider As Func(Of Integer, String), progress As Action(Of String))
            For attempt As Integer = 1 To MaxPasswordTries
                progress("Project VBA đang khóa, chờ nhập mật khẩu")
                Dim pw As String = passwordProvider(attempt)
                If pw Is Nothing Then
                    Core.AppData.Log("User cancelled password entry")
                    Throw New HostException("Đã hủy: project VBA đang khóa và chưa nhập mật khẩu")
                End If

                progress("Đang mở khóa project, vui lòng không thao tác bàn phím và chuột")
                Dim res As UnlockResult = VbeUnlocker.TryUnlock(xl, proj, pid, pw)
                pw = Nothing
                Core.AppData.Log("Unlock VBA project, attempt " & attempt & ": " & res.ToString())

                Select Case res
                    Case UnlockResult.Success
                        Return
                    Case UnlockResult.WrongPassword
                    Case Else
                        Throw New HostException(
                            "Không điều khiển được hộp thoại mật khẩu của Excel (không thấy hộp thoại, hoặc gõ phím không vào)." & vbCrLf &
                            "Hãy mở khóa thủ công trong VBA IDE (Tools > VBAProject Properties > Protection), " &
                            "lưu thành bản sao rồi thử lại.")
                End Select
            Next
            Throw New HostException("Nhập sai mật khẩu " & MaxPasswordTries & " lần, đã dừng")
        End Sub

        ''' <summary>Excel bị đóng giữa chừng (tiến trình bị dừng, RPC ngắt) thì báo đúng nguyên nhân, không báo nhầm là chưa bật Trust access.</summary>
        Friend Shared Sub ThrowIfExcelLost(ex As Exception)
            Dim ce As COMException = TryCast(ex, COMException)
            If ce Is Nothing Then Return
            Select Case CUInt(ce.ErrorCode And &HFFFFFFFFL)
                Case &H800706BAUI, &H800706BEUI, &H80010108UI, &H80010007UI, &H800706BFUI
                    Throw New HostException("Excel đã bị đóng giữa chừng (tiến trình Excel bị dừng hoặc mất kết nối)." & vbCrLf & "File gốc không bị thay đổi, hãy thử lại.")
            End Select
        End Sub
        ''' <summary>File đang được mở nơi khác (thường là Excel của người dùng) thì không export.</summary>
        Friend Shared Sub CheckNotOpenElsewhere(path As String)
            Try
                Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)
                End Using
            Catch ex As IOException
                Throw New HostException("File đang được mở ở chương trình khác (thường là Excel). Hãy đóng file rồi thử lại.")
            End Try
        End Sub

        ''' <summary>Chỉ dùng cho test tự động: ép GetPid trả 0 như khi Excel không trả được Hwnd.</summary>
        Friend Shared DebugNoHwndPid As Boolean

        Friend Shared Function ExcelPidsNow() As HashSet(Of Integer)
            Dim s As New HashSet(Of Integer)()
            Try
                For Each p As Process In Process.GetProcessesByName("EXCEL")
                    s.Add(p.Id)
                Next
            Catch
            End Try
            Return s
        End Function

        ''' <summary>PID của Excel vừa tạo. Không lấy được từ Hwnd thì lấy tiến trình EXCEL duy nhất mới xuất hiện từ lúc tạo (có nhiều hơn một thì trả 0, không đoán để khỏi dừng nhầm Excel của người dùng).</summary>
        Friend Shared Function ResolvePid(xl As Object, before As HashSet(Of Integer)) As Integer
            Dim pid As Integer = GetPid(xl)
            If pid > 0 OrElse before Is Nothing Then Return pid
            Try
                Dim fresh As List(Of Process) = Process.GetProcessesByName("EXCEL").Where(Function(p) Not before.Contains(p.Id)).ToList()
                If fresh.Count = 1 Then
                    Core.AppData.Log("Excel PID taken from the new process list (Hwnd gave none): " & fresh(0).Id)
                    Return fresh(0).Id
                End If
            Catch
            End Try
            Return 0
        End Function

        Friend Shared Function GetPid(xl As Object) As Integer
            If DebugNoHwndPid Then Return 0
            Try
                Dim pid As Integer = 0
                GetWindowThreadProcessId(New IntPtr(CInt(xl.Hwnd)), pid)
                Return pid
            Catch
                Return 0
            End Try
        End Function

        Friend Shared Sub ReleaseCom(o As Object)
            Try
                If o IsNot Nothing AndAlso Marshal.IsComObject(o) Then Marshal.FinalReleaseComObject(o)
            Catch
            End Try
        End Sub

        Friend Shared Sub CloseExcel(xl As Object, wbs As Object, wb As Object, proj As Object, comps As Object, pid As Integer)
            Try
                If wb IsNot Nothing Then wb.Close(False)
            Catch
            End Try
            ReleaseCom(comps)
            ReleaseCom(proj)
            ReleaseCom(wb)
            ReleaseCom(wbs)
            Try
                If xl IsNot Nothing Then xl.Quit()
            Catch
            End Try
            ReleaseCom(xl)

            GC.Collect()
            GC.WaitForPendingFinalizers()
            GC.Collect()

            Dim started As DateTime = CancelSource.StartOf(pid)
            CancelSource.UnregisterPid(pid)
            ' Chỉ đụng tới đúng tiến trình Excel do tool tạo (kiểm tên và giờ bắt đầu, phòng PID bị dùng lại)
            If pid > 0 Then
                Try
                    Dim p As Process = Process.GetProcessById(pid)
                    If CancelSource.IsSame(p, "EXCEL", started) AndAlso Not p.WaitForExit(8000) Then
                        Core.AppData.Log("EXCEL.EXE (PID " & pid & ") did not exit by itself, forced close")
                        CancelSource.KillIfSame(p, "EXCEL", started)
                    End If
                Catch
                End Try
            End If
        End Sub
    End Class

End Namespace
