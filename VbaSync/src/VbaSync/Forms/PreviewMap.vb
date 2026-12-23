Imports System.Drawing
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>
    ''' Dải bản đồ khác biệt (v1.56.0) ở mép phải khung A | B của Preview Word: mỗi hàng Sửa/Thêm/Xóa là một vạch màu đúng tỉ lệ vị trí trong tài liệu đang hiện,
    ''' vạch cam đậm là khối đang xem, khung cam là vùng đang nhìn thấy. Bấm hoặc kéo để nhảy tới vị trí đó.
    ''' </summary>
    Friend NotInheritable Class PvDiffStrip
        Inherits Control

        Private ReadOnly _view As PvDocView
        Private _drag As Boolean

        Public Sub New(view As PvDocView)
            _view = view
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            Dock = DockStyle.Right
            Width = 16
            BackColor = Palette.Surface
            Cursor = Cursors.Hand
            AddHandler _view.ViewChanged, Sub() Invalidate()
            Dim tip As New ToolTip()
            TipFont.Apply(tip)
            tip.SetToolTip(Me, Loc.T("Bản đồ khác biệt: bấm hoặc kéo để nhảy tới vị trí"))
        End Sub

        Private Shared Function KindColor(k As RowKind) As Color
            Select Case k
                Case RowKind.Added : Return PvCellGrid.StateColor(2)
                Case RowKind.Deleted : Return PvCellGrid.StateColor(3)
                Case Else : Return PvCellGrid.StateColor(1)
            End Select
        End Function

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.Clear(Palette.Surface)
            Using pen As New Pen(Palette.Line)
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1)
            End Using
            Dim total As Single = Math.Max(1, _view.TotalHeight)
            Dim h As Single = Height - 2
            For Each it As PvDocItem In _view.Items
                If it.Kind <> 0 OrElse it.Row Is Nothing OrElse it.Row.Kind = RowKind.Same Then Continue For
                Dim y As Integer = 1 + CInt(it.Top / total * h)
                Dim hh As Integer = Math.Max(2, CInt(it.Height / total * h))
                Using br As New SolidBrush(KindColor(it.Row.Kind))
                    g.FillRectangle(br, 3, y, Width - 6, hh)
                End Using
                If it.RowIndex >= _view.CurFirst AndAlso it.RowIndex <= _view.CurLast Then
                    Using br As New SolidBrush(Palette.Orange)
                        g.FillRectangle(br, 1, y, 3, hh)
                    End Using
                End If
            Next
            Dim vy As Integer = 1 + CInt(_view.ScrollOffset / total * h)
            Dim vh As Integer = Math.Max(6, CInt(_view.ViewportHeight / total * h))
            Using br As New SolidBrush(Color.FromArgb(40, Palette.Orange))
                g.FillRectangle(br, 1, vy, Width - 2, vh)
            End Using
            Using pen As New Pen(Palette.Orange, 1)
                g.DrawRectangle(pen, 1, vy, Width - 3, vh - 1)
            End Using
        End Sub

        Private Sub JumpTo(y As Integer)
            Dim total As Single = Math.Max(1, _view.TotalHeight)
            Dim h As Single = Math.Max(1, Height - 2)
            Dim target As Integer = CInt((y - 1) / h * total) - _view.ViewportHeight \ 2
            _view.ScrollToOffset(Math.Max(0, target))
        End Sub

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            MyBase.OnMouseDown(e)
            If e.Button <> MouseButtons.Left Then Return
            _drag = True
            JumpTo(e.Y)
        End Sub

        Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
            MyBase.OnMouseMove(e)
            If _drag Then JumpTo(e.Y)
        End Sub

        Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
            MyBase.OnMouseUp(e)
            _drag = False
        End Sub
    End Class

End Namespace