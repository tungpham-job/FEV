Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Runtime.InteropServices
Imports System.Windows.Forms
Imports VbaSync.Core

Namespace Controls

    ''' <summary>Bảng màu theo tone (Sáng/Tối). Tone đọc từ cài đặt lúc dùng lần đầu nên đổi tone có hiệu lực khi mở lại ứng dụng.</summary>
    Friend Module Palette
        Public ReadOnly IsDark As Boolean = AppSettings.Current.IsDark

        Private Function Pick(light As String, dark As String) As Color
            Return ColorTranslator.FromHtml(If(IsDark, dark, light))
        End Function

        Public ReadOnly Bg As Color = Pick("#EEF1F0", "#14191A")
        ''' <summary>Nền của thẻ, ô nhập.</summary>
        Public ReadOnly Surface As Color = Pick("#FFFFFF", "#1E2526")
        Public ReadOnly Ink As Color = Pick("#17211F", "#E6EDEB")
        Public ReadOnly Muted As Color = Pick("#4B5563", "#9AA7A4")
        Public ReadOnly Line As Color = Pick("#D9DEE5", "#3E4C4F")
        Public ReadOnly BtnBorder As Color = Pick("#C9D0DA", "#5A6A6D")
        Public ReadOnly BtnText As Color = Pick("#1B2230", "#E6EDEB")
        Public ReadOnly BtnBack As Color = Pick("#FFFFFF", "#252E2F")
        Public ReadOnly BtnHover As Color = Pick("#F5F7FA", "#2F3A3B")
        Public ReadOnly BtnDown As Color = Pick("#E9EDF2", "#1B2223")
        Public ReadOnly DisabledBack As Color = Pick("#E3E6EA", "#1C2324")
        Public ReadOnly DisabledFore As Color = Pick("#6B7280", "#7A878B")
        Public ReadOnly Green As Color = Pick("#1B7A4A", "#2FA36B")
        Public ReadOnly Blue As Color = Pick("#0B5CAD", "#3B86D1")
        Public ReadOnly Orange As Color = Pick("#C4650A", "#E48D2B")
        ''' <summary>Màu thẻ File VBA khi file là Word (.docm, .dotm).</summary>
        Public ReadOnly Word As Color = Pick("#2B579A", "#5B8DD6")
        ''' <summary>Màu thẻ File VBA khi file là VBA của CAD (.dvb): hồng mận.</summary>
        Public ReadOnly Cad As Color = Pick("#A8336B", "#E57BAF")
        ''' <summary>Màu thẻ của bản vẽ CAD (.dwg): xanh ngọc.</summary>
        Public ReadOnly Dwg As Color = Pick("#0E7C86", "#2BB5C2")
        ''' <summary>Nền nút đặc có chữ trắng (Export, Import...): tone Tối dùng màu đậm hơn để chữ trắng đạt tương phản 4.5:1.</summary>
        Public ReadOnly BtnGreen As Color = Pick("#1B7A4A", "#1A7F4F")
        ' Viền và chữ của nút Outline (không tô nền): Sáng #166A3F, Tối #4CC38A
        Public ReadOnly BtnOutline As Color = Pick("#166A3F", "#4CC38A")
        Public ReadOnly BtnBlue As Color = Pick("#0B5CAD", "#2B6CB8")
        ''' <summary>Nút đặc hồng mận của VBA CAD (.dvb); tone Tối dùng màu đậm hơn để chữ trắng đạt tương phản trên 4.5:1.</summary>
        Public ReadOnly BtnPlum As Color = Pick("#A8336B", "#9C2F63")
        Public ReadOnly BtnOrange As Color = Pick("#C4650A", "#B45309")
        ''' <summary>Nút vàng (Export không xóa file thừa): chữ tối #2B2100 trên nền vàng, tương phản trên 9:1 ở cả hai tone.</summary>
        Public ReadOnly BtnAmber As Color = Pick("#F2B705", "#E0A100")
        Public ReadOnly BtnAmberText As Color = ColorTranslator.FromHtml("#2B2100")
        ''' <summary>Viền thẻ file text ở tab Compare.</summary>
        Public ReadOnly Violet As Color = Pick("#9B86D6", "#B7A6EA")
        ''' <summary>Chữ nhãn [Text] trong menu Gần đây (đậm hơn Violet để đọc được trên nền trắng).</summary>
        Public ReadOnly VioletText As Color = Pick("#6A4FB8", "#B7A6EA")
        ''' <summary>Nút đang chọn (Excel, Tất cả, Lưu, tab...).</summary>
        Public ReadOnly Dark As Color = Pick("#143D36", "#2E7D68")
        Public ReadOnly RowLine As Color = Pick("#EDF0F4", "#293234")
        Public ReadOnly RowCurrent As Color = Pick("#F0F6FD", "#2B4A50")
        Public ReadOnly ListSelect As Color = Pick("#E3F0EA", "#2B4A50")
        Public ReadOnly TabHover As Color = Pick("#E3E8E6", "#1E2728")
        Public ReadOnly SelGlow As Color = Pick("#CFE3DA", "#24493F")
        ''' <summary>Nhãn nhỏ (badge) xanh lá / hổ phách, cùng bảng màu với nhãn trạng thái Mới / Đã sửa.</summary>
        Public ReadOnly BadgeGreenBack As Color = Pick("#DDF3E6", "#1F3D30")
        Public ReadOnly BadgeGreenFore As Color = Pick("#14653C", "#5FD0A0")
        Public ReadOnly BadgeAmberBack As Color = Pick("#FFE9B8", "#4F3A0C")
        Public ReadOnly BadgeAmberFore As Color = Pick("#A86200", "#FFB224")
        Public ReadOnly MsgRed As Color = Pick("#C0182B", "#FF7A85")
        Public ReadOnly MsgGreen As Color = Pick("#157A3E", "#5FD0A0")
        Public ReadOnly OnText As Color = Pick("#14653C", "#5FD0A0")
        Public ReadOnly OffText As Color = Pick("#A1131F", "#FF7A85")
        ''' <summary>Dải cảnh báo xung đột.</summary>
        Public ReadOnly WarnFill As Color = Pick("#FDE3E5", "#4A2428")
        Public ReadOnly WarnBorder As Color = Pick("#E5A5AA", "#7A3A40")
        Public ReadOnly WarnText As Color = Pick("#7D0F18", "#FFC9CC")
        ''' <summary>Cột số dòng và dải thông tin của khung code.</summary>
        Public ReadOnly CodeGutter As Color = Pick("#F6F7F9", "#252526")
        Public ReadOnly PaneGutter As Color = Pick("#C9D0DA", "#3B4749")
        Public ReadOnly MapBack As Color = Pick("#EEEEEE", "#2A3234")

        Public Function RoundRect(r As Rectangle, radius As Integer) As GraphicsPath
            Dim d As Integer = radius * 2
            Dim p As New GraphicsPath()
            p.AddArc(r.X, r.Y, d, d, 180, 90)
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90)
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90)
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90)
            p.CloseFigure()
            Return p
        End Function

        ''' <summary>Làm nhạt màu về phía nền (dùng cho trạng thái bị mờ).</summary>
        Public Function Fade(c As Color, Optional a As Double = 0.45) As Color
            Dim b As Color = Surface
            Return Color.FromArgb(CInt(c.R * a + b.R * (1 - a)), CInt(c.G * a + b.G * (1 - a)), CInt(c.B * a + b.B * (1 - a)))
        End Function

        <DllImport("dwmapi.dll")>
        Private Function DwmSetWindowAttribute(hwnd As IntPtr, attr As Integer, ByRef value As Integer, size As Integer) As Integer
        End Function

        <DllImport("uxtheme.dll", CharSet:=CharSet.Unicode)>
        Private Function SetWindowTheme(hwnd As IntPtr, appName As String, idList As String) As Integer
        End Function

        ''' <summary>Áp tone Tối cho phần do Windows vẽ: thanh tiêu đề và thanh cuộn. Không làm gì khi tone Sáng.</summary>
        Public Sub Skin(form As Form)
            If Not IsDark Then Return
            AddHandler form.HandleCreated, Sub() SkinTitle(form)
            If form.IsHandleCreated Then SkinTitle(form)
            SkinControls(form)
            AddHandler form.Shown, Sub() SkinControls(form)
        End Sub

        Private Sub SkinTitle(form As Form)
            Try
                Dim v As Integer = 1
                ' 20: DWMWA_USE_IMMERSIVE_DARK_MODE (Windows 10 20H1 trở lên), 19 cho bản cũ hơn
                If DwmSetWindowAttribute(form.Handle, 20, v, 4) <> 0 Then DwmSetWindowAttribute(form.Handle, 19, v, 4)
            Catch
            End Try
        End Sub

        Public Sub SkinControls(parent As Control)
            For Each c As Control In parent.Controls
                ' Không áp theme lên chính DataGridView (làm hiện đường kẻ trắng lúc vẽ lần đầu); thanh cuộn của nó là control con nên vẫn được áp
                If TypeOf c Is ScrollBar OrElse TypeOf c Is ListBox OrElse TypeOf c Is ListView Then
                    SkinNative(c)
                End If
                If c.HasChildren Then SkinControls(c)
            Next
        End Sub

        Public Sub SkinNative(c As Control)
            If Not IsDark Then Return
            Dim apply As Action = Sub()
                                      Try
                                          SetWindowTheme(c.Handle, "DarkMode_Explorer", Nothing)
                                      Catch
                                      End Try
                                  End Sub
            If c.IsHandleCreated Then apply() Else AddHandler c.HandleCreated, Sub() apply()
        End Sub

        Private NotInheritable Class DarkColors
            Inherits ProfessionalColorTable

            Public Overrides ReadOnly Property ToolStripDropDownBackground As Color
                Get
                    Return Surface
                End Get
            End Property
            Public Overrides ReadOnly Property ImageMarginGradientBegin As Color
                Get
                    Return Surface
                End Get
            End Property
            Public Overrides ReadOnly Property ImageMarginGradientMiddle As Color
                Get
                    Return Surface
                End Get
            End Property
            Public Overrides ReadOnly Property ImageMarginGradientEnd As Color
                Get
                    Return Surface
                End Get
            End Property
            Public Overrides ReadOnly Property MenuItemSelected As Color
                Get
                    Return BtnHover
                End Get
            End Property
            Public Overrides ReadOnly Property MenuItemBorder As Color
                Get
                    Return BtnBorder
                End Get
            End Property
            Public Overrides ReadOnly Property MenuBorder As Color
                Get
                    Return BtnBorder
                End Get
            End Property
            Public Overrides ReadOnly Property SeparatorDark As Color
                Get
                    Return Line
                End Get
            End Property
            Public Overrides ReadOnly Property SeparatorLight As Color
                Get
                    Return Line
                End Get
            End Property
        End Class

        ''' <summary>Menu chuột phải / menu thả xuống theo tone.</summary>
        Public Sub SkinMenu(menu As ContextMenuStrip)
            If Not IsDark Then Return
            menu.RenderMode = ToolStripRenderMode.Professional
            menu.Renderer = New ToolStripProfessionalRenderer(New DarkColors()) With {.RoundedEdges = False}
            menu.BackColor = Surface
            menu.ForeColor = Ink
            AddHandler menu.Opening, Sub()
                                         For Each it As ToolStripItem In menu.Items
                                             it.ForeColor = Ink
                                             it.BackColor = Surface
                                         Next
                                     End Sub
        End Sub
    End Module

End Namespace
