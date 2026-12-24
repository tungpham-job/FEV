Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Reflection
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>Nhãn nền nhạt, viền màu cho loại khác biệt trong các cửa sổ Preview. kind: 1 sửa, 2 thêm, 3 xóa, 4 di chuyển.</summary>
    Friend Module PvBadge

        Private ReadOnly Inks As String() = {"#0B5CAD", "#1B7A4A", "#C0182B", "#8A6700"}
        Private ReadOnly Fills As String() = {"#D6E8FB", "#D5F0E0", "#FBDCE0", "#FCEDB5"}

        ''' <summary>Màu chữ của một loại khác biệt (tone Tối đã pha sáng).</summary>
        Public Function InkOf(kind As Integer) As Color
            If Palette.Surface.GetBrightness() >= 0.5F Then Return ColorTranslator.FromHtml(Inks(kind - 1))
            Return Mix(If(kind = 4, Color.FromArgb(&HC9, &H97, &H0), PvCellGrid.StateColor(kind)), Color.White, 0.5)
        End Function

        Public Sub Draw(g As Graphics, r As Rectangle, text As String, baseFont As Font, kind As Integer)
            Dim ink As Color = InkOf(kind)
            Dim fill As Color = ColorTranslator.FromHtml(Fills(kind - 1))
            ' Tone Tối: pha màu loại với màu nền bảng
            If Palette.Surface.GetBrightness() < 0.5F Then
                Dim base As Color = If(kind = 4, Color.FromArgb(&HC9, &H97, &H0), PvCellGrid.StateColor(kind))
                fill = Mix(Palette.Surface, base, 0.3)
            End If
            Dim old As SmoothingMode = g.SmoothingMode
            g.SmoothingMode = SmoothingMode.AntiAlias
            Using path As New GraphicsPath()
                Dim d As Integer = r.Height
                path.AddArc(r.X, r.Y, d, d, 90, 180)
                path.AddArc(r.Right - d, r.Y, d, d, 270, 180)
                path.CloseFigure()
                Using br As New SolidBrush(fill)
                    g.FillPath(br, path)
                End Using
                Using pen As New Pen(ink)
                    g.DrawPath(pen, path)
                End Using
            End Using
            g.SmoothingMode = old
            Using f As New Font(baseFont, FontStyle.Bold)
                TextRenderer.DrawText(g, text, f, r, ink,
                                      TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix)
            End Using
        End Sub

        Private Function Mix(a As Color, b As Color, t As Double) As Color
            Return Color.FromArgb(CInt(a.R + (CInt(b.R) - a.R) * t), CInt(a.G + (CInt(b.G) - a.G) * t), CInt(a.B + (CInt(b.B) - a.B) * t))
        End Function

        ' Loại khác biệt theo chữ trong cột Loại; 0 = chữ khác (ví dụ loại control), vẽ như thường
        Private Function KindOfText(text As String) As Integer
            If text = Loc.T("Sửa") Then Return 1
            If text = Loc.T("Thêm") Then Return 2
            If text = Loc.T("Xóa") Then Return 3
            If text = Loc.T("Di chuyển") Then Return 4
            Return 0
        End Function

        ''' <summary>Vẽ nhãn ở cột "Loại" của ListView; có blockKind thì vẽ thêm ở cột "Khối".</summary>
        Public Sub Attach(lv As ListView, Optional blockKind As Func(Of ListViewItem, Integer) = Nothing)
            lv.OwnerDraw = True
            GetType(Control).GetProperty("DoubleBuffered", BindingFlags.Instance Or BindingFlags.NonPublic).SetValue(lv, True, Nothing)
            AddHandler lv.DrawColumnHeader, Sub(s, e) e.DrawDefault = True
            AddHandler lv.DrawSubItem,
                Sub(s As Object, e As DrawListViewSubItemEventArgs)
                    Dim isBlock As Boolean = blockKind IsNot Nothing AndAlso e.Header.Text = Loc.T("Khối")
                    Dim kind As Integer = 0
                    If isBlock Then
                        kind = blockKind(e.Item)
                    ElseIf e.Header.Text = Loc.T("Loại") Then
                        kind = KindOfText(e.SubItem.Text)
                    End If
                    If kind = 0 Then
                        e.DrawDefault = True
                        Return
                    End If
                    Dim cell As Rectangle = e.Bounds
                    ' Ô đầu tiên của hàng có Bounds là cả hàng
                    If e.ColumnIndex = 0 Then cell.Width = lv.Columns(0).Width
                    Dim back As Color = If(e.Item.Selected, If(lv.Focused, SystemColors.Highlight, SystemColors.Control), e.SubItem.BackColor)
                    Using br As New SolidBrush(back)
                        e.Graphics.FillRectangle(br, cell.X, cell.Y, cell.Width - 1, cell.Height - 1)
                    End Using
                    Dim w As Integer = Math.Min(If(isBlock, 30, 76), cell.Width - 6)
                    Draw(e.Graphics, New Rectangle(cell.X + 3, cell.Y + 1, w, cell.Height - 3), e.SubItem.Text, lv.Font, kind)
                End Sub
            ' ListView tự vẽ hay mất ô khi rê chuột qua: vẽ lại hàng vừa rê tới
            Dim hovered As ListViewItem = Nothing
            AddHandler lv.MouseMove,
                Sub(s As Object, e As MouseEventArgs)
                    Dim it As ListViewItem = lv.GetItemAt(e.X, e.Y)
                    If it Is Nothing OrElse it Is hovered Then Return
                    hovered = it
                    lv.Invalidate(it.Bounds)
                End Sub
        End Sub

    End Module

End Namespace
