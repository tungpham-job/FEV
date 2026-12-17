Imports System.Drawing
Imports System.Text.RegularExpressions
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>
    ''' Cửa sổ Preview điểm khác biệt (chuột phải trên dòng khác biệt của cửa sổ Compare). Dựng từ chính văn bản so sánh đã đọc, không mở Excel và không đọc lại file.
    ''' Ô trong sheet: vẽ lưới quanh ô khác. Giao diện UserForm (.frx): vẽ khung form Cũ | Mới hoặc chồng lớp, bấm control chọn dòng bảng và ngược lại.
    ''' Định dạng, Đối tượng và các loại khác: bảng thuộc tính khác nhau của dòng đang xem (chưa vẽ).
    ''' </summary>
    Public Class PreviewForm
        Inherits PreviewShell

        Private Const Blue As String = "#1B6FD1"
        Private Const Red As String = "#D03030"
        Private Const Grn As String = "#1B9A55"

        Private ReadOnly _typeName As String
        Private ReadOnly _entryName As String
        Private ReadOnly _textA As String
        Private ReadOnly _textB As String
        Private ReadOnly _rows As List(Of List(Of DiffRow))
        Private _index As Integer
        Private ReadOnly _linesA As String()
        Private ReadOnly _linesB As String()

        Private _kind As Integer ' 1 ô, 2 giao diện, 0 các loại khác
        Private _cellsA As Dictionary(Of Long, PvCell)
        Private _cellsB As Dictionary(Of Long, PvCell)
        Private _ctlsA As List(Of PvCtl)
        Private _ctlsB As List(Of PvCtl)
        Private _formA As SizeF
        Private _formB As SizeF
        Private _fmtA As PvSheetFmt
        Private _fmtB As PvSheetFmt
        Private _shapesA As List(Of PvShape)
        Private _shapesB As List(Of PvShape)
        Private _geomA As PvGeom = PvGeom.Approx
        Private _geomB As PvGeom = PvGeom.Approx
        Private _valA As Dictionary(Of Long, PvCell)
        Private _valB As Dictionary(Of Long, PvCell)
        Private _chkAddr As CheckBox
        Private _condA As PvCond
        Private _condB As PvCond
        Private _chkProt As CheckBox
        Private _chkInvalid As CheckBox
        Private _chkCf As CheckBox
        Private _chkNotes As CheckBox
        Private _chkView As CheckBox
        Private _exA As PvExtras
        Private _exB As PvExtras
        Private _cellFmt As Boolean ' Ô: vẽ bằng lưới định dạng (có mục Định dạng cùng sheet)
        Private _fgA As PvFmtGrid
        Private _fgB As PvFmtGrid
        Private _fxA As Label
        Private _fxB As Label
        Private _scA As PvShapeCanvas
        Private _scB As PvShapeCanvas
        Private _cvA As PvCardView
        Private _cvB As PvCardView

        Private _gridA As PvCellGrid
        Private _gridB As PvCellGrid
        Private _canvA As PvFormCanvas
        Private _canvB As PvFormCanvas
        Private _boxA As TextBox
        Private _boxB As TextBox
        Private _capA As Label
        Private _capB As Label
        Private _list As ListView
        Private _blocks As ListView
        ' Thanh lọc phía trên bảng thuộc tính (v1.55.0): giữ toàn bộ dòng và trạng thái từng dòng, bảng chỉ hiện các dòng qua bộ lọc
        Private _bar As PvFilterBar
        Private ReadOnly _allRows As New List(Of ListViewItem)()
        Private ReadOnly _allStates As New List(Of Integer)()
        Private ReadOnly _rowState As New Dictionary(Of ListViewItem, Integer)()
        Private _listEmpty As Label
        ' Khung bọc zoom của khung A / B (lưới ô, khung UserForm, khung hình); hộp văn bản (_boxA/_boxB) tự đổi cỡ chữ
        Private _zhA As PvZoomHost
        Private _zhB As PvZoomHost
        Private _chkHide As CheckBox
        Private _chkFormula As CheckBox
        Private _viewMode As PvViewMode
        Private _canMerge As Boolean
        Private _canDim As Boolean
        Private _note As PvNoteBox
        Private _bottom As Panel
        Private _loading As Boolean

        Public Sub New(typeName As String, entryName As String, textA As String, textB As String,
                       diffBlocks As List(Of List(Of DiffRow)), startIndex As Integer, nameA As String, nameB As String,
                       Optional valuesA As String = Nothing, Optional valuesB As String = Nothing,
                       Optional fmtTextA As String = Nothing, Optional fmtTextB As String = Nothing,
                       Optional themeA As String() = Nothing, Optional themeB As String() = Nothing,
                       Optional objTextA As String = Nothing, Optional objTextB As String = Nothing,
                       Optional printA As String = Nothing, Optional printB As String = Nothing)
            _typeName = typeName
            _entryName = entryName
            _textA = If(textA, "")
            _textB = If(textB, "")
            _rows = diffBlocks
            _index = Math.Max(0, Math.Min(startIndex, diffBlocks.Count - 1))
            _linesA = SplitLines(_textA)
            _linesB = SplitLines(_textB)

            Text = "Preview · " & entryName

            If typeName = XlsxReader.CellsType Then
                _kind = 1
                _cellsA = ParseCells(_linesA)
                _cellsB = ParseCells(_linesB)
                If fmtTextA IsNot Nothing OrElse fmtTextB IsNot Nothing Then
                    _cellFmt = True
                    _fmtA = PvSheetFmt.Parse(SplitLines(If(fmtTextA, "")), themeA)
                    _fmtB = PvSheetFmt.Parse(SplitLines(If(fmtTextB, "")), themeB)
                End If
            ElseIf typeName = XlsxReader.FormatType Then
                _kind = 3
                _fmtA = PvSheetFmt.Parse(_linesA, themeA)
                _fmtB = PvSheetFmt.Parse(_linesB, themeB)
                ' Giá trị ô của cùng sheet (mục Giá trị) để lưới Định dạng hiện chữ thật thay cho địa chỉ ô
                If valuesA IsNot Nothing OrElse valuesB IsNot Nothing Then
                    _valA = ParseCells(SplitLines(If(valuesA, "")))
                    _valB = ParseCells(SplitLines(If(valuesB, "")))
                End If
            ElseIf typeName = XlsxReader.ObjectsType Then
                _kind = 4
                ' độ rộng cột / chiều cao hàng thật lấy từ mục Định dạng của cùng sheet (nếu có)
                If fmtTextA IsNot Nothing OrElse fmtTextB IsNot Nothing Then
                    _geomA = New PvGeom(PvSheetFmt.Parse(SplitLines(If(fmtTextA, "")), themeA))
                    _geomB = New PvGeom(PvSheetFmt.Parse(SplitLines(If(fmtTextB, "")), themeB))
                End If
                Dim oldTheme As String() = PvColors.CurrentTheme
                Try
                    PvColors.CurrentTheme = themeA
                    _shapesA = ParseShapes(_linesA, _geomA)
                    PvColors.CurrentTheme = themeB
                    _shapesB = ParseShapes(_linesB, _geomB)
                Finally
                    PvColors.CurrentTheme = oldTheme
                End Try
            ElseIf typeName = XlsxReader.SheetsType OrElse typeName = XlsxReader.NamesType Then
                _kind = 5
            ElseIf typeName = FileEntry.LayoutTypeName Then
                _kind = 2
                _ctlsA = ParseCtls(_linesA, _formA)
                _ctlsB = ParseCtls(_linesB, _formB)
            End If

            If _fmtA IsNot Nothing AndAlso _fmtB IsNot Nothing Then
                _fmtA.SetPrint(printA)
                _fmtB.SetPrint(printB)
            End If
            If _kind = 1 OrElse _kind = 3 Then
                _condA = PvCond.Parse(SplitLines(If(objTextA, "")))
                _condB = PvCond.Parse(SplitLines(If(objTextB, "")))
                _exA = PvExtras.Parse(SplitLines(If(objTextA, "")))
                _exB = PvExtras.Parse(SplitLines(If(objTextB, "")))
                Dim sm As Match = Regex.Match(entryName, "^\[Sheet\] (.*) · ")
                If sm.Success Then
                    _exA.SheetName = sm.Groups(1).Value
                    _exB.SheetName = sm.Groups(1).Value
                End If
            End If
            BuildUi(nameA, nameB)
            Loc.Apply(Me)
            Palette.Skin(Me)
            ShowCurrent()
        End Sub

#Region "Đọc văn bản"

        Private Shared Function SplitLines(t As String) As String()
            Return t.Replace(vbCr, "").Split(New Char() {ControlChars.Lf})
        End Function

        Private Shared ReadOnly CellRx As New Regex("^([A-Z]{1,3})(\d+) = (.*)$", RegexOptions.Compiled)

        Private Shared Function ColNum(s As String) As Integer
            Dim n As Integer = 0
            For Each ch As Char In s
                n = n * 26 + (Asc(ch) - 64)
            Next
            Return n
        End Function

        Private Shared Function ColName(n As Integer) As String
            Dim s As String = ""
            While n > 0
                Dim m As Integer = (n - 1) Mod 26
                s = Chr(65 + m) & s
                n = (n - 1) \ 26
            End While
            Return s
        End Function

        Private Shared Function CellKey(col As Integer, row As Integer) As Long
            Return CLng(row) * 100000L + col
        End Function

        Private Shared Function TryCell(line As String, ByRef col As Integer, ByRef row As Integer, ByRef info As PvCell) As Boolean
            Dim m As Match = CellRx.Match(If(line, ""))
            If Not m.Success Then Return False
            col = ColNum(m.Groups(1).Value)
            row = CInt(m.Groups(2).Value)
            Dim rest As String = m.Groups(3).Value
            Dim formula As String = ""
            Dim idx As Integer = rest.LastIndexOf("   [", StringComparison.Ordinal)
            If idx >= 0 AndAlso rest.EndsWith("]", StringComparison.Ordinal) Then
                formula = rest.Substring(idx + 4, rest.Length - idx - 5)
                rest = rest.Substring(0, idx)
            End If
            info = New PvCell With {.Value = rest, .Formula = formula}
            Return True
        End Function

        Private Shared Function ParseCells(lines As String()) As Dictionary(Of Long, PvCell)
            Dim d As New Dictionary(Of Long, PvCell)
            For Each ln As String In lines
                Dim c, r As Integer
                Dim info As PvCell = Nothing
                If TryCell(ln, c, r, info) Then d(CellKey(c, r)) = info
            Next
            Return d
        End Function

        Private Shared Function ParseShapes(lines As String(), geom As PvGeom) As List(Of PvShape)
            Dim res As New List(Of PvShape)
            For Each ln As String In lines
                Dim sh As PvShape = Nothing
                If PvShape.TryParse(ln, sh, geom) Then res.Add(sh)
            Next
            Return res
        End Function

        Private Shared ReadOnly HeadRx As New Regex("^\[([^\]]+)\] (.+)$", RegexOptions.Compiled)
        Private Shared ReadOnly PropRx As New Regex("^\s+(\S.*?) = (.*)$", RegexOptions.Compiled)

        Private Shared Function ParseCtls(lines As String(), ByRef form As SizeF) As List(Of PvCtl)
            Dim res As New List(Of PvCtl)
            Dim cur As PvCtl = Nothing
            For i As Integer = 0 To lines.Length - 1
                Dim ln As String = lines(i)
                Dim hm As Match = HeadRx.Match(ln)
                If hm.Success AndAlso Not ln.StartsWith(" ", StringComparison.Ordinal) Then
                    cur = New PvCtl With {.Kind = hm.Groups(1).Value, .Path = hm.Groups(2).Value, .Line = i + 1}
                    res.Add(cur)
                ElseIf cur IsNot Nothing Then
                    Dim pm As Match = PropRx.Match(ln)
                    If pm.Success Then
                        cur.Props(pm.Groups(1).Value) = pm.Groups(2).Value
                        cur.Order.Add(pm.Groups(1).Value)
                    End If
                End If
            Next
            form = New SizeF(0, 0)
            For Each c As PvCtl In res
                Dim parts As String() = c.Path.Split(New String() {" > "}, StringSplitOptions.None)
                c.Name = parts(parts.Length - 1)
                c.Depth = parts.Length - 1
                If c.Kind = "Form" Then
                    form = New SizeF(NumOf(c, "InsideWidth"), NumOf(c, "InsideHeight"))
                End If
            Next
            ' Tọa độ tuyệt đối: cộng Left/Top của các control cha (Frame, MultiPage...), chưa kiểm chứng với mọi loại control cha
            Dim byPath As New Dictionary(Of String, PvCtl)(StringComparer.Ordinal)
            For Each c As PvCtl In res
                byPath(c.Path) = c
            Next
            For Each c As PvCtl In res
                If c.Kind = "Form" OrElse Not c.Props.ContainsKey("Left") Then Continue For
                Dim x As Single = NumOf(c, "Left")
                Dim y As Single = NumOf(c, "Top")
                Dim p As String = c.Path
                Do
                    Dim cut As Integer = p.LastIndexOf(" > ", StringComparison.Ordinal)
                    If cut < 0 Then Exit Do
                    p = p.Substring(0, cut)
                    Dim parent As PvCtl = Nothing
                    If byPath.TryGetValue(p, parent) AndAlso parent.Kind <> "Form" AndAlso parent.Props.ContainsKey("Left") Then
                        x += NumOf(parent, "Left")
                        y += NumOf(parent, "Top")
                    End If
                Loop
                c.Rect = New RectangleF(x, y, NumOf(c, "Width"), NumOf(c, "Height"))
                c.HasRect = True
            Next
            If form.Width <= 0 Then
                Dim mx As Single = 0
                Dim my As Single = 0
                For Each c As PvCtl In res
                    If c.HasRect Then
                        mx = Math.Max(mx, c.Rect.Right)
                        my = Math.Max(my, c.Rect.Bottom)
                    End If
                Next
                form = New SizeF(mx + 12, my + 12)
            End If
            Return ByZOrder(res)
        End Function

        ''' <summary>Sắp control theo thứ tự xếp lớp (dòng ZOrder của control cha: sau ra trước), để control thêm sau vẽ đè lên control cũ; không có dòng ZOrder thì giữ nguyên.</summary>
        Private Shared Function ByZOrder(src As List(Of PvCtl)) As List(Of PvCtl)
            Dim z As New Dictionary(Of String, List(Of String))(StringComparer.Ordinal)
            For Each c As PvCtl In src
                Dim v As String = Nothing
                If c.Props.TryGetValue("ZOrder", v) Then z(c.Path) = v.Split(New String() {", "}, StringSplitOptions.None).ToList()
            Next
            If z.Count = 0 Then Return src
            For Each c As PvCtl In src
                If c.Props.Remove("ZOrder") Then c.Order.Remove("ZOrder")
            Next
            Dim kids As New Dictionary(Of String, List(Of PvCtl))(StringComparer.Ordinal)
            Dim roots As New List(Of PvCtl)
            For Each c As PvCtl In src
                Dim cut As Integer = c.Path.LastIndexOf(" > ", StringComparison.Ordinal)
                If cut < 0 Then
                    roots.Add(c)
                Else
                    Dim pp As String = c.Path.Substring(0, cut)
                    If Not kids.ContainsKey(pp) Then kids(pp) = New List(Of PvCtl)
                    kids(pp).Add(c)
                End If
            Next
            Dim res As New List(Of PvCtl)
            Dim seen As New HashSet(Of PvCtl)
            Dim walk As Action(Of PvCtl) = Nothing
            walk = Sub(c As PvCtl)
                       res.Add(c)
                       seen.Add(c)
                       Dim ks As List(Of PvCtl) = Nothing
                       If Not kids.TryGetValue(c.Path, ks) Then Return
                       Dim order As List(Of String) = Nothing
                       If z.TryGetValue(c.Path, order) Then
                           ks = ks.Select(Function(k, i) New With {.K = k, .I = i, .R = If(order.IndexOf(k.Name) >= 0, order.IndexOf(k.Name), Integer.MaxValue)}).OrderBy(Function(a) a.R).ThenBy(Function(a) a.I).Select(Function(a) a.K).ToList()
                       End If
                       For Each k As PvCtl In ks
                           walk(k)
                       Next
                   End Sub
            For Each r As PvCtl In roots
                walk(r)
            Next
            For Each c As PvCtl In src
                If Not seen.Contains(c) Then res.Add(c)
            Next
            Return res
        End Function

        Private Shared Function NumOf(c As PvCtl, key As String) As Single
            Dim s As String = Nothing
            Dim v As Double
            If c.Props.TryGetValue(key, s) AndAlso Double.TryParse(s, Globalization.NumberStyles.Float, Globalization.CultureInfo.InvariantCulture, v) Then Return CSng(v)
            Return 0
        End Function

        Private Shared Function Unquote(s As String) As String
            If s IsNot Nothing AndAlso s.Length >= 2 AndAlso s.StartsWith("""", StringComparison.Ordinal) AndAlso s.EndsWith("""", StringComparison.Ordinal) Then Return s.Substring(1, s.Length - 2)
            Return If(s, "")
        End Function

#End Region

#Region "Dựng giao diện"

        Private Shared Function NewLabel(text As String, color As Color, Optional bold As Boolean = False) As Label
            Return New Label() With {.Text = text, .ForeColor = color, .AutoSize = True, .BackColor = Color.Transparent,
                                     .Font = New Font(Loc.FontName, 9.75F, If(bold, FontStyle.Bold, FontStyle.Regular))}
        End Function

        Private Sub BuildUi(nameA As String, nameB As String)
            ' Hàng đầu (khung chung PreviewShell): tiêu đề và tùy chọn
            Dim top As Panel = TopBar
            Dim opt As New FlowLayoutPanel() With {.Dock = DockStyle.Right, .AutoSize = True, .FlowDirection = FlowDirection.LeftToRight, .WrapContents = False, .BackColor = Color.Transparent}
            If _kind = 1 Then
                _chkFormula = New CheckBox() With {.Text = Loc.T("Hiện công thức"), .AutoSize = True, .BackColor = Color.Transparent, .Margin = New Padding(0, 6, 0, 0)}
                AddHandler _chkFormula.CheckedChanged, Sub() ShowCurrent()
                opt.Controls.Add(_chkFormula)
            ElseIf _kind = 3 AndAlso _valA IsNot Nothing Then
                _chkAddr = New CheckBox() With {.Text = Loc.T("Hiện địa chỉ ô"), .AutoSize = True, .BackColor = Color.Transparent, .Margin = New Padding(0, 6, 0, 0)}
                AddHandler _chkAddr.CheckedChanged, Sub() ShowCurrent()
                opt.Controls.Add(_chkAddr)
            End If
            ' Ô chọn kiểu xem dùng chung (v1.57.0) thay ô "Chồng lớp": A | B, Hợp nhất (UserForm: chồng lớp; ô Excel: một lưới, "cũ → mới"), Chỉ khác biệt (làm mờ phần giống)
            _canMerge = (_kind = 1 AndAlso Not _cellFmt) OrElse _kind = 2 OrElse _kind = 3 OrElse _kind = 4 OrElse _kind = 5
            _canDim = (_kind = 1 AndAlso Not _cellFmt) OrElse _kind = 2 OrElse _kind = 3 OrElse _kind = 5
            _viewMode = New PvViewMode()
            _viewMode.SetModeEnabled(PvViewMode.ModeMerged, _canMerge, If(_canMerge, "", Loc.T("Nhóm này chưa có kiểu Hợp nhất")))
            _viewMode.SetModeEnabled(PvViewMode.ModeDiffOnly, _canDim, If(_canDim, "", Loc.T("Nhóm này chưa có kiểu Chỉ khác biệt")))
            AddHandler _viewMode.Changed, Sub() ApplyOverlayMode()
            opt.Controls.Add(_viewMode)
            If ((_kind = 1 AndAlso _cellFmt) OrElse (_kind = 3 AndAlso _valA IsNot Nothing)) AndAlso _fmtA IsNot Nothing AndAlso _fmtB IsNot Nothing AndAlso (_fmtA.SheetProtected OrElse _fmtB.SheetProtected) Then
                _chkProt = New CheckBox() With {.Text = Loc.T("Hiện bảo vệ ô"), .AutoSize = True, .BackColor = Color.Transparent, .Margin = New Padding(12, 6, 0, 0)}
                AddHandler _chkProt.CheckedChanged, Sub() ShowCurrent()
                opt.Controls.Add(_chkProt)
            End If
            If ((_kind = 1 AndAlso _cellFmt) OrElse (_kind = 3 AndAlso _valA IsNot Nothing)) AndAlso _exA IsNot Nothing AndAlso _exB IsNot Nothing AndAlso (_exA.HasDv OrElse _exB.HasDv) Then
                _chkInvalid = New CheckBox() With {.Text = Loc.T("Khoanh dữ liệu sai"), .AutoSize = True, .BackColor = Color.Transparent, .Margin = New Padding(12, 6, 0, 0)}
                AddHandler _chkInvalid.CheckedChanged, Sub() ShowCurrent()
                opt.Controls.Add(_chkInvalid)
            End If
            If ((_kind = 1 AndAlso _cellFmt) OrElse (_kind = 3 AndAlso _valA IsNot Nothing)) AndAlso _condA IsNot Nothing AndAlso _condB IsNot Nothing AndAlso (_condA.HasRules OrElse _condB.HasRules) Then
                _chkCf = New CheckBox() With {.Text = Loc.T("Hiện True/False của quy tắc"), .AutoSize = True, .BackColor = Color.Transparent, .Margin = New Padding(12, 6, 0, 0)}
                AddHandler _chkCf.CheckedChanged, Sub() ShowCurrent()
                opt.Controls.Add(_chkCf)
            End If
            If ((_kind = 1 AndAlso _cellFmt) OrElse (_kind = 3 AndAlso _valA IsNot Nothing)) AndAlso _exA IsNot Nothing AndAlso _exB IsNot Nothing AndAlso (_exA.Notes.Count > 0 OrElse _exB.Notes.Count > 0) Then
                _chkNotes = New CheckBox() With {.Text = Loc.T("Hiện tất cả ghi chú"), .AutoSize = True, .BackColor = Color.Transparent, .Margin = New Padding(12, 6, 0, 0)}
                AddHandler _chkNotes.CheckedChanged, Sub() ShowCurrent()
                opt.Controls.Add(_chkNotes)
            End If
            If ((_kind = 1 AndAlso _cellFmt) OrElse _kind = 3) AndAlso _fmtA IsNot Nothing AndAlso _fmtB IsNot Nothing AndAlso (_fmtA.HasView() OrElse _fmtB.HasView()) Then
                _chkView = New CheckBox() With {.Text = Loc.T("Hiện in ấn và khung nhìn"), .AutoSize = True, .BackColor = Color.Transparent, .Margin = New Padding(12, 6, 0, 0)}
                AddHandler _chkView.CheckedChanged, Sub() ShowCurrent()
                opt.Controls.Add(_chkView)
            End If
            ' Thanh tab sheet liệt kê cả sheet không đổi: cho ẩn bớt, giống "Ẩn phần giống nhau" của Preview Word
            If _kind = 5 AndAlso _typeName = XlsxReader.SheetsType Then
                _chkHide = New CheckBox() With {.Text = Loc.T("Ẩn phần giống nhau"), .AutoSize = True, .BackColor = Color.Transparent, .Margin = New Padding(12, 6, 0, 0)}
                AddHandler _chkHide.CheckedChanged, Sub() ShowCurrent()
                opt.Controls.Add(_chkHide)
            End If
            top.Controls.Add(opt)

            ' Hàng cuối: ghi chú và nút
            Dim bottom As New Panel() With {.Dock = DockStyle.Bottom, .Height = 44, .BackColor = Color.Transparent}
            BtnClose.Location = New Point(bottom.Width - BtnClose.Width, 6) : BtnClose.Anchor = AnchorStyles.Top Or AnchorStyles.Right
            BtnNext.Location = New Point(BtnClose.Left - BtnNext.Width - 8, 6) : BtnNext.Anchor = AnchorStyles.Top Or AnchorStyles.Right
            BtnPrev.Location = New Point(BtnNext.Left - BtnPrev.Width - 8, 6) : BtnPrev.Anchor = AnchorStyles.Top Or AnchorStyles.Right
            _bottom = bottom
            _note = New PvNoteBox()
            _note.Location = New Point(0, 6)
            AddHandler _note.TextChanged, Sub() AdjustNote()
            bottom.Controls.AddRange(New Control() {_note, BtnPrev, BtnNext, BtnClose})

            ' Bảng thuộc tính khác nhau
            _list = New ListView() With {
                .Dock = DockStyle.Bottom, .Height = 210, .View = View.Details, .FullRowSelect = True, .HideSelection = False, .MultiSelect = False,
                .GridLines = True, .BorderStyle = BorderStyle.FixedSingle, .BackColor = Palette.Surface, .ForeColor = Palette.Ink,
                .Font = New Font(Loc.FontName, 9.75F)
            }
            Palette.SkinNative(_list)
            PvListCopy.Attach(_list)

            ' Hai khung Cũ | Mới
            Dim panes As New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 1, .BackColor = Color.Transparent, .Padding = New Padding(0, 0, 0, 10)}
            panes.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
            panes.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
            panes.Controls.Add(BuildPane(True, nameA), 0, 0)
            panes.Controls.Add(BuildPane(False, nameB), 1, 0)

            ' Danh sách khối khác biệt bên trái (giống "Phần có khác biệt" của Preview Word): bấm một khối để xem
            _blocks = New ListView() With {
                .Dock = DockStyle.Fill, .View = View.Details, .FullRowSelect = True, .HideSelection = False, .MultiSelect = False,
                .BorderStyle = BorderStyle.FixedSingle, .BackColor = Palette.Surface, .ForeColor = Palette.Ink,
                .Font = New Font(Loc.FontName, 9.75F), .HeaderStyle = ColumnHeaderStyle.Nonclickable
            }
            _blocks.Columns.Add(Loc.T("Khối"), 54)
            _blocks.Columns.Add(Loc.T("Vị trí"), 130)
            Palette.SkinNative(_blocks)
            PvListCopy.Attach(_blocks)
            For bi As Integer = 0 To _rows.Count - 1
                Dim li As New ListViewItem((bi + 1).ToString()) With {.Tag = bi}
                li.SubItems.Add(BlockLabel(_rows(bi)))
                _blocks.Items.Add(li)
            Next
            AddHandler _blocks.SelectedIndexChanged, Sub()
                                                         If _loading OrElse _blocks.SelectedItems.Count = 0 Then Return
                                                         Dim bi2 As Integer = CInt(_blocks.SelectedItems(0).Tag)
                                                         If bi2 <> _index Then
                                                             _index = bi2
                                                             ShowCurrent()
                                                         End If
                                                     End Sub
            AddHandler _blocks.Resize, Sub() If _blocks.Columns.Count = 2 Then _blocks.Columns(1).Width = Math.Max(60, _blocks.ClientSize.Width - 54 - 4)

            _bar = New PvFilterBar()
            AddHandler _bar.Changed, Sub() ApplyListFilter()
            _listEmpty = New Label() With {.AutoSize = False, .TextAlign = ContentAlignment.MiddleCenter, .ForeColor = Palette.Muted, .BackColor = Palette.Surface,
                                           .Text = Loc.T("Không có dòng nào khớp bộ lọc"), .Visible = False}
            _list.Controls.Add(_listEmpty)
            AddHandler _list.Resize, Sub() _listEmpty.SetBounds(2, 30, Math.Max(20, _list.ClientSize.Width - 4), 24)

            Controls.Add(panes)
            ' Khung bọc chừa 10 px dưới đáy (bằng Padding dưới của khung Cũ | Mới) để cạnh dưới danh sách Khối ngang cạnh dưới khung A (v1.57.4)
            Dim blocksHost As New Panel() With {.Dock = DockStyle.Left, .Width = 200, .BackColor = Color.Transparent, .Padding = New Padding(0, 0, 0, 10)}
            blocksHost.Controls.Add(_blocks)
            Controls.Add(blocksHost)
            Controls.Add(_bar)
            Controls.Add(_list)
            Controls.Add(bottom)
            Controls.Add(top)
            panes.BringToFront()
            AddHandler _list.SelectedIndexChanged, Sub() OnListSelected()
            If _kind = 2 Then
                AddHandler _canvA.SelectionChanged, Sub(s, e) OnCanvasSelected(_canvA.SelectedPath)
                AddHandler _canvB.SelectionChanged, Sub(s, e) OnCanvasSelected(_canvB.SelectedPath)
            End If
        End Sub

        Private Function BuildPane(isOld As Boolean, fileName As String) As Control
            Dim p As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Palette.Surface, .Padding = New Padding(8), .Margin = New Padding(If(isOld, 0, 6), 0, If(isOld, 6, 0), 0)}
            Dim cap As Label = NewLabel(If(isOld, Loc.T("A · Cũ"), Loc.T("B · Mới")) & " — " & fileName, Palette.Muted)
            cap.Font = New Font(Loc.FontName, 9.0F)
            cap.Dock = DockStyle.Top
            cap.AutoSize = False
            cap.Height = 22
            If isOld Then _capA = cap Else _capB = cap
            Dim body As Control
            Dim extra As Control = Nothing
            Select Case _kind
                Case 1
                    If _cellFmt Then
                        Dim fg1 As New PvFmtGrid() With {.Dock = DockStyle.Fill, .IsOld = isOld, .ValueMode = True}
                        If isOld Then _fgA = fg1 Else _fgB = fg1
                        Dim host1 As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Color.Transparent}
                        Dim fx As New Label() With {.Dock = DockStyle.Top, .Height = 24, .AutoSize = False, .TextAlign = ContentAlignment.MiddleLeft, .BackColor = Palette.Bg, .ForeColor = Palette.Ink, .Padding = New Padding(6, 0, 0, 0)}
                        If isOld Then _fxA = fx Else _fxB = fx
                        host1.Controls.Add(Hosted(fg1, isOld))
                        host1.Controls.Add(fx)
                        body = host1
                    Else
                        Dim g As New PvCellGrid() With {.Dock = DockStyle.Fill, .IsOld = isOld}
                        If isOld Then _gridA = g Else _gridB = g
                        AddHandler g.FoldOpened, Sub(isRow As Boolean, first As Integer, last As Integer)
                                                     _gridA.Expand(isRow, first, last)
                                                     _gridB.Expand(isRow, first, last)
                                                 End Sub
                        body = Hosted(g, isOld)
                    End If
                Case 3
                    Dim fg As New PvFmtGrid() With {.Dock = DockStyle.Fill, .IsOld = isOld}
                    If isOld Then _fgA = fg Else _fgB = fg
                    body = Hosted(fg, isOld)
                Case 4
                    Dim sc As New PvShapeCanvas() With {.Dock = DockStyle.Fill, .IsOld = isOld}
                    If isOld Then _scA = sc Else _scB = sc
                    body = Hosted(sc, isOld)
                    Dim cv4 As New PvCardView() With {.Dock = DockStyle.Fill, .IsOld = isOld, .Visible = False}
                    If isOld Then _cvA = cv4 Else _cvB = cv4
                    extra = cv4
                Case 5
                    Dim cv As New PvCardView() With {.Dock = DockStyle.Fill, .IsOld = isOld}
                    If isOld Then _cvA = cv Else _cvB = cv
                    body = cv
                Case 2
                    Dim c As New PvFormCanvas() With {.Dock = DockStyle.Fill, .IsOld = isOld}
                    If isOld Then _canvA = c Else _canvB = c
                    body = Hosted(c, isOld)
                Case Else
                    Dim t As New TextBox() With {.Dock = DockStyle.Fill, .Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical,
                                                 .BorderStyle = BorderStyle.None, .BackColor = Palette.Surface, .ForeColor = Palette.Ink,
                                                 .Font = New Font(AppSettings.Current.FontName, CSng(AppSettings.Current.FontSize))}
                    If isOld Then _boxA = t Else _boxB = t
                    body = t
            End Select
            p.Controls.Add(body)
            If extra IsNot Nothing Then p.Controls.Add(extra)
            p.Controls.Add(cap)
            cap.SendToBack()
            body.BringToFront()
            If extra IsNot Nothing Then extra.BringToFront()
            Return p
        End Function

        ' ---------- Zoom bằng Ctrl + lăn chuột (v1.55.0) ----------
        Private Function Hosted(view As Control, isOld As Boolean) As Control
            Dim zh As New PvZoomHost(view)
            If isOld Then _zhA = zh Else _zhB = zh
            AddHandler zh.Scrolled, Sub() If isOld Then _zhB?.ScrollTo(_zhA.Offset) Else _zhA?.ScrollTo(_zhB.Offset)
            Return zh
        End Function

        ''' <summary>Panel của khung A hoặc B (cha trực tiếp của hàng tiêu đề và nội dung), kể cả khi nội dung nằm trong khung bọc zoom.</summary>
        Private Shared Function PaneOf(c As Control) As Control
            Dim p As Control = c.Parent
            While p IsNot Nothing AndAlso Not TypeOf p.Parent Is TableLayoutPanel
                p = p.Parent
            End While
            Return p
        End Function

        Protected Overrides Function ZoomTargets() As IEnumerable(Of Control)
            Dim l As New List(Of Control)
            For Each c As Control In New Control() {_zhA, _zhB, _boxA, _boxB, _cvA, _cvB}
                If c IsNot Nothing Then l.Add(c)
            Next
            Return l
        End Function

        Protected Overrides Sub ApplyZoom(z As Single)
            For Each zh As PvZoomHost In {_zhA, _zhB}
                If zh Is Nothing Then Continue For
                Dim v As Control = zh.Child
                If TypeOf v Is PvFormCanvas Then
                    DirectCast(v, PvFormCanvas).UserZoom = z
                ElseIf TypeOf v Is PvFmtGrid Then
                    DirectCast(v, PvFmtGrid).UserZoom = z
                ElseIf TypeOf v Is PvShapeCanvas Then
                    DirectCast(v, PvShapeCanvas).UserZoom = z
                ElseIf TypeOf v Is PvCellGrid Then
                    DirectCast(v, PvCellGrid).UserZoom = z
                End If
                zh.Zoom = z
            Next
            For Each cv As PvCardView In New PvCardView() {_cvA, _cvB}
                If cv IsNot Nothing Then cv.UserZoom = z
            Next
            For Each tb As TextBox In {_boxA, _boxB}
                If tb Is Nothing Then Continue For
                Dim old As Font = tb.Font
                tb.Font = New Font(AppSettings.Current.FontName, CSng(AppSettings.Current.FontSize) * z)
                old.Dispose()
            Next
        End Sub

        Protected Overrides Function OnTargetWheel(target As Control, delta As Integer, horizontal As Boolean) As Boolean
            Dim zh As PvZoomHost = TryCast(target, PvZoomHost)
            If zh Is Nothing Then Return False
            Return zh.WheelScroll(delta, horizontal)
        End Function
        Private Function IsMerged() As Boolean
            Return _viewMode IsNot Nothing AndAlso _viewMode.SelectedIndex = PvViewMode.ModeMerged AndAlso _viewMode.IsModeEnabled(PvViewMode.ModeMerged)
        End Function

        Private Function IsDimOnly() As Boolean
            Return _viewMode IsNot Nothing AndAlso _viewMode.SelectedIndex = PvViewMode.ModeDiffOnly AndAlso _viewMode.IsModeEnabled(PvViewMode.ModeDiffOnly)
        End Function

        Private Sub ApplyOverlayMode()
            If _viewMode Is Nothing Then Return
            Dim ov As Boolean = IsMerged()
            Dim dm As Boolean = IsDimOnly()
            If _kind = 1 AndAlso Not _cellFmt Then
                _gridA.Merged = ov : _gridA.DimSame = dm : _gridB.DimSame = dm
                PaneOf(_gridB).Visible = Not ov
                Dim tb1 As TableLayoutPanel = TryCast(PaneOf(_gridA).Parent, TableLayoutPanel)
                If tb1 IsNot Nothing Then tb1.SetColumnSpan(PaneOf(_gridA), If(ov, 2, 1))
                If Not _loading Then ShowCurrent()
                Return
            End If
            If _kind = 3 Then
                ' Định dạng (v1.58.0): Hợp nhất = một lưới vẽ theo bên Mới, ô khác bên Cũ có khung xanh; Chỉ khác biệt = làm mờ ô giống
                _fgA.Merged = ov : _fgA.DimSame = dm : _fgB.DimSame = dm
                PaneOf(_fgB).Visible = Not ov
                Dim tb3 As TableLayoutPanel = TryCast(PaneOf(_fgA).Parent, TableLayoutPanel)
                If tb3 IsNot Nothing Then tb3.SetColumnSpan(PaneOf(_fgA), If(ov, 2, 1))
                If Not _loading Then ShowCurrent()
                Return
            End If
            If _kind = 5 Then
                ' Tên vùng, danh sách sheet (v1.58.0): Hợp nhất = một thẻ gộp, Chỉ khác biệt = ẩn mục giống
                PaneOf(_cvB).Visible = Not ov
                Dim tb5 As TableLayoutPanel = TryCast(PaneOf(_cvA).Parent, TableLayoutPanel)
                If tb5 IsNot Nothing Then tb5.SetColumnSpan(PaneOf(_cvA), If(ov, 2, 1))
                If Not _loading Then ShowCurrent()
                Return
            End If
            If _kind <> 2 AndAlso _kind <> 4 Then Return
            If _kind = 4 Then
                PaneOf(_scB).Visible = Not ov
                Dim tb4 As TableLayoutPanel = TryCast(PaneOf(_scA).Parent, TableLayoutPanel)
                If tb4 IsNot Nothing Then tb4.SetColumnSpan(PaneOf(_scA), If(ov, 2, 1))
                If Not _loading Then ShowCurrent()
                Return
            End If
            _canvA.Overlay = ov
            _canvA.DimSame = dm : _canvB.DimSame = dm
            _canvB.Invalidate()
            PaneOf(_canvB).Visible = Not ov
            Dim tbl As TableLayoutPanel = TryCast(PaneOf(_canvA).Parent, TableLayoutPanel)
            If tbl IsNot Nothing Then
                tbl.SetColumnSpan(PaneOf(_canvA), If(ov, 2, 1))
            End If
            _capA.Text = If(ov, Loc.T("Chồng lớp: Cũ nét đỏ đứt, Mới nét xanh liền"), Loc.T("A · Cũ") & " — " & Fmt(_formA))
            _canvA.Invalidate()
        End Sub

#End Region

#Region "Hiển thị"

        Protected Overrides Sub MoveBlock(delta As Integer)
            Dim n As Integer = _index + delta
            If n < 0 OrElse n >= _rows.Count Then Return
            _index = n
            ShowCurrent()
        End Sub

        Private Function CurRow() As DiffRow
            Return _rows(_index)(0)
        End Function

        ''' <summary>Các dòng của khối khác biệt đang xem (giống một khối ở Compare); tối đa 60 dòng đầu được vẽ.</summary>
        Private Function CurRows() As List(Of DiffRow)
            Dim all As List(Of DiffRow) = _rows(_index)
            Return If(all.Count > 60, all.Take(60).ToList(), all)
        End Function

        ' Nhãn ngắn của một khối: địa chỉ ô (Ô trong sheet), đường dẫn control (Giao diện) hoặc phần đầu dòng; khối nhiều dòng ghi thêm (+n)
        Private Function BlockLabel(rows As List(Of DiffRow)) As String
            Dim r As DiffRow = rows(0)
            Dim txt As String = If(r.NewNo > 0, r.NewText, r.OldText)
            Dim lab As String = ""
            Dim c, rw As Integer
            Dim info As PvCell = Nothing
            If _kind = 1 AndAlso TryCell(If(txt, ""), c, rw, info) Then
                lab = ColName(c) & rw
            ElseIf _kind = 2 Then
                lab = PathOfRow(r)
            End If
            If lab.Length = 0 Then
                txt = If(txt, "").Trim()
                Dim ix As Integer = txt.IndexOf(" : ", StringComparison.Ordinal)
                If ix < 0 Then ix = txt.IndexOf(" · ", StringComparison.Ordinal)
                lab = Loc.TData(If(ix > 0, txt.Substring(0, ix), txt))
                If lab.Length > 30 Then lab = lab.Substring(0, 30) & "…"
            End If
            Return lab & If(rows.Count > 1, " (+" & (rows.Count - 1) & ")", "")
        End Function

        Private Sub ShowCurrent()
            If _rows.Count = 0 Then Return
            _loading = True
            Try
                TitleLabel.Text = Loc.T("Khối") & " " & (_index + 1) & " / " & _rows.Count & If(_rows(_index).Count > 1, " · " & _rows(_index).Count & " " & Loc.T("dòng"), "") & " · " & Loc.T(_entryName)
                SetNav(_index, _rows.Count)
                If _blocks IsNot Nothing AndAlso _index < _blocks.Items.Count Then
                    _blocks.Items(_index).Selected = True
                    _blocks.Items(_index).EnsureVisible()
                End If
                Select Case _kind
                    Case 1 : ShowCells()
                    Case 2 : ShowLayout()
                    Case 3 : ShowFormat()
                    Case 4 : ShowShapes()
                    Case 5 : ShowCards()
                    Case Else : ShowPieces()
                End Select
                CaptureRows()
            Finally
                _loading = False
            End Try
        End Sub

        ' ---------- Thanh lọc bảng thuộc tính ----------
        ' Trạng thái từng dòng: Ô lấy từ cột Loại, Giao diện lấy từ AddRow, Danh sách sheet suy ra từ "(không có)"; các loại khác không có (chỉ ô tìm)
        Private Function RowStateOf(it As ListViewItem) As Integer
            Select Case _kind
                Case 1
                    Dim t As String = it.SubItems(it.SubItems.Count - 1).Text
                    Return If(t = Loc.T("Thêm"), 2, If(t = Loc.T("Xóa"), 3, 1))
                Case 2
                    Dim st As Integer = 0
                    _rowState.TryGetValue(it, st)
                    Return st
                Case 5
                    If _typeName <> XlsxReader.SheetsType OrElse it.SubItems.Count < 3 Then Return 0
                    Dim none As String = Loc.T("(không có)")
                    Return If(it.SubItems(1).Text = none, 2, If(it.SubItems(2).Text = none, 3, 1))
            End Select
            Return 0
        End Function

        Private Sub CaptureRows()
            _allRows.Clear()
            _allStates.Clear()
            Dim c1 As Integer = 0, c2 As Integer = 0, c3 As Integer = 0
            For Each it As ListViewItem In _list.Items
                Dim st As Integer = RowStateOf(it)
                _allRows.Add(it)
                _allStates.Add(st)
                If st = 1 Then c1 += 1 Else If st = 2 Then c2 += 1 Else If st = 3 Then c3 += 1
            Next
            _rowState.Clear()
            _bar.ChipsVisible = (_kind = 1 OrElse _kind = 2 OrElse (_kind = 5 AndAlso _typeName = XlsxReader.SheetsType))
            _bar.SetCounts(_allRows.Count, c1, c2, c3)
            ApplyListFilter()
        End Sub

        Private Sub ApplyListFilter()
            Dim selTag As Object = If(_list.SelectedItems.Count > 0, _list.SelectedItems(0).Tag, Nothing)
            Dim wasLoading As Boolean = _loading
            _loading = True
            Dim shown As Integer = 0
            _list.BeginUpdate()
            Try
                _list.Items.Clear()
                For i As Integer = 0 To _allRows.Count - 1
                    Dim it As ListViewItem = _allRows(i)
                    Dim texts(it.SubItems.Count - 1) As String
                    For k As Integer = 0 To texts.Length - 1
                        texts(k) = it.SubItems(k).Text
                    Next
                    If _bar.Accepts(_allStates(i), texts) Then
                        _list.Items.Add(it)
                        shown += 1
                    End If
                Next
                If selTag IsNot Nothing Then
                    For Each it As ListViewItem In _list.Items
                        If it.Tag IsNot Nothing AndAlso it.Tag.Equals(selTag) Then
                            it.Selected = True
                            Exit For
                        End If
                    Next
                End If
            Finally
                _list.EndUpdate()
                _loading = wasLoading
            End Try
            _bar.SetShown(shown, _allRows.Count)
            _listEmpty.Visible = shown = 0 AndAlso _allRows.Count > 0
            _listEmpty.SetBounds(2, 30, Math.Max(20, _list.ClientSize.Width - 4), 24)
            _listEmpty.BringToFront()
        End Sub

        Private Shared Sub SetCols(lv As ListView, ParamArray cols As String())
            lv.Columns.Clear()
            For Each c As String In cols
                lv.Columns.Add(Loc.T(c), 150)
            Next
        End Sub

        Private Shared Sub FitCols(lv As ListView, ParamArray weights As Integer())
            Dim w As Integer = Math.Max(200, lv.ClientSize.Width - 4)
            Dim sum As Integer = 0
            For Each x As Integer In weights
                sum += x
            Next
            For i As Integer = 0 To Math.Min(weights.Length, lv.Columns.Count) - 1
                lv.Columns(i).Width = w * weights(i) \ sum
            Next
        End Sub

        ' ---------- Ô trong sheet ----------
        Private Sub ShowCells()
            Dim r As DiffRow = CurRow()
            Dim c, rw As Integer
            Dim info As PvCell = Nothing
            If Not (TryCell(If(r.OldText, ""), c, rw, info) OrElse TryCell(If(r.NewText, ""), c, rw, info)) Then
                c = 1 : rw = 1
            End If
            Dim c0 As Integer = Math.Max(1, c - 2)
            Dim r0 As Integer = Math.Max(1, rw - 3)
            If _cellFmt Then
                For Each fg As PvFmtGrid In {_fgA, _fgB}
                    fg.Own = If(fg.IsOld, _fmtA, _fmtB)
                    fg.Other = If(fg.IsOld, _fmtB, _fmtA)
                    fg.C0 = c0 : fg.R0 = r0 : fg.Cols = 5 : fg.Rows = 9
                    fg.Values = If(fg.IsOld, _cellsA, _cellsB)
                    fg.OtherValues = If(fg.IsOld, _cellsB, _cellsA)
                    fg.ShowFormula = _chkFormula.Checked
                    fg.Cond = If(fg.IsOld, _condA, _condB)
                    fg.ShowProtect = _chkProt IsNot Nothing AndAlso _chkProt.Checked
                    fg.Extras = If(fg.IsOld, _exA, _exB)
                    fg.ShowInvalid = _chkInvalid IsNot Nothing AndAlso _chkInvalid.Checked
                    fg.ShowCf = _chkCf IsNot Nothing AndAlso _chkCf.Checked
                    fg.ShowAllNotes = _chkNotes IsNot Nothing AndAlso _chkNotes.Checked
                    fg.ShowView = _chkView IsNot Nothing AndAlso _chkView.Checked
                    fg.FocusC1 = c : fg.FocusR1 = rw : fg.FocusC2 = c : fg.FocusR2 = rw
                    fg.Invalidate()
                Next
                For Each pr As KeyValuePair(Of Label, Dictionary(Of Long, PvCell)) In {New KeyValuePair(Of Label, Dictionary(Of Long, PvCell))(_fxA, _cellsA), New KeyValuePair(Of Label, Dictionary(Of Long, PvCell))(_fxB, _cellsB)}
                    Dim fcv As PvCell = Nothing
                    pr.Value.TryGetValue(CLng(rw) * 100000L + c, fcv)
                    pr.Key.Text = "fx  " & If(fcv Is Nothing, "", If(fcv.Formula.Length > 0, fcv.Formula, fcv.Value))
                Next
            End If
            Dim keys As New SortedSet(Of Long)
            For Each br As DiffRow In CurRows()
                Dim bc, brw As Integer
                Dim bi As PvCell = Nothing
                If br.OldNo > 0 AndAlso TryCell(If(br.OldText, ""), bc, brw, bi) Then keys.Add(CellKey(bc, brw))
                If br.NewNo > 0 AndAlso TryCell(If(br.NewText, ""), bc, brw, bi) Then keys.Add(CellKey(bc, brw))
            Next
            Dim foldOn As Boolean = IsDimOnly() AndAlso Not _cellFmt
            For Each g As PvCellGrid In If(_cellFmt, New PvCellGrid() {}, New PvCellGrid() {_gridA, _gridB})
                g.ResetExpand()
                g.Fold = foldOn : g.Changed = keys : g.Ctx = Math.Max(1, Math.Min(5, AppSettings.Current.ContextLines))
                g.C0 = c0 : g.R0 = r0 : g.Cols = 5 : g.Rows = 9
                g.FocusCol = c : g.FocusRow = rw
                g.Own = If(g.IsOld, _cellsA, _cellsB)
                g.Other = If(g.IsOld, _cellsB, _cellsA)
                g.ShowFormula = _chkFormula.Checked
                g.Invalidate()
            Next
            _capA.Text = If(IsMerged() AndAlso Not _cellFmt, Loc.T("Hợp nhất") & " — " & ColName(c) & rw & " (" & Loc.T("Cũ") & " → " & Loc.T("Mới") & ")", Loc.T("A · Cũ") & " — " & ColName(c) & rw)
            _capB.Text = Loc.T("B · Mới") & " — " & ColName(c) & rw

            SetCols(_list, "Ô", "Cũ", "Mới", "Loại")
            _list.Items.Clear()
            For Each k As Long In keys
                Dim kc As Integer = CInt(k Mod 100000L)
                Dim kr As Integer = CInt(k \ 100000L)
                Dim a As PvCell = Nothing
                Dim b As PvCell = Nothing
                _cellsA.TryGetValue(k, a)
                _cellsB.TryGetValue(k, b)
                If a IsNot Nothing AndAlso b IsNot Nothing AndAlso a.Value = b.Value AndAlso a.Formula = b.Formula Then Continue For
                Dim kind As String = If(a Is Nothing, "Thêm", If(b Is Nothing, "Xóa", "Sửa"))
                _list.Items.Add(New ListViewItem(New String() {ColName(kc) & kr, CellText(a), CellText(b), Loc.T(kind)}))
            Next
            FitCols(_list, 1, 4, 4, 1)
            _note.Text = Loc.T("Giá trị tính sẵn lưu trong file; Preview không tính lại công thức") & If(foldOn, vbLf & Loc.T("Chỉ khác biệt: hàng và cột giống nhau được gập lại, bấm thanh gạch chéo để mở"), "") & If(_cellFmt, vbLf & Loc.T("{b1}Ô sửa  {b2}Ô thêm  {b3}Ô xóa  {or}Viền cam: ô đang xem"), "") & NoteExtra()
        End Sub

        Private Const BottomBaseH As Integer = 44

        ' Ghi chú dài hơn 2 dòng thì nâng chiều cao khung dưới và cả cửa sổ lên đúng phần thiếu
        Private Sub AdjustNote()
            If _note Is Nothing OrElse _bottom Is Nothing OrElse BtnPrev Is Nothing Then Return
            Dim w As Integer = ClientSize.Width - Padding.Horizontal - (BtnClose.Width + BtnNext.Width + BtnPrev.Width + 36)
            Dim need As Integer = _note.NeededHeight(w)
            _note.SetBounds(0, 6, Math.Max(60, w), need)
            Dim want As Integer = Math.Max(BottomBaseH, need + 14)
            Dim delta As Integer = want - _bottom.Height
            If delta = 0 Then Return
            _bottom.Height = want
            If WindowState <> FormWindowState.Normal OrElse SizeRemembered OrElse (Visible AndAlso AppSettings.Current.PreviewBounds.Length > 0) Then Return
            Dim wa As Rectangle = If(IsHandleCreated AndAlso Visible, Screen.FromControl(Me).WorkingArea, Screen.PrimaryScreen.WorkingArea)
            Dim chrome As Integer = Height - ClientSize.Height
            Dim newClientH As Integer = ClientSize.Height + delta
            If delta > 0 Then newClientH = Math.Min(newClientH, wa.Height - chrome - 8)
            ClientSize = New Size(ClientSize.Width, Math.Max(MinimumSize.Height - chrome, newClientH))
            If IsHandleCreated AndAlso Visible AndAlso Bottom > wa.Bottom Then Top = Math.Max(wa.Top, wa.Bottom - Height)
        End Sub

        ''' <summary>Câu ghi chú thêm: định dạng có điều kiện đã áp / chú giải bảo vệ ô.</summary>
        Private Function NoteExtra() As String
            Dim s As String = ""
            If (_condA IsNot Nothing AndAlso _condA.HasRules) OrElse (_condB IsNot Nothing AndAlso _condB.HasRules) Then s &= vbLf & Loc.T("Định dạng có điều kiện tính trên giá trị đã lưu; chưa vẽ bộ biểu tượng")
            If _chkCf IsNot Nothing AndAlso _chkCf.Checked Then s &= vbLf & Loc.T("True/False: kết quả từng quy tắc tại ô đang xem, theo thứ tự ưu tiên; ? = chưa tính được")
            If _chkNotes IsNot Nothing AndAlso _chkNotes.Checked Then s &= vbLf & Loc.T("Ghi chú nền vàng, ghi chú chuỗi nền xanh nhạt (kèm trả lời »); cỡ hộp theo Anchor VML")
            If _chkProt IsNot Nothing AndAlso _chkProt.Checked Then s &= vbLf & Loc.T("Bảo vệ: {hat}sọc = khóa  {lv}chấm xanh lục = mở khóa  {dr}chấm đỏ = ẩn công thức")
            If _chkView IsNot Nothing AndAlso _chkView.Checked Then s &= vbLf & Loc.T("Khung nhìn: {bold}đường đậm = cố định  {dash}nét đứt = vùng in, ngắt trang  vùng mờ = ngoài vùng in")
            Return s
        End Function

        Private Shared Function CellText(c As PvCell) As String
            If c Is Nothing Then Return Loc.T("(trống)")
            Return c.Value & If(c.Formula.Length > 0, "   [" & c.Formula & "]", "")
        End Function

        ' ---------- Giao diện UserForm ----------
        Private Function PathOfRow(r As DiffRow) As String
            Dim lines As String() = If(r.NewNo > 0, _linesB, _linesA)
            Dim no As Integer = If(r.NewNo > 0, r.NewNo, r.OldNo)
            For i As Integer = Math.Min(no, lines.Length) - 1 To 0 Step -1
                Dim hm As Match = HeadRx.Match(lines(i))
                If hm.Success AndAlso Not lines(i).StartsWith(" ", StringComparison.Ordinal) Then Return hm.Groups(2).Value
            Next
            Return ""
        End Function

        Private Shared Function StateOf(path As String, own As List(Of PvCtl), other As List(Of PvCtl)) As Integer
            Dim a As PvCtl = own.FirstOrDefault(Function(x) x.Path = path)
            Dim b As PvCtl = other.FirstOrDefault(Function(x) x.Path = path)
            If a Is Nothing OrElse b Is Nothing Then Return 0
            Return If(a.SameAs(b), 0, 1)
        End Function

        Private Sub ShowLayout()
            ' Danh sách control cho từng bên: trạng thái so với bên kia
            Dim tips As Dictionary(Of String, Tuple(Of Integer, List(Of String))) = BuildTips()
            Dim sideA As Dictionary(Of String, List(Of String)) = BuildSideTips(True)
            Dim sideB As Dictionary(Of String, List(Of String)) = BuildSideTips(False)
            For Each pair In {Tuple.Create(_canvA, _ctlsA, _ctlsB, _formA), Tuple.Create(_canvB, _ctlsB, _ctlsA, _formB)}
                Dim cv As PvFormCanvas = pair.Item1
                Dim own As List(Of PvCtl) = pair.Item2
                Dim oth As List(Of PvCtl) = pair.Item3
                cv.FormSize = pair.Item4
                cv.FormBack = SystemColors.Control
                Dim fctl As PvCtl = own.FirstOrDefault(Function(x) x.Kind = "Form")
                If fctl IsNot Nothing Then cv.FormBack = PvDraw.VbColor(If(fctl.Props.ContainsKey("BackColor"), fctl.Props("BackColor"), ""), SystemColors.Control)
                cv.Items.Clear()
                For Each c As PvCtl In own
                    If c.Kind = "Form" OrElse Not c.HasRect Then Continue For
                    Dim o As PvCtl = oth.FirstOrDefault(Function(x) x.Path = c.Path)
                    Dim st As Integer = If(o Is Nothing, If(cv.IsOld, 3, 2), If(c.SameAs(o), 0, 1))
                    Dim lbl As String = If(c.Props.ContainsKey("Caption"), Unquote(c.Props("Caption")), c.Name)
                    Dim tp As Tuple(Of Integer, List(Of String)) = Nothing
                    tips.TryGetValue(c.Path, tp)
                    Dim sd As List(Of String) = Nothing
                    If cv.IsOld Then sideA.TryGetValue(c.Path, sd) Else sideB.TryGetValue(c.Path, sd)
                    cv.Items.Add(New PvItem With {.Path = c.Path, .Rect = c.Rect, .Label = lbl, .TypeName = c.Kind, .State = st, .Name = c.Name, .Props = c.Props,
                                                  .Tip = If(tp Is Nothing, Nothing, tp.Item2), .TipState = If(tp Is Nothing, 0, tp.Item1), .TipSide = sd})
                Next
                ' Control chỉ có ở bên kia: bên này chỉ báo "Đối tượng không tồn tại"
                cv.Missing = oth.Where(Function(x) x.Kind <> "Form" AndAlso x.HasRect AndAlso Not own.Any(Function(y) y.Path = x.Path)).Select(Function(x) New PvItem With {.Path = x.Path, .Rect = x.Rect, .Name = x.Name, .TypeName = x.Kind}).ToList()
                If cv.IsOld Then
                    cv.Peers = _ctlsB.Where(Function(x) x.Kind <> "Form" AndAlso x.HasRect).Select(Function(x) New PvItem With {.Path = x.Path, .Rect = x.Rect, .Label = x.Name, .Name = x.Name, .TypeName = x.Kind,
                        .Tip = If(tips.ContainsKey(x.Path), tips(x.Path).Item2, Nothing), .TipState = If(tips.ContainsKey(x.Path), tips(x.Path).Item1, 0)}).ToList()
                End If
            Next
            _canvA.PeerSize = _formB
            _capA.Text = Loc.T("A · Cũ") & " — " & Fmt(_formA)
            _capB.Text = Loc.T("B · Mới") & " — " & Fmt(_formB)

            SetCols(_list, "Control", "Loại", "Thuộc tính", "Cũ", "Mới")
            _list.Items.Clear()
            Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
            For Each c As PvCtl In _ctlsA.Concat(_ctlsB)
                If Not seen.Add(c.Path) Then Continue For
                Dim a As PvCtl = _ctlsA.FirstOrDefault(Function(x) x.Path = c.Path)
                Dim b As PvCtl = _ctlsB.FirstOrDefault(Function(x) x.Path = c.Path)
                If a Is Nothing Then
                    AddRow(c.Path, c.Kind, "(thêm)", "—", PosText(b), 2)
                    AddLooks(b, False)
                ElseIf b Is Nothing Then
                    AddRow(c.Path, c.Kind, "(xóa)", PosText(a), "—", 3)
                    AddLooks(a, True)
                ElseIf Not a.SameAs(b) Then
                    Dim names As New List(Of String)(a.Order)
                    For Each nm As String In b.Order
                        If Not names.Contains(nm) Then names.Add(nm)
                    Next
                    For Each nm As String In names
                        Dim va As String = Nothing
                        Dim vb As String = Nothing
                        a.Props.TryGetValue(nm, va)
                        b.Props.TryGetValue(nm, vb)
                        If va <> vb Then AddRow(c.Path, c.Kind, nm, If(va Is Nothing, "—", ColorText(nm, va)), If(vb Is Nothing, "—", ColorText(nm, vb)), 1)
                    Next
                End If
            Next
            FitCols(_list, 3, 2, 2, 4, 4)
            Dim sel As String = PathOfRow(CurRow())
            SelectPath(sel, True)
            _note.Text = Loc.T("Đơn vị điểm (pt) như trong VBE; control vẽ gần giống Windows") & vbLf & Loc.T("ListView, TreeView, ảnh chỉ là khung giữ chỗ; control ẩn vẽ nét chấm") & vbLf & Loc.T("{b2}Control thêm  {b3}Control xóa  {b1}Control sửa  {or}Khung cam: đang chọn (bấm control hoặc dòng bảng)")
            ApplyOverlayMode()
        End Sub

        Private Shared Function Fmt(s As SizeF) As String
            Return "(" & s.Width.ToString("0.##", Globalization.CultureInfo.InvariantCulture) & " × " & s.Height.ToString("0.##", Globalization.CultureInfo.InvariantCulture) & ")"
        End Function

        Private Shared Function PosText(c As PvCtl) As String
            If c Is Nothing Then Return "—"
            If Not c.HasRect Then Return Loc.T("(không có vị trí)")
            Dim f As Func(Of Single, String) = Function(v) v.ToString("0.##", Globalization.CultureInfo.InvariantCulture)
            Return "Left " & f(NumOf(c, "Left")) & ", Top " & f(NumOf(c, "Top")) & ", " & f(c.Rect.Width) & " × " & f(c.Rect.Height)
        End Function

        Private Shared ReadOnly LookNames As String() = {"Caption", "Text", "Value", "ForeColor", "BackColor", "BorderColor", "BackStyle", "Font.Name", "Font.Size", "Font.Bold", "Visible", "Enabled"}

        ''' <summary>Control thêm/xóa: các thuộc tính cho biết control trông thế nào (chữ, màu, font).</summary>
        Private Shared Function LooksOf(c As PvCtl) As List(Of KeyValuePair(Of String, String))
            Dim res As New List(Of KeyValuePair(Of String, String))
            For Each nm As String In LookNames
                Dim v As String = Nothing
                If Not c.Props.TryGetValue(nm, v) Then Continue For
                If (nm = "Text" OrElse nm = "Value") AndAlso (v = """""" OrElse v = "") Then Continue For
                res.Add(New KeyValuePair(Of String, String)(nm, ColorText(nm, v)))
            Next
            Return res
        End Function

        Private Sub AddLooks(c As PvCtl, isOld As Boolean)
            For Each kv In LooksOf(c)
                AddRow(c.Path, c.Kind, kv.Key, If(isOld, kv.Value, "—"), If(isOld, "—", kv.Value), If(isOld, 3, 2))
            Next
        End Sub

        ''' <summary>Chú thích nổi cho từng control khác nhau: sửa thì "Thuộc tính: Cũ → Mới", thêm/xóa thì vị trí và chữ/màu.</summary>
        Private Function BuildTips() As Dictionary(Of String, Tuple(Of Integer, List(Of String)))
            Dim res As New Dictionary(Of String, Tuple(Of Integer, List(Of String)))(StringComparer.Ordinal)
            Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
            For Each c As PvCtl In _ctlsA.Concat(_ctlsB)
                If c.Kind = "Form" OrElse Not seen.Add(c.Path) Then Continue For
                Dim a As PvCtl = _ctlsA.FirstOrDefault(Function(x) x.Path = c.Path)
                Dim b As PvCtl = _ctlsB.FirstOrDefault(Function(x) x.Path = c.Path)
                Dim ln As New List(Of String)
                Dim st As Integer
                If a Is Nothing OrElse b Is Nothing Then
                    Dim x As PvCtl = If(a, b)
                    st = If(a Is Nothing, 2, 3)
                    ln.Add(PosText(x))
                    For Each kv In LooksOf(x)
                        ln.Add(Loc.T(kv.Key) & ": " & kv.Value)
                    Next
                ElseIf Not a.SameAs(b) Then
                    st = 1
                    Dim names As New List(Of String)(a.Order)
                    For Each nm As String In b.Order
                        If Not names.Contains(nm) Then names.Add(nm)
                    Next
                    For Each nm As String In names
                        Dim va As String = Nothing
                        Dim vb As String = Nothing
                        a.Props.TryGetValue(nm, va)
                        b.Props.TryGetValue(nm, vb)
                        If va <> vb Then ln.Add(Loc.T(nm) & ": " & If(va Is Nothing, "—", ColorText(nm, va)) & "  →  " & If(vb Is Nothing, "—", ColorText(nm, vb)))
                    Next
                Else
                    Continue For
                End If
                If ln.Count > 9 Then
                    Dim more As Integer = ln.Count - 8
                    ln = ln.Take(8).ToList()
                    ln.Add("… +" & more)
                End If
                res(c.Path) = Tuple.Create(st, ln)
            Next
            Return res
        End Function

        ''' <summary>Control sửa: các thuộc tính khác nhau, mỗi dòng chỉ mang giá trị của chính một bên (isOld = bên Cũ).</summary>
        Private Function BuildSideTips(isOld As Boolean) As Dictionary(Of String, List(Of String))
            Dim res As New Dictionary(Of String, List(Of String))(StringComparer.Ordinal)
            For Each a As PvCtl In _ctlsA
                If a.Kind = "Form" Then Continue For
                Dim b As PvCtl = _ctlsB.FirstOrDefault(Function(x) x.Path = a.Path)
                If b Is Nothing OrElse a.SameAs(b) Then Continue For
                Dim names As New List(Of String)(a.Order)
                For Each nm As String In b.Order
                    If Not names.Contains(nm) Then names.Add(nm)
                Next
                Dim ln As New List(Of String)
                For Each nm As String In names
                    Dim va As String = Nothing
                    Dim vb As String = Nothing
                    a.Props.TryGetValue(nm, va)
                    b.Props.TryGetValue(nm, vb)
                    If va = vb Then Continue For
                    Dim v As String = If(isOld, va, vb)
                    ln.Add(Loc.T(nm) & ": " & If(v Is Nothing, "—", ColorText(nm, v)))
                Next
                If ln.Count > 9 Then
                    Dim more As Integer = ln.Count - 8
                    ln = ln.Take(8).ToList()
                    ln.Add("… +" & more)
                End If
                res(a.Path) = ln
            Next
            Return res
        End Function

        ''' <summary>Thuộc tính màu: giữ mã &amp;H...&amp; rồi thêm #RRGGBB và tên màu dễ đọc.</summary>
        Private Shared Function ColorText(nm As String, v As String) As String
            If nm Is Nothing OrElse v Is Nothing OrElse Not nm.EndsWith("Color", StringComparison.Ordinal) Then Return v
            Return v & ColorNote(v)
        End Function

        Private Shared Function ColorNote(v As String) As String
            If v Is Nothing OrElse Not v.StartsWith("&H", StringComparison.OrdinalIgnoreCase) Then Return ""
            Dim d As String = v.Trim("&"c).Substring(1)
            If d.Length >= 8 AndAlso d(0) = "8"c Then
                Dim sysName As String = PvDraw.SystemColorName(d.Substring(d.Length - 2))
                Return " (" & If(sysName.Length > 0, Loc.T(sysName) & " · ", "") & Loc.T("màu hệ thống") & ")"
            End If
            Dim c As Color = PvDraw.VbColor(v, Color.Empty)
            If c.IsEmpty Then Return ""
            Return " (#" & c.R.ToString("X2") & c.G.ToString("X2") & c.B.ToString("X2") & " · " & Loc.T(PvDraw.ColorName(c)) & ")"
        End Function
        Private Sub AddRow(path As String, kind As String, prop As String, a As String, b As String, Optional state As Integer = 0)
            Dim parts As String() = path.Split(New String() {" > "}, StringSplitOptions.None)
            Dim it As New ListViewItem(New String() {parts(parts.Length - 1), kind, Loc.T(prop), a, b}) With {.Tag = path}
            _rowState(it) = state
            If state > 0 Then
                Dim sc As Color = PvCellGrid.StateColor(state)
                Dim bg As Color = _list.BackColor
                it.UseItemStyleForSubItems = True
                it.BackColor = Color.FromArgb(CInt(CInt(bg.R) + (CInt(sc.R) - CInt(bg.R)) * 0.16F), CInt(CInt(bg.G) + (CInt(sc.G) - CInt(bg.G)) * 0.16F), CInt(CInt(bg.B) + (CInt(sc.B) - CInt(bg.B)) * 0.16F))
            End If
            _list.Items.Add(it)
        End Sub

        Private Sub SelectPath(path As String, fromRow As Boolean)
            _canvA.SelectedPath = path
            _canvB.SelectedPath = path
            _canvA.Invalidate()
            _canvB.Invalidate()
            For Each it As ListViewItem In _list.Items
                If CStr(it.Tag) = path Then
                    it.Selected = True
                    it.EnsureVisible()
                    Exit For
                End If
            Next
        End Sub

        Private Sub OnListSelected()
            If _loading OrElse _kind <> 2 OrElse _list.SelectedItems.Count = 0 Then Return
            Dim p As String = CStr(_list.SelectedItems(0).Tag)
            _canvA.SelectedPath = p
            _canvB.SelectedPath = p
            _canvA.Invalidate()
            _canvB.Invalidate()
        End Sub

        Private Sub OnCanvasSelected(path As String)
            If _loading Then Return
            _loading = True
            Try
                SelectPath(path, False)
            Finally
                _loading = False
            End Try
        End Sub

        ' ---------- Định dạng và bố cục ----------
        Private Shared ReadOnly FocusCellRx As New Regex("^([A-Z]{1,3})(\d+)(?::([A-Z]{1,3})(\d+))? : ", RegexOptions.Compiled)
        Private Shared ReadOnly FocusColRx As New Regex("^Cột ([A-Z]{1,3})(?::([A-Z]{1,3}))? : ", RegexOptions.Compiled)
        Private Shared ReadOnly FocusRowRx As New Regex("^Hàng (\d+)(?::(\d+))? : ", RegexOptions.Compiled)
        Private Shared ReadOnly FocusMergeRx As New Regex("^Ô gộp ([A-Z]{1,3})(\d+):([A-Z]{1,3})(\d+)", RegexOptions.Compiled)

        Private Shared Sub ParseFocus(line As String, ByRef fc1 As Integer, ByRef fr1 As Integer, ByRef fc2 As Integer, ByRef fr2 As Integer)
            fc1 = 1 : fr1 = 1 : fc2 = 1 : fr2 = 1
            Dim m As Match = FocusCellRx.Match(line)
            If m.Success Then
                fc1 = PvSheetFmt.ColNum(m.Groups(1).Value) : fr1 = CInt(m.Groups(2).Value)
                fc2 = If(m.Groups(3).Success, PvSheetFmt.ColNum(m.Groups(3).Value), fc1)
                fr2 = If(m.Groups(4).Success, CInt(m.Groups(4).Value), fr1)
            Else
                m = FocusColRx.Match(line)
                If m.Success Then
                    fc1 = PvSheetFmt.ColNum(m.Groups(1).Value)
                    fc2 = If(m.Groups(2).Success, PvSheetFmt.ColNum(m.Groups(2).Value), fc1)
                    fr1 = 1 : fr2 = 8
                Else
                    m = FocusRowRx.Match(line)
                    If m.Success Then
                        fr1 = CInt(m.Groups(1).Value)
                        fr2 = If(m.Groups(2).Success, CInt(m.Groups(2).Value), fr1)
                        fc1 = 1 : fc2 = 5
                    Else
                        m = FocusMergeRx.Match(line)
                        If m.Success Then
                            fc1 = PvSheetFmt.ColNum(m.Groups(1).Value) : fr1 = CInt(m.Groups(2).Value)
                            fc2 = PvSheetFmt.ColNum(m.Groups(3).Value) : fr2 = CInt(m.Groups(4).Value)
                        End If
                    End If
                End If
            End If
        End Sub

        Private Sub ShowFormat()
            Dim rows As List(Of DiffRow) = CurRows()
            Dim r As DiffRow = rows(0)
            Dim fc1, fr1, fc2, fr2 As Integer
            ParseFocus(If(r.NewNo > 0, r.NewText, r.OldText), fc1, fr1, fc2, fr2)
            For i As Integer = 1 To rows.Count - 1
                Dim a1, b1, a2, b2 As Integer
                ParseFocus(If(rows(i).NewNo > 0, rows(i).NewText, rows(i).OldText), a1, b1, a2, b2)
                fc1 = Math.Min(fc1, a1) : fr1 = Math.Min(fr1, b1) : fc2 = Math.Max(fc2, a2) : fr2 = Math.Max(fr2, b2)
            Next
            Dim c0 As Integer = Math.Max(1, fc1 - 1)
            Dim r0 As Integer = Math.Max(1, fr1 - 2)
            Dim ov3 As Boolean = _kind = 3 AndAlso IsMerged()
            _fgA.Merged = ov3
            For Each g As PvFmtGrid In {_fgA, _fgB}
                ' Hợp nhất (v1.58.0): lưới A vẽ dữ liệu bên Mới, bên Cũ là "bên kia" để đánh dấu ô khác
                Dim useOld As Boolean = (g Is _fgA) AndAlso Not ov3
                g.IsOld = useOld
                g.Own = If(useOld, _fmtA, _fmtB)
                g.Other = If(useOld, _fmtB, _fmtA)
                g.C0 = c0 : g.R0 = r0 : g.Cols = 5 : g.Rows = 8
                g.Values = If(useOld, _valA, _valB)
                g.ShowAddress = _chkAddr IsNot Nothing AndAlso _chkAddr.Checked
                g.Cond = If(useOld, _condA, _condB)
                g.ShowProtect = _chkProt IsNot Nothing AndAlso _chkProt.Checked
                g.Extras = If(useOld, _exA, _exB)
                g.ShowInvalid = _chkInvalid IsNot Nothing AndAlso _chkInvalid.Checked
                g.ShowCf = _chkCf IsNot Nothing AndAlso _chkCf.Checked
                g.ShowAllNotes = _chkNotes IsNot Nothing AndAlso _chkNotes.Checked
                g.ShowView = _chkView IsNot Nothing AndAlso _chkView.Checked
                g.FocusC1 = fc1 : g.FocusR1 = fr1 : g.FocusC2 = fc2 : g.FocusR2 = fr2
                g.Invalidate()
            Next
            Dim addr As String = PvSheetFmt.ColName(fc1) & fr1 & If(fc2 <> fc1 OrElse fr2 <> fr1, ":" & PvSheetFmt.ColName(fc2) & fr2, "")
            _capA.Text = If(ov3, Loc.T("Hợp nhất") & " — " & addr & " (" & Loc.T("vẽ theo bên Mới, góc và khung xanh: khác bên Cũ") & ")", Loc.T("A · Cũ") & " — " & addr)
            _capB.Text = Loc.T("B · Mới") & " — " & addr
            FillPieceTable(rows)
            _note.Text = If(_valA IsNot Nothing, Loc.T("Chữ trong ô là giá trị đã lưu, áp định dạng số; không tính lại công thức"), Loc.T("Chữ trong ô là địa chỉ ô")) & vbLf & Loc.T("{tri}Góc xanh dương: khác bên kia  {or}Viền cam: vùng đang xem")
            _note.Text &= NoteExtra()
        End Sub

        ' ---------- Đối tượng và quy tắc (hình theo neo) ----------
        Private Sub ShowShapes()
            Dim rows As List(Of DiffRow) = CurRows()
            Dim r As DiffRow = rows(0)
            Dim shA As PvShape = Nothing
            Dim shB As PvShape = Nothing
            If Not RowHasAnchor(r) Then
                Dim ca As PvCard = MergeCards(rows, True, AddressOf PvCardBuilder.FromLine)
                Dim cb As PvCard = MergeCards(rows, False, AddressOf PvCardBuilder.FromLine)
                If ca IsNot Nothing OrElse cb IsNot Nothing Then
                    SetCardMode(True)
                    ShowCardPair(ca, cb)
                    Return
                End If
            End If
            SetCardMode(False)
            If r.OldNo > 0 Then PvShape.TryParse(r.OldText, shA, _geomA)
            If r.NewNo > 0 Then PvShape.TryParse(r.NewText, shB, _geomB)
            If shA IsNot Nothing AndAlso shB IsNot Nothing AndAlso (shA.Macro <> shB.Macro OrElse shA.LinkCell <> shB.LinkCell) Then
                shA.MacroChanged = True
                shB.MacroChanged = True
            End If
            Dim exA As New List(Of PvShape)
            Dim exB As New List(Of PvShape)
            For i As Integer = 1 To rows.Count - 1
                Dim s As PvShape = Nothing
                If rows(i).OldNo > 0 AndAlso PvShape.TryParse(rows(i).OldText, s, _geomA) Then exA.Add(s)
                s = Nothing
                If rows(i).NewNo > 0 AndAlso PvShape.TryParse(rows(i).NewText, s, _geomB) Then exB.Add(s)
            Next
            Dim view As RectangleF = RectangleF.Empty
            For Each sh As PvShape In New List(Of PvShape)({shA, shB}).Concat(exA).Concat(exB)
                If sh Is Nothing Then Continue For
                view = If(view.IsEmpty, sh.Rect, RectangleF.Union(view, sh.Rect))
            Next
            If Not view.IsEmpty Then
                view.Inflate(PvShape.ColPx, PvShape.RowPx * 2)
                Dim x As Single = Math.Max(0, view.X)
                Dim y As Single = Math.Max(0, view.Y)
                view = New RectangleF(x, y, Math.Min(Math.Max(view.Right - x, PvShape.ColPx * 5), PvShape.ColPx * 40), Math.Min(Math.Max(view.Bottom - y, PvShape.RowPx * 10), PvShape.RowPx * 60))
            End If
            Dim ov As Boolean = IsMerged()
            _scA.Overlay = ov
            _scA.View = view : _scB.View = view
            _scA.Geom = If(ov, _geomB, _geomA)
            _scB.Geom = _geomB
            _scA.Others = OthersIn(_shapesA, shA, exA, view)
            _scB.Others = OthersIn(_shapesB, shB, exB, view)
            If ov Then
                _scA.FocusShape = shB : _scA.PeerFocus = shA
                _scA.Extra = exB : _scA.PeerExtra = exA
            Else
                _scA.FocusShape = shA : _scA.PeerFocus = Nothing
                _scA.Extra = exA : _scA.PeerExtra = Nothing
            End If
            _scB.FocusShape = shB : _scB.PeerFocus = Nothing
            _scB.Extra = exB : _scB.PeerExtra = Nothing
            _scA.Invalidate() : _scB.Invalidate()
            _capA.Text = If(ov, Loc.T("Chồng lớp: Cũ nét đỏ đứt, Mới nét xanh liền"), Loc.T("A · Cũ") & If(shA IsNot Nothing, " — " & shA.Name, ""))
            _capB.Text = Loc.T("B · Mới") & If(shB IsNot Nothing, " — " & shB.Name, "")
            FillPieceTable(rows)
            _note.Text = If(view.IsEmpty, Loc.T("Dòng này không có neo ô để vẽ, chỉ có bảng thành phần"), If(_geomB.IsReal OrElse _geomA.IsReal, Loc.T("Vị trí theo độ rộng cột, chiều cao hàng thật của sheet"), Loc.T("Vị trí tính theo cột 64 px, hàng 20 px (chưa theo độ rộng cột thật)")) & vbLf & Loc.T("Hình vẽ theo dạng và màu trong file; hiệu ứng, chữ nghệ thuật chưa vẽ; ảnh, biểu đồ là khung giữ chỗ"))
            Dim info As String = ShapeInfo(If(r.NewNo > 0, r.NewText, r.OldText))
            If info.Length > 0 Then _note.Text = info
        End Sub

        ''' <summary>Gộp thẻ của các dòng trong khối thành một thẻ; mục của dòng thứ i (i &gt; 0) có tiền tố [i] để hai bên đối chiếu được.</summary>
        Private Shared Function MergeCards(rows As List(Of DiffRow), useOld As Boolean, build As Func(Of String, PvCard)) As PvCard
            Dim res As PvCard = Nothing
            For i As Integer = 0 To rows.Count - 1
                Dim r As DiffRow = rows(i)
                If (useOld AndAlso r.OldNo <= 0) OrElse (Not useOld AndAlso r.NewNo <= 0) Then Continue For
                Dim c As PvCard = build(If(useOld, r.OldText, r.NewText))
                If c Is Nothing Then Continue For
                If res Is Nothing Then
                    res = New PvCard With {.Title = c.Title, .Range = c.Range, .NoteAuthor = c.NoteAuthor, .NoteText = c.NoteText, .LinkText = c.LinkText}
                End If
                If i = 0 Then
                    res.Fields.AddRange(c.Fields)
                    res.Items.AddRange(c.Items)
                Else
                    res.Fields.Add(New PvField With {.Key = "—— " & c.Title & " " & c.Range & " ——", .Value = ""})
                    For Each fl As PvField In c.Fields
                        fl.Key = "[" & i & "] " & fl.Key
                        res.Fields.Add(fl)
                    Next
                    If c.NoteText.Length > 0 Then res.Fields.Add(New PvField With {.Key = "[" & i & "] " & Loc.T("Nội dung ghi chú"), .Value = c.NoteText})
                End If
            Next
            Return res
        End Function
        Private Shared Function RowHasAnchor(r As DiffRow) As Boolean
            Dim s As PvShape = Nothing
            Return (r.OldNo > 0 AndAlso PvShape.TryParse(r.OldText, s)) OrElse (r.NewNo > 0 AndAlso PvShape.TryParse(r.NewText, s))
        End Function

        ''' <summary>Biểu đồ và ảnh chưa vẽ thật: ghi loại, tiêu đề, chuỗi dữ liệu ở dòng ghi chú.</summary>
        Private Shared Function ShapeInfo(line As String) As String
            If String.IsNullOrEmpty(line) Then Return ""
            Dim m As Match = Regex.Match(line, "biểu đồ (\S+) ser\{(.*?)\}(?: tiêu đề ""(.*?)"")?")
            If m.Success Then
                Dim ser As String = m.Groups(2).Value
                If ser.Length > 110 Then ser = ser.Substring(0, 110) & "…"
                Return Loc.T("Biểu đồ") & ": " & m.Groups(1).Value & If(m.Groups(3).Success, " · " & Loc.T("tiêu đề") & " " & m.Groups(3).Value, "") & " · " & Loc.T("chuỗi") & ": " & ser & " (" & Loc.T("chưa vẽ lại biểu đồ") & ")"
            End If
            If line.Contains(" ảnh ") Then Return Loc.T("Hình có ảnh bên trong; chưa hiện ảnh thật, so qua mã băm trong bảng thành phần")
            Return ""
        End Function

        Private Shared Function OthersIn(all As List(Of PvShape), focus As PvShape, extra As List(Of PvShape), view As RectangleF) As List(Of PvShape)
            Dim res As New List(Of PvShape)
            If view.IsEmpty Then Return res
            For Each o As PvShape In all
                If focus IsNot Nothing AndAlso o.Line = focus.Line Then Continue For
                If extra.Any(Function(x) x.Line = o.Line) Then Continue For
                If o.Rect.IntersectsWith(view) Then res.Add(o)
            Next
            Return res
        End Function

        ' ---------- Thẻ thông tin ----------
        Private Sub SetCardMode(cardOn As Boolean)
            _scA.Parent.Visible = Not cardOn : _scB.Parent.Visible = Not cardOn
            _cvA.Visible = cardOn : _cvB.Visible = cardOn
            If _viewMode Is Nothing OrElse (_kind <> 2 AndAlso _kind <> 4) Then Return
            If cardOn Then
                ' Dòng dạng thẻ (v1.58.0): có Hợp nhất (một thẻ gộp) và Chỉ khác biệt (ẩn mục giống)
                _viewMode.SetModeEnabled(PvViewMode.ModeMerged, True)
                _viewMode.SetModeEnabled(PvViewMode.ModeDiffOnly, True)
                Dim ovc As Boolean = IsMerged()
                PaneOf(_scB).Visible = Not ovc
                Dim tb As TableLayoutPanel = TryCast(PaneOf(_scA).Parent, TableLayoutPanel)
                If tb IsNot Nothing Then tb.SetColumnSpan(PaneOf(_scA), If(ovc, 2, 1))
            Else
                _viewMode.SetModeEnabled(PvViewMode.ModeMerged, _canMerge)
                _viewMode.SetModeEnabled(PvViewMode.ModeDiffOnly, _canDim)
                ApplyOverlayMode()
            End If
        End Sub

        ''' <summary>Đưa hai thẻ đã so sánh lên khung theo kiểu xem đang chọn (v1.58.0): A | B, Hợp nhất (một thẻ gộp, khung B ẩn) hoặc Chỉ khác biệt (chỉ mục có khác biệt).</summary>
        Private Sub ApplyCardView(ca As PvCard, cb As PvCard)
            Dim ov As Boolean = IsMerged()
            Dim dm As Boolean = IsDimOnly()
            _cvA.Merged = ov : _cvB.Merged = False
            If ov Then
                _cvA.Card = PvCardBuilder.MergePair(ca, cb)
                _cvB.Card = Nothing
                _capA.Text = Loc.T("Hợp nhất") & " (" & Loc.T("Cũ") & " → " & Loc.T("Mới") & ")"
            Else
                _cvA.Card = If(dm, PvCardBuilder.OnlyChanged(ca), ca)
                _cvB.Card = If(dm, PvCardBuilder.OnlyChanged(cb), cb)
                _capA.Text = Loc.T("A · Cũ")
                _capB.Text = Loc.T("B · Mới")
            End If
            _cvA.AutoScrollPosition = New Point(0, 0) : _cvB.AutoScrollPosition = New Point(0, 0)
            _cvA.Invalidate() : _cvB.Invalidate()
        End Sub

        Private Sub ShowCardPair(ca As PvCard, cb As PvCard)
            PvCardBuilder.Compare(ca, cb)
            ApplyCardView(ca, cb)
            SetCols(_list, "Thành phần", "Cũ", "Mới")
            _list.Items.Clear()
            Dim keys As New List(Of String)
            For Each f As PvField In If(ca IsNot Nothing, ca.Fields, New List(Of PvField)).Concat(If(cb IsNot Nothing, cb.Fields, New List(Of PvField)))
                If Not keys.Contains(f.Key) Then keys.Add(f.Key)
            Next
            Dim none As String = Loc.T("(không có)")
            For Each k As String In keys
                Dim fa As PvField = If(ca Is Nothing, Nothing, ca.Field(k))
                Dim fb As PvField = If(cb Is Nothing, Nothing, cb.Field(k))
                If fa IsNot Nothing AndAlso fb IsNot Nothing AndAlso fa.Value = fb.Value Then Continue For
                _list.Items.Add(New ListViewItem(New String() {k, If(fa Is Nothing, none, fa.Value), If(fb Is Nothing, none, fb.Value)}))
            Next
            If ca IsNot Nothing AndAlso cb IsNot Nothing AndAlso ca.NoteText <> cb.NoteText Then
                _list.Items.Add(New ListViewItem(New String() {Loc.T("Nội dung ghi chú"), ca.NoteText, cb.NoteText}))
            End If
            FitCols(_list, 1, 3, 3)
            _note.Text = Loc.T("Thẻ dựng từ dòng văn bản; điều kiện chưa tính trên giá trị ô thật") & vbLf & Loc.T("{b2}Xanh lục: thêm  {b3}Đỏ: bỏ  {b1}Xanh dương: đổi")
        End Sub

        ''' <summary>Các sheet đã dời chỗ: những sheet nằm ngoài dãy con tăng dài nhất khi đối chiếu thứ tự hai bên.</summary>
        Private Shared Function MovedNames(a As List(Of String), b As List(Of String)) As HashSet(Of String)
            Dim n As Integer = a.Count
            Dim pos(n - 1) As Integer
            For i As Integer = 0 To n - 1
                pos(i) = b.IndexOf(a(i))
            Next
            Dim best(n - 1) As Integer
            Dim prev(n - 1) As Integer
            Dim endAt As Integer = -1
            For i As Integer = 0 To n - 1
                best(i) = 1 : prev(i) = -1
                For j As Integer = 0 To i - 1
                    If pos(j) < pos(i) AndAlso best(j) + 1 > best(i) Then
                        best(i) = best(j) + 1
                        prev(i) = j
                    End If
                Next
                If endAt < 0 OrElse best(i) > best(endAt) Then endAt = i
            Next
            Dim keep As New HashSet(Of Integer)
            Dim k As Integer = endAt
            While k >= 0
                keep.Add(k)
                k = prev(k)
            End While
            Dim res As New HashSet(Of String)
            For i As Integer = 0 To n - 1
                If Not keep.Contains(i) Then res.Add(a(i))
            Next
            Return res
        End Function

        ' ---------- Danh sách sheet và Tên vùng ----------
        Private Sub ShowCards()
            If _typeName = XlsxReader.SheetsType Then
                Dim ca As New PvCard With {.Title = Loc.T("Thanh tab sheet"), .Tabs = PvCardBuilder.TabsFrom(_linesA)}
                Dim cb As New PvCard With {.Title = Loc.T("Thanh tab sheet"), .Tabs = PvCardBuilder.TabsFrom(_linesB)}
                ' thứ tự tính trên các sheet có ở cả hai bên (thêm/bỏ sheet không làm sheet khác bị coi là dời chỗ)
                Dim comA As List(Of String) = ca.Tabs.Where(Function(x) cb.Tabs.Any(Function(y) y.Name = x.Name)).Select(Function(x) x.Name).ToList()
                Dim comB As List(Of String) = cb.Tabs.Where(Function(x) ca.Tabs.Any(Function(y) y.Name = x.Name)).Select(Function(x) x.Name).ToList()
                Dim movedSet As HashSet(Of String) = MovedNames(comA, comB)
                For Each t As PvTab In ca.Tabs
                    Dim o As PvTab = cb.Tabs.FirstOrDefault(Function(x) x.Name = t.Name)
                    t.State = If(o Is Nothing, 3, If(o.Info <> t.Info, 1, 0))
                    If o IsNot Nothing AndAlso movedSet.Contains(t.Name) Then
                        t.Moved = True
                        If t.State = 0 Then t.State = 1
                    End If
                Next
                For Each t As PvTab In cb.Tabs
                    Dim o As PvTab = ca.Tabs.FirstOrDefault(Function(x) x.Name = t.Name)
                    t.State = If(o Is Nothing, 2, If(o.Info <> t.Info, 1, 0))
                    If o IsNot Nothing AndAlso movedSet.Contains(t.Name) Then
                        t.Moved = True
                        If t.State = 0 Then t.State = 1
                    End If
                Next
                If _chkHide IsNot Nothing AndAlso _chkHide.Checked Then
                    ca.Tabs = ca.Tabs.Where(Function(x) x.State <> 0).ToList()
                    cb.Tabs = cb.Tabs.Where(Function(x) x.State <> 0).ToList()
                End If
                ApplyCardView(ca, cb)
                SetCols(_list, "Sheet", "Cũ", "Mới")
                _list.Items.Clear()
                Dim none As String = Loc.T("(không có)")
                For Each br As DiffRow In CurRows()
                    Dim pa As String() = If(br.OldNo > 0, br.OldText.Split(New String() {" · "}, StringSplitOptions.None), New String() {})
                    Dim pb As String() = If(br.NewNo > 0, br.NewText.Split(New String() {" · "}, StringSplitOptions.None), New String() {})
                    Dim nm As String = If(pb.Length > 0, pb(0), If(pa.Length > 0, pa(0), ""))
                    _list.Items.Add(New ListViewItem(New String() {nm, If(pa.Length > 0, Loc.TData(String.Join(" · ", pa.Skip(1))), none), If(pb.Length > 0, Loc.TData(String.Join(" · ", pb.Skip(1))), none)}))
                Next
                FitCols(_list, 2, 3, 3)
                _note.Text = Loc.T("Thanh tab dựng từ danh sách sheet") & vbLf & Loc.T("{b2}Xanh lục: sheet thêm  {b3}Đỏ: sheet bỏ  {b1}Xanh dương: đổi trạng thái hoặc màu tab  ↔ đổi vị trí")
            Else
                Dim rows As List(Of DiffRow) = CurRows()
                ShowCardPair(MergeCards(rows, True, AddressOf PvCardBuilder.NameCard), MergeCards(rows, False, AddressOf PvCardBuilder.NameCard))
            End If
        End Sub

        ' ---------- Các loại khác: bảng thuộc tính của dòng ----------
        Private Sub ShowPieces()
            Dim r As DiffRow = CurRow()
            _boxA.Text = If(r.OldNo > 0, Loc.TData(r.OldText), "")
            _boxB.Text = If(r.NewNo > 0, Loc.TData(r.NewText), "")
            _boxA.Select(0, 0)
            _boxB.Select(0, 0)
            _capA.Text = Loc.T("A · Cũ") & If(r.OldNo > 0, " — " & Loc.T("dòng") & " " & r.OldNo, "")
            _capB.Text = Loc.T("B · Mới") & If(r.NewNo > 0, " — " & Loc.T("dòng") & " " & r.NewNo, "")
            FillPieceTable(r)
            _note.Text = Loc.T("Chưa vẽ hình minh họa cho loại này, chỉ liệt kê thành phần khác nhau của dòng")
        End Sub

        Private Sub FillPieceTable(r As DiffRow)
            FillPieceTable(New List(Of DiffRow) From {r})
        End Sub

        ''' <summary>Bảng thành phần khác nhau của mọi dòng trong khối; khối nhiều dòng thì thêm tên dòng ở đầu mỗi mục.</summary>
        Private Sub FillPieceTable(rows As List(Of DiffRow))
            SetCols(_list, "Thành phần", "Cũ", "Mới")
            _list.Items.Clear()
            For Each r As DiffRow In rows
                Dim a As List(Of String) = Pieces(If(r.OldNo > 0, r.OldText, ""))
                Dim b As List(Of String) = Pieces(If(r.NewNo > 0, r.NewText, ""))
                Dim keys As New List(Of String)
                For Each p As String In a.Concat(b)
                    Dim k As String = KeyOf(p)
                    If Not keys.Contains(k) Then keys.Add(k)
                Next
                Dim headText As String = ""
                If rows.Count > 1 Then
                    Dim src As String = If(r.NewNo > 0, r.NewText, r.OldText)
                    Dim ix As Integer = src.IndexOf(" : ", StringComparison.Ordinal)
                    headText = Loc.TData(If(ix > 0, src.Substring(0, ix), If(src.Length > 28, src.Substring(0, 28) & "…", src))) & " · "
                End If
                For Each k As String In keys
                    Dim pa As String = a.FirstOrDefault(Function(x) KeyOf(x) = k)
                    Dim pb As String = b.FirstOrDefault(Function(x) KeyOf(x) = k)
                    If pa = pb Then Continue For
                    _list.Items.Add(New ListViewItem(New String() {headText & FmtKeyName(k), If(pa IsNot Nothing, Loc.TData(AnnotNum(pa)), Loc.T("(không có)")), If(pb IsNot Nothing, Loc.TData(AnnotNum(pb)), Loc.T("(không có)"))}))
                Next
            Next
            FitCols(_list, 1, 3, 3)
        End Sub
        ''' <summary>Định dạng số dựng sẵn ghi thêm mã thật: "số dựng sẵn #4" thành "số dựng sẵn #4 (#,##0.00)" (chỉ ở bảng Định dạng).</summary>
        Private Function AnnotNum(piece As String) As String
            If _kind <> 3 OrElse Not piece.StartsWith("số dựng sẵn #", StringComparison.Ordinal) Then Return piece
            Dim code As String = PvNumFmt.Resolve(piece.Substring(3))
            Return If(code.Length > 0, piece & " (" & code & ")", piece)
        End Function

        ''' <summary>Tên đầy đủ của thành phần trong bảng Định dạng (dòng văn bản dùng tên viết tắt).</summary>
        Private Function FmtKeyName(k As String) As String
            If _kind <> 3 Then Return k
            Select Case k
                Case "(vị trí)" : Return Loc.T("Vùng áp dụng")
                Case "số" : Return Loc.T("Định dạng số")
                Case "font" : Return Loc.T("Phông chữ")
                Case "nền" : Return Loc.T("Màu nền")
                Case "viền" : Return Loc.T("Đường viền")
                Case "căn" : Return Loc.T("Căn lề (ngang, dọc)")
                Case "bảo" : Return Loc.T("Bảo vệ ô (khóa, ẩn)")
                Case "kiểu" : Return Loc.T("Kiểu ô (style)")
                Case "rộng" : Return Loc.T("Độ rộng cột")
                Case "cao" : Return Loc.T("Chiều cao hàng")
                Case "Ô" : Return Loc.T("Ô gộp")
            End Select
            Return k
        End Function

        Private Shared Function Pieces(line As String) As List(Of String)
            Dim res As New List(Of String)
            If String.IsNullOrEmpty(line) Then Return res
            Dim head As String = line
            Dim rest As String = ""
            Dim idx As Integer = line.IndexOf(" : ", StringComparison.Ordinal)
            If idx > 0 Then
                head = line.Substring(0, idx)
                rest = line.Substring(idx + 3)
                res.Add("(vị trí) " & head)
            End If
            For Each p As String In (If(rest.Length > 0, rest, head)).Split(New String() {" · "}, StringSplitOptions.RemoveEmptyEntries)
                res.Add(p.Trim())
            Next
            Return res
        End Function

        Private Shared Function KeyOf(piece As String) As String
            If piece.StartsWith("(vị trí) ", StringComparison.Ordinal) Then Return "(vị trí)"
            Dim m As Match = Regex.Match(piece, "^[^{(\s]+")
            Return If(m.Success AndAlso m.Value.Length > 0, m.Value, piece)
        End Function

#End Region

    End Class

    ' ======================== Kiểu dữ liệu và control vẽ ========================

    Friend Class PvCell
        Public Value As String = ""
        Public Formula As String = ""
    End Class

    Friend Class PvCtl
        Public Kind As String = ""
        Public Path As String = ""
        Public Name As String = ""
        Public Depth As Integer
        Public Line As Integer
        Public Props As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Public Order As New List(Of String)
        Public Rect As RectangleF
        Public HasRect As Boolean

        ''' <summary>Giống nhau khi mọi thuộc tính giống nhau (vị trí so theo giá trị gốc, không theo tọa độ tuyệt đối).</summary>
        Public Function SameAs(o As PvCtl) As Boolean
            If Props.Count <> o.Props.Count Then Return False
            For Each kv In Props
                Dim v As String = Nothing
                If Not o.Props.TryGetValue(kv.Key, v) OrElse v <> kv.Value Then Return False
            Next
            Return True
        End Function
    End Class

    Friend Class PvItem
        Public Path As String = ""
        Public Name As String = ""
        Public TypeName As String = ""
        Public Label As String = ""
        Public Rect As RectangleF
        ''' <summary>0 giống nhau, 1 sửa, 2 thêm, 3 xóa.</summary>
        Public State As Integer
        Public Props As Dictionary(Of String, String)
        ''' <summary>Chú thích nổi khi control được chọn: tiêu đề (theo TipState) và các dòng "Thuộc tính: Cũ → Mới".</summary>
        Public Tip As List(Of String)
        Public TipState As Integer
        ''' <summary>Control sửa: chỉ các thuộc tính khác nhau, với giá trị của chính bên này (dùng ở chế độ hai cửa sổ).</summary>
        Public TipSide As List(Of String)
    End Class

    ''' <summary>Lưới giống Excel quanh một ô: chữ cột/hàng, giá trị hoặc công thức, ô khác viền màu (xanh sửa, lục thêm, đỏ xóa).</summary>
    Friend Class PvCellGrid
        Inherits Control

        Public IsOld As Boolean
        Public C0 As Integer = 1
        Public R0 As Integer = 1
        Public Cols As Integer = 7
        Public Rows As Integer = 9
        Public FocusCol As Integer
        Public FocusRow As Integer
        Public Own As Dictionary(Of Long, PvCell)
        Public Other As Dictionary(Of Long, PvCell)
        Public ShowFormula As Boolean
        ''' <summary>Kiểu Hợp nhất (v1.57.0): một lưới, ô sửa ghi "cũ → mới", ô thêm hiện giá trị mới. DimSame: làm mờ ô giống nhau.</summary>
        Public Merged As Boolean
        Public DimSame As Boolean
        ''' <summary>Hệ số zoom của người dùng (v1.55.0): nhân cỡ chữ và chiều cao hàng; độ rộng cột theo khung bọc PvZoomHost.</summary>
        Public UserZoom As Single = 1.0F

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            BackColor = Palette.Surface
        End Sub

        Private Shared Function ColName(n As Integer) As String
            Dim s As String = ""
            While n > 0
                Dim m As Integer = (n - 1) Mod 26
                s = Chr(65 + m) & s
                n = (n - 1) \ 26
            End While
            Return s
        End Function

        ' ---------- Gập hàng/cột giống nhau (v1.58.1, kiểu Chỉ khác biệt) ----------
        ''' <summary>Bật: chỉ hiện hàng/cột có ô khác (Changed) kèm Ctx hàng/cột xung quanh; đoạn giống nhau ở giữa gập thành thanh, bấm để mở.</summary>
        Public Fold As Boolean
        Public Changed As ISet(Of Long)
        Public Ctx As Integer = 2
        Private ReadOnly _expRows As New HashSet(Of Integer)
        Private ReadOnly _expCols As New HashSet(Of Integer)
        Private ReadOnly _hits As New List(Of FoldHit)
        Public Event FoldOpened(isRow As Boolean, first As Integer, last As Integer)

        Private NotInheritable Class FoldHit
            Public Rc As Rectangle
            Public IsRow As Boolean
            Public First As Integer
            Public Last As Integer
        End Class

        Private NotInheritable Class Ent
            Public N1 As Integer
            Public N2 As Integer
            Public IsGap As Boolean
        End Class

        Public Sub ResetExpand()
            _expRows.Clear()
            _expCols.Clear()
        End Sub

        Public Sub Expand(isRow As Boolean, first As Integer, last As Integer)
            Dim s As HashSet(Of Integer) = If(isRow, _expRows, _expCols)
            For i As Integer = first To Math.Min(last, first + 300)
                s.Add(i)
            Next
            Invalidate()
        End Sub

        Private Function BuildEntries(isRow As Boolean) As List(Of Ent)
            Dim res As New List(Of Ent)()
            If Not Fold OrElse Changed Is Nothing OrElse Changed.Count = 0 Then
                Dim n As Integer = If(isRow, Rows, Cols)
                Dim st As Integer = If(isRow, R0, C0)
                For i As Integer = 0 To n - 1
                    res.Add(New Ent With {.N1 = st + i, .N2 = st + i})
                Next
                Return res
            End If
            Dim want As New SortedSet(Of Integer)()
            For Each k As Long In Changed
                Dim v As Integer = If(isRow, CInt(k \ 100000L), CInt(k Mod 100000L))
                For d As Integer = -Ctx To Ctx
                    If v + d >= 1 Then want.Add(v + d)
                Next
            Next
            want.UnionWith(If(isRow, _expRows, _expCols))
            Dim cap As Integer = If(isRow, 40, 12) + If(isRow, _expRows.Count, _expCols.Count)
            Dim prev As Integer = 0
            Dim shown As Integer = 0
            For Each v As Integer In want
                If prev > 0 AndAlso v - prev > 1 Then
                    If v - prev = 2 Then
                        res.Add(New Ent With {.N1 = prev + 1, .N2 = prev + 1})
                    Else
                        res.Add(New Ent With {.N1 = prev + 1, .N2 = v - 1, .IsGap = True})
                    End If
                End If
                res.Add(New Ent With {.N1 = v, .N2 = v})
                prev = v
                shown += 1
                If shown >= cap Then Exit For
            Next
            Return res
        End Function

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            MyBase.OnMouseDown(e)
            For Each h As FoldHit In _hits
                If h.Rc.Contains(e.Location) Then
                    RaiseEvent FoldOpened(h.IsRow, h.First, h.Last)
                    Return
                End If
            Next
        End Sub

        Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
            MyBase.OnMouseMove(e)
            Dim over As Boolean = _hits.Any(Function(h) h.Rc.Contains(e.Location))
            Cursor = If(over, Cursors.Hand, Cursors.Default)
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.Clear(Palette.Surface)
            _hits.Clear()
            If Own Is Nothing Then Return
            Using f As New Font(AppSettings.Current.FontName, 9.0F * UserZoom)
                Dim fh As Integer = CInt(24 * UserZoom)
                Dim rowH As Integer = CInt(22 * UserZoom)
                Dim gapH As Integer = CInt(18 * UserZoom)
                Dim gapW As Integer = CInt(34 * UserZoom)
                Dim hdrW As Integer = CInt(36 * UserZoom)
                Dim rowsE As List(Of Ent) = BuildEntries(True)
                Dim colsE As List(Of Ent) = BuildEntries(False)
                Dim nReal As Integer = Math.Max(1, colsE.Where(Function(x) Not x.IsGap).Count())
                Dim nGap As Integer = colsE.Where(Function(x) x.IsGap).Count()
                Dim colW As Integer = Math.Max(CInt(If(Fold, 40, 70) * UserZoom), (Width - hdrW - 2 - nGap * gapW) \ nReal)
                Dim xs(colsE.Count) As Integer
                For i As Integer = 0 To colsE.Count - 1
                    xs(i + 1) = xs(i) + If(colsE(i).IsGap, gapW, colW)
                Next
                Dim k0 As Long = CLng(FocusRow) * 100000L + FocusCol
                Dim fc As PvCell = Nothing
                Own.TryGetValue(k0, fc)
                ' thanh công thức
                Using bb As New SolidBrush(Palette.Bg)
                    g.FillRectangle(bb, 0, 0, Width, fh)
                End Using
                TextRenderer.DrawText(g, "fx  " & If(fc Is Nothing, "", If(fc.Formula.Length > 0, fc.Formula, fc.Value)), f, New Rectangle(6, 0, Width - 8, fh), Palette.Ink,
                                      TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPadding)
                Dim y0 As Integer = fh + 4
                Dim totalW As Integer = xs(colsE.Count)
                Dim yEnd As Integer = y0 + rowH
                For Each re As Ent In rowsE
                    yEnd += If(re.IsGap, gapH, rowH)
                Next
                Using gapBr As New Drawing2D.HatchBrush(Drawing2D.HatchStyle.LightUpwardDiagonal, Palette.Line, Palette.Bg)
                    Using grid As New Pen(Palette.Line)
                        ' tiêu đề cột
                        For ci As Integer = 0 To colsE.Count - 1
                            Dim ce As Ent = colsE(ci)
                            Dim r As New Rectangle(hdrW + xs(ci), y0, xs(ci + 1) - xs(ci), rowH)
                            If ce.IsGap Then
                                g.FillRectangle(gapBr, hdrW + xs(ci), y0, r.Width, yEnd - y0)
                                g.DrawRectangle(grid, hdrW + xs(ci), y0, r.Width, yEnd - y0)
                                TextRenderer.DrawText(g, ChrW(&H22EF) & (ce.N2 - ce.N1 + 1), f, r, Palette.Muted, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                                _hits.Add(New FoldHit With {.Rc = New Rectangle(hdrW + xs(ci), y0, r.Width, yEnd - y0), .IsRow = False, .First = ce.N1, .Last = ce.N2})
                            Else
                                Using b As New SolidBrush(Palette.Bg)
                                    g.FillRectangle(b, r)
                                End Using
                                g.DrawRectangle(grid, r)
                                TextRenderer.DrawText(g, ColName(ce.N1), f, r, Palette.Muted, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
                            End If
                        Next
                        Dim y As Integer = y0 + rowH
                        For Each re As Ent In rowsE
                            If re.IsGap Then
                                Dim gr As New Rectangle(0, y, hdrW + totalW, gapH)
                                g.FillRectangle(gapBr, gr)
                                g.DrawRectangle(grid, gr)
                                Using bb As New SolidBrush(Color.FromArgb(200, Palette.Surface))
                                    Dim lab As String = ChrW(&H22EF) & " " & (re.N2 - re.N1 + 1) & " " & Loc.T("hàng giống nhau") & " (" & Loc.T("bấm để mở") & ")"
                                    Dim tw As Size = TextRenderer.MeasureText(g, lab, f)
                                    g.FillRectangle(bb, hdrW + totalW \ 2 - tw.Width \ 2 - 6, y + 1, tw.Width + 12, gapH - 2)
                                End Using
                                TextRenderer.DrawText(g, ChrW(&H22EF) & " " & (re.N2 - re.N1 + 1) & " " & Loc.T("hàng giống nhau") & " (" & Loc.T("bấm để mở") & ")", f, New Rectangle(hdrW, y, totalW, gapH), Palette.Muted, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                                _hits.Add(New FoldHit With {.Rc = gr, .IsRow = True, .First = re.N1, .Last = re.N2})
                                y += gapH
                                Continue For
                            End If
                            Dim hr As New Rectangle(0, y, hdrW, rowH)
                            Using b As New SolidBrush(Palette.Bg)
                                g.FillRectangle(b, hr)
                            End Using
                            g.DrawRectangle(grid, hr)
                            TextRenderer.DrawText(g, re.N1.ToString(), f, hr, Palette.Muted, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
                            For ci As Integer = 0 To colsE.Count - 1
                                If colsE(ci).IsGap Then Continue For
                                Dim r As New Rectangle(hdrW + xs(ci), y, xs(ci + 1) - xs(ci), rowH)
                                Dim key As Long = CLng(re.N1) * 100000L + colsE(ci).N1
                                Dim a As PvCell = Nothing
                                Dim o As PvCell = Nothing
                                Own.TryGetValue(key, a)
                                Other.TryGetValue(key, o)
                                Dim state As Integer = 0
                                If a IsNot Nothing AndAlso o IsNot Nothing Then
                                    If a.Value <> o.Value OrElse a.Formula <> o.Formula Then state = 1
                                ElseIf a IsNot Nothing Then
                                    ' chỉ có ở bên này: bên Cũ là ô bị xóa (đỏ), bên Mới là ô thêm (lục); ô trống bên này không tô
                                    state = If(IsOld, 3, 2)
                                ElseIf Merged AndAlso o IsNot Nothing Then
                                    state = 2 ' Hợp nhất: ô chỉ có ở bên Mới
                                End If
                                Dim col As Color = StateColor(state)
                                If state <> 0 Then
                                    Using b As New SolidBrush(Color.FromArgb(40, col))
                                        g.FillRectangle(b, r)
                                    End Using
                                End If
                                g.DrawRectangle(grid, r)
                                Dim shown As PvCell = If(a IsNot Nothing, a, If(Merged, o, Nothing))
                                If shown IsNot Nothing Then
                                    Dim t As String = CellText(shown)
                                    If Merged AndAlso state = 1 AndAlso o IsNot Nothing Then t = CellText(a) & "  →  " & CellText(o)
                                    Dim ink As Color = If(DimSame AndAlso state = 0, Palette.DisabledFore, Palette.Ink)
                                    TextRenderer.DrawText(g, t, f, New Rectangle(r.X + 3, r.Y, r.Width - 6, r.Height), ink,
                                                          TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPadding)
                                End If
                                If state <> 0 Then
                                    Using p As New Pen(col, 2)
                                        g.DrawRectangle(p, r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2)
                                    End Using
                                End If
                                If colsE(ci).N1 = FocusCol AndAlso re.N1 = FocusRow Then
                                    Using p As New Pen(Palette.Ink, 1)
                                        p.DashStyle = Drawing2D.DashStyle.Dot
                                        g.DrawRectangle(p, r.X + 3, r.Y + 3, r.Width - 6, r.Height - 6)
                                    End Using
                                End If
                            Next
                            y += rowH
                        Next
                    End Using
                End Using
            End Using
        End Sub
        Private Function CellText(c As PvCell) As String
            Return If(ShowFormula AndAlso c.Formula.Length > 0, c.Formula, Disp(c.Value))
        End Function

        Private Shared Function Disp(v As String) As String
            If v.Length >= 2 AndAlso v.StartsWith("""", StringComparison.Ordinal) AndAlso v.EndsWith("""", StringComparison.Ordinal) Then Return v.Substring(1, v.Length - 2)
            Return v
        End Function

        Friend Shared Function StateColor(state As Integer) As Color
            Select Case state
                Case 1 : Return ColorTranslator.FromHtml("#1B6FD1")
                Case 2 : Return ColorTranslator.FromHtml("#1B9A55")
                Case 3 : Return ColorTranslator.FromHtml("#D03030")
            End Select
            Return Palette.Line
        End Function
    End Class

    ''' <summary>Khung form theo kích thước pt: mỗi control là khung chữ nhật đúng Left/Top/Width/Height. Chế độ chồng lớp vẽ cả hai bên trên một khung.</summary>
    Friend Class PvFormCanvas
        Inherits Control

        Public IsOld As Boolean
        Public Overlay As Boolean
        ''' <summary>Kiểu Chỉ khác biệt (v1.57.0): làm mờ control không đổi, giữ rõ control thêm, xóa, sửa.</summary>
        Public DimSame As Boolean
        Public FormSize As SizeF
        Public PeerSize As SizeF
        Public FormBack As Color = SystemColors.Control
        Public ReadOnly Items As New List(Of PvItem)
        Public Peers As List(Of PvItem)
        ''' <summary>Control chỉ có ở bên kia (bên này không có): chọn thì chỉ báo "Đối tượng không tồn tại".</summary>
        Public Missing As New List(Of PvItem)
        Public SelectedPath As String = ""
        Public Event SelectionChanged As EventHandler
        ''' <summary>Hệ số zoom của người dùng (v1.55.0): nới trần tỉ lệ vẽ và cỡ chữ; khung bọc PvZoomHost làm to khung vẽ.</summary>
        Public UserZoom As Single = 1.0F

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            BackColor = Palette.Surface
        End Sub

        Private Function Zoom() As Single
            Dim w As Single = FormSize.Width
            Dim h As Single = FormSize.Height
            If Overlay Then
                w = Math.Max(w, PeerSize.Width)
                h = Math.Max(h, PeerSize.Height)
            End If
            If w <= 0 OrElse h <= 0 Then Return 1
            Return Math.Min(1.5F * Math.Max(1.0F, UserZoom), Math.Min((Width - 20) / w, (Height - 20) / h))
        End Function

        Private Shared Function R(rc As RectangleF, s As Single, ox As Integer, oy As Integer) As Rectangle
            Return New Rectangle(ox + CInt(rc.X * s), oy + CInt(rc.Y * s), Math.Max(2, CInt(rc.Width * s)), Math.Max(2, CInt(rc.Height * s)))
        End Function

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.Clear(Palette.Surface)
            Dim s As Single = Zoom()
            Dim fw As Single = FormSize.Width
            Dim fh As Single = FormSize.Height
            If Overlay Then
                fw = Math.Max(fw, PeerSize.Width)
                fh = Math.Max(fh, PeerSize.Height)
            End If
            Dim ox As Integer = 10
            Dim oy As Integer = 10
            Using b As New SolidBrush(If(Overlay, Palette.Bg, FormBack))
                g.FillRectangle(b, ox, oy, CInt(fw * s), CInt(fh * s))
            End Using
            Using p As New Pen(Palette.BtnBorder)
                g.DrawRectangle(p, ox, oy, CInt(fw * s), CInt(fh * s))
            End Using
            Using f As New Font(Loc.FontName, Math.Max(7.0F, 8.5F * Math.Min(Math.Max(1.0F, UserZoom), s)))
                If Overlay Then
                    ' Cũ nét đỏ đứt, Mới nét xanh liền; chỉ vẽ nền riêng cho control thêm/xóa
                    For Each it As PvItem In Items
                        If it.State = 0 Then DrawBox(g, f, it, s, ox, oy, 0, False)
                    Next
                    For Each it As PvItem In Items
                        If it.State = 3 Then DrawBox(g, f, it, s, ox, oy, 3, False)
                    Next
                    If Peers IsNot Nothing Then
                        For Each it As PvItem In Peers
                            Dim mine As PvItem = Items.FirstOrDefault(Function(x) x.Path = it.Path)
                            If mine Is Nothing Then
                                DrawBox(g, f, it, s, ox, oy, 2, False)
                            ElseIf mine.State = 1 Then
                                DrawBox(g, f, it, s, ox, oy, 1, False)
                            End If
                        Next
                    End If
                    For Each it As PvItem In Items
                        If it.State = 1 Then
                            Using p As New Pen(PvCellGrid.StateColor(3), 2)
                                p.DashStyle = Drawing2D.DashStyle.Dash
                                g.DrawRectangle(p, R(it.Rect, s, ox, oy))
                            End Using
                        End If
                    Next
                Else
                    For Each it As PvItem In Items
                        If it.Props Is Nothing Then
                            DrawBox(g, f, it, s, ox, oy, it.State, True)
                            If DimSame AndAlso it.State = 0 Then DimBox(g, R(it.Rect, s, ox, oy))
                            Continue For
                        End If
                        Dim irc As Rectangle = R(it.Rect, s, ox, oy)
                        If it.Props.ContainsKey("Visible") AndAlso it.Props("Visible") = "False" Then
                            Using p As New Pen(Color.Gray) With {.DashStyle = Drawing2D.DashStyle.Dot}
                                g.DrawRectangle(p, irc)
                            End Using
                        Else
                            PvDraw.DrawControl(g, it.TypeName, it.Props, irc, s, FormBack)
                        End If
                        If it.State <> 0 Then
                            Dim sc As Color = PvCellGrid.StateColor(it.State)
                            Using b As New SolidBrush(Color.FromArgb(45, sc))
                                g.FillRectangle(b, irc)
                            End Using
                            Using p As New Pen(sc, 2)
                                If it.State = 3 Then p.DashStyle = Drawing2D.DashStyle.Dash
                                g.DrawRectangle(p, irc)
                            End Using
                        ElseIf DimSame Then
                            DimBox(g, irc)
                        End If
                    Next
                End If
                ' control đang chọn
                Dim sel As PvItem = Items.FirstOrDefault(Function(x) x.Path = SelectedPath)
                If Not Overlay AndAlso sel Is Nothing Then
                    ' Hai cửa sổ: bên không có control chỉ báo không tồn tại, không lặp lại nội dung của bên kia
                    Dim miss As PvItem = Missing.FirstOrDefault(Function(x) x.Path = SelectedPath)
                    If miss IsNot Nothing Then
                        Dim mrc As Rectangle = R(miss.Rect, s, ox, oy)
                        Using p As New Pen(ColorTranslator.FromHtml("#FF4D4D"), 2)
                            p.DashStyle = Drawing2D.DashStyle.Dash
                            Dim fr As Rectangle = mrc
                            fr.Inflate(2, 2)
                            g.DrawRectangle(p, fr)
                        End Using
                        DrawMissingTag(g, f, mrc)
                    End If
                    Return
                End If
                If sel Is Nothing AndAlso Peers IsNot Nothing Then sel = Peers.FirstOrDefault(Function(x) x.Path = SelectedPath)
                If sel IsNot Nothing Then
                    Using p As New Pen(ColorTranslator.FromHtml("#F59E0B"), 3)
                        Dim rc As Rectangle = R(sel.Rect, s, ox, oy)
                        rc.Inflate(2, 2)
                        g.DrawRectangle(p, rc)
                    End Using
                    DrawCallout(g, f, sel, R(sel.Rect, s, ox, oy))
                End If
            End Using
        End Sub

        Private Sub DimBox(g As Graphics, rc As Rectangle)
            Using b As New SolidBrush(Color.FromArgb(170, FormBack))
                g.FillRectangle(b, rc)
            End Using
        End Sub

        ''' <summary>Nhãn nhỏ viền đỏ, chữ và icon đỏ cạnh vị trí control không có ở bên này (khung nét đứt đỏ vẽ ở nơi gọi).</summary>
        Private Sub DrawMissingTag(g As Graphics, f As Font, rc As Rectangle)
            Dim txt As String = "⊘ " & Loc.T("Đối tượng không tồn tại")
            Dim sz As Size = TextRenderer.MeasureText(g, txt, f, Size.Empty, TextFormatFlags.NoPrefix)
            Dim w As Integer = sz.Width + 12
            Dim h As Integer = sz.Height + 4
            Dim x As Integer = Math.Max(4, Math.Min(rc.Left, Width - w - 4))
            Dim y As Integer = rc.Bottom + 8
            If y + h > Height - 4 Then y = Math.Max(4, rc.Top - h - 8)
            Dim box As New Rectangle(x, y, w, h)
            Using b As New SolidBrush(Palette.Surface)
                g.FillRectangle(b, box)
            End Using
            Dim red As Color = ColorTranslator.FromHtml(If(Palette.IsDark, "#FF8A8A", "#D32F2F"))
            Using p As New Pen(red)
                g.DrawRectangle(p, box)
            End Using
            TextRenderer.DrawText(g, txt, f, box, red, TextFormatFlags.NoPrefix Or TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
        End Sub

        ''' <summary>Chú thích nổi cạnh control đang chọn nếu control khác nhau giữa Cũ và Mới. Hai cửa sổ: control sửa chỉ hiện thuộc tính của chính bên này.</summary>
        Private Sub DrawCallout(g As Graphics, f As Font, it As PvItem, rc As Rectangle)
            If it.Tip Is Nothing OrElse it.Tip.Count = 0 OrElse it.TipState = 0 Then Return
            Dim head As String = Loc.T(If(it.TipState = 2, "Control thêm", If(it.TipState = 3, "Control xóa", "Control sửa"))) & " · " & it.Name
            Dim lines As List(Of String) = it.Tip
            If Not Overlay AndAlso it.TipState = 1 AndAlso it.TipSide IsNot Nothing AndAlso it.TipSide.Count > 0 Then
                lines = it.TipSide
                head &= " (" & Loc.T(If(IsOld, "Cũ", "Mới")) & ")"
            End If
            Dim sc As Color = PvCellGrid.StateColor(it.TipState)
            Using bf As New Font(f, FontStyle.Bold)
                Dim w As Integer = TextRenderer.MeasureText(g, head, bf, Size.Empty, TextFormatFlags.NoPrefix).Width
                For Each ln As String In lines
                    w = Math.Max(w, TextRenderer.MeasureText(g, ln, f, Size.Empty, TextFormatFlags.NoPrefix).Width)
                Next
                w = Math.Min(w + 16, Math.Max(120, Width - 8))
                Dim lh As Integer = TextRenderer.MeasureText(g, "Ag", f).Height + 1
                Dim h As Integer = lh * (lines.Count + 1) + 12
                Dim x As Integer = Math.Max(4, Math.Min(rc.Left, Width - w - 4))
                Dim y As Integer = rc.Bottom + 8
                If y + h > Height - 4 Then y = Math.Max(4, rc.Top - h - 8)
                Dim box As New Rectangle(x, y, w, h)
                Using b As New SolidBrush(Palette.Surface)
                    g.FillRectangle(b, box)
                End Using
                Using p As New Pen(sc, 2)
                    g.DrawRectangle(p, box)
                End Using
                TextRenderer.DrawText(g, head, bf, New Rectangle(x + 6, y + 5, w - 8, lh), sc, TextFormatFlags.NoPrefix Or TextFormatFlags.Left Or TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis Or TextFormatFlags.SingleLine)
                Dim yy As Integer = y + 5 + lh
                For Each ln As String In lines
                    TextRenderer.DrawText(g, ln, f, New Rectangle(x + 6, yy, w - 8, lh), Palette.Ink, TextFormatFlags.NoPrefix Or TextFormatFlags.Left Or TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis Or TextFormatFlags.SingleLine)
                    yy += lh
                Next
            End Using
        End Sub

        Private Sub DrawBox(g As Graphics, f As Font, it As PvItem, s As Single, ox As Integer, oy As Integer, state As Integer, withText As Boolean)
            Dim rc As Rectangle = R(it.Rect, s, ox, oy)
            Dim fill As Color = Palette.Surface
            Dim border As Color = Palette.BtnBorder
            Dim w As Single = 1
            Dim dash As Boolean = False
            If state <> 0 Then
                border = PvCellGrid.StateColor(state)
                fill = border
                w = 2
                dash = (state = 3)
            End If
            Using b As New SolidBrush(If(state = 0, fill, Color.FromArgb(255, Blend(Palette.Surface, border, 0.18F))))
                g.FillRectangle(b, rc)
            End Using
            Using p As New Pen(border, w)
                If dash Then p.DashStyle = Drawing2D.DashStyle.Dash
                g.DrawRectangle(p, rc)
            End Using
            If withText Then
                TextRenderer.DrawText(g, it.Label, f, New Rectangle(rc.X + 2, rc.Y, Math.Max(1, rc.Width - 4), rc.Height), Palette.Ink,
                                      TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine)
            End If
        End Sub

        Private Shared Function Blend(a As Color, b As Color, t As Single) As Color
            Return Color.FromArgb(CInt(CInt(a.R) + (CInt(b.R) - CInt(a.R)) * t), CInt(CInt(a.G) + (CInt(b.G) - CInt(a.G)) * t), CInt(CInt(a.B) + (CInt(b.B) - CInt(a.B)) * t))
        End Function

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            MyBase.OnMouseDown(e)
            Dim s As Single = Zoom()
            For i As Integer = Items.Count - 1 To 0 Step -1
                If R(Items(i).Rect, s, 10, 10).Contains(e.Location) Then
                    SelectedPath = Items(i).Path
                    Invalidate()
                    RaiseEvent SelectionChanged(Me, EventArgs.Empty)
                    Return
                End If
            Next
        End Sub
    End Class

End Namespace
