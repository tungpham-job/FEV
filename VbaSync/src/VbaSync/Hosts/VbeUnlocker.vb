' File này làm việc với COM bằng late binding nên tắt Option Strict
Option Strict Off

Imports System.Threading

Namespace Hosts

    Friend Enum UnlockResult
        Success
        WrongPassword
        NoDialog
        InputFailed
    End Enum

    ''' <summary>Mở khóa project VBA bằng hộp thoại mật khẩu của VBA IDE (lệnh VBAProject Properties), gõ bằng phím thật. Không đổi file gốc.</summary>
    Friend NotInheritable Class VbeUnlocker
        Private Sub New()
        End Sub

        Private Const CmdProjectProperties As Integer = 2578   ' ID lệnh "VBAProject Properties..." của VBE
        Private Const IdPasswordEdit As Integer = 5470         ' ô nhập của hộp thoại mật khẩu
        Private Const IdPropertiesTab As Integer = 12320       ' thanh tab của hộp thoại Properties (hiện ra khi mật khẩu đúng)

        ''' <summary>Luồng nền đẩy cửa sổ VBA IDE và hộp thoại ra ngoài màn hình để không nháy lên. Vẫn có thể nháy rất ngắn lúc cửa sổ vừa tạo.</summary>
        Friend NotInheritable Class WindowHider
            Implements IDisposable

            Private ReadOnly _pid As Integer
            Private _stop As Boolean
            Private ReadOnly _thread As Thread

            Public Sub New(pid As Integer)
                _pid = pid
                _thread = New Thread(AddressOf Run) With {.IsBackground = True}
                _thread.Start()
            End Sub

            Private Sub Run()
                Do While Not _stop
                    Try
                        For Each h As IntPtr In NativeWin.VisibleWindows(_pid)
                            NativeWin.MoveOffscreen(h)
                        Next
                    Catch
                    End Try
                    Thread.Sleep(5)
                Loop
            End Sub

            Public Sub Dispose() Implements IDisposable.Dispose
                _stop = True
                _thread.Join(500)
            End Sub
        End Class

        Public Shared Function TryUnlock(xl As Object, proj As Object, pid As Integer, password As String, Optional useVirtualKeys As Boolean = False) As UnlockResult
            Using New WindowHider(pid)
                Return TryUnlockCore(xl, proj, pid, password, useVirtualKeys)
            End Using
        End Function

        Private Shared Function TryUnlockCore(xl As Object, proj As Object, pid As Integer, password As String, useVirtualKeys As Boolean) As UnlockResult
            Dim vbeShown As Boolean = False
            Try
                xl.VBE.MainWindow.Visible = True
                vbeShown = True
                xl.VBE.ActiveVBProject = proj
                xl.VBE.CommandBars.FindControl(1, CmdProjectProperties).Execute()

                Dim dlg As IntPtr = WaitFor(Function() NativeWin.FindDialogWith(pid, IdPasswordEdit), 8000)
                If dlg = IntPtr.Zero Then Return UnlockResult.NoDialog

                If Not TypePassword(dlg, password, useVirtualKeys) Then
                    CloseAllDialogs(pid)
                    Return UnlockResult.InputFailed
                End If
                If Not NativeWin.IsForeground(dlg) Then
                    NativeWin.ClearEdit(dlg, IdPasswordEdit)
                    CloseAllDialogs(pid)
                    Return UnlockResult.InputFailed
                End If
                NativeWin.PressEnter()

                ' Chờ kết quả: hộp thoại Properties hiện ra (đúng), hoặc hộp báo lỗi (sai), hoặc hộp mật khẩu biến mất
                Dim sw As Stopwatch = Stopwatch.StartNew()
                Do While sw.ElapsedMilliseconds < 10000
                    Thread.Sleep(250)
                    If NativeWin.FindDialogWith(pid, IdPropertiesTab) <> IntPtr.Zero Then Exit Do
                    Dim all As List(Of IntPtr) = NativeWin.Dialogs(pid)
                    If all.Any(Function(d) Not NativeWin.HasChild(d, IdPasswordEdit)) Then Exit Do
                    If all.Count = 0 Then Exit Do
                Loop

                CloseAllDialogs(pid)
                ' Kết quả cuối cùng dựa vào chính trạng thái của project
                Return If(CInt(proj.Protection) = 0, UnlockResult.Success, UnlockResult.WrongPassword)
            Finally
                Try
                    CloseAllDialogs(pid)
                    If vbeShown Then xl.VBE.MainWindow.Visible = False
                Catch
                End Try
            End Try
        End Function

        ''' <summary>Gõ mật khẩu và kiểm tra số ký tự trong ô (không đọc nội dung). Thử lại một lần nếu lệch.</summary>
        Private Shared Function TypePassword(dlg As IntPtr, password As String, useVirtualKeys As Boolean) As Boolean
            For attempt As Integer = 1 To 2
                NativeWin.ClearEdit(dlg, IdPasswordEdit)
                NativeWin.Foreground(dlg)
                Thread.Sleep(300)
                ' Phím đi vào cửa sổ đang giữ focus: hộp thoại không phải foreground (người dùng vừa bấm sang chỗ khác) thì không gõ
                If Not NativeWin.IsForeground(dlg) Then
                    Thread.Sleep(300)
                    Continue For
                End If
                Dim typed As Boolean = If(useVirtualKeys, NativeWin.TypeTextVk(password, dlg), NativeWin.TypeText(password, dlg))
                If Not typed Then Continue For
                Thread.Sleep(200)
                If NativeWin.EditLength(dlg, IdPasswordEdit) = password.Length Then Return True
            Next
            NativeWin.ClearEdit(dlg, IdPasswordEdit)
            Return False
        End Function

        Private Shared Function WaitFor(probe As Func(Of IntPtr), timeoutMs As Integer) As IntPtr
            Dim sw As Stopwatch = Stopwatch.StartNew()
            Do While sw.ElapsedMilliseconds < timeoutMs
                Dim h As IntPtr = probe()
                If h <> IntPtr.Zero Then Return h
                Thread.Sleep(200)
            Loop
            Return IntPtr.Zero
        End Function

        Private Shared Sub CloseAllDialogs(pid As Integer)
            For i As Integer = 1 To 4
                Dim all As List(Of IntPtr) = NativeWin.Dialogs(pid)
                If all.Count = 0 Then Return
                For Each d As IntPtr In all
                    NativeWin.CloseWindow(d)
                Next
                Thread.Sleep(300)
            Next
        End Sub
    End Class

End Namespace
