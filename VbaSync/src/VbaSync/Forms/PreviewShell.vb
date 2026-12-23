Imports System.Drawing
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>
    ''' Khung chung của hai cửa sổ Preview (PreviewForm cho Excel, DocPreviewForm cho Word): cùng cỡ và kiểu cửa sổ, hàng đầu có tiêu đề
    ''' "Khối n / m · ...", ba nút Trước / Sau / Đóng cùng cỡ và cùng thứ tự, phím Esc đóng. Phần giữa và hàng ghi chú dưới do từng form tự dựng
    ''' (Excel nở cả cửa sổ cho vừa ghi chú, Word nở hàng cuối), nút do form tự đặt vào hàng cuối.
    ''' </summary>
    Public MustInherit Class PreviewShell
        Inherits Form

        ''' <summary>Hàng đầu (Dock Top, cao 34): đã có sẵn TitleLabel, form thêm hộp tùy chọn vào đây.</summary>
        Protected ReadOnly TopBar As Panel
        Protected ReadOnly TitleLabel As Label
        Protected ReadOnly BtnPrev As RoundButton
        Protected ReadOnly BtnNext As RoundButton
        Protected ReadOnly BtnClose As RoundButton

        ' ---- Zoom khung xem bằng Ctrl + lăn chuột (v1.55.0) ----
        Private Shared ReadOnly ZoomSteps As Single() = {0.5F, 0.67F, 0.8F, 0.9F, 1.0F, 1.1F, 1.25F, 1.5F, 1.75F, 2.0F, 2.5F, 3.0F}
        Protected ReadOnly ZoomLabel As Label
        Private _zoom As Single = 1.0F
        Private _wheel As WheelFilter

        ''' <summary>Kích thước vùng client mặc định (dùng khi Khôi phục mặc định ở Cài đặt).</summary>
        Friend Shared ReadOnly DefaultClientSize As New Size(1040, 700)

        Protected Sub New()
            Icon = AppIcon.Load()
            AutoScaleMode = AutoScaleMode.None
            Font = New Font(Loc.FontName, 9.75F)
            BackColor = Palette.Bg
            ForeColor = Palette.Ink
            ClientSize = DefaultClientSize
            ' Rộng tối thiểu 1040 (v1.57.1) để khung Cũ/Mới đủ rộng, chú thích không che control; màn hình hẹp hơn thì lấy theo màn hình. Cao 550 (thêm 30 px từ v1.55.0 để vừa thanh lọc)
            MinimumSize = New Size(Math.Min(1040, Screen.PrimaryScreen.WorkingArea.Width), 550)
            StartPosition = FormStartPosition.CenterParent
            ShowInTaskbar = False
            Padding = New Padding(14, 10, 14, 10)
            CancelButton = Nothing

            TopBar = New Panel() With {.Dock = DockStyle.Top, .Height = 34, .BackColor = Color.Transparent}
            TitleLabel = New Label() With {.Text = "", .ForeColor = Palette.Ink, .AutoSize = True, .BackColor = Color.Transparent,
                                           .Font = New Font(Loc.FontName, 9.75F, FontStyle.Bold), .Location = New Point(0, 6)}
            TopBar.Controls.Add(TitleLabel)
            ZoomLabel = New Label() With {.AutoSize = True, .ForeColor = Palette.Muted, .BackColor = Color.Transparent,
                                          .Padding = New Padding(0, 6, 10, 0), .Visible = False}
            TopBar.Controls.Add(ZoomLabel)
            ' Thứ tự thanh trên (v1.59.1): tiêu đề | checkbox | zoom % | bộ chọn kiểu xem sát phải; không đủ chỗ thì checkbox xuống dòng thứ hai
            AddHandler TopBar.Resize, Sub() LayoutTopBar()
            AddHandler TitleLabel.SizeChanged, Sub() LayoutTopBar()
            AddHandler ZoomLabel.VisibleChanged, Sub() LayoutTopBar()
            AddHandler ZoomLabel.SizeChanged, Sub() LayoutTopBar()
            Dim tip As New ToolTip()
            TipFont.Apply(tip)
            tip.SetToolTip(ZoomLabel, Loc.T("Ctrl + lăn chuột để phóng to, thu nhỏ; Ctrl + 0 về 100%"))

            BtnClose =NewButton("Đóng", ButtonKind.Green, True)
            BtnNext = NewButton("Sau ›")
            BtnPrev = NewButton("‹ Trước")
            AddHandler BtnClose.Click, Sub() Close()
            AddHandler BtnNext.Click, Sub() MoveBlock(1)
            AddHandler BtnPrev.Click, Sub() MoveBlock(-1)
        End Sub

        ''' <summary>Các checkbox của thanh trên (theo thứ tự trái sang phải) và ô chứa bộ chọn kiểu xem; lớp con thêm vào TopBar rồi gọi LayoutTopBar.</summary>
        Protected ReadOnly TopChecks As New List(Of Control)()
        Protected TopPill As Control
        Private _inTopLayout As Boolean

        Protected Sub LayoutTopBar()
            If _inTopLayout OrElse TopBar Is Nothing Then Return
            _inTopLayout = True
            Try
                Const rowH As Integer = 34
                Const gap As Integer = 16
                Dim w As Integer = TopBar.ClientSize.Width
                If TopPill IsNot Nothing AndAlso TopPill.Dock <> DockStyle.None Then
                    TopPill.Dock = DockStyle.None
                    TopPill.Height = rowH
                End If
                Dim pillW As Integer = If(TopPill Is Nothing, 0, TopPill.Width)
                Dim zoomW As Integer = If(ZoomLabel.Visible, ZoomLabel.PreferredSize.Width, 0)
                Dim checksW As Integer = 0
                For Each c As Control In TopChecks
                    c.Size = c.GetPreferredSize(Size.Empty)
                    checksW += c.Width + gap
                Next
                Dim oneRow As Boolean = TopChecks.Count = 0 OrElse TitleLabel.Width + 20 + checksW + zoomW + pillW <= w
                Dim x As Integer = w
                If TopPill IsNot Nothing Then
                    x -= pillW
                    TopPill.Location = New Point(x, 0)
                End If
                If ZoomLabel.Visible Then
                    x -= zoomW
                    ZoomLabel.Location = New Point(x, 0)
                End If
                Dim cy As Integer = If(oneRow, 6, rowH + 2)
                If Not oneRow Then x = w
                For i As Integer = TopChecks.Count - 1 To 0 Step -1
                    x -= TopChecks(i).Width + If(i = TopChecks.Count - 1 AndAlso oneRow, 12, gap)
                    TopChecks(i).Location = New Point(Math.Max(0, x + If(i = TopChecks.Count - 1 AndAlso oneRow, 0, 0)), cy)
                Next
                Dim wantH As Integer = If(oneRow, rowH, rowH + 28)
                If TopBar.Height <> wantH Then TopBar.Height = wantH
            Finally
                _inTopLayout = False
            End Try
        End Sub

        ''' <summary>Chuyển sang khối trước (delta = -1) hoặc sau (delta = 1); form tự kiểm tra biên.</summary>
        Protected MustOverride Sub MoveBlock(delta As Integer)

        ''' <summary>Nút cùng kiểu cho mọi cửa sổ Preview: rộng tối thiểu 90 px, chữ dịch theo ngôn ngữ.</summary>
        Protected Shared Function NewButton(text As String, Optional kind As ButtonKind = ButtonKind.Normal, Optional bold As Boolean = False) As RoundButton
            Dim b As New RoundButton() With {.Text = Loc.T(text), .Kind = kind, .BoldText = bold}
            b.Size = b.GetPreferredSize(Size.Empty)
            b.Width = Math.Max(b.Width, 90)
            Return b
        End Function

        ''' <summary>Bật/tắt nút Trước và Sau theo vị trí khối (index tính từ 0).</summary>
        Protected Sub SetNav(index As Integer, count As Integer)
            BtnPrev.Enabled = index > 0
            BtnNext.Enabled = index < count - 1
        End Sub

        ''' <summary>Tiêu đề dạng "Khối n / m" cộng phần đuôi (đã có " · " ở đầu nếu muốn tách).</summary>
        Protected Shared Function BlockTitle(index As Integer, count As Integer, tail As String) As String
            Return Loc.T("Khối") & " " & (index + 1) & " / " & count & tail
        End Function

        ' Phím Esc đóng cửa sổ Preview (đang gõ trong ô tìm của thanh lọc thì Esc chỉ xóa chữ tìm); Ctrl + 0, +, - đổi zoom
        Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
            If keyData = Keys.Escape Then
                Dim tb As TextBox = TryCast(ActiveControl, TextBox)
                If tb IsNot Nothing AndAlso tb.Text.Length > 0 AndAlso TypeOf tb.Parent Is PvFilterBar Then
                    tb.Text = ""
                    Return True
                End If
                Close()
                Return True
            End If
            If keyData = (Keys.Control Or Keys.D0) OrElse keyData = (Keys.Control Or Keys.NumPad0) Then
                SetZoom(1.0F)
                Return True
            End If
            If keyData = (Keys.Control Or Keys.Oemplus) OrElse keyData = (Keys.Control Or Keys.Add) Then
                StepZoom(1)
                Return True
            End If
            If keyData = (Keys.Control Or Keys.OemMinus) OrElse keyData = (Keys.Control Or Keys.Subtract) Then
                StepZoom(-1)
                Return True
            End If
            Return MyBase.ProcessCmdKey(msg, keyData)
        End Function

        ''' <summary>Hệ số zoom hiện tại (1 = 100%).</summary>
        Public ReadOnly Property ZoomFactor As Single
            Get
                Return _zoom
            End Get
        End Property

        ''' <summary>Các khung nhận Ctrl + lăn chuột (khung A và B); form con trả về danh sách của mình.</summary>
        Protected Overridable Function ZoomTargets() As IEnumerable(Of Control)
            Return New Control() {}
        End Function

        ''' <summary>Áp hệ số zoom lên các khung; form con làm việc cụ thể (đổi cỡ chữ, bọc cuộn...).</summary>
        Protected Overridable Sub ApplyZoom(z As Single)
        End Sub

        ''' <summary>Lăn chuột (không giữ Ctrl) trên khung đích: form con trả True nếu tự cuộn (ví dụ khung đang phóng to).</summary>
        Protected Overridable Function OnTargetWheel(target As Control, delta As Integer, horizontal As Boolean) As Boolean
            Return False
        End Function

        Friend Sub SetZoom(z As Single)
            Dim best As Single = ZoomSteps(4)
            Dim d As Single = Single.MaxValue
            For Each s As Single In ZoomSteps
                If Math.Abs(s - z) < d Then
                    d = Math.Abs(s - z)
                    best = s
                End If
            Next
            If Math.Abs(best - _zoom) < 0.001F Then Return
            _zoom = best
            ApplyZoom(best)
            ZoomLabel.Text = Loc.T("Zoom") & " " & CInt(Math.Round(best * 100)) & "%"
            ZoomLabel.Visible = Math.Abs(best - 1.0F) > 0.001F
        End Sub

        Friend Sub StepZoom(dir As Integer)
            Dim idx As Integer = 4
            Dim d As Single = Single.MaxValue
            For i As Integer = 0 To ZoomSteps.Length - 1
                If Math.Abs(ZoomSteps(i) - _zoom) < d Then
                    d = Math.Abs(ZoomSteps(i) - _zoom)
                    idx = i
                End If
            Next
            SetZoom(ZoomSteps(Math.Max(0, Math.Min(ZoomSteps.Length - 1, idx + dir))))
        End Sub

        ''' <summary>True khi đã áp kích thước người dùng đã nhớ: form con không tự đổi chiều cao cửa sổ theo ghi chú nữa.</summary>
        Protected Property SizeRemembered As Boolean

        ' Nhớ vị trí và kích thước (v1.55.1): áp ở OnLoad (sau khi form con dựng xong và tự chỉnh cỡ), lưu khi đóng
        Protected Overrides Sub OnLoad(e As EventArgs)
            If Not SizeRemembered AndAlso WindowMemory.Restore(Me, AppSettings.Current.PreviewBounds, AppSettings.Current.PreviewMaximized) Then SizeRemembered = True
            ' Đã có Preview khác đang mở: xếp lệch 32 px mỗi cửa sổ để không chồng khít (U-12); cửa sổ lệch không ghi đè vị trí đã nhớ
            Dim others As Integer = _openShells.Count
            If others > 0 AndAlso WindowState = FormWindowState.Normal Then
                Dim wa As Rectangle = Screen.FromRectangle(Bounds).WorkingArea
                Dim x As Integer = Math.Max(wa.Left, Math.Min(Left + 32 * others, wa.Right - Width))
                Dim y As Integer = Math.Max(wa.Top, Math.Min(Top + 32 * others, wa.Bottom - Height))
                StartPosition = FormStartPosition.Manual
                Location = New Point(x, y)
                _cascaded = True
            End If
            _openShells.Add(Me)
            MyBase.OnLoad(e)
        End Sub

        Private Shared ReadOnly _openShells As New List(Of PreviewShell)()
        Private _cascaded As Boolean

        Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
            _openShells.Remove(Me)
            MyBase.OnFormClosed(e)
        End Sub

        Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
            Try
                If Not _cascaded Then
                    Dim max As Boolean
                    Dim st As AppSettings = AppSettings.Current
                    st.PreviewBounds = WindowMemory.Capture(Me, max)
                    st.PreviewMaximized = max
                    st.Save()
                End If
            Catch
            End Try
            MyBase.OnFormClosing(e)
        End Sub

        Protected Overrides Sub OnHandleCreated(e As EventArgs)
            MyBase.OnHandleCreated(e)
            If _wheel Is Nothing Then
                _wheel = New WheelFilter(Me)
                Application.AddMessageFilter(_wheel)
            End If
        End Sub

        Protected Overrides Sub OnHandleDestroyed(e As EventArgs)
            If _wheel IsNot Nothing Then
                Application.RemoveMessageFilter(_wheel)
                _wheel = Nothing
            End If
            MyBase.OnHandleDestroyed(e)
        End Sub

        ''' <summary>Bắt con lăn chuột ở mức ứng dụng: Ctrl + lăn trên khung A hoặc B đổi zoom (không cần khung đang giữ focus); lăn thường chuyển cho form con.</summary>
        Private NotInheritable Class WheelFilter
            Implements IMessageFilter

            Private Const WmMouseWheel As Integer = &H20A
            Private Const WmMouseHWheel As Integer = &H20E
            Private ReadOnly _owner As PreviewShell

            Public Sub New(owner As PreviewShell)
                _owner = owner
            End Sub

            Private Shared Function Lo16(v As Long) As Integer
                Dim x As Integer = CInt(v And &HFFFFL)
                Return If(x > 32767, x - 65536, x)
            End Function

            Private Shared Function Hi16(v As Long) As Integer
                Dim x As Integer = CInt((v >> 16) And &HFFFFL)
                Return If(x > 32767, x - 65536, x)
            End Function

            Public Function PreFilterMessage(ByRef m As Message) As Boolean Implements IMessageFilter.PreFilterMessage
                If m.Msg <> WmMouseWheel AndAlso m.Msg <> WmMouseHWheel Then Return False
                If Not _owner.Visible OrElse Form.ActiveForm IsNot _owner Then Return False
                Dim pt As New Point(Lo16(m.LParam.ToInt64()), Hi16(m.LParam.ToInt64()))
                Dim delta As Integer = Hi16(m.WParam.ToInt64())
                If delta = 0 Then Return False
                Dim ctrl As Boolean = (Control.ModifierKeys And Keys.Control) = Keys.Control
                For Each t As Control In _owner.ZoomTargets()
                    If t Is Nothing OrElse Not t.Visible OrElse Not t.IsHandleCreated Then Continue For
                    If Not t.RectangleToScreen(t.ClientRectangle).Contains(pt) Then Continue For
                    If ctrl Then
                        If m.Msg = WmMouseHWheel Then Return False
                        _owner.StepZoom(If(delta > 0, 1, -1))
                        Return True
                    End If
                    Dim horizontal As Boolean = m.Msg = WmMouseHWheel OrElse (Control.ModifierKeys And Keys.Shift) = Keys.Shift
                    Return _owner.OnTargetWheel(t, delta, horizontal)
                Next
                Return False
            End Function
        End Class
    End Class

End Namespace