Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms
Imports VbaSync.Core

Namespace Controls

    Public Class RoundPanel
        Inherits Panel

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or
                     ControlStyles.SupportsTransparentBackColor, True)
            BackColor = Color.Transparent
        End Sub

        Public Property FillColor As Color = Palette.Surface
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

    Public Class CardPanel
        Inherits RoundPanel

        Private ReadOnly _host As New FlowLayoutPanel()
        Private _caption As String = ""
        Private _title As String = ""
        Private _subPath As String = ""
        Private _stamp As String = ""
        Private _warning As String = ""
        Private _dropHot As Boolean
        Private _zone As DropZoneInfo
        Private _managedDrop As Boolean

        ''' <summary>Người dùng thả file hoặc thư mục từ Explorer vào thẻ.</summary>
        Public Event FilesDropped(sender As Object, paths As String())

        ''' <summary>Chỉ dùng khi ManagedDrop = True: đang kéo file qua thẻ (DragEnter hoặc DragOver); chủ thẻ đặt e.Effect.</summary>
        Public Event DropOver(sender As Object, e As DragEventArgs)

        ''' <summary>Chỉ dùng khi ManagedDrop = True: con trỏ kéo rời thẻ.</summary>
        Public Event DropLeft(sender As Object, e As EventArgs)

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
            Height = 106
            AllowDrop = True
            HookDrop(Me)
            HookDrop(_host)
        End Sub

        ''' <summary>Các control con (nút, khung chứa nút) chuyển sự kiện kéo thả về thẻ để thả đâu trong thẻ cũng được.</summary>
        Private Sub HookDrop(c As Control)
            c.AllowDrop = True
            AddHandler c.DragEnter, AddressOf OnCardDragEnter
            AddHandler c.DragOver, AddressOf OnCardDragEnter
            AddHandler c.DragLeave, AddressOf OnCardDragLeave
            AddHandler c.DragDrop, AddressOf OnCardDragDrop
        End Sub

        ''' <summary>True: chủ thẻ (MainForm) tự quyết định hiệu ứng khi kéo qua thẻ (xem DropOver, DropLeft, SetDropZone) thay vì khung viền mặc định.</summary>
        Public Property ManagedDrop As Boolean
            Get
                Return _managedDrop
            End Get
            Set(value As Boolean)
                _managedDrop = value
            End Set
        End Property

        Private Sub OnCardDragEnter(sender As Object, e As DragEventArgs)
            If _managedDrop Then
                If e.Data.GetDataPresent(DataFormats.FileDrop) Then RaiseEvent DropOver(Me, e) Else e.Effect = DragDropEffects.None
                Return
            End If
            If e.Data.GetDataPresent(DataFormats.FileDrop) Then
                e.Effect = DragDropEffects.Copy
                SetDropHot(True)
            Else
                e.Effect = DragDropEffects.None
            End If
        End Sub

        Private Sub OnCardDragLeave(sender As Object, e As EventArgs)
            If _managedDrop Then
                RaiseEvent DropLeft(Me, e)
                Return
            End If
            SetDropHot(False)
        End Sub

        Private Sub OnCardDragDrop(sender As Object, e As DragEventArgs)
            SetDropHot(False)
            Dim paths As String() = TryCast(e.Data.GetData(DataFormats.FileDrop), String())
            If paths IsNot Nothing AndAlso paths.Length > 0 Then RaiseEvent FilesDropped(Me, paths)
        End Sub

        Private Sub SetDropHot(hot As Boolean)
            If _dropHot = hot Then Return
            _dropHot = hot
            Invalidate()
        End Sub

        ''' <summary>Hiện thẻ dưới dạng vùng thả (sáng, mờ hoặc đỏ); Nothing để trở lại thẻ bình thường. Các nút trên thẻ ẩn trong lúc hiện vùng thả.</summary>
        Public Sub SetDropZone(zone As DropZoneInfo)
            _zone = zone
            _host.Visible = (zone Is Nothing)
            Invalidate()
        End Sub

        Private Shared Function Mix(a As Color, b As Color, t As Double) As Color
            Return Color.FromArgb(CInt(CInt(a.R) + (CInt(b.R) - CInt(a.R)) * t), CInt(CInt(a.G) + (CInt(b.G) - CInt(a.G)) * t), CInt(CInt(a.B) + (CInt(b.B) - CInt(a.B)) * t))
        End Function

        Private Sub PaintZone(g As Graphics)
            g.SmoothingMode = SmoothingMode.AntiAlias
            Dim hot As Boolean = (_zone.State = DropZoneState.Hot)
            Dim bad As Boolean = (_zone.State = DropZoneState.Bad)
            Dim accent As Color = If(bad, Palette.MsgRed, If(_zone.Accent.IsEmpty, Palette.Green, _zone.Accent))
            Dim fill As Color = If(hot OrElse bad, Mix(Palette.Surface, accent, If(Palette.IsDark, 0.3, 0.16)), Palette.Bg)
            Using full As GraphicsPath = Palette.RoundRect(New Rectangle(0, 0, Width - 1, Height - 1), Radius)
                Using b As New SolidBrush(fill)
                    g.FillPath(b, full)
                End Using
            End Using
            Using path As GraphicsPath = Palette.RoundRect(New Rectangle(2, 2, Width - 5, Height - 5), Radius)
                Using pn As New Pen(If(hot OrElse bad, accent, Palette.Muted), If(hot OrElse bad, 3.0F, 2.0F))
                    If Not (hot OrElse bad) Then pn.DashStyle = DashStyle.Dash
                    g.DrawPath(pn, path)
                End Using
            End Using
            Dim iconColor As Color = If(hot OrElse bad, accent, Palette.Muted)
            Dim ix As Integer = 22
            Dim iy As Integer = (Height - 30) \ 2
            Using pn As New Pen(iconColor, 1.8F)
                pn.StartCap = LineCap.Round
                pn.EndCap = LineCap.Round
                pn.LineJoin = LineJoin.Round
                Dim s As Single = 30.0F / 24.0F
                Dim P As Func(Of Single, Single, PointF) = Function(x, y) New PointF(ix + x * s, iy + y * s)
                If bad Then
                    g.DrawEllipse(pn, ix + 3 * s, iy + 3 * s, 18 * s, 18 * s)
                    g.DrawLine(pn, P(6, 6), P(18, 18))
                ElseIf _zone.Icon = DropZoneIcon.Folder Then
                    g.DrawPolygon(pn, {P(3, 19), P(3, 6), P(10, 6), P(12, 8), P(21, 8), P(21, 19)})
                Else
                    g.DrawLine(pn, P(12, 16), P(12, 4))
                    g.DrawLines(pn, {P(7, 9), P(12, 4), P(17, 9)})
                    g.DrawLines(pn, {P(4, 16), P(4, 19), P(5, 20), P(19, 20), P(20, 19), P(20, 16)})
                End If
            End Using
            Dim tx As Integer = ix + 30 + 14
            Dim tw As Integer = Width - tx - 16
            Dim fl As TextFormatFlags = TextFormatFlags.Left Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis
            Using big As New Font(Core.Loc.FontName, 11.5F, FontStyle.Bold)
                Using small As New Font(Core.Loc.FontName, 9.0F)
                    Dim hasSub As Boolean = _zone.Subtitle.Length > 0
                    Dim ty As Integer = If(hasSub, Height \ 2 - 24, Height \ 2 - 11)
                    TextRenderer.DrawText(g, _zone.Title, big, New Rectangle(tx, ty, tw, 24), If(bad, Palette.MsgRed, Palette.Ink), fl)
                    If hasSub Then TextRenderer.DrawText(g, _zone.Subtitle, small, New Rectangle(tx, Height \ 2 + 2, tw, 20), Palette.Muted, fl Or TextFormatFlags.PathEllipsis)
                End Using
            End Using
        End Sub

        Public Sub AddButton(btn As RoundButton)
            btn.Margin = New Padding(12, 0, 0, 0)
            HookDrop(btn)
            _host.Controls.Add(btn)
        End Sub

        Private _buttonsTopRight As Boolean

        ''' <summary>True: các nút nằm ở góc trên bên phải thẻ (không chiếm cả cột bên phải), dòng đường dẫn và LastWriteTime dùng hết chiều rộng.</summary>
        Public Property ButtonsTopRight As Boolean
            Get
                Return _buttonsTopRight
            End Get
            Set(value As Boolean)
                If _buttonsTopRight = value Then Return
                _buttonsTopRight = value
                If value Then
                    _host.Dock = DockStyle.None
                    _host.Padding = New Padding(0)
                    AddHandler _host.SizeChanged, AddressOf PlaceHost
                Else
                    RemoveHandler _host.SizeChanged, AddressOf PlaceHost
                    _host.Dock = DockStyle.Right
                    _host.Padding = New Padding(0, 26, 12, 0)
                End If
                PlaceHost(Nothing, EventArgs.Empty)
                Invalidate()
            End Set
        End Property

        Private Sub PlaceHost(sender As Object, e As EventArgs)
            If Not _buttonsTopRight Then Return
            _host.Location = New Point(Width - _host.Width - 12, 10)
        End Sub

        Protected Overrides Sub OnResize(e As EventArgs)
            MyBase.OnResize(e)
            PlaceHost(Nothing, EventArgs.Empty)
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

        ''' <summary>Dòng LastWriteTime dưới dòng đường dẫn (rỗng thì không vẽ).</summary>
        ''' <summary>Dòng cảnh báo đỏ ở cuối thẻ (rỗng thì không vẽ), ví dụ thư mục có thư mục con chứa file.</summary>
        Public Property Warning As String
            Get
                Return _warning
            End Get
            Set(value As String)
                _warning = If(value, "")
                Invalidate()
            End Set
        End Property

        Public Property Stamp As String
            Get
                Return _stamp
            End Get
            Set(value As String)
                _stamp = If(value, "")
                Invalidate()
            End Set
        End Property

        ''' <summary>"LastWriteTime:  yyyy/MM/dd HH:mm:ss" của file hoặc thư mục, rỗng nếu không tồn tại (giữ tiếng Anh ở cả Việt lẫn Nhật).</summary>
        Public Shared Function StampOf(path As String) As String
            Try
                If String.IsNullOrEmpty(path) Then Return ""
                Dim t As DateTime
                If IO.File.Exists(path) Then
                    t = IO.File.GetLastWriteTime(path)
                ElseIf IO.Directory.Exists(path) Then
                    t = IO.Directory.GetLastWriteTime(path)
                Else
                    Return ""
                End If
                Return "LastWriteTime:  " & t.ToString("yyyy/MM/dd HH:mm:ss", Globalization.CultureInfo.InvariantCulture)
            Catch ex As Exception
                Return ""
            End Try
        End Function

        Protected Overrides Sub OnLayout(levent As LayoutEventArgs)
            MyBase.OnLayout(levent)
            Invalidate()
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            MyBase.OnPaint(e)
            If _zone IsNot Nothing Then
                PaintZone(e.Graphics)
                Return
            End If
            Dim right As Integer = _host.Left - 8
            If right < 40 Then right = Width - 16
            Dim w As Integer = right - 16
            ' Nút ở góc trên phải chỉ che hai dòng đầu; ba dòng dưới dùng hết chiều rộng
            Dim wLow As Integer = If(_buttonsTopRight, Width - 16 - 12, w)
            Dim flags As TextFormatFlags = TextFormatFlags.Left Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine

            Using small As New Font(Font.FontFamily, 9.0F)
                Using big As New Font(Core.Loc.FontName, 12.0F, FontStyle.Bold)
                    TextRenderer.DrawText(e.Graphics, Core.Loc.T(_caption), small, New Rectangle(16, 13, w, 17), Palette.Muted,
                                          flags Or TextFormatFlags.EndEllipsis)
                    TextRenderer.DrawText(e.Graphics, Core.Loc.T(_title), big, New Rectangle(16, 29, w, 22), Palette.Ink,
                                          flags Or TextFormatFlags.EndEllipsis)
                    TextRenderer.DrawText(e.Graphics, _subPath, small, New Rectangle(16, 51, wLow, 17), Palette.Muted,
                                          flags Or TextFormatFlags.PathEllipsis)
                    If _stamp.Length > 0 Then
                        TextRenderer.DrawText(e.Graphics, _stamp, small, New Rectangle(16, 68, wLow, 17), Palette.Muted,
                                              flags Or TextFormatFlags.EndEllipsis)
                    End If
                    If _warning.Length > 0 Then
                        TextRenderer.DrawText(e.Graphics, _warning, small, New Rectangle(16, 86, wLow, 17), Palette.MsgRed,
                                              flags Or TextFormatFlags.EndEllipsis)
                    End If
                End Using
            End Using
            If _dropHot Then
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias
                Using path As GraphicsPath = Palette.RoundRect(New Rectangle(1, 1, Width - 3, Height - 3), Radius)
                    Using p As New Pen(If(AccentColor.IsEmpty, Palette.Blue, AccentColor), 2.0F)
                        e.Graphics.DrawPath(p, path)
                    End Using
                End Using
            End If
        End Sub
    End Class

End Namespace
