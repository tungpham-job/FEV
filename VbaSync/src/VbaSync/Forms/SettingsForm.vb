Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>Cài đặt: tab Chung (số bản backup), tab Giao diện code (màu cú pháp, font trong cửa sổ Compare) và tab Giới thiệu (phiên bản, cập nhật, hướng dẫn).</summary>
    Public Class SettingsForm
        Inherits Form

        Private Const PresetCustom As String = "Tùy chỉnh"
        Private Const AutoBack As String = "Theo nền khung code"

        Private ReadOnly _work As AppSettings = AppSettings.Current.Clone()
        Private _key As String = "Comment"
        Private _loading As Boolean
        ' Bộ màu gốc của mỗi tone (chụp lúc mở nếu đang khớp một bộ có sẵn, và mỗi khi áp một bộ màu) để Đặt lại thành phần quay về đó
        Private ReadOnly _baseStyles As New Dictionary(Of Boolean, Dictionary(Of String, TokenStyle))

        Private _lblSub As Label
        Private ReadOnly _tips As ToolTip = NewTip()

        Private Shared Function NewTip() As ToolTip
            Dim t As New ToolTip()
            TipFont.Apply(t)
            Return t
        End Function
        Private _panel As RoundPanel
        Private _btnTabGeneral As SideTab
        Private _btnTabColor As SideTab
        Private _btnTabAbout As SideTab
        Private _pageAbout As Panel
        Private _toneLight As IconToggle
        Private _toneDark As IconToggle
        Private _langVn As IconToggle
        Private _langJa As IconToggle
        Private _pageGeneral As Panel
        Private _pageColor As Panel
        Private _numKeep As NumericUpDown
        Private _numRecent As NumericUpDown
        Private _numLog As NumericUpDown
        Private _numContext As NumericUpDown
        Private _chkSkipCompare As CheckBox
        Private _btnOpenLog As RoundButton
        Private _btnExportTheme As RoundButton
        Private _btnImportTheme As RoundButton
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
            ClientSize = New Size(888, 660)

            BuildUi()
            Loc.Apply(Me)
            Palette.Skin(Me)
            ShowTab(_btnTabGeneral)
            _list.SelectedIndex = Array.IndexOf(AppSettings.Keys, _key)
            If _work.CurrentPresetName() IsNot Nothing Then RememberBase()
            RefreshAll()
        End Sub

        ''' <summary>Ghi nhớ màu hiện tại của tone đang chọn làm bộ màu gốc cho nút Đặt lại thành phần.</summary>
        Private Sub RememberBase()
            Dim d As New Dictionary(Of String, TokenStyle)
            For Each k As String In AppSettings.Keys
                d(k) = _work.ActiveStyles(k).Clone()
            Next
            _baseStyles(_work.IsDark) = d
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

            _panel = New RoundPanel() With {.Location = New Point(171, 72), .Size = New Size(696, 520)}
            Controls.Add(_panel)
            _btnTabGeneral = New SideTab("Chung") With {.Bounds = New Rectangle(22, 82, 150, 40)}
            _btnTabColor = New SideTab("Giao diện code") With {.Bounds = New Rectangle(22, 124, 150, 40)}
            Controls.Add(_btnTabGeneral)
            Controls.Add(_btnTabColor)
            _btnTabGeneral.BringToFront()
            _btnTabColor.BringToFront()
            _btnTabAbout = New SideTab("Giới thiệu") With {.Bounds = New Rectangle(22, 166, 150, 40)}
            Controls.Add(_btnTabAbout)
            _btnTabAbout.BringToFront()
            AddHandler _btnTabGeneral.Click, Sub() ShowTab(_btnTabGeneral)
            AddHandler _btnTabColor.Click, Sub() ShowTab(_btnTabColor)
            AddHandler _btnTabAbout.Click, Sub() ShowTab(_btnTabAbout)

            BuildGeneralPage()
            BuildColorPage()
            BuildAboutPage()

            Dim reset As RoundButton = NewButton("Khôi phục mặc định")
            reset.Location = New Point(_panel.Left, 608)
            Dim save As RoundButton = NewButton("Lưu", ButtonKind.Dark)
            Dim cancel As RoundButton = NewButton("Hủy")
            save.Width = Math.Max(save.Width, 80)
            cancel.Width = Math.Max(cancel.Width, 80)
            save.Location = New Point(866 - save.Width, 608)
            cancel.Location = New Point(save.Left - 8 - cancel.Width, 608)
            Controls.Add(reset)
            Controls.Add(cancel)
            Controls.Add(save)
            AddHandler reset.Click, Sub() ResetAll()
            AddHandler cancel.Click, Sub() DialogResult = DialogResult.Cancel
            AddHandler save.Click, Sub() SaveAndClose()
            CancelButton = Nothing
        End Sub

        ''' <summary>Tiêu đề nhóm (dùng cho cả hai tab), có một đường kẻ dưới tên nhóm; trong nhóm không có đường chia.</summary>
        Private Function AddGroup(y As Integer, title As String, Optional page As Panel = Nothing) As Integer
            If page Is Nothing Then page = _pageGeneral
            page.Controls.Add(NewLabel(title, 16, y + 2, Palette.Ink, 10.5F, True))
            page.Controls.Add(New Panel() With {.Location = New Point(16, y + 24), .Size = New Size(664, 2), .BackColor = Palette.SelGlow})
            Return y + 28
        End Function

        ''' <summary>Một hàng của tab Chung: tiêu đề bên trái, trả về y của hàng kế tiếp (ô điều khiển cao 38 đặt giữa hàng).</summary>
        Private Function AddRow(y As Integer, title As String, Optional height As Integer = 52, Optional wrap As Boolean = False) As Integer
            If wrap Then
                ' Tiêu đề dài: tự xuống dòng trong khoảng trước cột điều khiển
                Dim l As Label = NewLabel(title, 16, y + (height - 54) \ 2, Palette.Ink, 10.5F, False)
                l.AutoSize = False
                l.Size = New Size(ControlX - 26, 54)
                l.TextAlign = ContentAlignment.MiddleLeft
                _pageGeneral.Controls.Add(l)
            Else
                _pageGeneral.Controls.Add(NewLabel(title, 16, y + height \ 2 - 10, Palette.Ink, 10.5F, False))
            End If
            Return y + height
        End Function
        Private Function NewToggle(kind As ToggleKind, x As Integer, y As Integer, tip As String) As IconToggle
            Dim t As New IconToggle(kind) With {.Location = New Point(x, y), .Size = New Size(54, 38)}
            _tips.SetToolTip(t, Loc.T(tip))
            _pageGeneral.Controls.Add(t)
            Return t
        End Function

        ' Cột điều khiển (nút sáng/tối, cờ, ô số) cách nhãn đủ xa để nhãn tiếng Nhật dài không chạm ô số
        Private Const ControlX As Integer = 232

        Private Function NewNumberBox(box As Panel, Optional min As Integer = 1, Optional max As Integer = 50) As NumericUpDown
            Dim n As New NumericUpDown() With {.Minimum = min, .Maximum = max, .BorderStyle = BorderStyle.None, .Font = New Font(Loc.FontName, 10.5F), .Width = 100,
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
            y = AddGroup(y, "Ứng dụng")
            ty = y + 7
            y = AddRow(y, "Tone màu")
            _toneLight = NewToggle(ToggleKind.Sun, ControlX, ty, "Sáng")
            _toneDark = NewToggle(ToggleKind.Moon, ControlX + 62, ty, "Tối")
            ty = y + 7
            y = AddRow(y, "Ngôn ngữ")
            _langVn = NewToggle(ToggleKind.FlagVn, ControlX, ty, "Tiếng Việt")
            _langJa = NewToggle(ToggleKind.FlagJp, ControlX + 62, ty, "日本語")
            y = AddGroup(y + 8, "Dữ liệu và log")
            ty = y + 7
            y = AddRow(y, "Số bản backup giữ lại")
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
            ty = y + 7
            y = AddRow(y, "Lịch sử file gần đây (tối đa)")
            Dim box2 As New Panel() With {.Location = New Point(ControlX, ty), .Size = New Size(116, 38), .BackColor = Color.Transparent}
            AddHandler box2.Paint, AddressOf PaintNumberBox
            _numRecent = NewNumberBox(box2)
            _pageGeneral.Controls.Add(box2)

            ty = y + 7
            y = AddRow(y, "Giữ log (ngày)")
            Dim box3 As New Panel() With {.Location = New Point(ControlX, ty), .Size = New Size(116, 38), .BackColor = Color.Transparent}
            AddHandler box3.Paint, AddressOf PaintNumberBox
            _numLog = NewNumberBox(box3, 1, 365)
            _pageGeneral.Controls.Add(box3)
            _btnOpenLog = NewButton("Mở thư mục log")
            _btnOpenLog.Height = 38
            _btnOpenLog.Location = New Point(ControlX + 116 + 14, ty)
            _pageGeneral.Controls.Add(_btnOpenLog)

            y = AddGroup(y + 8, "Compare")
            ty = y + 10
            y = AddRow(y, "Số dòng giống nhau quanh mỗi đoạn khác biệt khi ẩn", 58, True)
            Dim box4 As New Panel() With {.Location = New Point(ControlX, ty), .Size = New Size(116, 38), .BackColor = Color.Transparent}
            AddHandler box4.Paint, AddressOf PaintNumberBox
            _numContext = NewNumberBox(box4, 0, 20)
            _pageGeneral.Controls.Add(box4)
            ty = y + 7
            y = AddRow(y, "Cửa sổ Compare")
            _chkSkipCompare = New CheckBox() With {.Text = "Bỏ qua hiện Form Compare khi có Preview", .AutoSize = True,
                                                   .Location = New Point(ControlX, ty + 9), .BackColor = Color.Transparent}
            _pageGeneral.Controls.Add(_chkSkipCompare)
            _panel.Controls.Add(_pageGeneral)
            AddHandler _chkSkipCompare.CheckedChanged, Sub() If Not _loading Then _work.SkipCompareWhenPreview = _chkSkipCompare.Checked

            AddHandler _btnOpenLog.Click, Sub()
                                              Dim err As String = ShellActions.RevealFile(AppData.LogPath)
                                              If err IsNot Nothing Then MessageDialog.Show(Me, err, "Mở thư mục log", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                                          End Sub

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

            ' Hàng trên cùng: cài đặt áp dụng cho toàn bộ code (bộ màu, font, cỡ chữ)
            AddGroup(8, "Bộ màu và font", _pageColor)
            _pageColor.Controls.Add(NewLabel("Bộ màu có sẵn", 16, 42, Palette.Muted, 9.0F))
            _dropPreset = New DropBox() With {.Location = New Point(16, 60), .Size = New Size(240, 34), .Font = Font}
            _pageColor.Controls.Add(_dropPreset)
            _pageColor.Controls.Add(NewLabel("Font chữ code", 274, 42, Palette.Muted, 9.0F))
            _pageColor.Controls.Add(NewLabel("Cỡ chữ", 474, 42, Palette.Muted, 9.0F))
            _dropFont = New DropBox() With {.Location = New Point(274, 60), .Size = New Size(188, 34), .Font = Font}
            _dropSize = New DropBox() With {.Location = New Point(474, 60), .Size = New Size(100, 34), .Font = Font}
            _pageColor.Controls.Add(_dropFont)
            _pageColor.Controls.Add(_dropSize)
            AddGroup(124, "Thành phần của code", _pageColor)
            _list = New ListBox() With {
                .Location = New Point(16, 158), .Size = New Size(240, 7 * 32 + 2), .DrawMode = DrawMode.OwnerDrawFixed,
                .ItemHeight = 32, .BorderStyle = BorderStyle.FixedSingle, .IntegralHeight = False, .Font = Font,
                .BackColor = Palette.Surface
            }
            For Each k As String In AppSettings.Keys
                _list.Items.Add(Names(k))
            Next
            _pageColor.Controls.Add(_list)

            _pageColor.Controls.Add(NewLabel("Màu chữ", 274, 158, Palette.Muted, 9.0F))
            _pageColor.Controls.Add(NewLabel("Màu nền", 474, 158, Palette.Muted, 9.0F))
            _dropFore = New DropBox() With {.Location = New Point(274, 176), .Size = New Size(188, 34), .Font = Font}
            _dropBack = New DropBox() With {.Location = New Point(474, 176), .Size = New Size(206, 34), .Font = Font}
            _chkBold = New CheckBox() With {.Text = "In đậm", .AutoSize = True, .Location = New Point(274, 228), .BackColor = Color.Transparent}
            _chkItalic = New CheckBox() With {.Text = "In nghiêng", .AutoSize = True, .Location = New Point(368, 228), .BackColor = Color.Transparent}
            _btnResetOne = NewButton("Đặt lại thành phần này")
            _btnResetOne.Height = 30
            _btnResetOne.Location = New Point(680 - _btnResetOne.Width, 224)
            _pageColor.Controls.AddRange(New Control() {_dropFore, _dropBack, _chkBold, _chkItalic, _btnResetOne})

            _pageColor.Controls.Add(NewLabel("Xem trước", 274, 262, Palette.Muted, 9.0F))
            _preview = New CodePreview() With {.Location = New Point(274, 282), .Size = New Size(406, 188), .Settings = _work}
            _pageColor.Controls.Add(_preview)

            ' Xuất / Nhập bộ màu: góc dưới bên trái, dưới danh sách thành phần
            _btnExportTheme = NewButton("Xuất...")
            _btnImportTheme = NewButton("Nhập...")
            _btnExportTheme.Size = New Size(116, 34)
            _btnImportTheme.Size = New Size(116, 34)
            _btnExportTheme.Location = New Point(16, 436)
            _btnImportTheme.Location = New Point(140, 436)
            _pageColor.Controls.AddRange(New Control() {_btnExportTheme, _btnImportTheme})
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
            AddHandler _btnExportTheme.Click, Sub() ExportTheme()
            AddHandler _btnImportTheme.Click, Sub() ImportTheme()
        End Sub

        Private Sub ShowTab(tab As SideTab)
            _pageGeneral.Visible = (tab Is _btnTabGeneral)
            _pageColor.Visible = (tab Is _btnTabColor)
            _pageAbout.Visible = (tab Is _btnTabAbout)
            _btnTabGeneral.Selected = (tab Is _btnTabGeneral)
            _btnTabColor.Selected = (tab Is _btnTabColor)
            _btnTabAbout.Selected = (tab Is _btnTabAbout)
            _lblSub.Text = Loc.T(If(tab Is _btnTabColor, "Màu trình bày code trong cửa sổ Compare",
                                    If(tab Is _btnTabAbout, "Phiên bản và hướng dẫn sử dụng", "Tùy chọn chung")))
        End Sub

        ''' <summary>Tab Giới thiệu: căn giữa như hộp thoại About (icon, tên, phiên bản, hai nút).</summary>
        Private Sub BuildAboutPage()
            _pageAbout = New Panel() With {.Dock = DockStyle.Fill, .BackColor = Color.Transparent, .Visible = False}
            _panel.Controls.Add(_pageAbout)
            Dim w As Integer = _panel.Width

            Dim logo As New PictureBox() With {.Bounds = New Rectangle((w - 96) \ 2, 100, 96, 96), .BackColor = Color.Transparent,
                                               .SizeMode = PictureBoxSizeMode.Zoom, .Image = AppIcon.LargeBitmap()}
            _pageAbout.Controls.Add(logo)
            AddCentered("VbaSync", 214, Palette.Ink, 16.0F, True)
            AddCentered("Version " & AppInfo.VersionText(), 252, Palette.Ink, 10.5F, False)
            AddCentered("Build " & AppInfo.BuildDateText(), 276, Palette.Muted, 9.75F, False)

            Dim guide As RoundButton = NewButton("Mở hướng dẫn sử dụng")
            Dim update As RoundButton = NewButton("Check for Update")
            guide.Size = New Size(196, 38)
            update.Size = New Size(196, 38)
            guide.Location = New Point(w \ 2 - 6 - guide.Width, 322)
            update.Location = New Point(w \ 2 + 6, 322)
            AddHandler guide.Click, Sub() OpenGuide()
            AddHandler update.Click, Sub() CheckForUpdate(update)
            _pageAbout.Controls.Add(guide)
            _pageAbout.Controls.Add(update)
        End Sub

        Private Sub AddCentered(text As String, y As Integer, color As Color, size As Single, bold As Boolean)
            Dim l As Label = NewLabel(text, 0, y, color, size, bold)
            l.AutoSize = False
            l.Size = New Size(_panel.Width - 4, CInt(size * 2.2F))
            l.Left = 2
            l.TextAlign = ContentAlignment.MiddleCenter
            _pageAbout.Controls.Add(l)
        End Sub

        ''' <summary>Ghi file hướng dẫn nhúng trong exe ra thư mục dữ liệu rồi mở bằng trình duyệt mặc định.</summary>
        Private Sub OpenGuide()
            Try
                Dim name As String = If(Loc.IsJa, "Manual.ja.html", "Manual.html")
                Dim path As String = IO.Path.Combine(AppData.Dir, name)
                IO.Directory.CreateDirectory(AppData.Dir)
                Using s As IO.Stream = Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
                    Using f As New IO.FileStream(path, IO.FileMode.Create)
                        s.CopyTo(f)
                    End Using
                End Using
                Process.Start(path)
            Catch ex As Exception
                AppData.Log("Open guide failed: " & ex.Message)
                MessageDialog.Show(Me, "Không mở được hướng dẫn sử dụng:" & vbCrLf & ex.Message, "Hướng dẫn sử dụng", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End Try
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
            _numLog.Value = _work.LogKeepDays
            _numContext.Value = _work.ContextLines
            _chkSkipCompare.Checked = _work.SkipCompareWhenPreview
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
            ' Về bộ màu đã chọn gần nhất (có sẵn hoặc của tôi); chưa có thì về mặc định VS Code
            Dim snap As Dictionary(Of String, TokenStyle) = Nothing
            If _baseStyles.TryGetValue(_work.IsDark, snap) AndAlso snap.ContainsKey(_key) Then
                _work.ActiveStyles(_key) = snap(_key).Clone()
            Else
                _work.ActiveStyles(_key) = _work.DefaultStyle(_key)
            End If
            RefreshAll()
        End Sub

        Private Sub ChoosePreset()
            Dim menu As New ContextMenuStrip() With {.Font = Font}
            Palette.SkinMenu(menu)
            For Each name As String In AppSettings.PresetNames(_work.IsDark)
                Dim pick As String = name
                menu.Items.Add(Loc.T(pick), Nothing, Sub()
                                                         _work.ApplyPreset(pick)
                                                         RememberBase()
                                                         RefreshAll()
                                                     End Sub)
            Next

            ' Bộ màu của tôi (đã nhập): bấm tên để áp, bấm ✕ để quên (xóa file trong thư mục themes)
            Dim mine As List(Of String) = ThemeLibrary.Names(_work.IsDark)
            If mine.Count > 0 Then
                menu.Items.Add(New ToolStripSeparator())
                menu.Items.Add(New ToolStripMenuItem(Loc.T("Bộ màu của tôi")) With {.Enabled = False})
                For Each name As String In mine
                    Dim pick As String = name
                    Dim it As New RecentMenuItem(pick)
                    AddHandler it.Click, Sub()
                                             Dim t As ThemeFile = ThemeLibrary.Find(pick, _work.IsDark)
                                             If t IsNot Nothing Then
                                                 _work.ApplyThemeFile(t, False)
                                                 RememberBase()
                                                 RefreshAll()
                                             End If
                                         End Sub
                    AddHandler it.RemoveRequested, Sub()
                                                       ThemeLibrary.Remove(pick, _work.IsDark)
                                                       menu.Close()
                                                       BeginInvoke(New Action(AddressOf ChoosePreset))
                                                       RefreshAll()
                                                   End Sub
                    menu.Items.Add(it)
                Next
            End If
            menu.Show(_dropPreset, New Point(0, _dropPreset.Height + 2))
        End Sub

        Private Sub ExportTheme()
            ' Bước 1: đặt tên bộ màu (ghi vào file, không phụ thuộc tên file); bước 2: chọn nơi lưu
            Dim name As String = NameDialog.Ask(Me, _work.CurrentPresetName())
            If name Is Nothing Then Return
            Dim safe As String = name
            For Each c As Char In IO.Path.GetInvalidFileNameChars()
                safe = safe.Replace(c, "_"c)
            Next
            Using dlg As New SaveFileDialog() With {
                .Title = Loc.T("Xuất bộ màu"), .Filter = Loc.T("Bộ màu VbaSync") & " (*.json)|*.json",
                .FileName = safe & ".json", .InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                .OverwritePrompt = True, .DefaultExt = "json"}
                If dlg.ShowDialog(Me) <> DialogResult.OK Then Return
                Dim err As String = ThemeLibrary.Export(dlg.FileName, name, _work)
                If err IsNot Nothing Then
                    AppData.Log("Theme export failed: " & err)
                    MessageDialog.Show(Me, err, "Xuất bộ màu", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Else
                    AppData.Log("Theme exported: " & dlg.FileName)
                    MessageDialog.Show(Me, "Đã xuất bộ màu ra file:" & vbCrLf & dlg.FileName, "Xuất bộ màu", MessageBoxButtons.OK, MessageBoxIcon.Information)
                End If
            End Using
        End Sub

        Private Sub ImportTheme()
            Dim path As String
            Using dlg As New OpenFileDialog() With {
                .Title = Loc.T("Nhập bộ màu"), .Filter = Loc.T("Bộ màu VbaSync") & " (*.json)|*.json", .CheckFileExists = True}
                If dlg.ShowDialog(Me) <> DialogResult.OK Then Return
                path = dlg.FileName
            End Using

            Dim err As String = Nothing
            Dim t As ThemeFile = Nothing
            Try
                t = ThemeLibrary.Parse(IO.File.ReadAllText(path, System.Text.Encoding.UTF8), err)
            Catch ex As Exception
                err = "Không đọc được file: " & ex.Message
            End Try
            If t Is Nothing Then
                MessageDialog.Show(Me, err, "Nhập bộ màu", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If

            Dim sameTone As Boolean = (t.IsDark = _work.IsDark)
            Dim withFont As Boolean = False
            Dim toneName As String = Loc.T(If(t.IsDark, "Tối", "Sáng"))
            If sameTone Then
                Dim info As String = "Nhập bộ màu """ & t.Name & """ (tone " & toneName & ")?" & vbCrLf &
                    "Bộ màu được lưu vào ""Bộ màu của tôi"" và áp vào khung xem trước. Bấm Lưu ở Cài đặt mới có hiệu lực."
                If MessageDialog.ShowWithCheck(Me, info, "Nhập bộ màu", "Áp cả font và cỡ chữ trong file", MessageBoxIcon.Question, withFont) <> DialogResult.Yes Then Return
            Else
                Dim cur As String = Loc.T(If(_work.IsDark, "Tối", "Sáng"))
                Dim warn As String = "Bộ màu này dành cho tone " & toneName & ", còn tone hiện tại là " & cur & "." & vbCrLf &
                    "Vẫn nhập? Bộ màu sẽ nằm trong danh sách của tone " & toneName & " và dùng khi bạn đổi tone."
                If MessageDialog.Show(Me, warn, "Nhập bộ màu", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) <> DialogResult.Yes Then Return
            End If

            Dim saved As ThemeFile = ThemeLibrary.Import(path, err)
            If saved Is Nothing Then
                MessageDialog.Show(Me, err, "Nhập bộ màu", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If
            AppData.Log("Theme imported """ & saved.Name & """ (" & saved.Tone & ")")
            If sameTone Then
                _work.ApplyThemeFile(saved, withFont)
                RememberBase()
                RefreshAll()
            End If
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

#Region "Check for Update"

        Private _updating As Boolean
        Private Const UpdateCaption As String = "Check for Update"

        Private Sub Post(a As Action)
            Try
                If Not IsDisposed AndAlso IsHandleCreated Then BeginInvoke(a)
            Catch
            End Try
        End Sub

        ''' <summary>Bấm "Check for Update": hỏi GitHub Releases ở luồng nền, báo kết quả, nếu có bản mới và được xác nhận thì tải, kiểm tra, thay exe và khởi động lại.</summary>
        Private Sub CheckForUpdate(lnk As Control)
            If _updating Then Return
            _updating = True
            Dim oldText As String = lnk.Text
            lnk.Text = "Checking..."
            Threading.Tasks.Task.Run(Sub()
                                         Dim info As UpdateInfo = Nothing
                                         Dim err As String = Nothing
                                         Try
                                             info = UpdateService.FetchLatest()
                                         Catch ex As Exception
                                             err = ex.Message
                                         End Try
                                         Post(Sub() OnUpdateChecked(lnk, oldText, info, err))
                                     End Sub)
        End Sub

        Private Sub OnUpdateChecked(lnk As Control, oldText As String, info As UpdateInfo, err As String)
            lnk.Text = oldText
            If err IsNot Nothing Then
                AppData.Log("Update check failed: " & err)
                _updating = False
                MessageDialog.Show(Me, "Không kiểm tra được bản mới:" & vbCrLf & err, UpdateCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If
            If info Is Nothing Then
                _updating = False
                MessageDialog.Show(Me, "Chưa có bản phát hành hợp lệ trên GitHub Releases.", UpdateCaption, MessageBoxButtons.OK, MessageBoxIcon.Information)
                Return
            End If
            If Not UpdateService.IsNewer(info) Then
                _updating = False
                MessageDialog.Show(Me, "Bạn đang dùng bản mới nhất (Version " & AppInfo.VersionText() & ").", UpdateCaption, MessageBoxButtons.OK, MessageBoxIcon.Information)
                Return
            End If
            Dim ask As String = "Có bản mới " & info.Version.ToString() & " (hiện tại " & AppInfo.VersionText() & ")." & vbCrLf &
                                "Tải về và cập nhật?" & vbCrLf &
                                "Ứng dụng sẽ tự khởi động lại, thay đổi chưa lưu trong Cài đặt sẽ mất."
            If MessageDialog.Show(Me, ask, UpdateCaption, MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then
                _updating = False
                Return
            End If
            Dim exe As String = Application.ExecutablePath
            If Not UpdateService.CanWriteDir(IO.Path.GetDirectoryName(exe)) Then
                _updating = False
                MessageDialog.Show(Me, "Không ghi được vào thư mục chứa ứng dụng nên không thể cập nhật:" & vbCrLf & IO.Path.GetDirectoryName(exe), UpdateCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If
            Enabled = False
            Threading.Tasks.Task.Run(Sub() DownloadAndInstall(lnk, oldText, info, exe))
        End Sub

        Private Sub DownloadAndInstall(lnk As Control, oldText As String, info As UpdateInfo, exe As String)
            Dim tmp As String = exe & ".new"
            Dim err As String = Nothing
            Dim ok As Boolean = False
            Try
                UpdateService.DownloadAndVerify(info, tmp, Sub(p As Integer) Post(Sub() lnk.Text = "Downloading " & p & "%"))
                Post(Sub() lnk.Text = "Installing...")
                ok = UpdateService.Install(exe, tmp, err)
            Catch ex As Exception
                err = ex.Message
            End Try
            Post(Sub()
                     lnk.Text = oldText
                     If ok Then
                         AppData.Log("Updated " & AppInfo.VersionText() & " -> " & info.Version.ToString())
                         Application.Exit()
                     Else
                         AppData.Log("Update failed: " & err)
                         Enabled = True
                         _updating = False
                         MessageDialog.Show(Me, "Cập nhật không thành công, ứng dụng cũ vẫn được giữ nguyên:" & vbCrLf & err, UpdateCaption, MessageBoxButtons.OK, MessageBoxIcon.Warning)
                     End If
                 End Sub)
        End Sub

#End Region

        Private Sub ResetAll()
            If MessageDialog.Show(Me, "Đưa mọi cài đặt (tone màu, ngôn ngữ, màu code, font, số bản backup, lịch sử gần đây, kích thước và vị trí cửa sổ) về mặc định?" & vbCrLf &
                                  "Thay đổi chỉ có hiệu lực sau khi bấm Lưu.", "Khôi phục mặc định",
                                  MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return
            _work.ResetAll()
            _windowsReset = True
            _baseStyles.Clear()
            RefreshAll()
        End Sub

        ' Đã bấm Khôi phục mặc định: sau khi Lưu, đặt lại cả các cửa sổ đang mở (cửa sổ này đóng thì cửa sổ chính mới lưu vị trí lúc thoát)
        Private _windowsReset As Boolean

        Private Shared Sub ResetOpenWindows(self As Form)
            For Each f As Form In Application.OpenForms.Cast(Of Form)().ToList()
                If f Is self OrElse f.IsDisposed Then Continue For
                Dim size As Size
                If TypeOf f Is MainForm Then
                    size = MainForm.DefaultClientSize
                ElseIf TypeOf f Is CompareForm Then
                    size = CompareForm.DefaultClientSize
                ElseIf TypeOf f Is PreviewShell Then
                    size = PreviewShell.DefaultClientSize
                Else
                    Continue For
                End If
                f.WindowState = FormWindowState.Normal
                f.ClientSize = size
                Dim wa As Rectangle = Screen.FromControl(f).WorkingArea
                f.Left = wa.Left + Math.Max(0, (wa.Width - f.Width) \ 2)
                f.Top = wa.Top + Math.Max(0, (wa.Height - f.Height) \ 2)
            Next
        End Sub

        Private Sub SaveAndClose()
            _work.BackupKeep = CInt(_numKeep.Value)
            _work.RecentKeep = CInt(_numRecent.Value)
            _work.LogKeepDays = CInt(_numLog.Value)
            _work.ContextLines = CInt(_numContext.Value)
            AppSettings.Current = _work
            _work.Save()
            AppData.Log("Settings saved")
            If _windowsReset Then ResetOpenWindows(Me)
            DialogResult = DialogResult.OK
        End Sub

        ' Esc đóng cửa sổ như bấm Hủy (không lưu); hộp thả xuống đang mở tự nhận Esc trước nên không bị đóng cùng
        Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
            If keyData = Keys.Escape Then
                DialogResult = DialogResult.Cancel
                Return True
            End If
            Return MyBase.ProcessCmdKey(msg, keyData)
        End Function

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
            ' Đang chọn: nền xanh nhạt, viền đậm 3px; chưa chọn: viền 2px như cũ
            Dim selBorder As Color = If(Palette.IsDark, Palette.BadgeGreenFore, Palette.Dark)
            Dim r As Rectangle = Rectangle.Inflate(outer, If(_selected, -2, -2), If(_selected, -2, -2))
            Using path As GraphicsPath = Palette.RoundRect(r, 6)
                Using b As New SolidBrush(If(_selected, Palette.BadgeGreenBack, If(_hover, Palette.BtnHover, Palette.BtnBack)))
                    g.FillPath(b, path)
                End Using
                Using p As New Pen(If(_selected, selBorder, Palette.BtnBorder), If(_selected, 3.0F, 2.0F))
                    g.DrawPath(p, path)
                End Using
            End Using

            Dim cx As Integer = Width \ 2, cy As Integer = Height \ 2
            Select Case _kind
                Case ToggleKind.Sun, ToggleKind.Moon
                    Using f As New Font("Segoe UI Symbol", 14.0F)
                        TextRenderer.DrawText(g, If(_kind = ToggleKind.Sun, ChrW(&H2600), ChrW(&H263E)), f, ClientRectangle,
                                              If(_selected, If(Palette.IsDark, Palette.Ink, Palette.Dark), Palette.Muted),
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
            Using f As New Font(Loc.FontName, 11.0F, If(_selected, FontStyle.Bold, FontStyle.Regular))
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
