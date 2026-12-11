Imports System.Globalization
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text

Namespace Core

    ''' <summary>Kết quả đọc giao diện UserForm từ file .frx: văn bản dạng danh sách thuộc tính (để so sánh) và số control.</summary>
    Public Class FrxLayoutResult
        Public Property Text As String = ""
        ''' <summary>Số control trên form (không tính chính form).</summary>
        Public Property ControlCount As Integer
    End Class

    ''' <summary>
    ''' Đọc giao diện UserForm trực tiếp từ file .frx theo MS-OFORMS (không cần mở Excel/CAD): vị trí, kích thước, Caption, Font, màu, thứ tự Tab...
    ''' Control ActiveX (ListView...) chỉ đọc được vị trí/kích thước, phần còn lại so bằng mã băm.
    ''' </summary>
    Public NotInheritable Class FrxLayout
        Private Sub New()
        End Sub

        Private Shared ReadOnly Logged As New HashSet(Of String)()

        Private Shared Sub LogOnce(msg As String)
            If Logged.Add(msg) Then AppData.Log(msg)
        End Sub

        ''' <summary>Đọc file .frx. Ném ngoại lệ nếu không phải định dạng đọc được.</summary>
        Public Shared Function Read(frxBytes As Byte(), formName As String) As FrxLayoutResult
            Dim start As Integer = -1
            Dim lim As Integer = Math.Min(64, frxBytes.Length - 4)
            For i As Integer = 0 To lim
                If frxBytes(i) = &HD0 AndAlso frxBytes(i + 1) = &HCF AndAlso frxBytes(i + 2) = &H11 AndAlso frxBytes(i + 3) = &HE0 Then
                    start = i
                    Exit For
                End If
            Next
            If start < 0 Then Throw New InvalidDataException("Không phải file .frx dạng OLE")
            Dim data(frxBytes.Length - start - 1) As Byte
            Array.Copy(frxBytes, start, data, 0, data.Length)
            Dim cfb As New CfbReader(data)
            Dim root As FrxCtl = FrxParser.ParseForm(cfb, "", formName, Nothing)
            root.Kind = "Form"
            Dim sb As New StringBuilder()
            Dim count As Integer = 0
            FrxParser.Emit(root, root.Name, sb, count)
            Return New FrxLayoutResult With {.Text = sb.ToString(), .ControlCount = Math.Max(0, count - 1)}
        End Function

        ''' <summary>Đọc file .frx trên đĩa; trả về Nothing (và ghi log một lần) nếu không đọc được.</summary>
        Public Shared Function TryReadFile(path As String, formName As String) As FrxLayoutResult
            Try
                If Not File.Exists(path) Then Return Nothing
                Return Read(File.ReadAllBytes(path), formName)
            Catch ex As Exception
                LogOnce("Could not read layout of " & path & ": " & ex.Message)
                Return Nothing
            End Try
        End Function

        Public Shared Function TryRead(bytes As Byte(), formName As String) As FrxLayoutResult
            Try
                Return Read(bytes, formName)
            Catch ex As Exception
                LogOnce("Could not read layout of " & formName & ": " & ex.Message)
                Return Nothing
            End Try
        End Function

        Friend Shared Sub Note(msg As String)
            LogOnce(msg)
        End Sub
    End Class

    ' ---------------- Compound File Binary (MS-CFB), chỉ đọc ----------------

    Friend Class CfbEntry
        Public Name As String = ""
        Public Type As Integer
        Public Left As Integer
        Public Right As Integer
        Public Child As Integer
        Public Start As Integer
        Public Size As Long
        Public Children As New List(Of CfbEntry)()
        Public FullPath As String
    End Class

    Friend NotInheritable Class CfbReader
        Private ReadOnly _d As Byte()
        Private ReadOnly _ss As Integer
        Private ReadOnly _mss As Integer
        Private ReadOnly _miniCutoff As UInteger
        Private ReadOnly _fat As New List(Of Integer)()
        Private ReadOnly _minifat As New List(Of Integer)()
        Public ReadOnly Entries As New List(Of CfbEntry)()
        Private ReadOnly _mini As Byte()

        Public Sub New(data As Byte())
            _d = data
            If _d.Length < 512 OrElse BitConverter.ToUInt32(_d, 0) <> &HE011CFD0UI Then Throw New InvalidDataException("Không phải file OLE")
            _ss = 1 << BitConverter.ToUInt16(_d, 30)
            _mss = 1 << BitConverter.ToUInt16(_d, 32)
            Dim nFat As Integer = BitConverter.ToInt32(_d, 44)
            Dim dirStart As Integer = BitConverter.ToInt32(_d, 48)
            _miniCutoff = BitConverter.ToUInt32(_d, 56)
            Dim miniFatStart As Integer = BitConverter.ToInt32(_d, 60)
            Dim difStart As Integer = BitConverter.ToInt32(_d, 68)

            Dim fatSecs As New List(Of Integer)()
            Dim i As Integer = 0
            While i < 109 AndAlso fatSecs.Count < nFat
                fatSecs.Add(BitConverter.ToInt32(_d, 76 + i * 4))
                i += 1
            End While
            Dim dif As Integer = difStart
            Dim guard As Integer = 0
            While fatSecs.Count < nFat AndAlso dif >= 0 AndAlso guard < 10000
                guard += 1
                Dim off As Integer = SecOff(dif)
                Dim k As Integer = 0
                While k < _ss \ 4 - 1 AndAlso fatSecs.Count < nFat
                    fatSecs.Add(BitConverter.ToInt32(_d, off + k * 4))
                    k += 1
                End While
                dif = BitConverter.ToInt32(_d, off + _ss - 4)
            End While
            For Each s As Integer In fatSecs
                Dim off As Integer = SecOff(s)
                For k As Integer = 0 To _ss \ 4 - 1
                    _fat.Add(BitConverter.ToInt32(_d, off + k * 4))
                Next
            Next

            Dim mf As Byte() = ReadChain(miniFatStart, -1)
            Dim p As Integer = 0
            While p + 4 <= mf.Length
                _minifat.Add(BitConverter.ToInt32(mf, p))
                p += 4
            End While

            Dim dir As Byte() = ReadChain(dirStart, -1)
            p = 0
            While p + 128 <= dir.Length
                Dim nl As Integer = BitConverter.ToUInt16(dir, p + 64)
                Dim e As New CfbEntry()
                e.Name = If(nl >= 2, Encoding.Unicode.GetString(dir, p, nl - 2), "")
                e.Type = dir(p + 66)
                e.Left = BitConverter.ToInt32(dir, p + 68)
                e.Right = BitConverter.ToInt32(dir, p + 72)
                e.Child = BitConverter.ToInt32(dir, p + 76)
                e.Start = BitConverter.ToInt32(dir, p + 116)
                e.Size = BitConverter.ToUInt32(dir, p + 120)
                Entries.Add(e)
                p += 128
            End While
            If Entries.Count = 0 Then Throw New InvalidDataException("Thư mục OLE rỗng")
            _mini = ReadChain(Entries(0).Start, Entries(0).Size)
            Entries(0).FullPath = ""
            Collect(Entries(0), New HashSet(Of Integer)())
        End Sub

        Private Function SecOff(s As Integer) As Integer
            Return (s + 1) * _ss
        End Function

        Private Function ReadChain(start As Integer, size As Long) As Byte()
            Dim ms As New MemoryStream()
            Dim s As Integer = start
            Dim guard As Integer = 0
            While s >= 0 AndAlso s < _fat.Count AndAlso guard < 100000
                guard += 1
                Dim off As Integer = SecOff(s)
                Dim n As Integer = Math.Min(_ss, _d.Length - off)
                If n <= 0 Then Exit While
                ms.Write(_d, off, n)
                s = _fat(s)
            End While
            Dim r As Byte() = ms.ToArray()
            If size >= 0 AndAlso r.Length > size Then Array.Resize(r, CInt(size))
            Return r
        End Function

        Private Function ReadMini(start As Integer, size As Long) As Byte()
            Dim ms As New MemoryStream()
            Dim s As Integer = start
            Dim guard As Integer = 0
            While s >= 0 AndAlso s < _minifat.Count AndAlso guard < 100000
                guard += 1
                If (s + 1) * _mss > _mini.Length Then Exit While
                ms.Write(_mini, s * _mss, _mss)
                s = _minifat(s)
            End While
            Dim r As Byte() = ms.ToArray()
            If r.Length > size Then Array.Resize(r, CInt(size))
            Return r
        End Function

        Private Sub Collect(parent As CfbEntry, seen As HashSet(Of Integer))
            Dim stack As New Stack(Of Integer)()
            If parent.Child >= 0 Then stack.Push(parent.Child)
            While stack.Count > 0
                Dim i As Integer = stack.Pop()
                If i < 0 OrElse i >= Entries.Count OrElse Not seen.Add(i) Then Continue While
                Dim e As CfbEntry = Entries(i)
                e.FullPath = If(parent.FullPath.Length > 0, parent.FullPath & "/", "") & e.Name
                parent.Children.Add(e)
                If e.Left >= 0 Then stack.Push(e.Left)
                If e.Right >= 0 Then stack.Push(e.Right)
                If e.Type = 1 Then Collect(e, seen)
            End While
        End Sub

        Public Function Read(e As CfbEntry) As Byte()
            If e.Size < _miniCutoff Then Return ReadMini(e.Start, e.Size)
            Return ReadChain(e.Start, e.Size)
        End Function

        Public Function Find(path As String) As CfbEntry
            For Each e As CfbEntry In Entries
                If String.Equals(e.FullPath, path, StringComparison.Ordinal) Then Return e
            Next
            Return Nothing
        End Function
    End Class

    ' ---------------- Giải mã MS-OFORMS ----------------

    Friend Class FrxProp
        Public Name As String
        Public Value As String
        Public Sub New(n As String, v As String)
            Name = n
            Value = v
        End Sub
    End Class

    Friend Class FrxCtl
        Public Kind As String = ""
        Public Name As String = ""
        Public ID As Integer
        Public ClsidIndex As Integer
        Public Props As New List(Of FrxProp)()
        Public Children As New List(Of FrxCtl)()

        ''' <summary>Đặt giá trị; đã có thì ghi đè tại chỗ (giữ thứ tự), chưa có thì thêm cuối.</summary>
        Public Sub SetProp(n As String, v As String)
            For Each p As FrxProp In Props
                If p.Name = n Then
                    p.Value = v
                    Return
                End If
            Next
            Props.Add(New FrxProp(n, v))
        End Sub

        Public Sub RemoveProp(n As String)
            Props.RemoveAll(Function(p) p.Name = n)
        End Sub
    End Class

    ''' <summary>Đọc tuần tự có canh lề (mỗi trường canh theo kích thước của nó, tính từ đầu khối).</summary>
    Friend NotInheritable Class FrxRd
        Public ReadOnly B As Byte()
        Public P As Integer
        Public ReadOnly Base As Integer

        Public Sub New(b As Byte(), p As Integer)
            Me.B = b
            Me.P = p
            Base = p
        End Sub

        Public Sub Align(n As Integer)
            Dim r As Integer = (P - Base) Mod n
            If r <> 0 Then P += n - r
        End Sub

        Public Function U1() As Byte
            Dim v As Byte = B(P)
            P += 1
            Return v
        End Function

        Public Function U2() As UShort
            Align(2)
            Dim v As UShort = BitConverter.ToUInt16(B, P)
            P += 2
            Return v
        End Function

        Public Function S2() As Short
            Align(2)
            Dim v As Short = BitConverter.ToInt16(B, P)
            P += 2
            Return v
        End Function

        Public Function U4() As UInteger
            Align(4)
            Dim v As UInteger = BitConverter.ToUInt32(B, P)
            P += 4
            Return v
        End Function

        Public Function S4() As Integer
            Align(4)
            Dim v As Integer = BitConverter.ToInt32(B, P)
            P += 4
            Return v
        End Function

        Public Function Str(cnt As UInteger) As String
            Dim n As Integer = CInt(cnt And &H7FFFFFFFUI)
            Dim comp As Boolean = (cnt And &H80000000UI) <> 0UI
            Align(4)
            Dim s As String = If(comp, Encoding.GetEncoding(1252).GetString(B, P, n), Encoding.Unicode.GetString(B, P, n))
            P += n
            Align(4)
            Return s
        End Function
    End Class

    Friend NotInheritable Class FrxParser
        Private Sub New()
        End Sub

        ' HIMETRIC -> point, làm tròn 0.25 như Excel hiển thị
        Private Shared Function Pt(himetric As Integer) As String
            Dim v As Double = Math.Round(himetric * 72.0 / 2540.0 * 4.0) / 4.0
            Return v.ToString("0.##", CultureInfo.InvariantCulture)
        End Function

        Private Shared Function Col(c As UInteger) As String
            Return "&H" & c.ToString("X8") & "&"
        End Function

        Private Shared Function Q(s As String) As String
            Return """" & s & """"
        End Function

        Private Shared Function TF(b As Boolean) As String
            Return If(b, "True", "False")
        End Function

        Private Shared Function Bit(m As ULong, b As Integer) As Boolean
            Return (m And (1UL << b)) <> 0UL
        End Function

        Private Shared Function Sub2(b As Byte(), p As Integer, n As Integer) As Byte()
            Dim r(n - 1) As Byte
            Array.Copy(b, p, r, 0, n)
            Return r
        End Function

        Private Shared Function Hash(b As Byte(), p As Integer, n As Integer) As String
            Using sha As SHA256 = SHA256.Create()
                Dim h As Byte() = sha.ComputeHash(b, p, n)
                Dim sb As New StringBuilder()
                For i As Integer = 0 To 7
                    sb.Append(h(i).ToString("X2"))
                Next
                Return sb.ToString()
            End Using
        End Function

        Private Shared Function KindOf(idx As Integer) As String
            Select Case idx
                Case 7 : Return "Form"
                Case 12 : Return "Image"
                Case 14 : Return "Frame"
                Case 15 : Return "MorphData"
                Case 16 : Return "SpinButton"
                Case 17 : Return "CommandButton"
                Case 18 : Return "TabStrip"
                Case 21 : Return "Label"
                Case 23 : Return "TextBox"
                Case 24 : Return "ListBox"
                Case 25 : Return "ComboBox"
                Case 26 : Return "CheckBox"
                Case 27 : Return "OptionButton"
                Case 28 : Return "ToggleButton"
                Case 47 : Return "ScrollBar"
                Case 57 : Return "MultiPage"
            End Select
            Return "Unknown#" & idx.ToString()
        End Function

        ' ---------------- FormControl (stream f) ----------------
        Public Shared Function ParseForm(cfb As CfbReader, prefix As String, name As String, inherited As List(Of String)) As FrxCtl
            Dim form As New FrxCtl() With {.Kind = "Form", .Name = name}
            Dim fe As CfbEntry = cfb.Find(prefix & "f")
            If fe Is Nothing Then Throw New InvalidDataException("Thiếu stream f")
            Dim f As Byte() = cfb.Read(fe)
            Dim oe As CfbEntry = cfb.Find(prefix & "o")
            Dim o As Byte() = If(oe IsNot Nothing, cfb.Read(oe), New Byte() {})
            Dim cb As Integer = BitConverter.ToUInt16(f, 2)
            Dim m As UInteger = BitConverter.ToUInt32(f, 4)
            Dim r As New FrxRd(f, 8)
            Dim capCnt As UInteger = 0UI
            Dim boolProps As UInteger = 4UI
            form.SetProp("Caption", Q(""))
            form.SetProp("Enabled", "True")
            form.SetProp("BackColor", Col(&H8000000FUI))
            form.SetProp("ForeColor", Col(&H80000012UI))
            form.SetProp("BorderStyle", "0")
            form.SetProp("BorderColor", Col(&H80000012UI))
            form.SetProp("SpecialEffect", "0")
            form.SetProp("ScrollBars", "0")
            form.SetProp("Cycle", "0")
            form.SetProp("Zoom", "100")
            If Bit(m, 1) Then form.SetProp("BackColor", Col(r.U4()))
            If Bit(m, 2) Then form.SetProp("ForeColor", Col(r.U4()))
            If Bit(m, 3) Then r.U4() ' NextAvailableID: đổi khi thêm control nên bỏ để đỡ nhiễu
            If Bit(m, 6) Then boolProps = r.U4()
            form.SetProp("Enabled", TF((boolProps And 4UI) <> 0UI))
            If Bit(m, 7) Then form.SetProp("BorderStyle", r.U1().ToString())
            If Bit(m, 8) Then form.SetProp("MousePointer", r.U1().ToString())
            If Bit(m, 9) Then form.SetProp("ScrollBars", r.U1().ToString())
            If Bit(m, 13) Then r.U4() ' GroupCnt
            If Bit(m, 15) Then r.U2()
            If Bit(m, 16) Then form.SetProp("Cycle", r.U1().ToString())
            If Bit(m, 17) Then form.SetProp("SpecialEffect", r.U1().ToString())
            If Bit(m, 18) Then form.SetProp("BorderColor", Col(r.U4()))
            If Bit(m, 19) Then capCnt = r.U4()
            If Bit(m, 20) Then r.U2()
            If Bit(m, 21) Then r.U2()
            If Bit(m, 22) Then form.SetProp("Zoom", r.U4().ToString())
            If Bit(m, 23) Then form.SetProp("PictureAlignment", r.U1().ToString())
            If Bit(m, 24) Then form.SetProp("PictureTiling", "True")
            If Bit(m, 25) Then form.SetProp("PictureSizeMode", r.U1().ToString())
            If Bit(m, 26) Then r.U4() ' ShapeCookie: nội bộ
            If Bit(m, 27) Then form.SetProp("DrawBuffer", r.U4().ToString())
            r.Align(4)
            If Bit(m, 10) Then
                Dim w As Integer = r.S4()
                Dim h As Integer = r.S4()
                form.SetProp("InsideWidth", Pt(w))
                form.SetProp("InsideHeight", Pt(h))
            End If
            If Bit(m, 11) Then
                Dim w As Integer = r.S4()
                Dim h As Integer = r.S4()
                form.SetProp("ScrollWidth", Pt(w))
                form.SetProp("ScrollHeight", Pt(h))
            End If
            If Bit(m, 12) Then
                Dim x As Integer = r.S4()
                Dim y As Integer = r.S4()
                form.SetProp("ScrollLeft", Pt(x))
                form.SetProp("ScrollTop", Pt(y))
            End If
            If Bit(m, 19) Then form.SetProp("Caption", Q(r.Str(capCnt)))
            Dim p As Integer = 4 + cb
            If p <> r.P Then FrxLayout.Note("Layout " & prefix & "f: cbForm end " & p & " vs parsed " & r.P)
            If Bit(m, 15) Then
                form.SetProp("MouseIcon", "(có)")
                p = SkipPicture(f, p)
            End If
            If Bit(m, 20) Then p = ReadGuidFont(f, p, form)
            If Bit(m, 21) Then
                form.SetProp("Picture", PicSig(f, p))
                p = SkipPicture(f, p)
            End If

            ' FormSiteData
            Dim classes As New List(Of String)()
            If (boolProps And &H8000UI) = 0UI Then
                Dim nClass As Integer = BitConverter.ToUInt16(f, p)
                p += 2
                For i As Integer = 0 To nClass - 1
                    Dim cbc As Integer = BitConverter.ToUInt16(f, p + 2)
                    classes.Add(ClassInfo(f, p + 4, cbc))
                    p += 4 + cbc
                Next
            ElseIf inherited IsNot Nothing Then
                classes = inherited
            End If
            Dim nSites As Integer = BitConverter.ToInt32(f, p)
            p += 8
            Dim depStart As Integer = p
            Dim depthCount As Integer = 0
            While depthCount < nSites
                p += 1 ' độ sâu
                Dim t As Byte = f(p)
                p += 1
                If (t And &H80) <> 0 Then
                    Dim cnt As Integer = t And &H7F
                    p += 1
                    depthCount += cnt
                Else
                    depthCount += 1
                End If
            End While
            If (p - depStart) Mod 4 <> 0 Then p += 4 - (p - depStart) Mod 4

            Dim op As Integer = 0
            For i As Integer = 0 To nSites - 1
                Dim c As New FrxCtl()
                Dim cbSite As Integer = BitConverter.ToUInt16(f, p + 2)
                Dim objSize As Integer = ParseSite(f, p, c)
                p += 4 + cbSite
                If (c.ClsidIndex And &H8000) <> 0 Then
                    Dim ci As Integer = c.ClsidIndex And &H7FFF
                    c.Kind = If(ci < classes.Count, classes(ci), "ActiveX")
                Else
                    c.Kind = KindOf(c.ClsidIndex)
                End If
                If c.Kind = "Frame" Then
                    Dim subForm As FrxCtl = ParseForm(cfb, prefix & "i" & c.ID.ToString("00") & "/", c.Name, classes)
                    For Each sp As FrxProp In subForm.Props
                        Dim n As String = If(sp.Name = "InsideWidth", "Width", If(sp.Name = "InsideHeight", "Height", sp.Name))
                        c.SetProp(n, sp.Value)
                    Next
                    c.Children = subForm.Children
                End If
                If objSize > 0 Then
                    Try
                        ParseObject(o, op, objSize, c)
                    Catch ex As Exception
                        c.SetProp("!error", ex.Message)
                    End Try
                    op += objSize
                End If
                form.Children.Add(c)
            Next
            If op <> o.Length Then FrxLayout.Note("Layout " & prefix & "o: used " & op & " of " & o.Length)
            Return form
        End Function

        Private Shared Function ClassInfo(b As Byte(), p As Integer, cb As Integer) As String
            ' Ba GUID cuối khối (CLSID, sự kiện, giao diện mặc định): nhận diện control ActiveX
            If cb < 52 Then Return "ActiveX"
            Dim clsid As New Guid(Sub2(b, p + cb - 48, 16))
            Dim iface As New Guid(Sub2(b, p + cb - 16, 16))
            Dim i As String = iface.ToString().ToUpperInvariant()
            If i = "BDD1F049-858B-11D1-B16A-00C0F0283628" Then Return "ListView"
            If i = "C74190B4-8589-11D1-B16A-00C0F0283628" Then Return "TreeView"
            Return "ActiveX{" & clsid.ToString().ToUpperInvariant() & "}"
        End Function

        Private Shared Function SkipPicture(b As Byte(), p As Integer) As Integer
            p += 16
            Dim sz As Integer = BitConverter.ToInt32(b, p + 4)
            Return p + 8 + sz
        End Function

        Private Shared Function PicSig(b As Byte(), p As Integer) As String
            Dim sz As Integer = BitConverter.ToInt32(b, p + 20)
            Return "(ảnh " & sz & " byte, " & Hash(b, p + 24, sz) & ")"
        End Function

        Private Shared ReadOnly StdFontGuid As New Guid("0BE35203-8F91-11CE-9DE3-00AA004BB851")
        Private Shared ReadOnly TextPropsGuid As New Guid("AFC20920-DA4E-11CE-B943-00AA006887B4")

        Private Shared Function ReadGuidFont(b As Byte(), p As Integer, c As FrxCtl) As Integer
            Dim g As New Guid(Sub2(b, p, 16))
            p += 16
            If g = StdFontGuid Then
                Dim cs As Integer = BitConverter.ToInt16(b, p + 1)
                Dim flags As Integer = b(p + 3)
                Dim weight As Integer = BitConverter.ToInt16(b, p + 4)
                Dim h As UInteger = BitConverter.ToUInt32(b, p + 6)
                Dim fl As Integer = b(p + 10)
                c.SetProp("Font.Name", Encoding.GetEncoding(932).GetString(b, p + 11, fl))
                c.SetProp("Font.Size", (h / 10000.0).ToString("0.##", CultureInfo.InvariantCulture))
                c.SetProp("Font.Bold", TF(weight >= 700))
                c.SetProp("Font.Italic", TF((flags And 2) <> 0))
                c.SetProp("Font.Underline", TF((flags And 4) <> 0))
                c.SetProp("Font.Strikethrough", TF((flags And 8) <> 0))
                c.SetProp("Font.Charset", cs.ToString())
                Return p + 11 + fl
            End If
            If g = TextPropsGuid Then Return ReadTextProps(b, p, c)
            c.SetProp("!font", "unknown guid " & g.ToString())
            Return p
        End Function

        Private Shared Sub FontDefaults(c As FrxCtl)
            c.SetProp("Font.Name", "")
            c.SetProp("Font.Size", "8")
            c.SetProp("Font.Bold", "False")
            c.SetProp("Font.Italic", "False")
            c.SetProp("Font.Underline", "False")
            c.SetProp("Font.Strikethrough", "False")
            c.SetProp("Font.Charset", "1")
        End Sub

        Private Shared Function ReadTextProps(b As Byte(), p As Integer, c As FrxCtl) As Integer
            Dim cb As Integer = BitConverter.ToUInt16(b, p + 2)
            Dim m As UInteger = BitConverter.ToUInt32(b, p + 4)
            Dim r As New FrxRd(b, p + 8)
            Dim nameCnt As UInteger = 0UI
            If Bit(m, 0) Then nameCnt = r.U4()
            If Bit(m, 1) Then
                Dim eff As UInteger = r.U4()
                c.SetProp("Font.Bold", TF((eff And 1UI) <> 0UI))
                c.SetProp("Font.Italic", TF((eff And 2UI) <> 0UI))
                c.SetProp("Font.Underline", TF((eff And 4UI) <> 0UI))
                c.SetProp("Font.Strikethrough", TF((eff And 8UI) <> 0UI))
            End If
            If Bit(m, 2) Then c.SetProp("Font.Size", (r.U4() / 20.0).ToString("0.##", CultureInfo.InvariantCulture))
            If Bit(m, 4) Then c.SetProp("Font.Charset", r.U1().ToString())
            If Bit(m, 5) Then r.U1()
            If Bit(m, 6) Then
                Dim a As Integer = r.U1()
                c.SetProp("TextAlign", If(a = 3, "2", If(a = 2, "3", a.ToString())))
            End If
            If Bit(m, 7) Then
                Dim w As Integer = r.U2()
                c.SetProp("Font.Bold", TF(w >= 700))
            End If
            r.Align(4)
            If Bit(m, 0) Then c.SetProp("Font.Name", r.Str(nameCnt))
            Return p + 4 + cb
        End Function

        ' ---------------- OleSiteConcreteControl ----------------
        Private Shared Function ParseSite(b As Byte(), p As Integer, c As FrxCtl) As Integer
            Dim m As UInteger = BitConverter.ToUInt32(b, p + 4)
            Dim r As New FrxRd(b, p + 8)
            Dim nameCnt As UInteger = 0UI, tagCnt As UInteger = 0UI, tipCnt As UInteger = 0UI
            Dim licCnt As UInteger = 0UI, csCnt As UInteger = 0UI, rsCnt As UInteger = 0UI
            Dim objSize As Integer = 0
            c.ClsidIndex = &H7FFF
            Dim flags As UInteger = &H33UI
            c.SetProp("Left", "0")
            c.SetProp("Top", "0")
            c.SetProp("Width", "0")
            c.SetProp("Height", "0")
            c.SetProp("TabIndex", "-1")
            c.SetProp("Visible", "True")
            c.SetProp("TabStop", "True")
            c.SetProp("Tag", Q(""))
            c.SetProp("ControlTipText", Q(""))
            If Bit(m, 0) Then nameCnt = r.U4()
            If Bit(m, 1) Then tagCnt = r.U4()
            If Bit(m, 2) Then c.ID = r.S4()
            If Bit(m, 3) Then c.SetProp("HelpContextID", r.S4().ToString())
            If Bit(m, 4) Then flags = r.U4()
            If Bit(m, 5) Then objSize = CInt(r.U4())
            If Bit(m, 6) Then c.SetProp("TabIndex", r.S2().ToString())
            If Bit(m, 7) Then c.ClsidIndex = r.U2()
            If Bit(m, 9) Then r.U2() ' GroupID
            If Bit(m, 11) Then tipCnt = r.U4()
            If Bit(m, 12) Then licCnt = r.U4()
            If Bit(m, 13) Then csCnt = r.U4()
            If Bit(m, 14) Then rsCnt = r.U4()
            r.Align(4)
            If Bit(m, 0) Then c.Name = r.Str(nameCnt)
            If Bit(m, 1) Then c.SetProp("Tag", Q(r.Str(tagCnt)))
            If Bit(m, 8) Then
                Dim x As Integer = r.S4()
                Dim y As Integer = r.S4()
                c.SetProp("Left", Pt(x))
                c.SetProp("Top", Pt(y))
            End If
            If Bit(m, 11) Then c.SetProp("ControlTipText", Q(r.Str(tipCnt)))
            If Bit(m, 12) Then r.Str(licCnt)
            If Bit(m, 13) Then c.SetProp("ControlSource", Q(r.Str(csCnt)))
            If Bit(m, 14) Then c.SetProp("RowSource", Q(r.Str(rsCnt)))
            c.SetProp("Visible", TF((flags And 2UI) <> 0UI))
            c.SetProp("TabStop", TF((flags And 1UI) <> 0UI))
            If (flags And 4UI) <> 0UI Then c.SetProp("Default", "True")
            If (flags And 8UI) <> 0UI Then c.SetProp("Cancel", "True")
            Return objSize
        End Function

        ' ---------------- Dữ liệu control trong stream o ----------------
        Private Shared Sub ParseObject(o As Byte(), p As Integer, size As Integer, c As FrxCtl)
            Select Case c.Kind
                Case "TextBox", "ListBox", "ComboBox", "CheckBox", "OptionButton", "ToggleButton", "MorphData"
                    MorphData(o, p, size, c)
                    Return
                Case "CommandButton"
                    CommandButton(o, p, size, c)
                    Return
                Case "Label"
                    LabelCtl(o, p, size, c)
                    Return
            End Select
            ' ActiveX: khối dữ liệu riêng của control. Đầu khối OLE có kích thước (HIMETRIC), phần còn lại chỉ so bằng mã băm
            If size >= 16 AndAlso BitConverter.ToUInt32(o, p) = &H12344321UI Then
                c.SetProp("Width", Pt(BitConverter.ToInt32(o, p + 8)))
                c.SetProp("Height", Pt(BitConverter.ToInt32(o, p + 12)))
                c.SetProp("Data", "(" & (size - 16) & " byte, " & Hash(o, p + 16, size - 16) & ")")
                Return
            End If
            c.SetProp("Data", "(" & size & " byte, " & Hash(o, p, size) & ")")
        End Sub

        Private Shared Sub Various(v As UInteger, c As FrxCtl)
            c.SetProp("Enabled", TF((v And 2UI) <> 0UI))
            c.SetProp("Locked", TF((v And 4UI) <> 0UI))
            c.SetProp("BackStyle", If((v And 8UI) <> 0UI, "1", "0"))
            c.SetProp("WordWrap", TF((v And (1UI << 23)) <> 0UI))
            c.SetProp("AutoSize", TF((v And (1UI << 28)) <> 0UI))
            c.SetProp("(bits)", "&H" & v.ToString("X8"))
        End Sub

        Private Shared Sub CommandButton(b As Byte(), p As Integer, size As Integer, c As FrxCtl)
            c.SetProp("Caption", Q(""))
            c.SetProp("ForeColor", Col(&H80000012UI))
            c.SetProp("BackColor", Col(&H8000000FUI))
            Various(&H1BUI, c)
            c.RemoveProp("Locked")
            c.RemoveProp("WordWrap")
            c.SetProp("TakeFocusOnClick", "True")
            c.SetProp("Accelerator", Q(""))
            c.SetProp("PicturePosition", "&H00070001")
            FontDefaults(c)
            Dim cb As Integer = BitConverter.ToUInt16(b, p + 2)
            Dim m As UInteger = BitConverter.ToUInt32(b, p + 4)
            Dim r As New FrxRd(b, p + 8)
            Dim cap As UInteger = 0UI
            If Bit(m, 0) Then c.SetProp("ForeColor", Col(r.U4()))
            If Bit(m, 1) Then c.SetProp("BackColor", Col(r.U4()))
            If Bit(m, 2) Then
                Various(r.U4(), c)
                c.RemoveProp("Locked")
            End If
            If Bit(m, 3) Then cap = r.U4()
            If Bit(m, 4) Then c.SetProp("PicturePosition", "&H" & r.U4().ToString("X8"))
            If Bit(m, 6) Then c.SetProp("MousePointer", r.U1().ToString())
            If Bit(m, 7) Then r.U2()
            If Bit(m, 8) Then c.SetProp("Accelerator", Q(ChrW(r.U2()).ToString()))
            If Bit(m, 9) Then c.SetProp("TakeFocusOnClick", "False")
            If Bit(m, 10) Then r.U2()
            r.Align(4)
            If Bit(m, 3) Then c.SetProp("Caption", Q(r.Str(cap)))
            If Bit(m, 5) Then
                Dim w As Integer = r.S4()
                Dim h As Integer = r.S4()
                c.SetProp("Width", Pt(w))
                c.SetProp("Height", Pt(h))
            End If
            Dim q2 As Integer = p + 4 + cb
            If Bit(m, 7) Then
                c.SetProp("Picture", PicSig(b, q2))
                q2 = SkipPicture(b, q2)
            End If
            If Bit(m, 10) Then
                c.SetProp("MouseIcon", "(có)")
                q2 = SkipPicture(b, q2)
            End If
            If q2 < p + size Then q2 = ReadTextProps(b, q2, c)
            c.RemoveProp("TextAlign")
            If q2 <> p + size Then FrxLayout.Note("Layout " & c.Name & ": parsed " & (q2 - p) & " of " & size)
        End Sub

        Private Shared Sub LabelCtl(b As Byte(), p As Integer, size As Integer, c As FrxCtl)
            c.SetProp("Caption", Q(""))
            c.SetProp("ForeColor", Col(&H80000012UI))
            c.SetProp("BackColor", Col(&H8000000FUI))
            Various(&H80001BUI, c)
            c.RemoveProp("Locked")
            c.SetProp("BorderColor", Col(&H80000006UI))
            c.SetProp("BorderStyle", "0")
            c.SetProp("SpecialEffect", "0")
            c.SetProp("TextAlign", "1")
            c.SetProp("Accelerator", Q(""))
            c.SetProp("PicturePosition", "&H00070001")
            FontDefaults(c)
            Dim cb As Integer = BitConverter.ToUInt16(b, p + 2)
            Dim m As UInteger = BitConverter.ToUInt32(b, p + 4)
            Dim r As New FrxRd(b, p + 8)
            Dim cap As UInteger = 0UI
            If Bit(m, 0) Then c.SetProp("ForeColor", Col(r.U4()))
            If Bit(m, 1) Then c.SetProp("BackColor", Col(r.U4()))
            If Bit(m, 2) Then
                Various(r.U4(), c)
                c.RemoveProp("Locked")
            End If
            If Bit(m, 3) Then cap = r.U4()
            If Bit(m, 4) Then c.SetProp("PicturePosition", "&H" & r.U4().ToString("X8"))
            If Bit(m, 6) Then c.SetProp("MousePointer", r.U1().ToString())
            If Bit(m, 7) Then c.SetProp("BorderColor", Col(r.U4()))
            If Bit(m, 8) Then c.SetProp("BorderStyle", r.U2().ToString())
            If Bit(m, 9) Then c.SetProp("SpecialEffect", r.U2().ToString())
            If Bit(m, 10) Then r.U2()
            If Bit(m, 11) Then c.SetProp("Accelerator", Q(ChrW(r.U2()).ToString()))
            If Bit(m, 12) Then r.U2()
            r.Align(4)
            If Bit(m, 3) Then c.SetProp("Caption", Q(r.Str(cap)))
            If Bit(m, 5) Then
                Dim w As Integer = r.S4()
                Dim h As Integer = r.S4()
                c.SetProp("Width", Pt(w))
                c.SetProp("Height", Pt(h))
            End If
            Dim q2 As Integer = p + 4 + cb
            If Bit(m, 10) Then
                c.SetProp("Picture", PicSig(b, q2))
                q2 = SkipPicture(b, q2)
            End If
            If Bit(m, 12) Then
                c.SetProp("MouseIcon", "(có)")
                q2 = SkipPicture(b, q2)
            End If
            If q2 < p + size Then q2 = ReadTextProps(b, q2, c)
            If q2 <> p + size Then FrxLayout.Note("Layout " & c.Name & ": parsed " & (q2 - p) & " of " & size)
        End Sub

        Private Shared Sub MorphData(b As Byte(), p As Integer, size As Integer, c As FrxCtl)
            Dim cb As Integer = BitConverter.ToUInt16(b, p + 2)
            Dim m As ULong = BitConverter.ToUInt64(b, p + 4)
            Dim r As New FrxRd(b, p + 12)
            Dim valCnt As UInteger = 0UI, cap As UInteger = 0UI, grp As UInteger = 0UI
            Dim tmp As New FrxCtl()
            Dim variousBits As UInteger = &H2C80081BUI
            Dim back As UInteger = &H80000005UI
            Dim fore As UInteger = &H80000008UI
            Dim display As Integer = 1
            If Bit(m, 0) Then variousBits = r.U4()
            If Bit(m, 1) Then back = r.U4()
            If Bit(m, 2) Then fore = r.U4()
            If Bit(m, 3) Then tmp.SetProp("MaxLength", r.U4().ToString())
            If Bit(m, 4) Then tmp.SetProp("BorderStyle", r.U1().ToString())
            If Bit(m, 5) Then tmp.SetProp("ScrollBars", r.U1().ToString())
            If Bit(m, 6) Then display = r.U1()
            If Bit(m, 7) Then tmp.SetProp("MousePointer", r.U1().ToString())
            If Bit(m, 9) Then tmp.SetProp("PasswordChar", Q(ChrW(r.U2()).ToString()))
            If Bit(m, 10) Then tmp.SetProp("ListWidth", Pt(r.S4()))
            If Bit(m, 11) Then tmp.SetProp("BoundColumn", r.U2().ToString())
            If Bit(m, 12) Then tmp.SetProp("TextColumn", r.S2().ToString())
            If Bit(m, 13) Then tmp.SetProp("ColumnCount", r.S2().ToString())
            If Bit(m, 14) Then tmp.SetProp("ListRows", r.U2().ToString())
            If Bit(m, 15) Then r.U2()
            If Bit(m, 16) Then tmp.SetProp("MatchEntry", r.U1().ToString())
            If Bit(m, 17) Then tmp.SetProp("ListStyle", r.U1().ToString())
            If Bit(m, 18) Then tmp.SetProp("ShowDropButtonWhen", r.U1().ToString())
            If Bit(m, 20) Then tmp.SetProp("DropButtonStyle", r.U1().ToString())
            If Bit(m, 21) Then tmp.SetProp("MultiSelect", r.U1().ToString())
            If Bit(m, 22) Then valCnt = r.U4()
            If Bit(m, 23) Then cap = r.U4()
            If Bit(m, 24) Then tmp.SetProp("PicturePosition", "&H" & r.U4().ToString("X8"))
            If Bit(m, 25) Then tmp.SetProp("BorderColor", Col(r.U4()))
            If Bit(m, 26) Then tmp.SetProp("SpecialEffect", r.U4().ToString())
            If Bit(m, 27) Then r.U2()
            If Bit(m, 28) Then r.U2()
            If Bit(m, 29) Then tmp.SetProp("Accelerator", Q(ChrW(r.U2()).ToString()))
            If Bit(m, 32) Then grp = r.U4()
            r.Align(4)
            Dim w As Integer = 0, h As Integer = 0
            Dim hasSize As Boolean = False
            If Bit(m, 8) Then
                w = r.S4()
                h = r.S4()
                hasSize = True
            End If
            Dim value As String = If(Bit(m, 22), r.Str(valCnt), "")
            Dim caption As String = If(Bit(m, 23), r.Str(cap), "")
            Dim group As String = If(Bit(m, 32), r.Str(grp), "")

            Select Case display
                Case 1 : c.Kind = "TextBox"
                Case 2 : c.Kind = "ListBox"
                Case 3, 7 : c.Kind = "ComboBox"
                Case 4 : c.Kind = "CheckBox"
                Case 5 : c.Kind = "OptionButton"
                Case 6 : c.Kind = "ToggleButton"
            End Select
            Dim isButton As Boolean = display >= 4 AndAlso display <= 6
            If isButton Then c.SetProp("Caption", Q(caption))
            c.SetProp("ForeColor", Col(fore))
            c.SetProp("BackColor", Col(back))
            Various(variousBits, c)
            If hasSize Then
                c.SetProp("Width", Pt(w))
                c.SetProp("Height", Pt(h))
            End If
            If c.Kind = "ComboBox" Then c.SetProp("Style", If(display = 7, "2", "0"))
            c.SetProp("BorderStyle", "0")
            c.SetProp("BorderColor", Col(&H80000006UI))
            c.SetProp("SpecialEffect", "2")
            c.SetProp("TextAlign", "1")
            If c.Kind = "ComboBox" OrElse c.Kind = "ListBox" Then
                c.SetProp("ColumnCount", "1")
                c.SetProp("BoundColumn", "1")
                c.SetProp("TextColumn", "-1")
                c.SetProp("ListRows", "8")
                c.SetProp("MatchEntry", If(c.Kind = "ComboBox", "1", "0"))
                c.SetProp("ListStyle", "0")
                c.SetProp("ListWidth", "0")
            End If
            If c.Kind = "ComboBox" Then
                c.SetProp("ShowDropButtonWhen", "2")
                c.SetProp("DropButtonStyle", "1")
            End If
            If c.Kind = "TextBox" Then
                c.SetProp("MaxLength", "0")
                c.SetProp("ScrollBars", "0")
                c.SetProp("PasswordChar", Q(""))
            End If
            If c.Kind = "ListBox" Then c.SetProp("MultiSelect", "0")
            If isButton Then
                c.SetProp("GroupName", Q(group))
                c.SetProp("Accelerator", Q(""))
            End If
            For Each tp As FrxProp In tmp.Props
                c.SetProp(tp.Name, tp.Value)
            Next
            If isButton Then
                c.SetProp("Value", If(value = "1", "True", If(value = "0" OrElse value = "", "False", Q(value))))
            Else
                c.SetProp("Value", Q(value))
            End If
            FontDefaults(c)
            Dim q2 As Integer = p + 4 + cb
            If Bit(m, 27) Then
                c.SetProp("MouseIcon", "(có)")
                q2 = SkipPicture(b, q2)
            End If
            If Bit(m, 28) Then
                c.SetProp("Picture", PicSig(b, q2))
                q2 = SkipPicture(b, q2)
            End If
            If q2 < p + size Then q2 = ReadTextProps(b, q2, c)
            If q2 <> p + size Then FrxLayout.Note("Layout " & c.Name & ": parsed " & (q2 - p) & " of " & size)
        End Sub

        ' ---------------- Xuất text để so sánh ----------------
        Public Shared Sub Emit(c As FrxCtl, path As String, sb As StringBuilder, ByRef count As Integer)
            count += 1
            sb.Append("[").Append(c.Kind).Append("] ").Append(path).Append(vbCrLf)
            For Each p As FrxProp In c.Props
                sb.Append("    ").Append(p.Name).Append(" = ").Append(p.Value).Append(vbCrLf)
            Next
            sb.Append(vbCrLf)
            Dim kids As New List(Of FrxCtl)(c.Children)
            kids.Sort(Function(a, b) String.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase))
            For Each k As FrxCtl In kids
                Emit(k, path & " > " & k.Name, sb, count)
            Next
        End Sub
    End Class

End Namespace
