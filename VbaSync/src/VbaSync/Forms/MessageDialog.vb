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
        Private _noteBox As TextBox
        Private _chk As CheckBox

        Public Overloads Shared Function Show(owner As IWin32Window, text As String, caption As String,
                                    Optional buttons As MessageBoxButtons = MessageBoxButtons.OK,
                                    Optional icon As MessageBoxIcon = MessageBoxIcon.None,
                                    Optional defaultButton As MessageBoxDefaultButton = MessageBoxDefaultButton.Button1) As DialogResult
            Using dlg As New MessageDialog(Loc.T(text), Loc.T(caption), buttons, icon, defaultButton)
                Return dlg.ShowDialog(owner)
            End Using
        End Function

        ''' <summary>Hộp thoại Có/Không kèm một ô nhập ghi chú (một dòng, tùy chọn) và dòng câu hỏi dưới ô đó. Chỉ lấy ghi chú khi bấm Có.</summary>
        Public Shared Function ShowWithNote(owner As IWin32Window, text As String, caption As String, noteLabel As String,
                                            footer As String, icon As MessageBoxIcon, ByRef note As String) As DialogResult
            Using dlg As New MessageDialog(Loc.T(text), Loc.T(caption), MessageBoxButtons.YesNo, icon, MessageBoxDefaultButton.Button2,
                                           Loc.T(noteLabel), Loc.T(footer))
                Dim r As DialogResult = dlg.ShowDialog(owner)
                If r = DialogResult.Yes Then note = dlg._noteBox.Text.Replace(vbCr, " ").Replace(vbLf, " ").Trim()
                Return r
            End Using
        End Function

        ''' <summary>Hộp thoại Có/Không kèm một ô tick (mặc định bỏ tick). Giá trị ô tick chỉ lấy khi bấm Có.</summary>
        Public Shared Function ShowWithCheck(owner As IWin32Window, text As String, caption As String, checkLabel As String,
                                             icon As MessageBoxIcon, ByRef checked As Boolean) As DialogResult
            Using dlg As New MessageDialog(Loc.T(text), Loc.T(caption), MessageBoxButtons.YesNo, icon, MessageBoxDefaultButton.Button1,
                                           Nothing, Nothing, Loc.T(checkLabel))
                Dim r As DialogResult = dlg.ShowDialog(owner)
                If r = DialogResult.Yes Then checked = dlg._chk.Checked
                Return r
            End Using
        End Function

        Private Sub New(text As String, caption As String, buttons As MessageBoxButtons,
                        icon As MessageBoxIcon, defaultButton As MessageBoxDefaultButton,
                        Optional noteLabel As String = Nothing, Optional footer As String = Nothing,
                        Optional checkLabel As String = Nothing)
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

            Dim contentBottom As Integer = 24 + visibleHeight
            If noteLabel IsNot Nothing Then
                Dim w As Integer = 468 - textLeft - 24
                Dim lblNote As New Label() With {
                    .Text = noteLabel, .AutoSize = True, .Location = New Point(textLeft, contentBottom + 14),
                    .Font = New Font(Loc.FontName, 9.75F, FontStyle.Bold), .BackColor = Palette.Surface
                }
                _noteBox = New TextBox() With {
                    .Location = New Point(6, 5), .Width = w - 12, .MaxLength = 200,
                    .BackColor = If(Palette.IsDark, Palette.Bg, Palette.Surface), .ForeColor = Palette.Ink, .BorderStyle = BorderStyle.None
                }
                ' Khung viền vẽ bằng màu viền của các ô nhập khác (viền hệ thống của TextBox lệch tông ở tone Tối)
                Dim noteFrame As New Panel() With {
                    .Location = New Point(textLeft, contentBottom + 38), .Size = New Size(w, _noteBox.Height + 10),
                    .BackColor = Palette.BtnBorder, .Padding = New Padding(1)
                }
                Dim noteInner As New Panel() With {.Dock = DockStyle.Fill, .BackColor = _noteBox.BackColor}
                noteInner.Controls.Add(_noteBox)
                noteFrame.Controls.Add(noteInner)
                Dim lblFooter As New Label() With {
                    .Text = footer, .AutoSize = True, .Location = New Point(textLeft, contentBottom + 74), .BackColor = Palette.Surface
                }
                Controls.AddRange(New Control() {lblNote, noteFrame, lblFooter})
                contentBottom += 74 + 22
            End If
            If checkLabel IsNot Nothing Then
                _chk = New CheckBox() With {
                    .Text = checkLabel, .AutoSize = True, .Location = New Point(textLeft, contentBottom + 14), .BackColor = Palette.Surface
                }
                Controls.Add(_chk)
                contentBottom += 14 + 24
            End If
            Dim barTop As Integer = contentBottom + 24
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
                .Text = caption, .Kind = If(primary, ButtonKind.Green, ButtonKind.Normal), .BoldText = primary, .Size = New Size(96, 34)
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
                ' Đang gõ ghi chú thì Enter không được chốt hộp thoại
                If _noteBox IsNot Nothing AndAlso _noteBox.Focused Then Return True
                ' Tab sang nút "Không" rồi Enter thì chọn nút đang focus, không phải nút mặc định
                Dim focused As RoundButton = TryCast(ActiveControl, RoundButton)
                If focused IsNot Nothing Then
                    focused.PerformClick()
                    Return True
                End If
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
