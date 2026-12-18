Imports System.IO
Imports System.Text
Imports System.Web.Script.Serialization

Namespace Core

    Public Class ManifestEntry
        Public Property Name As String
        Public Property TypeName As String
        Public Property File As String
        Public Property Sha256 As String
        Public Property Lines As Integer
    End Class

    ''' <summary>Manifest JSON trong thư mục code: ghi lại trạng thái lúc export/import gần nhất.</summary>
    Public Class Manifest
        Public Const FileName As String = ".vbasync.json"

        Public Property Version As Integer = 1
        Public Property Host As String = "Excel"
        Public Property SourceFile As String = ""
        Public Property ExportedAt As String = ""
        Public Property Entries As New List(Of ManifestEntry)

        Public Function Find(fileName As String) As ManifestEntry
            Return Entries.FirstOrDefault(Function(e) String.Equals(e.File, fileName, StringComparison.OrdinalIgnoreCase))
        End Function

        Public Shared Function PathIn(dir As String) As String
            Return IO.Path.Combine(dir, FileName)
        End Function

        Public Shared Function Load(dir As String) As Manifest
            Dim p As String = Nothing
            Try
                p = PathIn(dir)
                If String.IsNullOrEmpty(dir) OrElse Not IO.File.Exists(p) Then Return Nothing
                Return New JavaScriptSerializer().Deserialize(Of Manifest)(IO.File.ReadAllText(p, Encoding.UTF8))
            Catch ex As Exception
                AppData.Log("Could not read manifest: " & ex.Message)
                If p IsNot Nothing Then AtomicFile.KeepCorrupt(p)
                Return Nothing
            End Try
        End Function

        Public Sub Save(dir As String)
            Dim json As String = Indent(New JavaScriptSerializer().Serialize(Me))
            AtomicFile.WriteAllText(PathIn(dir), json, New UTF8Encoding(False))
        End Sub

        Private Shared Function Indent(json As String) As String
            Dim sb As New StringBuilder()
            Dim level As Integer = 0
            Dim inStr As Boolean = False
            Dim i As Integer = 0
            While i < json.Length
                Dim c As Char = json(i)
                If inStr Then
                    sb.Append(c)
                    If c = "\"c AndAlso i + 1 < json.Length Then
                        i += 1
                        sb.Append(json(i))
                    ElseIf c = """"c Then
                        inStr = False
                    End If
                Else
                    Select Case c
                        Case """"c
                            inStr = True : sb.Append(c)
                        Case "{"c, "["c
                            If i + 1 < json.Length AndAlso (json(i + 1) = "}"c OrElse json(i + 1) = "]"c) Then
                                sb.Append(c).Append(json(i + 1))
                                i += 1
                            Else
                                level += 1
                                sb.Append(c).Append(vbLf).Append(New String(" "c, level * 2))
                            End If
                        Case "}"c, "]"c
                            level -= 1
                            sb.Append(vbLf).Append(New String(" "c, level * 2)).Append(c)
                        Case ","c
                            sb.Append(c).Append(vbLf).Append(New String(" "c, level * 2))
                        Case ":"c
                            sb.Append(": ")
                        Case Else
                            sb.Append(c)
                    End Select
                End If
                i += 1
            End While
            Return sb.ToString() & vbLf
        End Function
    End Class

End Namespace
