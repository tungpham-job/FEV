Imports System.Drawing
Imports System.Globalization
Imports System.Text.RegularExpressions
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>Định dạng của một ô hoặc một dải ô (đọc từ dòng văn bản của XlsxReader, loại Định dạng và bố cục).</summary>
    Friend Class PvFmt
        Public Raw As String = ""
        Public FillColor As Color = Color.Empty
        Public Bold As Boolean
        Public Italic As Boolean
        Public Underline As Boolean
        Public Size As Single = 11
        Public FontName As String = ""
        Public FontColor As Color = Color.Empty
        Public HAlign As String = ""
        Public VAlign As String = ""
        Public NumFmt As String = ""
        ''' <summary>Bốn cạnh: 0 trái, 1 phải, 2 trên, 3 dưới; Style rỗng là không có viền.</summary>
        Public BStyle(3) As String
        Public BColor(3) As Color
    End Class

    Friend Class PvRange
        Public C1, R1, C2, R2 As Integer
        Public Fmt As PvFmt
    End Class

    ''' <summary>Một dải cột, dải hàng hoặc ô gộp: C1..C2 (hoặc R1..R2) kèm giá trị.</summary>
    Friend Class PvSpan
        Public A, B As Integer
        Public Value As Double
    End Class

    ''' <summary>Dữ liệu định dạng của một sheet ở một bên: định dạng ô, độ rộng cột, chiều cao hàng, ô gộp.</summary>
    Friend Class PvSheetFmt
        Public ReadOnly Ranges As New List(Of PvRange)
        Public ReadOnly Cols As New List(Of PvSpan)
        Public ReadOnly Rows As New List(Of PvSpan)
        Public ReadOnly Merges As New List(Of Integer())
        Public DefColW As Double = 9
        Public DefRowH As Double = 13.5

        Private Shared ReadOnly CellRx As New Regex("^([A-Z]{1,3})(\d+)(?::([A-Z]{1,3})(\d+))? : (.*)$", RegexOptions.Compiled)
        Private Shared ReadOnly ColRx As New Regex("^Cột ([A-Z]{1,3})(?::([A-Z]{1,3}))? : (.*)$", RegexOptions.Compiled)
        Private Shared ReadOnly RowRx As New Regex("^Hàng (\d+)(?::(\d+))? : (.*)$", RegexOptions.Compiled)
        Private Shared ReadOnly MergeRx As New Regex("^Ô gộp ([A-Z]{1,3})(\d+):([A-Z]{1,3})(\d+)", RegexOptions.Compiled)
        Private Shared ReadOnly DefRx As New Regex("defaultColWidth=([\d.]+)", RegexOptions.Compiled)
        Private Shared ReadOnly DefRowRx As New Regex("defaultRowHeight=([\d.]+)", RegexOptions.Compiled)
        Private Shared ReadOnly WidthRx As New Regex("rộng ([\d.]+)", RegexOptions.Compiled)
        Private Shared ReadOnly HeightRx As New Regex("cao ([\d.]+)", RegexOptions.Compiled)

        Public Shared Function ColNum(s As String) As Integer
            Dim n As Integer = 0
            For Each ch As Char In s
                n = n * 26 + (Asc(ch) - 64)
            Next
            Return n
        End Function

        Public Shared Function ColName(n As Integer) As String
            Dim s As String = ""
            While n > 0
                Dim m As Integer = (n - 1) Mod 26
                s = Chr(65 + m) & s
                n = (n - 1) \ 26
            End While
            Return s
        End Function

        Private Shared Function Num(s As String) As Double
            Dim v As Double
            Double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, v)
            Return v
        End Function

        Public Shared Function Parse(lines As String()) As PvSheetFmt
            Dim f As New PvSheetFmt()
            For Each ln As String In lines
                If String.IsNullOrEmpty(ln) Then Continue For
                Dim m As Match = ColRx.Match(ln)
                If m.Success Then
                    Dim w As Match = WidthRx.Match(m.Groups(3).Value)
                    If w.Success Then
                        Dim a As Integer = ColNum(m.Groups(1).Value)
                        f.Cols.Add(New PvSpan With {.A = a, .B = If(m.Groups(2).Success, ColNum(m.Groups(2).Value), a), .Value = Num(w.Groups(1).Value)})
                    End If
                    Continue For
                End If
                m = RowRx.Match(ln)
                If m.Success Then
                    Dim h As Match = HeightRx.Match(m.Groups(3).Value)
                    If h.Success Then
                        Dim a As Integer = CInt(m.Groups(1).Value)
                        f.Rows.Add(New PvSpan With {.A = a, .B = If(m.Groups(2).Success, CInt(m.Groups(2).Value), a), .Value = Num(h.Groups(1).Value)})
                    End If
                    Continue For
                End If
                m = MergeRx.Match(ln)
                If m.Success Then
                    f.Merges.Add(New Integer() {ColNum(m.Groups(1).Value), CInt(m.Groups(2).Value), ColNum(m.Groups(3).Value), CInt(m.Groups(4).Value)})
                    Continue For
                End If
                If ln.StartsWith("Mặc định hàng/cột", StringComparison.Ordinal) Then
                    Dim d As Match = DefRx.Match(ln)
                    If d.Success Then f.DefColW = Num(d.Groups(1).Value)
                    Dim dr As Match = DefRowRx.Match(ln)
                    If dr.Success Then f.DefRowH = Num(dr.Groups(1).Value)
                    Continue For
                End If
                m = CellRx.Match(ln)
                If m.Success Then
                    Dim c1 As Integer = ColNum(m.Groups(1).Value)
                    Dim r1 As Integer = CInt(m.Groups(2).Value)
                    Dim c2 As Integer = If(m.Groups(3).Success, ColNum(m.Groups(3).Value), c1)
                    Dim r2 As Integer = If(m.Groups(4).Success, CInt(m.Groups(4).Value), r1)
                    f.Ranges.Add(New PvRange With {.C1 = c1, .R1 = r1, .C2 = c2, .R2 = r2, .Fmt = ParseFmt(m.Groups(5).Value)})
                End If
            Next
            Return f
        End Function

        Public Function ColWidth(c As Integer) As Double
            For i As Integer = Cols.Count - 1 To 0 Step -1
                If c >= Cols(i).A AndAlso c <= Cols(i).B Then Return Cols(i).Value
            Next
            Return DefColW
        End Function

        Public Function RowHeight(r As Integer) As Double
            For i As Integer = Rows.Count - 1 To 0 Step -1
                If r >= Rows(i).A AndAlso r <= Rows(i).B Then Return Rows(i).Value
            Next
            Return DefRowH
        End Function

        Public Function FmtAt(c As Integer, r As Integer) As PvFmt
            For i As Integer = Ranges.Count - 1 To 0 Step -1
                Dim g As PvRange = Ranges(i)
                If c >= g.C1 AndAlso c <= g.C2 AndAlso r >= g.R1 AndAlso r <= g.R2 Then Return g.Fmt
            Next
            Return Nothing
        End Function

        Public Function MergeAt(c As Integer, r As Integer) As Integer()
            For Each m As Integer() In Merges
                If c >= m(0) AndAlso c <= m(2) AndAlso r >= m(1) AndAlso r <= m(3) Then Return m
            Next
            Return Nothing
        End Function

        ' ---------- đọc chuỗi định dạng ----------
        Private Shared ReadOnly SideRx As New Regex("(left|right|top|bottom)(?:\(style=(\w+)\)(?:\{color\(([^)]*)\)\})?)?", RegexOptions.Compiled)

        Private Shared Function ParseFmt(text As String) As PvFmt
            Dim f As New PvFmt With {.Raw = text}
            For Each piece As String In text.Split(New String() {" · "}, StringSplitOptions.None)
                If piece.StartsWith("font{", StringComparison.Ordinal) Then
                    Dim inner As String = piece.Substring(5, Math.Max(0, piece.Length - 6))
                    For Each tok As String In inner.Split(New String() {"; "}, StringSplitOptions.None)
                        If tok = "b" Then
                            f.Bold = True
                        ElseIf tok = "i" Then
                            f.Italic = True
                        ElseIf tok = "u" OrElse tok.StartsWith("u=", StringComparison.Ordinal) Then
                            f.Underline = True
                        ElseIf tok.StartsWith("sz=", StringComparison.Ordinal) Then
                            f.Size = CSng(Num(tok.Substring(3)))
                        ElseIf tok.StartsWith("name=", StringComparison.Ordinal) Then
                            f.FontName = tok.Substring(5)
                        ElseIf tok.StartsWith("color(", StringComparison.Ordinal) Then
                            f.FontColor = PvColors.Parse(tok.Substring(6, Math.Max(0, tok.Length - 7)))
                        End If
                    Next
                ElseIf piece.StartsWith("nền{", StringComparison.Ordinal) Then
                    If piece.Contains("patternType=solid") Then
                        Dim fg As Match = Regex.Match(piece, "fgColor\(([^)]*)\)")
                        If fg.Success Then f.FillColor = PvColors.Parse(fg.Groups(1).Value)
                    End If
                ElseIf piece.StartsWith("viền{", StringComparison.Ordinal) Then
                    For Each sm As Match In SideRx.Matches(piece)
                        Dim idx As Integer = Array.IndexOf(New String() {"left", "right", "top", "bottom"}, sm.Groups(1).Value)
                        If idx >= 0 AndAlso sm.Groups(2).Success Then
                            f.BStyle(idx) = sm.Groups(2).Value
                            f.BColor(idx) = If(sm.Groups(3).Success, PvColors.Parse(sm.Groups(3).Value), Color.Black)
                        End If
                    Next
                ElseIf piece.StartsWith("căn(", StringComparison.Ordinal) Then
                    Dim h As Match = Regex.Match(piece, "horizontal=(\w+)")
                    If h.Success Then f.HAlign = h.Groups(1).Value
                    Dim v As Match = Regex.Match(piece, "vertical=(\w+)")
                    If v.Success Then f.VAlign = v.Groups(1).Value
                ElseIf piece.StartsWith("số ", StringComparison.Ordinal) Then
                    f.NumFmt = piece.Substring(3)
                End If
            Next
            Return f
        End Function
    End Class

    ''' <summary>Đổi mô tả màu của Excel (rgb, theme + tint, indexed) sang Color. Màu theme dùng bảng Office mặc định nên chỉ xấp xỉ.</summary>
    Friend Module PvColors
        ' thứ tự theme trong SpreadsheetML: lt1, dk1, lt2, dk2, accent1..6, hlink, folHlink
        Private ReadOnly Theme As String() = {"FFFFFF", "000000", "E7E6E6", "44546A", "4472C4", "ED7D31", "A5A5A5", "FFC000", "5B9BD5", "70AD47", "0563C1", "954F72"}

        Public Function Parse(spec As String) As Color
            Dim m As Match = Regex.Match(spec, "rgb=([0-9A-Fa-f]{8})")
            If m.Success Then Return Color.FromArgb(255, ColorTranslator.FromHtml("#" & m.Groups(1).Value.Substring(2)))
            m = Regex.Match(spec, "theme=(\d+)")
            If m.Success Then
                Dim i As Integer = CInt(m.Groups(1).Value)
                Dim c As Color = ColorTranslator.FromHtml("#" & Theme(Math.Min(i, Theme.Length - 1)))
                Dim t As Match = Regex.Match(spec, "tint=(-?[\d.]+(?:E-?\d+)?)", RegexOptions.IgnoreCase)
                If t.Success Then
                    Dim tint As Double
                    Double.TryParse(t.Groups(1).Value, NumberStyles.Float, CultureInfo.InvariantCulture, tint)
                    c = ApplyTint(c, tint)
                End If
                Return c
            End If
            m = Regex.Match(spec, "indexed=(\d+)")
            If m.Success Then
                Select Case CInt(m.Groups(1).Value)
                    Case 8, 64 : Return Color.Black
                    Case 9 : Return Color.White
                    Case 10 : Return Color.Red
                    Case 11 : Return Color.Lime
                    Case 12 : Return Color.Blue
                    Case 13 : Return Color.Yellow
                    Case 14 : Return Color.Magenta
                    Case 15 : Return Color.Cyan
                End Select
                Return Color.Gray
            End If
            Return Color.Black
        End Function

        Private Function ApplyTint(c As Color, t As Double) As Color
            If t >= 0 Then
                Return Color.FromArgb(CInt(c.R + (255 - c.R) * t), CInt(c.G + (255 - c.G) * t), CInt(c.B + (255 - c.B) * t))
            End If
            Return Color.FromArgb(CInt(c.R * (1 + t)), CInt(c.G * (1 + t)), CInt(c.B * (1 + t)))
        End Function
    End Module

    ''' <summary>Vẽ vùng ô quanh ô đang xem theo định dạng thật (nền, viền, chữ đậm/nghiêng, cỡ chữ, màu chữ, căn lề, ô gộp, độ rộng cột, chiều cao hàng). Chữ trong ô là địa chỉ ô.</summary>
    Friend Class PvFmtGrid
        Inherits Control

        Public IsOld As Boolean
        Public Own As PvSheetFmt
        Public Other As PvSheetFmt
        Public C0 As Integer = 1
        Public R0 As Integer = 1
        Public Cols As Integer = 5
        Public Rows As Integer = 8
        ''' <summary>Dải ô của dòng đang xem (được viền cam).</summary>
        Public FocusC1, FocusR1, FocusC2, FocusR2 As Integer
        ''' <summary>Giá trị ô của bên này (từ mục Giá trị cùng sheet); Nothing thì chữ trong ô là địa chỉ ô.</summary>
        Public Values As Dictionary(Of Long, PvCell)
        Public ShowAddress As Boolean

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            BackColor = Palette.Surface
        End Sub

        ''' <summary>Chữ hiển thị của ô: giá trị thật (bỏ nháy kép của chuỗi) hoặc địa chỉ ô.</summary>
        Private Function CellLabel(col As Integer, row As Integer, ByRef isNumber As Boolean) As String
            isNumber = False
            If Values Is Nothing OrElse ShowAddress Then Return PvSheetFmt.ColName(col) & row
            Dim cv As PvCell = Nothing
            If Not Values.TryGetValue(CLng(row) * 100000L + col, cv) Then Return ""
            Dim v As String = cv.Value
            If v.Length >= 2 AndAlso v.StartsWith("""", StringComparison.Ordinal) AndAlso v.EndsWith("""", StringComparison.Ordinal) Then
                Return v.Substring(1, v.Length - 2)
            End If
            Dim d As Double
            isNumber = Double.TryParse(v, Globalization.NumberStyles.Float, Globalization.CultureInfo.InvariantCulture, d)
            Return v
        End Function

        Private Shared Function ColPx(f As PvSheetFmt, c As Integer) As Integer
            Return CInt(f.ColWidth(c) * 7 + 5)
        End Function

        Private Shared Function RowPx(f As PvSheetFmt, r As Integer) As Integer
            Return Math.Max(12, CInt(f.RowHeight(r) * 4 / 3))
        End Function

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.Clear(Palette.Surface)
            If Own Is Nothing Then Return
            ' Cột và hàng lấy theo kích thước cũ/mới của chính bên này; co lại cho vừa khung
            Dim hdrW As Integer = 34
            Dim hdrH As Integer = 20
            Dim xs(Cols) As Integer
            Dim ys(Rows) As Integer
            For i As Integer = 0 To Cols - 1
                xs(i + 1) = xs(i) + ColPx(Own, C0 + i)
            Next
            For i As Integer = 0 To Rows - 1
                ys(i + 1) = ys(i) + RowPx(Own, R0 + i)
            Next
            Dim sx As Single = Math.Min(1.6F, (Width - hdrW - 6) / CSng(Math.Max(1, xs(Cols))))
            Dim sy As Single = Math.Min(1.6F, (Height - hdrH - 6) / CSng(Math.Max(1, ys(Rows))))
            Dim s As Single = Math.Min(sx, sy)
            Using grid As New Pen(Palette.Line)
                Using hf As New Font(Loc.FontName, 8.5F)
                    For i As Integer = 0 To Cols - 1
                        Dim r As New Rectangle(hdrW + CInt(xs(i) * s), 0, CInt((xs(i + 1) - xs(i)) * s), hdrH)
                        Using b As New SolidBrush(Palette.Bg)
                            g.FillRectangle(b, r)
                        End Using
                        g.DrawRectangle(grid, r)
                        TextRenderer.DrawText(g, PvSheetFmt.ColName(C0 + i), hf, r, Palette.Muted, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
                    Next
                    For i As Integer = 0 To Rows - 1
                        Dim r As New Rectangle(0, hdrH + CInt(ys(i) * s), hdrW, CInt((ys(i + 1) - ys(i)) * s))
                        Using b As New SolidBrush(Palette.Bg)
                            g.FillRectangle(b, r)
                        End Using
                        g.DrawRectangle(grid, r)
                        TextRenderer.DrawText(g, (R0 + i).ToString(), hf, r, Palette.Muted, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
                    Next
                End Using

                For ri As Integer = 0 To Rows - 1
                    For ci As Integer = 0 To Cols - 1
                        Dim c As Integer = C0 + ci
                        Dim r As Integer = R0 + ri
                        Dim mg As Integer() = Own.MergeAt(c, r)
                        Dim x1 As Integer = ci
                        Dim y1 As Integer = ri
                        Dim x2 As Integer = ci
                        Dim y2 As Integer = ri
                        If mg IsNot Nothing Then
                            ' vùng gộp chỉ vẽ một lần, tại ô đầu tiên nằm trong khung nhìn
                            Dim vx As Integer = Math.Max(C0, mg(0))
                            Dim vy As Integer = Math.Max(R0, mg(1))
                            If c <> vx OrElse r <> vy Then Continue For
                            x1 = vx - C0
                            y1 = vy - R0
                            x2 = Math.Min(Cols - 1, mg(2) - C0)
                            y2 = Math.Min(Rows - 1, mg(3) - R0)
                        End If
                        Dim rc As New Rectangle(hdrW + CInt(xs(x1) * s), hdrH + CInt(ys(y1) * s), CInt((xs(x2 + 1) - xs(x1)) * s), CInt((ys(y2 + 1) - ys(y1)) * s))
                        Dim fmt As PvFmt = Own.FmtAt(If(mg IsNot Nothing, mg(0), c), If(mg IsNot Nothing, mg(1), r))
                        Dim ofmt As PvFmt = Other.FmtAt(If(mg IsNot Nothing, mg(0), c), If(mg IsNot Nothing, mg(1), r))
                        If fmt IsNot Nothing AndAlso Not fmt.FillColor.IsEmpty Then
                            Using b As New SolidBrush(fmt.FillColor)
                                g.FillRectangle(b, rc)
                            End Using
                        End If
                        g.DrawRectangle(grid, rc)
                        ' chữ mẫu = địa chỉ ô, theo font/màu/căn lề đã đọc
                        Dim isNum As Boolean
                        Dim label As String = CellLabel(If(mg IsNot Nothing, mg(0), c), If(mg IsNot Nothing, mg(1), r), isNum)
                        Dim fs As FontStyle = FontStyle.Regular
                        Dim fcol As Color = Palette.Ink
                        Dim sz As Single = 11
                        Dim flags As TextFormatFlags = If(isNum, TextFormatFlags.Right, TextFormatFlags.Left) Or TextFormatFlags.Bottom Or TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis Or TextFormatFlags.SingleLine
                        If fmt IsNot Nothing Then
                            If fmt.Bold Then fs = fs Or FontStyle.Bold
                            If fmt.Italic Then fs = fs Or FontStyle.Italic
                            If fmt.Underline Then fs = fs Or FontStyle.Underline
                            If Not fmt.FontColor.IsEmpty Then fcol = fmt.FontColor
                            sz = fmt.Size
                            If fmt.FillColor.IsEmpty = False AndAlso fmt.FontColor.IsEmpty Then fcol = Color.Black
                            flags = TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis Or TextFormatFlags.SingleLine
                            Select Case fmt.HAlign
                                Case "center", "centerContinuous" : flags = flags Or TextFormatFlags.HorizontalCenter
                                Case "right" : flags = flags Or TextFormatFlags.Right
                                Case Else : flags = flags Or If(isNum, TextFormatFlags.Right, TextFormatFlags.Left)
                            End Select
                            Select Case fmt.VAlign
                                Case "center" : flags = flags Or TextFormatFlags.VerticalCenter
                                Case "top" : flags = flags Or TextFormatFlags.Top
                                Case Else : flags = flags Or TextFormatFlags.Bottom
                            End Select
                        End If
                        Dim fam As String = If(fmt IsNot Nothing AndAlso fmt.FontName.Length > 0, fmt.FontName, AppSettings.Current.FontName)
                        Try
                            Using f As New Font(fam, Math.Max(6.0F, sz * 0.75F * Math.Min(1.4F, s)), fs, GraphicsUnit.Point)
                                TextRenderer.DrawText(g, label, f, New Rectangle(rc.X + 2, rc.Y + 1, Math.Max(1, rc.Width - 4), Math.Max(1, rc.Height - 2)), fcol, flags)
                            End Using
                        Catch
                        End Try
                        ' viền
                        If fmt IsNot Nothing Then DrawBorders(g, rc, fmt)
                        ' ô khác định dạng so với bên kia: góc đánh dấu xanh
                        Dim changed As Boolean = (fmt Is Nothing) <> (ofmt Is Nothing) OrElse (fmt IsNot Nothing AndAlso ofmt IsNot Nothing AndAlso fmt.Raw <> ofmt.Raw)
                        If changed Then
                            Using b As New SolidBrush(PvCellGrid.StateColor(1))
                                g.FillPolygon(b, New Point() {New Point(rc.Right - 9, rc.Top + 1), New Point(rc.Right - 1, rc.Top + 1), New Point(rc.Right - 1, rc.Top + 9)})
                            End Using
                        End If
                    Next
                Next
                ' dải ô của dòng đang xem
                If FocusC1 > 0 Then
                    Dim a As Integer = Math.Max(0, FocusC1 - C0)
                    Dim b2 As Integer = Math.Min(Cols - 1, FocusC2 - C0)
                    Dim a2 As Integer = Math.Max(0, FocusR1 - R0)
                    Dim b3 As Integer = Math.Min(Rows - 1, FocusR2 - R0)
                    If b2 >= a AndAlso b3 >= a2 Then
                        Using p As New Pen(ColorTranslator.FromHtml("#F59E0B"), 3)
                            g.DrawRectangle(p, hdrW + CInt(xs(a) * s), hdrH + CInt(ys(a2) * s), CInt((xs(b2 + 1) - xs(a)) * s), CInt((ys(b3 + 1) - ys(a2)) * s))
                        End Using
                    End If
                End If
            End Using
        End Sub

        Private Shared Sub DrawBorders(g As Graphics, rc As Rectangle, f As PvFmt)
            For i As Integer = 0 To 3
                Dim st As String = f.BStyle(i)
                If String.IsNullOrEmpty(st) Then Continue For
                Dim w As Single = 1
                Dim dash As Drawing2D.DashStyle = Drawing2D.DashStyle.Solid
                Select Case st
                    Case "medium" : w = 2
                    Case "thick" : w = 3
                    Case "double" : w = 3
                    Case "dashed", "mediumDashed" : dash = Drawing2D.DashStyle.Dash
                    Case "dotted", "hair" : dash = Drawing2D.DashStyle.Dot
                End Select
                Using p As New Pen(f.BColor(i), w)
                    p.DashStyle = dash
                    Select Case i
                        Case 0 : g.DrawLine(p, rc.Left, rc.Top, rc.Left, rc.Bottom)
                        Case 1 : g.DrawLine(p, rc.Right, rc.Top, rc.Right, rc.Bottom)
                        Case 2 : g.DrawLine(p, rc.Left, rc.Top, rc.Right, rc.Top)
                        Case 3 : g.DrawLine(p, rc.Left, rc.Bottom, rc.Right, rc.Bottom)
                    End Select
                End Using
            Next
        End Sub
    End Class

    ''' <summary>Hình/đối tượng có vị trí theo neo ô (twoCellAnchor hoặc Anchor của VML), đổi sang px với cột 64 px, hàng 20 px (chưa theo độ rộng cột thật).</summary>
    Friend Class PvShape
        Public Name As String = ""
        Public Kind As String = ""
        Public Text As String = ""
        Public Rect As RectangleF
        Public Line As String = ""

        Public Const ColPx As Single = 64
        Public Const RowPx As Single = 20
        Private Const EmuPerPx As Double = 9525.0

        Private Shared ReadOnly DrawRx As New Regex("^Hình ""(.*?)"" \[(\w+)\]", RegexOptions.Compiled)
        Private Shared ReadOnly TwoRx As New Regex("([A-Z]{1,3})(\d+)\+(-?\d+),(-?\d+) → ([A-Z]{1,3})(\d+)\+(-?\d+),(-?\d+)", RegexOptions.Compiled)
        Private Shared ReadOnly VmlRx As New Regex("^Hình VML \[(\w+)\] Anchor=(-?\d+), (-?\d+), (-?\d+), (-?\d+), (-?\d+), (-?\d+), (-?\d+), (-?\d+)", RegexOptions.Compiled)
        Private Shared ReadOnly TextRx As New Regex("chữ ""(.*?)""", RegexOptions.Compiled)

        Public Shared Function TryParse(line As String, ByRef shape As PvShape) As Boolean
            shape = Nothing
            If String.IsNullOrEmpty(line) Then Return False
            Dim vm As Match = VmlRx.Match(line)
            If vm.Success Then
                Dim g As Integer() = Enumerable.Range(2, 8).Select(Function(i) CInt(vm.Groups(i).Value)).ToArray()
                ' Anchor VML: cột trái, lệch trái (px), hàng trên, lệch trên (px), cột phải, lệch phải, hàng dưới, lệch dưới (cột/hàng tính từ 0)
                Dim x1 As Single = g(0) * ColPx + g(1)
                Dim y1 As Single = g(2) * RowPx + g(3)
                Dim x2 As Single = g(4) * ColPx + g(5)
                Dim y2 As Single = g(6) * RowPx + g(7)
                shape = New PvShape With {.Kind = "VML " & vm.Groups(1).Value, .Name = "VML " & vm.Groups(1).Value, .Line = line,
                                          .Rect = New RectangleF(x1, y1, Math.Max(4, x2 - x1), Math.Max(4, y2 - y1))}
                Dim tv As Match = TextRx.Match(line)
                If tv.Success Then shape.Text = tv.Groups(1).Value
                Return True
            End If
            Dim dm As Match = DrawRx.Match(line)
            Dim tm As Match = TwoRx.Match(line)
            If dm.Success AndAlso tm.Success Then
                Dim x1 As Single = (PvSheetFmt.ColNum(tm.Groups(1).Value) - 1) * ColPx + CSng(CDbl(tm.Groups(3).Value) / EmuPerPx)
                Dim y1 As Single = (CInt(tm.Groups(2).Value) - 1) * RowPx + CSng(CDbl(tm.Groups(4).Value) / EmuPerPx)
                Dim x2 As Single = (PvSheetFmt.ColNum(tm.Groups(5).Value) - 1) * ColPx + CSng(CDbl(tm.Groups(7).Value) / EmuPerPx)
                Dim y2 As Single = (CInt(tm.Groups(6).Value) - 1) * RowPx + CSng(CDbl(tm.Groups(8).Value) / EmuPerPx)
                shape = New PvShape With {.Name = dm.Groups(1).Value, .Kind = dm.Groups(2).Value, .Line = line,
                                          .Rect = New RectangleF(Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(4, Math.Abs(x2 - x1)), Math.Max(4, Math.Abs(y2 - y1)))}
                Dim tt As Match = TextRx.Match(line)
                If tt.Success Then shape.Text = tt.Groups(1).Value
                Return True
            End If
            Return False
        End Function
    End Class

    ''' <summary>Khung lưới sheet vẽ các hình theo neo: hình đang xem nét đậm, hình khác cùng bên nét xám. Chế độ chồng lớp vẽ cả hai bên (Cũ đỏ đứt, Mới xanh).</summary>
    Friend Class PvShapeCanvas
        Inherits Control

        Public IsOld As Boolean
        Public Overlay As Boolean
        Public Focus As PvShape
        Public PeerFocus As PvShape
        Public Others As List(Of PvShape)
        ''' <summary>Các hình khác trong cùng khối khác biệt (vẽ như Focus / PeerFocus).</summary>
        Public Extra As List(Of PvShape)
        Public PeerExtra As List(Of PvShape)
        ''' <summary>Vùng cần hiển thị (px sheet), do form tính từ cả hai bên để hai khung cùng khung nhìn.</summary>
        Public View As RectangleF

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            BackColor = Palette.Surface
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.Clear(Palette.Surface)
            If View.Width <= 0 OrElse View.Height <= 0 Then Return
            Dim s As Single = Math.Min((Width - 44) / View.Width, (Height - 26) / View.Height)
            s = Math.Min(s, 3.0F)
            Dim ox As Integer = 40
            Dim oy As Integer = 22
            Dim cw As Single = PvShape.ColPx * s
            Dim rh As Single = PvShape.RowPx * s
            Using grid As New Pen(Palette.RowLine)
                Using hf As New Font(Loc.FontName, 8.0F)
                    Dim c0 As Integer = CInt(Math.Floor(View.X / PvShape.ColPx))
                    Dim c1 As Integer = CInt(Math.Ceiling(View.Right / PvShape.ColPx))
                    Dim r0 As Integer = CInt(Math.Floor(View.Y / PvShape.RowPx))
                    Dim r1 As Integer = CInt(Math.Ceiling(View.Bottom / PvShape.RowPx))
                    Dim stepC As Integer = If(cw < 26, 2, 1)
                    Dim stepR As Integer = If(rh < 12, Math.Max(2, CInt(Math.Ceiling(12 / rh))), 1)
                    For c As Integer = c0 To c1
                        Dim x As Integer = ox + CInt((c * PvShape.ColPx - View.X) * s)
                        If x >= ox AndAlso x <= Width Then g.DrawLine(grid, x, oy, x, Height)
                        If (c - c0) Mod stepC = 0 AndAlso c + 1 >= 1 Then TextRenderer.DrawText(g, PvSheetFmt.ColName(c + 1), hf, New Rectangle(x, 2, Math.Max(10, CInt(cw)), 18), Palette.Muted, TextFormatFlags.Left Or TextFormatFlags.NoPadding)
                    Next
                    For r As Integer = r0 To r1
                        Dim y As Integer = oy + CInt((r * PvShape.RowPx - View.Y) * s)
                        If y >= oy AndAlso y <= Height Then g.DrawLine(grid, ox, y, Width, y)
                        If (r - r0) Mod stepR = 0 Then TextRenderer.DrawText(g, (r + 1).ToString(), hf, New Rectangle(0, y, ox - 4, Math.Max(10, CInt(rh))), Palette.Muted, TextFormatFlags.Right Or TextFormatFlags.NoPadding)
                    Next
                End Using
            End Using
            Using f As New Font(Loc.FontName, 8.5F)
                If Others IsNot Nothing Then
                    For Each o As PvShape In Others
                        Dim rc As Rectangle = ToPx2(o.Rect, s, ox, oy)
                        If Not rc.IntersectsWith(New Rectangle(ox, oy, Width, Height)) Then Continue For
                        Using p As New Pen(Palette.PaneGutter, 1)
                            g.DrawRectangle(p, rc)
                        End Using
                    Next
                End If
                Dim fl As New List(Of PvShape)
                If Focus IsNot Nothing Then fl.Add(Focus)
                If Extra IsNot Nothing Then fl.AddRange(Extra)
                Dim pl As New List(Of PvShape)
                If PeerFocus IsNot Nothing Then pl.Add(PeerFocus)
                If PeerExtra IsNot Nothing Then pl.AddRange(PeerExtra)
                If Overlay Then
                    For Each sh As PvShape In pl
                        DrawShape(g, f, sh, s, ox, oy, 0, ColorTranslator.FromHtml("#D03030"), True)
                    Next
                    For Each sh As PvShape In fl
                        DrawShape(g, f, sh, s, ox, oy, 1, ColorTranslator.FromHtml("#1B6FD1"), False)
                    Next
                Else
                    For Each sh As PvShape In fl
                        DrawShape(g, f, sh, s, ox, oy, If(IsOld, 3, 2), If(IsOld, ColorTranslator.FromHtml("#D03030"), ColorTranslator.FromHtml("#1B9A55")), False)
                    Next
                End If
            End Using
        End Sub

        Private Sub DrawShape(g As Graphics, f As Font, sh As PvShape, s As Single, ox As Integer, oy As Integer, mode As Integer, col As Color, dash As Boolean)
            Dim rc As Rectangle = ToPx2(sh.Rect, s, ox, oy)
            If mode <> 0 Then
                Using b As New SolidBrush(Color.FromArgb(40, col))
                    g.FillRectangle(b, rc)
                End Using
            End If
            Using p As New Pen(col, 2)
                If dash Then p.DashStyle = Drawing2D.DashStyle.Dash
                g.DrawRectangle(p, rc)
            End Using
            If Not dash Then
                Dim t As String = If(sh.Text.Length > 0, sh.Text, sh.Name)
                TextRenderer.DrawText(g, t, f, New Rectangle(rc.X + 3, rc.Y + 2, Math.Max(1, rc.Width - 6), Math.Max(1, rc.Height - 4)), Palette.Ink, TextFormatFlags.Left Or TextFormatFlags.Top Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPadding)
            End If
        End Sub

        Private Function ToPx2(r As RectangleF, s As Single, ox As Integer, oy As Integer) As Rectangle
            Return New Rectangle(ox + CInt((r.X - View.X) * s), oy + CInt((r.Y - View.Y) * s), Math.Max(3, CInt(r.Width * s)), Math.Max(3, CInt(r.Height * s)))
        End Function
    End Class

End Namespace
