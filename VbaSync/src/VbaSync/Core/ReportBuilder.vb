Imports System.Net
Imports System.Text

Namespace Core

    ''' <summary>Một component trong báo cáo khác biệt.</summary>
    Public Class ReportFile
        Public Property Name As String
        Public Property TypeName As String = ""
        ''' <summary>Dòng ghi chú trạng thái (ví dụ "Chỉ có ở B"), rỗng nếu là Khác nhau.</summary>
        Public Property StatusNote As String = ""
        Public Property LinesA As Integer
        Public Property LinesB As Integer
        ''' <summary>LastWriteTime của file bên Mới, chỉ ghi khi báo cáo gộp nhiều file không có thẻ File riêng cho từng file.</summary>
        Public Property WrittenB As DateTime? = Nothing
        Public Property Result As DiffResult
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

        Private Const Context As Integer = 3

        ''' <summary>Tên các ô Bỏ qua đang bật (đã dịch), cách nhau bằng dấu phẩy; rỗng nếu không có.</summary>
        Public Shared Function DescribeIgnore(opt As DiffOptions) As String
            Dim parts As New List(Of String)()
            If opt IsNot Nothing Then
                If opt.IgnoreSpace Then parts.Add(Loc.T("Khoảng trắng đầu/cuối"))
                If opt.IgnoreCase Then parts.Add(Loc.T("Hoa thường"))
                If opt.IgnoreBlank Then parts.Add(Loc.T("Dòng trống"))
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

        Private Shared Function Stamp(value As DateTime?) As String
            Return If(value.HasValue, value.Value.ToString("yyyy/MM/dd HH:mm:ss"), "-")
        End Function

        Public Shared Function Build(info As ReportInfo, files As List(Of ReportFile)) As String
            Dim sb As New StringBuilder()
            Dim mod0, add0, del0, mov0 As Integer
            For Each rf As ReportFile In files
                If rf.Result Is Nothing Then Continue For
                mod0 += rf.Result.ModifiedCount
                add0 += rf.Result.AddedCount
                del0 += rf.Result.DeletedCount
                mov0 += rf.Result.MovedCount
            Next

            sb.Append("<!DOCTYPE html><html lang=""").Append(If(Loc.IsJa, "ja", "vi")).AppendLine("""><head><meta charset=""utf-8"">")
            sb.AppendLine("<meta name=""viewport"" content=""width=device-width, initial-scale=1"">")
            sb.AppendLine("<meta name=""color-scheme"" content=""light"">")
            sb.Append("<title>VbaSync Diff report</title><style>").Append(Css).AppendLine("</style></head><body><div class=""wrap"">")

            sb.Append("<h1>VbaSync <span>Diff report</span></h1><div class=""meta"">")
            sb.Append(E(Loc.T("Tạo lúc " & DateTime.Now.ToString("yyyy/MM/dd HH:mm:ss"))))
            If info.IgnoreNote.Length > 0 Then sb.Append(" · ").Append(E(Loc.T("Bỏ qua") & ": " & info.IgnoreNote))
            sb.AppendLine("</div>")

            sb.AppendLine("<section class=""files"">")
            AppendCard(sb, info.CaptionA, info.NameA, info.DirA, info.TimeA)
            AppendCard(sb, info.CaptionB, info.NameB, info.DirB, info.TimeB)
            sb.AppendLine("</section>")

            sb.Append("<section class=""stats"">")
            sb.Append("<span class=""s mod""><i>⇕</i>").Append(mod0).Append(" ").Append(T("Đã sửa")).Append("</span>")
            sb.Append("<span class=""s add""><i>✚</i>").Append(add0).Append(" ").Append(T("Thêm")).Append("</span>")
            sb.Append("<span class=""s del""><i>▬</i>").Append(del0).Append(" ").Append(T("Xóa")).Append("</span>")
            sb.Append("<span class=""s mov""><i>⇄</i>").Append(mov0).Append(" ").Append(T("Di chuyển")).AppendLine("</span></section>")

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
            sb.AppendLine("</div></body></html>")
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
            Return If(parts.Count = 0, Loc.T("Hai bên giống nhau"), String.Join(" · ", parts))
        End Function

        Private Shared Sub AppendFile(sb As StringBuilder, rf As ReportFile, index As Integer)
            sb.Append("<h2 id=""f").Append(index).Append(""">").Append(E(rf.Name)).Append(" <small>")
            Dim bits As New List(Of String)()
            If rf.TypeName.Length > 0 Then bits.Add(rf.TypeName)
            bits.Add(Loc.T("A " & rf.LinesA & " dòng"))
            bits.Add(Loc.T("B " & rf.LinesB & " dòng"))
            If rf.StatusNote.Length > 0 Then bits.Add(Loc.T(rf.StatusNote))
            If rf.WrittenB.HasValue Then bits.Add("LastWriteTime:  " & Stamp(rf.WrittenB))
            sb.Append(E(String.Join(" · ", bits))).AppendLine("</small></h2>")

            Dim rows As List(Of DiffRow) = If(rf.Result Is Nothing, New List(Of DiffRow)(), rf.Result.Rows)
            If rf.Result Is Nothing OrElse rf.Result.Hunks.Count = 0 Then
                sb.Append("<p class=""same"">").Append(T("Hai bên giống nhau")).AppendLine("</p>")
                Return
            End If

            Dim keep(rows.Count - 1) As Boolean
            For i As Integer = 0 To rows.Count - 1
                If rows(i).Kind = RowKind.Same Then Continue For
                For k As Integer = Math.Max(0, i - Context) To Math.Min(rows.Count - 1, i + Context)
                    keep(k) = True
                Next
            Next

            sb.AppendLine("<table><colgroup><col class=""cn""><col class=""ci""><col><col class=""cn""><col class=""ci""><col></colgroup>")
            Dim i2 As Integer = 0
            Do While i2 < rows.Count
                If keep(i2) Then
                    AppendRow(sb, rows(i2))
                    i2 += 1
                Else
                    Dim n As Integer = 0
                    Do While i2 < rows.Count AndAlso Not keep(i2)
                        n += 1
                        i2 += 1
                    Loop
                    sb.Append("<tr class=""skip""><td colspan=""6"">&lt; ... ").Append(E(Loc.T(n & " dòng giống nhau"))).AppendLine(" ... &gt;</td></tr>")
                End If
            Loop
            sb.AppendLine("</table>")
        End Sub

        Private Shared Sub AppendRow(sb As StringBuilder, r As DiffRow)
            Dim lc As String = "", rc As String = "", li As String = "", ri As String = ""
            Select Case r.Kind
                Case RowKind.Modified
                    lc = "mod" : rc = "mod" : li = "⇕" : ri = "⇕"
                Case RowKind.Added
                    lc = "pad" : rc = "add" : ri = "✚"
                Case RowKind.Deleted
                    lc = "del" : rc = "pad" : li = "▬"
                Case RowKind.Moved
                    If r.OldNo > 0 Then
                        lc = "mov" : li = "⇄" : rc = "pad"
                    Else
                        lc = "pad" : rc = "mov" : ri = "⇄"
                    End If
            End Select
            sb.Append("<tr>")
            AppendSide(sb, lc, If(r.OldNo > 0, r.OldNo.ToString(), ""), li, r.OldText, r.OldSegs, lc = "pad")
            AppendSide(sb, rc, If(r.NewNo > 0, r.NewNo.ToString(), ""), ri, r.NewText, r.NewSegs, rc = "pad")
            sb.AppendLine("</tr>")
        End Sub

        Private Shared Sub AppendSide(sb As StringBuilder, cls As String, no As String, icon As String, text As String, segs As List(Of DiffSegment), isPad As Boolean)
            Dim c As String = If(cls.Length > 0, " " & cls, "")
            sb.Append("<td class=""n").Append(c).Append(""">").Append(no).Append("</td><td class=""i").Append(c).Append(""">").Append(icon).Append("</td><td class=""t").Append(c).Append(""">")
            If Not isPad Then
                If segs IsNot Nothing AndAlso segs.Count > 0 Then
                    For Each s As DiffSegment In segs
                        If s.Changed Then
                            sb.Append("<b class=""hl"">").Append(Code(s.Text)).Append("</b>")
                        Else
                            sb.Append(Code(s.Text))
                        End If
                    Next
                Else
                    sb.Append(Code(text))
                End If
            End If
            sb.Append("</td>")
        End Sub

        Private Const Css As String =
            "*{box-sizing:border-box}html{color-scheme:light}body{margin:0;background:#fff;color:#1f2328;font-family:'Segoe UI','Yu Gothic UI',system-ui,Arial,sans-serif;font-size:13px}" &
            ".wrap{max-width:1180px;margin:0 auto;padding:26px 24px 30px}h1{font-size:20px;margin:0}h1 span{font-weight:400}" &
            ".meta,.f small,.p,.toc em,h2 small,td.n,tr.skip td,p.same{color:#6b7280}.meta{margin:4px 0 16px}" &
            ".files{display:flex;gap:16px;margin-bottom:14px}.f{flex:1;border-left:2px solid #1f2328;padding-left:12px;min-width:0}.f small{display:block}.f b{font-size:14px;word-break:break-all}.p{font-size:12px;word-break:break-all}" &
            ".stats{display:flex;gap:18px;margin-bottom:14px}.s{font-weight:500}.s i{font-style:normal;margin-right:5px}.s.mod{color:#1D6FD1}.s.add{color:#1A7F37}.s.del{color:#CF222E}.s.mov{color:#7C4DCC}" &
            ".toc{border-top:1px solid #e5e7eb;border-bottom:1px solid #e5e7eb;padding:10px 0;margin-bottom:20px;display:flex;flex-direction:column;gap:3px}.toc b{font-weight:600;margin-bottom:4px}.toc a{color:#0B5CAD;text-decoration:none}.toc a:hover{text-decoration:underline}.toc em{font-style:normal;margin-left:8px}" &
            "h2{font-size:15px;margin:22px 0 8px}h2 small{font-weight:400;margin-left:8px}" &
            "table{width:100%;border-collapse:collapse;table-layout:fixed;font-family:Consolas,'Cascadia Mono','MS Gothic',monospace;font-size:12.5px}" &
            "col.cn{width:46px}col.ci{width:24px}td{padding:0 8px;height:21px;white-space:pre;overflow:hidden;text-align:left;border-bottom:1px solid #f3f4f6}" &
            "td.n{text-align:right}td.i{text-align:center;font-size:11px;padding:0}td.t:nth-child(3){border-right:1px solid #e5e7eb}" &
            "td.mod{background:#EAF3FF}td.del{background:#FFEBEC}td.add{background:#E8F7EC}td.mov{background:#F1EBFC}td.pad{background:#F6F7F8}" &
            "td.i.mod{color:#1D6FD1}td.i.del{color:#CF222E}td.i.add{color:#1A7F37}td.i.mov{color:#7C4DCC}b.hl{font-weight:inherit;background:#B9D8FF}" &
            "tr.skip td{text-align:center;background:#fafafa;font-family:'Segoe UI','Yu Gothic UI',sans-serif;height:24px}" &
            "@media print{.wrap{max-width:none;padding:0}tr{page-break-inside:avoid}}"
    End Class

End Namespace
