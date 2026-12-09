Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

Namespace Controls

    ''' <summary>Nút bấm chuyển qua lại hai trạng thái: ✔ xanh lá (đang chọn) và ✖ đỏ (không chọn).</summary>
    Public Class ToggleButton
        Inherits Control

        Private Shared ReadOnly OnColor As Color = ColorTranslator.FromHtml("#1B7A4A")
        Private Shared ReadOnly OnText As Color = ColorTranslator.FromHtml("#14653C")
        Private Shared ReadOnly OffColor As Color = ColorTranslator.FromHtml("#C0182B")
        Private Shared ReadOnly OffText As Color = ColorTranslator.FromHtml("#A1131F")

        Private _checked As Boolean
        Private _hover As Boolean

        Public Event CheckedChanged As EventHandler

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or
                     ControlStyles.Selectable Or ControlStyles.SupportsTransparentBackColor, True)
            BackColor = Color.Transparent
            TabStop = True
            Size = New Size(184, 34)
            Margin = New Padding(0)
        End Sub

        Public Property Checked As Boolean
            Get
                Return _checked
            End Get
            Set(value As Boolean)
                _checked = value
                Invalidate()
            End Set
        End Property

        ''' <summary>Người dùng bấm: đổi trạng thái và báo ra ngoài. Gán Checked bằng code thì không báo.</summary>
        Private Sub Flip()
            If Not Enabled Then Return
            _checked = Not _checked
            Invalidate()
            RaiseEvent CheckedChanged(Me, EventArgs.Empty)
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.SmoothingMode = SmoothingMode.AntiAlias
            Dim edge As Color = If(_checked, OnColor, OffColor)
            Dim fore As Color = If(_checked, OnText, OffText)
            Dim back As Color = If(_hover AndAlso Enabled, ColorTranslator.FromHtml("#F5F7FA"), Color.White)
            If Not Enabled Then
                edge = ColorTranslator.FromHtml("#C9D0DA")
                fore = ColorTranslator.FromHtml("#6B7280")
                back = ColorTranslator.FromHtml("#E3E6EA")
            End If

            Dim r As New Rectangle(1, 1, Width - 3, Height - 3)
            Using path As GraphicsPath = Palette.RoundRect(r, 6)
                Using b As New SolidBrush(back)
                    g.FillPath(b, path)
                End Using
                Using p As New Pen(edge, 2.0F)
                    g.DrawPath(p, path)
                End Using
            End Using

            Dim label As String = If(_checked, "File đang được chọn", "File không chọn")
            Using f As New Font("Arial", 9.75F, FontStyle.Bold)
                Dim tw As Integer = TextRenderer.MeasureText(label, f, Size.Empty, TextFormatFlags.NoPadding).Width
                Const d As Integer = 18, gap As Integer = 8
                Dim x As Integer = (Width - (d + gap + tw)) \ 2
                Dim cy As Integer = (Height - d) \ 2
                If Enabled Then
                    Using b As New SolidBrush(If(_checked, OnColor, OffColor))
                        g.FillEllipse(b, x, cy, d, d)
                    End Using
                    Using p As New Pen(Color.White, 2.0F)
                        p.StartCap = LineCap.Round
                        p.EndCap = LineCap.Round
                        If _checked Then
                            g.DrawLines(p, {New PointF(x + 4.5F, cy + 9.5F), New PointF(x + 7.6F, cy + 12.6F), New PointF(x + 13.5F, cy + 5.8F)})
                        Else
                            g.DrawLine(p, x + 5.5F, cy + 5.5F, x + 12.5F, cy + 12.5F)
                            g.DrawLine(p, x + 12.5F, cy + 5.5F, x + 5.5F, cy + 12.5F)
                        End If
                    End Using
                End If
                TextRenderer.DrawText(g, label, f, New Rectangle(x + d + gap, 0, tw + 2, Height), fore,
                                      TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
            End Using

            If Focused AndAlso ShowFocusCues Then
                ControlPaint.DrawFocusRectangle(g, New Rectangle(4, 4, Width - 9, Height - 9))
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
            If e.Button = MouseButtons.Left AndAlso ClientRectangle.Contains(e.Location) Then Flip()
            MyBase.OnMouseUp(e)
        End Sub

        Protected Overrides Sub OnKeyUp(e As KeyEventArgs)
            If e.KeyCode = Keys.Space OrElse e.KeyCode = Keys.Enter Then Flip()
            MyBase.OnKeyUp(e)
        End Sub

        Protected Overrides Function IsInputKey(keyData As Keys) As Boolean
            Return keyData = Keys.Enter OrElse MyBase.IsInputKey(keyData)
        End Function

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
