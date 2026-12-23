Imports DiffPlex
Imports DiffPlex.DiffBuilder
Imports DiffPlex.DiffBuilder.Model

Namespace Core

    Public Enum RowKind
        Same
        Modified
        Added
        Deleted
        Moved
    End Enum

    ''' <summary>Một đoạn chữ trong dòng; Changed là phần khác giữa hai bên (chỉ dùng cho dòng Modified).</summary>
    Public Class DiffSegment
        Public Property Text As String
        Public Property Changed As Boolean
    End Class

    ''' <summary>Một hàng đã canh thẳng của hai bên. Số dòng = 0 nghĩa là bên đó là dòng đệm.</summary>
    Public Class DiffRow
        Public Property Kind As RowKind
        Public Property OldNo As Integer
        Public Property NewNo As Integer
        Public Property OldText As String = ""
        Public Property NewText As String = ""
        Public Property OldSegs As List(Of DiffSegment)
        Public Property NewSegs As List(Of DiffSegment)
    End Class

    ''' <summary>Đoạn liên tiếp các hàng khác nhau, tính theo chỉ số hàng.</summary>
    Public Class DiffHunk
        Public Property First As Integer
        Public Property Last As Integer
    End Class

    ''' <summary>Các tùy chọn bỏ qua khác biệt không quan trọng khi so sánh.</summary>
    Public Class DiffOptions
        Public Property IgnoreSpace As Boolean
        Public Property IgnoreCase As Boolean
        Public Property IgnoreBlank As Boolean
        ''' <summary>Bỏ qua dòng chỉ có chú thích; kiểu chú thích theo loại file (CommentKind).</summary>
        Public Property IgnoreComment As Boolean
        Public Property CommentKind As CommentKind = CommentKind.None
        Public ReadOnly Property Any As Boolean
            Get
                Return IgnoreSpace OrElse IgnoreCase OrElse IgnoreBlank OrElse (IgnoreComment AndAlso CommentKind <> CommentKind.None)
            End Get
        End Property

        ''' <summary>Bản sao đặt kiểu chú thích theo tên file (đuôi file); tên không có đuôi nhận biết được thì không bỏ qua chú thích.</summary>
        Public Function ForFile(name As String) As DiffOptions
            Return New DiffOptions With {.IgnoreSpace = IgnoreSpace, .IgnoreCase = IgnoreCase, .IgnoreBlank = IgnoreBlank,
                                         .IgnoreComment = IgnoreComment, .CommentKind = CommentRules.KindOf(name)}
        End Function

        ''' <summary>Dòng nên bị bỏ qua hoàn toàn (dòng trống hoặc dòng chú thích khi tùy chọn tương ứng bật).</summary>
        Public Function SkipsLine(line As String) As Boolean
            If IgnoreBlank AndAlso line.Trim().Length = 0 Then Return True
            Return IgnoreComment AndAlso CommentRules.IsComment(line, CommentKind)
        End Function
    End Class

    Public Enum CommentKind
        None
        Vba
        Lisp
        Dcl
        Ini
        Sql
        Bat
        PowerShell
        Xml
        Hash
        Js
        Css
    End Enum

    ''' <summary>Nhận biết dòng chỉ có chú thích theo loại file (đuôi file). Chú thích ở cuối dòng code không tính.</summary>
    Public NotInheritable Class CommentRules
        Private Sub New()
        End Sub

        Public Shared Function KindOf(name As String) As CommentKind
            If String.IsNullOrEmpty(name) Then Return CommentKind.None
            Dim ext As String
            Try
                ext = System.IO.Path.GetExtension(name).ToLowerInvariant()
            Catch
                Return CommentKind.None
            End Try
            Select Case ext
                Case ".bas", ".cls", ".frm", ".vbs" : Return CommentKind.Vba
                Case ".lsp", ".scr", ".mnl" : Return CommentKind.Lisp
                Case ".dcl" : Return CommentKind.Dcl
                Case ".ini" : Return CommentKind.Ini
                Case ".sql" : Return CommentKind.Sql
                Case ".bat" : Return CommentKind.Bat
                Case ".ps1" : Return CommentKind.PowerShell
                Case ".xml", ".cui", ".hta", ".html", ".htm" : Return CommentKind.Xml
                Case ".py", ".yaml", ".yml" : Return CommentKind.Hash
                Case ".js" : Return CommentKind.Js
                Case ".css" : Return CommentKind.Css
                Case Else : Return CommentKind.None
            End Select
        End Function

        Public Shared Function IsComment(line As String, kind As CommentKind) As Boolean
            If kind = CommentKind.None Then Return False
            Dim t As String = line.Trim()
            If t.Length = 0 Then Return False
            Select Case kind
                Case CommentKind.Vba
                    Return t(0) = "'"c OrElse StartsWithWord(t, "Rem")
                Case CommentKind.Lisp
                    Return t(0) = ";"c
                Case CommentKind.Dcl
                    Return t.StartsWith("//", StringComparison.Ordinal)
                Case CommentKind.Ini
                    Return t(0) = ";"c OrElse t(0) = "#"c
                Case CommentKind.Sql
                    Return t.StartsWith("--", StringComparison.Ordinal)
                Case CommentKind.Bat
                    Return t.StartsWith("::", StringComparison.Ordinal) OrElse StartsWithWord(t, "rem")
                Case CommentKind.PowerShell
                    Return t(0) = "#"c
                Case CommentKind.Xml
                    Return t.StartsWith("<!--", StringComparison.Ordinal) AndAlso t.EndsWith("-->", StringComparison.Ordinal)
                Case CommentKind.Hash
                    Return t(0) = "#"c
                Case CommentKind.Js
                    Return t.StartsWith("//", StringComparison.Ordinal) OrElse (t.StartsWith("/*", StringComparison.Ordinal) AndAlso t.EndsWith("*/", StringComparison.Ordinal))
                Case CommentKind.Css
                    Return t.StartsWith("/*", StringComparison.Ordinal) AndAlso t.EndsWith("*/", StringComparison.Ordinal)
            End Select
            Return False
        End Function

        ''' <summary>Dòng bắt đầu bằng từ khóa (Rem) đứng riêng: hết dòng hoặc theo sau là khoảng trắng.</summary>
        Private Shared Function StartsWithWord(t As String, word As String) As Boolean
            If Not t.StartsWith(word, StringComparison.OrdinalIgnoreCase) Then Return False
            Return t.Length = word.Length OrElse Char.IsWhiteSpace(t(word.Length))
        End Function
    End Class

    Public Class DiffResult
        Public ReadOnly Rows As New List(Of DiffRow)
        Public ReadOnly Hunks As New List(Of DiffHunk)
        Public Property ModifiedCount As Integer
        Public Property AddedCount As Integer
        Public Property DeletedCount As Integer
        Public Property MovedCount As Integer
    End Class

    Public NotInheritable Class DiffEngine
        Private Sub New()
        End Sub

        Private Shared Function SplitLines(text As String) As List(Of String)
            If String.IsNullOrEmpty(text) Then Return New List(Of String)
            Dim lines As List(Of String) = text.Replace(vbCrLf, vbLf).Replace(vbCr, vbLf).Split(vbLf(0)).ToList()
            ' Chuỗi đã chuẩn hóa kết thúc bằng xuống dòng nên phần tử cuối rỗng
            If lines.Count > 0 AndAlso lines(lines.Count - 1).Length = 0 Then lines.RemoveAt(lines.Count - 1)
            Return lines
        End Function

        Public Shared Function Compare(oldText As String, newText As String) As DiffResult
            Return Compare(oldText, newText, Nothing)
        End Function

        Public Shared Function Compare(oldText As String, newText As String, opt As DiffOptions) As DiffResult
            If opt IsNot Nothing AndAlso opt.Any Then Return CompareWithOptions(oldText, newText, opt)
            Dim res As New DiffResult()
            Dim oldLines As List(Of String) = SplitLines(oldText)
            Dim newLines As List(Of String) = SplitLines(newText)

            If oldLines.Count = 0 OrElse newLines.Count = 0 Then
                ' Một bên trống: toàn bộ bên kia là thêm hoặc xóa
                For i As Integer = 0 To oldLines.Count - 1
                    res.Rows.Add(New DiffRow With {.Kind = RowKind.Deleted, .OldNo = i + 1, .OldText = oldLines(i)})
                Next
                For i As Integer = 0 To newLines.Count - 1
                    res.Rows.Add(New DiffRow With {.Kind = RowKind.Added, .NewNo = i + 1, .NewText = newLines(i)})
                Next
            Else
                Dim builder As New SideBySideDiffBuilder(New Differ())
                Dim model As SideBySideDiffModel = builder.BuildDiffModel(String.Join(vbLf, oldLines), String.Join(vbLf, newLines), False)
                For i As Integer = 0 To model.OldText.Lines.Count - 1
                    Dim lp As DiffPiece = model.OldText.Lines(i)
                    Dim rp As DiffPiece = model.NewText.Lines(i)
                    Dim row As New DiffRow With {
                        .OldNo = If(lp.Position, 0), .NewNo = If(rp.Position, 0),
                        .OldText = If(lp.Text, ""), .NewText = If(rp.Text, "")
                    }
                    If lp.Type = ChangeType.Deleted Then
                        row.Kind = RowKind.Deleted
                    ElseIf rp.Type = ChangeType.Inserted Then
                        row.Kind = RowKind.Added
                    ElseIf lp.Type = ChangeType.Modified OrElse rp.Type = ChangeType.Modified Then
                        row.Kind = RowKind.Modified
                        row.OldSegs = ToSegments(lp)
                        row.NewSegs = ToSegments(rp)
                    Else
                        row.Kind = RowKind.Same
                    End If
                    res.Rows.Add(row)
                Next
            End If

            MarkMoves(res, opt)
            Summarize(res)
            Return res
        End Function

        ''' <summary>Dựng kết quả từ các hàng đã ghép sẵn (bản vẽ): không ghép lại theo chữ, chỉ đánh số dòng, tô đoạn khác và đếm.</summary>
        Public Shared Function FromRows(rows As IEnumerable(Of DiffRow)) As DiffResult
            Dim res As New DiffResult()
            Dim oldNo As Integer = 0, newNo As Integer = 0
            For Each src As DiffRow In rows
                Dim row As DiffRow = CloneRow(src)
                row.OldNo = 0
                row.NewNo = 0
                If row.Kind <> RowKind.Added Then
                    oldNo += 1
                    row.OldNo = oldNo
                End If
                If row.Kind <> RowKind.Deleted Then
                    newNo += 1
                    row.NewNo = newNo
                End If
                If row.Kind = RowKind.Modified Then
                    Dim m As SideBySideDiffModel = New SideBySideDiffBuilder(New Differ()).BuildDiffModel(row.OldText, row.NewText, False)
                    row.OldSegs = ToSegments(m.OldText.Lines(0))
                    row.NewSegs = ToSegments(m.NewText.Lines(0))
                End If
                res.Rows.Add(row)
            Next
            Summarize(res)
            ' Mỗi hàng khác là một khối riêng: ▲▼ đi từng chỗ khác, số khối khớp với Preview bản vẽ
            res.Hunks.Clear()
            For i As Integer = 0 To res.Rows.Count - 1
                If res.Rows(i).Kind <> RowKind.Same Then res.Hunks.Add(New DiffHunk With {.First = i, .Last = i})
            Next
            Return res
        End Function

        Private Shared Sub Summarize(res As DiffResult)
            Dim start As Integer = -1
            For i As Integer = 0 To res.Rows.Count
                Dim differs As Boolean = i < res.Rows.Count AndAlso res.Rows(i).Kind <> RowKind.Same
                If differs AndAlso start < 0 Then start = i
                If Not differs AndAlso start >= 0 Then
                    res.Hunks.Add(New DiffHunk With {.First = start, .Last = i - 1})
                    start = -1
                End If
                If i < res.Rows.Count Then
                    Select Case res.Rows(i).Kind
                        Case RowKind.Modified : res.ModifiedCount += 1
                        Case RowKind.Added : res.AddedCount += 1
                        Case RowKind.Deleted : res.DeletedCount += 1
                        Case RowKind.Moved : If res.Rows(i).OldNo > 0 Then res.MovedCount += 1
                    End Select
                End If
            Next
        End Sub

        Private Const MinMoveLines As Integer = 3

        ''' <summary>Đoạn từ 3 dòng có nội dung trở lên bị xóa ở một chỗ và thêm ở chỗ khác (cùng nội dung) được đổi thành Moved ở cả hai bên.</summary>
        Private Shared Function CloneRow(r As DiffRow) As DiffRow
            Return New DiffRow With {.Kind = r.Kind, .OldNo = r.OldNo, .NewNo = r.NewNo, .OldText = r.OldText, .NewText = r.NewText, .OldSegs = r.OldSegs, .NewSegs = r.NewSegs}
        End Function

        Private Shared Function HasMoved(res As DiffResult) As Boolean
            For Each r As DiffRow In res.Rows
                If r.Kind = RowKind.Moved Then Return True
            Next
            Return False
        End Function

        ''' <summary>Thử so khớp thẳng; nếu không thấy đoạn di chuyển thì trượt ranh giới đoạn xóa/thêm (End Sub, dòng trống bị khớp lệch) theo từng tổ hợp chiều rồi thử lại; không thấy thì trả về như cũ.</summary>
        Private Shared Sub MarkMoves(res As DiffResult, opt As DiffOptions)
            MarkMovesCore(res, opt)
            If HasMoved(res) Then Return
            Dim backup As List(Of DiffRow) = res.Rows.Select(Function(r) CloneRow(r)).ToList()
            For Each combo As Boolean() In {New Boolean() {True, False}, New Boolean() {False, False}, New Boolean() {True, True}, New Boolean() {False, True}}
                SlideBlocks(res.Rows, opt, combo(0), combo(1))
                MarkMovesCore(res, opt)
                If HasMoved(res) Then Return
                res.Rows.Clear()
                res.Rows.AddRange(backup.Select(Function(r) CloneRow(r)))
            Next
        End Sub

        Private Shared Function IsPaired(r As DiffRow) As Boolean
            Return r.Kind = RowKind.Same AndAlso r.OldNo > 0 AndAlso r.NewNo > 0
        End Function

        Private Shared Function Txt(r As DiffRow, isOld As Boolean) As String
            Return If(isOld, r.OldText, r.NewText)
        End Function

        Private Shared Function No(r As DiffRow, isOld As Boolean) As Integer
            Return If(isOld, r.OldNo, r.NewNo)
        End Function

        ''' <summary>Hàng một bên: bên isOld có số dòng và chữ, bên kia là dòng đệm.</summary>
        Private Shared Function SideRow(kind As RowKind, isOld As Boolean, no As Integer, text As String) As DiffRow
            Return If(isOld, New DiffRow With {.Kind = kind, .OldNo = no, .OldText = text}, New DiffRow With {.Kind = kind, .NewNo = no, .NewText = text})
        End Function

        ''' <summary>Hàng ghép: bên sIsOld lấy từ (sNo, sText), bên kia lấy từ (oNo, oText).</summary>
        Private Shared Function PairRow(sIsOld As Boolean, sNo As Integer, sText As String, oNo As Integer, oText As String) As DiffRow
            If sIsOld Then Return New DiffRow With {.Kind = RowKind.Same, .OldNo = sNo, .OldText = sText, .NewNo = oNo, .NewText = oText}
            Return New DiffRow With {.Kind = RowKind.Same, .NewNo = sNo, .NewText = sText, .OldNo = oNo, .OldText = oText}
        End Function

        ''' <summary>Trượt hết cỡ mọi đoạn xóa (delDown: xuống/lên) và đoạn thêm (addDown) qua các dòng ghép giống dòng sát ranh giới; kết quả diff vẫn tương đương.</summary>
        Private Shared Sub SlideBlocks(rows As List(Of DiffRow), opt As DiffOptions, delDown As Boolean, addDown As Boolean)
            Dim i As Integer = 0
            Do While i < rows.Count
                Dim kind As RowKind = rows(i).Kind
                If kind <> RowKind.Deleted AndAlso kind <> RowKind.Added Then
                    i += 1
                    Continue Do
                End If
                Dim a As Integer = i
                Dim b As Integer = i
                Do While b + 1 < rows.Count AndAlso rows(b + 1).Kind = kind
                    b += 1
                Loop
                Dim isOld As Boolean = (kind = RowKind.Deleted)
                Dim down As Boolean = If(isOld, delDown, addDown)
                Dim slid As Integer = 0
                If down Then
                    Do While b + 1 < rows.Count AndAlso IsPaired(rows(b + 1)) AndAlso Key(Txt(rows(a), isOld), opt) = Key(Txt(rows(b + 1), isOld), opt)
                        Dim s As DiffRow = rows(b + 1)
                        Dim first As DiffRow = rows(a)
                        Dim pair As DiffRow = PairRow(isOld, No(first, isOld), Txt(first, isOld), No(s, Not isOld), Txt(s, Not isOld))
                        For k As Integer = a To b - 1
                            rows(k) = rows(k + 1)
                        Next
                        rows(b) = SideRow(kind, isOld, No(s, isOld), Txt(s, isOld))
                        rows.RemoveAt(b + 1)
                        rows.Insert(a, pair)
                        a += 1
                        b += 1
                        slid += 1
                    Loop
                    i = b + 1
                Else
                    Do While a - 1 >= 0 AndAlso IsPaired(rows(a - 1)) AndAlso Key(Txt(rows(b), isOld), opt) = Key(Txt(rows(a - 1), isOld), opt)
                        Dim s As DiffRow = rows(a - 1)
                        Dim last As DiffRow = rows(b)
                        Dim pair As DiffRow = PairRow(isOld, No(last, isOld), Txt(last, isOld), No(s, Not isOld), Txt(s, Not isOld))
                        For k As Integer = b To a + 1 Step -1
                            rows(k) = rows(k - 1)
                        Next
                        rows(a) = SideRow(kind, isOld, No(s, isOld), Txt(s, isOld))
                        rows.RemoveAt(a - 1)
                        rows.Insert(b, pair)
                        a -= 1
                        b -= 1
                        slid += 1
                    Loop
                    i = If(slid > 0, b + 2, b + 1)
                End If
            Loop
        End Sub
        Private Shared Sub MarkMovesCore(res As DiffResult, opt As DiffOptions)
            Dim dl As New List(Of Integer)()
            Dim al As New List(Of Integer)()
            For i As Integer = 0 To res.Rows.Count - 1
                If res.Rows(i).Kind = RowKind.Deleted Then dl.Add(i)
                If res.Rows(i).Kind = RowKind.Added Then al.Add(i)
            Next
            If dl.Count < MinMoveLines OrElse al.Count < MinMoveLines Then Return
            Dim dk(dl.Count - 1) As String
            Dim ak(al.Count - 1) As String
            Dim index As New Dictionary(Of String, List(Of Integer))()
            For j As Integer = 0 To al.Count - 1
                ak(j) = Key(res.Rows(al(j)).NewText, opt)
                If ak(j).Trim().Length = 0 Then Continue For
                Dim lst As List(Of Integer) = Nothing
                If Not index.TryGetValue(ak(j), lst) Then
                    lst = New List(Of Integer)()
                    index(ak(j)) = lst
                End If
                lst.Add(j)
            Next
            For i As Integer = 0 To dl.Count - 1
                dk(i) = Key(res.Rows(dl(i)).OldText, opt)
            Next
            Dim usedD(dl.Count - 1) As Boolean
            Dim usedA(al.Count - 1) As Boolean

            Do
                Dim bestI As Integer = -1, bestJ As Integer = -1, bestLen As Integer = 0, bestCnt As Integer = 0
                For i As Integer = 0 To dl.Count - 1
                    If usedD(i) OrElse dk(i).Trim().Length = 0 Then Continue For
                    Dim cands As List(Of Integer) = Nothing
                    If Not index.TryGetValue(dk(i), cands) Then Continue For
                    For Each j As Integer In cands
                        If usedA(j) Then Continue For
                        Dim len As Integer = 0, cnt As Integer = 0
                        Do While i + len < dl.Count AndAlso j + len < al.Count AndAlso Not usedD(i + len) AndAlso Not usedA(j + len) AndAlso dk(i + len) = ak(j + len)
                            If len > 0 Then
                                If res.Rows(dl(i + len)).OldNo <> res.Rows(dl(i + len - 1)).OldNo + 1 Then Exit Do
                                If res.Rows(al(j + len)).NewNo <> res.Rows(al(j + len - 1)).NewNo + 1 Then Exit Do
                            End If
                            If dk(i + len).Trim().Length > 0 Then cnt += 1
                            len += 1
                        Loop
                        If cnt > bestCnt Then
                            bestCnt = cnt : bestI = i : bestJ = j : bestLen = len
                        End If
                    Next
                Next
                If bestCnt < MinMoveLines Then Exit Do
                For k As Integer = 0 To bestLen - 1
                    usedD(bestI + k) = True
                    usedA(bestJ + k) = True
                    res.Rows(dl(bestI + k)).Kind = RowKind.Moved
                    res.Rows(al(bestJ + k)).Kind = RowKind.Moved
                Next
            Loop
        End Sub

        Private NotInheritable Class CoreRow
            Public OldIdx As Integer = -1
            Public NewIdx As Integer = -1
            Public Kind As RowKind
        End Class

        ''' <summary>True nếu hai văn bản giống nhau sau khi bỏ qua các mục đã chọn (nhanh hơn dựng diff đầy đủ; kết quả khớp với Hunks.Count = 0).</summary>
        Public Shared Function AreEquivalent(a As String, b As String, opt As DiffOptions) As Boolean
            If String.Equals(a, b, StringComparison.Ordinal) Then Return True
            If opt Is Nothing OrElse Not opt.Any Then Return False
            Dim ka As List(Of String) = EffectiveKeys(a, opt)
            Dim kb As List(Of String) = EffectiveKeys(b, opt)
            If ka.Count <> kb.Count Then Return False
            For i As Integer = 0 To ka.Count - 1
                If Not String.Equals(ka(i), kb(i), StringComparison.Ordinal) Then Return False
            Next
            Return True
        End Function

        Private Shared Function EffectiveKeys(text As String, opt As DiffOptions) As List(Of String)
            Dim res As New List(Of String)()
            For Each line As String In SplitLines(text)
                If opt.SkipsLine(line) Then Continue For
                res.Add(Key(line, opt))
            Next
            Return res
        End Function

        Private Shared Function Key(line As String, opt As DiffOptions) As String
            Dim k As String = line
            If opt Is Nothing Then Return k
            If opt.IgnoreSpace Then k = k.Trim()
            If opt.IgnoreCase Then k = k.ToLowerInvariant()
            Return k
        End Function

        ''' <summary>So sánh theo khóa đã chuẩn hóa (bỏ khoảng trắng đầu/cuối, hoa thường); dòng trống bị bỏ qua được chèn lại sau; hiển thị luôn dùng chữ gốc.</summary>
        Private Shared Function CompareWithOptions(oldText As String, newText As String, opt As DiffOptions) As DiffResult
            Dim res As New DiffResult()
            Dim oldLines As List(Of String) = SplitLines(oldText)
            Dim newLines As List(Of String) = SplitLines(newText)
            Dim fo As New List(Of Integer)()
            Dim fn As New List(Of Integer)()
            Dim ko As New List(Of String)()
            Dim kn As New List(Of String)()
            For i As Integer = 0 To oldLines.Count - 1
                If opt.SkipsLine(oldLines(i)) Then Continue For
                fo.Add(i)
                ko.Add(Key(oldLines(i), opt))
            Next
            For i As Integer = 0 To newLines.Count - 1
                If opt.SkipsLine(newLines(i)) Then Continue For
                fn.Add(i)
                kn.Add(Key(newLines(i), opt))
            Next

            Dim core As New List(Of CoreRow)()
            If fo.Count = 0 OrElse fn.Count = 0 Then
                For Each i As Integer In fo
                    core.Add(New CoreRow With {.OldIdx = i, .Kind = RowKind.Deleted})
                Next
                For Each j As Integer In fn
                    core.Add(New CoreRow With {.NewIdx = j, .Kind = RowKind.Added})
                Next
            Else
                Dim model As SideBySideDiffModel = New SideBySideDiffBuilder(New Differ()).BuildDiffModel(String.Join(vbLf, ko), String.Join(vbLf, kn), False)
                For i As Integer = 0 To model.OldText.Lines.Count - 1
                    Dim lp As DiffPiece = model.OldText.Lines(i)
                    Dim rp As DiffPiece = model.NewText.Lines(i)
                    Dim c As New CoreRow With {
                        .OldIdx = If(lp.Position.HasValue, fo(lp.Position.Value - 1), -1),
                        .NewIdx = If(rp.Position.HasValue, fn(rp.Position.Value - 1), -1)
                    }
                    If lp.Type = ChangeType.Deleted Then
                        c.Kind = RowKind.Deleted
                    ElseIf rp.Type = ChangeType.Inserted Then
                        c.Kind = RowKind.Added
                    ElseIf lp.Type = ChangeType.Modified OrElse rp.Type = ChangeType.Modified Then
                        c.Kind = RowKind.Modified
                    Else
                        c.Kind = RowKind.Same
                    End If
                    core.Add(c)
                Next
            End If

            Dim po As Integer = 0
            Dim pn As Integer = 0
            For Each c As CoreRow In core
                Dim ob As New List(Of Integer)()
                Dim nb As New List(Of Integer)()
                If c.OldIdx >= 0 Then
                    Do While po < c.OldIdx
                        ob.Add(po)
                        po += 1
                    Loop
                    po = c.OldIdx + 1
                End If
                If c.NewIdx >= 0 Then
                    Do While pn < c.NewIdx
                        nb.Add(pn)
                        pn += 1
                    Loop
                    pn = c.NewIdx + 1
                End If
                AddBlankRows(res, oldLines, newLines, ob, nb)

                Dim row As New DiffRow With {
                    .Kind = c.Kind,
                    .OldNo = If(c.OldIdx >= 0, c.OldIdx + 1, 0), .NewNo = If(c.NewIdx >= 0, c.NewIdx + 1, 0),
                    .OldText = If(c.OldIdx >= 0, oldLines(c.OldIdx), ""), .NewText = If(c.NewIdx >= 0, newLines(c.NewIdx), "")
                }
                If c.Kind = RowKind.Modified Then
                    Dim m As SideBySideDiffModel = New SideBySideDiffBuilder(New Differ()).BuildDiffModel(row.OldText, row.NewText, False)
                    row.OldSegs = ToSegments(m.OldText.Lines(0))
                    row.NewSegs = ToSegments(m.NewText.Lines(0))
                End If
                res.Rows.Add(row)
            Next

            Dim restOld As New List(Of Integer)()
            Dim restNew As New List(Of Integer)()
            For i As Integer = po To oldLines.Count - 1
                restOld.Add(i)
            Next
            For i As Integer = pn To newLines.Count - 1
                restNew.Add(i)
            Next
            AddBlankRows(res, oldLines, newLines, restOld, restNew)

            MarkMoves(res, opt)
            Summarize(res)
            Return res
        End Function

        ''' <summary>Dòng trống bị bỏ qua vẫn hiện, ghép từng cặp hai bên; dư bên nào thì bên kia là dòng đệm. Không tô màu.</summary>
        Private Shared Sub AddBlankRows(res As DiffResult, oldLines As List(Of String), newLines As List(Of String),
                                        ob As List(Of Integer), nb As List(Of Integer))
            For k As Integer = 0 To Math.Max(ob.Count, nb.Count) - 1
                Dim row As New DiffRow With {.Kind = RowKind.Same}
                If k < ob.Count Then
                    row.OldNo = ob(k) + 1
                    row.OldText = oldLines(ob(k))
                End If
                If k < nb.Count Then
                    row.NewNo = nb(k) + 1
                    row.NewText = newLines(nb(k))
                End If
                res.Rows.Add(row)
            Next
        End Sub

        ''' <summary>Đổi chữ hiển thị của từng dòng (vd. dịch sang tiếng Nhật), số dòng và loại hàng giữ nguyên; dòng Modified tính lại đoạn tô.</summary>
        Public Shared Sub Retext(res As DiffResult, f As Func(Of String, String))
            For Each row As DiffRow In res.Rows
                If row.OldNo > 0 Then row.OldText = f(row.OldText)
                If row.NewNo > 0 Then row.NewText = f(row.NewText)
                If row.OldSegs IsNot Nothing AndAlso row.NewSegs IsNot Nothing Then
                    Dim m As SideBySideDiffModel = New SideBySideDiffBuilder(New Differ()).BuildDiffModel(row.OldText, row.NewText, False)
                    row.OldSegs = ToSegments(m.OldText.Lines(0))
                    row.NewSegs = ToSegments(m.NewText.Lines(0))
                End If
            Next
        End Sub

        Private Shared Function ToSegments(piece As DiffPiece) As List(Of DiffSegment)
            Dim segs As New List(Of DiffSegment)
            If piece.SubPieces Is Nothing OrElse piece.SubPieces.Count = 0 Then
                segs.Add(New DiffSegment With {.Text = If(piece.Text, ""), .Changed = False})
                Return segs
            End If
            For Each sp As DiffPiece In piece.SubPieces
                If sp.Type = ChangeType.Imaginary Then Continue For
                Dim changed As Boolean = sp.Type <> ChangeType.Unchanged
                If segs.Count > 0 AndAlso segs(segs.Count - 1).Changed = changed Then
                    segs(segs.Count - 1).Text &= sp.Text
                Else
                    segs.Add(New DiffSegment With {.Text = If(sp.Text, ""), .Changed = changed})
                End If
            Next
            Return segs
        End Function
    End Class

End Namespace
