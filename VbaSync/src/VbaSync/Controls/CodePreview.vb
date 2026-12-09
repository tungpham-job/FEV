Imports System.Drawing
Imports System.Windows.Forms
Imports VbaSync.Core

Namespace Controls

    ''' <summary>Khung xem trước code mẫu theo cài đặt đang chỉnh trong màn hình Cài đặt.</summary>
    Friend Class CodePreview
        Inherits Control

        Private Shared ReadOnly Sample As String() = {
            "Attribute VB_Name = ""Mod_Test""",
            "Option Explicit",
            "",
            "' 関数名 : テスト",
            "Function Hello() As String",
            "    Dim n As Long : n = 42",
            "    Hello = ""こんにちは"" ' " & If(Core.Loc.IsJa, "コメント", "chú thích"),
            "End Function"
        }

        Private Const NumW As Integer = 36
        Private Shared ReadOnly TextFlags As TextFormatFlags =
            TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or
            TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine

        Private _settings As AppSettings

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        End Sub

        Public Property Settings As AppSettings
            Get
                Return _settings
            End Get
            Set(value As AppSettings)
                _settings = value
                Invalidate()
            End Set
        End Property

        Private Shared Function StyleOf(s As AppSettings, kind As TokenKind) As TokenStyle
            Return s.ActiveStyles(AppSettings.KeyOf(kind))
        End Function

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            If _settings Is Nothing Then Return
            Dim bg As Color = AppSettings.ParseColor(_settings.ActiveStyles(AppSettings.BackgroundKey).Back, Color.White)
            g.Clear(bg)
            Using code As New Font(_settings.FontName, CSng(_settings.FontSize))
                Dim rowH As Integer = Math.Max(16, code.Height + 3)
                Using nb As New SolidBrush(Palette.CodeGutter)
                    g.FillRectangle(nb, 0, 0, NumW, Height)
                End Using
                Dim barW As Integer = TextRenderer.MeasureText("|", code, Size.Empty, TextFlags).Width
                For i As Integer = 0 To Sample.Length - 1
                    Dim y As Integer = 6 + i * rowH
                    If y > Height Then Exit For
                    TextRenderer.DrawText(g, (i + 1).ToString(), code, New Rectangle(0, y, NumW - 8, rowH), Palette.Muted,
                                          TextFormatFlags.Right Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                    DrawLine(g, code, Sample(i), NumW + 8, y, rowH, barW, bg)
                Next
            End Using
            Using p As New Pen(Palette.Line)
                g.DrawRectangle(p, 0, 0, Width - 1, Height - 1)
            End Using
        End Sub

        Private Sub DrawLine(g As Graphics, code As Font, line As String, x As Integer, y As Integer, rowH As Integer, barW As Integer, bg As Color)
            If line.Length = 0 Then Return
            Dim spans As List(Of TokenSpan) = VbaHighlighter.Tokenize(line)
            Dim cursor As Integer = 0
            For Each sp As TokenSpan In spans
                If sp.Start > cursor Then DrawRun(g, code, line, cursor, sp.Start - cursor, TokenKind.Normal, x, y, rowH, barW)
                DrawRun(g, code, line, sp.Start, sp.Length, sp.Kind, x, y, rowH, barW)
                cursor = sp.Start + sp.Length
            Next
            If cursor < line.Length Then DrawRun(g, code, line, cursor, line.Length - cursor, TokenKind.Normal, x, y, rowH, barW)
        End Sub

        Private Function Prefix(code As Font, s As String, barW As Integer) As Integer
            If s.Length = 0 Then Return 0
            Return TextRenderer.MeasureText(s & "|", code, Size.Empty, TextFlags).Width - barW
        End Function

        Private Sub DrawRun(g As Graphics, code As Font, line As String, start As Integer, length As Integer,
                            kind As TokenKind, x As Integer, y As Integer, rowH As Integer, barW As Integer)
            Dim st As TokenStyle = StyleOf(_settings, kind)
            Dim fs As FontStyle = FontStyle.Regular
            If st.Bold Then fs = fs Or FontStyle.Bold
            If st.Italic Then fs = fs Or FontStyle.Italic
            Dim rx As Integer = x + Prefix(code, line.Substring(0, start), barW)
            Dim txt As String = line.Substring(start, length)
            Dim w As Integer = Prefix(code, txt, barW)
            If Not String.IsNullOrEmpty(st.Back) Then
                Using b As New SolidBrush(AppSettings.ParseColor(st.Back, Color.White))
                    g.FillRectangle(b, rx, y, w, rowH)
                End Using
            End If
            Using f As New Font(code, fs)
                TextRenderer.DrawText(g, txt, f, New Rectangle(rx, y, w + 40, rowH), AppSettings.ParseColor(st.Fore, Color.Black), TextFlags)
            End Using
        End Sub
    End Class

End Namespace
