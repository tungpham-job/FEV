Imports System.Drawing
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>Hộp thoại đặt tên bộ màu trước khi Xuất. Tên bắt buộc (không để trống), tối đa 60 ký tự, bỏ khoảng trắng đầu/cuối.</summary>
    Public NotInheritable Class NameDialog
        Inherits Form

        Private Const MaxName As Integer = 60

        Private ReadOnly _box As TextBox
        Private ReadOnly _err As Label

        ''' <summary>Tên đã nhập (đã cắt khoảng trắng) khi bấm Tiếp tục.</summary>
        Public Property ResultName As String = ""

        ''' <summary>Hiện hộp thoại; trả về tên, hoặc Nothing nếu hủy.</summary>
        Public Shared Function Ask(owner As IWin32Window, initial As String) As String
            Using dlg As New NameDialog(initial)
                If dlg.ShowDialog(owner) = DialogResult.OK Then Return dlg.ResultName
                Return Nothing
            End Using
        End Function

        Private Sub New(initial As String)
            Text = Loc.T("Xuất bộ màu")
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
            Const W As Integer = 500

            Controls.Add(New Label() With {
                .Text = Loc.T("Đặt tên cho bộ màu"), .AutoSize = True, .Location = New Point(24, 22), .BackColor = Palette.Surface,
                .Font = New Font(Loc.FontName, 11.5F, FontStyle.Bold)})
            Controls.Add(New Label() With {
                .Text = Loc.T("Tên này hiện trong danh sách ""Bộ màu của tôi"" khi người khác nhập file."), .AutoSize = False,
                .Location = New Point(24, 54), .Size = New Size(W - 48, 36), .ForeColor = Palette.Muted, .BackColor = Palette.Surface,
                .Font = New Font(Loc.FontName, 9.0F)})
            Controls.Add(New Label() With {
                .Text = Loc.T("Tên bộ màu"), .AutoSize = True, .Location = New Point(24, 96), .ForeColor = Palette.Muted,
                .BackColor = Palette.Surface, .Font = New Font(Loc.FontName, 9.0F)})

            _box = New TextBox() With {
                .Location = New Point(6, 5), .Width = W - 48 - 12, .MaxLength = MaxName, .Text = If(initial, ""),
                .BackColor = If(Palette.IsDark, Palette.Bg, Palette.Surface), .ForeColor = Palette.Ink, .BorderStyle = BorderStyle.None}
            Dim frame As New Panel() With {
                .Location = New Point(24, 118), .Size = New Size(W - 48, _box.Height + 10), .BackColor = Palette.BtnBorder, .Padding = New Padding(1)}
            Dim inner As New Panel() With {.Dock = DockStyle.Fill, .BackColor = _box.BackColor}
            inner.Controls.Add(_box)
            frame.Controls.Add(inner)
            Controls.Add(frame)

            _err = New Label() With {
                .Text = "", .AutoSize = False, .Location = New Point(24, frame.Bottom + 6), .Size = New Size(W - 48, 20),
                .ForeColor = Palette.MsgRed, .BackColor = Palette.Surface, .Font = New Font(Loc.FontName, 9.0F)}
            Controls.Add(_err)

            Dim barTop As Integer = _err.Bottom + 16
            Dim bar As New Panel() With {.Location = New Point(0, barTop), .Size = New Size(W, 64), .BackColor = Palette.Bg}
            Controls.Add(bar)
            ClientSize = New Size(W, barTop + 64)

            Dim ok As New RoundButton() With {.Text = Loc.T("Tiếp tục: chọn nơi lưu"), .Kind = ButtonKind.Green, .BoldText = True, .Size = New Size(210, 34)}
            Dim cancel As New RoundButton() With {.Text = Loc.T("Hủy"), .Size = New Size(96, 34)}
            cancel.Location = New Point(W - 24 - 96, 15)
            ok.Location = New Point(cancel.Left - 10 - 210, 15)
            bar.Controls.AddRange(New Control() {ok, cancel})
            AddHandler ok.Click, Sub() Accept()
            AddHandler cancel.Click, Sub() DialogResult = DialogResult.Cancel
            AddHandler _box.TextChanged, Sub() _err.Text = ""
            AddHandler Shown, Sub()
                                  _box.Focus()
                                  _box.SelectAll()
                              End Sub
        End Sub

        Private Sub Accept()
            Dim name As String = _box.Text.Trim()
            If name.Length = 0 Then
                _err.Text = Loc.T("Hãy nhập tên bộ màu")
                _box.Focus()
                Return
            End If
            ResultName = name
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
