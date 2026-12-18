' File này làm việc với COM bằng late binding nên tắt Option Strict
Option Strict Off

Imports System.IO
Imports System.Runtime.InteropServices

Namespace Hosts

    ''' <summary>Export/Import VBA của file Word (.docm, .dotm) qua Word COM chạy ẩn, theo đúng quy trình của ExcelHost.
    ''' Dùng lại các hàm dùng chung của ExcelHost (Reference, Replace*, ReleaseCom) và VbeCompiler/VbeUnlocker.</summary>
    Public Class WordHost
        Implements IVbaHost

        <DllImport("user32.dll")>
        Private Shared Function GetWindowThreadProcessId(hWnd As IntPtr, ByRef processId As Integer) As Integer
        End Function

        Private Const wdAlertsNone As Integer = 0
        Private Const msoAutomationSecurityForceDisable As Integer = 3
        Private Const vbextProtectionLocked As Integer = 1
        Private Const MaxPasswordTries As Integer = 3
        Private Const DummyPassword As String = "VbaSyncProbe"

        Public ReadOnly Property LastCompile As CompileResult Implements IVbaHost.LastCompile

        ''' <summary>Hỏi mật khẩu mở file khi file Word đặt mật khẩu (nhận số lần thử, trả về mật khẩu hoặc Nothing nếu hủy).</summary>
        Public Property OpenPasswordProvider As Func(Of Integer, String)

        Private Shared Function WordPids() As HashSet(Of Integer)
            Dim s As New HashSet(Of Integer)()
            For Each p As Process In Process.GetProcessesByName("WINWORD")
                s.Add(p.Id)
                p.Dispose()
            Next
            Return s
        End Function

        ''' <summary>Word không có thuộc tính Hwnd ở Application nên lấy PID theo tiến trình WINWORD mới xuất hiện sau khi tạo (đã đo: CreateObject luôn tạo tiến trình riêng, không dùng chung Word của người dùng).</summary>
        Private Shared Function NewWordPid(before As HashSet(Of Integer)) As Integer
            ' Chỉ nhận khi có ĐÚNG MỘT tiến trình Word mới. Nếu người dùng vừa mở Word của họ cùng lúc thì có hai tiến trình mới,
            ' không đoán (trả 0, sẽ không bao giờ Kill nhầm); PID chính xác được xác minh lại bằng cửa sổ tài liệu ở VerifyPid.
            Dim found As Integer = 0
            Dim count As Integer = 0
            For Each p As Process In Process.GetProcessesByName("WINWORD")
                If Not before.Contains(p.Id) Then
                    count += 1
                    found = p.Id
                End If
                p.Dispose()
            Next
            If count <> 1 Then
                If count > 1 Then Core.AppData.Log("WINWORD PID ambiguous (" & count & " new processes), not guessing")
                Return 0
            End If
            Return found
        End Function

        ''' <summary>Sau khi mở file, đối chiếu PID theo cửa sổ của tài liệu (chính xác hơn cách so danh sách tiến trình).</summary>
        Private Shared Function VerifyPid(doc As Object, guess As Integer) As Integer
            Try
                Dim pid As Integer = 0
                GetWindowThreadProcessId(New IntPtr(CInt(doc.ActiveWindow.Hwnd)), pid)
                If pid > 0 AndAlso pid <> guess Then
                    Core.AppData.Log("WINWORD PID corrected from " & guess & " to " & pid)
                    CancelSource.UnregisterPid(guess)
                    CancelSource.RegisterPid(pid)
                    Return pid
                End If
            Catch
            End Try
            Return guess
        End Function

        Private Shared Function StartWord(ByRef pid As Integer) As Object
            Dim before As HashSet(Of Integer) = WordPids()
            Dim w As Object
            Try
                w = CreateObject("Word.Application")
            Catch ex As Exception
                Throw New HostException("Không khởi tạo được Word. Máy đã cài Word chưa?" & vbCrLf & ex.Message)
            End Try
            pid = NewWordPid(before)
            If pid > 0 Then CancelSource.RegisterPid(pid)
            w.Visible = False
            w.DisplayAlerts = wdAlertsNone
            w.AutomationSecurity = msoAutomationSecurityForceDisable
            Return w
        End Function

        ' Mở tài liệu. Luôn truyền một mật khẩu giả ở lần mở đầu: file không đặt mật khẩu bỏ qua tham số này, còn file đặt mật khẩu mở thì báo lỗi thay vì treo ở hộp thoại ẩn của Word (cần nhận biết được cả file .doc, không phải gói ZIP). Khi đó hỏi mật khẩu tối đa 3 lần.
        Private Function OpenDocument(docs As Object, filePath As String, readOnlyMode As Boolean, progress As Action(Of String)) As Object
            Dim firstErr As Exception = Nothing
            Try
                Return docs.Open(filePath, False, readOnlyMode, False, DummyPassword)
            Catch ex As Exception
                ThrowIfWordLost(ex)
                firstErr = ex
            End Try
            If OpenPasswordProvider Is Nothing Then
                Throw New HostException("Không mở được file bằng Word (file hỏng, hoặc đặt mật khẩu mở file)." & vbCrLf & firstErr.Message)
            End If
            For attempt As Integer = 1 To MaxPasswordTries
                progress("File đặt mật khẩu mở, chờ nhập mật khẩu")
                Dim pw As String = OpenPasswordProvider(attempt)
                If pw Is Nothing Then
                    Core.AppData.Log("User cancelled document open password entry")
                    Throw New HostException("Đã hủy: file đặt mật khẩu mở và chưa nhập mật khẩu")
                End If
                Try
                    Dim d As Object = docs.Open(filePath, False, readOnlyMode, False, pw)
                    pw = Nothing
                    Return d
                Catch ex As Exception
                    pw = Nothing
                    Core.AppData.Log("Open document with password failed, attempt " & attempt)
                End Try
            Next
            Throw New HostException("Nhập sai mật khẩu mở file " & MaxPasswordTries & " lần, hoặc file bị hỏng")
        End Function
        Private Shared Function GetProject(w As Object, doc As Object) As Object
            Dim proj As Object = Nothing
            Try
                proj = doc.VBProject
                Dim unused As Integer = CInt(proj.Protection)
            Catch ex As Exception
                ThrowIfWordLost(ex)
                Throw New HostException(
                    "Chưa cho phép truy cập project VBA từ bên ngoài." & vbCrLf &
                    "Trong Word: File > Options > Trust Center > Trust Center Settings > Macro Settings, " &
                    "bật 'Trust access to the VBA project object model', rồi thử lại.")
            End Try
            Return proj
        End Function

        Public Function Export(filePath As String, tempDir As String, progress As Action(Of String),
                               Optional passwordProvider As Func(Of Integer, String) = Nothing,
                               Optional confirmMissingRefs As Func(Of List(Of String), Boolean) = Nothing) _
            As List(Of ExportedComponent) Implements IVbaHost.Export

            If Not File.Exists(filePath) Then
                Throw New HostException("Không tìm thấy file: " & filePath)
            End If
            CheckNotOpenElsewhere(filePath)
            Directory.CreateDirectory(tempDir)

            Dim result As New List(Of ExportedComponent)()
            Dim w As Object = Nothing
            Dim docs As Object = Nothing
            Dim doc As Object = Nothing
            Dim proj As Object = Nothing
            Dim comps As Object = Nothing
            Dim pid As Integer = 0

            Try
                progress("Đang mở Word")
                w = StartWord(pid)

                CancelSource.Check()
                progress("Đang mở file (chỉ đọc)")
                Try
                    docs = w.Documents
                    doc = OpenDocument(docs, filePath, True, progress)
                Catch ex As HostException
                    Throw
                Catch ex As Exception
                    ThrowIfWordLost(ex)
                    Throw New HostException("Không mở được file bằng Word." & vbCrLf & ex.Message)
                End Try
                pid = VerifyPid(doc, pid)

                proj = GetProject(w, doc)
                If CInt(proj.Protection) = vbextProtectionLocked Then
                    If passwordProvider Is Nothing Then
                        Throw New HostException(
                            "Project VBA đang khóa bằng mật khẩu nên không export được." & vbCrLf &
                            "Mở khóa trong VBA IDE (Tools > VBAProject Properties > Protection), lưu thành bản sao rồi thử lại.")
                    End If
                    UnlockProject(w, proj, pid, passwordProvider, progress)
                End If

                ExcelHost.CheckReferences(proj, confirmMissingRefs, "Đã hủy export")

                comps = proj.VBComponents
                Dim count As Integer = CInt(comps.Count)
                For i As Integer = 1 To count
                    CancelSource.Check()
                    Dim comp As Object = comps.Item(i)
                    Try
                        Dim name As String = CStr(comp.Name)
                        Dim kind As Integer = CInt(comp.Type)
                        Dim ext As String, typeName As String
                        Select Case kind
                            Case 1 : ext = ".bas" : typeName = "Module"
                            Case 2 : ext = ".cls" : typeName = "Class"
                            Case 3 : ext = ".frm" : typeName = "UserForm"
                            Case 100 : ext = ".cls" : typeName = "Document"
                            Case Else : ext = ".cls" : typeName = "Khác"
                        End Select

                        progress("Đang export " & name & " (" & i & "/" & count & ")")
                        comp.Export(Path.Combine(tempDir, name & ext))

                        Dim ec As New ExportedComponent With {.Name = name, .TypeName = typeName, .MainFile = name & ext}
                        If kind = 3 AndAlso File.Exists(Path.Combine(tempDir, name & ".frx")) Then
                            ec.ExtraFiles.Add(name & ".frx")
                        End If
                        result.Add(ec)
                    Finally
                        ExcelHost.ReleaseCom(comp)
                    End Try
                Next
            Catch ex As HostException
                Throw
            Catch ex As Exception
                Throw New HostException("Lỗi khi export: " & ex.Message)
            Finally
                progress("Đang đóng Word")
                CloseWord(w, docs, doc, proj, comps, pid)
            End Try

            Return result
        End Function

        Public Function Import(filePath As String, workDir As String, items As List(Of ImportItem), progress As Action(Of String),
                               Optional passwordProvider As Func(Of Integer, String) = Nothing,
                               Optional confirmMissingRefs As Func(Of List(Of String), Boolean) = Nothing) As String _
            Implements IVbaHost.Import

            _LastCompile = Nothing
            If Not File.Exists(filePath) Then
                Throw New HostException("Không tìm thấy file: " & filePath)
            End If
            CheckNotOpenElsewhere(filePath)
            Directory.CreateDirectory(workDir)
            Dim copyPath As String = Path.Combine(workDir, Path.GetFileName(filePath))
            File.Copy(filePath, copyPath, True)

            Dim w As Object = Nothing
            Dim docs As Object = Nothing
            Dim doc As Object = Nothing
            Dim proj As Object = Nothing
            Dim comps As Object = Nothing
            Dim pid As Integer = 0

            Try
                progress("Đang mở Word")
                w = StartWord(pid)

                CancelSource.Check()
                progress("Đang mở bản sao tạm của file")
                Try
                    docs = w.Documents
                    doc = OpenDocument(docs, copyPath, False, progress)
                Catch ex As HostException
                    Throw
                Catch ex As Exception
                    ThrowIfWordLost(ex)
                    Throw New HostException("Không mở được file bằng Word." & vbCrLf & ex.Message)
                End Try
                pid = VerifyPid(doc, pid)

                proj = GetProject(w, doc)
                If CInt(proj.Protection) = vbextProtectionLocked Then
                    If passwordProvider Is Nothing Then
                        Throw New HostException("Project VBA đang khóa bằng mật khẩu nên không import được.")
                    End If
                    UnlockProject(w, proj, pid, passwordProvider, progress)
                End If

                ExcelHost.CheckReferences(proj, confirmMissingRefs, "Đã hủy import")

                comps = proj.VBComponents
                For i As Integer = 0 To items.Count - 1
                    CancelSource.Check()
                    Dim item As ImportItem = items(i)
                    progress("Đang import " & item.Name & " (" & (i + 1) & "/" & items.Count & ")")
                    If item.IsDocument Then
                        ExcelHost.ReplaceDocument(comps, item)
                    Else
                        ExcelHost.ReplaceComponent(comps, item, i)
                    End If
                Next

                CancelSource.Check()
                progress("Đang compile")
                _LastCompile = VbeCompiler.Compile(w.VBE, proj, pid, True)
                Core.AppData.Log("Compile: " & If(_LastCompile.Ran, If(_LastCompile.HasError, "errors: " & _LastCompile.Message.Replace(vbCrLf, " ") & " @ " & _LastCompile.Location.Replace(vbCrLf, " "), "OK"), "not run: " & _LastCompile.Note))

                CancelSource.Check()
                progress("Đang lưu")
                doc.Save()
            Catch ex As HostException
                Throw
            Catch ex As Exception
                Throw New HostException("Lỗi khi import: " & ex.Message)
            Finally
                progress("Đang đóng Word")
                CloseWord(w, docs, doc, proj, comps, pid)
            End Try

            Return copyPath
        End Function

        Private Shared Sub UnlockProject(w As Object, proj As Object, pid As Integer,
                                         passwordProvider As Func(Of Integer, String), progress As Action(Of String))
            For attempt As Integer = 1 To MaxPasswordTries
                progress("Project VBA đang khóa, chờ nhập mật khẩu")
                Dim pw As String = passwordProvider(attempt)
                If pw Is Nothing Then
                    Core.AppData.Log("User cancelled password entry")
                    Throw New HostException("Đã hủy: project VBA đang khóa và chưa nhập mật khẩu")
                End If

                progress("Đang mở khóa project, vui lòng không thao tác bàn phím và chuột")
                Dim res As UnlockResult = VbeUnlocker.TryUnlock(w, proj, pid, pw, True)
                pw = Nothing
                Core.AppData.Log("Unlock VBA project (Word), attempt " & attempt & ": " & res.ToString())

                Select Case res
                    Case UnlockResult.Success
                        Return
                    Case UnlockResult.WrongPassword
                    Case Else
                        Throw New HostException(
                            "Không điều khiển được hộp thoại mật khẩu của Word (không thấy hộp thoại, hoặc gõ phím không vào)." & vbCrLf &
                            "Hãy mở khóa thủ công trong VBA IDE (Tools > VBAProject Properties > Protection), " &
                            "lưu thành bản sao rồi thử lại.")
                End Select
            Next
            Throw New HostException("Nhập sai mật khẩu " & MaxPasswordTries & " lần, đã dừng")
        End Sub

        ''' <summary>Word bị đóng giữa chừng thì báo đúng nguyên nhân, không báo nhầm là chưa bật Trust access.</summary>
        ''' <summary>Chuyển file Word (.doc, hoặc file đặt mật khẩu mở) thành .docx tạm không mật khẩu để đọc nội dung văn bản. Mở chỉ đọc, macro tắt; không ghi gì vào file gốc.</summary>
        Public Function ConvertToTemp(filePath As String, tempDir As String, progress As Action(Of String)) As String
            If Not File.Exists(filePath) Then Throw New HostException("Không tìm thấy file: " & filePath)
            CheckNotOpenElsewhere(filePath)
            Directory.CreateDirectory(tempDir)
            Dim outFile As String = Path.Combine(tempDir, "converted.docx")
            Dim w As Object = Nothing
            Dim docs As Object = Nothing
            Dim doc As Object = Nothing
            Dim pid As Integer = 0
            Try
                progress("Đang mở Word")
                w = StartWord(pid)
                CancelSource.Check()
                progress("Đang mở file (chỉ đọc)")
                Try
                    docs = w.Documents
                    doc = OpenDocument(docs, filePath, True, progress)
                Catch ex As HostException
                    Throw
                Catch ex As Exception
                    ThrowIfWordLost(ex)
                    Throw New HostException("Không mở được file bằng Word." & vbCrLf & ex.Message)
                End Try
                pid = VerifyPid(doc, pid)
                progress("Đang chuyển sang định dạng đọc được")
                ' Bản lưu giữ mật khẩu mở của file gốc nếu không xóa; bản tạm không cần mật khẩu
                Try : doc.Password = "" : Catch : End Try
                doc.SaveAs2(outFile, 16)
            Catch ex As HostException
                Throw
            Catch ex As Exception
                ThrowIfWordLost(ex)
                Throw New HostException("Không chuyển được file để đọc nội dung: " & ex.Message)
            Finally
                progress("Đang đóng Word")
                CloseWord(w, docs, doc, Nothing, Nothing, pid)
            End Try
            Return outFile
        End Function
        Private Shared Sub ThrowIfWordLost(ex As Exception)
            Dim ce As COMException = TryCast(ex, COMException)
            If ce Is Nothing Then Return
            Select Case CUInt(ce.ErrorCode And &HFFFFFFFFL)
                Case &H800706BAUI, &H800706BEUI, &H80010108UI, &H80010007UI, &H800706BFUI
                    Throw New HostException("Word đã bị đóng giữa chừng (tiến trình Word bị dừng hoặc mất kết nối)." & vbCrLf & "File gốc không bị thay đổi, hãy thử lại.")
            End Select
        End Sub

        ''' <summary>File đang mở ở Word khác thì Word sẽ mở chế độ chỉ đọc mà không báo lỗi (đã đo), nên phải chặn trước khi export/import.</summary>
        Private Shared Sub CheckNotOpenElsewhere(path As String)
            Try
                Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)
                End Using
            Catch ex As IOException
                Throw New HostException("File đang được mở ở chương trình khác (thường là Word). Hãy đóng file rồi thử lại.")
            End Try
        End Sub

        Private Shared Sub CloseWord(w As Object, docs As Object, doc As Object, proj As Object, comps As Object, pid As Integer)
            Try
                If doc IsNot Nothing Then doc.Close(0)
            Catch
            End Try
            ExcelHost.ReleaseCom(comps)
            ExcelHost.ReleaseCom(proj)
            ExcelHost.ReleaseCom(doc)
            ExcelHost.ReleaseCom(docs)
            Try
                If w IsNot Nothing Then w.Quit(0)
            Catch
            End Try
            ExcelHost.ReleaseCom(w)

            GC.Collect()
            GC.WaitForPendingFinalizers()
            GC.Collect()

            Dim started As DateTime = CancelSource.StartOf(pid)
            CancelSource.UnregisterPid(pid)
            ' Chỉ đụng tới đúng tiến trình Word do tool tạo (Word thoát chậm khoảng 2,6 giây sau Quit, đã đo); kiểm tên và giờ bắt đầu, phòng PID bị dùng lại
            If pid > 0 Then
                Try
                    Dim p As Process = Process.GetProcessById(pid)
                    If CancelSource.IsSame(p, "WINWORD", started) AndAlso Not p.WaitForExit(8000) Then
                        Core.AppData.Log("WINWORD.EXE (PID " & pid & ") did not exit by itself, forced close")
                        CancelSource.KillIfSame(p, "WINWORD", started)
                    End If
                Catch
                End Try
            End If
        End Sub
    End Class

End Namespace
