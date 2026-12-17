Imports System.Drawing
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>Một nút của chuỗi "Flat" mà XlsxReader ghi: tên(thuộc tính){nút con; nút con} "chữ".</summary>
    Friend Class PvNode
        Public Name As String = ""
        Public ReadOnly Attrs As New List(Of KeyValuePair(Of String, String))
        Public ReadOnly Kids As New List(Of PvNode)
        Public Text As String = ""

        Public Function Attr(key As String) As String
            For Each kv In Attrs
                If kv.Key = key Then Return kv.Value
            Next
            Return ""
        End Function

        Public Function Kid(name As String) As PvNode
            Return Kids.FirstOrDefault(Function(k) k.Name = name)
        End Function

        Public Function KidsNamed(name As String) As List(Of PvNode)
            Return Kids.Where(Function(k) k.Name = name).ToList()
        End Function

        ''' <summary>Đọc chuỗi Flat; trả về Nothing nếu không đọc được (không bao giờ ném lỗi).</summary>
        Public Shared Function Parse(s As String) As PvNode
            Try
                Dim i As Integer = 0
                Return ParseNode(s, i, 0)
            Catch
                Return Nothing
            End Try
        End Function

        Private Shared Function ParseNode(s As String, ByRef i As Integer, depth As Integer) As PvNode
            If depth > 40 Then Throw New InvalidOperationException()
            Dim n As New PvNode()
            Dim st As Integer = i
            While i < s.Length AndAlso "({=;} ".IndexOf(s(i)) < 0
                i += 1
            End While
            n.Name = s.Substring(st, i - st)
            If i < s.Length AndAlso s(i) = "="c Then
                Dim vs As Integer = i + 1
                i = vs
                While i < s.Length AndAlso s(i) <> ";"c AndAlso s(i) <> "}"c AndAlso s(i) <> "{"c
                    i += 1
                End While
                n.Attrs.Add(New KeyValuePair(Of String, String)("val", s.Substring(vs, i - vs)))
            ElseIf i < s.Length AndAlso s(i) = "("c Then
                i += 1
                While i < s.Length AndAlso s(i) <> ")"c
                    Dim ks As Integer = i
                    While i < s.Length AndAlso s(i) <> "="c AndAlso s(i) <> ")"c
                        i += 1
                    End While
                    Dim key As String = s.Substring(ks, i - ks).Trim()
                    Dim val As String = ""
                    If i < s.Length AndAlso s(i) = "="c Then
                        i += 1
                        Dim vs As Integer = i
                        Dim d As Integer = 0
                        While i < s.Length
                            Dim c As Char = s(i)
                            If c = "("c OrElse c = "{"c OrElse c = "["c Then
                                d += 1
                            ElseIf c = ")"c OrElse c = "}"c OrElse c = "]"c Then
                                If d = 0 Then Exit While
                                d -= 1
                            ElseIf c = ","c AndAlso d = 0 AndAlso i + 1 < s.Length AndAlso s(i + 1) = " "c Then
                                Exit While
                            End If
                            i += 1
                        End While
                        val = s.Substring(vs, i - vs)
                    End If
                    n.Attrs.Add(New KeyValuePair(Of String, String)(key, val))
                    If i < s.Length AndAlso s(i) = ","c Then i += 2
                End While
                If i < s.Length Then i += 1
            End If
            If i < s.Length AndAlso s(i) = "{"c Then
                i += 1
                While i < s.Length AndAlso s(i) <> "}"c
                    n.Kids.Add(ParseNode(s, i, depth + 1))
                    If i < s.Length AndAlso s(i) = ";"c Then i += 2
                End While
                If i < s.Length Then i += 1
            End If
            If i + 1 < s.Length AndAlso s(i) = " "c AndAlso s(i + 1) = """"c Then
                Dim ts As Integer = i + 2
                Dim j As Integer = ts
                Dim endAt As Integer = -1
                While j < s.Length
                    If s(j) = """"c AndAlso (j + 1 >= s.Length OrElse s(j + 1) = "}"c OrElse s(j + 1) = ";"c) Then
                        endAt = j
                        Exit While
                    End If
                    j += 1
                End While
                If endAt < 0 Then endAt = s.Length
                n.Text = s.Substring(ts, endAt - ts)
                i = Math.Min(s.Length, endAt + 1)
            End If
            Return n
        End Function
    End Class

    Friend Class PvField
        Public Key As String = ""
        Public Value As String = ""
        ''' <summary>0 giống, 1 khác, 2 chỉ có ở Mới, 3 chỉ có ở Cũ.</summary>
        Public State As Integer
        Public Fill As Color = Color.Empty
        Public FontCol As Color = Color.Empty
        Public Grad As List(Of Color)
        Public Sample As Boolean
        ''' <summary>Giá trị bên Cũ khi mục bị sửa (chỉ dùng ở kiểu Hợp nhất, v1.58.0).</summary>
        Public OldValue As String = Nothing
    End Class

    Friend Class PvTab
        Public Name As String = ""
        Public Info As String = ""
        Public Hidden As Boolean
        Public TabColor As Color = Color.Empty
        Public State As Integer
        ''' <summary>Đổi thứ tự so với bên kia (chỉ tính các sheet có ở cả hai bên).</summary>
        Public Moved As Boolean
    End Class

    ''' <summary>Thẻ thông tin một đối tượng/quy tắc ở một bên, dựng từ một dòng văn bản.</summary>
    Friend Class PvCard
        Public Title As String = ""
        Public Range As String = ""
        ''' <summary>Vùng của bên kia khi khác bên này (vẽ nét đứt).</summary>
        Public OtherRange As String = ""
        Public ReadOnly Fields As New List(Of PvField)
        Public ReadOnly Items As New List(Of PvField)
        Public NoteAuthor As String = ""
        Public NoteText As String = ""
        Public NoteState As Integer
        Public LinkText As String = ""
        Public Tabs As List(Of PvTab)

        Public Sub Add(key As String, value As String)
            Fields.Add(New PvField With {.Key = key, .Value = value})
        End Sub

        Public Function Field(key As String) As PvField
            Return Fields.FirstOrDefault(Function(f) f.Key = key)
        End Function
    End Class

    Friend Module PvCardBuilder

        Private ReadOnly Ops As New Dictionary(Of String, String) From {
            {"greaterThan", ">"}, {"lessThan", "<"}, {"equal", "="}, {"notEqual", "<>"}, {"greaterThanOrEqual", ">="}, {"lessThanOrEqual", "<="},
            {"between", "giữa"}, {"notBetween", "ngoài khoảng"}, {"containsText", "chứa chữ"}, {"notContains", "không chứa chữ"}, {"beginsWith", "bắt đầu bằng"}, {"endsWith", "kết thúc bằng"}}

        Private ReadOnly DvTypes As New Dictionary(Of String, String) From {
            {"list", "Danh sách"}, {"whole", "Số nguyên"}, {"decimal", "Số thập phân"}, {"date", "Ngày"}, {"time", "Giờ"}, {"textLength", "Độ dài chữ"}, {"custom", "Công thức tùy chỉnh"}, {"none", "Bất kỳ giá trị"}}

        Friend Function Op(s As String) As String
            Dim v As String = Nothing
            Return If(Ops.TryGetValue(s, v), Loc.T(v), s)
        End Function

        Private Function T(s As String) As String
            Return Loc.T(s)
        End Function

        Private Function ColorOf(text As String, kind As String) As Color
            Dim m As Match = Regex.Match(text, kind & "\(([^)]*)\)")
            If m.Success Then Return PvColors.Parse(m.Groups(1).Value)
            Return Color.Empty
        End Function

        ''' <summary>Dựng thẻ từ một dòng Đối tượng; Nothing nếu không phải loại có thẻ (hình có neo dùng khung vẽ riêng).</summary>
        Public Function FromLine(line As String) As PvCard
            If String.IsNullOrEmpty(line) Then Return Nothing
            Dim m As Match
            m = Regex.Match(line, "^Định dạng có điều kiện : (.*)$")
            If m.Success Then Return Cf(m.Groups(1).Value)
            m = Regex.Match(line, "^Kiểm tra dữ liệu : (.*)$")
            If m.Success Then Return Dv(m.Groups(1).Value)
            m = Regex.Match(line, "^Ghi chú(?: chuỗi)? ([A-Z]{1,3}\d+) \((.*?)\) : ""(.*?)""( · .*)?$")
            If m.Success Then
                Dim c As New PvCard With {.Title = T("Ghi chú"), .Range = m.Groups(1).Value, .NoteAuthor = m.Groups(2).Value, .NoteText = m.Groups(3).Value}
                c.Add(T("Ô"), m.Groups(1).Value)
                c.Add(T("Tác giả"), m.Groups(2).Value)
                Return c
            End If
            m = Regex.Match(line, "^Liên kết : (.*?)(?: → (.*))?$")
            If m.Success Then Return Link(m.Groups(1).Value, m.Groups(2).Value)
            m = Regex.Match(line, "^Bảng : (.*)$")
            If m.Success Then Return Table(m.Groups(1).Value)
            m = Regex.Match(line, "^Bộ lọc : (.*)$")
            If m.Success Then Return Filt(m.Groups(1).Value)
            m = Regex.Match(line, "^Sắp xếp : (.*)$")
            If m.Success Then Return SortC(m.Groups(1).Value)
            m = Regex.Match(line, "^Pivot : (.*)$")
            If m.Success Then Return Pivot(m.Groups(1).Value)
            Return Nothing
        End Function

        Private Function RuleText(r As PvNode, ByRef fill As Color, ByRef font As Color, ByRef grad As List(Of Color)) As String
            Dim type As String = r.Attr("type")
            Dim dxf As String = r.Attr("dxf")
            If dxf.Length > 0 Then
                fill = ColorOf(dxf, "bgColor")
                If fill.IsEmpty Then fill = ColorOf(dxf, "fgColor")
                font = ColorOf(dxf, "font\{[^}]*?color")
            End If
            Dim formulas As List(Of String) = r.Kids.Where(Function(k) k.Name = "formula").Select(Function(k) k.Text).ToList()
            Dim f1 As String = String.Join(" ; ", formulas)
            Select Case type
                Case "cellIs" : Return T("Giá trị ô") & " " & Op(r.Attr("operator")) & " " & f1
                Case "expression" : Return T("Công thức") & ": " & f1
                Case "containsText" : Return T("Chứa chữ") & " " & r.Attr("text")
                Case "notContainsText" : Return T("Không chứa chữ") & " " & r.Attr("text")
                Case "beginsWith" : Return T("Bắt đầu bằng") & " " & r.Attr("text")
                Case "endsWith" : Return T("Kết thúc bằng") & " " & r.Attr("text")
                Case "duplicateValues" : Return T("Giá trị trùng")
                Case "uniqueValues" : Return T("Giá trị duy nhất")
                Case "containsBlanks" : Return T("Ô trống")
                Case "notContainsBlanks" : Return T("Ô không trống")
                Case "top10" : Return T("Top/Bottom") & " " & r.Attr("rank") & If(r.Attr("bottom") = "1", " (" & T("cuối") & ")", "") & If(r.Attr("percent") = "1", " %", "")
                Case "aboveAverage" : Return If(r.Attr("aboveAverage") = "0", T("Dưới trung bình"), T("Trên trung bình"))
                Case "timePeriod" : Return T("Khoảng thời gian") & " " & r.Attr("timePeriod")
                Case "colorScale"
                    Dim cs As PvNode = r.Kid("colorScale")
                    grad = New List(Of Color)
                    If cs IsNot Nothing Then
                        For Each k As PvNode In cs.Kids
                            If k.Name = "color" Then grad.Add(PvColors.Parse(k.Attrs.Select(Function(a) a.Key & "=" & a.Value).FirstOrDefault()))
                        Next
                    End If
                    Return T("Thang màu") & " (" & grad.Count & ")"
                Case "dataBar"
                    Dim db As PvNode = r.Kid("dataBar")
                    Dim col As PvNode = If(db Is Nothing, Nothing, db.Kid("color"))
                    grad = New List(Of Color)
                    If col IsNot Nothing Then grad.Add(PvColors.Parse(String.Join(", ", col.Attrs.Select(Function(a) a.Key & "=" & a.Value))))
                    Return T("Thanh dữ liệu")
                Case "iconSet"
                    Dim isn As PvNode = r.Kid("iconSet")
                    Return T("Bộ biểu tượng") & If(isn IsNot Nothing, " " & isn.Attr("iconSet"), "")
            End Select
            Return type & " " & f1
        End Function

        Private Function Cf(flat As String) As PvCard
            Dim root As PvNode = PvNode.Parse(flat)
            If root Is Nothing Then Return Nothing
            Dim c As New PvCard With {.Title = T("Định dạng có điều kiện"), .Range = root.Attr("sqref")}
            c.Add(T("Vùng áp dụng"), root.Attr("sqref"))
            Dim i As Integer = 0
            For Each r As PvNode In root.KidsNamed("cfRule")
                i += 1
                Dim fill As Color = Color.Empty
                Dim font As Color = Color.Empty
                Dim grad As List(Of Color) = Nothing
                Dim desc As String = RuleText(r, fill, font, grad)
                Dim f As New PvField With {.Key = T("Quy tắc") & " " & r.Attr("priority"), .Value = desc, .Fill = fill, .FontCol = font, .Grad = grad, .Sample = (Not fill.IsEmpty OrElse Not font.IsEmpty OrElse grad IsNot Nothing)}
                If r.Attr("stopIfTrue") = "1" Then f.Value &= "  (" & T("dừng nếu đúng") & ")"
                c.Fields.Add(f)
            Next
            Return c
        End Function

        Private Function Dv(flat As String) As PvCard
            Dim root As PvNode = PvNode.Parse(flat)
            If root Is Nothing Then Return Nothing
            Dim type As String = root.Attr("type")
            If type.Length = 0 Then type = "none"
            Dim c As New PvCard With {.Title = T("Kiểm tra dữ liệu"), .Range = root.Attr("sqref")}
            c.Add(T("Vùng áp dụng"), root.Attr("sqref"))
            Dim tn As String = Nothing
            c.Add(T("Cho phép"), If(DvTypes.TryGetValue(type, tn), T(tn), type))
            Dim f1 As PvNode = root.Kid("formula1")
            Dim f2 As PvNode = root.Kid("formula2")
            If type = "list" AndAlso f1 IsNot Nothing Then
                Dim src As String = f1.Text
                If src.StartsWith("""", StringComparison.Ordinal) AndAlso src.EndsWith("""", StringComparison.Ordinal) AndAlso src.Length >= 2 Then
                    For Each it As String In src.Substring(1, src.Length - 2).Split(","c)
                        c.Items.Add(New PvField With {.Key = it, .Value = it})
                    Next
                    c.Add(T("Nguồn"), src.Trim(""""c))
                Else
                    c.Add(T("Nguồn"), src & "  (" & T("vùng khác, chưa có giá trị") & ")")
                End If
            ElseIf f1 IsNot Nothing Then
                Dim op As String = root.Attr("operator")
                If op.Length = 0 Then op = "between"
                c.Add(T("Điều kiện"), Me_Op(op) & " " & f1.Text & If(f2 IsNot Nothing, " .. " & f2.Text, ""))
            End If
            If root.Attr("allowBlank") = "1" Then c.Add(T("Cho phép trống"), T("Có"))
            If root.Attr("prompt").Length > 0 Then c.Add(T("Thông báo nhập"), root.Attr("prompt"))
            If root.Attr("error").Length > 0 Then c.Add(T("Thông báo lỗi"), root.Attr("error") & If(root.Attr("errorStyle").Length > 0, "  (" & root.Attr("errorStyle") & ")", ""))
            Return c
        End Function

        Private Function Me_Op(op As String) As String
            Return PvCardBuilder.Op(op)
        End Function

        Private Function Link(flat As String, target As String) As PvCard
            Dim root As PvNode = PvNode.Parse(flat)
            If root Is Nothing Then Return Nothing
            Dim c As New PvCard With {.Title = T("Liên kết"), .Range = root.Attr("ref"), .LinkText = If(root.Attr("display").Length > 0, root.Attr("display"), root.Attr("ref"))}
            c.Add(T("Ô"), root.Attr("ref"))
            If root.Attr("display").Length > 0 Then c.Add(T("Hiển thị"), root.Attr("display"))
            If target.Length > 0 Then c.Add(T("Đích"), target)
            If root.Attr("location").Length > 0 Then c.Add(T("Vị trí trong file"), root.Attr("location"))
            If root.Attr("tooltip").Length > 0 Then c.Add(T("Chú giải"), root.Attr("tooltip"))
            Return c
        End Function

        ''' <summary>Chữ cột của cột thứ colId (0-based) trong vùng ref, vd ref "B2:E9", colId 1 → "C".</summary>
        Private Function ColLetter(ref As String, colId As Integer) As String
            Dim m As Match = Regex.Match(ref, "^\$?([A-Z]{1,3})")
            If Not m.Success Then Return CStr(colId + 1)
            Return PvSheetFmt.ColName(PvSheetFmt.ColNum(m.Groups(1).Value) + colId)
        End Function

        ''' <summary>Điều kiện của một cột lọc: giá trị chọn, tùy chỉnh (và/hoặc), top10, màu, ...</summary>
        Private Function FilterParts(fc As PvNode) As String
            Dim parts As New List(Of String)
            For Each k As PvNode In fc.Kids
                Select Case k.Name
                    Case "filters"
                        Dim vals As String = String.Join(", ", k.KidsNamed("filter").Select(Function(x) x.Attr("val")))
                        If k.Attr("blank") = "1" Then vals &= If(vals.Length > 0, ", ", "") & T("(trống)")
                        parts.Add(T("giá trị") & ": " & vals)
                    Case "customFilters"
                        parts.Add(String.Join(" " & If(k.Attr("and") = "1", T("và"), T("hoặc")) & " ", k.KidsNamed("customFilter").Select(Function(x) Op(If(x.Attr("operator").Length = 0, "equal", x.Attr("operator"))) & " " & x.Attr("val"))))
                    Case "top10"
                        parts.Add("Top " & k.Attr("val") & If(k.Attr("top") = "0", " (" & T("cuối") & ")", "") & If(k.Attr("percent") = "1", " %", ""))
                    Case "dynamicFilter"
                        parts.Add(T("động") & ": " & k.Attr("type"))
                    Case "colorFilter"
                        parts.Add(T("theo màu"))
                    Case Else
                        parts.Add(k.Name)
                End Select
            Next
            Return String.Join("; ", parts)
        End Function

        Private Function Table(flat As String) As PvCard
            Dim root As PvNode = PvNode.Parse(flat)
            If root Is Nothing Then Return Nothing
            Dim c As New PvCard With {.Title = T("Bảng"), .Range = root.Attr("ref")}
            Dim nm As String = root.Attr("displayName")
            If root.Attr("name").Length > 0 AndAlso root.Attr("name") <> nm Then nm &= "  (" & root.Attr("name") & ")"
            c.Add(T("Tên"), nm)
            c.Add(T("Vùng"), root.Attr("ref"))
            c.Add(T("Dòng tiêu đề"), If(root.Attr("headerRowCount") = "0", T("Không"), T("Có")))
            c.Add(T("Dòng tổng"), If(root.Attr("totalsRowCount") = "1", T("Có"), T("Không")))
            Dim cols As PvNode = root.Kid("tableColumns")
            Dim names As New List(Of String)
            If cols IsNot Nothing Then
                Dim i As Integer = 0
                For Each k As PvNode In cols.KidsNamed("tableColumn")
                    i += 1
                    names.Add(k.Attr("name"))
                    Dim v As String = k.Attr("name")
                    Dim tot As String = ""
                    If k.Attr("totalsRowLabel").Length > 0 Then tot = """" & k.Attr("totalsRowLabel") & """"
                    If k.Attr("totalsRowFunction").Length > 0 Then tot = k.Attr("totalsRowFunction")
                    If tot.Length > 0 Then v &= "   [" & T("tổng") & ": " & tot & "]"
                    c.Add(T("Cột") & " " & i & " (" & ColLetter(root.Attr("ref"), i - 1) & ")", v)
                Next
            End If
            Dim st As PvNode = root.Kid("tableStyleInfo")
            If st IsNot Nothing Then
                c.Add(T("Kiểu bảng"), st.Attr("name"))
                Dim opts As New List(Of String)
                If st.Attr("showRowStripes") = "1" Then opts.Add(T("sọc hàng"))
                If st.Attr("showColumnStripes") = "1" Then opts.Add(T("sọc cột"))
                If st.Attr("showFirstColumn") = "1" Then opts.Add(T("cột đầu"))
                If st.Attr("showLastColumn") = "1" Then opts.Add(T("cột cuối"))
                c.Add(T("Tùy chọn kiểu"), If(opts.Count > 0, String.Join(", ", opts), T("Không")))
            End If
            Dim af As PvNode = root.Kid("autoFilter")
            If af IsNot Nothing Then
                c.Add(T("Vùng lọc"), af.Attr("ref"))
                For Each fc As PvNode In af.KidsNamed("filterColumn")
                    Dim id As Integer = CInt(Val(fc.Attr("colId")))
                    Dim hn As String = If(id < names.Count, "[" & names(id) & "]  ", "")
                    c.Add(T("Lọc cột") & " " & ColLetter(af.Attr("ref"), id), hn & FilterParts(fc))
                Next
            End If
            Dim ss As PvNode = root.Kid("sortState")
            If ss IsNot Nothing Then
                c.Add(T("Vùng sắp xếp"), ss.Attr("ref"))
                Dim n As Integer = 0
                For Each sc As PvNode In ss.KidsNamed("sortCondition")
                    n += 1
                    c.Add(T("Khóa") & " " & n, SortKey(sc))
                Next
            End If
            Return c
        End Function

        Private Function SortKey(sc As PvNode) As String
            Dim m As Match = Regex.Match(sc.Attr("ref"), "^\$?([A-Z]{1,3})")
            Dim colTxt As String = If(m.Success, T("Cột") & " " & m.Groups(1).Value & "  (" & sc.Attr("ref") & ")", sc.Attr("ref"))
            Return colTxt & "  " & If(sc.Attr("descending") = "1", T("giảm dần"), T("tăng dần"))
        End Function

        Private Function Filt(flat As String) As PvCard
            Dim root As PvNode = PvNode.Parse(flat)
            If root Is Nothing Then Return Nothing
            Dim c As New PvCard With {.Title = T("Bộ lọc"), .Range = root.Attr("ref")}
            c.Add(T("Vùng lọc"), root.Attr("ref"))
            Dim n As Integer = 0
            For Each fc As PvNode In root.KidsNamed("filterColumn")
                n += 1
                c.Add(T("Lọc cột") & " " & ColLetter(root.Attr("ref"), CInt(Val(fc.Attr("colId")))), FilterParts(fc))
            Next
            If n = 0 Then c.Add(T("Điều kiện lọc"), T("Chưa lọc"))
            Return c
        End Function

        Private Function SortC(flat As String) As PvCard
            Dim root As PvNode = PvNode.Parse(flat)
            If root Is Nothing Then Return Nothing
            Dim c As New PvCard With {.Title = T("Sắp xếp"), .Range = root.Attr("ref")}
            c.Add(T("Vùng sắp xếp"), root.Attr("ref"))
            Dim i As Integer = 0
            For Each sc As PvNode In root.KidsNamed("sortCondition")
                i += 1
                c.Add(T("Khóa") & " " & i, SortKey(sc))
            Next
            Return c
        End Function
        Private Function Pivot(flat As String) As PvCard
            Dim root As PvNode = PvNode.Parse(flat)
            If root Is Nothing Then Return Nothing
            Dim c As New PvCard With {.Title = "Pivot"}
            c.Add(T("Tên"), root.Attr("name"))
            Dim loc As PvNode = root.Kid("location")
            If loc IsNot Nothing Then
                c.Add(T("Vùng"), loc.Attr("ref"))
                c.Range = loc.Attr("ref")
            End If
            Dim df As PvNode = root.Kid("dataFields")
            If df IsNot Nothing Then c.Add(T("Giá trị"), String.Join(" · ", df.KidsNamed("dataField").Select(Function(k) k.Attr("name") & " (" & k.Attr("subtotal") & ")")))
            Dim rf As PvNode = root.Kid("rowFields")
            If rf IsNot Nothing Then c.Add(T("Trường hàng"), rf.KidsNamed("field").Select(Function(k) k.Attr("x")).Aggregate("", Function(a, b) If(a = "", b, a & ", " & b)))
            Dim cf As PvNode = root.Kid("colFields")
            If cf IsNot Nothing Then c.Add(T("Trường cột"), cf.KidsNamed("field").Select(Function(k) k.Attr("x")).Aggregate("", Function(a, b) If(a = "", b, a & ", " & b)))
            Return c
        End Function

        ' ---------- danh sách sheet và tên vùng ----------
        Public Function TabsFrom(lines As String()) As List(Of PvTab)
            Dim res As New List(Of PvTab)
            For Each ln As String In lines
                If String.IsNullOrWhiteSpace(ln) Then Continue For
                Dim parts As String() = ln.Split(New String() {" · "}, StringSplitOptions.None)
                Dim tab As New PvTab With {.Name = parts(0), .Info = String.Join(" · ", parts.Skip(1))}
                If parts.Length > 1 Then tab.Hidden = parts(1).StartsWith("ẩn", StringComparison.Ordinal)
                Dim cm As Match = Regex.Match(ln, "màu tab (?:FF)?([0-9A-Fa-f]{6})")
                If cm.Success Then tab.TabColor = ColorTranslator.FromHtml("#" & cm.Groups(1).Value)
                res.Add(tab)
            Next
            Return res
        End Function

        Public Function NameCard(line As String) As PvCard
            Dim m As Match = Regex.Match(If(line, ""), "^(.*?) \((Workbook|Sheet: .*?)\) = (.*?)( · .*)?$")
            If Not m.Success Then Return Nothing
            Dim c As New PvCard With {.Title = T("Tên vùng")}
            c.Add(T("Tên"), m.Groups(1).Value)
            c.Add(T("Phạm vi"), If(m.Groups(2).Value = "Workbook", T("Toàn workbook"), m.Groups(2).Value.Replace("Sheet: ", T("Sheet") & " ")))
            c.Add(T("Tham chiếu"), m.Groups(3).Value)
            If m.Groups(4).Success AndAlso m.Groups(4).Value.Contains("ẩn") Then c.Add(T("Ẩn"), T("Có"))
            Dim rg As Match = Regex.Match(m.Groups(3).Value, "!\$?([A-Z]{1,3})\$?(\d+)(?::\$?([A-Z]{1,3})\$?(\d+))?$")
            If rg.Success Then c.Range = rg.Groups(1).Value & rg.Groups(2).Value & If(rg.Groups(3).Success, ":" & rg.Groups(3).Value & rg.Groups(4).Value, "")
            Return c
        End Function

        ''' <summary>Kiểu Hợp nhất (v1.58.0): gộp hai thẻ Cũ | Mới thành một thẻ; mục sửa ghi cả giá trị cũ lẫn mới, mục chỉ có ở một bên giữ trạng thái thêm/bỏ. Hai thẻ đã qua Compare.</summary>
        Public Function MergePair(a As PvCard, b As PvCard) As PvCard
            If a Is Nothing AndAlso b Is Nothing Then Return Nothing
            Dim src As PvCard = If(b, a)
            Dim m As New PvCard With {.Title = src.Title, .Range = src.Range, .NoteAuthor = src.NoteAuthor, .NoteText = src.NoteText, .NoteState = src.NoteState, .LinkText = src.LinkText}
            If a IsNot Nothing AndAlso b IsNot Nothing Then
                If a.Range <> b.Range Then m.OtherRange = a.Range
                If a.NoteText <> b.NoteText OrElse a.NoteAuthor <> b.NoteAuthor Then
                    m.NoteText = a.NoteText & "  →  " & b.NoteText
                    m.NoteState = 1
                End If
            End If
            Dim keys As New List(Of String)
            If b IsNot Nothing Then keys.AddRange(b.Fields.Select(Function(f) f.Key))
            If a IsNot Nothing Then
                For Each f As PvField In a.Fields
                    If Not keys.Contains(f.Key) Then keys.Add(f.Key)
                Next
            End If
            For Each k As String In keys
                Dim fa As PvField = If(a Is Nothing, Nothing, a.Field(k))
                Dim fb As PvField = If(b Is Nothing, Nothing, b.Field(k))
                Dim c As PvField = CloneField(If(fb, fa))
                If fa IsNot Nothing AndAlso fb IsNot Nothing Then
                    c.State = If(fa.Value <> fb.Value, 1, 0)
                    If c.State = 1 Then c.OldValue = fa.Value
                Else
                    c.State = If(fb IsNot Nothing, 2, 3)
                End If
                m.Fields.Add(c)
            Next
            If b IsNot Nothing Then
                For Each it As PvField In b.Items
                    Dim c As PvField = CloneField(it)
                    c.State = If(a IsNot Nothing AndAlso a.Items.Any(Function(x) x.Key = it.Key), 0, 2)
                    m.Items.Add(c)
                Next
            End If
            If a IsNot Nothing Then
                For Each it As PvField In a.Items
                    If b Is Nothing OrElse Not b.Items.Any(Function(x) x.Key = it.Key) Then
                        Dim c As PvField = CloneField(it)
                        c.State = 3
                        m.Items.Add(c)
                    End If
                Next
            End If
            If (a IsNot Nothing AndAlso a.Tabs IsNot Nothing) OrElse (b IsNot Nothing AndAlso b.Tabs IsNot Nothing) Then
                m.Tabs = New List(Of PvTab)()
                If b IsNot Nothing AndAlso b.Tabs IsNot Nothing Then
                    For Each t As PvTab In b.Tabs
                        m.Tabs.Add(CloneTab(t))
                    Next
                End If
                If a IsNot Nothing AndAlso a.Tabs IsNot Nothing Then
                    For i As Integer = 0 To a.Tabs.Count - 1
                        Dim t As PvTab = a.Tabs(i)
                        If m.Tabs.Any(Function(x) x.Name = t.Name) Then Continue For
                        ' sheet chỉ có ở Cũ: chèn ngay sau sheet đứng trước nó ở bên Cũ
                        Dim at As Integer = 0
                        For j As Integer = i - 1 To 0 Step -1
                            Dim pn As String = a.Tabs(j).Name
                            Dim ix As Integer = m.Tabs.FindIndex(Function(x) x.Name = pn)
                            If ix >= 0 Then
                                at = ix + 1
                                Exit For
                            End If
                        Next
                        Dim c As PvTab = CloneTab(t)
                        c.State = 3
                        m.Tabs.Insert(at, c)
                    Next
                End If
            End If
            Return m
        End Function

        ''' <summary>Kiểu Chỉ khác biệt (v1.58.0): bản sao của thẻ chỉ giữ mục, mục thả xuống, tab có khác biệt.</summary>
        Public Function OnlyChanged(c As PvCard) As PvCard
            If c Is Nothing Then Return Nothing
            Dim r As New PvCard With {.Title = c.Title, .Range = c.Range, .OtherRange = c.OtherRange, .NoteAuthor = c.NoteAuthor,
                                      .NoteText = If(c.NoteState <> 0, c.NoteText, ""), .NoteState = c.NoteState, .LinkText = c.LinkText}
            r.Fields.AddRange(c.Fields.Where(Function(f) f.State <> 0))
            r.Items.AddRange(c.Items.Where(Function(f) f.State <> 0))
            If c.Tabs IsNot Nothing Then r.Tabs = c.Tabs.Where(Function(t) t.State <> 0).ToList()
            Return r
        End Function

        Private Function CloneField(f As PvField) As PvField
            Return New PvField With {.Key = f.Key, .Value = f.Value, .State = f.State, .Fill = f.Fill, .FontCol = f.FontCol, .Grad = f.Grad, .Sample = f.Sample}
        End Function

        Private Function CloneTab(t As PvTab) As PvTab
            Return New PvTab With {.Name = t.Name, .Info = t.Info, .Hidden = t.Hidden, .TabColor = t.TabColor, .State = t.State, .Moved = t.Moved}
        End Function
        ''' <summary>So hai thẻ Cũ | Mới và đặt State cho từng mục.</summary>
        Public Sub Compare(a As PvCard, b As PvCard)
            If a IsNot Nothing AndAlso b IsNot Nothing AndAlso a.Range <> b.Range Then
                a.OtherRange = b.Range
                b.OtherRange = a.Range
            End If
            If a IsNot Nothing Then
                For Each f As PvField In a.Fields
                    Dim o As PvField = If(b Is Nothing, Nothing, b.Field(f.Key))
                    f.State = If(o Is Nothing, 3, If(o.Value <> f.Value, 1, 0))
                Next
                For Each it As PvField In a.Items
                    it.State = If(b IsNot Nothing AndAlso b.Items.Any(Function(x) x.Key = it.Key), 0, 3)
                Next
                If b IsNot Nothing AndAlso (a.NoteText <> b.NoteText OrElse a.NoteAuthor <> b.NoteAuthor) Then a.NoteState = 1
            End If
            If b IsNot Nothing Then
                For Each f As PvField In b.Fields
                    Dim o As PvField = If(a Is Nothing, Nothing, a.Field(f.Key))
                    f.State = If(o Is Nothing, 2, If(o.Value <> f.Value, 1, 0))
                Next
                For Each it As PvField In b.Items
                    it.State = If(a IsNot Nothing AndAlso a.Items.Any(Function(x) x.Key = it.Key), 0, 2)
                Next
                If a IsNot Nothing AndAlso (a.NoteText <> b.NoteText OrElse a.NoteAuthor <> b.NoteAuthor) Then b.NoteState = 1
            End If
        End Sub
    End Module

    ''' <summary>Vẽ thẻ thông tin: lưới nhỏ quanh vùng, các mục khóa/giá trị (màu theo trạng thái), mẫu định dạng, danh sách thả xuống, hộp ghi chú, thanh tab sheet.</summary>
    Friend Class PvCardView
        Inherits ScrollableControl

        Public Card As PvCard
        Public IsOld As Boolean
        ''' <summary>Thẻ đã gộp Cũ + Mới (v1.58.0): mục bỏ gạch ngang, mục sửa ghi cũ gạch đỏ rồi mới màu xanh lục.</summary>
        Public Merged As Boolean

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            BackColor = Palette.Surface
            AutoScroll = True
        End Sub

        Protected Overrides Sub OnScroll(se As ScrollEventArgs)
            MyBase.OnScroll(se)
            Invalidate()
        End Sub

        Private Shared Function StateBack(state As Integer) As Color
            If state = 0 Then Return Color.Empty
            Return Color.FromArgb(55, PvCellGrid.StateColor(state))
        End Function

        ''' <summary>Hệ số zoom của người dùng (v1.55.0). Khác 1 thì vẽ thẻ ở kích thước logic (rộng = Width / zoom) vào ảnh tạm rồi phóng ra khung.</summary>
        Public Property UserZoom As Single
            Get
                Return _zoom
            End Get
            Set(value As Single)
                If Math.Abs(value - _zoom) < 0.001F Then Return
                _zoom = value
                AutoScrollMinSize = Size.Empty
                Invalidate()
            End Set
        End Property

        Private _zoom As Single = 1.0F
        Private _lw As Integer
        Private _sy As Integer

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            If Math.Abs(_zoom - 1.0F) < 0.001F Then
                _lw = Width
                _sy = AutoScrollPosition.Y
                PaintCard(e.Graphics)
                Return
            End If
            _lw = Math.Max(60, CInt(Width / _zoom))
            _sy = CInt(AutoScrollPosition.Y / _zoom)
            Dim lh As Integer = Math.Max(10, CInt(Height / _zoom))
            Using bmp As New Bitmap(_lw, lh)
                Using bg As Graphics = Graphics.FromImage(bmp)
                    PaintCard(bg)
                End Using
                Dim g As Graphics = e.Graphics
                g.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic
                g.PixelOffsetMode = Drawing2D.PixelOffsetMode.Half
                g.DrawImage(bmp, New Rectangle(0, 0, CInt(_lw * _zoom), CInt(lh * _zoom)), 0, 0, _lw, lh, GraphicsUnit.Pixel)
            End Using
        End Sub

        Private Sub PaintCard(g As Graphics)
            g.Clear(Palette.Surface)
            If Card Is Nothing Then
                TextRenderer.DrawText(g, If(IsOld, Loc.T("(không có ở bên Cũ)"), Loc.T("(không có ở bên Mới)")), Font, New Rectangle(8, 8, _lw - 16, 24), Palette.Muted)
                Return
            End If
            Dim y As Integer = 4 + _sy
            Using bold As New Font(Loc.FontName, 10.0F, FontStyle.Bold)
                Using f As New Font(Loc.FontName, 9.75F)
                    TextRenderer.DrawText(g, Card.Title, bold, New Rectangle(4, y, _lw - 8, 22), Palette.Ink, TextFormatFlags.Left Or TextFormatFlags.NoPadding)
                    y += 26
                    If Card.Tabs IsNot Nothing Then
                        y = DrawTabs(g, f, y)
                    End If
                    If Card.Range.Length > 0 Then y = DrawRangeGrid(g, f, y)
                    Dim keyW As Integer = 112
                    Using fStrike As New Font(f, FontStyle.Strikeout)
                    For Each fld As PvField In Card.Fields
                        Dim vw As Integer = Math.Max(40, _lw - keyW - 16 - If(fld.Sample, 0, 0))
                        Dim wrapF As TextFormatFlags = TextFormatFlags.Left Or TextFormatFlags.WordBreak Or TextFormatFlags.NoPadding
                        Dim twoLine As Boolean = Merged AndAlso fld.State = 1 AndAlso fld.OldValue IsNot Nothing
                        Dim hOld As Integer = 0
                        Dim sz As Size = TextRenderer.MeasureText(g, fld.Value, f, New Size(vw, 0), TextFormatFlags.WordBreak Or TextFormatFlags.NoPadding)
                        If twoLine Then hOld = TextRenderer.MeasureText(g, fld.OldValue, fStrike, New Size(vw, 0), TextFormatFlags.WordBreak Or TextFormatFlags.NoPadding).Height
                        Dim h As Integer = Math.Max(20, sz.Height + 4 + If(twoLine, hOld + 2, 0))
                        Dim bk As Color = StateBack(fld.State)
                        If Not bk.IsEmpty Then
                            Using b As New SolidBrush(bk)
                                g.FillRectangle(b, 2, y, _lw - 4, h)
                            End Using
                        End If
                        TextRenderer.DrawText(g, fld.Key, f, New Rectangle(6, y + 2, keyW - 6, h), Palette.Muted, TextFormatFlags.Left Or TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis)
                        If twoLine Then
                            TextRenderer.DrawText(g, fld.OldValue, fStrike, New Rectangle(keyW + 4, y + 2, vw, hOld), PvCellGrid.StateColor(3), wrapF)
                            TextRenderer.DrawText(g, fld.Value, f, New Rectangle(keyW + 4, y + 4 + hOld, vw, sz.Height), PvCellGrid.StateColor(2), wrapF)
                        ElseIf Merged AndAlso fld.State = 3 Then
                            TextRenderer.DrawText(g, fld.Value, fStrike, New Rectangle(keyW + 4, y + 2, vw, h), PvCellGrid.StateColor(3), wrapF)
                        ElseIf Merged AndAlso fld.State = 2 Then
                            TextRenderer.DrawText(g, fld.Value, f, New Rectangle(keyW + 4, y + 2, vw, h), PvCellGrid.StateColor(2), wrapF)
                        Else
                            TextRenderer.DrawText(g, fld.Value, f, New Rectangle(keyW + 4, y + 2, vw, h), Palette.Ink, wrapF)
                        End If
                        y += h
                        If fld.Sample Then y = DrawSample(g, f, fld, keyW + 4, y)
                    Next
                    End Using
                    If Card.Items.Count > 0 Then y = DrawDropdown(g, f, y + 4)
                    If Card.NoteText.Length > 0 Then y = DrawNote(g, f, bold, y + 6)
                    If Card.LinkText.Length > 0 Then
                        Using lf As New Font(Loc.FontName, 10.5F, FontStyle.Underline)
                            TextRenderer.DrawText(g, Card.LinkText, lf, New Rectangle(8, y + 6, _lw - 16, 24), ColorTranslator.FromHtml("#0563C1"), TextFormatFlags.Left Or TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis)
                        End Using
                        y += 32
                    End If
                    Dim need As Integer = CInt((y - _sy + 8) * _zoom)
                    If AutoScrollMinSize.Height <> need Then AutoScrollMinSize = New Size(0, need)
                End Using
            End Using
        End Sub

        Private Function DrawSample(g As Graphics, f As Font, fld As PvField, x As Integer, y As Integer) As Integer
            Dim w As Integer = 150
            Dim rc As New Rectangle(x, y + 1, w, 22)
            If fld.Grad IsNot Nothing AndAlso fld.Grad.Count >= 2 Then
                Using lb As New Drawing2D.LinearGradientBrush(rc, fld.Grad(0), fld.Grad(fld.Grad.Count - 1), 0.0F)
                    If fld.Grad.Count = 3 Then
                        Dim cb As New Drawing2D.ColorBlend(3)
                        cb.Colors = fld.Grad.ToArray()
                        cb.Positions = New Single() {0.0F, 0.5F, 1.0F}
                        lb.InterpolationColors = cb
                    End If
                    g.FillRectangle(lb, rc)
                End Using
            ElseIf fld.Grad IsNot Nothing AndAlso fld.Grad.Count = 1 Then
                Using b As New SolidBrush(fld.Grad(0))
                    g.FillRectangle(b, rc.X, rc.Y + 4, w * 2 \ 3, 14)
                End Using
            Else
                Dim fill As Color = If(fld.Fill.IsEmpty, Color.White, fld.Fill)
                Dim fc As Color = If(fld.FontCol.IsEmpty, Color.Black, fld.FontCol)
                Using b As New SolidBrush(fill)
                    g.FillRectangle(b, rc)
                End Using
                TextRenderer.DrawText(g, Loc.T("Mẫu: đúng điều kiện"), f, rc, fc, TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis)
                Dim r2 As New Rectangle(rc.Right + 8, rc.Y, w, rc.Height)
                Using p As New Pen(Palette.Line)
                    g.DrawRectangle(p, r2)
                End Using
                TextRenderer.DrawText(g, Loc.T("Mẫu: không đúng"), f, r2, Palette.Ink, TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis)
            End If
            Using p As New Pen(Palette.Line)
                g.DrawRectangle(p, rc)
            End Using
            Return y + 28
        End Function

        Private Function DrawDropdown(g As Graphics, f As Font, y As Integer) As Integer
            Dim w As Integer = 160
            Dim x As Integer = 116
            Dim rowH As Integer = 20
            Using p As New Pen(Color.Gray)
                g.DrawRectangle(p, x, y, w, rowH * Card.Items.Count + 2)
            End Using
            Dim yy As Integer = y + 1
            For Each it As PvField In Card.Items
                Dim bk As Color = StateBack(it.State)
                If Not bk.IsEmpty Then
                    Using b As New SolidBrush(bk)
                        g.FillRectangle(b, x + 1, yy, w - 1, rowH)
                    End Using
                End If
                TextRenderer.DrawText(g, it.Value & If(it.State = 3, "  (" & Loc.T("bỏ") & ")", If(it.State = 2, "  (" & Loc.T("thêm") & ")", "")), f, New Rectangle(x + 6, yy, w - 8, rowH), Palette.Ink, TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                yy += rowH
            Next
            TextRenderer.DrawText(g, Loc.T("Thả xuống"), f, New Rectangle(6, y, 108, 20), Palette.Muted, TextFormatFlags.Left Or TextFormatFlags.NoPadding)
            Return yy + 4
        End Function

        Private Function DrawNote(g As Graphics, f As Font, bold As Font, y As Integer) As Integer
            Dim w As Integer = Math.Min(_lw - 20, 300)
            Dim txt As String = Card.NoteText
            Dim sz As Size = TextRenderer.MeasureText(g, txt, f, New Size(w - 16, 0), TextFormatFlags.WordBreak Or TextFormatFlags.NoPadding)
            Dim rc As New Rectangle(8, y, w, sz.Height + 38)
            Using b As New SolidBrush(ColorTranslator.FromHtml("#FFFFC8"))
                g.FillRectangle(b, rc)
            End Using
            Dim border As Color = If(Card.NoteState = 1, PvCellGrid.StateColor(1), ColorTranslator.FromHtml("#B8B060"))
            Using p As New Pen(border, If(Card.NoteState = 1, 2, 1))
                g.DrawRectangle(p, rc)
            End Using
            TextRenderer.DrawText(g, Card.NoteAuthor & ":", bold, New Rectangle(rc.X + 8, rc.Y + 4, w - 16, 20), Color.Black, TextFormatFlags.Left Or TextFormatFlags.NoPadding)
            TextRenderer.DrawText(g, txt, f, New Rectangle(rc.X + 8, rc.Y + 26, w - 16, sz.Height + 4), Color.Black, TextFormatFlags.Left Or TextFormatFlags.WordBreak Or TextFormatFlags.NoPadding)
            Return rc.Bottom + 4
        End Function

        Private Function DrawTabs(g As Graphics, f As Font, y As Integer) As Integer
            Dim x As Integer = 6
            Dim h As Integer = 26
            Using p As New Pen(ColorTranslator.FromHtml("#1B7A4A"), 2)
                g.DrawLine(p, 0, y + h, _lw, y + h)
            End Using
            For Each t As PvTab In Card.Tabs
                Dim label As String = If(t.Moved, "↔ ", "") & t.Name & If(t.Hidden, " (" & Loc.T("ẩn") & ")", "")
                Dim w As Integer = TextRenderer.MeasureText(g, label, f).Width + 18
                If x + w > _lw Then
                    x = 6
                    y += h + 4
                End If
                Dim rc As New Rectangle(x, y, w, h)
                Dim back As Color = If(t.TabColor.IsEmpty, Palette.Bg, t.TabColor)
                Using b As New SolidBrush(back)
                    g.FillRectangle(b, rc)
                End Using
                If t.State <> 0 Then
                    Using b As New SolidBrush(StateBack(t.State))
                        g.FillRectangle(b, rc)
                    End Using
                    Using p As New Pen(PvCellGrid.StateColor(t.State), 2)
                        g.DrawRectangle(p, rc)
                    End Using
                Else
                    Using p As New Pen(Palette.Line)
                        g.DrawRectangle(p, rc)
                    End Using
                End If
                Dim fc As Color = If(t.Hidden, Palette.Muted, Palette.Ink)
                If t.State = 3 Then fc = Palette.Muted
                Using sf As New Font(f, If(t.State = 3, FontStyle.Strikeout, FontStyle.Regular))
                    TextRenderer.DrawText(g, label, sf, rc, fc, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                End Using
                x += w + 2
            Next
            Return y + h + 14
        End Function

        ''' <summary>Lưới 5 cột × 5 hàng quanh vùng (ô đầu của vùng), vùng viền cam.</summary>
        Private Function DrawRangeGrid(g As Graphics, f As Font, y As Integer) As Integer
            Dim m As Match = Regex.Match(Card.Range, "^\$?([A-Z]{1,3})\$?(\d+)(?::\$?([A-Z]{1,3})\$?(\d+))?")
            If Not m.Success Then Return y
            Dim c1 As Integer = PvSheetFmt.ColNum(m.Groups(1).Value)
            Dim r1 As Integer = CInt(m.Groups(2).Value)
            Dim c2 As Integer = If(m.Groups(3).Success, PvSheetFmt.ColNum(m.Groups(3).Value), c1)
            Dim r2 As Integer = If(m.Groups(4).Success, CInt(m.Groups(4).Value), r1)
            Dim c0 As Integer = Math.Max(1, c1 - 1)
            Dim r0 As Integer = Math.Max(1, r1 - 1)
            Dim cw As Integer = 60
            Dim rh As Integer = 20
            Dim hw As Integer = 34
            Dim cols As Integer = 7
            Dim rows As Integer = 7
            Using p As New Pen(Palette.Line)
                For i As Integer = 0 To cols - 1
                    Dim rc As New Rectangle(hw + i * cw, y, cw, rh)
                    Using b As New SolidBrush(Palette.Bg)
                        g.FillRectangle(b, rc)
                    End Using
                    g.DrawRectangle(p, rc)
                    TextRenderer.DrawText(g, PvSheetFmt.ColName(c0 + i), f, rc, Palette.Muted, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                Next
                For j As Integer = 0 To rows - 1
                    Dim hr As New Rectangle(0, y + rh * (j + 1), hw, rh)
                    Using b As New SolidBrush(Palette.Bg)
                        g.FillRectangle(b, hr)
                    End Using
                    g.DrawRectangle(p, hr)
                    TextRenderer.DrawText(g, (r0 + j).ToString(), f, hr, Palette.Muted, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                    For i As Integer = 0 To cols - 1
                        g.DrawRectangle(p, hw + i * cw, y + rh * (j + 1), cw, rh)
                    Next
                Next
            End Using
            Dim om As Match = If(Card.OtherRange.Length > 0, Regex.Match(Card.OtherRange, "^\$?([A-Z]{1,3})\$?(\d+)(?::\$?([A-Z]{1,3})\$?(\d+))?"), Nothing)
            If om IsNot Nothing AndAlso om.Success Then
                Dim oc1 As Integer = PvSheetFmt.ColNum(om.Groups(1).Value)
                Dim or1 As Integer = CInt(om.Groups(2).Value)
                Dim oc2 As Integer = If(om.Groups(3).Success, PvSheetFmt.ColNum(om.Groups(3).Value), oc1)
                Dim or2 As Integer = If(om.Groups(4).Success, CInt(om.Groups(4).Value), or1)
                Dim oa As Integer = Math.Max(c0, oc1) - c0
                Dim ob As Integer = Math.Min(c0 + cols - 1, oc2) - c0
                Dim oa2 As Integer = Math.Max(r0, or1) - r0
                Dim ob2 As Integer = Math.Min(r0 + rows - 1, or2) - r0
                If ob >= oa AndAlso ob2 >= oa2 Then
                    Using p As New Pen(Palette.Muted, 2)
                        p.DashStyle = Drawing2D.DashStyle.Dash
                        g.DrawRectangle(p, hw + oa * cw, y + rh * (oa2 + 1), (ob - oa + 1) * cw, (ob2 - oa2 + 1) * rh)
                    End Using
                End If
            End If
            Dim a As Integer = Math.Max(c0, c1) - c0
            Dim b2 As Integer = Math.Min(c0 + cols - 1, c2) - c0
            Dim a2 As Integer = Math.Max(r0, r1) - r0
            Dim b3 As Integer = Math.Min(r0 + rows - 1, r2) - r0
            If b2 >= a AndAlso b3 >= a2 Then
                Using p As New Pen(ColorTranslator.FromHtml("#F59E0B"), 3)
                    g.DrawRectangle(p, hw + a * cw, y + rh * (a2 + 1), (b2 - a + 1) * cw, (b3 - a2 + 1) * rh)
                End Using
            End If
            Return y + rh * (rows + 1) + 8
        End Function
    End Class

End Namespace
