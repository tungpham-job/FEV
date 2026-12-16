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
        ''' <summary>Word: Nội dung chính (đoạn văn, bảng), Header/footer/thiết lập trang/chú thích cuối, Bình luận (ba mục con của "Nội dung văn bản").</summary>
        Public Property DocMain As Boolean
        Public Property DocAux As Boolean
        Public Property DocComment As Boolean
        ''' <summary>Word: Định dạng chữ.</summary>
        Public Property DocFormat As Boolean
        ''' <summary>Word: Hình nổi, ảnh, hộp văn bản và control.</summary>
        Public Property DocObjects As Boolean
        Public Property IgnoreSpace As Boolean
        Public Property IgnoreCase As Boolean
        Public Property IgnoreBlank As Boolean
        Public Property IgnoreComment As Boolean

        Public Shared Function FromSettings() As CompareOptions
            Dim s As AppSettings = AppSettings.Current
            Return New CompareOptions With {
                .Code = s.CmpCode, .Layout = s.CmpLayout, .Values = s.CmpValues, .Format = s.CmpFormat, .Objects = s.CmpObjects, .DocMain = s.CmpDocMain, .DocAux = s.CmpDocAux, .DocComment = s.CmpDocComment, .DocFormat = s.CmpDocFormat, .DocObjects = s.CmpDocObjects,
                .IgnoreSpace = s.CmpIgnoreSpace, .IgnoreCase = s.CmpIgnoreCase, .IgnoreBlank = s.CmpIgnoreBlank, .IgnoreComment = s.CmpIgnoreComment
            }
        End Function

        Public Sub SaveToSettings()
            Dim s As AppSettings = AppSettings.Current
            s.CmpCode = Code : s.CmpLayout = Layout : s.CmpValues = Values : s.CmpFormat = Format : s.CmpObjects = Objects : s.CmpDocMain = DocMain : s.CmpDocAux = DocAux : s.CmpDocComment = DocComment : s.CmpDocFormat = DocFormat : s.CmpDocObjects = DocObjects
            s.CmpIgnoreSpace = IgnoreSpace : s.CmpIgnoreCase = IgnoreCase : s.CmpIgnoreBlank = IgnoreBlank : s.CmpIgnoreComment = IgnoreComment
            s.Save()
        End Sub

        Public Shared Function Defaults() As CompareOptions
            Return New CompareOptions()
        End Function

        ''' <summary>Một trong ba mục con của Nội dung văn bản (Word).</summary>
        Public ReadOnly Property DocText As Boolean
            Get
                Return DocMain OrElse DocAux OrElse DocComment
            End Get
        End Property

        ''' <summary>Có nhóm nào của Word cần đọc nội dung tài liệu (văn bản, định dạng chữ, đối tượng).</summary>
        Public ReadOnly Property AnyDoc As Boolean
            Get
                Return DocText OrElse DocFormat OrElse DocObjects
            End Get
        End Property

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
                Case CompareKind.Word : Return Code OrElse Layout OrElse AnyDoc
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
        ''' <summary>True khi mọi tuỳ chọn (đối tượng và mục Bỏ qua) giống tuỳ chọn kia.</summary>
        Public Function SameAs(o As CompareOptions) As Boolean
            If o Is Nothing Then Return False
            Return Code = o.Code AndAlso Layout = o.Layout AndAlso Values = o.Values AndAlso Format = o.Format AndAlso Objects = o.Objects AndAlso
                   DocMain = o.DocMain AndAlso DocAux = o.DocAux AndAlso DocComment = o.DocComment AndAlso DocFormat = o.DocFormat AndAlso DocObjects = o.DocObjects AndAlso
                   IgnoreSpace = o.IgnoreSpace AndAlso IgnoreCase = o.IgnoreCase AndAlso IgnoreBlank = o.IgnoreBlank AndAlso IgnoreComment = o.IgnoreComment
        End Function

        Public Function Summary(kind As CompareKind) As String
            Dim parts As New List(Of String)()
            Dim targets As New List(Of String)()
            If kind <> CompareKind.Text Then
                If Code Then targets.Add(Loc.T("Code"))
                If Layout Then targets.Add(Loc.T("Giao diện"))
                If kind = CompareKind.Word AndAlso AnyDoc Then
                    Dim sub2 As New List(Of String)()
                    If DocMain Then sub2.Add(Loc.T("nội dung chính"))
                    If DocAux Then sub2.Add(Loc.T("header, footer"))
                    If DocComment Then sub2.Add(Loc.T("bình luận"))
                    If DocText Then targets.Add(Loc.T("Nội dung văn bản") & If(sub2.Count < 3, " (" & String.Join(", ", sub2) & ")", ""))
                    If DocFormat Then targets.Add(Loc.T("Định dạng chữ"))
                    If DocObjects Then targets.Add(Loc.T("Hình nổi, ảnh và control"))
                End If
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
