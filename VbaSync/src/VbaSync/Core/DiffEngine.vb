Imports DiffPlex
Imports DiffPlex.DiffBuilder
Imports DiffPlex.DiffBuilder.Model

Namespace Core

    Public Enum RowKind
        Same
        Modified
        Added
        Deleted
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
        Public ReadOnly Property Any As Boolean
            Get
                Return IgnoreSpace OrElse IgnoreCase OrElse IgnoreBlank
            End Get
        End Property
    End Class

    Public Class DiffResult
        Public ReadOnly Rows As New List(Of DiffRow)
        Public ReadOnly Hunks As New List(Of DiffHunk)
        Public Property ModifiedCount As Integer
        Public Property AddedCount As Integer
        Public Property DeletedCount As Integer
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

            Summarize(res)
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
                    End Select
                End If
            Next
        End Sub

        Private NotInheritable Class CoreRow
            Public OldIdx As Integer = -1
            Public NewIdx As Integer = -1
            Public Kind As RowKind
        End Class

        Private Shared Function Key(line As String, opt As DiffOptions) As String
            Dim k As String = line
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
                If opt.IgnoreBlank AndAlso oldLines(i).Trim().Length = 0 Then Continue For
                fo.Add(i)
                ko.Add(Key(oldLines(i), opt))
            Next
            For i As Integer = 0 To newLines.Count - 1
                If opt.IgnoreBlank AndAlso newLines(i).Trim().Length = 0 Then Continue For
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
