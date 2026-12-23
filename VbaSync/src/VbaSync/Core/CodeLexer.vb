Imports System.IO

Namespace Core

    Public Enum CodeLang
        None
        Vba
        Sql
        Python
        JavaScript
        Css
        Html
        Xml
        Json
        Yaml
        Ini
        Bat
        PowerShell
        Lisp
        Dcl
        Markdown
    End Enum

    ''' <summary>
    ''' Tô màu một dòng code theo ngôn ngữ, không giữ trạng thái giữa các dòng (chuỗi nhiều dòng và chú thích khối nhiều dòng chưa hỗ trợ).
    ''' Kết quả dùng chung 6 thành phần màu của TokenKind. VBA do VbaHighlighter xử lý.
    ''' Nguồn từ khóa: Python 3 Language Reference (Lexical analysis 2.3.1), MDN JavaScript Lexical grammar, Microsoft Learn (T-SQL reserved keywords,
    ''' about_language_keywords của PowerShell, lệnh cmd if/for/call/rem), YAML 1.2.2 (Core Schema), json.org, WHATWG HTML, MDN CSS at-rule.
    ''' Chưa đối chiếu được với tài liệu Autodesk: danh sách từ khóa AutoLISP (chỉ vài hàm điều khiển cơ bản) và DCL (chỉ nhận tên tile sau dấu :).
    ''' </summary>
    ''' <summary>Trạng thái cuối dòng để tô tiếp dòng sau: Kind 0 không có, 1 chú thích khối, 2 chuỗi ba nháy (Python), 3 template JS hoặc chuỗi nối bằng \, 4 here-string PowerShell, 5 block scalar YAML.</summary>
    Public Structure LexState
        Public Kind As Integer
        Public Quote As Char
        Public Depth As Integer
        Public Indent As Integer
    End Structure

    Public NotInheritable Class CodeLexer
        Private Sub New()
        End Sub

        Private Const MaxLineLength As Integer = 3000

        Private Shared Function Set_(words As String, Optional ignoreCase As Boolean = False) As HashSet(Of String)
            Return New HashSet(Of String)(words.Split(New Char() {" "c}, StringSplitOptions.RemoveEmptyEntries),
                                          If(ignoreCase, StringComparer.OrdinalIgnoreCase, StringComparer.Ordinal))
        End Function

        Private Shared ReadOnly PyKw As HashSet(Of String) = Set_(
            "False None True and as assert async await break class continue def del elif else except finally for from global if import in is lambda nonlocal not or pass raise return try while with yield")

        Private Shared ReadOnly JsKw As HashSet(Of String) = Set_(
            "break case catch class const continue debugger default delete do else export extends false finally for function if import in instanceof new null return super switch this throw true try typeof var void while with " &
            "let static yield await enum implements interface package private protected public")

        Private Shared ReadOnly SqlKw As HashSet(Of String) = Set_(
            "ADD ALL ALTER AND ANY AS ASC AUTHORIZATION BACKUP BEGIN BETWEEN BREAK BROWSE BULK BY CASCADE CASE CHECK CHECKPOINT CLOSE CLUSTERED COALESCE COLLATE COLUMN COMMIT COMPUTE CONSTRAINT CONTAINS CONTAINSTABLE CONTINUE CONVERT CREATE CROSS " &
            "CURRENT CURRENT_DATE CURRENT_TIME CURRENT_TIMESTAMP CURRENT_USER CURSOR DATABASE DBCC DEALLOCATE DECLARE DEFAULT DELETE DENY DESC DISK DISTINCT DISTRIBUTED DOUBLE DROP DUMP ELSE END ERRLVL ESCAPE EXCEPT EXEC EXECUTE EXISTS EXIT EXTERNAL " &
            "FETCH FILE FILLFACTOR FOR FOREIGN FREETEXT FREETEXTTABLE FROM FULL FUNCTION GOTO GRANT GROUP HAVING HOLDLOCK IDENTITY IDENTITY_INSERT IDENTITYCOL IF IN INDEX INNER INSERT INTERSECT INTO IS JOIN KEY KILL LEFT LIKE LINENO LOAD MERGE " &
            "NATIONAL NOCHECK NONCLUSTERED NOT NULL NULLIF OF OFF OFFSETS ON OPEN OPENDATASOURCE OPENQUERY OPENROWSET OPENXML OPTION OR ORDER OUTER OVER PERCENT PIVOT PLAN PRECISION PRIMARY PRINT PROC PROCEDURE PUBLIC RAISERROR READ READTEXT " &
            "RECONFIGURE REFERENCES REPLICATION RESTORE RESTRICT RETURN REVERT REVOKE RIGHT ROLLBACK ROWCOUNT ROWGUIDCOL RULE SAVE SCHEMA SECURITYAUDIT SELECT SEMANTICKEYPHRASETABLE SEMANTICSIMILARITYDETAILSTABLE SEMANTICSIMILARITYTABLE SESSION_USER " &
            "SET SETUSER SHUTDOWN SOME STATISTICS SYSTEM_USER TABLE TABLESAMPLE TEXTSIZE THEN TO TOP TRAN TRANSACTION TRIGGER TRUNCATE TRY_CONVERT TSEQUAL UNION UNIQUE UNPIVOT UPDATE UPDATETEXT USE USER VALUES VARYING VIEW WAITFOR WHEN WHERE WHILE WITH WITHIN WRITETEXT",
            True)

        Private Shared ReadOnly PsKw As HashSet(Of String) = Set_(
            "begin break catch class clean continue data do dynamicparam else elseif end enum exit filter finally for foreach function hidden if in param process return static switch throw trap try until using while",
            True)

        Private Shared ReadOnly BatKw As HashSet(Of String) = Set_(
            "break call echo endlocal exit for goto if pause popd pushd rem set setlocal shift else do in not exist defined errorlevel cmdextversion equ neq lss leq gtr geq",
            True)

        ' Chưa đối chiếu tài liệu Autodesk (trang trợ giúp không truy cập được): chỉ các hàm điều khiển cơ bản và hằng T/nil
        Private Shared ReadOnly LispKw As HashSet(Of String) = Set_(
            "defun setq if cond while repeat progn foreach lambda quote function and or not nil t load command", True)

        Private Shared ReadOnly YamlBlockHeader As New System.Text.RegularExpressions.Regex("(?:^|[:\-]\s+)[|>](?:[1-9][+\-]?|[+\-][1-9]?)?\s*(?:#.*)?$")
        Private Shared ReadOnly YamlLit As HashSet(Of String) = Set_("true True TRUE false False FALSE null Null NULL ~")
        Private Shared ReadOnly JsonLit As HashSet(Of String) = Set_("true false null")

        ''' <summary>Đuôi file không tô màu (text thường hoặc dữ liệu); đuôi lạ hoặc không có đuôi coi là VBA như trước đây.</summary>
        Private Shared ReadOnly PlainExt As HashSet(Of String) = Set_(".txt .csv .log .lst .prm .dxf", True)

        Public Shared Function LangOf(fileName As String) As CodeLang
            Dim ext As String = ""
            Try
                ext = Path.GetExtension(If(fileName, "")).ToLowerInvariant()
            Catch
            End Try
            Select Case ext
                Case ".sql" : Return CodeLang.Sql
                Case ".py" : Return CodeLang.Python
                Case ".js" : Return CodeLang.JavaScript
                Case ".css" : Return CodeLang.Css
                Case ".html", ".htm", ".hta" : Return CodeLang.Html
                Case ".xml", ".cui" : Return CodeLang.Xml
                Case ".json" : Return CodeLang.Json
                Case ".yaml", ".yml" : Return CodeLang.Yaml
                Case ".ini" : Return CodeLang.Ini
                Case ".bat" : Return CodeLang.Bat
                Case ".ps1" : Return CodeLang.PowerShell
                Case ".lsp", ".scr", ".mnl" : Return CodeLang.Lisp
                Case ".dcl" : Return CodeLang.Dcl
                Case ".md", ".markdown" : Return CodeLang.Markdown
            End Select
            If PlainExt.Contains(ext) OrElse ext = ".dwg" Then Return CodeLang.None
            Return CodeLang.Vba
        End Function

        Public Shared Function Tokenize(line As String, lang As CodeLang) As List(Of TokenSpan)
            Dim st As LexState
            Return Tokenize(line, lang, st)
        End Function

        ''' <summary>Tô một dòng, nhận trạng thái đầu dòng (st) và trả lại trạng thái cuối dòng cũng qua st.</summary>
        Public Shared Function Tokenize(line As String, lang As CodeLang, ByRef st As LexState) As List(Of TokenSpan)
            Select Case lang
                Case CodeLang.Vba : Return VbaHighlighter.Tokenize(line)
                Case CodeLang.None : Return New List(Of TokenSpan)
            End Select
            Dim res As New List(Of TokenSpan)
            If String.IsNullOrEmpty(line) OrElse line.Length > MaxLineLength Then Return res
            Select Case lang
                Case CodeLang.Html, CodeLang.Xml : Markup(line, res, lang = CodeLang.Html, st)
                Case CodeLang.Markdown : Markdown(line, res, st)
                Case Else : Generic(line, res, lang, st)
            End Select
            Return res
        End Function

        ''' <summary>Trạng thái đầu mỗi dòng của một bên (side 0 = Cũ, 1 = Mới), khóa là số dòng; chỉ có mục khi trạng thái khác mặc định.</summary>
        Public Shared Function StatesOf(rows As List(Of DiffRow), side As Integer, lang As CodeLang) As Dictionary(Of Integer, LexState)
            Dim res As New Dictionary(Of Integer, LexState)
            If lang = CodeLang.Vba OrElse lang = CodeLang.None Then Return res
            Dim lines As New SortedDictionary(Of Integer, String)
            For Each r As DiffRow In rows
                Dim no As Integer = If(side = 0, r.OldNo, r.NewNo)
                If no > 0 AndAlso Not lines.ContainsKey(no) Then lines(no) = If(If(side = 0, r.OldText, r.NewText), "")
            Next
            Dim st As LexState
            For Each kv In lines
                If st.Kind <> 0 Then res(kv.Key) = st
                Tokenize(kv.Value, lang, st)
            Next
            Return res
        End Function

        Private Shared Function BlockOpen(lang As CodeLang) As String
            Select Case lang
                Case CodeLang.Css, CodeLang.JavaScript, CodeLang.Dcl, CodeLang.Sql : Return "/*"
                Case CodeLang.PowerShell : Return "<#"
                Case CodeLang.Lisp : Return ";|"
            End Select
            Return Nothing
        End Function

        Private Shared Function BlockClose(lang As CodeLang) As String
            Select Case lang
                Case CodeLang.PowerShell : Return "#>"
                Case CodeLang.Lisp : Return "|;"
                Case CodeLang.Html, CodeLang.Xml, CodeLang.Markdown : Return "-->"
            End Select
            Return "*/"
        End Function

        ''' <summary>Tìm chỗ kết thúc chú thích khối từ vị trí from: trả về vị trí sau dấu đóng, hoặc -1 nếu chưa đóng. T-SQL cho lồng nhau (depth đếm cấp).</summary>
        Private Shared Function ScanBlock(s As String, from As Integer, close As String, nested As Boolean, ByRef depth As Integer) As Integer
            Dim j As Integer = from
            While j < s.Length
                If nested AndAlso StartsAt(s, j, "/*") Then
                    depth += 1
                    j += 2
                ElseIf StartsAt(s, j, close) Then
                    depth -= 1
                    j += close.Length
                    If depth <= 0 Then
                        depth = 0
                        Return j
                    End If
                Else
                    j += 1
                End If
            End While
            Return -1
        End Function

        ''' <summary>Python: tìm ba nháy đóng từ vị trí from, dấu \ bỏ qua ký tự sau nó; -1 nếu chưa đóng.</summary>
        Private Shared Function FindTriple(s As String, from As Integer, q As Char) As Integer
            Dim j As Integer = from
            While j < s.Length
                If s(j) = "\"c Then
                    j += 2
                ElseIf s(j) = q AndAlso j + 2 < s.Length AndAlso s(j + 1) = q AndAlso s(j + 2) = q Then
                    Return j + 3
                Else
                    j += 1
                End If
            End While
            Return -1
        End Function

        ''' <summary>Tiếp tục trạng thái từ dòng trước; trả về vị trí cần tô tiếp (n nếu cả dòng đã xử lý).</summary>
        Private Shared Function ResumeState(line As String, res As List(Of TokenSpan), lang As CodeLang, ByRef st As LexState) As Integer
            Dim n As Integer = line.Length
            Select Case st.Kind
                Case 1
                    Dim e As Integer = ScanBlock(line, 0, BlockClose(lang), lang = CodeLang.Sql, st.Depth)
                    If e < 0 Then
                        Add(res, 0, n, TokenKind.Comment)
                        Return n
                    End If
                    Add(res, 0, e, TokenKind.Comment)
                    st = New LexState()
                    Return e
                Case 2
                    Dim e As Integer = FindTriple(line, 0, st.Quote)
                    If e < 0 Then
                        Add(res, 0, n, TokenKind.StringLit)
                        Return n
                    End If
                    Add(res, 0, e, TokenKind.StringLit)
                    st = New LexState()
                    Return e
                Case 3
                    Dim e As Integer = EndOfString(line, -1, st.Quote, True, False, False)
                    If e < 0 Then
                        Add(res, 0, n, TokenKind.StringLit)
                        If st.Quote <> "`"c AndAlso Not line.EndsWith("\", StringComparison.Ordinal) Then st = New LexState()
                        Return n
                    End If
                    Add(res, 0, e, TokenKind.StringLit)
                    st = New LexState()
                    Return e
                Case 4
                    If n >= 2 AndAlso line(0) = st.Quote AndAlso line(1) = "@"c Then
                        Add(res, 0, 2, TokenKind.StringLit)
                        st = New LexState()
                        Return 2
                    End If
                    Add(res, 0, n, TokenKind.StringLit)
                    Return n
                Case 5
                    If line.Trim().Length = 0 Then Return n
                    Dim ind As Integer = 0
                    While ind < n AndAlso (line(ind) = " "c OrElse line(ind) = vbTab)
                        ind += 1
                    End While
                    If ind > st.Indent Then
                        Add(res, ind, n - ind, TokenKind.StringLit)
                        Return n
                    End If
                    st = New LexState()
                    Return 0
            End Select
            st = New LexState()
            Return 0
        End Function

        Private Shared Sub Add(list As List(Of TokenSpan), start As Integer, length As Integer, kind As TokenKind)
            If length <= 0 Then Return
            list.Add(New TokenSpan With {.Start = start, .Length = length, .Kind = kind})
        End Sub

        Private Shared Function IsIdentChar(c As Char, lang As CodeLang) As Boolean
            If Char.IsLetterOrDigit(c) OrElse c = "_"c Then Return True
            If lang = CodeLang.Lisp Then Return "-*:?!+/<>=.".IndexOf(c) >= 0
            If lang = CodeLang.Css OrElse lang = CodeLang.Yaml Then Return c = "-"c
            Return False
        End Function

        Private Shared Function StartsAt(s As String, i As Integer, token As String) As Boolean
            Return String.CompareOrdinal(s, i, token, 0, token.Length) = 0
        End Function

        Private Shared Function StartsAtCI(s As String, i As Integer, token As String) As Boolean
            Return String.Compare(s, i, token, 0, token.Length, StringComparison.OrdinalIgnoreCase) = 0
        End Function

        ''' <summary>Cuối chuỗi bắt đầu ở i (ký tự mở là line(i)); không thấy ký tự đóng thì tới hết dòng.</summary>
        Private Shared Function EndOfString(s As String, i As Integer, q As Char, backslash As Boolean, doubled As Boolean, backtick As Boolean) As Integer
            Dim j As Integer = i + 1
            While j < s.Length
                Dim c As Char = s(j)
                If backslash AndAlso c = "\"c Then
                    j += 2
                ElseIf backtick AndAlso c = "`"c Then
                    j += 2
                ElseIf c = q Then
                    If doubled AndAlso j + 1 < s.Length AndAlso s(j + 1) = q Then
                        j += 2
                    Else
                        Return j + 1
                    End If
                Else
                    j += 1
                End If
            End While
            Return -1
        End Function

        Private Shared Function EndOfNumber(s As String, i As Integer, lang As CodeLang) As Integer
            Dim j As Integer = i
            While j < s.Length AndAlso (Char.IsLetterOrDigit(s(j)) OrElse s(j) = "_"c OrElse (s(j) = "."c AndAlso Not (j + 1 < s.Length AndAlso s(j + 1) = "."c)))
                ' dấu mũ khoa học có dấu: 1e+5, 1E-3
                j += 1
                If j < s.Length AndAlso (s(j) = "+"c OrElse s(j) = "-"c) AndAlso (s(j - 1) = "e"c OrElse s(j - 1) = "E"c) AndAlso
                   j + 1 < s.Length AndAlso Char.IsDigit(s(j + 1)) AndAlso Not (s(i) = "0"c AndAlso i + 1 < s.Length AndAlso (s(i + 1) = "x"c OrElse s(i + 1) = "X"c)) Then j += 1
            End While
            If lang = CodeLang.Css AndAlso j < s.Length AndAlso s(j) = "%"c Then j += 1
            Return j
        End Function

        Private Shared Function RunLen(s As String, i As Integer, c As Char) As Integer
            Dim j As Integer = i
            While j < s.Length AndAlso s(j) = c
                j += 1
            End While
            Return j - i
        End Function

        ''' <summary>
        ''' Markdown theo cách chia màu A: tiêu đề = Từ khóa; **đậm**, *nghiêng* = Chỉ thị; `code`, khối ``` và [chữ](url) = Chuỗi; dấu danh sách và dấu | của bảng = Số;
        ''' trích dẫn >, đường kẻ ---, chú thích HTML = Chú thích. Trạng thái: Kind 6 = trong khối rào (Quote = ký tự rào, Depth = độ dài rào), Kind 1 = chú thích HTML nhiều dòng.
        ''' Chỉ các trường hợp thông dụng của CommonMark; danh sách lồng, bảng nhiều dòng, HTML nhúng và khối thụt 4 dấu cách chưa xử lý.
        ''' </summary>
        Private Shared Sub Markdown(line As String, res As List(Of TokenSpan), ByRef st As LexState)
            Dim n As Integer = line.Length
            Dim i As Integer = 0
            If st.Kind = 6 Then
                Dim t6 As String = line.TrimStart()
                Dim r6 As Integer = RunLen(t6, 0, st.Quote)
                If n - t6.Length <= 3 AndAlso r6 >= st.Depth AndAlso t6.Substring(r6).Trim().Length = 0 Then st = New LexState()
                Add(res, 0, n, TokenKind.StringLit)
                Return
            End If
            If st.Kind = 1 Then
                i = ResumeState(line, res, CodeLang.Markdown, st)
                If i >= n Then Return
            Else
                Dim t As String = line.TrimStart()
                Dim lead As Integer = n - t.Length
                If t.Length = 0 Then Return
                If lead <= 3 Then
                    Dim c0 As Char = t(0)
                    If c0 = "`"c OrElse c0 = "~"c Then
                        Dim r As Integer = RunLen(t, 0, c0)
                        If r >= 3 Then
                            st.Kind = 6 : st.Quote = c0 : st.Depth = r
                            Add(res, 0, n, TokenKind.StringLit)
                            Return
                        End If
                    End If
                    If c0 = "#"c Then
                        Dim r As Integer = RunLen(t, 0, "#"c)
                        If r <= 6 AndAlso (r = t.Length OrElse t(r) = " "c OrElse t(r) = ControlChars.Tab) Then
                            Add(res, lead, n - lead, TokenKind.Keyword)
                            Return
                        End If
                    End If
                    If c0 = ">"c Then
                        Add(res, lead, n - lead, TokenKind.Comment)
                        Return
                    End If
                End If
                ' Đường kẻ ngang: ba dấu - * _ giống nhau trở lên, chỉ kèm dấu cách
                If (t(0) = "-"c OrElse t(0) = "*"c OrElse t(0) = "_"c) Then
                    Dim cnt As Integer = 0
                    Dim ok As Boolean = True
                    For Each ch As Char In t
                        If ch = t(0) Then
                            cnt += 1
                        ElseIf ch <> " "c AndAlso ch <> ControlChars.Tab Then
                            ok = False : Exit For
                        End If
                    Next
                    If ok AndAlso cnt >= 3 Then
                        Add(res, lead, n - lead, TokenKind.Comment)
                        Return
                    End If
                End If
                ' Dòng ngăn cách tiêu đề bảng: chỉ gồm | - : và dấu cách
                If t.IndexOf("-"c) >= 0 AndAlso t.IndexOf("|"c) >= 0 AndAlso t.Trim("|"c, "-"c, ":"c, " "c, ControlChars.Tab).Length = 0 Then
                    Add(res, lead, n - lead, TokenKind.Number)
                    Return
                End If
                i = lead
                If (t(0) = "-"c OrElse t(0) = "*"c OrElse t(0) = "+"c) AndAlso t.Length > 1 AndAlso (t(1) = " "c OrElse t(1) = ControlChars.Tab) Then
                    Add(res, lead, 1, TokenKind.Number)
                    i = lead + 1
                Else
                    Dim d As Integer = 0
                    While d < t.Length AndAlso Char.IsDigit(t(d))
                        d += 1
                    End While
                    If d > 0 AndAlso d <= 9 AndAlso d + 1 < t.Length AndAlso (t(d) = "."c OrElse t(d) = ")"c) AndAlso (t(d + 1) = " "c OrElse t(d + 1) = ControlChars.Tab) Then
                        Add(res, lead, d + 1, TokenKind.Number)
                        i = lead + d + 1
                    End If
                End If
            End If

            While i < n
                Dim c As Char = line(i)
                Select Case c
                    Case "\"c
                        i += 2
                    Case "`"c
                        Dim r As Integer = RunLen(line, i, "`"c)
                        Dim e As Integer = line.IndexOf(New String("`"c, r), i + r, StringComparison.Ordinal)
                        If e > 0 Then
                            Add(res, i, e + r - i, TokenKind.StringLit)
                            i = e + r
                        Else
                            i += r
                        End If
                    Case "<"c
                        If String.CompareOrdinal(line, i, "<!--", 0, 4) = 0 Then
                            Dim e As Integer = line.IndexOf("-->", i + 4, StringComparison.Ordinal)
                            If e >= 0 Then
                                Add(res, i, e + 3 - i, TokenKind.Comment)
                                i = e + 3
                            Else
                                Add(res, i, n - i, TokenKind.Comment)
                                st.Kind = 1
                                Return
                            End If
                        Else
                            i += 1
                        End If
                    Case "*"c, "_"c
                        Dim r As Integer = Math.Min(RunLen(line, i, c), 2)
                        Dim okOpen As Boolean = i + r < n AndAlso line(i + r) <> " "c AndAlso (c = "*"c OrElse i = 0 OrElse Not Char.IsLetterOrDigit(line(i - 1)))
                        Dim closeAt As Integer = -1
                        If okOpen Then
                            Dim fromAt As Integer = i + r
                            Dim tag As String = New String(c, r)
                            Do
                                Dim e As Integer = line.IndexOf(tag, fromAt, StringComparison.Ordinal)
                                If e < 0 Then Exit Do
                                Dim after As Integer = e + r
                                If e > i + r AndAlso line(e - 1) <> " "c AndAlso (c = "*"c OrElse after >= n OrElse Not Char.IsLetterOrDigit(line(after))) AndAlso (r = 2 OrElse after >= n OrElse line(after) <> c) Then
                                    closeAt = e
                                    Exit Do
                                End If
                                fromAt = e + 1
                            Loop
                        End If
                        If closeAt > 0 Then
                            Add(res, i, closeAt + r - i, TokenKind.Directive)
                            i = closeAt + r
                        Else
                            i += Math.Max(1, RunLen(line, i, c))
                        End If
                    Case "["c
                        Dim m As Integer = line.IndexOf("](", i + 1, StringComparison.Ordinal)
                        Dim e As Integer = If(m > 0, line.IndexOf(")"c, m + 2), -1)
                        If m > 0 AndAlso e > 0 AndAlso line.IndexOf("["c, i + 1, m - i - 1) < 0 Then
                            Add(res, i, e + 1 - i, TokenKind.StringLit)
                            i = e + 1
                        Else
                            i += 1
                        End If
                    Case "|"c
                        Add(res, i, 1, TokenKind.Number)
                        i += 1
                    Case Else
                        i += 1
                End Select
            End While
        End Sub

        Private Shared Sub Generic(line As String, res As List(Of TokenSpan), lang As CodeLang, ByRef st As LexState)
            Dim n As Integer = line.Length
            Dim i As Integer = 0
            If st.Kind <> 0 Then
                i = ResumeState(line, res, lang, st)
                If i >= n Then Return
            End If
            Dim atStart As Boolean = (i = 0)
            While i < n AndAlso (line(i) = " "c OrElse line(i) = vbTab)
                i += 1
            End While
            If i >= n Then Return
            Dim first As Integer = i
            If atStart AndAlso lang = CodeLang.Yaml AndAlso line(first) <> "#"c AndAlso YamlBlockHeader.IsMatch(line) Then
                st.Kind = 5
                st.Indent = first
            End If
            Dim ci As Boolean = lang = CodeLang.Sql OrElse lang = CodeLang.PowerShell OrElse lang = CodeLang.Bat OrElse lang = CodeLang.Lisp

            ' --- phần đầu dòng ---
            If atStart Then
            Select Case lang
                Case CodeLang.Python
                    If line(i) = "@"c Then
                        Dim j As Integer = i + 1
                        While j < n AndAlso (IsIdentChar(line(j), lang) OrElse line(j) = "."c)
                            j += 1
                        End While
                        Add(res, i, j - i, TokenKind.Directive)
                        i = j
                    Else
                        For Each soft As String In New String() {"match", "case"}
                            If StartsAt(line, i, soft) AndAlso i + soft.Length < n AndAlso line(i + soft.Length) = " "c Then
                                Add(res, i, soft.Length, TokenKind.Keyword)
                                i += soft.Length
                                Exit For
                            End If
                        Next
                    End If
                Case CodeLang.JavaScript
                    If i = 0 AndAlso StartsAt(line, 0, "#!") Then
                        Add(res, 0, n, TokenKind.Directive)
                        Return
                    End If
                Case CodeLang.Yaml
                    If i = 0 AndAlso (StartsAt(line, 0, "---") OrElse StartsAt(line, 0, "...")) AndAlso (n = 3 OrElse line(3) = " "c OrElse line(3) = vbTab) Then
                        Add(res, 0, 3, TokenKind.Directive)
                        i = 3
                    ElseIf i = 0 AndAlso line(0) = "%"c Then
                        Dim j As Integer = 1
                        While j < n AndAlso Char.IsLetter(line(j))
                            j += 1
                        End While
                        Add(res, 0, j, TokenKind.Directive)
                        i = j
                    End If
                Case CodeLang.Ini
                    If line(i) = "["c Then
                        Dim e As Integer = line.IndexOf("]"c, i)
                        If e > i Then
                            Add(res, i, e - i + 1, TokenKind.Directive)
                            i = e + 1
                        End If
                    ElseIf line(i) = ";"c OrElse line(i) = "#"c Then
                        Add(res, i, n - i, TokenKind.Comment)
                        Return
                    End If
                Case CodeLang.Bat
                    If line(i) = "@"c Then i += 1
                    If i < n Then
                        If StartsAt(line, i, "::") Then
                            Add(res, i, n - i, TokenKind.Comment)
                            Return
                        ElseIf StartsAtCI(line, i, "rem") AndAlso (i + 3 = n OrElse line(i + 3) = " "c OrElse line(i + 3) = vbTab) Then
                            Add(res, i, n - i, TokenKind.Comment)
                            Return
                        ElseIf line(i) = ":"c Then
                            Add(res, i, n - i, TokenKind.Directive)
                            Return
                        End If
                    End If
                Case CodeLang.Sql
                    If StartsAtCI(line, i, "GO") AndAlso line.Substring(i).TrimEnd().Length <= 2 Then
                        Add(res, i, 2, TokenKind.Keyword)
                        Return
                    End If
            End Select
            End If

            ' --- quét ---
            While i < n
                Dim c As Char = line(i)
                Dim prevIdent As Boolean = i > 0 AndAlso IsIdentChar(line(i - 1), lang)

                ' chú thích
                Dim cmtEnd As Integer = -1
                Dim bo As String = BlockOpen(lang)
                If bo IsNot Nothing AndAlso StartsAt(line, i, bo) Then
                    st.Depth = 1
                    Dim eb As Integer = ScanBlock(line, i + bo.Length, BlockClose(lang), lang = CodeLang.Sql, st.Depth)
                    If eb < 0 Then
                        st.Kind = 1
                        cmtEnd = n
                    Else
                        st.Depth = 0
                        cmtEnd = eb
                    End If
                Else
                    Select Case lang
                        Case CodeLang.Python, CodeLang.PowerShell
                            If c = "#"c Then cmtEnd = n
                        Case CodeLang.Yaml
                            If c = "#"c AndAlso (i = 0 OrElse line(i - 1) = " "c OrElse line(i - 1) = vbTab) Then cmtEnd = n
                        Case CodeLang.JavaScript, CodeLang.Dcl
                            If StartsAt(line, i, "//") Then cmtEnd = n
                        Case CodeLang.Sql
                            If StartsAt(line, i, "--") Then cmtEnd = n
                        Case CodeLang.Lisp
                            If c = ";"c Then cmtEnd = n
                    End Select
                End If
                If cmtEnd >= 0 Then
                    Add(res, i, cmtEnd - i, TokenKind.Comment)
                    i = cmtEnd
                    Continue While
                End If

                ' chuỗi
                Dim isQuote As Boolean = False
                Select Case lang
                    Case CodeLang.Json : isQuote = c = """"c
                    Case CodeLang.Lisp : isQuote = c = """"c
                    Case CodeLang.Bat : isQuote = c = """"c
                    Case CodeLang.Sql : isQuote = c = "'"c OrElse c = """"c
                    Case CodeLang.JavaScript : isQuote = c = "'"c OrElse c = """"c OrElse c = "`"c
                    Case Else : isQuote = c = "'"c OrElse c = """"c
                End Select
                If lang = CodeLang.PowerShell AndAlso c = "@"c AndAlso i + 1 < n AndAlso (line(i + 1) = """"c OrElse line(i + 1) = "'"c) AndAlso line.Substring(i + 2).Trim().Length = 0 Then
                    Add(res, i, n - i, TokenKind.StringLit)
                    st.Kind = 4
                    st.Quote = line(i + 1)
                    i = n
                    Continue While
                End If
                If isQuote Then
                    Dim e As Integer
                    If lang = CodeLang.Python AndAlso i + 2 < n AndAlso line(i + 1) = c AndAlso line(i + 2) = c Then
                        e = FindTriple(line, i + 3, c)
                        If e < 0 Then
                            e = n
                            st.Kind = 2
                            st.Quote = c
                        End If
                    Else
                        If lang = CodeLang.Sql OrElse lang = CodeLang.Ini OrElse lang = CodeLang.Bat Then
                            e = EndOfString(line, i, c, False, lang = CodeLang.Sql, False)
                        ElseIf lang = CodeLang.PowerShell Then
                            e = EndOfString(line, i, c, False, True, c = """"c)
                        ElseIf lang = CodeLang.Yaml Then
                            e = EndOfString(line, i, c, c = """"c, c = "'"c, False)
                        Else
                            e = EndOfString(line, i, c, True, False, False)
                        End If
                        If e < 0 Then
                            e = n
                            If c = "`"c OrElse ((lang = CodeLang.Python OrElse lang = CodeLang.JavaScript) AndAlso line.EndsWith("\", StringComparison.Ordinal)) Then
                                st.Kind = 3
                                st.Quote = c
                            End If
                        End If
                    End If
                    Add(res, i, e - i, TokenKind.StringLit)
                    i = e
                    Continue While
                End If
                ' định danh / từ khóa
                If Char.IsLetter(c) OrElse c = "_"c Then
                    Dim j As Integer = i
                    While j < n AndAlso IsIdentChar(line(j), lang)
                        j += 1
                    End While
                    Dim word As String = line.Substring(i, j - i)
                    ' tiền tố chuỗi Python
                    If lang = CodeLang.Python AndAlso j < n AndAlso (line(j) = "'"c OrElse line(j) = """"c) AndAlso word.Length <= 2 AndAlso
                       word.All(Function(ch) "rRbBfFtTuU".IndexOf(ch) >= 0) Then
                        Dim q As Char = line(j)
                        Dim e As Integer
                        If j + 2 < n AndAlso line(j + 1) = q AndAlso line(j + 2) = q Then
                            e = FindTriple(line, j + 3, q)
                            If e < 0 Then
                                e = n
                                st.Kind = 2
                                st.Quote = q
                            End If
                        Else
                            Dim isRaw As Boolean = word.ToLowerInvariant().Contains("r")
                            e = EndOfString(line, j, q, True, False, False)
                            If e < 0 Then
                                e = n
                                If Not isRaw AndAlso line.EndsWith("\", StringComparison.Ordinal) Then
                                    st.Kind = 3
                                    st.Quote = q
                                End If
                            End If
                        End If
                        Add(res, i, e - i, TokenKind.StringLit)
                        i = e
                        Continue While
                    End If
                    Dim isKw As Boolean = False
                    Dim afterDot As Boolean = i > 0 AndAlso line(i - 1) = "."c AndAlso lang <> CodeLang.Lisp
                    Select Case lang
                        Case CodeLang.Python : isKw = PyKw.Contains(word)
                        Case CodeLang.JavaScript : isKw = JsKw.Contains(word)
                        Case CodeLang.Sql : isKw = SqlKw.Contains(word)
                        Case CodeLang.PowerShell : isKw = PsKw.Contains(word) AndAlso (i = 0 OrElse line(i - 1) <> "-"c AndAlso line(i - 1) <> "$"c)
                        Case CodeLang.Bat : isKw = BatKw.Contains(word) AndAlso (i = 0 OrElse line(i - 1) <> "%"c)
                        Case CodeLang.Lisp : isKw = LispKw.Contains(word) AndAlso (i = 0 OrElse line(i - 1) = "("c OrElse line(i - 1) = "'"c OrElse line(i - 1) = " "c)
                        Case CodeLang.Json : isKw = JsonLit.Contains(word)
                        Case CodeLang.Yaml : isKw = YamlLit.Contains(word) AndAlso Not PrevIsWordish(line, i) AndAlso NextEndsValue(line, j)
                    End Select
                    If isKw AndAlso Not afterDot Then Add(res, i, j - i, TokenKind.Keyword)
                    i = j
                    Continue While
                End If

                ' số
                If Char.IsDigit(c) AndAlso Not prevIdent Then
                    Dim j As Integer = EndOfNumber(line, i, lang)
                    Add(res, i, j - i, TokenKind.Number)
                    i = j
                    Continue While
                End If
                If c = "-"c AndAlso (lang = CodeLang.Json OrElse lang = CodeLang.Yaml) AndAlso i + 1 < n AndAlso Char.IsDigit(line(i + 1)) AndAlso Not prevIdent Then
                    Dim j As Integer = EndOfNumber(line, i + 1, lang)
                    Add(res, i, j - i, TokenKind.Number)
                    i = j
                    Continue While
                End If

                ' đặc thù từng ngôn ngữ
                If lang = CodeLang.Css Then
                    If c = "@"c Then
                        Dim j As Integer = i + 1
                        While j < n AndAlso (Char.IsLetterOrDigit(line(j)) OrElse line(j) = "-"c)
                            j += 1
                        End While
                        Add(res, i, j - i, TokenKind.Directive)
                        i = j
                        Continue While
                    ElseIf c = "#"c Then
                        Dim j As Integer = i + 1
                        While j < n AndAlso Uri.IsHexDigit(line(j))
                            j += 1
                        End While
                        If (j - i - 1 = 3 OrElse j - i - 1 = 4 OrElse j - i - 1 = 6 OrElse j - i - 1 = 8) AndAlso (j >= n OrElse Not Char.IsLetterOrDigit(line(j))) Then
                            Add(res, i, j - i, TokenKind.Number)
                            i = j
                            Continue While
                        End If
                    ElseIf c = "!"c AndAlso StartsAtCI(line, i, "!important") Then
                        Add(res, i, 10, TokenKind.Keyword)
                        i += 10
                        Continue While
                    ElseIf c = "-"c AndAlso i + 1 < n AndAlso (Char.IsDigit(line(i + 1)) OrElse (line(i + 1) = "."c AndAlso i + 2 < n AndAlso Char.IsDigit(line(i + 2)))) AndAlso Not prevIdent Then
                        Dim j As Integer = EndOfNumber(line, i + 1, lang)
                        Add(res, i, j - i, TokenKind.Number)
                        i = j
                        Continue While
                    End If
                    If c = "."c AndAlso i + 1 < n AndAlso Char.IsDigit(line(i + 1)) AndAlso Not prevIdent Then
                        Dim j As Integer = EndOfNumber(line, i + 1, lang)
                        Add(res, i, j - i, TokenKind.Number)
                        i = j
                        Continue While
                    End If
                ElseIf lang = CodeLang.Dcl AndAlso c = ":"c Then
                    Dim j As Integer = i + 1
                    While j < n AndAlso line(j) = " "c
                        j += 1
                    End While
                    Dim k As Integer = j
                    While k < n AndAlso IsIdentChar(line(k), lang)
                        k += 1
                    End While
                    If k > j Then
                        Add(res, i, k - i, TokenKind.Keyword)
                        i = k
                        Continue While
                    End If
                ElseIf lang = CodeLang.Bat AndAlso c = "%"c Then
                    Dim e As Integer = line.IndexOf("%"c, i + 1)
                    If e > i + 1 Then
                        Add(res, i, e - i + 1, TokenKind.Directive)
                        i = e + 1
                        Continue While
                    ElseIf i + 1 < n AndAlso (Char.IsDigit(line(i + 1)) OrElse line(i + 1) = "~"c OrElse line(i + 1) = "*"c) Then
                        Dim j As Integer = i + 1
                        While j < n AndAlso (Char.IsLetterOrDigit(line(j)) OrElse line(j) = "~"c OrElse line(j) = "*"c)
                            j += 1
                        End While
                        Add(res, i, j - i, TokenKind.Directive)
                        i = j
                        Continue While
                    End If
                End If
                i += 1
            End While
        End Sub

        Private Shared Function PrevIsWordish(s As String, i As Integer) As Boolean
            Return i > 0 AndAlso (Char.IsLetterOrDigit(s(i - 1)) OrElse s(i - 1) = "_"c OrElse s(i - 1) = "."c)
        End Function

        ''' <summary>Giá trị YAML là từ đơn: sau nó chỉ còn khoảng trắng, dấu phẩy, ], } hoặc chú thích.</summary>
        Private Shared Function NextEndsValue(s As String, j As Integer) As Boolean
            Dim k As Integer = j
            While k < s.Length AndAlso (s(k) = " "c OrElse s(k) = vbTab)
                k += 1
            End While
            Return k >= s.Length OrElse s(k) = ","c OrElse s(k) = "]"c OrElse s(k) = "}"c OrElse s(k) = "#"c
        End Function

        ''' <summary>HTML và XML: tên thẻ là Keyword, giá trị thuộc tính trong ngoặc là chuỗi, chú thích, doctype và &lt;? ?&gt; theo từng dòng.</summary>
        Private Shared Sub Markup(line As String, res As List(Of TokenSpan), isHtml As Boolean, ByRef st As LexState)
            Dim n As Integer = line.Length
            Dim i As Integer = 0
            Dim inTag As Boolean = False
            If st.Kind = 1 Then
                Dim ec As Integer = line.IndexOf("-->", StringComparison.Ordinal)
                If ec < 0 Then
                    Add(res, 0, n, TokenKind.Comment)
                    Return
                End If
                Add(res, 0, ec + 3, TokenKind.Comment)
                i = ec + 3
                st = New LexState()
            End If
            While i < n
                Dim c As Char = line(i)
                If Not inTag Then
                    If StartsAt(line, i, "<!--") Then
                        Dim e As Integer = line.IndexOf("-->", i + 4, StringComparison.Ordinal)
                        Dim stop_ As Integer = If(e < 0, n, e + 3)
                        If e < 0 Then st.Kind = 1
                        Add(res, i, stop_ - i, TokenKind.Comment)
                        i = stop_
                    ElseIf StartsAt(line, i, "<?") OrElse (StartsAt(line, i, "<!") AndAlso Not StartsAt(line, i, "<!--")) Then
                        Dim e As Integer = line.IndexOf(">"c, i)
                        Dim stop_ As Integer = If(e < 0, n, e + 1)
                        Add(res, i, stop_ - i, TokenKind.Directive)
                        i = stop_
                    ElseIf c = "<"c AndAlso i + 1 < n AndAlso (Char.IsLetter(line(i + 1)) OrElse line(i + 1) = "/"c) Then
                        Dim j As Integer = i + 1
                        If line(j) = "/"c Then j += 1
                        Dim k As Integer = j
                        While k < n AndAlso (Char.IsLetterOrDigit(line(k)) OrElse "-_:.".IndexOf(line(k)) >= 0)
                            k += 1
                        End While
                        If k > j Then
                            Add(res, j, k - j, TokenKind.Keyword)
                            inTag = True
                            i = k
                        Else
                            i += 1
                        End If
                    Else
                        i += 1
                    End If
                Else
                    If c = """"c OrElse c = "'"c Then
                        Dim e As Integer = line.IndexOf(c, i + 1)
                        Dim stop_ As Integer = If(e < 0, n, e + 1)
                        Add(res, i, stop_ - i, TokenKind.StringLit)
                        i = stop_
                    ElseIf c = ">"c Then
                        inTag = False
                        i += 1
                    Else
                        i += 1
                    End If
                End If
            End While
        End Sub
    End Class

End Namespace
