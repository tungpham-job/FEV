Imports System.Drawing
Imports System.Windows.Forms

Namespace Controls

    ''' <summary>
    ''' ToolTip mặc định của Windows dùng font hệ thống (ở máy Windows tiếng Nhật chữ Việt có dấu bị lỗi).
    ''' Vẽ lại tooltip bằng font giao diện (Loc.FontName). Tooltip hiện bằng Show() thì gán chữ vào Tag trước khi gọi.
    ''' </summary>
    Public NotInheritable Class TipFont
        Private Sub New()
        End Sub

        Private Const FontSize As Single = 9.0F

        Public Shared Sub Apply(tip As ToolTip)
            tip.OwnerDraw = True
            AddHandler tip.Popup, AddressOf OnPopup
            AddHandler tip.Draw, AddressOf OnDraw
        End Sub

        Private Shared Sub OnPopup(sender As Object, e As PopupEventArgs)
            Dim tip As ToolTip = DirectCast(sender, ToolTip)
            Dim text As String = tip.GetToolTip(e.AssociatedControl)
            If String.IsNullOrEmpty(text) Then text = TryCast(tip.Tag, String)
            Using f As New Font(Core.Loc.FontName, FontSize)
                Dim sz As Size = TextRenderer.MeasureText(text, f)
                e.ToolTipSize = New Size(sz.Width + 12, sz.Height + 8)
            End Using
        End Sub

        Private Shared Sub OnDraw(sender As Object, e As DrawToolTipEventArgs)
            e.DrawBackground()
            e.DrawBorder()
            Using f As New Font(Core.Loc.FontName, FontSize)
                ' VerticalCenter không có tác dụng với chữ nhiều dòng nên tự canh giữa theo chiều cao
                Dim h As Integer = TextRenderer.MeasureText(e.ToolTipText, f).Height
                TextRenderer.DrawText(e.Graphics, e.ToolTipText, f, New Point(6, (e.Bounds.Height - h) \ 2),
                                      SystemColors.InfoText, TextFormatFlags.NoPadding)
            End Using
        End Sub
    End Class

End Namespace
