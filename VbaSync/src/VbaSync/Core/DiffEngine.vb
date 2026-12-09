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
            Return res
        End Function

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
