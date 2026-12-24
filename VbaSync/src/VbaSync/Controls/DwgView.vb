Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms
Imports VbaSync.Core

Namespace Controls

    ''' <summary>Vị trí nhìn dùng chung cho các khung vẽ: tâm (tọa độ bản vẽ) và số điểm ảnh trên một đơn vị.</summary>
    Friend NotInheritable Class DwgCamera
        Public CenterX As Double
        Public CenterY As Double
        Public Scale As Double = 1
        Public MinScale As Double = 0.000001
        Public MaxScale As Double = 1000000
        Public Event Changed As EventHandler

        Public Sub Notify()
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub
    End Class

    ''' <summary>Một nhóm nét cùng màu, có thể lệch so với hệ tọa độ của khung nhìn.</summary>
    Friend NotInheritable Class DwgStroke
        Public Prims As IEnumerable(Of DwgPrim)
        Public Color As Color
        Public OffsetX As Single
        Public OffsetY As Single
    End Class

    ''' <summary>Khung bao quanh một chỗ khác.</summary>
    Friend NotInheritable Class DwgMark
        Public Bounds As RectangleF
        Public Color As Color
        Public Current As Boolean
    End Class

    ''' <summary>Khung xem bản vẽ: kéo chuột để dời, lăn chuột để phóng to (do cửa sổ chuyển tới qua ZoomAt).</summary>
    Friend NotInheritable Class DwgView
        Inherits Control

        Private ReadOnly _camera As DwgCamera
        Private ReadOnly _fonts As New Dictionary(Of Integer, Font)()
        Private _drag As Point?

        Public ReadOnly Strokes As New List(Of DwgStroke)()
        Public ReadOnly Marks As New List(Of DwgMark)()
        Public Property Caption As String = ""

        Public Sub New(camera As DwgCamera)
            _camera = camera
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            BackColor = Palette.Surface
            Cursor = Cursors.SizeAll
            AddHandler _camera.Changed, Sub() Invalidate()
        End Sub

        ''' <summary>Phóng quanh điểm màn hình (screenPoint) theo hệ số.</summary>
        Public Sub ZoomAt(screenPoint As Point, factor As Double)
            Dim p As Point = PointToClient(screenPoint)
            Dim s0 As Double = _camera.Scale
            Dim s1 As Double = Math.Max(_camera.MinScale, Math.Min(_camera.MaxScale, s0 * factor))
            Dim wx As Double = _camera.CenterX + (p.X - Width / 2.0) / s0
            Dim wy As Double = _camera.CenterY - (p.Y - Height / 2.0) / s0
            _camera.CenterX = wx - (p.X - Width / 2.0) / s1
            _camera.CenterY = wy + (p.Y - Height / 2.0) / s1
            _camera.Scale = s1
            _camera.Notify()
        End Sub

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            MyBase.OnMouseDown(e)
            If e.Button = MouseButtons.Left OrElse e.Button = MouseButtons.Middle Then _drag = e.Location
        End Sub

        Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
            MyBase.OnMouseMove(e)
            If Not _drag.HasValue Then Return
            _camera.CenterX -= (e.X - _drag.Value.X) / _camera.Scale
            _camera.CenterY += (e.Y - _drag.Value.Y) / _camera.Scale
            _drag = e.Location
            _camera.Notify()
        End Sub

        Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
            MyBase.OnMouseUp(e)
            _drag = Nothing
        End Sub

        Private Function ToScreen(x As Double, y As Double) As PointF
            Return New PointF(CSng((x - _camera.CenterX) * _camera.Scale + Width / 2.0), CSng(Height / 2.0 - (y - _camera.CenterY) * _camera.Scale))
        End Function

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.Clear(Palette.Surface)
            g.SmoothingMode = SmoothingMode.AntiAlias
            Dim screen As New RectangleF(-50, -50, Width + 100, Height + 100)
            For Each st As DwgStroke In Strokes
                Using pen As New Pen(st.Color, 1.0F), brush As New SolidBrush(st.Color)
                    For Each p As DwgPrim In st.Prims
                        If p.Text IsNot Nothing Then
                            DrawText(g, brush, pen, p, ToScreen(p.Points(0).X + st.OffsetX, p.Points(0).Y + st.OffsetY), screen)
                            Continue For
                        End If
                        Dim pts(p.Points.Length - 1) As PointF
                        Dim x0 As Single = Single.MaxValue, y0 As Single = Single.MaxValue, x1 As Single = Single.MinValue, y1 As Single = Single.MinValue
                        For i As Integer = 0 To pts.Length - 1
                            Dim q As PointF = ToScreen(p.Points(i).X + st.OffsetX, p.Points(i).Y + st.OffsetY)
                            pts(i) = q
                            x0 = Math.Min(x0, q.X) : x1 = Math.Max(x1, q.X)
                            y0 = Math.Min(y0, q.Y) : y1 = Math.Max(y1, q.Y)
                        Next
                        If pts.Length < 2 OrElse x1 < screen.Left OrElse x0 > screen.Right OrElse y1 < screen.Top OrElse y0 > screen.Bottom Then Continue For
                        If x1 - x0 < 0.5F AndAlso y1 - y0 < 0.5F Then Continue For
                        If p.Fill AndAlso pts.Length > 2 Then g.FillPolygon(brush, pts) Else g.DrawLines(pen, pts)
                    Next
                End Using
            Next
            For Each m As DwgMark In Marks
                Dim a As PointF = ToScreen(m.Bounds.Left, m.Bounds.Bottom)
                Dim b As PointF = ToScreen(m.Bounds.Right, m.Bounds.Top)
                Dim r As New RectangleF(a.X - 6, a.Y - 6, b.X - a.X + 12, b.Y - a.Y + 12)
                If r.Right < 0 OrElse r.Left > Width OrElse r.Bottom < 0 OrElse r.Top > Height Then Continue For
                If m.Current Then
                    Using pen As New Pen(Color.FromArgb(&HE4, &H8D, &H2B), 3.0F)
                        g.DrawRectangle(pen, r.X - 4, r.Y - 4, r.Width + 8, r.Height + 8)
                    End Using
                Else
                    Using fill As New SolidBrush(Color.FromArgb(18, m.Color)), pen As New Pen(m.Color, 1.5F)
                        g.FillRectangle(fill, r)
                        g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height)
                    End Using
                End If
            Next
            If Caption.Length > 0 Then
                TextRenderer.DrawText(g, Caption, Font, New Rectangle(6, 4, Width - 12, 20), Palette.Muted, Palette.Surface,
                                      TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix)
            End If
        End Sub

        Private Sub DrawText(g As Graphics, brush As Brush, pen As Pen, p As DwgPrim, at As PointF, screen As RectangleF)
            Dim h As Single = CSng(p.Height * _camera.Scale)
            Dim fitPx As Single = CSng(p.FitWidth * _camera.Scale)
            Dim reach As Single = Math.Max(h * (p.Text.Length + 2), fitPx + h)
            If at.X + reach < screen.Left OrElse at.X - reach > screen.Right OrElse at.Y + reach < screen.Top OrElse at.Y - reach > screen.Bottom Then Return
            Dim st As GraphicsState = g.Save()
            g.TranslateTransform(at.X, at.Y)
            g.RotateTransform(-p.Angle)
            If h < 3 Then
                ' Quá nhỏ để đọc: vẽ một vạch thay chữ
                Dim w As Single = If(fitPx > 0, fitPx, h * p.Text.Length * 0.6F * p.WidthFactor)
                Dim x0 As Single = -w * p.HAlign / 2.0F
                If w >= 1 Then g.DrawLine(pen, x0, -h / 2, x0 + w, -h / 2)
            Else
                Dim size As Integer = CInt(Math.Min(600, Math.Round(h * 1.15F)))
                Dim f As Font = Nothing
                If Not _fonts.TryGetValue(size, f) Then
                    f = New Font("MS Gothic", size, FontStyle.Regular, GraphicsUnit.Pixel)
                    _fonts(size) = f
                End If
                Using fmt As New StringFormat(StringFormat.GenericTypographic)
                    fmt.FormatFlags = fmt.FormatFlags Or StringFormatFlags.NoWrap
                    fmt.Alignment = If(p.HAlign = 1, StringAlignment.Center, If(p.HAlign = 2, StringAlignment.Far, StringAlignment.Near))
                    Dim top As Single = If(p.VAlign = 2, 0, If(p.VAlign = 1, -size / 2.0F, -size * 0.86F))
                    Dim sx As Single = p.WidthFactor, sy As Single = 1
                    If fitPx > 0 Then
                        fmt.FormatFlags = fmt.FormatFlags Or StringFormatFlags.MeasureTrailingSpaces
                        Dim natural As Single = g.MeasureString(p.Text, f, PointF.Empty, fmt).Width
                        If natural > 0 Then sx = fitPx / natural
                        If p.Uniform Then sy = sx
                    End If
                    g.ScaleTransform(sx, sy)
                    g.DrawString(p.Text, f, brush, New PointF(0, top), fmt)
                End Using
            End If
            g.Restore(st)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                For Each f As Font In _fonts.Values
                    f.Dispose()
                Next
                _fonts.Clear()
            End If
            MyBase.Dispose(disposing)
        End Sub
    End Class

End Namespace
