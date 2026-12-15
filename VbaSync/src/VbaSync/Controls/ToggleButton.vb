Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

Namespace Controls

    ''' <summary>Nút bấm chuyển qua lại hai trạng thái: ✔ xanh lá (đang chọn) và ✖ đỏ (không chọn).</summary>
    Public Class ToggleButton
        Inherits Control

        Private Shared ReadOnly OnColor As Color = Palette.Green
        Private Shared ReadOnly OnText As Color = Palette.OnText
        Private Shared ReadOnly OffColor As Color = Palette.MsgRed
        Private Shared ReadOnly OffText As Color = Palette.OffText

        Private _checked As Boolean
        Private _hover As Boolean

        Public Event CheckedChanged As EventHandler

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or
                     ControlStyles.Selectable Or ControlStyles.SupportsTransparentBackColor, True)
            BackColor = Color.Transparent
            TabStop = True
            Size = New Size(84, 64)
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
            Dim edge As Color = Palette.BtnBorder
            Dim fore As Color = If(_checked, OnText, OffText)
            Dim back As Color = If(_hover AndAlso Enabled, Palette.BtnHover, Palette.BtnBack)
            If Not Enabled Then
                edge = Palette.BtnBorder
                fore = Palette.DisabledFore
                back = Palette.DisabledBack
            End If

            Dim r As New Rectangle(1, 1, Width - 3, Height - 3)
            Using path As GraphicsPath = Palette.RoundRect(r, 6)
                Using b As New SolidBrush(back)
                    g.FillPath(b, path)
                End Using
                Using p As New Pen(edge)
                    g.DrawPath(p, path)
                End Using
            End Using

            Dim label As String = If(Core.Loc.IsJa, If(_checked, "対象", "対象外"), If(_checked, "Chọn", "Bỏ chọn"))
            Using f As New Font(Core.Loc.FontName, 9.75F, FontStyle.Bold)
                ' Hai hàng: icon ở trên, chữ ở dưới (cột NavBar hẹp nên không đủ chỗ xếp ngang)
                Dim th As Integer = TextRenderer.MeasureText(label, f, Size.Empty, TextFormatFlags.NoPadding).Height
                Const d As Integer = 22, gap As Integer = 4
                Dim top As Integer = (Height - (d + gap + th)) \ 2
                Dim x As Integer = (Width - d) \ 2
                If Enabled Then
                    Using b As New SolidBrush(If(_checked, OnColor, OffColor))
                        g.FillEllipse(b, x, top, d, d)
                    End Using
                    Dim k As Single = d / 18.0F
                    Using p As New Pen(Color.White, 2.0F)
                        p.StartCap = LineCap.Round
                        p.EndCap = LineCap.Round
                        If _checked Then
                            g.DrawLines(p, {New PointF(x + 4.5F * k, top + 9.5F * k), New PointF(x + 7.6F * k, top + 12.6F * k), New PointF(x + 13.5F * k, top + 5.8F * k)})
                        Else
                            g.DrawLine(p, x + 5.5F * k, top + 5.5F * k, x + 12.5F * k, top + 12.5F * k)
                            g.DrawLine(p, x + 12.5F * k, top + 5.5F * k, x + 5.5F * k, top + 12.5F * k)
                        End If
                    End Using
                End If
                TextRenderer.DrawText(g, label, f, New Rectangle(0, top + d + gap, Width - 2, th), fore,
                                      TextFormatFlags.HorizontalCenter Or TextFormatFlags.Top Or TextFormatFlags.NoPadding)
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
