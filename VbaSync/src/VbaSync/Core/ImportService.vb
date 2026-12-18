Imports System.IO
Imports System.Text
Imports VbaSync.Hosts

Namespace Core

    Public NotInheritable Class ImportService
        Private Sub New()
        End Sub

        Public Class Plan
            Public Property Dir As String
            Public Property Items As New List(Of ImportItem)
            ''' <summary>File đã xóa trong thư mục code nên không import.</summary>
            Public Property Skipped As New List(Of String)
            ''' <summary>File có ký tự không lưu được trong CP932, kèm các ký tự đó.</summary>
            Public Property Lossy As New List(Of String)
            ''' <summary>Lỗi phải sửa trước khi import (tên file không hợp lệ, tên không khớp Attribute VB_Name).</summary>
            Public Property Problems As New List(Of String)
            ''' <summary>Nội dung đã đọc lúc Prepare (hash, số dòng, bản "Cũ" CP932) để manifest khớp đúng thứ được import dù file sửa sau đó.</summary>
            Friend ReadOnly Prepared As New Dictionary(Of String, PreparedFile)(StringComparer.OrdinalIgnoreCase)
        End Class

        Friend Class PreparedFile
            Public Sha256 As String
            Public Lines As Integer
            Public Snapshot As Byte()
        End Class

        Private Shared ReadOnly NamePattern As New System.Text.RegularExpressions.Regex("^\p{L}[\p{L}\p{Nd}_]{0,30}$")
        Private Shared ReadOnly VbNamePattern As New System.Text.RegularExpressions.Regex(
            "^Attribute VB_Name\s*=\s*""([^""]*)""", System.Text.RegularExpressions.RegexOptions.Multiline)

        ''' <summary>Tên Excel từ chối khi đặt cho component (đo bằng Excel thật ở chặng 4; không gồm Error, Property, Class, Step, Name, Time, Object, Application, Err vì Excel nhận). So không phân biệt hoa-thường.</summary>
        Private Shared ReadOnly ReservedNames As New HashSet(Of String)(
            {"Option", "Dim", "Sub", "Function", "End", "If", "Then", "Else", "For", "Next", "While", "Do", "Loop", "Select", "Case", "Let", "Set", "Get",
             "Type", "Enum", "Const", "Static", "Public", "Private", "Friend", "New", "Nothing", "Null", "Empty", "True", "False", "Not", "And", "Or", "Xor",
             "Mod", "Is", "Like", "With", "Call", "ByVal", "ByRef", "As", "To", "In", "Goto", "Exit", "On", "Resume", "Stop", "Print", "Input", "Open",
             "Close", "Date", "String", "Integer", "Long", "Double", "Single", "Boolean", "Variant", "Byte", "Currency", "VBA", "Excel", "Me", "Rem"},
            StringComparer.OrdinalIgnoreCase)

        ''' <summary>Excel chỉ báo lỗi chung chung khi tên sai, nên kiểm tra trước để nói rõ nguyên nhân.</summary>
        Private Shared Sub CheckName(plan As Plan, fileName As String, baseName As String, text As String, isDocument As Boolean)
            If Not NamePattern.IsMatch(baseName) Then
                plan.Problems.Add(fileName & ": tên không hợp lệ làm tên component VBA (phải bắt đầu bằng chữ, chỉ gồm chữ, số, dấu _, tối đa 31 ký tự; " &
                                  "không có khoảng trắng hay dấu -). Nếu đây là bản sao file (kiểu ""- コピー""), hãy đổi tên hoặc xóa file")
                Return
            End If
            If isDocument Then Return
            If ReservedNames.Contains(baseName) Then
                plan.Problems.Add(fileName & ": """ & baseName & """ là từ khóa của VBA nên không dùng được làm tên component. Hãy đổi tên file (và dòng Attribute VB_Name) thành tên khác")
                Return
            End If
            If baseName.StartsWith("zzOld", StringComparison.OrdinalIgnoreCase) Then
                plan.Problems.Add(fileName & ": tên bắt đầu bằng ""zzOld"" bị VbaSync dùng tạm khi thay component, hãy đổi tên khác")
                Return
            End If
            Dim m As System.Text.RegularExpressions.Match = VbNamePattern.Match(text)
            If m.Success AndAlso Not String.Equals(m.Groups(1).Value, baseName, StringComparison.OrdinalIgnoreCase) Then
                plan.Problems.Add(fileName & ": tên file là """ & baseName & """ nhưng trong file ghi Attribute VB_Name = """ & m.Groups(1).Value &
                                  """. Hãy đổi tên file thành " & m.Groups(1).Value & Path.GetExtension(fileName) & " hoặc sửa dòng Attribute cho khớp")
            End If
        End Sub

        Private Shared ReadOnly Cp932Strict As Encoding = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback)
        Private Shared ReadOnly Cp932Lossy As Encoding = Encoding.GetEncoding(932, New EncoderReplacementFallback("?"), DecoderFallback.ReplacementFallback)

        Public Shared Function Prepare(dir As String, entries As IEnumerable(Of FileEntry), tempDir As String) As Plan
            Dim plan As New Plan With {.Dir = dir}
            Dim prepDir As String = Path.Combine(tempDir, "src")
            Directory.CreateDirectory(prepDir)
            Dim codeDir As String = ExportService.CodeDirOf(dir)

            For Each en As FileEntry In entries
                Dim p As String = Path.Combine(codeDir, en.Name)
                If en.Status = FileStatus.Deleted OrElse Not File.Exists(p) Then
                    plan.Skipped.Add(en.Name)
                    Continue For
                End If

                Dim text As String = Normalizer.DecodeText(File.ReadAllBytes(p))
                text = text.Replace(vbCrLf, vbLf).Replace(vbCr, vbLf).Replace(vbLf, vbCrLf)

                CheckName(plan, en.Name, Path.GetFileNameWithoutExtension(en.Name), text, en.TypeName = "Document")
                Dim bad As String = UnsupportedChars(text)
                If bad.Length > 0 Then plan.Lossy.Add(en.Name & ": " & bad)

                Dim item As New ImportItem With {
                    .Name = Path.GetFileNameWithoutExtension(en.Name), .TypeName = en.TypeName, .FileName = en.Name
                }
                Dim bytes As Byte() = Cp932Lossy.GetBytes(text)
                Dim norm As String = Normalizer.Normalize(Normalizer.DecodeText(File.ReadAllBytes(p)), String.Equals(Path.GetExtension(p), ".frm", StringComparison.OrdinalIgnoreCase))
                plan.Prepared(en.Name) = New PreparedFile With {.Sha256 = Normalizer.HashText(norm), .Lines = Normalizer.CountLines(norm), .Snapshot = bytes}
                If item.IsDocument Then
                    item.Body = StripHeader(Cp932Lossy.GetString(bytes)).TrimEnd(ControlChars.Cr, ControlChars.Lf)
                Else
                    item.PreparedPath = Path.Combine(prepDir, en.Name)
                    File.WriteAllBytes(item.PreparedPath, bytes)
                    Dim frx As String = Path.ChangeExtension(p, ".frx")
                    If String.Equals(Path.GetExtension(en.Name), ".frm", StringComparison.OrdinalIgnoreCase) AndAlso File.Exists(frx) Then
                        File.Copy(frx, Path.Combine(prepDir, Path.GetFileName(frx)), True)
                    End If
                End If
                plan.Items.Add(item)
            Next
            ' Hai file khác phần mở rộng nhưng trùng tên (Mod1.bas và mod1.cls): VBA coi là một tên
            For Each g In plan.Items.GroupBy(Function(i) i.Name, StringComparer.OrdinalIgnoreCase).Where(Function(x) x.Count() > 1)
                plan.Problems.Add(String.Join(", ", g.Select(Function(i) i.FileName)) & ": trùng tên component """ & g.Key & """ (VBA không phân biệt hoa-thường). Hãy đổi tên một file")
            Next
            Return plan
        End Function

        Private Shared Function UnsupportedChars(text As String) As String
            Dim found As New List(Of String)()
            Dim i As Integer = 0
            While i < text.Length AndAlso found.Count < 8
                Dim len As Integer = If(Char.IsHighSurrogate(text(i)) AndAlso i + 1 < text.Length, 2, 1)
                If AscW(text(i)) > 127 Then
                    Dim s As String = text.Substring(i, len)
                    Try
                        Cp932Strict.GetBytes(s)
                    Catch ex As EncoderFallbackException
                        If Not found.Contains(s) Then found.Add(s)
                    End Try
                End If
                i += len
            End While
            Return String.Join(" ", found)
        End Function

        ''' <summary>Bỏ phần header của .cls (VERSION, BEGIN...END, Attribute VB_) vì Document không import được.</summary>
        Private Shared Function StripHeader(text As String) As String
            Dim lines As String() = text.Split({vbCrLf}, StringSplitOptions.None)
            Dim i As Integer = 0
            If i < lines.Length AndAlso lines(i).StartsWith("VERSION ", StringComparison.Ordinal) Then i += 1
            If i < lines.Length AndAlso lines(i).Trim() = "BEGIN" Then
                While i < lines.Length AndAlso lines(i).Trim() <> "END"
                    i += 1
                End While
                i += 1
            End If
            While i < lines.Length AndAlso lines(i).StartsWith("Attribute VB_", StringComparison.Ordinal)
                i += 1
            End While
            Return String.Join(vbCrLf, lines.Skip(i))
        End Function

        ''' <summary>Ghi hash của các file đã import vào manifest để chúng trở về Không đổi.</summary>
        Public Shared Sub CommitManifest(plan As Plan)
            Dim m As Manifest = Manifest.Load(plan.Dir)
            If m Is Nothing Then m = New Manifest()
            Dim codeDir As String = ExportService.CodeDirOf(plan.Dir)

            For Each item As ImportItem In plan.Items
                Dim prep As PreparedFile = Nothing
                plan.Prepared.TryGetValue(item.FileName, prep)
                Dim text As String = If(prep Is Nothing, Normalizer.ReadNormalized(Path.Combine(codeDir, item.FileName)), Nothing)
                Dim e As ManifestEntry = m.Find(item.FileName)
                If e Is Nothing Then
                    e = New ManifestEntry With {.Name = item.Name, .TypeName = item.TypeName, .File = item.FileName}
                    m.Entries.Add(e)
                End If
                If prep IsNot Nothing Then
                    e.Sha256 = prep.Sha256
                    e.Lines = prep.Lines
                Else
                    e.Sha256 = Normalizer.HashText(text)
                    e.Lines = Normalizer.CountLines(text)
                End If

                ' Bản "Cũ" sau import: đúng như Excel sẽ chứa (CP932, ký tự không lưu được thành ?)
                Try
                    If prep IsNot Nothing Then
                        SnapshotStore.Put(plan.Dir, item.FileName, prep.Snapshot)
                    Else
                        Dim raw As String = Normalizer.DecodeText(File.ReadAllBytes(Path.Combine(codeDir, item.FileName)))
                        raw = raw.Replace(vbCrLf, vbLf).Replace(vbCr, vbLf).Replace(vbLf, vbCrLf)
                        SnapshotStore.Put(plan.Dir, item.FileName, Cp932Lossy.GetBytes(raw))
                    End If
                Catch ex As Exception
                    AppData.Log("Could not update the old snapshot of " & item.FileName & ": " & ex.Message)
                End Try
            Next
            m.Save(plan.Dir)
        End Sub
    End Class

End Namespace
