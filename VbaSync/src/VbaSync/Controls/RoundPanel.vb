Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

Namespace Controls

    ''' <summary>Khung trắng bo góc, tùy chọn viền trên dày màu.</summary>
    Public Class RoundPanel
        Inherits Panel

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or
                     ControlStyles.SupportsTransparentBackColor, True)
            BackColor = Color.Transparent
        End Sub

        Public Property FillColor As Color = Color.White
        Public Property BorderColor As Color = Palette.Line
        Public Property Radius As Integer = 8
        Public Property AccentColor As Color = Color.Empty
        Public Property AccentHeight As Integer = 4

        Protected Overrides Sub OnPaintBackground(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            Dim outer As Color = Palette.Bg
            Dim p0 As Control = Parent
            Do While p0 IsNot Nothing
                If p0.BackColor.A = 255 Then outer = p0.BackColor : Exit Do
                p0 = p0.Parent
            Loop
            g.Clear(outer)
            g.SmoothingMode = SmoothingMode.AntiAlias

            Dim r As New Rectangle(0, 0, Width - 1, Height - 1)
            Using path As GraphicsPath = Palette.RoundRect(r, Radius)
                Using b As New SolidBrush(FillColor)
                    g.FillPath(b, path)
                End Using
                Using p As New Pen(BorderColor)
                    g.DrawPath(p, path)
                End Using
                If Not AccentColor.IsEmpty Then
                    Dim state As GraphicsState = g.Save()
                    g.SetClip(path, CombineMode.Intersect)
                    Using b As New SolidBrush(AccentColor)
                        g.FillRectangle(b, 0, 0, Width, AccentHeight)
                    End Using
                    g.Restore(state)
                End If
            End Using
        End Sub
    End Class

    ''' <summary>Thẻ hai phía: nhãn nhỏ, tên lớn, đường dẫn, các nút nằm bên phải.</summary>
    Public Class CardPanel
        Inherits RoundPanel

        Private ReadOnly _host As New FlowLayoutPanel()
        Private _caption As String = ""
        Private _title As String = ""
        Private _subPath As String = ""

        Public Sub New()
            _host.Dock = DockStyle.Right
            _host.AutoSize = True
            _host.AutoSizeMode = AutoSizeMode.GrowAndShrink
            _host.WrapContents = False
            _host.FlowDirection = FlowDirection.LeftToRight
            _host.BackColor = Color.Transparent
            _host.Padding = New Padding(0, 26, 12, 0)
            Controls.Add(_host)
            AccentHeight = 4
            Height = 82
        End Sub

        Public Sub AddButton(btn As RoundButton)
            btn.Margin = New Padding(12, 0, 0, 0)
            _host.Controls.Add(btn)
        End Sub

        Public Property Caption As String
            Get
                Return _caption
            End Get
            Set(value As String)
                _caption = value : Invalidate()
            End Set
        End Property

        Public Property Title As String
            Get
                Return _title
            End Get
            Set(value As String)
                _title = value : Invalidate()
            End Set
        End Property

        Public Property SubPath As String
            Get
                Return _subPath
            End Get
            Set(value As String)
                _subPath = value : Invalidate()
            End Set
        End Property

        Protected Overrides Sub OnLayout(levent As LayoutEventArgs)
            MyBase.OnLayout(levent)
            Invalidate()
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            MyBase.OnPaint(e)
            Dim right As Integer = _host.Left - 8
            If right < 40 Then right = Width - 16
            Dim w As Integer = right - 16
            Dim flags As TextFormatFlags = TextFormatFlags.Left Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine

            Using small As New Font(Font.FontFamily, 9.0F)
                Using big As New Font("Arial", 12.0F, FontStyle.Bold)
                    TextRenderer.DrawText(e.Graphics, _caption, small, New Rectangle(16, 15, w, 17), Palette.Muted,
                                          flags Or TextFormatFlags.EndEllipsis)
                    TextRenderer.DrawText(e.Graphics, _title, big, New Rectangle(16, 32, w, 22), Palette.Ink,
                                          flags Or TextFormatFlags.EndEllipsis)
                    TextRenderer.DrawText(e.Graphics, _subPath, small, New Rectangle(16, 55, w, 17), Palette.Muted,
                                          flags Or TextFormatFlags.PathEllipsis)
                End Using
            End Using
        End Sub
    End Class

End Namespace
