Imports System.Drawing
Imports System.Windows.Forms
Imports VbaSync.Core

Namespace Controls

    Friend Module DiffColors
        Public ReadOnly ModBack As Color = ColorTranslator.FromHtml(If(Palette.IsDark, "#1F3A5C", "#CCE5FF"))
        Public ReadOnly ModInner As Color = ColorTranslator.FromHtml(If(Palette.IsDark, "#2F5F96", "#8CC4F5"))
        Public ReadOnly AddBack As Color = ColorTranslator.FromHtml(If(Palette.IsDark, "#1D4A2B", "#D8FBD8"))
        Public ReadOnly MovBack As Color = ColorTranslator.FromHtml(If(Palette.IsDark, "#3B2A5C", "#E9DDFB"))
        Public ReadOnly MovIcon As Color = ColorTranslator.FromHtml(If(Palette.IsDark, "#B79CF0", "#6B3FB0"))
        Public ReadOnly DelBack As Color = ColorTranslator.FromHtml(If(Palette.IsDark, "#5A2428", "#FFD9D9"))
        Public ReadOnly PadBack As Color = ColorTranslator.FromHtml(If(Palette.IsDark, "#2B2F31", "#E0E0E0"))
        Public ReadOnly ModIcon As Color = ColorTranslator.FromHtml(If(Palette.IsDark, "#6FB3FF", "#1565C0"))
        Public ReadOnly AddIcon As Color = ColorTranslator.FromHtml(If(Palette.IsDark, "#6FD68A", "#2E7D32"))
        Public ReadOnly DelIcon As Color = ColorTranslator.FromHtml(If(Palette.IsDark, "#FF8A8A", "#C62828"))
        Public Const IconMod As String = "≠"
        Public Const IconAdd As String = "+"
        Public Const IconDel As String = "−"
        Public Const IconMov As String = "⇄"
        Public ReadOnly HitBack As Color = ColorTranslator.FromHtml(If(Palette.IsDark, "#4E4510", "#FFE98A"))
        Public ReadOnly HitCurBack As Color = ColorTranslator.FromHtml(If(Palette.IsDark, "#5F3A00", "#FFB347"))
        ''' <summary>Viền kết quả tìm hiện tại ở tone Tối: nền tối để màu chữ code vẫn đọc được, viền cam để dễ thấy.</summary>
        Public ReadOnly HitCurBorder As Color = ColorTranslator.FromHtml("#FFB347")
    End Module

    ''' <summary>Hai khung code cạnh nhau, vẽ tay: số dòng, icon, dòng đệm, cuộn chung.</summary>
    Partial Friend Class DiffView
        Inherits Control

        Private Const HeaderH As Integer = 24
        ' Cột số dòng: cạnh trái 3 px, số, 2 px, cột ký hiệu 14 px
        Private Const NumLeft As Integer = 3
        Private Const NumPad As Integer = 2
        Private Const IconW As Integer = 14
        Private _numW As Integer = -1
        Private Const Gap As Integer = 6

        Private Shared ReadOnly GutterBack As Color = Palette.PaneGutter
        Private Shared ReadOnly NumBack As Color = Palette.CodeGutter
        Private Shared ReadOnly TextFlags As TextFormatFlags =
            TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or
            TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine Or TextFormatFlags.PreserveGraphicsClipping

        Private ReadOnly _vbar As New VScrollBar()
        Private ReadOnly _hbar As New HScrollBar()
        Private ReadOnly _hbar2 As New HScrollBar()
        Private _fontSize As Single = 10.0F
        Private _fontName As String = "Consolas"
        Private _code As New Font("Consolas", 10.0F)
        Private _bg As Color = Palette.Surface
        Private ReadOnly _styles As New Dictionary(Of TokenKind, TokenStyle)
        Private _icon As New Font("Segoe UI Symbol", 8.5F)
        Private ReadOnly _info As New Font(Loc.FontName, 9.0F)
        Private _oldInfo As String = ""
        Private _newInfo As String = ""

        ' Bôi chọn: chỉ trong một khung (0 = Cũ, 1 = Mới), cột tính theo chữ đang hiển thị
        Private _selSide As Integer = -1
        Private _aRow As Integer
        Private _aCol As Integer
        Private _bRow As Integer
        Private _bCol As Integer
        Private _dragging As Boolean
        Private _lastSide As Integer
        Private ReadOnly _menu As New ContextMenuStrip()
        Private ReadOnly _miCopy As New ToolStripMenuItem(Loc.T("Copy"))
        Private ReadOnly _miAll As New ToolStripMenuItem(Loc.T("Chọn tất cả"))
        Private ReadOnly _miPreview As New ToolStripMenuItem(Loc.T("Preview…"))
        Private ReadOnly _sepPreview As New ToolStripSeparator()
        Private _menuRow As Integer = -1
        Private _rows As List(Of DiffRow) = New List(Of DiffRow)
        Private _oldSt As Dictionary(Of Integer, LexState)
        Private _newSt As Dictionary(Of Integer, LexState)
        Private _hunks As List(Of DiffHunk) = New List(Of DiffHunk)
        Private ReadOnly _vis As New List(Of Integer)
        Private _onlyDiff As Boolean
        ''' <summary>Khi Ẩn dòng giống nhau: dòng nào đang hiện (dòng khác biệt và các dòng giữ quanh nó).</summary>
        Private _shown As Boolean() = New Boolean() {}
        Private _cur As Integer = -1
        Private _maxW As Integer
        Private _barW As Integer = -1

        Public Event CurrentChanged As EventHandler
        ''' <summary>Người dùng chọn Preview trên một dòng khác biệt; tham số là chỉ số hàng thật trong Rows.</summary>
        Public Event PreviewRequested(rowIndex As Integer)
        Public Event ViewScrolled As EventHandler

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or ControlStyles.Selectable, True)
            BackColor = Palette.Surface
            TabStop = True
            ApplySettings(AppSettings.Current)
            Controls.Add(_vbar)
            Controls.Add(_hbar)
            Controls.Add(_hbar2)
            AddHandler _vbar.ValueChanged, Sub() OnScrolled()
            AddHandler _hbar.ValueChanged, Sub() OnScrolled()
            AddHandler _hbar2.ValueChanged, Sub() OnScrolled()

            _menu.Font = New Font(Loc.FontName, 9.75F)
            _miCopy.ShortcutKeyDisplayString = "Ctrl+C"
            _miAll.ShortcutKeyDisplayString = "Ctrl+A"
            _menu.Items.Add(_miPreview)
            _menu.Items.Add(_sepPreview)
            _menu.Items.Add(_miCopy)
            _menu.Items.Add(_miAll)
            AddHandler _menu.Opening, Sub()
                                          _miCopy.Enabled = SelectedText().Length > 0
                                          Dim canPrev As Boolean = PreviewEnabled AndAlso _menuRow >= 0 AndAlso _menuRow < _rows.Count AndAlso _rows(_menuRow).Kind <> RowKind.Same
                                          _miPreview.Visible = PreviewEnabled
                                          _sepPreview.Visible = PreviewEnabled
                                          _miPreview.Enabled = canPrev
                                      End Sub
            AddHandler _miPreview.Click, Sub() RaiseEvent PreviewRequested(_menuRow)
            AddHandler _miCopy.Click, Sub() CopySelection()
            AddHandler _miAll.Click, Sub() SelectAll(_lastSide)
            ContextMenuStrip = _menu
            Palette.SkinMenu(_menu)
            Palette.SkinNative(_vbar)
            Palette.SkinNative(_hbar)
            Palette.SkinNative(_hbar2)
            StickyInit()
        End Sub

        Private Sub OnScrolled()
            Invalidate()
            RaiseEvent ViewScrolled(Me, EventArgs.Empty)
        End Sub

#Region "Dữ liệu"

        Private ReadOnly Property RowH As Integer
            Get
                Return Math.Max(16, _code.Height + 3)
            End Get
        End Property

        ''' <summary>Dòng thông tin (kiểu xuống dòng, encoding) hiện ở góc trên trái của khung Cũ và Mới.</summary>
        Public Sub SetInfo(oldInfo As String, newInfo As String)
            _oldInfo = oldInfo
            _newInfo = newInfo
            Invalidate()
        End Sub

        Private Sub ChangeFontSize(delta As Single)
            Dim size As Single = Math.Max(7.0F, Math.Min(24.0F, _fontSize + delta))
            If size = _fontSize Then Return
            Dim keepRow As Integer = TopRow
            _fontSize = size
            _code.Dispose()
            _icon.Dispose()
            _code = New Font(_fontName, size)
            _icon = New Font("Segoe UI Symbol", size * 1.0F, FontStyle.Bold)
            _barW = -1
            _numW = -1
            _maxW = MeasureWidest()
            UpdateBars()
            ScrollToRow(keepRow, False)
            Invalidate()
        End Sub

        ''' <summary>Áp font, cỡ chữ và màu cú pháp từ cài đặt.</summary>
        Public Sub ApplySettings(s As AppSettings)
            Dim keepRow As Integer = TopRow
            _fontName = s.FontName
            _fontSize = CSng(s.FontSize)
            _code.Dispose()
            _icon.Dispose()
            _code = New Font(_fontName, _fontSize)
            _icon = New Font("Segoe UI Symbol", _fontSize * 1.0F, FontStyle.Bold)
            _bg = AppSettings.ParseColor(s.ActiveStyles(AppSettings.BackgroundKey).Back, Palette.Surface)
            _styles.Clear()
            For Each k As TokenKind In [Enum].GetValues(GetType(TokenKind))
                _styles(k) = s.ActiveStyles(AppSettings.KeyOf(k)).Clone()
            Next
            _barW = -1
            _numW = -1
            _maxW = MeasureWidest()
            UpdateBars()
            If _vis.Count > 0 Then ScrollToRow(keepRow, False)
            Invalidate()
        End Sub

        Public ReadOnly Property PaneGap As Integer
            Get
                Return Gap
            End Get
        End Property

        Public ReadOnly Property Rows As List(Of DiffRow)
            Get
                Return _rows
            End Get
        End Property

        ''' <summary>Các khối khác biệt (đoạn liền nhau gồm các dòng không giống nhau), dùng cho Preview.</summary>
        Public ReadOnly Property Hunks As List(Of DiffHunk)
            Get
                Return _hunks
            End Get
        End Property

        Public ReadOnly Property HunkCount As Integer
            Get
                Return _hunks.Count
            End Get
        End Property

        Public ReadOnly Property CurrentHunk As Integer
            Get
                Return _cur
            End Get
        End Property

        ''' <summary>Ngôn ngữ tô màu code, mặc định VBA; CompareForm đặt theo đuôi file đang xem.</summary>
        Public Property Language As CodeLang = CodeLang.Vba

        ''' <summary>Cho phép mục Preview trong menu chuột phải (CompareForm bật theo loại file đang xem).</summary>
        Public Property PreviewEnabled As Boolean


        Public Property OnlyDiff As Boolean
            Get
                Return _onlyDiff
            End Get
            Set(value As Boolean)
                If _onlyDiff = value Then Return
                Dim keepRow As Integer = TopRow
                _onlyDiff = value
                RebuildVisible()
                ScrollToRow(keepRow, False)
            End Set
        End Property

        ''' <summary>Đổi ngôn ngữ tô màu cho kết quả đang hiển thị (giữ nguyên vị trí cuộn và đoạn khác biệt hiện tại).</summary>
        Public Sub SetLanguage(lang As CodeLang)
            Language = lang
            If _rows IsNot Nothing Then
                _oldSt = CodeLexer.StatesOf(_rows, 0, Language)
                _newSt = CodeLexer.StatesOf(_rows, 1, Language)
                BuildScopes()
            End If
            Invalidate()
        End Sub

        ''' <summary>Bề rộng phần số dòng, theo số chữ số của dòng lớn nhất trong hai file (tối thiểu 2).</summary>
        Private ReadOnly Property NumW As Integer
            Get
                If _numW < 0 Then
                    Dim last As Integer = 0
                    If _rows IsNot Nothing Then
                        For Each r As DiffRow In _rows
                            last = Math.Max(last, Math.Max(r.OldNo, r.NewNo))
                        Next
                    End If
                    _numW = NumLeft + TextW(New String("0"c, Math.Max(2, last.ToString().Length))) + NumPad
                End If
                Return _numW
            End Get
        End Property

        Public Sub SetResult(res As DiffResult)
            _rows = res.Rows
            _numW = -1
            _oldSt = CodeLexer.StatesOf(_rows, 0, Language)
            _newSt = CodeLexer.StatesOf(_rows, 1, Language)
            BuildScopes()
            _hunks = res.Hunks
            _maxW = MeasureWidest()
            RebuildVisible()
            _hbar.Value = 0
            _hbar2.Value = 0
            _vbar.Value = 0
            _selSide = -1
            If _sText.Length > 0 Then RebuildHits(False)
            _cur = If(_hunks.Count > 0, 0, -1)
            If _cur >= 0 Then ScrollToRow(_hunks(0).First - 3, False)
            RaiseEvent CurrentChanged(Me, EventArgs.Empty)
        End Sub

        Private Sub RebuildVisible()
            _vis.Clear()
            ' Ẩn dòng giống nhau vẫn giữ ContextLines dòng giống nhau quanh mỗi dòng khác biệt (Cài đặt, tab Chung)
            Dim ctx As Integer = AppSettings.Current.ContextLines
            Dim near(_rows.Count) As Boolean
            _shown = near
            If _onlyDiff Then
                For i As Integer = 0 To _rows.Count - 1
                    If _rows(i).Kind = RowKind.Same Then Continue For
                    For k As Integer = Math.Max(0, i - ctx) To Math.Min(_rows.Count - 1, i + ctx)
                        near(k) = True
                    Next
                Next
            End If
            For i As Integer = 0 To _rows.Count - 1
                If Not _onlyDiff OrElse near(i) Then _vis.Add(i)
            Next
            UpdateBars()
            If _sText.Length > 0 Then RebuildHits(False)
            Invalidate()
        End Sub

        ' Chỉ đo vài dòng có vẻ dài nhất, đo hết file lớn sẽ chậm
        Private Function MeasureWidest() As Integer
            Dim lengths As New List(Of KeyValuePair(Of Integer, String))
            For Each r As DiffRow In _rows
                lengths.Add(New KeyValuePair(Of Integer, String)(Weight(r.OldText), r.OldText))
                lengths.Add(New KeyValuePair(Of Integer, String)(Weight(r.NewText), r.NewText))
            Next
            Dim widest As Integer = 0
            For Each kv As KeyValuePair(Of Integer, String) In lengths.OrderByDescending(Function(x) x.Key).Take(30)
                widest = Math.Max(widest, TextW(Disp(kv.Value)))
            Next
            Return widest
        End Function

        Private Shared Function Weight(s As String) As Integer
            Dim w As Integer = s.Length
            For Each c As Char In s
                If AscW(c) > 255 Then w += 1
            Next
            Return w
        End Function

        Private Shared Function Disp(s As String) As String
            Return s.Replace(vbTab, "    ")
        End Function

        Private Function TextW(s As String) As Integer
            If s.Length = 0 Then Return 0
            If _barW < 0 Then _barW = TextRenderer.MeasureText("|", _code, Size.Empty, TextFlags).Width
            Return TextRenderer.MeasureText(s & "|", _code, Size.Empty, TextFlags).Width - _barW
        End Function

#End Region

#Region "Cuộn và điều hướng"

        Private ReadOnly Property ContentHeight As Integer
            Get
                Return Math.Max(RowH, Height - 2 - _hbar.Height - HeaderH)
            End Get
        End Property

        Private ReadOnly Property PageRows As Integer
            Get
                Return Math.Max(1, ContentHeight \ RowH)
            End Get
        End Property

        Public ReadOnly Property PaneWidth As Integer
            Get
                Return Math.Max(60, (Width - 2 - _vbar.Width - Gap) \ 2)
            End Get
        End Property

        Private ReadOnly Property TextRegionWidth As Integer
            Get
                Return Math.Max(20, PaneWidth - NumW - IconW - 6)
            End Get
        End Property

        Private Sub UpdateBars()
            _vbar.SmallChange = 1
            _vbar.LargeChange = PageRows
            _vbar.Maximum = Math.Max(_vis.Count - 1, 0)
            _vbar.Enabled = _vis.Count > PageRows

            Dim span As Integer = Math.Max(_maxW + 12, TextRegionWidth)
            For Each hb As HScrollBar In New HScrollBar() {_hbar, _hbar2}
                hb.SmallChange = 40
                hb.LargeChange = TextRegionWidth
                hb.Maximum = span - 1
                hb.Enabled = _maxW + 12 > TextRegionWidth
            Next
        End Sub

        ' Thanh cuộn ngang của khung side (0 = Cũ, 1 = Mới)
        Private Function HBar(side As Integer) As HScrollBar
            Return If(side = 1, _hbar2, _hbar)
        End Function

        Protected Overrides Sub OnLayout(levent As LayoutEventArgs)
            MyBase.OnLayout(levent)
            Dim vw As Integer = _vbar.Width, hh As Integer = _hbar.Height
            _vbar.SetBounds(Width - 1 - vw, 1 + HeaderH, vw, Height - 2 - hh - HeaderH)
            _hbar.SetBounds(1, Height - 1 - hh, PaneWidth, hh)
            _hbar2.SetBounds(1 + PaneWidth + Gap, Height - 1 - hh, PaneWidth, hh)
            UpdateBars()
        End Sub

        Private Shared Function Clamp(bar As ScrollBar, v As Integer) As Integer
            Dim maxV As Integer = Math.Max(bar.Minimum, bar.Maximum - bar.LargeChange + 1)
            Return Math.Max(bar.Minimum, Math.Min(v, maxV))
        End Function

        ''' <summary>Chỉ số hàng ở đầu vùng nhìn thấy.</summary>
        Public ReadOnly Property TopRow As Integer
            Get
                If _vis.Count = 0 Then Return 0
                Return _vis(Math.Min(_vbar.Value, _vis.Count - 1))
            End Get
        End Property

        Public ReadOnly Property BottomRow As Integer
            Get
                If _vis.Count = 0 Then Return 0
                Return _vis(Math.Min(_vbar.Value + PageRows - 1, _vis.Count - 1))
            End Get
        End Property

        ''' <summary>Cuộn tới hàng (theo chỉ số hàng thật); nếu hàng đang bị ẩn thì lấy hàng hiện gần nhất phía sau.</summary>
        Public Sub ScrollToRow(row As Integer, center As Boolean)
            If _vis.Count = 0 Then Return
            Dim idx As Integer = _vis.BinarySearch(Math.Max(0, row))
            If idx < 0 Then idx = Not idx
            idx = Math.Min(idx, _vis.Count - 1)
            If center Then idx -= PageRows \ 2
            _vbar.Value = Clamp(_vbar, idx)
        End Sub

        Private Sub GoHunk(i As Integer)
            If _hunks.Count = 0 Then Return
            _cur = Math.Max(0, Math.Min(i, _hunks.Count - 1))
            ScrollToRow(_hunks(_cur).First - 3, False)
            Invalidate()
            RaiseEvent CurrentChanged(Me, EventArgs.Empty)
        End Sub

        Public Sub GoFirst()
            GoHunk(0)
        End Sub

        Public Sub GoLast()
            GoHunk(_hunks.Count - 1)
        End Sub

        Public Sub GoNext()
            GoHunk(_cur + 1)
        End Sub

        Public Sub GoPrev()
            GoHunk(Math.Max(0, _cur - 1))
        End Sub

        ''' <summary>Dùng cho NavBar: bấm vào một hàng thì cuộn tới đó, nếu hàng thuộc một đoạn khác biệt thì chọn đoạn đó.</summary>
        Public Sub GoToRow(row As Integer)
            For i As Integer = 0 To _hunks.Count - 1
                If row >= _hunks(i).First AndAlso row <= _hunks(i).Last Then
                    If _cur <> i Then
                        _cur = i
                        Invalidate()
                        RaiseEvent CurrentChanged(Me, EventArgs.Empty)
                    End If
                    Exit For
                End If
            Next
            ScrollToRow(row, True)
        End Sub

        Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
            ' Ctrl + cuộn: đổi cỡ chữ của cả hai khung
            If (ModifierKeys And Keys.Control) = Keys.Control Then
                ChangeFontSize(Math.Sign(e.Delta))
                MyBase.OnMouseWheel(e)
                Return
            End If
            Dim steps As Integer = -Math.Sign(e.Delta) * 3
            If (ModifierKeys And Keys.Shift) = Keys.Shift Then
                Dim wb As HScrollBar = HBar(Math.Max(0, PaneAt(e.X)))
                wb.Value = Clamp(wb, wb.Value + steps * 40)
            Else
                _vbar.Value = Clamp(_vbar, _vbar.Value + steps)
            End If
            MyBase.OnMouseWheel(e)
        End Sub

        Protected Overrides Sub OnMouseEnter(e As EventArgs)
            MyBase.OnMouseEnter(e)
            If Not Focused AndAlso FindForm() Is Form.ActiveForm Then Focus()
        End Sub

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            Focus()
            If StickyMouseDown(e) Then
                MyBase.OnMouseDown(e)
                Return
            End If
            Dim side As Integer = If(e.Y > HeaderH, PaneAt(e.X), -1)
            If side >= 0 AndAlso _vis.Count > 0 Then
                _lastSide = side
                If e.Button = MouseButtons.Right Then _menuRow = RowAt(e.Y)
                If e.Button = MouseButtons.Left Then
                    Dim row As Integer = RowAt(e.Y)
                    Dim col As Integer = ColAt(side, row, e.X)
                    _selSide = side
                    _aRow = row : _aCol = col : _bRow = row : _bCol = col
                    _dragging = True
                    Capture = True
                    Invalidate()
                End If
            End If
            MyBase.OnMouseDown(e)
        End Sub

        Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
            If StickyMouseMove(e) Then
                MyBase.OnMouseMove(e)
                Return
            End If
            If _dragging AndAlso _vis.Count > 0 Then
                If e.Y < 1 + HeaderH Then
                    _vbar.Value = Clamp(_vbar, _vbar.Value - 1)
                ElseIf e.Y > 1 + HeaderH + ContentHeight Then
                    _vbar.Value = Clamp(_vbar, _vbar.Value + 1)
                End If
                _bRow = RowAt(e.Y)
                _bCol = ColAt(_selSide, _bRow, e.X)
                Invalidate()
            Else
                Cursor = If(e.Y > HeaderH AndAlso PaneAt(e.X) >= 0, Cursors.IBeam, Cursors.Default)
            End If
            MyBase.OnMouseMove(e)
        End Sub

        Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
            If StickyMouseUp() Then
                MyBase.OnMouseUp(e)
                Return
            End If
            If _dragging Then
                _dragging = False
                Capture = False
                If _aRow = _bRow AndAlso _aCol = _bCol Then _selSide = -1
                Invalidate()
            End If
            MyBase.OnMouseUp(e)
        End Sub

        ' Nhấp đúp: chọn cả từ
        Protected Overrides Sub OnMouseDoubleClick(e As MouseEventArgs)
            If StickyDoubleClick(e) Then
                MyBase.OnMouseDoubleClick(e)
                Return
            End If
            Dim side As Integer = If(e.Y > HeaderH, PaneAt(e.X), -1)
            If e.Button = MouseButtons.Left AndAlso side >= 0 AndAlso _vis.Count > 0 Then
                Dim row As Integer = RowAt(e.Y)
                Dim line As String = LineOf(side, row)
                If line.Length > 0 Then
                    Dim c As Integer = Math.Min(ColAt(side, row, e.X), line.Length - 1)
                    Dim word As Boolean = IsWordChar(line(c))
                    Dim s As Integer = c, f As Integer = c + 1
                    While s > 0 AndAlso IsWordChar(line(s - 1)) = word
                        s -= 1
                    End While
                    While f < line.Length AndAlso IsWordChar(line(f)) = word
                        f += 1
                    End While
                    _selSide = side
                    _aRow = row : _aCol = s : _bRow = row : _bCol = f
                    Invalidate()
                End If
            End If
            MyBase.OnMouseDoubleClick(e)
        End Sub

        Private Shared Function IsWordChar(c As Char) As Boolean
            Return Char.IsLetterOrDigit(c) OrElse c = "_"c
        End Function

        Protected Overrides Function IsInputKey(keyData As Keys) As Boolean
            Select Case keyData And Keys.KeyCode
                Case Keys.Up, Keys.Down, Keys.PageUp, Keys.PageDown, Keys.Home, Keys.End, Keys.Left, Keys.Right
                    Return True
            End Select
            Return MyBase.IsInputKey(keyData)
        End Function

        Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
            If e.Control AndAlso e.KeyCode = Keys.C Then
                CopySelection()
                e.Handled = True
                Return
            ElseIf e.Control AndAlso e.KeyCode = Keys.A Then
                SelectAll(_lastSide)
                e.Handled = True
                Return
            End If
            Select Case e.KeyCode
                Case Keys.Up : _vbar.Value = Clamp(_vbar, _vbar.Value - 1)
                Case Keys.Down : _vbar.Value = Clamp(_vbar, _vbar.Value + 1)
                Case Keys.PageUp : _vbar.Value = Clamp(_vbar, _vbar.Value - PageRows)
                Case Keys.PageDown : _vbar.Value = Clamp(_vbar, _vbar.Value + PageRows)
                Case Keys.Home : _vbar.Value = 0
                Case Keys.End : _vbar.Value = Clamp(_vbar, Integer.MaxValue \ 2)
                Case Keys.Left : HBar(_lastSide).Value = Clamp(HBar(_lastSide), HBar(_lastSide).Value - 80)
                Case Keys.Right : HBar(_lastSide).Value = Clamp(HBar(_lastSide), HBar(_lastSide).Value + 80)
            End Select
            MyBase.OnKeyDown(e)
        End Sub

#End Region

#Region "Bôi chọn và copy"

        Private Function PaneAt(x As Integer) As Integer
            Dim pw As Integer = PaneWidth
            If x >= 1 AndAlso x < 1 + pw Then Return 0
            If x >= 1 + pw + Gap AndAlso x < 1 + 2 * pw + Gap Then Return 1
            Return -1
        End Function

        ''' <summary>Chỉ số hàng thật ở vị trí y, luôn nằm trong các hàng đang hiện.</summary>
        Private Function RowAt(y As Integer) As Integer
            Dim vi As Integer = _vbar.Value + Math.Max(0, (y - 1 - HeaderH)) \ RowH
            Return _vis(Math.Max(0, Math.Min(vi, _vis.Count - 1)))
        End Function

        Private Function LineOf(side As Integer, rowIdx As Integer) As String
            Dim r As DiffRow = _rows(rowIdx)
            Return Disp(If(side = 0, r.OldText, r.NewText))
        End Function

        Private Function IsPad(side As Integer, r As DiffRow) As Boolean
            Return (side = 0 AndAlso r.Kind = RowKind.Added) OrElse (side = 1 AndAlso r.Kind = RowKind.Deleted) OrElse (side = 0 AndAlso r.OldNo = 0) OrElse (side = 1 AndAlso r.NewNo = 0)
        End Function

        ''' <summary>Vị trí ký tự gần nhất với x trong dòng.</summary>
        Private Function ColAt(side As Integer, rowIdx As Integer, x As Integer) As Integer
            Dim line As String = LineOf(side, rowIdx)
            Dim paneX As Integer = If(side = 0, 1, 1 + PaneWidth + Gap)
            Dim rel As Integer = x - (paneX + NumW + IconW + 4) + HBar(side).Value
            If rel <= 0 OrElse line.Length = 0 Then Return 0
            Dim lo As Integer = 0, hi As Integer = line.Length
            While lo < hi
                Dim mid As Integer = (lo + hi + 1) \ 2
                If TextW(line.Substring(0, mid)) <= rel Then lo = mid Else hi = mid - 1
            End While
            If lo < line.Length Then
                Dim w0 As Integer = TextW(line.Substring(0, lo))
                Dim w1 As Integer = TextW(line.Substring(0, lo + 1))
                If rel - w0 > (w1 - w0) \ 2 Then lo += 1
            End If
            Return lo
        End Function

        Private Sub Ordered(ByRef r0 As Integer, ByRef c0 As Integer, ByRef r1 As Integer, ByRef c1 As Integer)
            If _aRow < _bRow OrElse (_aRow = _bRow AndAlso _aCol <= _bCol) Then
                r0 = _aRow : c0 = _aCol : r1 = _bRow : c1 = _bCol
            Else
                r0 = _bRow : c0 = _bCol : r1 = _aRow : c1 = _aCol
            End If
        End Sub

        Private Function SelectedText() As String
            If _stkSide >= 0 Then Return StickySelectedText()
            If _selSide < 0 OrElse _rows.Count = 0 Then Return ""
            Dim r0, c0, r1, c1 As Integer
            Ordered(r0, c0, r1, c1)
            Dim lines As New List(Of String)
            For i As Integer = r0 To Math.Min(r1, _rows.Count - 1)
                Dim r As DiffRow = _rows(i)
                If IsPad(_selSide, r) OrElse (_onlyDiff AndAlso i < _shown.Length AndAlso Not _shown(i)) Then Continue For
                Dim line As String = LineOf(_selSide, i)
                Dim cs As Integer = If(i = r0, Math.Min(c0, line.Length), 0)
                Dim ce As Integer = If(i = r1, Math.Min(c1, line.Length), line.Length)
                lines.Add(If(ce > cs, line.Substring(cs, ce - cs), ""))
            Next
            Return String.Join(vbCrLf, lines)
        End Function

        Public Sub CopySelection()
            Dim s As String = SelectedText()
            If s.Length = 0 Then Return
            Try
                Clipboard.SetText(s)
            Catch ex As System.Runtime.InteropServices.ExternalException
                ' Clipboard đang bị chương trình khác giữ, bỏ qua lần này
            End Try
        End Sub

        Public Sub SelectAll(side As Integer)
            If _rows.Count = 0 Then Return
            _stkSide = -1
            _selSide = side
            _aRow = 0 : _aCol = 0
            _bRow = _rows.Count - 1
            _bCol = LineOf(side, _bRow).Length
            Invalidate()
        End Sub

        Private Sub DrawSelection(g As Graphics, rowIdx As Integer, row As DiffRow, side As Integer, x As Integer, w As Integer, y As Integer)
            If _selSide <> side OrElse IsPad(side, row) Then Return
            Dim r0, c0, r1, c1 As Integer
            Ordered(r0, c0, r1, c1)
            If rowIdx < r0 OrElse rowIdx > r1 Then Return
            Dim line As String = LineOf(side, rowIdx)
            Dim cs As Integer = If(rowIdx = r0, Math.Min(c0, line.Length), 0)
            Dim ce As Integer = If(rowIdx = r1, Math.Min(c1, line.Length), line.Length)
            Dim tx As Integer = x + NumW + IconW + 4 - HBar(side).Value
            Dim x1 As Integer = tx + TextW(line.Substring(0, cs))
            Dim x2 As Integer = tx + TextW(line.Substring(0, ce))
            If rowIdx < r1 Then x2 += 6
            If x2 <= x1 Then Return
            Dim state As Drawing2D.GraphicsState = g.Save()
            g.SetClip(New Rectangle(x + NumW + IconW, y, w - NumW - IconW, RowH), Drawing2D.CombineMode.Intersect)
            Using b As New SolidBrush(Color.FromArgb(If(Palette.IsDark, 110, 90), 51, 144, 255))
                g.FillRectangle(b, x1, y, x2 - x1, RowH)
            End Using
            g.Restore(state)
        End Sub

#End Region

#Region "Tìm kiếm"

        Private Structure Hit
            Public Row As Integer
            Public Side As Integer
            Public Start As Integer
            Public Length As Integer
        End Structure

        Private ReadOnly _hits As New List(Of Hit)
        Private ReadOnly _hitMap As New Dictionary(Of Integer, List(Of Integer))
        Private _hitCur As Integer = -1
        Private _sText As String = ""
        Private _sCase As Boolean
        Private _sWhole As Boolean
        Private _sSide As Integer

        Public Event SearchChanged As EventHandler

        ''' <summary>Duyệt các kết quả tìm kiếm: (chỉ số hàng, bên 0 = Cũ / 1 = Mới, là kết quả hiện tại). Dùng cho NavBar.</summary>
        Public Sub ForEachHit(action As Action(Of Integer, Integer, Boolean))
            For i As Integer = 0 To _hits.Count - 1
                action(_hits(i).Row, _hits(i).Side, i = _hitCur)
            Next
        End Sub

        Public ReadOnly Property HitCount As Integer
            Get
                Return _hits.Count
            End Get
        End Property

        Public ReadOnly Property HitIndex As Integer
            Get
                Return _hitCur
            End Get
        End Property

        ''' <summary>Chữ đang bôi đen trong khung code (rỗng nếu không có).</summary>
        Public Function GetSelectedText() As String
            Return SelectedText()
        End Function

        ''' <summary>Tìm text trong khung Cũ/Mới; side: 0 = cả hai, 1 = Cũ, 2 = Mới. Kết quả được tô và cuộn tới kết quả đầu tiên từ vị trí đang xem.</summary>
        Public Sub SetSearch(text As String, matchCase As Boolean, wholeWord As Boolean, side As Integer)
            _sText = If(text, "")
            _sCase = matchCase
            _sWhole = wholeWord
            _sSide = side
            RebuildHits(True)
        End Sub

        Public Sub ClearSearch()
            _sText = ""
            RebuildHits(False)
        End Sub

        Private Sub RebuildHits(jump As Boolean)
            _hits.Clear()
            _hitMap.Clear()
            _hitCur = -1
            If _sText.Length > 0 Then
                Dim cmp As StringComparison = If(_sCase, StringComparison.Ordinal, StringComparison.OrdinalIgnoreCase)
                For Each rowIdx As Integer In _vis
                    Dim r As DiffRow = _rows(rowIdx)
                    For side As Integer = 0 To 1
                        If (_sSide = 1 AndAlso side = 1) OrElse (_sSide = 2 AndAlso side = 0) Then Continue For
                        If IsPad(side, r) Then Continue For
                        Dim line As String = Disp(If(side = 0, r.OldText, r.NewText))
                        Dim p As Integer = line.IndexOf(_sText, 0, cmp)
                        Do While p >= 0
                            Dim ok As Boolean = True
                            If _sWhole Then
                                If p > 0 AndAlso IsWordChar(line(p - 1)) Then ok = False
                                Dim e As Integer = p + _sText.Length
                                If e < line.Length AndAlso IsWordChar(line(e)) Then ok = False
                            End If
                            If ok Then
                                Dim key As Integer = rowIdx * 2 + side
                                Dim lst As List(Of Integer) = Nothing
                                If Not _hitMap.TryGetValue(key, lst) Then
                                    lst = New List(Of Integer)()
                                    _hitMap(key) = lst
                                End If
                                lst.Add(_hits.Count)
                                _hits.Add(New Hit With {.Row = rowIdx, .Side = side, .Start = p, .Length = _sText.Length})
                            End If
                            p = line.IndexOf(_sText, p + _sText.Length, cmp)
                        Loop
                    Next
                Next
                If _hits.Count > 0 Then
                    _hitCur = 0
                    If jump Then
                        Dim top As Integer = TopRow
                        For i As Integer = 0 To _hits.Count - 1
                            If _hits(i).Row >= top Then
                                _hitCur = i
                                Exit For
                            End If
                        Next
                        RevealHit()
                    End If
                End If
            End If
            Invalidate()
            RaiseEvent SearchChanged(Me, EventArgs.Empty)
        End Sub

        ''' <summary>Sang kết quả sau (delta = 1) hoặc trước (-1); wrap cho phép quay vòng. Trả về False nếu không đi được.</summary>
        Public Function MoveHit(delta As Integer, wrap As Boolean) As Boolean
            If _hits.Count = 0 Then Return False
            Dim n As Integer
            If _hitCur < 0 Then
                n = If(delta > 0, 0, _hits.Count - 1)
            Else
                n = _hitCur + delta
                If n >= _hits.Count Then
                    If Not wrap Then Return False
                    n = 0
                ElseIf n < 0 Then
                    If Not wrap Then Return False
                    n = _hits.Count - 1
                End If
            End If
            _hitCur = n
            RevealHit()
            Invalidate()
            RaiseEvent SearchChanged(Me, EventArgs.Empty)
            Return True
        End Function

        Private Sub RevealHit()
            If _hitCur < 0 OrElse _hitCur >= _hits.Count Then Return
            Dim h As Hit = _hits(_hitCur)
            Dim idx As Integer = _vis.BinarySearch(h.Row)
            If idx < 0 Then Return
            ' idx = đầu khung cũng cuộn tiếp vì dòng đầu khung có thể bị dòng dính che
            If idx <= _vbar.Value OrElse idx > _vbar.Value + PageRows - 1 Then _vbar.Value = Clamp(_vbar, idx - PageRows \ 2)
            Dim r As DiffRow = _rows(h.Row)
            Dim line As String = Disp(If(h.Side = 0, r.OldText, r.NewText))
            Dim x0 As Integer = TextW(line.Substring(0, h.Start))
            Dim x1 As Integer = TextW(line.Substring(0, Math.Min(line.Length, h.Start + h.Length)))
            Dim hb As HScrollBar = HBar(h.Side)
            If x0 < hb.Value OrElse x1 > hb.Value + TextRegionWidth - 8 Then hb.Value = Clamp(hb, Math.Max(0, x0 - 60))
        End Sub

#End Region

#Region "Vẽ"

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.Clear(_bg)
            Dim pw As Integer = PaneWidth
            Dim rightX As Integer = 1 + pw + Gap

            Using b As New SolidBrush(GutterBack)
                g.FillRectangle(b, 1 + pw, 1, Gap, ContentHeight + HeaderH)
            End Using

            Dim top As Integer = Math.Min(_vbar.Value, Math.Max(_vis.Count - 1, 0))
            Dim count As Integer = Math.Min(_vis.Count - top, ContentHeight \ RowH + 1)
            Dim hasCur As Boolean = _cur >= 0 AndAlso _cur < _hunks.Count
            DrawHeader(g, 0, 1, pw, _oldInfo)
            DrawHeader(g, 1, rightX, pw, _newInfo)
            g.SetClip(New Rectangle(1, 1 + HeaderH, Width - 2 - _vbar.Width, ContentHeight))

            For i As Integer = 0 To count - 1
                Dim rowIdx As Integer = _vis(top + i)
                Dim row As DiffRow = _rows(rowIdx)
                Dim y As Integer = 1 + HeaderH + i * RowH
                Dim isCur As Boolean = hasCur AndAlso rowIdx >= _hunks(_cur).First AndAlso rowIdx <= _hunks(_cur).Last
                DrawPane(g, row, 0, 1, pw, y, isCur, rowIdx)
                DrawPane(g, row, 1, rightX, pw, y, isCur, rowIdx)
                DrawSelection(g, rowIdx, row, 0, 1, pw, y)
                DrawSelection(g, rowIdx, row, 1, rightX, pw, y)
                ' Chế độ chỉ hiện dòng khác: vạch ngăn giữa các đoạn không liền nhau
                If _onlyDiff AndAlso top + i > 0 AndAlso _vis(top + i - 1) <> rowIdx - 1 Then
                    Using p As New Pen(Color.FromArgb(150, 154, 163, 175))
                        p.DashStyle = Drawing2D.DashStyle.Dash
                        g.DrawLine(p, 1, y, 1 + pw, y)
                        g.DrawLine(p, rightX, y, rightX + pw, y)
                    End Using
                End If
            Next
            DrawSticky(g, 0)
            DrawSticky(g, 1)
            g.ResetClip()

            Using p As New Pen(Palette.Line)
                g.DrawRectangle(p, 0, 0, Width - 1, Height - 1)
            End Using
        End Sub

        Private Sub DrawHeader(g As Graphics, side As Integer, x As Integer, w As Integer, info As String)
            Using b As New SolidBrush(Palette.CodeGutter)
                g.FillRectangle(b, x, 1, w, HeaderH)
            End Using
            Using p As New Pen(Palette.Line)
                g.DrawLine(p, x, HeaderH, x + w, HeaderH)
            End Using
            TextRenderer.DrawText(g, info, _info, New Rectangle(x + 8, 1, w - 12, HeaderH - 1), Palette.Muted,
                                  TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis)
        End Sub

        ''' <summary>Vẽ một dòng theo từng đoạn màu; vị trí mỗi đoạn tính từ độ rộng phần đứng trước nên khớp với bôi chọn.</summary>
        Private Function StateAt(row As DiffRow, side As Integer) As LexState
            Dim st As LexState
            Dim d As Dictionary(Of Integer, LexState) = If(side = 0, _oldSt, _newSt)
            Dim no As Integer = If(side = 0, row.OldNo, row.NewNo)
            If d IsNot Nothing Then d.TryGetValue(no, st)
            Return st
        End Function

        Private Sub DrawColored(g As Graphics, line As String, tx As Integer, y As Integer, st As LexState)
            Dim cursor As Integer = 0
            For Each sp As TokenSpan In CodeLexer.Tokenize(line, Language, st)
                If sp.Start > cursor Then DrawRun(g, line, cursor, sp.Start - cursor, TokenKind.Normal, tx, y)
                DrawRun(g, line, sp.Start, sp.Length, sp.Kind, tx, y)
                cursor = sp.Start + sp.Length
            Next
            If cursor < line.Length Then DrawRun(g, line, cursor, line.Length - cursor, TokenKind.Normal, tx, y)
        End Sub

        Private Sub DrawRun(g As Graphics, line As String, start As Integer, length As Integer, kind As TokenKind, tx As Integer, y As Integer)
            Dim st As TokenStyle = _styles(kind)
            Dim x0 As Integer = TextW(line.Substring(0, start))
            Dim w As Integer = TextW(line.Substring(0, start + length)) - x0
            Dim txt As String = line.Substring(start, length)
            If Not String.IsNullOrEmpty(st.Back) Then
                Using b As New SolidBrush(AppSettings.ParseColor(st.Back, _bg))
                    g.FillRectangle(b, tx + x0, y, w, RowH)
                End Using
            End If
            Dim fore As Color = AppSettings.ParseColor(st.Fore, Color.Black)
            Dim rect As New Rectangle(tx + x0, y, w + 40, RowH)
            If Not (st.Bold OrElse st.Italic) Then
                TextRenderer.DrawText(g, txt, _code, rect, fore, TextFlags)
            Else
                Dim fs As FontStyle = FontStyle.Regular
                If st.Bold Then fs = fs Or FontStyle.Bold
                If st.Italic Then fs = fs Or FontStyle.Italic
                Using f As New Font(_code, fs)
                    TextRenderer.DrawText(g, txt, f, rect, fore, TextFlags)
                End Using
            End If
        End Sub

        Private Sub DrawPane(g As Graphics, row As DiffRow, side As Integer, x As Integer, w As Integer, y As Integer, isCur As Boolean, rowIdx As Integer)
            Dim kind As RowKind = row.Kind
            Dim pad As Boolean = (side = 0 AndAlso kind = RowKind.Added) OrElse (side = 1 AndAlso kind = RowKind.Deleted) OrElse
                                 (side = 0 AndAlso row.OldNo = 0) OrElse (side = 1 AndAlso row.NewNo = 0)
            Dim back As Color = _bg
            Select Case kind
                Case RowKind.Modified : back = DiffColors.ModBack
                Case RowKind.Added : back = DiffColors.AddBack
                Case RowKind.Deleted : back = DiffColors.DelBack
                Case RowKind.Moved : back = DiffColors.MovBack
            End Select
            If pad Then back = DiffColors.PadBack

            Using b As New SolidBrush(back)
                g.FillRectangle(b, x, y, w, RowH)
            End Using

            If Not pad Then
                If kind = RowKind.Same Then
                    Using b As New SolidBrush(NumBack)
                        g.FillRectangle(b, x, y, NumW + IconW, RowH)
                    End Using
                End If

                Dim no As Integer = If(side = 0, row.OldNo, row.NewNo)
                TextRenderer.DrawText(g, no.ToString(), _code, New Rectangle(x, y, NumW - NumPad, RowH), Palette.Muted,
                                      TextFormatFlags.Right Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine)

                Dim glyph As String = "", gc As Color = Palette.Muted
                Select Case kind
                    Case RowKind.Modified : glyph = DiffColors.IconMod : gc = DiffColors.ModIcon
                    Case RowKind.Added : glyph = DiffColors.IconAdd : gc = DiffColors.AddIcon
                    Case RowKind.Deleted : glyph = DiffColors.IconDel : gc = DiffColors.DelIcon
                    Case RowKind.Moved : glyph = DiffColors.IconMov : gc = DiffColors.MovIcon
                End Select
                If glyph.Length > 0 Then DiffGlyph.Draw(g, glyph, New Rectangle(x + NumW, y, IconW, RowH), gc, RowH - 2, 2.2F)

                Dim textRect As New Rectangle(x + NumW + IconW, y, w - NumW - IconW, RowH)
                Dim state As Drawing2D.GraphicsState = g.Save()
                g.SetClip(textRect, Drawing2D.CombineMode.Intersect)
                Dim tx As Integer = textRect.X + 4 - HBar(side).Value
                Dim segs As List(Of DiffSegment) = If(side = 0, row.OldSegs, row.NewSegs)
                Dim text As String = If(side = 0, row.OldText, row.NewText)
                If kind = RowKind.Modified AndAlso segs IsNot Nothing Then
                    Dim done As String = ""
                    For Each s As DiffSegment In segs
                        Dim d As String = Disp(s.Text)
                        Dim x0 As Integer = TextW(done)
                        done &= d
                        If s.Changed Then
                            Using b As New SolidBrush(DiffColors.ModInner)
                                g.FillRectangle(b, tx + x0, y, TextW(done) - x0, RowH)
                            End Using
                        End If
                    Next
                End If
                Dim hitList As List(Of Integer) = Nothing
                If _hits.Count > 0 AndAlso _hitMap.TryGetValue(rowIdx * 2 + side, hitList) Then
                    Dim dl As String = Disp(text)
                    For Each hi As Integer In hitList
                        Dim hx0 As Integer = TextW(dl.Substring(0, _hits(hi).Start))
                        Dim hx1 As Integer = TextW(dl.Substring(0, _hits(hi).Start + _hits(hi).Length))
                        Using b As New SolidBrush(If(hi = _hitCur, DiffColors.HitCurBack, DiffColors.HitBack))
                            g.FillRectangle(b, tx + hx0, y, Math.Max(2, hx1 - hx0), RowH)
                        End Using
                        If Palette.IsDark AndAlso hi = _hitCur Then
                            Using p As New Pen(DiffColors.HitCurBorder, 2.0F)
                                g.DrawRectangle(p, tx + hx0, y + 1, Math.Max(2, hx1 - hx0) - 1, RowH - 2)
                            End Using
                        End If
                    Next
                End If
                If text.Length > 0 Then DrawColored(g, Disp(text), tx, y, StateAt(row, side))
                g.Restore(state)
            End If

            If isCur Then
                Using b As New SolidBrush(Palette.Dark)
                    g.FillRectangle(b, x, y, 3, RowH)
                End Using
            End If
        End Sub

#End Region

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                _code.Dispose()
                _icon.Dispose()
                _info.Dispose()
                _menu.Dispose()
                StickyDispose()
            End If
            MyBase.Dispose(disposing)
        End Sub
    End Class

    ''' <summary>Bản đồ hai cột của toàn bộ file; bấm hoặc kéo để tới đoạn khác biệt.</summary>
    Friend Class DiffNavBar
        Inherits Control

        Private Const CaptionH As Integer = 44
        Private Shared ReadOnly PadMap As Color = ColorTranslator.FromHtml(If(Palette.IsDark, "#3A4245", "#D0D0D0"))
        Private ReadOnly _view As DiffView

        Public Sub New(view As DiffView)
            _view = view
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            BackColor = Palette.Surface
            Width = 100
            AddHandler _view.ViewScrolled, Sub() Invalidate()
            AddHandler _view.CurrentChanged, Sub() Invalidate()
            AddHandler _view.SearchChanged, Sub() Invalidate()
        End Sub

        Private Function MapRect() As Rectangle
            Return New Rectangle(8, CaptionH, Width - 16, Math.Max(10, Height - CaptionH - 8))
        End Function

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.Clear(Palette.Surface)
            Using f As New Font(Loc.FontName, 9.0F)
                TextRenderer.DrawText(g, "Compare", f, New Point(8, 8), Palette.Ink)
                TextRenderer.DrawText(g, "NavBar", f, New Point(8, 24), Palette.Ink)
            End Using

            Dim m As Rectangle = MapRect()
            Dim colW As Integer = (m.Width - 6) \ 2
            Dim n As Integer = _view.Rows.Count
            Using b As New SolidBrush(Palette.MapBack)
                g.FillRectangle(b, m.X, m.Y, colW, m.Height)
                g.FillRectangle(b, m.X + colW + 6, m.Y, colW, m.Height)
            End Using

            If n > 0 Then
                Dim rows As List(Of DiffRow) = _view.Rows
                For i As Integer = 0 To n - 1
                    Dim k As RowKind = rows(i).Kind
                    If k = RowKind.Same Then Continue For
                    Dim y0 As Integer = m.Y + CInt(CLng(i) * m.Height \ n)
                    Dim y1 As Integer = m.Y + CInt(CLng(i + 1) * m.Height \ n)
                    Dim h As Integer = Math.Max(1, y1 - y0)
                    Dim left As Color, right As Color
                    Select Case k
                        Case RowKind.Modified : left = ColorTranslator.FromHtml(If(Palette.IsDark, "#3D6FA8", "#9CCBF7")) : right = left
                        Case RowKind.Moved
                            Dim mv As Color = ColorTranslator.FromHtml(If(Palette.IsDark, "#7C5FB8", "#C8A9F0"))
                            left = If(rows(i).OldNo > 0, mv, PadMap) : right = If(rows(i).NewNo > 0, mv, PadMap)
                        Case RowKind.Added : left = PadMap : right = ColorTranslator.FromHtml(If(Palette.IsDark, "#3D8A56", "#9ADB9A"))
                        Case Else : left = ColorTranslator.FromHtml(If(Palette.IsDark, "#A84A50", "#F4A9A9")) : right = PadMap
                    End Select
                    Using b As New SolidBrush(left)
                        g.FillRectangle(b, m.X, y0, colW, h)
                    End Using
                    Using b As New SolidBrush(right)
                        g.FillRectangle(b, m.X + colW + 6, y0, colW, h)
                    End Using
                Next

                Dim hitBack As Color = ColorTranslator.FromHtml("#FFD43B")
                Dim hitCur As Color = ColorTranslator.FromHtml("#FF9F1C")
                Dim colWidth As Integer = colW
                Dim mm As Rectangle = m
                _view.ForEachHit(Sub(rowIdx As Integer, side As Integer, isCurHit As Boolean)
                                     Dim hy As Integer = mm.Y + CInt(CLng(rowIdx) * mm.Height \ n)
                                     Dim hh As Integer = If(isCurHit, 4, 3)
                                     Dim hx As Integer = mm.X + If(side = 0, 0, colWidth + 6)
                                     Using b As New SolidBrush(If(isCurHit, hitCur, hitBack))
                                         g.FillRectangle(b, hx, hy, colWidth, hh)
                                     End Using
                                 End Sub)

                Dim vy0 As Integer = m.Y + CInt(CLng(_view.TopRow) * m.Height \ n)
                Dim vy1 As Integer = m.Y + CInt(CLng(_view.BottomRow + 1) * m.Height \ n)
                Dim vr As New Rectangle(m.X - 3, vy0, m.Width + 6, Math.Max(4, vy1 - vy0))
                Using b As New SolidBrush(Color.FromArgb(40, 20, 61, 54))
                    g.FillRectangle(b, vr)
                End Using
                Using p As New Pen(Palette.Dark)
                    g.DrawRectangle(p, vr.X, vr.Y, vr.Width - 1, vr.Height - 1)
                End Using
            End If

            Using p As New Pen(Palette.Line)
                g.DrawRectangle(p, 0, 0, Width - 1, Height - 1)
            End Using
        End Sub

        Private Sub JumpTo(y As Integer)
            Dim n As Integer = _view.Rows.Count
            If n = 0 Then Return
            Dim m As Rectangle = MapRect()
            Dim row As Integer = CInt(CLng(y - m.Y) * n \ m.Height)
            _view.GoToRow(Math.Max(0, Math.Min(row, n - 1)))
        End Sub

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            MyBase.OnMouseDown(e)
            If e.Button = MouseButtons.Left Then JumpTo(e.Y)
        End Sub

        Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
            MyBase.OnMouseMove(e)
            If e.Button = MouseButtons.Left Then JumpTo(e.Y)
        End Sub
    End Class

    ''' <summary>Ô màu nhỏ kèm chữ ở thanh dưới, ví dụ "Đã sửa: 4 dòng".</summary>
    Friend Class LegendItem
        Inherits Control

        Private ReadOnly _glyph As String
        Private ReadOnly _fill As Color
        Private ReadOnly _edge As Color
        Private ReadOnly _label As String
        Private _count As Integer

        Public Sub New(glyph As String, fill As Color, edge As Color, label As String)
            _glyph = glyph : _fill = fill : _edge = edge : _label = label
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.SupportsTransparentBackColor, True)
            BackColor = Color.Transparent
            Margin = New Padding(0, 0, 22, 0)
            Height = 20
            Count = 0
        End Sub

        ' Màu chữ khi ghi chú chỉ gồm ký hiệu và tên (không ô vuông, không số dòng)
        Private _plainInk As Color = Color.Empty

        Public Sub ShowPlain(ink As Color)
            _plainInk = ink
            Text = Loc.T(_label)
            Height = 18
            Using f As New Font(Loc.FontName, 9.75F)
                Width = 18 + TextRenderer.MeasureText(Text, f, Size.Empty, TextFormatFlags.NoPadding).Width + 2
            End Using
            Invalidate()
        End Sub

        Public Property Count As Integer
            Get
                Return _count
            End Get
            Set(value As Integer)
                _count = value
                Text = If(Loc.IsJa, Loc.T(_label) & "：" & value & " 行", _label & ": " & value & " dòng")
                Using f As New Font(Loc.FontName, 9.75F)
                    Width = 30 + TextRenderer.MeasureText(Text, f, Size.Empty, TextFormatFlags.NoPadding).Width + 4
                End Using
                Invalidate()
            End Set
        End Property

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            If Not _plainInk.IsEmpty Then
                DiffGlyph.Draw(g, _glyph, New Rectangle(0, Height - 15, 14, 14), _plainInk, 14, 1.6F)
                Using f As New Font(Loc.FontName, 9.75F)
                    TextRenderer.DrawText(g, Text, f, New Rectangle(18, 0, Width - 18, Height), _plainInk,
                                          TextFormatFlags.Left Or TextFormatFlags.Bottom Or TextFormatFlags.NoPadding)
                End Using
                Return
            End If
            Using b As New SolidBrush(_fill)
                g.FillRectangle(b, 0, 0, 20, 20)
            End Using
            Using p As New Pen(_edge)
                g.DrawRectangle(p, 0, 0, 19, 19)
            End Using
            DiffGlyph.Draw(g, _glyph, New Rectangle(0, 0, 20, 20), _edge, 18, 2.0F)
            Using f As New Font(Loc.FontName, 9.75F)
                TextRenderer.DrawText(g, Text, f, New Rectangle(28, 0, Width - 28, Height), Palette.Muted,
                                      TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
            End Using
        End Sub
    End Class

    ''' <summary>Vẽ ký hiệu ≠ + − ⇄ bằng nét vector (font Segoe UI Symbol không có nét đậm thật nên chữ đậm rất mảnh). Độ dày nét (px) truyền vào penPx, không phụ thuộc cỡ ký hiệu.</summary>
    Friend NotInheritable Class DiffGlyph
        Private Sub New()
        End Sub

        Public Shared Sub Draw(g As Graphics, glyph As String, bounds As Rectangle, color As Color, size As Integer, penPx As Single)
            Dim s As Single = size / 20.0F
            Dim ox As Single = bounds.X + (bounds.Width - size) / 2.0F
            Dim oy As Single = bounds.Y + (bounds.Height - size) / 2.0F
            Dim mode As Drawing2D.SmoothingMode = g.SmoothingMode
            g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias
            Using p As New Pen(color, penPx)
                p.StartCap = Drawing2D.LineCap.Round : p.EndCap = Drawing2D.LineCap.Round : p.LineJoin = Drawing2D.LineJoin.Round
                Dim L = Sub(x1 As Single, y1 As Single, x2 As Single, y2 As Single)
                            g.DrawLine(p, ox + x1 * s, oy + y1 * s, ox + x2 * s, oy + y2 * s)
                        End Sub
                Select Case glyph
                    Case "≠"
                        L(5.5F, 7.5F, 14.5F, 7.5F) : L(5.5F, 12.5F, 14.5F, 12.5F) : L(12, 4.5F, 8, 15.5F)
                    Case "+"
                        L(10, 4.5F, 10, 15.5F) : L(4.5F, 10, 15.5F, 10)
                    Case "−"
                        L(4.5F, 10, 15.5F, 10)
                    Case "⇄"
                        L(4.5F, 7, 15, 7) : L(12, 4, 15.2F, 7) : L(15.2F, 7, 12, 10)
                        L(15.5F, 13, 5, 13) : L(8, 10, 4.8F, 13) : L(4.8F, 13, 8, 16)
                End Select
            End Using
            g.SmoothingMode = mode
        End Sub
    End Class
End Namespace
