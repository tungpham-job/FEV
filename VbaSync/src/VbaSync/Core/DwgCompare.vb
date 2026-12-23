Imports System.Globalization
Imports System.IO
Imports System.Text
Imports VbaSync.Hosts

Namespace Core

    ''' <summary>So sánh bản vẽ .dwg: CAD lưu bản sao ra DXF, đọc đối tượng model space, ghép cặp rồi dựng hai văn bản (mỗi đối tượng một dòng,
    ''' cặp đã ghép nằm cùng thứ tự) để cửa sổ so sánh hiện khác biệt. Không ghi gì vào file gốc.</summary>
    Public NotInheritable Class DwgCompare
        Private Sub New()
        End Sub

        Public Const TypeName As String = "Bản vẽ CAD"
        Private Const Tol As Double = 0.01

        Public Shared Function IsDrawing(path As String) As Boolean
            Return String.Equals(IO.Path.GetExtension(path), ".dwg", StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary>So các cặp bản vẽ; một phần tử của cặp là Nothing nghĩa là chỉ có ở một bên. CAD chỉ mở một lần cho cả danh sách.</summary>
        Public Shared Function Run(pairs As List(Of Tuple(Of String, String, String)), progress As Action(Of String)) As List(Of CompareItem)
            Dim report As Action(Of String) = Sub(m) If progress IsNot Nothing Then progress(m)
            Dim result As New List(Of CompareItem)()
            If pairs.Count = 0 Then Return result
            Dim tempDir As String = IO.Path.Combine(IO.Path.GetTempPath(), "VbaSync", "dwg_" & Guid.NewGuid().ToString("N"))
            Try
                Directory.CreateDirectory(tempDir)
                Using CadHost.BeginBatch(report)
                    Dim i As Integer = 0
                    For Each p In pairs
                        i += 1
                        CancelSource.Check()
                        report("Đang đọc bản vẽ " & i & "/" & pairs.Count & ": " & p.Item1)
                        Dim ea As List(Of DwgEntity) = If(p.Item2 Is Nothing, Nothing, ReadDrawing(p.Item2, tempDir, "a" & i))
                        CancelSource.Check()
                        Dim eb As List(Of DwgEntity) = If(p.Item3 Is Nothing, Nothing, ReadDrawing(p.Item3, tempDir, "b" & i))
                        result.Add(BuildItem(p.Item1, ea, eb))
                    Next
                End Using
            Finally
                ExportService.CleanTemp(tempDir)
            End Try
            Return result
        End Function

        ' Chỉ mở bản sao trong thư mục tạm: không khóa, không ghi file gốc, file gốc đang mở trong CAD cũng không ảnh hưởng
        Private Shared Function ReadDrawing(dwg As String, tempDir As String, tag As String) As List(Of DwgEntity)
            Dim copy As String = IO.Path.Combine(tempDir, tag & ".dwg")
            Dim dxf As String = IO.Path.Combine(tempDir, tag & ".dxf")
            File.Copy(dwg, copy, True)
            File.SetAttributes(copy, FileAttributes.Normal)
            CadHost.SaveAsDxf(copy, dxf, IO.Path.GetFileName(dwg))
            Try
                Return DxfReader.Read(dxf)
            Catch ex As InvalidDataException
                Throw New HostException("Không đọc được bản vẽ " & IO.Path.GetFileName(dwg) & ": " & ex.Message)
            End Try
        End Function

        Private NotInheritable Class Pair
            Public A As DwgEntity
            Public B As DwgEntity
            Public How As String = ""
        End Class

        ''' <summary>Dựng một dòng kết quả từ đối tượng hai bên (Nothing = không có file bên đó).</summary>
        Friend Shared Function BuildItem(name As String, ea As List(Of DwgEntity), eb As List(Of DwgEntity)) As CompareItem
            Dim item As New CompareItem With {
                .Name = name, .TypeName = TypeName,
                .LinesA = If(ea Is Nothing, 0, ea.Count), .LinesB = If(eb Is Nothing, 0, eb.Count)
            }
            If ea Is Nothing OrElse eb Is Nothing Then
                Dim only As String = String.Join(vbCrLf, Ordered(If(ea, eb)).Select(Function(x) Line(x)))
                If ea Is Nothing Then item.TextB = only Else item.TextA = only
                item.Status = If(ea Is Nothing, CmpStatus.OnlyB, CmpStatus.OnlyA)
                Return item
            End If

            Dim shift As Tuple(Of Double, Double) = Nothing
            Dim handleMode As Boolean = False
            Dim pairs As List(Of Pair) = Match(ea, eb, shift, handleMode)

            Dim sa As New StringBuilder()
            Dim sb As New StringBuilder()
            Dim changed As Integer = 0, added As Integer = 0, removed As Integer = 0
            For Each p As Pair In pairs.OrderBy(Function(x) SortKey(If(x.A, x.B)), StringComparer.Ordinal)
                If p.A IsNot Nothing AndAlso p.B IsNot Nothing Then
                    Dim same As Boolean = SameEntity(p.A, p.B, shift)
                    Dim lineA As String = Line(p.A)
                    sa.AppendLine(lineA)
                    ' Cặp bằng nhau trong sai số thì ghi cùng một dòng để cửa sổ so sánh không tô khác
                    sb.AppendLine(If(same, lineA, Line(p.B)))
                    If Not same Then changed += 1
                ElseIf p.A IsNot Nothing Then
                    sa.AppendLine(Line(p.A))
                    removed += 1
                Else
                    sb.AppendLine(Line(p.B))
                    added += 1
                End If
            Next
            item.TextA = sa.ToString()
            item.TextB = sb.ToString()
            item.Status = If(changed + added + removed = 0, CmpStatus.Same, CmpStatus.Different)
            If item.Status = CmpStatus.Different Then
                Dim how As String = String.Join(", ", pairs.Where(Function(x) x.How.Length > 0).GroupBy(Function(x) x.How).
                                                Select(Function(g) g.Count() & " " & Loc.T(g.Key)))
                Dim note As String = String.Format(Loc.T("Sửa {0}, thêm {1}, xóa {2} · ghép theo: {3}"), changed, added, removed, how)
                If Not handleMode Then note = Loc.T("Bản vẽ vẽ lại (handle không khớp)") & " · " & note
                If shift IsNot Nothing Then note &= " · " & String.Format(Loc.T("đã căn lại độ dời ({0}, {1})"), F(shift.Item1), F(shift.Item2))
                item.Note = note
            End If
            Return item
        End Function

        ' ---- Ghép cặp: handle → giống hệt → ký hiệu thiết bị → cùng nội dung khác chỗ → cùng loại gần nhất ----
        Private Shared Function Match(ea As List(Of DwgEntity), eb As List(Of DwgEntity),
                                      ByRef shift As Tuple(Of Double, Double), ByRef handleMode As Boolean) As List(Of Pair)
            Dim result As New List(Of Pair)()
            Dim restA As New List(Of DwgEntity)(ea)
            Dim restB As New List(Of DwgEntity)(eb)

            ' Handle chỉ đáng tin khi bản mới được sửa từ bản cũ: ít nhất một nửa số đối tượng trùng handle và cùng loại
            Dim byHandle As New Dictionary(Of String, DwgEntity)(StringComparer.OrdinalIgnoreCase)
            For Each e As DwgEntity In eb
                If e.Handle.Length > 0 Then byHandle(e.Handle) = e
            Next
            Dim candidates As New List(Of Pair)()
            For Each e As DwgEntity In ea
                Dim o As DwgEntity = Nothing
                If e.Handle.Length > 0 AndAlso byHandle.TryGetValue(e.Handle, o) AndAlso o.Kind = e.Kind AndAlso
                   String.Equals(o.Block, e.Block, StringComparison.OrdinalIgnoreCase) Then
                    candidates.Add(New Pair With {.A = e, .B = o, .How = "handle"})
                End If
            Next
            Dim smaller As Integer = Math.Min(ea.Count, eb.Count)
            handleMode = smaller = 0 OrElse candidates.Count * 2 >= smaller
            shift = Nothing
            If handleMode Then
                Dim usedA As New HashSet(Of DwgEntity)(candidates.Select(Function(x) x.A))
                Dim usedB As New HashSet(Of DwgEntity)(candidates.Select(Function(x) x.B))
                result.AddRange(candidates)
                restA.RemoveAll(Function(x) usedA.Contains(x))
                restB.RemoveAll(Function(x) usedB.Contains(x))
            Else
                shift = FindShift(ea, eb)
            End If

            Dim sh As Tuple(Of Double, Double) = shift
            Dim dx As Double = If(sh Is Nothing, 0, sh.Item1)
            Dim dy As Double = If(sh Is Nothing, 0, sh.Item2)
            Dim dist As Func(Of DwgEntity, DwgEntity, Double) =
                Function(a, b) Math.Sqrt((b.X - dx - a.X) ^ 2 + (b.Y - dy - a.Y) ^ 2)

            ' Giống hệt (so theo sai số): gom theo loại, block, lớp để không so mọi cặp
            Take(result, restA, restB, Function(e) e.Kind & "|" & e.Block & "|" & e.Layer, Function(a, b) SameEntity(a, b, sh), dist, Double.MaxValue, "")
            ' Cùng ký hiệu thiết bị
            Take(result, restA, restB, Function(e) If(e.DeviceKey.Length = 0, Nothing, e.DeviceKey), Function(a, b) True, dist, Double.MaxValue, "ký hiệu")
            ' Cùng nội dung (chữ, thuộc tính, kích cỡ) nhưng ở chỗ khác
            Take(result, restA, restB, Function(e) ContentKey(e), Function(a, b) True, dist, Double.MaxValue, "nội dung")
            ' Cùng loại, block, lớp ở gần nhất (trong 2% đường chéo bản vẽ)
            Dim limit As Double = Diagonal(ea) * 0.02
            Take(result, restA, restB, Function(e) e.Kind & "|" & e.Block & "|" & e.Layer, Function(a, b) True, dist, limit, "vị trí")
            ' Đối tượng đổi lớp: cùng loại và block, đúng chỗ
            Take(result, restA, restB, Function(e) e.Kind & "|" & e.Block, Function(a, b) True, dist, Tol * 10, "vị trí")

            result.AddRange(restA.Select(Function(x) New Pair With {.A = x}))
            result.AddRange(restB.Select(Function(x) New Pair With {.B = x}))
            Return result
        End Function

        ' Ghép trong từng nhóm khóa: mỗi đối tượng A lấy đối tượng B gần nhất thỏa điều kiện
        Private Shared Sub Take(result As List(Of Pair), restA As List(Of DwgEntity), restB As List(Of DwgEntity),
                                key As Func(Of DwgEntity, String), ok As Func(Of DwgEntity, DwgEntity, Boolean),
                                dist As Func(Of DwgEntity, DwgEntity, Double), limit As Double, how As String)
            If restA.Count = 0 OrElse restB.Count = 0 Then Return
            Dim groups As New Dictionary(Of String, List(Of DwgEntity))(StringComparer.OrdinalIgnoreCase)
            For Each e As DwgEntity In restB
                Dim k As String = key(e)
                If k Is Nothing Then Continue For
                Dim g As List(Of DwgEntity) = Nothing
                If Not groups.TryGetValue(k, g) Then
                    g = New List(Of DwgEntity)()
                    groups(k) = g
                End If
                g.Add(e)
            Next
            Dim usedA As New HashSet(Of DwgEntity)()
            Dim usedB As New HashSet(Of DwgEntity)()
            For Each a As DwgEntity In restA
                Dim k As String = key(a)
                Dim g As List(Of DwgEntity) = Nothing
                If k Is Nothing OrElse Not groups.TryGetValue(k, g) Then Continue For
                Dim best As DwgEntity = Nothing
                Dim bestD As Double = limit
                For Each b As DwgEntity In g
                    Dim d As Double = dist(a, b)
                    If d <= bestD AndAlso ok(a, b) Then
                        best = b
                        bestD = d
                        If d <= Tol Then Exit For
                    End If
                Next
                If best Is Nothing Then Continue For
                g.Remove(best)
                usedA.Add(a)
                usedB.Add(best)
                result.Add(New Pair With {.A = a, .B = best, .How = how})
            Next
            restA.RemoveAll(Function(x) usedA.Contains(x))
            restB.RemoveAll(Function(x) usedB.Contains(x))
        End Sub

        ' Độ dời chung của bản vẽ vẽ lại: lấy từ các đối tượng có nội dung duy nhất ở cả hai bên; cần ít nhất 3 đối tượng và đa số đồng ý
        Private Shared Function FindShift(ea As List(Of DwgEntity), eb As List(Of DwgEntity)) As Tuple(Of Double, Double)
            Dim ub = eb.GroupBy(Function(e) ContentKey(e)).Where(Function(g) g.Count() = 1).ToDictionary(Function(g) g.Key, Function(g) g.First(), StringComparer.OrdinalIgnoreCase)
            Dim dxs As New List(Of Double)()
            Dim dys As New List(Of Double)()
            For Each g In ea.GroupBy(Function(e) ContentKey(e), StringComparer.OrdinalIgnoreCase).Where(Function(x) x.Count() = 1)
                Dim b As DwgEntity = Nothing
                If Not ub.TryGetValue(g.Key, b) Then Continue For
                dxs.Add(b.X - g.First().X)
                dys.Add(b.Y - g.First().Y)
            Next
            If dxs.Count < 3 Then Return Nothing
            Dim mx As Double = dxs.OrderBy(Function(v) v).ElementAt(dxs.Count \ 2)
            Dim my_ As Double = dys.OrderBy(Function(v) v).ElementAt(dys.Count \ 2)
            If Math.Abs(mx) <= Tol AndAlso Math.Abs(my_) <= Tol Then Return Nothing
            Dim agree As Integer = 0
            For i As Integer = 0 To dxs.Count - 1
                If Math.Abs(dxs(i) - mx) <= Tol AndAlso Math.Abs(dys(i) - my_) <= Tol Then agree += 1
            Next
            Return If(agree * 2 >= dxs.Count, Tuple.Create(mx, my_), Nothing)
        End Function

        ' Mọi thứ trừ tọa độ: loại, block, lớp, chuỗi và các số không phải vị trí
        Private Shared Function ContentKey(e As DwgEntity) As String
            Dim sb As StringBuilder = New StringBuilder(e.Kind).Append("|"c).Append(e.Block).Append("|"c).Append(e.Layer)
            For Each f As DwgField In e.Fields
                sb.Append("|"c)
                If f.Nums Is Nothing Then
                    sb.Append(f.Text)
                Else
                    ' Hình chỉ có tọa độ (đường, polyline): dùng độ lệch so với điểm đầu để phân biệt hình dạng
                    For i As Integer = 0 To f.Nums.Length - 1
                        Dim v As Double = f.Nums(i) - If(f.Axes(i) = 1, e.X, If(f.Axes(i) = 2, e.Y, 0))
                        sb.Append(DwgCompare.F(v)).Append(","c)
                    Next
                End If
            Next
            Return sb.ToString()
        End Function

        Private Shared Function SameEntity(a As DwgEntity, b As DwgEntity, shift As Tuple(Of Double, Double)) As Boolean
            If a.Kind <> b.Kind OrElse a.Fields.Count <> b.Fields.Count Then Return False
            If Not String.Equals(a.Block, b.Block, StringComparison.OrdinalIgnoreCase) Then Return False
            If Not String.Equals(a.Layer, b.Layer, StringComparison.OrdinalIgnoreCase) Then Return False
            For i As Integer = 0 To a.Fields.Count - 1
                Dim x As DwgField = a.Fields(i), y As DwgField = b.Fields(i)
                If x.Name <> y.Name Then Return False
                If x.Nums Is Nothing Then
                    If y.Nums IsNot Nothing OrElse Not String.Equals(x.Text, y.Text, StringComparison.Ordinal) Then Return False
                Else
                    If y.Nums Is Nothing OrElse x.Nums.Length <> y.Nums.Length Then Return False
                    For j As Integer = 0 To x.Nums.Length - 1
                        Dim off As Double = 0
                        If shift IsNot Nothing Then off = If(x.Axes(j) = 1, shift.Item1, If(x.Axes(j) = 2, shift.Item2, 0))
                        If Math.Abs(y.Nums(j) - off - x.Nums(j)) > Tol Then Return False
                    Next
                End If
            Next
            Return True
        End Function

        Private Shared Function Diagonal(list As List(Of DwgEntity)) As Double
            If list.Count = 0 Then Return 0
            Dim w As Double = list.Max(Function(e) e.X) - list.Min(Function(e) e.X)
            Dim h As Double = list.Max(Function(e) e.Y) - list.Min(Function(e) e.Y)
            Return Math.Sqrt(w * w + h * h)
        End Function

        Private Shared Function F(v As Double) As String
            Dim r As Double = Math.Round(v, 2)
            Return If(r = 0, "0", r.ToString("0.##", CultureInfo.InvariantCulture))
        End Function

        Private Shared Function Ordered(list As List(Of DwgEntity)) As IEnumerable(Of DwgEntity)
            Return list.OrderBy(Function(e) SortKey(e), StringComparer.Ordinal)
        End Function

        ' Thứ tự dòng: block trước (có ký hiệu lên đầu), rồi chữ, kích thước, hình; trong nhóm theo lớp và vị trí trên xuống, trái sang
        Private Shared Function SortKey(e As DwgEntity) As String
            Dim rank As String = If(e.Kind = "Block", If(e.DeviceKey.Length > 0, "0", "1"), If(e.Kind.StartsWith("Chữ", StringComparison.Ordinal), "2", If(e.Kind = "Kích thước", "3", "4")))
            Return rank & "|" & e.Kind & "|" & e.DeviceKey & "|" & e.Block & "|" & e.Layer & "|" &
                   (10000000 - e.Y).ToString("000000000.00", CultureInfo.InvariantCulture) & "|" & (10000000 + e.X).ToString("000000000.00", CultureInfo.InvariantCulture)
        End Function

        ' Một đối tượng một dòng
        Private Shared Function Line(e As DwgEntity) As String
            Dim sb As New StringBuilder()
            sb.Append("[").Append(Loc.T(e.Kind)).Append("]")
            If e.Block.Length > 0 Then sb.Append(" ").Append(e.Block)
            sb.Append(" · ").Append(Loc.T("lớp")).Append(" ").Append(e.Layer)
            For Each f As DwgField In e.Fields
                Dim value As String
                If f.Nums Is Nothing Then
                    value = f.Text
                ElseIf f.Nums.Length = 0 Then
                    Continue For
                ElseIf f.Axes.Length >= 2 AndAlso f.Axes(0) = 1 Then
                    Dim pts As New List(Of String)()
                    For i As Integer = 0 To f.Nums.Length - 2 Step 2
                        pts.Add("(" & DwgCompare.F(f.Nums(i)) & ", " & DwgCompare.F(f.Nums(i + 1)) & ")")
                    Next
                    value = String.Join(" ", pts)
                Else
                    value = String.Join(", ", f.Nums.Select(Function(n) DwgCompare.F(n)))
                End If
                sb.Append(" | ").Append(Loc.T(f.Name)).Append("=").Append(value)
            Next
            Return sb.ToString()
        End Function
    End Class

End Namespace
