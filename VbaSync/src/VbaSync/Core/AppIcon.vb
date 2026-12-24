Imports System.Drawing
Imports System.Reflection

Namespace Core

    ''' <summary>Icon của ứng dụng, nhúng trong exe (Resources\VbaSync.ico, nhiều kích thước).</summary>
    Public NotInheritable Class AppIcon
        Private Sub New()
        End Sub

        ''' <summary>Ảnh PNG cỡ lớn nhất trong file .ico (Icon.ToBitmap không đọc được khung PNG); Nothing nếu không có.</summary>
        Public Shared Function LargeBitmap() As Bitmap
            Using s As IO.Stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("VbaSync.ico")
                If s Is Nothing Then Return Nothing
                Dim ms As New IO.MemoryStream()
                s.CopyTo(ms)
                Dim b As Byte() = ms.ToArray()
                Dim best As Integer = -1, bestSize As Integer = 0
                For i As Integer = 0 To BitConverter.ToUInt16(b, 4) - 1
                    Dim e As Integer = 6 + 16 * i
                    Dim size As Integer = If(b(e) = 0, 256, CInt(b(e)))
                    If size > bestSize AndAlso b(BitConverter.ToInt32(b, e + 12)) = &H89 Then
                        best = e
                        bestSize = size
                    End If
                Next
                If best < 0 Then Return Nothing
                Using png As New IO.MemoryStream(b, BitConverter.ToInt32(b, best + 12), BitConverter.ToInt32(b, best + 8))
                    Using img As New Bitmap(png)
                        Return New Bitmap(img)
                    End Using
                End Using
            End Using
        End Function

        Public Shared Function Load() As Icon
            Using s As IO.Stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("VbaSync.ico")
                If s Is Nothing Then Return Nothing
                Return New Icon(s)
            End Using
        End Function
    End Class

End Namespace
