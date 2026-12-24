Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.IO
Imports System.Threading
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core
Imports VbaSync.Hosts

Namespace Forms

    ''' <summary>Chế độ Compare của cửa sổ chính: chọn hai file VBA cùng loại (A cũ, B mới), so sánh code từng component.</summary>
    Public NotInheritable Class ComparePanel
        Inherits Panel

        Private Const EM_SETCUEBANNER As Integer = &H1501
        Private Shared ReadOnly MsgRed As Color = Palette.MsgRed
        Private Shared ReadOnly MsgGreen As Color = Palette.MsgGreen
        Private ReadOnly _columnWeights As Single() = {7.0F, 26.0F, 22.0F, 16.0F, 14.0F, 14.0F, 1.0F, 1.0F, 1.0F, 1.0F}
        ' Danh sách toàn bản vẽ .dwg: ẩn Dòng A/B, hiện số chỗ khác theo nhóm đối tượng
        Private ReadOnly _dwgWeights As Single() = {7.0F, 24.0F, 14.0F, 15.0F, 1.0F, 1.0F, 15.0F, 15.0F, 15.0F, 15.0F}
        Private Const FirstGroupColumn As Integer = 6
        Private Shared ReadOnly DwgGroups As String() = {"Block", "Chữ", "Kích thước", "Hình học"}
        Private ReadOnly _legend As New FlowLayoutPanel()
        Private _dwgColumns As Boolean

        ''' <summary>Danh sách Gần đây riêng của tab Compare (recent_compare.json), không dính với tab Sync.</summary>
        Private ReadOnly _recent As RecentList = LoadRecent()
        Private _fileA As String = ""
        Private _fileB As String = ""
        Private _items As New List(Of CompareItem)
        Private _current As CompareItem
        Private _filter As CmpStatus?
        Private _busy As Boolean
        Private _progress As ProgressDialog
        Private _cancel As CancelSource
        Private _rebuilding As Boolean
        Private _resettingWeights As Boolean
        Private _hasResult As Boolean

        Private _cardA As CardPanel
        Private _cardB As CardPanel
        Private _btnChangeA As RoundButton
        Private _btnChangeB As RoundButton
        Private _btnRun As RoundButton
        Private _btnSwap As RoundButton
        Private _btnRefreshNone As RoundButton
        Private _btnDiff As RoundButton
        Private _btnExport As RoundButton
        Private _btnSelDiff As RoundButton
        Private _btnSelAll As RoundButton
        Private _btnSelNone As RoundButton
        Private _txtSearch As TextBox
        Private _grid As DataGridView
        Private _fAll As FilterButton
        Private _fDiff As FilterButton
        Private _fA As FilterButton
        Private _fB As FilterButton
        Private _lblMsg As Label
        Private _msgBase As String = ""
        Private _msgAlert As Boolean
        Private _hiddenTicked As Integer
        Private ReadOnly _menuA As New ContextMenuStrip()
        Private ReadOnly _menuB As New ContextMenuStrip()

        Public Event BusyChanged(busy As Boolean)

        ''' <summary>Trạng thái hai thẻ đổi (chọn, xóa chọn, đổi bên), để cửa sổ chính cập nhật nút Xóa chọn.</summary>
        Public Event StateChanged()

        Public ReadOnly Property HasFiles As Boolean
            Get
                Return _fileA.Length > 0 OrElse _fileB.Length > 0
            End Get
        End Property

        ''' <summary>Nút Xóa chọn: bỏ file ở cả hai thẻ và xóa kết quả so sánh (không đụng tới file trên đĩa).</summary>
        Public Sub ClearFiles()
            If _busy Then Return
            _fileA = ""
            _fileB = ""
            SaveFiles()
            _filter = Nothing
            _txtSearch.Text = ""
            ClearResult()
            ApplyKind()
            UpdateButtons()
            SetMessage("Đã bỏ chọn hai file ở tab Compare")
        End Sub

        Public ReadOnly Property IsBusy As Boolean
            Get
                Return _busy
            End Get
        End Property

        Public Sub New()
            BackColor = Color.Transparent
            Dim root As New TableLayoutPanel() With {
                .Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 6, .BackColor = Color.Transparent
            }
            root.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            For i As Integer = 0 To 5
                root.RowStyles.Add(If(i = 3, New RowStyle(SizeType.Percent, 100), New RowStyle(SizeType.AutoSize)))
            Next
            root.Controls.Add(BuildCards(), 0, 0)
            root.Controls.Add(BuildOptionsBar(), 0, 1)
            root.Controls.Add(BuildToolbar(), 0, 2)
            root.Controls.Add(BuildGrid(), 0, 3)
            root.Controls.Add(BuildFilterRow(), 0, 4)
            root.Controls.Add(BuildFooter(), 0, 5)
            Controls.Add(root)
            Palette.SkinMenu(_menuA)
            Palette.SkinMenu(_menuB)
            RestoreFiles()
            ApplyKind()
            SetMessage(If(_fileA.Length > 0 AndAlso _fileB.Length > 0, "Bấm So sánh để bắt đầu", "Chọn hai file cùng loại rồi bấm So sánh"))
            RefreshGrid()
        End Sub

        ''' <summary>Nạp lại File A và File B của lần dùng trước (bỏ qua file đã mất hoặc không còn so sánh được với nhau).</summary>
        Private Sub RestoreFiles()
            Dim s As AppSettings = AppSettings.Current
            Dim a As String = If(s.CompareFileA, "")
            Dim b As String = If(s.CompareFileB, "")
            If a.Length > 0 AndAlso Not PathUsable(a) Then a = ""
            If b.Length > 0 AndAlso Not PathUsable(b) Then b = ""
            If a.Length > 0 AndAlso b.Length > 0 AndAlso Not CompareService.CompatiblePaths(a, b) Then b = ""
            _fileA = a
            _fileB = b
        End Sub

        ''' <summary>Thư mục có sẵn, hoặc file được hỗ trợ có sẵn.</summary>
        Private Shared Function PathUsable(p As String) As Boolean
            Return CompareService.IsDir(p) OrElse (File.Exists(p) AndAlso CompareService.IsSupported(p))
        End Function

        Private Sub SaveFiles()
            Dim s As AppSettings = AppSettings.Current
            s.CompareFileA = _fileA
            s.CompareFileB = _fileB
            s.Save()
        End Sub

        ''' <summary>Phím F5: so sánh lại hai file đang chọn.</summary>
        Public Sub RunCompare()
            If Not _busy AndAlso _fileA.Length > 0 AndAlso _fileB.Length > 0 Then StartCompare()
        End Sub

#Region "Dựng giao diện"

        Private Shared Function NewButton(text As String, Optional kind As ButtonKind = ButtonKind.Normal,
                                          Optional bold As Boolean = False) As RoundButton
            Dim b As New RoundButton() With {.Text = text, .Kind = kind, .BoldText = bold}
            b.Size = b.GetPreferredSize(Size.Empty)
            Return b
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

        Private Function BuildCards() As Control
            Dim t As TableLayoutPanel = NewTable(3)
            t.Margin = New Padding(0, 0, 0, 14)
            t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 174))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))

            _cardA = New CardPanel() With {.Caption = "File A · Cũ", .Dock = DockStyle.Fill}
            _btnChangeA = NewButton("Đổi ▼")
            _cardA.AddButton(_btnChangeA)
            _cardB = New CardPanel() With {.Caption = "File B · Mới", .Dock = DockStyle.Fill}
            _btnChangeB = NewButton("Đổi ▼")
            _cardB.AddButton(_btnChangeB)
            _cardA.ButtonsTopRight = True
            _cardB.ButtonsTopRight = True

            Dim mid As New Panel() With {.Dock = DockStyle.Fill, .Height = 106, .BackColor = Color.Transparent}
            _btnRun = NewButton("So sánh (F5)", ButtonKind.Dark, True)
            _btnSwap = NewButton("Đổi bên")
            _btnSwap.SymbolText = "⇄"
            mid.Controls.Add(_btnRun)
            mid.Controls.Add(_btnSwap)
            Dim place As Action =
                Sub()
                    Const bw As Integer = 130, bh As Integer = 34, gap As Integer = 8
                    Dim x As Integer = (mid.Width - bw) \ 2
                    Dim y As Integer = (mid.Height - (bh * 2 + gap)) \ 2
                    _btnRun.SetBounds(x, y, bw, bh)
                    _btnSwap.SetBounds(x, y + bh + gap, bw, bh)
                End Sub
            AddHandler mid.Resize, Sub() place()
            place()

            ' Cạnh ngoài của hai thẻ sát lề (margin 0) để thẳng hàng với danh sách; cạnh trong giữ 3 như cũ
            _cardA.Margin = New Padding(0, 3, 3, 3)
            _cardB.Margin = New Padding(3, 3, 0, 3)
            t.Controls.Add(_cardA, 0, 0)
            t.Controls.Add(mid, 1, 0)
            t.Controls.Add(_cardB, 2, 0)

            AddHandler _cardA.FilesDropped, Sub(s, p) OnCardDrop(p, True)
            AddHandler _cardB.FilesDropped, Sub(s, p) OnCardDrop(p, False)
            AddHandler _btnChangeA.Click, Sub() ShowMenu(_menuA, _btnChangeA, True)
            AddHandler _btnChangeB.Click, Sub() ShowMenu(_menuB, _btnChangeB, False)
            AddHandler _btnRun.Click, Sub() StartCompare()
            AddHandler _btnSwap.Click, Sub() SwapSides()
            Return t
        End Function

        Private _opts As CompareOptions = CompareOptions.FromSettings()
        Private _lblOpts As Label
        Private _btnOpts As RoundButton

        ''' <summary>Dòng tóm tắt Tùy chọn so sánh dưới hai thẻ; nút "Tùy chọn" (icon thanh trượt + chữ) mở hộp thoại.</summary>
        Private Function BuildOptionsBar() As Control
            Dim host As New RoundPanel() With {
                .Dock = DockStyle.Fill, .Height = 44, .Margin = New Padding(0, 0, 0, 14), .Padding = New Padding(14, 0, 8, 0)
            }
            _btnOpts = NewButton("Tùy chọn")
            If FontFamily.Families.Any(Function(f) f.Name = "Segoe MDL2 Assets") Then
                _btnOpts.SymbolFamily = "Segoe MDL2 Assets"
                _btnOpts.SymbolSize = 12.0F
                _btnOpts.SymbolText = ChrW(&HE9E9)
            Else
                _btnOpts.SymbolText = ChrW(&H2699)
            End If
            _btnOpts.Height = 30
            Dim tt As New ToolTip()
            TipFont.Apply(tt)
            tt.SetToolTip(_btnOpts, Loc.T("Tùy chọn so sánh"))
            _lblOpts = New Label() With {
                .AutoSize = False, .Dock = DockStyle.Fill, .TextAlign = ContentAlignment.MiddleLeft, .AutoEllipsis = True,
                .ForeColor = Palette.Ink, .BackColor = Color.Transparent, .Font = New Font(Loc.FontName, 9.75F)
            }
            host.Controls.Add(_lblOpts)
            host.Controls.Add(_btnOpts)
            ' Nút nằm giữa chiều cao khung, sát lề phải
            Dim place As Action =
                Sub()
                    _btnOpts.Location = New Point(host.Width - _btnOpts.Width - 8, (host.Height - _btnOpts.Height) \ 2)
                    _lblOpts.Width = Math.Max(0, _btnOpts.Left - 14 - 8)
                End Sub
            _lblOpts.Dock = DockStyle.None
            _lblOpts.Location = New Point(14, 0)
            AddHandler host.Resize, Sub() place()
            AddHandler _btnOpts.SizeChanged, Sub() place()
            AddHandler host.SizeChanged, Sub() _lblOpts.Height = host.Height
            place()
            AddHandler _btnOpts.Click, Sub() ShowOptionsDialog()
            AddHandler _lblOpts.Click, Sub() ShowOptionsDialog()
            Return host
        End Function
        Private Sub UpdateOptionsBar()
            Dim kind As CompareKind = CompareService.KindOf(_fileA)
            If _fileA.Length = 0 AndAlso _fileB.Length > 0 Then kind = CompareService.KindOf(_fileB)
            If _fileA.Length = 0 AndAlso _fileB.Length = 0 Then kind = CompareKind.Excel
            _lblOpts.Text = _opts.Summary(kind)
            If IsDwgFolderPair() Then kind = CompareKind.Drawing : _lblOpts.Text = _opts.Summary(kind)
            _btnOpts.Enabled = Not _busy
        End Sub

        Private Sub ShowOptionsDialog()
            If _busy Then Return
            If DwgCompare.IsDrawing(_fileA) OrElse DwgCompare.IsDrawing(_fileB) OrElse IsDwgFolderPair() Then
                Dim dwg As DwgOptions = DwgOptionsDialog.Ask(FindForm(), _opts.Dwg)
                If dwg Is Nothing Then Return
                Dim o As CompareOptions = CompareOptions.FromSettings()
                o.Dwg = dwg
                ApplyOptionsResult(o)
                Return
            End If
            Dim kind As CompareKind = If(_fileA.Length > 0, CompareService.KindOf(_fileA), If(_fileB.Length > 0, CompareService.KindOf(_fileB), CompareKind.Excel))
            Dim res As CompareOptions = CompareOptionsDialog.Ask(FindForm(), kind, _opts)
            If res Is Nothing Then Return
            ApplyOptionsResult(res)
        End Sub

        ''' <summary>Thư mục đang chọn chỉ có bản vẽ .dwg (không có file text): tùy chọn so sánh là của bản vẽ.</summary>
        Private Function IsDwgFolderPair() As Boolean
            Dim dirs As String() = {_fileA, _fileB}.Where(Function(p) p.Length > 0 AndAlso CompareService.IsDir(p)).ToArray()
            If dirs.Length = 0 Then Return False
            Dim files As List(Of String) = dirs.SelectMany(Function(p) CompareService.ScanFolder(p).Files).ToList()
            Return files.Count > 0 AndAlso files.All(Function(f) DwgCompare.IsDrawing(f))
        End Function

        Private Sub ApplyOptionsResult(res As CompareOptions)
            Dim changed As Boolean = Not res.SameAs(_opts)
            _opts = res
            _opts.SaveToSettings()
            UpdateOptionsBar()
            If changed AndAlso _hasResult Then
                _filter = Nothing
                _txtSearch.Text = ""
                ClearResult()
                SetMessage("Tùy chọn đã đổi, danh sách đã xóa, bấm So sánh để chạy lại")
            End If
            UpdateButtons()
        End Sub

        ''' <summary>Hàng nút chọn dòng để Xuất HTML (cùng kiểu hàng nút của tab Sync).</summary>
        Private Function BuildToolbar() As Control
            Dim t As TableLayoutPanel = NewTable(4)
            For i As Integer = 0 To 2
                t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
            Next
            t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
            t.Margin = New Padding(0, 0, 0, 14)
            BuildLegend()
            t.Controls.Add(_legend, 3, 0)
            _btnSelDiff = NewButton("Chọn file khác nhau")
            _btnSelAll = NewButton("Chọn tất cả")
            _btnSelNone = NewButton("Bỏ chọn")
            _btnSelDiff.Margin = New Padding(0, 0, 8, 0)
            _btnSelAll.Margin = New Padding(0, 0, 8, 0)
            t.Controls.Add(_btnSelDiff, 0, 0)
            t.Controls.Add(_btnSelAll, 1, 0)
            t.Controls.Add(_btnSelNone, 2, 0)
            AddHandler _btnSelDiff.Click, Sub() ApplyCheck(Function(it) it.Status = CmpStatus.Different)
            AddHandler _btnSelAll.Click, Sub() ApplyCheck(Function(it) it.Status <> CmpStatus.Same)
            AddHandler _btnSelNone.Click, Sub() ApplyCheck(Function(it) False)
            Return t
        End Function

        ''' <summary>Ghi chú ký hiệu ở góc trên bên phải danh sách, chỉ hiện với bản vẽ .dwg.</summary>
        Private Sub BuildLegend()
            _legend.AutoSize = True
            _legend.AutoSizeMode = AutoSizeMode.GrowAndShrink
            _legend.WrapContents = False
            _legend.BackColor = Color.Transparent
            _legend.Margin = New Padding(0)
            _legend.Anchor = AnchorStyles.Right
            _legend.Visible = False
            Dim items As LegendItem() = {
                New LegendItem(DiffColors.IconMod, DiffColors.ModBack, DiffColors.ModIcon, "Đã sửa"),
                New LegendItem(DiffColors.IconAdd, DiffColors.AddBack, DiffColors.AddIcon, "Thêm"),
                New LegendItem(DiffColors.IconDel, DiffColors.DelBack, DiffColors.DelIcon, "Xóa"),
                New LegendItem(DiffColors.IconMov, DiffColors.MovBack, DiffColors.MovIcon, "Di chuyển")}
            For Each item As LegendItem In items
                item.ShowLabelOnly()
                _legend.Controls.Add(item)
            Next
            items(items.Length - 1).Margin = New Padding(0)
        End Sub

        ' Nhóm cột của một đối tượng: 0 Block, 1 Chữ, 2 Kích thước, 3 Hình học (gồm hatch và loại khác)
        Private Shared Function GroupOf(kind As String) As Integer
            Select Case kind
                Case "Block" : Return 0
                Case "Chữ", "Chữ nhiều dòng", "Đường dẫn chú thích" : Return 1
                Case "Kích thước" : Return 2
                Case Else : Return 3
            End Select
        End Function

        ' Số chỗ khác của một nhóm theo thứ tự: sửa, thêm, xóa, di chuyển
        Private Shared Function GroupCounts(it As CompareItem, group As Integer) As Integer()
            Dim n(3) As Integer
            If it.Drawing Is Nothing Then Return n
            For Each d As DwgDiff In it.Drawing.Diffs
                If GroupOf(If(d.B, d.A).Kind) <> group Then Continue For
                Select Case d.Kind
                    Case DwgDiffKind.Changed : n(0) += 1
                    Case DwgDiffKind.Added : n(1) += 1
                    Case DwgDiffKind.Deleted : n(2) += 1
                    Case DwgDiffKind.Moved : n(3) += 1
                End Select
            Next
            Return n
        End Function

        Private Sub ApplyColumnMode()
            _dwgColumns = _items.Count > 0 AndAlso _items.All(Function(x) x.Drawing IsNot Nothing)
            _grid.Columns(4).Visible = Not _dwgColumns
            _grid.Columns(5).Visible = Not _dwgColumns
            For i As Integer = 0 To DwgGroups.Length - 1
                _grid.Columns(FirstGroupColumn + i).Visible = _dwgColumns
            Next
            _legend.Visible = _dwgColumns
            ResetColumnWeights()
        End Sub

        Private Sub PaintGroupCell(g As Graphics, bounds As Rectangle, it As CompareItem, group As Integer)
            Dim n As Integer() = GroupCounts(it, group)
            Dim glyphs As String() = {DiffColors.IconMod, DiffColors.IconAdd, DiffColors.IconDel, DiffColors.IconMov}
            Dim fills As Color() = {DiffColors.ModBack, DiffColors.AddBack, DiffColors.DelBack, DiffColors.MovBack}
            Dim edges As Color() = {DiffColors.ModIcon, DiffColors.AddIcon, DiffColors.DelIcon, DiffColors.MovIcon}
            Const flags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.VerticalCenter
            Using f As New Font(Loc.FontName, 9.75F, FontStyle.Bold)
                Dim widths As Integer() = New Integer(3) {}
                Dim total As Integer = 0
                For k As Integer = 0 To 3
                    If n(k) = 0 Then Continue For
                    widths(k) = 18 + 4 + TextRenderer.MeasureText(g, n(k).ToString(), f, Size.Empty, flags).Width
                    total += widths(k) + If(total > 0, 8, 0)
                Next
                If total = 0 Then
                    TextRenderer.DrawText(g, "–", f, bounds, Palette.Muted, flags Or TextFormatFlags.HorizontalCenter)
                    Return
                End If
                Dim x As Integer = bounds.X + Math.Max(2, (bounds.Width - total) \ 2)
                Dim y As Integer = bounds.Y + (bounds.Height - 18) \ 2
                For k As Integer = 0 To 3
                    If n(k) = 0 Then Continue For
                    Using b As New SolidBrush(fills(k))
                        g.FillRectangle(b, x, y, 18, 18)
                    End Using
                    Using p As New Pen(edges(k))
                        g.DrawRectangle(p, x, y, 17, 17)
                    End Using
                    DiffGlyph.Draw(g, glyphs(k), New Rectangle(x, y, 18, 18), edges(k), 16, 2.0F)
                    TextRenderer.DrawText(g, n(k).ToString(), f, New Rectangle(x + 22, bounds.Y, widths(k) - 22 + 4, bounds.Height), edges(k), flags)
                    x += widths(k) + 8
                Next
            End Using
        End Sub

        ''' <summary>Tick theo điều kiện cho các dòng đang hiện (theo bộ lọc và ô tìm); dòng Giống không bao giờ được tick.</summary>
        Private Sub ApplyCheck(predicate As Func(Of CompareItem, Boolean))
            If _busy Then Return
            For Each it As CompareItem In _items
                If Matches(it) Then it.Checked = predicate(it) AndAlso it.Status <> CmpStatus.Same
            Next
            RefreshGrid()
        End Sub

        Private Function BuildGrid() As Control
            Dim host As New RoundPanel() With {
                .Dock = DockStyle.Fill, .Padding = New Padding(4), .Margin = New Padding(0, 0, 0, 14)
            }
            _grid = New DataGridView() With {
                .Dock = DockStyle.Fill,
                .AllowUserToAddRows = False, .AllowUserToDeleteRows = False,
                .AllowUserToResizeRows = False, .AllowUserToResizeColumns = False,
                .AllowUserToOrderColumns = False, .EditMode = DataGridViewEditMode.EditOnEnter,
                .RowHeadersVisible = False, .MultiSelect = False,
                .SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                .BorderStyle = BorderStyle.None, .BackgroundColor = Palette.Surface,
                .CellBorderStyle = DataGridViewCellBorderStyle.None,
                .ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                .GridColor = Palette.RowLine, .EnableHeadersVisualStyles = False,
                .ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                .ColumnHeadersHeight = 36, .AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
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
            _grid.Columns.AddRange(chk, colName,
                                   New DataGridViewTextBoxColumn() With {.HeaderText = "Loại", .ReadOnly = True},
                                   New DataGridViewTextBoxColumn() With {.HeaderText = "Trạng thái", .ReadOnly = True},
                                   New DataGridViewTextBoxColumn() With {.HeaderText = "Dòng A", .ReadOnly = True},
                                   New DataGridViewTextBoxColumn() With {.HeaderText = "Dòng B", .ReadOnly = True})
            For Each title As String In DwgGroups
                Dim col As New DataGridViewTextBoxColumn() With {.HeaderText = Loc.T(title), .ReadOnly = True, .ValueType = GetType(Integer), .Visible = False}
                col.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter
                _grid.Columns.Add(col)
            Next
            ResetColumnWeights()
            AddHandler _grid.SizeChanged, Sub() ResetColumnWeights()
            host.Controls.Add(_grid)

            AddHandler _grid.CurrentCellDirtyStateChanged,
                Sub()
                    If _grid.IsCurrentCellDirty AndAlso _grid.CurrentCell IsNot Nothing AndAlso _grid.CurrentCell.ColumnIndex = 0 Then
                        _grid.CommitEdit(DataGridViewDataErrorContexts.Commit)
                    End If
                End Sub
            AddHandler _grid.CellBeginEdit,
                Sub(s, e)
                    ' Dòng Giống không có gì để xuất nên không cho tick
                    Dim it As CompareItem = If(e.RowIndex >= 0, TryCast(_grid.Rows(e.RowIndex).Tag, CompareItem), Nothing)
                    If it Is Nothing OrElse it.Status = CmpStatus.Same Then e.Cancel = True
                End Sub
            ' Phím Space tick/bỏ tick dòng đang chọn từ bất kỳ cột nào (dòng Giống không tick được)
            AddHandler _grid.KeyDown,
                Sub(s, e)
                    If e.KeyCode <> Keys.Space OrElse e.Control OrElse e.Alt OrElse _busy Then Return
                    If _grid.CurrentCell Is Nothing OrElse _grid.CurrentCell.ColumnIndex = 0 Then Return
                    Dim it As CompareItem = TryCast(_grid.CurrentRow.Tag, CompareItem)
                    e.Handled = True
                    e.SuppressKeyPress = True
                    If it Is Nothing OrElse it.Status = CmpStatus.Same Then Return
                    Dim c As DataGridViewCell = _grid.CurrentRow.Cells(0)
                    c.Value = Not CBool(c.Value)
                End Sub
            AddHandler _grid.CellValueChanged,
                Sub(s, e)
                    If _rebuilding OrElse e.RowIndex < 0 OrElse e.ColumnIndex <> 0 Then Return
                    Dim it As CompareItem = TryCast(_grid.Rows(e.RowIndex).Tag, CompareItem)
                    If it Is Nothing Then Return
                    it.Checked = CBool(_grid.Rows(e.RowIndex).Cells(0).Value)
                    UpdateButtons()
                End Sub
            AddHandler _grid.CellMouseDown, AddressOf OnRowRightClick
            AddHandler _grid.SelectionChanged, AddressOf OnSelectionChanged
            AddHandler _grid.CellPainting, AddressOf OnCellPainting
            AddHandler _grid.CellDoubleClick, Sub(s, e) If e.RowIndex >= 0 Then OpenDiff(True)
            Return host
        End Function

        Private Function BuildFilterRow() As Control
            Dim t As TableLayoutPanel = NewTable(3)
            t.Margin = New Padding(0, 0, 0, 14)
            t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))

            _btnDiff = NewButton("Xem khác biệt", ButtonKind.Outline, True)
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
            AddHandler _txtSearch.HandleCreated, Sub() Native_SetCue()
            _txtSearch.SetBounds(10, (34 - _txtSearch.Height) \ 2, 180, _txtSearch.Height)

            Dim left As New FlowLayoutPanel() With {
                .AutoSize = True, .WrapContents = False, .BackColor = Color.Transparent,
                .Margin = New Padding(0), .Anchor = AnchorStyles.Left
            }
            left.Controls.Add(box)
            left.Controls.Add(_btnDiff)
            _btnExport = NewButton("Xuất HTML (00)", ButtonKind.Outline, True)
            Dim expSize As Size = _btnExport.Size
            _btnExport.Text = "Xuất HTML (0)"
            _btnExport.Kind = ButtonKind.Normal
            _btnExport.BoldText = False
            _btnExport.Size = expSize
            _btnExport.Margin = New Padding(8, 0, 0, 0)
            left.Controls.Add(_btnExport)

            Dim modSt As StatusStyle = StatusStyle.Of(FileStatus.Modified)
            _fAll = New FilterButton("Tất cả", Palette.Ink, Palette.DisabledBack)
            _fDiff = New FilterButton("Khác nhau", modSt.Fore, modSt.Back)
            _fA = New FilterButton("Chỉ A", OnlyAFore(), OnlyABack())
            _fB = New FilterButton("Chỉ B", OnlyBFore(), OnlyBBack())
            Dim right As New FlowLayoutPanel() With {
                .AutoSize = True, .WrapContents = False, .BackColor = Color.Transparent,
                .Margin = New Padding(0), .Anchor = AnchorStyles.Right
            }
            For Each fb As FilterButton In {_fAll, _fDiff, _fA, _fB}
                If fb IsNot _fAll Then fb.Margin = New Padding(8, 0, 0, 0)
                right.Controls.Add(fb)
            Next
            t.Controls.Add(left, 0, 0)
            t.Controls.Add(right, 2, 0)

            AddHandler _fAll.Click, Sub()
                                        ResetSortGlyphs()
                                        SetFilter(Nothing)
                                    End Sub
            AddHandler _fDiff.Click, Sub() SetFilter(CmpStatus.Different)
            AddHandler _fA.Click, Sub() SetFilter(CmpStatus.OnlyA)
            AddHandler _fB.Click, Sub() SetFilter(CmpStatus.OnlyB)
            AddHandler _btnDiff.Click, Sub() OpenDiff(False)
            AddHandler _btnExport.Click, Sub() ExportReport()
            AddHandler _txtSearch.TextChanged, Sub() RefreshGrid()
            Return t
        End Function

        Private Sub Native_SetCue()
            SendMessage(_txtSearch.Handle, EM_SETCUEBANNER, New IntPtr(1), Loc.T("Tìm tên file..."))
        End Sub

        <Runtime.InteropServices.DllImport("user32.dll", CharSet:=Runtime.InteropServices.CharSet.Unicode)>
        Private Shared Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, <Runtime.InteropServices.MarshalAs(Runtime.InteropServices.UnmanagedType.LPWStr)> lParam As String) As IntPtr
        End Function

        Private Function BuildFooter() As Control
            _lblMsg = New Label() With {
                .AutoSize = False, .Height = 20, .AutoEllipsis = True, .TextAlign = ContentAlignment.MiddleLeft,
                .Dock = DockStyle.Fill, .ForeColor = Palette.Muted, .BackColor = Color.Transparent, .Margin = New Padding(0),
                .Font = New Font(Loc.FontName, 9.75F)
            }
            ' Cao bằng hàng chân trang của tab Sync (nút cao 34px) để cạnh dưới danh sách hai tab bằng nhau
            Dim host As New Panel() With {.Dock = DockStyle.Fill, .Height = 34, .Margin = New Padding(0), .BackColor = Color.Transparent}
            host.Controls.Add(_lblMsg)
            Return host
        End Function

#End Region

#Region "Màu và trạng thái"

        Private Shared Function OnlyAFore() As Color
            Return ColorTranslator.FromHtml(If(AppSettings.Current.IsDark, "#5FD0A0", "#14653C"))
        End Function

        Private Shared Function OnlyABack() As Color
            Return ColorTranslator.FromHtml(If(AppSettings.Current.IsDark, "#1D3B2E", "#DDF3E6"))
        End Function

        Private Shared Function OnlyBFore() As Color
            Return ColorTranslator.FromHtml(If(AppSettings.Current.IsDark, "#8EC5FF", "#0A4F96"))
        End Function

        Private Shared Function OnlyBBack() As Color
            Return ColorTranslator.FromHtml(If(AppSettings.Current.IsDark, "#16324F", "#E1EEFB"))
        End Function

        Private Shared Function StatusText(s As CmpStatus) As String
            Select Case s
                Case CmpStatus.Different : Return Loc.T("Khác nhau")
                Case CmpStatus.OnlyA : Return Loc.T("Chỉ có ở A")
                Case CmpStatus.OnlyB : Return Loc.T("Chỉ có ở B")
                Case Else : Return Loc.T("Giống nhau")
            End Select
        End Function

        Private Shared Sub StatusColors(s As CmpStatus, ByRef fore As Color, ByRef back As Color)
            Select Case s
                Case CmpStatus.Different
                    fore = StatusStyle.Of(FileStatus.Modified).Fore : back = StatusStyle.Of(FileStatus.Modified).Back
                Case CmpStatus.OnlyA
                    fore = OnlyAFore() : back = OnlyABack()
                Case CmpStatus.OnlyB
                    fore = OnlyBFore() : back = OnlyBBack()
                Case Else
                    fore = StatusStyle.Of(FileStatus.Unchanged).Fore : back = StatusStyle.Of(FileStatus.Unchanged).Back
            End Select
        End Sub

        ''' <summary>Màu thẻ theo loại file A: Excel xanh lá, CAD xanh dương, chưa chọn thì xám.</summary>
        Private Sub ApplyKind()
            _cardA.AccentColor = KindColor(_fileA)
            _cardB.AccentColor = KindColor(_fileB)
            _cardA.Invalidate()
            _cardB.Invalidate()
            SetCard(_cardA, _fileA, "A · Cũ")
            SetCard(_cardB, _fileB, "B · Mới")
            ' Thư mục hoặc file text: dòng là file; file Excel/CAD: dòng là component
            Dim byFile As Boolean = CompareService.IsDir(_fileA) OrElse CompareService.IsText(_fileA) OrElse DwgCompare.IsDrawing(_fileA)
            _grid.Columns(1).HeaderText = Loc.T(If(byFile, "Tên file", "Tên component"))
            _grid.Invalidate()
            UpdateOptionsBar()
        End Sub

        ''' <summary>Thư mục cam, Excel xanh lá, Word xanh dương, .dvb hồng mận, .dwg xanh ngọc, file text tím nhạt, chưa chọn thì xám nhạt.</summary>
        Private Shared Function KindColor(path As String) As Color
            If path.Length = 0 Then Return Palette.BtnBorder
            If CompareService.IsDir(path) Then Return Palette.Orange
            If CompareService.IsText(path) Then Return Palette.Violet
            If DwgCompare.IsDrawing(path) Then Return Palette.Dwg
            Return If(CompareService.IsCad(path), Palette.Cad, If(WordFiles.IsCompareWord(path), Palette.Word, Palette.Green))
        End Function

        Private Shared Sub SetCard(card As CardPanel, path As String, side As String)
            card.Warning = ""
            If path.Length = 0 Then
                card.Caption = "File " & side
                card.Title = "Chưa chọn file"
                card.SubPath = Loc.T("Kéo thả file hoặc thư mục vào đây hoặc bấm Đổi")
                card.Stamp = ""
            ElseIf CompareService.IsDir(path) Then
                Dim scan As FolderScan = CompareService.ScanFolder(path)
                Dim parts As String() = path.TrimEnd("\"c).Split("\"c)
                card.Caption = "Thư mục " & side
                card.Title = If(parts.Length >= 2, parts(parts.Length - 2) & "\" & parts(parts.Length - 1), path)
                card.SubPath = path
                card.Stamp = CardPanel.StampOf(path) & "  ·  " & String.Format(Loc.T("{0} file so sánh được"), scan.Files.Count)
                If scan.HasSubFiles Then card.Warning = Loc.T("⚠ Có thư mục con chứa file, các file đó không được so sánh")
            Else
                card.Caption = "File " & side
                card.Title = IO.Path.GetFileName(path)
                card.SubPath = IO.Path.GetDirectoryName(path)
                card.Stamp = CardPanel.StampOf(path)
            End If
        End Sub

        Private Sub UpdateButtons()
            _btnChangeA.Enabled = Not _busy
            _btnChangeB.Enabled = Not _busy
            _btnSwap.Enabled = Not _busy AndAlso (_fileA.Length > 0 OrElse _fileB.Length > 0)
            Dim canPair As Boolean = _fileA.Length > 0 AndAlso _fileB.Length > 0 AndAlso _opts.HasTarget(CompareService.KindOf(_fileA))
            _btnRun.Enabled = Not _busy AndAlso canPair
            ' Chưa đủ hai file: nút So sánh về tông xám (chữ vẫn đậm) như nút Export của tab Sync khi chưa có file
            _btnRun.Kind = If(canPair, ButtonKind.Dark, ButtonKind.Normal)
            If _btnOpts IsNot Nothing Then _btnOpts.Enabled = Not _busy
            Dim hasRows As Boolean = Not _busy AndAlso _items.Any(Function(x) x.Status <> CmpStatus.Same)
            _btnSelDiff.Enabled = hasRows
            _btnSelAll.Enabled = hasRows
            _btnSelNone.Enabled = Not _busy AndAlso _items.Any(Function(x) x.Checked)
            Dim canDiff As Boolean = Not _busy AndAlso _current IsNot Nothing AndAlso _current.Status <> CmpStatus.Same
            _btnDiff.Enabled = canDiff
            _btnDiff.Kind = If(canDiff, ButtonKind.Outline, ButtonKind.Normal)
            _btnDiff.BoldText = canDiff
            Dim nSel As Integer = If(_busy, 0, SelectedForReport().Count)
            _btnExport.Text = "Xuất HTML (" & nSel & ")"
            _btnExport.Enabled = nSel > 0
            _btnExport.Kind = If(nSel > 0, ButtonKind.Outline, ButtonKind.Normal)
            _btnExport.BoldText = nSel > 0
            _hiddenTicked = _items.Where(Function(x) x.Checked AndAlso x.Status <> CmpStatus.Same AndAlso Not Matches(x)).Count()
            ShowMessage()
            RaiseEvent StateChanged()
        End Sub

        Private Sub SetMessage(text As String, Optional alert As Boolean = False)
            _msgBase = Loc.T(text)
            _msgAlert = alert
            ShowMessage()
        End Sub

        ' Có dòng đã chọn đang bị bộ lọc hoặc ô tìm ẩn thì báo thay cho thông báo thường (trừ lúc đang so sánh)
        Private Sub ShowMessage()
            If _hiddenTicked > 0 AndAlso Not _busy Then
                _lblMsg.Text = Loc.T(_hiddenTicked & " file đã chọn đang bị ẩn")
                _lblMsg.ForeColor = MsgRed
            Else
                _lblMsg.Text = _msgBase
                _lblMsg.ForeColor = If(_msgAlert, MsgRed, MsgGreen)
            End If
        End Sub

        Private Sub SetBusy(busy As Boolean)
            _busy = busy
            _txtSearch.Enabled = Not busy
            _grid.Enabled = Not busy
            Cursor = If(busy, Cursors.AppStarting, Cursors.Default)
            UpdateButtons()
            RaiseEvent BusyChanged(busy)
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

        Private Sub RequestCancel()
            Dim src As CancelSource = _cancel
            If Not _busy OrElse src Is Nothing OrElse src.Requested Then Return
            src.Cancel()
            _progress?.SetCancelling()
            SetMessage("Đang hủy so sánh")
            AppData.Log("Cancel requested: compare")
            ' Quá 3 giây vẫn chưa dừng (Excel đang mở hoặc chuyển file) thì dừng đúng tiến trình Excel do VbaSync tạo; so sánh chỉ đọc nên file gốc không bị ảnh hưởng
            Dim watchdog As New System.Windows.Forms.Timer() With {.Interval = 3000}
            AddHandler watchdog.Tick, Sub()
                                          watchdog.Stop()
                                          watchdog.Dispose()
                                          If _busy AndAlso ReferenceEquals(src, _cancel) Then src.KillRegistered()
                                      End Sub
            watchdog.Start()
        End Sub

#End Region

#Region "Chọn file"

        Private Shared Function KindLabel(a As String, b As String) As String
            If CompareService.IsDir(a) Then Return "[Thư mục]"
            Return RecentMenu.ExtTag(a, b)
        End Function

        ''' <summary>Gần đây của tab Compare lưu theo cặp (File = A, Dir = B); các mục lẻ do bản cũ ghi từng file bị bỏ.</summary>
        Private Shared Function LoadRecent() As RecentList
            Dim list As RecentList = RecentList.Load("recent_compare.json")
            list.RemoveSingles()
            Return list
        End Function
        Private Sub ShowMenu(menu As ContextMenuStrip, anchor As Control, isA As Boolean)
            If _busy Then Return
            RecentMenu.Populate(menu,
                Function() _recent.Pairs.Where(Function(r) PathUsable(r.File) AndAlso PathUsable(r.Dir)).
                    Select(Function(r) New RecentEntry With {
                        .Path = r.File & PairSep & r.Dir, .Kind = KindLabel(r.File, r.Dir), .KindColor = KindColorOf(r.File),
                        .Label = PairLabel(r.File, r.Dir)}).ToList(),
                Sub(k) SetPair(k),
                Sub(k) RemovePair(k),
                Sub() ChooseFile(isA),
                Sub() ChooseDir(isA))
            menu.Show(anchor, New Point(anchor.Width - Math.Max(menu.Width, 280), anchor.Height + 4))
        End Sub

        Private Const PairSep As String = "|"

        Private Shared Function SplitPair(key As String) As String()
            Return key.Split(New String() {PairSep}, 2, StringSplitOptions.None)
        End Function

        Private Sub RemovePair(key As String)
            Dim ab As String() = SplitPair(key)
            If ab.Length = 2 Then _recent.RemovePair(ab(0), ab(1))
        End Sub

        ''' <summary>Màu chữ nhãn loại trong menu Gần đây: cùng màu với thẻ, riêng file text dùng tím đậm hơn.</summary>
        Private Shared Function KindColorOf(path As String) As Color
            If Not CompareService.IsDir(path) AndAlso CompareService.IsText(path) Then Return Palette.VioletText
            Return KindColor(path)
        End Function

        ''' <summary>Tên hai bên; trùng tên thì thêm tên thư mục chứa để phân biệt.</summary>
        Private Shared Function PairLabel(a As String, b As String) As String
            Dim na As String = LeafName(a)
            Dim nb As String = LeafName(b)
            If Not String.Equals(na, nb, StringComparison.OrdinalIgnoreCase) Then Return na & "  ⇄  " & nb
            Return na & "  (" & ParentName(a) & "  ⇄  " & ParentName(b) & ")"
        End Function

        Private Shared Function LeafName(p As String) As String
            Return IO.Path.GetFileName(p.TrimEnd("\"c))
        End Function

        Private Shared Function ParentName(p As String) As String
            Dim d As String = IO.Path.GetDirectoryName(p.TrimEnd("\"c))
            Return If(String.IsNullOrEmpty(d), p, IO.Path.GetFileName(d.TrimEnd("\"c)) & "")
        End Function

        ''' <summary>Chọn một cặp trong Gần đây: nạp cả hai thẻ.</summary>
        Private Sub SetPair(key As String)
            Dim ab As String() = SplitPair(key)
            If ab.Length <> 2 Then Return
            Dim a As String = NormalizePath(ab(0))
            Dim b As String = NormalizePath(ab(1))
            If Not (PathUsable(a) AndAlso PathUsable(b) AndAlso CompareService.CompatiblePaths(a, b)) Then
                SetMessage("Không nạp được cặp này, file hoặc thư mục không còn hoặc không cùng loại", True)
                Return
            End If
            _fileA = a
            _fileB = b
            SaveFiles()
            ClearResult()
            ApplyKind()
            UpdateButtons()
            SetMessage("Bấm So sánh để bắt đầu")
        End Sub
        ''' <summary>Bộ lọc hộp thoại chọn file: tất cả loại hỗ trợ, file VBA, file text, mọi file.</summary>
        Private Shared Function FileFilter() As String
            Const vba As String = "*.xlsm;*.xlam;*.xlsx;*.xls;*.docm;*.dotm;*.doc;*.docx;*.dotx;*.dvb;*.dwg"
            Dim txt As String = CompareService.TextPattern()
            Return Loc.T("File hỗ trợ") & " (" & vba & ";" & txt & ")|" & vba & ";" & txt & "|" &
                   Loc.T("File VBA") & " (" & vba & ")|" & vba & "|" &
                   Loc.T("File text") & " (" & txt & ")|" & txt & "|" &
                   Loc.T("Tất cả file") & "|*.*"
        End Function

        Private Sub ChooseFile(isA As Boolean)
            Using dlg As New OpenFileDialog() With {
                .Title = Loc.T("Chọn file"),
                .Filter = FileFilter()
            }
                Dim cur As String = If(isA, _fileA, _fileB)
                If cur.Length > 0 Then dlg.InitialDirectory = IO.Path.GetDirectoryName(cur)
                If dlg.ShowDialog(FindForm()) <> DialogResult.OK Then Return
                SetFile(dlg.FileName, isA)
            End Using
        End Sub

        Private Sub ChooseDir(isA As Boolean)
            Dim cur As String = If(isA, _fileA, _fileB)
            Dim picked As String = FolderPicker.Pick(FindForm(), Loc.T("Chọn thư mục code"), If(CompareService.IsDir(cur), cur, ""))
            If picked IsNot Nothing Then SetFile(picked, isA)
        End Sub

        ''' <summary>File/thư mục đang ở thẻ A (rỗng nếu chưa chọn).</summary>
        Public ReadOnly Property FileA As String
            Get
                Return _fileA
            End Get
        End Property

        ''' <summary>File/thư mục đang ở thẻ B (rỗng nếu chưa chọn).</summary>
        Public ReadOnly Property FileB As String
            Get
                Return _fileB
            End Get
        End Property

        ''' <summary>Hai thẻ A và B (theo thứ tự trái, phải) để cửa sổ chính hiện vùng thả lên chúng khi kéo file.</summary>
        Public Function DropCards() As CardPanel()
            Return New CardPanel() {_cardA, _cardB}
        End Function

        ''' <summary>Thả vào đúng một thẻ: một file hoặc thư mục thì vào thẻ đó, hai mục thì tự xếp theo LastWriteTime.</summary>
        Private Sub OnCardDrop(paths As String(), isA As Boolean)
            If _busy Then Return
            If paths.Length = 1 AndAlso (File.Exists(paths(0)) OrElse Directory.Exists(paths(0))) Then
                SetFile(paths(0), isA)
            Else
                HandleDrop(paths)
            End If
        End Sub

        ''' <summary>
        ''' Thả vào chỗ khác trong cửa sổ: một file thì vào thẻ A nếu còn trống, rồi thẻ B (cả hai đã có file thì thay thẻ B);
        ''' hai file thì file có LastWriteTime cũ hơn vào A, mới hơn vào B.
        ''' </summary>
        Public Sub HandleDrop(paths As String())
            If _busy Then Return
            If paths.Length = 0 Then Return
            If paths.Length > 2 Then
                SetMessage("Chỉ nhận tối đa 2 file mỗi lần thả", True)
                Return
            End If
            Dim items As String() = paths.Select(Function(p) NormalizePath(p)).ToArray()
            If Not items.All(Function(p) File.Exists(p) OrElse Directory.Exists(p)) Then
                SetMessage("Không đọc được mục vừa thả", True)
                Return
            End If
            If items.Length = 1 Then
                SetFile(items(0), _fileA.Length = 0)
                Return
            End If
            If CompareService.IsDir(items(0)) <> CompareService.IsDir(items(1)) Then
                SetMessage("Không thể so sánh file với thư mục, hai thẻ phải cùng loại", True)
                Return
            End If
            If Not CompareService.IsDir(items(0)) Then
                For Each p As String In items
                    If Not CompareService.IsSupported(p) Then
                        SetMessage(UnsupportedMessage(p), True)
                        Return
                    End If
                Next
                If Not CompareService.Compatible(items(0), items(1)) Then
                    SetMessage("Hai file phải cùng loại: Excel (.xlsm/.xlam/.xlsx/.xls), Word (.docm/.dotm/.doc/.docx/.dotx), .dvb, .dwg, hoặc file text cùng đuôi", True)
                    Return
                End If
            End If
            Dim older As String = items(0)
            Dim newer As String = items(1)
            If WrittenTime(items(1)) < WrittenTime(items(0)) Then
                older = items(1)
                newer = items(0)
            End If
            _fileA = older
            _fileB = newer
            SaveFiles()
            ClearResult()
            ApplyKind()
            UpdateButtons()
            SetMessage("Đã xếp theo LastWriteTime: file cũ hơn vào A, file mới hơn vào B · Bấm So sánh để bắt đầu")
        End Sub

        ''' <summary>Bỏ dấu gạch chéo ngược cuối của thư mục để mọi nơi dùng cùng một dạng đường dẫn.</summary>
        Private Shared Function UnsupportedMessage(path As String) As String
            Dim wt As String = "", ws As String = ""
            If WordFiles.CompareReject(path, wt, ws) Then Return Loc.T(wt) & ". " & Loc.T(ws)
            Return "Chỉ hỗ trợ file .xlsm, .xlam, .xlsx, .xls, .docm, .dotm, .doc, .docx, .dotx, .dvb, .dwg và file text (txt, csv, bas, lsp, json...)"
        End Function

        Private Shared Function NormalizePath(p As String) As String
            If p.Length > 3 AndAlso Directory.Exists(p) Then Return p.TrimEnd("\"c)
            Return p
        End Function

        Private Shared Function WrittenTime(p As String) As DateTime
            Return If(Directory.Exists(p), Directory.GetLastWriteTime(p), File.GetLastWriteTime(p))
        End Function

        Private Sub SetFile(path As String, isA As Boolean)
            path = NormalizePath(path)
            Dim other As String = If(isA, _fileB, _fileA)
            If CompareService.IsDir(path) <> (other.Length > 0 AndAlso CompareService.IsDir(other)) AndAlso other.Length > 0 Then
                SetMessage("Không thể so sánh file với thư mục, hai thẻ phải cùng loại", True)
                Return
            End If
            If Not CompareService.IsDir(path) Then
                If Not CompareService.IsSupported(path) Then
                    SetMessage(UnsupportedMessage(path), True)
                    Return
                End If
                If other.Length > 0 AndAlso Not CompareService.Compatible(path, other) Then
                    SetMessage("Hai file phải cùng loại: Excel (.xlsm/.xlam/.xlsx/.xls), Word (.docm/.dotm/.doc/.docx/.dotx), .dvb, .dwg, hoặc file text cùng đuôi", True)
                    Return
                End If
            End If
            If isA Then _fileA = path Else _fileB = path
            SaveFiles()
            ClearResult()
            ApplyKind()
            UpdateButtons()
            SetMessage(If(_fileA.Length > 0 AndAlso _fileB.Length > 0, "Bấm So sánh để bắt đầu", "Chọn hai file cùng loại rồi bấm So sánh"))
        End Sub

        Private Sub SwapSides()
            Dim t As String = _fileA
            _fileA = _fileB
            _fileB = t
            SaveFiles()
            ClearResult()
            ApplyKind()
            UpdateButtons()
        End Sub

        Private Sub ClearResult()
            _items = New List(Of CompareItem)()
            _hasResult = False
            RefreshGrid()
        End Sub

#End Region

#Region "So sánh"

        Private Function AskPassword(file As String, attempt As Integer, Optional forFile As Boolean = False) As String
            Dim owner As Form = FindForm()
            _progress?.Suspend()
            Try
                owner?.Activate()
                Using dlg As New PasswordForm(IO.Path.GetFileName(file), attempt, 3, If(String.Equals(file, _fileA, StringComparison.OrdinalIgnoreCase), "A", "B"), forFile)
                    If dlg.ShowDialog(owner) = DialogResult.OK Then Return dlg.Password
                    Return Nothing
                End Using
            Finally
                _progress?.ResumeShow()
            End Try
        End Function

        Private Sub PostToUi(action As Action)
            If IsDisposed OrElse Not IsHandleCreated Then Return
            BeginInvoke(action)
        End Sub

        Private Sub StartCompare()
            If _busy OrElse _fileA.Length = 0 OrElse _fileB.Length = 0 Then Return
            If String.Equals(IO.Path.GetFullPath(_fileA), IO.Path.GetFullPath(_fileB), StringComparison.OrdinalIgnoreCase) Then
                SetMessage("Hai file là cùng một file", True)
                Return
            End If
            Dim a As String = _fileA
            Dim b As String = _fileB
            _recent.AddPair(a, b)
            SetBusy(True)
            SetMessage("Đang đọc code")
            Dim cancel As New CancelSource()
            _cancel = cancel
            Dim opts As CompareOptions = _opts
            _progress = ProgressDialog.Begin(FindForm(), ProgressTracker.ForCompare(a, b, opts), True)
            If _progress IsNot Nothing Then AddHandler _progress.CancelClicked, Sub() RequestCancel()
            AppData.Log("Compare two files: " & a & " <> " & b)

            Dim worker As New Thread(
                Sub()
                    CancelSource.Current = cancel
                    Dim result As List(Of CompareItem) = Nothing
                    Dim errText As String = Nothing
                    Try
                        result = CompareService.Run(a, b, Sub(msg) PostToUi(Sub() Report(msg)),
                                                    Function(file, attempt) CStr(Invoke(New Func(Of String)(Function() AskPassword(file, attempt)))),
                                                    Function(file, attempt) CStr(Invoke(New Func(Of String)(Function() AskPassword(file, attempt, True)))),
                                                    opts)
                        If cancel.Requested Then Throw New HostCancelException("Đã hủy so sánh")
                    Catch ex As Exception When cancel.Requested
                        ' Gồm cả lỗi COM do Excel bị dừng theo yêu cầu hủy
                        PostToUi(Sub() FinishCancelCompare())
                        Return
                    Catch ex As HostException
                        errText = ex.Message
                    Catch ex As Exception
                        errText = "Lỗi không mong đợi: " & ex.Message
                        AppData.Log(ex.ToString())
                    End Try
                    PostToUi(Sub() FinishCompare(result, errText))
                End Sub)
            worker.SetApartmentState(ApartmentState.STA)
            worker.IsBackground = False
            worker.Start()
        End Sub

        Private Sub FinishCancelCompare()
            SetBusy(False)
            SetMessage("Đã hủy so sánh")
            AppData.Log("Compare cancelled")
            FindForm()?.Activate()
        End Sub

        Private Sub FinishCompare(result As List(Of CompareItem), errText As String)
            SetBusy(False)
            If errText IsNot Nothing Then
                AppData.Log("Compare two files failed: " & errText.Replace(vbCrLf, " "))
                SetMessage("So sánh thất bại", True)
                MessageDialog.Show(FindForm(), errText, "Không đọc được file VBA", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If
            _items = result
            _hasResult = True
            _filter = Nothing
            _txtSearch.Text = ""
            RefreshGrid()
            Dim diff As Integer = _items.Where(Function(x) x.Status <> CmpStatus.Same).Count()
            If CompareService.IsDir(_fileA) Then
                SetMessage(If(diff = 0, "Hai thư mục giống nhau", "Có " & diff & " file khác nhau"))
            Else
                SetMessage(If(diff = 0, "Hai file giống nhau", "Có " & diff & " component khác nhau"))
            End If
            AppData.Log("Compare two files done: " & _items.Count & " components, " & diff & " different")
            FindForm()?.Activate()
        End Sub

#End Region

#Region "Danh sách kết quả"

        Private Function Matches(it As CompareItem) As Boolean
            If _filter.HasValue AndAlso it.Status <> _filter.Value Then Return False
            Dim q As String = _txtSearch.Text.Trim()
            Return q.Length = 0 OrElse it.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
        End Function

        ' Cột Loại: nhóm lớn dùng chung Excel/Word, kèm loại con (bỏ phần lặp khi loại con đã mang tên nhóm)
        Private Shared Function TypeText(typeName As String) As String
            If typeName = DwgCompare.TypeName Then Return Loc.T(typeName)
            Dim g As String = CompareGroups.GroupOf(typeName)
            If typeName.StartsWith(g, StringComparison.OrdinalIgnoreCase) OrElse typeName = XlsxReader.ObjectsType OrElse typeName = XlsxReader.OtherType Then Return Loc.T(typeName)
            Return Loc.T(g) & " · " & Loc.T(typeName)
        End Function
        Private Sub SetFilter(status As CmpStatus?)
            _filter = status
            RefreshGrid()
        End Sub

        ''' <summary>Nút Tất cả: bỏ dấu sắp xếp trên tiêu đề cột; RefreshGrid dựng lại các dòng theo thứ tự của _items (thứ tự lúc Compare xong).</summary>
        Private Sub ResetSortGlyphs()
            For Each col As DataGridViewColumn In _grid.Columns
                col.HeaderCell.SortGlyphDirection = SortOrder.None
            Next
        End Sub

        Private Sub RefreshGrid()
            If _filter.HasValue AndAlso Not _items.Any(Function(x) x.Status = _filter.Value) Then _filter = Nothing
            _rebuilding = True
            Try
                _grid.Rows.Clear()
                For Each it As CompareItem In _items
                    If Not Matches(it) Then Continue For
                    Dim idx As Integer = _grid.Rows.Add(it.Checked, Loc.T(it.Name), TypeText(it.TypeName), StatusText(it.Status),
                                                        If(it.Status = CmpStatus.OnlyB, "—", it.LinesA.ToString()),
                                                        If(it.Status = CmpStatus.OnlyA, "—", it.LinesB.ToString()))
                    _grid.Rows(idx).Tag = it
                    For g As Integer = 0 To DwgGroups.Length - 1
                        _grid.Rows(idx).Cells(FirstGroupColumn + g).Value = GroupCounts(it, g).Sum()
                    Next
                Next
                ApplyColumnMode()
                Dim target As DataGridViewRow = Nothing
                For Each row As DataGridViewRow In _grid.Rows
                    If row.Tag Is _current Then target = row : Exit For
                Next
                If target Is Nothing AndAlso _grid.Rows.Count > 0 Then target = _grid.Rows(0)
                _grid.ClearSelection()
                If target IsNot Nothing Then
                    _grid.CurrentCell = target.Cells(1)
                    target.Selected = True
                    _current = DirectCast(target.Tag, CompareItem)
                Else
                    _current = Nothing
                End If
            Finally
                _rebuilding = False
            End Try
            _fAll.Count = _items.Count
            _fDiff.Count = _items.Where(Function(x) x.Status = CmpStatus.Different).Count()
            _fA.Count = _items.Where(Function(x) x.Status = CmpStatus.OnlyA).Count()
            _fB.Count = _items.Where(Function(x) x.Status = CmpStatus.OnlyB).Count()
            _fDiff.Enabled = _fDiff.Count > 0
            _fA.Enabled = _fA.Count > 0
            _fB.Enabled = _fB.Count > 0
            _fAll.Selected = Not _filter.HasValue
            _fDiff.Selected = _filter.HasValue AndAlso _filter.Value = CmpStatus.Different
            _fA.Selected = _filter.HasValue AndAlso _filter.Value = CmpStatus.OnlyA
            _fB.Selected = _filter.HasValue AndAlso _filter.Value = CmpStatus.OnlyB
            UpdateButtons()
        End Sub

        Private Sub OnSelectionChanged(sender As Object, e As EventArgs)
            If _rebuilding Then Return
            If _grid.CurrentRow IsNot Nothing Then _current = TryCast(_grid.CurrentRow.Tag, CompareItem)
            UpdateButtons()
        End Sub

        Private Sub ResetColumnWeights()
            If _resettingWeights OrElse _grid Is Nothing OrElse _grid.Columns.Count <> _columnWeights.Length Then Return
            _resettingWeights = True
            Try
                Dim weights As Single() = If(_dwgColumns, _dwgWeights, _columnWeights)
                For i As Integer = 0 To weights.Length - 1
                    _grid.Columns(i).FillWeight = weights(i)
                Next
            Finally
                _resettingWeights = False
            End Try
        End Sub

        Private Sub OnCellPainting(sender As Object, e As DataGridViewCellPaintingEventArgs)
            If e.RowIndex = -1 Then
                e.Paint(e.CellBounds, e.PaintParts And Not DataGridViewPaintParts.Border)
                Using p As New Pen(Palette.RowLine)
                    e.Graphics.DrawLine(p, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1)
                End Using
                e.Handled = True
                Return
            End If
            If e.RowIndex < 0 Then Return

            Dim isCur As Boolean = _grid.CurrentCell IsNot Nothing AndAlso _grid.CurrentCell.RowIndex = e.RowIndex
            Using bg As New SolidBrush(If(isCur, Palette.RowCurrent, Palette.Surface))
                Dim lx As Integer = If(e.ColumnIndex = 0, 1, 0)
                e.Graphics.FillRectangle(bg, e.CellBounds.X - lx, e.CellBounds.Y, e.CellBounds.Width + 1 + lx, e.CellBounds.Height + 1)
            End Using
            Using ln As New Pen(Palette.RowLine)
                e.Graphics.DrawLine(ln, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1)
            End Using

            If e.ColumnIndex = 0 Then
                ' Ô tick: dòng Giống không vẽ ô tick
                Dim it0 As CompareItem = TryCast(_grid.Rows(e.RowIndex).Tag, CompareItem)
                If it0 IsNot Nothing AndAlso it0.Status <> CmpStatus.Same Then
                    e.Paint(e.CellBounds, e.PaintParts And Not (DataGridViewPaintParts.Background Or DataGridViewPaintParts.SelectionBackground Or
                                                                DataGridViewPaintParts.Border Or DataGridViewPaintParts.Focus Or DataGridViewPaintParts.ContentBackground))
                End If
            ElseIf e.ColumnIndex = 3 Then
                Dim it As CompareItem = TryCast(_grid.Rows(e.RowIndex).Tag, CompareItem)
                If it IsNot Nothing Then
                    Dim fore As Color, back As Color
                    StatusColors(it.Status, fore, back)
                    Dim txt As String = StatusText(it.Status)
                    Using f As New Font(Loc.FontName, 9.0F, FontStyle.Bold)
                        Dim flags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine
                        Dim w As Integer = TextRenderer.MeasureText(e.Graphics, txt, f, Size.Empty, flags).Width + 20
                        Dim r As New Rectangle(e.CellBounds.Left + 12, e.CellBounds.Top + (e.CellBounds.Height - 22) \ 2, w, 22)
                        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias
                        Using path As GraphicsPath = Palette.RoundRect(r, 11)
                            Using b As New SolidBrush(back)
                                e.Graphics.FillPath(b, path)
                            End Using
                        End Using
                        TextRenderer.DrawText(e.Graphics, txt, f, r, fore, flags Or TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
                    End Using
                End If
            ElseIf e.ColumnIndex >= FirstGroupColumn Then
                Dim row As CompareItem = TryCast(_grid.Rows(e.RowIndex).Tag, CompareItem)
                If row IsNot Nothing Then PaintGroupCell(e.Graphics, e.CellBounds, row, e.ColumnIndex - FirstGroupColumn)
            Else
                TextRenderer.DrawText(e.Graphics, Convert.ToString(e.FormattedValue), If(e.CellStyle.Font, _grid.Font),
                                      New Rectangle(e.CellBounds.X + 15, e.CellBounds.Y, e.CellBounds.Width - 27, e.CellBounds.Height),
                                      e.CellStyle.ForeColor, TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or
                                      TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine)
            End If
            e.Handled = True
        End Sub

        ''' <summary>Đường dẫn file của một bên (A hoặc B) cho dòng; rỗng nếu bên đó không có file (Chỉ có ở A/B).</summary>
        Private Function SidePath(it As CompareItem, isA As Boolean) As String
            Dim root As String = If(isA, _fileA, _fileB)
            If CompareService.IsDir(root) Then
                If (isA AndAlso it.Status = CmpStatus.OnlyB) OrElse (Not isA AndAlso it.Status = CmpStatus.OnlyA) Then Return ""
                Return IO.Path.Combine(root, it.Name)
            End If
            Return root
        End Function

        ''' <summary>Chuột phải vào dòng: Mở file (chỉ thư mục và file text), Mở thư mục chứa file, Sao chép đường dẫn, cho từng bên A và B.</summary>
        Private Sub OnRowRightClick(sender As Object, e As DataGridViewCellMouseEventArgs)
            If e.Button <> MouseButtons.Right OrElse e.RowIndex < 0 OrElse _busy Then Return
            Dim it As CompareItem = TryCast(_grid.Rows(e.RowIndex).Tag, CompareItem)
            If it Is Nothing Then Return
            _grid.CurrentCell = _grid.Rows(e.RowIndex).Cells(1)
            Dim pa As String = SidePath(it, True)
            Dim pb As String = SidePath(it, False)
            Dim openable As Boolean = CompareService.IsDir(_fileA) OrElse CompareService.IsText(_fileA)
            Dim menu As New ContextMenuStrip() With {.Font = New Font(Loc.FontName, 9.75F)}
            If openable Then
                AddMenuItem(menu, "Mở file A (cũ)", pa, Function(p) ShellActions.OpenFile(p), "Đã mở file", True)
                AddMenuItem(menu, "Mở file B (mới)", pb, Function(p) ShellActions.OpenFile(p), "Đã mở file", True)
                menu.Items.Add(New ToolStripSeparator())
            End If
            AddMenuItem(menu, "Mở thư mục chứa file A", pa, Function(p) ShellActions.RevealFile(p), "Đã mở thư mục chứa file", False)
            AddMenuItem(menu, "Mở thư mục chứa file B", pb, Function(p) ShellActions.RevealFile(p), "Đã mở thư mục chứa file", False)
            menu.Items.Add(New ToolStripSeparator())
            AddMenuItem(menu, "Sao chép đường dẫn A", pa, Function(p) ShellActions.CopyPath(p), "Đã sao chép đường dẫn", False)
            AddMenuItem(menu, "Sao chép đường dẫn B", pb, Function(p) ShellActions.CopyPath(p), "Đã sao chép đường dẫn", False)
            Palette.SkinMenu(menu)
            menu.Show(Cursor.Position)
        End Sub

        ''' <summary>Thêm một mục menu cho một bên; mờ nếu bên đó không có file (mục mở file còn đòi file có trên đĩa).</summary>
        Private Sub AddMenuItem(menu As ContextMenuStrip, text As String, path As String, action As Func(Of String, String),
                                okMessage As String, needsFile As Boolean)
            Dim enabled As Boolean = path.Length > 0 AndAlso (Not needsFile OrElse File.Exists(path))
            Dim mi As New ToolStripMenuItem(Loc.T(text)) With {.Enabled = enabled}
            AddHandler mi.Click,
                Sub()
                    Dim err As String = action(path)
                    If err Is Nothing Then SetMessage(okMessage) Else SetMessage(err, True)
                End Sub
            menu.Items.Add(mi)
        End Sub

        ''' <summary>Các dòng đã tick ở cột Chọn (bỏ qua dòng Giống), theo thứ tự trong danh sách.</summary>
        Private Function SelectedForReport() As List(Of CompareItem)
            Return _items.Where(Function(x) x.Checked AndAlso x.Status <> CmpStatus.Same).ToList()
        End Function

        ''' <summary>Xuất các component đang chọn thành một báo cáo HTML có mục lục (dùng các ô Bỏ qua đã lưu).</summary>
        Private Sub ExportReport()
            If _busy Then Return
            Dim chosen As List(Of CompareItem) = SelectedForReport()
            If chosen.Count = 0 Then Return
            Dim html As String
            Cursor = Cursors.WaitCursor
            Try
                html = ReportFactory.ForCompare(chosen, _fileA, _fileB)
            Finally
                Cursor = Cursors.Default
            End Try
            If html Is Nothing Then Return
            Dim baseName As String = If(CompareService.IsDir(_fileA), IO.Path.GetFileName(_fileA), IO.Path.GetFileNameWithoutExtension(_fileA))
            Try
                Dim saved As String = ReportSaver.Save(FindForm(), baseName, html)
                If saved IsNot Nothing Then SetMessage("Đã xuất báo cáo: " & saved)
            Catch ex As Exception
                AppData.Log(ex.ToString())
                SetMessage("Xuất báo cáo thất bại", True)
                MessageDialog.Show(FindForm(), "Không lưu được báo cáo:" & vbCrLf & ex.Message, "Xuất báo cáo", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End Try
        End Sub
        ''' <param name="fromDoubleClick">Nhấp đúp: nếu cài đặt bật và mục có Preview thì mở thẳng Preview.</param>
        Private Sub OpenDiff(fromDoubleClick As Boolean)
            If _busy OrElse _current Is Nothing OrElse _current.Status = CmpStatus.Same Then Return
            ' Thứ tự "Mục x / y" theo đúng thứ tự dòng đang hiển thị (đã sắp xếp/lọc) trong bảng
            Dim shown As List(Of CompareItem) = _grid.Rows.Cast(Of DataGridViewRow)().
                Select(Function(r) TryCast(r.Tag, CompareItem)).Where(Function(x) x IsNot Nothing).ToList()
            If shown.Count = 0 OrElse Not shown.Contains(_current) Then shown = _items
            Using dlg As New CompareForm(shown, _current, _fileA, _fileB, Not (CompareService.IsCad(_fileA) OrElse _current.Drawing IsNot Nothing))
                If fromDoubleClick AndAlso AppSettings.Current.SkipCompareWhenPreview Then
                    Using preview As Form = dlg.BuildDirectPreview()
                        If preview IsNot Nothing Then
                            preview.ShowDialog(FindForm())
                            Return
                        End If
                    End Using
                End If
                Dim main As MainForm = TryCast(FindForm(), MainForm)
                If main IsNot Nothing Then main.ShowDiffDialog(dlg) Else dlg.ShowDialog(FindForm())
            End Using
        End Sub

#End Region

    End Class

End Namespace
