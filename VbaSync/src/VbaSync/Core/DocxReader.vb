Imports System.IO
Imports System.IO.Compression
Imports System.Xml.Linq

Namespace Core

    ''' <summary>
    ''' Đọc nội dung văn bản của file Word Open XML (.docx .docm .dotx .dotm) trực tiếp từ gói ZIP, không mở Word.
    ''' Mỗi phần là một WorkbookPart (dùng lại kiểu của XlsxReader): nội dung chính, từng bảng, đầu/chân trang, chú thích cuối trang và cuối tài liệu,
    ''' hộp văn bản, bình luận. Thay đổi theo dõi (Track Changes): lấy văn bản sau khi chấp nhận mọi thay đổi (bỏ phần đã xóa).
    ''' Không đọc: hình ảnh, SmartArt, công thức, định dạng chữ, thuộc tính tài liệu.
    ''' </summary>
    Public NotInheritable Class DocxReader
        Private Sub New()
        End Sub

        Public Const TextType As String = "Văn bản"
        Public Const TableType As String = "Bảng"
        Public Const HeaderType As String = "Đầu trang, chân trang"
        Public Const NoteType As String = "Chú thích cuối"
        Public Const BoxType As String = "Hộp văn bản"
        Public Const CommentType As String = "Bình luận"
        Public Const MainName As String = "[Word] Nội dung chính"

        Private Shared ReadOnly W As XNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main"
        Private Shared ReadOnly Mc As XNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006"

        ''' <summary>Đuôi file Word Open XML (có thể đọc thẳng nếu là gói ZIP không mã hóa).</summary>
        Public Shared Function IsOpenXml(path As String) As Boolean
            Dim e As String = IO.Path.GetExtension(path).ToLowerInvariant()
            Return e = ".docx" OrElse e = ".docm" OrElse e = ".dotx" OrElse e = ".dotm"
        End Function

        Public Shared Function Read(path As String) As List(Of WorkbookPart)
            Dim bytes As Byte() = File.ReadAllBytes(path)
            Dim parts As New List(Of WorkbookPart)()
            Using zip As New ZipArchive(New MemoryStream(bytes), ZipArchiveMode.Read)
                Dim body As XDocument = Load(zip, "word/document.xml")
                If body Is Nothing Then Throw New Hosts.HostException("Không đọc được nội dung văn bản (không thấy word/document.xml): " & IO.Path.GetFileName(path))
                Dim main As New List(Of String)()
                Dim tables As New List(Of List(Of String))()
                Dim boxes As New List(Of String)()
                Dim bodyEl As XElement = body.Root.Element(W + "body")
                If bodyEl IsNot Nothing Then
                    WalkBlocks(bodyEl, main, tables)
                    CollectBoxes(bodyEl, boxes)
                End If
                parts.Add(MakePart(MainName, TextType, main))
                For i As Integer = 0 To tables.Count - 1
                    parts.Add(MakePart("[Word] Bảng " & (i + 1), TableType, tables(i)))
                Next

                Dim hf As New List(Of String)()
                For Each n As String In EntryNames(zip, "word/header")
                    AddHeaderFooter(zip, n, hf, boxes)
                Next
                For Each n As String In EntryNames(zip, "word/footer")
                    AddHeaderFooter(zip, n, hf, boxes)
                Next
                If hf.Count > 0 Then parts.Add(MakePart("[Word] Đầu trang, chân trang", HeaderType, hf))

                AddNotes(zip, "word/footnotes.xml", "footnote", "[Word] Chú thích cuối trang", parts, boxes)
                AddNotes(zip, "word/endnotes.xml", "endnote", "[Word] Chú thích cuối tài liệu", parts, boxes)
                If boxes.Count > 0 Then parts.Add(MakePart("[Word] Hộp văn bản", BoxType, boxes))
                AddComments(zip, parts)
            End Using
            Return parts
        End Function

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
            res.Sort(Function(a, b)
                         Dim na As Integer = NumberIn(a), nb As Integer = NumberIn(b)
                         Return If(na <> nb, na.CompareTo(nb), String.Compare(a, b, StringComparison.OrdinalIgnoreCase))
                     End Function)
            Return res
        End Function

        Private Shared Function NumberIn(s As String) As Integer
            Dim digits As String = New String(IO.Path.GetFileNameWithoutExtension(s).Where(Function(c) Char.IsDigit(c)).ToArray())
            Dim n As Integer
            Return If(Integer.TryParse(digits, n), n, 0)
        End Function

        Private Shared Sub AddHeaderFooter(zip As ZipArchive, entryName As String, lines As List(Of String), boxes As List(Of String))
            Dim doc As XDocument = Load(zip, entryName)
            If doc Is Nothing Then Return
            Dim sub1 As New List(Of String)()
            Dim tables As New List(Of List(Of String))()
            WalkBlocks(doc.Root, sub1, tables)
            CollectBoxes(doc.Root, boxes)
            For Each t As List(Of String) In tables
                sub1.AddRange(t)
            Next
            If sub1.All(Function(x) x.Trim().Length = 0) Then Return
            Dim label As String = "[" & IO.Path.GetFileNameWithoutExtension(entryName) & "] "
            For Each l As String In sub1
                lines.Add(label & l)
            Next
        End Sub

        Private Shared Sub AddNotes(zip As ZipArchive, entryName As String, itemName As String, partName As String,
                                    parts As List(Of WorkbookPart), boxes As List(Of String))
            Dim doc As XDocument = Load(zip, entryName)
            If doc Is Nothing Then Return
            Dim lines As New List(Of String)()
            For Each n As XElement In doc.Root.Elements(W + itemName)
                Dim kind As String = CStr(n.Attribute(W + "type"))
                If kind = "separator" OrElse kind = "continuationSeparator" OrElse kind = "continuationNotice" Then Continue For
                Dim id As String = CStr(n.Attribute(W + "id"))
                Dim sub1 As New List(Of String)()
                Dim tables As New List(Of List(Of String))()
                WalkBlocks(n, sub1, tables)
                CollectBoxes(n, boxes)
                For Each t As List(Of String) In tables
                    sub1.AddRange(t)
                Next
                For Each l As String In sub1
                    lines.Add("[" & id & "] " & l)
                Next
            Next
            If lines.Count > 0 Then parts.Add(MakePart(partName, NoteType, lines))
        End Sub

        Private Shared Sub AddComments(zip As ZipArchive, parts As List(Of WorkbookPart))
            Dim doc As XDocument = Load(zip, "word/comments.xml")
            If doc Is Nothing Then Return
            Dim lines As New List(Of String)()
            For Each c As XElement In doc.Root.Elements(W + "comment")
                Dim author As String = CStr(c.Attribute(W + "author"))
                Dim sub1 As New List(Of String)()
                Dim tables As New List(Of List(Of String))()
                WalkBlocks(c, sub1, tables)
                For Each t As List(Of String) In tables
                    sub1.AddRange(t)
                Next
                Dim text As String = String.Join(" / ", sub1.Where(Function(x) x.Trim().Length > 0))
                lines.Add("[" & If(author, "") & "] " & text)
            Next
            If lines.Count > 0 Then parts.Add(MakePart("[Word] Bình luận", CommentType, lines))
        End Sub

        ''' <summary>Duyệt các khối của body (hoặc header, footnote...): đoạn văn thành một dòng, bảng thành dòng giữ chỗ và một phần riêng.</summary>
        Private Shared Sub WalkBlocks(container As XElement, lines As List(Of String), tables As List(Of List(Of String)))
            For Each el As XElement In container.Elements()
                Dim nm As XName = el.Name
                If nm = W + "p" Then
                    lines.Add(ParaText(el))
                ElseIf nm = W + "tbl" Then
                    tables.Add(TableLines(el))
                    lines.Add("[Bảng " & tables.Count & "]")
                ElseIf nm = W + "sdt" Then
                    Dim content As XElement = el.Element(W + "sdtContent")
                    If content IsNot Nothing Then WalkBlocks(content, lines, tables)
                ElseIf nm = W + "ins" OrElse nm = W + "customXml" OrElse nm = W + "smartTag" Then
                    WalkBlocks(el, lines, tables)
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

        ''' <summary>p nằm trong hộp văn bản (w:txbxContent) bên trong container, hoặc trong bảng lồng nhau: bỏ qua ở dòng chính.</summary>
        Private Shared Function InsideBox(p As XElement, container As XElement) As Boolean
            For Each a As XElement In p.Ancestors()
                If a Is container Then Return False
                If a.Name = W + "txbxContent" Then Return True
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

        Private Shared Sub AppendRuns(node As XElement, sb As Text.StringBuilder)
            For Each el As XElement In node.Elements()
                Dim nm As XName = el.Name
                If nm = W + "r" Then
                    For Each c As XElement In el.Elements()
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
                ElseIf nm = W + "del" OrElse nm = W + "moveFrom" OrElse nm = W + "pPr" OrElse nm = W + "rPr" OrElse nm = W + "txbxContent" Then
                    ' văn bản đã xóa, thuộc tính, hộp văn bản (gom riêng): không đưa vào dòng
                ElseIf nm = Mc + "AlternateContent" OrElse nm = Mc + "Fallback" Then
                    ' hình, hộp văn bản: không có chữ trực tiếp
                Else
                    AppendRuns(el, sb)
                End If
            Next
        End Sub
    End Class

End Namespace