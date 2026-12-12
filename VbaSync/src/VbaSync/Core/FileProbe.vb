Imports System.IO

Namespace Core

    ''' <summary>Nhận dạng nhanh file bằng vài byte đầu.</summary>
    Public NotInheritable Class FileProbe
        Private Sub New()
        End Sub

        ''' <summary>File bắt đầu bằng "PK" (gói ZIP: .xlsx/.xlsm/.xlam không mã hóa). File OOXML đặt mật khẩu mở là OLE nên trả về False.</summary>
        Public Shared Function IsZip(path As String) As Boolean
            Try
                Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                    Return fs.ReadByte() = &H50 AndAlso fs.ReadByte() = &H4B
                End Using
            Catch ex As Exception
                Return False
            End Try
        End Function

        ''' <summary>
        ''' File Excel đặt mật khẩu mở: .xlsx/.xlsm/.xlam mã hóa (OLE có stream EncryptedPackage), hoặc .xls có bản ghi FilePass (0x002F) đầu stream Workbook.
        ''' Không đọc được thì trả về False.
        ''' </summary>
        Public Shared Function IsEncryptedWorkbook(path As String) As Boolean
            Try
                Dim data As Byte()
                Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                    If fs.Length > 400L * 1024 * 1024 Then Return False
                    data = New Byte(CInt(fs.Length) - 1) {}
                    Dim got As Integer = 0
                    Do While got < data.Length
                        Dim n As Integer = fs.Read(data, got, data.Length - got)
                        If n <= 0 Then Exit Do
                        got += n
                    Loop
                End Using
                If data.Length < 8 OrElse data(0) <> &HD0 OrElse data(1) <> &HCF Then Return False
                Dim cfb As New CfbReader(data)
                If cfb.Find("EncryptedPackage") IsNot Nothing Then Return True
                Dim wbEntry As CfbEntry = If(cfb.Find("Workbook"), cfb.Find("Book"))
                If wbEntry Is Nothing Then Return False
                Dim wb As Byte() = cfb.Read(wbEntry)
                Dim pos As Integer = 0
                For i As Integer = 1 To 64
                    If pos + 4 > wb.Length Then Exit For
                    Dim id As Integer = wb(pos) Or (CInt(wb(pos + 1)) << 8)
                    Dim len As Integer = wb(pos + 2) Or (CInt(wb(pos + 3)) << 8)
                    If id = &H2F Then Return True
                    If id = &HA Then Exit For
                    pos += 4 + len
                Next
            Catch ex As Exception
                AppData.Log("Could not probe workbook encryption: " & ex.Message)
            End Try
            Return False
        End Function
    End Class

End Namespace
