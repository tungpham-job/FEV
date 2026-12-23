Imports System.Drawing
Imports System.Runtime.InteropServices
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>
    ''' Thanh lọc phía trên bảng chi tiết của cửa sổ Preview (v1.55.0): bốn nút Tất cả / Sửa / Thêm / Xóa kèm số dòng, số dòng đang hiện và ô tìm.
    ''' Thanh chỉ giữ trạng thái lọc; việc dựng lại bảng do form làm khi nhận sự kiện <see cref="Changed"/> (dùng <see cref="Accepts"/> cho từng dòng).
    ''' </summary>
    Friend NotInheritable Class PvFilterBar
        Inherits Panel

        Public Event Changed As EventHandler

        Private Const EmSetCueBanner As Integer = &H1501

        <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
        Private Shared Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As String) As IntPtr
        End Function

        Private ReadOnly _chips As PvChip()
        Private ReadOnly _count As Label
        Private ReadOnly _box As TextBox
        Private ReadOnly _clear As Label
        Private _sel As Integer
        Private _chipsOn As Boolean = True
        Private _quiet As Boolean

        ''' <summary>withMoved: thêm nút "Di chuyển" (bản vẽ .dwg).</summary>
        Public Sub New(Optional withMoved As Boolean = False)
            _chips = New PvChip(If(withMoved, 4, 3)) {}
            Dock = DockStyle.Bottom
            Height = 30
            BackColor = Color.Transparent
            Dim names As String() = {"Tất cả", "Sửa", "Thêm", "Xóa", "Di chuyển"}
            For i As Integer = 0 To _chips.Length - 1
                Dim k As Integer = i
                _chips(i) = New PvChip(k) With {.Text = Loc.T(names(i)), .Selected = (k = 0)}
                AddHandler _chips(i).Click, Sub() PickChip(k)
                Controls.Add(_chips(i))
            Next
            _count = New Label() With {.AutoSize = False, .TextAlign = ContentAlignment.MiddleRight, .ForeColor = Palette.Muted, .BackColor = Color.Transparent, .Height = 22}
            Controls.Add(_count)
            _box = New TextBox() With {.BorderStyle = BorderStyle.FixedSingle, .BackColor = Palette.Surface, .ForeColor = Palette.Ink, .Width = 210}
            AddHandler _box.TextChanged, Sub() OnQueryChanged()
            AddHandler _box.HandleCreated, Sub() SendMessage(_box.Handle, EmSetCueBanner, IntPtr.Zero, Loc.T("Tìm trong bảng…"))
            Controls.Add(_box)
            _clear = New Label() With {.Text = "✕", .AutoSize = False, .TextAlign = ContentAlignment.MiddleCenter, .ForeColor = Palette.Muted, .BackColor = Palette.Surface, .Cursor = Cursors.Hand, .Visible = False, .Size = New Size(20, 18)}
            AddHandler _clear.Click, Sub() _box.Text = ""
            Controls.Add(_clear)
            _clear.BringToFront()
            PlaceParts()
        End Sub

        ''' <summary>0 = Tất cả, 1 = Sửa, 2 = Thêm, 3 = Xóa.</summary>
        Public ReadOnly Property Chip As Integer
            Get
                Return _sel
            End Get
        End Property

        Public ReadOnly Property Query As String
            Get
                Return _box.Text.Trim()
            End Get
        End Property

        ''' <summary>Có đang lọc (chọn một trạng thái hoặc có chữ tìm) không.</summary>
        Public ReadOnly Property Active As Boolean
            Get
                Return (_chipsOn AndAlso _sel <> 0) OrElse Query.Length > 0
            End Get
        End Property

        ''' <summary>Bảng không có trạng thái từng dòng thì chỉ hiện ô tìm.</summary>
        Public Property ChipsVisible As Boolean
            Get
                Return _chipsOn
            End Get
            Set(value As Boolean)
                If _chipsOn = value Then Return
                _chipsOn = value
                If Not value Then _sel = 0
                PlaceParts()
            End Set
        End Property

        ''' <summary>Cập nhật số dòng trên các nút (đếm trước khi lọc theo chữ tìm).</summary>
        Public Sub SetCounts(all As Integer, edited As Integer, added As Integer, deleted As Integer, Optional moved As Integer = 0)
            Dim c As Integer() = {all, edited, added, deleted, moved}
            For i As Integer = 0 To _chips.Length - 1
                _chips(i).Count = c(i)
                _chips(i).Selected = _chipsOn AndAlso i = _sel
            Next
            If _sel <> 0 AndAlso c(_sel) = 0 Then
                ' trạng thái đang chọn không còn dòng nào ở khối này: vẫn giữ lựa chọn, nút hiện mờ để người dùng bấm lại về Tất cả
            End If
            PlaceParts()
        End Sub

        Public Sub SetShown(shown As Integer, total As Integer)
            _count.Text = If(shown = total, String.Format(Loc.T("{0} dòng"), total), String.Format(Loc.T("Hiện {0} / {1} dòng"), shown, total))
        End Sub

        ''' <summary>Dòng có qua bộ lọc không: state 1 sửa, 2 thêm, 3 xóa (0 = không rõ, chỉ xét chữ tìm); texts là các ô của dòng.</summary>
        Public Function Accepts(state As Integer, ParamArray texts As String()) As Boolean
            If _chipsOn AndAlso _sel <> 0 AndAlso state <> _sel Then Return False
            Dim q As String = Query
            If q.Length = 0 Then Return True
            For Each t As String In texts
                If t IsNot Nothing AndAlso t.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 Then Return True
            Next
            Return False
        End Function

        ''' <summary>Đặt lại bộ lọc về Tất cả và xóa chữ tìm, không phát sự kiện.</summary>
        Public Sub ResetFilter()
            _quiet = True
            Try
                _sel = 0
                _box.Text = ""
                For i As Integer = 0 To _chips.Length - 1
                    _chips(i).Selected = (i = 0)
                Next
            Finally
                _quiet = False
            End Try
        End Sub

        Private Sub PickChip(k As Integer)
            If Not _chipsOn Then Return
            Dim target As Integer = If(k = _sel, 0, k)
            If target = _sel Then Return
            _sel = target
            For i As Integer = 0 To _chips.Length - 1
                _chips(i).Selected = (i = _sel)
            Next
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Private Sub OnQueryChanged()
            _clear.Visible = _box.Text.Length > 0
            If _quiet Then Return
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Protected Overrides Sub OnResize(e As EventArgs)
            MyBase.OnResize(e)
            PlaceParts()
        End Sub

        Private Sub PlaceParts()
            If _chips Is Nothing OrElse _box Is Nothing Then Return
            Dim x As Integer = 0
            For i As Integer = 0 To _chips.Length - 1
                _chips(i).Visible = _chipsOn
                If _chipsOn Then
                    Dim w As Integer = _chips(i).PreferredWidth
                    _chips(i).SetBounds(x, 4, w, 22)
                    x += w + 6
                End If
            Next
            _box.SetBounds(Math.Max(x, Width - _box.Width), 4, _box.Width, 22)
            _clear.Location = New Point(_box.Right - _clear.Width - 2, _box.Top + 2)
            Dim cw As Integer = Math.Max(0, _box.Left - x - 10)
            _count.SetBounds(x + 4, 4, cw, 22)
        End Sub

        ''' <summary>Nút lọc dạng viên thuốc: nền theo màu trạng thái khi đang chọn, mờ khi không có dòng nào.</summary>
        Private NotInheritable Class PvChip
            Inherits Control

            Private ReadOnly _kind As Integer
            Private _count As Integer
            Private _selected As Boolean

            Public Sub New(kind As Integer)
                _kind = kind
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                Font = New Font(Loc.FontName, 9.0F)
                Cursor = Cursors.Hand
                BackColor = Palette.Bg
            End Sub

            Public Property Count As Integer
                Get
                    Return _count
                End Get
                Set(value As Integer)
                    _count = value
                    Invalidate()
                End Set
            End Property

            Public Property Selected As Boolean
                Get
                    Return _selected
                End Get
                Set(value As Boolean)
                    _selected = value
                    Invalidate()
                End Set
            End Property

            Private Function Caption() As String
                Return Text & " " & _count
            End Function

            Public ReadOnly Property PreferredWidth As Integer
                Get
                    Using f As New Font(Font, FontStyle.Bold)
                        Return TextRenderer.MeasureText(Caption(), f, New Size(400, 22), TextFormatFlags.NoPadding).Width + 24
                    End Using
                End Get
            End Property

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g As Graphics = e.Graphics
                g.Clear(Palette.Bg)
                g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias
                Dim off As Boolean = _kind <> 0 AndAlso _count = 0 AndAlso Not _selected
                Dim accent As Color = If(_kind = 0, Palette.Muted, If(_kind = 4, Color.FromArgb(&HC9, &H97, &H0), PvCellGrid.StateColor(_kind)))
                Dim back As Color = Palette.BtnBack
                Dim border As Color = Palette.BtnBorder
                Dim fore As Color = Palette.BtnText
                If _selected Then
                    back = Blend(Palette.Surface, accent, If(_kind = 0, 0.16F, 0.22F))
                    border = accent
                ElseIf off Then
                    back = Palette.DisabledBack
                    border = Palette.Line
                    fore = Palette.DisabledFore
                End If
                Dim rc As New Rectangle(0, 0, Width - 1, Height - 1)
                Using path As New Drawing2D.GraphicsPath()
                    Dim d As Integer = Height - 1
                    path.AddArc(rc.X, rc.Y, d, d, 90, 180)
                    path.AddArc(rc.Right - d, rc.Y, d, d, 270, 180)
                    path.CloseFigure()
                    Using b As New SolidBrush(back)
                        g.FillPath(b, path)
                    End Using
                    Using p As New Pen(border)
                        g.DrawPath(p, path)
                    End Using
                End Using
                Using f As New Font(Font, If(_selected, FontStyle.Bold, FontStyle.Regular))
                    TextRenderer.DrawText(g, Caption(), f, New Rectangle(0, 0, Width, Height), fore, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                End Using
            End Sub

            Private Shared Function Blend(a As Color, b As Color, t As Single) As Color
                Return Color.FromArgb(CInt(CInt(a.R) + (CInt(b.R) - CInt(a.R)) * t), CInt(CInt(a.G) + (CInt(b.G) - CInt(a.G)) * t), CInt(CInt(a.B) + (CInt(b.B) - CInt(a.B)) * t))
            End Function
        End Class
    End Class

End Namespace
