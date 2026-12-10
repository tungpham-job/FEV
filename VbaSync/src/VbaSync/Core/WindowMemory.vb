Imports System.Drawing
Imports System.Globalization
Imports System.Windows.Forms

Namespace Core

    ''' <summary>
    ''' Nhớ vị trí, kích thước, trạng thái phóng to của cửa sổ chính và cửa sổ Compare (settings.json, dạng "x,y,w,h").
    ''' Vị trí đã nhớ không còn nằm trong màn hình nào (rút màn hình phụ, đổi độ phân giải) thì đưa vào màn hình gần nhất.
    ''' </summary>
    Public NotInheritable Class WindowMemory
        Private Sub New()
        End Sub

        Public Shared Function Format(r As Rectangle) As String
            Return String.Join(",", {r.Left, r.Top, r.Width, r.Height}.Select(Function(n) n.ToString(CultureInfo.InvariantCulture)))
        End Function

        Public Shared Function TryParse(text As String, ByRef r As Rectangle) As Boolean
            If String.IsNullOrEmpty(text) Then Return False
            Dim p As String() = text.Split(","c)
            If p.Length <> 4 Then Return False
            Dim n(3) As Integer
            For i As Integer = 0 To 3
                If Not Integer.TryParse(p(i).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, n(i)) Then Return False
            Next
            If n(2) < 200 OrElse n(3) < 150 Then Return False
            r = New Rectangle(n(0), n(1), n(2), n(3))
            Return True
        End Function

        ''' <summary>Áp vị trí đã nhớ cho form (trước khi hiện). Trả về True nếu đã áp; chưa nhớ gì thì không đổi gì.</summary>
        Public Shared Function Restore(f As Form, saved As String, maximized As Boolean) As Boolean
            Dim r As Rectangle
            If Not TryParse(saved, r) Then Return False
            Dim wa As Rectangle = Screen.FromRectangle(r).WorkingArea
            Dim w As Integer = Math.Max(f.MinimumSize.Width, Math.Min(r.Width, wa.Width))
            Dim h As Integer = Math.Max(f.MinimumSize.Height, Math.Min(r.Height, wa.Height))
            Dim bounds As New Rectangle(r.Left, r.Top, w, h)
            If Not TitleBarVisible(bounds) Then
                bounds.X = wa.Left + (wa.Width - w) \ 2
                bounds.Y = wa.Top + (wa.Height - h) \ 2
            End If
            f.StartPosition = FormStartPosition.Manual
            f.Bounds = bounds
            If maximized Then f.WindowState = FormWindowState.Maximized
            Return True
        End Function

        ''' <summary>Thanh tiêu đề còn đủ phần nhìn thấy trên một màn hình nào đó để kéo được.</summary>
        Private Shared Function TitleBarVisible(b As Rectangle) As Boolean
            Dim bar As New Rectangle(b.Left, b.Top, b.Width, 32)
            For Each s As Screen In Screen.AllScreens
                Dim i As Rectangle = Rectangle.Intersect(bar, s.WorkingArea)
                If i.Width >= 100 AndAlso i.Height >= 20 Then Return True
            Next
            Return False
        End Function

        ''' <summary>Vị trí cần lưu: khi đang phóng to hay thu nhỏ thì lấy kích thước bình thường (RestoreBounds).</summary>
        Public Shared Function Capture(f As Form, ByRef maximized As Boolean) As String
            maximized = (f.WindowState = FormWindowState.Maximized)
            Dim r As Rectangle = If(f.WindowState = FormWindowState.Normal, f.Bounds, f.RestoreBounds)
            Return Format(r)
        End Function
    End Class

End Namespace