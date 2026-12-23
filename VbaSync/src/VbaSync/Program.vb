Imports System.Runtime.InteropServices
Imports System.Windows.Forms
Imports VbaSync.Core
Imports VbaSync.Forms

Module Program

    <DllImport("shell32.dll", CharSet:=CharSet.Unicode)>
    Private Function SetCurrentProcessExplicitAppUserModelID(appId As String) As Integer
    End Function

    ''' <summary>Nạp DiffPlex.dll từ resource nhúng trong exe khi không có file DiffPlex.dll cạnh exe.</summary>
    Private Function ResolveEmbedded(sender As Object, args As ResolveEventArgs) As Reflection.Assembly
        Try
            If New Reflection.AssemblyName(args.Name).Name <> "DiffPlex" Then Return Nothing
            Using s As IO.Stream = Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("DiffPlex.dll")
                If s Is Nothing Then Return Nothing
                Dim buf(CInt(s.Length) - 1) As Byte
                Dim n As Integer = 0
                While n < buf.Length
                    Dim k As Integer = s.Read(buf, n, buf.Length - n)
                    If k <= 0 Then Exit While
                    n += k
                End While
                Return Reflection.Assembly.Load(buf)
            End Using
        Catch
            Return Nothing
        End Try
    End Function

    <STAThread>
    Sub Main()
        AddHandler AppDomain.CurrentDomain.AssemblyResolve, AddressOf ResolveEmbedded
        RunApp()
    End Sub

    ' Tách riêng để handler đã đăng ký trước khi JIT các kiểu dùng DiffPlex
    <Runtime.CompilerServices.MethodImpl(Runtime.CompilerServices.MethodImplOptions.NoInlining)>
    Private Sub RunApp()
        ' ID riêng để thanh taskbar dùng icon của cửa sổ thay vì icon cũ trong cache theo đường dẫn exe
        Try
            SetCurrentProcessExplicitAppUserModelID("FEV.VbaSync")
        Catch
        End Try
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        AppData.PurgeLog(AppSettings.Current.LogKeepDays)
        ' Khởi động sau Check for Update: chờ bản cũ đóng hẳn rồi mới hiện form (không để hai cửa sổ cùng mở); bản cũ không đóng thì trả bản cũ về chỗ cũ và thoát
        Dim oldPid As Integer = UpdateService.UpdatedFromPid(Environment.GetCommandLineArgs())
        If oldPid > 0 AndAlso Not UpdateService.WaitForOldExit(oldPid, UpdateService.OldExitWaitMs) Then
            Dim err As String = Nothing
            Dim restored As Boolean = UpdateService.RestoreOld(Application.ExecutablePath, err)
            AppData.Log("Update rollback: bản cũ không đóng sau " & UpdateService.OldExitWaitMs & " ms; " & If(restored, "đã trả bản cũ về chỗ cũ", "không trả được: " & err))
            Return
        End If
        Application.Run(New MainForm())
    End Sub

End Module
