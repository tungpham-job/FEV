Imports System.Drawing
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>Preview bản vẽ .dwg: danh sách chỗ khác bên trái, hình A | B (hoặc Hợp nhất, Chỉ khác biệt), bảng chi tiết có lọc bên dưới.</summary>
    Friend NotInheritable Class DwgPreviewForm
        Inherits PreviewShell

        Private ReadOnly _items As List(Of CompareItem)
        Private ReadOnly _fileA As String
        Private ReadOnly _fileB As String
        Private _itemIndex As Integer
        Private _cur As Integer
        Private _syncing As Boolean
        Private _zoomApplied As Single = 1.0F

        Private ReadOnly _camera As New DwgCamera()
        Private ReadOnly _viewA As DwgView
        Private ReadOnly _viewB As DwgView
        Private ReadOnly _panes As TableLayoutPanel
        Private ReadOnly _blocks As DataGridView
        Private ReadOnly _table As DataGridView
        Private ReadOnly _filter As PvFilterBar
        Private ReadOnly _mode As PvViewMode
        Private ReadOnly _chkMark As CheckBox
        Private ReadOnly _btnPrevItem As RoundButton
        Private ReadOnly _btnNextItem As RoundButton
        Private ReadOnly _lblItem As Label

        Private Shared ReadOnly KindNames As String() = {"", "Sửa", "Thêm", "Xóa", "Di chuyển"}

        Private Shared Function KindColor(k As DwgDiffKind) As Color
            If k = DwgDiffKind.Moved Then Return Color.FromArgb(&HC9, &H97, &H0)
            Return PvCellGrid.StateColor(CInt(k))
        End Function

        ''' <summary>items: các dòng bản vẽ đang hiện trong danh sách; start: dòng được mở.</summary>
        Public Sub New(items As List(Of CompareItem), start As CompareItem, fileA As String, fileB As String)
            _items = items
            _itemIndex = Math.Max(0, items.IndexOf(start))
            _fileA = fileA
            _fileB = fileB

            _btnPrevItem = NewButton("‹ Mục trước")
            _btnNextItem = NewButton("Mục sau ›")
            _lblItem = New Label() With {.AutoSize = True, .BackColor = Color.Transparent}
            Dim btnHtml As RoundButton = NewButton("Xuất HTML")
            _chkMark = New CheckBox() With {.Text = Loc.T("Khoanh chỗ khác"), .AutoSize = True, .Checked = True, .BackColor = Color.Transparent}
            For Each c As Control In New Control() {_btnPrevItem, _lblItem, _btnNextItem, btnHtml, _chkMark}
                TopChecks.Add(c)
                TopBar.Controls.Add(c)
            Next
            _mode = New PvViewMode()
            TopPill = PvViewMode.HostOf(_mode)
            TopBar.Controls.Add(TopPill)

            _viewA = New DwgView(_camera) With {.Dock = DockStyle.Fill, .Margin = New Padding(0, 0, 4, 0)}
            _viewB = New DwgView(_camera) With {.Dock = DockStyle.Fill, .Margin = New Padding(4, 0, 0, 0)}
            _panes = New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 1}
            _panes.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
            _panes.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
            _panes.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
            _panes.Controls.Add(_viewA, 0, 0)
            _panes.Controls.Add(_viewB, 1, 0)

            _blocks = NewGrid({"Khối", "Vị trí"}, {26, 74})
            _blocks.Dock = DockStyle.Left
            _blocks.Width = 210
            _table = NewGrid({"Vị trí", "Thành phần", "Đối tượng", "Cũ", "Mới", "Loại"}, {20, 14, 18, 20, 20, 8})
            _table.Dock = DockStyle.Bottom
            _table.Height = 160
            _filter = New PvFilterBar(True)

            Dim bottom As New Panel() With {.Dock = DockStyle.Bottom, .Height = 44, .BackColor = Color.Transparent}
            Dim note As New Label() With {
                .Text = Loc.T("Xanh dương: sửa · Xanh lá: thêm · Đỏ: xóa · Vàng: di chuyển · Cam: khối đang xem · Kéo chuột để dời, lăn chuột để phóng to"),
                .AutoSize = False, .Location = New Point(0, 8), .Height = 34, .ForeColor = Palette.Muted, .BackColor = Color.Transparent}
            Dim btnFit As RoundButton = NewButton("Toàn bản vẽ")
            Dim buttons As RoundButton() = {btnFit, BtnPrev, BtnNext, BtnClose}
            bottom.Controls.Add(note)
            bottom.Controls.AddRange(buttons)
            AddHandler bottom.Resize,
                Sub()
                    Dim x As Integer = bottom.ClientSize.Width
                    For i As Integer = buttons.Length - 1 To 0 Step -1
                        x -= buttons(i).Width
                        buttons(i).Location = New Point(x, bottom.ClientSize.Height - buttons(i).Height)
                        x -= 8
                    Next
                    note.Width = Math.Max(0, x - 4)
                End Sub

            Dim middle As New Panel() With {.Dock = DockStyle.Fill, .Padding = New Padding(0, 8, 0, 4)}
            Dim gap As New Panel() With {.Dock = DockStyle.Left, .Width = 8}
            middle.Controls.Add(_panes)
            middle.Controls.Add(gap)
            middle.Controls.Add(_blocks)
            ' Thứ tự thêm quyết định thứ tự Dock: thêm sau thì nằm ngoài cùng
            Controls.Add(middle)
            Controls.Add(_filter)
            Controls.Add(_table)
            Controls.Add(bottom)
            Controls.Add(TopBar)

            AddHandler _btnPrevItem.Click, Sub() GoItem(-1)
            AddHandler _btnNextItem.Click, Sub() GoItem(1)
            AddHandler btnHtml.Click, Sub() ExportHtml()
            AddHandler _chkMark.CheckedChanged, Sub() Render()
            AddHandler _mode.Changed, Sub() Render()
            AddHandler btnFit.Click, Sub() FitAll()
            AddHandler _filter.Changed, Sub() FillTable()
            AddHandler _table.SelectionChanged, Sub() OnPick(_table)
            AddHandler _blocks.SelectionChanged, Sub() OnPick(_blocks)
        End Sub

        Private Shared Function NewGrid(headers As String(), weights As Integer()) As DataGridView
            Dim g As New DataGridView() With {
                .ReadOnly = True, .AllowUserToAddRows = False, .AllowUserToDeleteRows = False, .AllowUserToResizeRows = False,
                .RowHeadersVisible = False, .SelectionMode = DataGridViewSelectionMode.FullRowSelect, .MultiSelect = False,
                .AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, .BackgroundColor = Palette.Surface,
                .BorderStyle = BorderStyle.FixedSingle, .CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                .GridColor = Palette.RowLine, .EnableHeadersVisualStyles = False, .ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                .ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing, .ColumnHeadersHeight = 26}
            g.DefaultCellStyle.BackColor = Palette.Surface
            g.DefaultCellStyle.ForeColor = Palette.Ink
            g.DefaultCellStyle.SelectionBackColor = Palette.RowCurrent
            g.DefaultCellStyle.SelectionForeColor = Palette.Ink
            g.ColumnHeadersDefaultCellStyle.BackColor = Palette.Surface
            g.ColumnHeadersDefaultCellStyle.ForeColor = Palette.Muted
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Palette.Surface
            g.RowTemplate.Height = 23
            For i As Integer = 0 To headers.Length - 1
                g.Columns.Add(New DataGridViewTextBoxColumn() With {.HeaderText = Loc.T(headers(i)), .FillWeight = weights(i), .SortMode = DataGridViewColumnSortMode.NotSortable})
            Next
            Return g
        End Function

        Private ReadOnly Property Data As DwgResult
            Get
                Return _items(_itemIndex).Drawing
            End Get
        End Property

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            LayoutTopBar()
            LoadItem()
        End Sub

        Private Sub GoItem(delta As Integer)
            Dim i As Integer = _itemIndex + delta
            If i < 0 OrElse i >= _items.Count Then Return
            _itemIndex = i
            LoadItem()
        End Sub

        Private Sub LoadItem()
            Text = "Preview — " & _items(_itemIndex).Name
            _lblItem.Text = Loc.T("Mục") & " " & (_itemIndex + 1) & " / " & _items.Count
            _btnPrevItem.Enabled = _itemIndex > 0
            _btnNextItem.Enabled = _itemIndex < _items.Count - 1
            _filter.ResetFilter()
            _cur = 0
            _syncing = True
            _blocks.Rows.Clear()
            For i As Integer = 0 To Data.Diffs.Count - 1
                Dim idx As Integer = _blocks.Rows.Add(i + 1, Data.Diffs(i).Subject)
                _blocks.Rows(idx).Cells(0).Style.ForeColor = KindColor(Data.Diffs(i).Kind)
                _blocks.Rows(idx).Cells(0).Style.SelectionForeColor = KindColor(Data.Diffs(i).Kind)
            Next
            _syncing = False
            FillTable()
            LayoutTopBar()
            FitAll()
            If Data.Diffs.Count > 0 Then SelectBlock(0) Else Render()
        End Sub

        Private Sub FillTable()
            _syncing = True
            Dim d As List(Of DwgDiff) = Data.Diffs
            ' Thanh lọc: 1 sửa, 2 thêm, 3 xóa, 4 di chuyển
            _filter.SetCounts(d.Count, CountOf(DwgDiffKind.Changed), CountOf(DwgDiffKind.Added), CountOf(DwgDiffKind.Deleted), CountOf(DwgDiffKind.Moved))
            _table.Rows.Clear()
            For i As Integer = 0 To d.Count - 1
                Dim x As DwgDiff = d(i)
                Dim kind As String = Loc.T(KindNames(CInt(x.Kind)))
                If Not _filter.Accepts(CInt(x.Kind), x.Where, x.Part, x.Subject, x.OldText, x.NewText, kind) Then Continue For
                Dim r As Integer = _table.Rows.Add(x.Where, x.Part, x.Subject, x.OldText, x.NewText, kind)
                _table.Rows(r).Tag = i
                _table.Rows(r).Cells(5).Style.ForeColor = KindColor(x.Kind)
                _table.Rows(r).Cells(5).Style.SelectionForeColor = KindColor(x.Kind)
            Next
            _filter.SetShown(_table.Rows.Count, d.Count)
            _table.ClearSelection()
            For Each row As DataGridViewRow In _table.Rows
                If CInt(row.Tag) = _cur Then row.Selected = True
            Next
            _syncing = False
        End Sub

        Private Function CountOf(k As DwgDiffKind) As Integer
            Return Data.Diffs.Where(Function(x) x.Kind = k).Count()
        End Function

        Private Sub OnPick(grid As DataGridView)
            If _syncing OrElse grid.SelectedRows.Count = 0 Then Return
            Dim row As DataGridViewRow = grid.SelectedRows(0)
            SelectBlock(If(grid Is _table, CInt(row.Tag), row.Index))
        End Sub

        Protected Overrides Sub MoveBlock(delta As Integer)
            SelectBlock(_cur + delta)
        End Sub

        Private Sub SelectBlock(i As Integer)
            If i < 0 OrElse i >= Data.Diffs.Count Then Return
            _cur = i
            _syncing = True
            _blocks.ClearSelection()
            _blocks.Rows(i).Selected = True
            _blocks.CurrentCell = _blocks.Rows(i).Cells(0)
            _table.ClearSelection()
            For Each row As DataGridViewRow In _table.Rows
                If CInt(row.Tag) <> i Then Continue For
                _table.CurrentCell = row.Cells(0)
                row.Selected = True
            Next
            _syncing = False
            ' Đưa khối vào giữa, phóng vừa đủ để còn thấy xung quanh
            Dim b As RectangleF = BoundsOf(Data.Diffs(i))
            Dim w As Double = Math.Max(b.Width * 3, _sheet.Width / 7.0)
            Dim h As Double = Math.Max(b.Height * 3, _sheet.Height / 7.0)
            Look(b.Left + b.Width / 2.0, b.Top + b.Height / 2.0, w, h)
            Render()
        End Sub

        Private _sheet As RectangleF

        Private Sub Look(cx As Double, cy As Double, w As Double, h As Double)
            Dim v As Control = _viewA
            _camera.CenterX = cx
            _camera.CenterY = cy
            _camera.Scale = Math.Min(Math.Max(50, v.Width) / Math.Max(0.001, w), Math.Max(50, v.Height) / Math.Max(0.001, h))
            _camera.Notify()
        End Sub

        Private Sub FitAll()
            _sheet = Union(Data.A.SelectMany(Function(e) e.Prims).Concat(Data.B.SelectMany(Function(e) e.Prims)), 0, 0)
            If _sheet.Width <= 0 AndAlso _sheet.Height <= 0 Then _sheet = New RectangleF(0, 0, 100, 100)
            Look(_sheet.Left + _sheet.Width / 2.0, _sheet.Top + _sheet.Height / 2.0, _sheet.Width * 1.04, _sheet.Height * 1.04)
            _camera.MinScale = _camera.Scale * 0.2
            _camera.MaxScale = _camera.Scale * 200
        End Sub

        ' Khung bao các nét (chữ lấy gần đúng theo số ký tự)
        Private Shared Function Union(prims As IEnumerable(Of DwgPrim), dx As Single, dy As Single) As RectangleF
            Dim x0 As Single = Single.MaxValue, y0 As Single = Single.MaxValue, x1 As Single = Single.MinValue, y1 As Single = Single.MinValue
            For Each p As DwgPrim In prims
                For Each q As PointF In p.Points
                    Dim lo As Single = q.X, hi As Single = q.X, bottom As Single = q.Y, top As Single = q.Y
                    If p.Text IsNot Nothing Then
                        Dim w As Single = p.Height * 0.8F * p.Text.Length
                        lo = q.X - w * p.HAlign / 2.0F
                        hi = lo + w
                        bottom = q.Y - p.Height * p.VAlign / 2.0F
                        top = bottom + p.Height
                    End If
                    x0 = Math.Min(x0, lo + dx) : x1 = Math.Max(x1, hi + dx)
                    y0 = Math.Min(y0, bottom + dy) : y1 = Math.Max(y1, top + dy)
                Next
            Next
            Return If(x0 > x1, RectangleF.Empty, RectangleF.FromLTRB(x0, y0, x1, y1))
        End Function

        ' Khung của một chỗ khác, theo hệ tọa độ bản A (bản B trừ độ dời)
        Private Function BoundsOf(d As DwgDiff) As RectangleF
            Dim sx As Single = CSng(-Data.ShiftX), sy As Single = CSng(-Data.ShiftY)
            Dim a As RectangleF = If(d.A Is Nothing, RectangleF.Empty, Union(d.A.Prims, 0, 0))
            Dim b As RectangleF = If(d.B Is Nothing, RectangleF.Empty, Union(d.B.Prims, sx, sy))
            If a.IsEmpty AndAlso b.IsEmpty Then
                Dim e As DwgEntity = If(d.A, d.B)
                Return New RectangleF(CSng(e.X) + If(d.A Is Nothing, sx, 0), CSng(e.Y) + If(d.A Is Nothing, sy, 0), 1, 1)
            End If
            If a.IsEmpty Then Return b
            If b.IsEmpty Then Return a
            Return RectangleF.Union(a, b)
        End Function

        Private Sub Render()
            Dim mode As Integer = _mode.SelectedIndex
            Dim merged As Boolean = mode = PvViewMode.ModeMerged
            _panes.SuspendLayout()
            _viewB.Visible = Not merged
            _panes.SetColumnSpan(_viewA, If(merged, 2, 1))
            _panes.ResumeLayout()

            Dim kindA As New Dictionary(Of DwgEntity, DwgDiffKind)()
            Dim kindB As New Dictionary(Of DwgEntity, DwgDiffKind)()
            For Each d As DwgDiff In Data.Diffs
                If d.A IsNot Nothing Then kindA(d.A) = d.Kind
                If d.B IsNot Nothing Then kindB(d.B) = d.Kind
            Next
            Dim sx As Single = CSng(-Data.ShiftX), sy As Single = CSng(-Data.ShiftY)
            Dim dim_ As Color = Color.FromArgb(If(mode = PvViewMode.ModeDiffOnly, 45, 255), Palette.Ink)
            Dim name As String = _items(_itemIndex).Name

            _viewA.Strokes.Clear()
            _viewB.Strokes.Clear()
            _viewA.Marks.Clear()
            _viewB.Marks.Clear()
            AddSame(_viewA, Data.A, kindA, If(merged, Color.FromArgb(150, Palette.Ink), dim_), 0, 0)
            If merged Then
                ' Hợp nhất: phần cũ của chỗ khác tô đỏ mờ, phần mới theo màu loại
                For Each kv In kindA
                    _viewA.Strokes.Add(New DwgStroke With {.Prims = kv.Key.Prims, .Color = Color.FromArgb(140, KindColor(DwgDiffKind.Deleted))})
                Next
                AddDiffs(_viewA, kindB, sx, sy)
                _viewA.Caption = Loc.T("Hợp nhất (Cũ → Mới)") & " — " & name
            Else
                AddDiffs(_viewA, kindA, 0, 0)
                AddSame(_viewB, Data.B, kindB, dim_, sx, sy)
                AddDiffs(_viewB, kindB, sx, sy)
                _viewA.Caption = "A · " & Loc.T("Cũ") & " — " & If(_items(_itemIndex).Status = CmpStatus.OnlyB, "—", SideName(_fileA))
                _viewB.Caption = "B · " & Loc.T("Mới") & " — " & If(_items(_itemIndex).Status = CmpStatus.OnlyA, "—", SideName(_fileB))
            End If

            For i As Integer = 0 To Data.Diffs.Count - 1
                Dim d As DwgDiff = Data.Diffs(i)
                If Not _chkMark.Checked AndAlso i <> _cur Then Continue For
                Dim isCur As Boolean = i = _cur
                Dim r As RectangleF = BoundsOf(d)
                Dim marks As Action(Of DwgView) =
                    Sub(v)
                        If _chkMark.Checked Then v.Marks.Add(New DwgMark With {.Bounds = r, .Color = KindColor(d.Kind)})
                        If isCur Then v.Marks.Add(New DwgMark With {.Bounds = r, .Current = True})
                    End Sub
                If merged OrElse d.Kind <> DwgDiffKind.Added Then marks(_viewA)
                If Not merged AndAlso d.Kind <> DwgDiffKind.Deleted Then marks(_viewB)
            Next
            _viewA.Invalidate()
            _viewB.Invalidate()
            SetNav(_cur, Data.Diffs.Count)
            TitleLabel.Text = If(Data.Diffs.Count = 0, name, BlockTitle(_cur, Data.Diffs.Count, " · " & Data.Diffs(_cur).Subject & " · " & name))
        End Sub

        Private Function SideName(root As String) As String
            If IO.Directory.Exists(root) Then Return IO.Path.GetFileName(root) & "\" & _items(_itemIndex).Name
            Return IO.Path.GetFileName(IO.Path.GetDirectoryName(root)) & "\" & IO.Path.GetFileName(root)
        End Function

        Private Shared Sub AddSame(view As DwgView, list As List(Of DwgEntity), diff As Dictionary(Of DwgEntity, DwgDiffKind), color As Color, dx As Single, dy As Single)
            view.Strokes.Add(New DwgStroke With {.Prims = list.Where(Function(e) Not e.Hidden AndAlso Not diff.ContainsKey(e)).SelectMany(Function(e) e.Prims).ToList(),
                                                 .Color = color, .OffsetX = dx, .OffsetY = dy})
        End Sub

        Private Shared Sub AddDiffs(view As DwgView, diff As Dictionary(Of DwgEntity, DwgDiffKind), dx As Single, dy As Single)
            For Each kv In diff
                view.Strokes.Add(New DwgStroke With {.Prims = kv.Key.Prims, .Color = KindColor(kv.Value), .OffsetX = dx, .OffsetY = dy})
            Next
        End Sub

        Private Sub ExportHtml()
            Try
                Dim html As String = ReportFactory.ForCompare({_items(_itemIndex)}, _fileA, _fileB)
                If html Is Nothing Then Return
                ReportSaver.Save(Me, IO.Path.GetFileNameWithoutExtension(_items(_itemIndex).Name), html)
            Catch ex As Exception
                AppData.Log(ex.ToString())
                MessageDialog.Show(Me, "Không lưu được báo cáo:" & vbCrLf & ex.Message, "Xuất báo cáo", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End Try
        End Sub

        ' ---- Phóng to: lăn chuột (có hoặc không Ctrl) trên khung hình ----
        Protected Overrides Function ZoomTargets() As IEnumerable(Of Control)
            Return New Control() {_viewA, _viewB}
        End Function

        Protected Overrides Function OnTargetWheel(target As Control, delta As Integer, horizontal As Boolean) As Boolean
            DirectCast(target, DwgView).ZoomAt(Cursor.Position, Math.Pow(1.2, delta / 120.0))
            Return True
        End Function

        Protected Overrides Sub ApplyZoom(z As Single)
            _camera.Scale = Math.Max(_camera.MinScale, Math.Min(_camera.MaxScale, _camera.Scale * z / _zoomApplied))
            _zoomApplied = z
            _camera.Notify()
        End Sub
    End Class

End Namespace
