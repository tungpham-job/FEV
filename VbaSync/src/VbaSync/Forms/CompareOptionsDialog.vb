Imports System.Drawing
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>Hộp thoại "Tùy chọn so sánh" của tab Compare: đối tượng so sánh (theo loại file) và các mục Bỏ qua.</summary>
    Public NotInheritable Class CompareOptionsDialog
        Inherits Form

        Private Const W As Integer = 760
        ' Cột trái của khung Đối tượng là tên nhóm; ô tick và chú thích nằm lùi vào GroupIndent
        Private Const GroupIndent As Integer = 150
        ' Các ô tick trong khung Bỏ qua thụt vào so với nhãn "Áp dụng cho ..."
        Private Const IgnoreIndent As Integer = 20
        Private ReadOnly _kind As CompareKind
        Private ReadOnly _code As CheckBox
        Private ReadOnly _layout As CheckBox
        Private ReadOnly _values As CheckBox
        Private ReadOnly _format As CheckBox
        Private ReadOnly _objects As CheckBox
        Private ReadOnly _docMain As CheckBox
        Private ReadOnly _docAux As CheckBox
        Private ReadOnly _docCmt As CheckBox
        Private ReadOnly _docFmt As CheckBox
        Private ReadOnly _docObj As CheckBox
        Private ReadOnly _space As CheckBox
        Private ReadOnly _case As CheckBox
        Private ReadOnly _blank As CheckBox
        Private ReadOnly _comment As CheckBox
        Private ReadOnly _rowPos As CheckBox
        Private ReadOnly _rowKey As ComboBox
        Private ReadOnly _rowKeyLbl As Label
        Private ReadOnly _rowKeyNote As Label
        Private ReadOnly _ok As RoundButton
        ' Excel: nhóm "Áp dụng cho Nội dung workbook" ẩn khi bỏ tick Giá trị và công thức; hộp thoại co lại theo
        Private ReadOnly _grpCtl As New List(Of Control)()
        Private _grpY As Integer
        Private _grpH As Integer
        Private _grpFrom As Integer
        Private _box As RoundPanel
        Private _bar As Panel
        Private _boxFullH As Integer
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
                ' Cùng một khung sáu nhóm cho Excel và Word (Khác là phần chưa đọc cụ thể của Excel, đi kèm ba nhóm Nội dung, Định dạng, Đối tượng)
                AddGroup(CompareGroups.Code)
                _code = AddCheck("Code VBA", If(kind = CompareKind.Cad, "Module, Class, UserForm, ThisDrawing", If(kind = CompareKind.Word, "Module, Class, UserForm, ThisDocument", "Module, Class, UserForm, ThisWorkbook, Sheet")), GroupIndent)
                AddGroup(CompareGroups.Layout)
                _layout = AddCheck("Giao diện UserForm", "Control, vị trí, Caption, Font... đọc từ file .frx", GroupIndent)
                If kind = CompareKind.Word Then
                    AddGroup(CompareGroups.Content)
                    _docMain = AddCheck("Nội dung chính (văn bản, bảng)", "Đoạn văn, bảng, nội dung từng đoạn", GroupIndent)
                    _docCmt = AddCheck("Bình luận", "Bình luận (comment) và các lời trả lời", GroupIndent)
                    AddGroup(CompareGroups.Format)
                    _docFmt = AddCheck("Định dạng chữ", "Chữ đậm, nghiêng, màu, cỡ, font... (định dạng trực tiếp từng đoạn)", GroupIndent)
                    _docAux = AddCheck("Header, footer, thiết lập trang", "Header, footer, thiết lập trang, chú thích cuối", GroupIndent)
                    AddGroup(CompareGroups.Objects)
                    _docObj = AddCheck("Hình nổi, ảnh và control", "Hộp văn bản, ảnh, hình nổi, SmartArt, biểu đồ, control", GroupIndent)
                End If
                If kind = CompareKind.Excel Then
                    AddGroup(CompareGroups.Content)
                    _values = AddCheck("Giá trị và công thức", "Giá trị ô, công thức, tên vùng, danh sách sheet", GroupIndent)
                    AddGroup(CompareGroups.Format)
                    _format = AddCheck("Định dạng và bố cục", "Font, nền, viền, số, căn lề, ô gộp, độ rộng cột, chiều cao hàng, in ấn", GroupIndent)
                    AddGroup(CompareGroups.Objects)
                    _objects = AddCheck("Đối tượng và quy tắc", "Hình, biểu đồ, ghi chú, nút macro, validation, định dạng có điều kiện, bảng, pivot", GroupIndent)
                    AddGroup(CompareGroups.Other)
                    AddNote("Phần chưa đọc cụ thể, tự đi kèm ba nhóm trên", GroupIndent)
                End If
                EndFrame()
            End If

            BeginFrame("Bỏ qua khi so sánh", Nothing)
            AddSubHead(If(kind = CompareKind.Excel, "Áp dụng cho Code, Giao diện, file text", If(kind = CompareKind.Text, "Áp dụng cho file text", "Áp dụng cho Code, Giao diện")), False)
            _space = AddCheck("Khoảng trắng đầu/cuối dòng", Nothing, IgnoreIndent)
            _case = AddCheck("Khác biệt hoa/thường", Nothing, IgnoreIndent)
            _blank = AddCheck("Dòng trống", Nothing, IgnoreIndent)
            _comment = AddCheck("Dòng chú thích, comment", Nothing, IgnoreIndent)
            If kind = CompareKind.Excel Then
                _grpY = _y
                _grpFrom = _frame.Controls.Count
                AddSubHead("Áp dụng cho Nội dung workbook", True)
                _rowPos = AddCheck("Vị trí hàng", "So hàng theo nội dung, không theo số hàng. Chèn, xóa hay đổi chỗ hàng xem như không làm lệch hàng khác", IgnoreIndent)
                Dim host As Control = _frame
                _rowKeyLbl = New Label() With {
                    .Text = Loc.T("Cột khóa") & ":", .AutoSize = True, .Location = New Point(14 + IgnoreIndent + 21, _y + 3), .BackColor = Palette.Surface,
                    .ForeColor = Palette.Ink, .Font = New Font(Loc.FontName, 9.75F)}
                host.Controls.Add(_rowKeyLbl)
                _rowKey = New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 64, .Font = New Font(Loc.FontName, 9.75F)}
                For c As Integer = 0 To 25
                    _rowKey.Items.Add(Chr(65 + c).ToString())
                Next
                _rowKey.Location = New Point(_rowKeyLbl.Right + 8, _y)
                host.Controls.Add(_rowKey)
                ' Chú thích cùng hàng với ô chọn, bên phải ô chọn
                _rowKeyNote = New Label() With {
                    .Text = Loc.T("Cột dùng để nhận ra cùng một hàng (ví dụ mã đơn hàng)"), .AutoSize = False, .Location = New Point(_rowKey.Right + 12, _y + 4),
                    .Size = New Size(W - 48 - 28 - (_rowKey.Right + 12), 18), .ForeColor = Palette.Muted, .BackColor = Palette.Surface, .Font = New Font(Loc.FontName, 9.0F)}
                host.Controls.Add(_rowKeyNote)
                _y += 28
                AddHandler _rowPos.CheckedChanged, Sub() UpdateRowKey()
                AddHandler _values.CheckedChanged, Sub() UpdateRowKey()
                _grpH = _y - _grpY
                For i As Integer = _grpFrom To _frame.Controls.Count - 1
                    _grpCtl.Add(_frame.Controls(i))
                Next
            End If
            _box = _frame
            EndFrame()
            _y += 4

            _bar = New Panel() With {.Location = New Point(0, _y), .Size = New Size(W, 64), .BackColor = Palette.Bg}
            Dim bar As Panel = _bar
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

        ' Tên nhóm ở cột trái, ngang hàng với ô tick đầu tiên của nhóm (không đổi _y)
        Private Sub AddGroup(group As String)
            If _y > 40 Then _y += 4
            _frame.Controls.Add(New Label() With {
                .Text = Loc.T(group), .AutoSize = True, .Location = New Point(14, _y + 1), .BackColor = Palette.Surface, .ForeColor = Palette.Ink,
                .Font = New Font(Loc.FontName, 9.5F, FontStyle.Bold)})
        End Sub

        ' Tiêu đề nhóm nhỏ trong Frame Bỏ qua (đậm nhỏ, màu xám; có đường kẻ phía trên khi không phải nhóm đầu)
        Private Sub AddSubHead(text As String, line As Boolean)
            If line Then
                _y += 4
                _frame.Controls.Add(New Panel() With {.Location = New Point(14, _y), .Size = New Size(W - 48 - 28, 1), .BackColor = Palette.Line})
                _y += 6
            End If
            _frame.Controls.Add(New Label() With {
                .Text = Loc.T(text), .AutoSize = True, .Location = New Point(14, _y), .BackColor = Palette.Surface, .ForeColor = Palette.Muted,
                .Font = New Font(Loc.FontName, 9.0F, FontStyle.Bold)})
            _y += 22
        End Sub

        Private Sub UpdateRowKey()
            If _rowPos Is Nothing Then Return
            Dim on1 As Boolean = _values IsNot Nothing AndAlso _values.Checked
            If _boxFullH = 0 Then _boxFullH = _box.Height
            For Each c As Control In _grpCtl
                c.Visible = on1
            Next
            _box.Height = _boxFullH - If(on1, 0, _grpH)
            _bar.Top = _box.Bottom + 16
            ClientSize = New Size(W, _bar.Bottom)
            _rowPos.Enabled = on1
            Dim k As Boolean = on1 AndAlso _rowPos.Checked
            _rowKey.Enabled = k
            _rowKeyLbl.Enabled = k
            _rowKeyNote.ForeColor = If(k, Palette.Muted, Palette.Line)
            _rowKeyLbl.ForeColor = If(k, Palette.Ink, Palette.Muted)
        End Sub

        ' Dòng chú thích nhỏ màu xám (không có ô tick)
        Private Sub AddNote(text As String, indent As Integer)
            _frame.Controls.Add(New Label() With {
                .Text = Loc.T(text), .AutoSize = False, .Location = New Point(14 + indent + 21, _y + 1), .Size = New Size(W - 48 - 28 - indent - 21, 18),
                .ForeColor = Palette.Muted, .BackColor = Palette.Surface, .Font = New Font(Loc.FontName, 9.0F)})
            _y += 24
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
                Dim hf As New Font(Loc.FontName, 9.0F)
                Dim hw As Integer = W - 48 - 28 - indent - 21
                ' Chú thích dài hơn một dòng thì cao hai dòng (không bị cắt chữ)
                Dim hh As Integer = If(TextRenderer.MeasureText(Loc.T(help), hf, New Size(Integer.MaxValue, 100), TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine).Width > hw - 4, 34, 18)
                host.Controls.Add(New Label() With {
                    .Text = Loc.T(help), .AutoSize = False, .Location = New Point(x + indent + 21, _y - 2), .Size = New Size(hw, hh),
                    .ForeColor = Palette.Muted, .BackColor = Palette.Surface, .Font = hf})
                _y += hh + 4
            End If
            Return c
        End Function
        Private Sub Apply(o As CompareOptions)
            _loading = True
            If _code IsNot Nothing Then _code.Checked = o.Code
            If _layout IsNot Nothing Then _layout.Checked = o.Layout
            If _docMain IsNot Nothing Then
                _docMain.Checked = o.DocMain
                _docCmt.Checked = o.DocComment
                _docFmt.Checked = o.DocFormat
                _docAux.Checked = o.DocAux
                _docObj.Checked = o.DocObjects
            End If
            If _values IsNot Nothing Then
                _values.Checked = o.Values
                _format.Checked = o.Format
                _objects.Checked = o.Objects
            End If
            _space.Checked = o.IgnoreSpace
            _case.Checked = o.IgnoreCase
            _blank.Checked = o.IgnoreBlank
            _comment.Checked = o.IgnoreComment
            If _rowPos IsNot Nothing Then
                _rowPos.Checked = o.IgnoreRowPos
                Dim ki As Integer = _rowKey.Items.IndexOf(If(String.IsNullOrEmpty(o.RowKey), "A", o.RowKey.ToUpperInvariant()))
                _rowKey.SelectedIndex = If(ki < 0, 0, ki)
                UpdateRowKey()
            End If
            _loading = False
            UpdateOk()
        End Sub

        Private Function Collect() As CompareOptions
            Dim o As New CompareOptions()
            If _code IsNot Nothing Then o.Code = _code.Checked
            If _layout IsNot Nothing Then o.Layout = _layout.Checked
            If _docMain IsNot Nothing Then
                o.DocMain = _docMain.Checked
                o.DocComment = _docCmt.Checked
                o.DocFormat = _docFmt.Checked
                o.DocAux = _docAux.Checked
                o.DocObjects = _docObj.Checked
            End If
            If _values IsNot Nothing Then
                o.Values = _values.Checked
                o.Format = _format.Checked
                o.Objects = _objects.Checked
            End If
            o.IgnoreSpace = _space.Checked
            o.IgnoreCase = _case.Checked
            o.IgnoreBlank = _blank.Checked
            o.IgnoreComment = _comment.Checked
            If _rowPos IsNot Nothing Then
                o.IgnoreRowPos = _rowPos.Checked
                o.RowKey = If(_rowKey.SelectedItem IsNot Nothing, _rowKey.SelectedItem.ToString(), "A")
            End If
            Return o
        End Function

        Private Sub UpdateOk()
            If _loading OrElse _ok Is Nothing Then Return
            _ok.Enabled = Collect().HasTarget(_kind)
        End Sub
        Private Sub Accept()
            If Not _ok.Enabled Then Return
            Dim o As CompareOptions = Collect()
            ' Loại file không có nhóm Đối tượng: giữ nguyên lựa chọn đã lưu cho các nhóm đó
            Dim keep As CompareOptions = CompareOptions.FromSettings()
            If _code Is Nothing Then o.Code = keep.Code
            If _layout Is Nothing Then o.Layout = keep.Layout
            If _docMain Is Nothing Then
                o.DocMain = keep.DocMain : o.DocAux = keep.DocAux : o.DocComment = keep.DocComment : o.DocFormat = keep.DocFormat : o.DocObjects = keep.DocObjects
            End If
            If _values Is Nothing Then
                o.Values = keep.Values : o.Format = keep.Format : o.Objects = keep.Objects
            End If
            If _rowPos Is Nothing Then
                o.IgnoreRowPos = keep.IgnoreRowPos : o.RowKey = keep.RowKey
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
