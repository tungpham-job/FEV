Imports System.Drawing
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions

Namespace Core

    ''' <summary>Một giá trị của đối tượng bản vẽ: chuỗi, hoặc dãy số (so theo sai số). Axis: 1 = hoành độ, 2 = tung độ (dùng khi căn lại bản vẽ bị dời).</summary>
    Friend NotInheritable Class DwgField
        Public Name As String
        Public Text As String
        Public Nums As Double()
        Public Axes As Integer()
        ''' <summary>Trường này là thuộc tính của block.</summary>
        Public IsAttr As Boolean
    End Class

    ''' <summary>Một đối tượng trong model space đã đọc từ DXF.</summary>
    Friend NotInheritable Class DwgEntity
        Public Kind As String = ""
        Public Block As String = ""
        Public Layer As String = ""
        Public Handle As String = ""
        ''' <summary>Ký hiệu thiết bị từ thuộc tính block (PARTS, DEVICE, DEVICE1, DEVICE2), rỗng nếu không có.</summary>
        Public DeviceKey As String = ""
        ' Định dạng: chỉ so khi bật mục "Định dạng"
        Public Color As String = ""
        Public LineType As String = ""
        Public Weight As String = ""
        Public Font As String = ""
        ''' <summary>Mã băm định dạng của các đối tượng bên trong block.</summary>
        Public BlockFormat As String = ""
        Public X As Double
        Public Y As Double
        Public ReadOnly Fields As New List(Of DwgField)()
        ''' <summary>Nét vẽ để hiện hình.</summary>
        Public ReadOnly Prims As New List(Of DwgPrim)()
        ''' <summary>Lớp của đối tượng đang tắt hoặc đóng băng.</summary>
        Public Hidden As Boolean
        ''' <summary>Block khung tên (có thuộc tính TITLE...).</summary>
        Public IsTitle As Boolean
    End Class

    ''' <summary>Đọc file DXF (ASCII, UTF-8 từ bản AutoCAD 2007 trở lên) do CAD lưu ra: chỉ lấy đối tượng model space và định nghĩa block.</summary>
    Friend NotInheritable Class DxfReader
        Private Sub New()
        End Sub

        Private NotInheritable Class Raw
            Public Type As String = ""
            Public ReadOnly Codes As New List(Of KeyValuePair(Of Integer, String))()
            Public ReadOnly Attribs As New List(Of Raw)()

            Public Function Str(code As Integer) As String
                For Each p In Codes
                    If p.Key = code Then Return p.Value
                Next
                Return ""
            End Function

            Public Function Num(code As Integer, Optional def As Double = 0) As Double
                Dim s As String = Str(code)
                Dim v As Double
                Return If(s.Length > 0 AndAlso Double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, v), v, def)
            End Function

            Public Function AllNums(code As Integer) As List(Of Double)
                Dim r As New List(Of Double)()
                For Each p In Codes
                    Dim v As Double
                    If p.Key = code AndAlso Double.TryParse(p.Value, NumberStyles.Float, CultureInfo.InvariantCulture, v) Then r.Add(v)
                Next
                Return r
            End Function
        End Class

        Private Shared ReadOnly StampSuffix As New Regex("_\d{14}$", RegexOptions.Compiled)

        ''' <summary>Tên block dùng để so: bỏ mốc thời gian cuối tên (tool vẽ lại đặt tên mới mỗi lần), block ẩn danh gộp chung.</summary>
        Friend Shared Function NormalizeBlockName(name As String) As String
            If name.StartsWith("*", StringComparison.Ordinal) AndAlso name.Length > 1 Then Return name.Substring(0, 2)
            Return StampSuffix.Replace(name, "")
        End Function

        Private NotInheritable Class Drawing
            Public ReadOnly Model As New List(Of Raw)()
            Public ReadOnly Blocks As New Dictionary(Of String, List(Of Raw))(StringComparer.OrdinalIgnoreCase)
            Public ReadOnly Bases As New Dictionary(Of String, Tuple(Of Double, Double))(StringComparer.OrdinalIgnoreCase)
            Public ReadOnly HiddenLayers As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            ''' <summary>Kiểu chữ: tên → file font.</summary>
            Public ReadOnly Fonts As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        End Class

        Public Shared Function Read(path As String) As List(Of DwgEntity)
            Dim dr As New Drawing()
            Parse(path, dr)
            Dim model As List(Of Raw) = dr.Model
            Dim blocks As Dictionary(Of String, List(Of Raw)) = dr.Blocks

            Dim hashes As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            Dim formats As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            Dim result As New List(Of DwgEntity)()
            For Each r As Raw In model
                If r.Num(67) = 1 Then Continue For
                Dim e As DwgEntity = ToEntity(r, dr)
                If r.Type = "INSERT" Then
                    e.BlockFormat = BlockHash(r.Str(2), dr, formats, 0, True)
                    Dim h As String = BlockHash(r.Str(2), dr, hashes, 0, False)
                    If h.Length > 0 Then e.Fields.Add(Txt("Nội dung block", h))
                    e.IsTitle = r.Attribs.Any(Function(a) a.Str(2).StartsWith("TITLE", StringComparison.OrdinalIgnoreCase))
                End If
                e.Hidden = dr.HiddenLayers.Contains(e.Layer)
                Draw(r, DwgXf.Identity, dr, e.Layer, e.Prims, 0)
                result.Add(e)
            Next
            Return result
        End Function

        Private Shared Sub Parse(path As String, dr As Drawing)
            Dim model As List(Of Raw) = dr.Model
            Dim blocks As Dictionary(Of String, List(Of Raw)) = dr.Blocks
            Dim section As String = ""
            Dim cur As Raw = Nothing
            Dim block As List(Of Raw) = Nothing
            Dim lastInsert As Raw = Nothing
            Using rd As New StreamReader(path, Encoding.UTF8)
                Do
                    Dim codeLine As String = rd.ReadLine()
                    Dim value As String = rd.ReadLine()
                    If codeLine Is Nothing OrElse value Is Nothing Then Exit Do
                    Dim code As Integer
                    If Not Integer.TryParse(codeLine.Trim(), code) Then Throw New InvalidDataException("DXF không đúng định dạng (chỉ đọc DXF dạng chữ)")
                    If code <> 0 Then
                        If cur IsNot Nothing Then cur.Codes.Add(New KeyValuePair(Of Integer, String)(code, value))
                        Continue Do
                    End If

                    ' Gặp mã 0: đối tượng trước đã đủ
                    If cur IsNot Nothing Then
                        If section = "BLOCKS" Then
                            If cur.Type = "BLOCK" Then
                                block = New List(Of Raw)()
                                blocks(cur.Str(2)) = block
                                dr.Bases(cur.Str(2)) = Tuple.Create(cur.Num(10), cur.Num(20))
                            ElseIf cur.Type <> "ENDBLK" AndAlso block IsNot Nothing Then
                                block.Add(cur)
                            End If
                        ElseIf section = "TABLES" Then
                            If cur.Type = "STYLE" Then dr.Fonts(PlainText(cur.Str(2))) = PlainText(cur.Str(3))
                            ' Lớp tắt (màu âm) hoặc đóng băng (cờ 1)
                            If cur.Type = "LAYER" AndAlso (cur.Num(62) < 0 OrElse (CInt(cur.Num(70)) And 1) <> 0) Then dr.HiddenLayers.Add(PlainText(cur.Str(2)))
                        ElseIf section = "ENTITIES" Then
                            If cur.Type = "ATTRIB" AndAlso lastInsert IsNot Nothing Then
                                lastInsert.Attribs.Add(cur)
                            ElseIf cur.Type <> "SEQEND" AndAlso cur.Type <> "VERTEX" Then
                                model.Add(cur)
                                lastInsert = If(cur.Type = "INSERT", cur, Nothing)
                            ElseIf cur.Type = "VERTEX" AndAlso model.Count > 0 Then
                                ' Polyline kiểu cũ: gộp đỉnh vào đối tượng POLYLINE đứng trước
                                Dim pl As Raw = model(model.Count - 1)
                                pl.Codes.Add(New KeyValuePair(Of Integer, String)(1010, cur.Str(10)))
                                pl.Codes.Add(New KeyValuePair(Of Integer, String)(1020, cur.Str(20)))
                            End If
                        End If
                        cur = Nothing
                    End If

                    value = value.Trim()
                    If value = "SECTION" Then
                        rd.ReadLine()
                        section = If(rd.ReadLine(), "").Trim()
                    ElseIf value = "ENDSEC" OrElse value = "EOF" Then
                        section = ""
                    Else
                        cur = New Raw() With {.Type = value}
                    End If
                Loop
            End Using
        End Sub

        ' ---- Nét vẽ để hiện hình ----
        Private Shared Sub Draw(r As Raw, m As DwgXf, dr As Drawing, insertLayer As String, into As List(Of DwgPrim), depth As Integer)
            If depth > 8 OrElse into.Count > 20000 Then Return
            Dim layer As String = PlainText(r.Str(8))
            If depth > 0 AndAlso layer <> "0" AndAlso dr.HiddenLayers.Contains(layer) Then Return
            ' Đối tượng lật theo trục Z (hướng đùn -1): hoành độ trong hệ riêng bị đảo dấu
            If r.Num(230, 1) < 0 AndAlso r.Type <> "LINE" AndAlso r.Type <> "DIMENSION" AndAlso r.Type <> "MTEXT" Then
                m = m.Compose(New DwgXf With {.A = -1, .D = 1})
            End If
            Select Case r.Type
                Case "LINE"
                    AddPath(into, m, False, r.Num(10), r.Num(20), r.Num(11), r.Num(21))
                Case "CIRCLE"
                    AddArc(into, m, r.Num(10), r.Num(20), r.Num(40), 0, 360)
                Case "ARC"
                    Dim a0 As Double = r.Num(50), a1 As Double = r.Num(51)
                    If a1 <= a0 Then a1 += 360
                    AddArc(into, m, r.Num(10), r.Num(20), r.Num(40), a0, a1)
                Case "LWPOLYLINE", "POLYLINE"
                    DrawPoly(r, m, into)
                Case "TEXT", "ATTRIB", "ATTDEF"
                    If r.Type = "ATTRIB" AndAlso (CInt(r.Num(70)) And 1) <> 0 Then Return
                    Dim h As Integer = CInt(r.Num(72))
                    Dim v As Integer = CInt(r.Num(If(r.Type = "TEXT", 73, 74)))
                    ' 3 = Aligned, 5 = Fit: chữ nằm giữa điểm đầu (10) và điểm cuối (11)
                    If h = 3 OrElse h = 5 Then
                        AddFitText(into, m, r, h = 3)
                    Else
                        Dim aligned As Boolean = h <> 0 OrElse v <> 0
                        AddText(into, m, PlainText(r.Str(1)), If(aligned, r.Num(11), r.Num(10)), If(aligned, r.Num(21), r.Num(20)),
                                r.Num(40), r.Num(50), If(h = 1 OrElse h = 4, 1, If(h = 2, 2, 0)), If(v = 2 OrElse h = 4, 1, If(v = 3, 2, 0)), r.Num(41, 1))
                    End If
                Case "MTEXT"
                    Dim sb As New StringBuilder()
                    For Each p In r.Codes
                        If p.Key = 3 Then sb.Append(p.Value)
                    Next
                    sb.Append(r.Str(1))
                    Dim at As Integer = CInt(r.Num(71, 1))
                    Dim ang As Double = r.Num(50)
                    If r.Str(11).Length > 0 Then ang = Math.Atan2(r.Num(21), r.Num(11)) * 180 / Math.PI
                    Dim lines As String() = sb.ToString().Split({"\P"}, StringSplitOptions.None)
                    Dim th As Double = r.Num(40)
                    Dim rad As Double = ang * Math.PI / 180
                    Dim valign As Integer = If(at <= 3, 2, If(at <= 6, 1, 0))
                    For i As Integer = 0 To lines.Length - 1
                        Dim off As Double = (i - If(valign = 2, 0, If(valign = 1, (lines.Length - 1) / 2.0, lines.Length - 1))) * th * 1.6
                        AddText(into, m, PlainText(lines(i)), r.Num(10) + Math.Sin(rad) * off, r.Num(20) - Math.Cos(rad) * off, th, ang, (at - 1) Mod 3, valign)
                    Next
                Case "INSERT"
                    Dim name As String = r.Str(2)
                    Dim content As List(Of Raw) = Nothing
                    If dr.Blocks.TryGetValue(name, content) Then
                        Dim b As Tuple(Of Double, Double) = Nothing
                        If Not dr.Bases.TryGetValue(name, b) Then b = Tuple.Create(0.0, 0.0)
                        Dim inner As DwgXf = m.Compose(DwgXf.Insert(r.Num(10), r.Num(20), r.Num(41, 1), r.Num(42, 1), r.Num(50), b.Item1, b.Item2))
                        For Each c As Raw In content
                            If c.Type <> "ATTDEF" Then Draw(c, inner, dr, insertLayer, into, depth + 1)
                        Next
                    End If
                    For Each a As Raw In r.Attribs
                        Draw(a, DwgXf.Identity, dr, insertLayer, into, depth + 1)
                    Next
                Case "DIMENSION"
                    Dim content As List(Of Raw) = Nothing
                    If dr.Blocks.TryGetValue(r.Str(2), content) Then
                        For Each c As Raw In content
                            If c.Type <> "POINT" Then Draw(c, m, dr, insertLayer, into, depth + 1)
                        Next
                    End If
                Case "LEADER"
                    Dim xs = r.AllNums(10), ys = r.AllNums(20)
                    Dim pts(Math.Max(0, Math.Min(xs.Count, ys.Count) - 1)) As PointF
                    For i As Integer = 0 To Math.Min(xs.Count, ys.Count) - 1
                        pts(i) = m.Apply(xs(i), ys(i))
                    Next
                    If pts.Length > 1 Then into.Add(New DwgPrim With {.Points = pts})
                Case "SOLID"
                    into.Add(New DwgPrim With {.Fill = True, .Points = {m.Apply(r.Num(10), r.Num(20)), m.Apply(r.Num(11), r.Num(21)),
                                                                        m.Apply(r.Num(13), r.Num(23)), m.Apply(r.Num(12), r.Num(22))}})
                Case "ELLIPSE"
                    Dim cx As Double = r.Num(10), cy As Double = r.Num(20), mx As Double = r.Num(11), my_ As Double = r.Num(21), k As Double = r.Num(40, 1)
                    Dim t0 As Double = r.Num(41), t1 As Double = r.Num(42, Math.PI * 2)
                    If t1 <= t0 Then t1 += Math.PI * 2
                    Dim pts(48) As PointF
                    For i As Integer = 0 To 48
                        Dim u As Double = t0 + (t1 - t0) * i / 48
                        pts(i) = m.Apply(cx + mx * Math.Cos(u) - my_ * k * Math.Sin(u), cy + my_ * Math.Cos(u) + mx * k * Math.Sin(u))
                    Next
                    into.Add(New DwgPrim With {.Points = pts})
            End Select
        End Sub

        Private Shared Sub AddPath(into As List(Of DwgPrim), m As DwgXf, fill As Boolean, ParamArray xy As Double())
            Dim pts(xy.Length \ 2 - 1) As PointF
            For i As Integer = 0 To pts.Length - 1
                pts(i) = m.Apply(xy(2 * i), xy(2 * i + 1))
            Next
            into.Add(New DwgPrim With {.Points = pts, .Fill = fill})
        End Sub

        Private Shared Sub AddArc(into As List(Of DwgPrim), m As DwgXf, cx As Double, cy As Double, radius As Double, a0 As Double, a1 As Double)
            Dim n As Integer = Math.Max(4, CInt(Math.Ceiling((a1 - a0) / 7.5)))
            Dim pts(n) As PointF
            For i As Integer = 0 To n
                Dim a As Double = (a0 + (a1 - a0) * i / n) * Math.PI / 180
                pts(i) = m.Apply(cx + radius * Math.Cos(a), cy + radius * Math.Sin(a))
            Next
            into.Add(New DwgPrim With {.Points = pts})
        End Sub

        ' Polyline có đoạn cong (bulge = tan của 1/4 góc ôm)
        Private Shared Sub DrawPoly(r As Raw, m As DwgXf, into As List(Of DwgPrim))
            Dim xs As New List(Of Double)(), ys As New List(Of Double)(), bs As New List(Of Double)()
            Vertices(r, xs, ys, bs)
            Dim count As Integer = Math.Min(xs.Count, ys.Count)
            If count < 2 Then Return
            Dim closed As Boolean = (CInt(r.Num(70)) And 1) <> 0
            Dim pts As New List(Of PointF) From {m.Apply(xs(0), ys(0))}
            For i As Integer = 0 To If(closed, count - 1, count - 2)
                Dim j As Integer = (i + 1) Mod count
                Dim b As Double = bs(i)
                Dim dx As Double = xs(j) - xs(i), dy As Double = ys(j) - ys(i)
                If Math.Abs(b) > 0.000001 AndAlso dx * dx + dy * dy > 0 Then
                    Dim k As Double = (1 - b * b) / (4 * b)
                    Dim cx As Double = (xs(i) + xs(j)) / 2 - dy * k
                    Dim cy As Double = (ys(i) + ys(j)) / 2 + dx * k
                    Dim radius As Double = Math.Sqrt((xs(i) - cx) ^ 2 + (ys(i) - cy) ^ 2)
                    Dim a0 As Double = Math.Atan2(ys(i) - cy, xs(i) - cx)
                    Dim sweep As Double = 4 * Math.Atan(b)
                    Dim n As Integer = Math.Max(2, CInt(Math.Abs(sweep) * 8))
                    For s As Integer = 1 To n - 1
                        Dim a As Double = a0 + sweep * s / n
                        pts.Add(m.Apply(cx + radius * Math.Cos(a), cy + radius * Math.Sin(a)))
                    Next
                End If
                pts.Add(m.Apply(xs(j), ys(j)))
            Next
            into.Add(New DwgPrim With {.Points = pts.ToArray()})
        End Sub

        ' Đỉnh và độ cong của polyline (mỗi đỉnh một giá trị cong)
        Private Shared Sub Vertices(r As Raw, xs As List(Of Double), ys As List(Of Double), bs As List(Of Double))
            Dim xc As Integer = If(r.Type = "POLYLINE", 1010, 10)
            For Each p In r.Codes
                Dim v As Double
                If Not Double.TryParse(p.Value, NumberStyles.Float, CultureInfo.InvariantCulture, v) Then Continue For
                If p.Key = xc Then
                    xs.Add(v) : bs.Add(0)
                ElseIf p.Key = xc + 10 Then
                    ys.Add(v)
                ElseIf p.Key = 42 AndAlso bs.Count > 0 Then
                    bs(bs.Count - 1) = v
                End If
            Next
            Dim n As Integer = Math.Min(xs.Count, ys.Count)
            If xs.Count > n Then xs.RemoveRange(n, xs.Count - n) : bs.RemoveRange(n, bs.Count - n)
            If ys.Count > n Then ys.RemoveRange(n, ys.Count - n)
        End Sub

        ' Cùng một hình dù vẽ từ đầu nào: polyline hở bắt đầu từ đầu "nhỏ" hơn; polyline kín chọn dãy nhỏ nhất trong mọi điểm bắt đầu và hai chiều
        Private Shared Sub Canonical(xs As List(Of Double), ys As List(Of Double), bs As List(Of Double), closed As Boolean)
            Dim n As Integer = xs.Count
            If n < 2 Then Return
            If Not closed Then bs(n - 1) = 0
            Dim best As List(Of Double) = Nothing
            For Each reversed As Boolean In {False, True}
                For start As Integer = 0 To If(closed, Math.Min(n, 2000) - 1, 0)
                    Dim seq As New List(Of Double)(n * 3)
                    For k As Integer = 0 To n - 1
                        Dim i As Integer = If(closed, (start + k) Mod n, k)
                        Dim v As Integer = If(reversed, n - 1 - i, i)
                        Dim bulge As Double = If(reversed, -bs(((n - 2 - i) Mod n + n) Mod n), bs(i))
                        If Not closed AndAlso k = n - 1 Then bulge = 0
                        seq.Add(Math.Round(xs(v), 4)) : seq.Add(Math.Round(ys(v), 4)) : seq.Add(Math.Round(bulge, 6) + 0.0)
                        ' Dãy đang xét đã lớn hơn dãy tốt nhất thì bỏ sớm
                        If closed AndAlso best IsNot Nothing AndAlso k < 2 AndAlso Compare(seq, best) > 0 Then Exit For
                    Next
                    If seq.Count = n * 3 AndAlso (best Is Nothing OrElse Compare(seq, best) < 0) Then best = seq
                Next
            Next
            For k As Integer = 0 To n - 1
                xs(k) = best(3 * k) : ys(k) = best(3 * k + 1) : bs(k) = best(3 * k + 2)
            Next
        End Sub

        Private Shared Function Compare(a As List(Of Double), b As List(Of Double)) As Integer
            For i As Integer = 0 To Math.Min(a.Count, b.Count) - 1
                If a(i) <> b(i) Then Return a(i).CompareTo(b(i))
            Next
            Return 0
        End Function

        Private Shared Sub AddText(into As List(Of DwgPrim), m As DwgXf, text As String, x As Double, y As Double, height As Double,
                                   angle As Double, halign As Integer, valign As Integer, Optional widthFactor As Double = 1)
            If text.Length = 0 Then Return
            into.Add(New DwgPrim With {.Text = text, .Points = {m.Apply(x, y)}, .Height = CSng(height * m.Scale),
                                       .Angle = CSng(angle + m.Rotation), .HAlign = halign, .VAlign = valign,
                                       .WidthFactor = CSng(If(widthFactor > 0, widthFactor, 1))})
        End Sub

        ' Góc và chiều dài lấy theo hai điểm sau khi đã biến đổi (đúng cả khi block bị xoay, co giãn)
        Private Shared Sub AddFitText(into As List(Of DwgPrim), m As DwgXf, r As Raw, uniform As Boolean)
            Dim text As String = PlainRaw(r.Str(1))
            If text.Trim().Length = 0 Then Return
            Dim p0 As PointF = m.Apply(r.Num(10), r.Num(20)), p1 As PointF = m.Apply(r.Num(11), r.Num(21))
            ' Block bị lật: đổi hai đầu để chữ không lộn ngược
            If m.A * m.D - m.B * m.C < 0 Then
                Dim t As PointF = p0 : p0 = p1 : p1 = t
            End If
            Dim dx As Double = p1.X - p0.X, dy As Double = p1.Y - p0.Y
            into.Add(New DwgPrim With {.Text = text, .Points = {p0}, .Height = CSng(r.Num(40) * m.Scale),
                                       .Angle = CSng(Math.Atan2(dy, dx) * 180 / Math.PI), .FitWidth = CSng(Math.Sqrt(dx * dx + dy * dy)), .Uniform = uniform})
        End Sub

        ' Mã băm nội dung block (không gồm handle): block giữ tên và vị trí nhưng bên trong bị sửa vẫn nhận ra
        Private Shared Function BlockHash(name As String, dr As Drawing, done As Dictionary(Of String, String), depth As Integer, format As Boolean) As String
            Dim blocks As Dictionary(Of String, List(Of Raw)) = dr.Blocks
            Dim h As String = Nothing
            If done.TryGetValue(name, h) Then Return h
            Dim content As List(Of Raw) = Nothing
            If depth > 8 OrElse Not blocks.TryGetValue(name, content) Then Return ""
            done(name) = ""
            Dim lines As New List(Of String)()
            For Each r As Raw In content
                If r.Type = "ATTDEF" Then Continue For
                Dim e As DwgEntity = ToEntity(r, dr)
                Dim sb As StringBuilder = New StringBuilder(e.Kind).Append("|"c).Append(e.Block).Append("|"c).Append(e.Layer)
                If format Then sb.Append("|"c).Append(e.Color).Append("|"c).Append(e.LineType).Append("|"c).Append(e.Weight).Append("|"c).Append(e.Font)
                For Each f As DwgField In If(format, New List(Of DwgField)(), e.Fields)
                    sb.Append("|"c)
                    If f.Nums Is Nothing Then
                        sb.Append(f.Text)
                    Else
                        For Each n As Double In f.Nums
                            sb.Append(Math.Round(n, 1).ToString("0.#", CultureInfo.InvariantCulture)).Append(","c)
                        Next
                    End If
                Next
                If r.Type = "INSERT" Then sb.Append("|"c).Append(BlockHash(r.Str(2), dr, done, depth + 1, format))
                lines.Add(sb.ToString())
            Next
            lines.Sort(StringComparer.Ordinal)
            ' FNV-1a: cần ổn định giữa hai lần đọc, chỉ để phát hiện khác nhau
            Dim hash As ULong = 14695981039346656037UL
            For Each line As String In lines
                For Each ch As Char In line
                    hash = hash Xor CULng(AscW(ch) And &HFFFF)
                    hash = MulMod(hash, 1099511628211UL)
                Next
            Next
            h = hash.ToString("X16")
            done(name) = h
            Return h
        End Function

        ' Nhân modulo 2^64 (VB kiểm tra tràn số nên tách từng nửa 32 bit)
        Private Shared Function MulMod(a As ULong, b As ULong) As ULong
            Dim al As ULong = a And &HFFFFFFFFUL, ah As ULong = a >> 32
            Dim bl As ULong = b And &HFFFFFFFFUL, bh As ULong = b >> 32
            Dim low As ULong = al * bl
            Dim mid As ULong = ((al * bh) And &HFFFFFFFFUL) + ((ah * bl) And &HFFFFFFFFUL) + (low >> 32)
            Return ((mid And &HFFFFFFFFUL) << 32) Or (low And &HFFFFFFFFUL)
        End Function

        Private Shared Function Txt(name As String, value As String) As DwgField
            Return New DwgField With {.Name = name, .Text = value}
        End Function

        Private Shared Function Num(name As String, ParamArray values As Double()) As DwgField
            Return New DwgField With {.Name = name, .Nums = values, .Axes = New Integer(values.Length - 1) {}}
        End Function

        Private Shared Function Pt(name As String, x As Double, y As Double) As DwgField
            Return New DwgField With {.Name = name, .Nums = {x, y}, .Axes = {1, 2}}
        End Function

        Private Shared Function Pts(name As String, xs As List(Of Double), ys As List(Of Double)) As DwgField
            Dim n As Integer = Math.Min(xs.Count, ys.Count)
            Dim v(n * 2 - 1) As Double
            Dim a(n * 2 - 1) As Integer
            For i As Integer = 0 To n - 1
                v(2 * i) = xs(i) : v(2 * i + 1) = ys(i)
                a(2 * i) = 1 : a(2 * i + 1) = 2
            Next
            Return New DwgField With {.Name = name, .Nums = v, .Axes = a}
        End Function

        ''' <summary>Giải mã \U+xxxx và bỏ mã định dạng của MTEXT.</summary>
        Friend Shared Function PlainText(s As String) As String
            Return PlainRaw(s).Trim()
        End Function

        ' Giữ khoảng trắng đầu/cuối (mục Bỏ qua quyết định có so hay không)
        Private Shared Function PlainRaw(s As String) As String
            s = Regex.Replace(s, "\\U\+([0-9A-Fa-f]{4})", Function(m) ChrW(Convert.ToInt32(m.Groups(1).Value, 16)).ToString())
            s = s.Replace("\P", " ")
            s = Regex.Replace(s, "\\[AfFHWQTCcp][^;\\]*;", "")
            s = Regex.Replace(s, "\\[LlOoKk]", "")
            Return s.Replace("{", "").Replace("}", "").Replace(vbTab, " ")
        End Function

        Private Shared Function ToEntity(r As Raw, dr As Drawing) As DwgEntity
            Dim e As New DwgEntity With {.Layer = PlainText(r.Str(8)), .Handle = r.Str(5), .X = r.Num(10), .Y = r.Num(20)}
            Select Case r.Type
                Case "LINE"
                    e.Kind = "Đường"
                    Dim x1 As Double = r.Num(10), y1 As Double = r.Num(20), x2 As Double = r.Num(11), y2 As Double = r.Num(21)
                    ' Đoạn thẳng vẽ ngược chiều vẫn là một đoạn
                    If x2 < x1 - 0.005 OrElse (Math.Abs(x2 - x1) <= 0.005 AndAlso y2 < y1) Then
                        Dim t As Double = x1 : x1 = x2 : x2 = t
                        t = y1 : y1 = y2 : y2 = t
                    End If
                    e.X = x1 : e.Y = y1
                    e.Fields.Add(Pt("Từ", x1, y1))
                    e.Fields.Add(Pt("Đến", x2, y2))
                Case "CIRCLE"
                    e.Kind = "Đường tròn"
                    e.Fields.Add(Pt("Tâm", e.X, e.Y))
                    e.Fields.Add(Num("Bán kính", r.Num(40)))
                Case "ARC"
                    e.Kind = "Cung"
                    e.Fields.Add(Pt("Tâm", e.X, e.Y))
                    e.Fields.Add(Num("Bán kính", r.Num(40)))
                    e.Fields.Add(Num("Góc", r.Num(50), r.Num(51)))
                Case "LWPOLYLINE", "POLYLINE"
                    e.Kind = "Polyline"
                    Dim xs As New List(Of Double)(), ys As New List(Of Double)(), bs As New List(Of Double)()
                    Vertices(r, xs, ys, bs)
                    Dim closed As Boolean = (CInt(r.Num(70)) And 1) <> 0
                    Canonical(xs, ys, bs, closed)
                    If xs.Count > 0 Then e.X = xs(0) : e.Y = ys(0)
                    e.Fields.Add(Pts("Đỉnh", xs, ys))
                    e.Fields.Add(Num("Cong", If(bs.All(Function(v) v = 0), New Double() {}, bs.ToArray())))
                    e.Fields.Add(Txt("Khép kín", If(closed, "có", "không")))
                Case "TEXT", "ATTDEF"
                    e.Kind = "Chữ"
                    e.Fields.Add(Txt("Chữ", PlainRaw(r.Str(1))))
                    e.Fields.Add(Pt("Vị trí", e.X, e.Y))
                    e.Fields.Add(Num("Cao chữ", r.Num(40)))
                    e.Fields.Add(Num("Góc", r.Num(50)))
                Case "MTEXT"
                    e.Kind = "Chữ nhiều dòng"
                    Dim sb As New StringBuilder()
                    For Each p In r.Codes
                        If p.Key = 3 Then sb.Append(p.Value)
                    Next
                    sb.Append(r.Str(1))
                    e.Fields.Add(Txt("Chữ", PlainRaw(sb.ToString())))
                    e.Fields.Add(Pt("Vị trí", e.X, e.Y))
                    e.Fields.Add(Num("Cao chữ", r.Num(40)))
                Case "DIMENSION"
                    e.Kind = "Kích thước"
                    e.Fields.Add(Num("Số đo", r.Num(42)))
                    e.Fields.Add(Txt("Chữ ghi đè", PlainRaw(r.Str(1))))
                    e.Fields.Add(Pt("Đường ghi", e.X, e.Y))
                    e.Fields.Add(Pt("Điểm 1", r.Num(13), r.Num(23)))
                    e.Fields.Add(Pt("Điểm 2", r.Num(14), r.Num(24)))
                Case "INSERT"
                    e.Kind = "Block"
                    e.Block = NormalizeBlockName(r.Str(2))
                    e.Fields.Add(Pt("Vị trí", e.X, e.Y))
                    e.Fields.Add(Num("Tỉ lệ", r.Num(41, 1), r.Num(42, 1)))
                    e.Fields.Add(Num("Góc", r.Num(50)))
                    Dim atts As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
                    For Each a As Raw In r.Attribs
                        Dim tag As String = PlainText(a.Str(2))
                        Dim key As String = tag
                        Dim n As Integer = 2
                        Do While atts.ContainsKey(key)
                            key = tag & " (" & n & ")"
                            n += 1
                        Loop
                        atts(key) = PlainRaw(a.Str(1))
                    Next
                    For Each kv In atts.OrderBy(Function(x) x.Key, StringComparer.OrdinalIgnoreCase)
                        e.Fields.Add(New DwgField With {.Name = kv.Key, .Text = kv.Value, .IsAttr = True})
                    Next
                    Dim parts As String = ""
                    atts.TryGetValue("PARTS", parts)
                    If Not String.IsNullOrEmpty(parts) Then
                        Dim d0 As String = "", d1 As String = "", d2 As String = ""
                        atts.TryGetValue("DEVICE", d0)
                        atts.TryGetValue("DEVICE1", d1)
                        atts.TryGetValue("DEVICE2", d2)
                        e.DeviceKey = parts.Trim() & "|" & If(d0, "").Trim() & "|" & If(d1, "").Trim() & "|" & If(d2, "").Trim()
                    End If
                Case "LEADER"
                    e.Kind = "Đường dẫn chú thích"
                    e.Fields.Add(Pts("Đỉnh", r.AllNums(10), r.AllNums(20)))
                Case "SOLID"
                    e.Kind = "Vùng tô"
                    e.Fields.Add(Pts("Đỉnh", New List(Of Double) From {r.Num(10), r.Num(11), r.Num(12), r.Num(13)},
                                     New List(Of Double) From {r.Num(20), r.Num(21), r.Num(22), r.Num(23)}))
                Case "HATCH"
                    e.Kind = "Hatch"
                    e.Fields.Add(Txt("Mẫu", r.Str(2)))
                    e.Fields.Add(Pts("Đỉnh", r.AllNums(10), r.AllNums(20)))
                Case Else
                    ' Loại chưa đọc riêng: so mọi số hình học
                    e.Kind = r.Type
                    e.Fields.Add(Pt("Vị trí", e.X, e.Y))
                    e.Fields.Add(Num("Số khác", r.Codes.Where(Function(p) p.Key >= 11 AndAlso p.Key <= 59 AndAlso p.Key <> 20).
                                     Select(Function(p) r.Num(p.Key)).ToArray()))
            End Select
            FillFormat(r, e, dr)
            Return e
        End Function

        Private Shared Sub FillFormat(r As Raw, e As DwgEntity, dr As Drawing)
            e.Color = ColorOf(r)
            Dim lt As String = PlainText(r.Str(6))
            e.LineType = If(lt.Length = 0, "ByLayer", lt)
            Dim scale As Double = r.Num(48, 1)
            If Math.Abs(scale - 1) > 0.000001 Then e.LineType &= " ×" & scale.ToString("0.###", CultureInfo.InvariantCulture)
            Dim w As Integer = CInt(r.Num(370, -1))
            e.Weight = If(w = -1, "ByLayer", If(w = -2, "ByBlock", If(w = -3, "Default", (w / 100.0).ToString("0.00", CultureInfo.InvariantCulture) & " mm")))
            Dim texts As IEnumerable(Of Raw) = If(r.Type = "INSERT", DirectCast(r.Attribs, IEnumerable(Of Raw)),
                                                  If(r.Type = "TEXT" OrElse r.Type = "MTEXT" OrElse r.Type = "ATTDEF", {r}, New Raw() {}))
            e.Font = String.Join(", ", texts.Select(Function(x) FontOf(x, dr)).Distinct())
            ' Thuộc tính đổi màu riêng cũng tính là đổi định dạng của block
            If r.Type = "INSERT" AndAlso r.Attribs.Count > 0 Then
                Dim others As String = String.Join(", ", r.Attribs.Select(Function(a) ColorOf(a)).Distinct().Where(Function(c) c <> e.Color))
                If others.Length > 0 Then e.Color &= " (" & others & ")"
            End If
        End Sub

        Private Shared Function ColorOf(r As Raw) As String
            If r.Str(420).Length > 0 Then Return "#" & (CInt(r.Num(420)) And &HFFFFFF).ToString("X6")
            Dim c As Integer = CInt(r.Num(62, 256))
            Return If(c = 256, "ByLayer", If(c = 0, "ByBlock", c.ToString()))
        End Function

        Private Shared Function FontOf(r As Raw, dr As Drawing) As String
            Dim style As String = PlainText(r.Str(7))
            If style.Length = 0 Then style = "Standard"
            Dim file As String = ""
            dr.Fonts.TryGetValue(style, file)
            Return If(String.IsNullOrEmpty(file), style, style & " (" & file & ")")
        End Function
    End Class

End Namespace
