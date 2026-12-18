' File này làm việc với COM bằng late binding nên tắt Option Strict
Option Strict Off

Imports System.Threading

Namespace Hosts

    Public Class CompileResult
        ''' <summary>Đã chạy được lệnh Compile của VBA IDE.</summary>
        Public Property Ran As Boolean
        Public Property HasError As Boolean
        ''' <summary>Nội dung hộp thoại lỗi của VBA IDE (nguyên văn, theo ngôn ngữ Office).</summary>
        Public Property Message As String = ""
        ''' <summary>Component và dòng báo lỗi, rỗng nếu không xác định được.</summary>
        Public Property Location As String = ""
        ''' <summary>Lý do không chạy được Compile (khi Ran = False).</summary>
        Public Property Note As String = ""
        ''' <summary>Component, số dòng và nội dung dòng báo lỗi (v1.59.0), rỗng/0 nếu không xác định được.</summary>
        Public Property CompName As String = ""
        Public Property CompLine As Integer
        Public Property CodeLine As String = ""
    End Class

    ''' <summary>Một Reference của project VBA (v1.59.0).</summary>
    Public Class RefInfo
        Public Property Name As String = ""
        Public Property Description As String = ""
        Public Property Version As String = ""
        Public Property Path As String = ""
        Public Property Broken As Boolean
        Public Property BuiltIn As Boolean
    End Class

    ''' <summary>Compile project bằng lệnh Debug > Compile của VBA IDE. Lỗi compile hiện trong hộp thoại của IDE nên có luồng nền đọc rồi đóng hộp thoại đó.</summary>
    Friend NotInheritable Class VbeCompiler
        Private Sub New()
        End Sub

        Private Const CmdCompile As Integer = 578   ' ID lệnh "Compile VBAProject" của VBE

        Private NotInheritable Class DialogWatcher
            Implements IDisposable

            Private ReadOnly _pid As Integer
            Private _stop As Boolean
            Private ReadOnly _thread As Thread
            Public Text As String = ""
            ''' <summary>Hộp thoại đã có từ trước khi bắt đầu Compile (với BricsCAD là của người dùng): không đọc, không đóng.</summary>
            Private ReadOnly _existing As New HashSet(Of IntPtr)()

            Public Sub New(pid As Integer)
                _pid = pid
                Try
                    For Each d As IntPtr In NativeWin.Dialogs(pid)
                        _existing.Add(d)
                    Next
                Catch
                End Try
                _thread = New Thread(AddressOf Run) With {.IsBackground = True}
                _thread.Start()
            End Sub

            Private Sub Run()
                Do While Not _stop
                    Try
                        For Each d As IntPtr In NativeWin.Dialogs(_pid)
                            If _existing.Contains(d) Then Continue For
                            Dim t As String = NativeWin.DialogText(d)
                            If Text.Length = 0 AndAlso t.Length > 0 Then Text = t
                            NativeWin.CloseWindow(d)
                        Next
                    Catch
                    End Try
                    Thread.Sleep(100)
                Loop
            End Sub

            Public Sub Dispose() Implements IDisposable.Dispose
                _stop = True
                _thread.Join(500)
            End Sub
        End Class

        ''' <param name="hideWindows">True với Excel (đẩy cửa sổ IDE ra ngoài màn hình để không nháy). Không dùng với BricsCAD vì cửa sổ thuộc chương trình của người dùng.</param>
        Public Shared Function Compile(vbe As Object, proj As Object, pid As Integer, hideWindows As Boolean) As CompileResult
            Dim res As New CompileResult()
            If pid = 0 Then
                res.Note = "Không xác định được tiến trình của VBA IDE"
                Return res
            End If

            Dim hider As IDisposable = If(hideWindows, New VbeUnlocker.WindowHider(pid), Nothing)
            Dim shown As Boolean = False
            Dim ctl As Object = Nothing
            Try
                Try
                    vbe.MainWindow.Visible = True
                    shown = True
                Catch
                End Try
                vbe.ActiveVBProject = proj
                ctl = vbe.CommandBars.FindControl(System.Reflection.Missing.Value, CmdCompile)
                If ctl Is Nothing Then
                    res.Note = "VBA IDE không có lệnh Compile"
                    Return res
                End If
                If Not CBool(ctl.Enabled) Then
                    res.Note = "Lệnh Compile của VBA IDE đang bị mờ"
                    Return res
                End If

                Using w As New DialogWatcher(pid)
                    ctl.Execute()
                    ' Hộp thoại lỗi hiện sau khi compile xong: BricsCAD V19 trễ khoảng 0,4 giây, Excel với project 77 component trễ khoảng 0,8 giây
                    ' (đo bằng script, 300 ms từng bỏ sót lỗi). Dấu hiệu compile xong không lỗi: lệnh Compile chuyển sang mờ (đo trên Excel: sau khoảng 0,65 giây).
                    ' Vì vậy chờ tới khi thấy hộp thoại, hoặc lệnh bị mờ, hoặc hết thời gian tối đa
                    Dim waitMs As Integer = If(hideWindows, 8000, 1800)
                    Dim sw As Stopwatch = Stopwatch.StartNew()
                    Do While sw.ElapsedMilliseconds < waitMs AndAlso w.Text.Length = 0
                        Dim stillEnabled As Boolean = True
                        Try
                            stillEnabled = CBool(ctl.Enabled)
                        Catch
                        End Try
                        If Not stillEnabled Then Exit Do
                        Thread.Sleep(50)
                    Loop
                    If w.Text.Length = 0 Then Thread.Sleep(150)
                    If w.Text.Length > 0 Then Thread.Sleep(200)
                    If w.Text.Length > 0 Then
                        res.HasError = True
                        res.Message = w.Text.Trim()
                    End If
                End Using
                res.Ran = True
                If res.HasError Then res.Location = ErrorLocation(vbe, res)
            Catch ex As Exception
                res.Ran = False
                res.HasError = False
                res.Note = "Không chạy được Compile: " & ex.Message
            Finally
                ExcelHost.ReleaseCom(ctl)
                Try
                    If shown Then vbe.MainWindow.Visible = False
                Catch
                End Try
                If hider IsNot Nothing Then hider.Dispose()
            End Try
            Return res
        End Function

        ''' <summary>Sau lỗi compile, VBA IDE chọn đoạn code gây lỗi trong khung code đang active.</summary>
        Private Shared Function ErrorLocation(vbe As Object, res As CompileResult) As String
            Dim pane As Object = Nothing
            Dim cm As Object = Nothing
            Dim comp As Object = Nothing
            Try
                pane = vbe.ActiveCodePane
                If pane Is Nothing Then Return ""
                Dim sl As Integer, sc As Integer, el As Integer, ec As Integer
                pane.GetSelection(sl, sc, el, ec)
                cm = pane.CodeModule
                comp = cm.Parent
                Dim text As String = CStr(cm.Lines(sl, 1)).Trim()
                res.CompName = CStr(comp.Name)
                res.CompLine = sl
                res.CodeLine = text
                Return CStr(comp.Name) & ", dòng " & sl & If(text.Length > 0, vbCrLf & "  " & text, "")
            Catch
                Return ""
            Finally
                ExcelHost.ReleaseCom(comp)
                ExcelHost.ReleaseCom(cm)
                ExcelHost.ReleaseCom(pane)
            End Try
        End Function

        ''' <summary>Toàn bộ Reference của project (tên, mô tả, phiên bản, đường dẫn, MISSING). Nothing nếu không đọc được.</summary>
        Public Shared Function ReadReferences(proj As Object) As List(Of RefInfo)
            Dim result As New List(Of RefInfo)()
            Dim refs As Object = Nothing
            Try
                refs = proj.References
                Dim n As Integer = CInt(refs.Count)
                For i As Integer = 1 To n
                    Dim r As Object = refs.Item(i)
                    Try
                        Dim ri As New RefInfo()
                        ri.Name = CStr(r.Name)
                        Try : ri.Description = CStr(r.Description) : Catch : End Try
                        Try : ri.Version = CStr(r.Major) & "." & CStr(r.Minor) : Catch : End Try
                        Try : ri.Path = CStr(r.FullPath) : Catch : End Try
                        Try : ri.Broken = CBool(r.IsBroken) : Catch : End Try
                        Try : ri.BuiltIn = CBool(r.BuiltIn) : Catch : End Try
                        result.Add(ri)
                    Catch
                    Finally
                        ExcelHost.ReleaseCom(r)
                    End Try
                Next
            Catch ex As Exception
                Core.AppData.Log("Could not read the full reference list: " & ex.Message)
                Return Nothing
            Finally
                ExcelHost.ReleaseCom(refs)
            End Try
            Return result
        End Function

        ''' <summary>Tên các Reference bị MISSING. Rỗng nếu không có hoặc không đọc được.</summary>
        Public Shared Function MissingReferences(proj As Object) As List(Of String)
            Dim result As New List(Of String)()
            Dim refs As Object = Nothing
            Try
                refs = proj.References
                Dim n As Integer = CInt(refs.Count)
                For i As Integer = 1 To n
                    Dim r As Object = refs.Item(i)
                    Try
                        If CBool(r.IsBroken) Then
                            Dim name As String = CStr(r.Name)
                            Dim desc As String = ""
                            Try
                                desc = CStr(r.Description)
                            Catch
                            End Try
                            result.Add(If(desc.Length > 0 AndAlso desc <> name, name & " (" & desc & ")", name))
                        End If
                    Catch
                    Finally
                        ExcelHost.ReleaseCom(r)
                    End Try
                Next
            Catch ex As Exception
                Core.AppData.Log("Could not read the reference list: " & ex.Message)
            Finally
                ExcelHost.ReleaseCom(refs)
            End Try
            Return result
        End Function
    End Class

End Namespace
