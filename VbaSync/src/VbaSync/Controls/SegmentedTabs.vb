Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

Namespace Controls

    ''' <summary>Công tắc chuyển MODE dạng viên thuốc có viền màu nhấn 2px, các ô rộng bằng nhau, ô đang chọn tô đặc xanh (cao 40px).</summary>
    Public Class SegmentedTabs
        Inherits Control

        Private ReadOnly _items As String()
        Private ReadOnly _segW As Integer
        Private _selected As Integer
        Private _hover As Integer = -1
        Private Const TrayPad As Integer = 4

        ''' <summary>Người dùng bấm vào một ô (kể cả ô đang chọn). Bên nhận tự đặt SelectedIndex nếu chấp nhận.</summary>
        Public Event SegmentClicked(index As Integer)

        Public Sub New(items As String(), segmentWidth As Integer)
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                     ControlStyles.ResizeRedraw Or ControlStyles.SupportsTransparentBackColor Or ControlStyles.Selectable, False)
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                     ControlStyles.ResizeRedraw Or ControlStyles.SupportsTransparentBackColor, True)
            BackColor = Color.Transparent
            _items = items
            _segW = segmentWidth
            Size = New Size(_items.Length * _segW + TrayPad * 2, 40)
            Cursor = Cursors.Hand
        End Sub

        Public Property SelectedIndex As Integer
            Get
                Return _selected
            End Get
            Set(value As Integer)
                If _selected <> value Then
                    _selected = value
                    Invalidate()
                End If
            End Set
        End Property

        Private Function SegmentAt(x As Integer) As Integer
            Dim i As Integer = (x - TrayPad) \ _segW
            If x < TrayPad OrElse i < 0 OrElse i >= _items.Length Then Return -1
            Return i
        End Function

        Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
            MyBase.OnMouseMove(e)
            Dim h As Integer = If(Enabled, SegmentAt(e.X), -1)
            If h <> _hover Then
                _hover = h
                Invalidate()
            End If
        End Sub

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            MyBase.OnMouseLeave(e)
            If _hover <> -1 Then
                _hover = -1
                Invalidate()
            End If
        End Sub

        Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
            MyBase.OnMouseUp(e)
            If e.Button <> MouseButtons.Left OrElse Not Enabled Then Return
            Dim i As Integer = SegmentAt(e.X)
            If i >= 0 AndAlso i <> _selected Then RaiseEvent SegmentClicked(i)
        End Sub

        Protected Overrides Sub OnEnabledChanged(e As EventArgs)
            MyBase.OnEnabledChanged(e)
            Cursor = If(Enabled, Cursors.Hand, Cursors.Default)
            Invalidate()
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.SmoothingMode = SmoothingMode.AntiAlias
            ' Dạng viên thuốc: viền màu nhấn 2px bao cả cụm để khác các nút thường
            Dim accent As Color = If(Palette.IsDark, Palette.BadgeGreenFore, Palette.Green)
            Dim selBack As Color = If(Palette.IsDark, Palette.BtnGreen, Palette.Dark)
            If Not Enabled Then accent = Palette.DisabledFore
            Using path As GraphicsPath = Palette.RoundRect(New Rectangle(1, 1, Width - 3, Height - 3), (Height - 3) \ 2)
                Using b As New SolidBrush(Palette.Surface)
                    g.FillPath(b, path)
                End Using
                Using p As New Pen(accent, 2)
                    g.DrawPath(p, path)
                End Using
            End Using

            Using bold As New Font(Core.Loc.FontName, 10.5F, FontStyle.Bold)
                Using normal As New Font(Core.Loc.FontName, 10.5F, FontStyle.Regular)
                    For i As Integer = 0 To _items.Length - 1
                        Dim r As New Rectangle(TrayPad + i * _segW, TrayPad, _segW, Height - TrayPad * 2)
                        Dim fore As Color
                        If i = _selected Then
                            Dim back As Color = If(Enabled, selBack, Palette.Fade(selBack))
                            Using path As GraphicsPath = Palette.RoundRect(New Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), r.Height \ 2)
                                Using b As New SolidBrush(back)
                                    g.FillPath(b, path)
                                End Using
                            End Using
                            fore = If(Enabled, Color.White, Palette.Fade(Color.White))
                        Else
                            If i = _hover Then
                                Using path As GraphicsPath = Palette.RoundRect(New Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), r.Height \ 2)
                                    Using b As New SolidBrush(Palette.BadgeGreenBack)
                                        g.FillPath(b, path)
                                    End Using
                                End Using
                            End If
                            fore = If(Enabled, accent, Palette.DisabledFore)
                        End If
                        TextRenderer.DrawText(g, Core.Loc.T(_items(i)).ToUpperInvariant(), If(i = _selected, bold, normal), r, fore,
                                              TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine)
                    Next
                End Using
            End Using
        End Sub
    End Class

End Namespace
