Imports System.Globalization
Imports System.Security.Cryptography
Imports System.Text

Namespace Core

    ''' <summary>
    ''' Giải mã dữ liệu lưu của control ActiveX thuộc Common Controls (MSCOMCTL.OCX, MSCOMCT2.OCX) trong .frx.
    ''' Định dạng không có tài liệu: vị trí các trường được xác định bằng cách đổi từng thuộc tính trong Excel rồi so byte.
    ''' Bố cục chung: đầu 16 byte (kích thước), chữ ký control, phiên bản, vùng dữ liệu riêng, khối MouseIcon (01 EF CD AB),
    ''' cờ chung (BorderStyle, Enabled, Appearance, MousePointer...), ForeColor, BackColor, 4 byte rác, bộ sưu tập
    ''' (cột, panel, nút, tab...), chữ ký cuối (1F DE EC BD) và 4 byte rác. Byte rác là địa chỉ bộ nhớ, đổi mỗi lần lưu nên bị bỏ qua.
    ''' Phần chưa giải mã được so bằng mã băm (đã bỏ byte rác và các trường đã đọc).
    ''' </summary>
    Friend NotInheritable Class Comctl
        Private ReadOnly _b As Byte()
        Private ReadOnly _ignore As Byte()
        Private ReadOnly _c As FrxCtl
        Private _limit As Integer

        Private Sub New(b As Byte(), c As FrxCtl)
            _b = b
            _c = c
            _ignore = New Byte(b.Length - 1) {}
            _limit = b.Length
        End Sub

        Private Shared ReadOnly StubSig As Byte() = {&H1, &HEF, &HCD, &HAB, &H0, &H0, &H5, &H0}
        Private Shared ReadOnly TailSig As Byte() = {&H1F, &HDE, &HEC, &HBD, &H1, &H0, &H5, &H0}

        Public Shared Sub Parse(b As Byte(), c As FrxCtl)
            Dim x As New Comctl(b, c)
            x.Run()
        End Sub

        Private Shared Function Find(b As Byte(), sig As Byte(), from As Integer, last As Boolean) As Integer
            Dim found As Integer = -1
            For i As Integer = from To b.Length - sig.Length
                Dim ok As Boolean = True
                For k As Integer = 0 To sig.Length - 1
                    If b(i + k) <> sig(k) Then
                        ok = False
                        Exit For
                    End If
                Next
                If ok Then
                    found = i
                    If Not last Then Return i
                End If
            Next
            Return found
        End Function

        Private Sub Run()
            ' Kích thước (HIMETRIC) ở đầu khối
            _c.SetProp("Width", Pt(BitConverter.ToInt32(_b, 8)))
            _c.SetProp("Height", Pt(BitConverter.ToInt32(_b, 12)))
            Dim stub As Integer = Find(_b, StubSig, &H1C, False)
            Dim tail As Integer = Find(_b, TailSig, &H1C, True)
            If tail >= 0 Then Junk(tail + 8, 4)
            Dim textFrom As Integer = &H1C
            Dim noTextScan As Boolean = False
            If stub >= 0 Then
                Junk(stub + 8, 4)
                ' Control chưa hỗ trợ: không đoán cờ chung (có thể khác bố cục), chỉ bỏ byte rác rồi so bằng mã băm
                If _c.Kind <> "ImageList" AndAlso Not _c.Kind.Contains("chưa hỗ trợ") Then
                    Bits(stub + 12, 0, 1, "BorderStyle")
                    Bits(stub + 12, 1, 1, "Enabled", True)
                    Bits(stub + 12, 2, 1, "Appearance")
                    Bits(stub + 12, 3, 8, "MousePointer")
                    Bits(stub + 12, 11, 2, "OLEDragMode")
                    Bits(stub + 12, 13, 2, "OLEDropMode")
                End If
                OptColor(stub + 16, "ForeColor")
                OptColor(stub + 20, "BackColor")
                Junk(stub + 24, 4)
                textFrom = stub + 28
                ' Các trường riêng của control nằm trước khối MouseIcon
                _limit = stub
            End If

            Select Case _c.Kind
                Case "ProgressBar"
                    F32(&H1C, "Min")
                    F32(&H20, "Max")
                    U8(&H24, "Orientation")
                    U8(&H26, "Scrolling")
                Case "Slider"
                    S32(&H1C, "Orientation")
                    S32(&H20, "LargeChange")
                    S32(&H24, "SmallChange")
                    S32(&H28, "Min")
                    S32(&H2C, "Max")
                    Bool16(&H30, "SelectRange")
                    S32(&H34, "SelStart")
                    S32(&H38, "SelLength")
                    S32(&H3C, "TickStyle")
                    S32(&H40, "TickFrequency")
                    S32(&H44, "Value")
                    S32(&H48, "TextPosition")
                Case "TreeView"
                    Bits(&H1C, 0, 1, "LineStyle")
                    Bits(&H1C, 2, 3, "Style")
                    Bits(&H1C, 5, 1, "LabelEdit")
                    Bits(&H1C, 7, 1, "HideSelection", True)
                    Bits(&H1C, 8, 1, "Sorted", True)
                    HiM32(&H20, "Indentation")
                    Bits(&H24, 0, 1, "Checkboxes", True)
                    Bits(&H24, 1, 1, "FullRowSelect", True)
                    Bits(&H24, 2, 1, "HotTracking", True)
                    Bits(&H24, 3, 1, "Scroll", True)
                    Bits(&H24, 4, 1, "SingleSel", True)
                    If stub >= 4 Then Junk(stub - 4, 4)
                Case "ListView"
                    Bits(&H24, 0, 2, "View")
                    Bits(&H24, 2, 2, "Arrange")
                    Bits(&H24, 5, 1, "LabelEdit")
                    Bits(&H24, 6, 1, "SortOrder")
                    Bits(&H24, 7, 1, "Sorted", True)
                    Bits(&H24, 8, 1, "MultiSelect", True)
                    Bits(&H24, 9, 1, "LabelWrap", True)
                    Bits(&H24, 10, 1, "HideSelection", True)
                    Bits(&H24, 11, 1, "HideColumnHeaders", True)
                    Bits(&H24, 12, 1, "AllowColumnReorder", True)
                    Bits(&H24, 13, 1, "Checkboxes", True)
                    Bits(&H24, 14, 1, "FlatScrollBar", True)
                    Bits(&H24, 15, 1, "FullRowSelect", True)
                    Bits(&H24, 16, 1, "GridLines", True)
                    Bits(&H24, 17, 1, "HotTracking", True)
                    Bits(&H24, 18, 1, "HoverSelection", True)
                    Bits(&H24, 19, 3, "PictureAlignment")
                    Bits(&H24, 23, 1, "TextBackground")
                    If stub >= 4 Then Junk(stub - 4, 4)
                Case "StatusBar"
                    S32At16(&H1C, "Style")
                    Junk(&H22, 2)
                Case "Toolbar"
                    Bits(&H1C, 0, 1, "ShowTips", True)
                    Bits(&H1C, 1, 1, "AllowCustomize", True)
                    Bits(&H1C, 3, 1, "Wrappable", True)
                    Bits(&H1C, 4, 1, "Appearance")
                    Bits(&H2C, 0, 1, "Style")
                    Bits(&H2C, 5, 1, "TextAlignment")
                Case "TabStrip (Common Controls)"
                    Bits(&H1C, 0, 1, "MultiRow", True)
                    Bits(&H1C, 3, 2, "TabWidthStyle")
                    HiM16(&H20, "TabFixedWidth")
                    HiM16(&H22, "TabFixedHeight")
                    Bits(&H24, 0, 2, "Style")
                    Bits(&H24, 2, 1, "HotTracking", True)
                    Bits(&H24, 4, 2, "Placement")
                    Bits(&H24, 6, 1, "Separators", True)
                Case "ImageList"
                    U16(&H1C, "ImageWidth")
                    U16(&H1E, "ImageHeight")
                    Color(&H20, "MaskColor")
                    Bool16(&H24, "UseMaskColor")
                Case "FlatScrollBar"
                    Bits(&H1C, 0, 2, "Appearance")
                    Bits(&H1C, 2, 2, "Arrows")
                    Bits(&H1C, 4, 1, "Orientation")
                    S32(&H20, "LargeChange")
                    S32(&H24, "SmallChange")
                    S32(&H28, "Min")
                    S32(&H2C, "Max")
                    S32(&H30, "Value")
                Case "DTPicker"
                    SysTime(&H1C, "Value")
                    SysTime(&H2C, "MaxDate")
                    SysTime(&H3C, "MinDate")
                    Bits(&H4C, 0, 1, "CheckBox", True)
                    Bits(&H4C, 1, 1, "UpDown", True)
                    Bits(&H4C, 3, 2, "Format")
                Case "MonthView"
                    Bits(&H1C, 0, 1, "MultiSelect", True)
                    Bits(&H1C, 1, 1, "ShowToday", True)
                    Bits(&H1C, 2, 1, "ShowWeekNumbers", True)
                    SysTime(&H20, "Value")
                    SysTime(&H30, "MaxDate")
                    SysTime(&H40, "MinDate")
                    U16(&H70, "ScrollRate")
                    U16(&H72, "MaxSelCount")
                Case "CommonDialog"
                    ' COMDLG32.OCX: không có khối MouseIcon; chuỗi đọc theo tên nên không quét chuỗi chung
                    Bits(&H1C, 0, 1, "FontBold", True)
                    Bits(&H1C, 1, 1, "FontItalic", True)
                    Bits(&H1C, 2, 1, "FontStrikethru", True)
                    Bits(&H1C, 3, 1, "FontUnderline", True)
                    Bits(&H1C, 4, 1, "CancelError", True)
                    Bits(&H1C, 5, 1, "PrinterDefault", True)
                    U16(&H20, "FromPage")
                    U16(&H22, "ToPage")
                    U16(&H24, "Min")
                    U16(&H26, "Max")
                    U16(&H28, "Copies")
                    U16(&H2A, "HelpCommand")
                    U16(&H2C, "MaxFileSize")
                    U16(&H2E, "FilterIndex")
                    S32(&H30, "Orientation")
                    S32(&H38, "HelpContext")
                    S32(&H3C, "Flags")
                    F32(&H40, "FontSize")
                    Color(&H44, "Color")
                    DialogStrings(&H48)
                    noTextScan = True
                Case "UpDown"
                    ' UpDown (MSCOMCT2) không có khối MouseIcon; byte 0x48-0x4F có lẫn địa chỉ bộ nhớ nên bỏ qua
                    S32(&H34, "Value")
                    S32(&H3C, "Increment")
                    S32(&H40, "Max")
                    S32(&H44, "Min")
                    Junk(&H48, 8)
            End Select

            ' Chuỗi trong phần bộ sưu tập (cột, panel, nút, tab, CustomFormat, PathSeparator...)
            Dim texts As List(Of String) = If(noTextScan, New List(Of String)(), ScanTexts(textFrom, If(tail >= 0, tail, _b.Length)))
            For i As Integer = 0 To texts.Count - 1
                _c.SetProp("Text(" & i & ")", """" & texts(i) & """")
            Next

            ' Phần còn lại chưa giải mã: so bằng mã băm (bỏ đầu khối, byte rác và các trường đã đọc)
            Dim rest As New List(Of Byte)()
            For i As Integer = &H1C To _b.Length - 1
                If _ignore(i) = &HFF Then Continue For ' byte đã đọc hết hoặc byte rác: bỏ hẳn
                rest.Add(CByte(_b(i) And Not _ignore(i)))
            Next
            Using sha As SHA256 = SHA256.Create()
                Dim h As Byte() = sha.ComputeHash(rest.ToArray())
                Dim sb As New StringBuilder()
                For i As Integer = 0 To 7
                    sb.Append(h(i).ToString("X2"))
                Next
                _c.SetProp(FrxLayout.OpaqueProp, rest.Count & " byte, mã " & sb.ToString())
            End Using
        End Sub

        ' ---------------- Đọc trường và đánh dấu đã đọc ----------------
        Private Function Fits(off As Integer, n As Integer) As Boolean
            Return off >= 0 AndAlso off + n <= _limit AndAlso off + n <= _b.Length
        End Function

        Private Sub Mark(off As Integer, n As Integer)
            For i As Integer = off To Math.Min(_b.Length, off + n) - 1
                _ignore(i) = &HFF
            Next
        End Sub

        Private Sub Junk(off As Integer, n As Integer)
            If off < 0 OrElse off >= _b.Length Then Return
            Mark(off, n)
        End Sub

        Private Sub S32(off As Integer, name As String)
            If Not Fits(off, 4) Then Return
            _c.SetProp(name, BitConverter.ToInt32(_b, off).ToString(CultureInfo.InvariantCulture))
            Mark(off, 4)
        End Sub

        Private Sub S32At16(off As Integer, name As String)
            If Not Fits(off, 2) Then Return
            _c.SetProp(name, BitConverter.ToInt16(_b, off).ToString(CultureInfo.InvariantCulture))
            Mark(off, 2)
        End Sub

        Private Sub U16(off As Integer, name As String)
            If Not Fits(off, 2) Then Return
            _c.SetProp(name, BitConverter.ToUInt16(_b, off).ToString(CultureInfo.InvariantCulture))
            Mark(off, 2)
        End Sub

        Private Sub U8(off As Integer, name As String)
            If Not Fits(off, 1) Then Return
            _c.SetProp(name, _b(off).ToString(CultureInfo.InvariantCulture))
            Mark(off, 1)
        End Sub

        Private Sub Bool16(off As Integer, name As String)
            If Not Fits(off, 2) Then Return
            _c.SetProp(name, If(BitConverter.ToInt16(_b, off) <> 0, "True", "False"))
            Mark(off, 2)
        End Sub

        Private Sub F32(off As Integer, name As String)
            If Not Fits(off, 4) Then Return
            _c.SetProp(name, BitConverter.ToSingle(_b, off).ToString("0.###", CultureInfo.InvariantCulture))
            Mark(off, 4)
        End Sub

        Private Sub HiM32(off As Integer, name As String)
            If Not Fits(off, 4) Then Return
            _c.SetProp(name, Pt(BitConverter.ToInt32(_b, off)))
            Mark(off, 4)
        End Sub

        Private Sub HiM16(off As Integer, name As String)
            If Not Fits(off, 2) Then Return
            _c.SetProp(name, Pt(BitConverter.ToInt16(_b, off)))
            Mark(off, 2)
        End Sub

        Private Sub Color(off As Integer, name As String)
            If Not Fits(off, 4) Then Return
            _c.SetProp(name, "&H" & BitConverter.ToUInt32(_b, off).ToString("X8") & "&")
            Mark(off, 4)
        End Sub

        ''' <summary>Màu tùy chọn sau khối cờ chung: FFFFFFFF là không đặt (control không có thuộc tính này).</summary>
        Private Sub OptColor(off As Integer, name As String)
            If off < 0 OrElse off + 4 > _b.Length Then Return
            Dim v As UInteger = BitConverter.ToUInt32(_b, off)
            If v <> &HFFFFFFFFUI Then _c.SetProp(name, "&H" & v.ToString("X8") & "&")
            Mark(off, 4)
        End Sub

        Private Sub SysTime(off As Integer, name As String)
            If Not Fits(off, 16) Then Return
            Dim y As Integer = BitConverter.ToUInt16(_b, off)
            Dim mo As Integer = BitConverter.ToUInt16(_b, off + 2)
            Dim d As Integer = BitConverter.ToUInt16(_b, off + 6)
            Dim hh As Integer = BitConverter.ToUInt16(_b, off + 8)
            Dim mi As Integer = BitConverter.ToUInt16(_b, off + 10)
            Dim ss As Integer = BitConverter.ToUInt16(_b, off + 12)
            Dim s As String = String.Format(CultureInfo.InvariantCulture, "{0:0000}/{1:00}/{2:00}", y, mo, d)
            If hh <> 0 OrElse mi <> 0 OrElse ss <> 0 Then s &= String.Format(CultureInfo.InvariantCulture, " {0:00}:{1:00}:{2:00}", hh, mi, ss)
            _c.SetProp(name, s)
            Mark(off, 16)
            ' Thứ trong tuần (off + 4) và mili giây (off + 14) suy ra hoặc không dùng: vẫn để trong mã băm
        End Sub

        ''' <summary>Đọc một nhóm bit của số 32 bit (bit thấp trước); chỉ đánh dấu đúng các bit đã đọc.</summary>
        Private Sub Bits(off As Integer, shift As Integer, width As Integer, name As String, Optional asBool As Boolean = False)
            If Not Fits(off, 4) Then Return
            Dim v As UInteger = BitConverter.ToUInt32(_b, off)
            Dim m As UInteger = CUInt((1UL << width) - 1UL)
            Dim val As UInteger = (v >> shift) And m
            _c.SetProp(name, If(asBool, If(val <> 0UI, "True", "False"), val.ToString(CultureInfo.InvariantCulture)))
            Dim full As UInteger = m << shift
            For k As Integer = 0 To 3
                _ignore(off + k) = CByte(_ignore(off + k) Or ((full >> (8 * k)) And &HFFUI))
            Next
        End Sub

        ''' <summary>
        ''' Chuỗi của CommonDialog: số 32 bit đánh dấu chuỗi nào có (bit 0 DefaultExt, 1 DialogTitle, 2 FileName, 3 Filter,
        ''' 4 FontName, 5 HelpFile, 6 InitDir, 7 HelpKey), sau đó các chuỗi có mặt nối nhau theo thứ tự tên ABC.
        ''' </summary>
        Private Sub DialogStrings(off As Integer)
            If off + 4 > _b.Length Then Return
            Dim mask As UInteger = BitConverter.ToUInt32(_b, off)
            Mark(off, 4)
            Dim order As (Name As String, BitNo As Integer)() = {
                ("DefaultExt", 0), ("DialogTitle", 1), ("FileName", 2), ("Filter", 3), ("FontName", 4), ("HelpFile", 5), ("HelpKey", 7), ("InitDir", 6)}
            Dim p As Integer = off + 4
            For Each it In order
                If (mask And (1UI << it.BitNo)) = 0UI Then
                    _c.SetProp(it.Name, """""")
                    Continue For
                End If
                If p + 4 > _b.Length Then Exit For
                Dim n As Integer = BitConverter.ToInt32(_b, p)
                If n < 0 OrElse p + 4 + 2 * n > _b.Length Then Exit For
                _c.SetProp(it.Name, """" & Encoding.Unicode.GetString(_b, p + 4, 2 * n) & """")
                Mark(p, 4 + 2 * n)
                p += 4 + 2 * n
            Next
        End Sub

        ''' <summary>Tìm chuỗi dạng [số ký tự 32 bit][UTF-16] trong vùng [from, until).</summary>
        Private Function ScanTexts(from As Integer, until As Integer) As List(Of String)
            Dim list As New List(Of String)()
            Dim i As Integer = Math.Max(0, from)
            While i + 6 <= until
                If _ignore(i) = 0 Then
                    Dim n As Integer = BitConverter.ToInt32(_b, i)
                    If n >= 1 AndAlso n <= 260 AndAlso i + 4 + 2 * n <= until Then
                        Dim ok As Boolean = True
                        For k As Integer = 0 To n - 1
                            Dim ch As Integer = BitConverter.ToUInt16(_b, i + 4 + 2 * k)
                            ' Chỉ nhận chữ Latin, Việt, Nhật, Trung và ký hiệu thường gặp để tránh đọc nhầm số thành chữ
                            Dim common As Boolean = (ch >= &H20 AndAlso ch <= &H24F) OrElse (ch >= &H1E00 AndAlso ch <= &H1EFF) OrElse
                                (ch >= &H2000 AndAlso ch <= &H206F) OrElse (ch >= &H3000 AndAlso ch <= &H9FFF) OrElse (ch >= &HFF00 AndAlso ch <= &HFFEF)
                            If Not common Then
                                ok = False
                                Exit For
                            End If
                        Next
                        If ok Then
                            list.Add(Encoding.Unicode.GetString(_b, i + 4, 2 * n))
                            i += 4 + 2 * n
                            Continue While
                        End If
                    End If
                End If
                i += 1
            End While
            Return list
        End Function

        Private Shared Function Pt(himetric As Integer) As String
            Dim v As Double = Math.Round(himetric * 72.0 / 2540.0 * 4.0) / 4.0
            Return v.ToString("0.##", CultureInfo.InvariantCulture)
        End Function
    End Class

End Namespace
