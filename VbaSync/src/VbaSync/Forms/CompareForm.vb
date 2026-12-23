Imports System.Drawing
Imports System.IO
Imports System.Threading
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core
Imports VbaSync.Hosts

Namespace Forms

    ''' <summary>Cửa sổ so sánh: trái là code trong file VBA (Cũ), phải là file trong thư mục code (Mới).</summary>
    Public Class CompareForm
        Inherits Form

        Private Shared ReadOnly MsgRed As Color = Palette.MsgRed
        Private Shared ReadOnly MsgGreen As Color = Palette.MsgGreen
        Private Const OldFormat As String = "Windows (CR LF) · Shift-JIS (CP932)"

        Private ReadOnly _list As List(Of FileEntry)
        Private _index As Integer
        Private ReadOnly _filePath As String
        Private ReadOnly _dirPath As String
        ''' <summary>Thư mục chứa file code "Mới": chế độ Sync là .vbasync_export trong thư mục code; chế độ hai file là thư mục của File B.</summary>
        Private ReadOnly _codeDir As String
        Private _old As Dictionary(Of String, String)
        Private _busy As Boolean
        Private ReadOnly _excel As Boolean

        Private _btnPrevFile As RoundButton
        Private _btnNextFile As RoundButton
        Private Const NavLabelSize As Single = 11.25F
        Private _lblPos As Label
        Private _cardOld As CardPanel
        Private _cardNew As CardPanel
        Private _toggle As ToggleButton
        Private _btnOpenNew As RoundButton
        Private _loading As Boolean
        Private _oldStamp As New Dictionary(Of String, DateTime)(StringComparer.OrdinalIgnoreCase)
        Private _oldLive As Boolean
        Private _liveAt As DateTime
        Private _btnFirst As RoundButton
        Private _btnPrev As RoundButton
        Private _btnNext As RoundButton
        Private _btnLast As RoundButton
        Private _lblHunk As Label
        Private _chkOnly As CheckBox
        Private _dropLang As DropBox
        ''' <summary>Ngôn ngữ do người dùng chọn cho cửa sổ này, Nothing = tự động theo đuôi file.</summary>
        Private _langPick As CodeLang? = Nothing
        Private _btnRefresh As RoundButton
        Private _btnExport As RoundButton
        Private _view As DiffView
        Private _nav As DiffNavBar
        Private _legMod As LegendItem
        Private _legMov As LegendItem
        Private _legAdd As LegendItem
        Private _legDel As LegendItem
        Private _lblMsg As Label
        Private _btnPreview As RoundButton

        ' Chế độ hai file: A (trái) và B (phải) đều là file VBA, chỉ để xem
        Private ReadOnly _twoFile As Boolean
        Private ReadOnly _pair As Dictionary(Of String, CompareItem)
        Private ReadOnly _fileB As String

        ''' <summary>Kích thước vùng client mặc định (dùng khi Khôi phục mặc định ở Cài đặt).</summary>
        Friend Shared ReadOnly DefaultClientSize As New Size(1280, 760)

        Public Sub New(items As List(Of CompareItem), start As CompareItem, fileA As String, fileB As String, excel As Boolean)
            _twoFile = True
            _pair = items.ToDictionary(Function(x) x.Name, StringComparer.OrdinalIgnoreCase)
            _list = items.Where(Function(x) x.Status <> CmpStatus.Same).
                Select(Function(x) New FileEntry With {.Name = x.Name, .TypeName = x.TypeName, .Status = FileStatus.Modified}).ToList()
            _index = Math.Max(0, _list.FindIndex(Function(x) start IsNot Nothing AndAlso String.Equals(x.Name, start.Name, StringComparison.OrdinalIgnoreCase)))
            _filePath = fileA
            _fileB = fileB
            _dirPath = IO.Path.GetDirectoryName(fileB)
            _codeDir = _dirPath
            _excel = excel
            InitForm()
        End Sub

        Public Sub New(entries As List(Of FileEntry), start As FileEntry, filePath As String, dirPath As String, excel As Boolean)
            _list = entries.Where(Function(x) x.Status <> FileStatus.Unchanged).ToList()
            _index = Math.Max(0, _list.IndexOf(start))
            _filePath = filePath
            _dirPath = dirPath
            _codeDir = ExportService.CodeDirOf(dirPath)
            _excel = excel
            InitForm()
        End Sub

        Private Sub InitForm()
            Dim excel As Boolean = _excel
            Text = "Compare"
            Icon = AppIcon.Load()
            AutoScaleMode = AutoScaleMode.None
            Font = New Font(Loc.FontName, 9.75F)
            BackColor = Palette.Bg
            ForeColor = Palette.Ink
            ClientSize = DefaultClientSize
            MinimumSize = New Size(1000, 600)
            StartPosition = FormStartPosition.CenterParent
            PositionRestored = WindowMemory.Restore(Me, AppSettings.Current.CompareBounds, AppSettings.Current.CompareMaximized)
            ShowInTaskbar = False
            Padding = New Padding(22, 18, 22, 18)

            BuildUi()
            Loc.Apply(Me)
            ' Màu theo loại file đang so sánh: .dwg xanh ngọc, .dvb hồng mận, Word xanh dương, Excel xanh lục (trước đây Word bị tô xanh lục như Excel)
            Dim drawing As Boolean = _twoFile AndAlso _list.Count > 0 AndAlso _pair(_list(_index).Name).Drawing IsNot Nothing
            Dim accent As Color = If(drawing, Palette.Dwg, If(Not excel, Palette.Cad, If(WordFiles.IsCompareWord(_filePath), Palette.Word, Palette.Green)))
            _cardOld.AccentColor = accent
            If _twoFile Then
                _cardNew.AccentColor = accent
                _cardOld.Caption = "A · Cũ"
                _cardNew.Caption = "B · Mới"
                _cardNew.Title = IO.Path.GetFileName(_fileB)
                _cardNew.SubPath = IO.Path.GetDirectoryName(_fileB)
                _toggle.Visible = False
                _btnOpenNew.Visible = False
                _btnRefresh.Visible = False
            End If
            Palette.Skin(Me)
        End Sub

#Region "Dựng giao diện"

        Private Shared Function NewButton(text As String, Optional kind As ButtonKind = ButtonKind.Normal,
                                          Optional bold As Boolean = False, Optional symbol As String = "") As RoundButton
            Dim b As New RoundButton() With {.Text = text, .Kind = kind, .BoldText = bold, .SymbolText = symbol}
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

        Private _cardsRow As Panel

        Private Sub BuildUi()
            Dim root As New TableLayoutPanel() With {
                .Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 6, .BackColor = Color.Transparent
            }
            root.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            For i As Integer = 0 To 5
                root.RowStyles.Add(If(i = 3, New RowStyle(SizeType.Percent, 100), New RowStyle(SizeType.AutoSize)))
            Next
            root.Controls.Add(BuildTopBar(), 0, 0)
            root.Controls.Add(BuildIgnoreBar(), 0, 1)
            root.Controls.Add(BuildCards(), 0, 2)
            root.Controls.Add(BuildBody(), 0, 3)
            root.Controls.Add(BuildFindBar(), 0, 4)
            root.Controls.Add(BuildFooter(), 0, 5)
            Controls.Add(root)
        End Sub

        Private Shared Function NewFlow(anchor As AnchorStyles) As FlowLayoutPanel
            Return New FlowLayoutPanel() With {
                .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .WrapContents = False,
                .BackColor = Color.Transparent, .Margin = New Padding(0), .Anchor = anchor
            }
        End Function

        ''' <summary>Hàng trên cùng: điều hướng giữa các đoạn khác biệt bên trái, làm mới và duyệt file bên phải.</summary>
        Private Function BuildTopBar() As Control
            Dim t As TableLayoutPanel = NewTable(3)
            t.Margin = New Padding(0, 0, 0, 8)
            t.RowCount = 2
            t.RowStyles.Add(New RowStyle(SizeType.AutoSize))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))

            Dim left As FlowLayoutPanel = NewFlow(AnchorStyles.Left)
            _btnFirst = NewButton("", symbol:="⏮")
            _btnPrev = NewButton("", symbol:="▲")
            _btnNext = NewButton("", symbol:="▼")
            _btnLast = NewButton("", symbol:="⏭")
            _lblHunk = NewLabel("0 / 0", Palette.Ink, NavLabelSize, True)
            _chkOnly = New CheckBox() With {
                .Text = "Ẩn dòng giống nhau", .AutoSize = True, .BackColor = Color.Transparent,
                .Margin = New Padding(0, 7, 0, 0), .Font = New Font(Loc.FontName, 9.75F)
            }
            Dim navTips As New ToolTip()
            TipFont.Apply(navTips)
            navTips.SetToolTip(_btnFirst, Loc.T("Đầu"))
            navTips.SetToolTip(_btnPrev, Loc.T("Trước"))
            navTips.SetToolTip(_btnNext, Loc.T("Sau"))
            navTips.SetToolTip(_btnLast, Loc.T("Cuối"))
            For Each b As RoundButton In {_btnFirst, _btnPrev, _btnNext, _btnLast}
                b.Width = 46
                b.Margin = New Padding(0, 0, 8, 0)
                left.Controls.Add(b)
            Next
            Dim navH As Integer = _btnFirst.Height
            _lblHunk.Margin = New Padding(6, Math.Max(0, (navH - _lblHunk.GetPreferredSize(Size.Empty).Height) \ 2), 0, 0)
            _chkOnly.Margin = New Padding(0, Math.Max(0, (navH - _chkOnly.GetPreferredSize(Size.Empty).Height) \ 2), 0, 0)
            left.Controls.Add(_lblHunk)
            _dropLang = New DropBox() With {.Size = New Size(210, navH), .Font = New Font(Loc.FontName, 9.75F), .Margin = New Padding(16, 0, 0, 0)}
            ' Nhóm Ẩn dòng giống nhau + ô ngôn ngữ: cùng hàng với nút điều hướng khi đủ rộng, không đủ thì xuống hàng hai (căn trái)
            _grpOpts = NewFlow(AnchorStyles.Left)
            _grpOpts.Margin = New Padding(64, 0, 0, 0)
            _grpOpts.Controls.Add(_chkOnly)
            _grpOpts.Controls.Add(_dropLang)
            left.Controls.Add(_grpOpts)
            _topLeft = left

            Dim right As FlowLayoutPanel = NewFlow(AnchorStyles.Right)
            _btnRefresh = NewButton("Làm mới (F5)", ButtonKind.Outline, True, "↻")
            _btnPrevFile = NewButton(If(_twoFile, "‹ Mục trước", "‹ File trước"))
            _lblPos = NewLabel("", Palette.Muted, NavLabelSize, True)
            _btnNextFile = NewButton(If(_twoFile, "Mục sau ›", "File sau ›"))
            _btnRefresh.Width = Math.Max(_btnRefresh.Width, 130)
            _btnRefresh.Margin = New Padding(13, 0, 0, 0)
            _lblPos.Margin = New Padding(14, Math.Max(0, (_btnPrevFile.Height - _lblPos.GetPreferredSize(New Size(0, 0)).Height) \ 2), 14, 0)
            _btnExport = NewButton("Xuất HTML", ButtonKind.Outline, True)
            _btnExport.Margin = New Padding(0, 0, 16, 0)
            _btnPreview = NewButton("Preview", ButtonKind.Outline, True)
            _btnPreview.Margin = New Padding(0, 0, 16, 0)
            _btnPreview.Enabled = False
            ' Preview và Xuất HTML cùng chiều rộng
            Dim actW As Integer = Math.Max(_btnPreview.Width, _btnExport.Width)
            _btnPreview.Width = actW
            _btnExport.Width = actW
            AddHandler _btnPreview.Click, Sub() ShowPreviewOfCurrent()
            right.Controls.Add(_btnPreview)
            right.Controls.Add(_btnExport)
            ' Vạch ngăn giữa nhóm hành động (Preview, Xuất HTML) và nhóm điều hướng file
            right.Controls.Add(New Panel() With {.Width = 1, .Height = 22, .BackColor = Palette.Muted, .Margin = New Padding(0, Math.Max(0, (navH - 22) \ 2), 16, 0)})
            right.Controls.Add(_btnPrevFile)
            right.Controls.Add(_lblPos)
            right.Controls.Add(_btnNextFile)
            right.Controls.Add(_btnRefresh)

            t.Controls.Add(left, 0, 0)
            t.Controls.Add(right, 2, 0)
            _topTable = t
            _topRight = right
            AddHandler SizeChanged, Sub() UpdateTopBarLayout()
            ' Chữ "File n / m" và "n / m" đổi độ dài thì kiểm tra lại có đủ chỗ cho cùng một hàng không
            AddHandler _lblPos.TextChanged, Sub() UpdateTopBarLayout()
            AddHandler _lblHunk.TextChanged, Sub() UpdateTopBarLayout()

            AddHandler _btnFirst.Click, Sub() _view.GoFirst()
            AddHandler _btnPrev.Click, Sub() _view.GoPrev()
            AddHandler _btnNext.Click, Sub() _view.GoNext()
            AddHandler _btnLast.Click, Sub() _view.GoLast()
            AddHandler _chkOnly.CheckedChanged, Sub() _view.OnlyDiff = _chkOnly.Checked
            AddHandler _dropLang.Click, Sub() ChooseLanguage()
            AddHandler _btnRefresh.Click, Sub() LoadLive(False)
            AddHandler _btnExport.Click, Sub() ExportReport()
            AddHandler _btnPrevFile.Click, Sub() MoveFile(-1)
            AddHandler _btnNextFile.Click, Sub() MoveFile(1)
            Return t
        End Function

        Private _grpOpts As FlowLayoutPanel
        Private _topLeft As FlowLayoutPanel
        Private _topRight As FlowLayoutPanel
        Private _topTable As TableLayoutPanel
        Private _optsBelow As Boolean = False

        ''' <summary>Thanh trên: nhóm Ẩn dòng giống nhau + ô ngôn ngữ nằm cùng hàng khi đủ rộng, không đủ thì xuống hàng hai căn trái (không để che các nút).</summary>
        Private Sub UpdateTopBarLayout()
            If _topTable Is Nothing OrElse _grpOpts Is Nothing OrElse _topRight Is Nothing Then Return
            Dim navW As Integer = 0
            For Each c As Control In _topLeft.Controls
                If c IsNot _grpOpts Then navW += c.GetPreferredSize(Size.Empty).Width + c.Margin.Horizontal
            Next
            Dim need As Integer = navW + 64 + _grpOpts.GetPreferredSize(Size.Empty).Width + _topRight.GetPreferredSize(Size.Empty).Width + 16
            Dim avail As Integer = ClientSize.Width - Padding.Horizontal
            Dim below As Boolean = avail < need
            If below = _optsBelow AndAlso _grpOpts.Parent IsNot Nothing Then Return
            _optsBelow = below
            _topTable.SuspendLayout()
            If below Then
                _topLeft.Controls.Remove(_grpOpts)
                _grpOpts.Margin = New Padding(0, 8, 0, 0)
                _topTable.Controls.Add(_grpOpts, 0, 1)
                _topTable.SetColumnSpan(_grpOpts, 3)
            Else
                _topTable.Controls.Remove(_grpOpts)
                _grpOpts.Margin = New Padding(64, 0, 0, 0)
                _topLeft.Controls.Add(_grpOpts)
            End If
            _topTable.ResumeLayout(True)
        End Sub

        Private _chkSpace As CheckBox
        Private _chkCase As CheckBox
        Private _chkBlank As CheckBox
        Private _lastOld As String = ""
        ' Hàng gốc (tiếng Việt) khi khung diff đang hiện bản dịch tiếng Nhật; Preview cần bản gốc để đọc từ khóa
        Private _origRows As List(Of DiffRow) = Nothing
        Private _lastNew As String = ""

        ''' <summary>Hàng các ô Bỏ qua khác biệt không quan trọng và ô Ẩn dòng giống nhau; lần chọn được nhớ trong settings.</summary>
        Private Function BuildIgnoreBar() As Control
            Dim outer As FlowLayoutPanel = NewFlow(AnchorStyles.Left)
            outer.Margin = New Padding(0, 0, 0, 12)
            Dim f As FlowLayoutPanel = NewFlow(AnchorStyles.Left)
            f.BackColor = Palette.Surface
            f.Padding = New Padding(12, 0, 0, 6)
            AddHandler f.Paint, Sub(sender As Object, e As PaintEventArgs)
                                    e.Graphics.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias
                                    Using pth As New Drawing2D.GraphicsPath(), pen As New Pen(Palette.Line)
                                        Dim r As Rectangle = New Rectangle(0, 0, f.Width - 1, f.Height - 1)
                                        Dim d As Integer = 12
                                        pth.AddArc(r.X, r.Y, d, d, 180, 90)
                                        pth.AddArc(r.Right - d, r.Y, d, d, 270, 90)
                                        pth.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90)
                                        pth.AddArc(r.X, r.Bottom - d, d, d, 90, 90)
                                        pth.CloseFigure()
                                        e.Graphics.DrawPath(pen, pth)
                                    End Using
                                End Sub
            outer.Controls.Add(f)
            Dim lbl As Label = NewLabel("Bỏ qua", Palette.Muted, 9.75F, True)
            lbl.Margin = New Padding(0, 7, 12, 0)
            f.Controls.Add(lbl)
            Dim s As AppSettings = AppSettings.Current
            _chkSpace = NewIgnoreBox("Khoảng trắng đầu/cuối", "Bỏ qua thụt lề và khoảng trắng thừa ở hai đầu dòng", s.IgnoreSpace)
            _chkCase = NewIgnoreBox("Hoa thường", "Bỏ qua khác biệt chữ hoa và chữ thường", s.IgnoreCase)
            _chkBlank = NewIgnoreBox("Dòng trống", "Bỏ qua dòng trống thêm hoặc bớt", s.IgnoreBlank)
            f.Controls.Add(_chkSpace)
            f.Controls.Add(_chkCase)
            f.Controls.Add(_chkBlank)
            ' Cửa sổ hai file: các mục Bỏ qua lấy từ Tùy chọn so sánh ở tab Compare, không chỉnh ở đây
            If _twoFile Then
                lbl.Visible = False
                _chkSpace.Visible = False
                _chkCase.Visible = False
                _chkBlank.Visible = False
                outer.Visible = False
            End If
            Dim h As EventHandler = Sub(sender As Object, e As EventArgs) OnIgnoreChanged()
            AddHandler _chkSpace.CheckedChanged, h
            AddHandler _chkCase.CheckedChanged, h
            AddHandler _chkBlank.CheckedChanged, h
            Return outer
        End Function

        Private Function NewIgnoreBox(text As String, tip As String, isOn As Boolean) As CheckBox
            Dim c As New CheckBox() With {
                .Text = Loc.T(text), .AutoSize = True, .BackColor = Color.Transparent, .Checked = isOn,
                .Margin = New Padding(0, 7, 14, 0), .Font = New Font(Loc.FontName, 9.75F)
            }
            Dim tt As New ToolTip()
            TipFont.Apply(tt)
            tt.SetToolTip(c, Loc.T(tip))
            Return c
        End Function

        Private Function IgnoreOptions() As DiffOptions
            ' Cửa sổ mở từ tab Compare dùng Tùy chọn so sánh (kiểu chú thích theo file đang xem)
            If _twoFile Then
                If _list.Count = 0 OrElse CompareService.IsWorkbookPart(Current.TypeName) OrElse Current.TypeName = DwgCompare.TypeName Then Return New DiffOptions()
                Return CompareOptions.FromSettings().Diff().ForFile(Current.Name)
            End If
            Return New DiffOptions With {.IgnoreSpace = _chkSpace.Checked, .IgnoreCase = _chkCase.Checked, .IgnoreBlank = _chkBlank.Checked}
        End Function

        Private Sub OnIgnoreChanged()
            Dim s As AppSettings = AppSettings.Current
            s.IgnoreSpace = _chkSpace.Checked
            s.IgnoreCase = _chkCase.Checked
            s.IgnoreBlank = _chkBlank.Checked
            s.Save()
            If _busy OrElse _list.Count = 0 Then Return
            If _twoFile OrElse _old IsNot Nothing Then ShowCurrent()
        End Sub

        ''' <summary>Thông báo khi hai bên khác chữ nhưng giống nhau sau khi bỏ qua.</summary>
        Private Function IgnoreNote(res As DiffResult) As String
            If res.Hunks.Count = 0 AndAlso IgnoreOptions().Any AndAlso _lastOld <> _lastNew Then Return "Giống nhau khi bỏ qua các mục đã chọn"
            Return ""
        End Function

        Private _findBar As Panel
        Private _cmbFind As ComboBox
        Private _lblHit As Label
        Private _chkWhole As CheckBox
        Private _chkMatchCase As CheckBox
        Private _chkWrap As CheckBox
        Private _cmbSide As ComboBox
        Private ReadOnly _findHistory As New List(Of String)()
        Private _findBusy As Boolean

        ''' <summary>Thanh Find 1 hàng dọc theo cạnh dưới khung code; chỉ nút ✕ mới tắt. Lịch sử chỉ nhớ trong cửa sổ này.</summary>
        Private Function BuildFindBar() As Control
            _findBar = New Panel() With {
                .Dock = DockStyle.Fill, .Height = 44, .Visible = False, .BackColor = Palette.Surface, .Padding = New Padding(1),
                .Margin = New Padding(0, 0, 0, 10)
            }
            AddHandler _findBar.Paint, Sub(sender As Object, e As PaintEventArgs)
                                           Using pen As New Pen(Palette.Line)
                                               e.Graphics.DrawRectangle(pen, 0, 0, _findBar.Width - 1, _findBar.Height - 1)
                                           End Using
                                       End Sub

            Dim btnClose As New Button() With {
                .Text = "✕", .FlatStyle = FlatStyle.Flat, .Width = 36, .Height = 28, .Dock = DockStyle.Right,
                .ForeColor = Color.FromArgb(211, 47, 47), .Font = New Font("Segoe UI Symbol", 10.0F, FontStyle.Bold),
                .BackColor = Palette.Surface, .TabStop = False, .Cursor = Cursors.Hand
            }
            btnClose.FlatAppearance.BorderSize = 0
            AddHandler btnClose.Click, Sub() CloseFind()

            Dim flow As New FlowLayoutPanel() With {
                .Dock = DockStyle.Fill, .WrapContents = False, .BackColor = Color.Transparent,
                .Padding = New Padding(12, 8, 0, 0)
            }
            Dim title As Label = NewLabel("Find", Palette.Ink, 9.75F, True)
            title.Margin = New Padding(0, 5, 10, 0)

            _cmbFind = New ComboBox() With {.Width = 340, .DropDownStyle = ComboBoxStyle.DropDown, .Margin = New Padding(0, 1, 8, 0), .MaxDropDownItems = 10}
            _lblHit = NewLabel("0 / 0", Palette.Muted)
            _lblHit.Margin = New Padding(2, 5, 8, 0)
            Dim up As RoundButton = NewButton("", symbol:="▲")
            Dim down As RoundButton = NewButton("", symbol:="▼")
            For Each b As RoundButton In {up, down}
                b.Size = New Size(34, 28)
                b.Margin = New Padding(0, 0, 4, 0)
            Next
            _chkWhole = NewFindCheck("Từ nguyên vẹn")
            _chkMatchCase = NewFindCheck("Phân biệt hoa thường")
            _chkWrap = NewFindCheck("Vòng lại")
            _chkWhole.Margin = New Padding(0, 5, 0, 0)
            _cmbSide = New ComboBox() With {.Width = 64, .DropDownStyle = ComboBoxStyle.DropDownList, .Margin = New Padding(0, 1, 8, 0)}
            _cmbSide.Items.AddRange(New Object() {Loc.T("Mới"), Loc.T("Cũ"), Loc.T("Cả hai")})
            _cmbSide.SelectedIndex = 0 ' mặc định Mới

            flow.Controls.AddRange(New Control() {title, _cmbFind, _cmbSide, _lblHit, up, down})
            flow.Dock = DockStyle.Fill
            flow.AutoSize = True
            Dim mid As New FlowLayoutPanel() With {
                .AutoSize = True, .WrapContents = False, .BackColor = Color.Transparent, .Margin = New Padding(0), .Anchor = AnchorStyles.None
            }
            mid.Controls.AddRange(New Control() {_chkWhole, _chkMatchCase, _chkWrap})
            Dim tbl As New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 1, .BackColor = Color.Transparent}
            tbl.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
            tbl.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            tbl.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
            flow.Dock = DockStyle.None
            flow.Anchor = AnchorStyles.Left Or AnchorStyles.Top
            tbl.Controls.Add(flow, 0, 0)
            tbl.Controls.Add(mid, 1, 0)
            _findBar.Controls.Add(tbl)
            _findBar.Controls.Add(btnClose)

            AddHandler _cmbFind.TextChanged, Sub() RunFind()
            AddHandler _cmbFind.SelectedIndexChanged, Sub() RunFind()
            AddHandler _cmbFind.KeyDown, Sub(sender As Object, e As KeyEventArgs)
                                             If e.KeyCode = Keys.Enter Then
                                                 e.Handled = True
                                                 e.SuppressKeyPress = True
                                                 StepFind(If(e.Shift, -1, 1))
                                             End If
                                         End Sub
            AddHandler up.Click, Sub() StepFind(-1)
            AddHandler down.Click, Sub() StepFind(1)
            For Each c As CheckBox In {_chkWhole, _chkMatchCase}
                AddHandler c.CheckedChanged, Sub() RunFind()
            Next
            AddHandler _cmbSide.SelectedIndexChanged, Sub() RunFind()
            AddHandler _view.SearchChanged, Sub() UpdateHitLabel()
            Return _findBar
        End Function

        Private Function NewFindCheck(text As String) As CheckBox
            Return New CheckBox() With {
                .Text = Loc.T(text), .AutoSize = True, .BackColor = Color.Transparent,
                .Margin = New Padding(10, 5, 0, 0), .Font = New Font(Loc.FontName, 9.75F)
            }
        End Function

        Private Sub ShowFind()
            If _busy Then Return
            _findBar.Visible = True
            Dim sel As String = _view.GetSelectedText()
            If sel.Length > 0 AndAlso sel.IndexOf(vbLf) < 0 AndAlso sel.IndexOf(vbCr) < 0 Then _cmbFind.Text = sel
            _cmbFind.Focus()
            _cmbFind.SelectAll()
            RunFind()
        End Sub

        Private Sub CloseFind()
            RememberFind()
            _view.ClearSearch()
            _findBar.Visible = False
            _view.Focus()
        End Sub

        Private Sub RunFind()
            If _findBusy OrElse _findBar Is Nothing OrElse Not _findBar.Visible Then Return
            _view.SetSearch(_cmbFind.Text, _chkMatchCase.Checked, _chkWhole.Checked, FindSideOf(_cmbSide.SelectedIndex))
            If _cmbFind.Text.Length > 0 AndAlso _view.HitCount = 0 Then
                SetMessage("Không tìm thấy", True)
                _notFoundShown = True
            ElseIf _notFoundShown Then
                ' Có kết quả (hoặc ô tìm đã xóa): bỏ dòng "Không tìm thấy" đỏ còn sót
                _notFoundShown = False
                If _lblMsg.Text = Loc.T("Không tìm thấy") Then SetMessage("")
            End If
        End Sub

        Private _notFoundShown As Boolean

        ''' <summary>Mục đang chọn ở ô vùng tìm (0 Mới, 1 Cũ, 2 Cả hai) đổi sang tham số side của DiffView.SetSearch (2 Mới, 1 Cũ, 0 cả hai).</summary>
        Private Shared Function FindSideOf(index As Integer) As Integer
            Select Case index
                Case 1 : Return 1
                Case 2 : Return 0
                Case Else : Return 2
            End Select
        End Function

        Private Sub RememberFind()
            Dim t As String = _cmbFind.Text.Trim()
            If t.Length = 0 Then Return
            _findBusy = True
            Dim keep As String = _cmbFind.Text
            _findHistory.RemoveAll(Function(x) String.Equals(x, t, StringComparison.OrdinalIgnoreCase))
            _findHistory.Insert(0, t)
            If _findHistory.Count > 20 Then _findHistory.RemoveRange(20, _findHistory.Count - 20)
            _cmbFind.Items.Clear()
            _cmbFind.Items.AddRange(_findHistory.Cast(Of Object).ToArray())
            _cmbFind.Text = keep
            _findBusy = False
        End Sub

        Private Sub StepFind(delta As Integer)
            RememberFind()
            If _cmbFind.Text.Length = 0 Then Return
            If _view.HitCount = 0 Then
                RunFind()
                Return
            End If
            If Not _view.MoveHit(delta, _chkWrap.Checked) Then SetMessage(If(delta > 0, "Đã đến kết quả cuối", "Đã đến kết quả đầu"), True)
        End Sub

        Private Sub UpdateHitLabel()
            If _lblHit Is Nothing Then Return
            _lblHit.Text = If(_view.HitCount = 0, "0 / 0", (_view.HitIndex + 1) & " / " & _view.HitCount)
        End Sub

        ''' <summary>Thẻ Cũ và Mới đặt đúng vị trí, độ rộng của hai khung code bên dưới; nút chọn nằm trên cột NavBar.</summary>
        Private Function BuildCards() As Control
            _cardsRow = New Panel() With {.Dock = DockStyle.Fill, .Height = 82, .BackColor = Color.Transparent, .Margin = New Padding(0, 0, 0, 6)}

            _cardOld = New CardPanel() With {
                .Caption = "Cũ · code trong file VBA", .AccentColor = Palette.Green,
                .Title = IO.Path.GetFileName(_filePath), .SubPath = IO.Path.GetDirectoryName(_filePath)
            }
            _cardNew = New CardPanel() With {
                .Caption = "Mới · file trong thư mục code", .AccentColor = Palette.Orange, .SubPath = _codeDir
            }
            _btnOpenNew = NewButton("Mở")
            _cardNew.AddButton(_btnOpenNew)
            _toggle = New ToggleButton()

            _cardsRow.Controls.Add(_cardOld)
            _cardsRow.Controls.Add(_cardNew)
            _cardsRow.Controls.Add(_toggle)
            AddHandler _cardsRow.Resize, Sub() AlignCards()

            AddHandler _toggle.CheckedChanged, Sub() OnToggled()
            AddHandler _btnOpenNew.Click, Sub() OpenNewFile()
            Return _cardsRow
        End Function

        Private Sub AlignCards()
            If _view Is Nothing OrElse _nav Is Nothing OrElse Not _view.IsHandleCreated OrElse Not _cardsRow.IsHandleCreated Then Return
            Dim vx As Integer = _cardsRow.PointToClient(_view.PointToScreen(Point.Empty)).X
            Dim pw As Integer = _view.PaneWidth
            _cardOld.SetBounds(vx + 1, 0, pw, 82)
            Dim nx2 As Integer = vx + 1 + pw + _view.PaneGap
            _cardNew.SetBounds(nx2, 0, vx + _view.Width - nx2, 82)
            Dim nx As Integer = _cardsRow.PointToClient(_nav.PointToScreen(Point.Empty)).X
            _toggle.SetBounds(nx, (82 - _toggle.Height) \ 2, _nav.Width, _toggle.Height)
        End Sub

        Private Function BuildBody() As Control
            Dim t As New TableLayoutPanel() With {
                .Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 1, .BackColor = Color.Transparent,
                .Margin = New Padding(0, 0, 0, 10)
            }
            t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 96))
            t.RowStyles.Add(New RowStyle(SizeType.Percent, 100))

            _view = New DiffView() With {.Dock = DockStyle.Fill, .Margin = New Padding(0)}
            _nav = New DiffNavBar(_view) With {.Dock = DockStyle.Fill, .Margin = New Padding(12, 0, 0, 0)}
            t.Controls.Add(_view, 0, 0)
            t.Controls.Add(_nav, 1, 0)
            AddHandler _view.CurrentChanged, Sub() UpdateHunkInfo()
            AddHandler _view.PreviewRequested, Sub(idx) ShowPreview(idx)
            AddHandler _view.Resize, Sub() AlignCards()
            AddHandler _nav.Resize, Sub() AlignCards()
            AddHandler _view.HandleCreated, Sub() AlignCards()
            Return t
        End Function
        Private Function BuildFooter() As Control
            Dim t As TableLayoutPanel = NewTable(3)
            t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))

            Dim leg As New FlowLayoutPanel() With {
                .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .WrapContents = False,
                .BackColor = Color.Transparent, .Margin = New Padding(0), .Anchor = AnchorStyles.Right
            }
            _legMod = New LegendItem(DiffColors.IconMod, DiffColors.ModBack, DiffColors.ModIcon, "Đã sửa")
            _legAdd = New LegendItem(DiffColors.IconAdd, DiffColors.AddBack, DiffColors.AddIcon, "Thêm")
            _legDel = New LegendItem(DiffColors.IconDel, DiffColors.DelBack, DiffColors.DelIcon, "Xóa")
            leg.Controls.Add(_legMod)
            leg.Controls.Add(_legAdd)
            leg.Controls.Add(_legDel)
            _legMov = New LegendItem(DiffColors.IconMov, DiffColors.MovBack, DiffColors.MovIcon, "Di chuyển")
            leg.Controls.Add(_legMov)

            _lblMsg = NewLabel("", MsgGreen)
            ' Chiếm cột giữa và tự cắt bằng dấu ... khi dài, tránh AutoSize đo thiếu độ rộng làm mất chữ cuối (tên file tiếng Nhật)
            _lblMsg.AutoSize = False
            _lblMsg.AutoEllipsis = True
            _lblMsg.TextAlign = ContentAlignment.MiddleLeft
            _legMov.Margin = New Padding(0)

            _lblMsg.Dock = DockStyle.Fill
            t.Controls.Add(_lblMsg, 1, 0)
            t.Controls.Add(leg, 2, 0)
            Return t
        End Function

#End Region

        Private Sub SetMessage(text As String, Optional alert As Boolean = False)
            _lblMsg.Text = Loc.T(text)
            _lblMsg.ForeColor = If(alert, MsgRed, MsgGreen)
        End Sub

        ''' <summary>Nút Preview ở thanh trên (trước Xuất HTML): luôn hiện, chỉ bật với mục có Preview và có khối khác biệt.</summary>
        Private Sub UpdatePreviewButton()
            If _btnPreview Is Nothing Then Return
            _btnPreview.Enabled = _view.PreviewEnabled AndAlso _view.HunkCount > 0 AndAlso Not _busy
        End Sub
        Private Sub ShowPreviewOfCurrent()
            Dim i As Integer = _view.CurrentHunk
            If i < 0 OrElse i >= _view.Hunks.Count Then Return
            ShowPreview(_view.Hunks(i).First)
        End Sub

        Private Sub PostToUi(action As Action)
            If IsDisposed OrElse Not IsHandleCreated Then Return
            BeginInvoke(action)
        End Sub

        Private Sub SetBusy(busy As Boolean)
            _busy = busy
            For Each b As RoundButton In {_btnRefresh, _btnExport, _btnOpenNew, _btnFirst, _btnPrev, _btnNext, _btnLast, _btnPrevFile, _btnNextFile, _btnPreview}
                b.Enabled = Not busy
            Next
            _chkOnly.Enabled = Not busy
            _dropLang.Enabled = Not busy
            _chkSpace.Enabled = Not busy
            _chkCase.Enabled = Not busy
            _chkBlank.Enabled = Not busy
            _toggle.Enabled = Not busy
            Cursor = If(busy, Cursors.AppStarting, Cursors.Default)
            If busy Then
                ActiveControl = _view
            Else
                UpdateNavState()
            End If
        End Sub

#Region "Đọc code trong file VBA"

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            AlignCards()
            If _twoFile Then
                ShowCurrentPair()
                Return
            End If
            ' Mặc định dùng bản lưu lúc export/import để khỏi mở Excel và hỏi mật khẩu; chưa có bản lưu thì đọc trực tiếp
            If SnapshotStore.HasAny(_dirPath) Then
                Try
                    LoadSnapshot()
                    Return
                Catch ex As Exception
                    AppData.Log("Compare: could not read snapshot: " & ex.Message)
                End Try
            End If
            LoadLive(True)
        End Sub

        ''' <summary>True nếu vị trí và kích thước đã được áp từ lần dùng trước.</summary>
        Public Property PositionRestored As Boolean

        Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
            If _busy AndAlso e.CloseReason <> CloseReason.WindowsShutDown Then
                e.Cancel = True
                SetMessage("Đang đọc file VBA, vui lòng đợi xong rồi đóng", True)
                Return
            End If
            Dim max As Boolean
            Dim st As AppSettings = AppSettings.Current
            st.CompareBounds = WindowMemory.Capture(Me, max)
            st.CompareMaximized = max
            st.Save()
            MyBase.OnFormClosing(e)
        End Sub

        Private Function AskPassword(attempt As Integer) As String
            Activate()
            Using dlg As New PasswordForm(IO.Path.GetFileName(_filePath), attempt, 3)
                If dlg.ShowDialog(Me) = DialogResult.OK Then Return dlg.Password
                Return Nothing
            End Using
        End Function

        Private Sub LoadSnapshot()
            Dim all As Dictionary(Of String, SnapshotFile) = SnapshotStore.ReadAll(_dirPath)
            Dim texts As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            _oldStamp.Clear()
            For Each kv As KeyValuePair(Of String, SnapshotFile) In all
                texts(kv.Key) = kv.Value.Text
                _oldStamp(kv.Key) = kv.Value.SavedAt
            Next
            _old = texts
            _oldLive = False
            AppData.Log("Compare: using snapshot (" & texts.Count & " files)")
            ShowCurrent()
        End Sub

        ''' <summary>Export file VBA ra thư mục tạm để lấy code hiện tại của mọi component, đọc vào bộ nhớ rồi xóa thư mục tạm. saveSnapshot: lưu làm bản "Cũ" cho các lần sau.</summary>
        Private Sub LoadLive(saveSnapshot As Boolean)
            If _busy Then Return
            Dim file As String = _filePath
            Dim tempDir As String = IO.Path.Combine(IO.Path.GetTempPath(), "VbaSync", "compare_" & Guid.NewGuid().ToString("N"))
            SetBusy(True)
            SetMessage("Đang đọc code trong file VBA")
            AppData.Log("Compare: reading code from " & file)

            Dim worker As New Thread(
                Sub()
                    Dim texts As Dictionary(Of String, String) = Nothing
                    Dim errText As String = Nothing
                    Dim files As New List(Of KeyValuePair(Of String, Byte()))
                    Try
                        Dim comps As List(Of ExportedComponent) = CompareService.HostFor(file).Export(
                            file, tempDir, Sub(msg) PostToUi(Sub() SetMessage(msg)),
                            Function(attempt) CStr(Invoke(New Func(Of String)(Function() AskPassword(attempt)))))
                        texts = New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
                        For Each c As ExportedComponent In comps
                            Dim path As String = IO.Path.Combine(tempDir, c.MainFile)
                            texts(c.MainFile) = Normalizer.ReadNormalized(path)
                            files.Add(New KeyValuePair(Of String, Byte())(c.MainFile, IO.File.ReadAllBytes(path)))
                        Next
                        If saveSnapshot Then
                            Try
                                SnapshotStore.ReplaceAll(_dirPath, files)
                            Catch ex As Exception
                                AppData.Log("Compare: could not save snapshot: " & ex.Message)
                            End Try
                        End If
                    Catch ex As HostException
                        errText = ex.Message
                    Catch ex As Exception
                        errText = "Lỗi không mong đợi: " & ex.Message
                        AppData.Log(ex.ToString())
                    End Try
                    ExportService.CleanTemp(tempDir)
                    PostToUi(Sub() FinishLoad(texts, errText, saveSnapshot))
                End Sub)
            worker.SetApartmentState(ApartmentState.STA)
            worker.IsBackground = False
            worker.Start()
        End Sub

        Private Sub FinishLoad(texts As Dictionary(Of String, String), errText As String, savedSnapshot As Boolean)
            SetBusy(False)
            If errText IsNot Nothing Then
                AppData.Log("Compare failed: " & errText.Replace(vbCrLf, " "))
                MessageDialog.Show(Me, errText, "Không đọc được file VBA", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                If _old Is Nothing Then Close() Else SetMessage("Làm mới thất bại", True)
                Return
            End If
            _old = texts
            _oldLive = True
            _liveAt = DateTime.Now
            If savedSnapshot Then
                _oldStamp.Clear()
                For Each k As String In texts.Keys
                    _oldStamp(k) = _liveAt
                Next
            End If
            ShowCurrent()
            ' Bấm Làm mới (F5) thì báo giờ cụ thể; lần đọc đầu khi mở cửa sổ (savedSnapshot = True) không báo
            If Not savedSnapshot Then SetMessage("Đã làm mới lúc " & _liveAt.ToString("HH:mm:ss"))
        End Sub

#End Region

#Region "Hiển thị file"

        Private ReadOnly Property Current As FileEntry
            Get
                Return _list(_index)
            End Get
        End Property

        Private Sub MoveFile(delta As Integer)
            Dim n As Integer = _index + delta
            If n < 0 OrElse n >= _list.Count Then Return
            _index = n
            ShowCurrent()
        End Sub

        Private Sub ShowCurrent()
            If _twoFile Then
                ShowCurrentPair()
                Return
            End If
            If _list.Count = 0 OrElse _old Is Nothing Then Return
            Dim en As FileEntry = Current
            Text = Loc.T("Compare · " & en.Name)
            _cardNew.Title = en.Name

            Dim oldText As String = ""
            Dim hasOld As Boolean = _old.TryGetValue(en.Name, oldText)
            If Not hasOld Then oldText = ""
            Dim stamp As DateTime
            If _oldLive Then
                _cardOld.Caption = "Cũ · code trong file VBA (đọc lúc " & _liveAt.ToString("HH:mm:ss") & ")"
            ElseIf hasOld AndAlso _oldStamp.TryGetValue(en.Name, stamp) Then
                _cardOld.Caption = "Cũ · bản lưu lúc " & stamp.ToString("HH:mm:ss dd/MM")
            Else
                _cardOld.Caption = "Cũ · code trong file VBA"
            End If
            Dim newPath As String = IO.Path.Combine(_codeDir, en.Name)
            Dim newText As String = ""
            Dim hasNew As Boolean = File.Exists(newPath)
            Dim newFormat As String = "Không có file"
            If hasNew Then
                Try
                    Dim bytes As Byte() = File.ReadAllBytes(newPath)
                    newFormat = Normalizer.DescribeFormat(bytes)
                    newText = Normalizer.ReadNormalized(newPath)
                Catch ex As Exception
                    hasNew = False
                    newFormat = "Không đọc được"
                    AppData.Log("Compare: could not read " & newPath & ": " & ex.Message)
                End Try
            End If

            _lastOld = oldText
            _lastNew = newText
            Dim res As DiffResult = DiffEngine.Compare(oldText, newText, IgnoreOptions())
            _view.Language = EffectiveLang(en.Name)
            _view.PreviewEnabled = IsPreviewType(en.TypeName)
            UpdateLangLabel(en.Name)
            ApplyScopeOwner(en.Name, en.TypeName)
            _view.SetResult(res)
            UpdatePreviewButton()
            _legMod.Count = res.ModifiedCount
            _legAdd.Count = res.AddedCount
            _legDel.Count = res.DeletedCount
            _legMov.Count = res.MovedCount
            _view.SetInfo(Loc.T(If(hasOld, "Lines: " & res.Rows.Where(Function(r) r.OldNo > 0).Count() & " · " & OldFormat, "Không có trong file VBA")),
                          Loc.T(If(hasNew, "Lines: " & res.Rows.Where(Function(r) r.NewNo > 0).Count() & " · " & newFormat, newFormat)))

            _lblPos.Text = Loc.T("File " & (_index + 1) & " / " & _list.Count)
            UpdateNavState()
            UpdateHunkInfo()

            _loading = True
            _toggle.Checked = en.Checked
            _loading = False
            If Not hasNew Then
                SetMessage("File đã xóa khỏi thư mục code, import sẽ bỏ qua", True)
            Else
                ShowTickMessage(If(Not hasOld, "File chưa có trong file VBA, import sẽ thêm mới", If(res.Hunks.Count = 0, If(IgnoreNote(res).Length > 0, IgnoreNote(res), "Hai bên giống nhau"), "")))
            End If
        End Sub

        Private Sub ShowCurrentPair()
            If _list.Count = 0 Then Return
            Dim en As FileEntry = Current
            Dim it As CompareItem = _pair(en.Name)
            Text = Loc.T("Compare · " & en.Name)

            _lastOld = it.TextA
            _lastNew = it.TextB
            Dim res As DiffResult = DwgCompare.ResultOf(it, it.TextA, it.TextB, IgnoreOptions())
            LocalizeData(res, en.TypeName)
            _view.Language = EffectiveLang(en.Name)
            _view.PreviewEnabled = IsPreviewType(en.TypeName) OrElse it.Drawing IsNot Nothing
            UpdateLangLabel(en.Name)
            _dropLang.Visible = Not IsDataType(en.TypeName)
            ApplyScopeOwner(en.Name, en.TypeName)
            _view.SetResult(res)
            UpdatePreviewButton()
            _legMod.Count = res.ModifiedCount
            _legAdd.Count = res.AddedCount
            _legDel.Count = res.DeletedCount
            _legMov.Count = res.MovedCount
            _view.SetInfo(Loc.T(If(it.Status <> CmpStatus.OnlyB, "Lines: " & it.LinesA, "Không có trong file này")),
                          Loc.T(If(it.Status <> CmpStatus.OnlyA, "Lines: " & it.LinesB, "Không có trong file này")))

            _lblPos.Text = Loc.T("Mục " & (_index + 1) & " / " & _list.Count)
            UpdateNavState()
            UpdateHunkInfo()
            SetMessage(en.Name & If(it.Status = CmpStatus.OnlyA, " · Chỉ có ở A", If(it.Status = CmpStatus.OnlyB, " · Chỉ có ở B", "")) &
                       If(IgnoreNote(res).Length > 0, " · " & IgnoreNote(res), "") & If(it.Note.Length > 0, " · " & it.Note, ""), it.Note.Length > 0 AndAlso it.TypeName <> DwgCompare.TypeName)
        End Sub

        Private Sub UpdateNavState()
            If _busy Then Return
            _btnPrevFile.Enabled = _index > 0
            _btnNextFile.Enabled = _index < _list.Count - 1
            Dim hasHunks As Boolean = _view.HunkCount > 0
            _btnFirst.Enabled = hasHunks
            _btnLast.Enabled = hasHunks
            _btnPrev.Enabled = hasHunks AndAlso _view.CurrentHunk > 0
            _btnNext.Enabled = hasHunks AndAlso _view.CurrentHunk < _view.HunkCount - 1
            _toggle.Enabled = Not _twoFile AndAlso _list.Count > 0 AndAlso Current.Status <> FileStatus.Deleted
            _btnOpenNew.Enabled = _list.Count > 0
            UpdatePreviewButton()
        End Sub

        Private Sub UpdateHunkInfo()
            _lblHunk.Text = If(_view.HunkCount = 0, "0 / 0", (_view.CurrentHunk + 1) & " / " & _view.HunkCount)
            UpdateNavState()
        End Sub

        ' Chỉ đổi trạng thái chọn; việc import thực hiện ở cửa sổ chính
        Private Sub OnToggled()
            If _loading OrElse _list.Count = 0 Then Return
            Current.Checked = _toggle.Checked
            ShowTickMessage("")
        End Sub

        Private Sub ShowTickMessage(note As String)
            Dim isOn As Boolean = _toggle.Checked
            Dim text As String = If(isOn, "File này đang được chọn để import", "File này không chọn để import")
            If note.Length > 0 Then text &= " · " & note
            SetMessage(text, Not isOn)
        End Sub

        Private Shared Function WrittenAt(path As String) As DateTime?
            Try
                If File.Exists(path) Then Return File.GetLastWriteTime(path)
            Catch ex As Exception
                AppData.Log("Could not read LastWriteTime of " & path & ": " & ex.Message)
            End Try
            Return Nothing
        End Function

        ''' <summary>Ngôn ngữ Nhật: dịch chữ hiển thị của các dòng do XlsxReader sinh ra; giữ bản gốc trong _origRows cho Preview.</summary>
        Private Sub LocalizeData(res As DiffResult, typeName As String)
            _origRows = Nothing
            If Not Loc.IsJa Then Return
            ' Word: DocPreviewForm đọc bản gốc (_lastOld, _lastNew) nên chỉ cần đổi chữ hiển thị
            If IsDocPreviewItem(typeName) Then
                DiffEngine.Retext(res, Function(s) Loc.TWord(s, typeName = DocxReader.FormatType))
                Return
            End If
            If typeName <> XlsxReader.FormatType AndAlso typeName <> XlsxReader.ObjectsType AndAlso typeName <> XlsxReader.SheetsType AndAlso
               typeName <> XlsxReader.NamesType AndAlso typeName <> XlsxReader.OtherType Then Return
            _origRows = res.Rows.Select(Function(r) New DiffRow With {.Kind = r.Kind, .OldNo = r.OldNo, .NewNo = r.NewNo, .OldText = r.OldText, .NewText = r.NewText, .OldSegs = r.OldSegs, .NewSegs = r.NewSegs}).ToList()
            DiffEngine.Retext(res, AddressOf Loc.TData)
        End Sub

        ' Mục dữ liệu (ô, định dạng, đối tượng, giao diện, nội dung Word), không phải code: không cần ô chọn ngôn ngữ tô màu
        Private Shared Function IsDataType(typeName As String) As Boolean
            Return IsPreviewType(typeName) OrElse typeName = XlsxReader.OtherType OrElse typeName = DwgCompare.TypeName
        End Function

        Private Shared Function IsPreviewType(typeName As String) As Boolean
            Return typeName = XlsxReader.CellsType OrElse typeName = XlsxReader.FormatType OrElse typeName = XlsxReader.ObjectsType OrElse typeName = XlsxReader.SheetsType OrElse typeName = XlsxReader.NamesType OrElse typeName = FileEntry.LayoutTypeName OrElse IsDocPreviewItem(typeName)
        End Function

        ''' <summary>Nhóm nội dung Word có Preview riêng (DocPreviewForm): Nội dung chính (Loại Văn bản, dạng đoạn và bảng) và Bình luận (Loại Ghi chú, dạng thẻ).</summary>
        Private Shared Function IsDocPreviewItem(typeName As String) As Boolean
            Return typeName = DocxReader.TextType OrElse typeName = DocxReader.NoteType OrElse typeName = DocxReader.AuxType OrElse typeName = DocxReader.FormatType OrElse typeName = DocxReader.ObjectType
        End Function

        ''' <summary>Mở cửa sổ Preview cho dòng khác biệt được bấm chuột phải (chỉ các dòng của sheet Excel và giao diện .frx).</summary>
        Private Sub ShowPreview(rowIndex As Integer)
            If _list.Count = 0 OrElse rowIndex < 0 OrElse rowIndex >= _view.Rows.Count Then Return
            Dim en As FileEntry = Current
            ' Bản vẽ: mở Preview có hình ở đúng chỗ khác được bấm (mỗi hàng khác ứng với một chỗ khác, theo thứ tự)
            If _twoFile AndAlso _pair(en.Name).Drawing IsNot Nothing Then
                Dim diffIndex As Integer = _view.Rows.Take(rowIndex).Count(Function(r) r.Kind <> RowKind.Same)
                Dim dw As New DwgPreviewForm(_pair(en.Name), _filePath, _fileB, diffIndex)
                Present(dw)
                Return
            End If
            ' Preview đếm theo khối khác biệt, giống số 1 / N ở thanh điều hướng của Compare
            Dim blocks As New List(Of List(Of DiffRow))()
            Dim start As Integer = -1
            For Each h As DiffHunk In _view.Hunks
                If rowIndex >= h.First AndAlso rowIndex <= h.Last Then start = blocks.Count
                blocks.Add(If(_origRows IsNot Nothing AndAlso _origRows.Count = _view.Rows.Count, _origRows, _view.Rows).Skip(h.First).Take(h.Last - h.First + 1).ToList())
            Next
            If start < 0 Then Return
            Dim nameA As String = IO.Path.GetFileName(_filePath)
            Dim nameB As String = If(_twoFile, IO.Path.GetFileName(_fileB), en.Name)
            If IsDocPreviewItem(en.TypeName) Then
                Dim dp As New DocPreviewForm(en.Name, _lastOld, _lastNew, rowIndex, nameA, nameB, en.TypeName = DocxReader.NoteType, en.TypeName = DocxReader.FormatType, en.TypeName = DocxReader.ObjectType,
                                      If(_pair.ContainsKey(en.Name), _pair(en.Name).DisplayA, Nothing), If(_pair.ContainsKey(en.Name), _pair(en.Name).DisplayB, Nothing))
                Present(dp)
                Return
            End If
            ' Định dạng: lấy giá trị ô của cùng sheet (mục Giá trị) để vẽ chữ thật trong ô
            Dim valA As String = Nothing
            Dim valB As String = Nothing
            If _twoFile AndAlso en.TypeName = XlsxReader.FormatType AndAlso en.Name.EndsWith(" · Định dạng", StringComparison.Ordinal) Then
                Dim vn As String = en.Name.Substring(0, en.Name.Length - " · Định dạng".Length) & " · Giá trị"
                Dim vi As CompareItem = Nothing
                If _pair.TryGetValue(vn, vi) Then
                    valA = vi.TextA
                    valB = vi.TextB
                End If
            End If
            ' Đối tượng: lấy mục Định dạng cùng sheet để biết độ rộng cột / chiều cao hàng thật; màu theme lấy từ chính file
            Dim fmtA As String = Nothing
            Dim fmtB As String = Nothing
            Dim themeA As String() = Nothing
            Dim themeB As String() = Nothing
            If _twoFile AndAlso (en.TypeName = XlsxReader.ObjectsType OrElse en.TypeName = XlsxReader.FormatType OrElse en.TypeName = XlsxReader.CellsType) Then
                If en.TypeName = XlsxReader.CellsType AndAlso en.Name.EndsWith(" · Giá trị", StringComparison.Ordinal) Then
                    Dim fn2 As String = en.Name.Substring(0, en.Name.Length - " · Giá trị".Length) & " · Định dạng"
                    Dim fi2 As CompareItem = Nothing
                    If _pair.TryGetValue(fn2, fi2) Then
                        fmtA = fi2.TextA
                        fmtB = fi2.TextB
                    End If
                End If
                If en.TypeName = XlsxReader.ObjectsType AndAlso en.Name.EndsWith(" · Đối tượng", StringComparison.Ordinal) Then
                    Dim fn As String = en.Name.Substring(0, en.Name.Length - " · Đối tượng".Length) & " · Định dạng"
                    Dim fi As CompareItem = Nothing
                    If _pair.TryGetValue(fn, fi) Then
                        fmtA = fi.TextA
                        fmtB = fi.TextB
                    End If
                End If
                themeA = PvColors.ReadTheme(_filePath)
                themeB = PvColors.ReadTheme(_fileB)
            End If
            ' Ô / Định dạng: lấy mục Đối tượng cùng sheet để áp định dạng có điều kiện lên giá trị
            Dim objA As String = Nothing
            Dim objB As String = Nothing
            If _twoFile AndAlso (en.TypeName = XlsxReader.CellsType OrElse en.TypeName = XlsxReader.FormatType) Then
                Dim sfx As String = If(en.TypeName = XlsxReader.CellsType, " · Giá trị", " · Định dạng")
                If en.Name.EndsWith(sfx, StringComparison.Ordinal) Then
                    Dim on1 As String = en.Name.Substring(0, en.Name.Length - sfx.Length) & " · Đối tượng"
                    Dim oi As CompareItem = Nothing
                    If _pair.TryGetValue(on1, oi) Then
                        objA = oi.TextA
                        objB = oi.TextB
                    End If
                End If
            End If
            ' Ô / Định dạng: vùng in của sheet lấy từ mục Tên vùng (_xlnm.Print_Area)
            Dim printA As String = Nothing
            Dim printB As String = Nothing
            If _twoFile AndAlso (en.TypeName = XlsxReader.CellsType OrElse en.TypeName = XlsxReader.FormatType) AndAlso en.Name.StartsWith("[Sheet] ", StringComparison.Ordinal) Then
                Dim sep As Integer = en.Name.LastIndexOf(" · ", StringComparison.Ordinal)
                Dim ni As CompareItem = Nothing
                If sep > 8 AndAlso _pair.TryGetValue(XlsxReader.NamesName, ni) Then
                    Dim sheetName As String = en.Name.Substring(8, sep - 8)
                    printA = PrintAreaOf(ni.TextA, sheetName)
                    printB = PrintAreaOf(ni.TextB, sheetName)
                End If
            End If
            Dim pv As New PreviewForm(en.TypeName, en.Name, _lastOld, _lastNew, blocks, start, nameA, nameB, valA, valB, fmtA, fmtB, themeA, themeB, objA, objB, printA, printB)
            Present(pv)
        End Sub
        ' Mở thẳng Preview (không hiện cửa sổ Compare): giữ form Preview lại cho nơi gọi tự hiện
        Private _direct As Boolean
        Private _directForm As Form

        Private Sub Present(preview As Form)
            If _direct Then _directForm = preview Else preview.Show(Me)
        End Sub

        ''' <summary>Dựng Preview của mục đang chọn ở chỗ khác đầu tiên mà không hiện cửa sổ Compare.
        ''' Nothing nếu mục không có Preview. Chỉ dùng cho so sánh hai file.</summary>
        Friend Function BuildDirectPreview() As Form
            If Not _twoFile OrElse _list.Count = 0 Then Return Nothing
            _direct = True
            ShowCurrentPair()
            If _view.PreviewEnabled AndAlso _view.HunkCount > 0 Then ShowPreview(_view.Hunks(0).First)
            _direct = False
            Return _directForm
        End Function

        ''' <summary>Tham chiếu vùng in của một sheet trong văn bản mục Tên vùng ("_xlnm.Print_Area (Sheet: X) = ...").</summary>
        Private Shared Function PrintAreaOf(text As String, sheetName As String) As String
            If String.IsNullOrEmpty(text) Then Return Nothing
            For Each ln As String In text.Replace(vbCr, "").Split(ControlChars.Lf)
                Dim m As System.Text.RegularExpressions.Match = System.Text.RegularExpressions.Regex.Match(ln, "^_xlnm\.Print_Area \(Sheet: (.*?)\) = (.*?)( · .*)?$")
                If m.Success AndAlso String.Equals(m.Groups(1).Value, sheetName, StringComparison.OrdinalIgnoreCase) Then Return m.Groups(2).Value
            Next
            Return Nothing
        End Function

        ''' <summary>
        ''' Dòng dính tên Module/Sub của khung code: bật theo ngôn ngữ đang chọn (DiffView chỉ dựng khi là VBA), không theo đuôi file.
        ''' .bas / .frm / .cls có nhãn Module / UserForm / Class; file khác (ví dụ .txt) dùng tên file bỏ đuôi, không nhãn. Mục dữ liệu (Sheet, ô, định dạng...) luôn tắt.
        ''' </summary>
        Private Sub ApplyScopeOwner(fileName As String, typeName As String, Optional fileNameB As String = "")
            If IsDataType(typeName) Then
                _view.SetScopeOwner("", "")
                Return
            End If
            ' So hai file text khác tên: CompareService đặt tên mục là "tênA ⇄ tênB", tách ra để mỗi khung dùng đúng tên file của mình
            Dim sep As Integer = If(fileName, "").IndexOf(" ⇄ ", StringComparison.Ordinal)
            If sep > 0 AndAlso fileNameB.Length = 0 Then
                fileNameB = fileName.Substring(sep + 3)
                fileName = fileName.Substring(0, sep)
            End If
            Dim kindA As String = ""
            Dim nameA As String = SplitScopeName(fileName, kindA)
            Dim nameB As String = ""
            If fileNameB.Length > 0 Then
                Dim kindB As String = ""
                nameB = SplitScopeName(fileNameB, kindB)
                If kindB <> kindA Then kindA = ""
            End If
            _view.SetScopeOwner(nameA, kindA, nameB)
        End Sub

        ''' <summary>Tên bỏ đuôi và nhãn loại theo đuôi (.bas Module, .frm UserForm, .cls Class). Không dùng System.IO.Path vì tên mục có thể chứa ký tự không hợp lệ cho đường dẫn.</summary>
        Private Shared Function SplitScopeName(fileName As String, ByRef kind As String) As String
            Dim nm As String = If(fileName, "")
            Dim dot As Integer = nm.LastIndexOf("."c)
            kind = ""
            If dot > 0 Then
                Select Case nm.Substring(dot).ToLowerInvariant()
                    Case ".bas" : kind = "Module"
                    Case ".frm" : kind = "UserForm"
                    Case ".cls" : kind = "Class"
                End Select
                nm = nm.Substring(0, dot)
            End If
            Return nm
        End Function
        Private Function EffectiveLang(fileName As String) As CodeLang
            Return If(_langPick.HasValue, _langPick.Value, CodeLexer.LangOf(fileName))
        End Function

        Private Shared Function LangName(l As CodeLang) As String
            Select Case l
                Case CodeLang.None : Return Loc.T("Văn bản thường")
                Case CodeLang.Vba : Return "VBA"
                Case CodeLang.Sql : Return "SQL"
                Case CodeLang.Python : Return "Python"
                Case CodeLang.JavaScript : Return "JavaScript"
                Case CodeLang.Css : Return "CSS"
                Case CodeLang.Html : Return "HTML"
                Case CodeLang.Xml : Return "XML"
                Case CodeLang.Json : Return "JSON"
                Case CodeLang.Yaml : Return "YAML"
                Case CodeLang.Ini : Return "INI"
                Case CodeLang.Bat : Return "Batch"
                Case CodeLang.PowerShell : Return "PowerShell"
                Case CodeLang.Lisp : Return "AutoLISP"
                Case CodeLang.Dcl : Return "DCL"
                Case CodeLang.Markdown : Return "Markdown"
            End Select
            Return l.ToString()
        End Function

        ''' <summary>Nhãn ô ngôn ngữ: "Tự động: X" khi theo đuôi file, hoặc tên ngôn ngữ đã chọn.</summary>
        Private Sub UpdateLangLabel(fileName As String)
            _dropLang.Text = If(_langPick.HasValue, "{ } " & LangName(_langPick.Value), "{ } " & Loc.T("Tự động") & ": " & LangName(CodeLexer.LangOf(fileName)))
        End Sub

        Private Sub ChooseLanguage()
            If _busy OrElse _list.Count = 0 Then Return
            Dim menu As New ContextMenuStrip() With {.Font = New Font(Loc.FontName, 9.75F)}
            Palette.SkinMenu(menu)
            Dim auto As New ToolStripMenuItem(Loc.T("Tự động (theo đuôi file)")) With {.Checked = Not _langPick.HasValue}
            AddHandler auto.Click, Sub() ApplyLanguage(Nothing)
            menu.Items.Add(auto)
            For Each l As CodeLang In New CodeLang() {CodeLang.Vba, CodeLang.Sql, CodeLang.Python, CodeLang.JavaScript, CodeLang.Css, CodeLang.Html, CodeLang.Xml,
                                                      CodeLang.Json, CodeLang.Yaml, CodeLang.Ini, CodeLang.Bat, CodeLang.PowerShell, CodeLang.Lisp, CodeLang.Dcl, CodeLang.Markdown}
                Dim pick As CodeLang = l
                Dim it As New ToolStripMenuItem(LangName(pick)) With {.Checked = (_langPick.HasValue AndAlso _langPick.Value = pick)}
                AddHandler it.Click, Sub() ApplyLanguage(pick)
                menu.Items.Add(it)
            Next
            Dim plain As New ToolStripMenuItem(Loc.T("Văn bản thường (không tô màu)")) With {.Checked = (_langPick.HasValue AndAlso _langPick.Value = CodeLang.None)}
            AddHandler plain.Click, Sub() ApplyLanguage(CodeLang.None)
            menu.Items.Add(plain)
            menu.Show(_dropLang, New Point(0, _dropLang.Height))
        End Sub

        Private Sub ApplyLanguage(lang As CodeLang?)
            _langPick = lang
            Dim en As FileEntry = Current
            ApplyScopeOwner(en.Name, en.TypeName)
            _view.SetLanguage(EffectiveLang(en.Name))
            UpdateLangLabel(en.Name)
        End Sub
        ''' <summary>Xuất file đang xem thành báo cáo HTML (theo các ô Bỏ qua đang chọn).</summary>
        Private Sub ExportReport()
            If _busy OrElse _list.Count = 0 Then Return
            Dim en As FileEntry = Current
            Dim opt As DiffOptions = IgnoreOptions()
            Dim res As DiffResult = DwgCompare.ResultOf(If(_twoFile, _pair(en.Name), Nothing), _lastOld, _lastNew, opt)
            LocalizeData(res, en.TypeName)
            Dim rf As New ReportFile With {
                .Name = en.Name, .TypeName = en.TypeName, .Result = res, .Language = _langPick,
                .LinesA = res.Rows.Where(Function(r) r.OldNo > 0).Count(), .LinesB = res.Rows.Where(Function(r) r.NewNo > 0).Count()
            }
            Dim info As New ReportInfo With {.IgnoreNote = ReportBuilder.DescribeIgnore(opt)}
            If _twoFile Then
                Dim st As CmpStatus = _pair(en.Name).Status
                rf.StatusNote = If(st = CmpStatus.OnlyA, "Chỉ có ở A", If(st = CmpStatus.OnlyB, "Chỉ có ở B", ""))
                rf.Note = _pair(en.Name).Note
                info.NameA = IO.Path.GetFileName(_filePath)
                info.DirA = IO.Path.GetDirectoryName(_filePath)
                info.TimeA = WrittenAt(_filePath)
                info.NameB = IO.Path.GetFileName(_fileB)
                info.DirB = IO.Path.GetDirectoryName(_fileB)
                info.TimeB = WrittenAt(_fileB)
            Else
                Dim newPath As String = IO.Path.Combine(_codeDir, en.Name)
                info.CaptionA = "Cũ · code trong file VBA"
                info.NameA = IO.Path.GetFileName(_filePath)
                info.DirA = IO.Path.GetDirectoryName(_filePath)
                info.TimeA = WrittenAt(_filePath)
                info.CaptionB = "Mới · file trong thư mục code"
                info.NameB = en.Name
                info.DirB = _codeDir
                info.TimeB = WrittenAt(newPath)
                If Not File.Exists(newPath) Then rf.StatusNote = "Không có file"
            End If
            Dim html As String = ReportBuilder.Build(info, New List(Of ReportFile) From {rf})
            Try
                Dim saved As String = ReportSaver.Save(Me, IO.Path.GetFileNameWithoutExtension(en.Name), html)
                If saved IsNot Nothing Then SetMessage("Đã xuất báo cáo: " & saved)
            Catch ex As Exception
                AppData.Log(ex.ToString())
                SetMessage("Xuất báo cáo thất bại", True)
                MessageDialog.Show(Me, "Không lưu được báo cáo:" & vbCrLf & ex.Message, "Xuất báo cáo", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End Try
        End Sub

        Private Sub OpenNewFile()
            If _list.Count = 0 Then Return
            Dim path As String = IO.Path.Combine(_codeDir, Current.Name)
            If Not File.Exists(path) Then
                SetMessage("File không có trong thư mục code", True)
                Return
            End If
            Try
                Process.Start(New ProcessStartInfo(path) With {.UseShellExecute = True})
            Catch ex As Exception
                AppData.Log("Compare: could not open " & path & ": " & ex.Message)
                SetMessage("Không mở được file, máy chưa có ứng dụng mặc định cho loại này", True)
            End Try
        End Sub

        Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
            Select Case keyData
                Case Keys.Escape
                    ' Thanh Find đang mở thì Esc chỉ đóng thanh Find, Esc lần hai mới đóng cửa sổ
                    If _findBar IsNot Nothing AndAlso _findBar.Visible Then
                        CloseFind()
                    ElseIf Not _busy Then
                        Close()
                    End If
                    Return True
                Case Keys.Control Or Keys.F
                    ShowFind()
                    Return True
                Case Keys.F5
                    If Not _busy AndAlso _btnRefresh.Visible AndAlso _btnRefresh.Enabled Then LoadLive(False)
                    Return True
                Case Keys.F3
                    If Not _busy Then _view.GoNext()
                    Return True
                Case Keys.Shift Or Keys.F3
                    If Not _busy Then _view.GoPrev()
                    Return True
            End Select
            Return MyBase.ProcessCmdKey(msg, keyData)
        End Function

#End Region

    End Class

End Namespace
