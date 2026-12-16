Imports System.IO

Namespace Core

    ''' <summary>Nhận diện file Word: Sync nhận .docm và .dotm có macro; Compare nhận thêm .doc. Không nhận .docx/.dotx (không có macro), file tạm ~$ và mẫu toàn cục Normal.dotm.</summary>
    Public Module WordFiles

        ''' <summary>Đuôi .docm hoặc .dotm, kể cả file bị từ chối bởi Reject.</summary>
        Public Function HasWordMacroExt(path As String) As Boolean
            Dim e As String = IO.Path.GetExtension(path).ToLowerInvariant()
            Return e = ".docm" OrElse e = ".dotm"
        End Function

        ''' <summary>File Word dùng được cho Sync: đuôi .docm/.dotm và không bị từ chối.</summary>
        Public Function IsWordVba(path As String) As Boolean
            Dim t As String = "", s As String = ""
            Return HasWordMacroExt(path) AndAlso Not Reject(path, t, s)
        End Function

        ''' <summary>File tạm ~$ của Word hoặc mẫu toàn cục Normal.dotm: không nhận ở cả Sync và Compare.</summary>
        Private Function IsTempOrGlobal(path As String, ByRef title As String, ByRef subtitle As String) As Boolean
            Dim name As String = IO.Path.GetFileName(path)
            Dim e As String = IO.Path.GetExtension(path).ToLowerInvariant()
            If name.StartsWith("~$", StringComparison.Ordinal) AndAlso (e = ".docm" OrElse e = ".dotm" OrElse e = ".docx" OrElse e = ".doc" OrElse e = ".dotx") Then
                title = "Đây là file tạm của Word" : subtitle = "Có người đang mở file này, hãy kéo file gốc"
                Return True
            End If
            If String.Equals(name, "Normal.dotm", StringComparison.OrdinalIgnoreCase) Then
                title = "Normal.dotm là mẫu toàn cục" : subtitle = "Chưa hỗ trợ, hãy chép sang file khác"
                Return True
            End If
            Return False
        End Function

        ''' <summary>File Word dùng được cho tab Compare: .docm, .dotm và .doc (Word mở chỉ đọc để đọc code), trừ file tạm và Normal.dotm.</summary>
        Public Function IsCompareWord(path As String) As Boolean
            Dim e As String = IO.Path.GetExtension(path).ToLowerInvariant()
            Dim t As String = "", s As String = ""
            Return (e = ".docm" OrElse e = ".dotm" OrElse e = ".doc") AndAlso Not IsTempOrGlobal(path, t, s)
        End Function

        ''' <summary>File thuộc họ Word nhưng Compare không nhận: trả về True kèm lý do (chưa dịch). .docx/.dotx chưa so được vì chưa có phần so nội dung văn bản.</summary>
        Public Function CompareReject(path As String, ByRef title As String, ByRef subtitle As String) As Boolean
            If IsTempOrGlobal(path, title, subtitle) Then Return True
            Dim e As String = IO.Path.GetExtension(path).ToLowerInvariant()
            If e = ".docx" OrElse e = ".dotx" Then
                title = If(e = ".docx", "Chưa hỗ trợ file .docx", "Chưa hỗ trợ file .dotx") : subtitle = "File này không có macro để so"
                Return True
            End If
            Return False
        End Function

        ''' <summary>File thuộc họ Word nhưng Sync không nhận: trả về True kèm lý do (tiêu đề và dòng phụ, chưa dịch).</summary>
        Public Function Reject(path As String, ByRef title As String, ByRef subtitle As String) As Boolean
            If IsTempOrGlobal(path, title, subtitle) Then Return True
            Dim e As String = IO.Path.GetExtension(path).ToLowerInvariant()
            If e = ".docx" OrElse e = ".dotx" Then
                title = If(e = ".docx", "File .docx không chứa macro", "File .dotx không chứa macro") : subtitle = "Chỉ nhận .xlsm · .xlam · .docm · .dotm · .dvb"
                Return True
            End If
            If e = ".doc" Then
                title = "Chưa hỗ trợ file .doc" : subtitle = "Hãy lưu thành .docm rồi kéo lại"
                Return True
            End If
            Return False
        End Function
    End Module
End Namespace