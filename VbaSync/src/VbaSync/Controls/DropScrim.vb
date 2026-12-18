Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

Namespace Controls

    ''' <summary>
    ''' Lớp làm mờ cửa sổ khi đang kéo file: ảnh chụp cửa sổ đã phủ màu tối, đặt lên trên mọi control; hai thẻ nằm trong lỗ của Region nên vẫn sáng.
    ''' Lớp này cũng nhận sự kiện kéo thả (MainForm nối chung với các control khác). Có thể hiện một nhãn nhỏ giữa hai thẻ.
    ''' </summary>
    Friend NotInheritable Class DropScrim
        Inherits Control

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.Opaque, True)
            Visible = False
            AllowDrop = True
        End Sub

        Public Property Image As Bitmap
        Private _pill As String = ""
        Private _pillRect As Rectangle

        Public Sub SetPill(text As String, bounds As Rectangle)
            _pill = If(text, "")
            _pillRect = bounds
            Invalidate()
        End Sub

        ''' <summary>Cắt lỗ trong Region theo toạ độ của chính control (các thẻ cần để sáng).</summary>
        Public Sub SetHoles(holes As IEnumerable(Of Rectangle))
            Dim r As New Region(New Rectangle(0, 0, Width, Height))
            For Each h As Rectangle In holes
                Using path As GraphicsPath = Palette.RoundRect(New Rectangle(h.X, h.Y, h.Width - 1, h.Height - 1), 8)
                    r.Exclude(path)
                End Using
            Next
            Dim old As Region = Region
            Region = r
            ' Mỗi lần kéo file tạo Region mới: giải phóng Region cũ để không rò GDI
            If old IsNot Nothing Then old.Dispose()
        End Sub

        Public Sub ReleaseImage()
            If Image IsNot Nothing Then
                Image.Dispose()
                Image = Nothing
            End If
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            If Image IsNot Nothing Then
                e.Graphics.DrawImageUnscaled(Image, 0, 0)
            Else
                e.Graphics.Clear(Color.FromArgb(60, 70, 66))
            End If
            If _pill.Length > 0 AndAlso Not _pillRect.IsEmpty Then
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias
                Using path As GraphicsPath = Palette.RoundRect(_pillRect, 8)
                    Using b As New SolidBrush(Color.FromArgb(38, 51, 46))
                        e.Graphics.FillPath(b, path)
                    End Using
                End Using
                Using f As New Font(Core.Loc.FontName, 9.0F, FontStyle.Bold)
                    TextRenderer.DrawText(e.Graphics, _pill, f, _pillRect, Color.White,
                                          TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.WordBreak Or TextFormatFlags.NoPadding)
                End Using
            End If
        End Sub
    End Class

End Namespace