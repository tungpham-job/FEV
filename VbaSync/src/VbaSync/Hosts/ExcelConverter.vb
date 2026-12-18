' File này làm việc với COM bằng late binding nên tắt Option Strict
Option Strict Off

Imports System.IO

Namespace Hosts

    ''' <summary>
    ''' Chuyển một file Excel (.xls, hoặc file đặt mật khẩu mở) thành bản .xlsm tạm không mật khẩu bằng Excel, để đọc nội dung workbook như file Open XML thường.
    ''' Mở chỉ đọc, macro và sự kiện tắt; không ghi gì vào file gốc.
    ''' </summary>
    Public NotInheritable Class ExcelConverter
        Private Sub New()
        End Sub

        Private Const xlOpenXMLWorkbookMacroEnabled As Integer = 52

        Public Shared Function ConvertToTemp(filePath As String, tempDir As String, progress As Action(Of String),
                                             openPassword As Func(Of Integer, String)) As String
            If Not File.Exists(filePath) Then Throw New HostException("Không tìm thấy file: " & filePath)
            ExcelHost.CheckNotOpenElsewhere(filePath)
            Directory.CreateDirectory(tempDir)
            Dim outFile As String = Path.Combine(tempDir, "converted.xlsm")
            Dim xl As Object = Nothing
            Dim wbs As Object = Nothing
            Dim wb As Object = Nothing
            Dim pid As Integer = 0
            Try
                progress("Đang mở Excel")
                Dim pidsBefore As HashSet(Of Integer) = ExcelHost.ExcelPidsNow()
                Try
                    xl = CreateObject("Excel.Application")
                Catch ex As Exception
                    Throw New HostException("Không khởi tạo được Excel. Máy đã cài Excel chưa?" & vbCrLf & ex.Message)
                End Try
                pid = ExcelHost.ResolvePid(xl, pidsBefore)
                CancelSource.RegisterPid(pid)
                xl.Visible = False
                xl.DisplayAlerts = False
                xl.AutomationSecurity = 3
                xl.EnableEvents = False
                CancelSource.Check()
                progress("Đang mở file (chỉ đọc)")
                wbs = xl.Workbooks
                wb = ExcelHost.OpenWorkbook(wbs, filePath, openPassword, progress)
                progress("Đang chuyển sang định dạng đọc được")
                wb.SaveAs(outFile, xlOpenXMLWorkbookMacroEnabled, "")
            Catch ex As HostException
                Throw
            Catch ex As Exception
                Throw New HostException("Không chuyển được file để đọc nội dung: " & ex.Message)
            Finally
                progress("Đang đóng Excel")
                ExcelHost.CloseExcel(xl, wbs, wb, Nothing, Nothing, pid)
            End Try
            Return outFile
        End Function
    End Class

End Namespace
