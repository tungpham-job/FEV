Imports System.Drawing
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>Cài đặt: tab Chung (số bản backup) và tab Màu code (màu cú pháp, font trong cửa sổ Compare).</summary>
    Public Class SettingsForm
        Inherits Form

        Private Const PresetVba As String = "Giống VBA Editor (mặc định)"
        Private Const PresetCustom As String = "Tùy chỉnh"
        Private Const AutoBack As String = "Theo nền khung code"

        Private ReadOnly _work As AppSettings = AppSettings.Current.Clone()
        Private _key As String = "Comment"
        Private _loading As Boolean

        Private _lblSub As Label
        Private _btnTabGeneral As RoundButton
        Private _btnTabColor As RoundButton
        Private _pageGeneral As Panel
        Private _pageColor As Panel
        Private _numKeep As NumericUpDown
        Private _dropPreset As DropBox
        Private _list As ListBox
        Private _dropFore As DropBox
        Private _dropBack As DropBox
        Private _chkBold As CheckBox
        Private _chkItalic As CheckBox
        Private _btnResetOne As RoundButton
        Private _dropFont As DropBox
        Private _dropSize As DropBox
        Private _preview As CodePreview

        Private Shared ReadOnly Names As New Dictionary(Of String, String) From {
            {"Normal", "Văn bản thường"},
            {"Keyword", "Từ khóa (Sub, If, Dim…)"},
            {"Comment", "Chú thích ( ' … )"},
            {"String", "Chuỗi ký tự ( ""…"" )"},
            {"Number", "Số"},
            {"Directive", "Chỉ thị ( #If, Attribute )"},
            {AppSettings.BackgroundKey, "Nền khung code"}
        }

        Public Sub New()
            Text = "Cài đặt"
            Icon = AppIcon.Load()
            AutoScaleMode = AutoScaleMode.None
            Font = New Font("Arial", 9.75F)
            BackColor = Palette.Bg
            ForeColor = Palette.Ink
            FormBorderStyle = FormBorderStyle.FixedDialog
            MaximizeBox = False
            MinimizeBox = False
            ShowInTaskbar = False
            StartPosition = FormStartPosition.CenterParent
            ClientSize = New Size(860, 600)

            BuildUi()
            ShowTab(True)
            _list.SelectedIndex = Array.IndexOf(AppSettings.Keys, _key)
            RefreshAll()
        End Sub

#Region "Dựng giao diện"

        Private Shared Function NewLabel(text As String, x As Integer, y As Integer, Optional color As Color = Nothing,
                                         Optional size As Single = 9.75F, Optional bold As Boolean = False) As Label
            Dim l As New Label() With {
                .Text = text, .AutoSize = True, .Location = New Point(x, y), .BackColor = Color.Transparent,
                .ForeColor = If(color.IsEmpty, Palette.Ink, color)
            }
            l.Font = New Font("Arial", size, If(bold, FontStyle.Bold, FontStyle.Regular))
            Return l
        End Function

        Private Shared Function NewButton(text As String, Optional kind As ButtonKind = ButtonKind.Normal) As RoundButton
            Dim b As New RoundButton() With {.Text = text, .Kind = kind, .BoldText = (kind = ButtonKind.Dark)}
            b.Size = b.GetPreferredSize(Size.Empty)
            Return b
        End Function

        Private Shared Function NewCard(x As Integer, y As Integer, w As Integer, h As Integer) As RoundPanel
            Return New RoundPanel() With {.Location = New Point(x, y), .Size = New Size(w, h)}
        End Function

        Private Sub BuildUi()
            Controls.Add(NewLabel("Cài đặt", 22, 18, Palette.Ink, 13.5F, True))
            _lblSub = NewLabel("", 22, 46, Palette.Muted, 9.0F)
            Controls.Add(_lblSub)

            _btnTabColor = NewButton("Màu code")
            _btnTabGeneral = NewButton("Chung")
            _btnTabColor.Location = New Point(838 - _btnTabColor.Width, 20)
            _btnTabGeneral.Location = New Point(_btnTabColor.Left - 8 - _btnTabGeneral.Width, 20)
            Controls.Add(_btnTabGeneral)
            Controls.Add(_btnTabColor)
            AddHandler _btnTabGeneral.Click, Sub() ShowTab(False)
            AddHandler _btnTabColor.Click, Sub() ShowTab(True)

            BuildGeneralPage()
            BuildColorPage()

            Dim reset As RoundButton = NewButton("Khôi phục mặc định")
            reset.Location = New Point(22, 548)
            Dim save As RoundButton = NewButton("Lưu", ButtonKind.Dark)
            Dim cancel As RoundButton = NewButton("Hủy")
            save.Width = Math.Max(save.Width, 80)
            cancel.Width = Math.Max(cancel.Width, 80)
            save.Location = New Point(838 - save.Width, 548)
            cancel.Location = New Point(save.Left - 8 - cancel.Width, 548)
            Controls.Add(reset)
            Controls.Add(cancel)
            Controls.Add(save)
            AddHandler reset.Click, Sub() ResetAll()
            AddHandler cancel.Click, Sub() DialogResult = DialogResult.Cancel
            AddHandler save.Click, Sub() SaveAndClose()
            CancelButton = Nothing
        End Sub

        Private Sub BuildGeneralPage()
            _pageGeneral = New Panel() With {.Location = New Point(0, 72), .Size = New Size(860, 460), .BackColor = Color.Transparent}
            Dim card As RoundPanel = NewCard(22, 0, 816, 112)
            card.Controls.Add(NewLabel("Số bản backup giữ lại cho mỗi thư mục code", 16, 14, Palette.Muted, 9.0F))
            _numKeep = New NumericUpDown() With {
                .Minimum = 1, .Maximum = 50, .Location = New Point(16, 38), .Width = 80, .Font = New Font("Arial", 9.75F)
            }
            card.Controls.Add(_numKeep)
            card.Controls.Add(NewLabel("Bản cũ nhất tự bị xóa khi vượt quá số này. Backup nằm trong thư mục .vbasync_backup của thư mục code.",
                                       16, 78, Palette.Muted, 9.0F))
            _pageGeneral.Controls.Add(card)
            Controls.Add(_pageGeneral)
        End Sub

        Private Sub BuildColorPage()
            _pageColor = New Panel() With {.Location = New Point(0, 72), .Size = New Size(860, 460), .BackColor = Color.Transparent}

            Dim left As RoundPanel = NewCard(22, 0, 260, 460)
            left.Controls.Add(NewLabel("Bộ màu có sẵn", 16, 10, Palette.Muted, 9.0F))
            _dropPreset = New DropBox() With {.Location = New Point(14, 30), .Size = New Size(232, 34), .Font = Font}
            left.Controls.Add(_dropPreset)
            left.Controls.Add(NewLabel("Thành phần của code", 16, 80, Palette.Muted, 9.0F))
            _list = New ListBox() With {
                .Location = New Point(14, 102), .Size = New Size(232, 7 * 30 + 2), .DrawMode = DrawMode.OwnerDrawFixed,
                .ItemHeight = 30, .BorderStyle = BorderStyle.FixedSingle, .IntegralHeight = False, .Font = Font
            }
            For Each k As String In AppSettings.Keys
                _list.Items.Add(Names(k))
            Next
            left.Controls.Add(_list)
            _pageColor.Controls.Add(left)

            Dim c1 As RoundPanel = NewCard(294, 0, 544, 124)
            c1.Controls.Add(NewLabel("Màu chữ", 16, 10, Palette.Muted, 9.0F))
            c1.Controls.Add(NewLabel("Màu nền", 282, 10, Palette.Muted, 9.0F))
            _dropFore = New DropBox() With {.Location = New Point(14, 30), .Size = New Size(248, 34), .Font = Font}
            _dropBack = New DropBox() With {.Location = New Point(282, 30), .Size = New Size(248, 34), .Font = Font}
            _chkBold = New CheckBox() With {.Text = "In đậm", .AutoSize = True, .Location = New Point(16, 82), .BackColor = Color.Transparent}
            _chkItalic = New CheckBox() With {.Text = "In nghiêng", .AutoSize = True, .Location = New Point(110, 82), .BackColor = Color.Transparent}
            _btnResetOne = NewButton("Đặt lại thành phần này")
            _btnResetOne.Height = 30
            _btnResetOne.Location = New Point(544 - 14 - _btnResetOne.Width, 78)
            c1.Controls.AddRange(New Control() {_dropFore, _dropBack, _chkBold, _chkItalic, _btnResetOne})
            _pageColor.Controls.Add(c1)

            Dim c2 As RoundPanel = NewCard(294, 136, 544, 104)
            c2.Controls.Add(NewLabel("Font chữ code", 16, 10, Palette.Muted, 9.0F))
            c2.Controls.Add(NewLabel("Cỡ chữ", 420, 10, Palette.Muted, 9.0F))
            _dropFont = New DropBox() With {.Location = New Point(14, 30), .Size = New Size(392, 34), .Font = Font}
            _dropSize = New DropBox() With {.Location = New Point(418, 30), .Size = New Size(112, 34), .Font = Font}
            c2.Controls.Add(_dropFont)
            c2.Controls.Add(_dropSize)
            c2.Controls.Add(NewLabel("Cỡ chữ cũng đổi được bằng Ctrl + cuộn chuột trong cửa sổ Compare", 16, 74, Palette.Muted, 9.0F))
            _pageColor.Controls.Add(c2)

            Dim c3 As RoundPanel = NewCard(294, 252, 544, 208)
            c3.Controls.Add(NewLabel("Xem trước", 16, 10, Palette.Muted, 9.0F))
            _preview = New CodePreview() With {.Location = New Point(14, 32), .Size = New Size(516, 162), .Settings = _work}
            c3.Controls.Add(_preview)
            _pageColor.Controls.Add(c3)
            Controls.Add(_pageColor)

            AddHandler _list.DrawItem, AddressOf DrawListItem
            AddHandler _list.SelectedIndexChanged, Sub() OnElementChanged()
            AddHandler _dropPreset.Click, Sub() ChoosePreset()
            AddHandler _dropFore.Click, Sub() ChooseFore()
            AddHandler _dropBack.Click, Sub() ChooseBack()
            AddHandler _chkBold.CheckedChanged, Sub() OnStyleFlags()
            AddHandler _chkItalic.CheckedChanged, Sub() OnStyleFlags()
            AddHandler _btnResetOne.Click, Sub() ResetOne()
            AddHandler _dropFont.Click, Sub() ChooseFont()
            AddHandler _dropSize.Click, Sub() ChooseSize()
        End Sub

        Private Sub ShowTab(color As Boolean)
            _pageColor.Visible = color
            _pageGeneral.Visible = Not color
            _btnTabColor.Kind = If(color, ButtonKind.Dark, ButtonKind.Normal)
            _btnTabGeneral.Kind = If(color, ButtonKind.Normal, ButtonKind.Dark)
            _btnTabColor.BoldText = color
            _btnTabGeneral.BoldText = Not color
            _lblSub.Text = If(color, "Màu trình bày code trong cửa sổ Compare", "Tùy chọn chung")
        End Sub

#End Region

#Region "Hiển thị giá trị"

        Private Sub DrawListItem(sender As Object, e As DrawItemEventArgs)
            If e.Index < 0 Then Return
            Dim key As String = AppSettings.Keys(e.Index)
            Dim sel As Boolean = (e.State And DrawItemState.Selected) = DrawItemState.Selected
            Dim g As Graphics = e.Graphics
            Using b As New SolidBrush(If(sel, ColorTranslator.FromHtml("#E3F0EA"), Color.White))
                g.FillRectangle(b, e.Bounds)
            End Using
            Using p As New Pen(Palette.RowLine)
                g.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1)
            End Using
            Dim st As TokenStyle = _work.Styles(key)
            Dim shown As Color = If(key = AppSettings.BackgroundKey, AppSettings.ParseColor(st.Back, Color.White), AppSettings.ParseColor(st.Fore, Color.Black))
            Dim sy As Integer = e.Bounds.Top + (e.Bounds.Height - 16) \ 2
            Using b As New SolidBrush(shown)
                g.FillRectangle(b, e.Bounds.Left + 10, sy, 16, 16)
            End Using
            Using p As New Pen(Palette.BtnBorder)
                g.DrawRectangle(p, e.Bounds.Left + 10, sy, 15, 15)
            End Using
            Using f As New Font("Arial", 9.75F, If(sel, FontStyle.Bold, FontStyle.Regular))
                TextRenderer.DrawText(g, Names(key), f, New Rectangle(e.Bounds.Left + 34, e.Bounds.Top, e.Bounds.Width - 38, e.Bounds.Height), Palette.Ink,
                                      TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis)
            End Using
        End Sub

        Private Sub RefreshAll()
            _loading = True
            _numKeep.Value = _work.BackupKeep
            _dropPreset.Text = If(_work.IsDefaultStyles(), PresetVba, PresetCustom)
            _dropFont.Text = _work.FontName
            _dropSize.Text = CInt(Math.Round(_work.FontSize)).ToString()
            RefreshElement()
            _list.Invalidate()
            _preview.Invalidate()
            _loading = False
        End Sub

        Private Sub RefreshElement()
            Dim st As TokenStyle = _work.Styles(_key)
            Dim isBg As Boolean = (_key = AppSettings.BackgroundKey)
            Dim fore As Color = AppSettings.ParseColor(st.Fore, Color.Black)
            _dropFore.Enabled = Not isBg
            _dropFore.Swatch = If(isBg, Color.Empty, fore)
            _dropFore.Text = If(isBg, "Không áp dụng", AppSettings.ToHex(fore))
            If isBg Then
                Dim bg As Color = AppSettings.ParseColor(st.Back, Color.White)
                _dropBack.Swatch = bg
                _dropBack.Text = AppSettings.ToHex(bg)
            ElseIf String.IsNullOrEmpty(st.Back) Then
                _dropBack.Swatch = Color.Empty
                _dropBack.Text = AutoBack
            Else
                Dim bc As Color = AppSettings.ParseColor(st.Back, Color.White)
                _dropBack.Swatch = bc
                _dropBack.Text = AppSettings.ToHex(bc)
            End If
            _chkBold.Enabled = Not isBg
            _chkItalic.Enabled = Not isBg
            _chkBold.Checked = st.Bold
            _chkItalic.Checked = st.Italic
        End Sub

#End Region

#Region "Thao tác"

        Private Sub OnElementChanged()
            If _list.SelectedIndex < 0 Then Return
            _key = AppSettings.Keys(_list.SelectedIndex)
            _loading = True
            RefreshElement()
            _loading = False
        End Sub

        Private Function PickColor(current As Color, ByRef result As Color) As Boolean
            Using dlg As New ColorDialog() With {.Color = current, .FullOpen = True, .AnyColor = True}
                If dlg.ShowDialog(Me) <> DialogResult.OK Then Return False
                result = dlg.Color
                Return True
            End Using
        End Function

        Private Sub ChooseFore()
            Dim st As TokenStyle = _work.Styles(_key)
            Dim c As Color
            If PickColor(AppSettings.ParseColor(st.Fore, Color.Black), c) Then
                st.Fore = AppSettings.ToHex(c)
                RefreshAll()
            End If
        End Sub

        Private Sub ChooseBack()
            Dim st As TokenStyle = _work.Styles(_key)
            Dim isBg As Boolean = (_key = AppSettings.BackgroundKey)
            Dim menu As New ContextMenuStrip() With {.Font = Font}
            If Not isBg Then
                menu.Items.Add(AutoBack, Nothing, Sub()
                                                      st.Back = ""
                                                      RefreshAll()
                                                  End Sub)
            Else
                menu.Items.Add("Trắng (mặc định)", Nothing, Sub()
                                                                st.Back = "#FFFFFF"
                                                                RefreshAll()
                                                            End Sub)
            End If
            menu.Items.Add("Chọn màu...", Nothing, Sub()
                                                       Dim c As Color
                                                       If PickColor(AppSettings.ParseColor(st.Back, Color.White), c) Then
                                                           st.Back = AppSettings.ToHex(c)
                                                           RefreshAll()
                                                       End If
                                                   End Sub)
            menu.Show(_dropBack, New Point(0, _dropBack.Height + 2))
        End Sub

        Private Sub OnStyleFlags()
            If _loading Then Return
            Dim st As TokenStyle = _work.Styles(_key)
            st.Bold = _chkBold.Checked
            st.Italic = _chkItalic.Checked
            _preview.Invalidate()
        End Sub

        Private Sub ResetOne()
            _work.Styles(_key) = AppSettings.DefaultStyle(_key)
            RefreshAll()
        End Sub

        Private Sub ChoosePreset()
            Dim menu As New ContextMenuStrip() With {.Font = Font}
            menu.Items.Add(PresetVba, Nothing, Sub()
                                                   _work.ResetStyles()
                                                   RefreshAll()
                                               End Sub)
            menu.Show(_dropPreset, New Point(0, _dropPreset.Height + 2))
        End Sub

        Private Sub ChooseFont()
            Dim installed As New HashSet(Of String)(FontFamily.Families.Select(Function(f) f.Name), StringComparer.OrdinalIgnoreCase)
            Dim names As New List(Of String)
            For Each n As String In {"Consolas", "Cascadia Mono", "Cascadia Code", "Courier New", "Lucida Console", "MS Gothic", "BIZ UDGothic", "Source Code Pro", "JetBrains Mono"}
                If installed.Contains(n) Then names.Add(n)
            Next
            If Not names.Contains(_work.FontName, StringComparer.OrdinalIgnoreCase) Then names.Insert(0, _work.FontName)
            Dim menu As New ContextMenuStrip() With {.Font = Font}
            For Each n As String In names
                Dim pick As String = n
                menu.Items.Add(pick, Nothing, Sub()
                                                  _work.FontName = pick
                                                  RefreshAll()
                                              End Sub)
            Next
            menu.Show(_dropFont, New Point(0, _dropFont.Height + 2))
        End Sub

        Private Sub ChooseSize()
            Dim menu As New ContextMenuStrip() With {.Font = Font}
            For Each n As Integer In {8, 9, 10, 11, 12, 14, 16, 18, 20}
                Dim pick As Integer = n
                menu.Items.Add(pick.ToString(), Nothing, Sub()
                                                             _work.FontSize = pick
                                                             RefreshAll()
                                                         End Sub)
            Next
            menu.Show(_dropSize, New Point(0, _dropSize.Height + 2))
        End Sub

        Private Sub ResetAll()
            If MessageDialog.Show(Me, "Đưa mọi cài đặt (màu code, font, số bản backup) về mặc định?" & vbCrLf &
                                  "Thay đổi chỉ có hiệu lực sau khi bấm Lưu.", "Khôi phục mặc định",
                                  MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return
            _work.ResetAll()
            RefreshAll()
        End Sub

        Private Sub SaveAndClose()
            _work.BackupKeep = CInt(_numKeep.Value)
            AppSettings.Current = _work
            _work.Save()
            AppData.Log("Đã lưu cài đặt")
            DialogResult = DialogResult.OK
        End Sub

#End Region

    End Class

End Namespace
