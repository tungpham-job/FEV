Imports System.Drawing
Imports System.Globalization
Imports System.Text.RegularExpressions
Imports VbaSync.Core

Namespace Forms

    ''' <summary>Kết quả áp định dạng có điều kiện lên một ô.</summary>
    Friend Class PvCfResult
        Public Fill As Color = Color.Empty
        Public FontCol As Color = Color.Empty
        Public BarColor As Color = Color.Empty
        Public BarFrac As Single
    End Class

    ''' <summary>Kết quả đánh giá một quy tắc tại một ô (để hiện True/False).</summary>
    Friend Class PvCfTrace
        Public Priority As Integer
        Public Desc As String = ""
        Public Hit As Boolean
        ''' <summary>Không tính được (công thức phức tạp, bộ biểu tượng...): không đoán True/False.</summary>
        Public Unknown As Boolean
        ''' <summary>Không xét vì quy tắc đứng trước đã "dừng nếu đúng".</summary>
        Public Skipped As Boolean
        Public StopIfTrue As Boolean
        Public Fill As Color = Color.Empty
    End Class

    Friend Class PvCfRule
        Public Type As String = ""
        Public Op As String = ""
        Public Priority As Integer
        Public StopIfTrue As Boolean
        Public Formulas As New List(Of String)
        Public Text As String = ""
        Public Fill As Color = Color.Empty
        Public FontCol As Color = Color.Empty
        Public ScaleColors As New List(Of Color)
        Public ScaleVo As New List(Of String())
        Public BarColor As Color = Color.Empty
        Public Rank As Integer = 10
        Public Bottom As Boolean
        Public Percent As Boolean
        Public Above As Boolean = True
        Public Blocks As New List(Of Integer())
        Public Nums As List(Of Double)
        Public Counts As Dictionary(Of String, Integer)
    End Class

    ''' <summary>Định dạng có điều kiện của một sheet (từ các dòng "Định dạng có điều kiện : ..." của mục Đối tượng), tính lại trên giá trị đã lưu.
    ''' Hỗ trợ: cellIs, expression dạng "ô so sánh số/chữ", chứa/bắt đầu/kết thúc chữ, trùng/duy nhất, ô trống, top/bottom, trên/dưới trung bình, thang màu, thanh dữ liệu.
    ''' Chưa vẽ: bộ biểu tượng, khoảng thời gian, công thức phức tạp (bỏ qua, không đoán).</summary>
    Friend Class PvCond
        Public ReadOnly Rules As New List(Of PvCfRule)

        Private Shared ReadOnly ExprRx As New Regex("^(\$?)([A-Z]{1,3})(\$?)(\d+)\s*(<=|>=|<>|<|>|=)\s*(.+)$", RegexOptions.Compiled)
        Private Shared ReadOnly BlockRx As New Regex("^([A-Z]{1,3})(\d+)(?::([A-Z]{1,3})(\d+))?$", RegexOptions.Compiled)

        Public Shared Function Parse(lines As String()) As PvCond
            Dim pc As New PvCond()
            If lines Is Nothing Then Return pc
            For Each ln As String In lines
                If ln Is Nothing OrElse Not ln.StartsWith("Định dạng có điều kiện : ", StringComparison.Ordinal) Then Continue For
                Dim root As PvNode = PvNode.Parse(ln.Substring("Định dạng có điều kiện : ".Length))
                If root Is Nothing Then Continue For
                Dim blocks As New List(Of Integer())
                For Each part As String In root.Attr("sqref").Split(" "c)
                    Dim m As Match = BlockRx.Match(part)
                    If Not m.Success Then Continue For
                    Dim c1 As Integer = PvSheetFmt.ColNum(m.Groups(1).Value)
                    Dim r1 As Integer = CInt(m.Groups(2).Value)
                    blocks.Add(New Integer() {c1, r1, If(m.Groups(3).Success, PvSheetFmt.ColNum(m.Groups(3).Value), c1), If(m.Groups(4).Success, CInt(m.Groups(4).Value), r1)})
                Next
                If blocks.Count = 0 Then Continue For
                For Each r As PvNode In root.KidsNamed("cfRule")
                    Dim rule As New PvCfRule With {.Type = r.Attr("type"), .Op = r.Attr("operator"), .StopIfTrue = (r.Attr("stopIfTrue") = "1"), .Text = r.Attr("text"), .Blocks = blocks}
                    Integer.TryParse(r.Attr("priority"), rule.Priority)
                    If r.Attr("rank").Length > 0 Then Integer.TryParse(r.Attr("rank"), rule.Rank)
                    rule.Bottom = (r.Attr("bottom") = "1")
                    rule.Percent = (r.Attr("percent") = "1")
                    rule.Above = (r.Attr("aboveAverage") <> "0")
                    For Each k As PvNode In r.Kids
                        If k.Name = "formula" Then rule.Formulas.Add(k.Text)
                    Next
                    Dim dxf As String = r.Attr("dxf")
                    If dxf.Length > 0 Then
                        rule.Fill = ColorOf(dxf, "bgColor")
                        If rule.Fill.IsEmpty Then rule.Fill = ColorOf(dxf, "fgColor")
                        rule.FontCol = ColorOf(dxf, "font\{[^}]*?color")
                    End If
                    Dim cs As PvNode = r.Kid("colorScale")
                    If cs IsNot Nothing Then
                        For Each k As PvNode In cs.Kids
                            If k.Name = "color" Then rule.ScaleColors.Add(PvColors.Parse(String.Join(", ", k.Attrs.Select(Function(a) a.Key & "=" & a.Value))))
                            If k.Name = "cfvo" Then rule.ScaleVo.Add(New String() {k.Attr("type"), k.Attr("val")})
                        Next
                    End If
                    Dim db As PvNode = r.Kid("dataBar")
                    If db IsNot Nothing Then
                        For Each k As PvNode In db.Kids
                            If k.Name = "color" Then rule.BarColor = PvColors.Parse(String.Join(", ", k.Attrs.Select(Function(a) a.Key & "=" & a.Value)))
                            If k.Name = "cfvo" Then rule.ScaleVo.Add(New String() {k.Attr("type"), k.Attr("val")})
                        Next
                    End If
                    pc.Rules.Add(rule)
                Next
            Next
            pc.Rules.Sort(Function(a, b) a.Priority.CompareTo(b.Priority))
            Return pc
        End Function

        Private Shared Function ColorOf(text As String, kind As String) As Color
            Dim m As Match = Regex.Match(text, kind & "\(([^)]*)\)")
            If m.Success Then Return PvColors.Parse(m.Groups(1).Value)
            Return Color.Empty
        End Function

        Public ReadOnly Property HasRules As Boolean
            Get
                Return Rules.Count > 0
            End Get
        End Property

        Private Shared Function Unq(v As String) As String
            If v.Length >= 2 AndAlso v(0) = """"c AndAlso v(v.Length - 1) = """"c Then Return v.Substring(1, v.Length - 2)
            Return v
        End Function

        Private Shared Function TryNum(v As String, ByRef d As Double) As Boolean
            If v.Length = 0 OrElse v(0) = """"c Then Return False
            Return Double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, d)
        End Function

        Private Shared Function BlockOf(rule As PvCfRule, c As Integer, r As Integer) As Integer()
            For Each b As Integer() In rule.Blocks
                If c >= b(0) AndAlso c <= b(2) AndAlso r >= b(1) AndAlso r <= b(3) Then Return b
            Next
            Return Nothing
        End Function

        Private Shared Sub Collect(rule As PvCfRule, values As Dictionary(Of Long, PvCell))
            If rule.Nums IsNot Nothing Then Return
            rule.Nums = New List(Of Double)
            rule.Counts = New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
            For Each b As Integer() In rule.Blocks
                For rr As Integer = b(1) To Math.Min(b(3), b(1) + 2000)
                    For cc As Integer = b(0) To Math.Min(b(2), b(0) + 200)
                        Dim cv As PvCell = Nothing
                        If Not values.TryGetValue(CLng(rr) * 100000L + cc, cv) Then Continue For
                        Dim d As Double
                        If TryNum(cv.Value, d) Then rule.Nums.Add(d)
                        Dim t As String = Unq(cv.Value)
                        rule.Counts(t) = If(rule.Counts.ContainsKey(t), rule.Counts(t) + 1, 1)
                    Next
                Next
            Next
            rule.Nums.Sort()
        End Sub

        Private Shared Function Compare(op As String, a As String, b As String) As Boolean
            Dim x, y As Double
            Dim cmp As Integer
            If TryNum(a, x) AndAlso Double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, y) Then
                cmp = x.CompareTo(y)
            Else
                cmp = String.Compare(Unq(a), Unq(b), StringComparison.OrdinalIgnoreCase)
            End If
            Select Case op
                Case "greaterThan", ">" : Return cmp > 0
                Case "lessThan", "<" : Return cmp < 0
                Case "equal", "=" : Return cmp = 0
                Case "notEqual", "<>" : Return cmp <> 0
                Case "greaterThanOrEqual", ">=" : Return cmp >= 0
                Case "lessThanOrEqual", "<=" : Return cmp <= 0
            End Select
            Return False
        End Function

        Private Shared Function VoValue(vo As String(), nums As List(Of Double)) As Double
            Dim mn As Double = nums(0)
            Dim mx As Double = nums(nums.Count - 1)
            Dim v As Double
            Select Case vo(0)
                Case "min" : Return mn
                Case "max" : Return mx
                Case "num" : Double.TryParse(vo(1), NumberStyles.Float, CultureInfo.InvariantCulture, v) : Return v
                Case "percent" : Double.TryParse(vo(1), NumberStyles.Float, CultureInfo.InvariantCulture, v) : Return mn + (mx - mn) * v / 100.0
                Case "percentile"
                    Double.TryParse(vo(1), NumberStyles.Float, CultureInfo.InvariantCulture, v)
                    Dim pos As Double = (nums.Count - 1) * v / 100.0
                    Dim lo As Integer = CInt(Math.Floor(pos))
                    Dim hi As Integer = Math.Min(nums.Count - 1, lo + 1)
                    Return nums(lo) + (nums(hi) - nums(lo)) * (pos - lo)
            End Select
            Return mn
        End Function

        Private Shared Function Lerp(a As Color, b As Color, t As Double) As Color
            t = Math.Max(0, Math.Min(1, t))
            If Double.IsNaN(t) Then t = 0
            Return Color.FromArgb(CInt(CInt(a.R) + (CInt(b.R) - CInt(a.R)) * t), CInt(CInt(a.G) + (CInt(b.G) - CInt(a.G)) * t), CInt(CInt(a.B) + (CInt(b.B) - CInt(a.B)) * t))
        End Function

        ''' <summary>Mô tả ngắn một quy tắc (dùng cho bảng True/False).</summary>
        Public Shared Function Describe(rule As PvCfRule) As String
            Dim f1 As String = If(rule.Formulas.Count > 0, rule.Formulas(0), "")
            Dim f2 As String = If(rule.Formulas.Count > 1, rule.Formulas(1), "")
            Select Case rule.Type
                Case "cellIs" : Return Loc.T("Giá trị ô") & " " & PvCardBuilder.Op(rule.Op) & " " & f1 & If(f2.Length > 0, " .. " & f2, "")
                Case "expression" : Return Loc.T("Công thức") & ": " & f1
                Case "containsText" : Return Loc.T("Chứa chữ") & " " & rule.Text
                Case "notContainsText" : Return Loc.T("Không chứa chữ") & " " & rule.Text
                Case "beginsWith" : Return Loc.T("Bắt đầu bằng") & " " & rule.Text
                Case "endsWith" : Return Loc.T("Kết thúc bằng") & " " & rule.Text
                Case "duplicateValues" : Return Loc.T("Giá trị trùng")
                Case "uniqueValues" : Return Loc.T("Giá trị duy nhất")
                Case "containsBlanks" : Return Loc.T("Ô trống")
                Case "notContainsBlanks" : Return Loc.T("Ô không trống")
                Case "top10" : Return Loc.T("Top/Bottom") & " " & rule.Rank & If(rule.Bottom, " (" & Loc.T("cuối") & ")", "") & If(rule.Percent, " %", "")
                Case "aboveAverage" : Return If(rule.Above, Loc.T("Trên trung bình"), Loc.T("Dưới trung bình"))
                Case "colorScale" : Return Loc.T("Thang màu")
                Case "dataBar" : Return Loc.T("Thanh dữ liệu")
                Case "iconSet" : Return Loc.T("Bộ biểu tượng")
                Case "timePeriod" : Return Loc.T("Khoảng thời gian")
            End Select
            Return rule.Type
        End Function

        ''' <summary>Kết quả từng quy tắc áp lên ô (c, r), theo thứ tự ưu tiên; chỉ gồm quy tắc có vùng chứa ô.</summary>
        Public Function Trace(c As Integer, r As Integer, values As Dictionary(Of Long, PvCell)) As List(Of PvCfTrace)
            Dim tr As New List(Of PvCfTrace)
            EvalCore(c, r, values, tr)
            Return tr
        End Function

        ''' <summary>Áp các quy tắc lên ô (c, r); Nothing nếu không quy tắc nào khớp.</summary>
        Public Function Eval(c As Integer, r As Integer, values As Dictionary(Of Long, PvCell)) As PvCfResult
            Return EvalCore(c, r, values, Nothing)
        End Function

        Private Function EvalCore(c As Integer, r As Integer, values As Dictionary(Of Long, PvCell), trace As List(Of PvCfTrace)) As PvCfResult
            If Rules.Count = 0 OrElse values Is Nothing Then Return Nothing
            Dim res As PvCfResult = Nothing
            Dim cell As PvCell = Nothing
            values.TryGetValue(CLng(r) * 100000L + c, cell)
            Dim raw As String = If(cell Is Nothing, "", cell.Value)
            Dim num As Double
            Dim isNum As Boolean = TryNum(raw, num)
            Dim stopped As Boolean = False
            For Each rule As PvCfRule In Rules
                Dim blk As Integer() = BlockOf(rule, c, r)
                If blk Is Nothing Then Continue For
                Dim tr As PvCfTrace = Nothing
                If trace IsNot Nothing Then
                    tr = New PvCfTrace With {.Priority = rule.Priority, .Desc = Describe(rule), .StopIfTrue = rule.StopIfTrue, .Fill = rule.Fill}
                    trace.Add(tr)
                End If
                If stopped Then
                    If trace Is Nothing Then Exit For
                    tr.Skipped = True
                    Continue For
                End If
                Dim hit As Boolean = False
                Select Case rule.Type
                    Case "cellIs"
                        If cell IsNot Nothing AndAlso rule.Formulas.Count > 0 Then
                            If rule.Op = "between" OrElse rule.Op = "notBetween" Then
                                If rule.Formulas.Count > 1 Then
                                    Dim inside As Boolean = Compare("greaterThanOrEqual", raw, rule.Formulas(0)) AndAlso Compare("lessThanOrEqual", raw, rule.Formulas(1))
                                    hit = If(rule.Op = "between", inside, Not inside)
                                End If
                            Else
                                hit = Compare(rule.Op, raw, rule.Formulas(0))
                            End If
                        End If
                    Case "expression"
                        If cell IsNot Nothing AndAlso rule.Formulas.Count > 0 Then
                            Dim f As String = rule.Formulas(0).Replace("_xlnm.", "").TrimStart("="c).Trim()
                            Dim m As Match = ExprRx.Match(f)
                            If m.Success Then
                                Dim rc As Integer = PvSheetFmt.ColNum(m.Groups(2).Value)
                                Dim rr As Integer = CInt(m.Groups(4).Value)
                                If m.Groups(1).Value <> "$" Then rc += c - blk(0)
                                If m.Groups(3).Value <> "$" Then rr += r - blk(1)
                                Dim rcell As PvCell = Nothing
                                Dim rv As String = ""
                                If values.TryGetValue(CLng(rr) * 100000L + rc, rcell) Then rv = rcell.Value
                                hit = Compare(m.Groups(5).Value, rv, m.Groups(6).Value.Trim())
                            ElseIf tr IsNot Nothing Then
                                tr.Unknown = True
                            End If
                        End If
                    Case "containsText" : hit = cell IsNot Nothing AndAlso rule.Text.Length > 0 AndAlso Unq(raw).IndexOf(rule.Text, StringComparison.OrdinalIgnoreCase) >= 0
                    Case "notContainsText" : hit = cell IsNot Nothing AndAlso rule.Text.Length > 0 AndAlso Unq(raw).IndexOf(rule.Text, StringComparison.OrdinalIgnoreCase) < 0
                    Case "beginsWith" : hit = cell IsNot Nothing AndAlso rule.Text.Length > 0 AndAlso Unq(raw).StartsWith(rule.Text, StringComparison.OrdinalIgnoreCase)
                    Case "endsWith" : hit = cell IsNot Nothing AndAlso rule.Text.Length > 0 AndAlso Unq(raw).EndsWith(rule.Text, StringComparison.OrdinalIgnoreCase)
                    Case "containsBlanks" : hit = (cell Is Nothing OrElse Unq(raw).Length = 0)
                    Case "notContainsBlanks" : hit = (cell IsNot Nothing AndAlso Unq(raw).Length > 0)
                    Case "duplicateValues", "uniqueValues"
                        If cell IsNot Nothing AndAlso Unq(raw).Length > 0 Then
                            Collect(rule, values)
                            Dim n As Integer = 0
                            rule.Counts.TryGetValue(Unq(raw), n)
                            hit = If(rule.Type = "duplicateValues", n > 1, n = 1)
                        End If
                    Case "top10"
                        If isNum Then
                            Collect(rule, values)
                            Dim cnt As Integer = If(rule.Percent, Math.Max(1, CInt(Math.Floor(rule.Nums.Count * rule.Rank / 100.0))), rule.Rank)
                            cnt = Math.Min(cnt, rule.Nums.Count)
                            If cnt > 0 Then
                                hit = If(rule.Bottom, num <= rule.Nums(cnt - 1), num >= rule.Nums(rule.Nums.Count - cnt))
                            End If
                        End If
                    Case "aboveAverage"
                        If isNum Then
                            Collect(rule, values)
                            If rule.Nums.Count > 0 Then
                                Dim avg As Double = rule.Nums.Average()
                                hit = If(rule.Above, num > avg, num < avg)
                            End If
                        End If
                    Case "colorScale"
                        If isNum AndAlso rule.ScaleColors.Count >= 2 Then
                            Collect(rule, values)
                            If rule.Nums.Count > 0 Then
                                Dim pts As New List(Of Double)
                                For Each vo As String() In rule.ScaleVo
                                    pts.Add(VoValue(vo, rule.Nums))
                                Next
                                Dim col As Color
                                If rule.ScaleColors.Count >= 3 AndAlso pts.Count >= 3 Then
                                    If num <= pts(1) Then
                                        col = Lerp(rule.ScaleColors(0), rule.ScaleColors(1), If(pts(1) > pts(0), (num - pts(0)) / (pts(1) - pts(0)), 1))
                                    Else
                                        col = Lerp(rule.ScaleColors(1), rule.ScaleColors(2), If(pts(2) > pts(1), (num - pts(1)) / (pts(2) - pts(1)), 1))
                                    End If
                                ElseIf pts.Count >= 2 Then
                                    col = Lerp(rule.ScaleColors(0), rule.ScaleColors(1), If(pts(1) > pts(0), (num - pts(0)) / (pts(1) - pts(0)), 1))
                                Else
                                    Continue For
                                End If
                                If res Is Nothing Then res = New PvCfResult()
                                If tr IsNot Nothing Then tr.Hit = True
                                If res.Fill.IsEmpty Then res.Fill = col
                            End If
                        End If
                    Case "dataBar"
                        If isNum AndAlso Not rule.BarColor.IsEmpty Then
                            Collect(rule, values)
                            If rule.Nums.Count > 0 Then
                                Dim lo As Double = rule.Nums(0)
                                Dim hi As Double = rule.Nums(rule.Nums.Count - 1)
                                If rule.ScaleVo.Count >= 2 Then
                                    lo = VoValue(rule.ScaleVo(0), rule.Nums)
                                    hi = VoValue(rule.ScaleVo(1), rule.Nums)
                                End If
                                Dim frac As Double = If(hi > lo, (num - lo) / (hi - lo), 1)
                                If res Is Nothing Then res = New PvCfResult()
                                If tr IsNot Nothing Then tr.Hit = True
                                If res.BarColor.IsEmpty Then
                                    res.BarColor = rule.BarColor
                                    res.BarFrac = CSng(Math.Max(0.03, Math.Min(1, frac)))
                                End If
                            End If
                        End If
                    Case "iconSet", "timePeriod"
                        If tr IsNot Nothing Then tr.Unknown = True
                End Select
                If hit Then
                    If res Is Nothing Then res = New PvCfResult()
                    If tr IsNot Nothing Then tr.Hit = True
                    If res.Fill.IsEmpty AndAlso Not rule.Fill.IsEmpty Then res.Fill = rule.Fill
                    If res.FontCol.IsEmpty AndAlso Not rule.FontCol.IsEmpty Then res.FontCol = rule.FontCol
                    If rule.StopIfTrue Then stopped = True
                End If
            Next
            Return res
        End Function
    End Class

End Namespace
