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
            Using zip As New ZipArchive(New MemoryStream(bytes), ZipArchiveMode.Read)
                Dim body As XDocument = Load(zip, "word/document.xml")
                If body Is Nothing Then Throw New Hosts.HostException("Không đọc được nội dung văn bản (không thấy word/document.xml): " & IO.Path.GetFileName(path))
                Dim bodyEl As XElement = body.Root.Element(W + "body")

                If wMain Then
                    Dim lines As New List(Of String)()
                    Dim n As Integer = 0
                    lines.Add(Head(ParaTitle))
                    If bodyEl IsNot Nothing Then WalkBlocks(bodyEl, lines, n, "", ParaTitle)
                    TrimTrailingHead(lines)
                    parts.Add(MakePart(MainName, TextType, lines))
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
                    If bodyEl IsNot Nothing Then AddDrawings(zip, bodyEl, lines)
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
                    If bodyEl IsNot Nothing Then AddControls(bodyEl, lines)
                    If lines.Count > 0 Then parts.Add(MakePart(ObjectName, ObjectType, lines))
                End If

                If wCmt Then
                    Dim lines As New List(Of String)()
                    AddComments(zip, lines)
                    If lines.Count > 0 Then parts.Add(MakePart(CommentName, NoteType, lines))
                End If

                If wFmt Then
                    Dim lines As New List(Of String)()
                    If bodyEl IsNot Nothing Then AddFormat(bodyEl, lines)
                    If lines.Count > 0 Then parts.Add(MakePart(FormatName, FormatType, lines))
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

        Private Shared Sub AddComments(zip As ZipArchive, lines As List(Of String))
            Dim doc As XDocument = Load(zip, "word/comments.xml")
            If doc Is Nothing Then Return
            For Each c As XElement In doc.Root.Elements(W + "comment")
                Dim author As String = CStr(c.Attribute(W + "author"))
                Dim one As New List(Of String)()
                Dim n As Integer = 0
                WalkBlocks(c, one, n, "", "")
                Dim text As String = String.Join(" / ", one.Where(Function(x) x.Trim().Length > 0 AndAlso Not x.StartsWith("■ ", StringComparison.Ordinal)))
                lines.Add("[" & If(author, "") & "] " & text)
            Next
        End Sub

        ''' <summary>Duyệt các khối: đoạn văn thành một dòng (bỏ đoạn trống), bảng thành "■ Bảng n" kèm từng hàng ngay tại chỗ rồi quay lại tiêu đề resume.</summary>
        Private Shared Sub WalkBlocks(container As XElement, lines As List(Of String), ByRef tableNo As Integer, prefix As String, backTitle As String)
            For Each el As XElement In container.Elements()
                Dim nm As XName = el.Name
                If nm = W + "p" Then
                    Dim t As String = ParaText(el)
                    If t.Trim().Length > 0 Then lines.Add(t)
                ElseIf nm = W + "tbl" Then
                    tableNo += 1
                    lines.Add(Head(prefix & "Bảng " & tableNo))
                    lines.AddRange(TableLines(el))
                    If backTitle.Length > 0 Then lines.Add(Head(backTitle))
                ElseIf nm = W + "sdt" Then
                    Dim content As XElement = el.Element(W + "sdtContent")
                    If content IsNot Nothing Then WalkBlocks(content, lines, tableNo, prefix, backTitle)
                ElseIf nm = W + "ins" OrElse nm = W + "customXml" OrElse nm = W + "smartTag" Then
                    WalkBlocks(el, lines, tableNo, prefix, backTitle)
                End If
            Next
        End Sub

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
                    cells.Add(String.Join(" / ", parts))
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
            Dim sb As New Text.StringBuilder()
            AppendRuns(p, sb)
            Return sb.ToString()
        End Function

        Private Shared Function RunText(r As XElement) As String
            Dim sb As New Text.StringBuilder()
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

        Private Shared Sub AppendRuns(node As XElement, sb As Text.StringBuilder)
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

        Private Shared Sub AddDrawings(zip As ZipArchive, bodyEl As XElement, lines As List(Of String))
            Dim rels As Dictionary(Of String, String) = LoadRels(zip, "word/_rels/document.xml.rels")
            Dim sub1 As New List(Of String)()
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
                    End If
                End If
                sub1.Add(s)
            Next
            If sub1.Count > 0 Then
                lines.Add(Head("Hình, ảnh"))
                lines.AddRange(sub1)
            End If
        End Sub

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

        ' ---------- Định dạng chữ ----------
        Private Shared Function OnOff(el As XElement) As Boolean
            If el Is Nothing Then Return False
            Dim v As String = CStr(el.Attribute(W + "val"))
            Return v Is Nothing OrElse (v <> "0" AndAlso v <> "false" AndAlso v <> "off")
        End Function

        Private Shared Function RunSig(r As XElement) As String
            Dim rp As XElement = r.Element(W + "rPr")
            If rp Is Nothing Then Return "mặc định"
            Dim parts As New List(Of String)()
            Dim f As XElement = rp.Element(W + "rFonts")
            If f IsNot Nothing Then
                Dim fn As String = If(CStr(f.Attribute(W + "eastAsia")), CStr(f.Attribute(W + "ascii")))
                Dim fa As String = CStr(f.Attribute(W + "ascii"))
                If fn IsNot Nothing AndAlso fa IsNot Nothing AndAlso fn <> fa Then fn = fa & "/" & fn
                If fn IsNot Nothing Then parts.Add(fn)
            End If
            Dim sz As XElement = rp.Element(W + "sz")
            If sz IsNot Nothing Then
                Dim v As Double
                If Double.TryParse(CStr(sz.Attribute(W + "val")), NumberStyles.Float, CultureInfo.InvariantCulture, v) Then parts.Add((v / 2).ToString("0.#", CultureInfo.InvariantCulture) & "pt")
            End If
            If OnOff(rp.Element(W + "b")) Then parts.Add("đậm")
            If OnOff(rp.Element(W + "i")) Then parts.Add("nghiêng")
            Dim u As XElement = rp.Element(W + "u")
            If u IsNot Nothing AndAlso CStr(u.Attribute(W + "val")) <> "none" Then parts.Add("gạch chân " & If(CStr(u.Attribute(W + "val")), "single"))
            If OnOff(rp.Element(W + "strike")) Then parts.Add("gạch ngang")
            Dim col As XElement = rp.Element(W + "color")
            If col IsNot Nothing AndAlso CStr(col.Attribute(W + "val")) <> "auto" Then parts.Add("màu " & CStr(col.Attribute(W + "val")))
            Dim hl As XElement = rp.Element(W + "highlight")
            If hl IsNot Nothing Then parts.Add("tô nền " & CStr(hl.Attribute(W + "val")))
            Dim va As XElement = rp.Element(W + "vertAlign")
            If va IsNot Nothing Then parts.Add(If(CStr(va.Attribute(W + "val")) = "superscript", "chỉ số trên", "chỉ số dưới"))
            Dim rs As XElement = rp.Element(W + "rStyle")
            If rs IsNot Nothing Then parts.Add("kiểu ký tự " & CStr(rs.Attribute(W + "val")))
            Return If(parts.Count = 0, "mặc định", String.Join(", ", parts))
        End Function

        Private Shared Function Excerpt(s As String, n As Integer) As String
            s = s.Replace(vbTab, " ").Trim()
            Return If(s.Length > n, s.Substring(0, n) & "…", s)
        End Function

        Private Shared Sub AddFormat(bodyEl As XElement, lines As List(Of String))
            For Each p As XElement In bodyEl.Descendants(W + "p")
                If p.Ancestors(W + "txbxContent").Any() OrElse p.Ancestors(Mc + "Fallback").Any() Then Continue For
                Dim text As String = ParaText(p)
                If text.Trim().Length = 0 Then Continue For
                Dim pp As XElement = p.Element(W + "pPr")
                Dim ph As New List(Of String)()
                If pp IsNot Nothing Then
                    Dim st As XElement = pp.Element(W + "pStyle")
                    If st IsNot Nothing Then ph.Add("kiểu " & CStr(st.Attribute(W + "val")))
                    Dim jc As XElement = pp.Element(W + "jc")
                    If jc IsNot Nothing Then ph.Add("căn " & CStr(jc.Attribute(W + "val")))
                    Dim ind As XElement = pp.Element(W + "ind")
                    If ind IsNot Nothing Then
                        Dim l As String = If(CStr(ind.Attribute(W + "left")), CStr(ind.Attribute(W + "start")))
                        If l IsNot Nothing Then ph.Add("thụt trái " & Mm(l) & " mm")
                        Dim fl As String = CStr(ind.Attribute(W + "firstLine"))
                        If fl IsNot Nothing Then ph.Add("dòng đầu " & Mm(fl) & " mm")
                    End If
                    If pp.Element(W + "numPr") IsNot Nothing Then ph.Add("có đánh số/gạch đầu dòng")
                End If
                Dim segs As New List(Of KeyValuePair(Of String, String))()
                For Each r1 As XElement In p.Descendants(W + "r")
                    If r1.Ancestors(W + "del").Any() OrElse r1.Ancestors(W + "txbxContent").Any() Then Continue For
                    Dim rt As String = RunText(r1)
                    If rt.Trim().Length = 0 Then Continue For
                    Dim sig As String = RunSig(r1)
                    If segs.Count > 0 AndAlso segs(segs.Count - 1).Value = sig Then
                        segs(segs.Count - 1) = New KeyValuePair(Of String, String)(segs(segs.Count - 1).Key & rt, sig)
                    Else
                        segs.Add(New KeyValuePair(Of String, String)(rt, sig))
                    End If
                Next
                Dim s As String = Excerpt(text, 24)
                If ph.Count > 0 Then s &= " ▸ " & String.Join(", ", ph)
                If segs.Count = 1 Then
                    s &= " ▸ " & segs(0).Value
                ElseIf segs.Count > 1 Then
                    s &= " ▸ " & String.Join(" | ", segs.Select(Function(k) Excerpt(k.Key, 10) & ": " & k.Value))
                End If
                lines.Add(s)
            Next
        End Sub
    End Class

End Namespace