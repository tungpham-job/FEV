Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>
    ''' Hộp thoại tiến độ ở giữa cửa sổ chính: phần trăm, thanh tiến độ và danh sách bước (✔ xong, ▶ đang chạy, chờ thì thụt lề không icon).
    ''' Cửa sổ chính được che mờ bằng một lớp trong suốt. Chỉ hiện nếu tác vụ kéo dài hơn <see cref="ShowDelayMs"/> để tác vụ nhanh không bị nháy.
    ''' Tất cả gọi từ luồng giao diện.
    ''' </summary>
    Public NotInheritable Class ProgressDialog
        Inherits Form

        Private Const ShowDelayMs As Integer = 500

        Private ReadOnly _tracker As ProgressTracker
        Private ReadOnly _owner As Form
        Private ReadOnly _view As ProgressView
        Private ReadOnly _delay As Timer
        Private _dim As DimForm
        Private _revealed As Boolean
        Private _suspended As Boolean
        Private _ended As Boolean
        Private ReadOnly _btnCancel As RoundButton

        ''' <summary>Người dùng bấm nút Hủy trên hộp thoại.</summary>
        Public Event CancelClicked As EventHandler

        ''' <summary>Bắt đầu hiện tiến độ cho một tác vụ. tracker = Nothing thì trả về Nothing (không có tiến trình để hiện).</summary>
        ''' <param name="canCancel">False thì không hiện nút Hủy (tác vụ chưa hủy an toàn được).</param>
        Public Shared Function Begin(owner As Form, tracker As ProgressTracker, Optional canCancel As Boolean = False) As ProgressDialog
            If tracker Is Nothing OrElse owner Is Nothing Then Return Nothing
            Return New ProgressDialog(owner, tracker, canCancel)
        End Function

        Private Sub New(owner As Form, tracker As ProgressTracker, canCancel As Boolean)
            _owner = owner
            _tracker = tracker
            AutoScaleMode = AutoScaleMode.None
            FormBorderStyle = FormBorderStyle.None
            ShowInTaskbar = False
            StartPosition = FormStartPosition.Manual
            BackColor = Palette.Surface
            Font = New Font(Loc.FontName, 9.75F)
            _view = New ProgressView(tracker)
            _view.Dock = DockStyle.Top
            _view.Height = _view.PreferredHeight
            Controls.Add(_view)
            Dim h As Integer = _view.PreferredHeight
            If canCancel Then
                _btnCancel = New RoundButton() With {.Text = "Hủy", .Size = New Size(96, 34), .TabStop = False}
                ' Nút nằm hẳn bên dưới khung vẽ (khung được thêm trước nên nằm trên nút trong z-order, đặt chồng lên sẽ bị che phần trên)
                _btnCancel.Location = New Point(ProgressView.DialogWidth - 26 - _btnCancel.Width, h + 2)
                AddHandler _btnCancel.Click, Sub() RaiseEvent CancelClicked(Me, EventArgs.Empty)
                Controls.Add(_btnCancel)
                h += 2 + 34 + 18
            End If
            ClientSize = New Size(ProgressView.DialogWidth, h)
            AddHandler tracker.Changed, Sub() _view.Invalidate()
            _delay = New Timer() With {.Interval = ShowDelayMs}
            AddHandler _delay.Tick, Sub()
                                        _delay.Stop()
                                        Reveal()
                                    End Sub
            _clock = Stopwatch.StartNew()
            _delay.Start()
        End Sub

        Private ReadOnly _clock As Stopwatch

        ''' <summary>Nhận thông báo tiến trình do ExcelHost/CadHost/CompareService gửi.</summary>
        Public Sub Feed(msg As String)
            If _ended Then Return
            _tracker.Feed(msg)
        End Sub

        ' Không nhận focus: tác vụ có lúc điều khiển hộp thoại mật khẩu của Excel bằng bàn phím (VbeUnlocker), hộp thoại này không được giành foreground
        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property

        Protected Overrides ReadOnly Property CreateParams As CreateParams
            Get
                Dim cp As CreateParams = MyBase.CreateParams
                cp.ExStyle = cp.ExStyle Or &H8000000 ' WS_EX_NOACTIVATE
                Return cp
            End Get
        End Property

        Private Sub Reveal()
            If _ended OrElse _revealed OrElse _suspended Then Return
            If _owner.IsDisposed OrElse Not _owner.Visible Then Return
            _revealed = True
            _dim = New DimForm(_owner)
            _dim.Show(_owner)
            Dim ob As Rectangle = _owner.RectangleToScreen(_owner.ClientRectangle)
            Location = New Point(ob.Left + (ob.Width - Width) \ 2, ob.Top + (ob.Height - Height) \ 2)
            Show(_dim)
        End Sub

        ''' <summary>Sau khi bấm Hủy: nút mờ và đổi chữ, chờ tác vụ dừng ở điểm an toàn kế tiếp.</summary>
        Public Sub SetCancelling()
            If _btnCancel Is Nothing Then Return
            _btnCancel.Text = "Đang hủy"
            _btnCancel.Enabled = False
        End Sub

        ''' <summary>Ẩn tạm khi cần hiện hộp thoại khác (mật khẩu, xác nhận) để không chồng lên nhau.</summary>
        Public Sub Suspend()
            _suspended = True
            _delay.Stop()
            If _revealed Then
                Hide()
                _dim?.Hide()
            End If
        End Sub

        Public Sub ResumeShow()
            If _ended Then Return
            _suspended = False
            If _revealed Then
                _dim?.Show()
                Show()
            Else
                ' Chỉ chờ phần thời gian trễ còn lại, không đếm lại từ đầu (hộp tiến độ không bị trễ thêm hoặc không hiện)
                _delay.Interval = Math.Max(1, ShowDelayMs - CInt(_clock.ElapsedMilliseconds))
                _delay.Start()
            End If
        End Sub

        ''' <summary>Kết thúc: đóng hộp thoại và lớp che mờ.</summary>
        Public Sub Finish()
            If _ended Then Return
            _ended = True
            _delay.Stop()
            _delay.Dispose()
            If _dim IsNot Nothing Then
                _dim.Close()
                _dim.Dispose()
                _dim = Nothing
            End If
            Close()
            Dispose()
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            MyBase.OnPaint(e)
            Using p As New Pen(Palette.BtnBorder)
                e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1)
            End Using
        End Sub

        ' Lớp che mờ cửa sổ chính: không nhận focus, đi theo cửa sổ chính khi di chuyển hoặc đổi kích thước
        Private NotInheritable Class DimForm
            Inherits Form

            Private ReadOnly _target As Form
            Private ReadOnly _onChange As EventHandler

            Public Sub New(target As Form)
                _target = target
                _onChange = Sub(s, e) Sync()
                FormBorderStyle = FormBorderStyle.None
                ShowInTaskbar = False
                StartPosition = FormStartPosition.Manual
                BackColor = Color.Black
                Opacity = 0.3
                Sync()
                AddHandler target.Move, _onChange
                AddHandler target.Resize, _onChange
            End Sub

            ' Gỡ handler khỏi cửa sổ chính, nếu không mỗi lần hiện hộp tiến độ để lại một handler và form đã Dispose vẫn được gọi
            Protected Overrides Sub Dispose(disposing As Boolean)
                If disposing Then
                    RemoveHandler _target.Move, _onChange
                    RemoveHandler _target.Resize, _onChange
                End If
                MyBase.Dispose(disposing)
            End Sub

            Private Sub Sync()
                If IsDisposed OrElse _target.IsDisposed Then Return
                Bounds = _target.RectangleToScreen(_target.ClientRectangle)
            End Sub

            Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
                Get
                    Return True
                End Get
            End Property

            Protected Overrides ReadOnly Property CreateParams As CreateParams
                Get
                    Dim cp As CreateParams = MyBase.CreateParams
                    cp.ExStyle = cp.ExStyle Or &H8000000 Or &H80 ' WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW
                    Return cp
                End Get
            End Property
        End Class

        ' Vẽ tiêu đề, phần trăm, thanh tiến độ và danh sách bước
        Private NotInheritable Class ProgressView
            Inherits Control

            Public Const DialogWidth As Integer = 480
            Private Const Pad As Integer = 26
            Private Const RowH As Integer = 26
            Private Const IconW As Integer = 24

            Private ReadOnly _t As ProgressTracker
            Private ReadOnly _titleFont As Font
            Private ReadOnly _boldFont As Font
            Private ReadOnly _iconFont As Font

            Public Sub New(t As ProgressTracker)
                _t = t
                SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                         ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
                Width = DialogWidth
                BackColor = Palette.Surface
                _titleFont = New Font(Loc.FontName, 11.0F, FontStyle.Bold)
                _boldFont = New Font(Loc.FontName, 9.75F, FontStyle.Bold)
                _iconFont = New Font("Segoe UI Symbol", 9.75F, FontStyle.Bold)
                Height = PreferredHeight
            End Sub

            Public ReadOnly Property PreferredHeight As Integer
                Get
                    Return 22 + 26 + 12 + 10 + 16 + _t.Steps.Count * RowH + 22
                End Get
            End Property

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                Dim g As Graphics = e.Graphics
                g.Clear(Palette.Surface)
                g.SmoothingMode = SmoothingMode.AntiAlias
                Dim pct As Integer = _t.Percent()
                Dim flags As TextFormatFlags = TextFormatFlags.NoPrefix Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPadding

                Dim pctText As String = pct & "%"
                Dim pctW As Integer = TextRenderer.MeasureText(pctText, _titleFont).Width
                TextRenderer.DrawText(g, Loc.T(_t.Title), _titleFont, New Rectangle(Pad, 22, Width - Pad * 2 - pctW - 8, 26), Palette.Ink, flags)
                TextRenderer.DrawText(g, pctText, _titleFont, New Rectangle(Width - Pad - pctW, 22, pctW, 26), Palette.Green, flags Or TextFormatFlags.Right)

                ' Thanh tiến độ
                Dim bar As New Rectangle(Pad, 22 + 26 + 12, Width - Pad * 2, 10)
                Using path As GraphicsPath = Palette.RoundRect(bar, 5)
                    Using b As New SolidBrush(Palette.Line)
                        g.FillPath(b, path)
                    End Using
                End Using
                If pct > 0 Then
                    Dim fw As Integer = Math.Max(10, CInt(bar.Width * pct / 100.0))
                    Dim fill As New Rectangle(bar.X, bar.Y, fw, bar.Height)
                    Using path As GraphicsPath = Palette.RoundRect(fill, 5)
                        Using b As New SolidBrush(Palette.Green)
                            g.FillPath(b, path)
                        End Using
                    End Using
                End If

                ' Danh sách bước: bước chờ không có icon nhưng chữ vẫn thẳng cột với các bước khác
                Dim y As Integer = bar.Bottom + 16
                For Each s As ProgressTracker.StepInfo In _t.Steps
                    Dim iconRect As New Rectangle(Pad, y, IconW, RowH)
                    Dim textRect As New Rectangle(Pad + IconW + 4, y, Width - Pad * 2 - IconW - 4, RowH)
                    Select Case s.State
                        Case ProgressTracker.StepState.Done
                            TextRenderer.DrawText(g, ChrW(&H2714), _iconFont, iconRect, Palette.MsgGreen, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                            TextRenderer.DrawText(g, Loc.T(s.Label), Font, textRect, Palette.OnText, flags)
                        Case ProgressTracker.StepState.Running
                            TextRenderer.DrawText(g, ChrW(&H25B6), _iconFont, iconRect, Palette.Green, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding)
                            Dim line As String = Loc.T(s.Label)
                            If s.Detail.Length > 0 Then line &= " · " & Loc.T(s.Detail)
                            TextRenderer.DrawText(g, line, _boldFont, textRect, Palette.Ink, flags)
                        Case Else
                            TextRenderer.DrawText(g, Loc.T(s.Label), Font, textRect, Palette.Muted, flags)
                    End Select
                    y += RowH
                Next
            End Sub
        End Class

    End Class

End Namespace
