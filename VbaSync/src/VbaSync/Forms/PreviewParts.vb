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
        Public Strike As Boolean
        Public Wrap As Boolean
        Public Shrink As Boolean
        Public Rotation As Integer
        Public Indent As Integer
        Public Locked As Boolean = True
        Public HiddenFormula As Boolean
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
        Public DefColW As Double = 9.140625
        Public DefRowH As Double = 15
        ''' <summary>Sheet đang đặt bảo vệ (dòng "Bảo vệ sheet" có sheet=1).</summary>
        Public SheetProtected As Boolean
        ' <summary>Khung nhìn: số cột/hàng cố định (0 = không), zoom %, hiện đường lưới.</summary>
        Public FreezeCols As Integer
        Public FreezeRows As Integer
        Public Zoom As Integer = 100
        Public ShowGrid As Boolean = True
        ' <summary>In ấn: giấy ngang, ngắt trang tay (sau hàng/cột n), vùng in (c1,r1,c2,r2).</summary>
        Public Landscape As Boolean
        Public ReadOnly RowBreaks As New List(Of Integer)
        Public ReadOnly ColBreaks As New List(Of Integer)
        Public ReadOnly PrintAreas As New List(Of Integer())

        Private Shared ReadOnly BrkRx As New Regex("brk\(id=(\d+)", RegexOptions.Compiled)
        Private Shared ReadOnly AreaRx As New Regex("\$?([A-Z]{1,3})\$?(\d+):\$?([A-Z]{1,3})\$?(\d+)", RegexOptions.Compiled)

        ' <summary>Có thiết lập khung nhìn / in ấn đáng hiển thị.</summary>
        Public Function HasView() As Boolean
            Return ViewItems().Count > 0
        End Function

        ' <summary>Danh sách mục khung nhìn/in ấn dạng chữ (mỗi mục một nhãn) để so hai bên.</summary>
        Public Function ViewItems() As List(Of String)
            Dim l As New List(Of String)
            If FreezeCols > 0 OrElse FreezeRows > 0 Then l.Add(Loc.T("Cố định") & " " & FreezeCols & " " & Loc.T("cột") & ", " & FreezeRows & " " & Loc.T("hàng"))
            If Zoom <> 100 Then l.Add("Zoom " & Zoom & "%")
            If Not ShowGrid Then l.Add(Loc.T("Ẩn đường lưới"))
            For Each a As Integer() In PrintAreas
                l.Add(Loc.T("Vùng in") & " " & PvSheetFmt.ColName(a(0)) & a(1) & ":" & PvSheetFmt.ColName(a(2)) & a(3))
            Next
            If RowBreaks.Count > 0 Then l.Add(Loc.T("Ngắt trang hàng") & " " & String.Join(",", RowBreaks))
            If ColBreaks.Count > 0 Then l.Add(Loc.T("Ngắt trang cột") & " " & String.Join(",", ColBreaks.Select(Function(x) PvSheetFmt.ColName(x))))
            If Landscape Then l.Add(Loc.T("Giấy ngang"))
            Return l
        End Function

        ' <summary>Đặt vùng in từ chuỗi tham chiếu của tên _xlnm.Print_Area (vd Data!$A$1:$E$10,Data!$G$1:$H$4).</summary>
        Public Sub SetPrint(refs As String)
            PrintAreas.Clear()
            If String.IsNullOrEmpty(refs) Then Return
            For Each m As Match In AreaRx.Matches(refs)
                PrintAreas.Add(New Integer() {ColNum(m.Groups(1).Value), CInt(m.Groups(2).Value), ColNum(m.Groups(3).Value), CInt(m.Groups(4).Value)})
            Next
        End Sub

        Private Shared ReadOnly CellRx As New Regex("^([A-Z]{1,3})(\d+)(?::([A-Z]{1,3})(\d+))? : (.*)$", RegexOptions.Compiled)
        Private Shared ReadOnly ColRx As New Regex("^Cột ([A-Z]{1,3})(?::([A-Z]{1,3}))? : (.*)$", RegexOptions.Compiled)
        Private Shared ReadOnly RowRx As New Regex("^Hàng (\d+)(?::(\d+))? : (.*)$", RegexOptions.Compiled)
        Private Shared ReadOnly MergeRx As New Regex("^Ô gộp ([A-Z]{1,3})(\d+):([A-Z]{1,3})(\d+)", RegexOptions.Compiled)
        Private Shared ReadOnly DefRx As New Regex("defaultColWidth=([\d.]+)", RegexOptions.Compiled)
        Private Shared ReadOnly DefRowRx As New Regex("defaultRowHeight=([\d.]+)", RegexOptions.Compiled)
        Private Shared ReadOnly BaseColRx As New Regex("baseColWidth=(\d+)", RegexOptions.Compiled)
        Private Shared ReadOnly HiddenRx As New Regex("(^| · )ẩn( · |$)", RegexOptions.Compiled)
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

        ''' <summary>Đọc các dòng của mục Định dạng; theme là bảng màu theme của chính file này (ReadTheme), Nothing thì dùng bảng Office mặc định.</summary>
        Public Shared Function Parse(lines As String(), Optional theme As String() = Nothing) As PvSheetFmt
            Dim old As String() = PvColors.CurrentTheme
            PvColors.CurrentTheme = theme
            Try
                Return ParseCore(lines)
            Finally
                PvColors.CurrentTheme = old
            End Try
        End Function

        ''' <summary>Điểm ảnh của một cột theo độ rộng lưu trong file (đã gồm phần đệm); 0 là cột ẩn.</summary>
        Public Shared Function PxOfWidth(w As Double) As Single
            If w <= 0 Then Return 0
            Return CSng(Math.Floor(w * 7.0 + 0.49))
        End Function

        Public Function ColPx(c As Integer) As Single
            Return PxOfWidth(ColWidth(c))
        End Function

        Public Function RowPx(r As Integer) As Single
            Dim h As Double = RowHeight(r)
            If h <= 0 Then Return 0
            Return CSng(Math.Round(h * 4.0 / 3.0))
        End Function

        Private Shared Function ParseCore(lines As String()) As PvSheetFmt
            Dim f As New PvSheetFmt()
            For Each ln As String In lines
                If String.IsNullOrEmpty(ln) Then Continue For
                Dim m As Match = ColRx.Match(ln)
                If m.Success Then
                    Dim w As Match = WidthRx.Match(m.Groups(3).Value)
                    Dim hid As Boolean = HiddenRx.IsMatch(m.Groups(3).Value)
                    If w.Success OrElse hid Then
                        Dim a As Integer = ColNum(m.Groups(1).Value)
                        f.Cols.Add(New PvSpan With {.A = a, .B = If(m.Groups(2).Success, ColNum(m.Groups(2).Value), a), .Value = If(hid, 0, Num(w.Groups(1).Value))})
                    End If
                    Continue For
                End If
                m = RowRx.Match(ln)
                If m.Success Then
                    Dim h As Match = HeightRx.Match(m.Groups(3).Value)
                    Dim hidR As Boolean = HiddenRx.IsMatch(m.Groups(3).Value)
                    If h.Success OrElse hidR Then
                        Dim a As Integer = CInt(m.Groups(1).Value)
                        f.Rows.Add(New PvSpan With {.A = a, .B = If(m.Groups(2).Success, CInt(m.Groups(2).Value), a), .Value = If(hidR, 0, Num(h.Groups(1).Value))})
                    End If
                    Continue For
                End If
                m = MergeRx.Match(ln)
                If m.Success Then
                    f.Merges.Add(New Integer() {ColNum(m.Groups(1).Value), CInt(m.Groups(2).Value), ColNum(m.Groups(3).Value), CInt(m.Groups(4).Value)})
                    Continue For
                End If
                If ln.StartsWith("Khung nhìn :", StringComparison.Ordinal) Then
                    Dim zm As Match = Regex.Match(ln, "zoomScale=(\d+)")
                    If zm.Success Then f.Zoom = CInt(zm.Groups(1).Value)
                    If Regex.IsMatch(ln, "showGridLines=0") Then f.ShowGrid = False
                    If Regex.IsMatch(ln, "state=frozen") Then
                        Dim xm As Match = Regex.Match(ln, "xSplit=(\d+)")
                        Dim ym As Match = Regex.Match(ln, "ySplit=(\d+)")
                        If xm.Success Then f.FreezeCols = CInt(xm.Groups(1).Value)
                        If ym.Success Then f.FreezeRows = CInt(ym.Groups(1).Value)
                    End If
                    Continue For
                End If
                If ln.StartsWith("In ấn :", StringComparison.Ordinal) Then
                    If ln.Contains("orientation=landscape") Then f.Landscape = True
                    If ln.Contains("rowBreaks(") Then
                        For Each bm As Match In BrkRx.Matches(ln)
                            f.RowBreaks.Add(CInt(bm.Groups(1).Value))
                        Next
                    ElseIf ln.Contains("colBreaks(") Then
                        For Each bm As Match In BrkRx.Matches(ln)
                            f.ColBreaks.Add(CInt(bm.Groups(1).Value))
                        Next
                    End If
                    Continue For
                End If
                If ln.StartsWith("Bảo vệ sheet :", StringComparison.Ordinal) Then
                    f.SheetProtected = Regex.IsMatch(ln, "sheet=1")
                    Continue For
                End If
                If ln.StartsWith("Mặc định hàng/cột", StringComparison.Ordinal) Then
                    Dim d As Match = DefRx.Match(ln)
                    If d.Success Then
                        f.DefColW = Num(d.Groups(1).Value)
                    Else
                        Dim bc As Match = BaseColRx.Match(ln)
                        If bc.Success Then f.DefColW = (Num(bc.Groups(1).Value) * 7 + 5) / 7
                    End If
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
                        ElseIf tok = "strike" OrElse tok.StartsWith("strike=", StringComparison.Ordinal) Then
                            f.Strike = True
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
                    f.Wrap = Regex.IsMatch(piece, "wrapText=1")
                    f.Shrink = Regex.IsMatch(piece, "shrinkToFit=1")
                    Dim ro As Match = Regex.Match(piece, "textRotation=(\d+)")
                    If ro.Success Then f.Rotation = CInt(ro.Groups(1).Value)
                    Dim ind As Match = Regex.Match(piece, "indent=(\d+)")
                    If ind.Success Then f.Indent = CInt(ind.Groups(1).Value)
                ElseIf piece.StartsWith("bảo vệ(", StringComparison.Ordinal) Then
                    If Regex.IsMatch(piece, "locked=0") Then f.Locked = False
                    If Regex.IsMatch(piece, "hidden=1") Then f.HiddenFormula = True
                ElseIf piece.StartsWith("số ", StringComparison.Ordinal) Then
                    f.NumFmt = piece.Substring(3)
                End If
            Next
            Return f
        End Function
    End Class

    ''' <summary>Đổi mô tả màu của Excel (rgb, theme + tint, indexed) sang Color. Màu theme lấy từ theme1.xml của chính file (ReadTheme), không đọc được thì dùng bảng Office mặc định; tint tính theo HLS như Excel.</summary>
    Friend Module PvColors
        ' thứ tự theme trong SpreadsheetML: lt1, dk1, lt2, dk2, accent1..6, hlink, folHlink
        Private ReadOnly DefaultTheme As String() = {"FFFFFF", "000000", "E7E6E6", "44546A", "4472C4", "ED7D31", "A5A5A5", "FFC000", "5B9BD5", "70AD47", "0563C1", "954F72"}

        ''' <summary>Bảng theme đang dùng khi đọc một sheet (PvSheetFmt.Parse đặt và trả lại).</summary>
        Public CurrentTheme As String()

        ' bảng màu indexed chuẩn của Excel (0..63)
        Private ReadOnly Indexed As String() = {
            "000000", "FFFFFF", "FF0000", "00FF00", "0000FF", "FFFF00", "FF00FF", "00FFFF", "000000", "FFFFFF", "FF0000", "00FF00", "0000FF", "FFFF00", "FF00FF", "00FFFF",
            "800000", "008000", "000080", "808000", "800080", "008080", "C0C0C0", "808080", "9999FF", "993366", "FFFFCC", "CCFFFF", "660066", "FF8080", "0066CC", "CCCCFF",
            "000080", "FF00FF", "FFFF00", "00FFFF", "800080", "800000", "008080", "0000FF", "00CCFF", "CCFFFF", "CCFFCC", "FFFF99", "99CCFF", "FF99CC", "CC99FF", "FFCC99",
            "3366FF", "33CCCC", "99CC00", "FFCC00", "FF9900", "FF6600", "666699", "969696", "003366", "339966", "003300", "333300", "993300", "993366", "333399", "333333"}

        ''' <summary>Đọc 12 màu theme (lt1, dk1, lt2, dk2, accent1..6, hlink, folHlink) từ xl/theme/theme1.xml của file; lỗi hoặc không có thì Nothing.</summary>
        Public Function ReadTheme(path As String) As String()
            Try
                If String.IsNullOrEmpty(path) OrElse Not IO.File.Exists(path) Then Return Nothing
                Using fs As New IO.FileStream(path, IO.FileMode.Open, IO.FileAccess.Read, IO.FileShare.ReadWrite Or IO.FileShare.Delete)
                    Using zip As New IO.Compression.ZipArchive(fs, IO.Compression.ZipArchiveMode.Read)
                        Dim en As IO.Compression.ZipArchiveEntry = zip.GetEntry("xl/theme/theme1.xml")
                        If en Is Nothing Then Return Nothing
                        Using st As IO.Stream = en.Open()
                            Dim doc As System.Xml.Linq.XDocument = System.Xml.Linq.XDocument.Load(st)
                            Dim ns As System.Xml.Linq.XNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main"
                            Dim cs As System.Xml.Linq.XElement = doc.Descendants(ns + "clrScheme").FirstOrDefault()
                            If cs Is Nothing Then Return Nothing
                            Dim names As String() = {"lt1", "dk1", "lt2", "dk2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"}
                            Dim res(11) As String
                            For i As Integer = 0 To 11
                                Dim el As System.Xml.Linq.XElement = cs.Element(ns + names(i))
                                Dim kid As System.Xml.Linq.XElement = If(el Is Nothing, Nothing, el.Elements().FirstOrDefault())
                                Dim v As String = Nothing
                                If kid IsNot Nothing Then
                                    v = CStr(kid.Attribute("val"))
                                    If kid.Name.LocalName = "sysClr" AndAlso kid.Attribute("lastClr") IsNot Nothing Then v = CStr(kid.Attribute("lastClr"))
                                End If
                                If v Is Nothing OrElse v.Length <> 6 Then v = DefaultTheme(i)
                                res(i) = v
                            Next
                            Return res
                        End Using
                    End Using
                End Using
            Catch ex As Exception
                Return Nothing
            End Try
        End Function

        Public Function Parse(spec As String) As Color
            Dim m As Match = Regex.Match(spec, "rgb=([0-9A-Fa-f]{8})")
            If m.Success Then Return Color.FromArgb(255, ColorTranslator.FromHtml("#" & m.Groups(1).Value.Substring(2)))
            m = Regex.Match(spec, "theme=(\d+)")
            If m.Success Then
                Dim th As String() = If(CurrentTheme, DefaultTheme)
                Dim i As Integer = CInt(m.Groups(1).Value)
                Dim c As Color = ColorTranslator.FromHtml("#" & th(Math.Min(i, th.Length - 1)))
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
                Dim ix As Integer = CInt(m.Groups(1).Value)
                If ix >= 0 AndAlso ix < Indexed.Length Then Return ColorTranslator.FromHtml("#" & Indexed(ix))
                If ix = 65 Then Return Color.White
                Return Color.Black
            End If
            Return Color.Black
        End Function

        ''' <summary>Tint của Excel: đổi độ sáng L trong không gian HLS (tint &lt; 0 tối đi, &gt; 0 sáng lên).</summary>
        Private Function ApplyTint(c As Color, t As Double) As Color
            Dim h As Double = c.GetHue()
            Dim s As Double = c.GetSaturation()
            Dim l As Double = c.GetBrightness()
            If t < 0 Then
                l = l * (1 + t)
            Else
                l = l * (1 - t) + t
            End If
            Return FromHsl(h, s, Math.Max(0, Math.Min(1, l)))
        End Function

        Private Function Chan(p As Double, q As Double, t As Double) As Integer
            If t < 0 Then t += 1
            If t > 1 Then t -= 1
            Dim v As Double
            If t < 1.0 / 6 Then
                v = p + (q - p) * 6 * t
            ElseIf t < 0.5 Then
                v = q
            ElseIf t < 2.0 / 3 Then
                v = p + (q - p) * (2.0 / 3 - t) * 6
            Else
                v = p
            End If
            Return Math.Max(0, Math.Min(255, CInt(Math.Round(v * 255))))
        End Function

        Private Function FromHsl(h As Double, s As Double, l As Double) As Color
            If s <= 0 Then
                Dim g As Integer = CInt(Math.Round(l * 255))
                Return Color.FromArgb(g, g, g)
            End If
            Dim q As Double = If(l < 0.5, l * (1 + s), l + s - l * s)
            Dim p As Double = 2 * l - q
            Dim hk As Double = h / 360.0
            Return Color.FromArgb(Chan(p, q, hk + 1.0 / 3), Chan(p, q, hk), Chan(p, q, hk - 1.0 / 3))
        End Function
    End Module
    ''' <summary>Vẽ vùng ô quanh ô đang xem theo định dạng thật (nền, viền, chữ đậm/nghiêng, cỡ chữ, màu chữ, căn lề, ô gộp, độ rộng cột, chiều cao hàng). Chữ trong ô là địa chỉ ô.</summary>
    Friend Class PvFmtGrid
        Inherits Control

        Public IsOld As Boolean
        ''' <summary>Hợp nhất (v1.58.0): ô khác bên kia thêm khung xanh 2 px. DimSame: làm mờ ô giống nhau (Chỉ khác biệt).</summary>
        Public Merged As Boolean
        Public DimSame As Boolean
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
        ''' <summary>Chế độ Ô: đánh dấu ô khác theo giá trị/công thức (không theo định dạng), có thanh công thức fx.</summary>
        Public ValueMode As Boolean
        Public OtherValues As Dictionary(Of Long, PvCell)
        Public ShowFormula As Boolean
        Public Cond As PvCond
        Public ShowProtect As Boolean
        Public Extras As PvExtras
        Public ShowInvalid As Boolean
        ''' <summary>Hiện kết quả True/False từng quy tắc định dạng có điều kiện của ô đang xem.</summary>
        Public ShowCf As Boolean
        ''' <summary>Hiện cùng lúc mọi hộp ghi chú trong khung.</summary>
        Public ShowAllNotes As Boolean
        ''' <summary>Hiện khung nhìn / in ấn: đường cố định, ngắt trang, vùng in, đường lưới ẩn và thanh tóm tắt.</summary>
        Public ShowView As Boolean
        ''' <summary>Hệ số zoom của người dùng (v1.55.0): nới trần tỉ lệ vẽ; khung bọc PvZoomHost làm to khung vẽ.</summary>
        Public UserZoom As Single = 1.0F

        Private Class PvPendText
            Public Rc As Rectangle
            Public CellW As Integer
            Public Label As String
            Public Fmt As PvFmt
            Public IsNum As Boolean
            Public NumCol As Color
            Public Fill As Color
            Public FontOv As Color = Color.Empty
            Public Ul As Boolean
            Public Gaps As New List(Of Integer)
        End Class

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            BackColor = Palette.Surface
        End Sub

        ''' <summary>Chữ hiển thị của ô: giá trị đã lưu áp mã định dạng số (hoặc địa chỉ ô khi chưa có giá trị).</summary>
        Private Function CellLabel(col As Integer, row As Integer, fmt As PvFmt, ByRef isNumber As Boolean, ByRef numColor As Color) As String
            isNumber = False
            numColor = Color.Empty
            If Values Is Nothing OrElse ShowAddress Then Return PvSheetFmt.ColName(col) & row
            Dim cv As PvCell = Nothing
            If Not Values.TryGetValue(CLng(row) * 100000L + col, cv) Then Return ""
            If ShowFormula AndAlso cv.Formula.Length > 0 Then Return cv.Formula
            Return PvNumFmt.FormatCell(cv.Value, PvNumFmt.Resolve(If(fmt Is Nothing, "", fmt.NumFmt)), numColor, isNumber)
        End Function

        Private Shared Function ColPx(f As PvSheetFmt, c As Integer) As Integer
            Return CInt(f.ColPx(c))
        End Function

        Private Shared Function RowPx(f As PvSheetFmt, r As Integer) As Integer
            Return CInt(f.RowPx(r))
        End Function
        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.Clear(Palette.Surface)
            If Own Is Nothing Then Return
            Dim fxH As Integer = 0
            Dim badge As List(Of PvBadgeItem) = Nothing
            If ShowView Then
                badge = BuildBadge(g, Width - 8)
                If badge.Count > 0 Then fxH = badge(badge.Count - 1).Bottom + 8
            End If
            Dim pend As New List(Of PvPendText)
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
            Dim sx As Single = Math.Min(1.6F * Math.Max(1.0F, UserZoom), (Width - hdrW - 6) / CSng(Math.Max(1, xs(Cols))))
            Dim sy As Single = Math.Min(1.6F * Math.Max(1.0F, UserZoom), (Height - fxH - hdrH - 6) / CSng(Math.Max(1, ys(Rows))))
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
                        Dim rnCol As Color = If(Extras IsNot Nothing AndAlso Extras.RowInFilter(R0 + i), ColorTranslator.FromHtml("#0A64AD"), Palette.Muted)
                        TextRenderer.DrawText(g, (R0 + i).ToString(), hf, r, rnCol, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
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
                        If rc.Width <= 0 OrElse rc.Height <= 0 Then Continue For
                        Dim fmt As PvFmt = Own.FmtAt(If(mg IsNot Nothing, mg(0), c), If(mg IsNot Nothing, mg(1), r))
                        Dim ofmt As PvFmt = Other.FmtAt(If(mg IsNot Nothing, mg(0), c), If(mg IsNot Nothing, mg(1), r))
                        Dim vstate As Integer = 0
                        If ValueMode AndAlso Values IsNot Nothing AndAlso OtherValues IsNot Nothing Then
                            Dim ka As Long = CLng(If(mg IsNot Nothing, mg(1), r)) * 100000L + If(mg IsNot Nothing, mg(0), c)
                            Dim va As PvCell = Nothing
                            Dim vo As PvCell = Nothing
                            Values.TryGetValue(ka, va)
                            OtherValues.TryGetValue(ka, vo)
                            If va IsNot Nothing AndAlso vo IsNot Nothing Then
                                If va.Value <> vo.Value OrElse va.Formula <> vo.Formula Then vstate = 1
                            ElseIf va IsNot Nothing Then
                                vstate = If(IsOld, 3, 2)
                            End If
                        End If
                        If fmt IsNot Nothing AndAlso Not fmt.FillColor.IsEmpty Then
                            Using b As New SolidBrush(fmt.FillColor)
                                g.FillRectangle(b, rc)
                            End Using
                        End If
                        Dim cfr As PvCfResult = Nothing
                        If Cond IsNot Nothing AndAlso Values IsNot Nothing AndAlso mg Is Nothing Then cfr = Cond.Eval(c, r, Values)
                        If cfr IsNot Nothing Then
                            If Not cfr.Fill.IsEmpty Then
                                Using b As New SolidBrush(cfr.Fill)
                                    g.FillRectangle(b, rc)
                                End Using
                            End If
                            If Not cfr.BarColor.IsEmpty Then
                                Using b As New SolidBrush(Color.FromArgb(170, cfr.BarColor))
                                    g.FillRectangle(b, rc.X + 1, rc.Y + 2, Math.Max(1, CInt((rc.Width - 2) * cfr.BarFrac)), Math.Max(1, rc.Height - 4))
                                End Using
                            End If
                        End If
                        Dim fov As Color = If(cfr IsNot Nothing, cfr.FontCol, Color.Empty)
                        Dim ul As Boolean = False
                        If Extras IsNot Nothing AndAlso mg Is Nothing AndAlso Extras.LinkAt(c, r) IsNot Nothing Then
                            ul = True
                            If fov.IsEmpty Then fov = ColorTranslator.FromHtml("#0563C1")
                        End If
                        If vstate <> 0 Then
                            Using b As New SolidBrush(Color.FromArgb(40, PvCellGrid.StateColor(vstate)))
                                g.FillRectangle(b, rc)
                            End Using
                        End If
                        If Not (ShowView AndAlso Not Own.ShowGrid) Then g.DrawRectangle(grid, rc)
                        ' chữ trong ô: giá trị đã áp định dạng số (hoặc địa chỉ ô), theo font/màu/căn lề/xuống dòng/xoay/thụt lề đã đọc
                        Dim isNum As Boolean
                        Dim numCol As Color
                        Dim label As String = CellLabel(If(mg IsNot Nothing, mg(0), c), If(mg IsNot Nothing, mg(1), r), fmt, isNum, numCol)
                        If label.Length > 0 AndAlso rc.Width > 3 AndAlso rc.Height > 3 Then
                            Dim rcT As Rectangle = rc
                            Dim pt As New PvPendText()
                            ' chữ (không phải số) căn trái tràn sang các ô trống bên phải như Excel
                            If ValueMode AndAlso mg Is Nothing AndAlso Not isNum AndAlso Not ShowAddress AndAlso Values IsNot Nothing AndAlso (fmt Is Nothing OrElse (Not fmt.Wrap AndAlso fmt.Rotation = 0 AndAlso (fmt.HAlign = "" OrElse fmt.HAlign = "general" OrElse fmt.HAlign = "left"))) Then
                                Dim k As Integer = ci + 1
                                While k < Cols
                                    Dim nv As PvCell = Nothing
                                    If (Values.TryGetValue(CLng(r) * 100000L + (C0 + k), nv) AndAlso nv.Value.Length > 0) OrElse Own.MergeAt(C0 + k, r) IsNot Nothing Then Exit While
                                    pt.Gaps.Add(hdrW + CInt(xs(k) * s))
                                    k += 1
                                End While
                                If pt.Gaps.Count > 0 Then rcT.Width = hdrW + CInt(xs(k) * s) - rc.X
                            End If
                            If rcT.Width > rc.Width Then
                                pt.FontOv = fov : pt.Ul = ul
                                pt.Rc = rcT : pt.CellW = rc.Width : pt.Label = label : pt.Fmt = fmt : pt.IsNum = isNum : pt.NumCol = numCol
                                pt.Fill = If(fmt IsNot Nothing, fmt.FillColor, Color.Empty)
                                pend.Add(pt)
                            Else
                                DrawCellText(g, rc, label, fmt, isNum, numCol, s, fov, ul)
                            End If
                        End If                        ' viền
                        If fmt IsNot Nothing Then DrawBorders(g, rc, fmt)
                        If ShowProtect AndAlso Own.SheetProtected Then
                            If fmt Is Nothing OrElse fmt.Locked Then
                                Using hb As New Drawing2D.HatchBrush(Drawing2D.HatchStyle.LightUpwardDiagonal, Color.FromArgb(70, 90, 90, 90), Color.Transparent)
                                    g.FillRectangle(hb, rc)
                                End Using
                            Else
                                Using b As New SolidBrush(ColorTranslator.FromHtml("#1B9A55"))
                                    g.FillRectangle(b, rc.X + 2, rc.Y + 2, 7, 7)
                                End Using
                            End If
                            If fmt IsNot Nothing AndAlso fmt.HiddenFormula Then
                                Using b As New SolidBrush(ColorTranslator.FromHtml("#D03030"))
                                    g.FillRectangle(b, rc.X + 2, rc.Bottom - 9, 7, 7)
                                End Using
                            End If
                        End If
                        ' ô khác định dạng so với bên kia: góc đánh dấu xanh
                        Dim changed As Boolean = (fmt Is Nothing) <> (ofmt Is Nothing) OrElse (fmt IsNot Nothing AndAlso ofmt IsNot Nothing AndAlso fmt.Raw <> ofmt.Raw)
                        If Extras IsNot Nothing AndAlso mg Is Nothing Then
                            If Extras.NoteAt(c, r) IsNot Nothing Then
                                Using b As New SolidBrush(ColorTranslator.FromHtml("#D03030"))
                                    g.FillPolygon(b, New Point() {New Point(rc.Right - 7, rc.Top + 1), New Point(rc.Right - 1, rc.Top + 1), New Point(rc.Right - 1, rc.Top + 7)})
                                End Using
                            End If
                            If ShowInvalid AndAlso Extras.IsInvalid(c, r, Values) Then
                                Using p As New Pen(ColorTranslator.FromHtml("#D03030"), 2)
                                    g.DrawEllipse(p, rc.X + 1, rc.Y + 1, Math.Max(4, rc.Width - 3), Math.Max(4, rc.Height - 3))
                                End Using
                            End If
                        End If
                        If ValueMode Then changed = False
                        If vstate <> 0 Then
                            Using p As New Pen(PvCellGrid.StateColor(vstate), 2)
                                g.DrawRectangle(p, rc.X + 1, rc.Y + 1, rc.Width - 2, rc.Height - 2)
                            End Using
                        End If
                        If changed Then
                            Using b As New SolidBrush(PvCellGrid.StateColor(1))
                                g.FillPolygon(b, New Point() {New Point(rc.Right - 9, rc.Top + 1), New Point(rc.Right - 1, rc.Top + 1), New Point(rc.Right - 1, rc.Top + 9)})
                            End Using
                            If Merged Then
                                Using p As New Pen(PvCellGrid.StateColor(1), 2)
                                    g.DrawRectangle(p, rc.X + 1, rc.Y + 1, rc.Width - 2, rc.Height - 2)
                                End Using
                            End If
                        End If
                        If DimSame AndAlso Not changed AndAlso vstate = 0 AndAlso Not (FocusC1 > 0 AndAlso c >= FocusC1 AndAlso c <= FocusC2 AndAlso r >= FocusR1 AndAlso r <= FocusR2) Then
                            Using b As New SolidBrush(Color.FromArgb(150, Palette.Surface))
                                g.FillRectangle(b, rc)
                            End Using
                        End If
                    Next
                Next
                For Each p As PvPendText In pend
                    For Each gx As Integer In p.Gaps
                        Using b As New SolidBrush(If(p.Fill.IsEmpty, Palette.Surface, p.Fill))
                            g.FillRectangle(b, gx, p.Rc.Y + 1, 1, p.Rc.Height - 1)
                        End Using
                    Next
                    DrawCellText(g, p.Rc, p.Label, p.Fmt, p.IsNum, p.NumCol, s, p.FontOv, p.Ul)
                Next
                If ShowView Then DrawView(g, xs, ys, s, hdrW, hdrH, badge)
                If ShowAllNotes AndAlso Extras IsNot Nothing Then DrawAllNotes(g, xs, ys, s, hdrW, hdrH)
                If Extras IsNot Nothing AndAlso FocusC1 > 0 AndAlso FocusC1 = FocusC2 AndAlso FocusR1 = FocusR2 Then
                    Dim fci As Integer = FocusC1 - C0
                    Dim fri As Integer = FocusR1 - R0
                    If fci >= 0 AndAlso fci < Cols AndAlso fri >= 0 AndAlso fri < Rows Then
                        Dim fr As New Rectangle(hdrW + CInt(xs(fci) * s), hdrH + CInt(ys(fri) * s), CInt((xs(fci + 1) - xs(fci)) * s), CInt((ys(fri + 1) - ys(fri)) * s))
                        DrawExtras(g, fr, s)
                        Dim lk0 As PvLinkInfo = Extras.LinkAt(FocusC1, FocusR1)
                        If lk0 IsNot Nothing AndAlso lk0.Kind = "internal" AndAlso lk0.TC > 0 AndAlso (lk0.TargetSheet.Length = 0 OrElse String.Equals(lk0.TargetSheet, Extras.SheetName, StringComparison.OrdinalIgnoreCase)) Then
                            Dim tci As Integer = lk0.TC - C0
                            Dim tri As Integer = lk0.TR - R0
                            If tci >= 0 AndAlso tci < Cols AndAlso tri >= 0 AndAlso tri < Rows Then
                                Using bp As New Pen(ColorTranslator.FromHtml("#1B6FD1"), 2)
                                    bp.DashStyle = Drawing2D.DashStyle.Dash
                                    g.DrawRectangle(bp, hdrW + CInt(xs(tci) * s) + 1, hdrH + CInt(ys(tri) * s) + 1, CInt((xs(tci + 1) - xs(tci)) * s) - 2, CInt((ys(tri + 1) - ys(tri)) * s) - 2)
                                End Using
                            End If
                        End If
                    End If
                End If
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

        Private Class PvBadgeItem
            Public Text As String
            Public Rc As Rectangle
            Public State As Integer
            Public Bottom As Integer
        End Class

        ''' <summary>Xếp các mục khung nhìn/in ấn của bên này (vàng nếu khác bên kia) và mục chỉ có ở bên kia.</summary>
        Private Function BuildBadge(g As Graphics, maxW As Integer) As List(Of PvBadgeItem)
            Dim res As New List(Of PvBadgeItem)
            Dim mine As List(Of String) = Own.ViewItems()
            Dim theirs As List(Of String) = If(Other Is Nothing, New List(Of String), Other.ViewItems())
            Dim all As New List(Of KeyValuePair(Of String, Integer))
            For Each t As String In mine
                all.Add(New KeyValuePair(Of String, Integer)(t, If(theirs.Contains(t), 0, 1)))
            Next
            For Each t As String In theirs
                If Not mine.Contains(t) Then all.Add(New KeyValuePair(Of String, Integer)(Loc.T("bên kia") & ": " & t, 3))
            Next
            If all.Count = 0 Then Return res
            Dim x As Integer = 4
            Dim y As Integer = 3
            Using f As New Font(Loc.FontName, 8.5F)
                For Each kv As KeyValuePair(Of String, Integer) In all
                    Dim w As Integer = TextRenderer.MeasureText(g, kv.Key, f).Width + 10
                    If x + w > maxW AndAlso x > 4 Then
                        x = 4
                        y += 20
                    End If
                    res.Add(New PvBadgeItem With {.Text = kv.Key, .Rc = New Rectangle(x, y, w, 17), .State = kv.Value, .Bottom = y + 17})
                    x += w + 4
                Next
            End Using
            Return res
        End Function

        Private Sub DrawView(g As Graphics, xs As Integer(), ys As Integer(), s As Single, hdrW As Integer, hdrH As Integer, badge As List(Of PvBadgeItem))
            Dim gx0 As Integer = hdrW
            Dim gy0 As Integer = hdrH
            Dim gx1 As Integer = hdrW + CInt(xs(Cols) * s)
            Dim gy1 As Integer = hdrH + CInt(ys(Rows) * s)
            ' ngoài vùng in thì mờ đi
            If Own.PrintAreas.Count > 0 Then
                Using reg As New Region(New Rectangle(gx0, gy0, gx1 - gx0, gy1 - gy0))
                    For Each a As Integer() In Own.PrintAreas
                        Dim l As Integer = Math.Max(0, Math.Min(Cols, a(0) - C0))
                        Dim r As Integer = Math.Max(0, Math.Min(Cols, a(2) - C0 + 1))
                        Dim t As Integer = Math.Max(0, Math.Min(Rows, a(1) - R0))
                        Dim b As Integer = Math.Max(0, Math.Min(Rows, a(3) - R0 + 1))
                        If r > l AndAlso b > t Then reg.Exclude(New Rectangle(gx0 + CInt(xs(l) * s), gy0 + CInt(ys(t) * s), CInt((xs(r) - xs(l)) * s), CInt((ys(b) - ys(t)) * s)))
                    Next
                    Using br As New SolidBrush(Color.FromArgb(150, 255, 255, 255))
                        g.FillRegion(br, reg)
                    End Using
                End Using
                Using p As New Pen(ColorTranslator.FromHtml("#2F6FD0"), 2)
                    p.DashStyle = Drawing2D.DashStyle.Dash
                    For Each a As Integer() In Own.PrintAreas
                        Dim ci1 As Integer = a(0) - C0
                        Dim ci2 As Integer = a(2) - C0 + 1
                        Dim ri1 As Integer = a(1) - R0
                        Dim ri2 As Integer = a(3) - R0 + 1
                        If ri2 < 0 OrElse ri1 > Rows OrElse ci2 < 0 OrElse ci1 > Cols Then Continue For
                        Dim xl As Integer = gx0 + CInt(xs(Math.Max(0, Math.Min(Cols, ci1))) * s)
                        Dim xr As Integer = gx0 + CInt(xs(Math.Max(0, Math.Min(Cols, ci2))) * s)
                        Dim yt As Integer = gy0 + CInt(ys(Math.Max(0, Math.Min(Rows, ri1))) * s)
                        Dim yb As Integer = gy0 + CInt(ys(Math.Max(0, Math.Min(Rows, ri2))) * s)
                        If ci1 >= 0 Then g.DrawLine(p, xl, yt, xl, yb)
                        If ci2 <= Cols Then g.DrawLine(p, xr, yt, xr, yb)
                        If ri1 >= 0 Then g.DrawLine(p, xl, yt, xr, yt)
                        If ri2 <= Rows Then g.DrawLine(p, xl, yb, xr, yb)
                    Next
                End Using
            End If
            ' ngắt trang tay
            Using p As New Pen(ColorTranslator.FromHtml("#1F4E9E"), 1.5F)
                p.DashStyle = Drawing2D.DashStyle.DashDot
                For Each rb As Integer In Own.RowBreaks
                    Dim bi As Integer = rb - R0 + 1
                    If bi >= 0 AndAlso bi <= Rows Then g.DrawLine(p, gx0, gy0 + CInt(ys(bi) * s), gx1, gy0 + CInt(ys(bi) * s))
                Next
                For Each cb As Integer In Own.ColBreaks
                    Dim bi As Integer = cb - C0 + 1
                    If bi >= 0 AndAlso bi <= Cols Then g.DrawLine(p, gx0 + CInt(xs(bi) * s), gy0, gx0 + CInt(xs(bi) * s), gy1)
                Next
            End Using
            ' cố định hàng/cột
            Using p As New Pen(Color.FromArgb(60, 60, 60), 2.5F)
                If Own.FreezeRows > 0 Then
                    Dim bi As Integer = Own.FreezeRows - R0 + 1
                    If bi >= 0 AndAlso bi <= Rows Then g.DrawLine(p, gx0 - hdrW \ 2, gy0 + CInt(ys(bi) * s), gx1, gy0 + CInt(ys(bi) * s))
                End If
                If Own.FreezeCols > 0 Then
                    Dim bi As Integer = Own.FreezeCols - C0 + 1
                    If bi >= 0 AndAlso bi <= Cols Then g.DrawLine(p, gx0 + CInt(xs(bi) * s), gy0 - hdrH \ 2, gx0 + CInt(xs(bi) * s), gy1)
                End If
            End Using
            ' thanh tóm tắt dưới lưới
            If badge IsNot Nothing AndAlso badge.Count > 0 Then
                Dim by As Integer = Height - (badge(badge.Count - 1).Bottom + 3)
                Using f As New Font(Loc.FontName, 8.5F)
                    For Each it As PvBadgeItem In badge
                        Dim rc As New Rectangle(it.Rc.X, it.Rc.Y + by, it.Rc.Width, it.Rc.Height)
                        Dim col As Color = If(it.State = 0, Palette.Muted, PvCellGrid.StateColor(If(it.State = 3, 3, 1)))
                        Using b As New SolidBrush(If(it.State = 0, Palette.Bg, Color.FromArgb(50, col)))
                            g.FillRectangle(b, rc)
                        End Using
                        Using p As New Pen(col)
                            g.DrawRectangle(p, rc)
                        End Using
                        TextRenderer.DrawText(g, it.Text, f, rc, If(it.State = 0, Palette.Ink, col), TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                    Next
                End Using
            End If
        End Sub

        ''' <summary>Ô đang xem: mũi tên danh sách thả xuống và danh sách, thông báo nhập, thông báo lỗi (khi bật khoanh), ghi chú, địa chỉ liên kết.</summary>
        Private Sub DrawExtras(g As Graphics, fr As Rectangle, s As Single)
            Dim dv As PvDv = Extras.DvAt(FocusC1, FocusR1)
            Dim nt As PvNote = Extras.NoteAt(FocusC1, FocusR1)
            Dim lk As PvLinkInfo = Extras.LinkAt(FocusC1, FocusR1)
            Using f As New Font(Loc.FontName, 9.0F)
                Dim y As Integer = fr.Bottom + 1
                If dv IsNot Nothing AndAlso dv.Type = "list" Then
                    Dim ar As New Rectangle(fr.Right - 17, fr.Y + 1, 16, Math.Max(10, fr.Height - 2))
                    Using b As New SolidBrush(Color.FromArgb(240, 240, 240))
                        g.FillRectangle(b, ar)
                    End Using
                    g.DrawRectangle(Pens.Gray, ar)
                    Dim cx As Integer = ar.X + ar.Width \ 2
                    Dim cy As Integer = ar.Y + ar.Height \ 2
                    g.FillPolygon(Brushes.Black, New Point() {New Point(cx - 4, cy - 2), New Point(cx + 4, cy - 2), New Point(cx, cy + 3)})
                    Dim items As List(Of String) = PvExtras.ListItems(dv, Values)
                    If items IsNot Nothing AndAlso items.Count > 0 Then
                        Dim cur As PvCell = Nothing
                        If Values IsNot Nothing Then Values.TryGetValue(CLng(FocusR1) * 100000L + FocusC1, cur)
                        y += DrawTip(g, f, fr.X, y, items.Take(12).ToList(), Color.White, Math.Max(fr.Width, 90), If(cur Is Nothing, "", cur.Value.Trim(""""c))) + 2
                    End If
                End If
                If dv IsNot Nothing AndAlso dv.Prompt.Length > 0 Then
                    Dim ls As New List(Of String)
                    If dv.PromptTitle.Length > 0 Then ls.Add(dv.PromptTitle)
                    ls.Add(dv.Prompt)
                    y += DrawTip(g, f, fr.X, y, ls, ColorTranslator.FromHtml("#FFFFE1"), 220, "") + 2
                End If
                If ShowInvalid AndAlso dv IsNot Nothing AndAlso Extras.IsInvalid(FocusC1, FocusR1, Values) AndAlso dv.ErrorMsg.Length > 0 Then
                    Dim ls As New List(Of String)
                    If dv.ErrorTitle.Length > 0 Then ls.Add(dv.ErrorTitle)
                    ls.Add(dv.ErrorMsg)
                    y += DrawTip(g, f, fr.X, y, ls, ColorTranslator.FromHtml("#FFE0E0"), 220, "") + 2
                End If
                If ShowCf AndAlso Cond IsNot Nothing AndAlso Cond.HasRules AndAlso Values IsNot Nothing Then
                    Dim trc As List(Of PvCfTrace) = Cond.Trace(FocusC1, FocusR1, Values)
                    If trc.Count > 0 Then y += DrawCfTip(g, f, fr.X, y, trc) + 2
                End If
                If lk IsNot Nothing AndAlso lk.Target.Length > 0 Then
                    Dim lbl As String
                    Select Case lk.Kind
                        Case "web" : lbl = "[Web] "
                        Case "mail" : lbl = "[Email] "
                        Case "internal" : lbl = "[" & Loc.T("Trong file") & "] "
                        Case Else : lbl = "[" & Loc.T("Tệp") & "] "
                    End Select
                    Dim ll As New List(Of String) From {lbl & If(lk.Kind = "mail", lk.Target.Substring(7), lk.Target)}
                    If lk.Kind = "internal" AndAlso lk.TargetSheet.Length > 0 AndAlso Not String.Equals(lk.TargetSheet, Extras.SheetName, StringComparison.OrdinalIgnoreCase) Then ll.Add(Loc.T("Sheet khác: không vẽ trên lưới này"))
                    y += DrawTip(g, f, fr.X, y, ll, ColorTranslator.FromHtml("#FFFFE1"), 300, "") + 2
                End If
                If nt IsNot Nothing AndAlso Not ShowAllNotes Then DrawNoteBox(g, f, fr.Right + 6, Math.Max(0, fr.Y - 8), nt, s)
            End Using
        End Sub

        ''' <summary>Hộp ghi chú: ghi chú thường hoặc chuỗi (kèm trả lời); rộng/cao theo Anchor VML nếu có; trả về hình chữ nhật đã vẽ.</summary>
        Private Function DrawNoteBox(g As Graphics, f As Font, x As Integer, y As Integer, n As PvNote, s As Single) As Rectangle
            Dim sb As New System.Text.StringBuilder()
            If n.Author.Length > 0 Then sb.Append(If(n.Threaded, Loc.T("Ghi chú chuỗi") & " " & n.Author, n.Author & ":"))
            Dim body As String = n.Text.Replace("\n", vbLf)
            If body.Length > 0 Then sb.Append(vbLf).Append(body)
            For Each rp As String In n.Replies
                sb.Append(vbLf).Append("» ").Append(rp.Replace("\n", " "))
            Next
            Dim txt As String = sb.ToString().TrimStart(ControlChars.Lf)
            Dim w As Integer = If(n.W > 0, CInt(Math.Max(90, Math.Min(300, n.W * Math.Min(1.0F, s)))), If(n.Threaded, 200, 150))
            Dim fl As TextFormatFlags = TextFormatFlags.Left Or TextFormatFlags.Top Or TextFormatFlags.WordBreak Or TextFormatFlags.NoPadding
            Dim th As Integer = TextRenderer.MeasureText(g, txt, f, New Size(w - 8, 2000), fl).Height
            Dim h As Integer = Math.Max(th + 6, If(n.H > 0, CInt(Math.Min(260, n.H * Math.Min(1.0F, s))), 0))
            If x + w > Width - 2 Then x = Math.Max(2, Width - 2 - w)
            If y + h > Height - 2 Then y = Math.Max(0, Height - 2 - h)
            Dim rc As New Rectangle(x, y, w, h)
            Using b As New SolidBrush(If(n.Threaded, ColorTranslator.FromHtml("#E8F1FB"), ColorTranslator.FromHtml("#FFFFE1")))
                g.FillRectangle(b, rc)
            End Using
            g.DrawRectangle(Pens.DimGray, rc)
            TextRenderer.DrawText(g, txt, f, New Rectangle(x + 4, y + 3, w - 8, h - 4), Color.Black, fl)
            Return rc
        End Function

        ''' <summary>Hiện mọi hộp ghi chú trong khung cùng lúc, nối với góc ô bằng đường mảnh.</summary>
        Private Sub DrawAllNotes(g As Graphics, xs As Integer(), ys As Integer(), s As Single, hdrW As Integer, hdrH As Integer)
            Using f As New Font(Loc.FontName, 9.0F)
                Using pn As New Pen(Color.FromArgb(200, 60, 60), 1)
                    For Each kv As KeyValuePair(Of Long, PvNote) In Extras.Notes
                        Dim n As PvNote = kv.Value
                        Dim ci As Integer = n.Col - C0
                        Dim ri As Integer = n.Row - R0
                        If ci < 0 OrElse ci >= Cols OrElse ri < 0 OrElse ri >= Rows Then Continue For
                        Dim rx As Integer = hdrW + CInt(xs(ci + 1) * s)
                        Dim ry As Integer = hdrH + CInt(ys(ri) * s)
                        Dim rc As Rectangle = DrawNoteBox(g, f, rx + 14, Math.Max(0, ry - 6), n, s)
                        g.DrawLine(pn, rx, ry + 1, rc.X, rc.Y + 4)
                    Next
                End Using
            End Using
        End Sub

        ''' <summary>Bảng True/False từng quy tắc định dạng có điều kiện áp lên ô đang xem, theo thứ tự ưu tiên.</summary>
        Private Function DrawCfTip(g As Graphics, f As Font, x As Integer, y As Integer, trc As List(Of PvCfTrace)) As Integer
            Dim lh As Integer = f.Height + 3
            Dim w As Integer = 120
            Dim fl As TextFormatFlags = TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding
            For Each t As PvCfTrace In trc
                w = Math.Max(w, 16 + 20 + TextRenderer.MeasureText(g, t.Desc, f, New Size(1000, 100), fl).Width + 8 + 52 + If(t.StopIfTrue, 110, 0))
            Next
            w = Math.Min(w, 480)
            Dim h As Integer = (trc.Count + 1) * lh + 4
            If x + w > Width - 2 Then x = Math.Max(2, Width - 2 - w)
            Using b As New SolidBrush(Color.White)
                g.FillRectangle(b, x, y, w, h)
            End Using
            g.DrawRectangle(Pens.DimGray, x, y, w, h)
            TextRenderer.DrawText(g, Loc.T("Quy tắc định dạng có điều kiện của ô"), f, New Rectangle(x + 4, y + 2, w - 8, lh), Palette.Muted, fl)
            Dim green As Color = ColorTranslator.FromHtml("#1B9A55")
            For i As Integer = 0 To trc.Count - 1
                Dim t As PvCfTrace = trc(i)
                Dim ry As Integer = y + 2 + (i + 1) * lh
                If Not t.Fill.IsEmpty Then
                    Using b As New SolidBrush(t.Fill)
                        g.FillRectangle(b, x + 4, ry + 3, 10, lh - 6)
                    End Using
                    g.DrawRectangle(Pens.Gray, x + 4, ry + 3, 10, lh - 6)
                End If
                Dim verdict As String
                Dim vcol As Color
                If t.Skipped Then
                    verdict = Loc.T("bỏ qua") : vcol = Palette.Muted
                ElseIf t.Unknown Then
                    verdict = "?" : vcol = ColorTranslator.FromHtml("#B7791F")
                ElseIf t.Hit Then
                    verdict = "True" : vcol = green
                Else
                    verdict = "False" : vcol = ColorTranslator.FromHtml("#D03030")
                End If
                TextRenderer.DrawText(g, t.Priority & ". " & t.Desc & If(t.StopIfTrue, "  (" & Loc.T("dừng nếu đúng") & ")", ""), f, New Rectangle(x + 18, ry, w - 18 - 56, lh), If(t.Skipped, Palette.Muted, Color.Black), fl Or TextFormatFlags.EndEllipsis)
                Using bf As New Font(f, FontStyle.Bold)
                    TextRenderer.DrawText(g, verdict, bf, New Rectangle(x + w - 54, ry, 50, lh), vcol, TextFormatFlags.Right Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                End Using
            Next
            Return h
        End Function

        ''' <summary>Hộp chữ nhỏ (danh sách, thông báo, ghi chú); trả về chiều cao đã dùng. Dòng trùng selected được tô nền xanh.</summary>
        Private Function DrawTip(g As Graphics, f As Font, x As Integer, y As Integer, lines As List(Of String), bg As Color, maxW As Integer, selected As String) As Integer
            Dim w As Integer = 40
            For Each ln As String In lines
                w = Math.Max(w, TextRenderer.MeasureText(g, ln, f, New Size(1000, 100), TextFormatFlags.NoPadding).Width + 10)
            Next
            w = Math.Min(Math.Max(w, 40), Math.Max(maxW, 60))
            If x + w > Width - 2 Then x = Math.Max(2, Width - 2 - w)
            Dim lh As Integer = f.Height + 2
            Dim h As Integer = lines.Count * lh + 4
            Using b As New SolidBrush(bg)
                g.FillRectangle(b, x, y, w, h)
            End Using
            g.DrawRectangle(Pens.DimGray, x, y, w, h)
            For i As Integer = 0 To lines.Count - 1
                If selected.Length > 0 AndAlso String.Equals(lines(i), selected, StringComparison.OrdinalIgnoreCase) Then
                    Using b As New SolidBrush(Color.FromArgb(0, 120, 215))
                        g.FillRectangle(b, x + 1, y + 2 + i * lh, w - 1, lh)
                    End Using
                    TextRenderer.DrawText(g, lines(i), f, New Rectangle(x + 4, y + 2 + i * lh, w - 6, lh), Color.White, TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPadding)
                Else
                    TextRenderer.DrawText(g, lines(i), f, New Rectangle(x + 4, y + 2 + i * lh, w - 6, lh), Color.Black, TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPadding)
                End If
            Next
            Return h
        End Function

        ''' <summary>Vẽ chữ trong ô: phông thật (px = pt × 4/3 × tỉ lệ), đậm/nghiêng/gạch, căn lề ngang dọc, thụt lề, xuống dòng, xoay chữ, thu nhỏ vừa ô; số quá rộng hiện ### như Excel; cắt tại viền ô.</summary>
        Private Shared Sub DrawCellText(g As Graphics, rc As Rectangle, label As String, fmt As PvFmt, isNum As Boolean, numCol As Color, s As Single, Optional fontOv As Color = Nothing, Optional ul As Boolean = False)
            Dim fs As FontStyle = FontStyle.Regular
            If ul Then fs = fs Or FontStyle.Underline
            Dim fcol As Color = Palette.Ink
            Dim sz As Single = 11
            Dim hal As String = ""
            Dim val As String = ""
            Dim wrap As Boolean = False
            Dim shrink As Boolean = False
            Dim rot As Integer = 0
            Dim indent As Integer = 0
            Dim fam As String = AppSettings.Current.FontName
            If fmt IsNot Nothing Then
                If fmt.Bold Then fs = fs Or FontStyle.Bold
                If fmt.Italic Then fs = fs Or FontStyle.Italic
                If fmt.Underline Then fs = fs Or FontStyle.Underline
                If fmt.Strike Then fs = fs Or FontStyle.Strikeout
                If Not fmt.FontColor.IsEmpty Then
                    fcol = fmt.FontColor
                ElseIf Not fmt.FillColor.IsEmpty Then
                    fcol = Color.Black
                End If
                sz = fmt.Size
                hal = fmt.HAlign
                val = fmt.VAlign
                wrap = fmt.Wrap
                shrink = fmt.Shrink
                rot = fmt.Rotation
                indent = fmt.Indent
                If fmt.FontName.Length > 0 Then fam = fmt.FontName
            End If
            ' màu của mã định dạng số ([Red]...) thắng màu chữ của ô, như Excel
            If Not fontOv.IsEmpty Then fcol = fontOv
            If Not numCol.IsEmpty Then fcol = numCol
            Dim px As Single = Math.Max(5.0F, sz * 4.0F / 3.0F * s)
            Dim pad As Integer = Math.Max(1, CInt(2 * Math.Min(1.0F, s)))
            Dim inner As New Rectangle(rc.X + pad, rc.Y + 1, Math.Max(1, rc.Width - pad * 2), Math.Max(1, rc.Height - 2))
            If indent > 0 AndAlso hal <> "center" Then
                Dim d As Integer = Math.Min(inner.Width - 1, CInt(indent * 9 * s))
                If hal = "right" Then
                    inner.Width -= d
                Else
                    inner.X += d
                    inner.Width -= d
                End If
            End If
            Dim saved As Drawing2D.GraphicsState = g.Save()
            g.SetClip(rc, Drawing2D.CombineMode.Intersect)
            Try
                Dim f As Font
                Try
                    f = New Font(fam, px, fs, GraphicsUnit.Pixel)
                Catch ex As ArgumentException
                    f = New Font(Loc.FontName, px, FontStyle.Regular, GraphicsUnit.Pixel)
                End Try
                Using f
                    Dim big As New Size(Integer.MaxValue \ 4, Integer.MaxValue \ 4)
                    Dim plain As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix
                    If rot <> 0 Then
                        DrawRotated(g, label, f, fcol, inner, rot)
                        Return
                    End If
                    If isNum AndAlso Not wrap Then
                        Dim w As Integer = TextRenderer.MeasureText(g, label, f, big, plain).Width
                        If w > inner.Width Then
                            If shrink Then
                                Dim cur As Single = px
                                While w > inner.Width AndAlso cur > 4
                                    cur -= 0.5F
                                    Dim f2 As New Font(f.FontFamily, cur, f.Style, GraphicsUnit.Pixel)
                                    w = TextRenderer.MeasureText(g, label, f2, big, plain).Width
                                    f2.Dispose()
                                End While
                                Dim f3 As New Font(f.FontFamily, cur, f.Style, GraphicsUnit.Pixel)
                                DrawLine(g, label, f3, fcol, inner, hal, val, isNum)
                                f3.Dispose()
                                Return
                            End If
                            Dim hw As Integer = Math.Max(1, TextRenderer.MeasureText(g, "#", f, big, plain).Width)
                            label = New String("#"c, Math.Max(1, inner.Width \ hw))
                        End If
                    ElseIf shrink AndAlso Not wrap Then
                        Dim w As Integer = TextRenderer.MeasureText(g, label, f, big, plain).Width
                        Dim cur As Single = px
                        While w > inner.Width AndAlso cur > 4
                            cur -= 0.5F
                            Dim f2 As New Font(f.FontFamily, cur, f.Style, GraphicsUnit.Pixel)
                            w = TextRenderer.MeasureText(g, label, f2, big, plain).Width
                            f2.Dispose()
                        End While
                        Dim f3 As New Font(f.FontFamily, cur, f.Style, GraphicsUnit.Pixel)
                        DrawLine(g, label, f3, fcol, inner, hal, val, isNum)
                        f3.Dispose()
                        Return
                    End If
                    If wrap Then
                        Dim fl As TextFormatFlags = plain Or TextFormatFlags.WordBreak Or TextFormatFlags.Top
                        fl = fl Or HFlag(hal, isNum)
                        Dim h As Integer = TextRenderer.MeasureText(g, label, f, New Size(inner.Width, big.Height), fl).Height
                        Dim y As Integer = inner.Y
                        If val = "center" Then
                            y = inner.Y + (inner.Height - h) \ 2
                        ElseIf val <> "top" Then
                            y = inner.Bottom - h
                        End If
                        TextRenderer.DrawText(g, label, f, New Rectangle(inner.X, y, inner.Width, Math.Max(h, 1)), fcol, fl)
                    Else
                        DrawLine(g, label, f, fcol, inner, hal, val, isNum)
                    End If
                End Using
            Finally
                g.Restore(saved)
            End Try
        End Sub

        Private Shared Function HFlag(hal As String, isNum As Boolean) As TextFormatFlags
            Select Case hal
                Case "center", "centerContinuous", "distributed" : Return TextFormatFlags.HorizontalCenter
                Case "right" : Return TextFormatFlags.Right
                Case "left" : Return TextFormatFlags.Left
            End Select
            Return If(isNum, TextFormatFlags.Right, TextFormatFlags.Left)
        End Function

        Private Shared Sub DrawLine(g As Graphics, label As String, f As Font, col As Color, inner As Rectangle, hal As String, val As String, isNum As Boolean)
            Dim fl As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine Or HFlag(hal, isNum)
            Select Case val
                Case "center" : fl = fl Or TextFormatFlags.VerticalCenter
                Case "top" : fl = fl Or TextFormatFlags.Top
                Case Else : fl = fl Or TextFormatFlags.Bottom
            End Select
            TextRenderer.DrawText(g, label, f, inner, col, fl)
        End Sub

        ''' <summary>textRotation của Excel: 1..90 xoay ngược chiều kim đồng hồ, 91..180 xoay thuận chiều (rot - 90), 255 xếp chữ dọc.</summary>
        Private Shared Sub DrawRotated(g As Graphics, label As String, f As Font, col As Color, inner As Rectangle, rot As Integer)
            Dim ang As Single = 0
            Dim t As String = label
            If rot = 255 Then
                t = String.Join(vbLf, label.ToCharArray().Select(Function(ch) ch.ToString()))
            ElseIf rot <= 90 Then
                ang = -rot
            ElseIf rot <= 180 Then
                ang = rot - 90
            End If
            Using sf As New StringFormat(StringFormatFlags.NoWrap), b As New SolidBrush(col)
                sf.Alignment = StringAlignment.Center
                sf.LineAlignment = StringAlignment.Center
                Dim st As Drawing2D.GraphicsState = g.Save()
                g.TranslateTransform(inner.X + inner.Width / 2.0F, inner.Y + inner.Height / 2.0F)
                g.RotateTransform(ang)
                g.DrawString(t, f, b, 0, 0, sf)
                g.Restore(st)
            End Using
        End Sub

        Private Shared Sub DrawBorders(g As Graphics, rc As Rectangle, f As PvFmt)
            For i As Integer = 0 To 3
                Dim st As String = f.BStyle(i)
                If String.IsNullOrEmpty(st) Then Continue For
                Dim w As Single = 1
                Dim dash As Drawing2D.DashStyle = Drawing2D.DashStyle.Solid
                Dim dbl As Boolean = False
                Select Case st
                    Case "medium" : w = 2
                    Case "thick" : w = 3
                    Case "double" : dbl = True
                    Case "dashed" : dash = Drawing2D.DashStyle.Dash
                    Case "mediumDashed" : w = 2 : dash = Drawing2D.DashStyle.Dash
                    Case "dotted", "hair" : dash = Drawing2D.DashStyle.Dot
                    Case "dashDot", "slantDashDot" : dash = Drawing2D.DashStyle.DashDot
                    Case "mediumDashDot" : w = 2 : dash = Drawing2D.DashStyle.DashDot
                    Case "dashDotDot" : dash = Drawing2D.DashStyle.DashDotDot
                    Case "mediumDashDotDot" : w = 2 : dash = Drawing2D.DashStyle.DashDotDot
                End Select
                Using p As New Pen(f.BColor(i), w)
                    p.DashStyle = dash
                    ' đường đôi: hai nét 1 px cách nhau 2 px, nằm hai phía của cạnh ô
                    Dim offs As Integer() = If(dbl, New Integer() {-1, 1}, New Integer() {0})
                    For Each o As Integer In offs
                        Select Case i
                            Case 0 : g.DrawLine(p, rc.Left + o, rc.Top, rc.Left + o, rc.Bottom)
                            Case 1 : g.DrawLine(p, rc.Right + o, rc.Top, rc.Right + o, rc.Bottom)
                            Case 2 : g.DrawLine(p, rc.Left, rc.Top + o, rc.Right, rc.Top + o)
                            Case 3 : g.DrawLine(p, rc.Left, rc.Bottom + o, rc.Right, rc.Bottom + o)
                        End Select
                    Next
                End Using
            Next
        End Sub
    End Class
    ''' <summary>Hình học của sheet: vị trí trái/trên của từng cột/hàng (px) tính từ độ rộng cột và chiều cao hàng thật của mục Định dạng; không có dữ liệu thì cột 64 px, hàng 20 px.</summary>
    Friend Class PvGeom
        Private Shared ReadOnly _approx As New PvGeom(Nothing)
        Private ReadOnly _f As PvSheetFmt
        Private ReadOnly _x As New List(Of Single) From {0.0F}
        Private ReadOnly _y As New List(Of Single) From {0.0F}

        Public Sub New(f As PvSheetFmt)
            _f = f
        End Sub

        Public Shared ReadOnly Property Approx As PvGeom
            Get
                Return _approx
            End Get
        End Property

        Public ReadOnly Property IsReal As Boolean
            Get
                Return _f IsNot Nothing
            End Get
        End Property

        Private Function ColW(c0 As Integer) As Single
            Return If(_f Is Nothing, 64.0F, _f.ColPx(c0 + 1))
        End Function

        Private Function RowH(r0 As Integer) As Single
            Return If(_f Is Nothing, 20.0F, _f.RowPx(r0 + 1))
        End Function

        ''' <summary>Mép trái (px) của cột c (đếm từ 0).</summary>
        Public Function X(c As Integer) As Single
            If c <= 0 Then Return 0
            If c > 16384 Then c = 16384
            While _x.Count <= c
                _x.Add(_x(_x.Count - 1) + ColW(_x.Count - 1))
            End While
            Return _x(c)
        End Function

        ''' <summary>Mép trên (px) của hàng r (đếm từ 0).</summary>
        Public Function Y(r As Integer) As Single
            If r <= 0 Then Return 0
            If r > 1048576 Then r = 1048576
            While _y.Count <= r
                _y.Add(_y(_y.Count - 1) + RowH(_y.Count - 1))
            End While
            Return _y(r)
        End Function

        Public Function ColAt(px As Single) As Integer
            Dim c As Integer = 0
            While c < 16383 AndAlso X(c + 1) <= px
                c += 1
            End While
            Return c
        End Function

        Public Function RowAt(px As Single) As Integer
            Dim r As Integer = 0
            While r < 1048575 AndAlso Y(r + 1) <= px
                r += 1
            End While
            Return r
        End Function
    End Class

    ''' <summary>Hình/đối tượng có vị trí theo neo ô (twoCellAnchor hoặc Anchor của VML), đổi sang px theo PvGeom (độ rộng cột/chiều cao hàng thật, nếu không có thì cột 64 px, hàng 20 px).</summary>
    Friend Class PvShape
        Public Name As String = ""
        Public Kind As String = ""
        Public Text As String = ""
        Public Rect As RectangleF
        Public Line As String = ""
        ''' <summary>Dáng và màu (từ dạng{...} của dòng Đối tượng); HasLook = False nếu dòng không có.</summary>
        Public HasLook As Boolean
        Public Prst As String = "rect"
        Public HasFill As Boolean
        Public FillCol As Color = Color.Empty
        Public HasLine As Boolean
        Public LineCol As Color = Color.Empty
        Public LineW As Single = 1
        Public Rot As Single
        Public FlipH As Boolean
        Public FlipV As Boolean
        Public TxBox As Boolean
        Public Bold As Boolean
        Public TextSz As Single
        Public TextCol As Color = Color.Empty
        ''' <summary>Tên macro gán cho nút/hình (drawing: macro; VML: FmlaMacro) và ô liên kết (FmlaLink).</summary>
        Public Macro As String = ""
        Public LinkCell As String = ""
        ''' <summary>Macro khác bên kia.</summary>
        Public MacroChanged As Boolean

        Public Const ColPx As Single = 64
        Public Const RowPx As Single = 20
        Private Const EmuPerPx As Double = 9525.0

        Private Shared ReadOnly DrawRx As New Regex("^Hình ""(.*?)"" \[(\w+)\]", RegexOptions.Compiled)
        Private Shared ReadOnly TwoRx As New Regex("([A-Z]{1,3})(\d+)\+(-?\d+),(-?\d+) → ([A-Z]{1,3})(\d+)\+(-?\d+),(-?\d+)", RegexOptions.Compiled)
        Private Shared ReadOnly VmlRx As New Regex("^Hình VML \[(\w+)\] Anchor=(-?\d+), (-?\d+), (-?\d+), (-?\d+), (-?\d+), (-?\d+), (-?\d+), (-?\d+)", RegexOptions.Compiled)
        Private Shared ReadOnly TextRx As New Regex("chữ ""(.*?)""", RegexOptions.Compiled)
        Private Shared ReadOnly MacroRx As New Regex("\] (?:[A-Za-z]+ )*?macro (\S+)", RegexOptions.Compiled)
        Private Shared ReadOnly FmlaMacroRx As New Regex("FmlaMacro=(\S+)", RegexOptions.Compiled)
        Private Shared ReadOnly FmlaLinkRx As New Regex("FmlaLink=(\S+)", RegexOptions.Compiled)
        Private Shared ReadOnly LookRx As New Regex("dạng\{([^}]*)\}", RegexOptions.Compiled)

        Private Shared Sub ParseLook(line As String, sh As PvShape)
            Dim m As Match = LookRx.Match(line)
            If Not m.Success Then Return
            sh.HasLook = True
            For Each tok As String In m.Groups(1).Value.Split(New String() {"; "}, StringSplitOptions.None)
                Dim v As Double
                If tok.StartsWith("prst=", StringComparison.Ordinal) Then
                    sh.Prst = tok.Substring(5)
                ElseIf tok.StartsWith("rot=", StringComparison.Ordinal) Then
                    If Double.TryParse(tok.Substring(4), NumberStyles.Float, CultureInfo.InvariantCulture, v) Then sh.Rot = CSng(v)
                ElseIf tok.StartsWith("lw=", StringComparison.Ordinal) Then
                    If Double.TryParse(tok.Substring(3), NumberStyles.Float, CultureInfo.InvariantCulture, v) Then sh.LineW = CSng(Math.Max(0.5, v / 9525.0))
                ElseIf tok.StartsWith("sz=", StringComparison.Ordinal) Then
                    If Double.TryParse(tok.Substring(3), NumberStyles.Float, CultureInfo.InvariantCulture, v) Then sh.TextSz = CSng(v)
                ElseIf tok = "flipH" Then
                    sh.FlipH = True
                ElseIf tok = "flipV" Then
                    sh.FlipV = True
                ElseIf tok = "txbox" Then
                    sh.TxBox = True
                ElseIf tok = "b" Then
                    sh.Bold = True
                ElseIf tok.StartsWith("fill(", StringComparison.Ordinal) Then
                    sh.FillCol = PvColors.Parse(tok.Substring(5, tok.Length - 6))
                    sh.HasFill = Not sh.FillCol.IsEmpty
                ElseIf tok.StartsWith("line(", StringComparison.Ordinal) Then
                    sh.LineCol = PvColors.Parse(tok.Substring(5, tok.Length - 6))
                    sh.HasLine = Not sh.LineCol.IsEmpty
                ElseIf tok.StartsWith("tc(", StringComparison.Ordinal) Then
                    sh.TextCol = PvColors.Parse(tok.Substring(3, tok.Length - 4))
                End If
            Next
        End Sub

        Public Shared Function TryParse(line As String, ByRef shape As PvShape, Optional geom As PvGeom = Nothing) As Boolean
            shape = Nothing
            If String.IsNullOrEmpty(line) Then Return False
            Dim gm As PvGeom = If(geom, PvGeom.Approx)
            Dim vm As Match = VmlRx.Match(line)
            If vm.Success Then
                Dim g As Integer() = Enumerable.Range(2, 8).Select(Function(i) CInt(vm.Groups(i).Value)).ToArray()
                ' Anchor VML: cột trái, lệch trái (px), hàng trên, lệch trên (px), cột phải, lệch phải, hàng dưới, lệch dưới (cột/hàng tính từ 0)
                Dim x1 As Single = gm.X(g(0)) + g(1)
                Dim y1 As Single = gm.Y(g(2)) + g(3)
                Dim x2 As Single = gm.X(g(4)) + g(5)
                Dim y2 As Single = gm.Y(g(6)) + g(7)
                shape = New PvShape With {.Kind = "VML " & vm.Groups(1).Value, .Name = "VML " & vm.Groups(1).Value, .Line = line,
                                          .Rect = New RectangleF(x1, y1, Math.Max(4, x2 - x1), Math.Max(4, y2 - y1))}
                Dim tv As Match = TextRx.Match(line)
                If tv.Success Then shape.Text = tv.Groups(1).Value
                Dim fm As Match = FmlaMacroRx.Match(line)
                If fm.Success Then shape.Macro = fm.Groups(1).Value
                Dim fk As Match = FmlaLinkRx.Match(line)
                If fk.Success Then shape.LinkCell = fk.Groups(1).Value
                Return True
            End If
            Dim dm As Match = DrawRx.Match(line)
            Dim tm As Match = TwoRx.Match(line)
            If dm.Success AndAlso tm.Success Then
                Dim x1 As Single = gm.X(PvSheetFmt.ColNum(tm.Groups(1).Value) - 1) + CSng(CDbl(tm.Groups(3).Value) / EmuPerPx)
                Dim y1 As Single = gm.Y(CInt(tm.Groups(2).Value) - 1) + CSng(CDbl(tm.Groups(4).Value) / EmuPerPx)
                Dim x2 As Single = gm.X(PvSheetFmt.ColNum(tm.Groups(5).Value) - 1) + CSng(CDbl(tm.Groups(7).Value) / EmuPerPx)
                Dim y2 As Single = gm.Y(CInt(tm.Groups(6).Value) - 1) + CSng(CDbl(tm.Groups(8).Value) / EmuPerPx)
                shape = New PvShape With {.Name = dm.Groups(1).Value, .Kind = dm.Groups(2).Value, .Line = line,
                                          .Rect = New RectangleF(Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(4, Math.Abs(x2 - x1)), Math.Max(4, Math.Abs(y2 - y1)))}
                Dim tt As Match = TextRx.Match(line)
                If tt.Success Then shape.Text = tt.Groups(1).Value
                Dim mm As Match = MacroRx.Match(line)
                If mm.Success Then shape.Macro = mm.Groups(1).Value
                ParseLook(line, shape)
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
        Public FocusShape As PvShape
        Public PeerFocus As PvShape
        Public Others As List(Of PvShape)
        ''' <summary>Các hình khác trong cùng khối khác biệt (vẽ như FocusShape / PeerFocus).</summary>
        Public Extra As List(Of PvShape)
        Public PeerExtra As List(Of PvShape)
        ''' <summary>Vùng cần hiển thị (px sheet), do form tính từ cả hai bên để hai khung cùng khung nhìn.</summary>
        Public View As RectangleF
        ''' <summary>Hình học cột/hàng dùng vẽ lưới (Nothing thì cột 64 px, hàng 20 px).</summary>
        Public Geom As PvGeom
        ''' <summary>Hệ số zoom của người dùng (v1.55.0): nới trần tỉ lệ vẽ; khung bọc PvZoomHost làm to khung vẽ.</summary>
        Public UserZoom As Single = 1.0F

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            BackColor = Palette.Surface
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.Clear(Palette.Surface)
            If View.Width <= 0 OrElse View.Height <= 0 Then Return
            Dim s As Single = Math.Min((Width - 44) / View.Width, (Height - 26) / View.Height)
            s = Math.Min(s, 3.0F * Math.Max(1.0F, UserZoom))
            Dim ox As Integer = 40
            Dim oy As Integer = 22
            Dim gm As PvGeom = If(Geom, PvGeom.Approx)
            Using grid As New Pen(Palette.RowLine)
                Using hf As New Font(Loc.FontName, 8.0F)
                    Dim c0 As Integer = gm.ColAt(View.X)
                    Dim c1 As Integer = gm.ColAt(View.Right) + 1
                    Dim r0 As Integer = gm.RowAt(View.Y)
                    Dim r1 As Integer = gm.RowAt(View.Bottom) + 1
                    Dim lastX As Integer = -100000
                    For c As Integer = c0 To c1
                        Dim x As Integer = ox + CInt((gm.X(c) - View.X) * s)
                        If x >= ox AndAlso x <= Width Then g.DrawLine(grid, x, oy, x, Height)
                        Dim wpx As Integer = CInt((gm.X(c + 1) - gm.X(c)) * s)
                        Dim lx As Integer = Math.Max(x, ox)
                        If wpx >= 3 AndAlso lx - lastX >= 24 AndAlso lx < Width Then
                            TextRenderer.DrawText(g, PvSheetFmt.ColName(c + 1), hf, New Rectangle(lx, 2, Math.Max(10, wpx), 18), Palette.Muted, TextFormatFlags.Left Or TextFormatFlags.NoPadding)
                            lastX = lx
                        End If
                    Next
                    Dim lastY As Integer = -100000
                    For r As Integer = r0 To r1
                        Dim y As Integer = oy + CInt((gm.Y(r) - View.Y) * s)
                        If y >= oy AndAlso y <= Height Then g.DrawLine(grid, ox, y, Width, y)
                        Dim hpx As Integer = CInt((gm.Y(r + 1) - gm.Y(r)) * s)
                        Dim ly As Integer = Math.Max(y, oy)
                        If hpx >= 3 AndAlso ly - lastY >= 12 AndAlso ly < Height Then
                            TextRenderer.DrawText(g, (r + 1).ToString(), hf, New Rectangle(0, ly, ox - 4, Math.Max(10, hpx)), Palette.Muted, TextFormatFlags.Right Or TextFormatFlags.NoPadding)
                            lastY = ly
                        End If
                    Next
                End Using
            End Using
            Using f As New Font(Loc.FontName, 8.5F)
                If Others IsNot Nothing Then
                    For Each o As PvShape In Others
                        Dim rc As Rectangle = ToPx2(o.Rect, s, ox, oy)
                        If Not rc.IntersectsWith(New Rectangle(ox, oy, Width, Height)) Then Continue For
                        If Not PvDraw.DrawShapeLook(g, o, rc, s) Then
                            Using p As New Pen(Palette.PaneGutter, 1)
                                g.DrawRectangle(p, rc)
                            End Using
                        End If
                        DrawBadge(g, f, o, rc)
                    Next
                End If
                Dim fl As New List(Of PvShape)
                If FocusShape IsNot Nothing Then fl.Add(FocusShape)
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

        ''' <summary>Nhãn macro gán cho nút/hình, dưới hình: tam giác ▶ + tên macro (+ ô liên kết); xanh dương nếu khác bên kia.</summary>
        Private Sub DrawBadge(g As Graphics, f As Font, sh As PvShape, rc As Rectangle)
            If sh.Macro.Length = 0 AndAlso sh.LinkCell.Length = 0 Then Return
            Dim txt As String = If(sh.Macro.Length > 0, sh.Macro, "")
            If sh.LinkCell.Length > 0 Then txt &= If(txt.Length > 0, "  ·  ", "") & Loc.T("liên kết ô") & " " & sh.LinkCell
            Dim fl As TextFormatFlags = TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding
            Dim tw As Integer = TextRenderer.MeasureText(g, txt & "|", f, New Size(1000, 100), fl).Width - TextRenderer.MeasureText(g, "|", f, New Size(1000, 100), fl).Width
            Dim w As Integer = tw + 22
            Dim h As Integer = f.Height + 4
            Dim x As Integer = Math.Max(2, rc.X)
            Dim y As Integer = rc.Bottom + 3
            If y + h > Height - 2 Then y = Math.Max(0, rc.Y - h - 3)
            Dim bg As Color = If(sh.MacroChanged, ColorTranslator.FromHtml("#DCEBFB"), ColorTranslator.FromHtml("#FFF3D6"))
            Dim bd As Color = If(sh.MacroChanged, ColorTranslator.FromHtml("#1B6FD1"), ColorTranslator.FromHtml("#E0A030"))
            Using b As New SolidBrush(bg)
                g.FillRectangle(b, x, y, w, h)
            End Using
            Using p As New Pen(bd, 1)
                g.DrawRectangle(p, x, y, w, h)
            End Using
            Using b As New SolidBrush(bd)
                g.FillPolygon(b, New Point() {New Point(x + 5, y + 4), New Point(x + 5, y + h - 4), New Point(x + 13, y + h \ 2)})
            End Using
            TextRenderer.DrawText(g, txt, f, New Rectangle(x + 17, y, tw + 4, h), Palette.Ink, fl)
        End Sub

        Private Sub DrawShape(g As Graphics, f As Font, sh As PvShape, s As Single, ox As Integer, oy As Integer, mode As Integer, col As Color, dash As Boolean)
            Dim rc As Rectangle = ToPx2(sh.Rect, s, ox, oy)
            If Not dash Then DrawBadge(g, f, sh, rc)
            If Not dash AndAlso PvDraw.DrawShapeLook(g, sh, rc, s) Then
                If mode <> 0 Then
                    Using p As New Pen(col, 2)
                        g.DrawRectangle(p, rc.X - 2, rc.Y - 2, rc.Width + 3, rc.Height + 3)
                    End Using
                End If
                Return
            End If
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
