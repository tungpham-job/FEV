Imports System.Drawing
Imports System.Windows.Forms
Imports VbaSync.Core

Namespace Controls

    Friend Module DiffColors
        Public ReadOnly ModBack As Color = ColorTranslator.FromHtml("#CCE5FF")
        Public ReadOnly ModInner As Color = ColorTranslator.FromHtml("#8CC4F5")
        Public ReadOnly AddBack As Color = ColorTranslator.FromHtml("#D8FBD8")
        Public ReadOnly DelBack As Color = ColorTranslator.FromHtml("#FFD9D9")
        Public ReadOnly PadBack As Color = ColorTranslator.FromHtml("#E0E0E0")
        Public ReadOnly ModIcon As Color = ColorTranslator.FromHtml("#1565C0")
        Public ReadOnly AddIcon As Color = ColorTranslator.FromHtml("#2E7D32")
        Public ReadOnly DelIcon As Color = ColorTranslator.FromHtml("#C62828")
        Public Const IconMod As String = "⇕"
        Public Const IconAdd As String = "✚"
        Public Const IconDel As String = "▬"
    End Module

    ''' <summary>Hai khung code cạnh nhau, vẽ tay: số dòng, icon, dòng đệm, cuộn chung.</summary>
    Friend Class DiffView
        Inherits Control

        Private Const HeaderH As Integer = 24
        Private Const NumW As Integer = 46
        Private Const IconW As Integer = 26
        Private Const Gap As Integer = 6

        Private Shared ReadOnly GutterBack As Color = ColorTranslator.FromHtml("#C9D0DA")
        Private Shared ReadOnly NumBack As Color = ColorTranslator.FromHtml("#F6F7F9")
        Private Shared ReadOnly TextFlags As TextFormatFlags =
            TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or
            TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine

        Private ReadOnly _vbar As New VScrollBar()
        Private ReadOnly _hbar As New HScrollBar()
        Private _fontSize As Single = 10.0F
        Private _code As New Font("Consolas", 10.0F)
        Private _icon As New Font("Segoe UI Symbol", 8.5F)
        Private ReadOnly _info As New Font("Arial", 9.0F)
        Private _oldInfo As String = ""
        Private _newInfo As String = ""
        Private _rows As List(Of DiffRow) = New List(Of DiffRow)
        Private _hunks As List(Of DiffHunk) = New List(Of DiffHunk)
        Private ReadOnly _vis As New List(Of Integer)
        Private _onlyDiff As Boolean
        Private _cur As Integer = -1
        Private _maxW As Integer
        Private _barW As Integer = -1

        Public Event CurrentChanged As EventHandler
        Public Event ViewScrolled As EventHandler

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or ControlStyles.Selectable, True)
            BackColor = Color.White
            TabStop = True
            Controls.Add(_vbar)
            Controls.Add(_hbar)
            AddHandler _vbar.ValueChanged, Sub() OnScrolled()
            AddHandler _hbar.ValueChanged, Sub() OnScrolled()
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
            _code = New Font("Consolas", size)
            _icon = New Font("Segoe UI Symbol", size * 0.85F)
            _barW = -1
            _maxW = MeasureWidest()
            UpdateBars()
            ScrollToRow(keepRow, False)
            Invalidate()
        End Sub

        Public ReadOnly Property Rows As List(Of DiffRow)
            Get
                Return _rows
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

        Public Sub SetResult(res As DiffResult)
            _rows = res.Rows
            _hunks = res.Hunks
            _maxW = MeasureWidest()
            RebuildVisible()
            _hbar.Value = 0
            _vbar.Value = 0
            _cur = If(_hunks.Count > 0, 0, -1)
            If _cur >= 0 Then ScrollToRow(_hunks(0).First - 3, False)
            RaiseEvent CurrentChanged(Me, EventArgs.Empty)
        End Sub

        Private Sub RebuildVisible()
            _vis.Clear()
            For i As Integer = 0 To _rows.Count - 1
                If Not _onlyDiff OrElse _rows(i).Kind <> RowKind.Same Then _vis.Add(i)
            Next
            UpdateBars()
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

        Private ReadOnly Property PaneWidth As Integer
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
            _hbar.SmallChange = 40
            _hbar.LargeChange = TextRegionWidth
            _hbar.Maximum = span - 1
            _hbar.Enabled = _maxW + 12 > TextRegionWidth
        End Sub

        Protected Overrides Sub OnLayout(levent As LayoutEventArgs)
            MyBase.OnLayout(levent)
            Dim vw As Integer = _vbar.Width, hh As Integer = _hbar.Height
            _vbar.SetBounds(Width - 1 - vw, 1 + HeaderH, vw, Height - 2 - hh - HeaderH)
            _hbar.SetBounds(1, Height - 1 - hh, Width - 2 - vw, hh)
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
                _hbar.Value = Clamp(_hbar, _hbar.Value + steps * 40)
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
            MyBase.OnMouseDown(e)
        End Sub

        Protected Overrides Function IsInputKey(keyData As Keys) As Boolean
            Select Case keyData And Keys.KeyCode
                Case Keys.Up, Keys.Down, Keys.PageUp, Keys.PageDown, Keys.Home, Keys.End, Keys.Left, Keys.Right
                    Return True
            End Select
            Return MyBase.IsInputKey(keyData)
        End Function

        Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
            Select Case e.KeyCode
                Case Keys.Up : _vbar.Value = Clamp(_vbar, _vbar.Value - 1)
                Case Keys.Down : _vbar.Value = Clamp(_vbar, _vbar.Value + 1)
                Case Keys.PageUp : _vbar.Value = Clamp(_vbar, _vbar.Value - PageRows)
                Case Keys.PageDown : _vbar.Value = Clamp(_vbar, _vbar.Value + PageRows)
                Case Keys.Home : _vbar.Value = 0
                Case Keys.End : _vbar.Value = Clamp(_vbar, Integer.MaxValue \ 2)
                Case Keys.Left : _hbar.Value = Clamp(_hbar, _hbar.Value - 80)
                Case Keys.Right : _hbar.Value = Clamp(_hbar, _hbar.Value + 80)
            End Select
            MyBase.OnKeyDown(e)
        End Sub

#End Region

#Region "Vẽ"

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.Clear(Color.White)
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
                DrawPane(g, row, 0, 1, pw, y, isCur)
                DrawPane(g, row, 1, rightX, pw, y, isCur)
                ' Chế độ chỉ hiện dòng khác: vạch ngăn giữa các đoạn không liền nhau
                If _onlyDiff AndAlso top + i > 0 AndAlso _vis(top + i - 1) <> rowIdx - 1 Then
                    Using p As New Pen(Color.FromArgb(150, 154, 163, 175))
                        p.DashStyle = Drawing2D.DashStyle.Dash
                        g.DrawLine(p, 1, y, 1 + pw, y)
                        g.DrawLine(p, rightX, y, rightX + pw, y)
                    End Using
                End If
            Next
            g.ResetClip()

            Using p As New Pen(Palette.Line)
                g.DrawRectangle(p, 0, 0, Width - 1, Height - 1)
            End Using
        End Sub

        Private Sub DrawHeader(g As Graphics, side As Integer, x As Integer, w As Integer, info As String)
            Using b As New SolidBrush(ColorTranslator.FromHtml("#F6F7F9"))
                g.FillRectangle(b, x, 1, w, HeaderH)
            End Using
            Using p As New Pen(Palette.Line)
                g.DrawLine(p, x, HeaderH, x + w, HeaderH)
            End Using
            TextRenderer.DrawText(g, If(side = 0, "Cũ: ", "Mới: ") & info, _info, New Rectangle(x + 8, 1, w - 12, HeaderH - 1), Palette.Muted,
                                  TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis)
        End Sub

        Private Sub DrawPane(g As Graphics, row As DiffRow, side As Integer, x As Integer, w As Integer, y As Integer, isCur As Boolean)
            Dim kind As RowKind = row.Kind
            Dim pad As Boolean = (side = 0 AndAlso kind = RowKind.Added) OrElse (side = 1 AndAlso kind = RowKind.Deleted)
            Dim back As Color = Color.White
            Select Case kind
                Case RowKind.Modified : back = DiffColors.ModBack
                Case RowKind.Added : back = DiffColors.AddBack
                Case RowKind.Deleted : back = DiffColors.DelBack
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
                TextRenderer.DrawText(g, no.ToString(), _code, New Rectangle(x, y, NumW - 6, RowH), Palette.Muted,
                                      TextFormatFlags.Right Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine)

                Dim glyph As String = "", gc As Color = Palette.Muted
                Select Case kind
                    Case RowKind.Modified : glyph = DiffColors.IconMod : gc = DiffColors.ModIcon
                    Case RowKind.Added : glyph = DiffColors.IconAdd : gc = DiffColors.AddIcon
                    Case RowKind.Deleted : glyph = DiffColors.IconDel : gc = DiffColors.DelIcon
                End Select
                If glyph.Length > 0 Then
                    TextRenderer.DrawText(g, glyph, _icon, New Rectangle(x + NumW, y, IconW, RowH), gc,
                                          TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine)
                End If

                Dim textRect As New Rectangle(x + NumW + IconW, y, w - NumW - IconW, RowH)
                Dim state As Drawing2D.GraphicsState = g.Save()
                g.SetClip(textRect, Drawing2D.CombineMode.Intersect)
                Dim tx As Integer = textRect.X + 4 - _hbar.Value
                Dim segs As List(Of DiffSegment) = If(side = 0, row.OldSegs, row.NewSegs)
                Dim text As String = If(side = 0, row.OldText, row.NewText)
                If kind = RowKind.Modified AndAlso segs IsNot Nothing Then
                    For Each s As DiffSegment In segs
                        Dim d As String = Disp(s.Text)
                        Dim sw As Integer = TextW(d)
                        If s.Changed Then
                            Using b As New SolidBrush(DiffColors.ModInner)
                                g.FillRectangle(b, tx, y, sw, RowH)
                            End Using
                        End If
                        If d.Length > 0 Then TextRenderer.DrawText(g, d, _code, New Rectangle(tx, y, sw + 40, RowH), Palette.Ink, TextFlags)
                        tx += sw
                    Next
                ElseIf text.Length > 0 Then
                    TextRenderer.DrawText(g, Disp(text), _code, New Rectangle(tx, y, 20000, RowH), Palette.Ink, TextFlags)
                End If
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
            End If
            MyBase.Dispose(disposing)
        End Sub
    End Class

    ''' <summary>Bản đồ hai cột của toàn bộ file; bấm hoặc kéo để tới đoạn khác biệt.</summary>
    Friend Class DiffNavBar
        Inherits Control

        Private Const CaptionH As Integer = 44
        Private ReadOnly _view As DiffView

        Public Sub New(view As DiffView)
            _view = view
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            BackColor = Color.White
            Width = 100
            AddHandler _view.ViewScrolled, Sub() Invalidate()
            AddHandler _view.CurrentChanged, Sub() Invalidate()
        End Sub

        Private Function MapRect() As Rectangle
            Return New Rectangle(8, CaptionH, Width - 16, Math.Max(10, Height - CaptionH - 8))
        End Function

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.Clear(Color.White)
            Using f As New Font("Arial", 9.0F)
                TextRenderer.DrawText(g, "Compare", f, New Point(8, 8), Palette.Ink)
                TextRenderer.DrawText(g, "NavBar", f, New Point(8, 24), Palette.Ink)
            End Using

            Dim m As Rectangle = MapRect()
            Dim colW As Integer = (m.Width - 6) \ 2
            Dim n As Integer = _view.Rows.Count
            Using b As New SolidBrush(ColorTranslator.FromHtml("#EEEEEE"))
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
                        Case RowKind.Modified : left = ColorTranslator.FromHtml("#9CCBF7") : right = left
                        Case RowKind.Added : left = ColorTranslator.FromHtml("#D0D0D0") : right = ColorTranslator.FromHtml("#9ADB9A")
                        Case Else : left = ColorTranslator.FromHtml("#F4A9A9") : right = ColorTranslator.FromHtml("#D0D0D0")
                    End Select
                    Using b As New SolidBrush(left)
                        g.FillRectangle(b, m.X, y0, colW, h)
                    End Using
                    Using b As New SolidBrush(right)
                        g.FillRectangle(b, m.X + colW + 6, y0, colW, h)
                    End Using
                Next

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

        Public Property Count As Integer
            Get
                Return _count
            End Get
            Set(value As Integer)
                _count = value
                Text = _label & ": " & value & " dòng"
                Using f As New Font("Arial", 9.75F)
                    Width = 26 + TextRenderer.MeasureText(Text, f, Size.Empty, TextFormatFlags.NoPadding).Width + 4
                End Using
                Invalidate()
            End Set
        End Property

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            Using b As New SolidBrush(_fill)
                g.FillRectangle(b, 0, 2, 16, 16)
            End Using
            Using p As New Pen(_edge)
                g.DrawRectangle(p, 0, 2, 15, 15)
            End Using
            Using f As New Font("Segoe UI Symbol", 8.0F)
                TextRenderer.DrawText(g, _glyph, f, New Rectangle(0, 2, 16, 16), _edge,
                                      TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
            End Using
            Using f As New Font("Arial", 9.75F)
                TextRenderer.DrawText(g, Text, f, New Rectangle(24, 0, Width - 24, Height), Palette.Muted,
                                      TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
            End Using
        End Sub
    End Class

End Namespace
