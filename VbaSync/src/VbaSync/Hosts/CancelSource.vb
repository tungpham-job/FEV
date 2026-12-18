Namespace Hosts

    ''' <summary>
    ''' Yêu cầu hủy một tác vụ nền (Export, Import Excel, Compare). Luồng nền gán <see cref="Current"/> lúc bắt đầu; các host gọi
    ''' <see cref="Check"/> ở những điểm an toàn (giữa các component...) và đăng ký tiến trình Excel do VbaSync tạo để có thể dừng khi một lệnh COM chạy quá lâu.
    ''' </summary>
    Public NotInheritable Class CancelSource

        <ThreadStatic>
        Private Shared _current As CancelSource

        Private Class Tracked
            Public Pid As Integer
            Public Name As String
            Public Started As DateTime
        End Class

        Private ReadOnly _tracked As New List(Of Tracked)()
        Private ReadOnly _lock As New Object()
        Private _requested As Boolean

        ''' <summary>Nguồn hủy của tác vụ đang chạy trên luồng hiện tại (Nothing nếu không có).</summary>
        Public Shared Property Current As CancelSource
            Get
                Return _current
            End Get
            Set(value As CancelSource)
                _current = value
            End Set
        End Property

        Public ReadOnly Property Requested As Boolean
            Get
                SyncLock _lock
                    Return _requested
                End SyncLock
            End Get
        End Property

        Public Sub Cancel()
            SyncLock _lock
                _requested = True
            End SyncLock
        End Sub

        ''' <summary>Ném HostCancelException nếu tác vụ trên luồng này đã bị yêu cầu hủy.</summary>
        Public Shared Sub Check()
            Dim c As CancelSource = _current
            If c IsNot Nothing AndAlso c.Requested Then Throw New HostCancelException("Đã hủy")
        End Sub

        ''' <summary>Ghi nhận tiến trình Excel (hoặc BricsCAD) do VbaSync tạo (kèm giờ bắt đầu để không dừng nhầm tiến trình khác dùng lại PID).</summary>
        Public Shared Sub RegisterPid(pid As Integer, Optional processName As String = "EXCEL")
            Dim c As CancelSource = _current
            If c Is Nothing OrElse pid <= 0 Then Return
            Dim started As DateTime = DateTime.MinValue
            Try
                started = Process.GetProcessById(pid).StartTime
            Catch
                Return
            End Try
            SyncLock c._lock
                c._tracked.Add(New Tracked With {.Pid = pid, .Name = processName, .Started = started})
            End SyncLock
        End Sub

        ''' <summary>Giờ bắt đầu đã ghi nhận của tiến trình pid (MinValue nếu chưa đăng ký).</summary>
        Public Shared Function StartOf(pid As Integer) As DateTime
            Dim c As CancelSource = _current
            If c Is Nothing Then Return DateTime.MinValue
            SyncLock c._lock
                Dim t As Tracked = c._tracked.FirstOrDefault(Function(x) x.Pid = pid)
                Return If(t Is Nothing, DateTime.MinValue, t.Started)
            End SyncLock
        End Function

        ''' <summary>True nếu p đúng là tiến trình tên name, và (khi started có giá trị) đúng giờ bắt đầu đó: PID bị dùng lại thì không khớp.</summary>
        Public Shared Function IsSame(p As Process, name As String, started As DateTime) As Boolean
            Try
                If Not String.Equals(p.ProcessName, name, StringComparison.OrdinalIgnoreCase) Then Return False
                Return started = DateTime.MinValue OrElse p.StartTime = started
            Catch
                Return False
            End Try
        End Function

        ''' <summary>Dừng p chỉ khi đúng tiến trình đã ghi nhận (IsSame). Trả về True nếu đã dừng.</summary>
        Public Shared Function KillIfSame(p As Process, name As String, started As DateTime) As Boolean
            If Not IsSame(p, name, started) Then Return False
            p.Kill()
            Return True
        End Function

        Public Shared Sub UnregisterPid(pid As Integer)
            Dim c As CancelSource = _current
            If c Is Nothing Then Return
            SyncLock c._lock
                c._tracked.RemoveAll(Function(t) t.Pid = pid)
            End SyncLock
        End Sub

        ''' <summary>Dừng các tiến trình đã đăng ký (chỉ những tiến trình Excel/BricsCAD do VbaSync tạo). Gọi khi đã hủy mà lệnh COM vẫn chưa trả về.</summary>
        Public Function KillRegistered() As Integer
            Dim list As List(Of Tracked)
            SyncLock _lock
                list = New List(Of Tracked)(_tracked)
            End SyncLock
            Dim n As Integer = 0
            For Each t As Tracked In list
                Try
                    Dim p As Process = Process.GetProcessById(t.Pid)
                    If p.StartTime = t.Started AndAlso String.Equals(p.ProcessName, t.Name, StringComparison.OrdinalIgnoreCase) Then
                        p.Kill()
                        n += 1
                        Core.AppData.Log("Cancel: stopped " & t.Name & " (PID " & t.Pid & ") started by VbaSync")
                    End If
                Catch
                End Try
            Next
            Return n
        End Function

    End Class

End Namespace
