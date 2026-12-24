Imports System.Net
Imports System.Text

Namespace Core

    ''' <summary>Một component trong báo cáo khác biệt.</summary>
    Public Class ReportFile
        Public Property Name As String
        Public Property TypeName As String = ""
        ''' <summary>Dòng ghi chú trạng thái (ví dụ "Chỉ có ở B"), rỗng nếu là Khác nhau.</summary>
        Public Property StatusNote As String = ""
        ''' <summary>Ghi chú thêm sau dòng tóm tắt (ví dụ phần giao diện chưa đọc được cụ thể).</summary>
        Public Property Note As String = ""
        Public Property LinesA As Integer
        Public Property LinesB As Integer
        ''' <summary>LastWriteTime của file bên Mới, chỉ ghi khi báo cáo gộp nhiều file không có thẻ File riêng cho từng file.</summary>
        Public Property WrittenB As DateTime? = Nothing
        Public Property Result As DiffResult
        ''' <summary>Ngôn ngữ tô màu do người dùng chọn, Nothing = theo đuôi file.</summary>
        Public Property Language As CodeLang? = Nothing
    End Class

    ''' <summary>Thông tin hai bên ở đầu báo cáo.</summary>
    Public Class ReportInfo
        Public Property CaptionA As String = "File A · Cũ"
        Public Property NameA As String = ""
        Public Property DirA As String = ""
        Public Property TimeA As DateTime? = Nothing
        Public Property CaptionB As String = "File B · Mới"
        Public Property NameB As String = ""
        Public Property DirB As String = ""
        Public Property TimeB As DateTime? = Nothing
        ''' <summary>Các mục Bỏ qua đang bật (đã dịch), rỗng nếu không có.</summary>
        Public Property IgnoreNote As String = ""
    End Class

    ''' <summary>Tạo báo cáo khác biệt dạng một file HTML tự chứa (nền trắng, hai cột Cũ | Mới, phần giống nhau thu gọn).</summary>
    Public NotInheritable Class ReportBuilder
        Private Sub New()
        End Sub

        Private Shared ReadOnly Property Context As Integer
            Get
                Return AppSettings.Current.ContextLines
            End Get
        End Property

        ''' <summary>Tên các ô Bỏ qua đang bật (đã dịch), cách nhau bằng dấu phẩy; rỗng nếu không có.</summary>
        Public Shared Function DescribeIgnore(opt As DiffOptions) As String
            Dim parts As New List(Of String)()
            If opt IsNot Nothing Then
                If opt.IgnoreSpace Then parts.Add(Loc.T("Khoảng trắng đầu/cuối"))
                If opt.IgnoreCase Then parts.Add(Loc.T("Hoa thường"))
                If opt.IgnoreBlank Then parts.Add(Loc.T("Dòng trống"))
                If opt.IgnoreComment Then parts.Add(Loc.T("Dòng chú thích, comment"))
            End If
            Return String.Join(", ", parts)
        End Function

        Private Shared Function E(s As String) As String
            Return WebUtility.HtmlEncode(If(s, ""))
        End Function

        Private Shared Function T(s As String) As String
            Return E(Loc.T(s))
        End Function

        Private Shared Function Code(s As String) As String
            Return E(If(s, "").Replace(vbTab, "    "))
        End Function

        ' Báo cáo luôn dùng bộ màu VS Code Light, không theo Giao diện code đang chọn trong Cài đặt
        Private Const ReportPreset As String = AppSettings.VsCodeLight
        Private Shared ReadOnly KindClass As String() = {"", "k", "c", "s", "u", "d"}

        ''' <summary>CSS màu code của báo cáo (VS Code Light): màu chữ thường cho ô code và một lớp cho mỗi loại token.</summary>
        Private Shared Function CodeCss() As String
            Dim sb As New StringBuilder()
            Dim keys As String() = {"Normal", "Keyword", "Comment", "String", "Number", "Directive"}
            For i As Integer = 0 To keys.Length - 1
                Dim st As TokenStyle = AppSettings.PresetStyle(ReportPreset, keys(i), False)
                Dim rule As String = "color:" & st.Fore & If(st.Bold, ";font-weight:bold", "") & If(st.Italic, ";font-style:italic", "")
                If i = 0 Then
                    sb.Append("td.t{").Append(rule).Append("}")
                Else
                    sb.Append("td.t .").Append(KindClass(i)).Append("{").Append(rule).Append("}")
                End If
            Next
            Return sb.ToString()
        End Function

        ''' <summary>HTML của một dòng code: tô màu cú pháp trên cả dòng, đoạn khác biệt trong dòng bọc bằng b.hl.</summary>
        Private Shared _lang As CodeLang = CodeLang.Vba
        Private Shared _oldSt As Dictionary(Of Integer, LexState)
        Private Shared _newSt As Dictionary(Of Integer, LexState)

        Private Shared Function StateOfLine(d As Dictionary(Of Integer, LexState), no As Integer) As LexState
            Dim st As LexState
            If d IsNot Nothing Then d.TryGetValue(no, st)
            Return st
        End Function

        Private Shared Function CodeHtml(text As String, segs As List(Of DiffSegment), lexState As LexState) As String
            Dim full As String
            Dim changed As Boolean()
            If segs IsNot Nothing AndAlso segs.Count > 0 Then
                Dim sbFull As New StringBuilder()
                For Each s As DiffSegment In segs
                    sbFull.Append(If(s.Text, "").Replace(vbTab, "    "))
                Next
                full = sbFull.ToString()
                changed = New Boolean(full.Length - 1) {}
                Dim pos As Integer = 0
                For Each s As DiffSegment In segs
                    Dim len As Integer = If(s.Text, "").Replace(vbTab, "    ").Length
                    If s.Changed Then
                        For k As Integer = pos To pos + len - 1
                            changed(k) = True
                        Next
                    End If
                    pos += len
                Next
            Else
                full = If(text, "").Replace(vbTab, "    ")
                changed = New Boolean(full.Length - 1) {}
            End If
            If full.Length = 0 Then Return ""

            Dim kinds As Integer() = New Integer(full.Length - 1) {}
            For Each sp As TokenSpan In CodeLexer.Tokenize(full, _lang, lexState)
                For k As Integer = sp.Start To Math.Min(sp.Start + sp.Length, full.Length) - 1
                    kinds(k) = CInt(sp.Kind)
                Next
            Next

            Dim sb As New StringBuilder()
            Dim i As Integer = 0
            While i < full.Length
                Dim j As Integer = i + 1
                While j < full.Length AndAlso kinds(j) = kinds(i) AndAlso changed(j) = changed(i)
                    j += 1
                End While
                Dim h As String = E(full.Substring(i, j - i))
                If kinds(i) > 0 AndAlso kinds(i) < KindClass.Length Then h = "<span class=""" & KindClass(kinds(i)) & """>" & h & "</span>"
                If changed(i) Then h = "<b class=""hl"">" & h & "</b>"
                sb.Append(h)
                i = j
            End While
            Return sb.ToString()
        End Function

        Private Shared Function Stamp(value As DateTime?) As String
            Return If(value.HasValue, value.Value.ToString("yyyy/MM/dd HH:mm:ss"), "-")
        End Function

        Public Shared Function Build(info As ReportInfo, files As List(Of ReportFile)) As String
            Dim sb As New StringBuilder()
            sb.Append("<!DOCTYPE html><html lang=""").Append(If(Loc.IsJa, "ja", "vi")).AppendLine("""><head><meta charset=""utf-8"">")
            sb.AppendLine("<meta name=""viewport"" content=""width=device-width, initial-scale=1"">")
            sb.AppendLine("<meta name=""color-scheme"" content=""light"">")
            sb.Append("<title>VbaSync Diff report</title><style>").Append(Css.Replace("{UI}", "'" & Loc.FontName & "'")).Append(CodeCss()).Append("</style></head><body>")
            sb.Append("<div class=""tools"" hidden><button type=""button"" id=""zo"" title=""").Append(T("Thu nhỏ chữ")).Append(""">A−</button><span id=""pct"">100%</span>")
            sb.Append("<button type=""button"" id=""zi"" title=""").Append(T("Phóng to chữ")).Append(""">A+</button><button type=""button"" id=""zr"" title=""").Append(T("Về cỡ chữ mặc định (Ctrl+0)")).AppendLine(""">↺</button></div><div class=""wrap"">")

            sb.Append("<h1>VbaSync <span>Diff report</span></h1><div class=""meta"">")
            sb.Append(E(Loc.T("Tạo lúc " & DateTime.Now.ToString("yyyy/MM/dd HH:mm:ss"))))
            If info.IgnoreNote.Length > 0 Then sb.Append(" · ").Append(E(Loc.T("Bỏ qua") & ": " & info.IgnoreNote))
            sb.AppendLine("</div>")

            sb.AppendLine("<section class=""files"">")
            AppendCard(sb, info.CaptionA, info.NameA, info.DirA, info.TimeA)
            AppendCard(sb, info.CaptionB, info.NameB, info.DirB, info.TimeB)
            sb.AppendLine("</section>")

            If files.Count > 1 Then
                sb.Append("<nav class=""toc""><b>").Append(E(Loc.T(files.Count & " component có khác biệt"))).AppendLine("</b>")
                For i As Integer = 0 To files.Count - 1
                    sb.Append("<a href=""#f").Append(i + 1).Append(""">").Append(E(files(i).Name)).Append(" <em>").Append(E(Summary(files(i)))).AppendLine("</em></a>")
                Next
                sb.AppendLine("</nav>")
            End If

            For i As Integer = 0 To files.Count - 1
                AppendFile(sb, files(i), i + 1)
            Next
            sb.Append("</div><script>").Append(Js).AppendLine("</script></body></html>")
            Return sb.ToString()
        End Function

        Private Shared Sub AppendCard(sb As StringBuilder, caption As String, name As String, dir As String, written As DateTime?)
            sb.Append("<div class=""f""><small>").Append(T(caption)).Append("</small><b>").Append(E(name)).Append("</b>")
            sb.Append("<div class=""p"">").Append(E(dir)).Append("</div>")
            If written.HasValue Then sb.Append("<div class=""p"">LastWriteTime:  ").Append(Stamp(written)).Append("</div>")
            sb.AppendLine("</div>")
        End Sub

        Private Shared Function Summary(rf As ReportFile) As String
            If rf.StatusNote.Length > 0 Then Return Loc.T(rf.StatusNote)
            Dim parts As New List(Of String)()
            Dim r As DiffResult = rf.Result
            If r IsNot Nothing Then
                If r.ModifiedCount > 0 Then parts.Add(Loc.T("Đã sửa") & " " & r.ModifiedCount)
                If r.AddedCount > 0 Then parts.Add(Loc.T("Thêm") & " " & r.AddedCount)
                If r.DeletedCount > 0 Then parts.Add(Loc.T("Xóa") & " " & r.DeletedCount)
                If r.MovedCount > 0 Then parts.Add(Loc.T("Di chuyển") & " " & r.MovedCount)
            End If
            If rf.Note.Length > 0 Then parts.Add(Loc.T(rf.Note))
            Return If(parts.Count = 0, Loc.T("Hai bên giống nhau"), String.Join(" · ", parts))
        End Function

        Private Shared Function Icon(kind As String) As String
            Dim d As String
            Select Case kind
                Case "mod" : d = "M5.5 7.5H14.5M5.5 12.5H14.5M12 4.5L8 15.5"
                Case "add" : d = "M10 4.5V15.5M4.5 10H15.5"
                Case "del" : d = "M4.5 10H15.5"
                Case Else : d = "M4.5 7H15M12 4L15.2 7L12 10M15.5 13H5M8 10L4.8 13L8 16"
            End Select
            Return "<svg viewBox=""0 0 20 20"" fill=""none"" stroke=""currentColor"" stroke-width=""2.2"" stroke-linecap=""round"" stroke-linejoin=""round""><path d=""" & d & """/></svg>"
        End Function

        ''' <summary>Một mục ký hiệu màu + "Đã sửa n dòng" (không nền).</summary>
        Private Shared Function StatItem(kind As String, count As Integer, label As String) As String
            Return "<span class=""s " & kind & """>" & Icon(kind) & E(Loc.T(label)) & " " & E(Loc.T(count & " dòng")) & "</span>"
        End Function

        Private Shared Sub AppendFile(sb As StringBuilder, rf As ReportFile, index As Integer)
            Dim rows As List(Of DiffRow) = If(rf.Result Is Nothing, New List(Of DiffRow)(), rf.Result.Rows)
            Dim hasDiff As Boolean = rf.Result IsNot Nothing AndAlso rf.Result.Hunks.Count > 0
            _lang = If(rf.Language.HasValue, rf.Language.Value, CodeLexer.LangOf(rf.Name))
            _oldSt = CodeLexer.StatesOf(rows, 0, _lang)
            _newSt = CodeLexer.StatesOf(rows, 1, _lang)
            Dim lastNo As Integer = 0
            For Each row As DiffRow In rows
                lastNo = Math.Max(lastNo, Math.Max(row.OldNo, row.NewNo))
            Next
            ' --dg: bề rộng cột số theo số chữ số của file
            sb.Append("<section class=""file"" style=""--dg:").Append(Math.Max(2, lastNo.ToString().Length)).Append("ch""><div class=""chead""><h2 id=""f").Append(index).Append(""">").Append(E(rf.Name)).Append(" <small>")
            Dim bits As New List(Of String)()
            If rf.TypeName.Length > 0 Then bits.Add(rf.TypeName)
            bits.Add(Loc.T("A " & rf.LinesA & " dòng"))
            bits.Add(Loc.T("B " & rf.LinesB & " dòng"))
            If rf.StatusNote.Length > 0 Then bits.Add(Loc.T(rf.StatusNote))
            If rf.WrittenB.HasValue Then bits.Add("LastWriteTime:  " & Stamp(rf.WrittenB))
            sb.Append(E(String.Join(" · ", bits))).Append("</small>")
            If hasDiff Then
                Dim hunkCount As Integer = 0
                For i As Integer = 0 To rows.Count - 1
                    If rows(i).Kind <> RowKind.Same AndAlso (i = 0 OrElse rows(i - 1).Kind = RowKind.Same) Then hunkCount += 1
                Next
                sb.Append("<span class=""sp""><label class=""hs""><input type=""checkbox"" class=""wrcb""> ").Append(T("Tự xuống dòng")).Append("</label>")
                sb.Append("<label class=""hs""><input type=""checkbox"" class=""hscb"" checked> ").Append(T("Ẩn dòng giống nhau")).Append("</label>")
                sb.Append("<span class=""nav""><button type=""button"" class=""nv"" data-d=""f"" title=""").Append(T("Đoạn khác biệt đầu")).Append(""">⏮</button>")
                sb.Append("<button type=""button"" class=""nv"" data-d=""-1"" title=""").Append(T("Đoạn khác biệt trước")).Append(""">▲</button>")
                sb.Append("<button type=""button"" class=""nv"" data-d=""1"" title=""").Append(T("Đoạn khác biệt sau")).Append(""">▼</button>")
                sb.Append("<button type=""button"" class=""nv"" data-d=""l"" title=""").Append(T("Đoạn khác biệt cuối")).Append(""">⏭</button>")
                sb.Append("<b class=""pos"" data-n=""").Append(hunkCount).Append(""">1 / ").Append(hunkCount).Append("</b></span></span>")
            End If
            sb.AppendLine("</h2>")

            If Not hasDiff Then
                sb.Append("<p class=""same"">").Append(T("Hai bên giống nhau")).AppendLine("</p></div></section>")
                Return
            End If

            sb.Append("<div class=""sum"">")
            Dim r As DiffResult = rf.Result
            If r.ModifiedCount > 0 Then sb.Append(StatItem("mod", r.ModifiedCount, "Đã sửa"))
            If r.AddedCount > 0 Then sb.Append(StatItem("add", r.AddedCount, "Thêm"))
            If r.DeletedCount > 0 Then sb.Append(StatItem("del", r.DeletedCount, "Xóa"))
            If r.MovedCount > 0 Then sb.Append(StatItem("mov", r.MovedCount, "Di chuyển"))
            sb.AppendLine("</div></div>")

            Dim keep(rows.Count - 1) As Boolean
            For i As Integer = 0 To rows.Count - 1
                If rows(i).Kind = RowKind.Same Then Continue For
                For k As Integer = Math.Max(0, i - Context) To Math.Min(rows.Count - 1, i + Context)
                    keep(k) = True
                Next
            Next

            Dim left As New StringBuilder(), right As New StringBuilder()
            Dim i2 As Integer = 0
            Do While i2 < rows.Count
                If keep(i2) Then
                    AppendRow(left, right, rows(i2), False, rows(i2).Kind <> RowKind.Same AndAlso (i2 = 0 OrElse rows(i2 - 1).Kind = RowKind.Same))
                    i2 += 1
                Else
                    Dim n As Integer = 0
                    Dim farL As New StringBuilder(), farR As New StringBuilder()
                    Do While i2 < rows.Count AndAlso Not keep(i2)
                        AppendRow(farL, farR, rows(i2), True, False)
                        n += 1
                        i2 += 1
                    Loop
                    Dim skip As String = "<tr class=""skip""><td colspan=""3""><span>&lt; ... " & E(Loc.T(n & " dòng giống nhau")) & " ... &gt;</span></td></tr>"
                    left.AppendLine(skip).Append(farL.ToString())
                    right.AppendLine(skip).Append(farR.ToString())
                End If
            Loop
            Const TableHead As String = "<table><colgroup><col class=""cn""><col class=""ci""><col></colgroup><tbody>"
            sb.Append("<div class=""body""><div class=""col""><div class=""panes""><div class=""pane"">").Append(TableHead).Append(left.ToString()).Append("</tbody></table></div>")
            sb.Append("<div class=""pane"">").Append(TableHead).Append(right.ToString()).Append("</tbody></table></div></div>")
            sb.Append("<div class=""hbar""><div><i></i></div><div><i></i></div></div></div>")
            sb.AppendLine("<div class=""nb""><small>Compare<br>NavBar</small><canvas></canvas></div></div></section>")
        End Sub

        Private Shared Sub AppendRow(left As StringBuilder, right As StringBuilder, r As DiffRow, far As Boolean, hunk As Boolean)
            Dim lc As String = "", rc As String = "", li As String = "", ri As String = ""
            Select Case r.Kind
                Case RowKind.Modified
                    lc = "mod" : rc = "mod" : li = "mod" : ri = "mod"
                Case RowKind.Added
                    lc = "pad" : rc = "add" : ri = "add"
                Case RowKind.Deleted
                    lc = "del" : rc = "pad" : li = "del"
                Case RowKind.Moved
                    lc = If(r.OldNo > 0, "mov", "pad") : li = If(r.OldNo > 0, "mov", "")
                    rc = If(r.NewNo > 0, "mov", "pad") : ri = If(r.NewNo > 0, "mov", "")
            End Select
            Dim tr As String = If(far, "<tr class=""far"">", If(hunk, "<tr class=""hk"">", If(r.Kind <> RowKind.Same, "<tr class=""ch"">", "<tr>")))
            left.Append(tr)
            AppendSide(left, lc, If(r.OldNo > 0, r.OldNo.ToString(), ""), li, r.OldText, r.OldSegs, lc = "pad", StateOfLine(_oldSt, r.OldNo))
            left.AppendLine("</tr>")
            right.Append(tr)
            AppendSide(right, rc, If(r.NewNo > 0, r.NewNo.ToString(), ""), ri, r.NewText, r.NewSegs, rc = "pad", StateOfLine(_newSt, r.NewNo))
            right.AppendLine("</tr>")
        End Sub

        Private Shared Sub AppendSide(sb As StringBuilder, cls As String, no As String, icon As String, text As String, segs As List(Of DiffSegment), isPad As Boolean, lexState As LexState)
            Dim c As String = If(cls.Length > 0, " " & cls, "")
            sb.Append("<td class=""n").Append(c).Append(""">").Append(no).Append("</td><td class=""i").Append(c).Append(""">")
            If icon.Length > 0 Then sb.Append(ReportBuilder.Icon(icon))
            sb.Append("</td><td class=""t").Append(c).Append(""">")
            If Not isPad Then
                sb.Append(CodeHtml(text, segs, lexState))
            End If
            sb.Append("</td>")
        End Sub
        Private Const Css As String =
            "*{box-sizing:border-box}html{color-scheme:light;--fs:13.3px}body{margin:0;background:#fff;color:#1f2328;font-family:{UI},sans-serif;font-size:13px}button,input,select{font-family:inherit}" &
            ".wrap{padding:22px 24px 60vh}h1{font-size:20px;margin:0}h1 span{font-weight:400}" &
            ".meta,.f small,.p,.toc em,h2 small,td.n,p.same{color:#6b7280}.meta{margin:4px 0 16px}" &
            ".files{display:flex;gap:16px;margin-bottom:14px}.f{flex:1;border-left:2px solid #1f2328;padding-left:12px;min-width:0}.f small{display:block}.f b{font-size:14px;word-break:break-all}.p{font-size:12px;word-break:break-all}" &
            ".stats,.sum{display:flex;flex-wrap:wrap;gap:6px 22px;align-items:center}.stats{margin-bottom:14px}.sum{margin:2px 0 8px}" &
            ".s{display:inline-flex;align-items:center;gap:6px;font-weight:600}.s svg{width:18px;height:18px}.s.mod{color:#1D6FD1}.s.add{color:#1A7F37}.s.del{color:#CF222E}.s.mov{color:#7C4DCC}" &
            ".tools{position:sticky;top:0;z-index:5;background:#fff;border-bottom:1px solid #e5e7eb;padding:6px 24px;display:flex;gap:8px;align-items:center;justify-content:flex-end;font-size:12px}.tools[hidden]{display:none}" &
            ".tools button{border:1px solid #d0d5d3;background:#fff;border-radius:6px;height:26px;min-width:28px;cursor:pointer;font-size:13px}.tools button:hover{background:#f3f4f6}#pct{min-width:44px;text-align:center;font-weight:600}" &
            ".toc{border-top:1px solid #e5e7eb;border-bottom:1px solid #e5e7eb;padding:10px 0;margin-bottom:20px;display:flex;flex-direction:column;gap:3px}.toc b{font-weight:600;margin-bottom:4px}.toc a{color:#0B5CAD;text-decoration:none}.toc a:hover{text-decoration:underline}.toc em{font-style:normal;margin-left:8px}" &
            "section.file{margin-top:22px}.chead{position:sticky;top:var(--toolh,0px);z-index:4;background:#fff;padding:6px 0 4px;border-bottom:1px solid #eef0f2;margin-bottom:6px}h2{font-size:15px;margin:0 0 2px;display:flex;align-items:baseline;gap:10px;flex-wrap:wrap}h2 small{font-weight:400;margin-left:0}.chead .sum{margin:2px 0 0}" &
            ".sp{display:none;align-items:center;gap:16px;margin-left:auto;align-self:center}.file.js .sp{display:inline-flex}.nav{display:inline-flex;gap:4px;align-items:center}.nv{border:1px solid #d0d5d3;background:#fff;border-radius:6px;height:26px;width:32px;cursor:pointer;font-size:11px;color:#1f2328;padding:0}.nv:hover{background:#f3f4f6}.pos{margin-left:8px;min-width:48px;text-align:center;font-weight:600}" &
            "td.n,td.i{user-select:none;-webkit-user-select:none}" &
            "label.hs{font-size:12.5px;font-weight:400;display:inline-flex;align-items:center;gap:5px;cursor:pointer;user-select:none}" &
            ".body{display:flex;gap:10px;align-items:flex-start}.col{flex:1;min-width:0}.panes{display:flex;border:1px solid #e5e7eb;border-radius:4px}.nb{display:none;position:sticky;width:60px;flex:none;border:1px solid #e5e7eb;border-radius:4px;background:#fff;overflow:hidden}.file.js .nb{display:block}.nb small{display:block;font-size:10.5px;color:#6b7280;line-height:1.2;padding:3px 4px;border-bottom:1px solid #eef0f2}.nb canvas{display:block;width:100%;cursor:pointer}tr.cur td:first-child{box-shadow:inset 4px 0 0 #1f2328}.pane{flex:1 1 50%;min-width:0;overflow-x:auto}.pane+.pane{border-left:2px solid #cfd4d8}" &
            "table{border-collapse:separate;border-spacing:0;table-layout:auto;width:max-content;min-width:100%;font-family:Consolas,'Cascadia Mono','MS Gothic',monospace;font-size:var(--fs)}" &
            "td{padding:0 8px;height:calc(var(--fs)*1.65);white-space:pre;text-align:left;border-bottom:1px solid #f3f4f6}td.n{text-align:right;width:var(--dg,4ch);min-width:var(--dg,4ch);padding:0 2px 0 3px}" &
            "td.i{padding:0;text-align:center;vertical-align:middle;line-height:0;width:calc(var(--fs)*1.05);min-width:calc(var(--fs)*1.05)}td.i svg{width:calc(var(--fs)*1.05);height:calc(var(--fs)*1.05)}td.t{width:100%}" &
            "td.n,td.i{position:sticky;left:0;z-index:2;background:#f7f8f9}td.i{left:var(--nw,calc(var(--dg,4ch) + 5px));border-right:1px solid #e5e7eb}tr.skip span{position:sticky;left:8px}" &
            ".hbar{display:none;position:sticky;bottom:0;z-index:3;background:#fff;border:1px solid #e5e7eb;border-top:0}.file.js .hbar.ov{display:flex}.hbar div{flex:1 1 50%;min-width:0;overflow-x:scroll}.hbar div+div{border-left:2px solid #cfd4d8}.hbar i{display:block;height:1px}.file.js .pane{scrollbar-width:none}.file.js .pane::-webkit-scrollbar{display:none}" &
            ".file.wr table{table-layout:fixed;width:100%}.file.wr col.cn{width:calc(var(--dg,4ch) + 5px)}.file.wr col.ci{width:calc(var(--fs)*1.05)}.file.wr td.t{white-space:pre-wrap;overflow-wrap:anywhere}" &
            "td.mod{background:#EAF3FF}td.del{background:#FFEBEC}td.add{background:#E8F7EC}td.mov{background:#F1EBFC}td.pad{background:#F6F7F8}" &
            "td.i.mod{color:#1D6FD1}td.i.del{color:#CF222E}td.i.add{color:#1A7F37}td.i.mov{color:#7C4DCC}b.hl{font-weight:inherit;background:#B9D8FF}" &
            "tr.skip td{background:#fafafa;color:#6b7280;font-family:{UI},sans-serif;font-size:12px}" &
            ".file:not(.js) tr.skip{display:none}.file.js:not(.showall) tr.far{display:none}.file.js.showall tr.skip{display:none}" &
            "@media print{.tools,.sp,.file.js .sp,.nb,.file.js .nb,.hbar,.file.js .hbar.ov{display:none!important}td.n,td.i{position:static}tr.cur td:first-child{box-shadow:none}.chead{position:static}.wrap{padding:0}tr{page-break-inside:avoid}}"

        ''' <summary>Zoom chữ bằng Ctrl + cuộn chuột / nút, ẩn-hiện dòng giống nhau theo từng component, điều hướng đoạn khác biệt, vạch đen đoạn đang xem, Compare NavBar, mỗi khung cuộn ngang riêng bằng thanh cuộn dính đáy màn hình, Tự xuống dòng. Không có script thì báo cáo vẫn hiện đủ mọi dòng.</summary>
        Private Const Js As String =
            "(function(){" &
            "var root=document.documentElement,BASE=13.3,fs=BASE,MIN=8,MAX=40,tools=document.querySelector('.tools');" &
            "var COL={mod:'#7FA8D1',add:'#7DBB85',del:'#D98C8C',mov:'#B79BE0',pad:'#cfd4d8',same:'#f1f3f4'};" &
            "function all(f){document.querySelectorAll('section.file').forEach(f);}" &
            "function relayout(){all(function(x){if(x._layout){x._layout();x._upd();}});}" &
            "function setFs(v){fs=Math.max(MIN,Math.min(MAX,Math.round(v*10)/10));root.style.setProperty('--fs',fs+'px');document.getElementById('pct').textContent=Math.round(fs/BASE*100)+'%';relayout();}" &
            "if(tools){tools.hidden=false;root.style.setProperty('--toolh',tools.offsetHeight+'px');}" &
            "window.addEventListener('wheel',function(e){if(e.ctrlKey){e.preventDefault();setFs(fs+(e.deltaY<0?1:-1)*Math.max(0.5,fs*0.07));}},{passive:false});" &
            "window.addEventListener('keydown',function(e){if(e.ctrlKey&&e.key==='0'){e.preventDefault();setFs(BASE);}});" &
            "document.getElementById('zi').onclick=function(){setFs(fs*1.1)};document.getElementById('zo').onclick=function(){setFs(fs/1.1)};document.getElementById('zr').onclick=function(){setFs(BASE)};" &
            "all(function(s){" &
            " s.classList.add('js');" &
            " var nb=s.querySelector('.nb');if(!nb)return;" &
            " var hd=s.querySelector('.chead'),pos=s.querySelector('.pos'),hk=s.querySelectorAll('.pane:first-child tr.hk'),panes=s.querySelector('.panes'),cv=nb.querySelector('canvas'),cb=s.querySelector('.hscb');" &
            " var t1=s.querySelector('.pane:first-child tbody'),t2=s.querySelector('.pane:last-child tbody'),curIdx=-1;" &
            " function hdr(){return (tools?tools.offsetHeight:0)+hd.offsetHeight;}" &
            " function vis(tb){return Array.prototype.filter.call(tb.rows,function(r){return r.offsetParent!==null;});}" &
            " function kind(r){var m=/\b(mod|add|del|mov|pad)\b/.exec(r.cells[0].className);return m?m[1]:(r.classList.contains('skip')?'pad':'same');}" &
            " function draw(){var a=vis(t1),b=vis(t2),N=Math.max(1,a.length),H=cv.height,g=cv.getContext('2d');g.clearRect(0,0,58,H);" &
            "  var tot=t1.parentNode.offsetHeight||1;for(var i=0;i<a.length;i++){var y=Math.floor(a[i].offsetTop*H/tot),hh=Math.max(2,Math.ceil(a[i].offsetHeight*H/tot));g.fillStyle=COL[kind(a[i])];g.fillRect(2,y,25,hh);g.fillStyle=COL[kind(b[i])];g.fillRect(31,y,25,hh);}" &
            "  var pr=panes.getBoundingClientRect(),ph=pr.height||1,y0=Math.max(0,(hdr()-pr.top)/ph),y1=Math.min(1,(window.innerHeight-pr.top)/ph);" &
            "  if(y1>y0){g.fillStyle='rgba(31,35,40,.10)';g.fillRect(0,y0*H,58,(y1-y0)*H);g.strokeStyle='#1f2328';g.lineWidth=1;g.strokeRect(.5,y0*H+.5,57,Math.max(3,(y1-y0)*H-1));}}" &
            " var pn=panes.children,hb=s.querySelector('.hbar'),bs=hb.children,wc=s.querySelector('.wrcb');" &
            " function fit(){var wr=s.classList.contains('wr'),r1=t1.rows,r2=t2.rows,h=[],i;for(i=0;i<r1.length;i++)r1[i].style.height=r2[i].style.height='';" &
            "  if(wr){for(i=0;i<r1.length;i++)h[i]=Math.max(r1[i].offsetHeight,r2[i].offsetHeight);for(i=0;i<r1.length;i++)if(h[i])r1[i].style.height=r2[i].style.height=h[i]+'px';}" &
            "  for(i=0;i<2;i++){var c=pn[i].querySelector('tr:not(.skip):not(.far) td.n');if(c&&c.offsetWidth)pn[i].style.setProperty('--nw',Math.floor(c.getBoundingClientRect().width)+'px');}" &
            "  var ov=!wr&&(pn[0].scrollWidth>pn[0].clientWidth+1||pn[1].scrollWidth>pn[1].clientWidth+1);hb.classList.toggle('ov',ov);" &
            "  if(ov)for(i=0;i<2;i++){bs[i].firstChild.style.width=(pn[i].scrollWidth+bs[i].clientWidth-pn[i].clientWidth)+'px';bs[i].scrollLeft=pn[i].scrollLeft;}}" &
            " function link(a,b){a.addEventListener('scroll',function(){if(Math.abs(b.scrollLeft-a.scrollLeft)>1)b.scrollLeft=a.scrollLeft;});}" &
            " for(var k=0;k<2;k++){link(pn[k],bs[k]);link(bs[k],pn[k]);}" &
            " if(wc)wc.addEventListener('change',function(){s.classList.toggle('wr',wc.checked);pn[0].scrollLeft=pn[1].scrollLeft=0;curIdx=-1;layout();upd();});" &
            " function layout(){fit();var top=hdr()+6;nb.style.top=top+'px';var h=Math.max(120,window.innerHeight-top-14);nb.style.height=h+'px';cv.height=Math.max(60,h-24);cv.width=58;draw();}" &
            " function jump(e){var r=cv.getBoundingClientRect(),f=(e.clientY-r.top)/r.height,pr=panes.getBoundingClientRect();window.scrollBy(0,pr.top+f*pr.height-(hdr()+(window.innerHeight-hdr())/2));}" &
            " var drag=false;cv.addEventListener('mousedown',function(e){drag=true;jump(e);e.preventDefault();});window.addEventListener('mousemove',function(e){if(drag)jump(e);});window.addEventListener('mouseup',function(){drag=false;});" &
            " function mark(c){var r1=t1.rows,r2=t2.rows;s.querySelectorAll('tr.cur').forEach(function(x){x.classList.remove('cur');});" &
            "  var st=hk[c].sectionRowIndex;for(var i=st;i<r1.length&&(i===st||r1[i].classList.contains('ch'));i++){r1[i].classList.add('cur');if(r2[i])r2[i].classList.add('cur');}}" &
            " function upd(){if(!hk.length)return;var h=hdr()+34,c=0;for(var i=0;i<hk.length;i++){if(hk[i].getBoundingClientRect().top<=h)c=i;else break;}" &
            "  pos.textContent=(c+1)+' / '+hk.length;if(c!==curIdx){mark(c);curIdx=c;}draw();}" &
            " function goTo(t){window.scrollBy(0,t.getBoundingClientRect().top-hdr()-30);}" &
            " s.querySelectorAll('.nv').forEach(function(b){b.addEventListener('click',function(){var d=b.getAttribute('data-d'),top=hdr(),t=null,i;" &
            "  if(d==='f')t=hk[0];else if(d==='l')t=hk[hk.length-1];" &
            "  else if(d==='1'){for(i=0;i<hk.length;i++)if(hk[i].getBoundingClientRect().top>top+34){t=hk[i];break;}if(!t)t=hk[0];}" &
            "  else{for(i=hk.length-1;i>=0;i--)if(hk[i].getBoundingClientRect().top<top+26){t=hk[i];break;}if(!t)t=hk[hk.length-1];}" &
            "  if(t){var y0=window.scrollY;goTo(t);if(d==='1'&&window.scrollY===y0&&t!==hk[0])goTo(hk[0]);}upd();});});" &
            " if(cb)cb.addEventListener('change',function(){s.classList.toggle('showall',!cb.checked);curIdx=-1;layout();upd();});" &
            " s._upd=upd;s._layout=layout;" &
            "});" &
            "var tk=false;function tick(){if(tk)return;tk=true;requestAnimationFrame(function(){tk=false;all(function(x){if(x._upd)x._upd();});});}" &
            "window.addEventListener('scroll',tick,{passive:true});window.addEventListener('resize',relayout);" &
            "setFs(BASE);" &
            "})();"
    End Class

End Namespace
