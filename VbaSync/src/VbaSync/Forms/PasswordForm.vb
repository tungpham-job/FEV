Imports System.Drawing
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    Public Class PasswordForm
        Inherits Form

        Private ReadOnly _txt As New TextBox()
        Private ReadOnly _chkShow As New CheckBox()

        Public Property Password As String

        Public Sub New(fileName As String, attempt As Integer, maxAttempts As Integer, Optional side As String = "", Optional forFile As Boolean = False)
            Text = If(forFile, "File Excel đặt mật khẩu mở", "Project VBA đang khóa")
            Icon = AppIcon.Load()
            AutoScaleMode = AutoScaleMode.None
            Font = New Font(Loc.FontName, 9.75F)
            BackColor = Palette.Bg
            ForeColor = Palette.Ink
            FormBorderStyle = FormBorderStyle.FixedDialog
            MaximizeBox = False
            MinimizeBox = False
            ShowInTaskbar = False
            StartPosition = FormStartPosition.CenterParent
            Palette.Skin(Me)
            ClientSize = New Size(460, 282)

            Dim title As New Label() With {
                .Text = If(forFile, "Nhập mật khẩu mở file", "Nhập mật khẩu project VBA"), .AutoSize = True, .Location = New Point(22, 18),
                .Font = New Font(Loc.FontName, 12.0F, FontStyle.Bold)
            }
            ' Dòng tên file luôn một dòng: tên dài bị cắt phần giữa bằng "…", tên đầy đủ hiện khi rê chuột
            Dim filePrefix As String = If(side.Length > 0, "File " & side & ": ", "File: ")
            Dim locPrefix As String = Loc.T(filePrefix & "|")
            If locPrefix.EndsWith("|", StringComparison.Ordinal) Then locPrefix = locPrefix.Substring(0, locPrefix.Length - 1)
            Dim fileLine As New Label() With {
                .Text = filePrefix & TextFit.MidEllipsis(fileName, Font, 410, locPrefix),
                .AutoSize = False, .Location = New Point(22, 50), .Size = New Size(416, 20), .ForeColor = Palette.Muted
            }
            Dim tip As New ToolTip()
            TipFont.Apply(tip)
            tip.SetToolTip(fileLine, fileName)
            Dim info As New Label() With {
                .Text = If(forFile, "Mật khẩu chỉ dùng một lần để mở file, không được lưu lại.", "Mật khẩu chỉ dùng một lần để mở khóa khi export hoặc import, không được lưu lại."),
                .Location = New Point(22, 70), .Size = New Size(416, 40), .ForeColor = Palette.Muted
            }
            Dim lbl As New Label() With {.Text = "Mật khẩu", .AutoSize = True, .Location = New Point(22, 118)}

            _txt.UseSystemPasswordChar = True
            _txt.BackColor = Palette.Surface
            _txt.ForeColor = Palette.Ink
            _txt.Location = New Point(22, 140)
            _txt.Size = New Size(416, 27)

            _chkShow.Text = "Hiện mật khẩu"
            _chkShow.AutoSize = True
            _chkShow.Location = New Point(22, 176)
            AddHandler _chkShow.CheckedChanged, Sub() _txt.UseSystemPasswordChar = Not _chkShow.Checked

            Dim retry As New Label() With {
                .AutoSize = True, .Location = New Point(22, 204), .ForeColor = Palette.OffText
            }
            If attempt > 1 Then
                retry.Text = "Mật khẩu chưa đúng, thử lại (lần " & attempt & "/" & maxAttempts & ")"
            End If

            Dim ok As New RoundButton() With {.Text = "OK", .Kind = ButtonKind.Green, .BoldText = True, .Size = New Size(100, 34)}
            Dim cancel As New RoundButton() With {.Text = "Hủy", .Size = New Size(100, 34)}
            ok.Location = New Point(ClientSize.Width - 22 - 100 - 12 - 100, 236)
            cancel.Location = New Point(ClientSize.Width - 22 - 100, 236)

            AddHandler ok.Click, Sub() Accept()
            AddHandler cancel.Click, Sub() DialogResult = DialogResult.Cancel
            AddHandler _txt.KeyDown,
                Sub(s, e)
                    If e.KeyCode = Keys.Enter Then
                        e.SuppressKeyPress = True
                        Accept()
                    ElseIf e.KeyCode = Keys.Escape Then
                        e.SuppressKeyPress = True
                        DialogResult = DialogResult.Cancel
                    End If
                End Sub

            Controls.AddRange(New Control() {title, fileLine, info, lbl, _txt, _chkShow, retry, ok, cancel})
            Loc.Apply(Me)
        End Sub

        Private Sub Accept()
            If _txt.Text.Length = 0 Then Return
            Password = _txt.Text
            _txt.Clear()
            DialogResult = DialogResult.OK
        End Sub

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            _txt.Focus()
        End Sub

        ' Esc hủy dù focus đang ở ô nhập hay ở nút
        Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
            If keyData = Keys.Escape Then
                DialogResult = DialogResult.Cancel
                Return True
            End If
            Return MyBase.ProcessCmdKey(msg, keyData)
        End Function
    End Class

End Namespace
