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
                entries(e.FullName.TrimStart("/"c)) = e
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
            For Each kv In RelTargets(entries, wbDir & "_rels/" & IO.Path.GetFileName(wbPath) & ".rels", wbDir)
                If kv.Key.EndsWith("/sharedStrings", StringComparison.Ordinal) Then strs = LoadShared(entries, kv.Value, used)
                If kv.Key.EndsWith("/styles", StringComparison.Ordinal) Then styleTarget = kv.Value
            Next
            If styleTarget IsNot Nothing Then dateStyles = LoadDateStyles(entries, styleTarget)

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
                    AddBucket(buckets, sheetName & " · " & r.TypeShort, "liên kết ngoài " & r.Target)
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
                Dim dt As DateTime = If(date1904, New DateTime(1904, 1, 1).AddDays(serial), DateTime.FromOADate(serial))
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
            Return """" & s.Replace(vbCr, "\r").Replace(vbLf, "\n").Replace(vbTab, "\t") & """"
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
            root.Descendants().Where(Function(e) IsVolatileNs(e.Name.NamespaceName)).ToList().ForEach(Sub(e) e.Remove())
            ' mc:AlternateContent chỉ còn rỗng sau khi bỏ x15ac:absPath (đường dẫn thư mục chứa file)
            root.Descendants().Where(Function(e) e.Name.LocalName = "AlternateContent" AndAlso Not e.Descendants().Any(Function(d) d.Name.LocalName <> "Choice" AndAlso d.Name.LocalName <> "Fallback")).ToList().ForEach(Sub(e) e.Remove())
            For Each e As XElement In root.DescendantsAndSelf()
                e.Attributes().Where(Function(a) IsVolatileAttr(a)).ToList().ForEach(Sub(a) a.Remove())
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
