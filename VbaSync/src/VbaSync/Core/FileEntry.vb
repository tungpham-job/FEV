Imports System.Drawing

Namespace Core

    Public Enum FileStatus
        Unchanged
        Modified
        NewFile
        Conflict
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
        ''' <summary>Dòng giao diện của một UserForm (đọc từ .frx): tên file .frm tương ứng; rỗng với dòng thường. Dòng này chỉ để xem, không tick được.</summary>
        Public Property LayoutOf As String = ""

        Public ReadOnly Property IsLayout As Boolean
            Get
                Return LayoutOf.Length > 0
            End Get
        End Property

        ''' <summary>Tên hiển thị của dòng giao diện, ví dụ "fr_SetType [Giao diện]".</summary>
        Public Shared Function LayoutName(frmFile As String) As String
            Return IO.Path.GetFileNameWithoutExtension(frmFile) & " [" & Loc.T("Giao diện") & "]"
        End Function

        ''' <summary>Tên loại của dòng giao diện (dùng chung cho Sync và Compare).</summary>
        Public Const LayoutTypeName As String = "Giao diện (.frx)"
    End Class

    Public NotInheritable Class StatusStyle
        Public ReadOnly Text As String
        Public ReadOnly Fore As Color
        Public ReadOnly Back As Color

        Private Sub New(text As String, fore As String, back As String, foreDark As String, backDark As String)
            Me.Text = Loc.T(text)
            Dim dark As Boolean = AppSettings.Current.IsDark
            Me.Fore = ColorTranslator.FromHtml(If(dark, foreDark, fore))
            Me.Back = ColorTranslator.FromHtml(If(dark, backDark, back))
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

        Private Shared ReadOnly Unchanged As New StatusStyle("Không đổi", "#4B5563", "#EEF0F3", "#9AA7A4", "#2A3234")
        Private Shared ReadOnly Modified As New StatusStyle("Đã sửa", "#A86200", "#FFE9B8", "#FFB224", "#4F3A0C")
        Private Shared ReadOnly NewFile As New StatusStyle("Mới", "#14653C", "#DDF3E6", "#6FD68A", "#1D4A2B")
        Private Shared ReadOnly Conflict As New StatusStyle("Xung đột", "#A1131F", "#FDE3E5", "#FF9AA2", "#4A2428")
        Private Shared ReadOnly Deleted As New StatusStyle("Đã xóa", "#6B7280", "#E5E7EB", "#8A9794", "#2A3234")
        Private Shared ReadOnly NeedExport As New StatusStyle("Cần export lại", "#5B2A86", "#EFE6FA", "#D2A8FF", "#3A2A55")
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
