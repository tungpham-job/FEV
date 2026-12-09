Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

Namespace Controls

    ''' <summary>Ô chọn kiểu danh sách thả xuống: chữ, ô màu nhỏ tùy chọn và mũi tên; bấm thì báo Click để form hiện menu hoặc hộp chọn màu.</summary>
    Friend Class DropBox
        Inherits Control

        Private _swatch As Color = Color.Empty
        Private _hover As Boolean

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or
                     ControlStyles.Selectable Or ControlStyles.SupportsTransparentBackColor, True)
            BackColor = Color.Transparent
            TabStop = True
            Height = 34
        End Sub

        Public Property Swatch As Color
            Get
                Return _swatch
            End Get
            Set(value As Color)
                _swatch = value
                Invalidate()
            End Set
        End Property

        Public Overrides Property Text As String
            Get
                Return MyBase.Text
            End Get
            Set(value As String)
                MyBase.Text = value
                Invalidate()
            End Set
        End Property

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.SmoothingMode = SmoothingMode.AntiAlias
            Dim back As Color = If(Not Enabled, ColorTranslator.FromHtml("#E3E6EA"),
                                   If(_hover, ColorTranslator.FromHtml("#F5F7FA"), Color.White))
            Dim fore As Color = If(Enabled, Palette.BtnText, ColorTranslator.FromHtml("#6B7280"))
            Using path As GraphicsPath = Palette.RoundRect(New Rectangle(0, 0, Width - 1, Height - 1), 6)
                Using b As New SolidBrush(back)
                    g.FillPath(b, path)
                End Using
                Using p As New Pen(Palette.BtnBorder)
                    g.DrawPath(p, path)
                End Using
            End Using

            Dim x As Integer = 10
            If Not _swatch.IsEmpty Then
                Using b As New SolidBrush(_swatch)
                    g.FillRectangle(b, x, (Height - 16) \ 2, 16, 16)
                End Using
                Using p As New Pen(Palette.BtnBorder)
                    g.DrawRectangle(p, x, (Height - 16) \ 2, 15, 15)
                End Using
                x += 24
            End If
            TextRenderer.DrawText(g, Text, Font, New Rectangle(x, 0, Width - x - 26, Height), fore,
                                  TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or
                                  TextFormatFlags.EndEllipsis Or TextFormatFlags.SingleLine)
            Using f As New Font("Segoe UI Symbol", 8.0F)
                TextRenderer.DrawText(g, "▾", f, New Rectangle(Width - 26, 0, 20, Height), fore,
                                      TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
            End Using
            If Focused AndAlso ShowFocusCues Then
                ControlPaint.DrawFocusRectangle(g, New Rectangle(3, 3, Width - 7, Height - 7))
            End If
        End Sub

        Protected Overrides Sub OnMouseEnter(e As EventArgs)
            _hover = True : Invalidate() : MyBase.OnMouseEnter(e)
        End Sub

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            _hover = False : Invalidate() : MyBase.OnMouseLeave(e)
        End Sub

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            If e.Button = MouseButtons.Left Then Focus()
            MyBase.OnMouseDown(e)
        End Sub

        Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
            If e.Button = MouseButtons.Left AndAlso Enabled AndAlso ClientRectangle.Contains(e.Location) Then OnClick(EventArgs.Empty)
            MyBase.OnMouseUp(e)
        End Sub

        Protected Overrides Sub OnKeyUp(e As KeyEventArgs)
            If Enabled AndAlso (e.KeyCode = Keys.Space OrElse e.KeyCode = Keys.Enter) Then OnClick(EventArgs.Empty)
            MyBase.OnKeyUp(e)
        End Sub

        Protected Overrides Sub OnEnabledChanged(e As EventArgs)
            _hover = False : Invalidate() : MyBase.OnEnabledChanged(e)
        End Sub

        Protected Overrides Sub OnGotFocus(e As EventArgs)
            Invalidate() : MyBase.OnGotFocus(e)
        End Sub

        Protected Overrides Sub OnLostFocus(e As EventArgs)
            Invalidate() : MyBase.OnLostFocus(e)
        End Sub
    End Class

End Namespace
