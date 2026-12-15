Imports System.Drawing
Imports System.Globalization
Imports System.Text
Imports System.Text.RegularExpressions

Namespace Forms

    ''' <summary>
    ''' Áp mã định dạng số của Excel lên giá trị đã lưu trong file để Preview hiện chữ giống Excel (số, %, tiền tệ, ngày giờ, ngày Nhật theo niên hiệu, [Red]...).
    ''' Chỉ là mô phỏng: phân số (# ?/?), [DBNum], điều kiện phức tạp và định dạng theo vùng ngôn ngữ chỉ gần đúng; công thức không được tính lại.
    ''' </summary>
    Friend Module PvNumFmt

        Private ReadOnly Inv As CultureInfo = CultureInfo.InvariantCulture

        Private ReadOnly Builtin As New Dictionary(Of Integer, String) From {
            {1, "0"}, {2, "0.00"}, {3, "#,##0"}, {4, "#,##0.00"}, {9, "0%"}, {10, "0.00%"}, {11, "0.00E+00"},
            {14, "yyyy/m/d"}, {15, "d-mmm-yy"}, {16, "d-mmm"}, {17, "mmm-yy"}, {18, "h:mm AM/PM"}, {19, "h:mm:ss AM/PM"},
            {20, "h:mm"}, {21, "h:mm:ss"}, {22, "yyyy/m/d h:mm"},
            {27, "[$-411]ge.m.d"}, {28, "[$-411]ggge""年""m""月""d""日"""}, {29, "[$-411]ggge""年""m""月""d""日"""},
            {30, "m/d/yy"}, {31, "yyyy""年""m""月""d""日"""}, {32, "h""時""mm""分"""}, {33, "h""時""mm""分""ss""秒"""},
            {34, "yyyy""年""m""月"""}, {35, "m""月""d""日"""}, {36, "[$-411]ge.m.d"},
            {37, "#,##0 ;(#,##0)"}, {38, "#,##0 ;[Red](#,##0)"}, {39, "#,##0.00;(#,##0.00)"}, {40, "#,##0.00;[Red](#,##0.00)"},
            {45, "mm:ss"}, {46, "[h]:mm:ss"}, {47, "mmss.0"}, {48, "##0.0E+0"}, {49, "@"},
            {50, "[$-411]ge.m.d"}, {51, "[$-411]ggge""年""m""月""d""日"""}, {52, "yyyy""年""m""月"""}, {53, "m""月""d""日"""},
            {54, "[$-411]ggge""年""m""月""d""日"""}, {55, "yyyy""年""m""月"""}, {56, "m""月""d""日"""}, {57, "[$-411]ge.m.d"},
            {58, "[$-411]ggge""年""m""月""d""日"""}}

        Private Const BuiltinMark As String = "dựng sẵn #"

        ''' <summary>Mã định dạng thật từ chữ "số ..." của dòng định dạng (mã tự đặt hoặc "dựng sẵn #id"); rỗng là General.</summary>
        Public Function Resolve(raw As String) As String
            If String.IsNullOrEmpty(raw) Then Return ""
            If raw.StartsWith(BuiltinMark, StringComparison.Ordinal) Then
                Dim id As Integer
                Dim code As String = Nothing
                If Integer.TryParse(raw.Substring(BuiltinMark.Length), id) AndAlso Builtin.TryGetValue(id, code) Then Return code
                Return ""
            End If
            Return raw
        End Function

        Private Class Sec
            Public Body As String = ""
            Public Col As Color = Color.Empty
            Public HasCond As Boolean
            Public Op As String = ""
            Public Val As Double
        End Class

        Private ReadOnly CondRx As New Regex("^(<=|>=|<>|<|>|=)\s*(-?[\d.]+)$", RegexOptions.Compiled)

        Private Function ColorOf(name As String) As Color
            Select Case name.ToLowerInvariant()
                Case "red" : Return Color.FromArgb(255, 0, 0)
                Case "blue" : Return Color.FromArgb(0, 0, 255)
                Case "green" : Return Color.FromArgb(0, 176, 80)
                Case "black" : Return Color.Black
                Case "white" : Return Color.White
                Case "yellow" : Return Color.FromArgb(200, 170, 0)
                Case "magenta" : Return Color.FromArgb(255, 0, 255)
                Case "cyan" : Return Color.FromArgb(0, 176, 176)
            End Select
            Return Color.Empty
        End Function

        Private Function Split(code As String) As List(Of Sec)
            Dim parts As New List(Of String)()
            Dim sb As New StringBuilder()
            Dim inQ As Boolean = False
            Dim inB As Boolean = False
            Dim i As Integer = 0
            While i < code.Length
                Dim ch As Char = code(i)
                If inQ Then
                    sb.Append(ch)
                    If ch = """"c Then inQ = False
                ElseIf ch = """"c Then
                    inQ = True
                    sb.Append(ch)
                ElseIf ch = "\"c AndAlso i + 1 < code.Length Then
                    sb.Append(ch).Append(code(i + 1))
                    i += 1
                ElseIf ch = "["c Then
                    inB = True
                    sb.Append(ch)
                ElseIf ch = "]"c Then
                    inB = False
                    sb.Append(ch)
                ElseIf ch = ";"c AndAlso Not inB Then
                    parts.Add(sb.ToString())
                    sb.Clear()
                Else
                    sb.Append(ch)
                End If
                i += 1
            End While
            parts.Add(sb.ToString())
            Dim res As New List(Of Sec)()
            For Each p As String In parts
                Dim s As New Sec()
                Dim body As New StringBuilder()
                Dim k As Integer = 0
                Dim q As Boolean = False
                While k < p.Length
                    Dim ch As Char = p(k)
                    If q Then
                        body.Append(ch)
                        If ch = """"c Then q = False
                        k += 1
                    ElseIf ch = """"c Then
                        q = True
                        body.Append(ch)
                        k += 1
                    ElseIf ch = "\"c AndAlso k + 1 < p.Length Then
                        body.Append(ch).Append(p(k + 1))
                        k += 2
                    ElseIf ch = "["c Then
                        Dim j As Integer = p.IndexOf("]"c, k)
                        If j < 0 Then
                            body.Append(ch)
                            k += 1
                        Else
                            Dim inner As String = p.Substring(k + 1, j - k - 1)
                            Dim cm As Match = CondRx.Match(inner.Trim())
                            If cm.Success Then
                                s.HasCond = True
                                s.Op = cm.Groups(1).Value
                                Double.TryParse(cm.Groups(2).Value, NumberStyles.Float, Inv, s.Val)
                            ElseIf Regex.IsMatch(inner, "^[hmsHMS]+$") OrElse inner.StartsWith("$", StringComparison.Ordinal) Then
                                body.Append("[").Append(inner).Append("]")
                            Else
                                Dim c As Color = ColorOf(inner)
                                If Not c.IsEmpty Then s.Col = c
                            End If
                            k = j + 1
                        End If
                    Else
                        body.Append(ch)
                        k += 1
                    End If
                End While
                s.Body = body.ToString()
                res.Add(s)
            Next
            Return res
        End Function

        Private Function CondOk(v As Double, s As Sec) As Boolean
            Select Case s.Op
                Case "<" : Return v < s.Val
                Case ">" : Return v > s.Val
                Case "<=" : Return v <= s.Val
                Case ">=" : Return v >= s.Val
                Case "=" : Return v = s.Val
                Case "<>" : Return v <> s.Val
            End Select
            Return False
        End Function

        ''' <summary>Chữ hiển thị của giá trị đã lưu (số, ngày dạng yyyy/MM/dd, chuỗi có nháy kép...) theo mã định dạng; isNumber cho biết căn phải mặc định; numColor là màu [Red]... nếu có.</summary>
        Public Function FormatCell(text As String, code As String, ByRef numColor As Color, ByRef isNumber As Boolean) As String
            numColor = Color.Empty
            isNumber = False
            If String.IsNullOrEmpty(text) Then Return ""
            If text.Length >= 2 AndAlso text(0) = """"c AndAlso text(text.Length - 1) = """"c Then
                Return ApplyText(text.Substring(1, text.Length - 2), code)
            End If
            Dim serial As Double
            Dim isDateText As Boolean = TryDateText(text, serial)
            Dim d As Double = serial
            If Not isDateText Then
                If Not Double.TryParse(text, NumberStyles.Float, Inv, d) Then Return text
                serial = d
            End If
            isNumber = True
            If String.IsNullOrEmpty(code) OrElse code.Equals("General", StringComparison.OrdinalIgnoreCase) Then
                Return If(isDateText, text, General(d))
            End If
            Dim secs As List(Of Sec) = Split(code)
            Dim pick As Integer = 0
            Dim useAbs As Boolean = False
            If secs.Any(Function(x) x.HasCond) Then
                pick = -1
                For i As Integer = 0 To secs.Count - 1
                    If secs(i).HasCond Then
                        If CondOk(d, secs(i)) Then
                            pick = i
                            Exit For
                        End If
                    ElseIf i = secs.Count - 1 Then
                        pick = i
                    End If
                Next
                If pick < 0 Then pick = secs.Count - 1
                useAbs = pick > 0 AndAlso d < 0
            ElseIf secs.Count = 2 Then
                pick = If(d < 0, 1, 0)
                useAbs = d < 0
            ElseIf secs.Count >= 3 Then
                pick = If(d > 0, 0, If(d < 0, 1, 2))
                useAbs = d < 0
            End If
            Dim sec As Sec = secs(pick)
            numColor = sec.Col
            Dim body As String = sec.Body
            If body.Length = 0 Then Return ""
            If IsDateBody(body) Then
                Return FormatDate(serial, body)
            End If
            Return FormatNumber(If(useAbs, Math.Abs(d), d), body)
        End Function

        Private Function General(d As Double) As String
            If d = Math.Floor(d) AndAlso Math.Abs(d) < 100000000000.0 Then Return d.ToString("0", Inv)
            Return d.ToString("G11", Inv)
        End Function

        ' ---------- văn bản ----------
        Private Function ApplyText(s As String, code As String) As String
            If String.IsNullOrEmpty(code) Then Return s
            Dim secs As List(Of Sec) = Split(code)
            Dim body As String = Nothing
            If secs.Count >= 4 Then
                body = secs(3).Body
            ElseIf secs.Count = 1 AndAlso secs(0).Body.Contains("@") Then
                body = secs(0).Body
            End If
            If body Is Nothing Then Return s
            Dim sb As New StringBuilder()
            Dim i As Integer = 0
            While i < body.Length
                Dim ch As Char = body(i)
                If ch = """"c Then
                    Dim j As Integer = body.IndexOf(""""c, i + 1)
                    If j < 0 Then j = body.Length
                    sb.Append(body.Substring(i + 1, j - i - 1))
                    i = j + 1
                ElseIf ch = "\"c AndAlso i + 1 < body.Length Then
                    sb.Append(body(i + 1))
                    i += 2
                ElseIf ch = "@"c Then
                    sb.Append(s)
                    i += 1
                ElseIf ch = "_"c OrElse ch = "*"c Then
                    i += 2
                Else
                    sb.Append(ch)
                    i += 1
                End If
            End While
            Return sb.ToString()
        End Function

        ' ---------- số ----------
        Private Function FormatNumber(v As Double, body As String) As String
            If Regex.IsMatch(StripQuoted(body), "[#0?]\s*/\s*[#0?\d]") Then Return General(v)
            Dim net As New StringBuilder()
            Dim hasDigit As Boolean = False
            Dim i As Integer = 0
            While i < body.Length
                Dim ch As Char = body(i)
                If String.Compare(body, i, "General", 0, 7, StringComparison.OrdinalIgnoreCase) = 0 Then
                    net.Append("0.##########")
                    hasDigit = True
                    i += 7
                ElseIf ch = """"c Then
                    Dim j As Integer = body.IndexOf(""""c, i + 1)
                    If j < 0 Then j = body.Length
                    For Each q As Char In body.Substring(i + 1, j - i - 1)
                        net.Append("\"c).Append(q)
                    Next
                    i = j + 1
                ElseIf ch = "\"c AndAlso i + 1 < body.Length Then
                    net.Append("\"c).Append(body(i + 1))
                    i += 2
                ElseIf ch = "_"c Then
                    net.Append("\ ")
                    i += 2
                ElseIf ch = "*"c Then
                    i += 2
                ElseIf ch = "["c Then
                    Dim j As Integer = body.IndexOf("]"c, i)
                    If j < 0 Then j = body.Length - 1
                    Dim inner As String = body.Substring(i + 1, Math.Max(0, j - i - 1))
                    If inner.StartsWith("$", StringComparison.Ordinal) Then
                        Dim cur As String = inner.Substring(1)
                        Dim k As Integer = cur.IndexOf("-"c)
                        If k >= 0 Then cur = cur.Substring(0, k)
                        For Each q As Char In cur
                            net.Append("\"c).Append(q)
                        Next
                    End If
                    i = j + 1
                ElseIf ch = "0"c OrElse ch = "#"c Then
                    net.Append(ch)
                    hasDigit = True
                    i += 1
                ElseIf ch = "?"c Then
                    net.Append("#"c)
                    hasDigit = True
                    i += 1
                ElseIf ch = "."c OrElse ch = ","c OrElse ch = "%"c Then
                    net.Append(ch)
                    i += 1
                ElseIf (ch = "E"c OrElse ch = "e"c) AndAlso i + 1 < body.Length AndAlso (body(i + 1) = "+"c OrElse body(i + 1) = "-"c) Then
                    net.Append("E").Append(body(i + 1))
                    i += 2
                ElseIf ch = "@"c Then
                    i += 1
                Else
                    net.Append("\"c).Append(ch)
                    i += 1
                End If
            End While
            Try
                Return v.ToString(net.ToString(), Inv)
            Catch ex As FormatException
                Return General(v)
            End Try
        End Function

        Private Function StripQuoted(body As String) As String
            Return Regex.Replace(body, """[^""]*""|\\.|\[[^\]]*\]", "")
        End Function

        ' ---------- ngày giờ ----------
        Private Function IsDateBody(body As String) As Boolean
            Dim s As String = Regex.Replace(StripQuoted(body), "General", "", RegexOptions.IgnoreCase)
            If Regex.IsMatch(body, "\[[hmsHMS]+\]") Then Return True
            s = Regex.Replace(s, "[eE][+-]", "")
            If s.IndexOf("aaa", StringComparison.OrdinalIgnoreCase) >= 0 Then Return True
            Return Regex.IsMatch(s, "[ymdhsgbYMDHSGB]")
        End Function

        Private ReadOnly DateRx As New Regex("^\d{4}/\d{2}/\d{2}( \d{2}:\d{2}:\d{2})?$", RegexOptions.Compiled)
        Private ReadOnly TimeRx As New Regex("^\d{2}:\d{2}:\d{2}$", RegexOptions.Compiled)

        Private Function TryDateText(text As String, ByRef serial As Double) As Boolean
            Dim dt As DateTime
            If DateRx.IsMatch(text) Then
                If DateTime.TryParseExact(text, New String() {"yyyy/MM/dd HH:mm:ss", "yyyy/MM/dd"}, Inv, DateTimeStyles.None, dt) Then
                    serial = dt.ToOADate()
                    Return True
                End If
            ElseIf TimeRx.IsMatch(text) Then
                If DateTime.TryParseExact(text, "HH:mm:ss", Inv, DateTimeStyles.None, dt) Then
                    serial = dt.TimeOfDay.TotalDays
                    Return True
                End If
            End If
            Return False
        End Function

        Private Function Tokenize(body As String) As List(Of String())
            Dim res As New List(Of String())()
            Dim lit As New StringBuilder()
            Dim flush As Action = Sub()
                                      If lit.Length > 0 Then
                                          res.Add(New String() {"L", lit.ToString()})
                                          lit.Clear()
                                      End If
                                  End Sub
            Dim i As Integer = 0
            While i < body.Length
                Dim ch As Char = body(i)
                Dim low As Char = Char.ToLowerInvariant(ch)
                If ch = """"c Then
                    Dim j As Integer = body.IndexOf(""""c, i + 1)
                    If j < 0 Then j = body.Length
                    lit.Append(body.Substring(i + 1, Math.Max(0, j - i - 1)))
                    i = j + 1
                ElseIf ch = "\"c Then
                    If i + 1 < body.Length Then lit.Append(body(i + 1))
                    i += 2
                ElseIf ch = "_"c Then
                    lit.Append(" "c)
                    i += 2
                ElseIf ch = "*"c Then
                    i += 2
                ElseIf ch = "["c Then
                    Dim j As Integer = body.IndexOf("]"c, i)
                    If j < 0 Then
                        lit.Append(ch)
                        i += 1
                    Else
                        Dim inner As String = body.Substring(i + 1, j - i - 1)
                        If Regex.IsMatch(inner, "^[hmsHMS]+$") Then
                            flush()
                            res.Add(New String() {"E", inner.ToLowerInvariant()})
                        ElseIf inner.StartsWith("$", StringComparison.Ordinal) Then
                            Dim cur As String = inner.Substring(1)
                            Dim k As Integer = cur.IndexOf("-"c)
                            lit.Append(If(k >= 0, cur.Substring(0, k), cur))
                        End If
                        i = j + 1
                    End If
                ElseIf ch = "."c AndAlso i + 1 < body.Length AndAlso body(i + 1) = "0"c Then
                    Dim n As Integer = 0
                    While i + 1 + n < body.Length AndAlso body(i + 1 + n) = "0"c
                        n += 1
                    End While
                    flush()
                    res.Add(New String() {"T", "." & New String("0"c, n)})
                    i += 1 + n
                ElseIf low = "a" Then
                    If String.Compare(body, i, "am/pm", 0, 5, StringComparison.OrdinalIgnoreCase) = 0 Then
                        flush()
                        res.Add(New String() {"T", "ampm"})
                        i += 5
                    ElseIf String.Compare(body, i, "a/p", 0, 3, StringComparison.OrdinalIgnoreCase) = 0 Then
                        flush()
                        res.Add(New String() {"T", "ap"})
                        i += 3
                    Else
                        Dim n As Integer = 0
                        While i + n < body.Length AndAlso Char.ToLowerInvariant(body(i + n)) = "a"c
                            n += 1
                        End While
                        If n >= 3 Then
                            flush()
                            res.Add(New String() {"T", New String("a"c, Math.Min(n, 4))})
                        Else
                            lit.Append(body.Substring(i, n))
                        End If
                        i += n
                    End If
                ElseIf "ymdhsgeb".IndexOf(low) >= 0 Then
                    Dim n As Integer = 0
                    While i + n < body.Length AndAlso Char.ToLowerInvariant(body(i + n)) = low
                        n += 1
                    End While
                    flush()
                    res.Add(New String() {"T", New String(low, n)})
                    i += n
                Else
                    lit.Append(ch)
                    i += 1
                End If
            End While
            flush()
            Return res
        End Function

        Private ReadOnly Eras As Object()() = {
            New Object() {New DateTime(2019, 5, 1), "令和", "R"}, New Object() {New DateTime(1989, 1, 8), "平成", "H"},
            New Object() {New DateTime(1926, 12, 25), "昭和", "S"}, New Object() {New DateTime(1912, 7, 30), "大正", "T"},
            New Object() {New DateTime(1873, 1, 1), "明治", "M"}}

        Private Function FormatDate(serial As Double, body As String) As String
            Dim toks As List(Of String()) = Tokenize(body)
            Dim hasAmPm As Boolean = toks.Any(Function(t) t(0) = "T" AndAlso (t(1) = "ampm" OrElse t(1) = "ap"))
            Dim hasFrac As Boolean = toks.Any(Function(t) t(0) = "T" AndAlso t(1).StartsWith(".", StringComparison.Ordinal))
            Dim secs As Double = If(hasFrac, serial * 86400.0, Math.Round(serial * 86400.0))
            Dim baseDate As New DateTime(1899, 12, 30)
            If serial >= 1 AndAlso serial < 61 Then baseDate = New DateTime(1899, 12, 31)
            Dim dt As DateTime
            Try
                dt = baseDate.AddSeconds(secs)
            Catch ex As ArgumentOutOfRangeException
                Return serial.ToString(Inv)
            End Try
            ' vị trí các token không phải chữ thường để phân biệt tháng/phút
            Dim real As New List(Of Integer)()
            For i As Integer = 0 To toks.Count - 1
                If toks(i)(0) <> "L" Then real.Add(i)
            Next
            Dim sb As New StringBuilder()
            For i As Integer = 0 To toks.Count - 1
                Dim t As String() = toks(i)
                If t(0) = "L" Then
                    sb.Append(t(1))
                    Continue For
                End If
                If t(0) = "E" Then
                    Dim n As Double = If(t(1)(0) = "h"c, Math.Floor(secs / 3600.0), If(t(1)(0) = "m"c, Math.Floor(secs / 60.0), Math.Floor(secs)))
                    sb.Append(CLng(n).ToString(Inv).PadLeft(t(1).Length, "0"c))
                    Continue For
                End If
                Dim k As String = t(1)
                If k = "ampm" Then
                    sb.Append(If(dt.Hour < 12, "AM", "PM"))
                    Continue For
                ElseIf k = "ap" Then
                    sb.Append(If(dt.Hour < 12, "A", "P"))
                    Continue For
                End If
                Dim c As Char = k(0)
                Select Case c
                    Case "y"c
                        sb.Append(If(k.Length <= 2, (dt.Year Mod 100).ToString("00", Inv), dt.Year.ToString("0000", Inv)))
                    Case "m"c
                        Dim pos As Integer = real.IndexOf(i)
                        Dim isMin As Boolean = False
                        If pos > 0 Then
                            Dim pv As String() = toks(real(pos - 1))
                            If pv(1)(0) = "h"c Then isMin = True
                        End If
                        If Not isMin AndAlso pos >= 0 AndAlso pos + 1 < real.Count Then
                            Dim nx As String() = toks(real(pos + 1))
                            If nx(1)(0) = "s"c Then isMin = True
                        End If
                        If isMin Then
                            sb.Append(dt.Minute.ToString(If(k.Length >= 2, "00", "0"), Inv))
                        Else
                            Select Case k.Length
                                Case 1 : sb.Append(dt.Month.ToString(Inv))
                                Case 2 : sb.Append(dt.Month.ToString("00", Inv))
                                Case 3 : sb.Append(Inv.DateTimeFormat.GetAbbreviatedMonthName(dt.Month))
                                Case 4 : sb.Append(Inv.DateTimeFormat.GetMonthName(dt.Month))
                                Case Else : sb.Append(Inv.DateTimeFormat.GetMonthName(dt.Month).Substring(0, 1))
                            End Select
                        End If
                    Case "d"c
                        Select Case k.Length
                            Case 1 : sb.Append(dt.Day.ToString(Inv))
                            Case 2 : sb.Append(dt.Day.ToString("00", Inv))
                            Case 3 : sb.Append(Inv.DateTimeFormat.GetAbbreviatedDayName(dt.DayOfWeek))
                            Case Else : sb.Append(Inv.DateTimeFormat.GetDayName(dt.DayOfWeek))
                        End Select
                    Case "a"c
                        Dim jp As String = "日月火水木金土"
                        Dim dn As String = jp.Substring(CInt(dt.DayOfWeek), 1)
                        sb.Append(If(k.Length = 3, dn, dn & "曜日"))
                    Case "h"c
                        Dim h As Integer = dt.Hour
                        If hasAmPm Then
                            h = h Mod 12
                            If h = 0 Then h = 12
                        End If
                        sb.Append(h.ToString(If(k.Length >= 2, "00", "0"), Inv))
                    Case "s"c
                        sb.Append(dt.Second.ToString(If(k.Length >= 2, "00", "0"), Inv))
                    Case "."c
                        Dim n As Integer = k.Length - 1
                        Dim frac As Double = secs - Math.Floor(secs)
                        sb.Append("."c).Append(CLng(Math.Floor(frac * Math.Pow(10, n))).ToString(Inv).PadLeft(n, "0"c))
                    Case "g"c, "e"c
                        Dim era As Object() = Nothing
                        For Each er As Object() In Eras
                            If dt >= CDate(er(0)) Then
                                era = er
                                Exit For
                            End If
                        Next
                        If era Is Nothing Then
                            sb.Append(If(c = "e"c, dt.Year.ToString(Inv), ""))
                        ElseIf c = "g"c Then
                            Dim nm As String = CStr(era(1))
                            sb.Append(If(k.Length = 1, CStr(era(2)), If(k.Length = 2, nm.Substring(0, 1), nm)))
                        Else
                            Dim ey As Integer = dt.Year - CDate(era(0)).Year + 1
                            sb.Append(ey.ToString(If(k.Length >= 2, "00", "0"), Inv))
                        End If
                    Case "b"c
                        sb.Append((dt.Year + 543).ToString(Inv))
                    Case Else
                        sb.Append(k)
                End Select
            Next
            Return sb.ToString()
        End Function

    End Module

End Namespace
