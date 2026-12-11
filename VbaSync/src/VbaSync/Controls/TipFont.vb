Imports System.Drawing
Imports System.Windows.Forms

Namespace Controls

    ''' <summary>
    ''' ToolTip mặc định của Windows dùng font hệ thống (ở máy Windows tiếng Nhật là MS UI Gothic nên chữ Việt có dấu bị lỗi).
    ''' Ở giao diện tiếng Việt, vẽ lại tooltip bằng font Arial. Giao diện tiếng Nhật giữ nguyên tooltip mặc định.
    ''' </summary>
    Public NotInheritable Class TipFont
        Private Sub New()
        End Sub

        Private Const FontNameVi As String = "Arial"
        Private Const FontSizeVi As Single = 9.0F

        Public Shared Sub Apply(tip As ToolTip)
            If Core.Loc.IsJa Then Return
            tip.OwnerDraw = True
            AddHandler tip.Popup, AddressOf OnPopup
            AddHandler tip.Draw, AddressOf OnDraw
        End Sub

        Private Shared Sub OnPopup(sender As Object, e As PopupEventArgs)
            Dim tip As ToolTip = DirectCast(sender, ToolTip)
            Dim text As String = tip.GetToolTip(e.AssociatedControl)
            Using f As New Font(FontNameVi, FontSizeVi)
                Dim sz As Size = TextRenderer.MeasureText(text, f)
                e.ToolTipSize = New Size(sz.Width + 12, sz.Height + 8)
            End Using
        End Sub

        Private Shared Sub OnDraw(sender As Object, e As DrawToolTipEventArgs)
            e.DrawBackground()
            e.DrawBorder()
            Using f As New Font(FontNameVi, FontSizeVi)
                TextRenderer.DrawText(e.Graphics, e.ToolTipText, f,
                                      New Rectangle(6, 0, e.Bounds.Width - 6, e.Bounds.Height),
                                      SystemColors.InfoText,
                                      TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
            End Using
        End Sub
    End Class

End Namespace
