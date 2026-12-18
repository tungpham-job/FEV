Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.Globalization
Imports System.IO
Imports System.IO.Compression
Imports System.Security.Cryptography
Imports System.Xml.Linq

Namespace Core

    ''' <summary>
    ''' Đọc nội dung file Word Open XML (.docx .docm .dotx .dotm) trực tiếp từ gói ZIP, không mở Word.
    ''' Kết quả gom thành 5 nhóm (mỗi nhóm một WorkbookPart, các phần con ngăn bằng dòng "■ tên phần"):
    '''   Nội dung chính (đoạn văn, bảng tại chỗ) · Header, footer và thiết lập trang (kèm chú thích cuối) · Hình nổi, ảnh và control (kèm hộp văn bản)
    '''   · Bình luận · Định dạng chữ (định dạng trực tiếp của từng đoạn).
    ''' Thay đổi theo dõi: lấy văn bản sau khi chấp nhận mọi thay đổi (bỏ phần đã xóa).
    ''' Không đọc: kiểu (style) gốc, công thức, SmartArt/biểu đồ bên trong, thuộc tính tài liệu, ảnh trong header/footer.
    ''' </summary>
    Public NotInheritable Class DocxReader
        Private Sub New()
        End Sub

        Public Const TextType As String = "Văn bản"
        Public Const AuxType As String = "Vùng phụ"
        Public Const ObjectType As String = "Đối tượng"
        Public Const NoteType As String = "Ghi chú"
        Public Const FormatType As String = "Định dạng"
        Public Const MainName As String = "[Word] Nội dung chính"
        Public Const AuxName As String = "[Word] Header, footer và thiết lập trang"
        Public Const ObjectName As String = "[Word] Hình nổi, ảnh và control"
        Public Const CommentName As String = "[Word] Bình luận"
        Public Const FormatName As String = "[Word] Định dạng chữ"

        Private Shared ReadOnly W As XNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main"
        Private Shared ReadOnly Mc As XNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006"
        Private Shared ReadOnly WP As XNamespace = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing"
        Private Shared ReadOnly A As XNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main"
        Private Shared ReadOnly R As XNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
        Private Shared ReadOnly O As XNamespace = "urn:schemas-microsoft-com:office:office"
        Private Const ParaTitle As String = "Văn bản"

        ''' <summary>Đuôi file Word Open XML (có thể đọc thẳng nếu là gói ZIP không mã hóa).</summary>
        Public Shared Function IsOpenXml(path As String) As Boolean
            Dim e As String = IO.Path.GetExtension(path).ToLowerInvariant()
            Return e = ".docx" OrElse e = ".docm" OrElse e = ".dotx" OrElse e = ".dotm"
        End Function

        Public Shared Function IsDocPart(typeName As String) As Boolean
            Return typeName = TextType OrElse typeName = AuxType OrElse typeName = ObjectType OrElse typeName = NoteType OrElse typeName = FormatType
        End Function

        ''' <summary>Đọc các nhóm được chọn trong opts (Nothing: ba nhóm nội dung Chính, Header/footer, Bình luận).</summary>
        Public Shared Function Read(path As String, Optional opts As CompareOptions = Nothing) As List(Of WorkbookPart)
            Dim wMain As Boolean = True, wAux As Boolean = True, wCmt As Boolean = True, wObj As Boolean, wFmt As Boolean
            If opts IsNot Nothing Then
                wMain = opts.DocMain : wAux = opts.DocAux : wCmt = opts.DocComment : wObj = opts.DocObjects : wFmt = opts.DocFormat
            End If
            Dim bytes As Byte() = File.ReadAllBytes(path)
            Dim parts As New List(Of WorkbookPart)()
            Dim opened As ZipArchive
            Try
                opened = New ZipArchive(New MemoryStream(bytes), ZipArchiveMode.Read)
            Catch ex As Exception When TypeOf ex Is InvalidDataException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is ArgumentException
                Throw New Hosts.HostException("File Word rỗng, bị cắt hoặc không phải .docx: " & IO.Path.GetFileName(path))
            End Try
            Using zip As ZipArchive = opened
                Dim body As XDocument = Load(zip, "word/document.xml")
                If body Is Nothing Then Throw New Hosts.HostException("Không đọc được nội dung văn bản (không thấy word/document.xml): " & IO.Path.GetFileName(path))
                Dim bodyEl As XElement = body.Root.Element(W + "body")

                If wMain Then
                    Dim lines As New List(Of String)()
                    Dim n As Integer = 0
                    Dim mainDisp As New List(Of String)()
                    lines.Add(Head(ParaTitle))
                    If bodyEl IsNot Nothing Then WalkBlocks(bodyEl, lines, n, "", ParaTitle, mainDisp, NumCtx.Build(zip))
                    TrimTrailingHead(lines)
                    Dim mp As WorkbookPart = MakePart(MainName, TextType, lines)
                    ' Số thứ tự và kiểu bảng đi kèm từng dòng (Display song song với Text, chỉ Preview dùng; văn bản so sánh không đổi)
                    PadTo(mainDisp, lines.Count)
                    If mainDisp.Count > lines.Count Then mainDisp.RemoveRange(lines.Count, mainDisp.Count - lines.Count)
                    If mainDisp.Any(Function(x) x.Length > 0) Then mp.Display = String.Join(vbLf, mainDisp)
                    parts.Add(mp)
                End If

                If wAux Then
                    Dim lines As New List(Of String)()
                    For Each prefix As String In {"word/header", "word/footer"}
                        For Each en As String In EntryNames(zip, prefix)
                            Dim doc As XDocument = Load(zip, en)
                            If doc Is Nothing Then Continue For
                            Dim nm As String = IO.Path.GetFileNameWithoutExtension(en)
                            Dim sub1 As New List(Of String)()
                            Dim n As Integer = 0
                            WalkBlocks(doc.Root, sub1, n, nm & " · ", nm)
                            If sub1.Any(Function(x) x.Trim().Length > 0) Then
                                lines.Add(Head(nm))
                                lines.AddRange(sub1)
                            End If
                        Next
                    Next
                    AddNotes(zip, "word/footnotes.xml", "footnote", "Chú thích cuối trang", lines)
                    AddNotes(zip, "word/endnotes.xml", "endnote", "Chú thích cuối tài liệu", lines)
                    If bodyEl IsNot Nothing Then AddPageSetup(bodyEl, lines)
                    If lines.Count > 0 Then parts.Add(MakePart(AuxName, AuxType, lines))
                End If

                If wObj Then
                    Dim lines As New List(Of String)()
                    Dim objDisp As New List(Of String)()
                    If bodyEl IsNot Nothing Then AddDrawings(zip, bodyEl, lines, objDisp)
                    PadTo(objDisp, lines.Count)
                    Dim boxes As New List(Of String)()
                    CollectBoxes(body.Root, boxes)
                    For Each en As String In EntryNames(zip, "word/header").Concat(EntryNames(zip, "word/footer"))
                        Dim doc As XDocument = Load(zip, en)
                        If doc IsNot Nothing Then CollectBoxes(doc.Root, boxes)
                    Next
                    If boxes.Count > 0 Then
                        lines.Add(Head("Hộp văn bản"))
                        lines.AddRange(boxes)
                    End If
                    PadTo(objDisp, lines.Count)
                    If bodyEl IsNot Nothing Then AddControls(bodyEl, lines)
                    PadTo(objDisp, lines.Count)
                    If lines.Count > 0 Then
                        Dim op As WorkbookPart = MakePart(ObjectName, ObjectType, lines)
                        ' Ảnh thu nhỏ đi kèm từng dòng (Display song song với Text, chỉ Preview dùng; văn bản so sánh không đổi)
                        If objDisp.Any(Function(x) x.Length > 0) Then op.Display = String.Join(vbLf, objDisp)
                        parts.Add(op)
                    End If
                End If

                If wCmt Then
                    Dim lines As New List(Of String)()
                    Dim cmDisp As New List(Of String)()
                    AddComments(zip, bodyEl, lines, cmDisp)
                    If lines.Count > 0 Then
                        Dim cp As WorkbookPart = MakePart(CommentName, NoteType, lines)
                        ' Vị trí và chữ được bình luận, song song với từng bình luận (chỉ Preview dùng)
                        If cmDisp.Any(Function(x) x.Length > 1) Then cp.Display = String.Join(vbLf, cmDisp)
                        parts.Add(cp)
                    End If
                End If

                If wFmt Then
                    Dim lines As New List(Of String)()
                    Dim disp As New List(Of String)()
                    If bodyEl IsNot Nothing Then AddFormat(bodyEl, lines, LoadStyles(zip), disp)
                    If lines.Count > 0 Then
                        Dim fp As WorkbookPart = MakePart(FormatName, FormatType, lines)
                        fp.Display = String.Join(vbLf, disp)
                        parts.Add(fp)
                    End If
                End If
            End Using
            Return parts
        End Function

        Private Shared Function Head(title As String) As String
            Return "■ " & title
        End Function

        Private Shared Sub TrimTrailingHead(lines As List(Of String))
            Do While lines.Count > 0 AndAlso lines(lines.Count - 1).StartsWith("■ ", StringComparison.Ordinal) AndAlso lines(lines.Count - 1) = Head(ParaTitle)
                lines.RemoveAt(lines.Count - 1)
            Loop
        End Sub

        Private Shared Function MakePart(name As String, typeName As String, lines As List(Of String)) As WorkbookPart
            Return New WorkbookPart With {.Name = name, .TypeName = typeName, .Text = String.Join(vbLf, lines), .Count = lines.Count}
        End Function

        Private Shared Function Load(zip As ZipArchive, entryName As String) As XDocument
            Dim e As ZipArchiveEntry = zip.GetEntry(entryName)
            If e Is Nothing Then Return Nothing
            Using s As Stream = e.Open()
                Return XDocument.Load(s)
            End Using
        End Function

        ''' <summary>Tên các entry bắt đầu bằng prefix và đuôi .xml (header1.xml, header2.xml...), sắp theo số thứ tự.</summary>
        Private Shared Function EntryNames(zip As ZipArchive, prefix As String) As List(Of String)
            Dim res As New List(Of String)()
            For Each e As ZipArchiveEntry In zip.Entries
                If e.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) AndAlso e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) AndAlso
                   e.FullName.IndexOf("/", prefix.Length, StringComparison.Ordinal) < 0 Then res.Add(e.FullName)
            Next
            res.Sort(Function(a1, b1)
                         Dim na As Integer = NumberIn(a1), nb As Integer = NumberIn(b1)
                         Return If(na <> nb, na.CompareTo(nb), String.Compare(a1, b1, StringComparison.OrdinalIgnoreCase))
                     End Function)
            Return res
        End Function

        Private Shared Function NumberIn(s As String) As Integer
            Dim digits As String = New String(IO.Path.GetFileNameWithoutExtension(s).Where(Function(c) Char.IsDigit(c)).ToArray())
            Dim n As Integer
            Return If(Integer.TryParse(digits, n), n, 0)
        End Function

        Private Shared Sub AddNotes(zip As ZipArchive, entryName As String, itemName As String, title As String, lines As List(Of String))
            Dim doc As XDocument = Load(zip, entryName)
            If doc Is Nothing Then Return
            Dim sub1 As New List(Of String)()
            For Each nt As XElement In doc.Root.Elements(W + itemName)
                Dim kind As String = CStr(nt.Attribute(W + "type"))
                If kind = "separator" OrElse kind = "continuationSeparator" OrElse kind = "continuationNotice" Then Continue For
                Dim id As String = CStr(nt.Attribute(W + "id"))
                Dim one As New List(Of String)()
                Dim n As Integer = 0
                WalkBlocks(nt, one, n, "", "")
                For Each l As String In one
                    If l.StartsWith("■ ", StringComparison.Ordinal) OrElse l.Trim().Length = 0 Then Continue For
                    sub1.Add("[" & id & "] " & l)
                Next
            Next
            If sub1.Count > 0 Then
                lines.Add(Head(title))
                lines.AddRange(sub1)
            End If
        End Sub

        Private Shared Sub AddComments(zip As ZipArchive, bodyEl As XElement, lines As List(Of String), disp As List(Of String))
            Dim doc As XDocument = Load(zip, "word/comments.xml")
            If doc Is Nothing Then Return
            Dim anchors As Dictionary(Of String, String) = If(bodyEl IsNot Nothing, CommentAnchors(bodyEl), New Dictionary(Of String, String)())
            For Each c As XElement In doc.Root.Elements(W + "comment")
                Dim author As String = CStr(c.Attribute(W + "author"))
                Dim one As New List(Of String)()
                Dim n As Integer = 0
                WalkBlocks(c, one, n, "", "")
                Dim text As String = String.Join(" / ", one.Where(Function(x) x.Trim().Length > 0 AndAlso Not x.StartsWith("■ ", StringComparison.Ordinal)))
                lines.Add("[" & If(author, "") & "] " & text)
                Dim an As String = Nothing
                Dim cid As String = CStr(c.Attribute(W + "id"))
                disp.Add(If(cid IsNot Nothing AndAlso anchors.TryGetValue(cid, an), an, Chr(31)))
            Next
        End Sub

        ''' <summary>Cho mỗi bình luận: nhãn vị trí ("p12" = đoạn 12 theo cách đếm của Nội dung chính, "t2r3" = bảng 2 hàng 3) + ký tự 31 + chữ được bình luận (tối đa 80 ký tự).</summary>
        Private Shared Function CommentAnchors(bodyEl As XElement) As Dictionary(Of String, String)
            Dim res As New Dictionary(Of String, String)(StringComparer.Ordinal)
            If bodyEl.Descendants(W + "commentRangeStart").FirstOrDefault() Is Nothing Then Return res
            Dim labels As New Dictionary(Of XElement, String)()
            Dim paraNo As Integer = 0, tableNo As Integer = 0
            LabelParas(bodyEl, labels, paraNo, tableNo)
            Dim open As New Dictionary(Of String, System.Text.StringBuilder)(StringComparer.Ordinal)
            Dim lab As New Dictionary(Of String, String)(StringComparer.Ordinal)
            For Each el As XElement In bodyEl.Descendants()
                Dim nm As XName = el.Name
                If nm = W + "commentRangeStart" Then
                    Dim id As String = CStr(el.Attribute(W + "id"))
                    If id Is Nothing Then Continue For
                    Dim p As XElement = el.Ancestors(W + "p").FirstOrDefault()
                    Dim lb As String = Nothing
                    If p Is Nothing OrElse Not labels.TryGetValue(p, lb) Then lb = ""
                    open(id) = New System.Text.StringBuilder()
                    lab(id) = lb
                ElseIf nm = W + "commentRangeEnd" Then
                    Dim id As String = CStr(el.Attribute(W + "id"))
                    Dim sb As System.Text.StringBuilder = Nothing
                    If id IsNot Nothing AndAlso open.TryGetValue(id, sb) Then
                        res(id) = lab(id) & Chr(31) & Shorten(sb.ToString())
                        open.Remove(id)
                    End If
                ElseIf nm = W + "t" AndAlso open.Count > 0 Then
                    If el.Ancestors(Mc + "Fallback").Any() Then Continue For
                    For Each sb As System.Text.StringBuilder In open.Values
                        If sb.Length < 400 Then sb.Append(el.Value)
                    Next
                End If
            Next
            For Each kv As KeyValuePair(Of String, System.Text.StringBuilder) In open
                res(kv.Key) = lab(kv.Key) & Chr(31) & Shorten(kv.Value.ToString())
            Next
            Return res
        End Function

        Private Shared Function Shorten(s As String) As String
            Dim v As String = System.Text.RegularExpressions.Regex.Replace(If(s, ""), "\s+", " ").Trim()
            Return If(v.Length > 80, v.Substring(0, 80) & "…", v)
        End Function

        ''' <summary>Gán nhãn vị trí cho từng đoạn theo cùng cách đếm với WalkBlocks (đoạn không trống đếm liên tục; đoạn trong bảng mang nhãn bảng và hàng).</summary>
        Private Shared Sub LabelParas(container As XElement, labels As Dictionary(Of XElement, String), ByRef paraNo As Integer, ByRef tableNo As Integer)
            For Each el As XElement In container.Elements()
                Dim nm As XName = el.Name
                If nm = W + "p" Then
                    If ParaText(el).Trim().Length > 0 Then paraNo += 1
                    labels(el) = "p" & Math.Max(1, paraNo)
                ElseIf nm = W + "tbl" Then
                    tableNo += 1
                    Dim rowNo As Integer = 0
                    For Each tr As XElement In el.Elements(W + "tr")
                        rowNo += 1
                        For Each p As XElement In tr.Descendants(W + "p")
                            labels(p) = "t" & tableNo & "r" & rowNo
                        Next
                    Next
                ElseIf nm = W + "sdt" Then
                    Dim content As XElement = el.Element(W + "sdtContent")
                    If content IsNot Nothing Then LabelParas(content, labels, paraNo, tableNo)
                ElseIf nm = W + "ins" OrElse nm = W + "customXml" OrElse nm = W + "smartTag" Then
                    LabelParas(el, labels, paraNo, tableNo)
                End If
            Next
        End Sub

        Private Shared Sub PadTo(disp As List(Of String), count As Integer)
            Do While disp.Count < count
                disp.Add("")
            Loop
        End Sub
        ''' <summary>Duyệt các khối: đoạn văn thành một dòng (bỏ đoạn trống), bảng thành "■ Bảng n" kèm từng hàng ngay tại chỗ rồi quay lại tiêu đề resume.</summary>
        Private Shared Sub WalkBlocks(container As XElement, lines As List(Of String), ByRef tableNo As Integer, prefix As String, backTitle As String,
                                      Optional disp As List(Of String) = Nothing, Optional nc As NumCtx = Nothing)
            For Each el As XElement In container.Elements()
                Dim nm As XName = el.Name
                If nm = W + "p" Then
                    Dim t As String = ParaText(el)
                    ' đếm số thứ tự cả với đoạn trống (Word vẫn đếm), nhưng chỉ ghi nhãn cho đoạn có chữ
                    Dim lab As String = If(nc IsNot Nothing, nc.LabelOf(el), "")
                    If t.Trim().Length > 0 Then
                        lines.Add(t)
                        If disp IsNot Nothing Then
                            PadTo(disp, lines.Count - 1)
                            disp.Add(lab)
                        End If
                    End If
                ElseIf nm = W + "tbl" Then
                    tableNo += 1
                    lines.Add(Head(prefix & "Bảng " & tableNo))
                    If disp IsNot Nothing Then
                        PadTo(disp, lines.Count - 1)
                        disp.Add("tb" & ChrW(31) & If(nc Is Nothing OrElse nc.TableHasBorders(el), "1", "0"))
                    End If
                    lines.AddRange(TableLines(el))
                    If backTitle.Length > 0 Then lines.Add(Head(backTitle))
                ElseIf nm = W + "sdt" Then
                    Dim content As XElement = el.Element(W + "sdtContent")
                    If content IsNot Nothing Then WalkBlocks(content, lines, tableNo, prefix, backTitle, disp, nc)
                ElseIf nm = W + "ins" OrElse nm = W + "customXml" OrElse nm = W + "smartTag" Then
                    WalkBlocks(el, lines, tableNo, prefix, backTitle, disp, nc)
                End If
            Next
        End Sub

        ''' <summary>Số thứ tự và kiểu bảng của Word (v1.57.0, vẽ gần đúng cho Preview): đọc numbering.xml, numPr của đoạn hoặc kiểu đoạn, viền bảng từ tblBorders hoặc kiểu bảng.</summary>
        Private NotInheritable Class NumCtx
            Private Class Lvl
                Public Fmt As String = "decimal"
                Public Text As String = "%1."
                Public Start As Integer = 1
            End Class
            Private ReadOnly _abs As New Dictionary(Of String, Dictionary(Of Integer, Lvl))()
            Private ReadOnly _num As New Dictionary(Of String, String)()
            Private ReadOnly _count As New Dictionary(Of String, Integer())()
            Private ReadOnly _paraStyleNum As New Dictionary(Of String, XElement)()
            Private ReadOnly _paraBased As New Dictionary(Of String, String)()
            Private ReadOnly _tblBorder As New Dictionary(Of String, Boolean)()
            Private ReadOnly _tblBased As New Dictionary(Of String, String)()

            Public Shared Function Build(zip As ZipArchive) As NumCtx
                Dim c As New NumCtx()
                Try
                    Dim nd As XDocument = Load(zip, "word/numbering.xml")
                    If nd IsNot Nothing Then
                        For Each an As XElement In nd.Root.Elements(W + "abstractNum")
                            Dim id As String = CStr(an.Attribute(W + "abstractNumId"))
                            If id Is Nothing Then Continue For
                            Dim lv As New Dictionary(Of Integer, Lvl)()
                            For Each l As XElement In an.Elements(W + "lvl")
                                Dim il As Integer
                                If Not Integer.TryParse(CStr(l.Attribute(W + "ilvl")), il) Then Continue For
                                Dim x As New Lvl()
                                Dim e1 As XElement = l.Element(W + "numFmt")
                                If e1 IsNot Nothing Then x.Fmt = If(CStr(e1.Attribute(W + "val")), "decimal")
                                e1 = l.Element(W + "lvlText")
                                If e1 IsNot Nothing Then x.Text = If(CStr(e1.Attribute(W + "val")), "")
                                e1 = l.Element(W + "start")
                                If e1 IsNot Nothing Then Integer.TryParse(CStr(e1.Attribute(W + "val")), x.Start)
                                lv(il) = x
                            Next
                            c._abs(id) = lv
                        Next
                        For Each n As XElement In nd.Root.Elements(W + "num")
                            Dim id As String = CStr(n.Attribute(W + "numId"))
                            Dim ai As XElement = n.Element(W + "abstractNumId")
                            If id IsNot Nothing AndAlso ai IsNot Nothing Then c._num(id) = CStr(ai.Attribute(W + "val"))
                        Next
                    End If
                    Dim sd As XDocument = Load(zip, "word/styles.xml")
                    If sd IsNot Nothing Then
                        For Each st As XElement In sd.Root.Elements(W + "style")
                            Dim sid As String = CStr(st.Attribute(W + "styleId"))
                            If sid Is Nothing Then Continue For
                            Dim bo As XElement = st.Element(W + "basedOn")
                            Dim based As String = If(bo IsNot Nothing, CStr(bo.Attribute(W + "val")), Nothing)
                            If CStr(st.Attribute(W + "type")) = "paragraph" Then
                                Dim pp As XElement = st.Element(W + "pPr")
                                If pp IsNot Nothing AndAlso pp.Element(W + "numPr") IsNot Nothing Then c._paraStyleNum(sid) = pp.Element(W + "numPr")
                                If based IsNot Nothing Then c._paraBased(sid) = based
                            ElseIf CStr(st.Attribute(W + "type")) = "table" Then
                                Dim tp As XElement = st.Element(W + "tblPr")
                                If tp IsNot Nothing AndAlso tp.Element(W + "tblBorders") IsNot Nothing Then c._tblBorder(sid) = HasLines(tp.Element(W + "tblBorders"))
                                If based IsNot Nothing Then c._tblBased(sid) = based
                            End If
                        Next
                    End If
                Catch
                    ' hỏng numbering.xml hoặc styles.xml: không có nhãn, bảng vẽ có viền như trước
                End Try
                Return c
            End Function

            Private Shared Function HasLines(b As XElement) As Boolean
                For Each e As XElement In b.Elements()
                    Dim v As String = CStr(e.Attribute(W + "val"))
                    If v IsNot Nothing AndAlso v <> "nil" AndAlso v <> "none" Then Return True
                Next
                Return False
            End Function

            Public Function TableHasBorders(tbl As XElement) As Boolean
                Dim tp As XElement = tbl.Element(W + "tblPr")
                If tp IsNot Nothing Then
                    Dim b As XElement = tp.Element(W + "tblBorders")
                    If b IsNot Nothing Then Return HasLines(b)
                    Dim ts As XElement = tp.Element(W + "tblStyle")
                    Dim sid As String = If(ts IsNot Nothing, CStr(ts.Attribute(W + "val")), Nothing)
                    Dim guard As Integer = 0
                    While sid IsNot Nothing AndAlso guard < 10
                        Dim v As Boolean
                        If _tblBorder.TryGetValue(sid, v) Then Return v
                        If Not _tblBased.TryGetValue(sid, sid) Then sid = Nothing
                        guard += 1
                    End While
                End If
                ' không có tblBorders và kiểu bảng: xem ô đầu có viền riêng không
                Dim cb As XElement = tbl.Descendants(W + "tcBorders").FirstOrDefault()
                Return cb IsNot Nothing AndAlso HasLines(cb)
            End Function

            Private Function NumPrOf(p As XElement) As XElement
                Dim pp As XElement = p.Element(W + "pPr")
                If pp Is Nothing Then Return Nothing
                Dim np As XElement = pp.Element(W + "numPr")
                If np IsNot Nothing Then Return np
                Dim ps As XElement = pp.Element(W + "pStyle")
                Dim sid As String = If(ps IsNot Nothing, CStr(ps.Attribute(W + "val")), Nothing)
                Dim guard As Integer = 0
                While sid IsNot Nothing AndAlso guard < 10
                    Dim x As XElement = Nothing
                    If _paraStyleNum.TryGetValue(sid, x) Then Return x
                    If Not _paraBased.TryGetValue(sid, sid) Then sid = Nothing
                    guard += 1
                End While
                Return Nothing
            End Function

            ''' <summary>Nhãn số thứ tự của đoạn kèm cấp (nhãn + ký tự 31 + cấp), rỗng nếu đoạn không đánh số. Đếm tiếp bộ đếm theo danh sách.</summary>
            Public Function LabelOf(p As XElement) As String
                Try
                    Dim np As XElement = NumPrOf(p)
                    If np Is Nothing Then Return ""
                    Dim ne As XElement = np.Element(W + "numId")
                    Dim nid As String = If(ne IsNot Nothing, CStr(ne.Attribute(W + "val")), Nothing)
                    If nid Is Nothing OrElse nid = "0" Then Return ""
                    Dim le As XElement = np.Element(W + "ilvl")
                    Dim lvl As Integer = 0
                    If le IsNot Nothing Then Integer.TryParse(CStr(le.Attribute(W + "val")), lvl)
                    lvl = Math.Max(0, Math.Min(8, lvl))
                    Dim aid As String = Nothing
                    If Not _num.TryGetValue(nid, aid) Then Return ""
                    Dim lv As Dictionary(Of Integer, Lvl) = Nothing
                    If Not _abs.TryGetValue(aid, lv) Then Return ""
                    Dim cnt As Integer() = Nothing
                    If Not _count.TryGetValue(aid, cnt) Then
                        cnt = New Integer(8) {}
                        For i As Integer = 0 To 8
                            cnt(i) = Integer.MinValue
                        Next
                        _count(aid) = cnt
                    End If
                    Dim cur As Lvl = Nothing
                    If Not lv.TryGetValue(lvl, cur) Then cur = New Lvl()
                    cnt(lvl) = If(cnt(lvl) = Integer.MinValue, cur.Start, cnt(lvl) + 1)
                    For i As Integer = lvl + 1 To 8
                        cnt(i) = Integer.MinValue
                    Next
                    If cur.Fmt = "bullet" Then Return ChrW(8226) & ChrW(31) & lvl
                    If cur.Fmt = "none" Then Return ""
                    Dim res As String = cur.Text
                    For i As Integer = 0 To 8
                        Dim token As String = "%" & (i + 1)
                        If res.Contains(token) Then
                            Dim lf As Lvl = Nothing
                            Dim fmt As String = If(lv.TryGetValue(i, lf), lf.Fmt, "decimal")
                            Dim v As Integer = If(cnt(i) = Integer.MinValue, If(lf IsNot Nothing, lf.Start, 1), cnt(i))
                            res = res.Replace(token, FormatNum(v, fmt))
                        End If
                    Next
                    Return res & ChrW(31) & lvl
                Catch
                    Return ""
                End Try
            End Function

            Private Shared Function FormatNum(v As Integer, f As String) As String
                Select Case f
                    Case "lowerLetter" : Return Letters(v, False)
                    Case "upperLetter" : Return Letters(v, True)
                    Case "lowerRoman" : Return Roman(v).ToLowerInvariant()
                    Case "upperRoman" : Return Roman(v)
                    Case "decimalZero" : Return v.ToString("00")
                    Case "decimalFullWidth", "decimalFullWidth2" : Return FullDigits(v)
                    Case "decimalEnclosedCircle", "decimalEnclosedCircleChinese" : Return Circled(v)
                    Case "decimalEnclosedParen" : Return If(v >= 1 AndAlso v <= 20, ChrW(&H2473 + v), v.ToString())
                    Case "decimalEnclosedFullstop" : Return If(v >= 1 AndAlso v <= 20, ChrW(&H2487 + v), v.ToString())
                    Case "ideographDigital" : Return IdeoDigits(v)
                    Case "japaneseCounting", "chineseCounting", "chineseCountingThousand", "ideographLegalTraditional" : Return CjkCount(v, "〇一二三四五六七八九", "十", False)
                    Case "japaneseLegal", "chineseLegalSimplified" : Return CjkCount(v, "〇壱弐参四伍六七八九", "拾", True)
                    Case "ideographTraditional" : Return Pick(v, "甲乙丙丁戊己庚辛壬癸")
                    Case "ideographZodiac" : Return Pick(v, "子丑寅卯辰巳午未申酉戌亥")
                    Case "aiueo" : Return Pick(v, "ｱｲｳｴｵｶｷｸｹｺｻｼｽｾｿﾀﾁﾂﾃﾄﾅﾆﾇﾈﾉﾊﾋﾌﾍﾎﾏﾐﾑﾒﾓﾔﾕﾖﾗﾘﾙﾚﾛﾜｦﾝ")
                    Case "aiueoFullWidth" : Return Pick(v, "アイウエオカキクケコサシスセソタチツテトナニヌネノハヒフヘホマミムメモヤユヨラリルレロワヲン")
                    Case "iroha" : Return Pick(v, "ｲﾛﾊﾆﾎﾍﾄﾁﾘﾇﾙｦﾜｶﾖﾀﾚｿﾂﾈﾅﾗﾑｳヰﾉｵｸﾔﾏｹﾌｺｴﾃｱｻｷﾕﾒﾐｼヱﾋﾓｾｽ")
                    Case "irohaFullWidth" : Return Pick(v, "イロハニホヘトチリヌルヲワカヨタレソツネナラムウヰノオクヤマケフコエテアサキユメミシヱヒモセス")
                    Case Else : Return v.ToString()
                End Select
            End Function

            ' Các kiểu số thứ tự Nhật (v1.58.2). Chưa kiểm chứng với file Word thật của người dùng
            Private Shared Function Pick(v As Integer, set1 As String) As String
                If v < 1 Then Return v.ToString()
                Dim n As Integer = set1.Length
                Dim s As String = set1((v - 1) Mod n).ToString()
                Return If(v > n, s & s, s)
            End Function

            Private Shared Function FullDigits(v As Integer) As String
                Dim sb As New System.Text.StringBuilder()
                For Each ch As Char In v.ToString()
                    sb.Append(If(ch >= "0"c AndAlso ch <= "9"c, ChrW(&HFF10 + (AscW(ch) - 48)), ch))
                Next
                Return sb.ToString()
            End Function

            Private Shared Function Circled(v As Integer) As String
                If v >= 1 AndAlso v <= 20 Then Return ChrW(&H2460 + v - 1)
                If v >= 21 AndAlso v <= 35 Then Return ChrW(&H3251 + v - 21)
                If v >= 36 AndAlso v <= 50 Then Return ChrW(&H32B1 + v - 36)
                Return v.ToString()
            End Function

            Private Shared Function IdeoDigits(v As Integer) As String
                Dim d As String = "〇一二三四五六七八九"
                Dim sb As New System.Text.StringBuilder()
                For Each ch As Char In v.ToString()
                    sb.Append(If(ch >= "0"c AndAlso ch <= "9"c, d(AscW(ch) - 48), ch))
                Next
                Return sb.ToString()
            End Function

            Private Shared Function CjkCount(v As Integer, digits As String, ten As String, legal As Boolean) As String
                If v < 1 OrElse v > 9999 Then Return v.ToString()
                Dim sb As New System.Text.StringBuilder()
                Dim units As String() = {"", ten, "百", "千"}
                Dim s As String = v.ToString()
                For i As Integer = 0 To s.Length - 1
                    Dim dg As Integer = AscW(s(i)) - 48
                    Dim pos As Integer = s.Length - 1 - i
                    If dg = 0 Then Continue For
                    If dg = 1 AndAlso pos > 0 AndAlso Not legal Then
                        sb.Append(units(pos))
                    Else
                        sb.Append(digits(dg)).Append(units(pos))
                    End If
                Next
                Return sb.ToString()
            End Function

            Private Shared Function Letters(v As Integer, upper As Boolean) As String
                If v < 1 Then Return v.ToString()
                Dim s As String = ""
                Dim n As Integer = v
                While n > 0
                    n -= 1
                    s = ChrW(Asc("a"c) + n Mod 26) & s
                    n \= 26
                End While
                Return If(upper, s.ToUpperInvariant(), s)
            End Function

            Private Shared Function Roman(v As Integer) As String
                If v < 1 OrElse v > 3999 Then Return v.ToString()
                Dim vals As Integer() = {1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1}
                Dim syms As String() = {"M", "CM", "D", "CD", "C", "XC", "L", "XL", "X", "IX", "V", "IV", "I"}
                Dim sb As New System.Text.StringBuilder()
                Dim n As Integer = v
                For i As Integer = 0 To vals.Length - 1
                    While n >= vals(i)
                        sb.Append(syms(i))
                        n -= vals(i)
                    End While
                Next
                Return sb.ToString()
            End Function
        End Class

        Private Shared Function TableLines(tbl As XElement) As List(Of String)
            Dim rows As New List(Of String)()
            For Each tr As XElement In tbl.Elements(W + "tr")
                Dim cells As New List(Of String)()
                For Each tc As XElement In tr.Elements(W + "tc")
                    Dim parts As New List(Of String)()
                    For Each p As XElement In tc.Descendants(W + "p")
                        If InsideBox(p, tc) Then Continue For
                        Dim t As String = ParaText(p)
                        If t.Trim().Length > 0 Then parts.Add(t)
                    Next
                    ' Ô gộp (v1.58.3): gridSpan thêm các ô đệm U+2060 để cột thẳng hàng, vMerge tiếp nối ghi U+2061
                    Dim tcPr As XElement = tc.Element(W + "tcPr")
                    Dim vm As XElement = If(tcPr Is Nothing, Nothing, tcPr.Element(W + "vMerge"))
                    Dim gs As XElement = If(tcPr Is Nothing, Nothing, tcPr.Element(W + "gridSpan"))
                    Dim vcont As Boolean = vm IsNot Nothing AndAlso Not String.Equals(CStr(vm.Attribute(W + "val")), "restart", StringComparison.Ordinal)
                    Dim span As Integer = 1
                    If gs IsNot Nothing Then Integer.TryParse(CStr(gs.Attribute(W + "val")), span)
                    cells.Add(If(vcont AndAlso parts.Count = 0, ChrW(&H2061).ToString(), String.Join(" / ", parts)))
                    For k As Integer = 2 To Math.Min(span, 60)
                        cells.Add(ChrW(&H2060).ToString())
                    Next
                Next
                rows.Add(String.Join(" | ", cells))
            Next
            Return rows
        End Function

        Private Shared Function InsideBox(p As XElement, container As XElement) As Boolean
            For Each a1 As XElement In p.Ancestors()
                If a1 Is container Then Return False
                If a1.Name = W + "txbxContent" Then Return True
            Next
            Return False
        End Function

        ''' <summary>Gom đoạn văn trong hộp văn bản (bỏ nhánh mc:Fallback vì trùng nội dung với nhánh Choice).</summary>
        Private Shared Sub CollectBoxes(root As XElement, boxes As List(Of String))
            For Each bx As XElement In root.Descendants(W + "txbxContent")
                If bx.Ancestors(Mc + "Fallback").Any() Then Continue For
                If bx.Ancestors(W + "txbxContent").Any() Then Continue For
                For Each p As XElement In bx.Descendants(W + "p")
                    Dim t As String = ParaText(p)
                    If t.Trim().Length > 0 Then boxes.Add(t)
                Next
            Next
        End Sub

        Private Shared Function ParaText(p As XElement) As String
            Dim sb As New System.Text.StringBuilder()
            AppendRuns(p, sb)
            Return sb.ToString()
        End Function

        Private Shared Function RunText(r As XElement) As String
            Dim sb As New System.Text.StringBuilder()
            For Each c As XElement In r.Elements()
                Dim cn As XName = c.Name
                If cn = W + "t" Then
                    sb.Append(c.Value)
                ElseIf cn = W + "tab" Then
                    sb.Append(vbTab)
                ElseIf cn = W + "br" OrElse cn = W + "cr" Then
                    sb.Append(" ")
                ElseIf cn = W + "noBreakHyphen" Then
                    sb.Append("-")
                End If
            Next
            Return sb.ToString()
        End Function

        Private Shared Sub AppendRuns(node As XElement, sb As System.Text.StringBuilder)
            For Each el As XElement In node.Elements()
                Dim nm As XName = el.Name
                If nm = W + "r" Then
                    sb.Append(RunText(el))
                ElseIf nm = W + "del" OrElse nm = W + "moveFrom" OrElse nm = W + "pPr" OrElse nm = W + "rPr" OrElse nm = W + "txbxContent" Then
                    ' văn bản đã xóa, thuộc tính, hộp văn bản (gom riêng): không đưa vào dòng
                ElseIf nm = Mc + "AlternateContent" OrElse nm = Mc + "Fallback" Then
                    ' hình, hộp văn bản: không có chữ trực tiếp
                Else
                    AppendRuns(el, sb)
                End If
            Next
        End Sub

        ' ---------- Thiết lập trang ----------
        Private Shared Function Mm(twips As String) As String
            Dim v As Double
            If Not Double.TryParse(If(twips, ""), NumberStyles.Float, CultureInfo.InvariantCulture, v) Then Return "?"
            Return (v / 56.6929).ToString("0.#", CultureInfo.InvariantCulture)
        End Function

        Private Shared Sub AddPageSetup(bodyEl As XElement, lines As List(Of String))
            Dim n As Integer = 0
            Dim sub1 As New List(Of String)()
            For Each sp As XElement In bodyEl.Descendants(W + "sectPr")
                If sp.Ancestors(W + "sectPrChange").Any() Then Continue For
                n += 1
                Dim sz As XElement = sp.Element(W + "pgSz")
                Dim mar As XElement = sp.Element(W + "pgMar")
                Dim cols As XElement = sp.Element(W + "cols")
                Dim s As String = "Phần " & n & ": "
                If sz IsNot Nothing Then
                    s &= "giấy " & Mm(CStr(sz.Attribute(W + "w"))) & " x " & Mm(CStr(sz.Attribute(W + "h"))) & " mm" &
                         If(CStr(sz.Attribute(W + "orient")) = "landscape", ", ngang", ", dọc")
                End If
                If mar IsNot Nothing Then
                    s &= "; lề trên " & Mm(CStr(mar.Attribute(W + "top"))) & " dưới " & Mm(CStr(mar.Attribute(W + "bottom"))) &
                         " trái " & Mm(CStr(mar.Attribute(W + "left"))) & " phải " & Mm(CStr(mar.Attribute(W + "right"))) & " mm"
                End If
                Dim nc As String = If(cols IsNot Nothing, CStr(cols.Attribute(W + "num")), Nothing)
                s &= "; " & If(nc, "1") & " cột"
                If sp.Element(W + "titlePg") IsNot Nothing Then s &= "; trang đầu khác"
                sub1.Add(s)
            Next
            If sub1.Count > 0 Then
                lines.Add(Head("Thiết lập trang"))
                lines.AddRange(sub1)
            End If
        End Sub

        ' ---------- Hình, ảnh, control ----------
        Private Shared Function LoadRels(zip As ZipArchive, entryName As String) As Dictionary(Of String, String)
            Dim d As New Dictionary(Of String, String)(StringComparer.Ordinal)
            Dim doc As XDocument = Load(zip, entryName)
            If doc Is Nothing Then Return d
            For Each r1 As XElement In doc.Root.Elements()
                Dim id As String = CStr(r1.Attribute("Id"))
                Dim tg As String = CStr(r1.Attribute("Target"))
                If id IsNot Nothing AndAlso tg IsNot Nothing Then d(id) = tg
            Next
            Return d
        End Function

        Private Shared Function EmuMm(v As String) As String
            Dim d As Double
            If Not Double.TryParse(If(v, ""), NumberStyles.Float, CultureInfo.InvariantCulture, d) Then Return "?"
            Return (d / 36000.0).ToString("0.#", CultureInfo.InvariantCulture)
        End Function

        Private Shared Function HashOf(zip As ZipArchive, target As String) As String
            Try
                Dim t As String = target.TrimStart("/"c)
                If Not t.StartsWith("word/", StringComparison.OrdinalIgnoreCase) Then t = "word/" & t
                Dim e As ZipArchiveEntry = zip.GetEntry(t)
                If e Is Nothing Then Return Nothing
                Using s As Stream = e.Open(), sha As SHA256 = SHA256.Create()
                    Return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "").Substring(0, 8).ToLowerInvariant()
                End Using
            Catch
                Return Nothing
            End Try
        End Function

        Private Shared Function PosText(pos As XElement, axis As String) As String
            If pos Is Nothing Then Return ""
            Dim rel As String = CStr(pos.Attribute("relativeFrom"))
            Dim off As XElement = pos.Element(WP + "posOffset")
            Dim al As XElement = pos.Element(WP + "align")
            Dim v As String = If(off IsNot Nothing, EmuMm(off.Value) & " mm", If(al IsNot Nothing, al.Value, ""))
            Return axis & "=" & v & If(rel IsNot Nothing, " (" & rel & ")", "")
        End Function

        Private Shared Sub AddDrawings(zip As ZipArchive, bodyEl As XElement, lines As List(Of String), disp As List(Of String))
            Dim rels As Dictionary(Of String, String) = LoadRels(zip, "word/_rels/document.xml.rels")
            Dim sub1 As New List(Of String)()
            Dim subDisp As New List(Of String)()
            Dim thumbCount As Integer = 0
            For Each d As XElement In bodyEl.Descendants()
                If d.Name <> WP + "inline" AndAlso d.Name <> WP + "anchor" Then Continue For
                If d.Ancestors(Mc + "Fallback").Any() Then Continue For
                Dim dp As XElement = d.Element(WP + "docPr")
                Dim ext As XElement = d.Element(WP + "extent")
                Dim gd As XElement = d.Descendants(A + "graphicData").FirstOrDefault()
                Dim uri As String = If(gd IsNot Nothing, CStr(gd.Attribute("uri")), "")
                Dim kind As String = "Hình"
                If uri.EndsWith("/picture", StringComparison.Ordinal) Then
                    kind = "Ảnh"
                ElseIf uri.EndsWith("/chart", StringComparison.Ordinal) Then
                    kind = "Biểu đồ"
                ElseIf uri.EndsWith("/diagram", StringComparison.Ordinal) Then
                    kind = "SmartArt"
                ElseIf uri.EndsWith("wordprocessingGroup", StringComparison.Ordinal) Then
                    kind = "Nhóm hình"
                End If
                Dim s As String = kind & ": " & If(dp IsNot Nothing, CStr(dp.Attribute("name")), "")
                If ext IsNot Nothing Then s &= " · " & EmuMm(CStr(ext.Attribute("cx"))) & " x " & EmuMm(CStr(ext.Attribute("cy"))) & " mm"
                If d.Name = WP + "anchor" Then
                    s &= " · nổi: " & PosText(d.Element(WP + "positionH"), "x") & ", " & PosText(d.Element(WP + "positionV"), "y")
                Else
                    s &= " · trong dòng chữ"
                End If
                Dim blip As XElement = d.Descendants(A + "blip").FirstOrDefault()
                If blip IsNot Nothing Then
                    Dim rid As String = CStr(blip.Attribute(R + "embed"))
                    Dim target As String = Nothing
                    If rid IsNot Nothing AndAlso rels.TryGetValue(rid, target) Then
                        Dim h As String = HashOf(zip, target)
                        If h IsNot Nothing Then s &= " · nội dung ảnh " & h
                        If thumbCount < MaxThumbs Then
                            Dim th As String = Thumb(zip, target)
                            If th.Length > 0 Then thumbCount += 1
                            subDisp.Add(th)
                            sub1.Add(s)
                            Continue For
                        End If
                    End If
                End If
                subDisp.Add("")
                sub1.Add(s)
            Next
            If sub1.Count > 0 Then
                lines.Add(Head("Hình, ảnh"))
                PadTo(disp, lines.Count)
                lines.AddRange(sub1)
                disp.AddRange(subDisp)
            End If
        End Sub

        Private Const MaxThumbs As Integer = 150

        ''' <summary>Ảnh thu nhỏ (tối đa 160 x 110) của một ảnh trong gói: "rộng x cao px" + ký tự 31 + PNG dạng base64; rỗng nếu không đọc được (EMF/WMF lạ, thiếu file).</summary>
        Private Shared Function Thumb(zip As ZipArchive, target As String) As String
            Try
                Dim tp As String = target.TrimStart("/"c)
                If Not tp.StartsWith("word/", StringComparison.OrdinalIgnoreCase) Then tp = "word/" & tp
                Dim e As ZipArchiveEntry = zip.GetEntry(tp)
                If e Is Nothing OrElse e.Length > 20L * 1024 * 1024 Then Return ""
                Dim ms As New MemoryStream()
                Using s As Stream = e.Open()
                    s.CopyTo(ms)
                End Using
                ms.Position = 0
                Using img As Image = Image.FromStream(ms, False, False)
                    Dim w As Integer = img.Width, h As Integer = img.Height
                    If w <= 0 OrElse h <= 0 Then Return ""
                    Dim sc As Double = Math.Min(1.0, Math.Min(160.0 / w, 110.0 / h))
                    Dim tw As Integer = Math.Max(1, CInt(w * sc)), th As Integer = Math.Max(1, CInt(h * sc))
                    Using bmp As New Bitmap(tw, th, PixelFormat.Format32bppArgb)
                        Using g As Graphics = Graphics.FromImage(bmp)
                            g.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic
                            g.DrawImage(img, 0, 0, tw, th)
                        End Using
                        Using o As New MemoryStream()
                            bmp.Save(o, ImageFormat.Png)
                            Return w & " x " & h & " px" & Chr(31) & Convert.ToBase64String(o.ToArray())
                        End Using
                    End Using
                End Using
            Catch
                Return ""
            End Try
        End Function

        Private Shared Sub AddControls(bodyEl As XElement, lines As List(Of String))
            Dim sub1 As New List(Of String)()
            For Each c As XElement In bodyEl.Descendants(W + "control")
                If c.Ancestors(Mc + "Fallback").Any() Then Continue For
                sub1.Add("Control ActiveX: " & If(CStr(c.Attribute(W + "name")), CStr(c.Attribute(W + "shapeId"))))
            Next
            For Each ob As XElement In bodyEl.Descendants(O + "OLEObject")
                If ob.Ancestors(Mc + "Fallback").Any() Then Continue For
                sub1.Add("Đối tượng nhúng: " & If(CStr(ob.Attribute("ProgID")), "(không rõ)"))
            Next
            If sub1.Count > 0 Then
                lines.Add(Head("Control và đối tượng nhúng"))
                lines.AddRange(sub1)
            End If
        End Sub

        ' ---------- Định dạng chữ (có tính kiểu gốc trong styles.xml và font theme) ----------
        Private NotInheritable Class StyleInfo
            Public Id As String
            Public Name As String
            Public BasedOn As String
            Public IsPara As Boolean
            Public IsDefault As Boolean
            Public RPr As XElement
            Public PPr As XElement
        End Class

        Private NotInheritable Class StyleSet
            Public ReadOnly Styles As New Dictionary(Of String, StyleInfo)(StringComparer.Ordinal)
            Public DefaultRPr As XElement
            Public DefaultPara As String
            Public MajorLatin As String, MinorLatin As String, MajorEa As String, MinorEa As String
        End Class

        Private NotInheritable Class RunProps
            Public Ascii As String
            Public Ea As String
            Public Size As Double = 10
            Public Bold As Boolean
            Public Italic As Boolean
            Public Underline As String
            Public Strike As Boolean
            Public Color As String
            Public Highlight As String
            Public VertAlign As String

            Public Function Copy() As RunProps
                Return DirectCast(MemberwiseClone(), RunProps)
            End Function
        End Class

        Private Shared ReadOnly A_NS As XNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main"

        Private Shared Function LoadStyles(zip As ZipArchive) As StyleSet
            Dim ss As New StyleSet()
            Dim doc As XDocument = Load(zip, "word/styles.xml")
            If doc IsNot Nothing Then
                Dim dd As XElement = doc.Root.Element(W + "docDefaults")
                If dd IsNot Nothing AndAlso dd.Element(W + "rPrDefault") IsNot Nothing Then ss.DefaultRPr = dd.Element(W + "rPrDefault").Element(W + "rPr")
                For Each st As XElement In doc.Root.Elements(W + "style")
                    Dim si As New StyleInfo With {
                        .Id = CStr(st.Attribute(W + "styleId")),
                        .IsPara = CStr(st.Attribute(W + "type")) = "paragraph",
                        .IsDefault = OnOffAttr(CStr(st.Attribute(W + "default"))),
                        .RPr = st.Element(W + "rPr"), .PPr = st.Element(W + "pPr")}
                    Dim nm As XElement = st.Element(W + "name")
                    si.Name = If(nm IsNot Nothing, CStr(nm.Attribute(W + "val")), si.Id)
                    Dim bo As XElement = st.Element(W + "basedOn")
                    If bo IsNot Nothing Then si.BasedOn = CStr(bo.Attribute(W + "val"))
                    If si.Id IsNot Nothing Then ss.Styles(si.Id) = si
                    If si.IsPara AndAlso si.IsDefault Then ss.DefaultPara = si.Id
                Next
            End If
            Dim th As XDocument = Load(zip, "word/theme/theme1.xml")
            If th IsNot Nothing Then
                Dim fs As XElement = th.Descendants(A_NS + "fontScheme").FirstOrDefault()
                If fs IsNot Nothing Then
                    ReadThemeFont(fs.Element(A_NS + "majorFont"), ss.MajorLatin, ss.MajorEa)
                    ReadThemeFont(fs.Element(A_NS + "minorFont"), ss.MinorLatin, ss.MinorEa)
                End If
            End If
            Return ss
        End Function

        Private Shared Function OnOffAttr(v As String) As Boolean
            Return v = "1" OrElse v = "true" OrElse v = "on"
        End Function

        Private Shared Sub ReadThemeFont(el As XElement, ByRef latin As String, ByRef ea As String)
            If el Is Nothing Then Return
            Dim l As XElement = el.Element(A_NS + "latin")
            If l IsNot Nothing Then latin = CStr(l.Attribute("typeface"))
            Dim e1 As XElement = el.Element(A_NS + "ea")
            If e1 IsNot Nothing AndAlso Not String.IsNullOrEmpty(CStr(e1.Attribute("typeface"))) Then ea = CStr(e1.Attribute("typeface"))
            If String.IsNullOrEmpty(ea) Then
                For Each f As XElement In el.Elements(A_NS + "font")
                    If CStr(f.Attribute("script")) = "Jpan" Then ea = CStr(f.Attribute("typeface"))
                Next
            End If
        End Sub

        Private Shared Function ThemeFont(attr As String, ss As StyleSet) As String
            If attr Is Nothing Then Return Nothing
            If attr.StartsWith("major", StringComparison.Ordinal) Then Return If(attr.Contains("EastAsia"), ss.MajorEa, ss.MajorLatin)
            If attr.StartsWith("minor", StringComparison.Ordinal) Then Return If(attr.Contains("EastAsia"), ss.MinorEa, ss.MinorLatin)
            Return Nothing
        End Function

        Private Shared Sub ApplyRPr(p As RunProps, rp As XElement, ss As StyleSet)
            If rp Is Nothing Then Return
            Dim f As XElement = rp.Element(W + "rFonts")
            If f IsNot Nothing Then
                Dim a1 As String = If(CStr(f.Attribute(W + "ascii")), ThemeFont(CStr(f.Attribute(W + "asciiTheme")), ss))
                Dim e1 As String = If(CStr(f.Attribute(W + "eastAsia")), ThemeFont(CStr(f.Attribute(W + "eastAsiaTheme")), ss))
                If a1 IsNot Nothing Then p.Ascii = a1
                If e1 IsNot Nothing Then p.Ea = e1
            End If
            Dim sz As XElement = rp.Element(W + "sz")
            If sz IsNot Nothing Then
                Dim v As Double
                If Double.TryParse(CStr(sz.Attribute(W + "val")), NumberStyles.Float, CultureInfo.InvariantCulture, v) Then p.Size = v / 2
            End If
            If rp.Element(W + "b") IsNot Nothing Then p.Bold = OnOff(rp.Element(W + "b"))
            If rp.Element(W + "i") IsNot Nothing Then p.Italic = OnOff(rp.Element(W + "i"))
            Dim u As XElement = rp.Element(W + "u")
            If u IsNot Nothing Then
                Dim uv As String = CStr(u.Attribute(W + "val"))
                p.Underline = If(uv = "none", Nothing, If(uv, "single"))
            End If
            If rp.Element(W + "strike") IsNot Nothing Then p.Strike = OnOff(rp.Element(W + "strike"))
            Dim col As XElement = rp.Element(W + "color")
            If col IsNot Nothing Then
                Dim cv As String = CStr(col.Attribute(W + "val"))
                p.Color = If(cv = "auto", Nothing, cv)
            End If
            Dim hl As XElement = rp.Element(W + "highlight")
            If hl IsNot Nothing Then
                Dim hv As String = CStr(hl.Attribute(W + "val"))
                p.Highlight = If(hv = "none", Nothing, hv)
            End If
            Dim va As XElement = rp.Element(W + "vertAlign")
            If va IsNot Nothing Then
                Dim vv As String = CStr(va.Attribute(W + "val"))
                p.VertAlign = If(vv = "baseline", Nothing, vv)
            End If
        End Sub

        ''' <summary>Áp thuộc tính ký tự của chuỗi kiểu (từ kiểu gốc xa nhất đến kiểu cuối), có chống vòng lặp basedOn.</summary>
        Private Shared Sub ApplyStyleChain(p As RunProps, styleId As String, ss As StyleSet)
            Dim chain As New List(Of StyleInfo)()
            Dim cur As String = styleId
            Dim guard As Integer = 0
            Do While cur IsNot Nothing AndAlso guard < 20
                Dim si As StyleInfo = Nothing
                If Not ss.Styles.TryGetValue(cur, si) Then Exit Do
                chain.Insert(0, si)
                cur = si.BasedOn
                guard += 1
            Loop
            For Each si As StyleInfo In chain
                ApplyRPr(p, si.RPr, ss)
            Next
        End Sub

        Private Shared Function StyleChainPPr(styleId As String, ss As StyleSet) As List(Of XElement)
            Dim res As New List(Of XElement)()
            Dim cur As String = styleId
            Dim guard As Integer = 0
            Do While cur IsNot Nothing AndAlso guard < 20
                Dim si As StyleInfo = Nothing
                If Not ss.Styles.TryGetValue(cur, si) Then Exit Do
                If si.PPr IsNot Nothing Then res.Insert(0, si.PPr)
                cur = si.BasedOn
                guard += 1
            Loop
            Return res
        End Function

        Private Shared Function Sig(p As RunProps) As String
            Dim parts As New List(Of String)()
            Dim fn As String = p.Ascii
            If p.Ea IsNot Nothing AndAlso p.Ea <> p.Ascii Then fn = If(p.Ascii IsNot Nothing, p.Ascii & "/" & p.Ea, p.Ea)
            If fn IsNot Nothing Then parts.Add(fn)
            parts.Add(p.Size.ToString("0.#", CultureInfo.InvariantCulture) & "pt")
            If p.Bold Then parts.Add("đậm")
            If p.Italic Then parts.Add("nghiêng")
            If p.Underline IsNot Nothing Then parts.Add("gạch chân " & p.Underline)
            If p.Strike Then parts.Add("gạch ngang")
            If p.Color IsNot Nothing Then parts.Add("màu " & p.Color)
            If p.Highlight IsNot Nothing Then parts.Add("tô nền " & p.Highlight)
            If p.VertAlign IsNot Nothing Then parts.Add(If(p.VertAlign = "superscript", "chỉ số trên", "chỉ số dưới"))
            Return String.Join(", ", parts)
        End Function

        Private Shared Function OnOff(el As XElement) As Boolean
            If el Is Nothing Then Return False
            Dim v As String = CStr(el.Attribute(W + "val"))
            Return v Is Nothing OrElse (v <> "0" AndAlso v <> "false" AndAlso v <> "off")
        End Function

        ''' <summary>Mỗi dòng là một đoạn: "[kiểu, căn, thụt lề] ▸ chữ⟨font, cỡ, đậm...⟩chữ⟨...⟩". Định dạng đã tính kiểu gốc (docDefaults, kiểu đoạn, kiểu ký tự, định dạng trực tiếp), chưa tính kiểu bảng và công thức bố cục.</summary>
        Private Shared Sub AddFormat(bodyEl As XElement, lines As List(Of String), ss As StyleSet, disp As List(Of String))
            Dim baseProps As New RunProps()
            ApplyRPr(baseProps, ss.DefaultRPr, ss)
            Dim paraCache As New Dictionary(Of String, RunProps)(StringComparer.Ordinal)
            For Each p As XElement In bodyEl.Descendants(W + "p")
                If p.Ancestors(W + "txbxContent").Any() OrElse p.Ancestors(Mc + "Fallback").Any() Then Continue For
                Dim text As String = ParaText(p)
                If text.Trim().Length = 0 Then Continue For
                Dim pp As XElement = p.Element(W + "pPr")
                Dim ps As XElement = If(pp IsNot Nothing, pp.Element(W + "pStyle"), Nothing)
                Dim styleId As String = If(ps IsNot Nothing, CStr(ps.Attribute(W + "val")), ss.DefaultPara)
                Dim pbase As RunProps = Nothing
                Dim key As String = If(styleId, "")
                If Not paraCache.TryGetValue(key, pbase) Then
                    pbase = baseProps.Copy()
                    ApplyStyleChain(pbase, styleId, ss)
                    paraCache(key) = pbase
                End If

                Dim ph As New List(Of String)()
                If styleId IsNot Nothing AndAlso styleId <> ss.DefaultPara Then
                    Dim si As StyleInfo = Nothing
                    ph.Add("kiểu " & If(ss.Styles.TryGetValue(styleId, si), si.Name, styleId))
                End If
                Dim jc As String = Nothing, left As String = Nothing, first As String = Nothing
                Dim numbered As Boolean = False
                Dim ppList As List(Of XElement) = StyleChainPPr(styleId, ss)
                If pp IsNot Nothing Then ppList.Add(pp)
                For Each x As XElement In ppList
                    Dim j As XElement = x.Element(W + "jc")
                    If j IsNot Nothing Then jc = CStr(j.Attribute(W + "val"))
                    Dim ind As XElement = x.Element(W + "ind")
                    If ind IsNot Nothing Then
                        If ind.Attribute(W + "left") IsNot Nothing OrElse ind.Attribute(W + "start") IsNot Nothing Then left = If(CStr(ind.Attribute(W + "left")), CStr(ind.Attribute(W + "start")))
                        If ind.Attribute(W + "firstLine") IsNot Nothing Then first = CStr(ind.Attribute(W + "firstLine"))
                    End If
                    If x.Element(W + "numPr") IsNot Nothing Then numbered = True
                Next
                If jc IsNot Nothing AndAlso jc <> "left" AndAlso jc <> "start" Then ph.Add("căn " & jc)
                If left IsNot Nothing AndAlso Mm(left) <> "0" Then ph.Add("thụt trái " & Mm(left) & " mm")
                If first IsNot Nothing AndAlso Mm(first) <> "0" Then ph.Add("dòng đầu " & Mm(first) & " mm")
                If numbered Then ph.Add("có đánh số/gạch đầu dòng")

                Dim segs As New List(Of KeyValuePair(Of String, String))()
                For Each r1 As XElement In p.Descendants(W + "r")
                    If r1.Ancestors(W + "del").Any() OrElse r1.Ancestors(W + "txbxContent").Any() Then Continue For
                    Dim rt As String = RunText(r1)
                    If rt.Length = 0 Then Continue For
                    Dim rp As RunProps = pbase.Copy()
                    Dim rpr As XElement = r1.Element(W + "rPr")
                    If rpr IsNot Nothing Then
                        Dim rs As XElement = rpr.Element(W + "rStyle")
                        If rs IsNot Nothing Then ApplyStyleChain(rp, CStr(rs.Attribute(W + "val")), ss)
                        ApplyRPr(rp, rpr, ss)
                    End If
                    Dim sg As String = Sig(rp)
                    If segs.Count > 0 AndAlso segs(segs.Count - 1).Value = sg Then
                        segs(segs.Count - 1) = New KeyValuePair(Of String, String)(segs(segs.Count - 1).Key & rt, sg)
                    Else
                        segs.Add(New KeyValuePair(Of String, String)(rt, sg))
                    End If
                Next
                Dim s As String = ""
                If ph.Count > 0 Then s = "[" & String.Join(", ", ph) & "] ▸ "
                ' Dòng so sánh chỉ có định dạng (không có chữ) để chữ khác nhau không bị coi là khác định dạng; dòng hiển thị có chữ cho Preview
                ' Chỉ lấy tập các định dạng khác nhau (xếp theo thứ tự chữ) vì cách Word chia run phụ thuộc vào chữ (ví dụ chữ có dấu tiếng Việt dùng font khác)
                lines.Add(s & String.Join("", segs.Select(Function(k) k.Value).Distinct().OrderBy(Function(v) v, StringComparer.Ordinal).Select(Function(v) "⟨" & v & "⟩")))
                disp.Add(s & String.Join("", segs.Select(Function(k) k.Key & "⟨" & k.Value & "⟩")))
            Next
        End Sub
    End Class

End Namespace