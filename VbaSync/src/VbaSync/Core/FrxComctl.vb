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
                    Bool16(&H20, "ShowTips")
                    Junk(&H22, 2)
                Case "Toolbar"
                    Bits(&H1C, 0, 1, "ShowTips", True)
                    Bits(&H1C, 1, 1, "AllowCustomize", True)
                    Bits(&H1C, 3, 1, "Wrappable", True)
                    Bits(&H1C, 4, 1, "Appearance")
                    Bits(&H2C, 0, 1, "Style")
                    Bits(&H2C, 5, 1, "TextAlignment")
                    HiMF32(&H20, "ButtonWidth")
                    HiMF32(&H24, "ButtonHeight")
                Case "TabStrip (Common Controls)"
                    Bits(&H1C, 0, 1, "MultiRow", True)
                    Bits(&H1C, 1, 1, "ShowTips", True)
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
                    TailColors(&H50, tail, {"CalendarBackColor", "CalendarForeColor", "CalendarTitleForeColor", "CalendarTitleBackColor", "CalendarTrailingForeColor"})
                Case "MonthView"
                    Bits(&H1C, 0, 1, "MultiSelect", True)
                    Bits(&H1C, 1, 1, "ShowToday", True)
                    Bits(&H1C, 2, 1, "ShowWeekNumbers", True)
                    Bits(&H1C, 3, 4, "MonthColumns")
                    Bits(&H1C, 7, 4, "MonthRows")
                    Bits(&H1C, 11, 3, "StartOfWeek")
                    SysTime(&H20, "Value")
                    SysTime(&H30, "MaxDate")
                    SysTime(&H40, "MinDate")
                    SysTime(&H50, "SelStart")
                    SysTime(&H60, "SelEnd")
                    U16(&H70, "ScrollRate")
                    U16(&H72, "MaxSelCount")
                    TailColors(&H74, tail, {"MonthBackColor", "TitleForeColor", "TitleBackColor", "TrailingForeColor"})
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
                    ' Byte 0x48 và 0x4C lẫn địa chỉ rác: chỉ đọc đúng các bit đã xác định, phần còn lại bỏ qua
                    Bits(&H48, 0, 1, "Alignment")
                    Bits(&H48, 2, 1, "Orientation")
                    Bits(&H4C, 2, 1, "Wrap", True)
                    Bits(&H4C, 7, 1, "Enabled", True)
                    For k As Integer = 0 To 7
                        _ignore(&H48 + k) = CByte(_ignore(&H48 + k) Or If(k = 0, &HFA, If(k = 4, &H7B, &HFF)))
                    Next
            End Select

            ' Chuỗi trong phần bộ sưu tập (cột, panel, nút, tab, CustomFormat, PathSeparator...)
            ' Font riêng của control (StdFont) nằm sau chữ ký cuối; không có thì control dùng font chung của form
            Dim afterTail As Integer = If(tail >= 0, tail + 12, -1)
            If afterTail >= 0 AndAlso afterTail + 16 + 11 <= _b.Length AndAlso New Guid(SubBytes(afterTail, 16)) = StdFontGuid Then
                Dim fontEnd As Integer = FrxParser.ReadGuidFont(_b, afterTail, _c)
                If fontEnd > afterTail AndAlso fontEnd <= _b.Length Then
                    Mark(afterTail, fontEnd - afterTail)
                    afterTail = fontEnd
                End If
            End If
            ' Chuỗi đơn ngay sau khối cờ chung: CustomFormat (DTPicker), PathSeparator (TreeView, rỗng = mặc định "\")
            If stub >= 0 AndAlso (_c.Kind = "DTPicker" OrElse _c.Kind = "TreeView") AndAlso textFrom + 4 <= _b.Length Then
                Dim n As Integer = BitConverter.ToInt32(_b, textFrom)
                If n >= 0 AndAlso n <= 4096 AndAlso textFrom + 4 + 2 * n <= If(tail >= 0, tail, _b.Length) Then
                    Dim s As String = Encoding.Unicode.GetString(_b, textFrom + 4, 2 * n)
                    If _c.Kind = "TreeView" Then
                        _c.SetProp("PathSeparator", """" & If(s.Length = 0, "\", s) & """")
                    Else
                        _c.SetProp("CustomFormat", """" & s & """")
                    End If
                    Mark(textFrom, 4 + 2 * n)
                    noTextScan = True
                End If
            End If
            ' Bộ sưu tập: chỉ nhận khi đọc khớp trọn vẹn, nếu không thì giữ nguyên để so bằng mã băm
            If stub >= 0 AndAlso tail >= 0 Then
                Select Case _c.Kind
                    Case "StatusBar" : If TryCollection(AddressOf ParsePanels, stub + 28, tail) Then noTextScan = True
                    Case "TabStrip (Common Controls)" : If TryCollection(AddressOf ParseTabs, stub + 32, tail) Then noTextScan = True
                    Case "Toolbar" : If TryCollection(AddressOf ParseButtons, stub + 40, tail) Then noTextScan = True
                    Case "ListView" : If afterTail >= 0 Then TryCollection(AddressOf ParseColumns, afterTail, _b.Length)
                End Select
            End If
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

        Private Shared ReadOnly StdFontGuid As New Guid("0BE35203-8F91-11CE-9DE3-00AA004BB851")

        Private Function SubBytes(off As Integer, n As Integer) As Byte()
            Dim r(n - 1) As Byte
            Array.Copy(_b, off, r, 0, n)
            Return r
        End Function

        ' ---------------- Bộ sưu tập (Panel, Tab, Button, ColumnHeader) ----------------
        ''' <summary>Kết quả đọc thử một bộ sưu tập: thuộc tính và vùng byte (vùng nào chỉ bỏ một số bit thì kèm mặt nạ).</summary>
        Private NotInheritable Class Pending
            Public ReadOnly Props As New List(Of KeyValuePair(Of String, String))()
            Public ReadOnly Marks As New List(Of Tuple(Of Integer, Integer, Byte))()
            Public Sub Prop(n As String, v As String)
                Props.Add(New KeyValuePair(Of String, String)(n, v))
            End Sub
            Public Sub MarkAll(off As Integer, n As Integer)
                For i As Integer = 0 To n - 1
                    Marks.Add(Tuple.Create(off + i, 1, CByte(&HFF)))
                Next
            End Sub
            Public Sub MarkBits(off As Integer, mask As Byte)
                Marks.Add(Tuple.Create(off, 1, mask))
            End Sub
        End Class

        ''' <summary>Đọc thử bộ sưu tập trong [from, until): hàm đọc phải dừng đúng tại until; khớp thì ghi thuộc tính và đánh dấu byte.</summary>
        Private Function TryCollection(parse As Func(Of Integer, Integer, Pending, Boolean), from As Integer, until As Integer) As Boolean
            Dim pd As New Pending()
            Dim ok As Boolean
            Try
                ok = from >= 0 AndAlso from <= until AndAlso until <= _b.Length AndAlso parse(from, until, pd)
            Catch ex As Exception
                ok = False
            End Try
            If Not ok Then
                FrxLayout.Note("Layout " & _c.Name & ": collection not recognized")
                Return False
            End If
            For Each kv In pd.Props
                _c.SetProp(kv.Key, kv.Value)
            Next
            For Each m In pd.Marks
                _ignore(m.Item1) = CByte(_ignore(m.Item1) Or m.Item3)
            Next
            Return True
        End Function

        Private Function U32At(p As Integer) As UInteger
            Return BitConverter.ToUInt32(_b, p)
        End Function

        ''' <summary>Chuỗi [số ký tự 32 bit][UTF-16]; Nothing nếu vượt giới hạn.</summary>
        Private Function UStr(ByRef p As Integer, until As Integer, pd As Pending) As String
            If p + 4 > until Then Return Nothing
            Dim n As Long = BitConverter.ToInt32(_b, p)
            If n < 0 OrElse n > 4096 OrElse p + 4 + 2 * n > until Then Return Nothing
            Dim s As String = Encoding.Unicode.GetString(_b, p + 4, CInt(2 * n))
            pd.MarkAll(p, CInt(4 + 2 * n))
            p += CInt(4 + 2 * n)
            Return s
        End Function

        ''' <summary>Các chuỗi có mặt theo mặt nạ, đọc lần lượt theo thứ tự cho trước (tên, bit).</summary>
        Private Function MaskedStrings(ByRef p As Integer, until As Integer, pd As Pending, prefix As String,
                                       order As (Name As String, BitNo As Integer)(), skipName As String) As Boolean
            If p + 4 > until Then Return False
            Dim mask As UInteger = U32At(p)
            pd.MarkAll(p, 4)
            p += 4
            For Each it In order
                If (mask And (1UI << it.BitNo)) = 0UI Then
                    If it.Name <> skipName Then pd.Prop(prefix & it.Name, """""")
                    Continue For
                End If
                Dim s As String = UStr(p, until, pd)
                If s Is Nothing Then Return False
                If it.Name <> skipName Then pd.Prop(prefix & it.Name, """" & s & """")
            Next
            Return True
        End Function

        ''' <summary>StatusBar: SimpleText, số panel, mỗi panel: cờ (Style, Alignment, Bevel, Enabled, AutoSize, Visible), Width, MinWidth, chuỗi; cuối cùng 4 byte.</summary>
        Private Function ParsePanels(p As Integer, until As Integer, pd As Pending) As Boolean
            Dim simple As String = UStr(p, until, pd)
            If simple Is Nothing Then Return False
            pd.Prop("SimpleText", """" & simple & """")
            If p + 4 > until Then Return False
            Dim count As Integer = CInt(U32At(p))
            If count < 0 OrElse count > 1000 Then Return False
            pd.MarkAll(p, 4)
            p += 4
            pd.Prop("Panels.Count", count.ToString(CultureInfo.InvariantCulture))
            ' Thứ tự chuỗi: Text, (chữ đang hiển thị, ví dụ ngày giờ: bỏ qua vì đổi theo ngày lưu), Key, Tag, ToolTipText
            Dim order As (Name As String, BitNo As Integer)() = {("Text", 0), ("(hiển thị)", 1), ("Key", 2), ("Tag", 3), ("ToolTipText", 4)}
            For i As Integer = 1 To count
                If p + 16 > until Then Return False
                Dim pre As String = "Panel(" & i & ")."
                Dim fl As UInteger = U32At(p)
                pd.Prop(pre & "Style", (fl And 7UI).ToString())
                pd.Prop(pre & "Alignment", ((fl >> 3) And 3UI).ToString())
                pd.Prop(pre & "Bevel", ((fl >> 5) And 3UI).ToString())
                pd.Prop(pre & "Enabled", If((fl And &H80UI) <> 0UI, "True", "False"))
                pd.Prop(pre & "AutoSize", ((fl >> 8) And 3UI).ToString())
                pd.Prop(pre & "Visible", If((fl And &H400UI) <> 0UI, "True", "False"))
                pd.MarkBits(p, &HFF)
                pd.MarkBits(p + 1, &H7)
                pd.Prop(pre & "Width", Pt(BitConverter.ToInt32(_b, p + 4)))
                pd.Prop(pre & "MinWidth", Pt(BitConverter.ToInt32(_b, p + 8)))
                pd.MarkAll(p + 4, 8)
                p += 12
                If Not MaskedStrings(p, until, pd, pre, order, "(hiển thị)") Then Return False
            Next
            If p + 4 <> until Then Return False
            Return True
        End Function

        ''' <summary>TabStrip (Common Controls): 4 byte, số tab, mỗi tab: 4 byte (ảnh), chuỗi Caption/Key/Tag/ToolTipText, 2 byte.</summary>
        Private Function ParseTabs(p As Integer, until As Integer, pd As Pending) As Boolean
            If p + 4 > until Then Return False
            Dim count As Integer = CInt(U32At(p))
            If count < 0 OrElse count > 1000 Then Return False
            pd.MarkAll(p, 4)
            p += 4
            pd.Prop("Tabs.Count", count.ToString(CultureInfo.InvariantCulture))
            Dim order As (Name As String, BitNo As Integer)() = {("Caption", 0), ("Key", 1), ("Tag", 2), ("ToolTipText", 3)}
            For i As Integer = 1 To count
                If p + 4 > until Then Return False
                p += 4
                If Not MaskedStrings(p, until, pd, "Tab(" & i & ").", order, Nothing) Then Return False
                If p + 2 > until Then Return False
                p += 2
            Next
            Return p = until
        End Function

        ''' <summary>Toolbar: số nút, mỗi nút: cờ (Enabled, Visible), Style, Value, Width, chuỗi Caption/Key/Tag/Description/ToolTipText, 4 byte.</summary>
        Private Function ParseButtons(p As Integer, until As Integer, pd As Pending) As Boolean
            If p + 4 > until Then Return False
            Dim count As Integer = CInt(U32At(p))
            If count < 0 OrElse count > 1000 Then Return False
            pd.MarkAll(p, 4)
            p += 4
            pd.Prop("Buttons.Count", count.ToString(CultureInfo.InvariantCulture))
            Dim order As (Name As String, BitNo As Integer)() = {("Caption", 0), ("Key", 1), ("Tag", 4), ("Description", 2), ("ToolTipText", 3)}
            For i As Integer = 1 To count
                If p + 16 > until Then Return False
                Dim pre As String = "Button(" & i & ")."
                Dim fl As Integer = BitConverter.ToUInt16(_b, p)
                pd.Prop(pre & "Enabled", If((fl And 1) <> 0, "True", "False"))
                pd.Prop(pre & "Visible", If((fl And 2) <> 0, "True", "False"))
                pd.Prop(pre & "Style", BitConverter.ToUInt16(_b, p + 6).ToString())
                pd.Prop(pre & "Value", BitConverter.ToUInt16(_b, p + 8).ToString())
                pd.Prop(pre & "Width", BitConverter.ToSingle(_b, p + 12).ToString("0.##", CultureInfo.InvariantCulture))
                ' Byte 0-3 và 10-11 có lẫn giá trị rác ở nút vừa thêm: chỉ dùng 2 bit cờ, bỏ phần còn lại
                pd.MarkAll(p, 4)
                pd.MarkAll(p + 6, 10)
                p += 16
                If Not MaskedStrings(p, until, pd, pre, order, Nothing) Then Return False
                If p + 4 > until Then Return False
                p += 4
            Next
            Return p = until
        End Function

        ''' <summary>ListView: số cột (16 bit), mỗi cột: chỉ số, Alignment, Width, độ dài Text/Key/Tag, Key (UTF-16), Text (ANSI có ký tự kết thúc), Tag (UTF-16).</summary>
        Private Function ParseColumns(p As Integer, until As Integer, pd As Pending) As Boolean
            If p = until Then Return True
            If p + 2 > until Then Return False
            Dim count As Integer = BitConverter.ToUInt16(_b, p)
            pd.MarkAll(p, 2)
            p += 2
            pd.Prop("ColumnHeaders.Count", count.ToString(CultureInfo.InvariantCulture))
            For i As Integer = 1 To count
                If p + 36 > until Then Return False
                Dim pre As String = "Column(" & i & ")."
                pd.Prop(pre & "Alignment", BitConverter.ToInt32(_b, p + 4).ToString())
                pd.Prop(pre & "Width", Pt(BitConverter.ToInt32(_b, p + 8)))
                Dim textLen As Integer = BitConverter.ToInt32(_b, p + 12)
                Dim keyLen As Integer = BitConverter.ToInt32(_b, p + 16)
                Dim tagLen As Integer = BitConverter.ToInt32(_b, p + 20)
                Dim total As Integer = BitConverter.ToInt32(_b, p + 28)
                If textLen < 0 OrElse keyLen < 0 OrElse tagLen < 0 OrElse total <> textLen + keyLen + tagLen Then Return False
                If p + 32 + total > until Then Return False
                pd.MarkAll(p + 2, 2)
                pd.MarkAll(p + 4, 8)
                pd.MarkAll(p + 12, 12)
                pd.MarkAll(p + 28, 4)
                Dim q As Integer = p + 32
                pd.Prop(pre & "Key", """" & Encoding.Unicode.GetString(_b, q, keyLen) & """")
                q += keyLen
                Dim txt As String = If(textLen > 0, Encoding.Default.GetString(_b, q, textLen).TrimEnd(ChrW(0)), "")
                pd.Prop(pre & "Text", """" & txt & """")
                q += textLen
                pd.Prop(pre & "Tag", """" & Encoding.Unicode.GetString(_b, q, tagLen) & """")
                q += tagLen
                pd.MarkAll(p + 32, total)
                p = q
            Next
            Return p = until
        End Function

        ''' <summary>Số thực HIMETRIC → point.</summary>
        Private Sub HiMF32(off As Integer, name As String)
            If Not Fits(off, 4) Then Return
            Dim v As Double = BitConverter.ToSingle(_b, off) * 72.0 / 2540.0
            _c.SetProp(name, (Math.Round(v * 4.0) / 4.0).ToString("0.##", CultureInfo.InvariantCulture))
            Mark(off, 4)
        End Sub

        ''' <summary>
        ''' Màu tùy chọn của DTPicker/MonthView: số 32 bit tại maskOff đánh dấu màu nào đã đặt (bit thấp trước),
        ''' các màu đã đặt nằm liền nhau ngay trước chữ ký cuối, theo thứ tự bit.
        ''' </summary>
        Private Sub TailColors(maskOff As Integer, tail As Integer, names As String())
            If Not Fits(maskOff, 4) OrElse tail < 0 Then Return
            Dim mask As UInteger = BitConverter.ToUInt32(_b, maskOff)
            Mark(maskOff, 4)
            Dim n As Integer = 0
            For i As Integer = 0 To names.Length - 1
                If (mask And (1UI << i)) <> 0UI Then n += 1
            Next
            Dim p As Integer = tail - 4 * n
            If p < maskOff + 4 Then Return
            For i As Integer = 0 To names.Length - 1
                If (mask And (1UI << i)) = 0UI Then Continue For
                _c.SetProp(names(i), "&H" & BitConverter.ToUInt32(_b, p).ToString("X8") & "&")
                Mark(p, 4)
                p += 4
            Next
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
