Imports System.IO
Imports VbaSync.Hosts

Namespace Core

    Public Enum CmpStatus
        Different
        Same
        OnlyA
        OnlyB
    End Enum

    Public Class CompareItem
        Public Property Name As String
        Public Property TypeName As String
        Public Property Status As CmpStatus
        Public Property LinesA As Integer
        Public Property LinesB As Integer
        Public Property TextA As String = ""
        Public Property TextB As String = ""
        ' Văn bản chỉ để hiển thị trong Preview (nhóm Định dạng chữ: có chữ, còn TextA/TextB chỉ có định dạng); Nothing = dùng TextA/TextB
        Public Property DisplayA As String
        Public Property DisplayB As String
        ''' <summary>Dấu tick ở cột Chọn (dùng cho Xuất HTML), chỉ có nghĩa với dòng khác Giống.</summary>
        Public Property Checked As Boolean
        ''' <summary>Ghi chú thêm, ví dụ dòng giao diện có phần chưa đọc được khác nhau.</summary>
        Public Property Note As String = ""
        ''' <summary>Dòng bản vẽ .dwg: đối tượng hai bên và danh sách khác biệt cho cửa sổ Preview.</summary>
        Friend Property Drawing As DwgResult

        ''' <summary>Dòng giao diện khác nhau: ghi chú tên control có phần chưa đọc được cụ thể.</summary>
        Friend Sub FillLayoutNote()
            If TypeName = FileEntry.LayoutTypeName AndAlso Status = CmpStatus.Different Then Note = FrxLayout.OpaqueNote(TextA, TextB)
        End Sub
    End Class

    ''' <summary>Kết quả quét một thư mục code: các file text cấp trên cùng và cờ có thư mục con chứa file (không được so sánh).</summary>
    Public Class FolderScan
        Public ReadOnly Files As New List(Of String)()
        Public Property HasSubFiles As Boolean
    End Class

    ''' <summary>So sánh code của hai file VBA cùng loại: export từng file ra thư mục tạm, đọc vào bộ nhớ rồi xóa. Không ghi gì vào hai file.</summary>
    Public NotInheritable Class CompareService
        Private Sub New()
        End Sub

        Private NotInheritable Class Side
            Public ReadOnly Texts As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            Public ReadOnly Types As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            Public ReadOnly Order As New List(Of String)()
        End Class

        ''' <summary>Loại cặp file đang chọn: thư mục và file text là Text, .dvb là Cad, còn lại Excel.</summary>
        Public Shared Function KindOf(path As String) As CompareKind
            If path.Length = 0 OrElse IsDir(path) OrElse IsText(path) Then Return CompareKind.Text
            If IsCad(path) Then Return CompareKind.Cad
            If DwgCompare.IsDrawing(path) Then Return CompareKind.Drawing
            Return If(WordFiles.IsCompareWord(path), CompareKind.Word, CompareKind.Excel)
        End Function

        ''' <summary>Dòng nội dung workbook (không áp dụng các mục Bỏ qua, luôn so chặt).</summary>
        Public Shared Function IsWorkbookPart(typeName As String) As Boolean
            Return typeName = XlsxReader.CellsType OrElse typeName = XlsxReader.FormatType OrElse typeName = XlsxReader.ObjectsType OrElse
                typeName = XlsxReader.SheetsType OrElse typeName = XlsxReader.NamesType OrElse typeName = XlsxReader.OtherType OrElse
                typeName.StartsWith("Sheet ", StringComparison.Ordinal) OrElse DocxReader.IsDocPart(typeName)
        End Function

        ''' <summary>Trạng thái một cặp nội dung: giống nhau (chặt, hoặc sau khi bỏ qua các mục đã chọn), khác, hoặc chỉ có một bên.</summary>
        Private Shared Function StatusOf(hasA As Boolean, hasB As Boolean, ta As String, tb As String, ign As DiffOptions) As CmpStatus
            If Not hasB Then Return CmpStatus.OnlyA
            If Not hasA Then Return CmpStatus.OnlyB
            Return If(DiffEngine.AreEquivalent(ta, tb, ign), CmpStatus.Same, CmpStatus.Different)
        End Function

        Public Shared Function IsCad(path As String) As Boolean
            Return String.Equals(IO.Path.GetExtension(path), ".dvb", StringComparison.OrdinalIgnoreCase)
        End Function

        Private Shared Function Ext(path As String) As String
            Return IO.Path.GetExtension(path).ToLowerInvariant()
        End Function

        ''' <summary>Đuôi file text so sánh trực tiếp (không cần mở Excel/CAD) và tên loại hiển thị ở cột Loại.</summary>
        Private Shared ReadOnly TextTypes As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {".txt", "Text"}, {".csv", "CSV"}, {".bas", "Module"}, {".cls", "Class"}, {".frm", "UserForm"},
            {".lsp", "AutoLISP"}, {".scr", "Script"}, {".dcl", "DCL"}, {".dxf", "DXF"}, {".vbs", "VBScript"}, {".hta", "HTA"},
            {".json", "JSON"}, {".xml", "XML"}, {".ini", "INI"}, {".md", "Markdown"}, {".log", "Log"},
            {".sql", "SQL"}, {".bat", "Batch"}, {".ps1", "PowerShell"}, {".prm", "PRM"}, {".lst", "LST"}, {".cui", "CUI"},
            {".py", "Python"}, {".js", "JavaScript"}, {".css", "CSS"}, {".html", "HTML"}, {".htm", "HTML"}, {".yaml", "YAML"}, {".yml", "YAML"}
        }

        ''' <summary>Mẫu lọc cho hộp thoại chọn file, ví dụ "*.txt;*.csv;...".</summary>
        Public Shared Function TextPattern() As String
            Return String.Join(";", TextTypes.Keys.Select(Function(k) "*" & k))
        End Function

        Public Shared Function IsText(path As String) As Boolean
            Return TextTypes.ContainsKey(Ext(path))
        End Function
        Public Shared Function IsVbaFile(path As String) As Boolean
            Dim e As String = Ext(path)
            Return e = ".xlsm" OrElse e = ".xlam" OrElse e = ".xlsx" OrElse e = ".xls" OrElse e = ".dvb" OrElse WordFiles.IsCompareWord(path)
        End Function

        ' Máy chủ VBA phù hợp với file: BricsCAD cho .dvb, Word cho .docm/.dotm/.doc, còn lại Excel
        Public Shared Function HostFor(path As String) As IVbaHost
            If IsCad(path) Then Return New CadHost()
            If WordFiles.IsCompareWord(path) Then Return New WordHost()
            Return New ExcelHost()
        End Function

        Private Shared Function IsExcelFile(path As String) As Boolean
            Return IsVbaFile(path) AndAlso Not IsCad(path) AndAlso Not WordFiles.IsCompareWord(path)
        End Function

        ''' <summary>File Open XML không mã hóa: đọc thẳng gói ZIP, không cần Excel. .xls và file đặt mật khẩu mở phải qua Excel.</summary>
        Private Shared Function ReadsDirectly(path As String) As Boolean
            Return XlsxReader.IsOpenXml(path) AndAlso FileProbe.IsZip(path)
        End Function

        Private Shared Function ReadDocText(file As String, tag As String, progress As Action(Of String),
                                            openPw As Func(Of String, Integer, String), opts As CompareOptions) As List(Of WorkbookPart)
            If DocxReader.IsOpenXml(file) AndAlso FileProbe.IsZip(file) Then Return DocxReader.Read(file, opts)
            Dim tempDir As String = IO.Path.Combine(IO.Path.GetTempPath(), "VbaSync", "cmpw_" & Guid.NewGuid().ToString("N"))
            Try
                Dim host As New WordHost()
                If openPw IsNot Nothing Then host.OpenPasswordProvider = Function(attempt) openPw(file, attempt)
                Dim converted As String = host.ConvertToTemp(file, tempDir, Sub(m) progress(tag & " · " & m))
                Return DocxReader.Read(converted, opts)
            Finally
                ExportService.CleanTemp(tempDir)
            End Try
        End Function

        Private Shared Function ReadWorkbook(file As String, tag As String, progress As Action(Of String),
                                             openPw As Func(Of String, Integer, String), convert As Boolean) As List(Of WorkbookPart)
            If Not convert Then Return XlsxReader.Read(file)
            Dim tempDir As String = IO.Path.Combine(IO.Path.GetTempPath(), "VbaSync", "cmpx_" & Guid.NewGuid().ToString("N"))
            Try
                Dim pwFn As Func(Of Integer, String) = Nothing
                If openPw IsNot Nothing Then pwFn = Function(attempt As Integer) openPw(file, attempt)
                Dim converted As String = ExcelConverter.ConvertToTemp(file, tempDir, Sub(m) progress(tag & " · " & m), pwFn)
                Return XlsxReader.Read(converted)
            Finally
                ExportService.CleanTemp(tempDir)
            End Try
        End Function

        Public Shared Function IsDir(path As String) As Boolean
            Return Not String.IsNullOrEmpty(path) AndAlso Directory.Exists(path)
        End Function

        ''' <summary>Quét thư mục: chỉ lấy file text (bảng TextTypes) ở cấp trên cùng; thư mục con có file thì chỉ đánh dấu để cảnh báo.
        ''' Thư mục bắt đầu bằng dấu chấm (.vbasync_base, .vbasync_backup) bị bỏ qua.</summary>
        Public Shared Function ScanFolder(dir As String) As FolderScan
            Dim res As New FolderScan()
            Try
                For Each f As String In Directory.EnumerateFiles(dir)
                    If (IsText(f) OrElse DwgCompare.IsDrawing(f)) AndAlso Not IO.Path.GetFileName(f).StartsWith(".", StringComparison.Ordinal) Then res.Files.Add(f)
                Next
                res.Files.Sort(StringComparer.OrdinalIgnoreCase)
                For Each d As String In Directory.EnumerateDirectories(dir)
                    If IO.Path.GetFileName(d).StartsWith(".", StringComparison.Ordinal) Then Continue For
                    Try
                        If Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Any() Then
                            res.HasSubFiles = True
                            Exit For
                        End If
                    Catch ex As Exception
                        res.HasSubFiles = True
                        Exit For
                    End Try
                Next
            Catch ex As Exception
                AppData.Log("Could not scan folder " & dir & ": " & ex.Message)
            End Try
            Return res
        End Function

        ''' <summary>Hai đường dẫn so sánh được với nhau: cùng là thư mục, hoặc cùng là file hợp lệ (xem Compatible).</summary>
        Public Shared Function CompatiblePaths(a As String, b As String) As Boolean
            If IsDir(a) OrElse IsDir(b) Then Return IsDir(a) AndAlso IsDir(b)
            Return Compatible(a, b)
        End Function

        Public Shared Function IsSupported(path As String) As Boolean
            Return IsVbaFile(path) OrElse IsText(path) OrElse DwgCompare.IsDrawing(path)
        End Function

        ''' <summary>Hai file so sánh được với nhau: cùng Excel, cùng CAD, hoặc file text cùng đuôi.</summary>
        Public Shared Function Compatible(a As String, b As String) As Boolean
            If IsText(a) OrElse IsText(b) Then Return IsText(a) AndAlso IsText(b) AndAlso Ext(a) = Ext(b)
            Return KindOf(a) = KindOf(b)
        End Function

        Private Shared Function TextTypeName(path As String) As String
            Dim n As String = Nothing
            Return If(TextTypes.TryGetValue(Ext(path), n), n, "Text")
        End Function
        Private Shared Function RunText(fileA As String, fileB As String, opts As CompareOptions) As List(Of CompareItem)
            Dim ta As String = Normalizer.ReadNormalized(fileA)
            Dim tb As String = Normalizer.ReadNormalized(fileB)
            Dim na As String = IO.Path.GetFileName(fileA)
            Dim nb As String = IO.Path.GetFileName(fileB)
            Dim item As New CompareItem With {
                .Name = If(String.Equals(na, nb, StringComparison.OrdinalIgnoreCase), na, na & " ⇄ " & nb),
                .TypeName = TextTypeName(fileA), .TextA = ta, .TextB = tb,
                .LinesA = CountLines(ta), .LinesB = CountLines(tb)
            }
            item.Status = StatusOf(True, True, ta, tb, opts.Diff().ForFile(na))
            Return New List(Of CompareItem) From {item}
        End Function

        ''' <param name="openPasswordProvider">Hỏi mật khẩu mở file Excel (file, số lần thử → mật khẩu hoặc Nothing nếu hủy); Nothing thì file đặt mật khẩu mở báo lỗi.
        ''' Mật khẩu nhập đúng được nhớ trong bộ nhớ suốt lần so sánh để không hỏi lại khi đọc code và nội dung của cùng một file.</param>
        Public Shared Function Run(fileA As String, fileB As String, progress As Action(Of String),
                                   passwordProvider As Func(Of String, Integer, String),
                                   Optional openPasswordProvider As Func(Of String, Integer, String) = Nothing,
                                   Optional opts As CompareOptions = Nothing) As List(Of CompareItem)
            If opts Is Nothing Then opts = CompareOptions.Defaults()
            If IsDir(fileA) AndAlso IsDir(fileB) Then Return RunFolders(fileA, fileB, opts, progress)
            If IsText(fileA) AndAlso IsText(fileB) Then Return RunText(fileA, fileB, opts)
            If DwgCompare.IsDrawing(fileA) AndAlso DwgCompare.IsDrawing(fileB) Then
                Dim na As String = IO.Path.GetFileName(fileA)
                Dim nb As String = IO.Path.GetFileName(fileB)
                Dim one As String = If(String.Equals(na, nb, StringComparison.OrdinalIgnoreCase), na, na & " ⇄ " & nb)
                Return DwgCompare.Run(New List(Of Tuple(Of String, String, String)) From {Tuple.Create(one, fileA, fileB)}, progress, opts?.Dwg)
            End If
            Dim plan As Boolean() = ProgressPlan(fileA, fileB, opts)
            If Not (plan(0) OrElse plan(1) OrElse plan(2)) Then
                Throw New HostException("Không có đối tượng nào áp dụng cho loại file này (file không có VBA), hãy chọn Nội dung, Định dạng và bố cục hoặc Đối tượng trong Tùy chọn so sánh")
            End If
            Dim openCache As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            Dim openPw As Func(Of String, Integer, String) = Nothing
            If openPasswordProvider IsNot Nothing Then
                openPw = Function(f, attempt)
                             Dim c As String = Nothing
                             If attempt = 1 AndAlso openCache.TryGetValue(f, c) Then Return c
                             Dim p As String = openPasswordProvider(f, attempt)
                             If p Is Nothing Then openCache.Remove(f) Else openCache(f) = p
                             Return p
                         End Function
            End If
            ' .xlsx không có VBA: không mở Excel, chỉ so nội dung workbook
            ' Hai file CAD: mở BricsCAD một lần cho cả hai (nạp A, export, gỡ; nạp B, export, gỡ; rồi mới đóng)
            Dim cadBatch As IDisposable = Nothing
            Dim a As Side
            Dim b As Side
            Try
                If plan(0) AndAlso plan(1) AndAlso IsCad(fileA) AndAlso IsCad(fileB) Then cadBatch = CadHost.BeginBatch(Sub(m) If progress IsNot Nothing Then progress(m))
                a = If(plan(0), ReadSide(fileA, "A", progress, passwordProvider, openPw), New Side())
                Hosts.CancelSource.Check()
                b = If(plan(1), ReadSide(fileB, "B", progress, passwordProvider, openPw), New Side())
                Hosts.CancelSource.Check()
            Finally
                If cadBatch IsNot Nothing Then cadBatch.Dispose()
            End Try

            Dim names As New List(Of String)(a.Order)
            For Each n As String In b.Order
                If Not a.Texts.ContainsKey(n) Then names.Add(n)
            Next

            Dim result As New List(Of CompareItem)()
            For Each n As String In names
                Dim ta As String = Nothing
                Dim tb As String = Nothing
                Dim hasA As Boolean = a.Texts.TryGetValue(n, ta)
                Dim hasB As Boolean = b.Texts.TryGetValue(n, tb)
                Dim isLayout As Boolean = String.Equals(If(hasA, a.Types(n), b.Types(n)), FileEntry.LayoutTypeName, StringComparison.Ordinal)
                If isLayout AndAlso Not opts.Layout Then Continue For
                If Not isLayout AndAlso Not opts.Code Then Continue For
                Dim item As New CompareItem With {
                    .Name = n, .TypeName = If(hasA, a.Types(n), b.Types(n)),
                    .TextA = If(ta, ""), .TextB = If(tb, "")
                }
                item.LinesA = If(hasA, CountLines(item.TextA), 0)
                item.LinesB = If(hasB, CountLines(item.TextB), 0)
                item.Status = StatusOf(hasA, hasB, ta, tb, opts.Diff().ForFile(n))
                item.FillLayoutNote()
                result.Add(item)
            Next
            If plan(2) Then
                If progress IsNot Nothing Then progress(If(WordFiles.IsCompareWord(fileA), "Đang đọc nội dung văn bản", "Đang đọc nội dung workbook"))
                ' Một bên là .xls hoặc đặt mật khẩu mở: cả hai đều qua Excel (lưu thành .xlsm tạm) để so cùng một cách
                If WordFiles.IsCompareWord(fileA) Then
                    Dim wa As List(Of WorkbookPart) = ReadDocText(fileA, "A", progress, openPw, opts)
                    Hosts.CancelSource.Check()
                    Dim wb As List(Of WorkbookPart) = ReadDocText(fileB, "B", progress, openPw, opts)
                    Hosts.CancelSource.Check()
                    Dim startAt As Integer = result.Count
                    AddWorkbookItems(result, wa, wb)
                    ' Thứ tự cố định của 5 nhóm, kể cả khi bên A thiếu nhóm mà bên B có
                    Dim order As String() = {DocxReader.MainName, DocxReader.AuxName, DocxReader.ObjectName, DocxReader.CommentName, DocxReader.FormatName}
                    Dim tail As List(Of CompareItem) = result.GetRange(startAt, result.Count - startAt).OrderBy(Function(x) Array.IndexOf(order, x.Name)).ToList()
                    result.RemoveRange(startAt, result.Count - startAt)
                    result.AddRange(tail)
                Else
                    Dim convert As Boolean = Not (ReadsDirectly(fileA) AndAlso ReadsDirectly(fileB))
                    Dim pa As List(Of WorkbookPart) = ReadWorkbook(fileA, "A", progress, openPw, convert)
                    Hosts.CancelSource.Check()
                    Dim pb As List(Of WorkbookPart) = ReadWorkbook(fileB, "B", progress, openPw, convert)
                    Hosts.CancelSource.Check()
                    Dim fa As List(Of WorkbookPart) = pa.Where(Function(x) opts.IncludesWorkbookType(x.TypeName)).ToList()
                    Dim fb As List(Of WorkbookPart) = pb.Where(Function(x) opts.IncludesWorkbookType(x.TypeName)).ToList()
                    Dim rowNotes As Dictionary(Of String, String) = If(opts.RowAlign, AlignRows(fa, fb, opts.RowKey), Nothing)
                    Dim firstNew As Integer = result.Count
                    AddWorkbookItems(result, fa, fb)
                    If rowNotes IsNot Nothing Then
                        For i As Integer = firstNew To result.Count - 1
                            Dim nt As String = Nothing
                            If rowNotes.TryGetValue(result(i).Name, nt) Then result(i).Note = nt
                        Next
                    End If
                End If
            End If
            Return result
        End Function

        Private Shared Function HasVba(path As String) As Boolean
            Return Ext(path) <> ".xlsx" AndAlso Not WordFiles.IsNoMacro(path)
        End Function

        ''' <summary>Các bước tiến trình của Run: {đọc code A, đọc code B, đọc nội dung workbook}. Nothing nếu là so sánh thư mục hoặc file text (không có tiến trình).</summary>
        Public Shared Function ProgressPlan(fileA As String, fileB As String, Optional opts As CompareOptions = Nothing) As Boolean()
            If IsDir(fileA) AndAlso IsDir(fileB) Then Return Nothing
            If IsText(fileA) AndAlso IsText(fileB) Then Return Nothing
            If DwgCompare.IsDrawing(fileA) OrElse DwgCompare.IsDrawing(fileB) Then Return Nothing
            If opts Is Nothing Then opts = CompareOptions.Defaults()
            Dim needVba As Boolean = opts.Code OrElse opts.Layout
            Return New Boolean() {HasVba(fileA) AndAlso needVba, HasVba(fileB) AndAlso needVba, IsExcelFile(fileA) AndAlso IsExcelFile(fileB) AndAlso opts.Workbook OrElse WordFiles.IsCompareWord(fileA) AndAlso WordFiles.IsCompareWord(fileB) AndAlso opts.AnyDoc}
        End Function

        Private NotInheritable Class RowCells
            Public Key As String = ""
            Public ReadOnly Cols As New List(Of String)()
            Public ReadOnly Rests As New List(Of String)()
        End Class

        Private NotInheritable Class AlignEntry
            Public AIdx As Integer = -1
            Public BIdx As Integer = -1
        End Class

        ' Tách text "Ô trong sheet" (mỗi dòng "A30 = giá trị   công thức") thành các hàng; Key là phần sau " = " của ô ở cột khóa
        Private Shared Function SplitRows(text As String, keyCol As String) As List(Of RowCells)
            Dim rows As New List(Of RowCells)()
            Dim cur As RowCells = Nothing
            Dim curRow As Integer = -1
            For Each line As String In text.Split({vbCrLf}, StringSplitOptions.RemoveEmptyEntries)
                Dim sp As Integer = line.IndexOf(" = ", StringComparison.Ordinal)
                Dim d As Integer = 0
                While d < line.Length AndAlso Char.IsLetter(line(d)) : d += 1 : End While
                Dim e As Integer = d
                While e < line.Length AndAlso Char.IsDigit(line(e)) : e += 1 : End While
                Dim rowNo As Integer = 0
                If sp < 0 OrElse d = 0 OrElse e = d OrElse e <> sp OrElse Not Integer.TryParse(line.Substring(d, e - d), rowNo) Then
                    ' Dòng không đúng dạng địa chỉ ô: giữ nguyên, gắn vào hàng đang xét
                    If cur Is Nothing Then cur = New RowCells() : rows.Add(cur)
                    cur.Cols.Add("") : cur.Rests.Add(line)
                    Continue For
                End If
                If cur Is Nothing OrElse rowNo <> curRow Then
                    cur = New RowCells() : rows.Add(cur) : curRow = rowNo
                End If
                Dim col As String = line.Substring(0, d)
                Dim rest As String = line.Substring(sp + 3)
                cur.Cols.Add(col) : cur.Rests.Add(rest)
                If String.Equals(col, keyCol, StringComparison.OrdinalIgnoreCase) Then cur.Key = rest
            Next
            Return rows
        End Function

        ''' <summary>Tùy chọn Bỏ qua "Vị trí hàng": với mỗi sheet có ở cả hai bên, ghép hàng A với hàng B có cùng giá trị ở cột khóa rồi đánh lại số hàng chung (hàng căn), nên hàng chèn, xóa hoặc đổi chỗ không làm lệch các hàng còn lại. Sửa Text của hai phần; trả về ghi chú theo tên phần (sheet).</summary>
        Private Shared Function AlignRows(pa As List(Of WorkbookPart), pb As List(Of WorkbookPart), keyCol As String) As Dictionary(Of String, String)
            Dim notes As New Dictionary(Of String, String)(StringComparer.Ordinal)
            Dim byName As New Dictionary(Of String, WorkbookPart)(StringComparer.Ordinal)
            For Each p As WorkbookPart In pb
                If p.TypeName = XlsxReader.CellsType Then byName(p.Name) = p
            Next
            For Each a As WorkbookPart In pa
                Dim b As WorkbookPart = Nothing
                If a.TypeName <> XlsxReader.CellsType OrElse Not byName.TryGetValue(a.Name, b) Then Continue For
                Dim ra As List(Of RowCells) = SplitRows(a.Text, keyCol)
                Dim rb As List(Of RowCells) = SplitRows(b.Text, keyCol)
                Dim queues As New Dictionary(Of String, Queue(Of Integer))(StringComparer.Ordinal)
                Dim dup As Boolean = False
                Dim list As New LinkedList(Of AlignEntry)()
                Dim nodeA(ra.Count - 1) As LinkedListNode(Of AlignEntry)
                For i As Integer = 0 To ra.Count - 1
                    Dim q As Queue(Of Integer) = Nothing
                    If Not queues.TryGetValue(ra(i).Key, q) Then q = New Queue(Of Integer)() : queues(ra(i).Key) = q
                    If q.Count > 0 AndAlso ra(i).Key.Length > 0 Then dup = True
                    q.Enqueue(i)
                    nodeA(i) = list.AddLast(New AlignEntry With {.AIdx = i})
                Next
                Dim last As LinkedListNode(Of AlignEntry) = Nothing
                Dim seenB As New HashSet(Of String)(StringComparer.Ordinal)
                For j As Integer = 0 To rb.Count - 1
                    Dim key As String = rb(j).Key
                    If key.Length > 0 AndAlso Not seenB.Add(key) Then dup = True
                    Dim q As Queue(Of Integer) = Nothing
                    If queues.TryGetValue(key, q) AndAlso q.Count > 0 Then
                        Dim ai As Integer = q.Dequeue()
                        nodeA(ai).Value.BIdx = j
                        last = nodeA(ai)
                    Else
                        Dim en As New AlignEntry With {.BIdx = j}
                        last = If(last Is Nothing, list.AddFirst(en), list.AddAfter(last, en))
                    End If
                Next
                Dim sa As New System.Text.StringBuilder(), sb As New System.Text.StringBuilder()
                Dim n As Integer = 0
                For Each en As AlignEntry In list
                    n += 1
                    If en.AIdx >= 0 Then AppendRow(sa, ra(en.AIdx), n)
                    If en.BIdx >= 0 Then AppendRow(sb, rb(en.BIdx), n)
                Next
                a.Text = sa.ToString()
                b.Text = sb.ToString()
                Dim msg As String = Loc.T("Hàng đã ghép theo cột khóa") & " " & keyCol & "; " & Loc.T("số hàng trong kết quả là số hàng sau khi căn, không phải số hàng gốc")
                If dup Then msg &= ". " & Loc.T("Cột khóa có giá trị trùng nhau, kết quả có thể ghép nhầm hàng")
                notes(a.Name) = msg
            Next
            Return notes
        End Function

        Private Shared Sub AppendRow(sb As System.Text.StringBuilder, r As RowCells, rowNo As Integer)
            For k As Integer = 0 To r.Cols.Count - 1
                If r.Cols(k).Length = 0 Then
                    sb.Append(r.Rests(k)).Append(vbCrLf)
                Else
                    sb.Append(r.Cols(k)).Append(rowNo).Append(" = ").Append(r.Rests(k)).Append(vbCrLf)
                End If
            Next
        End Sub

        ''' <summary>Thêm các dòng nội dung workbook (danh sách sheet, tên vùng, ô từng sheet, phần chưa đọc cụ thể), ghép theo tên.</summary>
        Private Shared Sub AddWorkbookItems(result As List(Of CompareItem), pa As List(Of WorkbookPart), pb As List(Of WorkbookPart))
            Dim da As Dictionary(Of String, WorkbookPart) = pa.ToDictionary(Function(x) x.Name, StringComparer.Ordinal)
            Dim db As Dictionary(Of String, WorkbookPart) = pb.ToDictionary(Function(x) x.Name, StringComparer.Ordinal)
            Dim names As New List(Of String)(pa.Select(Function(x) x.Name))
            ' Phần chỉ có ở B (sheet mới) chèn trước dòng [Khác] cuối danh sách
            Dim insertAt As Integer = names.IndexOf(XlsxReader.OtherName)
            For Each p As WorkbookPart In pb
                If da.ContainsKey(p.Name) Then Continue For
                If insertAt >= 0 Then
                    names.Insert(insertAt, p.Name)
                    insertAt += 1
                Else
                    names.Add(p.Name)
                End If
            Next
            For Each n As String In names
                Dim a As WorkbookPart = Nothing, b As WorkbookPart = Nothing
                Dim hasA As Boolean = da.TryGetValue(n, a)
                Dim hasB As Boolean = db.TryGetValue(n, b)
                Dim item As New CompareItem With {
                    .Name = n, .TypeName = If(hasA, a.TypeName, b.TypeName),
                    .TextA = If(hasA, a.Text, ""), .TextB = If(hasB, b.Text, ""),
                    .LinesA = If(hasA, a.Count, 0), .LinesB = If(hasB, b.Count, 0),
                    .DisplayA = If(hasA, a.Display, Nothing), .DisplayB = If(hasB, b.Display, Nothing)
                }
                item.Status = If(Not hasB, CmpStatus.OnlyA, If(Not hasA, CmpStatus.OnlyB,
                                 If(String.Equals(item.TextA, item.TextB, StringComparison.Ordinal), CmpStatus.Same, CmpStatus.Different)))
                If item.Status = CmpStatus.Different AndAlso item.TypeName = XlsxReader.OtherType Then item.Note = XlsxReader.OtherNote(item.TextA, item.TextB)
                result.Add(item)
            Next
        End Sub

        ''' <summary>So sánh hai thư mục code theo tên file (cấp trên cùng, file text), không mở Excel/CAD.</summary>
        Private Shared Function RunFolders(dirA As String, dirB As String, opts As CompareOptions, progress As Action(Of String)) As List(Of CompareItem)
            Dim fa As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            Dim fb As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            Dim names As New List(Of String)()
            For Each f As String In ScanFolder(dirA).Files
                fa(IO.Path.GetFileName(f)) = f
                names.Add(IO.Path.GetFileName(f))
            Next
            For Each f As String In ScanFolder(dirB).Files
                Dim n As String = IO.Path.GetFileName(f)
                fb(n) = f
                If Not fa.ContainsKey(n) Then names.Add(n)
            Next
            names.Sort(StringComparer.OrdinalIgnoreCase)
            Dim result As New List(Of CompareItem)()
            ' Bản vẽ: đọc gộp một lần (CAD chỉ mở một lần), rồi đặt lại đúng thứ tự tên
            Dim drawings As New Dictionary(Of String, CompareItem)(StringComparer.OrdinalIgnoreCase)
            Dim jobs As New List(Of Tuple(Of String, String, String))()
            For Each n As String In names.Where(Function(x) DwgCompare.IsDrawing(x))
                Dim pa As String = Nothing
                Dim pb As String = Nothing
                fa.TryGetValue(n, pa)
                fb.TryGetValue(n, pb)
                jobs.Add(Tuple.Create(n, pa, pb))
            Next
            For Each it As CompareItem In DwgCompare.Run(jobs, progress, opts?.Dwg)
                drawings(it.Name) = it
            Next
            For Each n As String In names
                Dim pa As String = Nothing
                Dim pb As String = Nothing
                Dim hasA As Boolean = fa.TryGetValue(n, pa)
                Dim hasB As Boolean = fb.TryGetValue(n, pb)
                Dim drawing As CompareItem = Nothing
                If drawings.TryGetValue(n, drawing) Then
                    result.Add(drawing)
                    Continue For
                End If
                Dim ta As String = If(hasA, Normalizer.ReadNormalized(pa), "")
                Dim tb As String = If(hasB, Normalizer.ReadNormalized(pb), "")
                Dim item As New CompareItem With {
                    .Name = n, .TypeName = TextTypeName(If(hasA, pa, pb)), .TextA = ta, .TextB = tb,
                    .LinesA = If(hasA, CountLines(ta), 0), .LinesB = If(hasB, CountLines(tb), 0)
                }
                item.Status = StatusOf(hasA, hasB, ta, tb, opts.Diff().ForFile(n))
                result.Add(item)
                ' File .frm có .frx cạnh nó (ở một hoặc cả hai bên): thêm dòng giao diện
                If String.Equals(IO.Path.GetExtension(n), ".frm", StringComparison.OrdinalIgnoreCase) Then
                    Dim lt As LayoutPair = ReadLayoutPair(If(hasA, pa, Nothing), If(hasB, pb, Nothing))
                    If lt IsNot Nothing Then result.Add(lt.ToItem(n))
                End If
            Next
            Return result
        End Function

        Private NotInheritable Class LayoutPair
            Public TextA As String = ""
            Public TextB As String = ""
            Public HasA As Boolean
            Public HasB As Boolean
            Public CountA As Integer
            Public CountB As Integer

            Public Function ToItem(frmName As String) As CompareItem
                Dim item As New CompareItem With {
                    .Name = FileEntry.LayoutName(frmName), .TypeName = FileEntry.LayoutTypeName,
                    .TextA = TextA, .TextB = TextB, .LinesA = CountA, .LinesB = CountB
                }
                item.Status = If(Not HasB, CmpStatus.OnlyA, If(Not HasA, CmpStatus.OnlyB,
                                 If(String.Equals(TextA, TextB, StringComparison.Ordinal), CmpStatus.Same, CmpStatus.Different)))
                item.FillLayoutNote()
                Return item
            End Function
        End Class

        Private Shared Function ReadLayoutPair(frmA As String, frmB As String) As LayoutPair
            Dim r As New LayoutPair()
            If frmA IsNot Nothing Then
                Dim l As FrxLayoutResult = FrxLayout.TryReadFile(IO.Path.ChangeExtension(frmA, ".frx"), IO.Path.GetFileNameWithoutExtension(frmA))
                If l IsNot Nothing Then
                    r.HasA = True
                    r.TextA = l.Text
                    r.CountA = l.ControlCount
                End If
            End If
            If frmB IsNot Nothing Then
                Dim l As FrxLayoutResult = FrxLayout.TryReadFile(IO.Path.ChangeExtension(frmB, ".frx"), IO.Path.GetFileNameWithoutExtension(frmB))
                If l IsNot Nothing Then
                    r.HasB = True
                    r.TextB = l.Text
                    r.CountB = l.ControlCount
                End If
            End If
            Return If(r.HasA OrElse r.HasB, r, Nothing)
        End Function

        Private Shared Function CountLines(text As String) As Integer
            If text.Length = 0 Then Return 0
            ' Cùng cách đếm với Normalizer.CountLines: văn bản đã chuẩn hóa kết thúc bằng CRLF không được tính thêm một dòng
            Dim n As Integer = 0
            For Each ch As Char In text
                If ch = vbLf Then n += 1
            Next
            If text(text.Length - 1) <> vbLf Then n += 1
            Return n
        End Function

        Private Shared Function ReadSide(file As String, tag As String, progress As Action(Of String),
                                         passwordProvider As Func(Of String, Integer, String),
                                         Optional openPw As Func(Of String, Integer, String) = Nothing) As Side
            Dim host As IVbaHost = HostFor(file)
            If TypeOf host Is ExcelHost AndAlso openPw IsNot Nothing Then DirectCast(host, ExcelHost).OpenPasswordProvider = Function(attempt) openPw(file, attempt)
            If TypeOf host Is WordHost AndAlso openPw IsNot Nothing Then DirectCast(host, WordHost).OpenPasswordProvider = Function(attempt) openPw(file, attempt)
            Dim tempDir As String = IO.Path.Combine(IO.Path.GetTempPath(), "VbaSync", "cmp2_" & Guid.NewGuid().ToString("N"))
            Dim s As New Side()
            Try
                Dim comps As List(Of ExportedComponent) = host.Export(
                    file, tempDir, Sub(m) progress(tag & " · " & m),
                    Function(attempt) passwordProvider(file, attempt))
                For Each c As ExportedComponent In comps
                    s.Texts(c.MainFile) = Normalizer.ReadNormalized(IO.Path.Combine(tempDir, c.MainFile))
                    s.Types(c.MainFile) = c.TypeName
                    s.Order.Add(c.MainFile)
                    ' UserForm: thêm dòng giao diện đọc từ .frx (không cần mở Excel/CAD thêm)
                    For Each x As String In c.ExtraFiles
                        If Not String.Equals(IO.Path.GetExtension(x), ".frx", StringComparison.OrdinalIgnoreCase) Then Continue For
                        Dim lay As FrxLayoutResult = FrxLayout.TryReadFile(IO.Path.Combine(tempDir, x), IO.Path.GetFileNameWithoutExtension(x))
                        If lay Is Nothing Then Continue For
                        Dim ln As String = FileEntry.LayoutName(c.MainFile)
                        s.Texts(ln) = lay.Text
                        s.Types(ln) = FileEntry.LayoutTypeName
                        s.Order.Add(ln)
                    Next
                Next
            Finally
                ExportService.CleanTemp(tempDir)
            End Try
            Return s
        End Function
    End Class

End Namespace
