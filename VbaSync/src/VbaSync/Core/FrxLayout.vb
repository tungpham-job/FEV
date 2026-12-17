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
        ''' <summary>True nếu không đọc được cấu trúc, Text chỉ có mã băm của cả file.</summary>
        Public Property Failed As Boolean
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
            Notes.Clear()
            Dim data(frxBytes.Length - start - 1) As Byte
            Array.Copy(frxBytes, start, data, 0, data.Length)
            Dim cfb As New CfbReader(data)
            Dim root As FrxCtl = FrxParser.ParseForm(cfb, "", formName, Nothing)
            root.Kind = "Form"
            ' Stream lạ mà bộ đọc không đi qua (trừ CompObj chỉ chứa tên lớp): vẫn so bằng mã băm
            For Each e As CfbEntry In cfb.Entries
                If e.Type <> 2 OrElse String.IsNullOrEmpty(e.FullPath) OrElse cfb.ReadPaths.Contains(e.FullPath) Then Continue For
                If e.Name.EndsWith("CompObj", StringComparison.Ordinal) Then Continue For
                Dim bytes As Byte() = cfb.Read(e)
                root.SetProp("(Stream chưa đọc) " & e.FullPath.Replace(ChrW(1), ""), FrxParser.OpaqueValue(bytes, 0, bytes.Length))
            Next
            Dim sb As New StringBuilder()
            Dim count As Integer = 0
            FrxParser.Emit(root, root.Name, sb, count)
            Return New FrxLayoutResult With {.Text = sb.ToString(), .ControlCount = Math.Max(0, count - 1)}
        End Function

        ''' <summary>Tên dòng thuộc tính cho phần dữ liệu chưa giải mã (so bằng mã băm).</summary>
        Public Const OpaqueProp As String = "(Phần chưa đọc được)"

        ''' <summary>Không đọc được cấu trúc: vẫn trả về văn bản có mã băm của cả file để so được Giống nhau / Khác nhau.</summary>
        Private Shared Function Fallback(bytes As Byte(), formName As String) As FrxLayoutResult
            Dim txt As String = "[Giao diện không đọc được] " & formName & vbCrLf &
                                "    (Toàn bộ .frx) = " & FrxParser.OpaqueValue(bytes, 0, bytes.Length) & vbCrLf
            Return New FrxLayoutResult With {.Text = txt, .ControlCount = 0, .Failed = True}
        End Function

        ''' <summary>Đọc file .frx trên đĩa; Nothing nếu không có file. Không đọc được cấu trúc thì trả về bản dự phòng (mã băm cả file).</summary>
        Public Shared Function TryReadFile(path As String, formName As String) As FrxLayoutResult
            If Not File.Exists(path) Then Return Nothing
            Dim bytes As Byte()
            Try
                bytes = File.ReadAllBytes(path)
            Catch ex As Exception
                LogOnce("Could not read file " & path & ": " & ex.Message)
                Return Nothing
            End Try
            Return TryRead(bytes, formName)
        End Function

        Public Shared Function TryRead(bytes As Byte(), formName As String) As FrxLayoutResult
            Try
                Return Read(bytes, formName)
            Catch ex As Exception
                LogOnce("Could not read layout of " & formName & ": " & ex.Message)
                Return Fallback(bytes, formName)
            End Try
        End Function

        ''' <summary>
        ''' So hai văn bản giao diện: liệt kê control có phần chưa đọc được khác nhau (dòng "(Phần chưa đọc được)", "(Stream chưa đọc)",
        ''' "(Toàn bộ .frx)"). Trả về chuỗi rỗng nếu không có.
        ''' </summary>
        Public Shared Function OpaqueNote(textA As String, textB As String) As String
            Dim a As Dictionary(Of String, String) = OpaqueLines(textA)
            Dim b As Dictionary(Of String, String) = OpaqueLines(textB)
            Dim names As New List(Of String)()
            For Each k As String In a.Keys.Union(b.Keys)
                Dim va As String = Nothing, vb As String = Nothing
                a.TryGetValue(k, va)
                b.TryGetValue(k, vb)
                If va = vb Then Continue For
                Dim ctl As String = k.Substring(0, k.IndexOf("|"c))
                If Not names.Contains(ctl) Then names.Add(ctl)
            Next
            If names.Count = 0 Then Return ""
            Return "Có khác nhau (chưa đọc được cụ thể): " & String.Join(", ", names)
        End Function

        Private Shared Function OpaqueLines(text As String) As Dictionary(Of String, String)
            Dim d As New Dictionary(Of String, String)(StringComparer.Ordinal)
            Dim cur As String = ""
            For Each line As String In If(text, "").Split({vbCrLf, vbLf}, StringSplitOptions.None)
                If line.StartsWith("[", StringComparison.Ordinal) Then
                    Dim sp As Integer = line.IndexOf("] ", StringComparison.Ordinal)
                    Dim path As String = If(sp >= 0, line.Substring(sp + 2), line)
                    Dim gt As Integer = path.LastIndexOf(" > ", StringComparison.Ordinal)
                    cur = If(gt >= 0, path.Substring(gt + 3), path)
                    Continue For
                End If
                Dim t As String = line.TrimStart()
                If t.StartsWith("(Phần chưa đọc được)", StringComparison.Ordinal) OrElse t.StartsWith("(Stream chưa đọc)", StringComparison.Ordinal) OrElse
                   t.StartsWith("(Toàn bộ .frx)", StringComparison.Ordinal) Then
                    Dim eq As Integer = t.IndexOf(" = ", StringComparison.Ordinal)
                    Dim key As String = cur & "|" & If(eq >= 0, t.Substring(0, eq), t)
                    d(key) = If(eq >= 0, t.Substring(eq + 3), "")
                End If
            Next
            Return d
        End Function

        ''' <summary>Các cảnh báo giải mã của lần đọc gần nhất (dùng khi kiểm tra).</summary>
        Public Shared ReadOnly Notes As New List(Of String)()

        ''' <summary>Chỉ dùng khi kiểm tra: ghi thêm toàn bộ byte dữ liệu ActiveX dạng hex.</summary>
        Public Shared DebugRaw As Boolean

        Friend Shared Sub Note(msg As String)
            Notes.Add(msg)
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

        ''' <summary>Các stream đã đọc (để tìm stream lạ chưa đọc).</summary>
        Public ReadOnly ReadPaths As New HashSet(Of String)(StringComparer.Ordinal)

        Public Function Read(e As CfbEntry) As Byte()
            ReadPaths.Add(e.FullPath)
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
        ''' <summary>Các tab của TabStrip (kể cả TabStrip ẩn của MultiPage).</summary>
        Public Tabs As List(Of FrxTab)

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

    Friend Class FrxTab
        Public Caption As String = ""
        Public Tip As String = ""
        Public Name As String = ""
        Public Tag As String = ""
        Public Accelerator As String = ""
        Public Flags As UInteger = 3UI

        Public Sub EmitTo(c As FrxCtl, prefix As String)
            c.SetProp(prefix & "Name", """" & Name & """")
            c.SetProp(prefix & "Caption", """" & Caption & """")
            c.SetProp(prefix & "ControlTipText", """" & Tip & """")
            c.SetProp(prefix & "Tag", """" & Tag & """")
            c.SetProp(prefix & "Accelerator", """" & Accelerator & """")
            c.SetProp(prefix & "Visible", If((Flags And 1UI) <> 0UI, "True", "False"))
            c.SetProp(prefix & "Enabled", If((Flags And 2UI) <> 0UI, "True", "False"))
            If (Flags And Not 3UI) <> 0UI Then c.SetProp(prefix & "Flags", "&H" & Flags.ToString("X8"))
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

        ''' <summary>Bao chuỗi bằng nháy kép; xuống dòng trong chuỗi (Caption nhiều dòng) ghi thành \n để mỗi thuộc tính vẫn nằm trên một dòng (v1.57.5, trước đây dòng bị cắt đôi và Preview chỉ thấy dòng đầu).</summary>
        Private Shared Function Q(s As String) As String
            Return """" & s.Replace(vbCrLf, "\n").Replace(vbCr, "\n").Replace(vbLf, "\n") & """"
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
            Return "Control Forms chưa hỗ trợ #" & idx.ToString()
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
            form.SetProp("KeepScrollBarsVisible", "3")
            form.SetProp("Cycle", "0")
            form.SetProp("Zoom", "100")
            form.SetProp("MousePointer", "0")
            form.SetProp("PictureAlignment", "2")
            form.SetProp("PictureSizeMode", "0")
            form.SetProp("PictureTiling", "False")
            If Bit(m, 1) Then form.SetProp("BackColor", Col(r.U4()))
            If Bit(m, 2) Then form.SetProp("ForeColor", Col(r.U4()))
            If Bit(m, 3) Then r.U4() ' NextAvailableID: đổi khi thêm control nên bỏ để đỡ nhiễu
            If Bit(m, 6) Then boolProps = r.U4()
            form.SetProp("Enabled", TF((boolProps And 4UI) <> 0UI))
            If Bit(m, 7) Then form.SetProp("BorderStyle", r.U1().ToString())
            If Bit(m, 8) Then form.SetProp("MousePointer", r.U1().ToString())
            If Bit(m, 9) Then
                ' 2 bit thấp: ScrollBars, 2 bit kế: KeepScrollBarsVisible
                Dim sbv As Integer = r.U1()
                form.SetProp("ScrollBars", (sbv And 3).ToString())
                form.SetProp("KeepScrollBarsVisible", ((sbv >> 2) And 3).ToString())
            End If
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
                ' Dữ liệu của chính control trong stream o (MultiPage: thông tin tab) đọc trước, rồi mới tới storage con
                If objSize > 0 Then
                    Try
                        ParseObject(o, op, objSize, c)
                    Catch ex As Exception
                        FrxLayout.Note("Layout " & c.Name & ": " & ex.Message)
                        c.SetProp(FrxLayout.OpaqueProp, "lỗi giải mã, " & OpaqueValue(o, op, Math.Max(0, Math.Min(objSize, o.Length - op))))
                    End Try
                    op += objSize
                End If
                ' Control chứa control khác: Frame, Page (trang của MultiPage), MultiPage có storage con "iNN"
                If c.Kind = "Frame" OrElse c.Kind = "Form" OrElse c.Kind = "MultiPage" Then
                    If c.Kind = "Form" Then c.Kind = "Page"
                    Dim subPrefix As String = prefix & "i" & c.ID.ToString("00") & "/"
                    If cfb.Find(subPrefix & "f") IsNot Nothing Then
                        Dim subForm As FrxCtl = ParseForm(cfb, subPrefix, c.Name, classes)
                        For Each sp As FrxProp In subForm.Props
                            If c.Kind = "Page" AndAlso (sp.Name = "InsideWidth" OrElse sp.Name = "InsideHeight") Then Continue For
                            Dim n As String = If(sp.Name = "InsideWidth", "Width", If(sp.Name = "InsideHeight", "Height", sp.Name))
                            c.SetProp(n, sp.Value)
                        Next
                        c.Children = subForm.Children
                        If c.Kind = "MultiPage" Then BuildMultiPage(cfb, subPrefix, c)
                    End If
                End If
                form.Children.Add(c)
            Next
            If op <> o.Length Then FrxLayout.Note("Layout " & prefix & "o: used " & op & " of " & o.Length)
            ' Phần cuối của stream f (sau danh sách control) và của stream o chưa dùng: vẫn so bằng mã băm
            If p < f.Length Then form.SetProp(FrxLayout.OpaqueProp & " [f]", OpaqueValue(f, p, f.Length - p))
            If op < o.Length Then form.SetProp(FrxLayout.OpaqueProp & " [o]", OpaqueValue(o, op, o.Length - op))
            Return form
        End Function

        ''' <summary>CLSID lưu trong .frx của các control ActiveX hay dùng (Common Controls 6.0, RefEdit).</summary>
        Private Shared ReadOnly KnownActiveX As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"BDD1F04B-858B-11D1-B16A-00C0F0283628", "ListView"},
            {"C74190B6-8589-11D1-B16A-00C0F0283628", "TreeView"},
            {"35053A22-8589-11D1-B16A-00C0F0283628", "ProgressBar"},
            {"F08DF954-8592-11D1-B16A-00C0F0283628", "Slider"},
            {"585AA280-ED8B-46B2-93AE-132ECFA1DAFC", "StatusBar"},
            {"8E3867A3-8586-11D1-B16A-00C0F0283628", "StatusBar"},
            {"9A948063-66C3-4F63-AB46-582EDAA35047", "TabStrip (Common Controls)"},
            {"1EFB6596-857C-11D1-B16A-00C0F0283628", "TabStrip (Common Controls)"},
            {"556C2772-F1AD-4DE1-8456-BD6E8F66113B", "ImageList"},
            {"2C247F23-8591-11D1-B16A-00C0F0283628", "ImageList"},
            {"8B2ADD10-33B7-4506-9569-0A1E1DBBEBAE", "Toolbar"},
            {"66833FE6-8583-11D1-B16A-00C0F0283628", "Toolbar"},
            {"20DD1B9E-87C4-11D1-8BE3-0000F8754DA1", "DTPicker"},
            {"232E456A-87C3-11D1-8BE3-0000F8754DA1", "MonthView"},
            {"603C7E80-87C2-11D1-8BE3-0000F8754DA1", "UpDown"},
            {"FE38753A-44A3-11D1-B5B7-0000C09000C4", "FlatScrollBar"},
            {"B09DE715-87C1-11D1-8BE3-0000F8754DA1", "Animation"},
            {"00024512-0000-0000-C000-000000000046", "RefEdit"},
            {"F9043C85-F6F2-101A-A3C9-08002B2F49FB", "CommonDialog"},
            {"8856F961-340A-11D0-A96B-00C04FD705A2", "WebBrowser"}
        }

        Private Shared Function ClassInfo(b As Byte(), p As Integer, cb As Integer) As String
            ' Ba GUID cuối khối (CLSID, sự kiện, giao diện mặc định): nhận diện control ActiveX
            If cb < 52 Then Return "ActiveX chưa hỗ trợ (không rõ CLSID)"
            Dim clsid As New Guid(Sub2(b, p + cb - 48, 16))
            Dim iface As New Guid(Sub2(b, p + cb - 16, 16))
            Dim name As String = Nothing
            If KnownActiveX.TryGetValue(clsid.ToString(), name) Then Return name
            Dim i As String = iface.ToString().ToUpperInvariant()
            If i = "BDD1F049-858B-11D1-B16A-00C0F0283628" Then Return "ListView"
            If i = "C74190B4-8589-11D1-B16A-00C0F0283628" Then Return "TreeView"
            Return DescribeUnknown(clsid)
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

        Friend Shared Function ReadGuidFont(b As Byte(), p As Integer, c As FrxCtl) As Integer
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
        Private Shared ReadOnly FormsKinds As New HashSet(Of String) From {
            "TextBox", "ListBox", "ComboBox", "CheckBox", "OptionButton", "ToggleButton", "MorphData", "CommandButton", "Label",
            "Image", "ScrollBar", "SpinButton", "TabStrip", "RefEdit"
        }

        Friend Shared Sub ParseObject(o As Byte(), p As Integer, size As Integer, c As FrxCtl)
            If FormsKinds.Contains(c.Kind) Then c.SetProp("MousePointer", "0")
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
                Case "Image"
                    ImageCtl(o, p, size, c)
                    Return
                Case "ScrollBar"
                    ScrollBarCtl(o, p, size, c)
                    Return
                Case "SpinButton"
                    SpinButtonCtl(o, p, size, c)
                    Return
                Case "MultiPage"
                    ' Một số file lưu thông tin tab của MultiPage ngay trong stream o của form chứa nó (dạng TabStrip)
                    If size >= 8 AndAlso o(p + 1) = 2 Then
                        TabStripCtl(o, p, size, c)
                        c.RemoveProp("Width")
                        c.RemoveProp("Height")
                        Return
                    End If
                Case "TabStrip"
                    Dim tabs As List(Of FrxTab) = TabStripCtl(o, p, size, c)
                    For i As Integer = 0 To tabs.Count - 1
                        tabs(i).EmitTo(c, "Tab(" & i & ").")
                    Next
                    Return
                Case "RefEdit"
                    ' RefEdit lưu như TextBox của MS Forms (MorphData)
                    If size >= 12 AndAlso o(p + 1) = 2 Then
                        MorphData(o, p, size, c)
                        c.Kind = "RefEdit"
                        Return
                    End If
            End Select
            If FrxLayout.DebugRaw Then c.SetProp("Raw", BitConverter.ToString(o, p, size).Replace("-", " "))
            ' Common Controls (MSCOMCTL/MSCOMCT2): giải mã thuộc tính chính, bỏ qua byte rác (địa chỉ bộ nhớ)
            If size >= 32 AndAlso BitConverter.ToUInt32(o, p) = &H12344321UI AndAlso BitConverter.ToUInt16(o, p + &H16) = 6US Then
                Comctl.Parse(Sub2(o, p, size), c)
                Return
            End If
            ' WebBrowser (Shell.Explorer.2): [kích thước khối][cx][cy] HIMETRIC, byte 0x44 chứa 4 cờ
            If c.Kind = "WebBrowser" AndAlso size >= &H48 Then
                c.SetProp("Width", Pt(BitConverter.ToInt32(o, p + 4)))
                c.SetProp("Height", Pt(BitConverter.ToInt32(o, p + 8)))
                Dim wf As Byte = o(p + &H44)
                c.SetProp("Offline", TF((wf And 1) <> 0))
                c.SetProp("Silent", TF((wf And 2) <> 0))
                c.SetProp("RegisterAsBrowser", TF((wf And 4) <> 0))
                c.SetProp("RegisterAsDropTarget", TF((wf And 8) <> 0))
                Dim rest As Byte() = Sub2(o, p + 12, size - 12)
                rest(&H44 - 12) = CByte(rest(&H44 - 12) And &HF0)
                c.SetProp(FrxLayout.OpaqueProp, OpaqueValue(rest, 0, rest.Length))
                Return
            End If
            ' ActiveX: khối dữ liệu riêng của control. Đầu khối OLE có kích thước (HIMETRIC), phần còn lại chỉ so bằng mã băm
            If size >= 16 AndAlso BitConverter.ToUInt32(o, p) = &H12344321UI Then
                c.SetProp("Width", Pt(BitConverter.ToInt32(o, p + 8)))
                c.SetProp("Height", Pt(BitConverter.ToInt32(o, p + 12)))
                c.SetProp(FrxLayout.OpaqueProp, OpaqueValue(o, p + 16, size - 16))
                Return
            End If
            c.SetProp(FrxLayout.OpaqueProp, OpaqueValue(o, p, size))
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
            If Bit(m, 2) Then Various(r.U4(), c)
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
            Leftover(b, p, q2, size, c)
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
            Leftover(b, p, q2, size, c)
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
                c.SetProp("MaxLength", "0")
            End If
            If c.Kind = "TextBox" Then
                c.SetProp("MaxLength", "0")
                c.SetProp("ScrollBars", "0")
                c.SetProp("PasswordChar", Q(""))
                c.SetProp("MultiLine", TF((variousBits And &H80000000UI) <> 0UI))
                c.SetProp("ShowDropButtonWhen", "0")
                c.SetProp("DropButtonStyle", "1")
            End If
            If c.Kind = "ListBox" Then c.SetProp("MultiSelect", "0")
            ' Các cờ khác trong VariousPropertyBits (MS-OFORMS): bit 10 ColumnHeads, 11 IntegralHeight, 12 MatchRequired,
            ' 13 Alignment (bật = trái), 19 DragBehavior, 20 EnterKeyBehavior, 21 EnterFieldBehavior, 22 TabKeyBehavior,
            ' 26 SelectionMargin, 27 AutoWordSelect, 29 HideSelection, 30 AutoTab
            Dim vb As UInteger = variousBits
            Dim f As Func(Of Integer, String) = Function(bitNo) TF((vb And (1UI << bitNo)) <> 0UI)
            If c.Kind = "ListBox" OrElse c.Kind = "ComboBox" Then
                c.SetProp("ColumnHeads", f(10))
                c.SetProp("IntegralHeight", f(11))
            End If
            If c.Kind = "ComboBox" Then c.SetProp("MatchRequired", f(12))
            If c.Kind = "CheckBox" OrElse c.Kind = "OptionButton" Then c.SetProp("Alignment", If((vb And (1UI << 13)) <> 0UI, "0", "1"))
            If c.Kind = "TextBox" OrElse c.Kind = "ComboBox" Then
                c.SetProp("DragBehavior", If((vb And (1UI << 19)) <> 0UI, "1", "0"))
                c.SetProp("EnterFieldBehavior", If((vb And (1UI << 21)) <> 0UI, "1", "0"))
                c.SetProp("SelectionMargin", f(26))
                c.SetProp("AutoWordSelect", f(27))
                c.SetProp("HideSelection", f(29))
                c.SetProp("AutoTab", f(30))
            End If
            If c.Kind = "TextBox" Then
                c.SetProp("IntegralHeight", f(11))
                c.SetProp("EnterKeyBehavior", f(20))
                c.SetProp("TabKeyBehavior", f(22))
            End If
            If isButton Then
                c.SetProp("GroupName", Q(group))
                c.SetProp("Accelerator", Q(""))
            End If
            For Each tp As FrxProp In tmp.Props
                ' Với CheckBox/OptionButton/ToggleButton, trường MultiSelect lưu TripleState
                If isButton AndAlso tp.Name = "MultiSelect" Then
                    c.SetProp("TripleState", TF(tp.Value <> "0"))
                Else
                    c.SetProp(tp.Name, tp.Value)
                End If
            Next
            If isButton AndAlso c.Props.All(Function(x) x.Name <> "TripleState") Then c.SetProp("TripleState", "False")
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
            Leftover(b, p, q2, size, c)
        End Sub

        ' ---------------- Lưới an toàn: phần chưa đọc được vẫn được so bằng mã băm ----------------
        ''' <summary>Giá trị cho dòng (Phần chưa đọc được): "n byte, mã XXXXXXXXXXXXXXXX".</summary>
        Friend Shared Function OpaqueValue(b As Byte(), p As Integer, n As Integer) As String
            Return n & " byte, mã " & Hash(b, p, n)
        End Function

        ''' <summary>Đọc control xong mà còn byte chưa dùng (hoặc đọc lố): băm phần còn lại (hoặc cả khối) để thay đổi không bị bỏ sót.</summary>
        Private Shared Sub Leftover(b As Byte(), p As Integer, q2 As Integer, size As Integer, c As FrxCtl)
            Dim endPos As Integer = p + size
            If q2 = endPos Then Return
            FrxLayout.Note("Layout " & c.Name & ": parsed " & (q2 - p) & " of " & size)
            If q2 < endPos Then
                c.SetProp(FrxLayout.OpaqueProp, OpaqueValue(b, q2, endPos - q2))
            Else
                c.SetProp(FrxLayout.OpaqueProp, OpaqueValue(b, p, size))
            End If
        End Sub

        ''' <summary>Khối thuộc tính không khớp kích thước khai báo: có thể đã đọc sai, băm cả khối của control.</summary>
        Private Shared Sub BlockMismatch(b As Byte(), p As Integer, size As Integer, c As FrxCtl, detail As String)
            FrxLayout.Note("Layout " & c.Name & ": " & detail)
            c.SetProp(FrxLayout.OpaqueProp, OpaqueValue(b, p, size))
        End Sub

        ''' <summary>Tên dễ hiểu cho control ActiveX chưa hỗ trợ, tra CLSID trong registry của máy (cả nhánh 32 và 64 bit).</summary>
        Private Shared Function DescribeUnknown(clsid As Guid) As String
            Dim g As String = "{" & clsid.ToString().ToUpperInvariant() & "}"
            Dim progId As String = Nothing
            For Each view As Microsoft.Win32.RegistryView In {Microsoft.Win32.RegistryView.Registry32, Microsoft.Win32.RegistryView.Registry64}
                Try
                    Using root As Microsoft.Win32.RegistryKey = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.ClassesRoot, view)
                        Using k As Microsoft.Win32.RegistryKey = root.OpenSubKey("CLSID\" & g & "\ProgID")
                            If k IsNot Nothing Then progId = TryCast(k.GetValue(""), String)
                        End Using
                    End Using
                Catch ex As Exception
                    ' Không đọc được registry: dùng CLSID
                End Try
                If Not String.IsNullOrEmpty(progId) Then Exit For
            Next
            If String.IsNullOrEmpty(progId) Then Return "ActiveX chưa hỗ trợ " & g
            Dim parts As String() = progId.Split("."c)
            Dim shortName As String = If(parts.Length >= 2, parts(1), parts(0))
            Return shortName & " (" & progId & ") · chưa hỗ trợ"
        End Function

        ' ---------------- Image, ScrollBar, SpinButton ----------------
        Private Shared Sub ImageCtl(b As Byte(), p As Integer, size As Integer, c As FrxCtl)
            c.SetProp("AutoSize", "False")
            c.SetProp("BorderColor", Col(&H80000006UI))
            c.SetProp("BackColor", Col(&H8000000FUI))
            c.SetProp("BorderStyle", "1")
            c.SetProp("SpecialEffect", "0")
            c.SetProp("PictureSizeMode", "0")
            c.SetProp("PictureAlignment", "2")
            c.SetProp("PictureTiling", "False")
            c.SetProp("Enabled", "True")
            c.SetProp("BackStyle", "1")
            Dim cb As Integer = BitConverter.ToUInt16(b, p + 2)
            Dim m As UInteger = BitConverter.ToUInt32(b, p + 4)
            Dim r As New FrxRd(b, p + 8)
            If Bit(m, 2) Then c.SetProp("AutoSize", "True")
            If Bit(m, 3) Then c.SetProp("BorderColor", Col(r.U4()))
            If Bit(m, 4) Then c.SetProp("BackColor", Col(r.U4()))
            If Bit(m, 5) Then c.SetProp("BorderStyle", r.U1().ToString())
            If Bit(m, 6) Then c.SetProp("MousePointer", r.U1().ToString())
            If Bit(m, 7) Then c.SetProp("PictureSizeMode", r.U1().ToString())
            If Bit(m, 8) Then c.SetProp("SpecialEffect", r.U1().ToString())
            If Bit(m, 10) Then r.U2()
            If Bit(m, 11) Then c.SetProp("PictureAlignment", r.U1().ToString())
            If Bit(m, 12) Then c.SetProp("PictureTiling", "True")
            If Bit(m, 13) Then
                Dim v As UInteger = r.U4()
                c.SetProp("Enabled", TF((v And 2UI) <> 0UI))
                c.SetProp("BackStyle", If((v And 8UI) <> 0UI, "1", "0"))
                c.SetProp("(bits)", "&H" & v.ToString("X8"))
            End If
            If Bit(m, 14) Then r.U2()
            r.Align(4)
            If Bit(m, 9) Then
                Dim w As Integer = r.S4()
                Dim h As Integer = r.S4()
                c.SetProp("Width", Pt(w))
                c.SetProp("Height", Pt(h))
            End If
            Dim q2 As Integer = p + 4 + cb
            If r.P <> q2 Then BlockMismatch(b, p, size, c, "Image block " & (r.P - p) & " vs " & (4 + cb))
            If Bit(m, 10) Then
                c.SetProp("Picture", PicSig(b, q2))
                q2 = SkipPicture(b, q2)
            End If
            If Bit(m, 14) Then
                c.SetProp("MouseIcon", "(có)")
                q2 = SkipPicture(b, q2)
            End If
            Leftover(b, p, q2, size, c)
        End Sub

        Private Shared Sub ScrollBarCtl(b As Byte(), p As Integer, size As Integer, c As FrxCtl)
            c.SetProp("ForeColor", Col(&H80000012UI))
            c.SetProp("BackColor", Col(&H8000000FUI))
            c.SetProp("Enabled", "True")
            c.SetProp("Min", "0")
            c.SetProp("Max", "32767")
            c.SetProp("Value", "0")
            c.SetProp("SmallChange", "1")
            c.SetProp("LargeChange", "1")
            c.SetProp("Orientation", "-1")
            c.SetProp("ProportionalThumb", "True")
            c.SetProp("Delay", "50")
            Dim cb As Integer = BitConverter.ToUInt16(b, p + 2)
            Dim m As UInteger = BitConverter.ToUInt32(b, p + 4)
            Dim r As New FrxRd(b, p + 8)
            If Bit(m, 0) Then c.SetProp("ForeColor", Col(r.U4()))
            If Bit(m, 1) Then c.SetProp("BackColor", Col(r.U4()))
            If Bit(m, 2) Then
                Dim v As UInteger = r.U4()
                c.SetProp("Enabled", TF((v And 2UI) <> 0UI))
                c.SetProp("(bits)", "&H" & v.ToString("X8"))
            End If
            If Bit(m, 4) Then c.SetProp("MousePointer", r.U1().ToString())
            If Bit(m, 5) Then c.SetProp("Min", r.S4().ToString())
            If Bit(m, 6) Then c.SetProp("Max", r.S4().ToString())
            If Bit(m, 7) Then c.SetProp("Value", r.S4().ToString())
            If Bit(m, 9) Then r.U4()
            If Bit(m, 10) Then r.U4()
            If Bit(m, 11) Then c.SetProp("SmallChange", r.S4().ToString())
            If Bit(m, 12) Then c.SetProp("LargeChange", r.S4().ToString())
            If Bit(m, 13) Then c.SetProp("Orientation", r.S4().ToString())
            If Bit(m, 14) Then c.SetProp("ProportionalThumb", TF(r.S2() <> 0))
            If Bit(m, 15) Then c.SetProp("Delay", r.S4().ToString())
            If Bit(m, 16) Then r.U2()
            r.Align(4)
            If Bit(m, 3) Then
                Dim w As Integer = r.S4()
                Dim h As Integer = r.S4()
                c.SetProp("Width", Pt(w))
                c.SetProp("Height", Pt(h))
            End If
            Dim q2 As Integer = p + 4 + cb
            If r.P <> q2 Then BlockMismatch(b, p, size, c, "ScrollBar block " & (r.P - p) & " vs " & (4 + cb))
            If Bit(m, 16) Then
                c.SetProp("MouseIcon", "(có)")
                q2 = SkipPicture(b, q2)
            End If
            Leftover(b, p, q2, size, c)
        End Sub

        Private Shared Sub SpinButtonCtl(b As Byte(), p As Integer, size As Integer, c As FrxCtl)
            c.SetProp("ForeColor", Col(&H80000012UI))
            c.SetProp("BackColor", Col(&H8000000FUI))
            c.SetProp("Enabled", "True")
            c.SetProp("Min", "0")
            c.SetProp("Max", "100")
            c.SetProp("Value", "0")
            c.SetProp("SmallChange", "1")
            c.SetProp("Orientation", "-1")
            c.SetProp("Delay", "50")
            Dim cb As Integer = BitConverter.ToUInt16(b, p + 2)
            Dim m As UInteger = BitConverter.ToUInt32(b, p + 4)
            Dim r As New FrxRd(b, p + 8)
            If Bit(m, 0) Then c.SetProp("ForeColor", Col(r.U4()))
            If Bit(m, 1) Then c.SetProp("BackColor", Col(r.U4()))
            If Bit(m, 2) Then
                Dim v As UInteger = r.U4()
                c.SetProp("Enabled", TF((v And 2UI) <> 0UI))
                c.SetProp("(bits)", "&H" & v.ToString("X8"))
            End If
            If Bit(m, 5) Then c.SetProp("Min", r.S4().ToString())
            If Bit(m, 6) Then c.SetProp("Max", r.S4().ToString())
            If Bit(m, 7) Then c.SetProp("Value", r.S4().ToString())
            If Bit(m, 8) Then r.U4()
            If Bit(m, 9) Then r.U4()
            If Bit(m, 10) Then c.SetProp("SmallChange", r.S4().ToString())
            If Bit(m, 11) Then c.SetProp("Orientation", r.S4().ToString())
            If Bit(m, 12) Then c.SetProp("Delay", r.S4().ToString())
            If Bit(m, 13) Then r.U2()
            If Bit(m, 14) Then c.SetProp("MousePointer", r.U1().ToString())
            r.Align(4)
            If Bit(m, 3) Then
                Dim w As Integer = r.S4()
                Dim h As Integer = r.S4()
                c.SetProp("Width", Pt(w))
                c.SetProp("Height", Pt(h))
            End If
            Dim q2 As Integer = p + 4 + cb
            If r.P <> q2 Then BlockMismatch(b, p, size, c, "SpinButton block " & (r.P - p) & " vs " & (4 + cb))
            If Bit(m, 13) Then
                c.SetProp("MouseIcon", "(có)")
                q2 = SkipPicture(b, q2)
            End If
            Leftover(b, p, q2, size, c)
        End Sub

        ' ---------------- TabStrip và MultiPage ----------------
        ''' <summary>Đọc mảng chuỗi (mỗi chuỗi: số byte kèm cờ nén + nội dung, canh 4 byte) dài đúng total byte.</summary>
        Private Shared Function ReadStrArray(r As FrxRd, total As UInteger) As List(Of String)
            Dim list As New List(Of String)()
            Dim stopAt As Integer = r.P + CInt(total)
            While r.P < stopAt
                Dim cnt As UInteger = r.U4()
                ' Trong mảng chuỗi, độ dài là số ký tự (chữ không nén chiếm 2 byte mỗi ký tự), khác chuỗi thường đếm theo byte
                Dim chars As UInteger = cnt And &H7FFFFFFFUI
                Dim comp As Boolean = (cnt And &H80000000UI) <> 0UI
                list.Add(r.Str(If(comp, cnt, chars * 2UI)))
            End While
            r.P = stopAt
            Return list
        End Function

        Private Shared Function TabStripCtl(b As Byte(), p As Integer, size As Integer, c As FrxCtl) As List(Of FrxTab)
            c.SetProp("Value", "0")
            c.SetProp("BackColor", Col(&H8000000FUI))
            c.SetProp("ForeColor", Col(&H80000012UI))
            c.SetProp("Style", "0")
            c.SetProp("TabOrientation", "0")
            c.SetProp("MultiRow", "False")
            c.SetProp("TabFixedWidth", "0")
            c.SetProp("TabFixedHeight", "0")
            c.SetProp("Enabled", "True")
            FontDefaults(c)
            Dim cb As Integer = BitConverter.ToUInt16(b, p + 2)
            Dim m As UInteger = BitConverter.ToUInt32(b, p + 4)
            Dim r As New FrxRd(b, p + 8)
            Dim itemsSize As UInteger = 0UI, tipSize As UInteger = 0UI, namesSize As UInteger = 0UI
            Dim tagsSize As UInteger = 0UI, accSize As UInteger = 0UI, tabCount As Integer = 0
            If Bit(m, 0) Then c.SetProp("Value", r.S4().ToString())
            If Bit(m, 1) Then c.SetProp("BackColor", Col(r.U4()))
            If Bit(m, 2) Then c.SetProp("ForeColor", Col(r.U4()))
            If Bit(m, 5) Then itemsSize = r.U4()
            If Bit(m, 6) Then c.SetProp("MousePointer", r.U1().ToString())
            If Bit(m, 8) Then c.SetProp("TabOrientation", r.U4().ToString())
            If Bit(m, 9) Then c.SetProp("Style", r.U4().ToString())
            If Bit(m, 10) Then c.SetProp("MultiRow", "True")
            If Bit(m, 11) Then c.SetProp("TabFixedWidth", Pt(r.S4()))
            If Bit(m, 12) Then c.SetProp("TabFixedHeight", Pt(r.S4()))
            If Bit(m, 15) Then tipSize = r.U4()
            If Bit(m, 17) Then namesSize = r.U4()
            If Bit(m, 18) Then
                Dim v As UInteger = r.U4()
                c.SetProp("Enabled", TF((v And 2UI) <> 0UI))
                c.SetProp("(bits)", "&H" & v.ToString("X8"))
            End If
            If Bit(m, 20) Then r.U4() ' TabsAllocated: dung lượng cấp phát, không phải thuộc tính
            If Bit(m, 21) Then tagsSize = r.U4()
            If Bit(m, 22) Then tabCount = CInt(r.U4())
            If Bit(m, 23) Then accSize = r.U4()
            If Bit(m, 24) Then r.U2()
            r.Align(4)
            If Bit(m, 4) Then
                Dim w As Integer = r.S4()
                Dim h As Integer = r.S4()
                c.SetProp("Width", Pt(w))
                c.SetProp("Height", Pt(h))
            End If
            Dim items As List(Of String) = ReadStrArray(r, itemsSize)
            Dim tips As List(Of String) = ReadStrArray(r, tipSize)
            Dim names As List(Of String) = ReadStrArray(r, namesSize)
            Dim tags As List(Of String) = ReadStrArray(r, tagsSize)
            Dim accs As List(Of String) = ReadStrArray(r, accSize)
            Dim q2 As Integer = p + 4 + cb
            If r.P <> q2 Then BlockMismatch(b, p, size, c, "TabStrip block " & (r.P - p) & " vs " & (4 + cb))
            If Bit(m, 24) Then
                c.SetProp("MouseIcon", "(có)")
                q2 = SkipPicture(b, q2)
            End If
            If q2 < p + size Then q2 = ReadTextProps(b, q2, c)
            c.RemoveProp("TextAlign")
            Dim tabs As New List(Of FrxTab)()
            For i As Integer = 0 To tabCount - 1
                Dim t As New FrxTab()
                If i < items.Count Then t.Caption = items(i)
                If i < tips.Count Then t.Tip = tips(i)
                If i < names.Count Then t.Name = names(i)
                If i < tags.Count Then t.Tag = tags(i)
                If i < accs.Count Then t.Accelerator = accs(i)
                If q2 + 4 <= p + size Then
                    t.Flags = BitConverter.ToUInt32(b, q2)
                    q2 += 4
                End If
                tabs.Add(t)
            Next
            Leftover(b, p, q2, size, c)
            c.Tabs = tabs
            Return tabs
        End Function

        Private Shared ReadOnly SiteProps As New HashSet(Of String) From {
            "Left", "Top", "Width", "Height", "TabIndex", "Visible", "TabStop", "Tag", "ControlTipText", "HelpContextID"
        }

        ''' <summary>
        ''' MultiPage: storage con có một TabStrip ẩn (giữ Caption, tooltip... của từng trang và kiểu tab) và các Page (form con).
        ''' Gộp thuộc tính TabStrip vào MultiPage, gán Caption... cho từng Page theo thứ tự trang trong stream "x".
        ''' </summary>
        Private Shared Sub BuildMultiPage(cfb As CfbReader, subPrefix As String, c As FrxCtl)
            Dim ts As FrxCtl = c.Children.FirstOrDefault(Function(x) x.Kind = "TabStrip")
            ' Không có TabStrip ẩn trong storage con: dùng tab đã đọc từ stream o của form chứa MultiPage
            Dim ownTabs As List(Of FrxTab) = If(ts Is Nothing, c.Tabs, Nothing)
            Dim pages As List(Of FrxCtl) = c.Children.Where(Function(x) x.Kind = "Page").ToList()
            ' Thứ tự trang và hiệu ứng chuyển trang trong stream x
            Dim order As New List(Of Integer)()
            Dim pageProps As New List(Of Tuple(Of UInteger, UInteger, UInteger))()
            Dim xe As CfbEntry = cfb.Find(subPrefix & "x")
            If xe IsNot Nothing Then
                Try
                    Dim x As Byte() = cfb.Read(xe)
                    Dim q As Integer = 0
                    While q + 8 <= x.Length
                        Dim cbx As Integer = BitConverter.ToUInt16(x, q + 2)
                        Dim mx As UInteger = BitConverter.ToUInt32(x, q + 4)
                        ' PageProperties và MultiPageProperties cùng dạng; MultiPageProperties là khối cuối, theo sau đúng PageCount ID trang
                        Dim isLast As Boolean = cbx >= 8 AndAlso (mx And 2UI) <> 0UI AndAlso
                            x.Length - (q + 4 + cbx) = 4 * CInt(BitConverter.ToUInt32(x, q + 8))
                        If isLast Then
                            ' MultiPageProperties: PageCount, ID, rồi danh sách ID trang
                            Dim rr As New FrxRd(x, q + 8)
                            Dim cnt As Integer = CInt(rr.U4())
                            q += 4 + cbx
                            For i As Integer = 0 To cnt - 1
                                If q + 4 > x.Length Then Exit For
                                order.Add(BitConverter.ToInt32(x, q))
                                q += 4
                            Next
                            Exit While
                        End If
                        Dim rr2 As New FrxRd(x, q + 8)
                        Dim te As UInteger = 0UI, tp As UInteger = 0UI
                        If (mx And 2UI) <> 0UI Then te = rr2.U4()
                        If (mx And 4UI) <> 0UI Then tp = rr2.U4()
                        pageProps.Add(Tuple.Create(mx, te, tp))
                        q += 4 + cbx
                    End While
                Catch ex As Exception
                    FrxLayout.Note("Layout " & c.Name & ": MultiPage x: " & ex.Message)
                End Try
            End If
            If order.Count = pages.Count Then
                pages = order.Select(Function(id) pages.FirstOrDefault(Function(pg) pg.ID = id)).Where(Function(pg) pg IsNot Nothing).ToList()
            End If
            If ts IsNot Nothing Then
                For Each tp As FrxProp In ts.Props
                    If SiteProps.Contains(tp.Name) OrElse tp.Name.StartsWith("Tab(", StringComparison.Ordinal) Then Continue For
                    c.SetProp(If(tp.Name = "BackColor" OrElse tp.Name = "ForeColor", tp.Name, tp.Name), tp.Value)
                Next
                c.Children.Remove(ts)
            End If
            ' MultiPage chỉ có các thuộc tính dưới đây; phần còn lại của form con là nội bộ
            For Each n As String In {"Caption", "BorderStyle", "BorderColor", "SpecialEffect", "ScrollBars", "KeepScrollBarsVisible", "Cycle", "Zoom",
                                     "DrawBuffer", "ScrollWidth", "ScrollHeight", "ScrollLeft", "ScrollTop", "PictureAlignment", "PictureSizeMode", "PictureTiling", "MousePointer"}
                c.RemoveProp(n)
            Next
            Dim firstProp As Integer = Math.Max(0, pageProps.Count - pages.Count)
            For i As Integer = 0 To pages.Count - 1
                Dim pg As FrxCtl = pages(i)
                ' Vị trí, kích thước, TabIndex... của site Page là nội bộ (do MultiPage quản lý)
                For Each n As String In {"Left", "Top", "Width", "Height", "TabIndex", "TabStop", "Visible", "BorderStyle", "BorderColor", "SpecialEffect", "DrawBuffer"}
                    pg.RemoveProp(n)
                Next
                pg.SetProp("Index", i.ToString())
                ' Không có TabStrip ẩn trong storage con: dùng tab đã đọc từ stream o của form chứa MultiPage
                Dim tabList As List(Of FrxTab) = If(ts IsNot Nothing, ts.Tabs, c.Tabs)
                If tabList IsNot Nothing AndAlso i < tabList.Count Then
                    Dim t As FrxTab = tabList(i)
                    pg.SetProp("Caption", Q(t.Caption))
                    pg.SetProp("ControlTipText", Q(t.Tip))
                    pg.SetProp("Accelerator", Q(t.Accelerator))
                    If t.Tag.Length > 0 Then pg.SetProp("Tag", Q(t.Tag))
                    pg.SetProp("Visible", TF((t.Flags And 1UI) <> 0UI))
                    pg.SetProp("Enabled", TF((t.Flags And 2UI) <> 0UI))
                End If
                If firstProp + i < pageProps.Count Then
                    pg.SetProp("TransitionEffect", pageProps(firstProp + i).Item2.ToString())
                    pg.SetProp("TransitionPeriod", pageProps(firstProp + i).Item3.ToString())
                End If
            Next
        End Sub

        ' ---------------- Xuất text để so sánh ----------------
        Public Shared Sub Emit(c As FrxCtl, path As String, sb As StringBuilder, ByRef count As Integer)
            count += 1
            sb.Append("[").Append(c.Kind).Append("] ").Append(path).Append(vbCrLf)
            For Each p As FrxProp In c.Props
                sb.Append("    ").Append(p.Name).Append(" = ").Append(p.Value).Append(vbCrLf)
            Next
            ' Thứ tự xếp lớp (sau ra trước, theo thứ tự site trong .frx): danh sách con được xuất theo tên nên Preview cần dòng này để vẽ đúng lớp trên/dưới
            If c.Children.Count >= 2 Then sb.Append("    ZOrder = ").Append(String.Join(", ", c.Children.Select(Function(k) k.Name))).Append(vbCrLf)
            sb.Append(vbCrLf)
            Dim kids As New List(Of FrxCtl)(c.Children)
            kids.Sort(Function(a, b) String.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase))
            For Each k As FrxCtl In kids
                Emit(k, path & " > " & k.Name, sb, count)
            Next
        End Sub
    End Class

End Namespace
