Imports System.IO
Imports System.Text
Imports System.Web.Script.Serialization

Namespace Core

    Public NotInheritable Class AppData
        Private Sub New()
        End Sub

        Private Shared ReadOnly _lock As New Object()

        Public Shared ReadOnly Property Dir As String
            Get
                Dim d As String = IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VbaSync")
                Directory.CreateDirectory(d)
                Return d
            End Get
        End Property

        Public Shared ReadOnly Property LogPath As String
            Get
                Return IO.Path.Combine(Dir, "vbasync.log")
            End Get
        End Property

        Public Shared Sub Log(message As String)
            Try
                SyncLock _lock
                    File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") & "  " & message & vbCrLf,
                                       New UTF8Encoding(False))
                End SyncLock
            Catch
                ' Không để lỗi ghi log làm hỏng thao tác chính
            End Try
        End Sub

        ''' <summary>Xóa các dòng log cũ hơn số ngày giữ lại. Dòng không có mốc thời gian (phần tiếp của lỗi nhiều dòng) đi theo dòng đứng trước nó. Lỗi thì giữ nguyên file.</summary>
        Public Shared Sub PurgeLog(keepDays As Integer)
            Try
                SyncLock _lock
                    If Not File.Exists(LogPath) Then Return
                    Dim cutoff As DateTime = DateTime.Now.AddDays(-keepDays)
                    Dim lines As String() = File.ReadAllLines(LogPath, Encoding.UTF8)
                    Dim keep As New List(Of String)(lines.Length)
                    Dim keeping As Boolean = True
                    For Each ln As String In lines
                        Dim stamp As DateTime
                        If ln.Length >= 19 AndAlso DateTime.TryParseExact(ln.Substring(0, 19), "yyyy-MM-dd HH:mm:ss",
                                Globalization.CultureInfo.InvariantCulture, Globalization.DateTimeStyles.None, stamp) Then
                            keeping = stamp >= cutoff
                        End If
                        If keeping Then keep.Add(ln)
                    Next
                    If keep.Count < lines.Length Then File.WriteAllLines(LogPath, keep, New UTF8Encoding(False))
                End SyncLock
            Catch
                ' Dọn log lỗi thì để nguyên file
            End Try
        End Sub
    End Class

    Public Class RecentPair
        Public Property File As String
        Public Property Dir As String
    End Class

    Public Class RecentList
        Private Shared ReadOnly Property MaxItems As Integer
            Get
                Return AppSettings.Current.RecentKeep
            End Get
        End Property

        Public Property Pairs As New List(Of RecentPair)

        Private _fileName As String = "recent.json"

        Private ReadOnly Property FilePath As String
            Get
                Return IO.Path.Combine(AppData.Dir, _fileName)
            End Get
        End Property

        ''' <summary>Mỗi chế độ (Excel, CAD) có danh sách gần đây riêng: recent.json và recent_cad.json.</summary>
        Public Shared Function Load(Optional fileName As String = "recent.json") As RecentList
            Try
                Dim path As String = IO.Path.Combine(AppData.Dir, fileName)
                If File.Exists(path) Then
                    Dim r As RecentList = New JavaScriptSerializer().Deserialize(Of RecentList)(File.ReadAllText(path, Encoding.UTF8))
                    If r IsNot Nothing AndAlso r.Pairs IsNot Nothing Then
                        r._fileName = fileName
                        If r.Pairs.Count > MaxItems Then r.Pairs.RemoveRange(MaxItems, r.Pairs.Count - MaxItems)
                        Return r
                    End If
                End If
            Catch ex As Exception
                AppData.Log("Could not read " & fileName & ": " & ex.Message)
            End Try
            Return New RecentList() With {._fileName = fileName}
        End Function
        Public Sub Save()
            Try
                AtomicFile.WriteAllText(FilePath, New JavaScriptSerializer().Serialize(Me), New UTF8Encoding(False))
            Catch ex As Exception
                AppData.Log("Could not write " & _fileName & ": " & ex.Message)
            End Try
        End Sub

        Public Sub Add(file As String, dir As String)
            Pairs.RemoveAll(Function(p) String.Equals(p.File, file, StringComparison.OrdinalIgnoreCase))
            Pairs.Insert(0, New RecentPair With {.File = file, .Dir = dir})
            If Pairs.Count > MaxItems Then Pairs.RemoveRange(MaxItems, Pairs.Count - MaxItems)
            Save()
        End Sub

        ''' <summary>Dùng cho tab Compare: mỗi mục là một cặp (File = A, Dir = B), trùng cả hai bên thì đẩy lên đầu.</summary>
        Public Sub AddPair(a As String, b As String)
            Pairs.RemoveAll(Function(p) SamePair(p, a, b))
            Pairs.Insert(0, New RecentPair With {.File = a, .Dir = b})
            If Pairs.Count > MaxItems Then Pairs.RemoveRange(MaxItems, Pairs.Count - MaxItems)
            Save()
        End Sub

        Public Sub RemovePair(a As String, b As String)
            If Pairs.RemoveAll(Function(p) SamePair(p, a, b)) > 0 Then Save()
        End Sub

        ''' <summary>Bỏ các mục không phải cặp (Dir rỗng), ví dụ mục lẻ do bản cũ ghi từng file.</summary>
        Public Sub RemoveSingles()
            If Pairs.RemoveAll(Function(p) String.IsNullOrEmpty(p.Dir)) > 0 Then Save()
        End Sub

        Private Shared Function SamePair(p As RecentPair, a As String, b As String) As Boolean
            Return String.Equals(p.File, a, StringComparison.OrdinalIgnoreCase) AndAlso String.Equals(p.Dir, b, StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary>Lần ghi gần nhất của danh sách, dùng để biết đang làm việc với Excel hay CAD gần đây hơn.</summary>
        Public Function LastWriteUtc() As DateTime
            Try
                Return If(File.Exists(FilePath), File.GetLastWriteTimeUtc(FilePath), DateTime.MinValue)
            Catch
                Return DateTime.MinValue
            End Try
        End Function

        ''' <summary>Quên một file khỏi danh sách gần đây (chỉ xóa mục nhớ, không đụng file thật).</summary>
        Public Sub RemoveFile(file As String)
            If Pairs.RemoveAll(Function(p) String.Equals(p.File, file, StringComparison.OrdinalIgnoreCase)) > 0 Then Save()
        End Sub

        ''' <summary>Quên một thư mục code: bỏ mọi cặp file + thư mục dùng thư mục đó.</summary>
        Public Sub RemoveDir(dir As String)
            If Pairs.RemoveAll(Function(p) String.Equals(p.Dir, dir, StringComparison.OrdinalIgnoreCase)) > 0 Then Save()
        End Sub

        Public Function FindByFile(file As String) As RecentPair
            Return Pairs.FirstOrDefault(Function(p) String.Equals(p.File, file, StringComparison.OrdinalIgnoreCase))
        End Function
    End Class

End Namespace
