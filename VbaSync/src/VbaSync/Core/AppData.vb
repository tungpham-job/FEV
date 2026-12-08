Imports System.IO
Imports System.Text
Imports System.Web.Script.Serialization

Namespace Core

    ''' <summary>Thư mục dữ liệu của app (%APPDATA%\VbaSync), log, danh sách gần đây.</summary>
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
    End Class

    Public Class RecentPair
        Public Property File As String
        Public Property Dir As String
    End Class

    ''' <summary>Danh sách gần đây: nhớ cặp file VBA và thư mục code.</summary>
    Public Class RecentList
        Private Const MaxItems As Integer = 10

        Public Property Pairs As New List(Of RecentPair)

        Private Shared ReadOnly Property FilePath As String
            Get
                Return IO.Path.Combine(AppData.Dir, "recent.json")
            End Get
        End Property

        Public Shared Function Load() As RecentList
            Try
                If File.Exists(FilePath) Then
                    Dim r As RecentList = New JavaScriptSerializer().Deserialize(Of RecentList)(File.ReadAllText(FilePath, Encoding.UTF8))
                    If r IsNot Nothing AndAlso r.Pairs IsNot Nothing Then Return r
                End If
            Catch ex As Exception
                AppData.Log("Không đọc được recent.json: " & ex.Message)
            End Try
            Return New RecentList()
        End Function

        Public Sub Save()
            Try
                File.WriteAllText(FilePath, New JavaScriptSerializer().Serialize(Me), New UTF8Encoding(False))
            Catch ex As Exception
                AppData.Log("Không ghi được recent.json: " & ex.Message)
            End Try
        End Sub

        Public Sub Add(file As String, dir As String)
            Pairs.RemoveAll(Function(p) String.Equals(p.File, file, StringComparison.OrdinalIgnoreCase))
            Pairs.Insert(0, New RecentPair With {.File = file, .Dir = dir})
            If Pairs.Count > MaxItems Then Pairs.RemoveRange(MaxItems, Pairs.Count - MaxItems)
            Save()
        End Sub

        Public Function FindByFile(file As String) As RecentPair
            Return Pairs.FirstOrDefault(Function(p) String.Equals(p.File, file, StringComparison.OrdinalIgnoreCase))
        End Function
    End Class

End Namespace
