Imports System.Drawing
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>Hộp thoại "Tùy chọn so sánh" của tab Compare: đối tượng so sánh (theo loại file) và các mục Bỏ qua.</summary>
    Public NotInheritable Class CompareOptionsDialog
        Inherits Form

        Private Const W As Integer = 620
        Private ReadOnly _kind As CompareKind
        Private ReadOnly _code As CheckBox
        Private ReadOnly _layout As CheckBox
        Private ReadOnly _workbook As CheckBox
        Private ReadOnly _values As CheckBox
        Private ReadOnly _format As CheckBox
        Private ReadOnly _objects As CheckBox
        Private ReadOnly _doc As CheckBox
        Private ReadOnly _docMain As CheckBox
        Private ReadOnly _docAux As CheckBox
        Private ReadOnly _docCmt As CheckBox
        Private ReadOnly _docFmt As CheckBox
        Private ReadOnly _docObj As CheckBox
        Private ReadOnly _space As CheckBox
        Private ReadOnly _case As CheckBox
        Private ReadOnly _blank As CheckBox
        Private ReadOnly _comment As CheckBox
        Private ReadOnly _ok As RoundButton
        Private _y As Integer = 20
        Private _frame As RoundPanel
        Private _frameTop As Integer
        Private _loading As Boolean

        ''' <summary>Tùy chọn sau khi bấm OK.</summary>
        Public ReadOnly Property Result As CompareOptions

        ''' <summary>Hiện hộp thoại; trả về tùy chọn mới, hoặc Nothing nếu hủy.</summary>
        Public Shared Function Ask(owner As IWin32Window, kind As CompareKind, current As CompareOptions) As CompareOptions
            Using dlg As New CompareOptionsDialog(kind, current)
                If dlg.ShowDialog(owner) = DialogResult.OK Then Return dlg.Result
                Return Nothing
            End Using
        End Function

        Private Sub New(kind As CompareKind, current As CompareOptions)
            _kind = kind
            Text = Loc.T("Tùy chọn so sánh")
            Icon = AppIcon.Load()
            AutoScaleMode = AutoScaleMode.None
            Font = New Font(Loc.FontName, 9.75F)
            BackColor = Palette.Surface
            ForeColor = Palette.Ink
            FormBorderStyle = FormBorderStyle.FixedDialog
            MaximizeBox = False
            MinimizeBox = False
            ShowInTaskbar = False
            StartPosition = FormStartPosition.CenterParent
            Palette.Skin(Me)
            KeyPreview = True

            Dim kindName As String = If(kind = CompareKind.Excel, "Excel", If(kind = CompareKind.Cad, "CAD", If(kind = CompareKind.Word, "Word", Loc.T("Text, thư mục"))))
            AddTitle(Loc.T("Loại file so sánh") & ": " & kindName, 11.5F)
            _y += 2

            If kind <> CompareKind.Text Then
                BeginFrame("Đối tượng so sánh", Nothing)
                _code = AddCheck("Code VBA", If(kind = CompareKind.Cad, "Module, Class, UserForm, ThisDrawing", If(kind = CompareKind.Word, "Module, Class, UserForm, ThisDocument", "Module, Class, UserForm, ThisWorkbook, Sheet")), 0)
                _layout = AddCheck("Giao diện UserForm", "Control, vị trí, Caption, Font... đọc từ file .frx", 0)
                If kind = CompareKind.Word Then
                    _doc = AddCheck("Nội dung văn bản", "Chọn phần cần so bên dưới (bỏ bớt để so nhanh hơn với file lớn)", 0)
                    _docMain = AddCheck("Nội dung chính (văn bản, bảng)", "Đoạn văn, bảng, nội dung từng đoạn", 22)
                    _docAux = AddCheck("Header, footer, thiết lập trang", "Header, footer, thiết lập trang, chú thích cuối", 22)
                    _docCmt = AddCheck("Bình luận", Nothing, 22)
                    _docFmt = AddCheck("Định dạng chữ", "Chữ đậm, nghiêng, màu, cỡ, font... (định dạng trực tiếp từng đoạn)", 0)
                    _docObj = AddCheck("Hình nổi, ảnh và control", "Hộp văn bản, ảnh, hình nổi, SmartArt, biểu đồ, control", 0)
                End If
                If kind = CompareKind.Excel Then
                    _workbook = AddCheck("Nội dung workbook", "Chọn phần cần so bên dưới (bỏ bớt để so nhanh hơn với file lớn)", 0)
                    _values = AddCheck("Giá trị và công thức", "Giá trị ô, công thức, tên vùng, danh sách sheet", 22)
                    _format = AddCheck("Định dạng và bố cục", "Font, nền, viền, số, căn lề, ô gộp, độ rộng cột, chiều cao hàng, in ấn", 22)
                    _objects = AddCheck("Đối tượng và quy tắc", "Hình, biểu đồ, ghi chú, nút macro, validation, định dạng có điều kiện, bảng, pivot", 22)
                End If
                EndFrame()
            End If

            BeginFrame("Bỏ qua khi so sánh", If(kind = CompareKind.Text, Nothing, "(áp cho Code và Giao diện)"))
            _space = AddCheck("Khoảng trắng đầu/cuối dòng", Nothing, 0)
            _case = AddCheck("Khác biệt hoa/thường", Nothing, 0)
            _blank = AddCheck("Dòng trống", Nothing, 0)
            _comment = AddCheck("Dòng chú thích, comment", Nothing, 0)
            EndFrame()
            _y += 4

            Dim bar As New Panel() With {.Location = New Point(0, _y), .Size = New Size(W, 64), .BackColor = Palette.Bg}
            Controls.Add(bar)
            ClientSize = New Size(W, _y + 64)

            Dim reset As New RoundButton() With {.Text = Loc.T("Đặt lại mặc định"), .Size = New Size(150, 34), .Location = New Point(24, 15)}
            _ok = New RoundButton() With {.Text = Loc.T("OK"), .Kind = ButtonKind.Green, .BoldText = True, .Size = New Size(96, 34)}
            Dim cancel As New RoundButton() With {.Text = Loc.T("Hủy"), .Size = New Size(96, 34)}
            cancel.Location = New Point(W - 24 - 96, 15)
            _ok.Location = New Point(cancel.Left - 10 - 96, 15)
            bar.Controls.AddRange(New Control() {reset, _ok, cancel})
            AddHandler reset.Click, Sub() Apply(CompareOptions.Defaults())
            AddHandler _ok.Click, Sub() Accept()
            AddHandler cancel.Click, Sub() DialogResult = DialogResult.Cancel

            If _workbook IsNot Nothing Then AddHandler _workbook.CheckedChanged, Sub() OnWorkbookToggled()
            If _doc IsNot Nothing Then AddHandler _doc.CheckedChanged, Sub() OnDocToggled()
            For Each c As CheckBox In {_code, _layout, _values, _format, _objects, _docMain, _docAux, _docCmt, _docFmt, _docObj}
                If c IsNot Nothing Then AddHandler c.CheckedChanged, Sub() UpdateOk()
            Next
            Apply(current)
        End Sub

        Private Sub AddTitle(text As String, size As Single)
            Controls.Add(New Label() With {
                .Text = text, .AutoSize = True, .Location = New Point(24, _y), .BackColor = Palette.Surface, .ForeColor = Palette.Ink,
                .Font = New Font(Loc.FontName, size, FontStyle.Bold)})
            _y += CInt(size * 2.1F) + 4
        End Sub

        ''' <summary>Mở một Frame bo góc có viền (tiêu đề đậm, chú thích nhỏ màu xám cạnh tiêu đề); các control thêm sau nằm trong Frame cho tới EndFrame.</summary>
        Private Sub BeginFrame(title As String, note As String)
            _frame = New RoundPanel() With {
                .Location = New Point(24, _y), .Width = W - 48, .FillColor = Palette.Surface, .BorderColor = Palette.Line, .Radius = 8}
            Controls.Add(_frame)
            _frameTop = _y
            _y = 12
            Dim t As New Label() With {
                .Text = Loc.T(title), .AutoSize = True, .Location = New Point(14, _y), .BackColor = Palette.Surface, .ForeColor = Palette.Ink,
                .Font = New Font(Loc.FontName, 10.0F, FontStyle.Bold)}
            _frame.Controls.Add(t)
            If note IsNot Nothing Then
                _frame.Controls.Add(New Label() With {
                    .Text = Loc.T(note), .AutoSize = True, .Location = New Point(t.PreferredWidth + 14, _y + 2), .BackColor = Palette.Surface,
                    .ForeColor = Palette.Muted, .Font = New Font(Loc.FontName, 9.0F)})
            End If
            _y += 28
        End Sub

        Private Sub EndFrame()
            _y += 6
            _frame.Height = _y
            _y = _frameTop + _frame.Height + 12
            _frame = Nothing
        End Sub

        Private Function AddCheck(text As String, help As String, indent As Integer) As CheckBox
            Dim host As Control = If(_frame IsNot Nothing, DirectCast(_frame, Control), Me)
            Dim x As Integer = If(_frame IsNot Nothing, 14, 24)
            Dim c As New CheckBox() With {
                .Text = Loc.T(text), .AutoSize = True, .Location = New Point(x + indent, _y), .BackColor = Palette.Surface,
                .ForeColor = Palette.Ink, .Font = New Font(Loc.FontName, 9.75F)}
            host.Controls.Add(c)
            _y += 24
            If help IsNot Nothing Then
                host.Controls.Add(New Label() With {
                    .Text = Loc.T(help), .AutoSize = False, .Location = New Point(x + indent + 21, _y - 2), .Size = New Size(W - 48 - 28 - indent - 21, 18),
                    .ForeColor = Palette.Muted, .BackColor = Palette.Surface, .Font = New Font(Loc.FontName, 9.0F)})
                _y += 22
            End If
            Return c
        End Function
        Private Sub Apply(o As CompareOptions)
            _loading = True
            If _code IsNot Nothing Then _code.Checked = o.Code
            If _layout IsNot Nothing Then _layout.Checked = o.Layout
            If _doc IsNot Nothing Then
                _doc.Checked = o.DocText
                _docMain.Checked = o.DocMain OrElse Not o.DocText
                _docAux.Checked = o.DocAux OrElse Not o.DocText
                _docCmt.Checked = o.DocComment OrElse Not o.DocText
                _docFmt.Checked = o.DocFormat
                _docObj.Checked = o.DocObjects
            End If
            If _workbook IsNot Nothing Then
                ' Workbook tắt: ba mục con hiện đã tick (mờ) để bật Workbook là có sẵn cả ba
                _workbook.Checked = o.Workbook
                _values.Checked = o.Values OrElse Not o.Workbook
                _format.Checked = o.Format OrElse Not o.Workbook
                _objects.Checked = o.Objects OrElse Not o.Workbook
            End If
            _space.Checked = o.IgnoreSpace
            _case.Checked = o.IgnoreCase
            _blank.Checked = o.IgnoreBlank
            _comment.Checked = o.IgnoreComment
            _loading = False
            UpdateSub()
            UpdateOk()
        End Sub

        ''' <summary>Tick Workbook thì bật lại cả ba mục con nếu đang không có mục nào; bỏ tick thì mờ các mục con.</summary>
        Private Sub OnWorkbookToggled()
            If _loading Then Return
            If _workbook.Checked AndAlso Not (_values.Checked OrElse _format.Checked OrElse _objects.Checked) Then
                _loading = True
                _values.Checked = True : _format.Checked = True : _objects.Checked = True
                _loading = False
            End If
            UpdateSub()
            UpdateOk()
        End Sub

        Private Sub OnDocToggled()
            If _loading Then Return
            If _doc.Checked AndAlso Not (_docMain.Checked OrElse _docAux.Checked OrElse _docCmt.Checked) Then
                _loading = True
                _docMain.Checked = True : _docAux.Checked = True : _docCmt.Checked = True
                _loading = False
            End If
            UpdateSub()
            UpdateOk()
        End Sub

        Private Sub UpdateSub()
            If _doc IsNot Nothing Then
                _docMain.Enabled = _doc.Checked
                _docAux.Enabled = _doc.Checked
                _docCmt.Enabled = _doc.Checked
            End If
            If _workbook Is Nothing Then Return
            _values.Enabled = _workbook.Checked
            _format.Enabled = _workbook.Checked
            _objects.Enabled = _workbook.Checked
        End Sub

        Private Function Collect() As CompareOptions
            Dim o As New CompareOptions()
            If _code IsNot Nothing Then o.Code = _code.Checked
            If _layout IsNot Nothing Then o.Layout = _layout.Checked
            If _doc IsNot Nothing Then
                Dim on2 As Boolean = _doc.Checked
                o.DocMain = on2 AndAlso _docMain.Checked
                o.DocAux = on2 AndAlso _docAux.Checked
                o.DocComment = on2 AndAlso _docCmt.Checked
                o.DocFormat = _docFmt.Checked
                o.DocObjects = _docObj.Checked
            End If
            If _workbook IsNot Nothing Then
                Dim on1 As Boolean = _workbook.Checked
                o.Values = on1 AndAlso _values.Checked
                o.Format = on1 AndAlso _format.Checked
                o.Objects = on1 AndAlso _objects.Checked
            End If
            o.IgnoreSpace = _space.Checked
            o.IgnoreCase = _case.Checked
            o.IgnoreBlank = _blank.Checked
            o.IgnoreComment = _comment.Checked
            Return o
        End Function

        Private Sub UpdateOk()
            If _loading OrElse _ok Is Nothing Then Return
            If _workbook IsNot Nothing AndAlso _workbook.Checked AndAlso Not (_values.Checked OrElse _format.Checked OrElse _objects.Checked) Then
                _ok.Enabled = False
                Return
            End If
            If _doc IsNot Nothing AndAlso _doc.Checked AndAlso Not (_docMain.Checked OrElse _docAux.Checked OrElse _docCmt.Checked) Then
                _ok.Enabled = False
                Return
            End If
            _ok.Enabled = Collect().HasTarget(_kind)
        End Sub

        Private Sub Accept()
            If Not _ok.Enabled Then Return
            Dim o As CompareOptions = Collect()
            ' Loại file không có nhóm Đối tượng: giữ nguyên lựa chọn đã lưu cho các nhóm đó
            Dim keep As CompareOptions = CompareOptions.FromSettings()
            If _code Is Nothing Then o.Code = keep.Code
            If _layout Is Nothing Then o.Layout = keep.Layout
            If _doc Is Nothing Then
                o.DocMain = keep.DocMain : o.DocAux = keep.DocAux : o.DocComment = keep.DocComment : o.DocFormat = keep.DocFormat : o.DocObjects = keep.DocObjects
            End If
            If _workbook Is Nothing Then
                o.Values = keep.Values : o.Format = keep.Format : o.Objects = keep.Objects
            End If
            _Result = o
            DialogResult = DialogResult.OK
        End Sub

        Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
            If keyData = Keys.Enter Then
                Accept()
                Return True
            ElseIf keyData = Keys.Escape Then
                DialogResult = DialogResult.Cancel
                Return True
            End If
            Return MyBase.ProcessCmdKey(msg, keyData)
        End Function
    End Class

End Namespace
