Imports System.Drawing
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>Ghi chú dưới cửa sổ Preview: mỗi dòng (vbLf) là một ý, tự xuống dòng khi hết chỗ; mã {hat} {lv} {dr} {tri} {or} {dash} {bold} {b1} {b2} {b3} {ye} được vẽ thành ô màu mẫu.</summary>
    Friend Class PvNoteBox
        Inherits Control

        Public Const LineH As Integer = 16

        Private Class Piece
            Public Kind As Char     ' w = chữ, s = ô màu mẫu, n = xuống dòng
            Public Text As String = ""
            Public W As Integer
            Public X As Integer
            Public Row As Integer
        End Class

        Private ReadOnly _flags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix Or TextFormatFlags.Left Or TextFormatFlags.SingleLine
        Private _pieces As New List(Of Piece)
        Private _rows As Integer = 1
        Private _laidW As Integer = -1

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or ControlStyles.SupportsTransparentBackColor, True)
            BackColor = Color.Transparent
            Font = New Font(Loc.FontName, 9.0F)
        End Sub

        Public Overrides Property Text As String
            Get
                Return MyBase.Text
            End Get
            Set(value As String)
                MyBase.Text = value
                _laidW = -1
                Invalidate()
            End Set
        End Property

        Private Shared Function IsWide(c As Char) As Boolean
            Return AscW(c) >= &H2E80
        End Function

        ' Đo chữ trừ phần đệm của TextRenderer (cách đo "|" như DiffView.TextW)
        Private Function Measure(s As String) As Integer
            Dim bar As Integer = TextRenderer.MeasureText("|", Font, Size.Empty, _flags).Width
            Return TextRenderer.MeasureText(s & "|", Font, Size.Empty, _flags).Width - bar
        End Function

        Private Sub Lay(width As Integer)
            If _laidW = width Then Return
            _laidW = width
            _pieces = New List(Of Piece)
            Dim x As Integer = 0
            Dim row As Integer = 0
            Dim t As String = If(MyBase.Text, "")
            Dim i As Integer = 0
            Dim put = Sub(p As Piece)
                          If x > 0 AndAlso x + p.W > width Then
                              row += 1 : x = 0
                              If p.Kind = "w" AndAlso p.Text.Trim().Length = 0 Then Return
                          End If
                          p.X = x : p.Row = row
                          x += p.W
                          _pieces.Add(p)
                      End Sub
            While i < t.Length
                Dim c As Char = t(i)
                If c = ControlChars.Lf Then
                    row += 1 : x = 0 : i += 1
                ElseIf c = "{"c AndAlso t.IndexOf("}"c, i) > i AndAlso t.IndexOf("}"c, i) - i <= 6 Then
                    Dim e As Integer = t.IndexOf("}"c, i)
                    put(New Piece With {.Kind = "s"c, .Text = t.Substring(i + 1, e - i - 1), .W = 13})
                    i = e + 1
                ElseIf c = " "c Then
                    Dim n As Integer = 0
                    While i < t.Length AndAlso t(i) = " "c
                        n += 1 : i += 1
                    End While
                    If x > 0 Then x += 3 * n + 1
                ElseIf IsWide(c) Then
                    Dim s As String = c.ToString()
                    put(New Piece With {.Kind = "w"c, .Text = s, .W = Measure(s)})
                    i += 1
                Else
                    Dim j As Integer = i
                    While j < t.Length AndAlso t(j) <> " "c AndAlso t(j) <> ControlChars.Lf AndAlso t(j) <> "{"c AndAlso Not IsWide(t(j))
                        j += 1
                    End While
                    If j = i Then j = i + 1
                    Dim s As String = t.Substring(i, j - i)
                    put(New Piece With {.Kind = "w"c, .Text = s, .W = Measure(s)})
                    i = j
                End If
            End While
            _rows = row + 1
        End Sub

        ''' <summary>Chiều cao cần để hiện hết ghi chú ở độ rộng width.</summary>
        Public Function NeededHeight(width As Integer) As Integer
            Lay(Math.Max(60, width))
            Return _rows * LineH
        End Function

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            Lay(Math.Max(60, Width))
            For Each p As Piece In _pieces
                Dim y As Integer = p.Row * LineH
                If p.Kind = "w"c Then
                    TextRenderer.DrawText(g, p.Text, Font, New Point(p.X, y), Palette.Muted, _flags)
                Else
                    DrawSwatch(g, p.Text, New Rectangle(p.X + 1, y + 3, 9, 9))
                End If
            Next
        End Sub

        Private Shared Sub DrawSwatch(g As Graphics, name As String, r As Rectangle)
            Select Case name
                Case "hat"
                    Using b As New SolidBrush(Color.White)
                        g.FillRectangle(b, r)
                    End Using
                    Using hb As New Drawing2D.HatchBrush(Drawing2D.HatchStyle.LightUpwardDiagonal, Color.FromArgb(110, 110, 110), Color.White)
                        g.FillRectangle(hb, r)
                    End Using
                    Using p As New Pen(Palette.Line)
                        g.DrawRectangle(p, r)
                    End Using
                Case "lv"
                    Using b As New SolidBrush(ColorTranslator.FromHtml("#1B9A55"))
                        g.FillRectangle(b, r)
                    End Using
                Case "dr"
                    Using b As New SolidBrush(ColorTranslator.FromHtml("#D03030"))
                        g.FillRectangle(b, r)
                    End Using
                Case "tri"
                    Using p As New Pen(Palette.Line)
                        g.DrawRectangle(p, r)
                    End Using
                    Using b As New SolidBrush(PvCellGrid.StateColor(1))
                        g.FillPolygon(b, New Point() {New Point(r.Left, r.Top), New Point(r.Right, r.Top), New Point(r.Right, r.Bottom)})
                    End Using
                Case "or"
                    Using p As New Pen(ColorTranslator.FromHtml("#F59E0B"), 2)
                        g.DrawRectangle(p, r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2)
                    End Using
                Case "dash"
                    Using p As New Pen(ColorTranslator.FromHtml("#2F6FD0"), 1.5F)
                        p.DashPattern = New Single() {2.0F, 1.5F}
                        g.DrawRectangle(p, r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2)
                    End Using
                Case "bold"
                    Using p As New Pen(Color.FromArgb(60, 60, 60), 3)
                        g.DrawLine(p, r.X + 4, r.Y, r.X + 4, r.Bottom)
                    End Using
                Case "ye"
                    Using b As New SolidBrush(Color.FromArgb(70, &HC9, &H97, &H0))
                        g.FillRectangle(b, r)
                    End Using
                    Using p As New Pen(Color.FromArgb(&HC9, &H97, &H0), 2)
                        g.DrawRectangle(p, r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2)
                    End Using
                Case "b1", "b2", "b3"
                    Dim st As Integer = CInt(name.Substring(1))
                    Using b As New SolidBrush(Color.FromArgb(70, PvCellGrid.StateColor(st)))
                        g.FillRectangle(b, r)
                    End Using
                    Using p As New Pen(PvCellGrid.StateColor(st), 2)
                        g.DrawRectangle(p, r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2)
                    End Using
            End Select
        End Sub
    End Class

End Namespace
