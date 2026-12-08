Imports System.Drawing
Imports System.Windows.Forms
Imports VbaSync.Controls

Namespace Forms

    ''' <summary>Hộp thoại nhập mật khẩu project VBA. Mật khẩu ẩn bằng dấu sao, có nút hiện để xác nhận. Không lưu lại.</summary>
    Public Class PasswordForm
        Inherits Form

        Private ReadOnly _txt As New TextBox()
        Private ReadOnly _chkShow As New CheckBox()

        Public Property Password As String

        Public Sub New(fileName As String, attempt As Integer, maxAttempts As Integer)
            Text = "Project VBA đang khóa"
            AutoScaleMode = AutoScaleMode.None
            Font = New Font("Segoe UI", 9.75F)
            BackColor = Palette.Bg
            ForeColor = Palette.Ink
            FormBorderStyle = FormBorderStyle.FixedDialog
            MaximizeBox = False
            MinimizeBox = False
            ShowInTaskbar = False
            StartPosition = FormStartPosition.CenterParent
            ClientSize = New Size(460, 250)

            Dim title As New Label() With {
                .Text = "Nhập mật khẩu project VBA", .AutoSize = True, .Location = New Point(22, 18),
                .Font = New Font("Segoe UI", 12.0F, FontStyle.Bold)
            }
            Dim info As New Label() With {
                .Text = "File: " & fileName & vbCrLf &
                        "Mật khẩu chỉ dùng một lần để mở khóa khi export, không được lưu lại.",
                .Location = New Point(22, 50), .Size = New Size(416, 40), .ForeColor = Palette.Muted
            }
            Dim lbl As New Label() With {.Text = "Mật khẩu", .AutoSize = True, .Location = New Point(22, 100)}

            _txt.UseSystemPasswordChar = True
            _txt.Location = New Point(22, 122)
            _txt.Size = New Size(416, 27)

            _chkShow.Text = "Hiện mật khẩu"
            _chkShow.AutoSize = True
            _chkShow.Location = New Point(22, 158)
            AddHandler _chkShow.CheckedChanged, Sub() _txt.UseSystemPasswordChar = Not _chkShow.Checked

            Dim retry As New Label() With {
                .AutoSize = True, .Location = New Point(22, 186), .ForeColor = ColorTranslator.FromHtml("#A1131F")
            }
            If attempt > 1 Then
                retry.Text = "Mật khẩu chưa đúng, thử lại (lần " & attempt & "/" & maxAttempts & ")"
            End If

            Dim ok As New RoundButton() With {.Text = "OK", .Kind = ButtonKind.Blue, .BoldText = True, .Size = New Size(100, 34)}
            Dim cancel As New RoundButton() With {.Text = "Hủy", .Size = New Size(100, 34)}
            ok.Location = New Point(ClientSize.Width - 22 - 100 - 12 - 100, 204)
            cancel.Location = New Point(ClientSize.Width - 22 - 100, 204)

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

            Controls.AddRange(New Control() {title, info, lbl, _txt, _chkShow, retry, ok, cancel})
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
    End Class

End Namespace
