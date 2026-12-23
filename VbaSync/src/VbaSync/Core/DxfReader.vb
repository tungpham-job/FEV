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
    End Class

    ''' <summary>Một đối tượng trong model space đã đọc từ DXF.</summary>
    Friend NotInheritable Class DwgEntity
        Public Kind As String = ""
        Public Block As String = ""
        Public Layer As String = ""
        Public Handle As String = ""
        ''' <summary>Ký hiệu thiết bị từ thuộc tính block (PARTS, DEVICE, DEVICE1, DEVICE2), rỗng nếu không có.</summary>
        Public DeviceKey As String = ""
        Public X As Double
        Public Y As Double
        Public ReadOnly Fields As New List(Of DwgField)()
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

        Public Shared Function Read(path As String) As List(Of DwgEntity)
            Dim model As New List(Of Raw)()
            Dim blocks As New Dictionary(Of String, List(Of Raw))(StringComparer.OrdinalIgnoreCase)
            Parse(path, model, blocks)

            Dim hashes As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            Dim result As New List(Of DwgEntity)()
            For Each r As Raw In model
                If r.Num(67) = 1 Then Continue For
                Dim e As DwgEntity = ToEntity(r)
                If r.Type = "INSERT" Then
                    Dim h As String = BlockHash(r.Str(2), blocks, hashes, 0)
                    If h.Length > 0 Then e.Fields.Add(Txt("Nội dung block", h))
                End If
                result.Add(e)
            Next
            Return result
        End Function

        Private Shared Sub Parse(path As String, model As List(Of Raw), blocks As Dictionary(Of String, List(Of Raw)))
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
                            ElseIf cur.Type <> "ENDBLK" AndAlso block IsNot Nothing Then
                                block.Add(cur)
                            End If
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

        ' Mã băm nội dung block (không gồm handle): block giữ tên và vị trí nhưng bên trong bị sửa vẫn nhận ra
        Private Shared Function BlockHash(name As String, blocks As Dictionary(Of String, List(Of Raw)),
                                          done As Dictionary(Of String, String), depth As Integer) As String
            Dim h As String = Nothing
            If done.TryGetValue(name, h) Then Return h
            Dim content As List(Of Raw) = Nothing
            If depth > 8 OrElse Not blocks.TryGetValue(name, content) Then Return ""
            done(name) = ""
            Dim lines As New List(Of String)()
            For Each r As Raw In content
                If r.Type = "ATTDEF" Then Continue For
                Dim e As DwgEntity = ToEntity(r)
                Dim sb As StringBuilder = New StringBuilder(e.Kind).Append("|"c).Append(e.Block).Append("|"c).Append(e.Layer)
                For Each f As DwgField In e.Fields
                    sb.Append("|"c)
                    If f.Nums Is Nothing Then
                        sb.Append(f.Text)
                    Else
                        For Each n As Double In f.Nums
                            sb.Append(Math.Round(n, 1).ToString("0.#", CultureInfo.InvariantCulture)).Append(","c)
                        Next
                    End If
                Next
                If r.Type = "INSERT" Then sb.Append("|"c).Append(BlockHash(r.Str(2), blocks, done, depth + 1))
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
            s = Regex.Replace(s, "\\U\+([0-9A-Fa-f]{4})", Function(m) ChrW(Convert.ToInt32(m.Groups(1).Value, 16)).ToString())
            s = s.Replace("\P", " ")
            s = Regex.Replace(s, "\\[AfFHWQTCcp][^;\\]*;", "")
            s = Regex.Replace(s, "\\[LlOoKk]", "")
            Return s.Replace("{", "").Replace("}", "").Replace(vbTab, " ").Trim()
        End Function

        Private Shared Function ToEntity(r As Raw) As DwgEntity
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
                    Dim xc As Integer = If(r.Type = "POLYLINE", 1010, 10)
                    Dim xs As List(Of Double) = r.AllNums(xc), ys As List(Of Double) = r.AllNums(xc + 10)
                    If xs.Count > 0 AndAlso ys.Count > 0 Then e.X = xs(0) : e.Y = ys(0)
                    e.Fields.Add(Pts("Đỉnh", xs, ys))
                    e.Fields.Add(Num("Cong", r.AllNums(42).ToArray()))
                    e.Fields.Add(Txt("Khép kín", If((CInt(r.Num(70)) And 1) <> 0, "có", "không")))
                Case "TEXT", "ATTDEF"
                    e.Kind = "Chữ"
                    e.Fields.Add(Txt("Chữ", PlainText(r.Str(1))))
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
                    e.Fields.Add(Txt("Chữ", PlainText(sb.ToString())))
                    e.Fields.Add(Pt("Vị trí", e.X, e.Y))
                    e.Fields.Add(Num("Cao chữ", r.Num(40)))
                Case "DIMENSION"
                    e.Kind = "Kích thước"
                    e.Fields.Add(Num("Số đo", r.Num(42)))
                    e.Fields.Add(Txt("Chữ ghi đè", PlainText(r.Str(1))))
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
                        atts(key) = PlainText(a.Str(1))
                    Next
                    For Each kv In atts.OrderBy(Function(x) x.Key, StringComparer.OrdinalIgnoreCase)
                        e.Fields.Add(Txt(kv.Key, kv.Value))
                    Next
                    Dim parts As String = ""
                    atts.TryGetValue("PARTS", parts)
                    If Not String.IsNullOrEmpty(parts) Then
                        Dim d0 As String = "", d1 As String = "", d2 As String = ""
                        atts.TryGetValue("DEVICE", d0)
                        atts.TryGetValue("DEVICE1", d1)
                        atts.TryGetValue("DEVICE2", d2)
                        e.DeviceKey = parts & "|" & d0 & "|" & d1 & "|" & d2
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
            Return e
        End Function
    End Class

End Namespace
