Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

Namespace Controls

    ''' <summary>Nút lọc dạng "Tên: n". Chọn thì tô nền nhạt và viền theo màu, số 0 thì Enabled = False để mờ.</summary>
    Public Class FilterButton
        Inherits Control

        Private Const PadX As Integer = 12
        Private Const NumberGap As Integer = 4

        Private _caption As String = ""
        Private _count As Integer
        Private _selected As Boolean
        Private _hover As Boolean

        Public Sub New(caption As String, foreColor As Color, selectedBack As Color)
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or
                     ControlStyles.Selectable Or ControlStyles.SupportsTransparentBackColor, True)
            BackColor = Color.Transparent
            Font = New Font("Arial", 9.75F)
            TabStop = True
            Margin = New Padding(0)
            _caption = caption
            Me.AccentColor = foreColor
            Me.SelectedBack = selectedBack
            Size = GetPreferredSize(Size.Empty)
        End Sub

        Public ReadOnly Property AccentColor As Color
        Public ReadOnly Property SelectedBack As Color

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

        Private Function BoldFont() As Font
            Return New Font(Font, FontStyle.Bold)
        End Function

        Private Shared ReadOnly MeasureFlags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine

        ' Độ rộng cố định theo số tối đa 3 chữ số, để nút không đổi kích thước khi số đổi
        Public Overrides Function GetPreferredSize(proposedSize As Size) As Size
            Using bold As Font = BoldFont()
                Dim wCap As Integer = TextRenderer.MeasureText(_caption & ":", Font, Size.Empty, MeasureFlags).Width
                Dim wNum As Integer = TextRenderer.MeasureText("000", bold, Size.Empty, MeasureFlags).Width
                Return New Size(wCap + NumberGap + wNum + PadX * 2, 34)
            End Using
        End Function

        Private Shared Function Fade(c As Color) As Color
            Const a As Double = 0.45
            Return Color.FromArgb(CInt(c.R * a + 255 * (1 - a)), CInt(c.G * a + 255 * (1 - a)), CInt(c.B * a + 255 * (1 - a)))
        End Function

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim back As Color = Color.White
            Dim border As Color = Palette.BtnBorder
            Dim fore As Color = AccentColor
            If Not Enabled Then
                fore = Fade(fore)
                border = Fade(border)
            ElseIf _selected Then
                back = SelectedBack
                border = AccentColor
            ElseIf _hover Then
                back = ColorTranslator.FromHtml("#F5F7FA")
            End If

            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias
            Using path As GraphicsPath = Palette.RoundRect(New Rectangle(0, 0, Width - 1, Height - 1), 6)
                Using b As New SolidBrush(back)
                    e.Graphics.FillPath(b, path)
                End Using
                Using p As New Pen(border)
                    e.Graphics.DrawPath(p, path)
                End Using
            End Using

            Dim num As String = _count.ToString()
            Using bold As Font = BoldFont()
                Dim wCap As Integer = TextRenderer.MeasureText(_caption & ":", Font, Size.Empty, MeasureFlags).Width
                Dim wNum As Integer = TextRenderer.MeasureText(num, bold, Size.Empty, MeasureFlags).Width
                Dim x As Integer = (Width - (wCap + NumberGap + wNum)) \ 2
                Dim flags As TextFormatFlags = TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or MeasureFlags
                TextRenderer.DrawText(e.Graphics, _caption & ":", Font, New Rectangle(x, 0, wCap + 2, Height), fore, flags)
                TextRenderer.DrawText(e.Graphics, num, bold, New Rectangle(x + wCap + NumberGap, 0, wNum + 2, Height), fore, flags)
            End Using
        End Sub

        Protected Overrides Sub OnMouseEnter(e As EventArgs)
            _hover = True : Invalidate() : MyBase.OnMouseEnter(e)
        End Sub

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            _hover = False : Invalidate() : MyBase.OnMouseLeave(e)
        End Sub

        Protected Overrides Sub OnEnabledChanged(e As EventArgs)
            Invalidate() : MyBase.OnEnabledChanged(e)
        End Sub

        Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
            If e.KeyCode = Keys.Space OrElse e.KeyCode = Keys.Enter Then OnClick(EventArgs.Empty)
            MyBase.OnKeyDown(e)
        End Sub
    End Class

End Namespace
