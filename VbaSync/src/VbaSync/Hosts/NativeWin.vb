Imports System.Runtime.InteropServices
Imports System.Text

Namespace Hosts

    ''' <summary>Win32 cho hộp thoại của Excel. Nhận diện bằng lớp cửa sổ và ID điều khiển, không phụ thuộc ngôn ngữ Office.</summary>
    Friend NotInheritable Class NativeWin
        Private Sub New()
        End Sub

        Private Delegate Function EnumProc(h As IntPtr, l As IntPtr) As Boolean

        <DllImport("user32.dll")>
        Private Shared Function EnumWindows(p As EnumProc, l As IntPtr) As Boolean
        End Function

        <DllImport("user32.dll")>
        Private Shared Function EnumChildWindows(h As IntPtr, p As EnumProc, l As IntPtr) As Boolean
        End Function

        <DllImport("user32.dll")>
        Private Shared Function GetWindowThreadProcessId(h As IntPtr, ByRef pid As Integer) As Integer
        End Function

        <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
        Private Shared Function GetClassName(h As IntPtr, s As StringBuilder, n As Integer) As Integer
        End Function

        <DllImport("user32.dll")>
        Private Shared Function IsWindowVisible(h As IntPtr) As Boolean
        End Function

        <DllImport("user32.dll")>
        Private Shared Function GetDlgCtrlID(h As IntPtr) As Integer
        End Function

        <DllImport("user32.dll")>
        Private Shared Function PostMessage(h As IntPtr, m As Integer, w As IntPtr, l As IntPtr) As Boolean
        End Function

        <DllImport("user32.dll")>
        Private Shared Function SendMessage(h As IntPtr, m As Integer, w As IntPtr, l As IntPtr) As IntPtr
        End Function

        <DllImport("user32.dll", CharSet:=CharSet.Unicode, EntryPoint:="SendMessageW")>
        Private Shared Function SendMessageText(h As IntPtr, m As Integer, w As IntPtr, l As String) As IntPtr
        End Function

        <DllImport("user32.dll")>
        Private Shared Function SetForegroundWindow(h As IntPtr) As Boolean
        End Function

        <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
        Private Shared Function VkKeyScan(ch As Char) As Short
        End Function

        <DllImport("user32.dll", SetLastError:=True)>
        Private Shared Function SendInput(n As UInteger, inputs As INPUT(), size As Integer) As UInteger
        End Function

        Private Const WM_CLOSE As Integer = &H10
        Private Const WM_SETTEXT As Integer = &HC
        Private Const WM_GETTEXTLENGTH As Integer = &HE
        Private Const INPUT_KEYBOARD As UInteger = 1UI
        Private Const KEYEVENTF_KEYUP As UInteger = &H2UI
        Private Const KEYEVENTF_UNICODE As UInteger = &H4UI
        Private Const VK_RETURN As UShort = &HD
        Private Const VK_SHIFT As UShort = &H10
        Private Const VK_CONTROL As UShort = &H11
        Private Const VK_MENU As UShort = &H12

        <StructLayout(LayoutKind.Sequential)>
        Private Structure MOUSEINPUT
            Public dx As Integer
            Public dy As Integer
            Public mouseData As UInteger
            Public dwFlags As UInteger
            Public time As UInteger
            Public dwExtraInfo As IntPtr
        End Structure

        <StructLayout(LayoutKind.Sequential)>
        Private Structure KEYBDINPUT
            Public wVk As UShort
            Public wScan As UShort
            Public dwFlags As UInteger
            Public time As UInteger
            Public dwExtraInfo As IntPtr
        End Structure

        <StructLayout(LayoutKind.Explicit)>
        Private Structure InputUnion
            <FieldOffset(0)> Public mi As MOUSEINPUT
            <FieldOffset(0)> Public ki As KEYBDINPUT
        End Structure

        <StructLayout(LayoutKind.Sequential)>
        Private Structure INPUT
            Public type As UInteger
            Public u As InputUnion
        End Structure

        Public Shared Function ProcessIdOf(hwnd As Integer) As Integer
            Dim pid As Integer = 0
            GetWindowThreadProcessId(New IntPtr(hwnd), pid)
            Return pid
        End Function

        Private Shared Function ClassOf(h As IntPtr) As String
            Dim sb As New StringBuilder(256)
            GetClassName(h, sb, sb.Capacity)
            Return sb.ToString()
        End Function

        Public Shared Function Dialogs(pid As Integer) As List(Of IntPtr)
            Dim result As New List(Of IntPtr)()
            EnumWindows(Function(h, l)
                            Dim p As Integer = 0
                            GetWindowThreadProcessId(h, p)
                            If p = pid AndAlso IsWindowVisible(h) AndAlso ClassOf(h) = "#32770" Then result.Add(h)
                            Return True
                        End Function, IntPtr.Zero)
            Return result
        End Function

        <DllImport("user32.dll")>
        Private Shared Function SetWindowPos(h As IntPtr, after As IntPtr, x As Integer, y As Integer,
                                             cx As Integer, cy As Integer, flags As UInteger) As Boolean
        End Function

        <DllImport("user32.dll")>
        Private Shared Function GetWindowRect(h As IntPtr, ByRef r As RECT) As Boolean
        End Function

        <StructLayout(LayoutKind.Sequential)>
        Private Structure RECT
            Public Left As Integer
            Public Top As Integer
            Public Right As Integer
            Public Bottom As Integer
        End Structure

        Private Const SWP_NOSIZE As UInteger = &H1UI
        Private Const SWP_NOZORDER As UInteger = &H4UI
        Private Const SWP_NOACTIVATE As UInteger = &H10UI
        Private Const OffscreenPos As Integer = -20000

        Public Shared Function VisibleWindows(pid As Integer) As List(Of IntPtr)
            Dim result As New List(Of IntPtr)()
            EnumWindows(Function(h, l)
                            Dim p As Integer = 0
                            GetWindowThreadProcessId(h, p)
                            If p = pid AndAlso IsWindowVisible(h) Then result.Add(h)
                            Return True
                        End Function, IntPtr.Zero)
            Return result
        End Function

        ''' <summary>Đẩy cửa sổ ra ngoài màn hình nhưng vẫn hoạt động và nhận được phím. Trả về True nếu vừa di chuyển.</summary>
        Public Shared Function MoveOffscreen(h As IntPtr) As Boolean
            Dim r As RECT
            If Not GetWindowRect(h, r) Then Return False
            If r.Left <= OffscreenPos + 100 Then Return False
            Return SetWindowPos(h, IntPtr.Zero, OffscreenPos, OffscreenPos, 0, 0, SWP_NOSIZE Or SWP_NOZORDER Or SWP_NOACTIVATE)
        End Function

        Public Shared Function HasChild(dlg As IntPtr, ctrlId As Integer) As Boolean
            Return FindChild(dlg, ctrlId) <> IntPtr.Zero
        End Function

        Public Shared Function FindChild(dlg As IntPtr, ctrlId As Integer) As IntPtr
            Dim found As IntPtr = IntPtr.Zero
            EnumChildWindows(dlg, Function(h, l)
                                      If GetDlgCtrlID(h) = ctrlId AndAlso IsWindowVisible(h) Then
                                          found = h
                                          Return False
                                      End If
                                      Return True
                                  End Function, IntPtr.Zero)
            Return found
        End Function

        Public Shared Function FindDialogWith(pid As Integer, ctrlId As Integer) As IntPtr
            For Each d As IntPtr In Dialogs(pid)
                If HasChild(d, ctrlId) Then Return d
            Next
            Return IntPtr.Zero
        End Function

        <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
        Private Shared Function GetWindowText(h As IntPtr, s As StringBuilder, n As Integer) As Integer
        End Function

        ''' <summary>Nội dung các nhãn chữ trong hộp thoại (nội dung thông báo của MsgBox).</summary>
        Public Shared Function DialogText(dlg As IntPtr) As String
            Dim parts As New List(Of String)()
            EnumChildWindows(dlg, Function(h, l)
                                      If ClassOf(h) = "Static" Then
                                          Dim sb As New StringBuilder(2048)
                                          GetWindowText(h, sb, sb.Capacity)
                                          If sb.Length > 0 Then parts.Add(sb.ToString())
                                      End If
                                      Return True
                                  End Function, IntPtr.Zero)
            Return String.Join(vbCrLf, parts)
        End Function

        Public Shared Sub CloseWindow(h As IntPtr)
            PostMessage(h, WM_CLOSE, IntPtr.Zero, IntPtr.Zero)
        End Sub

        Public Shared Sub Foreground(h As IntPtr)
            SetForegroundWindow(h)
        End Sub

        <DllImport("user32.dll")>
        Private Shared Function GetForegroundWindow() As IntPtr
        End Function

        ''' <summary>True nếu h đang là cửa sổ foreground. Phải kiểm tra trước khi gõ bằng SendInput vì phím đi vào cửa sổ đang giữ focus, kể cả của chương trình khác.</summary>
        Public Shared Function IsForeground(h As IntPtr) As Boolean
            Return h <> IntPtr.Zero AndAlso GetForegroundWindow() = h
        End Function

        Public Shared Function EditLength(dlg As IntPtr, ctrlId As Integer) As Integer
            Dim e As IntPtr = FindChild(dlg, ctrlId)
            If e = IntPtr.Zero Then Return -1
            Return CInt(SendMessage(e, WM_GETTEXTLENGTH, IntPtr.Zero, IntPtr.Zero).ToInt64())
        End Function

        Public Shared Sub ClearEdit(dlg As IntPtr, ctrlId As Integer)
            Dim e As IntPtr = FindChild(dlg, ctrlId)
            If e <> IntPtr.Zero Then SendMessageText(e, WM_SETTEXT, IntPtr.Zero, "")
        End Sub

        ''' <summary>Gõ từng ký tự bằng SendInput (Unicode) vào cửa sổ đang giữ focus. Excel chỉ chấp nhận phím thật.</summary>
        Public Shared Function TypeText(text As String, Optional mustBeForeground As IntPtr = Nothing) As Boolean
            For Each ch As Char In text
                ' Mất focus giữa chừng (người dùng bấm sang cửa sổ khác) thì dừng, không để ký tự vào chương trình khác
                If mustBeForeground <> IntPtr.Zero AndAlso Not IsForeground(mustBeForeground) Then Return False
                Dim down As INPUT = KeyUnicode(ch, 0UI)
                Dim up As INPUT = KeyUnicode(ch, KEYEVENTF_KEYUP)
                SendInput(2UI, New INPUT() {down, up}, Marshal.SizeOf(GetType(INPUT)))
                Threading.Thread.Sleep(12)
            Next
            Return True
        End Function

        ''' <summary>Gõ bằng mã phím ảo (kèm Shift nếu cần), ký tự không có phím thì gõ Unicode. Hộp mật khẩu của VBA IDE trong Word không nhận gói Unicode (đã đo: gõ đúng độ dài nhưng bị báo sai mật khẩu), còn Excel nhận cả hai.</summary>
        Public Shared Function TypeTextVk(text As String, Optional mustBeForeground As IntPtr = Nothing) As Boolean
            For Each ch As Char In text
                If mustBeForeground <> IntPtr.Zero AndAlso Not IsForeground(mustBeForeground) Then Return False
                Dim vk As Short = VkKeyScan(ch)
                If vk = -1 Then
                    Dim d As INPUT = KeyUnicode(ch, 0UI)
                    Dim u As INPUT = KeyUnicode(ch, KEYEVENTF_KEYUP)
                    SendInput(2UI, New INPUT() {d, u}, Marshal.SizeOf(GetType(INPUT)))
                Else
                    Dim code As UShort = CUShort(vk And &HFF)
                    Dim state As Integer = (vk >> 8) And &HFF
                    Dim seq As New List(Of INPUT)()
                    If (state And 1) <> 0 Then seq.Add(KeyVk(VK_SHIFT, 0UI))
                    If (state And 2) <> 0 Then seq.Add(KeyVk(VK_CONTROL, 0UI))
                    If (state And 4) <> 0 Then seq.Add(KeyVk(VK_MENU, 0UI))
                    seq.Add(KeyVk(code, 0UI))
                    seq.Add(KeyVk(code, KEYEVENTF_KEYUP))
                    If (state And 4) <> 0 Then seq.Add(KeyVk(VK_MENU, KEYEVENTF_KEYUP))
                    If (state And 2) <> 0 Then seq.Add(KeyVk(VK_CONTROL, KEYEVENTF_KEYUP))
                    If (state And 1) <> 0 Then seq.Add(KeyVk(VK_SHIFT, KEYEVENTF_KEYUP))
                    SendInput(CUInt(seq.Count), seq.ToArray(), Marshal.SizeOf(GetType(INPUT)))
                End If
                Threading.Thread.Sleep(30)
            Next
            Return True
        End Function

        Private Shared Function KeyVk(vk As UShort, flags As UInteger) As INPUT
            Dim i As New INPUT With {.type = INPUT_KEYBOARD}
            i.u.ki = New KEYBDINPUT With {.wVk = vk, .dwFlags = flags}
            Return i
        End Function

        Public Shared Sub PressEnter()
            Dim down As New INPUT With {.type = INPUT_KEYBOARD}
            down.u.ki = New KEYBDINPUT With {.wVk = VK_RETURN}
            Dim up As New INPUT With {.type = INPUT_KEYBOARD}
            up.u.ki = New KEYBDINPUT With {.wVk = VK_RETURN, .dwFlags = KEYEVENTF_KEYUP}
            SendInput(2UI, New INPUT() {down, up}, Marshal.SizeOf(GetType(INPUT)))
        End Sub

        Private Shared Function KeyUnicode(ch As Char, extraFlags As UInteger) As INPUT
            Dim i As New INPUT With {.type = INPUT_KEYBOARD}
            i.u.ki = New KEYBDINPUT With {.wVk = 0, .wScan = CUShort(AscW(ch) And &HFFFF), .dwFlags = KEYEVENTF_UNICODE Or extraFlags}
            Return i
        End Function
    End Class

End Namespace
