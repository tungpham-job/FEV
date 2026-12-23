Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Threading
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core
Imports VbaSync.Hosts

Namespace Forms

    Public Class MainForm
        Inherits Form

        <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
        Private Shared Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As String) As IntPtr
        End Function

        Private Const EM_SETCUEBANNER As Integer = &H1501

        <DllImport("user32.dll")>
        Private Shared Function ShowWindow(hWnd As IntPtr, nCmdShow As Integer) As Boolean
        End Function

        <DllImport("dwmapi.dll")>
        Private Shared Function DwmSetWindowAttribute(hwnd As IntPtr, attr As Integer, ByRef value As Integer, size As Integer) As Integer
        End Function

        Private _entries As New List(Of FileEntry)
        Private _current As FileEntry
        Private _excelMode As Boolean = True
        Private _wordMode As Boolean = False
        Private _rebuilding As Boolean
        Private _filePath As String = ""
        Private _dirPath As String = ""
        Private _excelRecent As RecentList
        Private _cadRecent As RecentList
        Private _busy As Boolean
        Private _progress As ProgressDialog
        Private _cancel As CancelSource
        ''' <summary>Ghi chú thêm cho thông báo khi Import CAD đã gỡ project gốc khỏi BricsCAD của người dùng.</summary>
        Private _cadNote As String = ""

        Private _syncPanel As TableLayoutPanel
        Private _comparePanel As ComparePanel
        Private _btnClean As RoundButton
        Private _modeTabs As SegmentedTabs
        Private _btnSettings As RoundButton
        Private ReadOnly _tips As ToolTip = NewTip()

        Private Shared Function NewTip() As ToolTip
            Dim t As New ToolTip()
            TipFont.Apply(t)
            Return t
        End Function
        Private _lblTitle As Label
        Private _cardFile As CardPanel
        Private _cardDir As CardPanel
        Private _btnFileChange As RoundButton
        Private _btnFileOpen As RoundButton
        Private _btnDirChange As RoundButton
        Private _btnDirCopy As RoundButton
        Private _btnExport As RoundButton
        Private _btnImport As RoundButton
        Private _alert As RoundPanel
        Private _alertTitle As Label
        Private _alertText As Label
        Private _alertLink As LinkLabel
        Private _btnSelChanged As RoundButton
        Private _btnSelAll As RoundButton
        Private _btnSelNone As RoundButton
        Private _btnRefresh As RoundButton
        Private _txtSearch As TextBox
        Private _btnDiff As RoundButton
        Private _btnReport As RoundButton
        Private _grid As DataGridView
        Private _fAll As FilterButton
        Private _fMod As FilterButton
        Private _fNew As FilterButton
        Private _fBad As FilterButton
        Private _filter As FileStatus?
        Private _lblEmpty As Label
        Private _msgBase As String = ""
        Private _msgAlert As Boolean
        Private Shared ReadOnly MsgRed As Color = Palette.MsgRed
        Private Shared ReadOnly MsgGreen As Color = Palette.MsgGreen
        Private _hiddenTicked As Integer
        Private _lblMsg As Label
        Private _lblBadge As Label
        Private ReadOnly _badges As New Dictionary(Of String, Tuple(Of String, Boolean))(StringComparer.OrdinalIgnoreCase)
        Private _chkBackup As CheckBox
        Private _btnRestore As RoundButton
        Private _btnLog As RoundButton

        Private ReadOnly _fileMenu As New ContextMenuStrip()
        Private ReadOnly _dirMenu As New ContextMenuStrip()

        ''' <summary>Kích thước vùng client mặc định của cửa sổ chính (dùng khi Khôi phục mặc định ở Cài đặt).</summary>
        Friend Shared ReadOnly DefaultClientSize As New Size(1200, 760)

        Public Sub New()
            Text = "VbaSync"
            Icon = AppIcon.Load()
            AutoScaleMode = AutoScaleMode.None
            Font = New Font(Loc.FontName, 9.75F)
            BackColor = Palette.Bg
            ForeColor = Palette.Ink
            ClientSize = DefaultClientSize
            MinimumSize = New Size(1000, 600)
            StartPosition = FormStartPosition.CenterScreen
            WindowMemory.Restore(Me, AppSettings.Current.MainBounds, AppSettings.Current.MainMaximized)
            Padding = New Padding(22, 18, 22, 18)

            BuildUi()
            Loc.Apply(Me)

            Palette.SkinMenu(_fileMenu)

            Palette.SkinMenu(_dirMenu)

            Palette.Skin(Me)
            BuildDropOverlay()

            AddHandler Shown, Sub() RepaintGridLater()

            LoadStartup()
            ' Mở lại đúng chế độ (Sync / Compare) của lần dùng trước
            If AppSettings.Current.StartCompare Then SetCompareMode(True)
        End Sub

#Region "Dựng giao diện"

        Private Function NewButton(text As String, Optional kind As ButtonKind = ButtonKind.Normal,
                                   Optional bold As Boolean = False) As RoundButton
            Dim b As New RoundButton() With {.Text = text, .Kind = kind, .BoldText = bold}
            b.Size = b.GetPreferredSize(Size.Empty)
            Return b
        End Function

        Private Shared Function NewLabel(text As String, color As Color, Optional size As Single = 9.75F,
                                         Optional bold As Boolean = False) As Label
            Dim l As New Label() With {
                .Text = text, .ForeColor = color, .AutoSize = True, .BackColor = Color.Transparent,
                .Margin = New Padding(0), .Anchor = AnchorStyles.Left
            }
            l.Font = New Font(Loc.FontName, size, If(bold, FontStyle.Bold, FontStyle.Regular))
            Return l
        End Function

        Private Shared Function NewTable(cols As Integer) As TableLayoutPanel
            Dim t As New TableLayoutPanel() With {
                .ColumnCount = cols, .RowCount = 1, .Dock = DockStyle.Fill,
                .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
                .BackColor = Color.Transparent, .Margin = New Padding(0)
            }
            t.RowStyles.Add(New RowStyle(SizeType.AutoSize))
            Return t
        End Function

        Private Sub BuildUi()
            ' Hàng đầu là tiêu đề và nút chế độ; bên dưới là màn hình Sync hoặc Compare, chỉ một cái hiện
            Dim top As New TableLayoutPanel() With {
                .Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 2, .BackColor = Color.Transparent
            }
            top.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            top.RowStyles.Add(New RowStyle(SizeType.AutoSize))
            top.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
            top.Controls.Add(BuildHeader(), 0, 0)

            _syncPanel = New TableLayoutPanel() With {
                .Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 6, .BackColor = Color.Transparent
            }
            _syncPanel.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            For i As Integer = 0 To 5
                _syncPanel.RowStyles.Add(If(i = 3, New RowStyle(SizeType.Percent, 100), New RowStyle(SizeType.AutoSize)))
            Next
            _syncPanel.Controls.Add(BuildCards(), 0, 0)
            _syncPanel.Controls.Add(BuildAlert(), 0, 1)
            _syncPanel.Controls.Add(BuildToolbar(), 0, 2)
            _syncPanel.Controls.Add(BuildGrid(), 0, 3)
            _syncPanel.Controls.Add(BuildFilterRow(), 0, 4)
            _syncPanel.Controls.Add(BuildFooter(), 0, 5)

            _comparePanel = New ComparePanel() With {.Dock = DockStyle.Fill, .Visible = False}
            AddHandler _comparePanel.BusyChanged, Sub(b) SetHeaderEnabled(Not b)
            AddHandler _comparePanel.StateChanged, Sub() UpdateCleanButton()

            ' Margin 0 (mặc định 3) để danh sách, thẻ... thẳng hàng với tiêu đề và nút Cài đặt (lề 22 của form)
            Dim content As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Color.Transparent, .Margin = New Padding(0)}
            content.Controls.Add(_syncPanel)
            content.Controls.Add(_comparePanel)
            top.Controls.Add(content, 0, 1)
            Controls.Add(top)
        End Sub


        Private Sub SetHeaderEnabled(enabled As Boolean)
            _modeTabs.Enabled = enabled
            _btnSettings.Enabled = enabled
            UpdateCleanButton()
        End Sub

        ''' <summary>Nút Xóa chọn (thùng rác): sáng khi tab hiện tại có file đang chọn và không bận.</summary>
        Private Sub UpdateCleanButton()
            If _btnClean Is Nothing OrElse _comparePanel Is Nothing Then Return
            Dim has As Boolean = If(IsCompareMode(), _comparePanel.HasFiles, _filePath.Length > 0 OrElse _dirPath.Length > 0)
            _btnClean.Enabled = has AndAlso Not _busy AndAlso Not _comparePanel.IsBusy
        End Sub

        Private Sub CleanCurrent()
            If _busy OrElse _comparePanel.IsBusy Then Return
            If IsCompareMode() Then
                _comparePanel.ClearFiles()
            Else
                _filePath = ""
                _dirPath = ""
                ApplyPaths()
                SetMessage("Đã bỏ chọn file và thư mục ở tab Sync")
            End If
            UpdateCleanButton()
        End Sub

        ''' <summary>Đang ở tab Compare. Không dùng Visible của panel: khi cửa sổ chưa hiện (lúc mở tool), Visible của control con luôn trả False dù đã đặt True, nên nút Xóa chọn bị tắt sai (v1.57.2).</summary>
        Private Function IsCompareMode() As Boolean
            Return _modeTabs IsNot Nothing AndAlso _modeTabs.SelectedIndex = 1
        End Function

        Private Sub SetCompareMode(compare As Boolean)
            If _busy OrElse _comparePanel.IsBusy Then Return
            _syncPanel.Visible = Not compare
            _comparePanel.Visible = compare
            _modeTabs.SelectedIndex = If(compare, 1, 0)
            If compare Then
                _lblTitle.Text = Loc.T("So sánh code VBA")
            Else
                ApplyKind()
            End If
            UpdateCleanButton()
            ' Ghi ngay khi đổi chế độ (không chờ lúc đóng) để tắt đột ngột vẫn nhớ
            Dim st As AppSettings = AppSettings.Current
            If st.StartCompare <> compare Then
                st.StartCompare = compare
                st.Save()
            End If
        End Sub

        Private Function BuildHeader() As Control
            Dim t As TableLayoutPanel = NewTable(6)
            t.Margin = New Padding(0, 0, 0, 14)
            t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            For i As Integer = 1 To 3
                t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
            Next

            _lblTitle = NewLabel("Đồng bộ code VBA", Palette.Ink, 13.5F, True)
            ' Label chừa khoảng trống bên trái chữ (~4px ở cỡ 13.5, do TextRenderer). TableLayoutPanel không nhận margin âm
            ' nên bọc label trong Panel và lùi label 4px sang trái để nét chữ thẳng với cạnh trái danh sách
            Const titleLead As Integer = 4
            Dim titleHost As New Panel() With {.BackColor = Color.Transparent, .Margin = New Padding(0), .Anchor = AnchorStyles.Left}
            Dim fitTitle As Action =
                Sub()
                    titleHost.Size = New Size(Math.Max(1, _lblTitle.Width - titleLead), _lblTitle.Height)
                    _lblTitle.Location = New Point(-titleLead, 0)
                End Sub
            titleHost.Controls.Add(_lblTitle)
            _lblTitle.Anchor = AnchorStyles.None
            AddHandler _lblTitle.SizeChanged, Sub() fitTitle()
            fitTitle()
            t.Controls.Add(titleHost, 0, 0)

            _modeTabs = New SegmentedTabs({"Sync  mode", "Compare  mode"}, 165) With {.Anchor = AnchorStyles.Right}

            _btnSettings = NewButton("")
            ' Biểu tượng Settings của Windows 10/11; máy không có font thì dùng bánh răng thường
            If FontFamily.Families.Any(Function(f) f.Name = "Segoe MDL2 Assets") Then
                _btnSettings.SymbolFamily = "Segoe MDL2 Assets"
                _btnSettings.SymbolSize = 16.0F
                _btnSettings.SymbolText = ChrW(&HE713)
            Else
                _btnSettings.SymbolSize = 19.0F
                _btnSettings.SymbolText = ChrW(&H2699)
            End If
            _btnSettings.Size = New Size(40, 40)
            _tips.SetToolTip(_btnSettings, Loc.T("Cài đặt"))
            _btnSettings.Anchor = AnchorStyles.Right
            _btnSettings.Margin = New Padding(12, 0, 0, 0)
            ' Nút Xóa chọn (thùng rác) đứng trước nút Cài đặt, cùng kiểu icon
            _btnClean = NewButton("")
            If FontFamily.Families.Any(Function(f) f.Name = "Segoe MDL2 Assets") Then
                _btnClean.SymbolFamily = "Segoe MDL2 Assets"
                _btnClean.SymbolSize = 16.0F
                _btnClean.SymbolText = ChrW(&HE74D)
            Else
                _btnClean.SymbolSize = 16.0F
                _btnClean.SymbolText = ChrW(&H2715)
            End If
            _btnClean.Size = New Size(40, 40)
            _tips.SetToolTip(_btnClean, Loc.T("Xóa chọn (bỏ file đang chọn ở các thẻ)"))
            _btnClean.Anchor = AnchorStyles.Right
            _btnClean.Margin = New Padding(12, 0, 0, 0)
            t.Controls.Add(_modeTabs, 3, 0)
            t.Controls.Add(_btnClean, 4, 0)
            t.Controls.Add(_btnSettings, 5, 0)
            AddHandler _btnClean.Click, Sub() CleanCurrent()

            AddHandler _modeTabs.SegmentClicked, Sub(i) SetCompareMode(i = 1)
            AddHandler _btnSettings.Click, Sub() OpenSettings()
            Return t
        End Function

        Private Function BuildCards() As Control
            Dim t As TableLayoutPanel = NewTable(3)
            t.Margin = New Padding(0, 0, 0, 14)
            t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 174))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))

            _cardFile = New CardPanel() With {.Caption = "File VBA", .AccentColor = Palette.Green, .Dock = DockStyle.Fill}
            _btnFileChange = NewButton("Đổi ▼")
            ' Nút thư mục (mở thư mục chứa file VBA) đứng bên trái nút Đổi, hai nút ở góc trên phải thẻ
            _btnFileOpen = NewButton("")
            If FontFamily.Families.Any(Function(f) f.Name = "Segoe MDL2 Assets") Then
                _btnFileOpen.SymbolFamily = "Segoe MDL2 Assets"
                _btnFileOpen.SymbolSize = 13.0F
                _btnFileOpen.SymbolText = ChrW(&HED25)
            Else
                _btnFileOpen.SymbolSize = 12.0F
                _btnFileOpen.SymbolText = Char.ConvertFromUtf32(&H1F4C2)
            End If
            _btnFileOpen.Size = New Size(_btnFileChange.Height, _btnFileChange.Height)
            _tips.SetToolTip(_btnFileOpen, Loc.T("Mở thư mục chứa file"))
            _cardFile.AddButton(_btnFileOpen)
            _cardFile.AddButton(_btnFileChange)
            _cardFile.ButtonsTopRight = True

            _cardDir = New CardPanel() With {.Caption = "Thư mục code", .AccentColor = Palette.Orange, .Dock = DockStyle.Fill}
            _btnDirChange = NewButton("Đổi ▼")
            ' Nút Copy (vuông, chỉ có biểu tượng) bên trái nút Đổi: chép đường dẫn thư mục .AllowedFolder
            _btnDirCopy = NewButton("")
            If FontFamily.Families.Any(Function(f) f.Name = "Segoe MDL2 Assets") Then
                _btnDirCopy.SymbolFamily = "Segoe MDL2 Assets"
                _btnDirCopy.SymbolSize = 13.0F
                _btnDirCopy.SymbolText = ChrW(&HE8C8)
            Else
                _btnDirCopy.SymbolSize = 12.0F
                _btnDirCopy.SymbolText = Char.ConvertFromUtf32(&H1F4CB)
            End If
            _btnDirCopy.Size = New Size(_btnDirChange.Height, _btnDirChange.Height)
            _btnDirCopy.Enabled = False
            _tips.SetToolTip(_btnDirCopy, Loc.T("Sao chép đường dẫn thư mục .AllowedFolder"))
            _cardDir.AddButton(_btnDirCopy)
            _cardDir.AddButton(_btnDirChange)
            _cardDir.ButtonsTopRight = True
            AddHandler _cardFile.FilesDropped, Sub(s, p) OnSyncCardDrop(p)
            AddHandler _cardDir.FilesDropped, Sub(s, p) OnSyncCardDrop(p)

            Dim mid As New Panel() With {.Dock = DockStyle.Fill, .Height = 106, .BackColor = Color.Transparent}
            _btnExport = NewButton("Export", ButtonKind.Orange, True)
            _btnExport.Arrow = 1
            _btnImport = NewButton("Import (0)", ButtonKind.Green, True)
            _btnImport.Arrow = -1
            mid.Controls.Add(_btnExport)
            mid.Controls.Add(_btnImport)
            Dim centerButtons As Action =
                Sub()
                    Const bw As Integer = 130, bh As Integer = 34, gap As Integer = 8
                    Dim x As Integer = (mid.Width - bw) \ 2
                    Dim y As Integer = (mid.Height - (bh * 2 + gap)) \ 2
                    _btnExport.SetBounds(x, y, bw, bh)
                    _btnImport.SetBounds(x, y + bh + gap, bw, bh)
                End Sub
            AddHandler mid.Resize, Sub() centerButtons()
            centerButtons()

            ' Cạnh ngoài của hai thẻ sát lề (margin 0) để thẳng hàng với danh sách; cạnh trong giữ 3 như cũ
            _cardFile.Margin = New Padding(0, 3, 3, 3)
            _cardDir.Margin = New Padding(3, 3, 0, 3)
            t.Controls.Add(_cardFile, 0, 0)
            t.Controls.Add(mid, 1, 0)
            t.Controls.Add(_cardDir, 2, 0)

            AddHandler _btnFileOpen.Click, Sub() OpenFileFolder()
            AddHandler _btnDirCopy.Click, Sub() CopyAllowedFolderPath()
            AddHandler _btnFileChange.Click, Sub() ShowRecentMenu(_fileMenu, _btnFileChange, True)
            AddHandler _btnDirChange.Click, Sub() ShowRecentMenu(_dirMenu, _btnDirChange, False)
            AddHandler _btnExport.Click, Sub() StartExport()
            AddHandler _btnImport.Click, Sub() StartImport()
            Return t
        End Function

        Private Function BuildAlert() As Control
            _alert = New RoundPanel() With {
                .FillColor = Palette.WarnFill,
                .BorderColor = Palette.WarnBorder,
                .Dock = DockStyle.Fill, .Height = 42,
                .Padding = New Padding(14, 0, 14, 0), .Margin = New Padding(0, 0, 0, 14)
            }
            Dim red As Color = Palette.WarnText
            Dim t As TableLayoutPanel = NewTable(3)
            t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
            t.AutoSize = False

            _alertTitle = NewLabel("", red, 9.75F, True)
            _alertText = NewLabel("", red)
            _alertText.AutoSize = False
            _alertText.Height = 20
            _alertText.TextAlign = ContentAlignment.MiddleLeft
            _alertText.AutoEllipsis = True
            _alertText.Anchor = AnchorStyles.Left Or AnchorStyles.Right
            _alertText.Margin = New Padding(4, 0, 12, 0)
            _alertLink = New LinkLabel() With {
                .Text = "So sánh ngay", .AutoSize = True, .BackColor = Color.Transparent,
                .LinkColor = red, .ActiveLinkColor = red, .VisitedLinkColor = red,
                .LinkBehavior = LinkBehavior.AlwaysUnderline, .Anchor = AnchorStyles.Right,
                .Margin = New Padding(0), .Font = New Font(Loc.FontName, 9.75F, FontStyle.Bold)
            }
            t.Controls.Add(_alertTitle, 0, 0)
            t.Controls.Add(_alertText, 1, 0)
            t.Controls.Add(_alertLink, 2, 0)
            t.Dock = DockStyle.Fill
            _alert.Controls.Add(t)

            AddHandler _alertLink.LinkClicked, Sub() SetMessage("Cửa sổ so sánh chưa làm (giai đoạn 5)", True)
            Return _alert
        End Function

        Private Function BuildToolbar() As Control
            Dim t As TableLayoutPanel = NewTable(4)
            t.Margin = New Padding(0, 0, 0, 14)
            For i As Integer = 0 To 3
                t.ColumnStyles.Add(New ColumnStyle(If(i = 3, SizeType.Percent, SizeType.AutoSize), If(i = 3, 100.0F, 0.0F)))
            Next

            _btnSelChanged = NewButton("Chọn file đã sửa")
            _btnSelAll = NewButton("Chọn tất cả")
            _btnSelNone = NewButton("Bỏ chọn")
            _btnSelChanged.Margin = New Padding(0, 0, 8, 0)
            _btnSelAll.Margin = New Padding(0, 0, 8, 0)

            t.Controls.Add(_btnSelChanged, 0, 0)
            t.Controls.Add(_btnSelAll, 1, 0)
            t.Controls.Add(_btnSelNone, 2, 0)

            _btnRefresh = NewButton("Làm mới (F5)", ButtonKind.Outline, True)
            _btnRefresh.SymbolText = "↻"
            _btnRefresh.Anchor = AnchorStyles.Right
            t.Controls.Add(_btnRefresh, 3, 0)

            AddHandler _btnRefresh.Click, Sub() RefreshList()


            AddHandler _btnSelChanged.Click, Sub() ApplyCheck(Function(en) en.Status = FileStatus.Modified)
            AddHandler _btnSelAll.Click, Sub() ApplyCheck(Function(en) True)
            AddHandler _btnSelNone.Click, Sub() ClearAllChecks()
            Return t
        End Function

        ''' <summary>Làm mới danh sách file (nút Làm mới hoặc phím F5), giữ dấu tick.</summary>
        Private Sub RefreshList()
            If _busy Then Return
            If _dirPath.Length > 0 Then _entries = LoadKeepingTicks(_dirPath)
            SetFileCard(_filePath)
            SetDirCard(_dirPath)
            RefreshGrid()
            SetMessage("Đã làm mới danh sách lúc " & DateTime.Now.ToString("HH:mm:ss"))
        End Sub

        Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
            If keyData = Keys.F5 Then
                If IsCompareMode() Then _comparePanel.RunCompare() Else RefreshList()
                Return True
            End If
            ' Danh sách Sync đang có focus: Enter mở file đang chọn, Ctrl+C sao chép đường dẫn của nó
            If Not IsCompareMode() AndAlso _grid.Focused AndAlso _current IsNot Nothing AndAlso (keyData = Keys.Enter OrElse keyData = (Keys.Control Or Keys.C)) Then
                If keyData = Keys.Enter Then DoRowAction(AddressOf OpenRowFile, "Đã mở file") Else DoRowAction(AddressOf ShellActions.CopyPath, "Đã sao chép đường dẫn")
                Return True
            End If
            Return MyBase.ProcessCmdKey(msg, keyData)
        End Function

        ''' <summary>Hàng dưới danh sách: ô tìm, Xem khác biệt (trái) và 4 nút lọc trạng thái (phải).</summary>
        Private Function BuildFilterRow() As Control
            Dim t As TableLayoutPanel = NewTable(3)
            t.Margin = New Padding(0, 0, 0, 14)
            t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))

            _btnDiff = NewButton("Xem khác biệt", ButtonKind.Outline, True)
            ' Chừa sẵn độ rộng cho chữ đậm lúc nút nổi bật, để nút không đổi kích thước khi bật/tắt
            Dim diffSize As Size = _btnDiff.Size
            _btnDiff.Kind = ButtonKind.Normal
            _btnDiff.BoldText = False
            _btnDiff.Size = diffSize

            Dim box As New RoundPanel() With {
                .FillColor = Palette.Surface, .BorderColor = Palette.BtnBorder, .Radius = 6,
                .Size = New Size(200, 34), .Margin = New Padding(0, 0, 8, 0)
            }
            _txtSearch = New TextBox() With {.BorderStyle = BorderStyle.None, .BackColor = Palette.Surface, .ForeColor = Palette.Ink}
            box.Controls.Add(_txtSearch)
            AddHandler box.Resize, Sub() _txtSearch.SetBounds(10, (box.Height - _txtSearch.Height) \ 2, box.Width - 20, _txtSearch.Height)
            AddHandler _txtSearch.HandleCreated, Sub() SendMessage(_txtSearch.Handle, EM_SETCUEBANNER, New IntPtr(1), Loc.T("Tìm tên file..."))
            _txtSearch.SetBounds(10, (34 - _txtSearch.Height) \ 2, 180, _txtSearch.Height)

            Dim left As New FlowLayoutPanel() With {
                .AutoSize = True, .WrapContents = False, .BackColor = Color.Transparent,
                .Margin = New Padding(0), .Anchor = AnchorStyles.Left
            }
            left.Controls.Add(box)
            left.Controls.Add(_btnDiff)
            _btnReport = NewButton("Xuất HTML (00)", ButtonKind.Outline, True)
            Dim repSize As Size = _btnReport.Size
            _btnReport.Text = "Xuất HTML (0)"
            _btnReport.Kind = ButtonKind.Normal
            _btnReport.BoldText = False
            _btnReport.Size = repSize
            _btnReport.Margin = New Padding(8, 0, 0, 0)
            left.Controls.Add(_btnReport)

            _fAll = New FilterButton("Tất cả", Palette.Ink, Palette.DisabledBack)
            _fMod = New FilterButton("Đã sửa", StatusStyle.Of(FileStatus.Modified).Fore, StatusStyle.Of(FileStatus.Modified).Back)
            _fNew = New FilterButton("Mới", StatusStyle.Of(FileStatus.NewFile).Fore, StatusStyle.Of(FileStatus.NewFile).Back)
            _fBad = New FilterButton("Xung đột", StatusStyle.Of(FileStatus.Conflict).Fore, StatusStyle.Of(FileStatus.Conflict).Back)
            Dim right As New FlowLayoutPanel() With {
                .AutoSize = True, .WrapContents = False, .BackColor = Color.Transparent,
                .Margin = New Padding(0), .Anchor = AnchorStyles.Right
            }
            For Each fb As FilterButton In {_fAll, _fMod, _fNew, _fBad}
                If fb IsNot _fAll Then fb.Margin = New Padding(8, 0, 0, 0)
                right.Controls.Add(fb)
            Next

            t.Controls.Add(left, 0, 0)
            t.Controls.Add(right, 2, 0)

            AddHandler _fAll.Click, Sub()
                                        ResetSortGlyphs()
                                        SetFilter(Nothing)
                                    End Sub
            AddHandler _fMod.Click, Sub() SetFilter(FileStatus.Modified)
            AddHandler _fNew.Click, Sub() SetFilter(FileStatus.NewFile)
            AddHandler _fBad.Click, Sub() SetFilter(FileStatus.Conflict)
            AddHandler _btnDiff.Click, Sub() OpenCompare()
            AddHandler _btnReport.Click, Sub() ExportReport()
            AddHandler _txtSearch.TextChanged, Sub() RefreshGrid()
            Return t
        End Function
        Private Function BuildGrid() As Control
            Dim host As New RoundPanel() With {
                .Dock = DockStyle.Fill, .Padding = New Padding(4), .Margin = New Padding(0, 0, 0, 14)
            }
            _grid = New DataGridView() With {
                .Dock = DockStyle.Fill,
                .AllowUserToAddRows = False, .AllowUserToDeleteRows = False,
                .AllowUserToResizeRows = False, .AllowUserToResizeColumns = False,
                .AllowUserToOrderColumns = False,
                .RowHeadersVisible = False, .MultiSelect = False,
                .SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                .BorderStyle = BorderStyle.None, .BackgroundColor = Palette.Surface,
                .CellBorderStyle = DataGridViewCellBorderStyle.None,
                .ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                .GridColor = Palette.RowLine, .EnableHeadersVisualStyles = False,
                .ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                .ColumnHeadersHeight = 36, .EditMode = DataGridViewEditMode.EditOnEnter,
                .AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            }
            _grid.RowTemplate.Height = 50

            Dim pad As New Padding(12, 0, 12, 0)
            With _grid.ColumnHeadersDefaultCellStyle
                .BackColor = Palette.Surface : .ForeColor = Palette.Muted
                .SelectionBackColor = Palette.Surface : .SelectionForeColor = Palette.Muted
                .Font = New Font(Loc.FontName, 9.0F, FontStyle.Bold)
                .Padding = pad : .Alignment = DataGridViewContentAlignment.MiddleLeft
            End With
            With _grid.DefaultCellStyle
                .BackColor = Palette.Surface : .ForeColor = Palette.Ink
                .SelectionBackColor = Palette.RowCurrent : .SelectionForeColor = Palette.Ink
                .Padding = pad : .Alignment = DataGridViewContentAlignment.MiddleLeft
            End With

            Dim chk As New DataGridViewCheckBoxColumn() With {.HeaderText = "Chọn", .MinimumWidth = 60}
            Dim colName As New DataGridViewTextBoxColumn() With {.HeaderText = "Tên file", .ReadOnly = True}
            colName.DefaultCellStyle.Font = New Font(Loc.FontName, 9.75F, FontStyle.Bold)
            Dim colType As New DataGridViewTextBoxColumn() With {.HeaderText = "Loại", .ReadOnly = True}
            Dim colStatus As New DataGridViewTextBoxColumn() With {.HeaderText = "Trạng thái", .ReadOnly = True}
            Dim colTime As New DataGridViewTextBoxColumn() With {.HeaderText = "Sửa lúc", .ReadOnly = True}
            Dim colLines As New DataGridViewTextBoxColumn() With {.HeaderText = "Dòng", .ReadOnly = True}
            _grid.Columns.AddRange(chk, colName, colType, colStatus, colTime, colLines)
            ResetColumnWeights()
            AddHandler _grid.SizeChanged, Sub() ResetColumnWeights()

            host.Controls.Add(_grid)

            _lblEmpty = New Label() With {
                .Text = "Không có file nào phù hợp", .ForeColor = Palette.Muted, .BackColor = Palette.Surface,
                .TextAlign = ContentAlignment.MiddleCenter, .Visible = False
            }
            _grid.Controls.Add(_lblEmpty)
            AddHandler _grid.SizeChanged, Sub() _lblEmpty.SetBounds(0, _grid.ColumnHeadersHeight, _grid.Width, Math.Max(0, _grid.Height - _grid.ColumnHeadersHeight))

            AddHandler _grid.CurrentCellDirtyStateChanged,
                Sub()
                    If _grid.IsCurrentCellDirty AndAlso _grid.CurrentCell IsNot Nothing AndAlso _grid.CurrentCell.ColumnIndex = 0 Then
                        _grid.CommitEdit(DataGridViewDataErrorContexts.Commit)
                    End If
                End Sub
            AddHandler _grid.CellValueChanged, AddressOf OnGridCellValueChanged
            ' Cột Dòng là số: sắp theo số, không theo chuỗi ("10" không đứng trước "9")
            AddHandler _grid.SortCompare,
                Sub(s, ev)
                    If ev.Column.Index <> 5 Then Return
                    Dim a, b As Integer
                    Integer.TryParse(Convert.ToString(ev.CellValue1), a)
                    Integer.TryParse(Convert.ToString(ev.CellValue2), b)
                    ev.SortResult = a.CompareTo(b)
                    ev.Handled = True
                End Sub
            AddHandler _grid.CellMouseDown, AddressOf OnGridRightClick
            ' Phím Space tick/bỏ tick dòng đang chọn từ bất kỳ cột nào (ở cột Chọn, ô tick tự xử lý)
            AddHandler _grid.KeyDown,
                Sub(s, e)
                    If e.KeyCode <> Keys.Space OrElse e.Control OrElse e.Alt OrElse _busy Then Return
                    If _grid.CurrentCell Is Nothing OrElse _grid.CurrentCell.ColumnIndex = 0 Then Return
                    Dim c As DataGridViewCell = _grid.CurrentRow.Cells(0)
                    c.Value = Not CBool(c.Value)
                    e.Handled = True
                    e.SuppressKeyPress = True
                End Sub
            AddHandler _grid.SelectionChanged, AddressOf OnGridSelectionChanged
            AddHandler _grid.CellPainting, AddressOf OnGridCellPainting
            AddHandler _grid.CellDoubleClick,
                Sub(s, e)
                    If e.RowIndex >= 0 AndAlso e.ColumnIndex > 0 Then OpenCompare()
                End Sub
            Return host
        End Function

        Private Function BuildFooter() As Control
            Dim t As TableLayoutPanel = NewTable(5)
            t.Margin = New Padding(0)
            t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            For i As Integer = 1 To 4
                t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
            Next

            _lblMsg = NewLabel("", Palette.Muted)
            _lblMsg.AutoSize = False
            _lblMsg.Height = 20
            _lblMsg.AutoEllipsis = True
            _lblMsg.TextAlign = ContentAlignment.MiddleLeft
            _lblMsg.Anchor = AnchorStyles.Left Or AnchorStyles.Right
            t.Controls.Add(_lblMsg, 0, 0)

            _chkBackup = New CheckBox() With {
                .Text = "Backup trước khi import", .Checked = True, .AutoSize = True,
                .BackColor = Color.Transparent, .ForeColor = Palette.Muted,
                .Anchor = AnchorStyles.Right, .Margin = New Padding(0, 0, 12, 0)
            }
            _btnRestore = NewButton("Khôi phục backup")
            _btnRestore.Margin = New Padding(0, 0, 12, 0)
            _btnLog = NewButton("Xem log")
            ' Huy hiệu Reference/Compile của lần Export/Import gần nhất trên file đang chọn (v1.59.0)
            _lblBadge = NewLabel("", Palette.Muted)
            _lblBadge.AutoSize = True
            _lblBadge.Anchor = AnchorStyles.Right
            _lblBadge.Margin = New Padding(0, 0, 12, 0)
            t.Controls.Add(_lblBadge, 1, 0)
            t.Controls.Add(_chkBackup, 2, 0)
            t.Controls.Add(_btnRestore, 3, 0)
            t.Controls.Add(_btnLog, 4, 0)

            AddHandler _btnRestore.Click, Sub() StartRestore()
            AddHandler _btnLog.Click, Sub() OpenLog()
            Return t
        End Function
#End Region

#Region "Menu Gần đây và chọn file"

        ''' <summary>Menu Gần đây: mỗi mục là một cặp (file VBA + thư mục code), bấm là nạp cả hai thẻ; ✕ xóa nguyên cặp. Nút Mặc định chỉ có ở thẻ Thư mục code.</summary>
        Private Sub BuildRecentMenu(menu As ContextMenuStrip, isFile As Boolean)
            Dim hasFile As Boolean = _filePath.Length > 0
            RecentMenu.Populate(menu,
                Function() RecentPairs().Select(Function(p) New RecentEntry With {
                    .Path = p.File, .Kind = KindTag(p.File), .KindColor = KindColorOf(p.File),
                    .Label = p.File & If(p.Dir.Length > 0, "  →  " & ShortDir(p.Dir), "")}),
                Sub(f) PickPair(f),
                Sub(f) ForgetRecentFile(f),
                Sub() If isFile Then ChooseFile() Else ChooseDir(),
                Nothing,
                If(isFile, Nothing, New Action(AddressOf UseDefaultDir)),
                If(hasFile, "src\" & IO.Path.GetFileNameWithoutExtension(_filePath), ""),
                hasFile,
                If(isFile, "Chọn file...", "Chọn thư mục..."))
        End Sub

        ''' <summary>Hai tên cuối của thư mục (cha\con) để mục menu không quá dài.</summary>
        Private Shared Function ShortDir(dir As String) As String
            Dim parts As String() = dir.TrimEnd("\"c).Split("\"c)
            Return If(parts.Length >= 2, "...\" & parts(parts.Length - 2) & "\" & parts(parts.Length - 1), dir)
        End Function

        ''' <summary>Các cặp đã nhớ của cả Excel và CAD (loại dùng gần đây hơn nằm trên), mỗi file một cặp, bỏ file không còn.</summary>
        Private Function RecentPairs() As List(Of RecentPair)
            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim res As New List(Of RecentPair)()
            For Each r As RecentList In {_excelRecent, _cadRecent}.OrderByDescending(Function(x) x.LastWriteUtc())
                For Each p As RecentPair In r.Pairs
                    If File.Exists(p.File) AndAlso seen.Add(p.File) Then res.Add(p)
                Next
            Next
            Return res
        End Function

        Private Shared Function KindColorOf(path As String) As Color
            Return If(IsCadFile(path), Palette.Cad, Palette.Green)
        End Function

        ''' <summary>Quên một file (cả cặp) ở cả hai danh sách của Sync (Excel và CAD). Tab Compare có danh sách riêng.</summary>
        Private Sub ForgetRecentFile(path As String)
            _excelRecent.RemoveFile(path)
            _cadRecent.RemoveFile(path)
        End Sub

        Private Sub ShowRecentMenu(menu As ContextMenuStrip, anchor As Control, isFile As Boolean)
            If _busy Then Return
            BuildRecentMenu(menu, isFile)
            menu.Show(anchor, New Point(anchor.Width - Math.Max(menu.Width, 280), anchor.Height + 4))
        End Sub
        Private Shared Function IsCadFile(path As String) As Boolean
            Return String.Equals(IO.Path.GetExtension(path), ".dvb", StringComparison.OrdinalIgnoreCase)
        End Function

        Private Shared Function KindTag(path As String) As String
            Return If(IsCadFile(path), "[CAD]", If(WordFiles.HasWordMacroExt(path), "[Word]", "[Excel]"))
        End Function

        Private Function RecentFor(path As String) As RecentList
            Return If(IsCadFile(path), _cadRecent, _excelRecent)
        End Function

        ''' <summary>Chọn một cặp trong Gần đây: nạp cả file VBA và thư mục code đã nhớ.</summary>
        Private Sub PickPair(file As String)
            Dim pair As RecentPair = RecentFor(file).FindByFile(file)
            _filePath = file
            _dirPath = If(pair IsNot Nothing, pair.Dir, "")
            ApplyPaths()
        End Sub

        ''' <summary>Nút Mặc định: thư mục code là src\tên file cạnh file VBA (không tự điền khi chọn hoặc thả file).</summary>
        Private Sub UseDefaultDir()
            If _filePath.Length = 0 Then Return
            _dirPath = DefaultDirFor(_filePath)
            ApplyPaths()
        End Sub

        Private Shared Function DefaultDirFor(filePath As String) As String
            Return IO.Path.Combine(IO.Path.GetDirectoryName(filePath), "src", IO.Path.GetFileNameWithoutExtension(filePath))
        End Function

        ''' <summary>Thả file VBA từ Explorer vào thẻ File VBA (giống chọn bằng Chọn file...).</summary>
        Private Sub OnFileDropped(paths As String())
            If _busy Then Return
            If paths.Length <> 1 Then
                SetMessage("Chỉ nhận một file mỗi lần thả", True)
            ElseIf Not File.Exists(paths(0)) Then
                SetMessage("Hãy thả một file, không phải thư mục", True)
            ElseIf IsSupportedFile(paths(0)) Then
                PickPair(paths(0))
            Else
                SetMessage("Chỉ nhận file .xlsm, .xlam, .xls, .docm, .dotm, .doc hoặc .dvb", True)
            End If
        End Sub

        ''' <summary>Thả thư mục vào thẻ Thư mục code (thả file vào thẻ này thì xử lý như thả vào cửa sổ).</summary>
        Private Sub OnDirDropped(paths As String())
            If _busy Then Return
            If paths.Length = 1 AndAlso File.Exists(paths(0)) Then
                OnFileDropped(paths)
            ElseIf paths.Length <> 1 Then
                SetMessage("Chỉ nhận một file mỗi lần thả", True)
            ElseIf Not Directory.Exists(paths(0)) Then
                SetMessage("Hãy thả một thư mục", True)
            Else
                _dirPath = paths(0)
                ApplyPaths()
            End If
        End Sub
        Private Sub ChooseFile()
            Using dlg As New OpenFileDialog() With {
                .Title = Loc.T("Chọn file VBA"),
                .Filter = Loc.T("File VBA (*.xlsm;*.xlam;*.xls;*.docm;*.dotm;*.doc;*.dvb)|*.xlsm;*.xlam;*.xls;*.docm;*.dotm;*.doc;*.dvb|File Excel có VBA (*.xlsm;*.xlam;*.xls)|*.xlsm;*.xlam;*.xls|File Word có VBA (*.docm;*.dotm;*.doc)|*.docm;*.dotm;*.doc|File VBA của CAD (*.dvb)|*.dvb|Tất cả file|*.*")
            }
                If _filePath.Length > 0 Then dlg.InitialDirectory = IO.Path.GetDirectoryName(_filePath)
                If dlg.ShowDialog(Me) <> DialogResult.OK Then Return
                PickPair(dlg.FileName)
            End Using
        End Sub

        Private Sub ChooseDir()
            Dim picked As String = FolderPicker.Pick(Me, Loc.T("Chọn thư mục code"), _dirPath)
            If picked Is Nothing Then Return
            _dirPath = picked
            ApplyPaths()
        End Sub

#Region "Kéo thả vào cả cửa sổ"

        ' Khi đang kéo file vào cửa sổ: cửa sổ mờ đi (_scrim), hai thẻ đổi thành vùng thả (CardPanel.SetDropZone) theo kết quả
        ' DropPlanner (nhận, không phải đích, hoặc từ chối kèm lý do). Danh sách file đọc được ngay lúc kéo.
        Private _scrim As DropScrim
        Private _dropTimer As Windows.Forms.Timer
        Private _dropActive As Boolean
        Private _dropKey As String = ""
        Private _dropAccept As Boolean

        Private Sub BuildDropOverlay()
            _scrim = New DropScrim()
            Controls.Add(_scrim)
            _dropTimer = New Windows.Forms.Timer() With {.Interval = 120}
            AddHandler _dropTimer.Tick, Sub()
                                            If Not _dropActive Then HideDrop()
                                            _dropTimer.Stop()
                                        End Sub
            AddHandler Resize, Sub()
                                   If _scrim.Visible Then HideDrop()
                               End Sub
            HookWindowDrop(Me)
            For Each c As CardPanel In AllDropCards()
                c.ManagedDrop = True
                AddHandler c.DropOver, AddressOf OnCardDragOver
                AddHandler c.DropLeft, AddressOf OnWinDragLeave
            Next
            ' Thả vào thẻ Compare: ComparePanel tự xử lý, ở đây chỉ tắt hiệu ứng
            For Each c As CardPanel In _comparePanel.DropCards()
                AddHandler c.FilesDropped, Sub(s, p) EndDrag()
            Next
        End Sub

        Private Function AllDropCards() As CardPanel()
            Dim all As New List(Of CardPanel) From {_cardFile, _cardDir}
            all.AddRange(_comparePanel.DropCards())
            Return all.ToArray()
        End Function

        ''' <summary>Hai thẻ đang là vùng thả (trái, phải) theo chế độ hiện tại.</summary>
        Private Function CurrentDropCards() As CardPanel()
            If IsCompareMode() Then Return _comparePanel.DropCards()
            Return New CardPanel() {_cardFile, _cardDir}
        End Function

        ''' <summary>Mọi control (trừ các thẻ, đã tự xử lý) chuyển sự kiện kéo thả về cửa sổ để thả đâu cũng được.</summary>
        Private Sub HookWindowDrop(c As Control)
            If TypeOf c Is CardPanel Then Return
            c.AllowDrop = True
            AddHandler c.DragEnter, AddressOf OnWinDragEnter
            AddHandler c.DragOver, AddressOf OnWinDragEnter
            AddHandler c.DragLeave, AddressOf OnWinDragLeave
            AddHandler c.DragDrop, AddressOf OnWinDragDrop
            For Each child As Control In c.Controls
                HookWindowDrop(child)
            Next
        End Sub

        Private Sub OnWinDragEnter(sender As Object, e As DragEventArgs)
            HandleDragOver(e, 0)
        End Sub

        Private Sub OnCardDragOver(sender As Object, e As DragEventArgs)
            Dim idx As Integer = Array.IndexOf(CurrentDropCards(), DirectCast(sender, CardPanel))
            HandleDragOver(e, idx + 1)
        End Sub

        ''' <param name="hover">0: con trỏ ở ngoài thẻ; 1 hoặc 2: đang trên thẻ trái hoặc phải.</param>
        Private Sub HandleDragOver(e As DragEventArgs, hover As Integer)
            Dim paths As String() = TryCast(e.Data.GetData(DataFormats.FileDrop), String())
            If _busy OrElse _comparePanel.IsBusy OrElse paths Is Nothing OrElse paths.Length = 0 Then
                e.Effect = DragDropEffects.None
                Return
            End If
            _dropActive = True
            Dim compare As Boolean = IsCompareMode()
            ' Cùng bộ path và cùng thẻ đang rê: dùng lại kết quả cũ, không chạy lại DropPlanner (quét File.Exists từng path mỗi sự kiện DragOver)
            Dim key As String = String.Join("|", paths) & "#" & hover & "#" & compare
            If key = _dropKey AndAlso _scrim.Visible Then
                e.Effect = If(_dropAccept, DragDropEffects.Copy, DragDropEffects.None)
                Return
            End If
            Dim plan As DropPlan = If(compare, DropPlanner.ForCompare(paths, _comparePanel.FileA, _comparePanel.FileB, hover), DropPlanner.ForSync(paths))
            _dropAccept = plan.Accept
            e.Effect = If(plan.Accept, DragDropEffects.Copy, DragDropEffects.None)
            _dropKey = key
            If Not _scrim.Visible Then ShowScrim()
            Dim cards As CardPanel() = CurrentDropCards()
            cards(0).SetDropZone(plan.LeftZone)
            cards(1).SetDropZone(plan.RightZone)
            _scrim.SetPill(plan.Pill, PillBounds(cards, plan.Pill))
        End Sub

        ''' <summary>Ô nhãn nhỏ nằm giữa hai thẻ (toạ độ của _scrim), rỗng nếu không có chữ.</summary>
        Private Function PillBounds(cards As CardPanel(), text As String) As Rectangle
            If String.IsNullOrEmpty(text) Then Return Rectangle.Empty
            Dim a As Rectangle = RectangleToClient(cards(0).RectangleToScreen(cards(0).ClientRectangle))
            Dim b As Rectangle = RectangleToClient(cards(1).RectangleToScreen(cards(1).ClientRectangle))
            Dim gap As Integer = b.Left - a.Right
            If gap < 60 Then Return Rectangle.Empty
            Dim w As Integer = Math.Min(gap - 12, 170)
            Return New Rectangle(a.Right + (gap - w) \ 2, a.Top + (a.Height - 46) \ 2, w, 46)
        End Function

        Private Sub ShowScrim()
            Dim w As Integer = ClientSize.Width
            Dim h As Integer = ClientSize.Height
            Dim origin As Point = PointToScreen(Point.Empty)
            Using full As New Bitmap(Width, Height)
                DrawToBitmap(full, New Rectangle(0, 0, Width, Height))
                Dim bmp As New Bitmap(w, h)
                Using g As Graphics = Graphics.FromImage(bmp)
                    g.DrawImage(full, New Rectangle(0, 0, w, h), New Rectangle(origin.X - Left, origin.Y - Top, w, h), GraphicsUnit.Pixel)
                    Using br As New SolidBrush(Color.FromArgb(If(Palette.IsDark, 130, 102), 20, 40, 32))
                        g.FillRectangle(br, 0, 0, w, h)
                    End Using
                End Using
                _scrim.ReleaseImage()
                _scrim.Image = bmp
            End Using
            _scrim.SetBounds(0, 0, w, h)
            Dim holes As New List(Of Rectangle)
            For Each c As CardPanel In CurrentDropCards()
                holes.Add(RectangleToClient(c.RectangleToScreen(c.ClientRectangle)))
            Next
            _scrim.SetHoles(holes)
            _scrim.Visible = True
            _scrim.BringToFront()
        End Sub

        Private Sub OnWinDragLeave(sender As Object, e As EventArgs)
            _dropActive = False
            _dropTimer.Start()
        End Sub

        Private Sub OnWinDragDrop(sender As Object, e As DragEventArgs)
            EndDrag()
            Dim paths As String() = TryCast(e.Data.GetData(DataFormats.FileDrop), String())
            If paths Is Nothing OrElse paths.Length = 0 Then Return
            If IsCompareMode() Then _comparePanel.HandleDrop(paths) Else HandleSyncDrop(paths)
        End Sub

        Private Sub EndDrag()
            _dropActive = False
            HideDrop()
        End Sub

        Private Sub HideDrop()
            _dropKey = ""
            If _scrim Is Nothing Then Return
            _scrim.Visible = False
            _scrim.ReleaseImage()
            For Each c As CardPanel In AllDropCards()
                c.SetDropZone(Nothing)
            Next
        End Sub

        ''' <summary>Thả vào một thẻ của Sync: xử lý giống thả ở ngoài thẻ.</summary>
        Private Sub OnSyncCardDrop(paths As String())
            EndDrag()
            HandleSyncDrop(paths)
        End Sub

        ''' <summary>Tab Sync: 1 file (.xlsm .xlam .dvb) vào thẻ File VBA, 1 thư mục vào thẻ Thư mục code, hoặc 1 file cùng 1 thư mục cùng lúc.</summary>
        Private Sub HandleSyncDrop(paths As String())
            If _busy Then Return
            If paths.Length = 1 Then
                OnDirDropped(paths)
            ElseIf paths.Length = 2 AndAlso paths.Count(Function(p) File.Exists(p)) = 1 AndAlso paths.Count(Function(p) Directory.Exists(p)) = 1 Then
                Dim f As String = paths.First(Function(p) File.Exists(p))
                Dim d As String = paths.First(Function(p) Directory.Exists(p))
                If Not IsSupportedFile(f) Then Return
                _filePath = f
                _dirPath = d
                ApplyPaths()
            Else
                SetMessage("Chỉ nhận một file hoặc một thư mục mỗi lần thả", True)
            End If
        End Sub

#End Region

        ''' <summary>Nút thư mục ở thẻ File VBA: mở Explorer ở thư mục chứa file VBA và chọn sẵn file.</summary>
        Private Sub OpenFileFolder()
            If _filePath.Length = 0 Then Return
            Dim err As String = ShellActions.RevealFile(_filePath)
            If err IsNot Nothing Then
                SetMessage(err, True)
            Else
                SetMessage("Đã mở thư mục chứa file")
            End If
        End Sub

        ''' <summary>Loại (Excel hay CAD) lấy theo đuôi file đang chọn; chưa chọn file thì hai thẻ màu xám.</summary>
        Private Sub ApplyKind()
            Dim hasFile As Boolean = _filePath.Length > 0
            _btnFileOpen.Enabled = hasFile
            _excelMode = Not IsCadFile(_filePath)
            _wordMode = hasFile AndAlso WordFiles.HasWordMacroExt(_filePath)
            _lblTitle.Text = Loc.T(If(Not hasFile, "Đồng bộ code VBA", If(_wordMode, "Đồng bộ code Word VBA", If(_excelMode, "Đồng bộ code Excel VBA", "Đồng bộ code CAD VBA"))))
            _cardFile.AccentColor = If(Not hasFile, Palette.BtnBorder, If(_wordMode, Palette.Word, If(_excelMode, Palette.Green, Palette.Cad)))
            _cardDir.AccentColor = If(hasFile, Palette.Orange, Palette.BtnBorder)
            _cardFile.Invalidate()
            _cardDir.Invalidate()
            _btnExport.Kind = If(hasFile, ButtonKind.Orange, ButtonKind.Normal)
            _btnImport.Kind = If(Not hasFile, ButtonKind.Normal, If(_wordMode, ButtonKind.Blue, If(_excelMode, ButtonKind.Green, ButtonKind.Teal)))
            _btnExport.Enabled = hasFile AndAlso Not _busy
            _btnRestore.Enabled = hasFile AndAlso Not _busy
        End Sub

        Private Sub ApplyPaths()
            Dim st As AppSettings = AppSettings.Current
            st.SyncSaved = True
            st.SyncFile = _filePath
            st.SyncDir = _dirPath
            st.Save()
            ApplyKind()
            SetFileCard(_filePath)
            SetDirCard(_dirPath)
            RefreshBadge()
            UpdateCleanButton()
            _filter = Nothing
            _txtSearch.Text = ""
            _entries = ExportService.LoadEntries(_dirPath)
            _current = Nothing
            RefreshGrid()
            Dim m As Manifest = If(_dirPath.Length > 0, Manifest.Load(_dirPath), Nothing)
            If m IsNot Nothing Then
                SetMessage("Sẵn sàng · Export lần cuối " & FormatTime(m.ExportedAt))
            ElseIf _filePath.Length > 0 Then
                SetMessage("Sẵn sàng · Chưa export lần nào")
            Else
                SetMessage("Hãy chọn file VBA")
            End If
        End Sub

        Private Shared Function FormatTime(stamp As String) As String
            Dim d As DateTime
            If DateTime.TryParse(stamp, d) Then Return d.ToString("HH:mm:ss")
            Return "?"
        End Function

        Private Sub SetFileCard(path As String)
            If path.Length = 0 Then
                _cardFile.Title = "Chưa chọn file"
                _cardFile.SubPath = Loc.T("Kéo thả file vào đây hoặc bấm Đổi")
            Else
                _cardFile.Title = IO.Path.GetFileName(path)
                _cardFile.SubPath = IO.Path.GetDirectoryName(path)
            End If
            _cardFile.Stamp = CardPanel.StampOf(path)
        End Sub

        ''' <summary>Nút Copy ở thẻ Thư mục code: chép đường dẫn "thư mục code\.AllowedFolder" vào clipboard (thư mục chưa tồn tại vẫn chép).</summary>
        Private Sub CopyAllowedFolderPath()
            If _dirPath.Length = 0 Then Return
            Dim err As String = ShellActions.CopyPath(IO.Path.Combine(_dirPath, ExportService.AllowedFolderName))
            If err IsNot Nothing Then
                SetMessage(err, True)
            Else
                SetMessage("Đã sao chép đường dẫn")
            End If
        End Sub

        Private Sub SetDirCard(path As String)
            _btnDirCopy.Enabled = path.Length > 0
            If path.Length = 0 Then
                _cardDir.Title = "Chưa chọn thư mục"
                _cardDir.SubPath = Loc.T(If(_filePath.Length > 0, "Bấm Đổi rồi chọn Mặc định hoặc Chọn thư mục...", "Kéo thả thư mục vào đây hoặc bấm Đổi"))
                _cardDir.Stamp = ""
                Return
            End If
            Dim parts As String() = path.TrimEnd("\"c).Split("\"c)
            Dim n As Integer = parts.Length
            _cardDir.Title = If(n >= 2, parts(n - 2) & "\" & parts(n - 1), path)
            _cardDir.SubPath = path
            _cardDir.Stamp = CardPanel.StampOf(path)
        End Sub

#End Region

#Region "Export"

        Private Sub SetBusy(busy As Boolean)
            _busy = busy
            _btnExport.Enabled = Not busy AndAlso _filePath.Length > 0
            _btnFileChange.Enabled = Not busy
            _btnDirChange.Enabled = Not busy
            _btnRestore.Enabled = Not busy AndAlso _filePath.Length > 0
            _modeTabs.Enabled = Not busy
            Cursor = If(busy, Cursors.AppStarting, Cursors.Default)
            ' Phím Enter gửi tới cửa sổ này (lúc nhập mật khẩu) sẽ kích hoạt nút đang có focus, ví dụ nút Mở
            If busy Then ActiveControl = _grid
            If busy Then _btnImport.Enabled = False Else UpdateSummary()
            If busy Then UpdateSelectButtons()
            UpdateCleanButton()
            ShowMessage()
            If Not busy Then EndProgress()
        End Sub

        ''' <summary>Thông báo tiến trình từ luồng nền: hiện ở thanh trạng thái và cập nhật hộp thoại tiến độ.</summary>
        Private Sub Report(msg As String)
            SetMessage(msg)
            _progress?.Feed(msg)
        End Sub

        Private Sub EndProgress()
            If _progress Is Nothing Then Return
            _progress.Finish()
            _progress = Nothing
        End Sub

        ''' <summary>Hiện hộp thoại tiến độ; canCancel = False thì không có nút Hủy. confirmText khác Nothing thì hỏi xác nhận trước khi hủy.</summary>
        Private Sub BeginProgress(tracker As ProgressTracker, canCancel As Boolean, task As String, confirmText As String)
            _progress = ProgressDialog.Begin(Me, tracker, canCancel)
            If _progress Is Nothing OrElse Not canCancel Then Return
            AddHandler _progress.CancelClicked, Sub() RequestCancel(task, confirmText)
        End Sub

        Private Sub RequestCancel(task As String, confirmText As String)
            Dim src As CancelSource = _cancel
            If Not _busy OrElse src Is Nothing OrElse src.Requested Then Return
            If confirmText IsNot Nothing Then
                _progress?.Suspend()
                Dim ok As Boolean = MessageDialog.Show(Me, confirmText, "Hủy " & task, MessageBoxButtons.YesNo,
                                                     MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) = DialogResult.Yes
                _progress?.ResumeShow()
                If Not ok Then Return
            End If
            ' Tác vụ có thể đã xong trong lúc hộp thoại xác nhận đang mở
            If Not _busy OrElse Not ReferenceEquals(src, _cancel) Then Return
            src.Cancel()
            _progress?.SetCancelling()
            SetMessage("Đang hủy " & task)
            AppData.Log("Cancel requested: " & task)
            ' Quá 3 giây vẫn chưa dừng (lệnh COM của Excel đang chạy dở) thì dừng đúng tiến trình Excel do VbaSync tạo
            Dim watchdog As New System.Windows.Forms.Timer() With {.Interval = 3000}
            AddHandler watchdog.Tick, Sub()
                                          watchdog.Stop()
                                          watchdog.Dispose()
                                          If _busy AndAlso ReferenceEquals(src, _cancel) Then src.KillRegistered()
                                      End Sub
            watchdog.Start()
        End Sub

        Private Sub StartExport()
            If _busy Then Return
            If _comparePanel.IsBusy Then
                SetMessage("Compare đang chạy, hãy đợi hoặc hủy Compare trước", True)
                Return
            End If
            If _filePath.Length = 0 OrElse _dirPath.Length = 0 Then
                SetMessage("Hãy chọn file VBA và thư mục code trước", True)
                Return
            End If
            If Not IsSupportedFile(_filePath) Then Return
            Dim longPath As String = PathCheck.Check(_dirPath, _filePath, False)
            If longPath IsNot Nothing Then
                SetMessage("Export dừng, đường dẫn quá dài", True)
                MessageDialog.Show(Me, longPath, "Export dừng", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If

            Dim file As String = _filePath
            Dim outDir As String = _dirPath
            Dim host As IVbaHost = CurrentHost()
            WireOpenPassword(host, file)
            Dim tempDir As String = IO.Path.Combine(IO.Path.GetTempPath(), "VbaSync", "export_" & Guid.NewGuid().ToString("N"))

            SetBusy(True)
            SetMessage("Đang export")
            Dim cancel As New CancelSource()
            _cancel = cancel
            BeginProgress(ProgressTracker.ForExport(Not _excelMode, _wordMode), True, "export", Nothing)
            AppData.Log("Export started: " & file & " -> " & outDir)
            RecentFor(file).Add(file, outDir)

            Dim worker As New Thread(
                Sub()
                    CancelSource.Current = cancel
                    Dim comps As List(Of ExportedComponent) = Nothing
                    Dim errText As String = Nothing
                    Try
                        comps = host.Export(
                            file, tempDir, Sub(msg) PostToUi(Sub() Report(msg)),
                            Function(attempt) CStr(Invoke(New Func(Of String)(Function() AskPassword(file, attempt)))),
                            Function(refs) CBool(Invoke(New Func(Of Boolean)(Function() ConfirmMissingRefs(refs, False)))))
                        If cancel.Requested Then Throw New HostCancelException("Đã hủy export")
                    Catch ex As Exception When cancel.Requested
                        ' Gồm cả lỗi COM do Excel bị dừng theo yêu cầu hủy
                        PostToUi(Sub() FinishCancel(tempDir, "Đã hủy export"))
                        Return
                    Catch ex As HostCancelException
                        PostToUi(Sub() FinishCancel(tempDir, ex.Message))
                        Return
                    Catch ex As HostException
                        errText = ex.Message
                    Catch ex As Exception
                        errText = "Lỗi không mong đợi: " & ex.Message
                        AppData.Log(ex.ToString())
                    End Try
                    PostToUi(Sub() FinishExport(file, outDir, tempDir, comps, errText))
                End Sub)
            worker.SetApartmentState(ApartmentState.STA)
            worker.IsBackground = False
            worker.Start()
        End Sub

        Private Function IsSupportedFile(path As String) As Boolean
            Dim ext As String = IO.Path.GetExtension(path).ToLowerInvariant()
            If ext = ".xlsm" OrElse ext = ".xlam" OrElse LegacyFiles.IsXls(path) OrElse ext = ".dvb" OrElse WordFiles.IsWordVba(path) Then Return True
            Dim wt As String = "", ws As String = ""
            If WordFiles.Reject(path, wt, ws) Then
                SetMessage(Loc.T(wt) & ". " & Loc.T(ws), True)
            Else
                SetMessage("Chỉ hỗ trợ file .xlsm, .xlam, .xls, .docm, .dotm, .doc và .dvb", True)
            End If
            Return False
        End Function

        Private Function CurrentHost() As IVbaHost
            If _wordMode Then Return New WordHost()
            If _excelMode Then Return New ExcelHost()
            Return New CadHost()
        End Function

        ''' <summary>File Excel/Word đặt mật khẩu mở: không có hàm hỏi thì Excel mở file ở hộp thoại ẩn và treo. Nối hàm hỏi mật khẩu mở file cho host.</summary>
        Private Sub WireOpenPassword(host As IVbaHost, file As String)
            Dim ask As Func(Of Integer, String) =
                Function(attempt) CStr(Invoke(New Func(Of String)(Function() AskOpenPassword(file, attempt))))
            Dim xl As ExcelHost = TryCast(host, ExcelHost)
            If xl IsNot Nothing Then xl.OpenPasswordProvider = ask
            Dim wd As WordHost = TryCast(host, WordHost)
            If wd IsNot Nothing Then wd.OpenPasswordProvider = ask
        End Sub

        Private Function AskOpenPassword(file As String, attempt As Integer) As String
            _progress?.Suspend()
            Try
                Activate()
                Using dlg As New PasswordForm(IO.Path.GetFileName(file), attempt, 3, "", True)
                    If dlg.ShowDialog(Me) = DialogResult.OK Then Return dlg.Password
                    Return Nothing
                End Using
            Finally
                _progress?.ResumeShow()
            End Try
        End Function

        Private Function AskPassword(file As String, attempt As Integer) As String
            _progress?.Suspend()
            Try
                Activate()
                Using dlg As New PasswordForm(IO.Path.GetFileName(file), attempt, 3)
                    If dlg.ShowDialog(Me) = DialogResult.OK Then Return dlg.Password
                    Return Nothing
                End Using
            Finally
                _progress?.ResumeShow()
            End Try
        End Function

        Private Function ConfirmMissingRefs(refs As List(Of String), forImport As Boolean) As Boolean
            _progress?.Suspend()
            Try
                Return ConfirmMissingRefsCore(refs, forImport)
            Finally
                _progress?.ResumeShow()
            End Try
        End Function

        Private Function ConfirmMissingRefsCore(refs As List(Of String), forImport As Boolean) As Boolean
            Activate()
            If ExcelHost.LastRefs IsNot Nothing AndAlso ExcelHost.LastRefs.Count > 0 Then
                Using dlg As New RefsDialog(ExcelHost.LastRefs, refs.Count, forImport)
                    Return dlg.ShowDialog(Me) = DialogResult.Yes
                End Using
            End If
            Dim shown As IEnumerable(Of String) = refs.Take(10).Select(Function(r) "  " & r)
            Dim more As String = If(refs.Count > 10, vbCrLf & "  ... và " & (refs.Count - 10) & " reference khác", "")
            Dim text As String = "Project VBA có Reference bị thiếu (MISSING):" & vbCrLf & vbCrLf &
                String.Join(vbCrLf, shown) & more & vbCrLf & vbCrLf &
                If(forImport, "Import vẫn chạy được, nhưng code dùng reference này sẽ báo lỗi khi compile." & vbCrLf & "Tiếp tục import?",
                              "Export vẫn chạy được. Hãy sửa reference trong VBA IDE (Tools > References) trước khi import." & vbCrLf & "Tiếp tục export?")
            Return MessageDialog.Show(Me, text, "Reference bị thiếu", MessageBoxButtons.YesNo,
                                      MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) = DialogResult.Yes
        End Function

        Private Sub FinishCancel(tempDir As String, message As String)
            EndProgress()
            ExcelHost.TakeRefCount()
            AppData.Log(message)
            SetMessage(message & _cadNote)
            ExportService.CleanTemp(tempDir)
            SetBusy(False)
            Activate()
        End Sub

        Private Sub PostToUi(action As Action)
            If IsDisposed OrElse Not IsHandleCreated Then Return
            BeginInvoke(action)
        End Sub

        Private Sub FinishExport(file As String, outDir As String, tempDir As String,
                                 comps As List(Of ExportedComponent), errText As String)
            EndProgress()
            Dim refN As Integer = ExcelHost.TakeRefCount()
            Try
                If errText IsNot Nothing Then
                    AppData.Log("Export failed: " & errText.Replace(vbCrLf, " "))
                    SetMessage("Export thất bại", True)
                    MessageDialog.Show(Me, errText, "Export thất bại", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                    Return
                End If

                SetBadge(refN, Nothing, False)
                Dim plan As ExportService.Plan = ExportService.Prepare(file, tempDir, outDir, comps)
                If plan.Overwrites.Count > 0 Then
                    Dim shown As IEnumerable(Of String) = plan.Overwrites.Take(10)
                    Dim more As String = If(plan.Overwrites.Count > 10, vbCrLf & "... và " & (plan.Overwrites.Count - 10) & " file khác", "")
                    Dim ask As DialogResult = MessageDialog.Show(Me,
                        "Các file sau trong thư mục code đã bị sửa và sẽ bị ghi đè bằng code trong file VBA:" & vbCrLf & vbCrLf &
                        String.Join(vbCrLf, shown) & more & vbCrLf & vbCrLf & "Tiếp tục export?",
                        "Xác nhận ghi đè", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
                    If ask <> DialogResult.Yes Then
                        AppData.Log("Export cancelled: overwrite not confirmed")
                        SetMessage("Đã hủy export")
                        Return
                    End If
                End If

                ' File code trong thư mục không còn thuộc project VBA: hỏi xóa (vào Thùng rác), mặc định chỉ tick nhóm đã export trước đây
                Dim toDelete As List(Of ExportService.StaleFile) = Nothing
                Dim stale As List(Of ExportService.StaleFile) = ExportService.FindStale(outDir, comps)
                If stale.Count > 0 Then
                    Using dlg As New StaleFilesDialog(IO.Path.GetFileName(outDir.TrimEnd("\"c)), stale)
                        dlg.ShowDialog(Me)
                        If dlg.Result = StaleFilesDialog.Choice.Cancel Then
                            AppData.Log("Export cancelled at the stale-file cleanup step")
                            SetMessage("Đã hủy export")
                            Return
                        ElseIf dlg.Result = StaleFilesDialog.Choice.ExportDelete Then
                            toDelete = dlg.TickedFiles()
                        End If
                    End Using
                End If

                ExportService.Commit(plan)
                Dim removed As Integer = If(toDelete IsNot Nothing, ExportService.DeleteStale(outDir, toDelete), 0)
                RecentFor(file).Add(file, outDir)
                _entries = LoadKeepingTicks(outDir)
                _current = Nothing
                RefreshGrid()
                If removed > 0 Then
                    SetMessage("Đã export " & comps.Count & " component, xóa " & removed & " file thừa lúc " & DateTime.Now.ToString("HH:mm:ss"))
                Else
                    SetMessage("Đã export " & comps.Count & " component lúc " & DateTime.Now.ToString("HH:mm:ss"))
                End If
                AppData.Log("Export done: " & comps.Count & " components, overwrote " & plan.Overwrites.Count & " files, deleted stale files " & removed & " (" & (stale.Count - removed) & " stale files kept)")
            Catch ex As Exception
                AppData.Log(ex.ToString())
                SetMessage("Export thất bại", True)
                MessageDialog.Show(Me, "Không ghi được vào thư mục code:" & vbCrLf & ex.Message, "Export thất bại",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Finally
                ExportService.CleanTemp(tempDir)
                SetBusy(False)
                Activate()
            End Try
        End Sub

        Private Sub StartImport()
            If _busy Then Return
            If _comparePanel.IsBusy Then
                SetMessage("Compare đang chạy, hãy đợi hoặc hủy Compare trước", True)
                Return
            End If
            If _filePath.Length = 0 OrElse _dirPath.Length = 0 Then
                SetMessage("Hãy chọn file VBA và thư mục code trước", True)
                Return
            End If
            If Not IsSupportedFile(_filePath) Then Return
            Dim longPath As String = PathCheck.Check(_dirPath, _filePath, _chkBackup.Checked)
            If longPath IsNot Nothing Then
                SetMessage("Import dừng, đường dẫn quá dài", True)
                MessageDialog.Show(Me, longPath, "Import dừng", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If
            Dim ticked As List(Of FileEntry) = _entries.Where(Function(x) x.Checked).ToList()
            If ticked.Count = 0 Then Return

            Dim file As String = _filePath
            Dim dir As String = _dirPath
            ' File chỉ đọc: Excel/Word làm trên bản sao cũng chỉ đọc, import chạy xong mới lỗi Save. Báo ngay, trước khi backup và mở host
            Try
                If IO.File.Exists(file) AndAlso (IO.File.GetAttributes(file) And IO.FileAttributes.ReadOnly) <> 0 Then
                    SetMessage("File VBA đang ở chế độ chỉ đọc", True)
                    MessageDialog.Show(Me, "File VBA đang ở chế độ chỉ đọc nên không ghi được:" & vbCrLf & file & vbCrLf & vbCrLf &
                                       "Hãy bỏ thuộc tính Read-only của file rồi import lại.", "Import dừng", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                    Return
                End If
            Catch ex As Exception
                AppData.Log("Could not check the read-only attribute: " & ex.Message)
            End Try
            _importStamp = FileStamp(file)
            Dim host As IVbaHost = CurrentHost()
            WireOpenPassword(host, file)
            Dim tempDir As String = IO.Path.Combine(IO.Path.GetTempPath(), "VbaSync", "import_" & Guid.NewGuid().ToString("N"))
            Dim plan As ImportService.Plan
            Try
                plan = ImportService.Prepare(dir, ticked, tempDir)
            Catch ex As Exception
                AppData.Log(ex.ToString())
                SetMessage("Import thất bại", True)
                MessageDialog.Show(Me, "Không đọc được file trong thư mục code:" & vbCrLf & ex.Message, "Import thất bại",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning)
                ExportService.CleanTemp(tempDir)
                Return
            End Try

            If plan.Problems.Count > 0 Then
                AppData.Log("Import stopped, invalid file name: " & String.Join(" | ", plan.Problems))
                SetMessage("Import dừng, có file không hợp lệ", True)
                MessageDialog.Show(Me, "Không import được vì có file không hợp lệ (file VBA gốc chưa bị thay đổi):" & vbCrLf & vbCrLf &
                                   String.Join(vbCrLf & vbCrLf, plan.Problems), "Import dừng", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                ExportService.CleanTemp(tempDir)
                Return
            End If

            If plan.Items.Count = 0 Then
                SetMessage("Không có file nào để import", True)
                ExportService.CleanTemp(tempDir)
                Return
            End If

            Dim doBackup As Boolean = _chkBackup.Checked
            Dim note As String = ""
            If Not ConfirmImport(plan, file, doBackup, note) Then
                AppData.Log("Import cancelled")
                SetMessage("Đã hủy import")
                ExportService.CleanTemp(tempDir)
                Return
            End If

            SetBusy(True)
            SetMessage("Đang import")
            Dim cancel As New CancelSource()
            _cancel = cancel
            ' Excel và CAD đều làm trên bản sao tạm nên hủy được tới khi ghi đè file gốc
            _cadNote = ""
            BeginProgress(ProgressTracker.ForImport(Not _excelMode, doBackup, _wordMode), True, "import",
                          "Hủy import?" & vbCrLf & "File VBA và thư mục code sẽ không bị thay đổi (bản backup đã tạo vẫn được giữ).")
            AppData.Log("Import started: " & plan.Items.Count & " files into " & file)
            RecentFor(file).Add(file, dir)

            Dim meta As New BackupMeta() With {.Note = note}
            For Each it As ImportItem In plan.Items
                Dim en As FileEntry = ticked.FirstOrDefault(Function(x) String.Equals(x.Name, it.FileName, StringComparison.OrdinalIgnoreCase))
                meta.Items.Add(New String() {it.FileName, it.TypeName, If(en IsNot Nothing, StatusText(en.Status), "")})
            Next

            Dim worker As New Thread(
                Sub()
                    CancelSource.Current = cancel
                    Dim modified As String = Nothing
                    Dim backup As String = Nothing
                    Dim errText As String = Nothing
                    Try
                        If doBackup Then
                            PostToUi(Sub() Report("Đang backup"))
                            backup = BackupService.Create(dir, file, AppSettings.Current.BackupKeep, meta)
                        End If
                        modified = host.Import(
                            file, IO.Path.Combine(tempDir, "work"), plan.Items, Sub(msg) PostToUi(Sub() Report(msg)),
                            Function(attempt) CStr(Invoke(New Func(Of String)(Function() AskPassword(file, attempt)))),
                            Function(refs) CBool(Invoke(New Func(Of Boolean)(Function() ConfirmMissingRefs(refs, True)))))
                        If cancel.Requested Then Throw New HostCancelException("Đã hủy import")
                    Catch ex As Exception When cancel.Requested
                        BackupSummary.AppendResult(backup, "Hủy giữa chừng")
                        PostToUi(Sub() FinishCancel(tempDir, "Đã hủy import"))
                        Return
                    Catch ex As HostCancelException
                        BackupSummary.AppendResult(backup, "Hủy giữa chừng")
                        PostToUi(Sub() FinishCancel(tempDir, ex.Message))
                        Return
                    Catch ex As HostException
                        errText = ex.Message
                    Catch ex As Exception
                        errText = "Lỗi không mong đợi: " & ex.Message
                        AppData.Log(ex.ToString())
                    Finally
                        Dim cad As CadHost = TryCast(host, CadHost)
                        If cad IsNot Nothing AndAlso cad.OriginalUnloaded Then _cadNote = " · Project .dvb đã gỡ khỏi BricsCAD, hãy nạp lại nếu cần"
                    End Try
                    PostToUi(Sub() FinishImport(file, dir, tempDir, plan, modified, backup, errText, host.LastCompile))
                End Sub)
            worker.SetApartmentState(ApartmentState.STA)
            worker.IsBackground = False
            worker.Start()
        End Sub

        Private Shared Function StatusText(s As FileStatus) As String
            Select Case s
                Case FileStatus.Modified : Return "Đã sửa"
                Case FileStatus.NewFile : Return "Mới"
                Case FileStatus.Conflict : Return "Xung đột"
                Case Else : Return ""
            End Select
        End Function

        Private Function ConfirmImport(plan As ImportService.Plan, file As String, doBackup As Boolean, ByRef note As String) As Boolean
            Dim sb As New System.Text.StringBuilder()
            sb.AppendLine("Import " & plan.Items.Count & " file vào " & IO.Path.GetFileName(file) & ":")
            For Each it As ImportItem In plan.Items.Take(10)
                sb.AppendLine("  " & it.FileName)
            Next
            If plan.Items.Count > 10 Then sb.AppendLine("  ... và " & (plan.Items.Count - 10) & " file khác")
            If plan.Skipped.Count > 0 Then
                sb.AppendLine().AppendLine("Bỏ qua (file đã xóa trong thư mục code): " & String.Join(", ", plan.Skipped))
            End If
            If plan.Lossy.Count > 0 Then
                sb.AppendLine().AppendLine("Cảnh báo: các ký tự sau không lưu được trong CP932 (VBA tiếng Nhật), sẽ bị thay bằng dấu ?")
                For Each s As String In plan.Lossy
                    sb.AppendLine("  " & s)
                Next
            End If
            If LegacyFiles.IsLegacy(file) Then
                sb.AppendLine().AppendLine("Lưu ý: file .xls/.doc sẽ được Excel/Word lưu lại toàn bộ, kích thước file có thể thay đổi (file .doc có thể lớn hơn). Nội dung và định dạng không đổi.")
            End If
            sb.AppendLine().AppendLine(If(doBackup, "File VBA sẽ được backup trước khi import.", "Không backup (đang tắt tùy chọn Backup)."))
            If doBackup Then
                Return MessageDialog.ShowWithNote(Me, sb.ToString().TrimEnd(), "Xác nhận import", "Ghi chú cho bản backup (tùy chọn)", "Tiếp tục?",
                                                  If(plan.Lossy.Count > 0, MessageBoxIcon.Warning, MessageBoxIcon.Question), note) = DialogResult.Yes
            End If
            sb.Append("Tiếp tục?")

            Return MessageDialog.Show(Me, sb.ToString(), "Xác nhận import", MessageBoxButtons.YesNo,
                                   If(plan.Lossy.Count > 0, MessageBoxIcon.Warning, MessageBoxIcon.Question),
                                   MessageBoxDefaultButton.Button2) = DialogResult.Yes
        End Function

        ''' <summary>Ghi đè file gốc: chép bản mới sang tên tạm cạnh file gốc rồi thay thế bằng File.Replace, nên file gốc không bao giờ bị ghi dở. Không dùng được File.Replace (ví dụ ổ mạng) thì chép đè như trước.</summary>
        Private _importStamp As String = ""

        ''' <summary>Kích thước và giờ ghi của file, để biết file gốc có bị đổi trong lúc import chạy không.</summary>
        Private Shared Function FileStamp(path As String) As String
            Try
                Dim fi As New FileInfo(path)
                If Not fi.Exists Then Return ""
                Return fi.Length & "|" & fi.LastWriteTimeUtc.Ticks
            Catch
                Return ""
            End Try
        End Function

        Private Shared Sub ReplaceFileSafely(source As String, target As String)
            Dim tmp As String = target & ".vbasync_tmp"
            IO.File.Copy(source, tmp, True)
            Try
                IO.File.Replace(tmp, target, Nothing)
            Catch ex As IOException
                ' File gốc đang bị khóa: giữ nguyên, báo lỗi
                Try : IO.File.Delete(tmp) : Catch : End Try
                Throw
            Catch ex As Exception
                Try
                    AppData.Log("File.Replace failed, falling back to copy: " & ex.Message)
                    IO.File.Copy(source, target, True)
                Finally
                    Try : IO.File.Delete(tmp) : Catch : End Try
                End Try
            End Try
        End Sub

        Private Sub FinishImport(file As String, dir As String, tempDir As String, plan As ImportService.Plan,
                                 modified As String, backup As String, errText As String, compile As CompileResult)
            Dim result As String = "Lỗi không xác định"
            EndProgress()
            Dim refN As Integer = ExcelHost.TakeRefCount()
            Dim compileWarned As Boolean = False
            Try
                If errText IsNot Nothing Then
                    result = "Lỗi: " & errText.Replace(vbCrLf, " ")
                    AppData.Log("Import failed: " & errText.Replace(vbCrLf, " "))
                    SetMessage("Import thất bại", True)
                    MessageDialog.Show(Me, errText & If(_excelMode, vbCrLf & vbCrLf & "File VBA gốc chưa bị thay đổi.", ""), "Import thất bại",
                                    MessageBoxButtons.OK, MessageBoxIcon.Warning)
                    Return
                End If

                If modified Is Nothing OrElse Not IO.File.Exists(modified) OrElse New FileInfo(modified).Length = 0 Then
                    result = "Lỗi: không tạo được bản sao đã import"
                    AppData.Log("Import failed: no saved copy")
                    SetMessage("Import thất bại", True)
                    MessageDialog.Show(Me, "Không tạo được bản sao đã import." & vbCrLf & "File VBA gốc chưa bị thay đổi.",
                                    "Import thất bại", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                    Return
                End If

                ' Compile lỗi: mặc định hủy import, chưa ghi vào file VBA gốc (v1.59.0)
                If compile IsNot Nothing AndAlso compile.Ran AndAlso compile.HasError AndAlso AppSettings.Current.ImportCancelOnCompileError _
                   AndAlso Not String.Equals(modified, file, StringComparison.OrdinalIgnoreCase) Then
                    Dim writeAnyway As Boolean
                    Using cdlg As New CompileErrorDialog(compile, dir)
                        writeAnyway = cdlg.ShowDialog(Me) = DialogResult.Yes
                        AppSettings.Current.ImportCancelOnCompileError = cdlg.AlwaysCancel
                        AppSettings.Current.Save()
                    End Using
                    compileWarned = True
                    If Not writeAnyway Then
                        result = "Hủy: compile có lỗi, file VBA chưa bị thay đổi"
                        AppData.Log("Import cancelled because compile failed: " & compile.Message.Replace(vbCrLf, " "))
                        SetBadge(refN, compile, True)
                        SetMessage("Đã hủy import vì compile có lỗi, file VBA chưa bị thay đổi", True)
                        Return
                    End If
                End If

                Try
                    If Not String.Equals(modified, file, StringComparison.OrdinalIgnoreCase) Then
                        ' File gốc bị đổi trong lúc import (lưu từ Excel, git, OneDrive): ghi đè sẽ mất thay đổi đó
                        If _importStamp.Length > 0 AndAlso FileStamp(file) <> _importStamp Then
                            result = "Hủy: file VBA bị đổi trong lúc import, chưa ghi đè"
                            AppData.Log("Import stopped: the original file changed during the import")
                            SetMessage("Import dừng vì file VBA vừa bị đổi, chưa ghi đè", True)
                            MessageDialog.Show(Me, "File VBA đã bị thay đổi trong lúc import (lưu từ chương trình khác, git hoặc OneDrive)." & vbCrLf &
                                               "Để không mất thay đổi đó, VbaSync không ghi đè. File VBA và thư mục code chưa bị đổi." & vbCrLf & vbCrLf &
                                               "Hãy chọn lại file rồi import lại.", "Import dừng", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                            Return
                        End If
                        ReplaceFileSafely(modified, file)
                    End If
                Catch ex As Exception
                    result = "Lỗi: không ghi được vào file VBA (" & ex.Message & ")"
                    AppData.Log("Could not overwrite the original file: " & ex.Message)
                    SetMessage("Import thất bại", True)
                    MessageDialog.Show(Me, "Không ghi được vào file VBA (đang mở ở chương trình khác?):" & vbCrLf & ex.Message,
                                    "Import thất bại", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                    Return
                End Try

                Try
                    ImportService.CommitManifest(plan)
                Catch ex As Exception
                    ' File VBA đã được ghi xong, chỉ manifest lỗi: nói rõ để không import lại vì tưởng thất bại
                    result = "Đã ghi file VBA, nhưng lỗi ghi manifest: " & ex.Message.Replace(vbCrLf, " ")
                    AppData.Log(ex.ToString())
                    SetMessage("Đã import vào file VBA nhưng không ghi được manifest", True)
                    MessageDialog.Show(Me, "Code đã được import và lưu vào file VBA, nhưng không cập nhật được manifest trong thư mục code:" & vbCrLf & ex.Message & vbCrLf & vbCrLf &
                                       "Trạng thái file trong danh sách có thể chưa đúng. Hãy đóng chương trình đang giữ file .vbasync.json rồi Export lại để đồng bộ.",
                                       "Import xong, lỗi manifest", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                    Return
                End Try
                RecentFor(file).Add(file, dir)
                Dim done As New HashSet(Of String)(plan.Items.Select(Function(x) x.FileName), StringComparer.OrdinalIgnoreCase)
                _entries = LoadKeepingTicks(dir)
                For Each en As FileEntry In _entries
                    If done.Contains(en.Name) Then en.Checked = False
                Next
                _current = Nothing
                RefreshGrid()
                Dim compileFailed As Boolean = compile IsNot Nothing AndAlso compile.Ran AndAlso compile.HasError
                Dim compileNote As String = If(compile Is Nothing OrElse Not compile.Ran, " · Chưa compile được",
                                               If(compile.HasError, " · Compile có lỗi", " · Compile OK"))
                result = "Thành công, " & If(compile Is Nothing OrElse Not compile.Ran, "chưa compile được", If(compile.HasError, "compile có lỗi", "compile OK"))
                SetMessage("Đã import " & plan.Items.Count & " file lúc " & DateTime.Now.ToString("HH:mm:ss") &
                           If(backup IsNot Nothing, " (đã backup)", "") & compileNote & _cadNote, compileFailed)
                AppData.Log("Import done: " & plan.Items.Count & " files" & If(backup IsNot Nothing, ", backup " & backup, ", no backup"))
                SetBadge(refN, compile, True)
                If compileFailed AndAlso Not compileWarned Then
                    MessageDialog.Show(Me,
                        "Đã import và lưu, nhưng VBA báo lỗi khi compile:" & vbCrLf & vbCrLf & compile.Message &
                        If(compile.Location.Length > 0, vbCrLf & vbCrLf & "Vị trí: " & compile.Location, "") & vbCrLf & vbCrLf &
                        "Hãy sửa code trong thư mục rồi import lại.",
                        "Compile có lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                End If
            Catch ex As Exception
                result = "Lỗi sau khi import: " & ex.Message.Replace(vbCrLf, " ")
                AppData.Log(ex.ToString())
                SetMessage("Import thất bại", True)
                MessageDialog.Show(Me, "Lỗi sau khi import:" & vbCrLf & ex.Message, "Import thất bại",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Finally
                BackupSummary.AppendResult(backup, result)
                ExportService.CleanTemp(tempDir)
                SetBusy(False)
                Activate()
            End Try
        End Sub

        Private Sub StartRestore()
            If _busy Then Return
            If _filePath.Length = 0 OrElse _dirPath.Length = 0 Then
                SetMessage("Hãy chọn file VBA và thư mục code trước", True)
                Return
            End If
            Dim backups As List(Of BackupInfo) = BackupService.List(_dirPath)
            If backups.Count = 0 Then
                SetMessage("Chưa có bản backup nào", True)
                Return
            End If

            Dim chosen As BackupInfo
            Using dlg As New RestoreForm(backups)
                If dlg.ShowDialog(Me) <> DialogResult.OK Then Return
                chosen = dlg.Selected
            End Using

            Dim target As String = _filePath
            Dim names As String = If(String.Equals(chosen.FileName, IO.Path.GetFileName(target), StringComparison.OrdinalIgnoreCase),
                                     "", vbCrLf & "Lưu ý: bản backup là file " & chosen.FileName & ", sẽ ghi đè lên " & IO.Path.GetFileName(target) & ".")
            Dim ask As DialogResult = MessageDialog.Show(Me,
                "Ghi đè " & target & " bằng bản backup lúc " & chosen.Time.ToString("yyyy-MM-dd HH:mm:ss") & "?" & vbCrLf & vbCrLf &
                "Trạng thái hiện tại của file sẽ được backup trước, nên vẫn quay lại được." & names,
                "Xác nhận khôi phục", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
            If ask <> DialogResult.Yes Then
                SetMessage("Đã hủy khôi phục")
                Return
            End If

            Dim reload As Boolean = False
            Try
                If Not _excelMode Then
                    SetMessage("Đang gỡ project khỏi BricsCAD")
                    reload = CadHost.UnloadIfLoaded(target)
                End If
                Dim safety As String = BackupService.Restore(_dirPath, chosen, target, AppSettings.Current.BackupKeep)
                _entries = LoadKeepingTicks(_dirPath)
                _current = Nothing
                RefreshGrid()
                SetMessage("Đã khôi phục backup lúc " & chosen.Time.ToString("HH:mm:ss") & " ngày " & chosen.Time.ToString("yyyy-MM-dd"))
                AppData.Log("Restored " & chosen.Folder & " -> " & target & If(safety IsNot Nothing, ", previous backup " & safety, ""))
            Catch ex As Exception
                AppData.Log(ex.ToString())
                SetMessage("Khôi phục thất bại", True)
                MessageDialog.Show(Me, "Không khôi phục được (file đang mở ở chương trình khác?):" & vbCrLf & ex.Message,
                                "Khôi phục thất bại", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Finally
                If reload Then
                    Try
                        CadHost.Reload(target)
                    Catch ex As Exception
                        AppData.Log("Could not reload the project into BricsCAD: " & ex.Message)
                        MessageDialog.Show(Me, "Đã gỡ project khỏi BricsCAD nhưng không nạp lại được:" & vbCrLf & ex.Message &
                                           vbCrLf & vbCrLf & "Hãy nạp lại file .dvb bằng lệnh VBALOAD.", "Nạp lại project",
                                           MessageBoxButtons.OK, MessageBoxIcon.Warning)
                    End Try
                End If
            End Try
        End Sub

        Private Sub OpenLog()
            If File.Exists(AppData.LogPath) Then
                Process.Start("notepad.exe", """" & AppData.LogPath & """")
            Else
                SetMessage("Chưa có log", True)
            End If
        End Sub

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            ' Bố cục ban đầu được tính lúc cửa sổ chưa hiện, đặt lại tỉ lệ cột sau khi đã hiện
            BeginInvoke(New Action(Sub()
                                       ResetColumnWeights()
                                       _grid.Invalidate()
                                   End Sub))
            ' Khởi động lại sau Check for Update (tham số --updated): báo đã cập nhật một lần
            If Array.IndexOf(Environment.GetCommandLineArgs(), "--updated") >= 0 Then
                BeginInvoke(New Action(Sub()
                                           AppData.Log("Started after update: " & AppInfo.VersionText())
                                           MessageDialog.Show(Me, "Bạn đã cập nhật bản mới nhất (Version " & AppInfo.VersionText() & ").",
                                                              "Check for Update", MessageBoxButtons.OK, MessageBoxIcon.Information)
                                       End Sub))
            End If
        End Sub

        Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
            ' Windows tắt máy/đăng xuất thì không chặn: chặn chỉ khiến Windows hiện "chương trình đang ngăn tắt máy"
            If (_busy OrElse _comparePanel.IsBusy) AndAlso e.CloseReason <> CloseReason.WindowsShutDown Then
                e.Cancel = True
                SetMessage("Đang xử lý, vui lòng đợi xong rồi đóng", True)
            Else
                Dim max As Boolean
                Dim st As AppSettings = AppSettings.Current
                st.MainBounds = WindowMemory.Capture(Me, max)
                st.MainMaximized = max
                st.Save()
            End If
            MyBase.OnFormClosing(e)
        End Sub

#End Region

#Region "Dữ liệu và hành vi"

        ''' <summary>Mở file đã truyền qua dòng lệnh (khi tự khởi động lại), nếu không thì file dùng gần nhất của Excel hoặc CAD.</summary>
        Private Sub LoadStartup()
            _excelRecent = RecentList.Load()
            _cadRecent = RecentList.Load("recent_cad.json")

            Dim args As String() = Environment.GetCommandLineArgs()
            If args.Length >= 2 AndAlso File.Exists(args(1)) Then
                _filePath = args(1)
                _dirPath = If(args.Length >= 3, args(2), "")
            ElseIf AppSettings.Current.SyncSaved Then
                ' Mở lại đúng file và thư mục của lần dùng trước; file đã mất thì để trống (Chưa chọn file)
                Dim sf As String = If(AppSettings.Current.SyncFile, "")
                Dim sd As String = If(AppSettings.Current.SyncDir, "")
                If sf.Length > 0 AndAlso File.Exists(sf) Then _filePath = sf Else _filePath = ""
                _dirPath = If(sd.Length > 0 AndAlso Directory.Exists(sd), sd, "")
            Else
                Dim newest As RecentList = If(_cadRecent.LastWriteUtc() > _excelRecent.LastWriteUtc(), _cadRecent, _excelRecent)
                If newest.Pairs.Count = 0 Then newest = If(newest Is _cadRecent, _excelRecent, _cadRecent)
                If newest.Pairs.Count > 0 Then
                    _filePath = newest.Pairs(0).File
                    _dirPath = newest.Pairs(0).Dir
                End If
            End If
            ApplyPaths()
        End Sub
        Private Function Matches(entry As FileEntry) As Boolean
            If _filter.HasValue AndAlso entry.Status <> _filter.Value Then Return False
            Dim q As String = _txtSearch.Text.Trim()
            Return q.Length = 0 OrElse entry.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
        End Function

        Private Sub SetFilter(status As FileStatus?)
            _filter = status
            RefreshGrid()
        End Sub

        ''' <summary>Nút Tất cả: bỏ dấu sắp xếp trên tiêu đề cột; RefreshGrid dựng lại các dòng theo thứ tự của _entries (thứ tự lúc Export xong).</summary>
        Private Sub ResetSortGlyphs()
            For Each col As DataGridViewColumn In _grid.Columns
                col.HeaderCell.SortGlyphDirection = SortOrder.None
            Next
        End Sub

        Private Sub ClearAllChecks()
            For Each en As FileEntry In _entries
                en.Checked = False
            Next
            RefreshGrid()
        End Sub

        ''' <summary>Đọc lại danh sách nhưng giữ dấu tick của các file vẫn còn.</summary>
        Private Function LoadKeepingTicks(dir As String) As List(Of FileEntry)
            Dim ticked As New HashSet(Of String)(_entries.Where(Function(x) x.Checked).Select(Function(x) x.Name),
                                                 StringComparer.OrdinalIgnoreCase)
            Dim list As List(Of FileEntry) = ExportService.LoadEntries(dir)
            For Each en As FileEntry In list
                en.Checked = ticked.Contains(en.Name)
            Next
            Return list
        End Function

        Private Sub RefreshGrid()
            ' Bộ lọc đang chọn không còn file nào thì về Tất cả
            If _filter.HasValue AndAlso Not _entries.Any(Function(x) x.Status = _filter.Value) Then _filter = Nothing
            _rebuilding = True
            Try
                _grid.Rows.Clear()
                For Each en As FileEntry In _entries
                    If Not Matches(en) Then Continue For
                    Dim idx As Integer = _grid.Rows.Add(en.Checked, en.Name, en.TypeName,
                                                        StatusStyle.Of(en.Status).Text, en.ModifiedAt, en.Lines.ToString())
                    _grid.Rows(idx).Tag = en
                Next

                Dim target As DataGridViewRow = Nothing
                For Each row As DataGridViewRow In _grid.Rows
                    If row.Tag Is _current Then target = row : Exit For
                Next
                If target Is Nothing AndAlso _grid.Rows.Count > 0 Then target = _grid.Rows(0)

                _grid.ClearSelection()
                If target IsNot Nothing Then
                    _grid.CurrentCell = target.Cells(1)
                    target.Selected = True
                    _current = DirectCast(target.Tag, FileEntry)
                Else
                    _current = Nothing
                End If
            Finally
                _rebuilding = False
            End Try
            ResetColumnWeights()
            _lblEmpty.Visible = _entries.Count > 0 AndAlso _grid.Rows.Count = 0
            UpdateSummary()
        End Sub

        Private ReadOnly _columnWeights As Single() = {8.0F, 28.0F, 14.0F, 18.0F, 22.0F, 10.0F}
        Private _resettingWeights As Boolean

        ''' <summary>DataGridView (Fill) tự ghi đè FillWeight khi thanh cuộn ẩn/hiện, nên đặt lại sau mỗi lần dựng danh sách.</summary>
        Private Sub ResetColumnWeights()
            If _resettingWeights OrElse _grid Is Nothing OrElse _grid.Columns.Count <> _columnWeights.Length Then Return
            _resettingWeights = True
            Try
                For i As Integer = 0 To _columnWeights.Length - 1
                    _grid.Columns(i).FillWeight = _columnWeights(i)
                Next
            Finally
                _resettingWeights = False
            End Try
        End Sub

        Private Sub UpdateSummary()
            Dim conflicts As List(Of FileEntry) = _entries.Where(Function(x) x.Status = FileStatus.Conflict).ToList()
            _fAll.Count = _entries.Count
            _fMod.Count = _entries.Where(Function(x) x.Status = FileStatus.Modified).Count()
            _fNew.Count = _entries.Where(Function(x) x.Status = FileStatus.NewFile).Count()
            _fBad.Count = conflicts.Count
            _fMod.Enabled = _fMod.Count > 0
            _fNew.Enabled = _fNew.Count > 0
            _fBad.Enabled = _fBad.Count > 0
            _fAll.Selected = Not _filter.HasValue
            _fMod.Selected = _filter.HasValue AndAlso _filter.Value = FileStatus.Modified
            _fNew.Selected = _filter.HasValue AndAlso _filter.Value = FileStatus.NewFile
            _fBad.Selected = _filter.HasValue AndAlso _filter.Value = FileStatus.Conflict

            _hiddenTicked = _entries.Where(Function(x) x.Checked AndAlso Not Matches(x)).Count()
            ShowMessage()
            Dim ticked As Integer = _entries.Where(Function(x) x.Checked).Count()
            _btnImport.Text = "Import (" & ticked & ")"
            _btnImport.Enabled = ticked > 0
            UpdateSelectButtons()

            Dim canDiff As Boolean = _current IsNot Nothing AndAlso _current.Status <> FileStatus.Unchanged
            _btnDiff.Enabled = canDiff
            _btnDiff.Kind = If(canDiff, ButtonKind.Outline, ButtonKind.Normal)
            _btnDiff.BoldText = canDiff
            Dim nRep As Integer = If(_busy, 0, SelectedForReport().Count)
            _btnReport.Text = "Xuất HTML (" & nRep & ")"
            _btnReport.Enabled = nRep > 0
            _btnReport.Kind = If(nRep > 0, ButtonKind.Outline, ButtonKind.Normal)
            _btnReport.BoldText = nRep > 0

            _alert.Visible = conflicts.Count > 0
            If conflicts.Count > 0 Then
                _alertTitle.Text = Loc.T(conflicts.Count & " file xung đột:")
                _alertText.Text = Loc.T(String.Join(", ", conflicts.Select(Function(x) x.Name)) &
                                        " đã sửa ở cả hai bên. Hãy so sánh trước khi import")
            End If
        End Sub

        ''' <summary>Ba nút chọn nhanh mờ khi không có gì để chọn (giống tab Compare): Chọn tất cả cần có file đang hiện; Chọn file đã sửa cần có file Đã sửa đang hiện; Bỏ chọn cần có file đang tick; đang Export/Import thì mờ cả ba.</summary>
        Private Sub UpdateSelectButtons()
            If _btnSelAll Is Nothing Then Return
            _btnSelAll.Enabled = Not _busy AndAlso _entries.Any(Function(x) Matches(x))
            _btnSelChanged.Enabled = Not _busy AndAlso _entries.Any(Function(x) x.Status = FileStatus.Modified AndAlso Matches(x))
            _btnSelNone.Enabled = Not _busy AndAlso _entries.Any(Function(x) x.Checked)
        End Sub

        Private Sub ApplyCheck(predicate As Func(Of FileEntry, Boolean))
            For Each en As FileEntry In _entries
                If Matches(en) Then en.Checked = predicate(en)
            Next
            RefreshGrid()
        End Sub

        ''' <summary>Các file đã tích checkbox (cùng dấu tick với Import) và khác Không đổi, theo thứ tự danh sách.</summary>
        Private Function SelectedForReport() As List(Of FileEntry)
            Return _entries.Where(Function(x) x.Checked AndAlso x.Status <> FileStatus.Unchanged).ToList()
        End Function

        ''' <summary>Xuất các file đang chọn thành một báo cáo HTML có mục lục.</summary>
        Private Sub ExportReport()
            If _busy Then Return
            Dim chosen As List(Of FileEntry) = SelectedForReport()
            If chosen.Count = 0 Then Return
            If _filePath.Length = 0 OrElse _dirPath.Length = 0 Then
                SetMessage("Hãy chọn file VBA và thư mục code trước", True)
                Return
            End If
            Dim err As String = Nothing
            Dim html As String
            Cursor = Cursors.WaitCursor
            Try
                html = ReportFactory.ForSync(chosen, _filePath, _dirPath, err)
            Finally
                Cursor = Cursors.Default
            End Try
            If html Is Nothing Then
                SetMessage(err, True)
                Return
            End If
            Try
                Dim saved As String = ReportSaver.Save(Me, Path.GetFileNameWithoutExtension(_filePath), html)
                If saved IsNot Nothing Then SetMessage("Đã xuất báo cáo: " & saved)
            Catch ex As Exception
                AppData.Log(ex.ToString())
                SetMessage("Xuất báo cáo thất bại", True)
                MessageDialog.Show(Me, "Không lưu được báo cáo:" & vbCrLf & ex.Message, "Xuất báo cáo", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End Try
        End Sub

        Private Sub OpenCompare()
            If _busy OrElse _current Is Nothing OrElse _current.Status = FileStatus.Unchanged Then Return
            If _filePath.Length = 0 OrElse _dirPath.Length = 0 OrElse Not File.Exists(_filePath) Then
                SetMessage("Hãy chọn file VBA và thư mục code trước", True)
                Return
            End If
            Using dlg As New CompareForm(_entries, _current, _filePath, _dirPath, _excelMode)
                ShowDiffDialog(dlg)
            End Using
            RefreshGrid()
            Activate()
        End Sub

        ''' <summary>
        ''' Hiện cửa sổ so sánh rồi mới ẩn cửa sổ chính (không để hở màn hình nền), đóng xong thì hiện lại cửa sổ chính trước khi cửa sổ so sánh biến mất.
        ''' Cửa sổ so sánh để Opacity 0 cho tới khi nạp xong nội dung (tránh hiện khung trống rồi mới đổ chữ), tắt hiệu ứng mờ dần của DWM để không chớp.
        ''' </summary>
        Friend Sub ShowDiffDialog(dlg As Form)
            Dim anchor As Rectangle = Bounds
            dlg.ShowInTaskbar = True
            dlg.StartPosition = FormStartPosition.Manual
            ' Đã nhớ vị trí lần trước (CompareForm tự áp) thì giữ nguyên, chưa thì căn giữa cửa sổ chính
            Dim cf As CompareForm = TryCast(dlg, CompareForm)
            If cf Is Nothing OrElse Not cf.PositionRestored Then
                Dim wa As Rectangle = Screen.FromRectangle(anchor).WorkingArea
                Dim x As Integer = anchor.Left + (anchor.Width - dlg.Width) \ 2
                Dim y As Integer = anchor.Top + (anchor.Height - dlg.Height) \ 2
                dlg.Location = New Point(Math.Max(wa.Left, Math.Min(x, wa.Right - dlg.Width)), Math.Max(wa.Top, Math.Min(y, wa.Bottom - dlg.Height)))
            End If
            Dim off As Integer = 1
            DwmSetWindowAttribute(Handle, 3, off, 4)
            dlg.Opacity = 0
            AddHandler dlg.Shown, Sub()
                                      ' Chạy sau OnShown của cửa sổ so sánh (nội dung đã nạp xong)
                                      BeginInvoke(Sub()
                                                      ' Cửa sổ so sánh đã đóng trước khi callback này chạy (đóng ngay sau Shown) thì không ẩn cửa sổ chính nữa
                                                      If dlg.IsDisposed OrElse Not dlg.Visible Then Return
                                                      dlg.Opacity = 1
                                                      Hide()
                                                  End Sub)
                                  End Sub
            AddHandler dlg.FormClosing, Sub()
                                            ' Hiện cửa sổ chính phía sau cửa sổ so sánh (SW_SHOWNA) trước khi cửa sổ so sánh đóng
                                            If Not Visible Then ShowWindow(Handle, 8)
                                        End Sub
            Try
                dlg.ShowDialog()
            Finally
                Show()
                Activate()
                ' Cửa sổ chính được hiện lại bằng SW_SHOWNA lúc cửa sổ so sánh đang đóng nên có lúc các control con không được vẽ lại (v1.57.3): ép vẽ lại ngay, rồi một lần nữa khi form rảnh
                Refresh()
                BeginInvoke(New Action(Sub()
                                           If Not IsDisposed Then Refresh()
                                       End Sub))
            End Try
        End Sub
        ''' <summary>Chuột phải vào dòng: chọn dòng rồi hiện menu Mở file / Mở thư mục chứa file / Sao chép đường dẫn (file trong thư mục code).</summary>
        Private Sub OnGridRightClick(sender As Object, e As DataGridViewCellMouseEventArgs)
            If e.Button <> MouseButtons.Right OrElse e.RowIndex < 0 OrElse _busy Then Return
            Dim en As FileEntry = TryCast(_grid.Rows(e.RowIndex).Tag, FileEntry)
            If en Is Nothing Then Return
            _grid.CurrentCell = _grid.Rows(e.RowIndex).Cells(1)
            _current = en
            Dim path As String = RowFilePath(en)
            Dim menu As New ContextMenuStrip() With {.Font = New Font(Loc.FontName, 9.75F)}
            Dim open As New ToolStripMenuItem(Loc.T("Mở file")) With {.Enabled = File.Exists(path), .ShortcutKeyDisplayString = "Enter"}
            AddHandler open.Click, Sub() DoRowAction(AddressOf OpenRowFile, "Đã mở file")
            Dim reveal As New ToolStripMenuItem(Loc.T("Mở thư mục chứa file")) With {.Enabled = path.Length > 0 AndAlso Directory.Exists(ExportService.CodeDirOf(_dirPath))}
            AddHandler reveal.Click, Sub() DoRowAction(AddressOf ShellActions.RevealFile, "Đã mở thư mục chứa file")
            Dim copy As New ToolStripMenuItem(Loc.T("Sao chép đường dẫn")) With {.Enabled = path.Length > 0, .ShortcutKeyDisplayString = "Ctrl+C"}
            AddHandler copy.Click, Sub() DoRowAction(AddressOf ShellActions.CopyPath, "Đã sao chép đường dẫn")
            menu.Items.Add(open)
            menu.Items.Add(reveal)
            menu.Items.Add(New ToolStripSeparator())
            menu.Items.Add(copy)
            Palette.SkinMenu(menu)
            menu.Show(Cursor.Position)
        End Sub

        Private Function RowFilePath(en As FileEntry) As String
            Return If(_dirPath.Length > 0, IO.Path.Combine(ExportService.CodeDirOf(_dirPath), en.Name), "")
        End Function

        Private Function OpenRowFile(path As String) As String
            Return ShellActions.OpenFile(path)
        End Function

        ''' <summary>Chạy một thao tác trên file của dòng đang chọn và báo kết quả ở dòng trạng thái.</summary>
        Private Sub DoRowAction(action As Func(Of String, String), okMessage As String)
            If _current Is Nothing Then Return
            Dim err As String = action(RowFilePath(_current))
            If err Is Nothing Then SetMessage(okMessage) Else SetMessage(err, True)
        End Sub

        ' Lần vẽ đầu của bảng còn sót nét kẻ mặc định (nhất là tone Tối); vẽ lại sau khi bố cục ổn định
        Private Sub RepaintGridLater()
            Dim tm As New System.Windows.Forms.Timer() With {.Interval = 250}
            AddHandler tm.Tick, Sub()
                                    tm.Stop()
                                    tm.Dispose()
                                    _grid.Invalidate(True)
                                    _grid.Update()
                                End Sub
            tm.Start()
        End Sub

        Private Sub OpenSettings()
            Dim oldTheme As String = AppSettings.Current.Theme
            Dim oldLang As String = AppSettings.Current.Language
            Using dlg As New SettingsForm()
                If dlg.ShowDialog(Me) <> DialogResult.OK Then Return
            End Using
            SetMessage("Đã lưu cài đặt")
            If AppSettings.Current.Theme = oldTheme AndAlso AppSettings.Current.Language = oldLang Then Return
            If _busy Then
                SetMessage("Thay đổi giao diện sẽ được áp dụng khi mở lại VbaSync", True)
                Return
            End If
            If MessageDialog.Show(Me, "Cần khởi động lại VbaSync để áp dụng thay đổi giao diện." & vbCrLf & "Khởi động lại ngay?", "Setting",
                                  MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return
            Try
                Dim args As String = If(_filePath.Length > 0, """" & _filePath & """ """ & _dirPath.TrimEnd("\"c) & """", "")
                Process.Start(Application.ExecutablePath, args)
                Close()
            Catch ex As Exception
                SetMessage("Không khởi động lại được: " & ex.Message, True)
            End Try
        End Sub

        Private Sub SetBadge(refN As Integer, compile As CompileResult, isImport As Boolean)
            Dim parts As New List(Of String)()
            Dim bad As Boolean = False
            If refN = 0 Then
                parts.Add(Loc.T("Reference OK"))
            ElseIf refN > 0 Then
                parts.Add(Loc.T("Reference thiếu") & " " & refN)
                bad = True
            End If
            If isImport Then
                If compile Is Nothing OrElse Not compile.Ran Then
                    parts.Add(Loc.T("Chưa compile"))
                ElseIf compile.HasError Then
                    parts.Add(Loc.T("Compile lỗi"))
                    bad = True
                Else
                    parts.Add(Loc.T("Compile OK"))
                End If
            End If
            If parts.Count = 0 OrElse _filePath.Length = 0 Then Return
            _badges(_filePath) = Tuple.Create(String.Join(" · ", parts) & " · " & DateTime.Now.ToString("HH:mm"), bad)
            RefreshBadge()
        End Sub

        Private Sub RefreshBadge()
            If _lblBadge Is Nothing Then Return
            Dim b As Tuple(Of String, Boolean) = Nothing
            If _filePath.Length > 0 AndAlso _badges.TryGetValue(_filePath, b) Then
                _lblBadge.Text = b.Item1
                _lblBadge.ForeColor = If(b.Item2, MsgRed, MsgGreen)
            Else
                _lblBadge.Text = ""
            End If
        End Sub

        Private Sub SetMessage(text As String, Optional alert As Boolean = False)
            _msgBase = Loc.T(text)
            _msgAlert = alert
            ShowMessage()
        End Sub

        ' Có file đã tick bị ẩn thì báo thay cho thông báo thường (trừ lúc đang export)
        Private Sub ShowMessage()
            If _hiddenTicked > 0 AndAlso Not _busy Then
                _lblMsg.Text = Loc.T(_hiddenTicked & " file đã chọn đang bị ẩn")
                _lblMsg.ForeColor = MsgRed
            Else
                _lblMsg.Text = _msgBase
                _lblMsg.ForeColor = If(_msgAlert, MsgRed, MsgGreen)
            End If
        End Sub

        Private Sub OnGridCellValueChanged(sender As Object, e As DataGridViewCellEventArgs)
            If _rebuilding OrElse e.RowIndex < 0 OrElse e.ColumnIndex <> 0 Then Return
            Dim en As FileEntry = TryCast(_grid.Rows(e.RowIndex).Tag, FileEntry)
            If en Is Nothing Then Return
            If _busy Then
                ' Đang Export/Import: không đổi lựa chọn (nút Import không được sáng lại), trả ô tick về giá trị cũ
                _rebuilding = True
                Try
                    _grid.Rows(e.RowIndex).Cells(0).Value = en.Checked
                Finally
                    _rebuilding = False
                End Try
                Return
            End If
            en.Checked = CBool(_grid.Rows(e.RowIndex).Cells(0).Value)
            UpdateSummary()
        End Sub

        Private Sub OnGridSelectionChanged(sender As Object, e As EventArgs)
            If _rebuilding Then Return
            If _grid.CurrentRow IsNot Nothing Then
                _current = TryCast(_grid.CurrentRow.Tag, FileEntry)
                UpdateSummary()
            End If
        End Sub

        Private Sub OnGridCellPainting(sender As Object, e As DataGridViewCellPaintingEventArgs)
            If e.RowIndex = -1 Then
                e.Paint(e.CellBounds, e.PaintParts And Not DataGridViewPaintParts.Border)
                Using p As New Pen(Palette.RowLine)
                    e.Graphics.DrawLine(p, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1)
                End Using
                e.Handled = True
                Return
            End If

            ' Ô thường: tự vẽ nền và đường kẻ ngang, bỏ viền và khung focus mặc định (hiện thành khung trắng ở tone Tối)
            If e.RowIndex >= 0 AndAlso e.ColumnIndex <> 3 Then
                Dim isCur As Boolean = _grid.CurrentCell IsNot Nothing AndAlso _grid.CurrentCell.RowIndex = e.RowIndex
                Using bg As New SolidBrush(If(isCur, Palette.RowCurrent, Palette.Surface))
                    Dim lx As Integer = If(e.ColumnIndex = 0, 1, 0)
                    e.Graphics.FillRectangle(bg, e.CellBounds.X - lx, e.CellBounds.Y, e.CellBounds.Width + 1 + lx, e.CellBounds.Height + 1)
                End Using
                If e.ColumnIndex = 0 Then
                    e.Paint(e.CellBounds, e.PaintParts And Not (DataGridViewPaintParts.Background Or DataGridViewPaintParts.SelectionBackground Or
                                                                DataGridViewPaintParts.Border Or DataGridViewPaintParts.Focus Or DataGridViewPaintParts.ContentBackground))
                Else
                    TextRenderer.DrawText(e.Graphics, Convert.ToString(e.FormattedValue), If(e.CellStyle.Font, _grid.Font),
                                          New Rectangle(e.CellBounds.X + 15, e.CellBounds.Y, e.CellBounds.Width - 27, e.CellBounds.Height),
                                          e.CellStyle.ForeColor, TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or
                                          TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine)
                End If
                Using ln As New Pen(Palette.RowLine)
                    e.Graphics.DrawLine(ln, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1)
                End Using
                If e.RowIndex = 0 Then
                    Using top As New SolidBrush(If(isCur, Palette.RowCurrent, Palette.Surface))
                        e.Graphics.FillRectangle(top, e.CellBounds.X, e.CellBounds.Y, e.CellBounds.Width, 1)
                    End Using
                End If
                e.Handled = True
                Return
            End If

            If e.RowIndex >= 0 AndAlso e.ColumnIndex = 3 Then
                Dim en As FileEntry = TryCast(_grid.Rows(e.RowIndex).Tag, FileEntry)
                If en Is Nothing Then Return
                Using bg As New SolidBrush(If(_grid.CurrentCell IsNot Nothing AndAlso _grid.CurrentCell.RowIndex = e.RowIndex, Palette.RowCurrent, Palette.Surface))
                    Dim lx As Integer = If(e.ColumnIndex = 0, 1, 0)
                    e.Graphics.FillRectangle(bg, e.CellBounds.X - lx, e.CellBounds.Y, e.CellBounds.Width + 1 + lx, e.CellBounds.Height + 1)
                End Using
                Using ln As New Pen(Palette.RowLine)
                    e.Graphics.DrawLine(ln, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1)
                End Using

                Dim st As StatusStyle = StatusStyle.Of(en.Status)
                Using f As New Font(Loc.FontName, 9.0F, FontStyle.Bold)
                    Dim flags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine
                    Dim tw As Integer = TextRenderer.MeasureText(e.Graphics, st.Text, f, Size.Empty, flags).Width
                    Dim w As Integer = tw + 20
                    Dim h As Integer = 22
                    Dim r As New Rectangle(e.CellBounds.Left + 12, e.CellBounds.Top + (e.CellBounds.Height - h) \ 2, w, h)
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias
                    Using path As GraphicsPath = Palette.RoundRect(r, 11)
                        Using b As New SolidBrush(st.Back)
                            e.Graphics.FillPath(b, path)
                        End Using
                    End Using
                    TextRenderer.DrawText(e.Graphics, st.Text, f, r, st.Fore,
                                          flags Or TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
                End Using
                e.Handled = True
            End If
        End Sub

#End Region

    End Class

End Namespace
