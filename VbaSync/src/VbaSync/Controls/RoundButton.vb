Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

Namespace Controls

    Public Enum ButtonKind
        Normal
        Green
        Blue
        ''' <summary>Hồng mận, nút Import của VBA CAD (.dvb).</summary>
        Plum
        Orange
        Dark
        Amber
        ''' <summary>Không tô nền, chỉ viền và chữ xanh lá (BtnOutline); rê chuột/nhấn thì phủ nhẹ màu xanh.</summary>
        Outline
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

        ''' <summary>Giữ nguyên chữ, không dịch (tên chế độ Sync, Compare dùng tiếng Anh ở mọi ngôn ngữ).</summary>
        Public Property Literal As Boolean

        Private Function ShownText() As String
            Return If(Literal, Text, Core.Loc.T(Text))
        End Function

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

        Private _arrow As Integer
        Private Const ArrowW As Integer = 9, ArrowH As Integer = 11, ArrowGap As Integer = 8

        ''' <summary>Tam giác đặc cạnh chữ: 1 = quay phải, đứng sau chữ; -1 = quay trái, đứng trước chữ; 0 = không có.</summary>
        Public Property Arrow As Integer
            Get
                Return _arrow
            End Get
            Set(value As Integer)
                _arrow = Math.Sign(value)
                Invalidate()
            End Set
        End Property

        Private Function SymbolFont() As Font
            Return New Font(SymbolFamily, If(SymbolSize > 0, SymbolSize, Font.Size * 1.4F))
        End Function

        Private Shared Function MeasureText(s As String, f As Font) As Integer
            Return TextRenderer.MeasureText(s, f, Size.Empty, TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine).Width
        End Function

        Public Overrides Function GetPreferredSize(proposedSize As Size) As Size
            Using f As Font = TextFont()
                Dim w As Integer = MeasureText(ShownText(), f)
                If _symbol.Length > 0 Then
                    Using sf As Font = SymbolFont()
                        w += MeasureText(_symbol, sf) + If(Text.Length > 0, SymbolGap, 0)
                    End Using
                End If
                If _arrow <> 0 Then w += ArrowW + ArrowGap
                Return New Size(w + PadX * 2 + 2, 34)
            End Using
        End Function

        Private Function TextFont() As Font
            Return New Font(Font, If(_bold, FontStyle.Bold, FontStyle.Regular))
        End Function

        Private Shared Function Fade(c As Color) As Color
            Return Palette.Fade(c)
        End Function

        Private Sub GetColors(ByRef back As Color, ByRef fore As Color, ByRef border As Color)
            Select Case _kind
                Case ButtonKind.Green : back = Palette.BtnGreen : fore = Color.White : border = Palette.BtnGreen
                Case ButtonKind.Blue : back = Palette.BtnBlue : fore = Color.White : border = Palette.BtnBlue
                Case ButtonKind.Plum : back = Palette.BtnPlum : fore = Color.White : border = Palette.BtnPlum
                Case ButtonKind.Orange : back = Palette.BtnOrange : fore = Color.White : border = Palette.BtnOrange
                Case ButtonKind.Dark
                    ' Cả hai chế độ Sáng/Tối dùng xanh lá của nút OK (BtnGreen)
                    back = Palette.BtnGreen : fore = Color.White : border = Palette.BtnGreen
                Case ButtonKind.Amber : back = Palette.BtnAmber : fore = Palette.BtnAmberText : border = Palette.BtnAmber
                Case ButtonKind.Outline : back = Color.Transparent : fore = Palette.BtnOutline : border = Palette.BtnOutline
                Case Else : back = Palette.BtnBack : fore = Palette.BtnText : border = Palette.BtnBorder
            End Select

            If _kind = ButtonKind.Outline Then
                ' Không tô nền: chỉ mờ viền/chữ khi bị tắt, phủ nhẹ khi rê chuột/nhấn
                If Not Enabled Then
                    fore = Fade(fore) : border = Fade(border)
                ElseIf _down Then
                    back = Color.FromArgb(70, Palette.BtnOutline)
                ElseIf _hover Then
                    back = Color.FromArgb(36, Palette.BtnOutline)
                End If
                Return
            End If

            If Not Enabled Then
                If _kind = ButtonKind.Normal Then
                    back = Palette.DisabledBack
                    fore = Palette.DisabledFore
                Else
                    back = Fade(back) : fore = Fade(fore) : border = Fade(border)
                End If
            ElseIf _kind = ButtonKind.Normal Then
                If _down Then
                    back = Palette.BtnDown
                ElseIf _hover Then
                    back = Palette.BtnHover
                End If
            End If
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim back, fore, border As Color
            GetColors(back, fore, border)

            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias
            Dim r As New Rectangle(0, 0, Width - 1, Height - 1)
            Using path As GraphicsPath = Palette.RoundRect(r, 6)
                If back.A > 0 Then
                    Using b As New SolidBrush(back)
                        e.Graphics.FillPath(b, path)
                    End Using
                End If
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
                If _arrow <> 0 AndAlso _symbol.Length = 0 Then
                    Dim txt As String = ShownText()
                    Dim wTxt As Integer = MeasureText(txt, f)
                    Dim x As Integer = (Width - (wTxt + ArrowGap + ArrowW)) \ 2
                    Dim tx As Integer = If(_arrow > 0, x, x + ArrowW + ArrowGap)
                    Dim ax As Single = If(_arrow > 0, x + wTxt + ArrowGap, x)
                    Dim ay As Single = (Height - ArrowH) / 2.0F
                    TextRenderer.DrawText(e.Graphics, txt, f, New Rectangle(tx, 0, wTxt + 2, Height), fore,
                                          TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPadding)
                    Dim tri As PointF() = If(_arrow > 0,
                        {New PointF(ax, ay), New PointF(ax + ArrowW, ay + ArrowH / 2.0F), New PointF(ax, ay + ArrowH)},
                        {New PointF(ax + ArrowW, ay), New PointF(ax, ay + ArrowH / 2.0F), New PointF(ax + ArrowW, ay + ArrowH)})
                    Using b As New SolidBrush(fore)
                        e.Graphics.FillPolygon(b, tri)
                    End Using
                ElseIf _symbol.Length = 0 Then
                    TextRenderer.DrawText(e.Graphics, ShownText(), f, ClientRectangle, fore,
                                          TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or
                                          TextFormatFlags.SingleLine Or TextFormatFlags.NoPadding Or
                                          TextFormatFlags.EndEllipsis)
                Else
                    Dim wSym As Integer
                    Using sf0 As Font = SymbolFont()
                        wSym = MeasureText(_symbol, sf0)
                    End Using
                    Dim wTxt As Integer = MeasureText(ShownText(), f)
                    Dim gap As Integer = If(Text.Length > 0, SymbolGap, 0)
                    Dim x As Integer = (Width - (wSym + gap + wTxt)) \ 2
                    Dim flags As TextFormatFlags = TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPadding
                    Using sf As Font = SymbolFont()
                        TextRenderer.DrawText(e.Graphics, _symbol, sf, New Rectangle(x, 0, wSym + 2, Height), fore, flags)
                    End Using
                    TextRenderer.DrawText(e.Graphics, ShownText(), f, New Rectangle(x + wSym + gap, 0, wTxt + 2, Height), fore, flags)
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

        ''' <summary>Kích hoạt nút như khi bấm (dùng khi form bắt phím Enter ở mức form).</summary>
        Public Sub PerformClick()
            If Enabled Then OnClick(EventArgs.Empty)
        End Sub

        Protected Overrides Function IsInputKey(keyData As Keys) As Boolean
            Return keyData = Keys.Enter OrElse MyBase.IsInputKey(keyData)
        End Function
    End Class

End Namespace
