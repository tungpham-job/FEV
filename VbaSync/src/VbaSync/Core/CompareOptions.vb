Namespace Core

    ''' <summary>Loại cặp file ở tab Compare, quyết định hộp thoại Tùy chọn so sánh hiện những mục nào.</summary>
    Public Enum CompareKind
        Excel
        Cad
        Text
        Word
    End Enum

    ''' <summary>Tùy chọn so sánh của tab Compare: đối tượng so sánh (Code, Giao diện, Workbook) và các mục Bỏ qua. Lưu trong settings.json.</summary>
    Public NotInheritable Class CompareOptions
        Public Property Code As Boolean = True
        Public Property Layout As Boolean
        Public Property Values As Boolean
        Public Property Format As Boolean
        Public Property Objects As Boolean
        ''' <summary>Word: so nội dung văn bản (đoạn, bảng, đầu/chân trang, chú thích, hộp văn bản, bình luận).</summary>
        Public Property DocText As Boolean
        Public Property IgnoreSpace As Boolean
        Public Property IgnoreCase As Boolean
        Public Property IgnoreBlank As Boolean
        Public Property IgnoreComment As Boolean

        Public Shared Function FromSettings() As CompareOptions
            Dim s As AppSettings = AppSettings.Current
            Return New CompareOptions With {
                .Code = s.CmpCode, .Layout = s.CmpLayout, .Values = s.CmpValues, .Format = s.CmpFormat, .Objects = s.CmpObjects, .DocText = s.CmpDocText,
                .IgnoreSpace = s.CmpIgnoreSpace, .IgnoreCase = s.CmpIgnoreCase, .IgnoreBlank = s.CmpIgnoreBlank, .IgnoreComment = s.CmpIgnoreComment
            }
        End Function

        Public Sub SaveToSettings()
            Dim s As AppSettings = AppSettings.Current
            s.CmpCode = Code : s.CmpLayout = Layout : s.CmpValues = Values : s.CmpFormat = Format : s.CmpObjects = Objects : s.CmpDocText = DocText
            s.CmpIgnoreSpace = IgnoreSpace : s.CmpIgnoreCase = IgnoreCase : s.CmpIgnoreBlank = IgnoreBlank : s.CmpIgnoreComment = IgnoreComment
            s.Save()
        End Sub

        Public Shared Function Defaults() As CompareOptions
            Return New CompareOptions()
        End Function

        Public ReadOnly Property Workbook As Boolean
            Get
                Return Values OrElse Format OrElse Objects
            End Get
        End Property

        Public ReadOnly Property AnyIgnore As Boolean
            Get
                Return IgnoreSpace OrElse IgnoreCase OrElse IgnoreBlank OrElse IgnoreComment
            End Get
        End Property

        ''' <summary>Các mục Bỏ qua dưới dạng DiffOptions (chưa đặt kiểu chú thích; dùng ForFile theo tên từng file).</summary>
        Public Function Diff() As DiffOptions
            Return New DiffOptions With {.IgnoreSpace = IgnoreSpace, .IgnoreCase = IgnoreCase, .IgnoreBlank = IgnoreBlank, .IgnoreComment = IgnoreComment}
        End Function

        ''' <summary>Có ít nhất một đối tượng áp dụng được cho loại file này (bắt buộc để bấm OK / So sánh).</summary>
        Public Function HasTarget(kind As CompareKind) As Boolean
            Select Case kind
                Case CompareKind.Excel : Return Code OrElse Layout OrElse Workbook
                Case CompareKind.Cad : Return Code OrElse Layout
                Case CompareKind.Word : Return Code OrElse Layout OrElse DocText
                Case Else : Return True
            End Select
        End Function

        ''' <summary>Phần nội dung workbook (theo loại dòng của XlsxReader) có được chọn không. Phần chưa đọc cụ thể đi theo mọi lựa chọn Workbook.</summary>
        Public Function IncludesWorkbookType(typeName As String) As Boolean
            If typeName = XlsxReader.FormatType Then Return Format
            If typeName = XlsxReader.ObjectsType Then Return Objects
            If typeName = XlsxReader.OtherType Then Return Workbook
            Return Values
        End Function

        ''' <summary>Dòng tóm tắt dưới hai thẻ.</summary>
        Public Function Summary(kind As CompareKind) As String
            Dim parts As New List(Of String)()
            Dim targets As New List(Of String)()
            If kind <> CompareKind.Text Then
                If Code Then targets.Add(Loc.T("Code"))
                If Layout Then targets.Add(Loc.T("Giao diện"))
                If kind = CompareKind.Word AndAlso DocText Then targets.Add(Loc.T("Nội dung văn bản"))
                If kind = CompareKind.Excel AndAlso Workbook Then
                    Dim sub1 As New List(Of String)()
                    If Values Then sub1.Add(Loc.T("giá trị"))
                    If Format Then sub1.Add(Loc.T("định dạng"))
                    If Objects Then sub1.Add(Loc.T("đối tượng"))
                    targets.Add(Loc.T("Workbook") & If(sub1.Count < 3, " (" & String.Join(", ", sub1) & ")", ""))
                End If
                parts.Add(Loc.T("Đối tượng") & ": " & If(targets.Count > 0, String.Join(" · ", targets), Loc.T("(chưa chọn)")))
            End If
            Dim ig As New List(Of String)()
            If IgnoreSpace Then ig.Add(Loc.T("Khoảng trắng đầu/cuối"))
            If IgnoreCase Then ig.Add(Loc.T("Hoa thường"))
            If IgnoreBlank Then ig.Add(Loc.T("Dòng trống"))
            If IgnoreComment Then ig.Add(Loc.T("Dòng chú thích, comment"))
            parts.Add(Loc.T("Bỏ qua") & ": " & If(ig.Count > 0, String.Join(", ", ig), Loc.T("(không)")))
            Return String.Join("   |   ", parts)
        End Function
    End Class

End Namespace
