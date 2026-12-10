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
            {".sql", "SQL"}, {".bat", "Batch"}, {".ps1", "PowerShell"}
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
            Return e = ".xlsm" OrElse e = ".xlam" OrElse e = ".dvb"
        End Function

        Public Shared Function IsSupported(path As String) As Boolean
            Return IsVbaFile(path) OrElse IsText(path)
        End Function

        ''' <summary>Hai file so sánh được với nhau: cùng Excel, cùng CAD, hoặc file text cùng đuôi.</summary>
        Public Shared Function Compatible(a As String, b As String) As Boolean
            If IsText(a) OrElse IsText(b) Then Return IsText(a) AndAlso IsText(b) AndAlso Ext(a) = Ext(b)
            Return IsCad(a) = IsCad(b)
        End Function

        Private Shared Function TextTypeName(path As String) As String
            Dim n As String = Nothing
            Return If(TextTypes.TryGetValue(Ext(path), n), n, "Text")
        End Function
        Private Shared Function RunText(fileA As String, fileB As String) As List(Of CompareItem)
            Dim ta As String = Normalizer.ReadNormalized(fileA)
            Dim tb As String = Normalizer.ReadNormalized(fileB)
            Dim na As String = IO.Path.GetFileName(fileA)
            Dim nb As String = IO.Path.GetFileName(fileB)
            Dim item As New CompareItem With {
                .Name = If(String.Equals(na, nb, StringComparison.OrdinalIgnoreCase), na, na & " ⇄ " & nb),
                .TypeName = TextTypeName(fileA), .TextA = ta, .TextB = tb,
                .LinesA = CountLines(ta), .LinesB = CountLines(tb)
            }
            item.Status = If(String.Equals(ta, tb, StringComparison.Ordinal), CmpStatus.Same, CmpStatus.Different)
            Return New List(Of CompareItem) From {item}
        End Function

        Public Shared Function Run(fileA As String, fileB As String, progress As Action(Of String),
                                   passwordProvider As Func(Of String, Integer, String)) As List(Of CompareItem)
            If IsText(fileA) AndAlso IsText(fileB) Then Return RunText(fileA, fileB)
            Dim a As Side = ReadSide(fileA, "A", progress, passwordProvider)
            Dim b As Side = ReadSide(fileB, "B", progress, passwordProvider)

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
                Dim item As New CompareItem With {
                    .Name = n, .TypeName = If(hasA, a.Types(n), b.Types(n)),
                    .TextA = If(ta, ""), .TextB = If(tb, "")
                }
                item.LinesA = If(hasA, CountLines(item.TextA), 0)
                item.LinesB = If(hasB, CountLines(item.TextB), 0)
                item.Status = If(Not hasB, CmpStatus.OnlyA, If(Not hasA, CmpStatus.OnlyB,
                                 If(String.Equals(ta, tb, StringComparison.Ordinal), CmpStatus.Same, CmpStatus.Different)))
                result.Add(item)
            Next
            Return result
        End Function

        Private Shared Function CountLines(text As String) As Integer
            If text.Length = 0 Then Return 0
            Dim n As Integer = 1
            For Each ch As Char In text
                If ch = vbLf Then n += 1
            Next
            Return n
        End Function

        Private Shared Function ReadSide(file As String, tag As String, progress As Action(Of String),
                                         passwordProvider As Func(Of String, Integer, String)) As Side
            Dim host As IVbaHost = If(IsCad(file), DirectCast(New CadHost(), IVbaHost), New ExcelHost())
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
                Next
            Finally
                ExportService.CleanTemp(tempDir)
            End Try
            Return s
        End Function
    End Class

End Namespace
