Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions

Namespace Core

    ''' <summary>Thông tin ghi vào summary.txt lúc tạo bản backup.</summary>
    Public Class BackupMeta
        ''' <summary>True: backup an toàn tạo trước khi Khôi phục; False: backup trước Import.</summary>
        Public Property IsSafety As Boolean
        Public Property Note As String = ""
        Public Property SourceFile As String = ""
        Public Property CodeDir As String = ""
        ''' <summary>Mỗi mục: tên, loại, trạng thái (đã định dạng sẵn).</summary>
        Public Property Items As New List(Of String())
        Public Property RestoredFrom As String = ""
    End Class

    ''' <summary>Nội dung đọc lại từ summary.txt (rỗng nếu bản backup cũ chưa có).</summary>
    Public Class BackupSummaryInfo
        Public Property Exists As Boolean
        Public Property IsSafety As Boolean
        Public Property Note As String = ""
        Public Property Items As New List(Of String)
        Public Property Result As String = ""
    End Class

    ''' <summary>Ghi và đọc summary.txt trong thư mục backup. File là text UTF-8 dạng "Khóa : giá trị", luôn viết tiếng Việt.</summary>
    Public NotInheritable Class BackupSummary
        Private Sub New()
        End Sub

        Public Const FileName As String = "summary.txt"
        Private Const KeyResult As String = "Kết quả"
        Private Const ImportReason As String = "Import"
        Private Const SafetyReason As String = "Backup an toàn trước khi Khôi phục"

        Private Shared ReadOnly Enc As New UTF8Encoding(True)

        Public Shared Sub Write(folder As String, meta As BackupMeta)
            Dim sb As New StringBuilder()
            sb.AppendLine("VbaSync backup")
            sb.AppendLine(Line("Thời điểm", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")))
            sb.AppendLine(Line("Lý do", If(meta.IsSafety, SafetyReason, ImportReason)))
            Dim size As String = ""
            Try
                If File.Exists(meta.SourceFile) Then size = "  (" & (New FileInfo(meta.SourceFile).Length \ 1024).ToString("N0") & " KB)"
            Catch
            End Try
            sb.AppendLine(Line("File VBA", meta.SourceFile & size))
            sb.AppendLine(Line("Thư mục code", meta.CodeDir))
            sb.AppendLine(Line("Phiên bản tool", "VbaSync " & AppInfo.VersionText()))
            sb.AppendLine(Line("Máy / người dùng", Environment.MachineName & " / " & Environment.UserName))
            If meta.Note.Length > 0 Then sb.AppendLine(Line("Ghi chú", meta.Note))
            If meta.RestoredFrom.Length > 0 Then sb.AppendLine(Line("Khôi phục từ", meta.RestoredFrom))
            If meta.Items.Count > 0 Then
                sb.AppendLine("Nội dung import (" & meta.Items.Count & " file):")
                For Each it As String() In meta.Items
                    sb.AppendLine("  " & it(0).PadRight(24) & "  " & it(1).PadRight(10) & "  " & it(2))
                Next
            End If
            Try
                File.WriteAllText(Path.Combine(folder, FileName), sb.ToString(), Enc)
            Catch ex As Exception
                AppData.Log("Không ghi được summary.txt: " & ex.Message)
            End Try
        End Sub

        ''' <summary>Thêm dòng Kết quả khi import xong. Không làm gì nếu không có summary.txt.</summary>
        Public Shared Sub AppendResult(folder As String, result As String)
            If String.IsNullOrEmpty(folder) Then Return
            Try
                Dim p As String = Path.Combine(folder, FileName)
                If File.Exists(p) Then File.AppendAllText(p, Line(KeyResult, result) & vbCrLf, Enc)
            Catch ex As Exception
                AppData.Log("Không ghi được kết quả vào summary.txt: " & ex.Message)
            End Try
        End Sub

        Public Shared Function Read(folder As String) As BackupSummaryInfo
            Dim info As New BackupSummaryInfo()
            Dim p As String = Path.Combine(folder, FileName)
            If Not File.Exists(p) Then Return info
            Try
                Dim inItems As Boolean = False
                For Each raw As String In File.ReadAllLines(p, Encoding.UTF8)
                    If raw.StartsWith("  ") AndAlso inItems Then
                        Dim parts As String() = Regex.Split(raw.Trim(), "\s{2,}")
                        info.Items.Add(If(parts.Length >= 3, parts(0) & " (" & parts(2) & ")", parts(0)))
                        Continue For
                    End If
                    inItems = raw.StartsWith("Nội dung import")
                    Dim i As Integer = raw.IndexOf(":"c)
                    If i <= 0 OrElse inItems Then Continue For
                    Dim key As String = raw.Substring(0, i).Trim()
                    Dim value As String = raw.Substring(i + 1).Trim()
                    Select Case key
                        Case "Lý do" : info.IsSafety = Not value.StartsWith(ImportReason, StringComparison.Ordinal)
                        Case "Ghi chú" : info.Note = value
                        Case KeyResult : info.Result = value
                    End Select
                Next
                info.Exists = True
            Catch ex As Exception
                AppData.Log("Không đọc được summary.txt: " & ex.Message)
            End Try
            Return info
        End Function

        Private Shared Function Line(key As String, value As String) As String
            Return key.PadRight(16) & ": " & value.Replace(vbCr, " ").Replace(vbLf, " ")
        End Function
    End Class

End Namespace
