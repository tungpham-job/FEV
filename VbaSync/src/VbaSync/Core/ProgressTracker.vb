Imports System.Text.RegularExpressions

Namespace Core

    ''' <summary>
    ''' Gom các thông báo tiến trình (chuỗi tiếng Việt do ExcelHost/CadHost/CompareService gửi) thành danh sách bước có trọng số và phần trăm.
    ''' Gọi từ luồng giao diện. Phần trăm là ước lượng theo trọng số các bước; riêng bước đọc/import component tính theo số lượng i/n.
    ''' </summary>
    Public NotInheritable Class ProgressTracker

        Public Enum StepState
            Waiting = 0
            Running = 1
            Done = 2
        End Enum

        Public NotInheritable Class StepInfo
            Public Key As String
            Public Label As String
            Public Weight As Integer
            Public State As StepState = StepState.Waiting
            ''' <summary>Chi tiết đang chạy của bước (ví dụ "3/5 · fr_Input").</summary>
            Public Detail As String = ""
            ''' <summary>Tỉ lệ hoàn thành bên trong bước, 0..1.</summary>
            Public Fraction As Double
        End Class

        Public ReadOnly Property Title As String
        Public ReadOnly Property Steps As New List(Of StepInfo)()
        Private _cur As Integer = -1
        Private _wbPhase As Boolean

        Public Event Changed As EventHandler

        Private Sub New(title As String)
            _Title = title
        End Sub

        Private Sub AddStep(key As String, label As String, weight As Integer)
            Steps.Add(New StepInfo With {.Key = key, .Label = label, .Weight = weight})
        End Sub

        Public Shared Function ForExport(cad As Boolean, Optional word As Boolean = False) As ProgressTracker
            Dim t As New ProgressTracker("Đang export")
            t.AddStep("open", If(cad, "Mở BricsCAD và nạp project", If(word, "Mở Word và file", "Mở Excel và file")), 15)
            t.AddStep("work", "Export component", 75)
            t.AddStep("close", If(cad, "Đóng BricsCAD", If(word, "Đóng Word", "Đóng Excel")), 10)
            t.Begin()
            Return t
        End Function

        Public Shared Function ForImport(cad As Boolean, withBackup As Boolean, Optional word As Boolean = False) As ProgressTracker
            Dim t As New ProgressTracker("Đang import")
            If withBackup Then t.AddStep("backup", "Backup file", 10)
            t.AddStep("open", If(cad, "Mở BricsCAD và nạp project", If(word, "Mở Word, mở bản sao tạm", "Mở Excel, mở bản sao tạm")), 15)
            t.AddStep("work", "Import component", 50)
            t.AddStep("compile", "Compile VBA", 15)
            t.AddStep("save", "Lưu và đóng", 10)
            t.Begin()
            Return t
        End Function

        ''' <summary>Nothing nếu không có bước nào đáng hiện (so sánh thư mục hoặc file text: rất nhanh, không có tiến trình).</summary>
        Public Shared Function ForCompare(fileA As String, fileB As String, Optional opts As CompareOptions = Nothing) As ProgressTracker
            Dim plan As Boolean() = CompareService.ProgressPlan(fileA, fileB, opts)
            If plan Is Nothing Then Return Nothing
            Dim t As New ProgressTracker("Đang so sánh")
            Dim wA As Integer = If(plan(2), 35, 50)
            If plan(0) Then t.AddStep("A", "File A · code VBA", wA)
            If plan(1) Then t.AddStep("B", "File B · code VBA", wA)
            If plan(2) Then t.AddStep("wb", If(WordFiles.IsCompareWord(fileA), "Nội dung văn bản A, B", "Nội dung workbook A, B"), 30)
            If t.Steps.Count = 0 Then Return Nothing
            t.Begin()
            Return t
        End Function

        Private Sub Begin()
            _cur = 0
            Steps(0).State = StepState.Running
        End Sub

        Private Function IndexOf(ParamArray keys As String()) As Integer
            For Each k As String In keys
                For i As Integer = 0 To Steps.Count - 1
                    If Steps(i).Key = k Then Return i
                Next
            Next
            Return -1
        End Function

        Private Sub Advance(idx As Integer)
            If idx < 0 OrElse idx < _cur Then Return
            For i As Integer = _cur To idx - 1
                Steps(i).State = StepState.Done
                Steps(i).Fraction = 1
                Steps(i).Detail = ""
            Next
            _cur = idx
            If Steps(idx).State = StepState.Waiting Then Steps(idx).State = StepState.Running
        End Sub

        Private Shared ReadOnly WorkRx As New Regex("^Đang (?:export|import) (?<n>.+) \((?<i>\d+)/(?<c>\d+)\)$", RegexOptions.Compiled)
        Private Shared ReadOnly SideRx As New Regex("^(?<s>[AB]) · (?<m>.*)$", RegexOptions.Compiled Or RegexOptions.Singleline)

        ''' <summary>Nhận một thông báo tiến trình và cập nhật bước hiện tại.</summary>
        Public Sub Feed(msg As String)
            If String.IsNullOrEmpty(msg) OrElse _cur < 0 Then Return
            Dim side As String = ""
            Dim m As Match = SideRx.Match(msg)
            If m.Success Then
                side = m.Groups("s").Value
                msg = m.Groups("m").Value
            End If

            Dim idx As Integer = -1
            Dim detail As String = msg
            Dim frac As Double = -1

            Dim w As Match = WorkRx.Match(msg)
            If msg.StartsWith("Đang đọc nội dung workbook", StringComparison.Ordinal) Then
                _wbPhase = True
                idx = IndexOf("wb")
                detail = ""
            ElseIf Steps.Count > 0 AndAlso (Steps(0).Key = "A" OrElse Steps(0).Key = "B" OrElse IndexOf("wb") >= 0) Then
                ' So sánh: thông báo có tiền tố bên A/B; sau thông báo "đọc nội dung workbook" thì thuộc bước workbook
                If _wbPhase Then
                    idx = IndexOf("wb")
                    detail = If(side.Length > 0, side & " · ", "") & msg
                ElseIf side.Length > 0 Then
                    idx = IndexOf(side)
                    If w.Success Then
                        detail = w.Groups("i").Value & "/" & w.Groups("c").Value & " · " & w.Groups("n").Value
                        frac = (CInt(w.Groups("i").Value) - 1) / Math.Max(1, CInt(w.Groups("c").Value))
                    End If
                End If
            Else
                If msg.StartsWith("Đang backup", StringComparison.Ordinal) Then
                    idx = IndexOf("backup")
                    detail = ""
                ElseIf w.Success Then
                    idx = IndexOf("work")
                    detail = w.Groups("i").Value & "/" & w.Groups("c").Value & " · " & w.Groups("n").Value
                    frac = (CInt(w.Groups("i").Value) - 1) / Math.Max(1, CInt(w.Groups("c").Value))
                ElseIf msg.StartsWith("Đang compile", StringComparison.Ordinal) Then
                    idx = IndexOf("compile")
                    detail = ""
                ElseIf msg.StartsWith("Đang lưu", StringComparison.Ordinal) Then
                    idx = IndexOf("save", "close")
                    detail = ""
                ElseIf msg.StartsWith("Đang đóng", StringComparison.Ordinal) Then
                    idx = IndexOf("close", "save")
                    detail = ""
                Else
                    ' Mở Excel/BricsCAD, nạp project, chờ mật khẩu...
                    idx = IndexOf("open")
                    ' Các thông báo mở thông thường đã nằm trong tên bước, chỉ giữ thông báo chờ (mật khẩu, khởi động BricsCAD)
                    If Not (msg.StartsWith("Đang đợi", StringComparison.Ordinal) OrElse msg.Contains("mật khẩu") OrElse msg.Contains("khóa")) Then detail = ""
                End If
            End If

            If idx < 0 OrElse idx < _cur Then Return
            Advance(idx)
            Dim st As StepInfo = Steps(idx)
            st.Detail = detail
            If frac >= 0 Then st.Fraction = frac
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        ''' <summary>Tất cả bước xong (gọi khi tác vụ kết thúc).</summary>
        Public Sub Complete()
            For Each s As StepInfo In Steps
                s.State = StepState.Done
                s.Fraction = 1
                s.Detail = ""
            Next
            _cur = Steps.Count - 1
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Public Function Percent() As Integer
            Dim total As Integer = 0
            Dim got As Double = 0
            For Each s As StepInfo In Steps
                total += s.Weight
                Select Case s.State
                    Case StepState.Done : got += s.Weight
                    Case StepState.Running : got += s.Weight * Math.Max(0, Math.Min(0.99, s.Fraction))
                End Select
            Next
            If total = 0 Then Return 0
            Return CInt(Math.Floor(100 * got / total))
        End Function

    End Class

End Namespace
