' File này làm việc với COM bằng late binding nên tắt Option Strict
Option Strict Off

Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Threading

Namespace Hosts

    ''' <summary>
    ''' BricsCAD: làm việc trực tiếp trên project đang nạp trong BricsCAD (không có bản sao tạm như Excel),
    ''' nên Import chỉ chạy khi project không có thay đổi chưa lưu, và lưu bằng lệnh Save của VBE.
    ''' </summary>
    Public Class CadHost
        Implements IVbaHost

        Private Const AppProgId As String = "BricscadApp.AcadApplication"
        Private Const vbextProtectionLocked As Integer = 1
        Private Const SaveCommandId As Integer = 3
        Private Const SaveWaitSeconds As Integer = 20

        Private NotInheritable Class Session
            Public App As Object
            Public Project As Object
            Public LoadedByUs As Boolean
            ''' <summary>BricsCAD này do VbaSync mở (ẩn) cho lần thao tác này nên sẽ đóng khi xong. BricsCAD do người dùng mở thì không bao giờ đóng.</summary>
            Public LaunchedByUs As Boolean
            ''' <summary>Dùng BricsCAD của phiên chung (BeginBatch): không đóng, không giải phóng COM của app, chỉ gỡ project đã nạp.</summary>
            Public FromBatch As Boolean
        End Class

        ''' <summary>/automation: BricsCAD không dựng khung cửa sổ chính và không hiện cửa sổ chào, dùng cho điều khiển qua COM (đã thử trên V19 x86).</summary>
        Private Const AutomationArgs As String = "/automation"
        Private Const StartTimeoutSeconds As Integer = 120
        Private Const QuitWaitSeconds As Integer = 10

        ' Tiến trình BricsCAD do chính VbaSync vừa mở (0 nếu không có), kèm giờ bắt đầu để không dừng nhầm tiến trình khác trùng PID
        Private Shared _launchedPid As Integer
        Private Shared _launchedStart As DateTime

        ' Phiên chung cho Compare: một BricsCAD dùng cho cả hai file (mở một lần, nạp-export-gỡ từng file, đóng một lần)
        Private Shared _batchApp As Object
        Private Shared _batchLaunched As Boolean

        Private NotInheritable Class BatchScope
            Implements IDisposable
            Public Sub Dispose() Implements IDisposable.Dispose
                EndBatch()
            End Sub
        End Class

        ''' <summary>Mở (hoặc nối vào) BricsCAD một lần cho nhiều lần Export liên tiếp. Dispose: BricsCAD do VbaSync mở thì đóng, BricsCAD của người dùng thì để nguyên.</summary>
        Public Shared Function BeginBatch(progress As Action(Of String)) As IDisposable
            Dim launched As Boolean = False
            Dim app As Object = GetApp(progress, True, launched)
            _batchApp = app
            _batchLaunched = launched
            Return New BatchScope()
        End Function

        Private Shared Sub EndBatch()
            Dim app As Object = _batchApp
            If app Is Nothing Then Return
            Dim launched As Boolean = _batchLaunched
            _batchApp = Nothing
            _batchLaunched = False
            If launched Then QuitLaunched(app)
            ExcelHost.ReleaseCom(app)
            GC.Collect()
            GC.WaitForPendingFinalizers()
        End Sub
        ''' <summary>Mở bản sao .dwg trong BricsCAD của phiên chung (BeginBatch), lưu ra DXF rồi đóng bản vẽ. dwgCopy phải là bản sao trong thư mục tạm.</summary>
        Friend Shared Sub SaveAsDxf(dwgCopy As String, dxfPath As String, displayName As String)
            Const Dxf2013 As Integer = 61
            If _batchApp Is Nothing Then Throw New HostException("Chưa mở BricsCAD")
            Dim doc As Object = Nothing
            Try
                doc = _batchApp.Documents.Open(dwgCopy, True)
                doc.SaveAs(dxfPath, Dxf2013)
            Catch ex As Exception
                Throw New HostException("BricsCAD không đọc được bản vẽ " & displayName & ":" & vbCrLf & ex.Message)
            Finally
                If doc IsNot Nothing Then
                    Try
                        doc.Close(False)
                    Catch ex As Exception
                        Core.AppData.Log("CAD: could not close the temp drawing: " & ex.Message)
                    End Try
                    ExcelHost.ReleaseCom(doc)
                End If
            End Try
        End Sub

        Public ReadOnly Property LastCompile As CompileResult Implements IVbaHost.LastCompile

        ''' <summary>Tiến trình BricsCAD để canh hộp thoại lỗi compile. 0 nếu không xác định được.</summary>
        Private Shared Function CadPid(app As Object) As Integer
            Try
                Dim p As Integer = NativeWin.ProcessIdOf(CInt(app.HWND))
                If p <> 0 Then Return p
            Catch
            End Try
            Dim procs As Process() = RunningProcesses()
            Return If(procs.Length = 1, procs(0).Id, 0)
        End Function

        Private Shared Function RunningProcesses() As Process()
            Return Process.GetProcessesByName("bricscad")
        End Function

        Private Shared Function TryConnect() As Object
            Try
                Return Marshal.GetActiveObject(AppProgId)
            Catch
                Return Nothing
            End Try
        End Function

        ''' <summary>BricsCAD đang chạy (do người dùng mở) thì nối vào và để nguyên. Chưa chạy thì mở ẩn (nếu cho phép), đợi sẵn sàng,
        ''' đặt launched = True để người gọi đóng lại sau khi xong.</summary>
        Private Shared Function GetApp(progress As Action(Of String), allowLaunch As Boolean, Optional ByRef launched As Boolean = False) As Object
            launched = False
            Dim app As Object = TryConnect()
            If app IsNot Nothing Then Return app

            If RunningProcesses().Length > 0 Then
                Throw New HostException("BricsCAD đang mở nhưng chưa cho điều khiển từ bên ngoài (đang bận, hoặc đang chạy bằng quyền khác với VbaSync)." &
                                        vbCrLf & "Hãy đợi BricsCAD xong việc đang làm rồi thử lại.")
            End If
            If Not allowLaunch Then Return Nothing

            Dim exe As String = FindExe()
            progress("Đang mở BricsCAD ẩn (có thể mất một lúc)")
            Core.AppData.Log("CAD: launching BricsCAD hidden " & exe & " " & AutomationArgs)
            Dim proc As Process
            Try
                proc = Process.Start(New ProcessStartInfo(exe) With {.Arguments = AutomationArgs, .UseShellExecute = True, .WindowStyle = ProcessWindowStyle.Hidden, .WorkingDirectory = IO.Path.GetDirectoryName(exe)})
            Catch ex As Exception
                Throw New HostException("Không mở được BricsCAD:" & vbCrLf & ex.Message)
            End Try
            _launchedPid = proc.Id
            Try
                _launchedStart = proc.StartTime
            Catch
                _launchedStart = DateTime.MinValue
            End Try
            CancelSource.RegisterPid(proc.Id, "bricscad")

            Dim sw As Stopwatch = Stopwatch.StartNew()
            Do While sw.Elapsed.TotalSeconds < StartTimeoutSeconds
                Thread.Sleep(1000)
                Dim cancelSrc As CancelSource = CancelSource.Current
                If cancelSrc IsNot Nothing AndAlso cancelSrc.Requested Then
                    KillLaunched()
                    Throw New HostCancelException("Đã hủy")
                End If
                If Not IsLaunchedAlive() Then
                    _launchedPid = 0
                    Throw New HostException("BricsCAD đã tắt ngay sau khi mở. Hãy thử mở BricsCAD bằng tay rồi thử lại.")
                End If
                app = TryConnect()
                If app IsNot Nothing Then
                    Try
                        ' Chỉ nhận đúng cửa sổ BricsCAD vừa mở: nếu người dùng mở thêm một cửa sổ khác trong lúc đợi thì không nối nhầm vào đó
                        Dim appPid As Integer = 0
                        Try
                            appPid = NativeWin.ProcessIdOf(CInt(app.HWND))
                        Catch
                        End Try
                        If appPid <> 0 AndAlso appPid <> _launchedPid Then
                            Core.AppData.Log("CAD: skipped a BricsCAD window that is not the one VbaSync launched (PID " & appPid & ")")
                            Throw New InvalidOperationException("other instance")
                        End If
                        Dim n As Integer = CInt(app.VBE.VBProjects.Count)
                        HideWindow(app)
                        Core.AppData.Log("CAD: BricsCAD ready after " & sw.Elapsed.TotalSeconds.ToString("0") & "s")
                        launched = True
                        Return app
                    Catch
                        ExcelHost.ReleaseCom(app)
                        app = Nothing
                    End Try
                End If
                progress("Đang đợi BricsCAD khởi động (" & CInt(sw.Elapsed.TotalSeconds) & "s)")
            Loop
            KillLaunched()
            Throw New HostException("Đã mở BricsCAD nhưng sau " & StartTimeoutSeconds & " giây vẫn chưa điều khiển được. Hãy kiểm tra BricsCAD rồi thử lại.")
        End Function

        ''' <summary>BricsCAD do tool mở thì ẩn hẳn, không hiện trên màn hình hay taskbar. Không ẩn được thì thu gọn.</summary>
        Private Shared Sub HideWindow(app As Object)
            Try
                app.Visible = False
            Catch ex As Exception
                Core.AppData.Log("CAD: could not hide the BricsCAD window: " & ex.Message)
                Try
                    app.WindowState = 2
                Catch
                End Try
            End Try
        End Sub

        ''' <summary>Tiến trình BricsCAD do VbaSync mở còn sống và đúng là tiến trình đó (cùng PID và giờ bắt đầu).</summary>
        Private Shared Function LaunchedProcess() As Process
            If _launchedPid = 0 Then Return Nothing
            Try
                Dim p As Process = Process.GetProcessById(_launchedPid)
                If p.HasExited OrElse Not String.Equals(p.ProcessName, "bricscad", StringComparison.OrdinalIgnoreCase) Then Return Nothing
                If _launchedStart <> DateTime.MinValue AndAlso Math.Abs((p.StartTime - _launchedStart).TotalSeconds) > 2 Then Return Nothing
                Return p
            Catch
                Return Nothing
            End Try
        End Function

        Private Shared Function IsLaunchedAlive() As Boolean
            Return LaunchedProcess() IsNot Nothing
        End Function

        ''' <summary>Dừng tiến trình BricsCAD do VbaSync mở (chỉ đúng tiến trình đó, không đụng BricsCAD của người dùng).</summary>
        Private Shared Sub KillLaunched()
            Dim p As Process = LaunchedProcess()
            CancelSource.UnregisterPid(_launchedPid)
            _launchedPid = 0
            If p Is Nothing Then Return
            Try
                p.Kill()
                Core.AppData.Log("CAD: stopped BricsCAD launched by VbaSync (PID " & p.Id & ")")
            Catch ex As Exception
                Core.AppData.Log("CAD: could not stop BricsCAD launched by VbaSync: " & ex.Message)
            End Try
        End Sub

        ''' <summary>Đóng BricsCAD do VbaSync mở: gọi Quit, đợi thoát; quá hạn thì dừng đúng tiến trình đó.</summary>
        Private Shared Sub QuitLaunched(app As Object)
            ' Chỉ gọi Quit khi đúng là cửa sổ do VbaSync mở; nếu app trỏ tới BricsCAD khác thì bỏ qua Quit, chỉ dừng đúng tiến trình của mình
            Dim appPid As Integer = 0
            Try
                appPid = NativeWin.ProcessIdOf(CInt(app.HWND))
            Catch
            End Try
            If appPid <> 0 AndAlso appPid <> _launchedPid Then
                Core.AppData.Log("CAD: not calling Quit - the connected BricsCAD (PID " & appPid & ") is not the one VbaSync launched (PID " & _launchedPid & ")")
            Else
                Try
                    app.Quit()
                Catch ex As Exception
                    Core.AppData.Log("CAD: BricsCAD Quit failed: " & ex.Message)
                End Try
            End If
            Dim sw As Stopwatch = Stopwatch.StartNew()
            Do While IsLaunchedAlive() AndAlso sw.Elapsed.TotalSeconds < QuitWaitSeconds
                Thread.Sleep(200)
            Loop
            If IsLaunchedAlive() Then
                KillLaunched()
            Else
                CancelSource.UnregisterPid(_launchedPid)
                _launchedPid = 0
                Core.AppData.Log("CAD: closed BricsCAD launched by VbaSync after " & sw.Elapsed.TotalSeconds.ToString("0.0") & "s")
            End If
        End Sub

        ''' <summary>Đường dẫn bricscad.exe lấy từ khai báo COM của BricsCAD (bỏ tham số /Automation).</summary>
        Private Shared Function FindExe() As String
            For Each view As Microsoft.Win32.RegistryView In {Microsoft.Win32.RegistryView.Registry32, Microsoft.Win32.RegistryView.Registry64}
                Try
                    Using root As Microsoft.Win32.RegistryKey = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.ClassesRoot, view)
                        Using k As Microsoft.Win32.RegistryKey = root.OpenSubKey(AppProgId & "\CLSID")
                            Dim clsid As String = If(k Is Nothing, Nothing, TryCast(k.GetValue(""), String))
                            If clsid IsNot Nothing Then
                                Using s As Microsoft.Win32.RegistryKey = root.OpenSubKey("CLSID\" & clsid & "\LocalServer32")
                                    Dim cmd As String = If(s Is Nothing, Nothing, TryCast(s.GetValue(""), String))
                                    If cmd IsNot Nothing Then
                                        Dim idx As Integer = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase)
                                        If idx > 0 Then
                                            Dim path As String = cmd.Substring(0, idx + 4).Trim(""""c)
                                            If File.Exists(path) Then Return path
                                        End If
                                    End If
                                End Using
                            End If
                        End Using
                    End Using
                Catch
                End Try
            Next
            Throw New HostException("Không tìm thấy BricsCAD đã cài trên máy này (không có khai báo " & AppProgId & "). Hãy mở BricsCAD bằng tay rồi thử lại.")
        End Function
        Private Shared Function NormalizePath(path As String) As String
            Try
                Return IO.Path.GetFullPath(path)
            Catch
                Return path
            End Try
        End Function

        ''' <summary>Tìm project đang nạp theo đường dẫn file .dvb. Project "default" không có file nên bị bỏ qua.</summary>
        Private Shared Function FindProject(app As Object, filePath As String) As Object
            Dim want As String = NormalizePath(filePath)
            Dim projects As Object = app.VBE.VBProjects
            Dim n As Integer = CInt(projects.Count)
            For i As Integer = 1 To n
                Dim p As Object = projects.Item(i)
                Dim got As String = Nothing
                Try
                    got = CStr(p.FileName)
                Catch
                End Try
                If got IsNot Nothing AndAlso got.Length > 0 AndAlso String.Equals(NormalizePath(got), want, StringComparison.OrdinalIgnoreCase) Then
                    Return p
                End If
                ExcelHost.ReleaseCom(p)
            Next
            Return Nothing
        End Function

        Private Shared Function OpenSession(filePath As String, progress As Action(Of String)) As Session
            If Not File.Exists(filePath) Then
                Throw New HostException("Không tìm thấy file: " & filePath)
            End If
            Dim launched As Boolean = False
            Dim inBatch As Boolean = _batchApp IsNot Nothing
            Dim s As New Session With {.App = If(inBatch, _batchApp, GetApp(progress, True, launched)), .FromBatch = inBatch}
            s.LaunchedByUs = launched
            Try
                s.Project = FindProject(s.App, filePath)
                If s.Project Is Nothing Then
                    progress("Đang nạp project vào BricsCAD")
                    Try
                        s.App.LoadDVB(filePath)
                    Catch ex As Exception
                        Throw New HostException("BricsCAD không nạp được file " & IO.Path.GetFileName(filePath) & ":" & vbCrLf & ex.Message)
                    End Try
                    s.Project = FindProject(s.App, filePath)
                    If s.Project Is Nothing Then
                        Throw New HostException("Đã nạp " & IO.Path.GetFileName(filePath) & " nhưng không thấy project trong BricsCAD")
                    End If
                    s.LoadedByUs = True
                    Core.AppData.Log("CAD: loaded " & filePath & " for processing")
                End If
            Catch
                CloseSession(s, filePath)
                Throw
            End Try

            Try
                If CInt(s.Project.Protection) = vbextProtectionLocked Then
                    Throw New HostException("Project VBA trong file .dvb đang khóa bằng mật khẩu, chưa hỗ trợ project khóa của CAD")
                End If
            Catch ex As HostException
                CloseSession(s, filePath)
                Throw
            Catch ex As Exception
                CloseSession(s, filePath)
                Throw New HostException("Không truy cập được project VBA trong BricsCAD:" & vbCrLf & ex.Message)
            End Try
            Return s
        End Function

        Private Shared Sub CloseSession(s As Session, filePath As String)
            If s Is Nothing Then Return
            ' BricsCAD do VbaSync mở sẽ đóng cả cửa sổ nên không cần gỡ project
            If s.LoadedByUs AndAlso Not s.LaunchedByUs Then
                Try
                    s.App.UnloadDVB(filePath)
                Catch ex As Exception
                    Core.AppData.Log("CAD: could not unload the loaded project: " & ex.Message)
                End Try
            End If
            ExcelHost.ReleaseCom(s.Project)
            If s.LaunchedByUs Then QuitLaunched(s.App)
            If Not s.FromBatch Then ExcelHost.ReleaseCom(s.App)
            s.Project = Nothing
            s.App = Nothing
            GC.Collect()
            GC.WaitForPendingFinalizers()
        End Sub

        Public Function Export(filePath As String, tempDir As String, progress As Action(Of String),
                               Optional passwordProvider As Func(Of Integer, String) = Nothing,
                               Optional confirmMissingRefs As Func(Of List(Of String), Boolean) = Nothing) _
            As List(Of ExportedComponent) Implements IVbaHost.Export

            Directory.CreateDirectory(tempDir)
            Dim result As New List(Of ExportedComponent)()
            Dim s As Session = OpenSession(filePath, progress)
            Dim comps As Object = Nothing
            Try
                ExcelHost.CheckReferences(s.Project, confirmMissingRefs, "Đã hủy export")
                comps = s.Project.VBComponents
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
                        ExcelHost.ReleaseCom(comp)
                    End Try
                Next
            Catch ex As HostException
                Throw
            Catch ex As Exception
                Throw New HostException("Lỗi khi export: " & ex.Message)
            Finally
                ExcelHost.ReleaseCom(comps)
                CloseSession(s, filePath)
            End Try
            Return result
        End Function

        ''' <summary>
        ''' Import vào bản sao tạm của file .dvb (nạp bản sao vào BricsCAD, sửa, compile, lưu rồi gỡ) và trả về đường dẫn bản sao; file .dvb gốc chưa bị ghi.
        ''' Nếu bản gốc đang nạp trong BricsCAD thì gỡ trước (để hai project cùng tên không lẫn nhau) và không nạp lại.
        ''' </summary>
        Public Function Import(filePath As String, workDir As String, items As List(Of ImportItem), progress As Action(Of String),
                               Optional passwordProvider As Func(Of Integer, String) = Nothing,
                               Optional confirmMissingRefs As Func(Of List(Of String), Boolean) = Nothing) As String _
            Implements IVbaHost.Import

            _LastCompile = Nothing
            _OriginalUnloaded = False
            If Not File.Exists(filePath) Then
                Throw New HostException("Không tìm thấy file: " & filePath)
            End If
            Directory.CreateDirectory(workDir)
            Dim copyPath As String = Path.Combine(workDir, Path.GetFileName(filePath))
            File.Copy(filePath, copyPath, True)
            CancelSource.Check()

            Dim s As New Session()
            Dim comps As Object = Nothing
            Try
                Dim launched As Boolean = False
                s.App = GetApp(progress, True, launched)
                s.LaunchedByUs = launched
                CancelSource.Check()

                ' Bản gốc đang nạp (do người dùng): chỉ gỡ khi không có thay đổi chưa lưu, vì bản sao tạm lấy từ file trên đĩa
                Dim orig As Object = FindProject(s.App, filePath)
                If orig IsNot Nothing Then
                    Try
                        If Not CBool(orig.Saved) Then
                            Throw New HostException(
                                "Project trong BricsCAD có thay đổi chưa lưu, import lúc này sẽ lẫn với thay đổi đó." & vbCrLf &
                                "Hãy lưu (hoặc bỏ) thay đổi trong VBA IDE rồi thử lại. File .dvb chưa bị thay đổi.")
                        End If
                    Finally
                        ExcelHost.ReleaseCom(orig)
                    End Try
                    progress("Đang gỡ project gốc khỏi BricsCAD")
                    Try
                        s.App.UnloadDVB(filePath)
                    Catch ex As Exception
                        Throw New HostException("BricsCAD không gỡ được project để import (đóng form/cửa sổ code của project rồi thử lại):" & vbCrLf & ex.Message & vbCrLf & "File .dvb chưa bị thay đổi.")
                    End Try
                    _OriginalUnloaded = True
                    Core.AppData.Log("CAD: unloaded the original project " & filePath & " before importing into a temp copy")
                End If
                CancelSource.Check()

                progress("Đang nạp project vào BricsCAD")
                Try
                    s.App.LoadDVB(copyPath)
                Catch ex As Exception
                    Throw New HostException("BricsCAD không nạp được bản sao tạm của " & Path.GetFileName(filePath) & ":" & vbCrLf & ex.Message & vbCrLf & "File .dvb chưa bị thay đổi.")
                End Try
                s.LoadedByUs = True
                s.Project = FindProject(s.App, copyPath)
                If s.Project Is Nothing Then
                    Throw New HostException("Đã nạp bản sao tạm của " & Path.GetFileName(filePath) & " nhưng không thấy project trong BricsCAD. File .dvb chưa bị thay đổi.")
                End If

                If CInt(s.Project.Protection) = vbextProtectionLocked Then
                    Throw New HostException("Project VBA trong file .dvb đang khóa bằng mật khẩu, chưa hỗ trợ project khóa của CAD. File .dvb chưa bị thay đổi.")
                End If

                ExcelHost.CheckReferences(s.Project, confirmMissingRefs, "Đã hủy import")

                comps = s.Project.VBComponents
                For i As Integer = 0 To items.Count - 1
                    CancelSource.Check()
                    Dim item As ImportItem = items(i)
                    progress("Đang import " & item.Name & " (" & (i + 1) & "/" & items.Count & ")")
                    ImportOne(comps, item, i)
                Next

                CancelSource.Check()
                progress("Đang compile")
                _LastCompile = VbeCompiler.Compile(s.App.VBE, s.Project, CadPid(s.App), False)
                Core.AppData.Log("CAD compile: " & If(_LastCompile.Ran, If(_LastCompile.HasError, "errors: " & _LastCompile.Message.Replace(vbCrLf, " ") & " @ " & _LastCompile.Location.Replace(vbCrLf, " "), "OK"), "not run: " & _LastCompile.Note))

                CancelSource.Check()
                progress("Đang lưu")
                SaveProject(s)
            Catch ex As HostCancelException
                Throw
            Catch ex As HostException
                Throw New HostException(ex.Message & If(ex.Message.Contains("chưa bị thay đổi"), "", vbCrLf & vbCrLf & "File .dvb chưa bị thay đổi (code chỉ sửa trên bản sao tạm)."))
            Catch ex As Exception
                Throw New HostException("Lỗi khi import: " & ex.Message & vbCrLf & vbCrLf & "File .dvb chưa bị thay đổi (code chỉ sửa trên bản sao tạm).")
            Finally
                ExcelHost.ReleaseCom(comps)
                CloseImportSession(s, copyPath)
            End Try
            Return copyPath
        End Function

        ''' <summary>True nếu lần Import gần nhất đã gỡ project gốc khỏi BricsCAD của người dùng (không nạp lại).</summary>
        Public ReadOnly Property OriginalUnloaded As Boolean

        ''' <summary>Đóng phiên Import: lưu bản tạm nếu chưa lưu (gỡ project chưa lưu thì BricsCAD hỏi lưu bằng hộp thoại ẩn, đo được treo hơn 2 phút), gỡ bản tạm, đóng BricsCAD nếu do VbaSync mở.</summary>
        Private Shared Sub CloseImportSession(s As Session, workPath As String)
            If s Is Nothing Then Return
            If s.App IsNot Nothing AndAlso s.Project IsNot Nothing Then
                Try
                    If Not CBool(s.Project.Saved) Then SaveProject(s)
                Catch ex As Exception
                    Core.AppData.Log("CAD: could not save the temp copy before unloading: " & ex.Message)
                End Try
            End If
            If s.App IsNot Nothing AndAlso s.LoadedByUs Then
                Try
                    s.App.UnloadDVB(workPath)
                Catch ex As Exception
                    Core.AppData.Log("CAD: could not unload the temp copy: " & ex.Message)
                End Try
            End If
            ExcelHost.ReleaseCom(s.Project)
            If s.App IsNot Nothing AndAlso s.LaunchedByUs Then QuitLaunched(s.App)
            ExcelHost.ReleaseCom(s.App)
            s.Project = Nothing
            s.App = Nothing
            GC.Collect()
            GC.WaitForPendingFinalizers()
        End Sub

        Private Shared Sub ImportOne(comps As Object, item As ImportItem, index As Integer)
            If item.IsDocument Then
                Dim oldText As String = ReadDocument(comps, item.Name)
                Try
                    ExcelHost.ReplaceDocument(comps, item)
                Catch
                    RestoreDocument(comps, item.Name, oldText)
                    Throw
                End Try
            ElseIf item.FileName.EndsWith(".frm", StringComparison.OrdinalIgnoreCase) AndAlso ExcelHost.TryItem(comps, item.Name) IsNot Nothing Then
                ReplaceFormNoRename(comps, item)
            Else
                Try
                    ExcelHost.ReplaceComponent(comps, item, index)
                Catch
                    RollbackComponent(comps, item, index)
                    Throw
                End Try
            End If
        End Sub

        ''' <summary>
        ''' UserForm có sẵn: xuất bản cũ ra file tạm, xóa, rồi import bản mới (không đổi tên bản cũ thành zzOld như Excel).
        ''' Đo trên BricsCAD V19: từ lần import form thứ hai trở đi trong một phiên, đổi tên form cũ báo 0x800A004B (CTL_E_PATHFILEACCESSERROR)
        ''' còn xóa rồi import thì được. Lỗi giữa chừng thì xóa bản mới (nếu đã vào) và nạp lại bản cũ từ file tạm.
        ''' </summary>
        Private Shared Sub ReplaceFormNoRename(comps As Object, item As ImportItem)
            Dim tmpDir As String = Path.Combine(Path.GetTempPath(), "vbasync_old_" & Guid.NewGuid().ToString("N").Substring(0, 8))
            Dim oldFile As String = Path.Combine(tmpDir, item.FileName)
            Dim old As Object = ExcelHost.TryItem(comps, item.Name)
            Dim added As Object = Nothing
            Dim removed As Boolean = False
            Try
                If CInt(old.Type) = 100 Then
                    Throw New HostException(item.Name & " là Document trong file VBA nên không import như module")
                End If
                Directory.CreateDirectory(tmpDir)
                old.Export(oldFile)
                comps.Remove(old)
                removed = True
                Try
                    added = comps.Import(item.PreparedPath)
                Catch ex As Exception
                    Throw New HostException("BricsCAD không import được " & item.FileName & ":" & vbCrLf & ex.Message)
                End Try
                Dim got As String = CStr(added.Name)
                If Not String.Equals(got, item.Name, StringComparison.OrdinalIgnoreCase) Then
                    Throw New HostException("Import " & item.FileName & " ra tên " & got & " thay vì " & item.Name &
                                            " (kiểm tra dòng Attribute VB_Name trong file)")
                End If
            Catch
                If removed Then
                    Try
                        If added IsNot Nothing Then comps.Remove(added)
                        ExcelHost.ReleaseCom(added)
                        added = Nothing
                        Dim cur As Object = ExcelHost.TryItem(comps, item.Name)
                        If cur IsNot Nothing Then comps.Remove(cur)
                        ExcelHost.ReleaseCom(cur)
                        Dim back As Object = comps.Import(oldFile)
                        ExcelHost.ReleaseCom(back)
                    Catch ex2 As Exception
                        Core.AppData.Log("CAD: could not restore the old form " & item.Name & ": " & ex2.Message)
                    End Try
                End If
                Throw
            Finally
                ExcelHost.ReleaseCom(added)
                ExcelHost.ReleaseCom(old)
                Try
                    If Directory.Exists(tmpDir) Then Directory.Delete(tmpDir, True)
                Catch
                End Try
            End Try
        End Sub

        Private Shared Function ReadDocument(comps As Object, name As String) As String
            Dim comp As Object = ExcelHost.TryItem(comps, name)
            If comp Is Nothing Then Return Nothing
            Dim cm As Object = Nothing
            Try
                cm = comp.CodeModule
                Dim n As Integer = CInt(cm.CountOfLines)
                Return If(n > 0, CStr(cm.Lines(1, n)), "")
            Catch
                Return Nothing
            Finally
                ExcelHost.ReleaseCom(cm)
                ExcelHost.ReleaseCom(comp)
            End Try
        End Function

        Private Shared Sub RestoreDocument(comps As Object, name As String, oldText As String)
            If oldText Is Nothing Then Return
            Dim comp As Object = ExcelHost.TryItem(comps, name)
            If comp Is Nothing Then Return
            Dim cm As Object = Nothing
            Try
                cm = comp.CodeModule
                Dim n As Integer = CInt(cm.CountOfLines)
                If n > 0 Then cm.DeleteLines(1, n)
                If oldText.Length > 0 Then cm.AddFromString(oldText)
            Catch ex As Exception
                Core.AppData.Log("CAD: could not revert " & name & ": " & ex.Message)
            Finally
                ExcelHost.ReleaseCom(cm)
                ExcelHost.ReleaseCom(comp)
            End Try
        End Sub

        ''' <summary>Import lỗi giữa chừng: trả component cũ (đã đổi tên zzOld) về tên ban đầu, bỏ bản mới nếu đã vào.</summary>
        Private Shared Sub RollbackComponent(comps As Object, item As ImportItem, index As Integer)
            Try
                Dim oldTmp As Object = ExcelHost.TryItem(comps, "zzOld" & index)
                If oldTmp Is Nothing Then Return
                Dim cur As Object = ExcelHost.TryItem(comps, item.Name)
                If cur IsNot Nothing Then comps.Remove(cur)
                oldTmp.Name = item.Name
            Catch ex As Exception
                Core.AppData.Log("CAD: could not revert " & item.Name & ": " & ex.Message)
            End Try
        End Sub

        ''' <summary>Lưu bằng lệnh Save của VBE (VBProject không có Save). Lệnh lưu đúng project đang active và chạy không đồng bộ.</summary>
        Private Shared Sub SaveProject(s As Session)
            Dim comps As Object = s.Project.VBComponents
            Dim first As Object = Nothing
            Try
                first = comps.Item(1)
                first.Activate()
            Finally
                ExcelHost.ReleaseCom(first)
                ExcelHost.ReleaseCom(comps)
            End Try

            Dim ctl As Object = s.App.VBE.CommandBars.FindControl(System.Reflection.Missing.Value, SaveCommandId)
            If ctl Is Nothing Then
                Throw New HostException("Không tìm thấy lệnh Save của VBA IDE trong BricsCAD nên chưa lưu được file .dvb. Hãy bấm Save trong VBA IDE.")
            End If
            Dim projName As String = CStr(s.Project.Name)
            Dim caption As String = CStr(ctl.Caption)
            If caption.IndexOf(projName, StringComparison.OrdinalIgnoreCase) < 0 Then
                ExcelHost.ReleaseCom(ctl)
                Throw New HostException("Lệnh Save của VBA IDE đang trỏ tới project khác (" & caption & ") nên không lưu để tránh ghi nhầm file. " &
                                        "Hãy chọn project " & projName & " trong VBA IDE rồi bấm Save.")
            End If
            ctl.Execute()
            ExcelHost.ReleaseCom(ctl)

            Dim sw As Stopwatch = Stopwatch.StartNew()
            Do While sw.Elapsed.TotalSeconds < SaveWaitSeconds
                If CBool(s.Project.Saved) Then
                    Core.AppData.Log("CAD: saved after " & sw.Elapsed.TotalSeconds.ToString("0.0") & "s")
                    Return
                End If
                Thread.Sleep(200)
            Loop
            Throw New HostException("BricsCAD chưa xác nhận đã lưu file .dvb sau " & SaveWaitSeconds & " giây. Hãy bấm Save trong VBA IDE.")
        End Sub

        ''' <summary>Gỡ project khỏi BricsCAD trước khi ghi đè file .dvb (khôi phục backup). Trả về True nếu đã gỡ và cần nạp lại.</summary>
        Public Shared Function UnloadIfLoaded(filePath As String) As Boolean
            Dim app As Object = GetApp(Sub(m) Core.AppData.Log(m), False)
            If app Is Nothing Then Return False
            Dim p As Object = Nothing
            Try
                p = FindProject(app, filePath)
                If p Is Nothing Then Return False
                Try
                    app.UnloadDVB(filePath)
                Catch ex As Exception
                    Throw New HostException("BricsCAD không gỡ được project để khôi phục (đóng form/cửa sổ code của project rồi thử lại):" & vbCrLf & ex.Message)
                End Try
                Return True
            Finally
                ExcelHost.ReleaseCom(p)
                ExcelHost.ReleaseCom(app)
            End Try
        End Function

        Public Shared Sub Reload(filePath As String)
            Dim app As Object = GetApp(Sub(m) Core.AppData.Log(m), False)
            If app Is Nothing Then Return
            Try
                app.LoadDVB(filePath)
            Finally
                ExcelHost.ReleaseCom(app)
            End Try
        End Sub
    End Class

End Namespace