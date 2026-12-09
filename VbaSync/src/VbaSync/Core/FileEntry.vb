Imports System.Drawing

Namespace Core

    Public Enum FileStatus
        Unchanged
        Modified
        NewFile
        Conflict
        ' Giai đoạn 3 mới quyết định màu và cách hiển thị, giai đoạn 1 chưa dùng
        NeedExport
        ''' <summary>Có trong manifest nhưng file đã mất khỏi thư mục code.</summary>
        Deleted
    End Enum

    Public Class FileEntry
        Public Property Name As String
        Public Property TypeName As String
        Public Property Status As FileStatus
        Public Property ModifiedAt As String
        Public Property Lines As Integer
        Public Property Checked As Boolean
    End Class

    Public NotInheritable Class StatusStyle
        Public ReadOnly Text As String
        Public ReadOnly Fore As Color
        Public ReadOnly Back As Color

        Private Sub New(text As String, fore As String, back As String)
            Me.Text = text
            Me.Fore = ColorTranslator.FromHtml(fore)
            Me.Back = ColorTranslator.FromHtml(back)
        End Sub

        Public Shared Function [Of](status As FileStatus) As StatusStyle
            Select Case status
                Case FileStatus.Modified : Return Modified
                Case FileStatus.NewFile : Return NewFile
                Case FileStatus.Conflict : Return Conflict
                Case FileStatus.NeedExport : Return NeedExport
                Case FileStatus.Deleted : Return Deleted
                Case Else : Return Unchanged
            End Select
        End Function

        Private Shared ReadOnly Unchanged As New StatusStyle("Không đổi", "#4B5563", "#EEF0F3")
        Private Shared ReadOnly Modified As New StatusStyle("Đã sửa", "#8A4300", "#FDEFD9")
        Private Shared ReadOnly NewFile As New StatusStyle("Mới", "#0A4F96", "#E1EEFB")
        Private Shared ReadOnly Conflict As New StatusStyle("Xung đột", "#A1131F", "#FDE3E5")
        Private Shared ReadOnly Deleted As New StatusStyle("Đã xóa", "#6B7280", "#E5E7EB")
        ' Màu tạm, chờ quyết định ở giai đoạn 3
        Private Shared ReadOnly NeedExport As New StatusStyle("Cần export lại", "#5B2A86", "#EFE6FA")
    End Class

    Public NotInheritable Class SampleData
        Private Sub New()
        End Sub

        Public Shared Function Create() As List(Of FileEntry)
            Return New List(Of FileEntry) From {
                Row("H_ロボコピー.bas", "Module", FileStatus.Modified, "12:40", 214, True),
                Row("clsDb.cls", "Class", FileStatus.Modified, "12:38", 156, True),
                Row("Mod_New.bas", "Module", FileStatus.NewFile, "12:20", 42, False),
                Row("Mod_Chart.bas", "Module", FileStatus.Conflict, "12:35", 388, False),
                Row("frmMain.frm", "UserForm", FileStatus.Unchanged, "12:30", 97, False),
                Row("ThisWorkbook.cls", "Document", FileStatus.Unchanged, "12:30", 25, False),
                Row("Sheet1.cls", "Document", FileStatus.Unchanged, "12:30", 11, False)
            }
        End Function

        Private Shared Function Row(name As String, typeName As String, status As FileStatus,
                                    modifiedAt As String, lines As Integer, checked As Boolean) As FileEntry
            Return New FileEntry With {
                .Name = name, .TypeName = typeName, .Status = status,
                .ModifiedAt = modifiedAt, .Lines = lines, .Checked = checked
            }
        End Function
    End Class

End Namespace
