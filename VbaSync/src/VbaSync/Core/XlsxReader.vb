Imports System.Globalization
Imports System.IO
Imports System.IO.Compression
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Xml.Linq

Namespace Core

    ''' <summary>Một phần nội dung workbook đem so sánh (ô của một sheet, danh sách sheet, tên vùng, phần chưa đọc cụ thể).</summary>
    Public Class WorkbookPart
        Public Property Name As String = ""
        Public Property TypeName As String = ""
        Public Property Text As String = ""
        ''' <summary>Số mục (ô có giá trị, sheet, tên vùng...) hiện ở cột Dòng.</summary>
        Public Property Count As Integer
        ' Văn bản dùng để hiển thị (Preview) khi khác với Text dùng để so sánh; Nothing = dùng Text
        Public Property Display As String
    End Class

    ''' <summary>
    ''' Đọc nội dung file Excel dạng Open XML (.xlsx/.xlsm/.xlam) trực tiếp từ gói ZIP, không mở Excel:
    ''' giá trị và công thức của ô, danh sách sheet (thứ tự, ẩn, màu tab), tên vùng.
    ''' Phần chưa giải mã (định dạng, bố cục, đối tượng...) so bằng mã băm theo từng phần trong gói (lưới an toàn).
    ''' </summary>
    Public NotInheritable Class XlsxReader
        Private Sub New()
        End Sub

        Public Const CellsType As String = "Ô trong sheet"
        Public Const FormatType As String = "Định dạng và bố cục"
        Public Const ObjectsType As String = "Đối tượng và quy tắc"
        Public Const SheetsType As String = "Sheet"
        Public Const NamesType As String = "Tên vùng"
        Public Const OtherType As String = "Khác (chưa đọc cụ thể)"
        Public Const SheetListName As String = "[Workbook] Danh sách sheet"
        Public Const NamesName As String = "[Tên vùng]"
        Public Const OtherName As String = "[Khác] Phần chưa đọc cụ thể"

        Private Shared ReadOnly NsMain As XNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
        Private Shared ReadOnly NsRel As XNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
        Private Shared ReadOnly NsPkgRel As XNamespace = "http://schemas.openxmlformats.org/package/2006/relationships"

        ''' <summary>File Excel dạng Open XML đọc được bằng cách này.</summary>
        Public Shared Function IsOpenXml(path As String) As Boolean
            Dim e As String = IO.Path.GetExtension(path).ToLowerInvariant()
            Return e = ".xlsx" OrElse e = ".xlsm" OrElse e = ".xlam"
        End Function

        Public Shared Function SheetCellsName(sheet As String) As String
            Return "[Sheet] " & sheet & " · Giá trị"
        End Function

        Public Shared Function SheetObjectsName(sheet As String) As String
            Return "[Sheet] " & sheet & " · Đối tượng"
        End Function

        Public Shared Function SheetFormatName(sheet As String) As String
            Return "[Sheet] " & sheet & " · Định dạng"
        End Function

        ''' <summary>Đọc file; không đọc được (mật khẩu mở file, hỏng...) thì trả về một phần dự phòng chứa mã băm cả file.</summary>
        Public Shared Function Read(path As String) As List(Of WorkbookPart)
            Dim bytes As Byte()
            Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                Using ms As New MemoryStream()
                    fs.CopyTo(ms)
                    bytes = ms.ToArray()
                End Using
            End Using
            Try
                Using zip As New ZipArchive(New MemoryStream(bytes), ZipArchiveMode.Read)
                    Return ReadZip(zip)
                End Using
            Catch ex As Exception
                AppData.Log("Could not read workbook content of " & path & ": " & ex.Message)
                Return New List(Of WorkbookPart) From {
                    New WorkbookPart With {
                        .Name = OtherName, .TypeName = OtherType, .Count = 1,
                        .Text = "(Toàn bộ file, không đọc được nội dung, có thể do mật khẩu mở file) = " & Opaque(bytes) & vbCrLf
                    }
                }
            End Try
        End Function

        ' ---------------- Đọc gói ----------------
        Private Shared Function ReadZip(zip As ZipArchive) As List(Of WorkbookPart)
            Dim entries As New Dictionary(Of String, ZipArchiveEntry)(StringComparer.OrdinalIgnoreCase)
            For Each e As ZipArchiveEntry In zip.Entries
                entries(e.FullName.Replace("\"c, "/"c).TrimStart("/"c)) = e
            Next
            Dim used As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim residual As New List(Of KeyValuePair(Of String, String))()

            ' Workbook chính
            Dim wbPath As String = "xl/workbook.xml"
            Dim rootRels As XDocument = LoadXml(entries, "_rels/.rels", used)
            If rootRels IsNot Nothing Then
                For Each r As XElement In rootRels.Root.Elements(NsPkgRel + "Relationship")
                    If CStr(r.Attribute("Type")).EndsWith("/officeDocument", StringComparison.Ordinal) Then wbPath = CStr(r.Attribute("Target")).TrimStart("/"c)
                Next
            End If
            Dim wbDir As String = If(wbPath.Contains("/"), wbPath.Substring(0, wbPath.LastIndexOf("/"c) + 1), "")
            Dim wb As XDocument = LoadXml(entries, wbPath, used)
            If wb Is Nothing Then Throw New InvalidDataException("Không có workbook.xml")
            Dim rels As Dictionary(Of String, String) = LoadRels(entries, wbDir & "_rels/" & IO.Path.GetFileName(wbPath) & ".rels", wbDir, used)

            Dim date1904 As Boolean = False
            Dim wbPr As XElement = wb.Root.Element(NsMain + "workbookPr")
            If wbPr IsNot Nothing Then date1904 = IsTrue(CStr(wbPr.Attribute("date1904")))

            ' Chuỗi dùng chung và định dạng số (để nhận ô ngày giờ)
            Dim strs As New List(Of String)()
            Dim dateStyles As New HashSet(Of Integer)()
            Dim styleTarget As String = Nothing
            Dim rich As New Dictionary(Of Integer, String)()
            For Each kv In RelTargets(entries, wbDir & "_rels/" & IO.Path.GetFileName(wbPath) & ".rels", wbDir)
                If kv.Key.EndsWith("/sharedStrings", StringComparison.Ordinal) Then
                    strs = LoadShared(entries, kv.Value, used)
                    rich = LoadRich(entries, kv.Value, used)
                End If
                If kv.Key.EndsWith("/styles", StringComparison.Ordinal) Then styleTarget = kv.Value
            Next
            If styleTarget IsNot Nothing Then dateStyles = LoadDateStyles(entries, styleTarget)
            Dim styleTexts As List(Of String) = If(styleTarget IsNot Nothing, LoadStyleTexts(entries, styleTarget), New List(Of String)())
            Dim dxfs As List(Of String) = LoadDxfs(entries, styleTarget)

            Dim parts As New List(Of WorkbookPart)()
            ' Định dạng ô so theo nội dung (Excel có thể thêm/xếp lại bảng style khi lưu nên số thứ tự style không ổn định)
            Dim styleSigs As New List(Of String)()
            If styleTarget IsNot Nothing Then
                styleSigs = LoadStyleSignatures(entries, styleTarget)
                used.Add(styleTarget)
            End If
            Dim net As New List(Of KeyValuePair(Of String, String))()
            ' Danh sách sheet
            Dim sheetList As New StringBuilder()
            Dim sheetNames As New List(Of String)()
            Dim sheetsEl As XElement = wb.Root.Element(NsMain + "sheets")
            Dim order As Integer = 0
            If sheetsEl IsNot Nothing Then
                For Each s As XElement In sheetsEl.Elements(NsMain + "sheet")
                    order += 1
                    Dim name As String = CStr(s.Attribute("name"))
                    sheetNames.Add(name)
                    Dim state As String = If(CStr(s.Attribute("state")), "visible")
                    Dim stateText As String = If(state = "hidden", "ẩn", If(state = "veryHidden", "ẩn sâu (veryHidden)", "hiện"))
                    Dim rid As String = CStr(s.Attribute(NsRel + "id"))
                    Dim target As String = Nothing
                    Dim tab As String = ""
                    If rid IsNot Nothing AndAlso rels.TryGetValue(rid, target) AndAlso entries.ContainsKey(target) Then
                        Dim sheetDoc As XDocument = LoadXml(entries, target, used)
                        If sheetDoc IsNot Nothing Then
                            tab = TabColor(sheetDoc)
                            Dim cellsText As New StringBuilder()
                            Dim count As Integer = ReadCells(sheetDoc, strs, dateStyles, date1904, cellsText)
                            Dim kind As String = sheetDoc.Root.Name.LocalName
                            parts.Add(New WorkbookPart With {
                                .Name = SheetCellsName(name), .TypeName = If(kind = "worksheet", CellsType, "Sheet " & kind), .Text = cellsText.ToString(), .Count = count
                            })
                            If kind = "worksheet" Then
                                Dim fmtText As New StringBuilder()
                                Dim fmtCount As Integer = ReadLayout(sheetDoc, styleTexts, fmtText)
                                fmtCount += ReadFormats(sheetDoc, rich, styleTexts, fmtText)
                                parts.Add(New WorkbookPart With {.Name = SheetFormatName(name), .TypeName = FormatType, .Text = fmtText.ToString(), .Count = fmtCount})
                            End If
                            If kind = "worksheet" Then
                                Dim objText As New StringBuilder()
                                Dim objCount As Integer = ReadObjects(entries, target, sheetDoc, dxfs, name, used, net, objText)
                                parts.Add(New WorkbookPart With {.Name = SheetObjectsName(name), .TypeName = ObjectsType, .Text = objText.ToString(), .Count = objCount})
                            End If
                            Dim resid As String = SheetResidual(sheetDoc, styleSigs)
                           net.Add(New KeyValuePair(Of String, String)(name & " · thiết lập sheet (ngoài giá trị ô)", OpaqueText(resid)))
                            SheetObjects(entries, target, sheetDoc, name, used, net)
                        End If
                    End If
                    sheetList.Append(name).Append(" · ").Append(stateText)
                    If tab.Length > 0 Then sheetList.Append(" · màu tab ").Append(tab)
                    sheetList.Append(vbCrLf)
                Next
            End If
            parts.Insert(0, New WorkbookPart With {.Name = SheetListName, .TypeName = SheetsType, .Text = sheetList.ToString(), .Count = order})

            ' Tên vùng
            Dim names As New List(Of String)()
            Dim dn As XElement = wb.Root.Element(NsMain + "definedNames")
            If dn IsNot Nothing Then
                For Each n As XElement In dn.Elements(NsMain + "definedName")
                    Dim scopeAttr As String = CStr(n.Attribute("localSheetId"))
                    Dim scope As String = "Workbook"
                    Dim idx As Integer
                    If scopeAttr IsNot Nothing AndAlso Integer.TryParse(scopeAttr, idx) Then scope = "Sheet: " & If(idx < sheetNames.Count, sheetNames(idx), "#" & idx)
                    Dim line As String = CStr(n.Attribute("name")) & " (" & scope & ") = " & n.Value
                    If IsTrue(CStr(n.Attribute("hidden"))) Then line &= " · ẩn"
                    names.Add(line)
                Next
            End If
            names.Sort(StringComparer.Ordinal)
            parts.Insert(1, New WorkbookPart With {.Name = NamesName, .TypeName = NamesType, .Text = String.Join(vbCrLf, names) & If(names.Count > 0, vbCrLf, ""), .Count = names.Count})

            ' Lưới an toàn: phần còn lại của workbook.xml, các phần gắn với workbook (theme, liên kết ngoài, pivot...) theo loại,
            ' rồi mọi phần còn sót trong gói theo đường dẫn
            net.Add(New KeyValuePair(Of String, String)("Workbook · thiết lập (ngoài danh sách sheet và tên vùng)", OpaqueText(WorkbookResidual(wb))))
            Dim buckets As New SortedDictionary(Of String, List(Of String))(StringComparer.Ordinal)
            For Each r In GetRels(entries, wbPath, used)
                If r.External Then
                    AddBucket(buckets, "Workbook · " & r.TypeShort, "liên kết ngoài " & r.Target)
                    Continue For
                End If
                If used.Contains(r.Target) OrElse IgnoredPart(r.Target) Then Continue For
                Select Case r.TypeShort
                    Case "worksheet", "chartsheet", "dialogsheet", "xlMacrosheet", "xlIntlMacrosheet", "sharedStrings", "styles"
                        Continue For
                End Select
                Collect(entries, r.Target, "Workbook · " & r.TypeShort, buckets, used, False)
            Next
            For Each kv In buckets
                net.Add(New KeyValuePair(Of String, String)(kv.Key, BucketValue(kv.Value)))
            Next
            Dim keys As New List(Of String)(entries.Keys)
            keys.Sort(StringComparer.OrdinalIgnoreCase)
            For Each k As String In keys
                If used.Contains(k) OrElse IgnoredPart(k) OrElse k.EndsWith("/", StringComparison.Ordinal) OrElse
                   k.EndsWith(".rels", StringComparison.OrdinalIgnoreCase) OrElse String.Equals(k, "[Content_Types].xml", StringComparison.OrdinalIgnoreCase) Then Continue For
                net.Add(New KeyValuePair(Of String, String)("Phần khác: " & k, Opaque(ReadBytes(entries(k)))))
            Next
            Dim other As New StringBuilder()
            For Each kv In net
                other.Append(kv.Key).Append(" = ").Append(kv.Value).Append(vbCrLf)
            Next
            parts.Add(New WorkbookPart With {.Name = OtherName, .TypeName = OtherType, .Text = other.ToString(), .Count = net.Count})
            Return parts
        End Function

        ''' <summary>
        ''' Phần trong gói đổi theo mỗi lần lưu dù không ai sửa (thuộc tính tài liệu, thứ tự tính, chuỗi dùng chung đã phản ánh qua ô)
        ''' hoặc đã so ở chỗ khác (code VBA so qua export). Không đưa vào lưới an toàn để tránh báo sai.
        ''' </summary>
        Private Shared Function IgnoredPart(p As String) As Boolean
            Dim l As String = p.ToLowerInvariant()
            Return l.StartsWith("docprops/", StringComparison.Ordinal) OrElse l.EndsWith("/calcchain.xml", StringComparison.Ordinal) OrElse
                   l.EndsWith("/sharedstrings.xml", StringComparison.Ordinal) OrElse l.EndsWith("/vbaproject.bin", StringComparison.Ordinal) OrElse
                   l.EndsWith("/vbaprojectsignature.bin", StringComparison.Ordinal) OrElse l.EndsWith("/vbaprojectsignatureagile.bin", StringComparison.Ordinal) OrElse
                   l.EndsWith("/vbaprojectsignaturev3.bin", StringComparison.Ordinal)
        End Function

        ' ---------------- Quan hệ giữa các phần và gom theo loại ----------------
        Private NotInheritable Class Rel
            Public Id As String
            Public TypeShort As String
            Public Target As String
            Public External As Boolean
        End Class

        ''' <summary>Quan hệ của một phần (file _rels/tên.rels cùng thư mục), đánh dấu file rels đã dùng.</summary>
        Private Shared Function GetRels(entries As Dictionary(Of String, ZipArchiveEntry), part As String, used As HashSet(Of String)) As List(Of Rel)
            Dim list As New List(Of Rel)()
            Dim dir As String = If(part.Contains("/"), part.Substring(0, part.LastIndexOf("/"c) + 1), "")
            Dim doc As XDocument = LoadXml(entries, dir & "_rels/" & part.Substring(dir.Length) & ".rels", used)
            If doc Is Nothing Then Return list
            For Each r As XElement In doc.Root.Elements(NsPkgRel + "Relationship")
                Dim type As String = CStr(r.Attribute("Type"))
                Dim ext As Boolean = String.Equals(CStr(r.Attribute("TargetMode")), "External", StringComparison.OrdinalIgnoreCase)
                list.Add(New Rel With {
                    .Id = CStr(r.Attribute("Id")), .TypeShort = type.Substring(type.LastIndexOf("/"c) + 1), .External = ext,
                    .Target = If(ext, CStr(r.Attribute("Target")), ResolvePath(dir, CStr(r.Attribute("Target"))))
                })
            Next
            Return list
        End Function

        Private Shared Sub AddBucket(buckets As SortedDictionary(Of String, List(Of String)), key As String, value As String)
            Dim l As List(Of String) = Nothing
            If Not buckets.TryGetValue(key, l) Then
                l = New List(Of String)()
                buckets(key) = l
            End If
            l.Add(value)
        End Sub

        ''' <summary>Giá trị của một nhóm: số phần và mã băm của danh sách đã sắp xếp (không phụ thuộc tên file hay thứ tự Excel đánh số).</summary>
        Private Shared Function BucketValue(items As List(Of String)) As String
            Dim sorted As New List(Of String)(items)
            sorted.Sort(StringComparer.Ordinal)
            Return items.Count & " phần, " & OpaqueText(String.Join("|", sorted))
        End Function

        ''' <summary>
        ''' Gom một phần và các phần nó kéo theo (ảnh của hình vẽ, ...) vào nhóm. Ảnh do vmlDrawing tham chiếu là ảnh xem trước
        ''' của control ActiveX, Excel vẽ lại mỗi lần lưu nên bỏ qua.
        ''' </summary>
        Private Shared Sub Collect(entries As Dictionary(Of String, ZipArchiveEntry), part As String, bucket As String,
                                   buckets As SortedDictionary(Of String, List(Of String)), used As HashSet(Of String), previewOnly As Boolean)
            If used.Contains(part) OrElse Not entries.ContainsKey(part) Then Return
            used.Add(part)
            If Not previewOnly Then AddBucket(buckets, bucket, NormalizedHash(entries, part))
            Dim isVml As Boolean = part.EndsWith(".vml", StringComparison.OrdinalIgnoreCase)
            For Each r In GetRels(entries, part, used)
                If r.External Then
                    If Not previewOnly Then AddBucket(buckets, bucket, "liên kết ngoài " & r.Target)
                    Continue For
                End If
                Collect(entries, r.Target, bucket, buckets, used, previewOnly OrElse (isVml AndAlso r.TypeShort = "image"))
            Next
        End Sub

        ''' <summary>Mã băm nội dung một phần; phần XML bỏ mã liên kết nội bộ (r:id...), mã hình (shapeId, spid), mã nhận dạng theo lần lưu và xếp các phần tử con cấp một.</summary>
        Private Shared Function NormalizedHash(entries As Dictionary(Of String, ZipArchiveEntry), part As String) As String
            Dim bytes As Byte() = ReadBytes(entries(part))
            Dim l As String = part.ToLowerInvariant()
            If l.EndsWith(".xml") OrElse l.EndsWith(".vml") Then
                Try
                    Dim x As XDocument
                    Using ms As New MemoryStream(bytes)
                        x = XDocument.Load(ms)
                    End Using
                    StripVolatile(x.Root)
                    StripIds(x.Root)
                    Dim kids As List(Of String) = x.Root.Elements().Select(Function(e) e.ToString(SaveOptions.DisableFormatting)).ToList()
                    kids.Sort(StringComparer.Ordinal)
                    Return OpaqueText(x.Root.Name.ToString() & "|" & String.Join("|", kids))
                Catch ex As Exception
                    ' VML/XML không chuẩn: so nguyên byte
                End Try
            End If
            Return Opaque(bytes)
        End Function

        ''' <summary>Bỏ thuộc tính mã liên kết nội bộ và mã hình do Excel đánh số lại khi lưu.</summary>
        Private Shared Sub StripIds(root As XElement)
            For Each e As XElement In root.DescendantsAndSelf()
                e.Attributes().Where(Function(a) a.Name.Namespace = NsRel OrElse
                                                 a.Name.LocalName = "shapeId" OrElse a.Name.LocalName = "spid" OrElse a.Name.LocalName = "spidmax" OrElse
                                                 (a.Name.LocalName = "id" AndAlso a.Value.StartsWith("_x0000_", StringComparison.Ordinal))).ToList().ForEach(Sub(a) a.Remove())
            Next
        End Sub

        ''' <summary>
        ''' Đối tượng gắn với sheet: control ActiveX so theo tên control (loại + dữ liệu lưu), ảnh xem trước của control bỏ qua;
        ''' các phần khác (hình vẽ, comment, bảng, thiết lập in...) gom theo loại.
        ''' </summary>
        Private Shared Sub SheetObjects(entries As Dictionary(Of String, ZipArchiveEntry), sheetPart As String, sheetDoc As XDocument, sheetName As String,
                                        used As HashSet(Of String), net As List(Of KeyValuePair(Of String, String)))
            Dim rels As List(Of Rel) = GetRels(entries, sheetPart, used)
            Dim byId As Dictionary(Of String, Rel) = rels.GroupBy(Function(r) r.Id).ToDictionary(Function(g) g.Key, Function(g) g.First())
            Dim buckets As New SortedDictionary(Of String, List(Of String))(StringComparer.Ordinal)
            ' Control ActiveX: <control name="..." r:id="..."><controlPr r:id="ảnh xem trước"/></control>
            Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
            Dim lines As New List(Of KeyValuePair(Of String, String))()
            For Each c As XElement In sheetDoc.Root.Descendants().Where(Function(e) e.Name.LocalName = "control")
                Dim rid As String = CStr(c.Attribute(NsRel + "id"))
                If rid Is Nothing OrElse Not seen.Add(rid) Then Continue For
                Dim r As Rel = Nothing
                If Not byId.TryGetValue(rid, r) OrElse r.External Then Continue For
                Dim pr As XElement = c.Elements().FirstOrDefault(Function(e) e.Name.LocalName = "controlPr")
                Dim prId As String = If(pr Is Nothing, Nothing, CStr(pr.Attribute(NsRel + "id")))
                Dim prRel As Rel = Nothing
                If prId IsNot Nothing AndAlso byId.TryGetValue(prId, prRel) AndAlso Not prRel.External Then used.Add(prRel.Target)
                Dim cv As String = ControlValue(entries, r.Target, used)
               lines.Add(New KeyValuePair(Of String, String)(sheetName & " · ActiveX " & CStr(c.Attribute("name")), cv))
            Next
            ' Có thể có nhiều control trùng tên trên một sheet: gộp theo tên, giá trị là danh sách đã sắp xếp
            lines = lines.GroupBy(Function(kv) kv.Key).Select(
                Function(g) New KeyValuePair(Of String, String)(
                    g.Key & If(g.Count() > 1, " (" & g.Count() & " control cùng tên)", ""),
                    If(g.Count() = 1, g.First().Value, OpaqueText(String.Join("|", g.Select(Function(kv) kv.Value).OrderBy(Function(v) v, StringComparer.Ordinal)))))).ToList()
            lines.Sort(Function(x, y) String.CompareOrdinal(x.Key, y.Key))
            For Each r In rels
                If r.External Then
                    If r.TypeShort <> "hyperlink" Then AddBucket(buckets, sheetName & " · " & r.TypeShort, "liên kết ngoài " & r.Target)
                    Continue For
                End If
                If used.Contains(r.Target) Then Continue For
                Collect(entries, r.Target, sheetName & " · " & r.TypeShort, buckets, used, False)
            Next
            net.AddRange(lines)
            For Each kv In buckets
                net.Add(New KeyValuePair(Of String, String)(kv.Key, BucketValue(kv.Value)))
            Next
        End Sub

        ''' <summary>Control ActiveX trên sheet: CLSID, cách lưu và dữ liệu lưu (file .bin đi kèm).</summary>
        Private Shared Function ControlValue(entries As Dictionary(Of String, ZipArchiveEntry), axPart As String, used As HashSet(Of String)) As String
            Dim ax As XDocument = LoadXml(entries, axPart, used)
            If ax Is Nothing Then Return "(không có dữ liệu)"
            Dim sb As New StringBuilder()
            For Each a As XAttribute In ax.Root.Attributes()
                If a.Name.Namespace = NsRel OrElse a.IsNamespaceDeclaration Then Continue For
                ' Cách lưu (persistence) có lúc Excel không ghi ra dù không đổi gì; nội dung đã so qua dữ liệu lưu
                If a.Name.LocalName = "persistence" Then Continue For
                sb.Append(a.Name.LocalName).Append("=").Append(a.Value).Append(";")
            Next
            For Each e As XElement In ax.Root.Elements()
                Dim copy As New XElement(e)
                StripIds(copy)
                sb.Append(copy.ToString(SaveOptions.DisableFormatting))
            Next
            For Each r In GetRels(entries, axPart, used)
                If r.External OrElse Not entries.ContainsKey(r.Target) Then Continue For
                used.Add(r.Target)
                Dim bin As Byte() = ReadBytes(entries(r.Target))
                Dim decoded As String = DecodeFormsControl(bin)
                ' Control MS Forms: so theo giá trị thuộc tính (byte đệm sau chuỗi đổi theo lần lưu); loại khác so nguyên byte
                sb.Append("|bin:").Append(If(decoded, Opaque(bin)))
           Next
            
            Return OpaqueText(sb.ToString())
        End Function


        ''' <summary>CLSID của control MS Forms 2.0 đặt trên sheet → loại control trong bộ giải mã .frx.</summary>
        Private Shared ReadOnly FormsClasses As New Dictionary(Of Guid, String) From {
            {New Guid("D7053240-CE69-11CD-A777-00DD01143C57"), "CommandButton"},
            {New Guid("978C9E23-D4B0-11CE-BF2D-00AA003F40D0"), "Label"},
            {New Guid("8BD21D10-EC42-11CE-9E0D-00AA006002F3"), "TextBox"},
            {New Guid("8BD21D20-EC42-11CE-9E0D-00AA006002F3"), "ListBox"},
            {New Guid("8BD21D30-EC42-11CE-9E0D-00AA006002F3"), "ComboBox"},
            {New Guid("8BD21D40-EC42-11CE-9E0D-00AA006002F3"), "CheckBox"},
            {New Guid("8BD21D50-EC42-11CE-9E0D-00AA006002F3"), "OptionButton"},
            {New Guid("8BD21D60-EC42-11CE-9E0D-00AA006002F3"), "ToggleButton"},
            {New Guid("DFD181E0-5E2F-11CE-A449-00AA004A803D"), "ScrollBar"},
            {New Guid("79176FB0-B7F2-11CE-97EF-00AA006D2776"), "SpinButton"},
            {New Guid("4C599241-6926-101B-9992-00000B65C6F9"), "Image"}
        }

        ''' <summary>Dữ liệu control MS Forms (16 byte CLSID + khối MS-OFORMS) → mã băm của danh sách thuộc tính; Nothing nếu không phải loại này.</summary>
        Private Shared Function DecodeFormsControl(bin As Byte()) As String
            If bin.Length < 20 Then Return Nothing
            Dim g As New Guid(bin.Take(16).ToArray())
            Dim kind As String = Nothing
            If Not FormsClasses.TryGetValue(g, kind) Then Return Nothing
            Try
                Dim c As New FrxCtl() With {.Kind = kind, .Name = "ctl"}
                FrxParser.ParseObject(bin, 16, bin.Length - 16, c)
                ' Dưới 4 byte thừa ở cuối là byte đệm canh lề (giá trị rác), không phải dữ liệu
                c.Props.RemoveAll(Function(p) p.Name = FrxLayout.OpaqueProp AndAlso Regex.IsMatch(p.Value, "^[1-3] byte,"))
                Dim sb As New StringBuilder()
                Dim count As Integer = 0
                FrxParser.Emit(c, c.Name, sb, count)
               Return "forms:" & OpaqueText(sb.ToString())
            Catch ex As Exception
                Return Nothing
            End Try
        End Function

        ''' <summary>Chữ ký định dạng của từng style ô (cellXfs): nội dung xf cùng font, nền, viền, định dạng số mà nó dùng.</summary>
        Private Shared Function LoadStyleSignatures(entries As Dictionary(Of String, ZipArchiveEntry), path As String) As List(Of String)
            Dim result As New List(Of String)()
            Dim e As ZipArchiveEntry = Nothing
            If Not entries.TryGetValue(path, e) Then Return result
            Dim doc As XDocument
            Using st As Stream = e.Open()
                doc = XDocument.Load(st)
            End Using
            Dim root As XElement = doc.Root
            Dim listOf As Func(Of String, String, List(Of String)) =
                Function(container, item)
                    Dim c As XElement = root.Element(NsMain + container)
                    If c Is Nothing Then Return New List(Of String)()
                    Return c.Elements(NsMain + item).Select(Function(x) x.ToString(SaveOptions.DisableFormatting)).ToList()
                End Function
            Dim fonts As List(Of String) = listOf("fonts", "font")
            Dim fills As List(Of String) = listOf("fills", "fill")
            Dim borders As List(Of String) = listOf("borders", "border")
            Dim styleXfs As List(Of XElement) = If(root.Element(NsMain + "cellStyleXfs")?.Elements(NsMain + "xf").ToList(), New List(Of XElement)())
            Dim fmts As New Dictionary(Of String, String)(StringComparer.Ordinal)
            Dim nf As XElement = root.Element(NsMain + "numFmts")
            If nf IsNot Nothing Then
                For Each n As XElement In nf.Elements(NsMain + "numFmt")
                    fmts(CStr(n.Attribute("numFmtId"))) = CStr(n.Attribute("formatCode"))
                Next
            End If
            Dim pick As Func(Of List(Of String), String, String) =
                Function(lst, id)
                    Dim i As Integer
                    If id IsNot Nothing AndAlso Integer.TryParse(id, i) AndAlso i >= 0 AndAlso i < lst.Count Then Return lst(i)
                    Return ""
                End Function
            Dim describe As Func(Of XElement, String) =
                Function(xf)
                    Dim copy As New XElement(xf)
                    Dim nfId As String = CStr(xf.Attribute("numFmtId"))
                    Dim code As String = Nothing
                    If nfId IsNot Nothing AndAlso fmts.TryGetValue(nfId, code) Then copy.SetAttributeValue("numFmtId", "fmt:" & code)
                    copy.SetAttributeValue("fontId", Nothing)
                    copy.SetAttributeValue("fillId", Nothing)
                    copy.SetAttributeValue("borderId", Nothing)
                    copy.SetAttributeValue("xfId", Nothing)
                    Return copy.ToString(SaveOptions.DisableFormatting) & "|" & pick(fonts, CStr(xf.Attribute("fontId"))) & "|" &
                           pick(fills, CStr(xf.Attribute("fillId"))) & "|" & pick(borders, CStr(xf.Attribute("borderId")))
                End Function
            Dim xfs As XElement = root.Element(NsMain + "cellXfs")
            If xfs Is Nothing Then Return result
            For Each xf As XElement In xfs.Elements(NsMain + "xf")
                Dim parent As String = ""
                Dim pid As Integer
                If Integer.TryParse(CStr(xf.Attribute("xfId")), pid) AndAlso pid >= 0 AndAlso pid < styleXfs.Count Then parent = describe(styleXfs(pid))
                result.Add(OpaqueText(describe(xf) & "||" & parent).Replace(" byte, mã ", "_"))
            Next
            Return result
        End Function

        ' ---------------- Ô ----------------
        Private Shared Function ReadCells(doc As XDocument, strs As List(Of String), dateStyles As HashSet(Of Integer), date1904 As Boolean,
                                          sb As StringBuilder) As Integer
            Dim data As XElement = doc.Root.Element(NsMain + "sheetData")
            If data Is Nothing Then Return 0
            Dim count As Integer = 0
            For Each row As XElement In data.Elements(NsMain + "row")
                For Each c As XElement In row.Elements(NsMain + "c")
                    Dim f As XElement = c.Element(NsMain + "f")
                    Dim v As XElement = c.Element(NsMain + "v")
                    Dim isEl As XElement = c.Element(NsMain + "is")
                    If f Is Nothing AndAlso v Is Nothing AndAlso isEl Is Nothing Then Continue For
                    count += 1
                    Dim r As String = CStr(c.Attribute("r"))
                    Dim t As String = If(CStr(c.Attribute("t")), "n")
                    Dim s As Integer = 0
                    Integer.TryParse(CStr(c.Attribute("s")), s)
                    Dim value As String = CellValue(t, v, isEl, strs, dateStyles.Contains(s), date1904)
                    sb.Append(r).Append(" = ").Append(value)
                    If f IsNot Nothing Then sb.Append("   ").Append(FormulaText(f))
                    sb.Append(vbCrLf)
                Next
            Next
            Return count
        End Function

        Private Shared Function CellValue(t As String, v As XElement, isEl As XElement, strs As List(Of String), isDate As Boolean, date1904 As Boolean) As String
            Select Case t
                Case "s"
                    Dim i As Integer
                    If v IsNot Nothing AndAlso Integer.TryParse(v.Value, i) AndAlso i >= 0 AndAlso i < strs.Count Then Return Quote(strs(i))
                    Return If(v Is Nothing, "", "(chuỗi #" & v.Value & ")")
                Case "inlineStr"
                    Return Quote(If(isEl Is Nothing, "", RichText(isEl)))
                Case "str"
                    Return Quote(If(v Is Nothing, "", v.Value))
                Case "b"
                    Return If(v IsNot Nothing AndAlso v.Value = "1", "TRUE", "FALSE")
                Case "e"
                    Return If(v Is Nothing, "", v.Value)
                Case "d"
                    Return If(v Is Nothing, "", v.Value)
                Case Else
                    If v Is Nothing Then Return ""
                    Dim d As Double
                    If isDate AndAlso Double.TryParse(v.Value, NumberStyles.Float, CultureInfo.InvariantCulture, d) Then Return DateText(d, date1904)
                    Return v.Value
            End Select
        End Function

        Private Shared Function DateText(serial As Double, date1904 As Boolean) As String
            Try
                ' Excel coi 1900 là năm nhuận (có ngày 29/2/1900 không có thật) nên serial từ 1 đến dưới 60 lệch 1 ngày so với OADate
                Dim dt As DateTime = If(date1904, New DateTime(1904, 1, 1).AddDays(serial), DateTime.FromOADate(If(serial >= 1 AndAlso serial < 60, serial + 1, serial)))
                Dim hasTime As Boolean = Math.Abs(serial - Math.Floor(serial)) > 0.0000001
                If serial < 1 AndAlso hasTime Then Return dt.ToString("HH:mm:ss", CultureInfo.InvariantCulture)
                Return dt.ToString(If(hasTime, "yyyy/MM/dd HH:mm:ss", "yyyy/MM/dd"), CultureInfo.InvariantCulture)
            Catch ex As ArgumentException
                Return serial.ToString(CultureInfo.InvariantCulture)
            End Try
        End Function

        ''' <summary>Công thức: thường "[=...]"; mảng "[{=...}] (mảng A1:B2)"; công thức chia sẻ ghi ô gốc thay vì dịch lại tham chiếu.</summary>
        Private Shared Function FormulaText(f As XElement) As String
            Dim ft As String = If(CStr(f.Attribute("t")), "normal")
            Dim text As String = f.Value
            Select Case ft
                Case "array"
                    Return "[{=" & text & "}] (mảng " & CStr(f.Attribute("ref")) & ")"
                Case "shared"
                    Dim si As String = CStr(f.Attribute("si"))
                    If text.Length > 0 Then Return "[=" & text & "] (chia sẻ #" & si & " cho " & CStr(f.Attribute("ref")) & ")"
                    Return "[= công thức chia sẻ #" & si & "]"
                Case "dataTable"
                    Return "[TABLE " & CStr(f.Attribute("r1")) & "," & CStr(f.Attribute("r2")) & "] (" & CStr(f.Attribute("ref")) & ")"
                Case Else
                    Return "[=" & text & "]"
            End Select
        End Function

        Private Shared Function Quote(s As String) As String
            ' Escape "\" đứng trước r, n, t, "\" để chữ a\nb khác với ô có xuống dòng thật
            Dim e As String = Regex.Replace(s, "\\(?=[rnt\\])", "\\")
            Return """" & e.Replace(vbCr, "\r").Replace(vbLf, "\n").Replace(vbTab, "\t") & """"
        End Function

        ''' <summary>Chữ của ô (bỏ phần phiên âm furigana rPh, sẽ so ở giai đoạn sau).</summary>
        Private Shared Function RichText(si As XElement) As String
            Dim sb As New StringBuilder()
            For Each t As XElement In si.Descendants(NsMain + "t")
                If t.Ancestors(NsMain + "rPh").Any() Then Continue For
                sb.Append(t.Value)
            Next
            Return sb.ToString()
        End Function

        Private Shared Function LoadShared(entries As Dictionary(Of String, ZipArchiveEntry), path As String, used As HashSet(Of String)) As List(Of String)
            Dim list As New List(Of String)()
            Dim doc As XDocument = LoadXml(entries, path, used)
            If doc Is Nothing Then Return list
            For Each si As XElement In doc.Root.Elements(NsMain + "si")
                list.Add(RichText(si))
            Next
            Return list
        End Function

        ''' <summary>Số thứ tự style (cellXfs) có định dạng số kiểu ngày giờ.</summary>
        Private Shared Function LoadDateStyles(entries As Dictionary(Of String, ZipArchiveEntry), path As String) As HashSet(Of Integer)
            Dim result As New HashSet(Of Integer)()
            Dim e As ZipArchiveEntry = Nothing
            If Not entries.TryGetValue(path, e) Then Return result
            Dim doc As XDocument
            Using st As Stream = e.Open()
                doc = XDocument.Load(st)
            End Using
            Dim custom As New Dictionary(Of Integer, String)()
            Dim nf As XElement = doc.Root.Element(NsMain + "numFmts")
            If nf IsNot Nothing Then
                For Each n As XElement In nf.Elements(NsMain + "numFmt")
                    Dim id As Integer
                    If Integer.TryParse(CStr(n.Attribute("numFmtId")), id) Then custom(id) = CStr(n.Attribute("formatCode"))
                Next
            End If
            Dim xfs As XElement = doc.Root.Element(NsMain + "cellXfs")
            If xfs Is Nothing Then Return result
            Dim i As Integer = 0
            For Each xf As XElement In xfs.Elements(NsMain + "xf")
                Dim id As Integer
                If Integer.TryParse(CStr(xf.Attribute("numFmtId")), id) Then
                    Dim code As String = Nothing
                    If custom.TryGetValue(id, code) Then
                        If IsDateFormat(code) Then result.Add(i)
                    ElseIf BuiltInDate(id) Then
                        result.Add(i)
                    End If
                End If
                i += 1
            Next
            Return result
        End Function

        ''' <summary>Định dạng số dựng sẵn kiểu ngày giờ (14-22, 45-47; bản tiếng Nhật 27-36, 50-58).</summary>
        Private Shared Function BuiltInDate(id As Integer) As Boolean
            Return (id >= 14 AndAlso id <= 22) OrElse (id >= 45 AndAlso id <= 47) OrElse (id >= 27 AndAlso id <= 36) OrElse (id >= 50 AndAlso id <= 58)
        End Function

        Private Shared Function IsDateFormat(code As String) As Boolean
            If String.IsNullOrEmpty(code) Then Return False
            ' Bỏ chuỗi trong ngoặc kép, ký tự thoát, [màu]/[điều kiện] rồi tìm ký hiệu ngày giờ
            Dim s As String = Regex.Replace(code, """[^""]*""|\\.|_.|\*.|\[[^\]]*\]", "")
            ' Chữ General và số mũ (0.00E+00) không phải ký hiệu ngày giờ
            s = Regex.Replace(s, "General", "", RegexOptions.IgnoreCase)
            s = Regex.Replace(s, "[eE][+-]", "")
            Return Regex.IsMatch(s, "[yYmMdDhHsSeEgG]") AndAlso Not Regex.IsMatch(s, "^[#0.,%\s]*$")
        End Function

        ' ---------------- Sheet: màu tab và phần còn lại ----------------
        Private Shared Function TabColor(doc As XDocument) As String
            Dim pr As XElement = doc.Root.Element(NsMain + "sheetPr")
            If pr Is Nothing Then Return ""
            Dim tc As XElement = pr.Element(NsMain + "tabColor")
            If tc Is Nothing Then Return ""
            Return ColorText(tc)
        End Function

        Friend Shared Function ColorText(c As XElement) As String
            If c.Attribute("rgb") IsNot Nothing Then Return CStr(c.Attribute("rgb"))
            Dim s As String = ""
            If c.Attribute("theme") IsNot Nothing Then s = "theme " & CStr(c.Attribute("theme"))
            If c.Attribute("indexed") IsNot Nothing Then s = "indexed " & CStr(c.Attribute("indexed"))
            If c.Attribute("auto") IsNot Nothing Then s = "tự động"
            If c.Attribute("tint") IsNot Nothing Then s &= " tint " & CStr(c.Attribute("tint"))
            Return s
        End Function

        ''' <summary>
        ''' Phần của sheet ngoài giá trị ô, để so bằng mã băm: bỏ giá trị/công thức/kiểu giá trị của ô và các mục đổi theo lần lưu
        ''' (ô đang chọn, vị trí cuộn, tab đang chọn, vùng dữ liệu, số đo hiển thị, mã nhận dạng nội bộ).
        ''' </summary>
        Private Shared Function SheetResidual(doc As XDocument, styleSigs As List(Of String)) As String
            Dim x As New XDocument(doc)
            Dim root As XElement = x.Root
            root.Attributes().Where(Function(a) a.IsNamespaceDeclaration OrElse a.Name.LocalName = "Ignorable").Remove()
            For Each ex As XElement In root.Elements(NsMain + "extLst").Elements(NsMain + "ext").ToList()
                ex.Elements().Where(Function(k) k.Name.LocalName = "conditionalFormattings" OrElse k.Name.LocalName = "dataValidations" OrElse k.Name.LocalName = "sparklineGroups").ToList().ForEach(Sub(k) k.Remove())
                If Not ex.HasElements Then ex.Remove()
            Next
            ' Đã đọc cụ thể ở phần "Định dạng" (hàng, cột, ô gộp, khung nhìn, in ấn, bảo vệ, định dạng từng ô) nên không đưa vào mã băm nữa
            For Each tag As String In {"sheetPr", "sheetFormatPr", "cols", "mergeCells", "sheetViews", "printOptions", "pageMargins", "pageSetup",
                                       "headerFooter", "rowBreaks", "colBreaks", "sheetProtection", "protectedRanges", "phoneticPr", "ignoredErrors", "sheetData",
                                       "hyperlinks", "dataValidations", "conditionalFormatting", "autoFilter", "sortState", "tableParts", "drawing", "legacyDrawing"}
                root.Elements(NsMain + tag).Remove()
            Next
            Dim data As XElement = root.Element(NsMain + "sheetData")
            If data IsNot Nothing Then
                For Each row As XElement In data.Elements(NsMain + "row")
                    row.SetAttributeValue("spans", Nothing)
                    ReplaceStyle(row, styleSigs)
                    For Each c As XElement In row.Elements(NsMain + "c")
                        c.Elements().Remove()
                        ReplaceStyle(c, styleSigs)
                        c.SetAttributeValue("t", Nothing)
                        c.SetAttributeValue("cm", Nothing)
                        c.SetAttributeValue("vm", Nothing)
                    Next
                    ' Ô chỉ còn địa chỉ (không định dạng riêng) thì bỏ hẳn
                    row.Elements(NsMain + "c").Where(Function(c) c.Attributes().All(Function(a) a.Name.LocalName = "r")).Remove()
                Next
                data.Elements(NsMain + "row").Where(Function(r) Not r.HasElements AndAlso r.Attributes().All(Function(a) a.Name.LocalName = "r" OrElse IsVolatileAttr(a))).Remove()
            End If
            root.Element(NsMain + "dimension")?.Remove()
            ' Định dạng cột: thay số style bằng chữ ký định dạng
            For Each col As XElement In root.Descendants(NsMain + "col")
                ReplaceStyle(col, styleSigs)
            Next
            ' Control/đối tượng OLE: Excel đánh số lại và có thể đổi thứ tự khi lưu; so ở phần đối tượng theo tên
            For Each tag As String In {"controls", "oleObjects"}
                For Each holder As XElement In root.Descendants(NsMain + tag).ToList()
                    holder.Remove()
                Next
            Next
            StripIds(root)
            For Each sv As XElement In root.Descendants(NsMain + "sheetView")
                sv.SetAttributeValue("tabSelected", Nothing)
                sv.SetAttributeValue("topLeftCell", Nothing)
                sv.Elements(NsMain + "selection").Remove()
                For Each pane As XElement In sv.Elements(NsMain + "pane")
                    pane.SetAttributeValue("topLeftCell", Nothing)
                    pane.SetAttributeValue("activePane", Nothing)
                Next
            Next
            StripVolatile(root)
            SortLists(root)
            Return root.ToString(SaveOptions.DisableFormatting)
        End Function

        ''' <summary>
        ''' Sắp xếp các danh sách mà Excel có thể đổi thứ tự khi lưu (ô gộp, cột, validation, định dạng có điều kiện, liên kết...):
        ''' phần tử nào (ngoài vùng ô) mà mọi phần tử con cùng tên thì xếp con theo nội dung.
        ''' </summary>
        Private Shared Sub SortLists(root As XElement)
            For Each e As XElement In root.Descendants().ToList()
                If e.Name = NsMain + "sheetData" OrElse e.Ancestors(NsMain + "sheetData").Any() Then Continue For
                Dim kids As List(Of XElement) = e.Elements().ToList()
                If kids.Count < 2 OrElse kids.Any(Function(k) k.Name <> kids(0).Name) Then Continue For
                Dim sorted As List(Of XElement) = kids.OrderBy(Function(k) k.ToString(SaveOptions.DisableFormatting), StringComparer.Ordinal).ToList()
                e.Elements().Remove()
                e.Add(sorted)
            Next
        End Sub

        Private Shared Sub ReplaceStyle(e As XElement, styleSigs As List(Of String))
            Dim a As XAttribute = e.Attribute("s")
            If a Is Nothing Then Return
            Dim i As Integer
            If Integer.TryParse(a.Value, i) AndAlso i >= 0 AndAlso i < styleSigs.Count Then a.Value = styleSigs(i)
        End Sub

        Private Shared Function WorkbookResidual(wb As XDocument) As String
            Dim x As New XDocument(wb)
            Dim root As XElement = x.Root
            root.Element(NsMain + "sheets")?.Remove()
            root.Element(NsMain + "definedNames")?.Remove()
            root.Element(NsMain + "bookViews")?.Remove()
            root.Element(NsMain + "fileVersion")?.Remove()
            StripIds(root)
            Dim calc As XElement = root.Element(NsMain + "calcPr")
            If calc IsNot Nothing Then calc.SetAttributeValue("calcId", Nothing)
            StripVolatile(root)
            Return root.ToString(SaveOptions.DisableFormatting)
        End Function

        ''' <summary>Không gian tên chứa mã nhận dạng/đường dẫn/số đo đổi theo lần lưu hoặc theo vị trí file.</summary>
        Private Shared Function IsVolatileNs(ns As String) As Boolean
            Return ns.StartsWith("http://schemas.microsoft.com/office/spreadsheetml/2014/revision", StringComparison.Ordinal) OrElse
                   ns.StartsWith("http://schemas.microsoft.com/office/spreadsheetml/2015/revision", StringComparison.Ordinal) OrElse
                   ns.StartsWith("http://schemas.microsoft.com/office/spreadsheetml/2016/revision", StringComparison.Ordinal) OrElse
                   ns = "http://schemas.microsoft.com/office/spreadsheetml/2010/11/ac"
        End Function

        Private Shared Function IsVolatileAttr(a As XAttribute) As Boolean
            Return IsVolatileNs(a.Name.NamespaceName) OrElse a.Name.LocalName = "dyDescent"
        End Function

        Private Shared Sub StripVolatile(root As XElement)
            ' Mã ngẫu nhiên Excel tạo lại mỗi lần lưu/chuyển định dạng: creationId, uniqueId (biểu đồ), id của trường chữ (a:fld)
            root.Descendants().Where(Function(e) e.Name.LocalName = "creationId" OrElse e.Name.LocalName = "uniqueId").ToList().ForEach(Sub(e) e.Remove())
            For Each f As XElement In root.DescendantsAndSelf().Where(Function(e) e.Name.LocalName = "fld")
                f.SetAttributeValue("id", Nothing)
            Next
            root.Descendants().Where(Function(e) IsVolatileNs(e.Name.NamespaceName)).ToList().ForEach(Sub(e) e.Remove())
            ' mc:AlternateContent chỉ còn rỗng sau khi bỏ x15ac:absPath (đường dẫn thư mục chứa file)
            root.Descendants().Where(Function(e) e.Name.LocalName = "AlternateContent" AndAlso Not e.Descendants().Any(Function(d) d.Name.LocalName <> "Choice" AndAlso d.Name.LocalName <> "Fallback")).ToList().ForEach(Sub(e) e.Remove())
            For Each e As XElement In root.DescendantsAndSelf()
                e.Attributes().Where(Function(a) IsVolatileAttr(a)).ToList().ForEach(Sub(a) a.Remove())
            Next
        End Sub

        ' ---------------- Định dạng và bố cục (giai đoạn 2) ----------------
        ''' <summary>Biểu diễn một phần tử XML thành một dòng chữ ổn định (bỏ mã liên kết, mã đổi theo lần lưu), dùng để so và để đọc.</summary>
        Private Shared Function Flat(e As XElement) As String
            Dim sb As New StringBuilder()
            FlatTo(e, sb)
            Return sb.ToString()
        End Function

        Private Shared Sub FlatTo(e As XElement, sb As StringBuilder)
            Dim attrs As New List(Of String)()
            For Each a As XAttribute In e.Attributes()
                If a.IsNamespaceDeclaration OrElse a.Name.Namespace = NsRel OrElse a.Name.NamespaceName = "http://www.w3.org/XML/1998/namespace" OrElse a.Name.LocalName = "Ignorable" OrElse IsVolatileAttr(a) Then Continue For
                attrs.Add(a.Name.LocalName & "=" & a.Value)
            Next
            attrs.Sort(StringComparer.Ordinal)
            sb.Append(e.Name.LocalName)
            If attrs.Count = 1 AndAlso attrs(0).StartsWith("val=", StringComparison.Ordinal) Then
                sb.Append("=").Append(attrs(0).Substring(4))
            ElseIf attrs.Count > 0 Then
                sb.Append("(").Append(String.Join(", ", attrs)).Append(")")
            End If
            Dim kids As List(Of XElement) = e.Elements().Where(Function(k) Not IsVolatileNs(k.Name.NamespaceName)).ToList()
            If kids.Count > 0 Then
                sb.Append("{")
                For i As Integer = 0 To kids.Count - 1
                    If i > 0 Then sb.Append("; ")
                    FlatTo(kids(i), sb)
                Next
                sb.Append("}")
            ElseIf e.Value.Length > 0 Then
                sb.Append(" ").Append(Quote(e.Value))
            End If
        End Sub

        Private Shared Function ColNum(ref As String) As Integer
            Dim n As Integer = 0
            For Each ch As Char In ref
                If Not Char.IsLetter(ch) Then Exit For
                n = n * 26 + (Asc(Char.ToUpperInvariant(ch)) - 64)
            Next
            Return n
        End Function

        Private Shared Function ColName(n As Integer) As String
            Dim s As String = ""
            Do While n > 0
                Dim m As Integer = (n - 1) Mod 26
                s = Chr(65 + m) & s
                n = (n - 1) \ 26
            Loop
            Return s
        End Function

        ''' <summary>Văn bản định dạng của từng style ô (cellXfs): font, nền, viền, định dạng số, căn lề, bảo vệ, tên kiểu; không phụ thuộc số thứ tự.</summary>
        Private Shared Function LoadStyleTexts(entries As Dictionary(Of String, ZipArchiveEntry), path As String) As List(Of String)
            Dim result As New List(Of String)()
            Dim ze As ZipArchiveEntry = Nothing
            If Not entries.TryGetValue(path, ze) Then Return result
            Dim doc As XDocument
            Using st As Stream = ze.Open()
                doc = XDocument.Load(st)
            End Using
            Dim root As XElement = doc.Root
            Dim listOf As Func(Of String, String, List(Of XElement)) =
                Function(container, item)
                    Dim c As XElement = root.Element(NsMain + container)
                    If c Is Nothing Then Return New List(Of XElement)()
                    Return c.Elements(NsMain + item).ToList()
                End Function
            Dim fonts As List(Of XElement) = listOf("fonts", "font")
            Dim fills As List(Of XElement) = listOf("fills", "fill")
            Dim borders As List(Of XElement) = listOf("borders", "border")
            Dim fmts As New Dictionary(Of String, String)(StringComparer.Ordinal)
            Dim nf As XElement = root.Element(NsMain + "numFmts")
            If nf IsNot Nothing Then
                For Each n As XElement In nf.Elements(NsMain + "numFmt")
                    fmts(CStr(n.Attribute("numFmtId"))) = CStr(n.Attribute("formatCode"))
                Next
            End If
            Dim styleNames As New Dictionary(Of String, String)(StringComparer.Ordinal)
            Dim cs As XElement = root.Element(NsMain + "cellStyles")
            If cs IsNot Nothing Then
                For Each n As XElement In cs.Elements(NsMain + "cellStyle")
                    Dim xid As String = CStr(n.Attribute("xfId"))
                    If xid IsNot Nothing AndAlso Not styleNames.ContainsKey(xid) Then styleNames(xid) = CStr(n.Attribute("name"))
                Next
            End If
            Dim at As Func(Of List(Of XElement), String, XElement) =
                Function(lst, id)
                    Dim i As Integer
                    If id IsNot Nothing AndAlso Integer.TryParse(id, i) AndAlso i >= 0 AndAlso i < lst.Count Then Return lst(i)
                    Return Nothing
                End Function
            Dim xfs As XElement = root.Element(NsMain + "cellXfs")
            If xfs Is Nothing Then Return result
            For Each xf As XElement In xfs.Elements(NsMain + "xf")
                Dim p As New List(Of String)()
                Dim nfId As String = CStr(xf.Attribute("numFmtId"))
                If nfId IsNot Nothing AndAlso nfId <> "0" Then
                    Dim code As String = Nothing
                    p.Add("số " & If(fmts.TryGetValue(nfId, code), code, "dựng sẵn #" & nfId))
                End If
                Dim fo As XElement = at(fonts, CStr(xf.Attribute("fontId")))
                If fo IsNot Nothing Then p.Add(Flat(fo))
                Dim fi As XElement = at(fills, CStr(xf.Attribute("fillId")))
                If fi IsNot Nothing Then
                    Dim ft As String = Flat(fi)
                    If ft <> "fill{patternFill(patternType=none)}" Then p.Add("nền" & ft.Substring(4))
                End If
                Dim bo As XElement = at(borders, CStr(xf.Attribute("borderId")))
                If bo IsNot Nothing Then
                    Dim bt As String = Flat(bo)
                    If bt <> "border{left; right; top; bottom; diagonal}" Then p.Add("viền" & bt.Substring(6))
                End If
                Dim al As XElement = xf.Element(NsMain + "alignment")
                If al IsNot Nothing Then p.Add("căn" & Flat(al).Substring(9))
                Dim pr As XElement = xf.Element(NsMain + "protection")
                If pr IsNot Nothing Then p.Add("bảo vệ" & Flat(pr).Substring(10))
                If IsTrue(CStr(xf.Attribute("quotePrefix"))) Then p.Add("tiền tố nháy đơn")
                Dim sn As String = Nothing
                If styleNames.TryGetValue(CStr(xf.Attribute("xfId")), sn) Then p.Add("kiểu có tên " & sn)
                result.Add(String.Join(" · ", p))
            Next
            Return result
        End Function

        ''' <summary>Chuỗi dùng chung có chữ định dạng riêng từng đoạn (r) hoặc phiên âm (rPh): số thứ tự → nội dung (gồm định dạng).</summary>
        Private Shared Function LoadRich(entries As Dictionary(Of String, ZipArchiveEntry), path As String, used As HashSet(Of String)) As Dictionary(Of Integer, String)
            Dim result As New Dictionary(Of Integer, String)()
            Dim doc As XDocument = LoadXml(entries, path, used)
            If doc Is Nothing Then Return result
            Dim i As Integer = 0
            For Each si As XElement In doc.Root.Elements(NsMain + "si")
                If si.Element(NsMain + "r") IsNot Nothing OrElse si.Element(NsMain + "rPh") IsNot Nothing Then result(i) = Flat(si)
                i += 1
            Next
            Return result
        End Function

        ''' <summary>Định dạng từng ô (gộp các ô liền nhau cùng định dạng trong một hàng): "A1:C1 : font ... · nền ...".</summary>
        Private Shared Function ReadFormats(doc As XDocument, rich As Dictionary(Of Integer, String), styleTexts As List(Of String), sb As StringBuilder) As Integer
            Dim data As XElement = doc.Root.Element(NsMain + "sheetData")
            If data Is Nothing Then Return 0
            Dim defText As String = If(styleTexts.Count > 0, styleTexts(0), "")
            Dim count As Integer = 0
            For Each row As XElement In data.Elements(NsMain + "row")
                Dim cells As New List(Of Tuple(Of String, Integer, String))()
                For Each c As XElement In row.Elements(NsMain + "c")
                    Dim p As New List(Of String)()
                    Dim s As Integer
                    If Integer.TryParse(CStr(c.Attribute("s")), s) AndAlso s > 0 AndAlso s < styleTexts.Count AndAlso styleTexts(s) <> defText Then p.Add(styleTexts(s))
                    Dim t As String = CStr(c.Attribute("t"))
                    If t = "s" Then
                        Dim v As XElement = c.Element(NsMain + "v")
                        Dim idx As Integer
                        Dim rt As String = Nothing
                        If v IsNot Nothing AndAlso Integer.TryParse(v.Value, idx) AndAlso rich.TryGetValue(idx, rt) Then p.Add("chữ định dạng riêng " & rt)
                    ElseIf t = "inlineStr" Then
                        Dim ie As XElement = c.Element(NsMain + "is")
                        If ie IsNot Nothing AndAlso (ie.Element(NsMain + "r") IsNot Nothing OrElse ie.Element(NsMain + "rPh") IsNot Nothing) Then p.Add("chữ định dạng riêng " & Flat(ie))
                    End If
                    If p.Count = 0 Then Continue For
                    Dim ref As String = CStr(c.Attribute("r"))
                    cells.Add(Tuple.Create(ref, ColNum(ref), String.Join(" · ", p)))
                Next
                Dim i As Integer = 0
                While i < cells.Count
                    Dim j As Integer = i
                    While j + 1 < cells.Count AndAlso cells(j + 1).Item2 = cells(j).Item2 + 1 AndAlso cells(j + 1).Item3 = cells(i).Item3
                        j += 1
                    End While
                    sb.Append(cells(i).Item1)
                    If j > i Then sb.Append(":").Append(cells(j).Item1)
                    sb.Append(" : ").Append(cells(i).Item3).Append(vbCrLf)
                    count += 1
                    i = j + 1
                End While
            Next
            Return count
        End Function

        ''' <summary>Bố cục sheet: thuộc tính sheet, cột, hàng, ô gộp, khung nhìn, in ấn, bảo vệ. Mỗi mục một dòng.</summary>
        Private Shared Function ReadLayout(doc As XDocument, styleTexts As List(Of String), sb As StringBuilder) As Integer
            Dim root As XElement = doc.Root
            Dim defText As String = If(styleTexts.Count > 0, styleTexts(0), "")
            Dim count As Integer = 0
            Dim styleOf As Func(Of XElement, String) =
                Function(e)
                    Dim s As Integer
                    If Integer.TryParse(CStr(e.Attribute("s")), s) AndAlso s > 0 AndAlso s < styleTexts.Count AndAlso styleTexts(s) <> defText Then Return "kiểu " & styleTexts(s)
                    Return Nothing
                End Function
            Dim addLine As Action(Of String) = Sub(line)
                                                   sb.Append(line).Append(vbCrLf)
                                                   count += 1
                                               End Sub
            For Each pair In {Tuple.Create("sheetPr", "Thuộc tính sheet"), Tuple.Create("sheetFormatPr", "Mặc định hàng/cột")}
                Dim e As XElement = root.Element(NsMain + pair.Item1)
                If e IsNot Nothing Then addLine(pair.Item2 & " : " & Flat(e))
            Next
            ' Cột (mở rộng từng cột rồi gộp lại, vì Excel có thể chia/gộp khoảng cột khác nhau khi lưu)
            Dim colTexts As New SortedDictionary(Of Integer, String)()
            Dim cols As XElement = root.Element(NsMain + "cols")
            If cols IsNot Nothing Then
                For Each col As XElement In cols.Elements(NsMain + "col")
                    Dim mn As Integer, mx As Integer
                    If Not Integer.TryParse(CStr(col.Attribute("min")), mn) OrElse Not Integer.TryParse(CStr(col.Attribute("max")), mx) Then Continue For
                    If mx > 16384 Then mx = 16384
                    Dim p As New List(Of String)()
                    If col.Attribute("width") IsNot Nothing Then p.Add("rộng " & CStr(col.Attribute("width")))
                    If IsTrue(CStr(col.Attribute("hidden"))) Then p.Add("ẩn")
                    Dim ol As Integer
                    If Integer.TryParse(CStr(col.Attribute("outlineLevel")), ol) AndAlso ol > 0 Then p.Add("nhóm " & ol)
                    If IsTrue(CStr(col.Attribute("collapsed"))) Then p.Add("thu gọn")
                    If IsTrue(CStr(col.Attribute("phonetic"))) Then p.Add("phiên âm")
                    Dim st As String = styleOf(col)
                    If st IsNot Nothing Then p.Add(st)
                    If p.Count = 0 Then Continue For
                    Dim text As String = String.Join(" · ", p)
                    For i As Integer = mn To mx
                        colTexts(i) = text
                    Next
                Next
            End If
            Dim keys As List(Of Integer) = colTexts.Keys.ToList()
            Dim a As Integer = 0
            While a < keys.Count
                Dim b As Integer = a
                While b + 1 < keys.Count AndAlso keys(b + 1) = keys(b) + 1 AndAlso colTexts(keys(b + 1)) = colTexts(keys(a))
                    b += 1
                End While
                addLine("Cột " & ColName(keys(a)) & If(b > a, ":" & ColName(keys(b)), "") & " : " & colTexts(keys(a)))
                a = b + 1
            End While
            ' Hàng (chỉ chiều cao đặt tay, ẩn, nhóm, định dạng cả hàng; chiều cao tự động đổi theo nội dung nên bỏ)
            Dim rowItems As New List(Of Tuple(Of Integer, String))()
            Dim data As XElement = root.Element(NsMain + "sheetData")
            If data IsNot Nothing Then
                For Each row As XElement In data.Elements(NsMain + "row")
                    Dim rn As Integer
                    If Not Integer.TryParse(CStr(row.Attribute("r")), rn) Then Continue For
                    Dim p As New List(Of String)()
                    If IsTrue(CStr(row.Attribute("customHeight"))) AndAlso row.Attribute("ht") IsNot Nothing Then p.Add("cao " & CStr(row.Attribute("ht")))
                    If IsTrue(CStr(row.Attribute("hidden"))) Then p.Add("ẩn")
                    Dim ol As Integer
                    If Integer.TryParse(CStr(row.Attribute("outlineLevel")), ol) AndAlso ol > 0 Then p.Add("nhóm " & ol)
                    If IsTrue(CStr(row.Attribute("collapsed"))) Then p.Add("thu gọn")
                    If IsTrue(CStr(row.Attribute("customFormat"))) Then
                        Dim st As String = styleOf(row)
                        If st IsNot Nothing Then p.Add(st)
                    End If
                    If IsTrue(CStr(row.Attribute("thickTop"))) Then p.Add("viền dày trên")
                    If IsTrue(CStr(row.Attribute("thickBot"))) Then p.Add("viền dày dưới")
                    If IsTrue(CStr(row.Attribute("ph"))) Then p.Add("phiên âm")
                    If p.Count > 0 Then rowItems.Add(Tuple.Create(rn, String.Join(" · ", p)))
                Next
            End If
            Dim ri As Integer = 0
            While ri < rowItems.Count
                Dim rj As Integer = ri
                While rj + 1 < rowItems.Count AndAlso rowItems(rj + 1).Item1 = rowItems(rj).Item1 + 1 AndAlso rowItems(rj + 1).Item2 = rowItems(ri).Item2
                    rj += 1
                End While
                addLine("Hàng " & rowItems(ri).Item1 & If(rj > ri, ":" & rowItems(rj).Item1, "") & " : " & rowItems(ri).Item2)
                ri = rj + 1
            End While
            ' Ô gộp
            Dim merges As New List(Of String)()
            Dim mc As XElement = root.Element(NsMain + "mergeCells")
            If mc IsNot Nothing Then
                For Each m As XElement In mc.Elements(NsMain + "mergeCell")
                    merges.Add(CStr(m.Attribute("ref")))
                Next
            End If
            merges.Sort(StringComparer.Ordinal)
            For Each m As String In merges
                addLine("Ô gộp " & m)
            Next
            ' Khung nhìn (bỏ ô đang chọn và vị trí cuộn)
            Dim views As XElement = root.Element(NsMain + "sheetViews")
            If views IsNot Nothing Then
                For Each sv As XElement In views.Elements(NsMain + "sheetView")
                    Dim copy As New XElement(sv)
                    copy.SetAttributeValue("tabSelected", Nothing)
                    copy.SetAttributeValue("topLeftCell", Nothing)
                    copy.Elements(NsMain + "selection").Remove()
                    For Each pane As XElement In copy.Elements(NsMain + "pane")
                        pane.SetAttributeValue("topLeftCell", Nothing)
                        pane.SetAttributeValue("activePane", Nothing)
                    Next
                    addLine("Khung nhìn : " & Flat(copy))
                Next
            End If
            For Each pair In {Tuple.Create("printOptions", "In ấn"), Tuple.Create("pageMargins", "In ấn"), Tuple.Create("pageSetup", "In ấn"),
                              Tuple.Create("headerFooter", "In ấn"), Tuple.Create("rowBreaks", "In ấn"), Tuple.Create("colBreaks", "In ấn"),
                              Tuple.Create("sheetProtection", "Bảo vệ sheet"), Tuple.Create("protectedRanges", "Bảo vệ sheet"),
                              Tuple.Create("phoneticPr", "Phiên âm"), Tuple.Create("ignoredErrors", "Bỏ qua cảnh báo lỗi")}
                Dim e As XElement = root.Element(NsMain + pair.Item1)
                If e IsNot Nothing Then addLine(pair.Item2 & " : " & Flat(e))
            Next
            Return count
        End Function

        ' ---------------- Đối tượng và quy tắc (giai đoạn 3) ----------------
        Private Shared Function LocalKid(e As XElement, name As String) As XElement
            Return e.Elements().FirstOrDefault(Function(k) k.Name.LocalName = name)
        End Function

        ''' <summary>Văn bản của từng dxf (định dạng khác biệt dùng cho định dạng có điều kiện và bảng), theo thứ tự.</summary>
        Private Shared Function LoadDxfs(entries As Dictionary(Of String, ZipArchiveEntry), path As String) As List(Of String)
            Dim result As New List(Of String)()
            Dim ze As ZipArchiveEntry = Nothing
            If path Is Nothing OrElse Not entries.TryGetValue(path, ze) Then Return result
            Dim doc As XDocument
            Using st As Stream = ze.Open()
                doc = XDocument.Load(st)
            End Using
            Dim d As XElement = doc.Root.Element(NsMain + "dxfs")
            If d Is Nothing Then Return result
            For Each x As XElement In d.Elements(NsMain + "dxf")
                result.Add(Flat(x))
            Next
            Return result
        End Function

        ''' <summary>Thay thuộc tính ...DxfId bằng nội dung dxf tương ứng (số thứ tự dxf do Excel đánh số lại khi lưu).</summary>
        Private Shared Function WithDxf(e As XElement, dxfs As List(Of String)) As XElement
            Dim copy As New XElement(e)
            For Each x As XElement In copy.DescendantsAndSelf().ToList()
                For Each a As XAttribute In x.Attributes().Where(Function(t) t.Name.LocalName.EndsWith("DxfId", StringComparison.OrdinalIgnoreCase)).ToList()
                    Dim i As Integer
                    Dim txt As String = If(Integer.TryParse(a.Value, i) AndAlso i >= 0 AndAlso i < dxfs.Count, dxfs(i), "#" & a.Value)
                    Dim nm As String = a.Name.LocalName.Substring(0, a.Name.LocalName.Length - 2)
                    a.Remove()
                    x.SetAttributeValue(nm, txt)
                Next
            Next
            Return copy
        End Function

        ''' <summary>
        ''' Quy tắc và đối tượng của sheet: liên kết, kiểm tra dữ liệu, định dạng có điều kiện, bộ lọc, bảng, ghi chú (comment), hình/ảnh/biểu đồ.
        ''' Mỗi mục một dòng, sắp xếp theo nội dung (Excel đánh số lại mã khi lưu).
        ''' </summary>
        Private Shared Function ReadObjects(entries As Dictionary(Of String, ZipArchiveEntry), sheetPart As String, doc As XDocument, dxfs As List(Of String),
                                            sheetName As String, used As HashSet(Of String), net As List(Of KeyValuePair(Of String, String)),
                                            sb As StringBuilder) As Integer
            Dim root As XElement = doc.Root
            Dim lines As New List(Of String)()
            Dim buckets As New SortedDictionary(Of String, List(Of String))(StringComparer.Ordinal)
            Dim rels As List(Of Rel) = GetRels(entries, sheetPart, used)
            Dim byId As Dictionary(Of String, Rel) = rels.GroupBy(Function(r) r.Id).ToDictionary(Function(g) g.Key, Function(g) g.First())
            For Each h As XElement In root.Elements(NsMain + "hyperlinks").Elements(NsMain + "hyperlink")
                Dim line As String = "Liên kết : " & Flat(h)
                Dim rid As String = CStr(h.Attribute(NsRel + "id"))
                Dim hr As Rel = Nothing
                If rid IsNot Nothing AndAlso byId.TryGetValue(rid, hr) Then line &= " → " & hr.Target
                lines.Add(line)
            Next
            For Each dv As XElement In root.Elements(NsMain + "dataValidations").Elements(NsMain + "dataValidation")
                lines.Add("Kiểm tra dữ liệu : " & Flat(dv))
            Next
            For Each cf As XElement In root.Elements(NsMain + "conditionalFormatting")
                lines.Add("Định dạng có điều kiện : " & Flat(WithDxf(cf, dxfs)))
            Next
            For Each pair In {Tuple.Create("autoFilter", "Bộ lọc"), Tuple.Create("sortState", "Sắp xếp")}
                Dim e As XElement = root.Element(NsMain + pair.Item1)
                If e IsNot Nothing Then lines.Add(pair.Item2 & " : " & Flat(e))
            Next
            For Each r As Rel In rels
                If r.External OrElse Not entries.ContainsKey(r.Target) Then Continue For
                Select Case r.TypeShort
                    Case "table"
                        Dim td As XDocument = LoadXml(entries, r.Target, used)
                        If td Is Nothing Then Continue For
                        Dim copy As XElement = WithDxf(td.Root, dxfs)
                        copy.SetAttributeValue("id", Nothing)
                        lines.Add("Bảng : " & Flat(copy))
                        CollectSub(entries, r.Target, "table", buckets, sheetName, used)
                    Case "comments"
                        Dim cd As XDocument = LoadXml(entries, r.Target, used)
                        If cd Is Nothing Then Continue For
                        Dim authors As List(Of String) = cd.Root.Elements(NsMain + "authors").Elements(NsMain + "author").Select(Function(a) a.Value).ToList()
                        For Each cm As XElement In cd.Root.Elements(NsMain + "commentList").Elements(NsMain + "comment")
                            Dim ai As Integer
                            Dim author As String = If(Integer.TryParse(CStr(cm.Attribute("authorId")), ai) AndAlso ai >= 0 AndAlso ai < authors.Count, authors(ai), "")
                            Dim te As XElement = cm.Element(NsMain + "text")
                            Dim l As String = "Ghi chú " & CStr(cm.Attribute("ref")) & " (" & author & ") : " & Quote(If(te Is Nothing, "", RichText(te)))
                            If te IsNot Nothing AndAlso te.Element(NsMain + "r") IsNot Nothing Then l &= " · định dạng chữ " & OpaqueText(Flat(te))
                            lines.Add(l)
                        Next
                        CollectSub(entries, r.Target, "comments", buckets, sheetName, used)
                    Case "drawing"
                        ReadDrawing(entries, r.Target, used, lines, buckets, sheetName)
                    Case "vmlDrawing"
                        ReadVml(entries, r.Target, used, lines, buckets, sheetName)
                    Case "threadedComment"
                        Dim thd As XDocument = LoadXml(entries, r.Target, used)
                        If thd Is Nothing Then Continue For
                        For Each tc As XElement In thd.Root.Elements().Where(Function(x) x.Name.LocalName = "threadedComment")
                            Dim tx As XElement = LocalKid(tc, "text")
                            lines.Add("Ghi chú chuỗi " & CStr(tc.Attribute("ref")) & " (người " & CStr(tc.Attribute("personId")) & ", " & CStr(tc.Attribute("dT")) &
                                      If(CStr(tc.Attribute("parentId")) IsNot Nothing, ", trả lời", "") & If(IsTrue(CStr(tc.Attribute("done"))), ", đã xong", "") & ") : " & Quote(If(tx Is Nothing, "", tx.Value)))
                        Next
                        CollectSub(entries, r.Target, "threadedComment", buckets, sheetName, used)
                    Case "pivotTable"
                        ReadPivot(entries, r.Target, used, dxfs, lines, buckets, sheetName)
                    Case "slicer"
                        Dim sd As XDocument = LoadXml(entries, r.Target, used)
                        If sd Is Nothing Then Continue For
                        For Each sl As XElement In sd.Root.Elements()
                            lines.Add("Slicer : " & Flat(sl))
                        Next
                        CollectSub(entries, r.Target, "slicer", buckets, sheetName, used)
                End Select
            Next
            For Each ex As XElement In root.Elements(NsMain + "extLst").Elements(NsMain + "ext")
                For Each k As XElement In ex.Elements().ToList()
                    Dim ln As String = k.Name.LocalName
                    If ln = "conditionalFormattings" OrElse ln = "dataValidations" OrElse ln = "sparklineGroups" Then
                        For Each item As XElement In k.Elements()
                            Dim cp As New XElement(item)
                            For Each rr As XElement In cp.Descendants().Where(Function(x) x.Name.LocalName = "cfRule")
                                rr.SetAttributeValue("id", Nothing)
                            Next
                            lines.Add("Mở rộng (" & ln & ") : " & Flat(cp))
                        Next
                    End If
                Next
            Next
            lines.Sort(StringComparer.Ordinal)
            For Each l As String In lines
                sb.Append(l).Append(vbCrLf)
            Next
            For Each kv In buckets
                net.Add(New KeyValuePair(Of String, String)(kv.Key, BucketValue(kv.Value)))
            Next
            Return lines.Count
        End Function

        ''' <summary>Các phần phụ của một phần đã đọc (không thuộc loại đã giải mã) vào lưới an toàn.</summary>
        Private Shared Sub CollectSub(entries As Dictionary(Of String, ZipArchiveEntry), part As String, label As String,
                                      buckets As SortedDictionary(Of String, List(Of String)), sheetName As String, used As HashSet(Of String))
            For Each r In GetRels(entries, part, used)
                If r.External Then
                    AddBucket(buckets, sheetName & " · " & label & " (phần phụ)", "liên kết ngoài " & r.Target)
                ElseIf Not used.Contains(r.Target) Then
                    Collect(entries, r.Target, sheetName & " · " & label & " (phần phụ)", buckets, used, False)
                End If
            Next
        End Sub

        Private Shared Function Marker(m As XElement) As String
            Dim v As Func(Of String, String) = Function(n) If(LocalKid(m, n) Is Nothing, "0", LocalKid(m, n).Value)
            Dim c As Integer, r As Integer
            Integer.TryParse(v("col"), c)
            Integer.TryParse(v("row"), r)
            Return ColName(c + 1) & (r + 1) & "+" & v("colOff") & "," & v("rowOff")
        End Function

        Private Shared Function SchemeIdx(v As String) As Integer
            Select Case v
                Case "lt1", "bg1" : Return 0
                Case "dk1", "tx1" : Return 1
                Case "lt2", "bg2" : Return 2
                Case "dk2", "tx2" : Return 3
                Case "accent1" : Return 4
                Case "accent2" : Return 5
                Case "accent3" : Return 6
                Case "accent4" : Return 7
                Case "accent5" : Return 8
                Case "accent6" : Return 9
                Case "hlink" : Return 10
                Case "folHlink" : Return 11
            End Select
            Return -1
        End Function

        ''' <summary>Màu DrawingML (srgbClr/schemeClr/sysClr) sang chuỗi như màu ô: rgb=FFRRGGBB hoặc theme=N, tint=T (lumMod/lumOff/shade đổi gần đúng sang tint).</summary>
        Private Shared Function ClrFlat(parent As XElement) As String
            If parent Is Nothing Then Return ""
            For Each c As XElement In parent.Elements()
                Select Case c.Name.LocalName
                    Case "srgbClr"
                        Return "rgb=FF" & If(CStr(c.Attribute("val")), "000000").ToUpperInvariant()
                    Case "sysClr"
                        Return "rgb=FF" & If(CStr(c.Attribute("lastClr")), "000000").ToUpperInvariant()
                    Case "schemeClr"
                        Dim idx As Integer = SchemeIdx(CStr(c.Attribute("val")))
                        If idx < 0 Then Return ""
                        Dim lm As Double = 100000
                        Dim lo As Double = 0
                        Dim sh As Double = 100000
                        For Each k As XElement In c.Elements()
                            Dim v As Double = 0
                            Double.TryParse(CStr(k.Attribute("val")), NumberStyles.Float, CultureInfo.InvariantCulture, v)
                            Select Case k.Name.LocalName
                                Case "lumMod" : lm = v
                                Case "lumOff" : lo = v
                                Case "shade" : sh = v
                            End Select
                        Next
                        Dim tint As Double = 0
                        If lo > 0 Then
                            tint = lo / 100000.0
                        ElseIf lm < 100000 Then
                            tint = lm / 100000.0 - 1
                        ElseIf sh < 100000 Then
                            tint = sh / 100000.0 - 1
                        End If
                        Return "theme=" & idx & If(Math.Abs(tint) > 0.0001, ", tint=" & tint.ToString("0.####", CultureInfo.InvariantCulture), "")
                End Select
            Next
            Return ""
        End Function

        ''' <summary>Dáng và màu của một hình (sp/cxnSp...): dạng hình, tô, viền, xoay/lật, màu và cỡ chữ; thiếu trong spPr thì lấy từ style như Excel.</summary>
        Private Shared Function ShapeLook(obj As XElement) As String
            Dim parts As New List(Of String)
            Dim sp As XElement = LocalKid(obj, "spPr")
            Dim st As XElement = LocalKid(obj, "style")
            If sp IsNot Nothing Then
                Dim geom As XElement = LocalKid(sp, "prstGeom")
                If geom IsNot Nothing Then
                    parts.Add("prst=" & CStr(geom.Attribute("prst")))
                ElseIf LocalKid(sp, "custGeom") IsNot Nothing Then
                    parts.Add("prst=cust")
                End If
                Dim xf As XElement = LocalKid(sp, "xfrm")
                If xf IsNot Nothing Then
                    Dim rot As Integer
                    If Integer.TryParse(CStr(xf.Attribute("rot")), rot) AndAlso rot <> 0 Then parts.Add("rot=" & (rot \ 60000).ToString(CultureInfo.InvariantCulture))
                    If CStr(xf.Attribute("flipH")) = "1" Then parts.Add("flipH")
                    If CStr(xf.Attribute("flipV")) = "1" Then parts.Add("flipV")
                End If
            End If
            Dim fill As String = Nothing
            If sp IsNot Nothing Then
                If LocalKid(sp, "noFill") IsNot Nothing Then
                    fill = "none"
                ElseIf LocalKid(sp, "solidFill") IsNot Nothing Then
                    fill = ClrFlat(LocalKid(sp, "solidFill"))
                ElseIf LocalKid(sp, "gradFill") IsNot Nothing Then
                    Dim gl As XElement = LocalKid(LocalKid(sp, "gradFill"), "gsLst")
                    If gl IsNot Nothing AndAlso gl.Elements().Any() Then fill = ClrFlat(gl.Elements().First())
                End If
            End If
            If fill Is Nothing AndAlso st IsNot Nothing Then
                Dim fr As XElement = LocalKid(st, "fillRef")
                If fr IsNot Nothing Then fill = If(CStr(fr.Attribute("idx")) = "0", "none", ClrFlat(fr))
            End If
            If fill IsNot Nothing Then parts.Add(If(fill = "none" OrElse fill = "", "fill=none", "fill(" & fill & ")"))
            Dim line As String = Nothing
            Dim lw As String = Nothing
            Dim ln As XElement = If(sp Is Nothing, Nothing, LocalKid(sp, "ln"))
            If ln IsNot Nothing Then
                lw = CStr(ln.Attribute("w"))
                If LocalKid(ln, "noFill") IsNot Nothing Then
                    line = "none"
                ElseIf LocalKid(ln, "solidFill") IsNot Nothing Then
                    line = ClrFlat(LocalKid(ln, "solidFill"))
                End If
            End If
            If line Is Nothing AndAlso st IsNot Nothing Then
                Dim lr As XElement = LocalKid(st, "lnRef")
                If lr IsNot Nothing Then
                    Dim li As String = If(CStr(lr.Attribute("idx")), "0")
                    line = If(li = "0", "none", ClrFlat(lr))
                    If lw Is Nothing Then lw = If(li = "1", "9525", "12700")
                End If
            End If
            If line IsNot Nothing Then parts.Add(If(line = "none" OrElse line = "", "line=none", "line(" & line & ")"))
            If lw IsNot Nothing AndAlso line <> "none" Then parts.Add("lw=" & lw)
            Dim rpr As XElement = obj.Descendants().FirstOrDefault(Function(e) e.Name.LocalName = "rPr" OrElse e.Name.LocalName = "defRPr")
            Dim tc As String = Nothing
            If rpr IsNot Nothing Then
                If LocalKid(rpr, "solidFill") IsNot Nothing Then tc = ClrFlat(LocalKid(rpr, "solidFill"))
                Dim sz As Integer
                If Integer.TryParse(CStr(rpr.Attribute("sz")), sz) Then parts.Add("sz=" & (sz / 100.0).ToString("0.#", CultureInfo.InvariantCulture))
                If CStr(rpr.Attribute("b")) = "1" Then parts.Add("b")
            End If
            If String.IsNullOrEmpty(tc) AndAlso st IsNot Nothing Then
                Dim fo As XElement = LocalKid(st, "fontRef")
                If fo IsNot Nothing Then tc = ClrFlat(fo)
            End If
            If Not String.IsNullOrEmpty(tc) Then parts.Add("tc(" & tc & ")")
            If obj.Descendants().Any(Function(e) e.Name.LocalName = "cNvSpPr" AndAlso CStr(e.Attribute("txBox")) = "1") Then parts.Add("txbox")
            If parts.Count = 0 Then Return ""
            Return " dạng{" & String.Join("; ", parts) & "}"
        End Function
        ''' <summary>Hình, ảnh, biểu đồ, nhóm... trong drawing: mỗi neo một dòng (tên, loại, vị trí, chữ, macro, ảnh/biểu đồ, mã chi tiết).</summary>
        Private Shared Sub ReadDrawing(entries As Dictionary(Of String, ZipArchiveEntry), part As String, used As HashSet(Of String), lines As List(Of String),
                                       buckets As SortedDictionary(Of String, List(Of String)), sheetName As String)
            Dim dd As XDocument = LoadXml(entries, part, used)
            If dd Is Nothing Then Return
            Dim drels As Dictionary(Of String, Rel) = GetRels(entries, part, used).GroupBy(Function(r) r.Id).ToDictionary(Function(g) g.Key, Function(g) g.First())
            Dim kinds As String() = {"sp", "pic", "graphicFrame", "grpSp", "cxnSp"}
            For Each anchor As XElement In dd.Root.Elements()
                Dim obj As XElement = anchor.Descendants().FirstOrDefault(Function(e) kinds.Contains(e.Name.LocalName))
                Dim sbl As New StringBuilder()
                If obj Is Nothing Then
                    sbl.Append("Hình (không rõ loại)")
                Else
                    Dim nv As XElement = obj.Descendants().FirstOrDefault(Function(e) e.Name.LocalName = "cNvPr")
                    sbl.Append("Hình """).Append(If(nv Is Nothing, "", CStr(nv.Attribute("name")))).Append(""" [").Append(obj.Name.LocalName).Append("]")
                    Dim descr As String = If(nv Is Nothing, Nothing, CStr(nv.Attribute("descr")))
                    If Not String.IsNullOrEmpty(descr) Then sbl.Append(" mô tả ").Append(Quote(descr))
                    If obj.Attribute("macro") IsNot Nothing AndAlso CStr(obj.Attribute("macro")).Length > 0 Then sbl.Append(" macro ").Append(CStr(obj.Attribute("macro")))
                End If
                Dim fromEl As XElement = LocalKid(anchor, "from")
                Dim toEl As XElement = LocalKid(anchor, "to")
                Dim extEl As XElement = LocalKid(anchor, "ext")
                sbl.Append(" ").Append(anchor.Name.LocalName)
                If fromEl IsNot Nothing Then sbl.Append(" ").Append(Marker(fromEl))
                If toEl IsNot Nothing Then sbl.Append(" → ").Append(Marker(toEl))
                If extEl IsNot Nothing Then sbl.Append(" cỡ ").Append(CStr(extEl.Attribute("cx"))).Append("x").Append(CStr(extEl.Attribute("cy")))
                If CStr(anchor.Attribute("editAs")) IsNot Nothing Then sbl.Append(" editAs=").Append(CStr(anchor.Attribute("editAs")))
                If obj IsNot Nothing Then
                    Dim txt As String = String.Join("", obj.Descendants().Where(Function(e) e.Name.LocalName = "t").Select(Function(e) e.Value))
                    If txt.Length > 0 Then sbl.Append(" chữ ").Append(Quote(txt))
                    sbl.Append(ShapeLook(obj))
                End If
                For Each a As XAttribute In anchor.Descendants().SelectMany(Function(e) e.Attributes()).Where(Function(x) x.Name.Namespace = NsRel).ToList()
                    Dim r As Rel = Nothing
                    If Not drels.TryGetValue(a.Value, r) Then Continue For
                    If r.External Then
                        sbl.Append(" liên kết ").Append(r.Target)
                    ElseIf r.TypeShort = "image" AndAlso entries.ContainsKey(r.Target) Then
                        used.Add(r.Target)
                        sbl.Append(" ảnh ").Append(Opaque(ReadBytes(entries(r.Target))))
                    ElseIf r.TypeShort = "chart" AndAlso entries.ContainsKey(r.Target) Then
                        sbl.Append(" biểu đồ ").Append(ChartSummary(entries, r.Target, used, buckets, sheetName))
                    ElseIf entries.ContainsKey(r.Target) AndAlso Not used.Contains(r.Target) Then
                        Collect(entries, r.Target, sheetName & " · drawing (phần phụ)", buckets, used, False)
                    End If
                Next
                Dim norm As New XElement(anchor)
                For Each e As XElement In norm.Descendants().Where(Function(x) x.Name.LocalName = "creationId").ToList()
                    e.Remove()
                Next
                For Each e As XElement In norm.Descendants().Where(Function(x) x.Name.LocalName = "cNvPr").ToList()
                    e.SetAttributeValue("id", Nothing)
                Next
                StripVolatile(norm)
                StripIds(norm)
                sbl.Append(" · chi tiết ").Append(OpaqueText(norm.ToString(SaveOptions.DisableFormatting)))
                lines.Add(sbl.ToString())
            Next
            CollectSub(entries, part, "drawing", buckets, sheetName, used)
        End Sub

        ''' <summary>Biểu đồ: loại, các chuỗi số liệu (công thức vùng ô), tiêu đề, mã băm phần còn lại (bỏ bộ nhớ đệm giá trị).</summary>
        Private Shared Function ChartSummary(entries As Dictionary(Of String, ZipArchiveEntry), part As String, used As HashSet(Of String),
                                             buckets As SortedDictionary(Of String, List(Of String)), sheetName As String) As String
            Dim cd As XDocument = LoadXml(entries, part, used)
            If cd Is Nothing Then Return "(không đọc được)"
            Dim sb As New StringBuilder()
            Dim plot As XElement = cd.Root.Descendants().FirstOrDefault(Function(e) e.Name.LocalName = "plotArea")
            If plot IsNot Nothing Then
                sb.Append(String.Join("+", plot.Elements().Where(Function(e) e.Name.LocalName.EndsWith("Chart", StringComparison.Ordinal)).Select(Function(e) e.Name.LocalName)))
                Dim sers As List(Of String) = plot.Descendants().Where(Function(e) e.Name.LocalName = "ser").
                    Select(Function(s) String.Join(",", s.Descendants().Where(Function(e) e.Name.LocalName = "f").Select(Function(e) e.Value))).ToList()
                sb.Append(" ser{").Append(String.Join("; ", sers)).Append("}")
            End If
            Dim title As XElement = cd.Root.Descendants().FirstOrDefault(Function(e) e.Name.LocalName = "title")
            If title IsNot Nothing Then sb.Append(" tiêu đề ").Append(Quote(String.Join("", title.Descendants().Where(Function(e) e.Name.LocalName = "t").Select(Function(e) e.Value))))
            Dim clone As New XElement(cd.Root)
            For Each e As XElement In clone.Descendants().Where(Function(x) x.Name.LocalName = "numCache" OrElse x.Name.LocalName = "strCache" OrElse x.Name.LocalName = "multiLvlStrCache").ToList()
                e.Remove()
            Next
            StripVolatile(clone)
            StripIds(clone)
            ' Mã trục (axId/crossAx) là số ngẫu nhiên mỗi lần lưu: đánh số lại theo thứ tự xuất hiện
            Dim axMap As New Dictionary(Of String, String)(StringComparer.Ordinal)
            For Each e As XElement In clone.Descendants().Where(Function(x) x.Name.LocalName = "axId" OrElse x.Name.LocalName = "crossAx")
                Dim v As String = CStr(e.Attribute("val"))
                If v Is Nothing Then Continue For
                Dim n As String = Nothing
                If Not axMap.TryGetValue(v, n) Then
                    n = "ax" & axMap.Count
                    axMap(v) = n
                End If
                e.SetAttributeValue("val", n)
            Next
            sb.Append(" · mã ").Append(OpaqueText(clone.ToString(SaveOptions.DisableFormatting)))
            Dim lb As New SortedDictionary(Of String, List(Of String))(StringComparer.Ordinal)
            CollectSub(entries, part, "chart", lb, sheetName, used)
            For Each kv In lb
                sb.Append(" · phụ ").Append(BucketValue(kv.Value))
            Next
            Return sb.ToString()
        End Function

        ''' <summary>VML của sheet: hộp ghi chú, control biểu mẫu (nút, checkbox, danh sách...: macro gán, ô liên kết) và hình xem trước ActiveX; mỗi hình một dòng.</summary>
        Private Shared Sub ReadVml(entries As Dictionary(Of String, ZipArchiveEntry), part As String, used As HashSet(Of String), lines As List(Of String),
                                   buckets As SortedDictionary(Of String, List(Of String)), sheetName As String)
            Dim vd As XDocument = Nothing
            Try
                vd = LoadXml(entries, part, used)
            Catch ex As Exception
                vd = Nothing
            End Try
            If vd Is Nothing Then
                Collect(entries, part, sheetName & " · vmlDrawing", buckets, used, False)
                Return
            End If
            For Each r In GetRels(entries, part, used)
                If Not r.External Then Collect(entries, r.Target, sheetName & " · vmlDrawing", buckets, used, True)
            Next
            For Each sh As XElement In vd.Root.Descendants().Where(Function(x) x.Name.LocalName = "shape")
                Dim cd As XElement = LocalKid(sh, "ClientData")
                Dim sbl As New StringBuilder("Hình VML")
                If cd IsNot Nothing Then
                    sbl.Append(" [").Append(CStr(cd.Attribute("ObjectType"))).Append("]")
                    For Each k As XElement In cd.Elements()
                        Select Case k.Name.LocalName
                            Case "Anchor", "Row", "Column", "FmlaMacro", "FmlaLink", "FmlaRange", "FmlaGroup", "Checked", "Min", "Max", "Inc", "Page", "Val", "Sel",
                                 "Dx", "SelType", "MultiSel", "LCT", "Visible", "AutoFill", "AutoLine", "Locked", "LockText", "PrintObject", "Disabled", "DropLines", "NoThreeD"
                                sbl.Append(" ").Append(k.Name.LocalName).Append("=").Append(k.Value.Trim().Replace(vbCr, "").Replace(vbLf, ""))
                        End Select
                    Next
                End If
                Dim tb As XElement = LocalKid(sh, "textbox")
                If tb IsNot Nothing Then
                    Dim txt As String = tb.Value.Trim()
                    If txt.Length > 0 Then sbl.Append(" chữ ").Append(Quote(txt))
                End If
                Dim norm As New XElement(sh)
                For Each x As XElement In norm.Descendants().Where(Function(q) q.Name.LocalName = "imagedata").ToList()
                    x.Remove()
                Next
                norm.Attributes().Where(Function(a) a.Name.LocalName = "id" OrElse a.Name.LocalName = "spid" OrElse a.Name.LocalName = "relid").Remove()
                StripIds(norm)
                sbl.Append(" · chi tiết ").Append(OpaqueText(Regex.Replace(norm.ToString(SaveOptions.DisableFormatting), "z-index:\d+;?", "")))
                lines.Add(sbl.ToString())
            Next
        End Sub

        ''' <summary>Pivot table: định nghĩa (bỏ số phiên bản và mã cache) và nguồn/trường của pivot cache.</summary>
        Private Shared Sub ReadPivot(entries As Dictionary(Of String, ZipArchiveEntry), part As String, used As HashSet(Of String), dxfs As List(Of String),
                                     lines As List(Of String), buckets As SortedDictionary(Of String, List(Of String)), sheetName As String)
            Dim pd As XDocument = LoadXml(entries, part, used)
            If pd Is Nothing Then Return
            Dim copy As XElement = WithDxf(pd.Root, dxfs)
            For Each a As String In {"cacheId", "createdVersion", "updatedVersion", "minRefreshableVersion", "refreshedVersion"}
                copy.SetAttributeValue(a, Nothing)
            Next
            lines.Add("Pivot : " & Flat(copy))
            For Each r In GetRels(entries, part, used)
                If r.External OrElse Not entries.ContainsKey(r.Target) Then Continue For
                If r.TypeShort = "pivotCacheDefinition" Then
                    Dim cdoc As XDocument = LoadXml(entries, r.Target, used)
                    If cdoc Is Nothing Then Continue For
                    Dim sbl As New StringBuilder("Pivot cache : ")
                    Dim src As XElement = LocalKid(cdoc.Root, "cacheSource")
                    If src IsNot Nothing Then sbl.Append(Flat(src))
                    Dim cf As XElement = LocalKid(cdoc.Root, "cacheFields")
                    If cf IsNot Nothing Then sbl.Append(" · trường ").Append(String.Join(", ", cf.Elements().Select(Function(x) CStr(x.Attribute("name")))))
                    sbl.Append(" · recordCount=").Append(CStr(cdoc.Root.Attribute("recordCount")))
                    For Each cr In GetRels(entries, r.Target, used)
                        If cr.External OrElse Not entries.ContainsKey(cr.Target) Then Continue For
                        used.Add(cr.Target)
                        If cr.TypeShort = "pivotCacheRecords" Then sbl.Append(" · dữ liệu ").Append(NormalizedHash(entries, cr.Target))
                    Next
                    lines.Add(sbl.ToString())
                Else
                    Collect(entries, r.Target, sheetName & " · pivotTable (phần phụ)", buckets, used, False)
                End If
            Next
        End Sub

        ' ---------------- Tiện ích ----------------
        Private Shared Function LoadXml(entries As Dictionary(Of String, ZipArchiveEntry), path As String, used As HashSet(Of String)) As XDocument
            Dim e As ZipArchiveEntry = Nothing
            If Not entries.TryGetValue(path, e) Then Return Nothing
            used.Add(path)
            Using st As Stream = e.Open()
                Return XDocument.Load(st)
            End Using
        End Function

        Private Shared Function LoadRels(entries As Dictionary(Of String, ZipArchiveEntry), path As String, baseDir As String,
                                         used As HashSet(Of String)) As Dictionary(Of String, String)
            Dim d As New Dictionary(Of String, String)(StringComparer.Ordinal)
            Dim doc As XDocument = LoadXml(entries, path, used)
            If doc Is Nothing Then Return d
            For Each r As XElement In doc.Root.Elements(NsPkgRel + "Relationship")
                d(CStr(r.Attribute("Id"))) = ResolvePath(baseDir, CStr(r.Attribute("Target")))
            Next
            Return d
        End Function

        Private Shared Function RelTargets(entries As Dictionary(Of String, ZipArchiveEntry), path As String, baseDir As String) As List(Of KeyValuePair(Of String, String))
            Dim list As New List(Of KeyValuePair(Of String, String))()
            Dim e As ZipArchiveEntry = Nothing
            If Not entries.TryGetValue(path, e) Then Return list
            Dim doc As XDocument
            Using st As Stream = e.Open()
                doc = XDocument.Load(st)
            End Using
            For Each r As XElement In doc.Root.Elements(NsPkgRel + "Relationship")
                list.Add(New KeyValuePair(Of String, String)(CStr(r.Attribute("Type")), ResolvePath(baseDir, CStr(r.Attribute("Target")))))
            Next
            Return list
        End Function

        Private Shared Function ResolvePath(baseDir As String, target As String) As String
            If target.StartsWith("/", StringComparison.Ordinal) Then Return target.TrimStart("/"c)
            Dim parts As New List(Of String)((baseDir & target).Split("/"c))
            Dim result As New List(Of String)()
            For Each p As String In parts
                If p = ".." Then
                    If result.Count > 0 Then result.RemoveAt(result.Count - 1)
                ElseIf p <> "." AndAlso p.Length > 0 Then
                    result.Add(p)
                End If
            Next
            Return String.Join("/", result)
        End Function

        Private Shared Function ReadBytes(e As ZipArchiveEntry) As Byte()
            Using st As Stream = e.Open(), ms As New MemoryStream()
                st.CopyTo(ms)
                Return ms.ToArray()
            End Using
        End Function

        Private Shared Function IsTrue(s As String) As Boolean
            Return s = "1" OrElse String.Equals(s, "true", StringComparison.OrdinalIgnoreCase)
        End Function

        Private Shared Function Opaque(bytes As Byte()) As String
            Using sha As SHA256 = SHA256.Create()
                Dim h As Byte() = sha.ComputeHash(bytes)
                Return bytes.Length & " byte, mã " & BitConverter.ToString(h, 0, 8).Replace("-", "")
            End Using
        End Function

        Private Shared Function OpaqueText(s As String) As String
            Return Opaque(Encoding.UTF8.GetBytes(s))
        End Function

        ''' <summary>So hai văn bản của dòng [Khác]: tên các phần khác nhau, dạng thông báo.</summary>
        Public Shared Function OtherNote(textA As String, textB As String) As String
            Dim a As Dictionary(Of String, String) = Lines(textA)
            Dim b As Dictionary(Of String, String) = Lines(textB)
            Dim names As New List(Of String)()
            For Each k As String In a.Keys.Union(b.Keys)
                Dim va As String = Nothing, vb As String = Nothing
                a.TryGetValue(k, va)
                b.TryGetValue(k, vb)
                If va <> vb Then names.Add(k)
            Next
            If names.Count = 0 Then Return ""
            Return "Có khác nhau (chưa đọc được cụ thể): " & String.Join(", ", names)
        End Function

        Private Shared Function Lines(text As String) As Dictionary(Of String, String)
            Dim d As New Dictionary(Of String, String)(StringComparer.Ordinal)
            For Each line As String In If(text, "").Split({vbCrLf, vbLf}, StringSplitOptions.RemoveEmptyEntries)
                Dim eq As Integer = line.LastIndexOf(" = ", StringComparison.Ordinal)
                If eq > 0 Then d(line.Substring(0, eq)) = line.Substring(eq + 3)
            Next
            Return d
        End Function
    End Class

End Namespace
