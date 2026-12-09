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

        Private _symbol As String = ""
        Private Const SymbolGap As Integer = 5

        ''' <summary>Ký hiệu đứng trước chữ, vẽ bằng Segoe UI Symbol vì Arial không có (ví dụ ↻).</summary>
        Public Property SymbolText As String
            Get
                Return _symbol
            End Get
            Set(value As String)
                _symbol = If(value, "")
                Size = GetPreferredSize(Size.Empty)
                Invalidate()
            End Set
        End Property

        ''' <summary>Font và cỡ (pt) riêng cho ký hiệu; để trống / 0 thì dùng Segoe UI Symbol theo cỡ chữ.</summary>
        Public Property SymbolFamily As String = "Segoe UI Symbol"
        Public Property SymbolSize As Single = 0

        Private Function SymbolFont() As Font
            Return New Font(SymbolFamily, If(SymbolSize > 0, SymbolSize, Font.Size * 1.4F))
        End Function

        Private Shared Function MeasureText(s As String, f As Font) As Integer
            Return TextRenderer.MeasureText(s, f, Size.Empty, TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine).Width
        End Function

        Public Overrides Function GetPreferredSize(proposedSize As Size) As Size
            Using f As Font = TextFont()
                Dim w As Integer = MeasureText(Text, f)
                If _symbol.Length > 0 Then
                    Using sf As Font = SymbolFont()
                        w += MeasureText(_symbol, sf) + If(Text.Length > 0, SymbolGap, 0)
                    End Using
                End If
                Return New Size(w + PadX * 2 + 2, 34)
            End Using
        End Function

        Private Function TextFont() As Font
            Return New Font(Font, If(_bold, FontStyle.Bold, FontStyle.Regular))
        End Function

        Private Shared Function Fade(c As Color) As Color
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

            If _symbol.Length > 0 AndAlso Text.Length = 0 Then
                ' Chỉ có icon: canh theo khung thật của nét vẽ, không theo khung dòng chữ (lệch lên trên với một số font)
                Using sf As Font = SymbolFont()
                    Using gp As New GraphicsPath()
                        gp.AddString(_symbol, sf.FontFamily, CInt(sf.Style), sf.SizeInPoints * e.Graphics.DpiY / 72.0F,
                                     New PointF(0, 0), StringFormat.GenericTypographic)
                        Dim bb As RectangleF = gp.GetBounds()
                        Using m As New Matrix()
                            m.Translate((Width - bb.Width) / 2.0F - bb.X, (Height - bb.Height) / 2.0F - bb.Y)
                            gp.Transform(m)
                        End Using
                        Using b As New SolidBrush(fore)
                            e.Graphics.FillPath(b, gp)
                        End Using
                    End Using
                End Using
                If Focused AndAlso ShowFocusCues Then ControlPaint.DrawFocusRectangle(e.Graphics, New Rectangle(3, 3, Width - 7, Height - 7))
                Return
            End If

            Using f As Font = TextFont()
                If _symbol.Length = 0 Then
                    TextRenderer.DrawText(e.Graphics, Text, f, ClientRectangle, fore,
                                          TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or
                                          TextFormatFlags.SingleLine Or TextFormatFlags.NoPadding Or
                                          TextFormatFlags.EndEllipsis)
                Else
                    Dim wSym As Integer = MeasureText(_symbol, SymbolFont())
                    Dim wTxt As Integer = MeasureText(Text, f)
                    Dim gap As Integer = If(Text.Length > 0, SymbolGap, 0)
                    Dim x As Integer = (Width - (wSym + gap + wTxt)) \ 2
                    Dim flags As TextFormatFlags = TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPadding
                    Using sf As Font = SymbolFont()
                        TextRenderer.DrawText(e.Graphics, _symbol, sf, New Rectangle(x, 0, wSym + 2, Height), fore, flags)
                    End Using
                    TextRenderer.DrawText(e.Graphics, Text, f, New Rectangle(x + wSym + gap, 0, wTxt + 2, Height), fore, flags)
                End If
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
