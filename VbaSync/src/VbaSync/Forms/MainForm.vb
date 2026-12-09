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

    ''' <summary>Màn hình chính, phương án C "Hai phía". Giai đoạn 1: dữ liệu giả.</summary>
    Public Class MainForm
        Inherits Form

        <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
        Private Shared Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As String) As IntPtr
        End Function

        Private Const EM_SETCUEBANNER As Integer = &H1501

        ' Dữ liệu
        Private _entries As New List(Of FileEntry)
        Private _current As FileEntry
        Private _excelMode As Boolean = True
        Private _rebuilding As Boolean
        Private _filePath As String = ""
        Private _dirPath As String = ""
        Private _recent As RecentList
        Private _busy As Boolean

        ' Header
        Private _btnExcel As RoundButton
        Private _btnCad As RoundButton
        Private _btnSettings As RoundButton
        ' Hai thẻ
        Private _cardFile As CardPanel
        Private _cardDir As CardPanel
        Private _btnFileChange As RoundButton
        Private _btnDirOpen As RoundButton
        Private _btnDirChange As RoundButton
        Private _btnExport As RoundButton
        Private _btnImport As RoundButton
        ' Dải cảnh báo
        Private _alert As RoundPanel
        Private _alertTitle As Label
        Private _alertText As Label
        Private _alertLink As LinkLabel
        ' Thanh công cụ
        Private _btnSelChanged As RoundButton
        Private _btnSelAll As RoundButton
        Private _btnSelNone As RoundButton
        Private _btnRefresh As RoundButton
        Private _txtSearch As TextBox
        Private _btnDiff As RoundButton
        ' Danh sách
        Private _grid As DataGridView
        ' Dải dưới
        Private _cntAll As Label
        Private _cntMod As Label
        Private _cntNew As Label
        Private _cntBad As Label
        Private _lblMsg As Label
        Private _chkBackup As CheckBox
        Private _btnRestore As RoundButton
        Private _btnLog As RoundButton

        Private ReadOnly _fileMenu As New ContextMenuStrip()
        Private ReadOnly _dirMenu As New ContextMenuStrip()

        Public Sub New()
            Text = "VbaSync"
            AutoScaleMode = AutoScaleMode.None
            Font = New Font("Arial", 9.75F)
            BackColor = Palette.Bg
            ForeColor = Palette.Ink
            ClientSize = New Size(1200, 760)
            MinimumSize = New Size(1000, 600)
            StartPosition = FormStartPosition.CenterScreen
            Padding = New Padding(22, 18, 22, 18)

            BuildUi()
            LoadMode(True)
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
            l.Font = New Font("Arial", size, If(bold, FontStyle.Bold, FontStyle.Regular))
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
            Dim root As New TableLayoutPanel() With {
                .Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 6, .BackColor = Color.Transparent
            }
            root.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            For i As Integer = 0 To 5
                root.RowStyles.Add(If(i = 4, New RowStyle(SizeType.Percent, 100), New RowStyle(SizeType.AutoSize)))
            Next
            root.Controls.Add(BuildHeader(), 0, 0)
            root.Controls.Add(BuildCards(), 0, 1)
            root.Controls.Add(BuildAlert(), 0, 2)
            root.Controls.Add(BuildToolbar(), 0, 3)
            root.Controls.Add(BuildGrid(), 0, 4)
            root.Controls.Add(BuildFooter(), 0, 5)
            Controls.Add(root)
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

            Dim title As Label = NewLabel("VbaSync", Palette.Ink, 13.5F, True)
            title.Margin = New Padding(0, 0, 12, 0)
            t.Controls.Add(title, 0, 0)
            t.Controls.Add(NewLabel("Đồng bộ code VBA", Palette.Muted), 1, 0)

            _btnExcel = NewButton("Excel", ButtonKind.Dark)
            _btnCad = NewButton("CAD")
            _btnSettings = NewButton("Cài đặt")
            For Each b As RoundButton In {_btnExcel, _btnCad, _btnSettings}
                b.Anchor = AnchorStyles.Right
            Next
            _btnCad.Margin = New Padding(12, 0, 0, 0)
            _btnSettings.Margin = New Padding(12, 0, 0, 0)
            t.Controls.Add(_btnExcel, 3, 0)
            t.Controls.Add(_btnCad, 4, 0)
            t.Controls.Add(_btnSettings, 5, 0)

            AddHandler _btnExcel.Click, Sub() LoadMode(True)
            AddHandler _btnCad.Click, Sub() LoadMode(False)
            AddHandler _btnSettings.Click, Sub() SetMessage("Màn hình Cài đặt chưa làm")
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
            _cardFile.AddButton(_btnFileChange)

            _cardDir = New CardPanel() With {.Caption = "Thư mục code", .AccentColor = Palette.Orange, .Dock = DockStyle.Fill}
            _btnDirOpen = NewButton("Mở")
            _btnDirChange = NewButton("Đổi ▼")
            _cardDir.AddButton(_btnDirOpen)
            _cardDir.AddButton(_btnDirChange)

            Dim mid As New Panel() With {.Dock = DockStyle.Fill, .Height = 82, .BackColor = Color.Transparent}
            _btnExport = NewButton("Export →", ButtonKind.Orange, True)
            _btnImport = NewButton("← Import (0)", ButtonKind.Green, True)
            mid.Controls.Add(_btnExport)
            mid.Controls.Add(_btnImport)
            ' Hai nút nằm chính giữa khoảng trống giữa hai thẻ, cả ngang lẫn dọc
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

            t.Controls.Add(_cardFile, 0, 0)
            t.Controls.Add(mid, 1, 0)
            t.Controls.Add(_cardDir, 2, 0)

            AddHandler _btnFileChange.Click, Sub() ShowRecentMenu(_fileMenu, _btnFileChange, True)
            AddHandler _btnDirChange.Click, Sub() ShowRecentMenu(_dirMenu, _btnDirChange, False)
            AddHandler _btnDirOpen.Click, AddressOf OnOpenDir
            AddHandler _btnExport.Click, Sub() StartExport()
            AddHandler _btnImport.Click, Sub() SetMessage("Import chưa làm (giai đoạn 4)")
            Return t
        End Function

        Private Function BuildAlert() As Control
            _alert = New RoundPanel() With {
                .FillColor = ColorTranslator.FromHtml("#FDE3E5"),
                .BorderColor = ColorTranslator.FromHtml("#E5A5AA"),
                .Dock = DockStyle.Fill, .Height = 42,
                .Padding = New Padding(14, 0, 14, 0), .Margin = New Padding(0, 0, 0, 14)
            }
            Dim red As Color = ColorTranslator.FromHtml("#7D0F18")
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
                .Margin = New Padding(0), .Font = New Font("Arial", 9.75F, FontStyle.Bold)
            }
            t.Controls.Add(_alertTitle, 0, 0)
            t.Controls.Add(_alertText, 1, 0)
            t.Controls.Add(_alertLink, 2, 0)
            t.Dock = DockStyle.Fill
            _alert.Controls.Add(t)

            AddHandler _alertLink.LinkClicked, Sub() SetMessage("Cửa sổ so sánh chưa làm (giai đoạn 5)")
            Return _alert
        End Function

        Private Function BuildToolbar() As Control
            Dim t As TableLayoutPanel = NewTable(7)
            t.Margin = New Padding(0, 0, 0, 14)
            For i As Integer = 0 To 6
                If i = 3 Then
                    t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
                Else
                    t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
                End If
            Next

            _btnSelChanged = NewButton("Chọn file đã sửa")
            _btnSelAll = NewButton("Chọn tất cả")
            _btnSelNone = NewButton("Bỏ chọn")
            _btnRefresh = NewButton("Làm mới")
            _btnDiff = NewButton("Xem khác biệt")
            _btnSelChanged.Margin = New Padding(0, 0, 8, 0)
            _btnSelAll.Margin = New Padding(0, 0, 8, 0)
            _btnRefresh.Margin = New Padding(0, 0, 8, 0)

            Dim box As New RoundPanel() With {
                .FillColor = Color.White, .BorderColor = Palette.BtnBorder, .Radius = 6,
                .Size = New Size(200, 34), .Margin = New Padding(0, 0, 8, 0)
            }
            _txtSearch = New TextBox() With {.BorderStyle = BorderStyle.None, .BackColor = Color.White}
            box.Controls.Add(_txtSearch)
            AddHandler box.Resize, Sub() _txtSearch.SetBounds(10, (box.Height - _txtSearch.Height) \ 2, box.Width - 20, _txtSearch.Height)
            AddHandler _txtSearch.HandleCreated, Sub() SendMessage(_txtSearch.Handle, EM_SETCUEBANNER, New IntPtr(1), "Tìm tên file...")
            _txtSearch.SetBounds(10, (34 - _txtSearch.Height) \ 2, 180, _txtSearch.Height)

            t.Controls.Add(_btnSelChanged, 0, 0)
            t.Controls.Add(_btnSelAll, 1, 0)
            t.Controls.Add(_btnSelNone, 2, 0)
            t.Controls.Add(_btnRefresh, 4, 0)
            t.Controls.Add(box, 5, 0)
            t.Controls.Add(_btnDiff, 6, 0)

            AddHandler _btnSelChanged.Click, Sub() ApplyCheck(Function(en) en.Status = FileStatus.Modified OrElse en.Status = FileStatus.NewFile)
            AddHandler _btnSelAll.Click, Sub() ApplyCheck(Function(en) True)
            AddHandler _btnSelNone.Click, Sub() ApplyCheck(Function(en) False)
            AddHandler _btnRefresh.Click, Sub()
                                              If _dirPath.Length > 0 Then _entries = ExportService.LoadEntries(_dirPath)
                                              RefreshGrid()
                                              SetMessage("Đã làm mới danh sách")
                                          End Sub
            AddHandler _btnDiff.Click, Sub() OpenCompare()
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
                .BorderStyle = BorderStyle.None, .BackgroundColor = Color.White,
                .CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                .ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                .GridColor = Palette.RowLine, .EnableHeadersVisualStyles = False,
                .ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                .ColumnHeadersHeight = 36, .EditMode = DataGridViewEditMode.EditOnEnter,
                .AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            }
            _grid.RowTemplate.Height = 50

            Dim pad As New Padding(12, 0, 12, 0)
            With _grid.ColumnHeadersDefaultCellStyle
                .BackColor = Color.White : .ForeColor = Palette.Muted
                .SelectionBackColor = Color.White : .SelectionForeColor = Palette.Muted
                .Font = New Font("Arial", 9.0F, FontStyle.Bold)
                .Padding = pad : .Alignment = DataGridViewContentAlignment.MiddleLeft
            End With
            With _grid.DefaultCellStyle
                .BackColor = Color.White : .ForeColor = Palette.Ink
                .SelectionBackColor = Palette.RowCurrent : .SelectionForeColor = Palette.Ink
                .Padding = pad : .Alignment = DataGridViewContentAlignment.MiddleLeft
            End With

            Dim chk As New DataGridViewCheckBoxColumn() With {.HeaderText = "Chọn", .MinimumWidth = 60}
            Dim colName As New DataGridViewTextBoxColumn() With {.HeaderText = "Tên file", .ReadOnly = True}
            colName.DefaultCellStyle.Font = New Font("Arial", 9.75F, FontStyle.Bold)
            Dim colType As New DataGridViewTextBoxColumn() With {.HeaderText = "Loại", .ReadOnly = True}
            Dim colStatus As New DataGridViewTextBoxColumn() With {.HeaderText = "Trạng thái", .ReadOnly = True}
            Dim colTime As New DataGridViewTextBoxColumn() With {.HeaderText = "Sửa lúc", .ReadOnly = True}
            Dim colLines As New DataGridViewTextBoxColumn() With {.HeaderText = "Dòng", .ReadOnly = True}
            _grid.Columns.AddRange(chk, colName, colType, colStatus, colTime, colLines)
            ResetColumnWeights()
            AddHandler _grid.SizeChanged, Sub() ResetColumnWeights()

            host.Controls.Add(_grid)

            AddHandler _grid.CurrentCellDirtyStateChanged,
                Sub()
                    If _grid.IsCurrentCellDirty AndAlso _grid.CurrentCell IsNot Nothing AndAlso _grid.CurrentCell.ColumnIndex = 0 Then
                        _grid.CommitEdit(DataGridViewDataErrorContexts.Commit)
                    End If
                End Sub
            AddHandler _grid.CellValueChanged, AddressOf OnGridCellValueChanged
            AddHandler _grid.SelectionChanged, AddressOf OnGridSelectionChanged
            AddHandler _grid.CellPainting, AddressOf OnGridCellPainting
            AddHandler _grid.CellDoubleClick,
                Sub(s, e)
                    If e.RowIndex >= 0 AndAlso e.ColumnIndex > 0 Then OpenCompare()
                End Sub
            Return host
        End Function

        Private Function BuildFooter() As Control
            Dim t As TableLayoutPanel = NewTable(6)
            t.Margin = New Padding(0)
            t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            For i As Integer = 1 To 3
                t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
            Next

            Dim counts As New FlowLayoutPanel() With {
                .AutoSize = True, .WrapContents = False, .BackColor = Color.Transparent,
                .Margin = New Padding(0), .Anchor = AnchorStyles.Left
            }
            _cntAll = AddCount(counts, "Tất cả: ", Palette.Muted)
            _cntMod = AddCount(counts, "Đã sửa: ", ColorTranslator.FromHtml("#8A4300"))
            _cntNew = AddCount(counts, "Mới: ", ColorTranslator.FromHtml("#0A4F96"))
            _cntBad = AddCount(counts, "Xung đột: ", ColorTranslator.FromHtml("#A1131F"))
            t.Controls.Add(counts, 0, 0)

            Dim sep As Label = NewLabel("|", Palette.Muted)
            sep.Margin = New Padding(12, 0, 12, 0)
            t.Controls.Add(sep, 1, 0)

            _lblMsg = NewLabel("", Palette.Muted)
            _lblMsg.AutoSize = False
            _lblMsg.Height = 20
            _lblMsg.AutoEllipsis = True
            _lblMsg.TextAlign = ContentAlignment.MiddleLeft
            _lblMsg.Anchor = AnchorStyles.Left Or AnchorStyles.Right
            t.Controls.Add(_lblMsg, 2, 0)

            _chkBackup = New CheckBox() With {
                .Text = "Backup trước khi import", .Checked = True, .AutoSize = True,
                .BackColor = Color.Transparent, .ForeColor = Palette.Muted,
                .Anchor = AnchorStyles.Right, .Margin = New Padding(0, 0, 12, 0)
            }
            _btnRestore = NewButton("Khôi phục backup")
            _btnRestore.Margin = New Padding(0, 0, 12, 0)
            _btnLog = NewButton("Xem log")
            t.Controls.Add(_chkBackup, 3, 0)
            t.Controls.Add(_btnRestore, 4, 0)
            t.Controls.Add(_btnLog, 5, 0)

            AddHandler _btnRestore.Click, Sub() SetMessage("Khôi phục backup chưa làm (giai đoạn 4)")
            AddHandler _btnLog.Click, Sub() OpenLog()
            Return t
        End Function

        Private Shared Function AddCount(host As FlowLayoutPanel, caption As String, color As Color) As Label
            Dim cap As Label = NewLabel(caption, color)
            Dim num As Label = NewLabel("0", color, 9.75F, True)
            num.Margin = New Padding(0, 0, 14, 0)
            host.Controls.Add(cap)
            host.Controls.Add(num)
            Return num
        End Function

#End Region

#Region "Menu Gần đây và chọn file"

        Private Sub BuildRecentMenu(menu As ContextMenuStrip, items As IEnumerable(Of String), isFile As Boolean)
            menu.Items.Clear()
            menu.Font = New Font("Arial", 9.75F)
            Dim header As New ToolStripMenuItem("Gần đây") With {.Enabled = False}
            menu.Items.Add(header)
            menu.Items.Add(New ToolStripSeparator())
            For Each path As String In items
                Dim p As String = path
                Dim it As New ToolStripMenuItem(p)
                AddHandler it.Click, Sub() PickRecent(p, isFile)
                menu.Items.Add(it)
            Next
            menu.Items.Add(New ToolStripSeparator())
            Dim other As New ToolStripMenuItem("Chọn khác...") With {.Font = New Font(menu.Font, FontStyle.Bold)}
            AddHandler other.Click, Sub() If isFile Then ChooseFile() Else ChooseDir()
            menu.Items.Add(other)
            menu.MinimumSize = New Size(280, 0)
        End Sub

        Private Sub ShowRecentMenu(menu As ContextMenuStrip, anchor As Control, isFile As Boolean)
            If _busy Then Return
            Dim items As IEnumerable(Of String) =
                If(isFile, _recent.Pairs.Select(Function(p) p.File), _recent.Pairs.Select(Function(p) p.Dir)).Distinct()
            BuildRecentMenu(menu, items, isFile)
            menu.Show(anchor, New Point(anchor.Width - Math.Max(menu.Width, 280), anchor.Height + 4))
        End Sub

        Private Sub PickRecent(path As String, isFile As Boolean)
            If isFile Then
                Dim pair As RecentPair = _recent.FindByFile(path)
                _filePath = path
                _dirPath = If(pair IsNot Nothing, pair.Dir, DefaultDirFor(path))
            Else
                _dirPath = path
            End If
            ApplyPaths()
        End Sub

        Private Shared Function DefaultDirFor(filePath As String) As String
            Return IO.Path.Combine(IO.Path.GetDirectoryName(filePath), "src", IO.Path.GetFileNameWithoutExtension(filePath))
        End Function

        Private Sub ChooseFile()
            Using dlg As New OpenFileDialog() With {
                .Title = "Chọn file VBA", .Filter = "File Excel có VBA (*.xlsm;*.xlam)|*.xlsm;*.xlam|Tất cả file|*.*"
            }
                If _filePath.Length > 0 Then dlg.InitialDirectory = IO.Path.GetDirectoryName(_filePath)
                If dlg.ShowDialog(Me) <> DialogResult.OK Then Return
                Dim pair As RecentPair = _recent.FindByFile(dlg.FileName)
                _filePath = dlg.FileName
                _dirPath = If(pair IsNot Nothing, pair.Dir, DefaultDirFor(dlg.FileName))
                ApplyPaths()
            End Using
        End Sub

        Private Sub ChooseDir()
            Using dlg As New FolderBrowserDialog() With {.Description = "Chọn thư mục code", .ShowNewFolderButton = True}
                If _dirPath.Length > 0 AndAlso Directory.Exists(_dirPath) Then dlg.SelectedPath = _dirPath
                If dlg.ShowDialog(Me) <> DialogResult.OK Then Return
                _dirPath = dlg.SelectedPath
                ApplyPaths()
            End Using
        End Sub

        Private Sub ApplyPaths()
            SetFileCard(_filePath)
            SetDirCard(_dirPath)
            _entries = ExportService.LoadEntries(_dirPath)
            _current = Nothing
            RefreshGrid()
            Dim m As Manifest = If(_dirPath.Length > 0, Manifest.Load(_dirPath), Nothing)
            If m IsNot Nothing Then
                SetMessage("Sẵn sàng · Export lần cuối " & FormatTime(m.ExportedAt))
            ElseIf _filePath.Length > 0 Then
                SetMessage("Sẵn sàng · Chưa export lần nào")
            Else
                SetMessage("Chưa chọn file VBA")
            End If
        End Sub

        Private Shared Function FormatTime(stamp As String) As String
            Dim d As DateTime
            If DateTime.TryParse(stamp, d) Then Return d.ToString("HH:mm")
            Return "?"
        End Function

        Private Sub SetFileCard(path As String)
            If path.Length = 0 Then
                _cardFile.Title = "Chưa chọn file"
                _cardFile.SubPath = ""
            Else
                _cardFile.Title = IO.Path.GetFileName(path)
                _cardFile.SubPath = IO.Path.GetDirectoryName(path)
            End If
        End Sub

        Private Sub SetDirCard(path As String)
            If path.Length = 0 Then
                _cardDir.Title = "Chưa chọn thư mục"
                _cardDir.SubPath = ""
                Return
            End If
            Dim parts As String() = path.TrimEnd("\"c).Split("\"c)
            Dim n As Integer = parts.Length
            _cardDir.Title = If(n >= 2, parts(n - 2) & "\" & parts(n - 1), path)
            _cardDir.SubPath = path
        End Sub

#End Region

#Region "Export"

        Private Sub SetBusy(busy As Boolean)
            _busy = busy
            _btnExport.Enabled = Not busy
            _btnFileChange.Enabled = Not busy
            _btnDirChange.Enabled = Not busy
            _btnExcel.Enabled = Not busy
            _btnCad.Enabled = Not busy
            Cursor = If(busy, Cursors.AppStarting, Cursors.Default)
        End Sub

        Private Sub StartExport()
            If _busy Then Return
            If Not _excelMode Then
                SetMessage("CAD chưa làm (giai đoạn 6)")
                Return
            End If
            If _filePath.Length = 0 OrElse _dirPath.Length = 0 Then
                SetMessage("Hãy chọn file VBA và thư mục code trước")
                Return
            End If
            Dim ext As String = IO.Path.GetExtension(_filePath).ToLowerInvariant()
            If ext <> ".xlsm" AndAlso ext <> ".xlam" Then
                SetMessage("Chỉ hỗ trợ file .xlsm và .xlam")
                Return
            End If

            Dim file As String = _filePath
            Dim outDir As String = _dirPath
            Dim tempDir As String = IO.Path.Combine(IO.Path.GetTempPath(), "VbaSync", "export_" & Guid.NewGuid().ToString("N"))

            SetBusy(True)
            SetMessage("Đang export")
            AppData.Log("Export bắt đầu: " & file & " -> " & outDir)

            Dim worker As New Thread(
                Sub()
                    Dim comps As List(Of ExportedComponent) = Nothing
                    Dim errText As String = Nothing
                    Try
                        comps = New ExcelHost().Export(
                            file, tempDir, Sub(msg) PostToUi(Sub() SetMessage(msg)),
                            Function(attempt) CStr(Invoke(New Func(Of String)(Function() AskPassword(file, attempt)))))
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

        ''' <summary>Chạy trên luồng giao diện: hỏi mật khẩu project VBA, trả về Nothing nếu hủy.</summary>
        Private Function AskPassword(file As String, attempt As Integer) As String
            Activate()
            Using dlg As New PasswordForm(IO.Path.GetFileName(file), attempt, 3)
                If dlg.ShowDialog(Me) = DialogResult.OK Then Return dlg.Password
                Return Nothing
            End Using
        End Function

        Private Sub PostToUi(action As Action)
            If IsDisposed OrElse Not IsHandleCreated Then Return
            BeginInvoke(action)
        End Sub

        Private Sub FinishExport(file As String, outDir As String, tempDir As String,
                                 comps As List(Of ExportedComponent), errText As String)
            Try
                If errText IsNot Nothing Then
                    AppData.Log("Export thất bại: " & errText.Replace(vbCrLf, " "))
                    SetMessage("Export thất bại")
                    MessageBox.Show(Me, errText, "Export thất bại", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                    Return
                End If

                Dim plan As ExportService.Plan = ExportService.Prepare(file, tempDir, outDir, comps)
                If plan.Overwrites.Count > 0 Then
                    Dim shown As IEnumerable(Of String) = plan.Overwrites.Take(10)
                    Dim more As String = If(plan.Overwrites.Count > 10, vbCrLf & "... và " & (plan.Overwrites.Count - 10) & " file khác", "")
                    Dim ask As DialogResult = MessageBox.Show(Me,
                        "Các file sau trong thư mục code đã bị sửa và sẽ bị ghi đè bằng code trong file VBA:" & vbCrLf & vbCrLf &
                        String.Join(vbCrLf, shown) & more & vbCrLf & vbCrLf & "Tiếp tục export?",
                        "Xác nhận ghi đè", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
                    If ask <> DialogResult.Yes Then
                        AppData.Log("Export bị hủy vì không đồng ý ghi đè")
                        SetMessage("Đã hủy export")
                        Return
                    End If
                End If

                ExportService.Commit(plan)
                _recent.Add(file, outDir)
                _entries = ExportService.LoadEntries(outDir)
                _current = Nothing
                RefreshGrid()
                SetMessage("Đã export " & comps.Count & " component lúc " & DateTime.Now.ToString("HH:mm"))
                AppData.Log("Export xong: " & comps.Count & " component, ghi đè " & plan.Overwrites.Count & " file")
            Catch ex As Exception
                AppData.Log(ex.ToString())
                SetMessage("Export thất bại")
                MessageBox.Show(Me, "Không ghi được vào thư mục code:" & vbCrLf & ex.Message, "Export thất bại",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Finally
                ExportService.CleanTemp(tempDir)
                SetBusy(False)
                Activate()
            End Try
        End Sub

        Private Sub OpenLog()
            If File.Exists(AppData.LogPath) Then
                Process.Start("notepad.exe", """" & AppData.LogPath & """")
            Else
                SetMessage("Chưa có log")
            End If
        End Sub

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            ' Bố cục ban đầu được tính lúc cửa sổ chưa hiện, đặt lại tỉ lệ cột sau khi đã hiện
            BeginInvoke(New Action(Sub()
                                       ResetColumnWeights()
                                       _grid.Invalidate()
                                   End Sub))
        End Sub

        Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
            If _busy Then
                e.Cancel = True
                SetMessage("Đang export, vui lòng đợi xong rồi đóng")
            End If
            MyBase.OnFormClosing(e)
        End Sub

#End Region

#Region "Dữ liệu và hành vi"

        Private Sub LoadMode(excel As Boolean)
            _excelMode = excel
            _btnExcel.Kind = If(excel, ButtonKind.Dark, ButtonKind.Normal)
            _btnCad.Kind = If(excel, ButtonKind.Normal, ButtonKind.Dark)
            ' Viền trên thẻ trái: Excel xanh lá, CAD xanh dương. Thẻ phải luôn màu cam
            _cardFile.AccentColor = If(excel, Palette.Green, Palette.Blue)
            _cardFile.Invalidate()
            ' Export cùng màu thẻ Thư mục code (cam), Import cùng màu thẻ File VBA (xanh lá với Excel, xanh dương với CAD)
            _btnExport.Kind = ButtonKind.Orange
            _btnImport.Kind = If(excel, ButtonKind.Green, ButtonKind.Blue)
            _txtSearch.Text = ""
            _current = Nothing

            If excel Then
                If _recent Is Nothing Then _recent = RecentList.Load()
                If _filePath.Length = 0 AndAlso _recent.Pairs.Count > 0 Then
                    _filePath = _recent.Pairs(0).File
                    _dirPath = _recent.Pairs(0).Dir
                End If
                ApplyPaths()
            Else
                _entries = New List(Of FileEntry)()
                _cardFile.Title = "Chưa chọn file"
                _cardFile.SubPath = ""
                _cardDir.Title = "Chưa chọn thư mục"
                _cardDir.SubPath = ""
                RefreshGrid()
                SetMessage("CAD chưa làm (giai đoạn 6)")
            End If
        End Sub


        Private Function Matches(entry As FileEntry) As Boolean
            Dim q As String = _txtSearch.Text.Trim()
            Return q.Length = 0 OrElse entry.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
        End Function

        Private Sub RefreshGrid()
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
            UpdateSummary()
        End Sub

        Private ReadOnly _columnWeights As Single() = {8.0F, 32.0F, 16.0F, 20.0F, 14.0F, 10.0F}
        Private _resettingWeights As Boolean

        ''' <summary>
        ''' DataGridView ở chế độ Fill tự ghi đè FillWeight mỗi khi thanh cuộn dọc ẩn/hiện (Rows.Clear rồi Add lại),
        ''' làm tỉ lệ cột lệch dần sau mỗi lần làm mới. Đặt lại tỉ lệ chuẩn để cột luôn đứng yên.
        ''' </summary>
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
            _cntAll.Text = _entries.Count.ToString()
            _cntMod.Text = _entries.Where(Function(x) x.Status = FileStatus.Modified).Count().ToString()
            _cntNew.Text = _entries.Where(Function(x) x.Status = FileStatus.NewFile).Count().ToString()
            Dim conflicts As List(Of FileEntry) = _entries.Where(Function(x) x.Status = FileStatus.Conflict).ToList()
            _cntBad.Text = conflicts.Count.ToString()

            Dim ticked As Integer = _entries.Where(Function(x) x.Checked).Count()
            _btnImport.Text = "← Import (" & ticked & ")"
            _btnImport.Enabled = ticked > 0

            _btnDiff.Enabled = _current IsNot Nothing AndAlso _current.Status <> FileStatus.Unchanged

            _alert.Visible = conflicts.Count > 0
            If conflicts.Count > 0 Then
                _alertTitle.Text = conflicts.Count & " file xung đột:"
                _alertText.Text = String.Join(", ", conflicts.Select(Function(x) x.Name)) &
                                  " đã sửa ở cả hai bên. Hãy so sánh trước khi import"
            End If
        End Sub

        Private Sub ApplyCheck(predicate As Func(Of FileEntry, Boolean))
            For Each en As FileEntry In _entries
                If Matches(en) Then en.Checked = predicate(en)
            Next
            RefreshGrid()
        End Sub

        Private Sub OpenCompare()
            If _current Is Nothing OrElse _current.Status = FileStatus.Unchanged Then Return
            SetMessage("Cửa sổ so sánh chưa làm (giai đoạn 5)")
        End Sub

        Private Sub OnOpenDir(sender As Object, e As EventArgs)
            Dim path As String = _cardDir.SubPath
            If path.Length > 0 AndAlso Directory.Exists(path) Then
                Process.Start("explorer.exe", """" & path & """")
                SetMessage("Đã mở thư mục code")
            Else
                SetMessage("Thư mục chưa tồn tại (dữ liệu giả)")
            End If
        End Sub

        Private Sub SetMessage(text As String)
            _lblMsg.Text = text
        End Sub

        Private Sub OnGridCellValueChanged(sender As Object, e As DataGridViewCellEventArgs)
            If _rebuilding OrElse e.RowIndex < 0 OrElse e.ColumnIndex <> 0 Then Return
            Dim en As FileEntry = TryCast(_grid.Rows(e.RowIndex).Tag, FileEntry)
            If en Is Nothing Then Return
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
            ' Đường kẻ dưới tiêu đề cột
            If e.RowIndex = -1 Then
                e.Paint(e.ClipBounds, e.PaintParts)
                Using p As New Pen(Palette.RowLine)
                    e.Graphics.DrawLine(p, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1)
                End Using
                e.Handled = True
                Return
            End If

            ' Cột Trạng thái: vẽ nhãn màu dạng pill
            If e.RowIndex >= 0 AndAlso e.ColumnIndex = 3 Then
                Dim en As FileEntry = TryCast(_grid.Rows(e.RowIndex).Tag, FileEntry)
                If en Is Nothing Then Return
                Using bg As New SolidBrush(If(_grid.CurrentCell IsNot Nothing AndAlso _grid.CurrentCell.RowIndex = e.RowIndex, Palette.RowCurrent, Color.White))
                    e.Graphics.FillRectangle(bg, e.CellBounds)
                End Using
                Using ln As New Pen(Palette.RowLine)
                    e.Graphics.DrawLine(ln, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1)
                End Using

                Dim st As StatusStyle = StatusStyle.Of(en.Status)
                Using f As New Font("Arial", 9.0F, FontStyle.Bold)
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
