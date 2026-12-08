Imports System.IO
Imports System.Security.Cryptography
Imports System.Text

Namespace Core

    ''' <summary>Đọc file VBA (CP932), chuẩn hóa xuống dòng và dòng trống thừa, tính SHA256.</summary>
    Public NotInheritable Class Normalizer
        Private Sub New()
        End Sub

        Public Shared ReadOnly Cp932 As Encoding = Encoding.GetEncoding(932)

        Public Shared Function Normalize(text As String, isForm As Boolean) As String
            Dim lines As List(Of String) = text.Replace(vbCrLf, vbLf).Replace(vbCr, vbLf).Split(vbLf(0)).ToList()

            ' Bỏ dòng trống ở cuối file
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

        Public Shared Function ReadNormalized(path As String) As String
            Dim text As String = Cp932.GetString(File.ReadAllBytes(path))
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
