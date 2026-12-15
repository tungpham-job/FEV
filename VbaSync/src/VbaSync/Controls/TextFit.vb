Imports System.Drawing
Imports System.Windows.Forms

Namespace Controls

    ''' <summary>Rút gọn chuỗi một dòng cho vừa chiều rộng: cắt phần giữa và thay bằng "…" (giữ đầu và đuôi tên file).</summary>
    Friend Module TextFit

        ''' <param name="prefix">Phần đứng trước text trên cùng một dòng (đã dịch), được tính vào chiều rộng.</param>
        Public Function MidEllipsis(text As String, font As Font, maxWidth As Integer, Optional prefix As String = "") As String
            If String.IsNullOrEmpty(text) Then Return text
            Dim flags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine
            Dim big As New Size(Integer.MaxValue, 0)
            If TextRenderer.MeasureText(prefix & text, font, big, flags).Width <= maxWidth Then Return text
            Dim keep As Integer = text.Length - 1
            While keep > 2
                Dim head As Integer = (keep + 1) \ 2
                Dim tail As Integer = keep \ 2
                Dim s As String = text.Substring(0, head) & "…" & text.Substring(text.Length - tail)
                If TextRenderer.MeasureText(prefix & s, font, big, flags).Width <= maxWidth Then Return s
                keep -= 1
            End While
            Return text.Substring(0, 1) & "…"
        End Function

    End Module

End Namespace