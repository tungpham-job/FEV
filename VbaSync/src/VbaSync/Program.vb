Imports System.Runtime.InteropServices
Imports System.Windows.Forms
Imports VbaSync.Forms

Module Program

    <DllImport("shell32.dll", CharSet:=CharSet.Unicode)>
    Private Function SetCurrentProcessExplicitAppUserModelID(appId As String) As Integer
    End Function

    <STAThread>
    Sub Main()
        ' ID riêng để thanh taskbar dùng icon của cửa sổ thay vì icon cũ trong cache theo đường dẫn exe
        Try
            SetCurrentProcessExplicitAppUserModelID("FEV.VbaSync")
        Catch
        End Try
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        Application.Run(New MainForm())
    End Sub

End Module
