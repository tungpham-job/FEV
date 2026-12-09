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

        Public Shared Function Run(fileA As String, fileB As String, progress As Action(Of String),
                                   passwordProvider As Func(Of String, Integer, String)) As List(Of CompareItem)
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
