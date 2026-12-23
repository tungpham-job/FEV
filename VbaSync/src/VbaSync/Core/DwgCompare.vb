Imports System.Globalization
Imports System.IO
Imports System.Text
Imports VbaSync.Hosts

Namespace Core

    ''' <summary>Tùy chọn so sánh bản vẽ .dwg (lưu trong settings.json).</summary>
    Public NotInheritable Class DwgOptions
        Public Property Geometry As Boolean = True
        Public Property Blocks As Boolean = True
        Public Property Texts As Boolean = True
        Public Property Dims As Boolean = True
        Public Property Layers As Boolean = True
        Public Property TitleBlock As Boolean = True
        Public Property Other As Boolean = True
        Public Property Tolerance As Double = 0.01
        ''' <summary>Căn lại khi cả bản vẽ bị dời (bản vẽ lại).</summary>
        Public Property AlignShift As Boolean = True
        Public Property FoldWidth As Boolean
        Public Property IgnoreCase As Boolean
        Public Property SkipHidden As Boolean
        Public Property SkipNamed As Boolean
        Public Property LayerNames As String = "Defpoints, *HIDDEN*"

        Public ReadOnly Property AnyTarget As Boolean
            Get
                Return Geometry OrElse Blocks OrElse Texts OrElse Dims OrElse TitleBlock OrElse Other
            End Get
        End Property

        Public Function Copy() As DwgOptions
            Return DirectCast(MemberwiseClone(), DwgOptions)
        End Function

        Public Function SameAs(o As DwgOptions) As Boolean
            Return o IsNot Nothing AndAlso Geometry = o.Geometry AndAlso Blocks = o.Blocks AndAlso Texts = o.Texts AndAlso Dims = o.Dims AndAlso
                   Layers = o.Layers AndAlso TitleBlock = o.TitleBlock AndAlso Other = o.Other AndAlso Tolerance = o.Tolerance AndAlso
                   AlignShift = o.AlignShift AndAlso FoldWidth = o.FoldWidth AndAlso IgnoreCase = o.IgnoreCase AndAlso SkipHidden = o.SkipHidden AndAlso
                   SkipNamed = o.SkipNamed AndAlso String.Equals(LayerNames, o.LayerNames, StringComparison.Ordinal)
        End Function

        Public Function Summary() As String
            Dim t As New List(Of String)()
            If Geometry Then t.Add(Loc.T("Hình học"))
            If Blocks Then t.Add(Loc.T("Block và thuộc tính"))
            If Texts Then t.Add(Loc.T("Chữ"))
            If Dims Then t.Add(Loc.T("Kích thước"))
            If Layers Then t.Add(Loc.T("Lớp"))
            If TitleBlock Then t.Add(Loc.T("Khung tên"))
            If Other Then t.Add(Loc.T("Hatch và loại khác"))
            Dim g As New List(Of String)() From {Loc.T("Sai số") & " " & Tolerance.ToString("0.#####", CultureInfo.InvariantCulture)}
            If AlignShift Then g.Add(Loc.T("Dời cả bản vẽ"))
            If FoldWidth Then g.Add(Loc.T("Toàn góc / nửa góc"))
            If IgnoreCase Then g.Add(Loc.T("Hoa thường"))
            If SkipHidden Then g.Add(Loc.T("Lớp tắt, đóng băng"))
            If SkipNamed AndAlso LayerNames.Trim().Length > 0 Then g.Add(Loc.T("Lớp") & " " & LayerNames.Trim())
            Return Loc.T("Đối tượng") & ": " & If(t.Count > 0, String.Join(" · ", t), Loc.T("(chưa chọn)")) & "   |   " & Loc.T("Bỏ qua") & ": " & String.Join(", ", g)
        End Function
    End Class

    Friend Enum DwgDiffKind
        Changed = 1
        Added = 2
        Deleted = 3
        Moved = 4
    End Enum

    ''' <summary>Một chỗ khác nhau giữa hai bản vẽ, kèm các chữ để hiện trong bảng.</summary>
    Friend NotInheritable Class DwgDiff
        Public Kind As DwgDiffKind
        Public A As DwgEntity
        Public B As DwgEntity
        Public Where As String = ""
        Public Part As String = ""
        Public Subject As String = ""
        Public OldText As String = ""
        Public NewText As String = ""
    End Class

    ''' <summary>Dữ liệu của một bản vẽ đã so, dùng cho cửa sổ Preview. ShiftX/Y: B = A + độ dời.</summary>
    Friend NotInheritable Class DwgResult
        Public A As List(Of DwgEntity)
        Public B As List(Of DwgEntity)
        Public ReadOnly Diffs As New List(Of DwgDiff)()
        Public ShiftX As Double
        Public ShiftY As Double
    End Class

    ''' <summary>So sánh bản vẽ .dwg: CAD lưu bản sao ra DXF, đọc đối tượng model space, ghép cặp rồi dựng danh sách khác biệt
    ''' và hai văn bản (mỗi đối tượng một dòng, dùng cho báo cáo HTML). Không ghi gì vào file gốc.</summary>
    Public NotInheritable Class DwgCompare
        Public Const TypeName As String = "Bản vẽ CAD"

        Private ReadOnly _opt As DwgOptions
        Private ReadOnly _tol As Double
        Private _shift As Tuple(Of Double, Double)

        Private Sub New(opt As DwgOptions)
            _opt = opt
            _tol = Math.Max(0.000001, opt.Tolerance)
        End Sub

        Public Shared Function IsDrawing(path As String) As Boolean
            Return String.Equals(IO.Path.GetExtension(path), ".dwg", StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary>So các cặp bản vẽ; một phần tử của cặp là Nothing nghĩa là chỉ có ở một bên. CAD chỉ mở một lần cho cả danh sách.</summary>
        Public Shared Function Run(pairs As List(Of Tuple(Of String, String, String)), progress As Action(Of String), opt As DwgOptions) As List(Of CompareItem)
            Dim report As Action(Of String) = Sub(m) If progress IsNot Nothing Then progress(m)
            Dim result As New List(Of CompareItem)()
            If pairs.Count = 0 Then Return result
            If opt Is Nothing Then opt = New DwgOptions()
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
                        result.Add(New DwgCompare(opt).BuildItem(p.Item1, ea, eb))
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

        ' Đối tượng có thuộc phạm vi so không (mục Đối tượng và mục bỏ qua theo lớp)
        Private Function Included(e As DwgEntity, namedLayers As List(Of Text.RegularExpressions.Regex)) As Boolean
            If _opt.SkipHidden AndAlso e.Hidden Then Return False
            If namedLayers.Any(Function(r) r.IsMatch(e.Layer)) Then Return False
            Select Case e.Kind
                Case "Block" : Return If(e.IsTitle, _opt.TitleBlock, _opt.Blocks)
                Case "Chữ", "Chữ nhiều dòng", "Đường dẫn chú thích" : Return _opt.Texts
                Case "Kích thước" : Return _opt.Dims
                Case "Đường", "Đường tròn", "Cung", "Polyline", "Vùng tô" : Return _opt.Geometry
                Case Else : Return _opt.Other
            End Select
        End Function

        ''' <summary>Dựng một dòng kết quả từ đối tượng hai bên (Nothing = không có file bên đó).</summary>
        Private Function BuildItem(name As String, allA As List(Of DwgEntity), allB As List(Of DwgEntity)) As CompareItem
            Dim names As New List(Of Text.RegularExpressions.Regex)()
            If _opt.SkipNamed Then
                For Each n As String In _opt.LayerNames.Split({","c}, StringSplitOptions.RemoveEmptyEntries)
                    If n.Trim().Length = 0 Then Continue For
                    names.Add(New Text.RegularExpressions.Regex("^" & Text.RegularExpressions.Regex.Escape(n.Trim()).Replace("\*", ".*") & "$",
                                                                Text.RegularExpressions.RegexOptions.IgnoreCase))
                Next
            End If
            Dim ea As List(Of DwgEntity) = allA?.Where(Function(e) Included(e, names)).ToList()
            Dim eb As List(Of DwgEntity) = allB?.Where(Function(e) Included(e, names)).ToList()

            Dim data As New DwgResult With {.A = If(allA, New List(Of DwgEntity)()), .B = If(allB, New List(Of DwgEntity)())}
            Dim item As New CompareItem With {
                .Name = name, .TypeName = TypeName, .Drawing = data,
                .LinesA = If(ea Is Nothing, 0, ea.Count), .LinesB = If(eb Is Nothing, 0, eb.Count)
            }
            If ea Is Nothing OrElse eb Is Nothing Then
                Dim sorted As List(Of DwgEntity) = Ordered(If(ea, eb)).ToList()
                Dim only As String = String.Join(vbCrLf, sorted.Select(Function(x) Line(x)))
                If ea Is Nothing Then item.TextB = only Else item.TextA = only
                item.Status = If(ea Is Nothing, CmpStatus.OnlyB, CmpStatus.OnlyA)
                For Each e As DwgEntity In sorted
                    data.Diffs.Add(Describe(If(ea Is Nothing, Nothing, e), If(ea Is Nothing, e, Nothing)))
                Next
                Return item
            End If

            Dim handleMode As Boolean = False
            Dim pairs As List(Of Pair) = Match(ea, eb, handleMode)
            If _shift IsNot Nothing Then
                data.ShiftX = _shift.Item1
                data.ShiftY = _shift.Item2
            End If

            Dim sa As New StringBuilder()
            Dim sb As New StringBuilder()
            For Each p As Pair In pairs.OrderBy(Function(x) SortKey(If(x.A, x.B)), StringComparer.Ordinal)
                If p.A IsNot Nothing AndAlso p.B IsNot Nothing Then
                    Dim same As Boolean = SameEntity(p.A, p.B)
                    Dim lineA As String = Line(p.A)
                    sa.AppendLine(lineA)
                    ' Cặp bằng nhau thì ghi cùng một dòng để báo cáo không tô khác
                    sb.AppendLine(If(same, lineA, Line(p.B)))
                    If Not same Then data.Diffs.Add(Describe(p.A, p.B))
                ElseIf p.A IsNot Nothing Then
                    sa.AppendLine(Line(p.A))
                    data.Diffs.Add(Describe(p.A, Nothing))
                Else
                    sb.AppendLine(Line(p.B))
                    data.Diffs.Add(Describe(Nothing, p.B))
                End If
            Next
            item.TextA = sa.ToString()
            item.TextB = sb.ToString()
            item.Status = If(data.Diffs.Count = 0, CmpStatus.Same, CmpStatus.Different)
            If item.Status = CmpStatus.Different Then
                Dim how As String = String.Join(", ", pairs.Where(Function(x) x.How.Length > 0).GroupBy(Function(x) x.How).
                                                Select(Function(g) g.Count() & " " & Loc.T(g.Key)))
                Dim note As String = String.Format(Loc.T("Sửa {0}, thêm {1}, xóa {2} · ghép theo: {3}"),
                                                   data.Diffs.Where(Function(d) d.Kind = DwgDiffKind.Changed OrElse d.Kind = DwgDiffKind.Moved).Count(),
                                                   data.Diffs.Where(Function(d) d.Kind = DwgDiffKind.Added).Count(),
                                                   data.Diffs.Where(Function(d) d.Kind = DwgDiffKind.Deleted).Count(), how)
                If Not handleMode Then note = Loc.T("Bản vẽ vẽ lại (handle không khớp)") & " · " & note
                If _shift IsNot Nothing Then note &= " · " & String.Format(Loc.T("đã căn lại độ dời ({0}, {1})"), F(_shift.Item1), F(_shift.Item2))
                item.Note = note
            End If
            Return item
        End Function

        ' ---- Mô tả một chỗ khác ----
        Private Function Describe(a As DwgEntity, b As DwgEntity) As DwgDiff
            Dim e As DwgEntity = If(b, a)
            Dim d As New DwgDiff With {.A = a, .B = b, .Subject = SubjectOf(e)}
            d.Where = Loc.T("Lớp") & " " & e.Layer & " · (" & F(e.X) & ", " & F(e.Y) & ")"
            If a Is Nothing OrElse b Is Nothing Then
                d.Kind = If(a Is Nothing, DwgDiffKind.Added, DwgDiffKind.Deleted)
                d.Part = Loc.T("Cả đối tượng")
                Dim value As String = String.Join(", ", e.Fields.Where(Function(f) f.Nums Is Nothing AndAlso f.Text.Length > 0 AndAlso f.Name <> "Nội dung block").
                                                  Take(4).Select(Function(f) f.Text))
                If value.Length = 0 Then value = Loc.T(e.Kind)
                If a Is Nothing Then d.NewText = value Else d.OldText = value
                Return d
            End If

            Dim parts As New List(Of String)(), olds As New List(Of String)(), news As New List(Of String)()
            Dim onlyPosition As Boolean = True
            If _opt.Layers AndAlso Not String.Equals(a.Layer, b.Layer, StringComparison.OrdinalIgnoreCase) Then
                parts.Add(Loc.T("Lớp")) : olds.Add(a.Layer) : news.Add(b.Layer)
                onlyPosition = False
            End If
            Dim fb As New Dictionary(Of String, DwgField)(StringComparer.OrdinalIgnoreCase)
            For Each f As DwgField In b.Fields
                fb(f.Name) = f
            Next
            For Each f As DwgField In a.Fields
                Dim g As DwgField = Nothing
                If fb.TryGetValue(f.Name, g) Then
                    fb.Remove(f.Name)
                    If SameField(f, g) Then Continue For
                End If
                If g Is Nothing OrElse f.Nums Is Nothing OrElse f.Axes.Length = 0 OrElse f.Axes(0) = 0 Then onlyPosition = False
                parts.Add(Loc.T(f.Name))
                If f.Name = "Nội dung block" Then
                    olds.Add("—") : news.Add(Loc.T("đã đổi"))
                Else
                    olds.Add(ValueText(f)) : news.Add(If(g Is Nothing, "—", ValueText(g)))
                End If
            Next
            For Each g As DwgField In fb.Values
                onlyPosition = False
                parts.Add(Loc.T(g.Name)) : olds.Add("—") : news.Add(ValueText(g))
            Next
            d.Kind = If(onlyPosition AndAlso parts.Count > 0, DwgDiffKind.Moved, DwgDiffKind.Changed)
            d.Part = String.Join(", ", parts)
            d.OldText = String.Join(" · ", olds)
            d.NewText = String.Join(" · ", news)
            Return d
        End Function

        Private Shared Function SubjectOf(e As DwgEntity) As String
            If e.DeviceKey.Length > 0 Then Return String.Join(" ", e.DeviceKey.Split("|"c).Where(Function(s) s.Length > 0))
            If e.Block.Length > 0 AndAlso Not e.Block.StartsWith("*", StringComparison.Ordinal) Then Return e.Block
            Dim t As DwgField = e.Fields.FirstOrDefault(Function(f) f.Name = "Chữ")
            If t IsNot Nothing AndAlso t.Text.Length > 0 Then Return If(t.Text.Length > 30, t.Text.Substring(0, 30) & "…", t.Text)
            Return Loc.T(e.Kind)
        End Function

        ' ---- So giá trị ----
        Private Function Norm(s As String) As String
            If _opt.FoldWidth Then s = s.Normalize(NormalizationForm.FormKC)
            If _opt.IgnoreCase Then s = s.ToUpperInvariant()
            Return s
        End Function

        Private Function LayerKey(e As DwgEntity) As String
            Return If(_opt.Layers, e.Layer, "")
        End Function

        Private Function SameField(x As DwgField, y As DwgField) As Boolean
            If x.Nums Is Nothing Then Return y.Nums Is Nothing AndAlso String.Equals(Norm(x.Text), Norm(y.Text), StringComparison.Ordinal)
            If y.Nums Is Nothing OrElse x.Nums.Length <> y.Nums.Length Then Return False
            For j As Integer = 0 To x.Nums.Length - 1
                Dim off As Double = 0
                If _shift IsNot Nothing Then off = If(x.Axes(j) = 1, _shift.Item1, If(x.Axes(j) = 2, _shift.Item2, 0))
                If Math.Abs(y.Nums(j) - off - x.Nums(j)) > _tol Then Return False
            Next
            Return True
        End Function

        Private Function SameEntity(a As DwgEntity, b As DwgEntity) As Boolean
            If a.Kind <> b.Kind OrElse a.Fields.Count <> b.Fields.Count Then Return False
            If Not String.Equals(a.Block, b.Block, StringComparison.OrdinalIgnoreCase) Then Return False
            If Not String.Equals(LayerKey(a), LayerKey(b), StringComparison.OrdinalIgnoreCase) Then Return False
            For i As Integer = 0 To a.Fields.Count - 1
                If a.Fields(i).Name <> b.Fields(i).Name OrElse Not SameField(a.Fields(i), b.Fields(i)) Then Return False
            Next
            Return True
        End Function

        ' ---- Ghép cặp: handle → giống hệt → ký hiệu thiết bị → cùng nội dung khác chỗ → cùng loại gần nhất ----
        Private Function Match(ea As List(Of DwgEntity), eb As List(Of DwgEntity), ByRef handleMode As Boolean) As List(Of Pair)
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
            _shift = Nothing
            If handleMode Then
                Dim usedA As New HashSet(Of DwgEntity)(candidates.Select(Function(x) x.A))
                Dim usedB As New HashSet(Of DwgEntity)(candidates.Select(Function(x) x.B))
                result.AddRange(candidates)
                restA.RemoveAll(Function(x) usedA.Contains(x))
                restB.RemoveAll(Function(x) usedB.Contains(x))
            ElseIf _opt.AlignShift Then
                _shift = FindShift(ea, eb)
            End If

            Dim dx As Double = If(_shift Is Nothing, 0, _shift.Item1)
            Dim dy As Double = If(_shift Is Nothing, 0, _shift.Item2)
            Dim dist As Func(Of DwgEntity, DwgEntity, Double) =
                Function(a, b) Math.Sqrt((b.X - dx - a.X) ^ 2 + (b.Y - dy - a.Y) ^ 2)
            Dim sameGroup As Func(Of DwgEntity, String) = Function(e) e.Kind & "|" & e.Block & "|" & LayerKey(e)

            ' Giống hệt (so theo sai số): gom theo loại, block, lớp để không so mọi cặp
            Take(result, restA, restB, sameGroup, Function(a, b) SameEntity(a, b), dist, Double.MaxValue, "")
            ' Cùng ký hiệu thiết bị
            Take(result, restA, restB, Function(e) If(e.DeviceKey.Length = 0, Nothing, Norm(e.DeviceKey)), Function(a, b) True, dist, Double.MaxValue, "ký hiệu")
            ' Cùng nội dung (chữ, thuộc tính, kích cỡ) nhưng ở chỗ khác
            Take(result, restA, restB, Function(e) ContentKey(e), Function(a, b) True, dist, Double.MaxValue, "nội dung")
            ' Cùng loại, block, lớp ở gần nhất (trong 2% đường chéo bản vẽ)
            Take(result, restA, restB, sameGroup, Function(a, b) True, dist, Diagonal(ea) * 0.02, "vị trí")
            ' Đối tượng đổi lớp: cùng loại và block, đúng chỗ
            Take(result, restA, restB, Function(e) e.Kind & "|" & e.Block, Function(a, b) True, dist, _tol * 10, "vị trí")

            result.AddRange(restA.Select(Function(x) New Pair With {.A = x}))
            result.AddRange(restB.Select(Function(x) New Pair With {.B = x}))
            Return result
        End Function

        ' Ghép trong từng nhóm khóa: mỗi đối tượng A lấy đối tượng B gần nhất thỏa điều kiện
        Private Sub Take(result As List(Of Pair), restA As List(Of DwgEntity), restB As List(Of DwgEntity),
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
                        If d <= _tol Then Exit For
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
        Private Function FindShift(ea As List(Of DwgEntity), eb As List(Of DwgEntity)) As Tuple(Of Double, Double)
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
            If Math.Abs(mx) <= _tol AndAlso Math.Abs(my_) <= _tol Then Return Nothing
            Dim agree As Integer = 0
            For i As Integer = 0 To dxs.Count - 1
                If Math.Abs(dxs(i) - mx) <= _tol AndAlso Math.Abs(dys(i) - my_) <= _tol Then agree += 1
            Next
            Return If(agree * 2 >= dxs.Count, Tuple.Create(mx, my_), Nothing)
        End Function

        ' Mọi thứ trừ tọa độ: loại, block, lớp, chuỗi và các số không phải vị trí
        Private Function ContentKey(e As DwgEntity) As String
            Dim sb As StringBuilder = New StringBuilder(e.Kind).Append("|"c).Append(e.Block).Append("|"c).Append(LayerKey(e))
            For Each f As DwgField In e.Fields
                sb.Append("|"c)
                If f.Nums Is Nothing Then
                    sb.Append(Norm(f.Text))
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

        Private Shared Function ValueText(f As DwgField) As String
            If f.Nums Is Nothing Then Return f.Text
            If f.Axes.Length >= 2 AndAlso f.Axes(0) = 1 Then
                Dim pts As New List(Of String)()
                For i As Integer = 0 To f.Nums.Length - 2 Step 2
                    pts.Add("(" & DwgCompare.F(f.Nums(i)) & ", " & DwgCompare.F(f.Nums(i + 1)) & ")")
                Next
                Return String.Join(" ", pts)
            End If
            Return String.Join(", ", f.Nums.Select(Function(n) DwgCompare.F(n)))
        End Function

        ' Một đối tượng một dòng
        Private Shared Function Line(e As DwgEntity) As String
            Dim sb As New StringBuilder()
            sb.Append("[").Append(Loc.T(e.Kind)).Append("]")
            If e.Block.Length > 0 Then sb.Append(" ").Append(e.Block)
            sb.Append(" · ").Append(Loc.T("Lớp")).Append(" ").Append(e.Layer)
            For Each f As DwgField In e.Fields
                If f.Nums IsNot Nothing AndAlso f.Nums.Length = 0 Then Continue For
                sb.Append(" | ").Append(Loc.T(f.Name)).Append("=").Append(ValueText(f))
            Next
            Return sb.ToString()
        End Function
    End Class

End Namespace
