Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>Cài đặt: tab Chung (số bản backup) và tab Giao diện code (màu cú pháp, font trong cửa sổ Compare).</summary>
    Public Class SettingsForm
        Inherits Form

        Private Const PresetCustom As String = "Tùy chỉnh"
        Private Const AutoBack As String = "Theo nền khung code"

        Private ReadOnly _work As AppSettings = AppSettings.Current.Clone()
        Private _key As String = "Comment"
        Private _loading As Boolean

        Private _lblSub As Label
        Private ReadOnly _tips As New ToolTip()
        Private _panel As RoundPanel
        Private _btnTabGeneral As SideTab
        Private _btnTabColor As SideTab
        Private _toneLight As IconToggle
        Private _toneDark As IconToggle
        Private _langVn As IconToggle
        Private _langJa As IconToggle
        Private _pageGeneral As Panel
        Private _pageColor As Panel
        Private _numKeep As NumericUpDown
        Private _numRecent As NumericUpDown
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
            Text = "Setting"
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
            ClientSize = New Size(888, 600)

            BuildUi()
            Loc.Apply(Me)
            Palette.Skin(Me)
            ShowTab(False)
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
            l.Font = New Font(Loc.FontName, size, If(bold, FontStyle.Bold, FontStyle.Regular))
            Return l
        End Function

        Private Shared Function NewButton(text As String, Optional kind As ButtonKind = ButtonKind.Normal) As RoundButton
            Dim b As New RoundButton() With {.Text = text, .Kind = kind, .BoldText = (kind = ButtonKind.Dark)}
            b.Size = b.GetPreferredSize(Size.Empty)
            Return b
        End Function

        Private Sub BuildUi()
            Controls.Add(NewLabel("Cài đặt", 22, 18, Palette.Ink, 13.5F, True))
            _lblSub = NewLabel("", 22, 46, Palette.Muted, 9.0F)
            Controls.Add(_lblSub)

            _panel = New RoundPanel() With {.Location = New Point(171, 72), .Size = New Size(696, 460)}
            Controls.Add(_panel)
            _btnTabGeneral = New SideTab("Chung") With {.Bounds = New Rectangle(22, 82, 150, 40)}
            _btnTabColor = New SideTab("Giao diện code") With {.Bounds = New Rectangle(22, 124, 150, 40)}
            Controls.Add(_btnTabGeneral)
            Controls.Add(_btnTabColor)
            _btnTabGeneral.BringToFront()
            _btnTabColor.BringToFront()
            AddHandler _btnTabGeneral.Click, Sub() ShowTab(False)
            AddHandler _btnTabColor.Click, Sub() ShowTab(True)

            ' Phiên bản ở cuối cột tab, hiện ở mọi tab
            Controls.Add(NewLabel("VbaSync", 26, 478, Palette.Muted, 9.0F, True))
            Controls.Add(NewLabel(Loc.T("Phiên bản") & " " & AppInfo.VersionText(), 26, 497, Palette.Muted, 9.0F))
            Controls.Add(NewLabel("Build " & AppInfo.BuildDateText(), 26, 515, Palette.Muted, 9.0F))

            BuildGeneralPage()
            BuildColorPage()

            Dim reset As RoundButton = NewButton("Khôi phục mặc định")
            reset.Location = New Point(22, 548)
            Dim save As RoundButton = NewButton("Lưu", ButtonKind.Dark)
            Dim cancel As RoundButton = NewButton("Hủy")
            save.Width = Math.Max(save.Width, 80)
            cancel.Width = Math.Max(cancel.Width, 80)
            save.Location = New Point(866 - save.Width, 548)
            cancel.Location = New Point(save.Left - 8 - cancel.Width, 548)
            Controls.Add(reset)
            Controls.Add(cancel)
            Controls.Add(save)
            AddHandler reset.Click, Sub() ResetAll()
            AddHandler cancel.Click, Sub() DialogResult = DialogResult.Cancel
            AddHandler save.Click, Sub() SaveAndClose()
            CancelButton = Nothing
        End Sub

        Private Function AddRow(y As Integer, title As String, last As Boolean) As Integer
            _pageGeneral.Controls.Add(NewLabel(title, 16, y + 30, Palette.Ink, 10.5F, True))
            If Not last Then
                _pageGeneral.Controls.Add(New Panel() With {.Location = New Point(16, y + 77), .Size = New Size(664, 1), .BackColor = Palette.RowLine})
            End If
            Return y + 78
        End Function

        Private Function NewToggle(kind As ToggleKind, x As Integer, y As Integer, tip As String) As IconToggle
            Dim t As New IconToggle(kind) With {.Location = New Point(x, y), .Size = New Size(54, 38)}
            _tips.SetToolTip(t, Loc.T(tip))
            _pageGeneral.Controls.Add(t)
            Return t
        End Function

        Private Const ControlX As Integer = 216

        Private Function NewNumberBox(box As Panel) As NumericUpDown
            Dim n As New NumericUpDown() With {.Minimum = 1, .Maximum = 50, .BorderStyle = BorderStyle.None, .Font = New Font(Loc.FontName, 10.5F), .Width = 100,
                .BackColor = Palette.Surface, .ForeColor = Palette.Ink}
            n.Location = New Point(8, (box.Height - n.Height) \ 2)
            box.Controls.Add(n)
            Return n
        End Function

        Private Sub PaintNumberBox(sender As Object, e As PaintEventArgs)
            Dim box As Panel = DirectCast(sender, Panel)
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias
            Using path As GraphicsPath = Palette.RoundRect(New Rectangle(0, 0, box.Width - 1, box.Height - 1), 6)
                Using b As New SolidBrush(Palette.Surface)
                    e.Graphics.FillPath(b, path)
                End Using
                Using pn As New Pen(Palette.BtnBorder)
                    e.Graphics.DrawPath(pn, path)
                End Using
            End Using
        End Sub

        Private Sub BuildGeneralPage()
            _pageGeneral = New Panel() With {.Dock = DockStyle.Fill, .BackColor = Color.Transparent}
            Dim y As Integer = 8
            Dim ty As Integer
            ty = y + 20
            y = AddRow(y, "Tone màu ứng dụng", False)
            _toneLight = NewToggle(ToggleKind.Sun, ControlX, ty, "Sáng")
            _toneDark = NewToggle(ToggleKind.Moon, ControlX + 62, ty, "Tối")
            ty = y + 20
            y = AddRow(y, "Ngôn ngữ ứng dụng", False)
            _langVn = NewToggle(ToggleKind.FlagVn, ControlX, ty, "Tiếng Việt")
            _langJa = NewToggle(ToggleKind.FlagJp, ControlX + 62, ty, "日本語")
            ty = y + 20
            y = AddRow(y, "Số bản backup giữ lại", False)
            ' Khung 116x38 (bằng hai nút cờ); ô số không viền nằm giữa khung
            Dim box As New Panel() With {.Location = New Point(ControlX, ty), .Size = New Size(116, 38), .BackColor = Color.Transparent}
            AddHandler box.Paint, Sub(s, e)
                                      e.Graphics.SmoothingMode = SmoothingMode.AntiAlias
                                      Using path As GraphicsPath = Palette.RoundRect(New Rectangle(0, 0, box.Width - 1, box.Height - 1), 6)
                                          Using b As New SolidBrush(Palette.Surface)
                                              e.Graphics.FillPath(b, path)
                                          End Using
                                          Using pn As New Pen(Palette.BtnBorder)
                                              e.Graphics.DrawPath(pn, path)
                                          End Using
                                      End Using
                                  End Sub
            _numKeep = NewNumberBox(box)
            _pageGeneral.Controls.Add(box)
            ty = y + 20
            y = AddRow(y, "Lịch sử file gần đây (tối đa)", True)
            Dim box2 As New Panel() With {.Location = New Point(ControlX, ty), .Size = New Size(116, 38), .BackColor = Color.Transparent}
            AddHandler box2.Paint, AddressOf PaintNumberBox
            _numRecent = NewNumberBox(box2)
            _pageGeneral.Controls.Add(box2)
            _panel.Controls.Add(_pageGeneral)

            AddHandler _toneLight.Click, Sub()
                                             _work.Theme = "Light"
                                             RefreshAll()
                                         End Sub
            AddHandler _toneDark.Click, Sub()
                                            _work.Theme = "Dark"
                                            RefreshAll()
                                        End Sub
            AddHandler _langVn.Click, Sub()
                                          _work.Language = "vi"
                                          RefreshAll()
                                      End Sub
            AddHandler _langJa.Click, Sub()
                                          _work.Language = "ja"
                                          RefreshAll()
                                      End Sub
        End Sub

        Private Sub BuildColorPage()
            _pageColor = New Panel() With {.Dock = DockStyle.Fill, .BackColor = Color.Transparent}

            _pageColor.Controls.Add(NewLabel("Bộ màu có sẵn", 16, 12, Palette.Muted, 9.0F))
            _dropPreset = New DropBox() With {.Location = New Point(16, 32), .Size = New Size(212, 34), .Font = Font}
            _pageColor.Controls.Add(_dropPreset)
            _pageColor.Controls.Add(NewLabel("Thành phần của code", 16, 82, Palette.Muted, 9.0F))
            _list = New ListBox() With {
                .Location = New Point(16, 104), .Size = New Size(212, 7 * 32 + 2), .DrawMode = DrawMode.OwnerDrawFixed,
                .ItemHeight = 32, .BorderStyle = BorderStyle.FixedSingle, .IntegralHeight = False, .Font = Font,
                .BackColor = Palette.Surface
            }
            For Each k As String In AppSettings.Keys
                _list.Items.Add(Names(k))
            Next
            _pageColor.Controls.Add(_list)

            _pageColor.Controls.Add(NewLabel("Màu chữ", 246, 12, Palette.Muted, 9.0F))
            _pageColor.Controls.Add(NewLabel("Màu nền", 466, 12, Palette.Muted, 9.0F))
            _dropFore = New DropBox() With {.Location = New Point(246, 32), .Size = New Size(208, 34), .Font = Font}
            _dropBack = New DropBox() With {.Location = New Point(466, 32), .Size = New Size(214, 34), .Font = Font}
            _chkBold = New CheckBox() With {.Text = "In đậm", .AutoSize = True, .Location = New Point(246, 84), .BackColor = Color.Transparent}
            _chkItalic = New CheckBox() With {.Text = "In nghiêng", .AutoSize = True, .Location = New Point(340, 84), .BackColor = Color.Transparent}
            _btnResetOne = NewButton("Đặt lại thành phần này")
            _btnResetOne.Height = 30
            _btnResetOne.Location = New Point(680 - _btnResetOne.Width, 80)
            _pageColor.Controls.AddRange(New Control() {_dropFore, _dropBack, _chkBold, _chkItalic, _btnResetOne})

            _pageColor.Controls.Add(NewLabel("Font chữ code", 246, 126, Palette.Muted, 9.0F))
            _pageColor.Controls.Add(NewLabel("Cỡ chữ", 574, 126, Palette.Muted, 9.0F))
            _dropFont = New DropBox() With {.Location = New Point(246, 146), .Size = New Size(316, 34), .Font = Font}
            _dropSize = New DropBox() With {.Location = New Point(574, 146), .Size = New Size(106, 34), .Font = Font}
            _pageColor.Controls.Add(_dropFont)
            _pageColor.Controls.Add(_dropSize)
            _pageColor.Controls.Add(NewLabel("Xem trước", 246, 194, Palette.Muted, 9.0F))
            _preview = New CodePreview() With {.Location = New Point(246, 214), .Size = New Size(434, 230), .Settings = _work}
            _pageColor.Controls.Add(_preview)
            _panel.Controls.Add(_pageColor)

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
            _btnTabColor.Selected = color
            _btnTabGeneral.Selected = Not color
            _lblSub.Text = Loc.T(If(color, "Màu trình bày code trong cửa sổ Compare", "Tùy chọn chung"))
        End Sub

#End Region

#Region "Hiển thị giá trị"

        Private Sub DrawListItem(sender As Object, e As DrawItemEventArgs)
            If e.Index < 0 Then Return
            Dim key As String = AppSettings.Keys(e.Index)
            Dim sel As Boolean = (e.State And DrawItemState.Selected) = DrawItemState.Selected
            Dim g As Graphics = e.Graphics
            Using b As New SolidBrush(If(sel, Palette.ListSelect, Palette.Surface))
                g.FillRectangle(b, e.Bounds)
            End Using
            Using p As New Pen(Palette.RowLine)
                g.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1)
            End Using
            Dim st As TokenStyle = _work.ActiveStyles(key)
            Dim shown As Color = If(key = AppSettings.BackgroundKey, AppSettings.ParseColor(st.Back, Color.White), AppSettings.ParseColor(st.Fore, Color.Black))
            Dim sy As Integer = e.Bounds.Top + (e.Bounds.Height - 16) \ 2
            Using b As New SolidBrush(shown)
                g.FillRectangle(b, e.Bounds.Left + 10, sy, 16, 16)
            End Using
            Using p As New Pen(Palette.BtnBorder)
                g.DrawRectangle(p, e.Bounds.Left + 10, sy, 15, 15)
            End Using
            Using f As New Font(Loc.FontName, 9.75F, If(sel, FontStyle.Bold, FontStyle.Regular))
                TextRenderer.DrawText(g, Loc.T(Names(key)), f, New Rectangle(e.Bounds.Left + 34, e.Bounds.Top, e.Bounds.Width - 38, e.Bounds.Height), Palette.Ink,
                                      TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis)
            End Using
        End Sub

        Private Sub RefreshAll()
            _loading = True
            _numKeep.Value = _work.BackupKeep
            _numRecent.Value = _work.RecentKeep
            _toneLight.Selected = (_work.Theme <> "Dark")
            _toneDark.Selected = (_work.Theme = "Dark")
            _langVn.Selected = (_work.Language <> "ja")
            _langJa.Selected = (_work.Language = "ja")
            _dropPreset.Text = If(_work.CurrentPresetName(), PresetCustom)
            _dropFont.Text = _work.FontName
            _dropSize.Text = CInt(Math.Round(_work.FontSize)).ToString()
            RefreshElement()
            _list.Invalidate()
            _preview.Invalidate()
            _loading = False
        End Sub

        Private Sub RefreshElement()
            Dim st As TokenStyle = _work.ActiveStyles(_key)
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
            Dim st As TokenStyle = _work.ActiveStyles(_key)
            Dim c As Color
            If PickColor(AppSettings.ParseColor(st.Fore, Color.Black), c) Then
                st.Fore = AppSettings.ToHex(c)
                RefreshAll()
            End If
        End Sub

        Private Sub ChooseBack()
            Dim st As TokenStyle = _work.ActiveStyles(_key)
            Dim isBg As Boolean = (_key = AppSettings.BackgroundKey)
            Dim menu As New ContextMenuStrip() With {.Font = Font}
            Palette.SkinMenu(menu)
            If Not isBg Then
                menu.Items.Add(Loc.T(AutoBack), Nothing, Sub()
                                                      st.Back = ""
                                                      RefreshAll()
                                                  End Sub)
            Else
                menu.Items.Add(Loc.T("Trắng (mặc định)"), Nothing, Sub()
                                                                st.Back = "#FFFFFF"
                                                                RefreshAll()
                                                            End Sub)
            End If
            menu.Items.Add(Loc.T("Chọn màu..."), Nothing, Sub()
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
            Dim st As TokenStyle = _work.ActiveStyles(_key)
            st.Bold = _chkBold.Checked
            st.Italic = _chkItalic.Checked
            _preview.Invalidate()
        End Sub

        Private Sub ResetOne()
            _work.ActiveStyles(_key) = _work.DefaultStyle(_key)
            RefreshAll()
        End Sub

        Private Sub ChoosePreset()
            Dim menu As New ContextMenuStrip() With {.Font = Font}
            Palette.SkinMenu(menu)
            For Each name As String In AppSettings.PresetNames(_work.IsDark)
                Dim pick As String = name
                menu.Items.Add(Loc.T(pick), Nothing, Sub()
                                                         _work.ApplyPreset(pick)
                                                         RefreshAll()
                                                     End Sub)
            Next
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
            Palette.SkinMenu(menu)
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
            Palette.SkinMenu(menu)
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
            If MessageDialog.Show(Me, "Đưa mọi cài đặt (tone màu, ngôn ngữ, màu code, font, số bản backup, lịch sử gần đây) về mặc định?" & vbCrLf &
                                  "Thay đổi chỉ có hiệu lực sau khi bấm Lưu.", "Khôi phục mặc định",
                                  MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return
            _work.ResetAll()
            RefreshAll()
        End Sub

        Private Sub SaveAndClose()
            _work.BackupKeep = CInt(_numKeep.Value)
            _work.RecentKeep = CInt(_numRecent.Value)
            AppSettings.Current = _work
            _work.Save()
            AppData.Log("Đã lưu cài đặt")
            DialogResult = DialogResult.OK
        End Sub

#End Region

    End Class

    Friend Enum ToggleKind
        Sun
        Moon
        FlagVn
        FlagJp
    End Enum

    ''' <summary>Nút vuông bo góc chứa icon hoặc cờ, dùng để chọn một trong hai giá trị.</summary>
    Friend Class IconToggle
        Inherits Control

        Private ReadOnly _kind As ToggleKind
        Private _selected As Boolean
        Private _hover As Boolean

        Public Sub New(kind As ToggleKind)
            _kind = kind
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                     ControlStyles.ResizeRedraw Or ControlStyles.SupportsTransparentBackColor, True)
            BackColor = Color.Transparent
            Cursor = Cursors.Hand
        End Sub

        Public Property Selected As Boolean
            Get
                Return _selected
            End Get
            Set(value As Boolean)
                _selected = value
                Invalidate()
            End Set
        End Property

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.SmoothingMode = SmoothingMode.AntiAlias
            Dim outer As New Rectangle(0, 0, Width - 1, Height - 1)
            If _selected Then
                Using p As New Pen(Palette.SelGlow, 4)
                    Using path As GraphicsPath = Palette.RoundRect(New Rectangle(2, 2, Width - 5, Height - 5), 6)
                        g.DrawPath(p, path)
                    End Using
                End Using
            End If
            Dim r As Rectangle = Rectangle.Inflate(outer, -2, -2)
            Using path As GraphicsPath = Palette.RoundRect(r, 6)
                Using b As New SolidBrush(If(_hover, Palette.BtnHover, Palette.BtnBack))
                    g.FillPath(b, path)
                End Using
                Using p As New Pen(If(_selected, Palette.Dark, Palette.BtnBorder), 2)
                    g.DrawPath(p, path)
                End Using
            End Using

            Dim cx As Integer = Width \ 2, cy As Integer = Height \ 2
            Select Case _kind
                Case ToggleKind.Sun, ToggleKind.Moon
                    Using f As New Font("Segoe UI Symbol", 14.0F)
                        TextRenderer.DrawText(g, If(_kind = ToggleKind.Sun, ChrW(&H2600), ChrW(&H263E)), f, ClientRectangle,
                                              If(_selected, Palette.Dark, Palette.Muted),
                                              TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                    End Using
                Case ToggleKind.FlagVn
                    Dim fr As New Rectangle(cx - 18, cy - 12, 36, 24)
                    Using b As New SolidBrush(ColorTranslator.FromHtml("#DA251D"))
                        g.FillRectangle(b, fr)
                    End Using
                    Using f As New Font("Segoe UI Symbol", 11.0F)
                        TextRenderer.DrawText(g, ChrW(&H2605), f, fr, ColorTranslator.FromHtml("#FFDE00"),
                                              TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                    End Using
                Case ToggleKind.FlagJp
                    Dim fr As New Rectangle(cx - 18, cy - 12, 36, 24)
                    g.FillRectangle(Brushes.White, fr)
                    Using b As New SolidBrush(ColorTranslator.FromHtml("#BC002D"))
                        g.FillEllipse(b, cx - 7, cy - 7, 14, 14)
                    End Using
                    Using p As New Pen(Palette.BtnBorder)
                        g.DrawRectangle(p, fr.X, fr.Y, fr.Width - 1, fr.Height - 1)
                    End Using
            End Select
        End Sub

        Protected Overrides Sub OnMouseEnter(e As EventArgs)
            _hover = True : Invalidate() : MyBase.OnMouseEnter(e)
        End Sub

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            _hover = False : Invalidate() : MyBase.OnMouseLeave(e)
        End Sub
    End Class

    ''' <summary>Tab dọc bên trái; tab đang chọn nối liền với khung nội dung bên phải.</summary>
    Friend Class SideTab
        Inherits Control

        Private _selected As Boolean
        Private _hover As Boolean

        Public Sub New(caption As String)
            Text = caption
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                     ControlStyles.ResizeRedraw Or ControlStyles.SupportsTransparentBackColor, True)
            BackColor = Color.Transparent
            Cursor = Cursors.Hand
        End Sub

        Public Property Selected As Boolean
            Get
                Return _selected
            End Get
            Set(value As Boolean)
                _selected = value
                Invalidate()
            End Set
        End Property

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.SmoothingMode = SmoothingMode.AntiAlias
            If _selected Then
                ' Vẽ rộng quá mép phải rồi cắt, để không có viền phải và che viền trái của khung nội dung
                g.SetClip(New Rectangle(0, 0, Width, Height))
                Using path As GraphicsPath = Palette.RoundRect(New Rectangle(0, 0, Width + 20, Height - 1), 8)
                    Using sb As New SolidBrush(Palette.Surface)
                        g.FillPath(sb, path)
                    End Using
                    Using p As New Pen(Palette.Line)
                        g.DrawPath(p, path)
                    End Using
                End Using
                g.ResetClip()
            ElseIf _hover Then
                Using path As GraphicsPath = Palette.RoundRect(New Rectangle(0, 0, Width - 6, Height - 1), 8)
                    Using b As New SolidBrush(Palette.TabHover)
                        g.FillPath(b, path)
                    End Using
                End Using
            End If
            Using f As New Font(Loc.FontName, 9.75F, If(_selected, FontStyle.Bold, FontStyle.Regular))
                TextRenderer.DrawText(g, Loc.T(Text), f, New Rectangle(14, 0, Width - 20, Height), If(_selected, Palette.Ink, Palette.Muted),
                                      TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
            End Using
        End Sub

        Protected Overrides Sub OnMouseEnter(e As EventArgs)
            _hover = True : Invalidate() : MyBase.OnMouseEnter(e)
        End Sub

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            _hover = False : Invalidate() : MyBase.OnMouseLeave(e)
        End Sub
    End Class
End Namespace
