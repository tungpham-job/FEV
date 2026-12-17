Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Globalization
Imports System.Windows.Forms
Imports VbaSync.Controls
Imports VbaSync.Core

Namespace Forms

    ''' <summary>Vẽ hình Excel (dạng hình, tô, viền, xoay/lật, control biểu mẫu VML) và control UserForm (.frx) theo kiểu gần giống Windows.</summary>
    Friend Module PvDraw

        Private _installed As HashSet(Of String)
        Private ReadOnly _famCache As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

        ''' <summary>
        ''' Đổi tên font trong .frx sang tên font đang cài (v1.57.5). Tên tiếng Nhật như "ＭＳ Ｐゴシック" mà GDI+ không nhận sẽ lặng lẽ rơi về
        ''' Microsoft Sans Serif nên chữ rộng hơn thật, nhãn hẹp bị xuống dòng và chỉ hiện nửa chữ; ở đây đổi sang "MS PGothic" (tên tiếng Anh) nếu máy có.
        ''' Không có font đó thì dùng font mặc định của tool.
        ''' </summary>
        Private Function ResolveFamily(name As String) As String
            If String.IsNullOrEmpty(name) Then Return Loc.FontName
            Dim res As String = Nothing
            If _famCache.TryGetValue(name, res) Then Return res
            If _installed Is Nothing Then
                _installed = New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                Using col As New Drawing.Text.InstalledFontCollection()
                    For Each fam As FontFamily In col.Families
                        _installed.Add(fam.Name)
                    Next
                End Using
            End If
            res = Loc.FontName
            If _installed.Contains(name) Then
                res = name
            Else
                Dim key As String = name.Normalize(System.Text.NormalizationForm.FormKC).Replace(" ", "").Replace(ChrW(&H3000), "")
                Dim alias1 As String = Nothing
                Select Case key
                    Case "MSPゴシック" : alias1 = "MS PGothic"
                    Case "MSゴシック" : alias1 = "MS Gothic"
                    Case "MSP明朝" : alias1 = "MS PMincho"
                    Case "MS明朝" : alias1 = "MS Mincho"
                    Case "MSUIGothic" : alias1 = "MS UI Gothic"
                    Case "メイリオ" : alias1 = "Meiryo"
                    Case "游ゴシック" : alias1 = "Yu Gothic"
                    Case "游明朝" : alias1 = "Yu Mincho"
                    Case "HGPゴシックM" : alias1 = "HGPGothicM"
                    Case "HGゴシックM" : alias1 = "HGGothicM"
                End Select
                If alias1 IsNot Nothing AndAlso _installed.Contains(alias1) Then
                    res = alias1
                ElseIf name.Any(Function(ch) AscW(ch) > &H2E80) AndAlso _installed.Contains("MS PGothic") Then
                    res = "MS PGothic" ' tên tiếng Nhật lạ: dùng font Nhật phổ biến của Windows thay vì font Latin
                End If
            End If
            _famCache(name) = res
            Return res
        End Function

        Private Function MakeFont(name As String, px As Single, style As FontStyle) As Font
            px = Math.Max(5.0F, px)
            Try
                Return New Font(ResolveFamily(name), px, style, GraphicsUnit.Pixel)
            Catch ex As ArgumentException
                Return New Font(Loc.FontName, px, FontStyle.Regular, GraphicsUnit.Pixel)
            End Try
        End Function

        ' ---------- Tên màu dễ đọc (cho bảng và chú thích của Preview UserForm) ----------
        ''' <summary>Tên màu hệ thống theo hai chữ số hex cuối của "&amp;H800000xx&amp;"; không biết thì trả về rỗng.</summary>
        Public Function SystemColorName(hex2 As String) As String
            Dim n As Integer
            If Not Integer.TryParse(hex2, NumberStyles.HexNumber, CultureInfo.InvariantCulture, n) Then Return ""
            Select Case n
                Case 0 : Return "Thanh cuộn"
                Case 1 : Return "Màn hình nền"
                Case 2 : Return "Thanh tiêu đề đang dùng"
                Case 3 : Return "Thanh tiêu đề không dùng"
                Case 4 : Return "Thanh menu"
                Case 5 : Return "Nền cửa sổ"
                Case 6 : Return "Viền cửa sổ"
                Case 7 : Return "Chữ menu"
                Case 8 : Return "Chữ cửa sổ"
                Case 9 : Return "Chữ thanh tiêu đề"
                Case 13 : Return "Nền chọn"
                Case 14 : Return "Chữ chọn"
                Case 15 : Return "Màu nút"
                Case 16 : Return "Bóng nút"
                Case 17 : Return "Chữ xám"
                Case 18 : Return "Chữ nút"
                Case 20 : Return "Sáng nút"
                Case 21 : Return "Bóng đậm 3D"
                Case 22 : Return "Sáng 3D"
                Case 23 : Return "Chữ chú giải"
                Case 24 : Return "Nền chú giải"
            End Select
            Return ""
        End Function

        ''' <summary>Tên màu thường (đỏ, xanh dương, xám nhạt...) theo sắc độ, độ bão hòa và độ sáng.</summary>
        Public Function ColorName(c As Color) As String
            Dim l As Single = c.GetBrightness()
            Dim s As Single = c.GetSaturation()
            Dim h As Single = c.GetHue()
            If l < 0.12F Then Return "đen"
            If l > 0.93F Then Return "trắng"
            If s < 0.12F Then Return If(l > 0.7F, "xám nhạt", If(l < 0.3F, "xám đậm", "xám"))
            Dim nm As String
            If h < 15 OrElse h >= 345 Then
                nm = "đỏ"
            ElseIf h < 40 Then
                nm = If(l < 0.4F, "nâu", "cam")
            ElseIf h < 70 Then
                nm = "vàng"
            ElseIf h < 160 Then
                nm = "xanh lá"
            ElseIf h < 200 Then
                nm = "xanh lơ"
            ElseIf h < 260 Then
                nm = "xanh dương"
            ElseIf h < 300 Then
                nm = "tím"
            Else
                nm = "hồng"
            End If
            If nm = "nâu" Then Return nm
            If l > 0.78F Then Return nm & " nhạt"
            If l < 0.3F Then Return nm & " đậm"
            Return nm
        End Function
        ' ---------- Màu VB6/VBA ----------
        ''' <summary>"&amp;H00BBGGRR&amp;" hoặc màu hệ thống "&amp;H80000005&amp;" sang Color; không đọc được thì trả về mặc định.</summary>
        Public Function VbColor(s As String, def As Color) As Color
            If String.IsNullOrEmpty(s) Then Return def
            Dim t As String = s.Trim().TrimEnd("&"c)
            If t.StartsWith("&H", StringComparison.OrdinalIgnoreCase) Then t = t.Substring(2)
            Dim v As Long
            If Not Long.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, v) Then Return def
            v = v And &HFFFFFFFFL
            If (v And &HFF000000L) = &H80000000L Then
                Select Case CInt(v And &HFFL)
                    Case 0 : Return SystemColors.ScrollBar
                    Case 1 : Return SystemColors.Desktop
                    Case 2 : Return SystemColors.ActiveCaption
                    Case 3 : Return SystemColors.InactiveCaption
                    Case 4 : Return SystemColors.Menu
                    Case 5 : Return SystemColors.Window
                    Case 6 : Return SystemColors.WindowFrame
                    Case 7 : Return SystemColors.MenuText
                    Case 8 : Return SystemColors.WindowText
                    Case 9 : Return SystemColors.ActiveCaptionText
                    Case 13 : Return SystemColors.Highlight
                    Case 14 : Return SystemColors.HighlightText
                    Case 15 : Return SystemColors.Control
                    Case 16 : Return SystemColors.ControlDark
                    Case 17 : Return SystemColors.GrayText
                    Case 18 : Return SystemColors.ControlText
                    Case 20 : Return SystemColors.ControlLightLight
                    Case 21 : Return SystemColors.ControlDarkDark
                    Case 22 : Return SystemColors.ControlLight
                    Case 23 : Return SystemColors.InfoText
                    Case 24 : Return SystemColors.Info
                End Select
                Return def
            End If
            Return Color.FromArgb(CInt(v And &HFFL), CInt((v >> 8) And &HFFL), CInt((v >> 16) And &HFFL))
        End Function

        Private Function Prop(p As Dictionary(Of String, String), key As String) As String
            Dim v As String = Nothing
            If p IsNot Nothing AndAlso p.TryGetValue(key, v) Then Return v
            Return ""
        End Function

        Private Function Unq(v As String) As String
            If v.Length >= 2 AndAlso v(0) = """"c AndAlso v(v.Length - 1) = """"c Then Return v.Substring(1, v.Length - 2)
            Return v
        End Function

        Private Function IsTrue(v As String) As Boolean
            Return v = "True" OrElse v = "-1" OrElse v = "1"
        End Function

        ' ---------- Khung 3D kiểu Windows ----------
        Private Sub Edge(g As Graphics, rc As Rectangle, sunken As Boolean)
            Dim tl As Color = If(sunken, SystemColors.ControlDark, SystemColors.ControlLightLight)
            Dim br As Color = If(sunken, SystemColors.ControlLightLight, SystemColors.ControlDarkDark)
            Using p1 As New Pen(tl)
                g.DrawLine(p1, rc.X, rc.Y, rc.Right - 1, rc.Y)
                g.DrawLine(p1, rc.X, rc.Y, rc.X, rc.Bottom - 1)
            End Using
            Using p2 As New Pen(br)
                g.DrawLine(p2, rc.X, rc.Bottom - 1, rc.Right - 1, rc.Bottom - 1)
                g.DrawLine(p2, rc.Right - 1, rc.Y, rc.Right - 1, rc.Bottom - 1)
            End Using
        End Sub

        Private Sub Fill(g As Graphics, rc As Rectangle, c As Color)
            Using b As New SolidBrush(c)
                g.FillRectangle(b, rc)
            End Using
        End Sub

        Private Sub Txt(g As Graphics, s As String, f As Font, rc As Rectangle, c As Color, flags As TextFormatFlags)
            If s.Length = 0 OrElse rc.Width <= 1 OrElse rc.Height <= 1 Then Return
            TextRenderer.DrawText(g, s, f, rc, c, flags Or TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix)
        End Sub

        Private Sub ArrowDown(g As Graphics, rc As Rectangle, c As Color)
            Dim cx As Integer = rc.X + rc.Width \ 2
            Dim cy As Integer = rc.Y + rc.Height \ 2
            Dim a As Integer = Math.Max(2, Math.Min(rc.Width, rc.Height) \ 5)
            Using b As New SolidBrush(c)
                g.FillPolygon(b, New Point() {New Point(cx - a, cy - a \ 2), New Point(cx + a, cy - a \ 2), New Point(cx, cy + a \ 2 + 1)})
            End Using
        End Sub

        Private Function AlignFlag(v As String, def As TextFormatFlags) As TextFormatFlags
            Select Case v
                Case "1" : Return TextFormatFlags.Left
                Case "2" : Return TextFormatFlags.HorizontalCenter
                Case "3" : Return TextFormatFlags.Right
            End Select
            Return def
        End Function

        ''' <summary>True nếu chữ phải xuống dòng trong khung rộng availW px: có xuống dòng thật, hoặc dài hơn khung quá 12% + 2 px (sai số làm tròn pixel của GDI ở cỡ chữ nhỏ không tính).</summary>
        Private Function NeedWrap(g As Graphics, text As String, f As Font, availW As Integer) As Boolean
            If text.Length = 0 Then Return False
            If text.IndexOf(vbLf) >= 0 Then Return True
            Dim w As Integer = TextRenderer.MeasureText(g, text, f, New Size(Integer.MaxValue \ 4, f.Height * 2), TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine).Width
            Return w > availW * 1.12 + 2
        End Function

        ''' <summary>Vẽ một control UserForm theo loại: nút, nhãn, ô chữ, combo, ô tick, nút chọn, khung nhóm, danh sách, ảnh, cuộn; loại khác là khung xám ghi tên loại.</summary>
        Public Sub DrawControl(g As Graphics, kind As String, props As Dictionary(Of String, String), rc As Rectangle, s As Single, formBack As Color)
            Dim face As Color = VbColor(Prop(props, "BackColor"), SystemColors.Control)
            Dim fore As Color = VbColor(Prop(props, "ForeColor"), SystemColors.ControlText)
            Dim enabled As Boolean = Prop(props, "Enabled") <> "False"
            If Not enabled Then fore = SystemColors.GrayText
            Dim fs As FontStyle = FontStyle.Regular
            If Prop(props, "Font.Bold") = "True" Then fs = fs Or FontStyle.Bold
            If Prop(props, "Font.Italic") = "True" Then fs = fs Or FontStyle.Italic
            If Prop(props, "Font.Underline") = "True" Then fs = fs Or FontStyle.Underline
            Dim fsz As Single = 8.0F
            Single.TryParse(Prop(props, "Font.Size"), NumberStyles.Float, CultureInfo.InvariantCulture, fsz)
            ' Caption nhiều dòng được ghi dạng \n trong dòng thuộc tính (FrxLayout.Q): trả lại xuống dòng thật để vẽ
            Dim caption As String = Unq(Prop(props, "Caption")).Replace("\n", vbLf)
            Dim wrap As Boolean = Prop(props, "WordWrap") <> "False"
            Dim tx As String = Unq(Prop(props, "Text"))
            If tx.Length = 0 AndAlso kind <> "CheckBox" AndAlso kind <> "OptionButton" Then tx = Unq(Prop(props, "Value"))
            Dim sunken As Boolean = Prop(props, "SpecialEffect") = "2"
            Dim single_ As Boolean = Prop(props, "BorderStyle") = "1"
            Dim transparent As Boolean = Prop(props, "BackStyle") = "0"
            Using f As Font = MakeFont(Unq(Prop(props, "Font.Name")), fsz * s * 1.0F, fs)
                ' Xuống dòng khi WordWrap bật và chữ thật sự dài hơn khung; chữ chỉ dài hơn chút do làm tròn pixel khi vẽ cỡ nhỏ thì giữ một dòng (v1.57.5)
                Dim wrapFlag As TextFormatFlags = If(wrap AndAlso NeedWrap(g, caption, f, rc.Width), TextFormatFlags.WordBreak, TextFormatFlags.SingleLine Or TextFormatFlags.NoClipping)
                Select Case kind
                    Case "CommandButton", "ToggleButton"
                        Fill(g, rc, face)
                        Edge(g, rc, False)
                        Using p As New Pen(Color.Black)
                            g.DrawLine(p, rc.X, rc.Bottom - 1, rc.Right - 1, rc.Bottom - 1)
                            g.DrawLine(p, rc.Right - 1, rc.Y, rc.Right - 1, rc.Bottom - 1)
                        End Using
                        Txt(g, caption, f, Rectangle.Inflate(rc, -3, -2), fore, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or wrapFlag Or TextFormatFlags.EndEllipsis)
                    Case "Label"
                        If Not transparent Then Fill(g, rc, face)
                        If single_ Then
                            Using p As New Pen(SystemColors.WindowFrame)
                                g.DrawRectangle(p, rc.X, rc.Y, rc.Width - 1, rc.Height - 1)
                            End Using
                        ElseIf sunken Then
                            Edge(g, rc, True)
                        End If
                        Txt(g, caption, f, Rectangle.Inflate(rc, -1, 0), fore, AlignFlag(Prop(props, "TextAlign"), TextFormatFlags.Left) Or TextFormatFlags.Top Or wrapFlag)
                    Case "TextBox", "ComboBox", "ListBox"
                        Dim bk As Color = VbColor(Prop(props, "BackColor"), SystemColors.Window)
                        Fill(g, rc, bk)
                        If single_ Then
                            Using p As New Pen(SystemColors.WindowFrame)
                                g.DrawRectangle(p, rc.X, rc.Y, rc.Width - 1, rc.Height - 1)
                            End Using
                        Else
                            Edge(g, rc, True)
                        End If
                        Dim tr As Rectangle = Rectangle.Inflate(rc, -3, -1)
                        If kind = "ComboBox" Then
                            Dim ar As New Rectangle(rc.Right - Math.Max(10, CInt(14 * Math.Min(1.0F, s * 1.2F))) - 2, rc.Y + 2, Math.Max(10, CInt(14 * Math.Min(1.0F, s * 1.2F))), rc.Height - 4)
                            Fill(g, ar, SystemColors.Control)
                            Edge(g, ar, False)
                            ArrowDown(g, ar, SystemColors.ControlText)
                            tr.Width = Math.Max(1, ar.X - tr.X - 1)
                        End If
                        If kind = "ListBox" Then
                            Txt(g, "", f, tr, fore, TextFormatFlags.Left)
                        Else
                            Txt(g, tx, f, tr, fore, AlignFlag(Prop(props, "TextAlign"), TextFormatFlags.Left) Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or TextFormatFlags.SingleLine)
                        End If
                    Case "CheckBox", "OptionButton"
                        If Not transparent Then Fill(g, rc, face)
                        Dim bs As Integer = Math.Max(8, Math.Min(rc.Height - 2, CInt(13 * Math.Min(1.0F, s * 1.2F))))
                        Dim bx As New Rectangle(rc.X + 1, rc.Y + (rc.Height - bs) \ 2, bs, bs)
                        Dim chk As Boolean = IsTrue(Prop(props, "Value"))
                        If kind = "CheckBox" Then
                            Fill(g, bx, SystemColors.Window)
                            Edge(g, bx, True)
                            If chk Then
                                Using p As New Pen(Color.Black, Math.Max(1.0F, bs / 6.0F))
                                    g.DrawLines(p, New Point() {New Point(bx.X + bs \ 5 + 1, bx.Y + bs \ 2), New Point(bx.X + bs \ 2 - 1, bx.Bottom - bs \ 4 - 1), New Point(bx.Right - bs \ 5 - 1, bx.Y + bs \ 4)})
                                End Using
                            End If
                        Else
                            Using b As New SolidBrush(SystemColors.Window)
                                g.FillEllipse(b, bx)
                            End Using
                            Using p As New Pen(SystemColors.ControlDark)
                                g.DrawEllipse(p, bx)
                            End Using
                            If chk Then
                                Using b As New SolidBrush(Color.Black)
                                    g.FillEllipse(b, Rectangle.Inflate(bx, -bs \ 3, -bs \ 3))
                                End Using
                            End If
                        End If
                        Txt(g, caption, f, New Rectangle(bx.Right + 3, rc.Y, Math.Max(1, rc.Right - bx.Right - 3), rc.Height), fore, TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.WordBreak Or TextFormatFlags.EndEllipsis)
                    Case "Frame"
                        Dim fh As Integer = f.Height
                        Dim top As Integer = rc.Y + fh \ 2
                        If Not transparent Then Fill(g, New Rectangle(rc.X, top, rc.Width, Math.Max(1, rc.Height - fh \ 2)), face)
                        Using p As New Pen(SystemColors.ControlDark)
                            g.DrawRectangle(p, rc.X, top, rc.Width - 1, rc.Bottom - top - 1)
                        End Using
                        Using p As New Pen(SystemColors.ControlLightLight)
                            g.DrawRectangle(p, rc.X + 1, top + 1, rc.Width - 1, rc.Bottom - top - 1)
                        End Using
                        If caption.Length > 0 Then
                            Dim w As Integer = TextRenderer.MeasureText(g, caption, f, New Size(rc.Width, fh), TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix).Width
                            Dim cr As New Rectangle(rc.X + 6, rc.Y, Math.Min(w + 2, Math.Max(1, rc.Width - 8)), fh)
                            Fill(g, cr, If(transparent, formBack, face))
                            Txt(g, caption, f, cr, fore, TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or TextFormatFlags.SingleLine)
                        End If
                    Case "Image"
                        If Not transparent Then Fill(g, rc, face)
                        If single_ Then
                            Using p As New Pen(SystemColors.WindowFrame)
                                g.DrawRectangle(p, rc.X, rc.Y, rc.Width - 1, rc.Height - 1)
                            End Using
                        End If
                        Using p As New Pen(SystemColors.ControlDark)
                            g.DrawLine(p, rc.X + 2, rc.Y + 2, rc.Right - 3, rc.Bottom - 3)
                            g.DrawLine(p, rc.Right - 3, rc.Y + 2, rc.X + 2, rc.Bottom - 3)
                        End Using
                    Case "ScrollBar", "SpinButton"
                        Fill(g, rc, SystemColors.Control)
                        Edge(g, rc, False)
                        Dim vert As Boolean = rc.Height >= rc.Width
                        Using p As New Pen(SystemColors.ControlDark)
                            If vert Then g.DrawLine(p, rc.X, rc.Y + rc.Height \ 2, rc.Right - 1, rc.Y + rc.Height \ 2) Else g.DrawLine(p, rc.X + rc.Width \ 2, rc.Y, rc.X + rc.Width \ 2, rc.Bottom - 1)
                        End Using
                    Case "MultiPage", "TabStrip"
                        Fill(g, rc, face)
                        Dim th As Integer = Math.Max(10, f.Height + 4)
                        Using p As New Pen(SystemColors.ControlDark)
                            g.DrawRectangle(p, rc.X, rc.Y + th, rc.Width - 1, rc.Height - th - 1)
                            g.DrawRectangle(p, rc.X + 2, rc.Y + 2, Math.Min(rc.Width - 4, 60), th - 2)
                        End Using
                        Txt(g, "Page1", f, New Rectangle(rc.X + 6, rc.Y + 2, 54, th - 2), fore, TextFormatFlags.Left Or TextFormatFlags.VerticalCenter)
                    Case Else
                        Fill(g, rc, SystemColors.Window)
                        Edge(g, rc, True)
                        Txt(g, kind, f, Rectangle.Inflate(rc, -3, -2), SystemColors.GrayText, TextFormatFlags.Left Or TextFormatFlags.Top Or TextFormatFlags.EndEllipsis)
                End Select
            End Using
        End Sub

        ' ---------- Hình Excel ----------
        Private Function RoundRectPath(rc As Rectangle, r As Single) As GraphicsPath
            Dim p As New GraphicsPath()
            Dim d As Single = Math.Max(1.0F, r * 2)
            d = Math.Min(d, Math.Min(rc.Width, rc.Height))
            p.AddArc(rc.X, rc.Y, d, d, 180, 90)
            p.AddArc(rc.Right - d, rc.Y, d, d, 270, 90)
            p.AddArc(rc.Right - d, rc.Bottom - d, d, d, 0, 90)
            p.AddArc(rc.X, rc.Bottom - d, d, d, 90, 90)
            p.CloseFigure()
            Return p
        End Function

        Private Function Poly(ParamArray pts() As Single) As PointF()
            Dim res As New List(Of PointF)
            For i As Integer = 0 To pts.Length - 2 Step 2
                res.Add(New PointF(pts(i), pts(i + 1)))
            Next
            Return res.ToArray()
        End Function

        Private Function ShapePath(prst As String, rc As Rectangle) As GraphicsPath
            Dim p As New GraphicsPath()
            Dim x As Single = rc.X
            Dim y As Single = rc.Y
            Dim w As Single = rc.Width
            Dim h As Single = rc.Height
            Select Case prst
                Case "ellipse", "flowChartConnector" : p.AddEllipse(rc)
                Case "roundRect", "round2SameRect" : Return RoundRectPath(rc, Math.Min(w, h) * 0.1667F)
                Case "flowChartTerminator" : Return RoundRectPath(rc, Math.Min(w, h) / 2)
                Case "triangle" : p.AddPolygon(Poly(x + w / 2, y, x + w, y + h, x, y + h))
                Case "rtTriangle" : p.AddPolygon(Poly(x, y, x + w, y + h, x, y + h))
                Case "diamond", "flowChartDecision" : p.AddPolygon(Poly(x + w / 2, y, x + w, y + h / 2, x + w / 2, y + h, x, y + h / 2))
                Case "parallelogram", "flowChartInputOutput" : p.AddPolygon(Poly(x + w * 0.25F, y, x + w, y, x + w * 0.75F, y + h, x, y + h))
                Case "trapezoid" : p.AddPolygon(Poly(x + w * 0.2F, y, x + w * 0.8F, y, x + w, y + h, x, y + h))
                Case "hexagon" : p.AddPolygon(Poly(x + w * 0.25F, y, x + w * 0.75F, y, x + w, y + h / 2, x + w * 0.75F, y + h, x + w * 0.25F, y + h, x, y + h / 2))
                Case "homePlate", "pentagon" : p.AddPolygon(Poly(x, y, x + w * 0.8F, y, x + w, y + h / 2, x + w * 0.8F, y + h, x, y + h))
                Case "rightArrow" : p.AddPolygon(Poly(x, y + h * 0.25F, x + w * 0.6F, y + h * 0.25F, x + w * 0.6F, y, x + w, y + h / 2, x + w * 0.6F, y + h, x + w * 0.6F, y + h * 0.75F, x, y + h * 0.75F))
                Case "leftArrow" : p.AddPolygon(Poly(x + w, y + h * 0.25F, x + w * 0.4F, y + h * 0.25F, x + w * 0.4F, y, x, y + h / 2, x + w * 0.4F, y + h, x + w * 0.4F, y + h * 0.75F, x + w, y + h * 0.75F))
                Case "upArrow" : p.AddPolygon(Poly(x + w * 0.25F, y + h, x + w * 0.25F, y + h * 0.4F, x, y + h * 0.4F, x + w / 2, y, x + w, y + h * 0.4F, x + w * 0.75F, y + h * 0.4F, x + w * 0.75F, y + h))
                Case "downArrow" : p.AddPolygon(Poly(x + w * 0.25F, y, x + w * 0.25F, y + h * 0.6F, x, y + h * 0.6F, x + w / 2, y + h, x + w, y + h * 0.6F, x + w * 0.75F, y + h * 0.6F, x + w * 0.75F, y))
                Case Else : p.AddRectangle(rc)
            End Select
            Return p
        End Function

        Private Function IsLinePrst(prst As String) As Boolean
            Return prst = "line" OrElse prst.StartsWith("straightConnector", StringComparison.Ordinal) OrElse prst.StartsWith("bentConnector", StringComparison.Ordinal) OrElse prst.StartsWith("curvedConnector", StringComparison.Ordinal)
        End Function

        ''' <summary>Vẽ hình theo dạng thật (có dạng{...} trong dòng Đối tượng), control biểu mẫu VML, hoặc khung giữ chỗ cho ảnh/biểu đồ/nhóm. Trả về False nếu không có gì để vẽ (dùng khung chữ nhật cũ).</summary>
        Public Function DrawShapeLook(g As Graphics, sh As PvShape, rc As Rectangle, s As Single) As Boolean
            If sh.Kind.StartsWith("VML ", StringComparison.Ordinal) Then
                DrawVml(g, sh, rc, s)
                Return True
            End If
            If Not sh.HasLook Then
                Select Case sh.Kind
                    Case "pic", "graphicFrame", "grpSp"
                        Fill(g, rc, Color.FromArgb(238, 240, 246))
                        Using p As New Pen(Color.FromArgb(150, 160, 190)) With {.DashStyle = DashStyle.Dash}
                            g.DrawRectangle(p, rc.X, rc.Y, rc.Width - 1, rc.Height - 1)
                            g.DrawLine(p, rc.X, rc.Y, rc.Right - 1, rc.Bottom - 1)
                            g.DrawLine(p, rc.Right - 1, rc.Y, rc.X, rc.Bottom - 1)
                        End Using
                        Dim lbl As String = If(sh.Kind = "pic", Loc.T("Ảnh"), If(sh.Kind = "grpSp", Loc.T("Nhóm hình"), Loc.T("Biểu đồ")))
                        Using f As Font = MakeFont("", 12 * Math.Min(1.0F, s), FontStyle.Regular)
                            Dim w As Integer = TextRenderer.MeasureText(g, lbl, f).Width
                            Dim lr As New Rectangle(rc.X + (rc.Width - w) \ 2 - 2, rc.Y + (rc.Height - f.Height) \ 2, w + 4, f.Height)
                            Fill(g, lr, Color.FromArgb(238, 240, 246))
                            Txt(g, lbl, f, lr, Color.FromArgb(90, 100, 130), TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
                        End Using
                        Return True
                End Select
                Return False
            End If
            Dim st As GraphicsState = g.Save()
            Try
                g.SmoothingMode = SmoothingMode.AntiAlias
                Dim cx As Single = rc.X + rc.Width / 2.0F
                Dim cy As Single = rc.Y + rc.Height / 2.0F
                If sh.Rot <> 0 OrElse sh.FlipH OrElse sh.FlipV Then
                    g.TranslateTransform(cx, cy)
                    If sh.Rot <> 0 Then g.RotateTransform(sh.Rot)
                    g.ScaleTransform(If(sh.FlipH, -1.0F, 1.0F), If(sh.FlipV, -1.0F, 1.0F))
                    g.TranslateTransform(-cx, -cy)
                End If
                Dim lw As Single = Math.Max(1.0F, sh.LineW * s)
                If IsLinePrst(sh.Prst) Then
                    If sh.HasLine Then
                        Using p As New Pen(sh.LineCol, lw)
                            g.DrawLine(p, rc.X, rc.Y, rc.Right, rc.Bottom)
                        End Using
                    End If
                Else
                    Using path As GraphicsPath = ShapePath(sh.Prst, rc)
                        If sh.HasFill Then
                            Using b As New SolidBrush(sh.FillCol)
                                g.FillPath(b, path)
                            End Using
                        End If
                        If sh.HasLine Then
                            Using p As New Pen(sh.LineCol, lw)
                                g.DrawPath(p, path)
                            End Using
                        End If
                    End Using
                End If
                g.SmoothingMode = SmoothingMode.Default
                If sh.Text.Length > 0 Then
                    Dim tcol As Color = sh.TextCol
                    If tcol.IsEmpty Then tcol = If(sh.HasFill AndAlso (0.299 * sh.FillCol.R + 0.587 * sh.FillCol.G + 0.114 * sh.FillCol.B) < 140, Color.White, Color.Black)
                    Dim fs As FontStyle = If(sh.Bold, FontStyle.Bold, FontStyle.Regular)
                    Using f As Font = MakeFont("", (If(sh.TextSz > 0, sh.TextSz, 11.0F)) * 4.0F / 3.0F * s, fs)
                        Dim tr As Rectangle = Rectangle.Inflate(rc, -3, -2)
                        Dim fl As TextFormatFlags = If(sh.TxBox, TextFormatFlags.Left Or TextFormatFlags.Top, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter) Or TextFormatFlags.WordBreak Or TextFormatFlags.EndEllipsis
                        If sh.Rot <> 0 OrElse sh.FlipH OrElse sh.FlipV Then
                            ' TextRenderer bỏ qua phép xoay: vẽ chữ bằng GDI+ trong cùng phép biến đổi
                            Using sf As New StringFormat() With {.Alignment = If(sh.TxBox, StringAlignment.Near, StringAlignment.Center), .LineAlignment = If(sh.TxBox, StringAlignment.Near, StringAlignment.Center), .Trimming = StringTrimming.EllipsisCharacter}
                                Using b As New SolidBrush(tcol)
                                    g.DrawString(sh.Text, f, b, New RectangleF(tr.X, tr.Y, tr.Width, tr.Height), sf)
                                End Using
                            End Using
                        Else
                            Txt(g, sh.Text, f, tr, tcol, fl)
                        End If
                    End Using
                End If
            Finally
                g.Restore(st)
            End Try
            Return True
        End Function

        ''' <summary>Control biểu mẫu (VML): nút, ô tick, nút chọn, combo, danh sách, nhóm, nhãn, hộp chữ, spin, thanh cuộn, ghi chú.</summary>
        Private Sub DrawVml(g As Graphics, sh As PvShape, rc As Rectangle, s As Single)
            Dim t As String = sh.Kind.Substring(4)
            Dim checkd As Boolean = sh.Line.Contains(" Checked=1")
            Using f As Font = MakeFont("", 11 * s, FontStyle.Regular)
                Select Case t
                    Case "Button"
                        Fill(g, rc, SystemColors.Control)
                        Edge(g, rc, False)
                        Using p As New Pen(Color.Black)
                            g.DrawLine(p, rc.X, rc.Bottom - 1, rc.Right - 1, rc.Bottom - 1)
                            g.DrawLine(p, rc.Right - 1, rc.Y, rc.Right - 1, rc.Bottom - 1)
                        End Using
                        Txt(g, sh.Text, f, Rectangle.Inflate(rc, -3, -2), Color.Black, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.WordBreak Or TextFormatFlags.EndEllipsis)
                    Case "Checkbox", "Radio"
                        Dim bs As Integer = Math.Max(8, Math.Min(rc.Height - 2, CInt(13 * Math.Min(1.0F, s * 1.2F))))
                        Dim bx As New Rectangle(rc.X + 1, rc.Y + (rc.Height - bs) \ 2, bs, bs)
                        If t = "Checkbox" Then
                            Fill(g, bx, Color.White)
                            Edge(g, bx, True)
                            If checkd Then
                                Using p As New Pen(Color.Black, Math.Max(1.0F, bs / 6.0F))
                                    g.DrawLines(p, New Point() {New Point(bx.X + bs \ 5 + 1, bx.Y + bs \ 2), New Point(bx.X + bs \ 2 - 1, bx.Bottom - bs \ 4 - 1), New Point(bx.Right - bs \ 5 - 1, bx.Y + bs \ 4)})
                                End Using
                            End If
                        Else
                            g.FillEllipse(Brushes.White, bx)
                            g.DrawEllipse(Pens.Gray, bx)
                            If checkd Then g.FillEllipse(Brushes.Black, Rectangle.Inflate(bx, -bs \ 3, -bs \ 3))
                        End If
                        Txt(g, sh.Text, f, New Rectangle(bx.Right + 3, rc.Y, Math.Max(1, rc.Right - bx.Right - 3), rc.Height), Color.Black, TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis)
                    Case "Drop"
                        Fill(g, rc, Color.White)
                        Edge(g, rc, True)
                        Dim ar As New Rectangle(rc.Right - 16, rc.Y + 2, 14, Math.Max(4, rc.Height - 4))
                        Fill(g, ar, SystemColors.Control)
                        Edge(g, ar, False)
                        ArrowDown(g, ar, Color.Black)
                    Case "List", "Edit"
                        Fill(g, rc, Color.White)
                        Edge(g, rc, True)
                        If t = "Edit" Then Txt(g, sh.Text, f, Rectangle.Inflate(rc, -3, -1), Color.Black, TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis)
                    Case "GBox"
                        Dim top As Integer = rc.Y + f.Height \ 2
                        Using p As New Pen(SystemColors.ControlDark)
                            g.DrawRectangle(p, rc.X, top, rc.Width - 1, rc.Bottom - top - 1)
                        End Using
                        If sh.Text.Length > 0 Then
                            Dim w As Integer = TextRenderer.MeasureText(g, sh.Text, f, New Size(rc.Width, f.Height), TextFormatFlags.NoPadding).Width
                            Dim cr As New Rectangle(rc.X + 6, rc.Y, Math.Min(w + 2, Math.Max(1, rc.Width - 8)), f.Height)
                            Fill(g, cr, Palette.Surface)
                            Txt(g, sh.Text, f, cr, Color.Black, TextFormatFlags.Left Or TextFormatFlags.VerticalCenter)
                        End If
                    Case "Label"
                        Txt(g, sh.Text, f, rc, Color.Black, TextFormatFlags.Left Or TextFormatFlags.Top Or TextFormatFlags.WordBreak)
                    Case "Spin", "Scroll"
                        Fill(g, rc, SystemColors.Control)
                        Edge(g, rc, False)
                        Using p As New Pen(SystemColors.ControlDark)
                            If rc.Height >= rc.Width Then g.DrawLine(p, rc.X, rc.Y + rc.Height \ 2, rc.Right - 1, rc.Y + rc.Height \ 2) Else g.DrawLine(p, rc.X + rc.Width \ 2, rc.Y, rc.X + rc.Width \ 2, rc.Bottom - 1)
                        End Using
                    Case "Note"
                        Fill(g, rc, Color.FromArgb(255, 255, 225))
                        g.DrawRectangle(Pens.Black, rc.X, rc.Y, rc.Width - 1, rc.Height - 1)
                        Txt(g, sh.Text, f, Rectangle.Inflate(rc, -3, -2), Color.Black, TextFormatFlags.Left Or TextFormatFlags.Top Or TextFormatFlags.WordBreak Or TextFormatFlags.EndEllipsis)
                    Case Else
                        Fill(g, rc, Color.FromArgb(240, 240, 240))
                        g.DrawRectangle(Pens.Gray, rc.X, rc.Y, rc.Width - 1, rc.Height - 1)
                        Txt(g, t, f, Rectangle.Inflate(rc, -3, -2), Color.DimGray, TextFormatFlags.Left Or TextFormatFlags.Top Or TextFormatFlags.EndEllipsis)
                End Select
            End Using
        End Sub

    End Module

End Namespace
