Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>
    ''' Ô chọn kiểu xem dùng chung cho mọi Preview (v1.57.0): A | B, Hợp nhất, Chỉ khác biệt, dạng ba nút liền nhau cao 26 px đặt ở góc phải thanh trên.
    ''' Kiểu nào không có nghĩa với nhóm đang xem thì bị làm mờ (SetModeEnabled), không ẩn đi.
    ''' </summary>
    Friend NotInheritable Class PvViewMode
        Inherits Control

        Public Const ModeSplit As Integer = 0
        Public Const ModeMerged As Integer = 1
        Public Const ModeDiffOnly As Integer = 2

        Private ReadOnly _items As String() = {"A | B", "Hợp nhất", "Chỉ khác biệt"}
        Private ReadOnly _enabled As Boolean() = {True, True, True}
        Private ReadOnly _tips As String() = {"", "", ""}
        Private ReadOnly _w As Integer()
        Private ReadOnly _tip As New ToolTip()
        Private _sel As Integer
        Private _hover As Integer = -1
        Private ReadOnly _bold As Font

        ''' <summary>Người dùng chọn một kiểu khác (không bắn khi đặt SelectedIndex bằng mã).</summary>
        Public Event Changed As EventHandler

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or ControlStyles.SupportsTransparentBackColor, True)
            BackColor = Color.Transparent
            Font = New Font(Loc.FontName, 9.0F)
            TipFont.Apply(_tip)
            _bold = New Font(Font, FontStyle.Bold)
            _w = New Integer(2) {}
            Dim total As Integer = 0
            For i As Integer = 0 To 2
                ' Đo bằng chữ đậm (nút bấm được và nút đang chọn dùng chữ đậm) để bề rộng không đổi khi bật/khóa nút
                _w(i) = TextRenderer.MeasureText(Loc.T(_items(i)), _bold).Width + 22
                total += _w(i)
            Next
            Size = New Size(total + 2, 26)
            Margin = New Padding(10, 4, 0, 0)
        End Sub

        ''' <summary>Khung bọc dùng được với Dock = Right trong thanh trên (cao 34 px), đặt ô chọn cách mép trên 4 px.</summary>
        Public Shared Function HostOf(m As PvViewMode) As Panel
            Dim h As New Panel() With {.Dock = DockStyle.Right, .Width = m.Width + 12}
            m.Location = New Point(8, 4)
            h.Controls.Add(m)
            Return h
        End Function

        Public Property SelectedIndex As Integer
            Get
                Return _sel
            End Get
            Set(value As Integer)
                If value < 0 OrElse value > 2 OrElse value = _sel Then Return
                _sel = value
                Invalidate()
            End Set
        End Property

        ''' <summary>Bật hoặc làm mờ một kiểu; tip là lời giải thích hiện khi rê chuột (rỗng thì dùng lời mặc định).</summary>
        Public Sub SetModeEnabled(index As Integer, enabled As Boolean, Optional tip As String = "")
            _enabled(index) = enabled
            _tips(index) = tip
            If Not enabled AndAlso _sel = index Then _sel = ModeSplit
            Invalidate()
        End Sub

        Public Function IsModeEnabled(index As Integer) As Boolean
            Return _enabled(index)
        End Function

        Private Function SegAt(x As Integer) As Integer
            Dim acc As Integer = 1
            For i As Integer = 0 To 2
                If x >= acc AndAlso x < acc + _w(i) Then Return i
                acc += _w(i)
            Next
            Return -1
        End Function

        Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
            MyBase.OnMouseMove(e)
            Dim h As Integer = SegAt(e.X)
            If h <> _hover Then
                _hover = h
                ' Bàn tay chỉ trên nút bấm được; nút khóa dùng con trỏ thường (v1.59.2)
                Cursor = If(h >= 0 AndAlso _enabled(h), Cursors.Hand, Cursors.Default)
                Invalidate()
                If h >= 0 Then _tip.SetToolTip(Me, TipOf(h))
            End If
        End Sub

        Private Function TipOf(i As Integer) As String
            If Not _enabled(i) Then Return Loc.T("Không dùng được") & ": " & If(_tips(i).Length > 0, _tips(i), Loc.T("nhóm này chưa có kiểu này"))
            If _tips(i).Length > 0 Then Return _tips(i)
            Select Case i
                Case 0 : Return Loc.T("A | B: hai khung đủ nội dung, giống nhau và khác nhau")
                Case 1 : Return Loc.T("Hợp nhất: một khung duy nhất, phần xóa gạch đỏ, phần thêm gạch chân xanh")
                Case Else : Return Loc.T("Chỉ khác biệt: bớt hoặc làm mờ phần giống nhau")
            End Select
        End Function

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            MyBase.OnMouseLeave(e)
            If _hover <> -1 Then
                _hover = -1
                Invalidate()
            End If
        End Sub

        Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
            MyBase.OnMouseUp(e)
            If e.Button <> MouseButtons.Left Then Return
            Dim i As Integer = SegAt(e.X)
            If i < 0 OrElse i = _sel OrElse Not _enabled(i) Then Return
            _sel = i
            Invalidate()
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.SmoothingMode = SmoothingMode.AntiAlias
            Dim accent As Color = If(Palette.IsDark, Palette.BadgeGreenFore, Palette.Green)
            Dim selBack As Color = If(Palette.IsDark, Palette.BtnGreen, Palette.Dark)
            Using path As GraphicsPath = Palette.RoundRect(New Rectangle(0, 0, Width - 1, Height - 1), (Height - 1) \ 2)
                Using b As New SolidBrush(Palette.Surface)
                    g.FillPath(b, path)
                End Using
                Using p As New Pen(accent, 1.5F)
                    g.DrawPath(p, path)
                End Using
            End Using
            Dim x As Integer = 1
            For i As Integer = 0 To 2
                Dim r As New Rectangle(x + 1, 2, _w(i) - 2, Height - 5)
                Dim fore As Color
                Dim fnt As Font = _bold
                If i = _sel Then
                    Using path As GraphicsPath = Palette.RoundRect(r, r.Height \ 2)
                        Using b As New SolidBrush(selBack)
                            g.FillPath(b, path)
                        End Using
                    End Using
                    fore = Color.White
                ElseIf Not _enabled(i) Then
                    ' Nút khóa: nền sọc chéo đậm, chữ thường xám (v1.59.2)
                    Dim hBack As Color = If(Palette.IsDark, Color.FromArgb(&H26, &H30, &H2C), Color.FromArgb(&HEC, &HEF, &HF0))
                    Dim hLine As Color = If(Palette.IsDark, Color.FromArgb(&H46, &H54, &H4D), Color.FromArgb(&HC3, &HCB, &HC6))
                    Using path As GraphicsPath = Palette.RoundRect(r, r.Height \ 2)
                        Using hb As New HatchBrush(HatchStyle.WideUpwardDiagonal, hLine, hBack)
                            g.FillPath(hb, path)
                        End Using
                    End Using
                    fore = If(Palette.IsDark, Color.FromArgb(&H8A, &H97, &H8F), Color.FromArgb(&H7D, &H89, &H83))
                    fnt = Font
                Else
                    If i = _hover Then
                        Using path As GraphicsPath = Palette.RoundRect(r, r.Height \ 2)
                            Using b As New SolidBrush(Palette.BadgeGreenBack)
                                g.FillPath(b, path)
                            End Using
                        End Using
                    End If
                    fore = accent
                End If
                TextRenderer.DrawText(g, Loc.T(_items(i)), fnt, r, fore, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine)
                x += _w(i)
            Next
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                _tip.Dispose()
                _bold.Dispose()
            End If
            MyBase.Dispose(disposing)
        End Sub
    End Class

End Namespace