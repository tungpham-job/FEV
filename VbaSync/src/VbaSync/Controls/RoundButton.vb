Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

Namespace Controls

    Public Enum ButtonKind
        Normal
        Green
        Blue
        Orange
        Dark
    End Enum

    ''' <summary>Nút bo góc 6px theo mockup.</summary>
    Public Class RoundButton
        Inherits Control

        Private _kind As ButtonKind = ButtonKind.Normal
        Private _bold As Boolean
        Private _hover As Boolean
        Private _down As Boolean

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or
                     ControlStyles.Selectable Or ControlStyles.SupportsTransparentBackColor, True)
            BackColor = Color.Transparent
            TabStop = True
            Height = 34
            Margin = New Padding(0)
        End Sub

        Public Property Kind As ButtonKind
            Get
                Return _kind
            End Get
            Set(value As ButtonKind)
                _kind = value
                Invalidate()
            End Set
        End Property

        Public Property BoldText As Boolean
            Get
                Return _bold
            End Get
            Set(value As Boolean)
                _bold = value
                Invalidate()
            End Set
        End Property

        Public Property PadX As Integer = 14

        Public Overrides Function GetPreferredSize(proposedSize As Size) As Size
            Using f As Font = TextFont()
                Dim w As Integer = TextRenderer.MeasureText(Text, f, Size.Empty,
                                                            TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine).Width
                Return New Size(w + PadX * 2 + 2, 34)
            End Using
        End Function

        Private Function TextFont() As Font
            Return New Font(Font, If(_bold, FontStyle.Bold, FontStyle.Regular))
        End Function

        Private Shared Function Fade(c As Color) As Color
            ' Mờ 45% trên nền trắng, giống opacity .45 của mockup
            Dim a As Double = 0.45
            Return Color.FromArgb(CInt(c.R * a + 255 * (1 - a)), CInt(c.G * a + 255 * (1 - a)), CInt(c.B * a + 255 * (1 - a)))
        End Function

        Private Sub GetColors(ByRef back As Color, ByRef fore As Color, ByRef border As Color)
            Select Case _kind
                Case ButtonKind.Green : back = Palette.Green : fore = Color.White : border = Palette.Green
                Case ButtonKind.Blue : back = Palette.Blue : fore = Color.White : border = Palette.Blue
                Case ButtonKind.Orange : back = Palette.Orange : fore = Color.White : border = Palette.Orange
                Case ButtonKind.Dark : back = Palette.Dark : fore = Color.White : border = Palette.Dark
                Case Else : back = Color.White : fore = Palette.BtnText : border = Palette.BtnBorder
            End Select

            If Not Enabled Then
                If _kind = ButtonKind.Normal Then
                    back = ColorTranslator.FromHtml("#E3E6EA")
                    fore = ColorTranslator.FromHtml("#6B7280")
                Else
                    back = Fade(back) : fore = Fade(fore) : border = Fade(border)
                End If
            ElseIf _kind = ButtonKind.Normal Then
                If _down Then
                    back = ColorTranslator.FromHtml("#E9EDF2")
                ElseIf _hover Then
                    back = ColorTranslator.FromHtml("#F5F7FA")
                End If
            End If
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim back, fore, border As Color
            GetColors(back, fore, border)

            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias
            Dim r As New Rectangle(0, 0, Width - 1, Height - 1)
            Using path As GraphicsPath = Palette.RoundRect(r, 6)
                Using b As New SolidBrush(back)
                    e.Graphics.FillPath(b, path)
                End Using
                Using p As New Pen(border)
                    e.Graphics.DrawPath(p, path)
                End Using
            End Using

            Using f As Font = TextFont()
                TextRenderer.DrawText(e.Graphics, Text, f, ClientRectangle, fore,
                                      TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or
                                      TextFormatFlags.SingleLine Or TextFormatFlags.NoPadding Or
                                      TextFormatFlags.EndEllipsis)
            End Using

            If Focused AndAlso ShowFocusCues Then
                Dim fr As New Rectangle(3, 3, Width - 7, Height - 7)
                ControlPaint.DrawFocusRectangle(e.Graphics, fr)
            End If
        End Sub

        Protected Overrides Sub OnMouseEnter(e As EventArgs)
            _hover = True : Invalidate() : MyBase.OnMouseEnter(e)
        End Sub

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            _hover = False : _down = False : Invalidate() : MyBase.OnMouseLeave(e)
        End Sub

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            If e.Button = MouseButtons.Left Then Focus() : _down = True : Invalidate()
            MyBase.OnMouseDown(e)
        End Sub

        Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
            _down = False : Invalidate() : MyBase.OnMouseUp(e)
        End Sub

        Protected Overrides Sub OnTextChanged(e As EventArgs)
            MyBase.OnTextChanged(e)
            Invalidate()
        End Sub

        Protected Overrides Sub OnFontChanged(e As EventArgs)
            MyBase.OnFontChanged(e)
            Invalidate()
        End Sub

        Protected Overrides Sub OnEnabledChanged(e As EventArgs)
            _hover = False : _down = False : Invalidate() : MyBase.OnEnabledChanged(e)
        End Sub

        Protected Overrides Sub OnGotFocus(e As EventArgs)
            Invalidate() : MyBase.OnGotFocus(e)
        End Sub

        Protected Overrides Sub OnLostFocus(e As EventArgs)
            Invalidate() : MyBase.OnLostFocus(e)
        End Sub

        Protected Overrides Sub OnKeyUp(e As KeyEventArgs)
            If e.KeyCode = Keys.Space OrElse e.KeyCode = Keys.Enter Then OnClick(EventArgs.Empty)
            MyBase.OnKeyUp(e)
        End Sub

        Protected Overrides Function IsInputKey(keyData As Keys) As Boolean
            Return keyData = Keys.Enter OrElse MyBase.IsInputKey(keyData)
        End Function
    End Class

End Namespace
