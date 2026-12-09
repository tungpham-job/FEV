Imports System.Drawing
Imports System.Reflection

Namespace Core

    ''' <summary>Icon của ứng dụng, nhúng trong exe (Resources\VbaSync.ico, nhiều kích thước).</summary>
    Public NotInheritable Class AppIcon
        Private Sub New()
        End Sub

        Public Shared Function Load() As Icon
            Using s As IO.Stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("VbaSync.ico")
                If s Is Nothing Then Return Nothing
                Return New Icon(s)
            End Using
        End Function
    End Class

End Namespace
