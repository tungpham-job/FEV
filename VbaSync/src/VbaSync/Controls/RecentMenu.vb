Imports System.Drawing
Imports System.Windows.Forms

Namespace Controls

    ''' <summary>Một mục trong menu Gần đây: Label là chữ hiển thị, Path là đường dẫn thật.</summary>
    Friend Class RecentEntry
        Public Property Label As String
        Public Property Path As String
    End Class

    ''' <summary>Mục menu có dấu ✕ ở cuối dòng. Bấm ✕ thì phát RemoveRequested thay cho Click.</summary>
    Friend NotInheritable Class RecentMenuItem
        Inherits ToolStripMenuItem

        Public Event RemoveRequested As EventHandler
        Private Const XWidth As Integer = 30
        Private _hotX As Boolean

        Public Sub New(text As String)
            ' Thêm khoảng trắng cứng ở cuối để menu tự tính đủ chỗ cho ✕ (Padding/GetPreferredSize không được menu tính vào độ rộng)
            MyBase.New(text & New String(ChrW(&HA0), 10))
        End Sub

        Private Function XRect() As Rectangle
            Return New Rectangle(Width - XWidth, (Height - 22) \ 2, 22, 22)
        End Function


        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            MyBase.OnPaint(e)
            Dim r As Rectangle = XRect()
            If _hotX Then
                Using b As New SolidBrush(Color.FromArgb(60, Palette.MsgRed))
                    e.Graphics.FillRectangle(b, r)
                End Using
            End If
            Using f As New Font("Segoe UI Symbol", 8.5F, If(_hotX, FontStyle.Bold, FontStyle.Regular))
                TextRenderer.DrawText(e.Graphics, ChrW(&H2715), f, r, If(_hotX, Palette.MsgRed, Palette.Muted),
                                      TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
            End Using
        End Sub

        Protected Overrides Sub OnMouseMove(mea As MouseEventArgs)
            MyBase.OnMouseMove(mea)
            Dim hot As Boolean = XRect().Contains(mea.Location)
            If hot <> _hotX Then
                _hotX = hot
                Invalidate()
            End If
        End Sub

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            MyBase.OnMouseLeave(e)
            If _hotX Then
                _hotX = False
                Invalidate()
            End If
        End Sub

        Protected Overrides Sub OnClick(e As EventArgs)
            If _hotX Then
                RaiseEvent RemoveRequested(Me, e)
            Else
                MyBase.OnClick(e)
            End If
        End Sub
    End Class

    ''' <summary>Dựng menu Gần đây có ✕ ở từng mục; bấm ✕ xóa mục khỏi danh sách, menu vẫn mở.</summary>
    Friend NotInheritable Class RecentMenu
        Private Sub New()
        End Sub

        Private Shared _keepOpen As ContextMenuStrip

        Public Shared Sub Populate(menu As ContextMenuStrip, getEntries As Func(Of IEnumerable(Of RecentEntry)),
                                   onPick As Action(Of String), onRemove As Action(Of String), onOther As Action,
                                   Optional onOtherDir As Action = Nothing)
            menu.Items.Clear()
            menu.Font = New Font(Core.Loc.FontName, 9.75F)
            menu.Items.Add(New ToolStripMenuItem(Core.Loc.T("Gần đây")) With {.Enabled = False})
            menu.Items.Add(New ToolStripSeparator())
            For Each entry As RecentEntry In getEntries()
                Dim p As String = entry.Path
                Dim it As New RecentMenuItem(entry.Label)
                AddHandler it.Click, Sub() onPick(p)
                AddHandler it.RemoveRequested,
                    Sub()
                        _keepOpen = menu
                        onRemove(p)
                        ' Dựng lại sau khi sự kiện click kết thúc để không hủy mục đang xử lý
                        menu.BeginInvoke(New Action(Sub() Populate(menu, getEntries, onPick, onRemove, onOther)))
                    End Sub
                menu.Items.Add(it)
            Next
            menu.Items.Add(New ToolStripSeparator())
            Dim other As New ToolStripMenuItem(Core.Loc.T("Chọn khác...")) With {.Font = New Font(menu.Font, FontStyle.Bold)}
            AddHandler other.Click, Sub() onOther()
            menu.Items.Add(other)
            If onOtherDir IsNot Nothing Then
                Dim otherDir As New ToolStripMenuItem(Core.Loc.T("Chọn thư mục...")) With {.Font = New Font(menu.Font, FontStyle.Bold)}
                AddHandler otherDir.Click, Sub() onOtherDir()
                menu.Items.Add(otherDir)
            End If
            menu.MinimumSize = New Size(280, 0)
            RemoveHandler menu.Closing, AddressOf OnClosing
            AddHandler menu.Closing, AddressOf OnClosing
        End Sub

        Private Shared Sub OnClosing(sender As Object, e As ToolStripDropDownClosingEventArgs)
            If e.CloseReason = ToolStripDropDownCloseReason.ItemClicked AndAlso Object.ReferenceEquals(sender, _keepOpen) Then
                e.Cancel = True
                _keepOpen = Nothing
            End If
        End Sub
    End Class

End Namespace
