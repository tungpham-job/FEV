Imports System.IO
Imports System.Security.Cryptography
Imports System.Text

Namespace Core

    Public NotInheritable Class Normalizer
        Private Sub New()
        End Sub

        Public Shared ReadOnly Cp932 As Encoding = Encoding.GetEncoding(932)

        Public Shared Function Normalize(text As String, isForm As Boolean) As String
            Dim lines As List(Of String) = text.Replace(vbCrLf, vbLf).Replace(vbCr, vbLf).Split(vbLf(0)).ToList()

            While lines.Count > 0 AndAlso lines(lines.Count - 1).Trim().Length = 0
                lines.RemoveAt(lines.Count - 1)
            End While

            ' .frm: bỏ dòng trống ngay sau phần header (Attribute VB_...), tức đầu phần code
            If isForm Then
                Dim lastAttr As Integer = -1
                For i As Integer = 0 To lines.Count - 1
                    If lines(i).StartsWith("Attribute VB_", StringComparison.Ordinal) Then lastAttr = i
                Next
                If lastAttr >= 0 Then
                    While lastAttr + 1 < lines.Count AndAlso lines(lastAttr + 1).Trim().Length = 0
                        lines.RemoveAt(lastAttr + 1)
                    End While
                End If
            End If

            If lines.Count = 0 Then Return ""
            Return String.Join(vbCrLf, lines) & vbCrLf
        End Function

        Private Shared ReadOnly StrictUtf8 As New UTF8Encoding(False, True)

        ''' <summary>File export từ Excel là CP932, nhưng file do Claude Code hay trình soạn thảo khác ghi có thể là UTF-8.</summary>
        Public Shared Function DecodeText(bytes As Byte()) As String
            ' UTF-16 có BOM (ví dụ PowerShell Out-File, Notepad "Unicode"): nếu không nhận ra sẽ ra chữ rác kèm ký tự NUL
            If bytes.Length >= 2 AndAlso bytes(0) = &HFF AndAlso bytes(1) = &HFE Then Return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2)
            If bytes.Length >= 2 AndAlso bytes(0) = &HFE AndAlso bytes(1) = &HFF Then Return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2)
            Dim ascii As Boolean = True
            For Each b As Byte In bytes
                If b > 127 Then ascii = False : Exit For
            Next
            If Not ascii Then
                Try
                    Return StrictUtf8.GetString(bytes).TrimStart(ChrW(&HFEFF))
                Catch ex As DecoderFallbackException
                End Try
            End If
            Return Cp932.GetString(bytes)
        End Function

        ''' <summary>Mô tả kiểu xuống dòng và encoding của file gốc, hiện ở thanh dưới cửa sổ so sánh.</summary>
        Public Shared Function DescribeFormat(bytes As Byte()) As String
            Dim crlf As Integer = 0, lf As Integer = 0, cr As Integer = 0
            Dim ascii As Boolean = True
            For i As Integer = 0 To bytes.Length - 1
                Dim b As Byte = bytes(i)
                If b > 127 Then ascii = False
                If b = 13 Then
                    If i + 1 < bytes.Length AndAlso bytes(i + 1) = 10 Then crlf += 1 Else cr += 1
                ElseIf b = 10 AndAlso (i = 0 OrElse bytes(i - 1) <> 13) Then
                    lf += 1
                End If
            Next
            Dim kinds As Integer = If(crlf > 0, 1, 0) + If(lf > 0, 1, 0) + If(cr > 0, 1, 0)
            Dim eol As String = If(kinds > 1, "Xuống dòng lẫn lộn", If(lf > 0, "Unix (LF)", If(cr > 0, "Mac (CR)", "Windows (CR LF)")))

            Dim enc As String = "ASCII"
            If Not ascii Then
                Try
                    StrictUtf8.GetString(bytes)
                    enc = "UTF-8"
                Catch ex As DecoderFallbackException
                    enc = "Shift-JIS (CP932)"
                End Try
            End If
            Return eol & " · " & enc
        End Function

        Public Shared Function ReadNormalized(path As String) As String
            Dim text As String = DecodeText(File.ReadAllBytes(path))
            Dim isForm As Boolean = String.Equals(IO.Path.GetExtension(path), ".frm", StringComparison.OrdinalIgnoreCase)
            Return Normalize(text, isForm)
        End Function

        Public Shared Function HashText(normalized As String) As String
            Using sha As SHA256 = SHA256.Create()
                Dim h As Byte() = sha.ComputeHash(Encoding.UTF8.GetBytes(normalized))
                Return BitConverter.ToString(h).Replace("-", "").ToLowerInvariant()
            End Using
        End Function

        ''' <summary>Hash của file: .frx hash theo byte, các loại khác hash theo nội dung đã chuẩn hóa.</summary>
        Public Shared Function HashFile(path As String) As String
            If String.Equals(IO.Path.GetExtension(path), ".frx", StringComparison.OrdinalIgnoreCase) Then
                Using sha As SHA256 = SHA256.Create()
                    Return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant()
                End Using
            End If
            Return HashText(ReadNormalized(path))
        End Function

        Public Shared Function CountLines(normalized As String) As Integer
            If normalized.Length = 0 Then Return 0
            Dim n As Integer = 0
            For Each c As Char In normalized
                If c = vbLf(0) Then n += 1
            Next
            Return n
        End Function
    End Class

End Namespace
