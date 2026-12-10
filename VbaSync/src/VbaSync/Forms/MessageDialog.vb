Imports System.Drawing
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>Thay MessageBox (dùng font hệ thống) bằng hộp thoại dùng font Arial. Chỉ hỗ trợ nút OK và Có/Không.</summary>
    Public NotInheritable Class MessageDialog
        Inherits Form

        Private Const MaxTextHeight As Integer = 420

        Private _noAction As DialogResult = DialogResult.OK
        Private _defaultResult As DialogResult = DialogResult.OK

        Public Overloads Shared Function Show(owner As IWin32Window, text As String, caption As String,
                                    Optional buttons As MessageBoxButtons = MessageBoxButtons.OK,
                                    Optional icon As MessageBoxIcon = MessageBoxIcon.None,
                                    Optional defaultButton As MessageBoxDefaultButton = MessageBoxDefaultButton.Button1) As DialogResult
            Using dlg As New MessageDialog(Loc.T(text), Loc.T(caption), buttons, icon, defaultButton)
                Return dlg.ShowDialog(owner)
            End Using
        End Function

        Private Sub New(text As String, caption As String, buttons As MessageBoxButtons,
                        icon As MessageBoxIcon, defaultButton As MessageBoxDefaultButton)
            Me.Text = caption
            Me.Icon = AppIcon.Load()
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

            Dim ico As Icon = IconFor(icon)
            Dim textLeft As Integer = 24 + If(ico IsNot Nothing, 32 + 16, 0)
            Dim textWidth As Integer = 420 - textLeft + 24

            ' TextBoxControl để đường dẫn dài không có khoảng trắng cũng được tính là ngắt xuống dòng, khớp với cách Label vẽ
            Dim measured As Size = TextRenderer.MeasureText(text, Font, New Size(textWidth, Integer.MaxValue),
                                                            TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix Or TextFormatFlags.TextBoxControl)
            Dim lbl As New Label() With {
                .Text = text, .AutoSize = False, .Location = New Point(0, 0), .UseCompatibleTextRendering = False, .BackColor = Palette.Surface
            }
            Dim textHeight As Integer = Math.Max(measured.Height + 6, 32)
            Dim visibleHeight As Integer = Math.Min(textHeight, MaxTextHeight)

            Dim body As New Panel() With {
                .Location = New Point(textLeft, 24), .Size = New Size(textWidth + 20, visibleHeight),
                .AutoScroll = textHeight > MaxTextHeight, .BackColor = Palette.Surface
            }
            lbl.Size = New Size(textWidth, textHeight)
            body.Controls.Add(lbl)
            Controls.Add(body)

            If ico IsNot Nothing Then
                Dim pic As New PictureBox() With {
                    .Image = ico.ToBitmap(), .SizeMode = PictureBoxSizeMode.CenterImage,
                    .Location = New Point(24, 24), .Size = New Size(32, 32), .BackColor = Palette.Surface
                }
                Controls.Add(pic)
            End If

            Dim barTop As Integer = 24 + visibleHeight + 24
            Dim bar As New Panel() With {.Location = New Point(0, barTop), .Size = New Size(468, 64), .BackColor = Palette.Bg}
            Controls.Add(bar)
            ClientSize = New Size(468, barTop + 64)

            Dim btns As New List(Of RoundButton)()
            If buttons = MessageBoxButtons.YesNo Then
                Dim yes As RoundButton = MakeButton("Có", DialogResult.Yes, True)
                Dim no As RoundButton = MakeButton("Không", DialogResult.No, False)
                btns.Add(yes) : btns.Add(no)
                _noAction = DialogResult.No
                _defaultResult = If(defaultButton = MessageBoxDefaultButton.Button2, DialogResult.No, DialogResult.Yes)
            Else
                Dim ok As RoundButton = MakeButton("OK", DialogResult.OK, True)
                btns.Add(ok)
            End If

            Dim x As Integer = 468 - 24
            For i As Integer = btns.Count - 1 To 0 Step -1
                x -= btns(i).Width
                btns(i).Location = New Point(x, 15)
                bar.Controls.Add(btns(i))
                x -= 10
            Next
        End Sub

        Private Function MakeButton(caption As String, result As DialogResult, primary As Boolean) As RoundButton
            Dim b As New RoundButton() With {
                .Text = caption, .Kind = If(primary, ButtonKind.Blue, ButtonKind.Normal), .BoldText = primary, .Size = New Size(96, 34)
            }
            AddHandler b.Click, Sub() DialogResult = result
            Return b
        End Function

        Private Shared Function IconFor(icon As MessageBoxIcon) As Icon
            Select Case icon
                Case MessageBoxIcon.Warning : Return SystemIcons.Warning
                Case MessageBoxIcon.Error : Return SystemIcons.Error
                Case MessageBoxIcon.Question : Return SystemIcons.Question
                Case MessageBoxIcon.Information : Return SystemIcons.Information
                Case Else : Return Nothing
            End Select
        End Function

        ' Bắt phím ở mức form để nút đang có focus không nuốt phím Enter
        Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
            If keyData = Keys.Enter Then
                DialogResult = _defaultResult
                Return True
            ElseIf keyData = Keys.Escape Then
                DialogResult = _noAction
                Return True
            End If
            Return MyBase.ProcessCmdKey(msg, keyData)
        End Function
    End Class

End Namespace
