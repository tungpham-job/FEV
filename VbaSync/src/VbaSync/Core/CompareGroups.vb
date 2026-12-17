Namespace Core

    ' Sáu nhóm lớn dùng chung cho Excel và Word: Code, Giao diện form, Nội dung, Định dạng và bố cục, Đối tượng, Khác.
    ' Chỉ để hiển thị (hộp thoại Tùy chọn, dòng tóm tắt, cột Nhóm của danh sách); TypeName của từng mục và các tùy chọn lưu trong settings.json không đổi.
    Public NotInheritable Class CompareGroups
        Public Const Code As String = "Code"
        Public Const Layout As String = "Giao diện form"
        Public Const Content As String = "Nội dung"
        Public Const Format As String = "Định dạng và bố cục"
        Public Const Objects As String = "Đối tượng"
        Public Const Other As String = "Khác"

        ' Nhóm của một mục kết quả theo TypeName (mục không nhận ra là component code: Module, Class, UserForm, Document)
        Public Shared Function GroupOf(typeName As String) As String
            Select Case typeName
                Case XlsxReader.CellsType, XlsxReader.SheetsType, XlsxReader.NamesType, DocxReader.TextType, DocxReader.NoteType
                    Return Content
                Case XlsxReader.FormatType, DocxReader.FormatType, DocxReader.AuxType
                    Return Format
                Case XlsxReader.ObjectsType, DocxReader.ObjectType
                    Return Objects
                Case XlsxReader.OtherType
                    Return Other
                Case FileEntry.LayoutTypeName
                    Return Layout
                Case Else
                    Return Code
            End Select
        End Function

        ' Thứ tự nhóm trong danh sách kết quả
        Public Shared Function Rank(group As String) As Integer
            Select Case group
                Case Code : Return 0
                Case Layout : Return 1
                Case Content : Return 2
                Case Format : Return 3
                Case Objects : Return 4
                Case Other : Return 5
                Case Else : Return 9
            End Select
        End Function
    End Class

End Namespace