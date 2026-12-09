Namespace Core

    Public Structure TokenSpan
        Public Start As Integer
        Public Length As Integer
        Public Kind As TokenKind
    End Structure

    ''' <summary>Tô màu một dòng code VBA, không giữ trạng thái giữa các dòng (VBA không có chuỗi hay chú thích nhiều dòng).</summary>
    Public NotInheritable Class VbaHighlighter
        Private Sub New()
        End Sub

        Private Const MaxLineLength As Integer = 3000

        Private Shared ReadOnly Keywords As New HashSet(Of String)(
            ("Option Explicit Private Public Friend Global Static Dim ReDim Preserve Const Declare Lib Alias " &
             "Sub Function Property Get Let Set End If Then Else ElseIf For Each Next To Step In Do Loop While Wend Until Select Case " &
             "With Exit Goto GoSub Return On Error Resume Call New As Optional ByVal ByRef ParamArray Byte Boolean Integer Long LongLong " &
             "LongPtr Single Double Currency Decimal Date String Object Variant Type Enum Implements Event RaiseEvent WithEvents Not And Or " &
             "Xor Eqv Imp Mod Is Like True False Nothing Empty Null Me Stop Erase Open Close " &
             "AddressOf TypeOf PtrSafe Randomize").Split(" "c),
            StringComparer.OrdinalIgnoreCase)

        ''' <summary>Trả về các đoạn có màu riêng (không gồm đoạn chữ thường), theo thứ tự từ trái sang phải.</summary>
        Public Shared Function Tokenize(line As String) As List(Of TokenSpan)
            Dim res As New List(Of TokenSpan)
            If String.IsNullOrEmpty(line) OrElse line.Length > MaxLineLength Then Return res
            Dim n As Integer = line.Length
            Dim i As Integer = 0
            While i < n AndAlso (line(i) = " "c OrElse line(i) = vbTab)
                i += 1
            End While
            If i >= n Then Return res

            ' Chỉ thị: #If, #Else, #End If, #Const và dòng Attribute
            If line(i) = "#"c Then
                Dim j As Integer = i + 1
                j = EndOfWord(line, j)
                If String.Equals(line.Substring(i + 1, j - i - 1), "End", StringComparison.OrdinalIgnoreCase) Then
                    Dim k As Integer = j
                    While k < n AndAlso line(k) = " "c
                        k += 1
                    End While
                    If k > j Then j = EndOfWord(line, k)
                End If
                Add(res, i, j - i, TokenKind.Directive)
                i = j
            ElseIf StartsWithWord(line, i, "Attribute") Then
                Add(res, i, 9, TokenKind.Directive)
                i += 9
            End If

            Dim stmtStart As Boolean = True
            While i < n
                Dim c As Char = line(i)
                If c = "'"c Then
                    Add(res, i, n - i, TokenKind.Comment)
                    Exit While
                ElseIf c = """"c Then
                    Dim j As Integer = i + 1
                    While j < n
                        If line(j) = """"c Then
                            If j + 1 < n AndAlso line(j + 1) = """"c Then
                                j += 2
                            Else
                                j += 1
                                Exit While
                            End If
                        Else
                            j += 1
                        End If
                    End While
                    Add(res, i, j - i, TokenKind.StringLit)
                    i = j
                    stmtStart = False
                ElseIf Char.IsDigit(c) OrElse (c = "."c AndAlso i + 1 < n AndAlso Char.IsDigit(line(i + 1))) OrElse
                       (c = "&"c AndAlso i + 1 < n AndAlso "HhOo".IndexOf(line(i + 1)) >= 0) Then
                    Dim j As Integer = EndOfNumber(line, i)
                    Add(res, i, j - i, TokenKind.Number)
                    i = j
                    stmtStart = False
                ElseIf IsIdentStart(c) Then
                    Dim j As Integer = EndOfWord(line, i)
                    Dim word As String = line.Substring(i, j - i)
                    Dim afterDot As Boolean = PrevNonSpace(line, i) = "."c
                    If stmtStart AndAlso String.Equals(word, "Rem", StringComparison.OrdinalIgnoreCase) AndAlso Not afterDot Then
                        Add(res, i, n - i, TokenKind.Comment)
                        Exit While
                    End If
                    If Not afterDot AndAlso Keywords.Contains(word) Then Add(res, i, j - i, TokenKind.Keyword)
                    i = j
                    stmtStart = False
                Else
                    If c = ":"c Then stmtStart = True Else If c <> " "c AndAlso c <> vbTab Then stmtStart = False
                    i += 1
                End If
            End While
            Return res
        End Function

        Private Shared Sub Add(list As List(Of TokenSpan), start As Integer, length As Integer, kind As TokenKind)
            If length <= 0 Then Return
            list.Add(New TokenSpan With {.Start = start, .Length = length, .Kind = kind})
        End Sub

        Private Shared Function IsIdentStart(c As Char) As Boolean
            Return Char.IsLetter(c) OrElse c = "_"c
        End Function

        Private Shared Function EndOfWord(s As String, start As Integer) As Integer
            Dim j As Integer = start
            While j < s.Length AndAlso (Char.IsLetterOrDigit(s(j)) OrElse s(j) = "_"c)
                j += 1
            End While
            Return j
        End Function

        Private Shared Function EndOfNumber(s As String, start As Integer) As Integer
            Dim j As Integer = start
            If s(j) = "&"c Then
                j += 2
                While j < s.Length AndAlso Uri.IsHexDigit(s(j))
                    j += 1
                End While
            Else
                While j < s.Length AndAlso (Char.IsDigit(s(j)) OrElse s(j) = "."c)
                    j += 1
                End While
                If j < s.Length AndAlso (s(j) = "E"c OrElse s(j) = "e"c) Then
                    Dim k As Integer = j + 1
                    If k < s.Length AndAlso (s(k) = "+"c OrElse s(k) = "-"c) Then k += 1
                    If k < s.Length AndAlso Char.IsDigit(s(k)) Then
                        j = k
                        While j < s.Length AndAlso Char.IsDigit(s(j))
                            j += 1
                        End While
                    End If
                End If
            End If
            ' Ký tự kiểu dữ liệu đứng cuối: 1&, 2.5#, 3%
            If j < s.Length AndAlso "%&!#@^".IndexOf(s(j)) >= 0 Then j += 1
            Return j
        End Function

        Private Shared Function StartsWithWord(s As String, start As Integer, word As String) As Boolean
            If start + word.Length > s.Length Then Return False
            If Not String.Equals(s.Substring(start, word.Length), word, StringComparison.OrdinalIgnoreCase) Then Return False
            Return start + word.Length = s.Length OrElse Not (Char.IsLetterOrDigit(s(start + word.Length)) OrElse s(start + word.Length) = "_"c)
        End Function

        Private Shared Function PrevNonSpace(s As String, index As Integer) As Char
            Dim k As Integer = index - 1
            While k >= 0 AndAlso (s(k) = " "c OrElse s(k) = vbTab)
                k -= 1
            End While
            Return If(k >= 0, s(k), ChrW(0))
        End Function
    End Class

End Namespace
