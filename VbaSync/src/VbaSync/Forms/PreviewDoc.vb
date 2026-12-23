Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>Một mục hiển thị của PvDocView: tiêu đề phần, dòng "… n dòng giống nhau", hoặc một hàng đã canh thẳng A | B.</summary>
    Friend Class PvDocItem
        Public Kind As Integer ' 0 hàng, 1 tiêu đề phần, 2 khoảng giống nhau
        Public Row As DiffRow
        Public RowIndex As Integer = -1
        Public Text As String = ""
        Public IsTable As Boolean
        Public IsPage As Boolean ' dòng thiết lập trang: vẽ khung trang có lề
        Public LabelOld As String = ""
        Public LabelNew As String = ""
        ''' <summary>Dữ liệu kèm theo từng bên: bình luận = vị trí + chữ được bình luận; hình = kích thước px + ảnh thu nhỏ (xem DocxReader).</summary>
        Public ExtraOld As String = ""
        Public ExtraNew As String = ""
        ''' <summary>Bảng có viền (đọc từ kiểu bảng của Word); False thì chỉ kẻ đường mờ giữa các hàng.</summary>
        Public Borders As Boolean = True
        Public Top As Integer
        Public Height As Integer
    End Class

    ''' <summary>
    ''' Vẽ nội dung Word dạng hai cột A | B từ các hàng diff đã canh thẳng: đoạn văn là khung chữ, bảng là lưới ô. Chỉ vẽ chữ (không vẽ font, màu, hình thật).
    ''' Hàng thêm tô xanh lá, xóa tô đỏ, sửa tô vàng (chữ khác trong đoạn, hoặc ô khác trong bảng, tô đậm hơn).
    ''' </summary>
    Friend NotInheritable Class PvDocView
        Inherits Control

        Public Const Gutter As Integer = 46
        Private Const PadX As Integer = 8
        Private Const PadY As Integer = 4
        Private ReadOnly _bar As New VScrollBar()
        Private ReadOnly _font As Font
        Private ReadOnly _bold As Font
        Private ReadOnly _small As Font
        Private ReadOnly _sf As StringFormat
        Private _items As New List(Of PvDocItem)()
        Private _total As Integer
        Private _curFirst As Integer = -1
        Private _curLast As Integer = -1
        Private _zoom As Single = 1.0F
        Private ReadOnly _sfLine As StringFormat
        Private ReadOnly _fontDel As Font
        Private ReadOnly _fontIns As Font
        Private _merge As Boolean
        Private ReadOnly _thumbs As New Dictionary(Of String, Image)()

        Public Event ViewChanged As EventHandler

        ''' <summary>Vẽ mỗi hàng là một thẻ (tên tác giả đậm ở trên, nội dung ở dưới), dùng cho Bình luận.</summary>
        Public Property CardMode As Boolean

        ''' <summary>Vẽ chữ thật theo định dạng (font, cỡ, đậm, nghiêng, gạch chân, màu) cho nhóm Định dạng chữ.</summary>
        Public Property FormatMode As Boolean

        ''' <summary>Dòng hình/ảnh có kích thước: vẽ khung trang với ô vị trí xấp xỉ.</summary>
        Public Property ObjectMode As Boolean

        Private Shared ReadOnly CardRx As New System.Text.RegularExpressions.Regex("^\[([^\]]*)\] ?(.*)$", System.Text.RegularExpressions.RegexOptions.Singleline)

        Public Sub New()
            SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.UserPaint Or ControlStyles.ResizeRedraw, True)
            _font = New Font(Loc.FontName, 10.5F)
            _bold = New Font(Loc.FontName, 10.0F, FontStyle.Bold)
            _small = New Font(Loc.FontName, 8.5F)
            _fontDel = New Font(Loc.FontName, 10.5F, FontStyle.Strikeout)
            _fontIns = New Font(Loc.FontName, 10.5F, FontStyle.Underline)
            _sf = New StringFormat(StringFormat.GenericTypographic)
            _sf.FormatFlags = _sf.FormatFlags Or StringFormatFlags.MeasureTrailingSpaces
            _sf.Trimming = StringTrimming.None
            _sfLine = New StringFormat(StringFormat.GenericTypographic)
            _sfLine.FormatFlags = _sfLine.FormatFlags Or StringFormatFlags.NoWrap
            _sfLine.Trimming = StringTrimming.EllipsisCharacter
            BackColor = Palette.Bg
            _bar.Dock = DockStyle.Right
            Controls.Add(_bar)
            AddHandler _bar.Scroll, Sub()
                                        Invalidate()
                                        RaiseEvent ViewChanged(Me, EventArgs.Empty)
                                    End Sub
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                For Each im As Image In _thumbs.Values
                    If im IsNot Nothing Then im.Dispose()
                Next
                _thumbs.Clear()
            End If
            MyBase.Dispose(disposing)
        End Sub

        ' Cho dải bản đồ khác biệt (PvDiffStrip)
        Public ReadOnly Property Items As List(Of PvDocItem)
            Get
                Return _items
            End Get
        End Property
        Public ReadOnly Property TotalHeight As Integer
            Get
                Return _total
            End Get
        End Property
        Public ReadOnly Property ScrollOffset As Integer
            Get
                Return _bar.Value
            End Get
        End Property
        Public ReadOnly Property ViewportHeight As Integer
            Get
                Return CInt(Height / _zoom)
            End Get
        End Property
        Public ReadOnly Property CurFirst As Integer
            Get
                Return _curFirst
            End Get
        End Property
        Public ReadOnly Property CurLast As Integer
            Get
                Return _curLast
            End Get
        End Property
        Public Sub ScrollToOffset(v As Integer)
            SetScroll(v)
        End Sub

        ''' <summary>Kiểu Hợp nhất (v1.57.0): một cột duy nhất cho đoạn và bảng, chữ xóa gạch đỏ, chữ thêm gạch chân xanh. Chỉ áp cho dòng chữ (không áp cho thẻ, định dạng, hình, thiết lập trang).</summary>
        Public Property MergeMode As Boolean
            Get
                Return _merge
            End Get
            Set(value As Boolean)
                If _merge = value Then Return
                _merge = value
                Relayout()
            End Set
        End Property

        Private Function UseMerge(it As PvDocItem) As Boolean
            Return _merge AndAlso Not (FormatMode OrElse ObjectMode OrElse it.IsPage)
        End Function

        ''' <summary>Hệ số zoom (v1.55.0): mọi toạ độ bố cục tính theo đơn vị logic, khi vẽ nhân hệ số này (chữ vẽ bằng DrawString nên co giãn đúng).</summary>
        Public Property UserZoom As Single
            Get
                Return _zoom
            End Get
            Set(value As Single)
                If Math.Abs(value - _zoom) < 0.001F Then Return
                _zoom = value
                Relayout()
            End Set
        End Property

        Public ReadOnly Property ContentWidth As Integer
            Get
                Return Math.Max(100, CInt((Width - _bar.Width) / _zoom))
            End Get
        End Property

        Public ReadOnly Property PaneWidth As Integer
            Get
                Return (ContentWidth - 6) \ 2
            End Get
        End Property

        ''' <summary>Độ rộng một khung (A hoặc B) và lề trái nội dung tính bằng pixel màn hình (đã nhân zoom), để đặt nhãn A · Cũ / B · Mới.</summary>
        Public ReadOnly Property PaneWidthPx As Integer
            Get
                Return CInt(PaneWidth * _zoom)
            End Get
        End Property

        Public ReadOnly Property GutterPx As Integer
            Get
                Return CInt(Gutter * _zoom)
            End Get
        End Property

        Public Sub SetItems(items As List(Of PvDocItem))
            _items = items
            Relayout()
        End Sub

        Public Sub SetCurrent(firstRow As Integer, lastRow As Integer)
            _curFirst = firstRow
            _curLast = lastRow
            Invalidate()
            RaiseEvent ViewChanged(Me, EventArgs.Empty)
        End Sub

        Public Sub ScrollToRow(rowIndex As Integer)
            For Each it As PvDocItem In _items
                If it.Kind = 0 AndAlso it.RowIndex >= rowIndex Then
                    SetScroll(Math.Max(0, it.Top - 60))
                    Return
                End If
            Next
        End Sub

        Private Sub SetScroll(v As Integer)
            Dim hi As Integer = Math.Max(_bar.Minimum, _bar.Maximum - _bar.LargeChange + 1)
            _bar.Value = Math.Max(_bar.Minimum, Math.Min(v, hi))
            Invalidate()
            RaiseEvent ViewChanged(Me, EventArgs.Empty)
        End Sub

        Private Function TextWidth() As Integer
            Return Math.Max(40, PaneWidth - Gutter - PadX * 2)
        End Function

        Private Sub Relayout()
            If Width < 50 OrElse Height < 20 Then Return
            Using g As Graphics = CreateGraphics()
                Dim y As Integer = 4
                For Each it As PvDocItem In _items
                    it.Top = y
                    Select Case it.Kind
                        Case 1 : it.Height = 26
                        Case 2 : it.Height = 24
                        Case Else : it.Height = RowHeight(g, it)
                    End Select
                    y += it.Height + If(it.Kind = 0, 2, 4)
                Next
                _total = y + 8
            End Using
            _bar.Minimum = 0
            _bar.LargeChange = Math.Max(10, CInt(Height / _zoom))
            _bar.SmallChange = 30
            _bar.Maximum = Math.Max(_bar.LargeChange, _total)
            Dim hi As Integer = Math.Max(0, _bar.Maximum - _bar.LargeChange + 1)
            If _bar.Value > hi Then _bar.Value = hi
            Invalidate()
            RaiseEvent ViewChanged(Me, EventArgs.Empty)
        End Sub

        Protected Overrides Sub OnResize(e As EventArgs)
            MyBase.OnResize(e)
            Relayout()
        End Sub

        Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
            MyBase.OnMouseWheel(e)
            SetScroll(_bar.Value - Math.Sign(e.Delta) * 60)
        End Sub

        Private Shared Function Clean(s As String) As String
            Return If(s, "").Replace(vbTab, "    ")
        End Function

        ' Giao diện tiếng Nhật: bản dịch để vẽ (thiết lập trang, đối tượng); việc phân tích dòng vẫn dùng bản gốc
        Private Shared Function Shown(r As DiffRow) As DiffRow
            If Not Loc.IsJa Then Return r
            Dim copy As New DiffRow With {.Kind = r.Kind, .OldNo = r.OldNo, .NewNo = r.NewNo, .OldText = r.OldText, .NewText = r.NewText, .OldSegs = r.OldSegs, .NewSegs = r.NewSegs}
            Dim one As New DiffResult()
            one.Rows.Add(copy)
            DiffEngine.Retext(one, Function(s) Loc.TWord(s))
            Return copy
        End Function

        ''' <summary>Ô đệm của ô gộp ngang (gridSpan) và ô tiếp nối gộp dọc (vMerge), do DocxReader ghi (v1.58.3).</summary>
        Private Shared ReadOnly SpanMark As String = ChrW(&H2060).ToString()
        Private Shared ReadOnly VMark As String = ChrW(&H2061).ToString()

        Private Shared Sub DrawCellBox(g As Graphics, pen As Pen, cr As Rectangle, borders As Boolean, vCont As Boolean)
            If Not borders Then
                g.DrawLine(pen, cr.X, cr.Bottom, cr.Right, cr.Bottom)
            ElseIf vCont Then
                g.DrawLine(pen, cr.X, cr.Y - 1, cr.X, cr.Bottom)
                g.DrawLine(pen, cr.Right, cr.Y - 1, cr.Right, cr.Bottom)
                g.DrawLine(pen, cr.X, cr.Bottom, cr.Right, cr.Bottom)
            Else
                g.DrawRectangle(pen, cr)
            End If
        End Sub

        Private Shared Function Cells(s As String) As String()
            Return Clean(s).Split(New String() {" | "}, StringSplitOptions.None)
        End Function

        Private Function Measure(g As Graphics, s As String, w As Integer) As Integer
            Return CInt(Math.Ceiling(g.MeasureString(If(s.Length = 0, " ", s), _font, w, _sf).Height))
        End Function

        Private Function RowHeight(g As Graphics, it As PvDocItem) As Integer
            Dim h As Integer = 0
            If UseMerge(it) Then
                h = MergeHeight(g, it)
            ElseIf it.IsTable Then
                Dim ca As String() = Cells(it.Row.OldText)
                Dim cb As String() = Cells(it.Row.NewText)
                Dim n As Integer = Math.Max(1, Math.Max(ca.Length, cb.Length))
                Dim cw As Integer = Math.Max(30, TextWidth() \ n - 8)
                For Each c As String In ca.Concat(cb)
                    h = Math.Max(h, Measure(g, c, cw))
                Next
            ElseIf ObjectMode AndAlso (ObjRx.IsMatch(Clean(it.Row.OldText)) OrElse ObjRx.IsMatch(Clean(it.Row.NewText))) Then
                h = 150
            ElseIf FormatMode Then
                h = Math.Max(FmtHeight(g, it.Row.OldText), FmtHeight(g, it.Row.NewText))
            ElseIf it.IsPage Then
                h = 150
            ElseIf CardMode Then
                h = Math.Max(Measure(g, CardBody(it.Row.OldText), TextWidth()), Measure(g, CardBody(it.Row.NewText), TextWidth())) + 18 + If(HasAnchor(it), 16, 0)
            Else
                Dim lbl As String = ""
                Dim wOld As Integer = Math.Max(40, TextWidth() - NumIndent(g, it.ExtraOld, lbl))
                Dim wNew As Integer = Math.Max(40, TextWidth() - NumIndent(g, it.ExtraNew, lbl))
                h = Math.Max(Measure(g, Clean(it.Row.OldText), wOld), Measure(g, Clean(it.Row.NewText), wNew))
            End If
            Return h + PadY * 2
        End Function

        Private Shared Function CardBody(s As String) As String
            Dim m As System.Text.RegularExpressions.Match = CardRx.Match(Clean(s))
            Return If(m.Success, m.Groups(2).Value, Clean(s))
        End Function

        Private Shared Function CardAuthor(s As String) As String
            Dim m As System.Text.RegularExpressions.Match = CardRx.Match(Clean(s))
            Return If(m.Success, m.Groups(1).Value, "")
        End Function

        ''' <summary>Vị trí ký tự bắt đầu phần nội dung của thẻ (sau "[tác giả] "), để đổi vị trí đoạn khác biệt từ cả dòng sang phần nội dung.</summary>
        Private Shared Function CardSkip(s As String) As Integer
            Dim m As System.Text.RegularExpressions.Match = CardRx.Match(Clean(s))
            Return If(m.Success, m.Groups(2).Index, 0)
        End Function

        Private Shared Function PosLabel(lab As String) As String
            If lab.Length > 1 AndAlso lab(0) = "p"c Then Return Loc.T("Đoạn") & " " & lab.Substring(1)
            Dim m As System.Text.RegularExpressions.Match = System.Text.RegularExpressions.Regex.Match(lab, "^t(\d+)r(\d+)$")
            If m.Success Then Return Loc.T("Bảng") & " " & m.Groups(1).Value & ", " & Loc.T("hàng") & " " & m.Groups(2).Value
            Return ""
        End Function

        ''' <summary>Tách dữ liệu neo của bình luận: vị trí (Đoạn 12) và chữ được bình luận. False nếu bình luận không có neo.</summary>
        Private Shared Function AnchorOf(raw As String, ByRef pos As String, ByRef txt As String) As Boolean
            pos = "" : txt = ""
            If String.IsNullOrEmpty(raw) Then Return False
            Dim k As Integer = raw.IndexOf(ChrW(31))
            If k < 0 Then Return False
            pos = PosLabel(raw.Substring(0, k))
            txt = raw.Substring(k + 1)
            Return pos.Length > 0 OrElse txt.Length > 0
        End Function

        Private Shared Function HasAnchor(it As PvDocItem) As Boolean
            Dim p As String = "", t As String = ""
            Return AnchorOf(it.ExtraOld, p, t) OrElse AnchorOf(it.ExtraNew, p, t)
        End Function

        ''' <summary>Giải mã ảnh thu nhỏ ("rộng x cao px" + ký tự 31 + PNG base64); trả Nothing nếu không có. Ảnh được giữ trong bộ nhớ đệm.</summary>
        Private Function ThumbOf(raw As String, ByRef sizeText As String) As Image
            sizeText = ""
            If String.IsNullOrEmpty(raw) Then Return Nothing
            Dim k As Integer = raw.IndexOf(ChrW(31))
            If k <= 0 OrElse k >= raw.Length - 1 Then Return Nothing
            sizeText = raw.Substring(0, k)
            Dim im As Image = Nothing
            If _thumbs.TryGetValue(raw, im) Then Return im
            Try
                Using ms As New IO.MemoryStream(Convert.FromBase64String(raw.Substring(k + 1)))
                    Using src As Image = Image.FromStream(ms)
                        im = New Bitmap(src)
                    End Using
                End Using
            Catch
                im = Nothing
            End Try
            _thumbs(raw) = im
            Return im
        End Function

        Private Shared ReadOnly HashRx As New System.Text.RegularExpressions.Regex("nội dung ảnh (\w+)", System.Text.RegularExpressions.RegexOptions.Compiled)

        ' ---------- Số thứ tự (v1.57.0) ----------
        ''' <summary>Tách dữ liệu số thứ tự của một đoạn ("nhãn" + ký tự 31 + cấp): False nếu đoạn không đánh số.</summary>
        Private Shared Function NumOf(raw As String, ByRef label As String, ByRef level As Integer) As Boolean
            label = "" : level = 0
            If String.IsNullOrEmpty(raw) Then Return False
            Dim k As Integer = raw.IndexOf(ChrW(31))
            If k <= 0 Then Return False
            label = raw.Substring(0, k)
            If label = "tb" Then
                label = ""
                Return False
            End If
            Integer.TryParse(raw.Substring(k + 1), level)
            Return True
        End Function

        ''' <summary>Độ thụt của chữ vì có số thứ tự: cấp x 14 px + chiều rộng nhãn (tối thiểu 20 px). 0 nếu không đánh số.</summary>
        Private Function NumIndent(g As Graphics, raw As String, ByRef label As String) As Integer
            Dim lv As Integer
            If Not NumOf(raw, label, lv) Then Return 0
            Dim lw As Integer = CInt(Math.Ceiling(g.MeasureString(label, _font, PointF.Empty, _sf).Width)) + 6
            Return Math.Min(TextWidth() \ 2, lv * 14 + Math.Max(20, lw))
        End Function

        Private Sub DrawNumLabel(g As Graphics, raw As String, tx As Integer, y As Integer)
            Dim lbl As String = "", lv As Integer
            If Not NumOf(raw, lbl, lv) Then Return
            Using br As New SolidBrush(Palette.Ink)
                g.DrawString(lbl, _font, br, tx + Math.Min(TextWidth() \ 4, lv * 14), y + PadY, _sf)
            End Using
        End Sub

        ' ---------- Kiểu Hợp nhất (v1.57.0) ----------
        Private NotInheritable Class MergeRun
            Public Text As String
            Public Kind As Integer ' 0 giữ nguyên, 1 xóa, 2 thêm
        End Class

        Private Function MergeW() As Integer
            Return Math.Max(40, ContentWidth - Gutter - PadX * 2)
        End Function

        ''' <summary>Gộp hai bên của một hàng thành một dãy đoạn chữ: phần giữ nguyên, phần xóa (bên A), phần thêm (bên B).</summary>
        Private Shared Function MergeRuns(r As DiffRow) As List(Of MergeRun)
            Dim res As New List(Of MergeRun)()
            Dim ot As String = Clean(r.OldText), nt As String = Clean(r.NewText)
            If r.Kind = RowKind.Added OrElse r.OldNo <= 0 Then
                res.Add(New MergeRun With {.Text = nt, .Kind = 2})
            ElseIf r.Kind = RowKind.Deleted OrElse r.NewNo <= 0 Then
                res.Add(New MergeRun With {.Text = ot, .Kind = 1})
            ElseIf r.OldSegs Is Nothing OrElse r.NewSegs Is Nothing Then
                If String.Equals(ot, nt, StringComparison.Ordinal) Then
                    res.Add(New MergeRun With {.Text = nt, .Kind = 0})
                Else
                    res.Add(New MergeRun With {.Text = ot, .Kind = 1})
                    res.Add(New MergeRun With {.Text = nt, .Kind = 2})
                End If
            Else
                Dim i As Integer = 0, j As Integer = 0
                Dim os As List(Of DiffSegment) = r.OldSegs, ns As List(Of DiffSegment) = r.NewSegs
                While i < os.Count OrElse j < ns.Count
                    If i < os.Count AndAlso os(i).Changed Then
                        res.Add(New MergeRun With {.Text = Clean(os(i).Text), .Kind = 1})
                        i += 1
                    ElseIf j < ns.Count AndAlso ns(j).Changed Then
                        res.Add(New MergeRun With {.Text = Clean(ns(j).Text), .Kind = 2})
                        j += 1
                    Else
                        If j < ns.Count Then
                            res.Add(New MergeRun With {.Text = Clean(ns(j).Text), .Kind = 0})
                        ElseIf i < os.Count Then
                            res.Add(New MergeRun With {.Text = Clean(os(i).Text), .Kind = 0})
                        End If
                        i += 1 : j += 1
                    End If
                End While
            End If
            Return res
        End Function

        ''' <summary>Tách dãy đoạn chữ theo dấu " | " thành các ô của một hàng bảng.</summary>
        Private Shared Function SplitCells(runs As List(Of MergeRun)) As List(Of List(Of MergeRun))
            Dim cells As New List(Of List(Of MergeRun))()
            cells.Add(New List(Of MergeRun)())
            For Each r As MergeRun In runs
                Dim parts As String() = r.Text.Split(New String() {" | "}, StringSplitOptions.None)
                For k As Integer = 0 To parts.Length - 1
                    If k > 0 Then cells.Add(New List(Of MergeRun)())
                    If parts(k).Length > 0 Then cells(cells.Count - 1).Add(New MergeRun With {.Text = parts(k), .Kind = r.Kind})
                Next
            Next
            Return cells
        End Function

        Private Shared Function CellMark(runs As List(Of MergeRun)) As String
            If runs.Count = 1 AndAlso (runs(0).Text = SpanMark OrElse runs(0).Text = VMark) Then Return runs(0).Text
            Return ""
        End Function

        Private Function FlowMerge(g As Graphics, runs As List(Of MergeRun), x As Single, y As Single, w As Single, draw As Boolean) As Single
            Dim cx As Single = 0, cy As Single = 0
            Dim lh As Single = _font.GetHeight(g)
            Using sf As New StringFormat(StringFormat.GenericTypographic)
                sf.FormatFlags = sf.FormatFlags Or StringFormatFlags.MeasureTrailingSpaces Or StringFormatFlags.NoWrap
                For Each r As MergeRun In runs
                    Dim f As Font = If(r.Kind = 1, _fontDel, If(r.Kind = 2, _fontIns, _font))
                    Dim col As Color = If(r.Kind = 1, DelColor, If(r.Kind = 2, AddColor, Palette.Ink))
                    For Each tk As String In Tokens(r.Text)
                        Dim tw As Single = g.MeasureString(tk, f, PointF.Empty, sf).Width
                        If cx > 0 AndAlso cx + tw > w Then
                            cx = 0 : cy += lh + 2
                        End If
                        If draw Then
                            If r.Kind <> 0 Then
                                Using hb As New SolidBrush(Tint(col, 36))
                                    g.FillRectangle(hb, x + cx, y + cy, tw, lh)
                                End Using
                            End If
                            Using br As New SolidBrush(col)
                                g.DrawString(tk, f, br, x + cx, y + cy, sf)
                            End Using
                        End If
                        cx += tw
                    Next
                Next
            End Using
            Return cy + Math.Max(lh, 14)
        End Function

        ''' <summary>Dãy chữ nội dung của một bình luận ở kiểu Hợp nhất (v1.58.0): bỏ phần "[tác giả] " ở đầu vì tác giả vẽ riêng thành dòng tiêu đề.</summary>
        Private Shared Function CardRuns(r As DiffRow) As List(Of MergeRun)
            Dim left As Integer = CardSkip(If(r.NewNo > 0, r.NewText, r.OldText))
            Dim res As New List(Of MergeRun)()
            For Each m As MergeRun In MergeRuns(r)
                If left <= 0 Then
                    res.Add(m)
                ElseIf m.Text.Length <= left Then
                    left -= m.Text.Length
                Else
                    res.Add(New MergeRun With {.Text = m.Text.Substring(left), .Kind = m.Kind})
                    left = 0
                End If
            Next
            Return res
        End Function

        Private Function MergeHeight(g As Graphics, it As PvDocItem) As Integer
            Dim r As DiffRow = it.Row
            If CardMode Then Return CInt(Math.Ceiling(FlowMerge(g, CardRuns(r), 0, 0, MergeW(), False))) + 18 + If(HasAnchor(it), 16, 0)
            If it.IsTable Then
                Dim cells As List(Of List(Of MergeRun)) = SplitCells(MergeRuns(r))
                Dim cw As Integer = Math.Max(30, MergeW() \ Math.Max(1, cells.Count) - 8)
                Dim h As Integer = 0
                For Each c As List(Of MergeRun) In cells
                    h = Math.Max(h, CInt(Math.Ceiling(FlowMerge(g, c, 0, 0, cw, False))))
                Next
                Return h
            End If
            Dim lbl As String = ""
            Dim ind As Integer = NumIndent(g, If(r.NewNo > 0, it.ExtraNew, it.ExtraOld), lbl)
            If r.Kind = RowKind.Same Then Return Measure(g, Clean(r.NewText), Math.Max(40, MergeW() - ind))
            Return CInt(Math.Ceiling(FlowMerge(g, MergeRuns(Shown(r)), 0, 0, Math.Max(40, MergeW() - ind), False)))
        End Function

        Private Sub DrawMergedRow(g As Graphics, it As PvDocItem, y As Integer)
            Dim r As DiffRow = it.Row
            Dim rect As New Rectangle(0, y, ContentWidth, it.Height)
            Using br As New SolidBrush(Palette.Surface)
                g.FillRectangle(br, rect)
            End Using
            Dim tint1 As Color = Color.Empty
            Select Case r.Kind
                Case RowKind.Added : tint1 = AddColor
                Case RowKind.Deleted : tint1 = DelColor
                Case RowKind.Modified, RowKind.Moved : tint1 = ModColor
            End Select
            If tint1 <> Color.Empty Then
                Using br As New SolidBrush(Tint(tint1, 24))
                    g.FillRectangle(br, rect)
                End Using
                Using br As New SolidBrush(tint1)
                    g.FillRectangle(br, 0, y, 4, it.Height)
                End Using
            End If
            Using br As New SolidBrush(Palette.Muted)
                g.DrawString(If(r.NewNo > 0, it.LabelNew, it.LabelOld), _small, br, 8, y + PadY + 1)
            End Using
            Dim tx As Integer = Gutter
            If CardMode Then
                Dim craw As String = If(r.NewNo > 0, r.NewText, r.OldText)
                Using br As New SolidBrush(Palette.Word)
                    g.DrawString(CardAuthor(craw), _bold, br, tx, y + PadY)
                End Using
                Dim cby As Integer = y + PadY + 18
                Dim cpos As String = "", ctxt As String = ""
                If AnchorOf(If(r.NewNo > 0, it.ExtraNew, it.ExtraOld), cpos, ctxt) Then
                    Dim ccap As String = If(ctxt.Length > 0, ChrW(&H201C) & ctxt & ChrW(&H201D), "") & If(cpos.Length > 0, If(ctxt.Length > 0, "  ·  ", "") & cpos, "")
                    Using br As New SolidBrush(Palette.Muted)
                        g.DrawString(ccap, _small, br, New RectangleF(tx, cby, MergeW(), 14), _sfLine)
                    End Using
                    cby += 16
                ElseIf HasAnchor(it) Then
                    cby += 16
                End If
                FlowMerge(g, CardRuns(r), tx, cby, MergeW(), True)
            ElseIf it.IsTable Then
                Dim cells As List(Of List(Of MergeRun)) = SplitCells(MergeRuns(r))
                Dim n As Integer = Math.Max(1, cells.Count)
                Dim cw As Integer = Math.Max(30, MergeW() \ n)
                Using pen As New Pen(Palette.PaneGutter)
                    For i As Integer = 0 To cells.Count - 1
                        Dim mk As String = CellMark(cells(i))
                        If mk = SpanMark Then Continue For
                        Dim span As Integer = 1
                        While i + span < cells.Count AndAlso CellMark(cells(i + span)) = SpanMark
                            span += 1
                        End While
                        Dim cr As New Rectangle(tx + i * cw, y + 1, cw * span, it.Height - 2)
                        DrawCellBox(g, pen, cr, it.Borders, mk = VMark)
                        If mk <> VMark Then FlowMerge(g, cells(i), cr.X + 4, cr.Y + PadY - 1, cr.Width - 8, True)
                    Next
                End Using
            Else
                Dim raw As String = If(r.NewNo > 0, it.ExtraNew, it.ExtraOld)
                Dim lbl As String = ""
                Dim ind As Integer = NumIndent(g, raw, lbl)
                DrawNumLabel(g, raw, tx, y)
                If r.Kind = RowKind.Same Then
                    Using br As New SolidBrush(Palette.Ink)
                        g.DrawString(Clean(Shown(r).NewText), _font, br, New RectangleF(tx + ind, y + PadY, Math.Max(40, MergeW() - ind), it.Height - PadY * 2), _sf)
                    End Using
                Else
                    FlowMerge(g, MergeRuns(Shown(r)), tx + ind, y + PadY, Math.Max(40, MergeW() - ind), True)
                End If
            End If
            If it.RowIndex >= _curFirst AndAlso it.RowIndex <= _curLast Then
                Using pen As New Pen(Palette.Orange, 3)
                    g.DrawLine(pen, 1, y, 1, y + it.Height)
                End Using
            End If
        End Sub
        Private Shared ReadOnly FmtRx As New System.Text.RegularExpressions.Regex("([^⟨]*)⟨([^⟩]*)⟩", System.Text.RegularExpressions.RegexOptions.Compiled)
        Private ReadOnly _fcache As New Dictionary(Of String, Font)()

        Private NotInheritable Class FmtRun
            Public Text As String
            Public Sig As String
            Public Font As Font
            Public Color As Color = Palette.Ink
            Public Highlight As Color = Color.Empty
        End Class

        Private Shared Function HexColor(s As String) As Color
            Try
                If s.Length = 6 Then Return Color.FromArgb(Convert.ToInt32(s.Substring(0, 2), 16), Convert.ToInt32(s.Substring(2, 2), 16), Convert.ToInt32(s.Substring(4, 2), 16))
            Catch
            End Try
            Return Color.Black
        End Function

        Private Shared Function HighlightColor(n As String) As Color
            Select Case n
                Case "yellow" : Return Color.Yellow
                Case "green" : Return Color.Lime
                Case "cyan" : Return Color.Cyan
                Case "magenta" : Return Color.Magenta
                Case "blue" : Return Color.FromArgb(120, 120, 255)
                Case "red" : Return Color.FromArgb(255, 110, 110)
                Case "lightGray" : Return Color.LightGray
                Case "darkYellow" : Return Color.Olive
                Case Else : Return Color.Khaki
            End Select
        End Function

        Private Function FmtRuns(raw As String, ByRef head As String) As List(Of FmtRun)
            Dim res As New List(Of FmtRun)()
            Dim body As String = Clean(raw)
            head = ""
            Dim k As Integer = body.IndexOf(" ▸ ", StringComparison.Ordinal)
            If body.StartsWith("[", StringComparison.Ordinal) AndAlso k > 0 Then
                head = body.Substring(0, k)
                body = body.Substring(k + 3)
            End If
            For Each m As System.Text.RegularExpressions.Match In FmtRx.Matches(body)
                Dim r As New FmtRun With {.Text = m.Groups(1).Value, .Sig = m.Groups(2).Value}
                Dim name As String = Nothing, ea As String = Nothing
                Dim size As Single = 10, style As FontStyle = FontStyle.Regular
                Dim sup As Boolean = False
                For Each tk As String In r.Sig.Split(New String() {", "}, StringSplitOptions.RemoveEmptyEntries)
                    If tk.EndsWith("pt", StringComparison.Ordinal) AndAlso Single.TryParse(tk.Substring(0, tk.Length - 2), Globalization.NumberStyles.Float, Globalization.CultureInfo.InvariantCulture, size) Then
                    ElseIf tk = "đậm" Then : style = style Or FontStyle.Bold
                    ElseIf tk = "nghiêng" Then : style = style Or FontStyle.Italic
                    ElseIf tk.StartsWith("gạch chân", StringComparison.Ordinal) Then : style = style Or FontStyle.Underline
                    ElseIf tk = "gạch ngang" Then : style = style Or FontStyle.Strikeout
                    ElseIf tk.StartsWith("màu ", StringComparison.Ordinal) Then : r.Color = HexColor(tk.Substring(4))
                    ElseIf tk.StartsWith("tô nền ", StringComparison.Ordinal) Then : r.Highlight = HighlightColor(tk.Substring(7))
                    ElseIf tk.StartsWith("chỉ số", StringComparison.Ordinal) Then : sup = True
                    Else
                        Dim sl As Integer = tk.IndexOf("/"c)
                        If sl > 0 Then
                            name = tk.Substring(0, sl) : ea = tk.Substring(sl + 1)
                        Else
                            name = tk
                        End If
                    End If
                Next
                Dim useEa As Boolean = ea IsNot Nothing AndAlso r.Text.Any(Function(c) AscW(c) > &H2E80)
                Dim fam As String = If(useEa, ea, If(name, If(ea, "Segoe UI")))
                Dim shown As Single = Math.Max(7.0F, Math.Min(26.0F, If(sup, size * 0.7F, size)))
                Dim key As String = fam & "|" & shown.ToString(Globalization.CultureInfo.InvariantCulture) & "|" & CInt(style)
                Dim f As Font = Nothing
                If Not _fcache.TryGetValue(key, f) Then
                    Try
                        f = New Font(fam, shown, style)
                    Catch
                        f = New Font(Loc.FontName, shown, FontStyle.Regular)
                    End Try
                    _fcache(key) = f
                End If
                r.Font = f
                res.Add(r)
            Next
            If res.Count = 0 AndAlso body.Length > 0 Then res.Add(New FmtRun With {.Text = body, .Sig = "", .Font = _font})
            Return res
        End Function

        Private Shared Function Tokens(s As String) As List(Of String)
            Dim res As New List(Of String)()
            Dim sb As New System.Text.StringBuilder()
            For Each c As Char In s
                If AscW(c) > &H2E80 Then
                    If sb.Length > 0 Then res.Add(sb.ToString()) : sb.Clear()
                    res.Add(c)
                ElseIf c = " "c Then
                    sb.Append(c)
                    res.Add(sb.ToString()) : sb.Clear()
                Else
                    sb.Append(c)
                End If
            Next
            If sb.Length > 0 Then res.Add(sb.ToString())
            Return res
        End Function

        ''' <summary>Xếp chữ theo từng run với font thật; draw = False chỉ đo, trả về chiều cao.</summary>
        Private Function FlowRuns(g As Graphics, runs As List(Of FmtRun), x As Single, y As Single, w As Single, draw As Boolean) As Single
            Dim cx As Single = 0
            Dim lineH As Single = 0
            Dim cy As Single = 0
            Using sf As New StringFormat(StringFormat.GenericTypographic)
                sf.FormatFlags = sf.FormatFlags Or StringFormatFlags.MeasureTrailingSpaces Or StringFormatFlags.NoWrap
                For Each r As FmtRun In runs
                    Dim fh As Single = r.Font.GetHeight(g)
                    lineH = Math.Max(lineH, fh)
                    For Each tk As String In Tokens(r.Text)
                        Dim tw As Single = g.MeasureString(tk, r.Font, PointF.Empty, sf).Width
                        If cx > 0 AndAlso cx + tw > w Then
                            cx = 0 : cy += Math.Max(lineH, fh) + 2 : lineH = fh
                        End If
                        If draw Then
                            If r.Highlight <> Color.Empty Then
                                Using hb As New SolidBrush(r.Highlight)
                                    g.FillRectangle(hb, x + cx, y + cy, tw, fh)
                                End Using
                            End If
                            Using br As New SolidBrush(r.Color)
                                g.DrawString(tk, r.Font, br, x + cx, y + cy, sf)
                            End Using
                        End If
                        cx += tw
                    Next
                Next
            End Using
            Return cy + Math.Max(lineH, 14)
        End Function

        Private Function FmtCaption(runs As List(Of FmtRun), head As String) As String
            Dim sigs As New List(Of String)()
            For Each r As FmtRun In runs
                If r.Sig.Length > 0 AndAlso Not sigs.Contains(r.Sig) Then sigs.Add(r.Sig)
            Next
            Dim s As String = String.Join("  |  ", sigs.Select(Function(x) Loc.TWordSig(x)))
            If head.Length > 0 Then s = Loc.TWord(head & " ▸ ").Replace(" ▸ ", "") & "  " & s
            Return s
        End Function

        Private Function FmtHeight(g As Graphics, raw As String) As Integer
            Dim head As String = ""
            Dim runs As List(Of FmtRun) = FmtRuns(raw, head)
            Dim ch As Integer = CInt(Math.Ceiling(g.MeasureString(FmtCaption(runs, head), _small, TextWidth(), _sf).Height))
            Return CInt(FlowRuns(g, runs, 0, 0, TextWidth(), False)) + ch + 6
        End Function

        Private Sub DrawFormatText(g As Graphics, raw As String, tx As Integer, y As Integer, h As Integer)
            Dim head As String = ""
            Dim runs As List(Of FmtRun) = FmtRuns(raw, head)
            Dim th As Single = FlowRuns(g, runs, tx, y + PadY, TextWidth(), True)
            Dim cr As New RectangleF(tx, y + PadY + th + 4, TextWidth(), h - PadY * 2 - th - 4)
            Using br As New SolidBrush(Palette.Muted)
                g.DrawString(FmtCaption(runs, head), _small, br, cr, _sf)
            End Using
        End Sub

        Private Shared Function Tint(c As Color, alpha As Integer) As Color
            Return Color.FromArgb(alpha, c.R, c.G, c.B)
        End Function

        Private Shared ReadOnly AddColor As Color = Color.FromArgb(27, 154, 85)
        Private Shared ReadOnly DelColor As Color = Color.FromArgb(208, 48, 48)
        ' Màu Sửa cùng xanh dương với cửa sổ Compare và Preview Excel (viền cam chỉ dành cho khối đang xem)
        Private Shared ReadOnly ModColor As Color = PvCellGrid.StateColor(1)

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.Clear(Palette.Bg)
            g.TextRenderingHint = Drawing.Text.TextRenderingHint.ClearTypeGridFit
            g.ScaleTransform(_zoom, _zoom)
            Dim off As Integer = _bar.Value
            Dim viewH As Integer = CInt(Height / _zoom)
            Dim pw As Integer = PaneWidth
            Dim xa As Integer = 0
            Dim xb As Integer = pw + 6
            For Each it As PvDocItem In _items
                Dim y As Integer = it.Top - off
                If y + it.Height < 0 Then Continue For
                If y > viewH Then Exit For
                Select Case it.Kind
                    Case 1
                        Using br As New SolidBrush(Tint(Palette.Word, 40))
                            g.FillRectangle(br, 0, y, ContentWidth, it.Height)
                        End Using
                        Using br As New SolidBrush(Palette.Word)
                            g.DrawString(it.Text, _bold, br, 10, y + 4)
                        End Using
                    Case 2
                        Using br As New SolidBrush(Palette.Muted)
                            Dim sz As SizeF = g.MeasureString(it.Text, _small)
                            g.DrawString(it.Text, _small, br, (ContentWidth - sz.Width) / 2, y + 4)
                        End Using
                        Using pen As New Pen(Palette.Line) With {.DashStyle = DashStyle.Dash}
                            g.DrawLine(pen, 10, y + it.Height \ 2, ContentWidth - 10, y + it.Height \ 2)
                        End Using
                    Case Else
                        If UseMerge(it) Then
                            DrawMergedRow(g, it, y)
                            Continue For
                        End If
                        DrawSide(g, it, True, xa, y, pw)
                        DrawSide(g, it, False, xb, y, pw)
                        If it.RowIndex >= _curFirst AndAlso it.RowIndex <= _curLast Then
                            Using pen As New Pen(Palette.Orange, 3)
                                g.DrawLine(pen, xa + 1, y, xa + 1, y + it.Height)
                                g.DrawLine(pen, xb + 1, y, xb + 1, y + it.Height)
                            End Using
                        End If
                End Select
            Next
        End Sub

        Private Sub DrawSide(g As Graphics, it As PvDocItem, isOld As Boolean, x As Integer, y As Integer, w As Integer)
            Dim r As DiffRow = it.Row
            Dim present As Boolean = If(isOld, r.OldNo > 0, r.NewNo > 0)
            Dim rect As New Rectangle(x, y, w, it.Height)
            Using br As New SolidBrush(Palette.Surface)
                g.FillRectangle(br, rect)
            End Using
            If Not present Then
                Using hb As New HatchBrush(HatchStyle.LightUpwardDiagonal, Palette.Line, Palette.Surface)
                    g.FillRectangle(hb, rect)
                End Using
                Return
            End If
            Dim tint1 As Color = Color.Empty
            Select Case r.Kind
                Case RowKind.Added : tint1 = AddColor
                Case RowKind.Deleted : tint1 = DelColor
                Case RowKind.Modified, RowKind.Moved : tint1 = ModColor
            End Select
            If tint1 <> Color.Empty Then
                Using br As New SolidBrush(Tint(tint1, 34))
                    g.FillRectangle(br, rect)
                End Using
                Using br As New SolidBrush(tint1)
                    g.FillRectangle(br, x, y, 4, it.Height)
                End Using
            End If
            Using br As New SolidBrush(Palette.Muted)
                g.DrawString(If(isOld, it.LabelOld, it.LabelNew), _small, br, x + 8, y + PadY + 1)
            End Using
            Dim text As String = Clean(If(isOld, r.OldText, r.NewText))
            Dim segs As List(Of DiffSegment) = If(isOld, r.OldSegs, r.NewSegs)
            Dim tx As Integer = x + Gutter
            If it.IsTable Then
                DrawTableRow(g, it, isOld, tx, y)
            ElseIf ObjectMode AndAlso ObjRx.IsMatch(text) Then
                Dim sh As DiffRow = Shown(r)
                DrawObjectRow(g, text, Clean(If(isOld, sh.OldText, sh.NewText)), If(isOld, sh.OldSegs, sh.NewSegs), r.Kind, tx, y, it.Height, If(isOld, it.ExtraOld, it.ExtraNew), If(isOld, Nothing, Clean(r.OldText)))
            ElseIf FormatMode Then
                DrawFormatText(g, If(isOld, r.OldText, r.NewText), tx, y, it.Height)
            ElseIf it.IsPage Then
                Dim sh As DiffRow = Shown(r)
                DrawPageSetup(g, text, Clean(If(isOld, sh.OldText, sh.NewText)), If(isOld, sh.OldSegs, sh.NewSegs), r.Kind, tx, y, it.Height)
            ElseIf CardMode Then
                Dim raw As String = If(isOld, r.OldText, r.NewText)
                Using br As New SolidBrush(Palette.Word)
                    g.DrawString(CardAuthor(raw), _bold, br, tx, y + PadY)
                End Using
                Dim by As Integer = y + PadY + 18
                ' Dòng neo: chữ được bình luận và vị trí đoạn (v1.56.0)
                Dim apos As String = "", atxt As String = ""
                If AnchorOf(If(isOld, it.ExtraOld, it.ExtraNew), apos, atxt) Then
                    Dim cap As String = If(atxt.Length > 0, ChrW(&H201C) & atxt & ChrW(&H201D), "") & If(apos.Length > 0, If(atxt.Length > 0, "  ·  ", "") & apos, "")
                    Using br As New SolidBrush(Palette.Muted)
                        g.DrawString(cap, _small, br, New RectangleF(tx, by, TextWidth(), 14), _sfLine)
                    End Using
                    by += 16
                ElseIf HasAnchor(it) Then
                    by += 16
                End If
                Dim body As String = CardBody(raw)
                Dim cr As New RectangleF(tx, by, TextWidth(), Math.Max(10, it.Height - PadY - (by - y)))
                If r.Kind = RowKind.Modified AndAlso segs IsNot Nothing Then HighlightSegs(g, body, segs, cr, CardSkip(raw))
                Using br As New SolidBrush(Palette.Ink)
                    g.DrawString(body, _font, br, cr, _sf)
                End Using
            Else
                Dim raw2 As String = If(isOld, it.ExtraOld, it.ExtraNew)
                Dim nl As String = ""
                Dim ind As Integer = NumIndent(g, raw2, nl)
                DrawNumLabel(g, raw2, tx, y)
                Dim lr As New RectangleF(tx + ind, y + PadY, Math.Max(40, TextWidth() - ind), it.Height - PadY * 2)
                If r.Kind = RowKind.Modified AndAlso segs IsNot Nothing Then HighlightSegs(g, text, segs, lr)
                Using br As New SolidBrush(Palette.Ink)
                    g.DrawString(text, _font, br, lr, _sf)
                End Using
            End If
        End Sub

        Private Shared ReadOnly PageRx As New System.Text.RegularExpressions.Regex("giấy ([\d.]+) x ([\d.]+) mm, (dọc|ngang); lề trên ([\d.]+) dưới ([\d.]+) trái ([\d.]+) phải ([\d.]+) mm", System.Text.RegularExpressions.RegexOptions.Compiled)

        Private Shared Function Num(s As String) As Single
            Dim v As Single
            Return If(Single.TryParse(s, Globalization.NumberStyles.Float, Globalization.CultureInfo.InvariantCulture, v), v, 0)
        End Function

        ''' <summary>Vẽ khung trang đúng tỉ lệ giấy, lề nét đứt; bên phải là dòng mô tả (chữ khác được tô).</summary>
        Private Sub DrawPageSetup(g As Graphics, text As String, shownText As String, segs As List(Of DiffSegment), kind As RowKind, tx As Integer, y As Integer, h As Integer)
            Dim m As System.Text.RegularExpressions.Match = PageRx.Match(text)
            Dim frameW As Integer = 0
            If m.Success Then
                Dim pw As Single = Num(m.Groups(1).Value)
                Dim ph As Single = Num(m.Groups(2).Value)
                If pw > 0 AndAlso ph > 0 Then
                    Dim box As Single = h - 20
                    Dim sc As Single = Math.Min(box / ph, (PaneWidth - Gutter - 20) / 2.0F / pw)
                    Dim fw As Integer = CInt(pw * sc)
                    Dim fh As Integer = CInt(ph * sc)
                    frameW = fw
                    Dim fr As New Rectangle(tx, y + 10, fw, fh)
                    Using br As New SolidBrush(Color.White)
                        g.FillRectangle(br, fr)
                    End Using
                    Using pen As New Pen(Palette.PaneGutter)
                        g.DrawRectangle(pen, fr)
                    End Using
                    Dim mt As Single = Num(m.Groups(4).Value) * sc
                    Dim mb As Single = Num(m.Groups(5).Value) * sc
                    Dim ml As Single = Num(m.Groups(6).Value) * sc
                    Dim mr As Single = Num(m.Groups(7).Value) * sc
                    Using pen As New Pen(Palette.Word) With {.DashStyle = DashStyle.Dash}
                        g.DrawRectangle(pen, fr.X + ml, fr.Y + mt, Math.Max(2, fw - ml - mr), Math.Max(2, fh - mt - mb))
                    End Using
                    Using br As New SolidBrush(Color.Gray)
                        g.DrawString(m.Groups(1).Value & " x " & m.Groups(2).Value & " mm", _small, br, fr.X + 4, fr.Y + fh / 2.0F - 6)
                    End Using
                End If
            End If
            Dim lx As Integer = tx + frameW + 14
            Dim lr As New RectangleF(lx, y + PadY, Math.Max(40, TextWidth() - frameW - 14), h - PadY * 2)
            If kind = RowKind.Modified AndAlso segs IsNot Nothing Then HighlightSegs(g, shownText, segs, lr)
            Using br As New SolidBrush(Palette.Ink)
                g.DrawString(shownText, _font, br, lr, _sf)
            End Using
        End Sub

        Private Shared ReadOnly ObjRx As New System.Text.RegularExpressions.Regex("^(Ảnh|Hình|Biểu đồ|SmartArt|Nhóm hình): (.*?) · ([\d.]+) x ([\d.]+) mm · (?:nổi: x=([^,]*), y=(.*?)(?: · |$)|trong dòng chữ)", System.Text.RegularExpressions.RegexOptions.Compiled)

        ''' <summary>Đổi "x=12.5 mm (column)" hoặc "x=center (margin)" thành vị trí mm trên trang A4 giả định (xấp xỉ).</summary>
        Private Shared Function ObjPos(s As String, size As Single, pageLen As Single, isX As Boolean) As Single
            Dim marginMm As Single = 25
            Dim m As System.Text.RegularExpressions.Match = System.Text.RegularExpressions.Regex.Match(s, "^(?:[xy]=)?(.*?)(?: \((\w+)\))?$")
            Dim v As String = m.Groups(1).Value.Trim()
            Dim rel As String = m.Groups(2).Value
            Dim org As Single = If(rel = "page", 0, marginMm)
            Dim span As Single = If(rel = "page", pageLen, pageLen - marginMm * 2)
            If v.EndsWith(" mm", StringComparison.Ordinal) Then Return org + Num(v.Substring(0, v.Length - 3))
            Select Case v
                Case "center" : Return org + (span - size) / 2
                Case "right", "bottom", "outside" : Return org + span - size
                Case Else : Return org
            End Select
        End Function

        Private Sub DrawObjectRow(g As Graphics, text As String, shownText As String, segs As List(Of DiffSegment), kind As RowKind, tx As Integer, y As Integer, h As Integer, thumbRaw As String, otherText As String)
            Dim m As System.Text.RegularExpressions.Match = ObjRx.Match(text)
            Dim frameW As Integer = 0
            If m.Success Then
                Dim ow As Single = Num(m.Groups(3).Value)
                Dim oh As Single = Num(m.Groups(4).Value)
                Const PW As Single = 210.0F, PH As Single = 297.0F
                Dim sc As Single = (h - 20) / PH
                Dim fw As Integer = CInt(PW * sc)
                Dim fh As Integer = CInt(PH * sc)
                frameW = fw
                Dim fr As New Rectangle(tx, y + 10, fw, fh)
                Using br As New SolidBrush(Color.White)
                    g.FillRectangle(br, fr)
                End Using
                Using pen As New Pen(Palette.PaneGutter)
                    g.DrawRectangle(pen, fr)
                End Using
                Dim floating As Boolean = m.Groups(5).Success AndAlso m.Groups(5).Value.Length > 0
                Dim ox As Single, oy As Single
                If floating Then
                    ox = ObjPos(m.Groups(5).Value, ow, PW, True)
                    oy = ObjPos(m.Groups(6).Value, oh, PH, False)
                Else
                    ox = 25 : oy = 60
                End If
                ox = Math.Max(0, Math.Min(PW - 2, ox))
                oy = Math.Max(0, Math.Min(PH - 2, oy))
                Dim orc As New RectangleF(fr.X + ox * sc, fr.Y + oy * sc, Math.Max(3, Math.Min(ow, PW - ox) * sc), Math.Max(3, Math.Min(oh, PH - oy) * sc))
                Dim col As Color = If(floating, Palette.Word, Palette.Muted)
                Using br As New SolidBrush(Tint(col, 60))
                    g.FillRectangle(br, orc)
                End Using
                Using pen As New Pen(col) With {.DashStyle = If(floating, DashStyle.Solid, DashStyle.Dash)}
                    g.DrawRectangle(pen, orc.X, orc.Y, orc.Width, orc.Height)
                End Using
            End If
            Dim lx As Integer = tx + frameW + 14
            Dim availW As Integer = Math.Max(40, TextWidth() - frameW - 14)
            Dim textX As Integer = lx
            ' Ảnh thu nhỏ (v1.56.0): hộp 112 x 84 bên trái chữ mô tả, dưới có kích thước px và (bên B) ghi chú ảnh khác / đổi cỡ
            Dim sizeText As String = ""
            Dim thumb As Image = ThumbOf(thumbRaw, sizeText)
            If thumb IsNot Nothing AndAlso availW >= 150 Then
                Dim bw As Integer = Math.Min(112, availW \ 2 - 4)
                Dim bh As Integer = 84
                Dim box As New Rectangle(lx, y + PadY, bw, bh)
                Using br As New SolidBrush(Color.White)
                    g.FillRectangle(br, box)
                End Using
                Dim sc As Single = Math.Min((bw - 2) / CSng(thumb.Width), (bh - 2) / CSng(thumb.Height))
                Dim iw As Integer = Math.Max(1, CInt(thumb.Width * sc))
                Dim ih As Integer = Math.Max(1, CInt(thumb.Height * sc))
                g.DrawImage(thumb, New Rectangle(box.X + (bw - iw) \ 2, box.Y + (bh - ih) \ 2, iw, ih))
                Using pen As New Pen(Palette.PaneGutter)
                    g.DrawRectangle(pen, box)
                End Using
                Dim ny As Integer = box.Bottom + 2
                Using br As New SolidBrush(Palette.Muted)
                    g.DrawString(sizeText, _small, br, New RectangleF(lx, ny, bw + 40, 14), _sfLine)
                End Using
                ny += 14
                Dim note As String = ImageNote(text, otherText)
                If note.Length > 0 Then
                    Using br As New SolidBrush(ModColor)
                        g.DrawString(note, _small, br, New RectangleF(lx, ny, Math.Max(bw, availW - 4), 14), _sfLine)
                    End Using
                End If
                textX = lx + bw + 10
                availW = Math.Max(40, availW - bw - 10)
            End If
            Dim lr As New RectangleF(textX, y + PadY, availW, h - PadY * 2)
            If kind = RowKind.Modified AndAlso segs IsNot Nothing Then HighlightSegs(g, shownText, segs, lr)
            Using br As New SolidBrush(Palette.Ink)
                g.DrawString(shownText, _font, br, lr, _sf)
            End Using
            If m.Success Then
                Using br As New SolidBrush(Palette.Muted)
                    g.DrawString(Loc.T("Khung trang A4 giả định, vị trí xấp xỉ"), _small, br, lx, y + h - PadY - 14)
                End Using
            End If
        End Sub

        ''' <summary>Ghi chú dưới ảnh bên B: ảnh khác hay cùng ảnh (so mã nội dung), to hơn / nhỏ hơn bao nhiêu % (so chiều rộng). Rỗng nếu bên A không có ảnh.</summary>
        Private Function ImageNote(textNew As String, textOld As String) As String
            If String.IsNullOrEmpty(textOld) Then Return ""
            Dim parts As New List(Of String)()
            Dim hn As System.Text.RegularExpressions.Match = HashRx.Match(textNew)
            Dim ho As System.Text.RegularExpressions.Match = HashRx.Match(textOld)
            If hn.Success AndAlso ho.Success Then parts.Add(If(String.Equals(hn.Groups(1).Value, ho.Groups(1).Value, StringComparison.Ordinal), Loc.T("cùng ảnh"), Loc.T("ảnh khác")))
            Dim mn As System.Text.RegularExpressions.Match = ObjRx.Match(textNew)
            Dim mo As System.Text.RegularExpressions.Match = ObjRx.Match(textOld)
            If mn.Success AndAlso mo.Success Then
                Dim wo As Single = Num(mo.Groups(3).Value)
                Dim wn As Single = Num(mn.Groups(3).Value)
                If wo > 0 AndAlso wn > 0 Then
                    Dim pct As Integer = CInt(Math.Round((wn / wo - 1) * 100))
                    If pct >= 1 Then parts.Add(String.Format(Loc.T("to hơn {0}%"), pct))
                    If pct <= -1 Then parts.Add(String.Format(Loc.T("nhỏ hơn {0}%"), -pct))
                End If
            End If
            Return String.Join(" · ", parts)
        End Function

        Private Sub HighlightSegs(g As Graphics, text As String, segs As List(Of DiffSegment), lr As RectangleF, Optional skip As Integer = 0)
            Dim ranges As New List(Of CharacterRange)()
            Dim pos As Integer = 0
            For Each s As DiffSegment In segs
                Dim len As Integer = Clean(s.Text).Length
                If s.Changed AndAlso len > 0 AndAlso ranges.Count < 32 Then
                    Dim st As Integer = pos - skip
                    Dim ln As Integer = len
                    If st < 0 Then
                        ln += st
                        st = 0
                    End If
                    If st + ln > text.Length Then ln = text.Length - st
                    If ln > 0 Then ranges.Add(New CharacterRange(st, ln))
                End If
                pos += len
            Next
            If ranges.Count = 0 Then Return
            Using sf As New StringFormat(_sf)
                sf.SetMeasurableCharacterRanges(ranges.ToArray())
                Dim tall As New RectangleF(lr.X, lr.Y, lr.Width, 4000)
                Dim regions As Region() = g.MeasureCharacterRanges(text, _font, tall, sf)
                Using br As New SolidBrush(Tint(ModColor, 110))
                    For Each rg As Region In regions
                        g.FillRegion(br, rg)
                        rg.Dispose()
                    Next
                End Using
            End Using
        End Sub

        Private Sub DrawTableRow(g As Graphics, it As PvDocItem, isOld As Boolean, tx As Integer, y As Integer)
            Dim r As DiffRow = it.Row
            Dim mine As String() = Cells(If(isOld, r.OldText, r.NewText))
            Dim other As String() = Cells(If(isOld, r.NewText, r.OldText))
            Dim n As Integer = Math.Max(1, Math.Max(mine.Length, other.Length))
            Dim cw As Integer = Math.Max(30, TextWidth() \ n)
            Using pen As New Pen(Palette.PaneGutter)
                For i As Integer = 0 To mine.Length - 1
                    If mine(i) = SpanMark Then Continue For
                    Dim span As Integer = 1
                    While i + span < mine.Length AndAlso mine(i + span) = SpanMark
                        span += 1
                    End While
                    Dim cr As New Rectangle(tx + i * cw, y + 1, cw * span, it.Height - 2)
                    Dim differs As Boolean = r.Kind = RowKind.Modified AndAlso (i >= other.Length OrElse Not String.Equals(mine(i), other(i), StringComparison.Ordinal))
                    If differs Then
                        Using br As New SolidBrush(Tint(ModColor, 120))
                            g.FillRectangle(br, cr)
                        End Using
                    End If
                    DrawCellBox(g, pen, cr, it.Borders, mine(i) = VMark)
                    If mine(i) <> VMark Then
                        Using br As New SolidBrush(Palette.Ink)
                            g.DrawString(mine(i), _font, br, New RectangleF(cr.X + 4, cr.Y + PadY - 1, cr.Width - 8, cr.Height - PadY), _sf)
                        End Using
                    End If
                Next
            End Using
        End Sub
    End Class

    ''' <summary>
    ''' Preview cho nhóm nội dung Word dạng dòng văn bản (hiện: Nội dung chính): mục lục các phần có khác biệt (Văn bản, Bảng 1..N),
    ''' hai cột A | B từ chính DiffEngine, đếm theo khối khác biệt như Compare, ẩn bớt dòng giống nhau xa vùng khác biệt. Không mở Word.
    ''' Vị trí báo theo cấu trúc (đoạn thứ n, bảng hàng r), không theo trang và dòng thật vì chưa dàn trang.
    ''' </summary>
    Public Class DocPreviewForm
        Inherits PreviewShell

        Private Const Context As Integer = 2
        Private ReadOnly _entry As String
        Private ReadOnly _res As DiffResult
        Private ReadOnly _sectionOf As Integer()
        Private ReadOnly _sections As New List(Of String)()
        Private ReadOnly _isTable As New List(Of Boolean)()
        Private ReadOnly _labelOld As String()
        Private ReadOnly _labelNew As String()
        Private ReadOnly _extraOld As String()
        Private ReadOnly _extraNew As String()
        Private ReadOnly _strip As PvDiffStrip
        Private ReadOnly _view As New PvDocView()
        Private ReadOnly _toc As New ListView()
        Private ReadOnly _detail As New ListView()
        Private ReadOnly _bar As New PvFilterBar()
        Private ReadOnly _detailAll As New List(Of ListViewItem)()
        Private ReadOnly _detailState As New Dictionary(Of ListViewItem, Integer)()
        Private _detailExtra As ListViewItem
        Private ReadOnly _detailEmpty As New Label()
        Private Shared ReadOnly FmtStripRx As New System.Text.RegularExpressions.Regex("⟨[^⟩]*⟩", System.Text.RegularExpressions.RegexOptions.Compiled)
        Private ReadOnly _note As PvNoteBox
        Private ReadOnly _mode As PvViewMode
        Private ReadOnly _tblBorder As New List(Of Boolean)()
        Private _capAText As String
        Private ReadOnly _canMerge As Boolean
        Private ReadOnly _capA As Label
        Private ReadOnly _capB As Label
        Private ReadOnly _cards As Boolean
        Private ReadOnly _formatText As Boolean
        Private _index As Integer
        Private _loading As Boolean

        ''' <summary>Tên phần hiển thị: dịch cả dạng "Bảng n".</summary>
        Private Shared Function SecName(s As String) As String
            If s.StartsWith("Bảng ", StringComparison.Ordinal) Then Return Loc.T("Bảng") & s.Substring(4)
            Return Loc.T(s)
        End Function

        Private Shared Function HeaderOf(r As DiffRow) As String
            Dim t As String = If(r.NewNo > 0, r.NewText, r.OldText)
            Return If(t IsNot Nothing AndAlso t.StartsWith("■ ", StringComparison.Ordinal), t.Substring(2), Nothing)
        End Function

        Public Sub New(entryName As String, textA As String, textB As String, startRow As Integer, nameA As String, nameB As String, Optional cards As Boolean = False, Optional formatText As Boolean = False, Optional objects As Boolean = False, Optional dispA As String = Nothing, Optional dispB As String = Nothing)
            _entry = entryName
            _cards = cards
            _formatText = formatText
            _res = DiffEngine.Compare(If(textA, ""), If(textB, ""))
            ' Nhóm Định dạng chữ: so sánh trên dòng chỉ có định dạng, nhưng vẽ bằng dòng có chữ
            Dim keepText As Boolean = Not formatText ' Bình luận, Hình, Nội dung chính: Display chỉ là dữ liệu kèm (neo, ảnh thu nhỏ, số thứ tự, kiểu bảng), không thay chữ
            If Not keepText AndAlso (dispA IsNot Nothing OrElse dispB IsNot Nothing) Then
                Dim la As String() = If(dispA, "").Split(ControlChars.Lf)
                Dim lb As String() = If(dispB, "").Split(ControlChars.Lf)
                For Each r As DiffRow In _res.Rows
                    If r.OldNo > 0 AndAlso r.OldNo <= la.Length Then r.OldText = la(r.OldNo - 1)
                    If r.NewNo > 0 AndAlso r.NewNo <= lb.Length Then r.NewText = lb(r.NewNo - 1)
                    r.OldSegs = Nothing
                    r.NewSegs = Nothing
                Next
            End If
            Dim n As Integer = _res.Rows.Count
            _sectionOf = New Integer(n - 1) {}
            _labelOld = New String(n - 1) {}
            _labelNew = New String(n - 1) {}
            _extraOld = New String(n - 1) {}
            _extraNew = New String(n - 1) {}
            If keepText AndAlso (dispA IsNot Nothing OrElse dispB IsNot Nothing) Then
                Dim xa As String() = If(dispA, "").Split(ControlChars.Lf)
                Dim xb As String() = If(dispB, "").Split(ControlChars.Lf)
                For i As Integer = 0 To n - 1
                    Dim rr As DiffRow = _res.Rows(i)
                    If rr.OldNo > 0 AndAlso rr.OldNo <= xa.Length Then _extraOld(i) = xa(rr.OldNo - 1)
                    If rr.NewNo > 0 AndAlso rr.NewNo <= xb.Length Then _extraNew(i) = xb(rr.NewNo - 1)
                Next
            End If
            Dim cur As Integer = -1
            Dim paraOld As Integer = 0, paraNew As Integer = 0, rowOld As Integer = 0, rowNew As Integer = 0
            For i As Integer = 0 To n - 1
                Dim r As DiffRow = _res.Rows(i)
                Dim h As String = HeaderOf(r)
                If h IsNot Nothing Then
                    _sections.Add(h)
                    _isTable.Add(h.IndexOf("Bảng ", StringComparison.Ordinal) >= 0)
                    cur = _sections.Count - 1
                    rowOld = 0 : rowNew = 0
                ElseIf cur < 0 Then
                    _sections.Add(If(cards, "Bình luận", If(formatText, "Định dạng chữ", If(objects, "Hình nổi, ảnh và control", "Văn bản"))))
                    _isTable.Add(False)
                    cur = 0
                End If
                _sectionOf(i) = cur
                If h Is Nothing Then
                    If _isTable(cur) Then
                        If r.OldNo > 0 Then
                            rowOld += 1
                            _labelOld(i) = "h" & rowOld
                        End If
                        If r.NewNo > 0 Then
                            rowNew += 1
                            _labelNew(i) = "h" & rowNew
                        End If
                    Else
                        If r.OldNo > 0 Then
                            paraOld += 1
                            _labelOld(i) = If(cards, "BL", If(Loc.IsJa, "段", "Đ")) & paraOld
                        End If
                        If r.NewNo > 0 Then
                            paraNew += 1
                            _labelNew(i) = If(cards, "BL", If(Loc.IsJa, "段", "Đ")) & paraNew
                        End If
                    End If
                End If
            Next
            ' Kiểu bảng: cờ viền lấy từ dòng tiêu đề của từng bảng (Display "tb" + ký tự 31 + 1 hoặc 0); không có dữ liệu thì vẽ viền như trước
            For s As Integer = 0 To _sections.Count - 1
                _tblBorder.Add(True)
            Next
            For i As Integer = 0 To n - 1
                If HeaderOf(_res.Rows(i)) Is Nothing Then Continue For
                Dim rawB As String = If(String.IsNullOrEmpty(_extraNew(i)), _extraOld(i), _extraNew(i))
                If rawB IsNot Nothing AndAlso rawB.StartsWith("tb" & ChrW(31), StringComparison.Ordinal) Then _tblBorder(_sectionOf(i)) = rawB.EndsWith("1", StringComparison.Ordinal)
            Next
            _index = 0
            For k As Integer = 0 To _res.Hunks.Count - 1
                If startRow >= _res.Hunks(k).First AndAlso startRow <= _res.Hunks(k).Last Then _index = k
            Next

            Text = "Preview · " & Loc.T(entryName)

            Dim top As Panel = TopBar
            ' Ô chọn kiểu xem (v1.57.0) thay ô "Ẩn phần giống nhau": A | B = đủ nội dung, Hợp nhất = một cột, Chỉ khác biệt = ẩn đoạn giống nhau (mặc định như trước)
            _canMerge = Not (formatText OrElse objects)
            _mode = New PvViewMode()
            _mode.SelectedIndex = PvViewMode.ModeDiffOnly
            _mode.SetModeEnabled(PvViewMode.ModeMerged, _canMerge, If(_canMerge, "", Loc.T("Nhóm này chưa có kiểu Hợp nhất")))
            TopPill = PvViewMode.HostOf(_mode)
            top.Controls.Add(TopPill)
            LayoutTopBar()

            ' Hàng cuối giống PreviewForm: ghi chú bên trái, nút Trước / Sau / Đóng sát lề phải (ghi chú không bao giờ đè lên nút)
            Dim bottom As New Panel() With {.Dock = DockStyle.Bottom, .Height = 56, .BackColor = Color.Transparent}
            Dim btnHost As New Panel() With {.Dock = DockStyle.Right, .BackColor = Color.Transparent, .Width = BtnClose.Width + BtnNext.Width + BtnPrev.Width + 16 + 16}
            BtnClose.Location = New Point(btnHost.Width - BtnClose.Width, 6) : BtnClose.Anchor = AnchorStyles.Top Or AnchorStyles.Right
            BtnNext.Location = New Point(BtnClose.Left - BtnNext.Width - 8, 6) : BtnNext.Anchor = AnchorStyles.Top Or AnchorStyles.Right
            BtnPrev.Location = New Point(BtnNext.Left - BtnPrev.Width - 8, 6) : BtnPrev.Anchor = AnchorStyles.Top Or AnchorStyles.Right
            btnHost.Controls.AddRange(New Control() {BtnPrev, BtnNext, BtnClose})
            ' Ghi chú dùng chung PvNoteBox với PreviewForm (ô màu mẫu {b1} {b2} {b3} {or}, tự xuống dòng)
            _note = New PvNoteBox() With {.Dock = DockStyle.Fill}
            Dim noteHost As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Color.Transparent, .Padding = New Padding(0, 6, 8, 0)}
            noteHost.Controls.Add(_note)
            bottom.Controls.Add(noteHost)
            ' Ghi chú xuống dòng nhiều hơn khi cửa sổ hẹp: hàng cuối cao thêm cho vừa, không để chữ bị cắt
            Dim fitBottom As Action = Sub()
                                          If _note.Width < 60 Then Return
                                          Dim hh As Integer = Math.Max(56, _note.NeededHeight(_note.Width) + 8)
                                          If bottom.Height <> hh Then
                                              bottom.Height = hh
                                              bottom.PerformLayout()
                                          End If
                                      End Sub
            ' Chạy sau khi bố cục hiện tại xong (đổi chiều cao ngay trong lúc đang bố cục thì ô ghi chú bị trễ một nhịp)
            AddHandler _note.Resize, Sub() If IsHandleCreated Then BeginInvoke(fitBottom)
            AddHandler _note.TextChanged, Sub() If IsHandleCreated Then BeginInvoke(fitBottom)
            bottom.Controls.Add(btnHost)

            _toc.Dock = DockStyle.Left
            _toc.Width = 220
            _toc.View = View.Details
            _toc.FullRowSelect = True
            _toc.HideSelection = False
            _toc.MultiSelect = False
            PvListCopy.Attach(_toc)
            _toc.BorderStyle = BorderStyle.FixedSingle
            _toc.BackColor = Palette.Surface
            _toc.ForeColor = Palette.Ink
            _toc.Font = New Font(Loc.FontName, 9.75F)
            _toc.HeaderStyle = ColumnHeaderStyle.Nonclickable
            _toc.Columns.Add(Loc.T("Phần có khác biệt"), 150)
            _toc.Columns.Add(Loc.T("Khối"), 50)
            Palette.SkinNative(_toc)

            Dim cap As New Panel() With {.Dock = DockStyle.Top, .Height = 24, .BackColor = Color.Transparent}
            _capA = New Label() With {.AutoSize = True, .ForeColor = Palette.Muted, .BackColor = Color.Transparent, .Text = Loc.T("A · Cũ") & " — " & nameA}
            _capB = New Label() With {.AutoSize = True, .ForeColor = Palette.Muted, .BackColor = Color.Transparent, .Text = Loc.T("B · Mới") & " — " & nameB}
            cap.Controls.AddRange(New Control() {_capA, _capB})
            _view.Dock = DockStyle.Fill
            _view.CardMode = cards
            _view.FormatMode = formatText
            _view.ObjectMode = objects
            _toc.Visible = Not cards
            Dim center As New Panel() With {.Dock = DockStyle.Fill, .Padding = New Padding(10, 0, 0, 0), .BackColor = Color.Transparent}
            center.Controls.Add(_view)
            _strip = New PvDiffStrip(_view)
            center.Controls.Add(_strip)
            center.Controls.Add(cap)
            AddHandler cap.Resize, Sub() PlaceCaptions()
            AddHandler _view.Resize, Sub() PlaceCaptions()

            Controls.Add(center)
            ' Bảng chi tiết khối đang xem (Vị trí, Thành phần, Cũ, Mới, Loại), nằm trên hàng nút; bấm một dòng thì cuộn tới dòng đó
            _detail.Dock = DockStyle.Bottom
            _detail.Height = 124
            _detail.View = View.Details
            _detail.FullRowSelect = True
            _detail.HideSelection = False
            _detail.MultiSelect = False
            PvListCopy.Attach(_detail)
            _detail.BorderStyle = BorderStyle.FixedSingle
            _detail.BackColor = Palette.Surface
            _detail.ForeColor = Palette.Ink
            _detail.Font = New Font(Loc.FontName, 9.5F)
            _detail.HeaderStyle = ColumnHeaderStyle.Nonclickable
            _detail.OwnerDraw = False
            _detail.Columns.Add(Loc.T("Vị trí"), 120)
            _detail.Columns.Add(Loc.T("Thành phần"), 130)
            _detail.Columns.Add(Loc.T("Cũ"), 240)
            _detail.Columns.Add(Loc.T("Mới"), 240)
            _detail.Columns.Add(Loc.T("Loại"), 80)
            Palette.SkinNative(_detail)
            AddHandler _detail.Resize, Sub() FitDetailColumns()
            AddHandler _detail.SelectedIndexChanged, Sub()
                                                         If _loading OrElse _detail.SelectedItems.Count = 0 Then Return
                                                         Dim ri As Integer = CInt(_detail.SelectedItems(0).Tag)
                                                         If ri >= 0 Then _view.ScrollToRow(ri)
                                                     End Sub
            Dim detailGap As New Panel() With {.Dock = DockStyle.Bottom, .Height = 6, .BackColor = Color.Transparent}
            ' Thanh lọc Sửa/Thêm/Xóa và ô tìm nằm sát phía trên bảng chi tiết (v1.55.0)
            AddHandler _bar.Changed, Sub() ApplyDetailFilter()
            _detailEmpty.AutoSize = False
            _detailEmpty.TextAlign = ContentAlignment.MiddleCenter
            _detailEmpty.ForeColor = Palette.Muted
            _detailEmpty.BackColor = Palette.Surface
            _detailEmpty.Text = Loc.T("Không có dòng nào khớp bộ lọc")
            _detailEmpty.Visible = False
            _detail.Controls.Add(_detailEmpty)
            AddHandler _detail.Resize, Sub() _detailEmpty.SetBounds(2, 30, Math.Max(20, _detail.ClientSize.Width - 4), 24)

            Controls.Add(_toc)
            Controls.Add(detailGap)
            Controls.Add(_bar)
            Controls.Add(_detail)
            Controls.Add(bottom)
            Controls.Add(top)
            center.BringToFront()
            Loc.Apply(Me)
            Palette.Skin(Me)

            FillToc()
            AddHandler _toc.SelectedIndexChanged, Sub() OnTocPicked()
            AddHandler _mode.Changed, Sub()
                                          _view.MergeMode = (_mode.SelectedIndex = PvViewMode.ModeMerged)
                                          PlaceCaptions()
                                          If Not _loading Then Rebuild(True)
                                      End Sub
            AddHandler Shown, Sub()
                                  PlaceCaptions()
                                  Rebuild(True)
                              End Sub
        End Sub

        Private Sub PlaceCaptions()
            Dim pw As Integer = _view.PaneWidthPx
            Dim gp As Integer = _view.GutterPx
            _capA.Location = New Point(gp, 4)
            _capB.Location = New Point(pw + CInt(6 * _view.UserZoom) + gp, 4)
            ' Hợp nhất: một cột, chú thích chung
            Dim merged As Boolean = _view.MergeMode
            _capB.Visible = Not merged
            If _capAText Is Nothing Then _capAText = _capA.Text
            _capA.Text = If(merged, Loc.T("Hợp nhất") & ": " & _capAText.Substring(_capAText.IndexOf(" — ", StringComparison.Ordinal) + 3) & " → " & _capB.Text.Substring(_capB.Text.IndexOf(" — ", StringComparison.Ordinal) + 3), _capAText)
        End Sub

        Protected Overrides Function ZoomTargets() As IEnumerable(Of Control)
            Return New Control() {_view}
        End Function

        Protected Overrides Sub ApplyZoom(z As Single)
            _view.UserZoom = z
            PlaceCaptions()
        End Sub

        Private Sub FillToc()
            _toc.Items.Clear()
            Dim counts(_sections.Count - 1) As Integer
            For Each h As DiffHunk In _res.Hunks
                counts(_sectionOf(h.First)) += 1
            Next
            Dim same As Integer = 0
            For s As Integer = 0 To _sections.Count - 1
                If counts(s) = 0 Then
                    same += 1
                    Continue For
                End If
                Dim li As New ListViewItem(SecName(_sections(s)))
                li.SubItems.Add(counts(s).ToString())
                li.Tag = s
                _toc.Items.Add(li)
            Next
            If same > 0 Then
                Dim li As New ListViewItem(String.Format(Loc.T("({0} phần giống nhau)"), same)) With {.ForeColor = Palette.Muted, .Tag = -1}
                li.SubItems.Add("")
                _toc.Items.Add(li)
            End If
        End Sub

        Private Sub OnTocPicked()
            If _loading OrElse _toc.SelectedItems.Count = 0 Then Return
            Dim s As Integer = CInt(_toc.SelectedItems(0).Tag)
            If s < 0 Then Return
            For k As Integer = 0 To _res.Hunks.Count - 1
                If _sectionOf(_res.Hunks(k).First) = s Then
                    _index = k
                    Rebuild(True)
                    Return
                End If
            Next
        End Sub

        Protected Overrides Sub MoveBlock(delta As Integer)
            Dim n As Integer = _index + delta
            If n < 0 OrElse n >= _res.Hunks.Count Then Return
            _index = n
            Rebuild(True)
        End Sub

        ' Cột Vị trí, Thành phần, Loại cố định; Cũ và Mới chia đều phần còn lại
        Private Sub FitDetailColumns()
            If _detail.Columns.Count < 5 Then Return
            _detail.Columns(0).Width = 120
            _detail.Columns(1).Width = 150
            _detail.Columns(4).Width = 80
            Dim rest As Integer = Math.Max(120, _detail.ClientSize.Width - 120 - 150 - 80 - SystemInformation.VerticalScrollBarWidth - 4)
            _detail.Columns(2).Width = rest \ 2
            _detail.Columns(3).Width = rest - rest \ 2
        End Sub

        ' Rút gọn một dòng thành một đoạn ngắn: bỏ mã định dạng ⟨...⟩ và phần đầu "[...] ▸ " của nhóm Định dạng chữ, chỉ lấy dòng đầu
        Private Function Snippet(s As String) As String
            If String.IsNullOrEmpty(s) Then Return ""
            Dim v As String = Loc.TWord(s).Replace(vbTab, " ")
            Dim k As Integer = v.IndexOf(" ▸ ", StringComparison.Ordinal)
            If v.StartsWith("[", StringComparison.Ordinal) AndAlso k > 0 Then v = v.Substring(k + 3)
            ' Nhóm Định dạng chữ: hai bên có thể cùng chữ, nên kèm các kiểu định dạng để thấy chỗ khác
            Dim sigs As New List(Of String)()
            If _formatText Then
                For Each m As System.Text.RegularExpressions.Match In FmtStripRx.Matches(v)
                    Dim sg As String = m.Value.Substring(1, m.Value.Length - 2)
                    If sg.Length > 0 AndAlso Not sigs.Contains(sg) Then sigs.Add(sg)
                Next
            End If
            v = FmtStripRx.Replace(v, "")
            Dim nl As Integer = v.IndexOfAny(New Char() {ControlChars.Cr, ControlChars.Lf})
            If nl >= 0 Then v = v.Substring(0, nl) & " …"
            If v.Length > 60 AndAlso sigs.Count > 0 Then v = v.Substring(0, 60) & "…"
            If v.Length > 120 Then v = v.Substring(0, 120) & "…"
            If sigs.Count > 0 Then v &= "  [" & String.Join(" | ", sigs.Select(Function(x) Loc.TWordSig(x))) & "]"
            Return v
        End Function
        Private Shared Function KindText(k As RowKind) As String
            Select Case k
                Case RowKind.Added : Return Loc.T("Thêm")
                Case RowKind.Deleted : Return Loc.T("Xóa")
                Case RowKind.Moved : Return Loc.T("Di chuyển")
                Case Else : Return Loc.T("Sửa")
            End Select
        End Function

        Private Shared Function KindColor(k As RowKind) As Color
            Select Case k
                Case RowKind.Added : Return PvCellGrid.StateColor(2)
                Case RowKind.Deleted : Return PvCellGrid.StateColor(3)
                Case Else : Return PvCellGrid.StateColor(1)
            End Select
        End Function

        ' Dựng lại bảng chi tiết cho khối đang xem (mỗi hàng khác nhau của khối là một dòng, tối đa 300 dòng)
        Private Sub FillDetail(hk As DiffHunk)
            _detailAll.Clear()
            _detailState.Clear()
            _detailExtra = Nothing
            Dim nEdit As Integer = 0, nAdd As Integer = 0, nDel As Integer = 0
            Try
                Dim count As Integer = 0, extra As Integer = 0
                For i As Integer = hk.First To hk.Last
                    Dim r As DiffRow = _res.Rows(i)
                    If r.Kind = RowKind.Same OrElse HeaderOf(r) IsNot Nothing Then Continue For
                    If count >= 300 Then
                        extra += 1
                        Continue For
                    End If
                    count += 1
                    Dim la As String = _labelOld(i), lb As String = _labelNew(i)
                    Dim pos As String = If(r.OldNo > 0 AndAlso r.NewNo > 0, "A " & la & " · B " & lb, If(r.OldNo > 0, "A " & la, "B " & lb))
                    Dim li As New ListViewItem(pos) With {.Tag = i, .UseItemStyleForSubItems = False}
                    li.SubItems.Add(SecName(_sections(_sectionOf(i))))
                    li.SubItems.Add(If(r.OldNo > 0, Snippet(r.OldText), ""))
                    li.SubItems.Add(If(r.NewNo > 0, Snippet(r.NewText), ""))
                    Dim ks As ListViewItem.ListViewSubItem = li.SubItems.Add(KindText(r.Kind))
                    ks.ForeColor = KindColor(r.Kind)
                    ks.Font = New Font(_detail.Font, FontStyle.Bold)
                    Dim st As Integer = If(r.Kind = RowKind.Added, 2, If(r.Kind = RowKind.Deleted, 3, 1))
                    If st = 1 Then nEdit += 1 Else If st = 2 Then nAdd += 1 Else nDel += 1
                    _detailAll.Add(li)
                    _detailState(li) = st
                Next
                If extra > 0 Then
                    _detailExtra = New ListViewItem(String.Format(Loc.T("… và {0} dòng nữa"), extra)) With {.Tag = -1, .ForeColor = Palette.Muted}
                End If
            Finally
                _bar.SetCounts(_detailAll.Count, nEdit, nAdd, nDel)
            End Try
            ApplyDetailFilter()
            FitDetailColumns()
        End Sub

        ' Dựng lại bảng chi tiết theo bộ lọc (trạng thái và chữ tìm trong bốn cột đầu); dòng "… và n dòng nữa" chỉ hiện khi không lọc
        Private Sub ApplyDetailFilter()
            Dim shown As Integer = 0
            _detail.BeginUpdate()
            Try
                _detail.Items.Clear()
                For Each li As ListViewItem In _detailAll
                    If _bar.Accepts(_detailState(li), li.SubItems(0).Text, li.SubItems(1).Text, li.SubItems(2).Text, li.SubItems(3).Text) Then
                        _detail.Items.Add(li)
                        shown += 1
                    End If
                Next
                If _detailExtra IsNot Nothing AndAlso Not _bar.Active Then _detail.Items.Add(_detailExtra)
            Finally
                _detail.EndUpdate()
            End Try
            _bar.SetShown(shown, _detailAll.Count)
            _detailEmpty.Visible = shown = 0 AndAlso _detailAll.Count > 0
            _detailEmpty.SetBounds(2, 30, Math.Max(20, _detail.ClientSize.Width - 4), 24)
            _detailEmpty.BringToFront()
        End Sub

        Private Sub Rebuild(scroll As Boolean)
            If _res.Hunks.Count = 0 Then
                TitleLabel.Text = Loc.T("Không có khối khác biệt")
                Return
            End If
            _loading = True
            Try
                ' Danh sách đoạn chỉ đổi khi bật/tắt ô Ẩn phần giống nhau (v1.55.0): chuyển khối chỉ đổi thanh cam và cuộn, không bố cục lại cả tài liệu
                Dim hideKey As Integer = If(_mode.SelectedIndex = PvViewMode.ModeDiffOnly, 1, 0)
                If _itemsKey <> hideKey Then BuildItems()
                _itemsKey = hideKey
                _view.SetCurrent(_res.Hunks(_index).First, _res.Hunks(_index).Last)
                RebuildRest(scroll)
            Finally
                _loading = False
            End Try
        End Sub

        Private _itemsKey As Integer = -1

        Private Sub BuildItems()
            Do
                Dim n As Integer = _res.Rows.Count
                Dim show(n - 1) As Boolean
                If _mode.SelectedIndex <> PvViewMode.ModeDiffOnly Then
                    For i As Integer = 0 To n - 1
                        show(i) = True
                    Next
                Else
                    For i As Integer = 0 To n - 1
                        If _res.Rows(i).Kind <> RowKind.Same Then
                            For j As Integer = Math.Max(0, i - Context) To Math.Min(n - 1, i + Context)
                                show(j) = True
                            Next
                        End If
                    Next
                End If
                Dim items As New List(Of PvDocItem)()
                Dim lastSection As Integer = -1
                Dim hidden As Integer = 0
                For i As Integer = 0 To n - 1
                    Dim r As DiffRow = _res.Rows(i)
                    If HeaderOf(r) IsNot Nothing Then Continue For
                    If Not show(i) Then
                        hidden += 1
                        Continue For
                    End If
                    If hidden > 0 Then
                        items.Add(New PvDocItem With {.Kind = 2, .Text = String.Format(Loc.T("… {0} dòng giống nhau …"), hidden)})
                        hidden = 0
                    End If
                    Dim s As Integer = _sectionOf(i)
                    If s <> lastSection Then
                        items.Add(New PvDocItem With {.Kind = 1, .Text = "■ " & SecName(_sections(s))})
                        lastSection = s
                    End If
                    items.Add(New PvDocItem With {.Kind = 0, .Row = r, .RowIndex = i, .IsTable = _isTable(s), .IsPage = String.Equals(_sections(s), "Thiết lập trang", StringComparison.Ordinal), .LabelOld = _labelOld(i), .LabelNew = _labelNew(i), .ExtraOld = If(_extraOld(i), ""), .ExtraNew = If(_extraNew(i), ""), .Borders = _tblBorder(s)})
                Next
                If hidden > 0 Then items.Add(New PvDocItem With {.Kind = 2, .Text = String.Format(Loc.T("… {0} dòng giống nhau …"), hidden)})
                _view.SetItems(items)
            Loop While False
        End Sub

        Private Sub RebuildRest(scroll As Boolean)
            Try
                Dim hk As DiffHunk = _res.Hunks(_index)
                If scroll Then _view.ScrollToRow(hk.First)

                Dim sec As Integer = _sectionOf(hk.First)
                Dim posA As String = _labelOld(hk.First)
                Dim posB As String = _labelNew(hk.First)
                TitleLabel.Text = Loc.T("Khối") & " " & (_index + 1) & " / " & _res.Hunks.Count & " · " & SecName(_sections(sec))
                _note.Text = If(_cards, Loc.T("Vị trí theo thứ tự bình luận (BL = bình luận thứ n), không theo trang và dòng thật."),
                               Loc.T("Vị trí theo cấu trúc (Đ = đoạn thứ n, h = hàng thứ r của bảng), không theo trang và dòng thật.")) & vbLf &
                             Loc.T("Khối đang xem") & ": A " & If(String.IsNullOrEmpty(posA), "–", posA) & " · B " & If(String.IsNullOrEmpty(posB), "–", posB) & vbLf &
                             Loc.T("{b1}Xanh dương: đổi  {b2}Xanh lục: thêm  {b3}Đỏ: bỏ  {or}Thanh cam: khối đang xem")
                FillDetail(hk)
                SetNav(_index, _res.Hunks.Count)
                For Each li As ListViewItem In _toc.Items
                    li.Selected = CInt(li.Tag) = sec
                Next
            Finally
                _loading = False
            End Try
        End Sub
    End Class

End Namespace
