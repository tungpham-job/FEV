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

        Protected Sub New()
            Icon = AppIcon.Load()
            AutoScaleMode = AutoScaleMode.None
            Font = New Font(Loc.FontName, 9.75F)
            BackColor = Palette.Bg
            ForeColor = Palette.Ink
            ClientSize = New Size(1040, 700)
            MinimumSize = New Size(760, 520)
            StartPosition = FormStartPosition.CenterParent
            ShowInTaskbar = False
            Padding = New Padding(14, 10, 14, 10)
            CancelButton = Nothing

            TopBar = New Panel() With {.Dock = DockStyle.Top, .Height = 34, .BackColor = Color.Transparent}
            TitleLabel = New Label() With {.Text = "", .ForeColor = Palette.Ink, .AutoSize = True, .BackColor = Color.Transparent,
                                           .Font = New Font(Loc.FontName, 9.75F, FontStyle.Bold), .Location = New Point(0, 6)}
            TopBar.Controls.Add(TitleLabel)

            BtnClose = NewButton("Đóng", ButtonKind.Green, True)
            BtnNext = NewButton("Sau ›")
            BtnPrev = NewButton("‹ Trước")
            AddHandler BtnClose.Click, Sub() Close()
            AddHandler BtnNext.Click, Sub() MoveBlock(1)
            AddHandler BtnPrev.Click, Sub() MoveBlock(-1)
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

        ' Phím Esc đóng cửa sổ Preview
        Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
            If keyData = Keys.Escape Then
                Close()
                Return True
            End If
            Return MyBase.ProcessCmdKey(msg, keyData)
        End Function
    End Class

End Namespace