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

        Public Function Export(filePath As String, tempDir As String, progress As Action(Of String),
                               Optional passwordProvider As Func(Of Integer, String) = Nothing) _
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
                Try
                    xl = CreateObject("Excel.Application")
                Catch ex As Exception
                    Throw New HostException("Không khởi tạo được Excel. Máy đã cài Excel chưa?" & vbCrLf & ex.Message)
                End Try
                pid = GetPid(xl)

                xl.Visible = False
                xl.DisplayAlerts = False
                xl.AutomationSecurity = msoAutomationSecurityForceDisable
                xl.EnableEvents = False

                progress("Đang mở file (chỉ đọc)")
                Try
                    wbs = xl.Workbooks
                    wb = wbs.Open(filePath, 0, True)
                Catch ex As Exception
                    Throw New HostException("Không mở được file bằng Excel (file hỏng, hoặc đặt mật khẩu mở file)." & vbCrLf & ex.Message)
                End Try

                Try
                    proj = wb.VBProject
                    Dim unused As Integer = CInt(proj.Protection)
                Catch ex As Exception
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

                comps = proj.VBComponents
                Dim count As Integer = CInt(comps.Count)
                For i As Integer = 1 To count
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

        Private Const MaxPasswordTries As Integer = 3

        Private Shared Sub UnlockProject(xl As Object, proj As Object, pid As Integer,
                                         passwordProvider As Func(Of Integer, String), progress As Action(Of String))
            For attempt As Integer = 1 To MaxPasswordTries
                progress("Project VBA đang khóa, chờ nhập mật khẩu")
                Dim pw As String = passwordProvider(attempt)
                If pw Is Nothing Then
                    Core.AppData.Log("Người dùng hủy nhập mật khẩu")
                    Throw New HostException("Đã hủy: project VBA đang khóa và chưa nhập mật khẩu")
                End If

                progress("Đang mở khóa project, vui lòng không thao tác bàn phím và chuột")
                Dim res As UnlockResult = VbeUnlocker.TryUnlock(xl, proj, pid, pw)
                pw = Nothing
                Core.AppData.Log("Mở khóa project VBA, lần " & attempt & ": " & res.ToString())

                Select Case res
                    Case UnlockResult.Success
                        Return
                    Case UnlockResult.WrongPassword
                        ' Hỏi lại
                    Case Else
                        Throw New HostException(
                            "Không điều khiển được hộp thoại mật khẩu của Excel (không thấy hộp thoại, hoặc gõ phím không vào)." & vbCrLf &
                            "Hãy mở khóa thủ công trong VBA IDE (Tools > VBAProject Properties > Protection), " &
                            "lưu thành bản sao rồi thử lại.")
                End Select
            Next
            Throw New HostException("Nhập sai mật khẩu " & MaxPasswordTries & " lần, đã dừng export")
        End Sub

        ''' <summary>File đang được mở nơi khác (thường là Excel của người dùng) thì không export.</summary>
        Private Shared Sub CheckNotOpenElsewhere(path As String)
            Try
                Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)
                End Using
            Catch ex As IOException
                Throw New HostException("File đang được mở ở chương trình khác (thường là Excel). Hãy đóng file rồi thử lại.")
            End Try
        End Sub

        Private Shared Function GetPid(xl As Object) As Integer
            Try
                Dim pid As Integer = 0
                GetWindowThreadProcessId(New IntPtr(CInt(xl.Hwnd)), pid)
                Return pid
            Catch
                Return 0
            End Try
        End Function

        Private Shared Sub ReleaseCom(o As Object)
            Try
                If o IsNot Nothing AndAlso Marshal.IsComObject(o) Then Marshal.FinalReleaseComObject(o)
            Catch
            End Try
        End Sub

        Private Shared Sub CloseExcel(xl As Object, wbs As Object, wb As Object, proj As Object, comps As Object, pid As Integer)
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

            ' Chỉ đụng tới đúng tiến trình Excel do tool tạo
            If pid > 0 Then
                Try
                    Dim p As Process = Process.GetProcessById(pid)
                    If Not p.WaitForExit(8000) Then
                        Core.AppData.Log("EXCEL.EXE (PID " & pid & ") không tự thoát, buộc đóng")
                        p.Kill()
                    End If
                Catch
                    ' Tiến trình đã thoát
                End Try
            End If
        End Sub
    End Class

End Namespace
