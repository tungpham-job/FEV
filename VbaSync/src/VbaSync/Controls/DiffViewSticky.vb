Imports System.Drawing
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Windows.Forms
Imports VbaSync.Core

Namespace Controls

    ''' <summary>
    ''' Dòng dính (sticky) ở đầu mỗi khung code của DiffView: khi dòng khai báo Sub/Function/Property đã cuộn khỏi khung, một dòng nền xanh nhạt
    ''' hiện tên Module/UserForm/Class và chữ ký hàm chứa dòng đầu khung (mỗi bên tính riêng). Chữ trên dòng dính bôi chọn và Ctrl+C được
    ''' (kéo chuột ra mép thì chữ tự cuộn ngang); nút ⤒ ở mép phải đưa dòng khai báo của bên đó lên đầu khung, bên kia cuộn theo.
    ''' Chỉ bật cho file VBA có tên Module (CompareForm gọi SetScopeOwner).
    ''' </summary>
    Partial Friend Class DiffView

        Private Structure ProcScope
            Public StartRow As Integer
            Public EndRow As Integer
            Public Sig As String
            Public No As Integer
        End Structure

        Private NotInheritable Class StickyInfo
            ''' <summary>Chữ bôi chọn và copy được: tên Module, hoặc tên Module › chữ ký hàm.</summary>
            Public Text As String = ""
            Public Sig As String = ""
            Public HasFn As Boolean
            Public No As Integer
            Public StartRow As Integer
        End Class

        Private Shared ReadOnly DeclRe As New Regex("^\s*(?:(?:Public|Private|Friend|Static|Global)\s+)*(?:Sub|Function|Property\s+(?:Get|Let|Set))\s+[\p{L}_][\p{L}\p{N}_]*",
                                                    RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant)
        Private Shared ReadOnly EndRe As New Regex("^\s*End\s+(?:Sub|Function|Property)\b", RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant)
        Private Shared ReadOnly StickyBack As Color = ColorTranslator.FromHtml(If(Palette.IsDark, "#1D3329", "#EAF3EE"))
        Private Shared ReadOnly StickyGutter As Color = ColorTranslator.FromHtml(If(Palette.IsDark, "#26443A", "#DCEBE2"))
        Private Shared ReadOnly StickyEdge As Color = ColorTranslator.FromHtml(If(Palette.IsDark, "#3C6B52", "#9CC9AE"))
        Private Const StkSep As String = " › "
        Private Const StkBtnW As Integer = 26

        Private ReadOnly _scopes As List(Of ProcScope)() = New List(Of ProcScope)() {New List(Of ProcScope)(), New List(Of ProcScope)()}
        Private _scopeModule As String = ""
        Private _scopeKind As String = ""

        ' Bôi chọn trên dòng dính: chỉ trong một khung, chỉ số ký tự trong StickyInfo.Text
        Private _stkSide As Integer = -1
        Private _stkA As Integer
        Private _stkB As Integer
        Private _stkDrag As Boolean
        Private _stkMouseX As Integer
        Private ReadOnly _stkScroll As Integer() = New Integer() {0, 0}
        Private ReadOnly _stkShown As String() = New String() {"", ""}
        Private _stkHot As Integer = -1
        Private _tipSide As Integer = -1
        Private ReadOnly _stkTimer As New Timer() With {.Interval = 40}
        Private ReadOnly _tip As New ToolTip()

        Private Sub StickyInit()
            AddHandler _stkTimer.Tick, Sub() StkAutoScroll()
        End Sub

        Private Sub StickyDispose()
            _stkTimer.Dispose()
            _tip.Dispose()
        End Sub

#Region "Dựng danh sách hàm"

        ''' <summary>Tên Module/UserForm/Class và nhãn loại ("Module", "UserForm", "Class") của file đang xem. Tên rỗng = tắt dòng dính.</summary>
        Public Sub SetScopeOwner(moduleName As String, kind As String)
            _scopeModule = If(moduleName, "")
            _scopeKind = If(kind, "")
            BuildScopes()
            Invalidate()
        End Sub

        Private Sub BuildScopes()
            _scopes(0).Clear()
            _scopes(1).Clear()
            _stkSide = -1
            _stkDrag = False
            _stkShown(0) = "" : _stkShown(1) = ""
            _stkScroll(0) = 0 : _stkScroll(1) = 0
            If Language <> CodeLang.Vba OrElse _scopeModule.Length = 0 OrElse _rows Is Nothing Then Return
            For side As Integer = 0 To 1
                Dim list As List(Of ProcScope) = _scopes(side)
                Dim isOpen As Boolean = False
                Dim cur As New ProcScope()
                For i As Integer = 0 To _rows.Count - 1
                    Dim r As DiffRow = _rows(i)
                    If IsPad(side, r) Then Continue For
                    Dim t As String = If(side = 0, r.OldText, r.NewText)
                    If t Is Nothing OrElse t.Length < 5 Then Continue For
                    Dim tt As String = t.TrimStart()
                    If tt.Length < 5 OrElse tt(0) = "'"c Then Continue For
                    If isOpen AndAlso EndRe.IsMatch(tt) Then
                        cur.EndRow = i
                        list.Add(cur)
                        isOpen = False
                    ElseIf DeclRe.IsMatch(tt) Then
                        If isOpen Then
                            cur.EndRow = i - 1
                            list.Add(cur)
                        End If
                        cur = New ProcScope() With {.StartRow = i, .EndRow = _rows.Count - 1, .Sig = SignatureAt(side, i), .No = If(side = 0, r.OldNo, r.NewNo)}
                        isOpen = True
                    End If
                Next
                If isOpen Then list.Add(cur)
            Next
        End Sub

        Private Function TextOfRow(side As Integer, i As Integer) As String
            Return If(If(side = 0, _rows(i).OldText, _rows(i).NewText), "")
        End Function

        ''' <summary>Chữ ký của hàm khai báo ở hàng i: gộp tối đa 5 dòng nối bằng dấu _, bỏ chú thích cuối dòng.</summary>
        Private Function SignatureAt(side As Integer, i As Integer) As String
            Dim sb As New StringBuilder()
            Dim k As Integer = i
            Dim n As Integer = 0
            Do
                Dim t As String = TextOfRow(side, k).Trim()
                Dim cont As Boolean = t.EndsWith("_", StringComparison.Ordinal) AndAlso t.Length > 1 AndAlso t(t.Length - 2) = " "c
                If cont Then t = t.Substring(0, t.Length - 1).TrimEnd()
                If sb.Length > 0 Then sb.Append(" ")
                sb.Append(t)
                n += 1
                If Not cont OrElse n >= 5 Then Exit Do
                Dim nx As Integer = k + 1
                While nx < _rows.Count AndAlso IsPad(side, _rows(nx))
                    nx += 1
                End While
                If nx >= _rows.Count Then Exit Do
                k = nx
            Loop
            Return Disp(StripComment(sb.ToString()))
        End Function

        Private Shared Function StripComment(s As String) As String
            Dim inStr As Boolean = False
            For i As Integer = 0 To s.Length - 1
                Dim c As Char = s(i)
                If c = """"c Then
                    inStr = Not inStr
                ElseIf c = "'"c AndAlso Not inStr Then
                    Return s.Substring(0, i).TrimEnd()
                End If
            Next
            Return s
        End Function

        ''' <summary>Chỉ số hàm (trong _scopes(side)) chứa hàng row, -1 nếu hàng nằm ngoài mọi hàm.</summary>
        Private Function ScopeIndexAt(side As Integer, row As Integer) As Integer
            Dim lst As List(Of ProcScope) = _scopes(side)
            Dim lo As Integer = 0, hi As Integer = lst.Count - 1, found As Integer = -1
            While lo <= hi
                Dim mid As Integer = (lo + hi) \ 2
                If lst(mid).StartRow <= row Then
                    found = mid
                    lo = mid + 1
                Else
                    hi = mid - 1
                End If
            End While
            If found >= 0 AndAlso lst(found).EndRow >= row Then Return found
            Return -1
        End Function

        ''' <summary>
        ''' Nội dung dòng dính của một khung, Nothing nếu không hiện (tắt, đang ở đầu file, hoặc dòng khai báo hàm đang là dòng đầu khung).
        ''' Dòng thật gần nhất (bên side) từ đầu khung trở lên quyết định hàm; nằm ngoài mọi hàm thì chỉ có tên Module.
        ''' </summary>
        Private Function StickyFor(side As Integer) As StickyInfo
            If _scopeModule.Length = 0 OrElse _vis.Count = 0 OrElse _vbar.Value <= 0 Then Return Nothing
            Dim top As Integer = TopRow
            Dim a As Integer = Math.Min(top, _rows.Count - 1)
            While a >= 0 AndAlso IsPad(side, _rows(a))
                a -= 1
            End While
            Dim sc As Integer = If(a >= 0, ScopeIndexAt(side, a), -1)
            ' Đầu khung là dòng đệm ngay sau dòng End của hàm (bên kia có thêm dòng): hàm đã kết thúc, chỉ hiện tên Module
            If sc >= 0 AndAlso a < top AndAlso _scopes(side)(sc).EndRow = a Then sc = -1
            Dim info As New StickyInfo()
            If sc >= 0 Then
                Dim s As ProcScope = _scopes(side)(sc)
                If s.StartRow = top Then Return Nothing
                info.HasFn = True
                info.Sig = s.Sig
                info.No = s.No
                info.StartRow = s.StartRow
                info.Text = _scopeModule & StkSep & s.Sig
            Else
                info.Text = _scopeModule
            End If
            Return info
        End Function

#End Region

#Region "Vị trí và chọn chữ"

        Private Function StkPaneX(side As Integer) As Integer
            Return If(side = 0, 1, 1 + PaneWidth + Gap)
        End Function

        Private Function StkBadgeW() As Integer
            If _scopeKind.Length = 0 Then Return 0
            Return TextRenderer.MeasureText(_scopeKind, _info, Size.Empty, TextFormatFlags.NoPadding).Width + 10
        End Function

        ''' <summary>Mép trái vùng chữ (chưa tính cuộn ngang).</summary>
        Private Function StkTextLeft(side As Integer) As Integer
            Dim b As Integer = StkBadgeW()
            Return StkPaneX(side) + NumW + IconW + 4 + b + If(b > 0, 6, 0)
        End Function

        Private Function StkTextRight(side As Integer, info As StickyInfo) As Integer
            Return StkPaneX(side) + PaneWidth - If(info.HasFn, StkBtnW, 0) - 2
        End Function

        Private Function StkMaxScroll(side As Integer, info As StickyInfo) As Integer
            Dim visible As Integer = StkTextRight(side, info) - StkTextLeft(side)
            Return Math.Max(0, TextW(info.Text) - visible + 12)
        End Function

        ''' <summary>Vị trí ký tự gần nhất với x trên dòng dính.</summary>
        Private Function StkColAt(side As Integer, info As StickyInfo, x As Integer) As Integer
            Dim rel As Integer = x - (StkTextLeft(side) - _stkScroll(side))
            Dim line As String = info.Text
            If rel <= 0 OrElse line.Length = 0 Then Return 0
            Dim lo As Integer = 0, hi As Integer = line.Length
            While lo < hi
                Dim mid As Integer = (lo + hi + 1) \ 2
                If TextW(line.Substring(0, mid)) <= rel Then lo = mid Else hi = mid - 1
            End While
            If lo < line.Length Then
                Dim w0 As Integer = TextW(line.Substring(0, lo))
                Dim w1 As Integer = TextW(line.Substring(0, lo + 1))
                If rel - w0 > (w1 - w0) \ 2 Then lo += 1
            End If
            Return lo
        End Function

        Private Function StickyHitSide(x As Integer, y As Integer) As Integer
            If y < 1 + HeaderH OrElse y >= 1 + HeaderH + RowH Then Return -1
            Dim s As Integer = PaneAt(x)
            If s < 0 OrElse StickyFor(s) Is Nothing Then Return -1
            Return s
        End Function

        Private Function InJumpButton(side As Integer, info As StickyInfo, x As Integer) As Boolean
            Return info.HasFn AndAlso x >= StkPaneX(side) + PaneWidth - StkBtnW AndAlso x < StkPaneX(side) + PaneWidth
        End Function

        Private Function StickySelectedText() As String
            Dim info As StickyInfo = StickyFor(_stkSide)
            If info Is Nothing Then Return ""
            Dim s0 As Integer = Math.Min(Math.Min(_stkA, _stkB), info.Text.Length)
            Dim s1 As Integer = Math.Min(Math.Max(_stkA, _stkB), info.Text.Length)
            Return If(s1 > s0, info.Text.Substring(s0, s1 - s0), "")
        End Function

#End Region

#Region "Chuột"

        ''' <summary>Trả về True nếu chuột bấm trúng dòng dính (đã xử lý, phần còn lại của OnMouseDown bỏ qua).</summary>
        Private Function StickyMouseDown(e As MouseEventArgs) As Boolean
            Dim sd As Integer = StickyHitSide(e.X, e.Y)
            If sd < 0 Then
                If _stkSide >= 0 AndAlso e.Button = MouseButtons.Left Then
                    _stkSide = -1
                    Invalidate()
                End If
                Return False
            End If
            _lastSide = sd
            _menuRow = -1
            If e.Button <> MouseButtons.Left Then Return True
            Dim info As StickyInfo = StickyFor(sd)
            If InJumpButton(sd, info, e.X) Then
                JumpToScope(info)
                Return True
            End If
            _selSide = -1
            _stkSide = sd
            Dim c As Integer = StkColAt(sd, info, e.X)
            _stkA = c : _stkB = c
            _stkDrag = True
            _stkMouseX = e.X
            Capture = True
            _stkTimer.Start()
            Invalidate()
            Return True
        End Function

        Private Function StickyMouseMove(e As MouseEventArgs) As Boolean
            If _stkDrag Then
                _stkMouseX = e.X
                StkAutoScroll()
                Return True
            End If
            If _dragging Then Return False
            Dim sd As Integer = StickyHitSide(e.X, e.Y)
            If sd < 0 Then
                If _tipSide >= 0 Then
                    _tip.Hide(Me)
                    _tipSide = -1
                End If
                If _stkHot >= 0 Then
                    _stkHot = -1
                    Invalidate()
                End If
                Return False
            End If
            Dim info As StickyInfo = StickyFor(sd)
            Dim onBtn As Boolean = InJumpButton(sd, info, e.X)
            Cursor = If(onBtn, Cursors.Hand, Cursors.IBeam)
            Dim hot As Integer = If(onBtn, sd, -1)
            If hot <> _stkHot Then
                _stkHot = hot
                Invalidate()
            End If
            If onBtn Then
                If _tipSide <> sd Then
                    _tipSide = sd
                    _tip.Show(Loc.T("Về đầu hàm") & ": " & info.Sig, Me, e.X + 12, e.Y + 20, 4000)
                End If
            ElseIf _tipSide >= 0 Then
                _tip.Hide(Me)
                _tipSide = -1
            End If
            Return True
        End Function

        Private Function StickyMouseUp() As Boolean
            If Not _stkDrag Then Return False
            _stkDrag = False
            _stkTimer.Stop()
            Capture = False
            If _stkA = _stkB Then _stkSide = -1
            Invalidate()
            Return True
        End Function

        ''' <summary>Nhấp đúp trên dòng dính: chọn cả từ (không áp dụng cho nút ⤒).</summary>
        Private Function StickyDoubleClick(e As MouseEventArgs) As Boolean
            Dim sd As Integer = StickyHitSide(e.X, e.Y)
            If sd < 0 Then Return False
            If e.Button <> MouseButtons.Left Then Return True
            Dim info As StickyInfo = StickyFor(sd)
            If InJumpButton(sd, info, e.X) Then Return True
            Dim line As String = info.Text
            If line.Length > 0 Then
                Dim c As Integer = Math.Min(StkColAt(sd, info, e.X), line.Length - 1)
                Dim word As Boolean = IsWordChar(line(c))
                Dim s As Integer = c, f As Integer = c + 1
                While s > 0 AndAlso IsWordChar(line(s - 1)) = word
                    s -= 1
                End While
                While f < line.Length AndAlso IsWordChar(line(f)) = word
                    f += 1
                End While
                _selSide = -1
                _stkSide = sd
                _stkA = s : _stkB = f
                Invalidate()
            End If
            Return True
        End Function

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            MyBase.OnMouseLeave(e)
            If _tipSide >= 0 Then
                _tip.Hide(Me)
                _tipSide = -1
            End If
            If _stkHot >= 0 Then
                _stkHot = -1
                Invalidate()
            End If
        End Sub

        ''' <summary>Đang kéo chọn: chuột ra ngoài mép vùng chữ thì chữ tự cuộn ngang (Timer gọi liên tục khi giữ chuột), chọn tới hết nội dung dòng dính.</summary>
        Private Sub StkAutoScroll()
            If Not _stkDrag OrElse _stkSide < 0 Then Return
            Dim info As StickyInfo = StickyFor(_stkSide)
            If info Is Nothing Then Return
            Dim left As Integer = StkTextLeft(_stkSide)
            Dim right As Integer = StkTextRight(_stkSide, info)
            Dim v As Integer = _stkScroll(_stkSide)
            If _stkMouseX > right Then
                v += Math.Min(60, (_stkMouseX - right) \ 2 + 6)
            ElseIf _stkMouseX < left Then
                v -= Math.Min(60, (left - _stkMouseX) \ 2 + 6)
            End If
            v = Math.Max(0, Math.Min(v, StkMaxScroll(_stkSide, info)))
            _stkScroll(_stkSide) = v
            _stkB = StkColAt(_stkSide, info, _stkMouseX)
            Invalidate()
        End Sub

        ''' <summary>Nút ⤒: đưa dòng khai báo của hàm lên đầu khung; hai khung dùng chung thanh cuộn dọc nên bên kia cuộn tới dòng tương ứng.</summary>
        Private Sub JumpToScope(info As StickyInfo)
            If info Is Nothing OrElse Not info.HasFn Then Return
            If _tipSide >= 0 Then
                _tip.Hide(Me)
                _tipSide = -1
            End If
            ScrollToRow(info.StartRow, False)
            Invalidate()
        End Sub

#End Region

#Region "Vẽ"

        Private Sub DrawSticky(g As Graphics, side As Integer)
            Dim info As StickyInfo = StickyFor(side)
            If info Is Nothing Then
                _stkShown(side) = ""
                _stkScroll(side) = 0
                If _stkSide = side AndAlso Not _stkDrag Then _stkSide = -1
                Return
            End If
            If _stkShown(side) <> info.Text Then
                _stkShown(side) = info.Text
                _stkScroll(side) = 0
                If _stkSide = side AndAlso Not _stkDrag Then _stkSide = -1
            End If
            Dim x As Integer = StkPaneX(side)
            Dim w As Integer = PaneWidth
            Dim y As Integer = 1 + HeaderH

            Using b As New SolidBrush(StickyBack)
                g.FillRectangle(b, x, y, w, RowH)
            End Using
            Using b As New SolidBrush(StickyGutter)
                g.FillRectangle(b, x, y, NumW + IconW, RowH)
            End Using
            Using p As New Pen(StickyEdge, 2.0F)
                g.DrawLine(p, x, y + RowH - 1, x + w, y + RowH - 1)
            End Using
            If info.HasFn Then
                TextRenderer.DrawText(g, info.No.ToString(), _code, New Rectangle(x, y, NumW - 6, RowH), Palette.Muted,
                                      TextFormatFlags.Right Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine)
            End If

            ' Nhãn loại thành phần (UserForm, Module, Class), cố định, không thuộc phần chọn được
            Dim bw As Integer = StkBadgeW()
            If bw > 0 Then
                Dim br As New Rectangle(x + NumW + IconW + 4, y + 2, bw, RowH - 5)
                Using b As New SolidBrush(Palette.Surface)
                    g.FillRectangle(b, br)
                End Using
                Using p As New Pen(StickyEdge)
                    g.DrawRectangle(p, br)
                End Using
                TextRenderer.DrawText(g, _scopeKind, _info, br, Palette.Dark,
                                      TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine)
            End If

            Dim left As Integer = StkTextLeft(side)
            Dim right As Integer = StkTextRight(side, info)
            ' Chữ vẽ vào ảnh tạm đúng bằng vùng chữ rồi dán lên: TextRenderer không tuân theo clip của Graphics nên nếu vẽ thẳng, chữ dài sẽ tràn sang nút và khung kế bên
            Dim regionW As Integer = Math.Max(1, right - left)
            Using bmp As New Bitmap(regionW, RowH)
                Using gb As Graphics = Graphics.FromImage(bmp)
                    gb.Clear(StickyBack)
                    Dim tx As Integer = -_stkScroll(side)
                    If _stkSide = side Then
                        Dim s0 As Integer = Math.Min(Math.Min(_stkA, _stkB), info.Text.Length)
                        Dim s1 As Integer = Math.Min(Math.Max(_stkA, _stkB), info.Text.Length)
                        If s1 > s0 Then
                            Dim x1 As Integer = tx + TextW(info.Text.Substring(0, s0))
                            Dim x2 As Integer = tx + TextW(info.Text.Substring(0, s1))
                            Using b As New SolidBrush(Color.FromArgb(If(Palette.IsDark, 110, 90), 51, 144, 255))
                                gb.FillRectangle(b, x1, 0, Math.Max(2, x2 - x1), RowH)
                            End Using
                        End If
                    End If
                    Dim modW As Integer = TextW(_scopeModule)
                    TextRenderer.DrawText(gb, _scopeModule, _code, New Rectangle(tx, 0, modW + 40, RowH), Palette.Ink, TextFlags)
                    If info.HasFn Then
                        Dim sepW As Integer = TextW(_scopeModule & StkSep)
                        TextRenderer.DrawText(gb, StkSep, _code, New Rectangle(tx + modW, 0, sepW - modW + 40, RowH), Palette.Muted, TextFlags)
                        Dim st0 As LexState
                        DrawColored(gb, info.Sig, tx + sepW, 0, st0)
                    End If
                End Using
                g.DrawImageUnscaled(bmp, left, y)
            End Using
            ' Đường viền dưới của dòng dính vẽ lại phía trên ảnh chữ
            Using p As New Pen(StickyEdge, 2.0F)
                g.DrawLine(p, left, y + RowH - 1, right, y + RowH - 1)
            End Using
            If info.HasFn Then DrawJumpButton(g, New Rectangle(x + w - StkBtnW + 2, y + 2, StkBtnW - 6, RowH - 5), _stkHot = side)
        End Sub

        ''' <summary>Nút ⤒ (thanh ngang phía trên, mũi tên hướng lên), vẽ bằng nét để không phụ thuộc font.</summary>
        Private Sub DrawJumpButton(g As Graphics, r As Rectangle, hot As Boolean)
            Using b As New SolidBrush(If(hot, Palette.Dark, Palette.Surface))
                g.FillRectangle(b, r)
            End Using
            Using p As New Pen(StickyEdge)
                g.DrawRectangle(p, r)
            End Using
            Dim cx As Integer = r.X + r.Width \ 2
            Dim ink As Color = If(hot, Color.White, Palette.Dark)
            Dim old As Drawing2D.SmoothingMode = g.SmoothingMode
            g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias
            Using p As New Pen(ink, 1.6F)
                g.DrawLine(p, cx - 4, r.Y + 4, cx + 4, r.Y + 4)
                g.DrawLine(p, cx, r.Bottom - 3, cx, r.Y + 6)
                g.DrawLine(p, cx - 3, r.Y + 9, cx, r.Y + 6)
                g.DrawLine(p, cx + 3, r.Y + 9, cx, r.Y + 6)
            End Using
            g.SmoothingMode = old
        End Sub

#End Region

    End Class

End Namespace
