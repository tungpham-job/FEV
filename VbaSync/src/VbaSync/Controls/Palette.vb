Imports System.Drawing
Imports System.Drawing.Drawing2D

Namespace Controls

    Friend Module Palette
        Public ReadOnly Bg As Color = ColorTranslator.FromHtml("#EEF1F0")
        Public ReadOnly Ink As Color = ColorTranslator.FromHtml("#17211F")
        Public ReadOnly Muted As Color = ColorTranslator.FromHtml("#4B5563")
        Public ReadOnly Line As Color = ColorTranslator.FromHtml("#D9DEE5")
        Public ReadOnly BtnBorder As Color = ColorTranslator.FromHtml("#C9D0DA")
        Public ReadOnly BtnText As Color = ColorTranslator.FromHtml("#1B2230")
        Public ReadOnly Green As Color = ColorTranslator.FromHtml("#1B7A4A")
        Public ReadOnly Blue As Color = ColorTranslator.FromHtml("#0B5CAD")
        Public ReadOnly Orange As Color = ColorTranslator.FromHtml("#9A4B00")
        Public ReadOnly Dark As Color = ColorTranslator.FromHtml("#143D36")
        Public ReadOnly RowLine As Color = ColorTranslator.FromHtml("#EDF0F4")
        Public ReadOnly RowCurrent As Color = ColorTranslator.FromHtml("#F0F6FD")

        Public Function RoundRect(r As Rectangle, radius As Integer) As GraphicsPath
            Dim d As Integer = radius * 2
            Dim p As New GraphicsPath()
            p.AddArc(r.X, r.Y, d, d, 180, 90)
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90)
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90)
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90)
            p.CloseFigure()
            Return p
        End Function
    End Module

End Namespace
