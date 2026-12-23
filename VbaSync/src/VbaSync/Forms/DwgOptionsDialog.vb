Imports System.Drawing
Imports System.Globalization
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>Hộp thoại "Tùy chọn so sánh" cho bản vẽ .dwg (cùng kiểu với hộp thoại của Excel/Word).</summary>
    Friend NotInheritable Class DwgOptionsDialog
        Inherits Form

        Private Const W As Integer = 760
        Private ReadOnly _checks As New Dictionary(Of String, CheckBox)()
        Private ReadOnly _tol As TextBox
        Private ReadOnly _layers As TextBox
        Private ReadOnly _ok As RoundButton
        Private _result As DwgOptions

        ''' <summary>Trả về tùy chọn mới, hoặc Nothing nếu hủy.</summary>
        Public Shared Function Ask(owner As IWin32Window, current As DwgOptions) As DwgOptions
            Using dlg As New DwgOptionsDialog(current)
                If dlg.ShowDialog(owner) = DialogResult.OK Then Return dlg._result
                Return Nothing
            End Using
        End Function

        Private Sub New(current As DwgOptions)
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

            Controls.Add(NewLabel(Loc.T("Loại file so sánh") & ": CAD (.dwg)", 24, 16, 11.5F, FontStyle.Bold, Palette.Ink))

            Dim objects As RoundPanel = NewFrame("Đối tượng so sánh", 52)
            Dim rows As String()() = {
                New String() {"geo", "Hình học", "Đường, cung, tròn, polyline, vùng tô"},
                New String() {"blk", "Block và thuộc tính", "Vị trí, tỉ lệ, góc xoay, thuộc tính PARTS, DEVICE, MAKER, TYPE..."},
                New String() {"txt", "Chữ", "TEXT, MTEXT, đường dẫn chú thích"},
                New String() {"dim", "Kích thước", "Số đo, chữ ghi đè, điểm đặt"},
                New String() {"lay", "Lớp", "Đối tượng chuyển sang lớp khác"},
                New String() {"ttl", "Khung tên", "Block có thuộc tính TITLE..."},
                New String() {"oth", "Hatch và loại khác", "Hatch (mẫu và điểm), loại chưa đọc riêng"}}
            Dim y As Integer = 36
            For Each r As String() In rows
                AddCheck(objects, r(0), r(1), 14, y)
                objects.Controls.Add(NewLabel(Loc.T(r(2)), 250, y + 3, 9.0F, FontStyle.Regular, Palette.Muted))
                y += 25
            Next
            objects.Height = y + 8

            Dim ignore As RoundPanel = NewFrame("Bỏ qua khi so sánh", objects.Bottom + 12)
            y = 36
            ignore.Controls.Add(NewLabel(Loc.T("Sai số tọa độ nhỏ hơn"), 14, y + 3, 9.75F, FontStyle.Regular, Palette.Ink))
            _tol = New TextBox() With {.Location = New Point(250, y), .Width = 70, .BorderStyle = BorderStyle.FixedSingle, .BackColor = Palette.Surface, .ForeColor = Palette.Ink}
            ignore.Controls.Add(_tol)
            y += 27
            AddCheck(ignore, "shift", "Dời cả bản vẽ (bản vẽ lại)", 14, y) : y += 25
            AddCheck(ignore, "width", "Khác biệt toàn góc / nửa góc (全角 / 半角)", 14, y) : y += 25
            AddCheck(ignore, "case", "Khác biệt hoa/thường", 14, y) : y += 25
            AddCheck(ignore, "hid", "Đối tượng trên lớp tắt hoặc đóng băng", 14, y) : y += 25
            AddCheck(ignore, "named", "Lớp có tên:", 14, y)
            _layers = New TextBox() With {.Location = New Point(250, y), .Width = 250, .BorderStyle = BorderStyle.FixedSingle, .BackColor = Palette.Surface, .ForeColor = Palette.Ink}
            ignore.Controls.Add(_layers)
            ignore.Controls.Add(NewLabel(Loc.T("Cách nhau bằng dấu phẩy, dùng được *"), 510, y + 3, 9.0F, FontStyle.Regular, Palette.Muted))
            y += 30
            ignore.Controls.Add(NewLabel(Loc.T("Luôn bỏ qua: ngày lưu, biến hệ thống, thứ tự vẽ, handle, khoảng trắng đầu/cuối chữ"), 14, y, 9.0F, FontStyle.Regular, Palette.Muted))
            ignore.Height = y + 30

            Dim bar As New Panel() With {.Location = New Point(0, ignore.Bottom + 16), .Size = New Size(W, 64), .BackColor = Palette.Bg}
            Dim reset As New RoundButton() With {.Text = Loc.T("Đặt lại mặc định"), .Size = New Size(150, 34), .Location = New Point(24, 15)}
            _ok = New RoundButton() With {.Text = Loc.T("OK"), .Kind = ButtonKind.Green, .BoldText = True, .Size = New Size(96, 34)}
            Dim cancel As New RoundButton() With {.Text = Loc.T("Hủy"), .Size = New Size(96, 34), .Location = New Point(W - 24 - 96, 15)}
            _ok.Location = New Point(cancel.Left - 10 - 96, 15)
            bar.Controls.AddRange(New Control() {reset, _ok, cancel})
            Controls.Add(bar)
            ClientSize = New Size(W, bar.Bottom)

            AddHandler reset.Click, Sub() ShowValues(New DwgOptions())
            AddHandler _ok.Click, Sub() Accept()
            AddHandler cancel.Click, Sub() DialogResult = DialogResult.Cancel
            ShowValues(current)
        End Sub

        Private Shared Function NewLabel(text As String, x As Integer, y As Integer, size As Single, style As FontStyle, color As Color) As Label
            Return New Label() With {.Text = text, .AutoSize = True, .Location = New Point(x, y), .BackColor = Palette.Surface, .ForeColor = color,
                                     .Font = New Font(Loc.FontName, size, style)}
        End Function

        Private Function NewFrame(title As String, top As Integer) As RoundPanel
            Dim f As New RoundPanel() With {.Location = New Point(24, top), .Width = W - 48, .FillColor = Palette.Surface, .BorderColor = Palette.Line, .Radius = 8}
            f.Controls.Add(NewLabel(Loc.T(title), 14, 10, 10.0F, FontStyle.Bold, Palette.Ink))
            Controls.Add(f)
            Return f
        End Function

        Private Sub AddCheck(host As Control, key As String, text As String, x As Integer, y As Integer)
            Dim c As New CheckBox() With {.Text = Loc.T(text), .AutoSize = True, .Location = New Point(x, y), .BackColor = Palette.Surface, .ForeColor = Palette.Ink}
            AddHandler c.CheckedChanged, Sub() UpdateOk()
            host.Controls.Add(c)
            _checks(key) = c
        End Sub

        Private Sub ShowValues(o As DwgOptions)
            _checks("geo").Checked = o.Geometry
            _checks("blk").Checked = o.Blocks
            _checks("txt").Checked = o.Texts
            _checks("dim").Checked = o.Dims
            _checks("lay").Checked = o.Layers
            _checks("ttl").Checked = o.TitleBlock
            _checks("oth").Checked = o.Other
            _checks("shift").Checked = o.AlignShift
            _checks("width").Checked = o.FoldWidth
            _checks("case").Checked = o.IgnoreCase
            _checks("hid").Checked = o.SkipHidden
            _checks("named").Checked = o.SkipNamed
            _tol.Text = o.Tolerance.ToString("0.#####", CultureInfo.InvariantCulture)
            _layers.Text = o.LayerNames
            UpdateOk()
        End Sub

        Private Function Collect() As DwgOptions
            Dim tol As Double
            If Not Double.TryParse(_tol.Text.Trim().Replace(","c, "."c), NumberStyles.Float, CultureInfo.InvariantCulture, tol) OrElse tol < 0 Then tol = 0.01
            Return New DwgOptions With {
                .Geometry = _checks("geo").Checked, .Blocks = _checks("blk").Checked, .Texts = _checks("txt").Checked, .Dims = _checks("dim").Checked,
                .Layers = _checks("lay").Checked, .TitleBlock = _checks("ttl").Checked, .Other = _checks("oth").Checked,
                .AlignShift = _checks("shift").Checked, .FoldWidth = _checks("width").Checked, .IgnoreCase = _checks("case").Checked,
                .SkipHidden = _checks("hid").Checked, .SkipNamed = _checks("named").Checked, .Tolerance = tol, .LayerNames = _layers.Text.Trim()}
        End Function

        Private Sub UpdateOk()
            If _ok Is Nothing OrElse Not _checks.ContainsKey("named") Then Return
            _ok.Enabled = {"geo", "blk", "txt", "dim", "ttl", "oth"}.Any(Function(k) _checks(k).Checked)
        End Sub

        Private Sub Accept()
            If Not _ok.Enabled Then Return
            _result = Collect()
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
