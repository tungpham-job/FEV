Imports System.Drawing
Imports System.Windows.Forms

Namespace Controls

    ''' <summary>Một mục trong menu Gần đây: Label là chữ hiển thị, Path là đường dẫn thật.</summary>
    Friend Class RecentEntry
        Public Property Label As String
        Public Property Path As String
        ''' <summary>Nhãn loại theo đuôi file ([XLSM], [DVB], [DWG], [XLS→XLSM]) hoặc [Thư mục], vẽ bằng KindColor, rỗng thì không có nhãn.</summary>
        Public Property Kind As String = ""
        Public Property KindColor As Color
    End Class

    ''' <summary>Mục menu có dấu ✕ ở cuối dòng. Bấm ✕ thì phát RemoveRequested thay cho Click.</summary>
    Friend NotInheritable Class RecentMenuItem
        Inherits ToolStripMenuItem

        Public Event RemoveRequested As EventHandler
        Private Const XWidth As Integer = 30
        Private _hotX As Boolean

        Public ReadOnly Kind As String
        Public ReadOnly KindColor As Color

        Public Sub New(text As String, Optional kind As String = "", Optional kindColor As Color = Nothing, Optional spacer As String = "")
            ' Thêm khoảng trắng cứng ở cuối để menu tự tính đủ chỗ cho ✕ (Padding/GetPreferredSize không được menu tính vào độ rộng);
            ' spacer là khoảng trắng cứng ở đầu chừa chỗ cho nhãn loại, nhãn được vẽ đè lên đó (xem RecentMenu.OnRenderText)
            MyBase.New(spacer & text & New String(ChrW(&HA0), 10))
            Me.Kind = kind
            Me.KindColor = kindColor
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

        ' Cột nhãn loại: rộng bằng nhãn dài nhất, các tên file thẳng hàng
        Private Shared _tagW As Integer

        Public Shared Sub Populate(menu As ContextMenuStrip, getEntries As Func(Of IEnumerable(Of RecentEntry)),
                                   onPick As Action(Of String), onRemove As Action(Of String), onOther As Action,
                                   Optional onOtherDir As Action = Nothing,
                                   Optional onDefault As Action = Nothing, Optional defaultHint As String = "", Optional defaultEnabled As Boolean = True,
                                   Optional otherCaption As String = "Chọn file...")
            menu.Items.Clear()
            menu.Font = New Font(Core.Loc.FontName, 9.75F)
            menu.Items.Add(New ToolStripMenuItem(Core.Loc.T("Gần đây")) With {.Enabled = False})
            menu.Items.Add(New ToolStripSeparator())

            ' Chừa chỗ ở đầu dòng cho nhãn loại: số khoảng trắng cứng đủ rộng bằng nhãn dài nhất + khe hở
            Dim entries As List(Of RecentEntry) = getEntries().ToList()
            Dim flags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine
            Using bold As New Font(menu.Font, FontStyle.Bold)
                _tagW = TextRenderer.MeasureText("[XLSM]", bold, Size.Empty, flags).Width
                For Each entry As RecentEntry In entries
                    _tagW = Math.Max(_tagW, TextRenderer.MeasureText(Core.Loc.T(entry.Kind), bold, Size.Empty, flags).Width)
                Next
            End Using
            Dim nbspW As Double = TextRenderer.MeasureText(New String(ChrW(&HA0), 10), menu.Font, Size.Empty, flags).Width / 10.0
            Dim spacer As New String(ChrW(&HA0), CInt(Math.Ceiling((_tagW + 8) / Math.Max(nbspW, 1.0))))

            For Each entry As RecentEntry In entries
                Dim p As String = entry.Path
                Dim it As New RecentMenuItem(entry.Label, Core.Loc.T(entry.Kind), entry.KindColor, If(entry.Kind.Length > 0, spacer, ""))
                AddHandler it.Click, Sub() onPick(p)
                AddHandler it.RemoveRequested,
                    Sub()
                        _keepOpen = menu
                        onRemove(p)
                        ' Dựng lại sau khi sự kiện click kết thúc để không hủy mục đang xử lý
                        menu.BeginInvoke(New Action(Sub() Populate(menu, getEntries, onPick, onRemove, onOther, onOtherDir, onDefault, defaultHint, defaultEnabled, otherCaption)))
                    End Sub
                menu.Items.Add(it)
            Next

            ' Nhãn loại được vẽ đè lên phần chừa trống sau khi menu vẽ chữ
            Dim rend As ToolStripRenderer = menu.Renderer
            RemoveHandler rend.RenderItemText, AddressOf OnRenderText
            AddHandler rend.RenderItemText, AddressOf OnRenderText

            menu.Items.Add(New ToolStripSeparator())
            If onDefault IsNot Nothing Then
                Dim def As New ToolStripMenuItem(Core.Loc.T("Mặc định") & If(defaultHint.Length > 0, "   →  " & defaultHint, "")) With {
                    .Font = New Font(menu.Font, FontStyle.Bold), .Enabled = defaultEnabled
                }
                AddHandler def.Click, Sub() onDefault()
                menu.Items.Add(def)
            End If
            Dim other As New ToolStripMenuItem(Core.Loc.T(otherCaption)) With {.Font = New Font(menu.Font, FontStyle.Bold)}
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

        ''' <summary>Nhãn loại theo đuôi file, ví dụ [XLSM]; hai file khác đuôi ghi cả hai [XLS→XLSM].</summary>
        Public Shared Function ExtTag(path As String, Optional other As String = "") As String
            Dim a As String = IO.Path.GetExtension(path).TrimStart("."c).ToUpperInvariant()
            Dim b As String = IO.Path.GetExtension(other).TrimStart("."c).ToUpperInvariant()
            Return "[" & If(b.Length = 0 OrElse a = b, a, a & "→" & b) & "]"
        End Function

        Private Shared Sub OnRenderText(sender As Object, e As ToolStripItemTextRenderEventArgs)
            Dim it As RecentMenuItem = TryCast(e.Item, RecentMenuItem)
            If it Is Nothing OrElse it.Kind.Length = 0 Then Return
            Using bold As New Font(e.TextFont, FontStyle.Bold)
                TextRenderer.DrawText(e.Graphics, it.Kind, bold,
                                      New Rectangle(e.TextRectangle.Left, e.TextRectangle.Top, _tagW + 6, e.TextRectangle.Height),
                                      If(it.Enabled, it.KindColor, Palette.Muted),
                                      TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine)
            End Using
        End Sub

        Private Shared Sub OnClosing(sender As Object, e As ToolStripDropDownClosingEventArgs)
            If e.CloseReason = ToolStripDropDownCloseReason.ItemClicked AndAlso Object.ReferenceEquals(sender, _keepOpen) Then
                e.Cancel = True
                _keepOpen = Nothing
            End If
        End Sub
    End Class

End Namespace
