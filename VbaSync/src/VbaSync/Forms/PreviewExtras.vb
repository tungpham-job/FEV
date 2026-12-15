Imports System.Drawing
Imports System.Globalization
Imports System.Text.RegularExpressions

Namespace Forms

    ''' <summary>Một quy tắc kiểm tra dữ liệu (data validation) của sheet.</summary>
    Friend Class PvDv
        Public Blocks As New List(Of Integer())
        Public Type As String = ""
        Public Op As String = "between"
        Public F1 As String = ""
        Public F2 As String = ""
        Public AllowBlank As Boolean
        Public ErrorTitle As String = ""
        Public ErrorMsg As String = ""
        Public PromptTitle As String = ""
        Public Prompt As String = ""
    End Class

    Friend Class PvNote
        Public Col, Row As Integer
        Public Author As String = ""
        Public Text As String = ""
    End Class

    Friend Class PvLinkInfo
        Public Blocks As New List(Of Integer())
        Public Target As String = ""
        Public Tip As String = ""
    End Class

    ''' <summary>Kiểm tra dữ liệu, ghi chú và liên kết của một sheet, đọc từ các dòng mục Đối tượng; dùng để vẽ trên lưới ô.</summary>
    Friend Class PvExtras
        Public ReadOnly Dvs As New List(Of PvDv)
        Public ReadOnly Notes As New Dictionary(Of Long, PvNote)
        Public ReadOnly Links As New List(Of PvLinkInfo)

        Private Shared ReadOnly NoteRx As New Regex("^Ghi chú(?: chuỗi)? ([A-Z]{1,3})(\d+) \((.*?)\) : ""(.*?)""( · .*)?$", RegexOptions.Compiled)
        Private Shared ReadOnly LinkRx As New Regex("^Liên kết : hyperlink\((.*?)\)(?: → (.*))?$", RegexOptions.Compiled)
        Private Shared ReadOnly BlockRx As New Regex("^\$?([A-Z]{1,3})\$?(\d+)(?::\$?([A-Z]{1,3})\$?(\d+))?$", RegexOptions.Compiled)

        Public ReadOnly Property HasDv As Boolean
            Get
                Return Dvs.Count > 0
            End Get
        End Property

        Public ReadOnly Property HasAny As Boolean
            Get
                Return Dvs.Count > 0 OrElse Notes.Count > 0 OrElse Links.Count > 0
            End Get
        End Property

        Private Shared Function ParseBlocks(sqref As String) As List(Of Integer())
            Dim res As New List(Of Integer())
            For Each part As String In sqref.Split(" "c)
                Dim m As Match = BlockRx.Match(part)
                If Not m.Success Then Continue For
                Dim c1 As Integer = PvSheetFmt.ColNum(m.Groups(1).Value)
                Dim r1 As Integer = CInt(m.Groups(2).Value)
                res.Add(New Integer() {c1, r1, If(m.Groups(3).Success, PvSheetFmt.ColNum(m.Groups(3).Value), c1), If(m.Groups(4).Success, CInt(m.Groups(4).Value), r1)})
            Next
            Return res
        End Function

        Private Shared Function InBlocks(blocks As List(Of Integer()), c As Integer, r As Integer) As Boolean
            For Each b As Integer() In blocks
                If c >= b(0) AndAlso c <= b(2) AndAlso r >= b(1) AndAlso r <= b(3) Then Return True
            Next
            Return False
        End Function

        Public Shared Function Parse(lines As String()) As PvExtras
            Dim x As New PvExtras()
            If lines Is Nothing Then Return x
            For Each ln As String In lines
                If String.IsNullOrEmpty(ln) Then Continue For
                If ln.StartsWith("Kiểm tra dữ liệu : ", StringComparison.Ordinal) Then
                    Dim root As PvNode = PvNode.Parse(ln.Substring("Kiểm tra dữ liệu : ".Length))
                    If root Is Nothing Then Continue For
                    Dim dv As New PvDv With {.Type = root.Attr("type"), .AllowBlank = (root.Attr("allowBlank") = "1"),
                        .ErrorTitle = root.Attr("errorTitle"), .ErrorMsg = root.Attr("error"), .PromptTitle = root.Attr("promptTitle"), .Prompt = root.Attr("prompt")}
                    If root.Attr("operator").Length > 0 Then dv.Op = root.Attr("operator")
                    dv.Blocks = ParseBlocks(root.Attr("sqref"))
                    Dim f1 As PvNode = root.Kid("formula1")
                    Dim f2 As PvNode = root.Kid("formula2")
                    If f1 IsNot Nothing Then dv.F1 = f1.Text
                    If f2 IsNot Nothing Then dv.F2 = f2.Text
                    If dv.Blocks.Count > 0 Then x.Dvs.Add(dv)
                    Continue For
                End If
                Dim m As Match = NoteRx.Match(ln)
                If m.Success Then
                    Dim n As New PvNote With {.Col = PvSheetFmt.ColNum(m.Groups(1).Value), .Row = CInt(m.Groups(2).Value), .Author = m.Groups(3).Value, .Text = m.Groups(4).Value}
                    x.Notes(CLng(n.Row) * 100000L + n.Col) = n
                    Continue For
                End If
                m = LinkRx.Match(ln)
                If m.Success Then
                    Dim lk As New PvLinkInfo With {.Target = m.Groups(2).Value}
                    Dim rm As Match = Regex.Match(m.Groups(1).Value, "ref=([A-Z0-9:$]+)")
                    Dim tm As Match = Regex.Match(m.Groups(1).Value, "tooltip=([^,]*)")
                    If tm.Success Then lk.Tip = tm.Groups(1).Value
                    If rm.Success Then lk.Blocks = ParseBlocks(rm.Groups(1).Value)
                    If lk.Blocks.Count > 0 Then x.Links.Add(lk)
                End If
            Next
            Return x
        End Function

        Public Function NoteAt(c As Integer, r As Integer) As PvNote
            Dim n As PvNote = Nothing
            Notes.TryGetValue(CLng(r) * 100000L + c, n)
            Return n
        End Function

        Public Function LinkAt(c As Integer, r As Integer) As PvLinkInfo
            For Each lk As PvLinkInfo In Links
                If InBlocks(lk.Blocks, c, r) Then Return lk
            Next
            Return Nothing
        End Function

        Public Function DvAt(c As Integer, r As Integer) As PvDv
            For i As Integer = Dvs.Count - 1 To 0 Step -1
                If InBlocks(Dvs(i).Blocks, c, r) Then Return Dvs(i)
            Next
            Return Nothing
        End Function

        Private Shared Function Unq(v As String) As String
            If v.Length >= 2 AndAlso v(0) = """"c AndAlso v(v.Length - 1) = """"c Then Return v.Substring(1, v.Length - 2)
            Return v
        End Function

        ''' <summary>Các mục của danh sách thả xuống: danh sách gõ trực tiếp, hoặc vùng ô cùng sheet (đọc từ giá trị đã lưu); Nothing nếu không xác định được.</summary>
        Public Shared Function ListItems(dv As PvDv, values As Dictionary(Of Long, PvCell)) As List(Of String)
            If dv.Type <> "list" OrElse dv.F1.Length = 0 Then Return Nothing
            If dv.F1(0) = """"c Then Return Unq(dv.F1).Split(","c).Select(Function(s) s.Trim()).ToList()
            If values Is Nothing Then Return Nothing
            Dim m As Match = BlockRx.Match(dv.F1)
            If Not m.Success Then Return Nothing
            Dim c1 As Integer = PvSheetFmt.ColNum(m.Groups(1).Value)
            Dim r1 As Integer = CInt(m.Groups(2).Value)
            Dim c2 As Integer = If(m.Groups(3).Success, PvSheetFmt.ColNum(m.Groups(3).Value), c1)
            Dim r2 As Integer = If(m.Groups(4).Success, CInt(m.Groups(4).Value), r1)
            Dim res As New List(Of String)
            For rr As Integer = r1 To Math.Min(r2, r1 + 200)
                For cc As Integer = c1 To Math.Min(c2, c1 + 50)
                    Dim cv As PvCell = Nothing
                    If values.TryGetValue(CLng(rr) * 100000L + cc, cv) Then res.Add(Unq(cv.Value))
                Next
            Next
            Return res
        End Function

        Private Shared Function Num(s As String, ByRef d As Double) As Boolean
            Return Double.TryParse(Unq(s).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, d)
        End Function

        ''' <summary>True nếu ô có giá trị không thỏa quy tắc kiểm tra dữ liệu; chỉ xét danh sách, số nguyên/thập phân, độ dài chữ (loại khác không đoán).</summary>
        Public Function IsInvalid(c As Integer, r As Integer, values As Dictionary(Of Long, PvCell)) As Boolean
            Dim dv As PvDv = DvAt(c, r)
            If dv Is Nothing OrElse values Is Nothing Then Return False
            Dim cv As PvCell = Nothing
            If Not values.TryGetValue(CLng(r) * 100000L + c, cv) Then Return False
            Dim raw As String = cv.Value
            If Unq(raw).Length = 0 Then Return False
            Select Case dv.Type
                Case "list"
                    Dim items As List(Of String) = ListItems(dv, values)
                    If items Is Nothing Then Return False
                    Return Not items.Any(Function(s) String.Equals(s, Unq(raw), StringComparison.OrdinalIgnoreCase))
                Case "whole", "decimal"
                    Dim v As Double
                    If raw.Length > 0 AndAlso raw(0) = """"c Then Return True
                    If Not Num(raw, v) Then Return False
                    If dv.Type = "whole" AndAlso v <> Math.Floor(v) Then Return True
                    Return Not Cmp(dv, v)
                Case "textLength"
                    Return Not Cmp(dv, Unq(raw).Length)
            End Select
            Return False
        End Function

        Private Shared Function Cmp(dv As PvDv, v As Double) As Boolean
            Dim a, b As Double
            If Not Num(dv.F1, a) Then Return True
            Dim hasB As Boolean = Num(dv.F2, b)
            Select Case dv.Op
                Case "between" : Return hasB AndAlso v >= a AndAlso v <= b
                Case "notBetween" : Return hasB AndAlso (v < a OrElse v > b)
                Case "equal" : Return v = a
                Case "notEqual" : Return v <> a
                Case "greaterThan" : Return v > a
                Case "lessThan" : Return v < a
                Case "greaterThanOrEqual" : Return v >= a
                Case "lessThanOrEqual" : Return v <= a
            End Select
            Return True
        End Function
    End Class

End Namespace
