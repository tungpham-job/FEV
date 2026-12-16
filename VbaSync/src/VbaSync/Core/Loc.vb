Imports System.Drawing
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Windows.Forms

Namespace Core

    ''' <summary>
    ''' Dịch giao diện sang tiếng Nhật. Mã nguồn vẫn viết bằng tiếng Việt; chuỗi được dịch ở nơi hiển thị.
    ''' Bảng dịch: khóa là câu tiếng Việt, {0} {1}... là phần thay đổi (tên file, số lượng...).
    ''' Dịch từng dòng; nếu cả dòng không khớp thì thử tách theo " · " rồi theo câu (". ").
    ''' </summary>
    Public Module Loc

        Private _ja As Boolean?

        ' Chốt ngôn ngữ lúc khởi động: đổi ngôn ngữ trong Cài đặt chỉ có hiệu lực sau khi mở lại, giao diện không bị lẫn hai thứ tiếng
        Public ReadOnly Property IsJa As Boolean
            Get
                If Not _ja.HasValue Then _ja = (AppSettings.Current.Language = "ja")
                Return _ja.Value
            End Get
        End Property

        Private _fontName As String

        ''' <summary>Font giao diện: Arial cho tiếng Việt, font tiếng Nhật của Windows cho tiếng Nhật.</summary>
        Public ReadOnly Property FontName As String
            Get
                If _fontName Is Nothing Then
                    _fontName = "Arial"
                    If IsJa Then
                        For Each name As String In {"Yu Gothic UI", "Meiryo UI", "MS UI Gothic"}
                            If FontFamily.Families.Any(Function(f) f.Name = name) Then
                                _fontName = name
                                Exit For
                            End If
                        Next
                    End If
                End If
                Return _fontName
            End Get
        End Property

        Private Class Pattern
            Public Rx As Regex
            Public Ja As String
            Public Weight As Integer
        End Class

        Private ReadOnly _exact As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Private ReadOnly _patterns As New List(Of Pattern)
        Private ReadOnly _cache As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Private _loaded As Boolean

        ''' <summary>Dịch một chuỗi (có thể nhiều dòng). Tiếng Việt hoặc chuỗi không có trong bảng thì giữ nguyên.</summary>
        Public Function T(s As String) As String
            If String.IsNullOrEmpty(s) OrElse Not IsJa Then Return s
            EnsureLoaded()
            Dim hit As String = Nothing
            If _cache.TryGetValue(s, hit) Then Return hit
            Dim lines As String() = s.Replace(vbCrLf, vbLf).Split(ControlChars.Lf)
            For i As Integer = 0 To lines.Length - 1
                lines(i) = TLine(lines(i))
            Next
            hit = String.Join(vbCrLf, lines)
            _cache(s) = hit
            Return hit
        End Function

        ''' <summary>Dịch tất cả Label, CheckBox, nút, tiêu đề form và tiêu đề cột bảng trong cây control (gọi một lần sau khi dựng giao diện).</summary>
        Public Sub Apply(root As Control)
            If Not IsJa Then Return
            If TypeOf root Is Form OrElse TypeOf root Is Label OrElse TypeOf root Is ButtonBase Then
                root.Text = T(root.Text)
            End If
            Dim grid As DataGridView = TryCast(root, DataGridView)
            If grid IsNot Nothing Then
                For Each col As DataGridViewColumn In grid.Columns
                    col.HeaderText = T(col.HeaderText)
                Next
            End If
            For Each c As Control In root.Controls
                Apply(c)
            Next
        End Sub

        ' ---- Dòng nội dung do XlsxReader sinh ra (Cột, Hàng, Ô gộp, rộng, viền...): chỉ dịch khi hiển thị, không đổi dữ liệu so sánh ----
        Private ReadOnly DataColRx As New Regex("^(Cột|Hàng) (\S+) : ", RegexOptions.Compiled)

        Private ReadOnly DataLinePrefix As String()() = {
            New String() {"Mặc định hàng/cột : ", "行/列の既定値 : "}, New String() {"Thuộc tính sheet : ", "シートのプロパティ : "},
            New String() {"Khung nhìn : ", "表示設定 : "}, New String() {"In ấn : ", "印刷 : "},
            New String() {"Bảo vệ sheet : ", "シート保護 : "}, New String() {"Phiên âm : ", "ふりがな : "},
            New String() {"Bỏ qua cảnh báo lỗi : ", "エラーチェックの無視 : "}, New String() {"Liên kết : ", "ハイパーリンク : "},
            New String() {"Kiểm tra dữ liệu : ", "入力規則 : "}, New String() {"Định dạng có điều kiện : ", "条件付き書式 : "},
            New String() {"Bộ lọc : ", "フィルター : "}, New String() {"Sắp xếp : ", "並べ替え : "}, New String() {"Bảng : ", "テーブル : "},
            New String() {"Ghi chú chuỗi ", "スレッドコメント "}, New String() {"Ghi chú ", "コメント "}, New String() {"Mở rộng (", "拡張 ("},
            New String() {"Hình VML", "VMLオブジェクト"}, New String() {"Hình (không rõ loại)", "図形（種類不明）"}, New String() {"Hình """, "図形 """},
            New String() {"Ô gộp ", "結合セル "}, New String() {"Phần khác: ", "その他の部分: "}}

        Private ReadOnly DataExact As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
            {"ẩn", "非表示"}, {"hiện", "表示"}, {"ẩn sâu (veryHidden)", "完全非表示 (veryHidden)"}, {"thu gọn", "折りたたみ"}, {"phiên âm", "ふりがな"},
            {"viền dày trên", "太い上罫線"}, {"viền dày dưới", "太い下罫線"}, {"tiền tố nháy đơn", "先頭のアポストロフィ"}}

        Private ReadOnly DataPartPrefix As String()() = {
            New String() {"rộng ", "幅 "}, New String() {"cao ", "高さ "}, New String() {"nhóm ", "グループ "},
            New String() {"số dựng sẵn #", "数値書式 組み込み #"}, New String() {"số ", "数値書式 "},
            New String() {"dạng{", "形状{"}, New String() {"nền{", "塗りつぶし{"}, New String() {"viền{", "罫線{"}, New String() {"căn(", "配置("}, New String() {"bảo vệ(", "保護("},
            New String() {"kiểu có tên ", "名前付きスタイル "}, New String() {"chữ định dạng riêng ", "リッチテキスト "},
            New String() {"màu tab ", "シート見出しの色 "}, New String() {"thiết lập sheet (ngoài giá trị ô)", "シート設定（セルの値以外）"},
            New String() {"thiết lập (ngoài danh sách sheet và tên vùng)", "設定（シート一覧と名前の定義以外）"},
            New String() {"chi tiết ", "詳細 "}, New String() {"mã ", "コード "}, New String() {"phụ ", "補助 "}, New String() {"trường ", "フィールド "},
            New String() {"dữ liệu ", "データ "}, New String() {"định dạng chữ ", "文字書式 "}}

        Private ReadOnly DataInline As String()() = {
            New String() {" mô tả ", " 説明 "}, New String() {" cỡ ", " サイズ "}, New String() {" chữ ", " 文字 "}, New String() {" liên kết ", " リンク "},
            New String() {" ảnh ", " 画像 "}, New String() {" biểu đồ ", " グラフ "}, New String() {" tiêu đề ", " タイトル "},
            New String() {" = liên kết ngoài ", " = 外部リンク "}, New String() {"(không đọc được)", "(読み取り不可)"}, New String() {", trả lời", ", 返信"},
            New String() {", đã xong", ", 完了"}, New String() {"(người ", "(ユーザー "}, New String() {" (phần phụ)", "（補助部分）"}}

        Private Function TDataPart(part As String, Optional depth As Integer = 0) As String
            Dim ex As String = Nothing
            If DataExact.TryGetValue(part, ex) Then Return ex
            If part.StartsWith("kiểu ", StringComparison.Ordinal) AndAlso Not part.StartsWith("kiểu có tên ", StringComparison.Ordinal) Then
                Return "スタイル " & TDataPart(part.Substring(5), depth + 1)
            End If
            For Each p As String() In DataPartPrefix
                If part.StartsWith(p(0), StringComparison.Ordinal) Then Return p(1) & part.Substring(p(0).Length)
            Next
            If depth = 0 Then
                Dim k As Integer = part.IndexOf(" : ", StringComparison.Ordinal)
                If k > 0 AndAlso k < 60 Then Return part.Substring(0, k + 3) & TDataPart(part.Substring(k + 3), 1)
            End If
            Return part
        End Function

        ''' <summary>Dịch một dòng nội dung so sánh Excel (Định dạng/Đối tượng/Sheet/Tên vùng) sang tiếng Nhật khi giao diện là tiếng Nhật; ngôn ngữ khác trả nguyên.</summary>
        Public Function TData(line As String) As String
            If Not IsJa OrElse String.IsNullOrEmpty(line) Then Return line
            Dim s As String = line
            Dim m As System.Text.RegularExpressions.Match = DataColRx.Match(s)
            If m.Success Then
                s = If(m.Groups(1).Value = "Cột", "列 ", "行 ") & m.Groups(2).Value & " : " & s.Substring(m.Length)
            Else
                For Each p As String() In DataLinePrefix
                    If s.StartsWith(p(0), StringComparison.Ordinal) Then s = p(1) & s.Substring(p(0).Length) : Exit For
                Next
            End If
            Dim parts As String() = s.Split(New String() {" · "}, StringSplitOptions.None)
            For i As Integer = 0 To parts.Length - 1
                parts(i) = TDataPart(parts(i))
            Next
            s = String.Join(" · ", parts)
            Dim segs As String() = s.Split(""""c)
            For i As Integer = 0 To segs.Length - 1 Step 2
                For Each p As String() In DataInline
                    segs(i) = segs(i).Replace(p(0), p(1))
                Next
            Next
            Return String.Join("""", segs)
        End Function

        ' Tên mục so sánh Excel: "[Sheet] tên · Giá trị / Định dạng / Đối tượng" (tên sheet giữ nguyên, chỉ dịch phần nhãn)
        Private ReadOnly EntryRx As New Regex("\[Sheet\] (.+?) · (Giá trị|Định dạng|Đối tượng)(?= · |$)", RegexOptions.Compiled)

        Private Function EntryNames(core As String) As String
            If Not core.Contains("[Sheet] ") Then Return core
            Return EntryRx.Replace(core, Function(m As System.Text.RegularExpressions.Match) As String
                                             Dim lab As String = m.Groups(2).Value
                                             lab = If(lab = "Giá trị", "値", If(lab = "Định dạng", "書式", "オブジェクト"))
                                             Return "[シート] " & m.Groups(1).Value & " · " & lab
                                         End Function)
        End Function

        Private Function TLine(line As String) As String
            Dim core As String = line.Trim()
            If core.Length = 0 Then Return line
            Dim lead As String = line.Substring(0, line.Length - line.TrimStart().Length)
            Dim pre As String = EntryNames(core)
            Dim named As Boolean = Not String.Equals(pre, core, StringComparison.Ordinal)
            core = pre

            Dim r As String = Match(core)
            If r Is Nothing AndAlso core.Contains(" · ") Then
                Dim parts As String() = core.Split(New String() {" · "}, StringSplitOptions.None)
                Dim any As Boolean = False
                For i As Integer = 0 To parts.Length - 1
                    Dim m As String = Match(parts(i))
                    If m Is Nothing Then m = BySentence(parts(i))
                    If m IsNot Nothing Then parts(i) = m : any = True
                Next
                If any Then r = String.Join(" · ", parts)
            End If
            If r Is Nothing Then r = BySentence(core)
            If r Is Nothing Then Return If(named, lead & core, line)
            Return lead & r
        End Function

        ' Dòng gồm nhiều câu: dịch từng câu, câu nào không có trong bảng thì giữ nguyên
        Private Function BySentence(core As String) As String
            Dim sentences As String() = Regex.Split(core, "(?<=\.) (?=\p{Lu})")
            If sentences.Length < 2 Then Return Nothing
            Dim any As Boolean = False
            For i As Integer = 0 To sentences.Length - 1
                Dim m As String = Match(sentences(i))
                If m IsNot Nothing Then sentences(i) = m : any = True
            Next
            If Not any Then Return Nothing
            Return String.Concat(sentences)
        End Function

        Private Function Match(core As String) As String
            Dim ja As String = Nothing
            If _exact.TryGetValue(core, ja) Then Return ja
            For Each p As Pattern In _patterns
                Dim m As System.Text.RegularExpressions.Match = p.Rx.Match(core)
                If Not m.Success Then Continue For
                Dim res As String = p.Ja
                For g As Integer = 1 To m.Groups.Count - 1
                    res = res.Replace("{" & (g - 1) & "}", TLine(m.Groups(g).Value))
                Next
                Return res
            Next
            Return Nothing
        End Function

        Private Sub Add(vi As String, ja As String)
            If vi.Contains("{0}") Then
                Dim sb As New StringBuilder("^")
                Dim weight As Integer = 0
                Dim pos As Integer = 0
                Dim holes As MatchCollection = Regex.Matches(vi, "\{\d\}")
                For Each h As System.Text.RegularExpressions.Match In holes
                    Dim lit As String = vi.Substring(pos, h.Index - pos)
                    sb.Append(Regex.Escape(lit))
                    weight += lit.Length
                    ' Phần thay đổi không được chứa " · " để dòng dạng "Lines: n · ..." còn được tách theo từng đoạn
                    sb.Append(If(h.Index + h.Length = vi.Length, "((?:(?! · ).)+)", "((?:(?! · ).)+?)"))
                    pos = h.Index + h.Length
                Next
                Dim tail As String = vi.Substring(pos)
                sb.Append(Regex.Escape(tail)).Append("$")
                weight += tail.Length
                _patterns.Add(New Pattern With {.Rx = New Regex(sb.ToString(), RegexOptions.Singleline), .Ja = ja, .Weight = weight})
            Else
                _exact(vi) = ja
            End If
        End Sub

        Private Sub EnsureLoaded()
            If _loaded Then Return
            _loaded = True
            Load()
            _patterns.Sort(Function(a, b) b.Weight.CompareTo(a.Weight))
        End Sub

        Private Sub Load()
            ' ===== Cửa sổ chính =====
            Add("Đồng bộ code VBA", "VBAコード同期")
            Add("File VBA (*.xlsm;*.xlam;*.dvb)|*.xlsm;*.xlam;*.dvb|File Excel có VBA (*.xlsm;*.xlam)|*.xlsm;*.xlam|File VBA của CAD (*.dvb)|*.dvb|Tất cả file|*.*", "VBAファイル (*.xlsm;*.xlam;*.dvb)|*.xlsm;*.xlam;*.dvb|VBA付きExcelファイル (*.xlsm;*.xlam)|*.xlsm;*.xlam|CADのVBAファイル (*.dvb)|*.dvb|すべてのファイル|*.*")
            Add("Chỉ hỗ trợ file .xlsm, .xlam và .dvb", ".xlsm、.xlam、.dvb のみ対応しています")
            Add("So sánh code VBA", "VBAコード比較")
            Add("File A · Cũ", "ファイルA · 旧")
            Add("File B · Mới", "ファイルB · 新")
            Add("A · Cũ", "A · 旧")
            Add("B · Mới", "B · 新")
            Add("Tên component", "コンポーネント名")
            Add("Kết quả", "結果")
            Add("Dòng A", "行数A")
            Add("Dòng B", "行数B")
            Add("Khác nhau", "差異あり")
            Add("Giống nhau", "同一")
            Add("Chỉ có ở A", "Aのみ")
            Add("Chỉ có ở B", "Bのみ")
            Add("Chỉ A", "Aのみ")
            Add("Chỉ B", "Bのみ")
            Add("Đổi bên", "左右入替")
            Add("So sánh", "比較する")
            Add("Chọn hai file VBA cùng loại rồi bấm So sánh", "同じ種類のVBAファイルを2つ選び、「比較する」を押してください")
            Add("Bấm So sánh để bắt đầu", "「比較する」を押すと開始します")
            Add("Hai file phải cùng loại (.xlsm/.xlam hoặc .dvb)", "2つのファイルは同じ種類（.xlsm/.xlam または .dvb）にしてください")
            Add("Hai file là cùng một file", "同じファイルが選択されています")
            Add("Đang đọc code", "コード読み込み中")
            Add("So sánh thất bại", "比較に失敗しました")
            Add("Không đọc được file VBA", "VBAファイルを読み込めません")
            Add("Hai file giống nhau", "2つのファイルは同一です")
            Add("Có {0} component khác nhau", "{0} 件のコンポーネントに差異があります")
            Add("Không có trong file này", "このファイルにはありません")
                       Add("Đồng bộ code Excel VBA", "Excel VBA コード同期")
            Add("Đồng bộ code CAD VBA", "CAD VBA コード同期")
            Add("Cài đặt", "設定")
            Add("Setting", "設定")
            Add("File VBA", "VBAファイル")
            Add("Thư mục code", "コードフォルダー")
            Add("Đổi ▼", "変更 ▼")
            Add("Mở", "開く")
            Add("Export", "エクスポート")
            Add("Import ({0})", "インポート ({0})")
            Add("So sánh ngay", "今すぐ比較")
            Add("Chọn file đã sửa", "変更済みを選択")
            Add("Chọn tất cả", "すべて選択")
            Add("Bỏ chọn", "選択解除")
            Add("Làm mới", "更新")
            Add("Xem khác biệt", "差分を表示")
            Add("Tìm tên file...", "ファイル名を検索...")
            Add("Tất cả", "すべて")
            Add("Đã sửa", "変更済み")
            Add("Mới", "新規")
            Add("Xung đột", "競合")
            Add("Không đổi", "変更なし")
            Add("Đã xóa", "削除済み")
            Add("Cần export lại", "要再エクスポート")
            Add("Chọn", "選択")
            Add("Tên file", "ファイル名")
            Add("Loại", "種類")
            Add("Trạng thái", "状態")
            Add("Sửa lúc", "更新日時")
            Add("Dòng", "行数")
            Add("Khác", "その他")
            Add("Không có file nào phù hợp", "該当するファイルがありません")
            Add("Backup trước khi import", "インポート前にバックアップ")
            Add("Khôi phục backup", "バックアップから復元")
            Add("Xem log", "ログを表示")
            Add("Gần đây", "最近使用")
            Add("Chọn file...", "ファイルを選択...")
            Add("Xem Summary", "サマリーを見る")
            Add("Ghi chú cho bản backup (tùy chọn)", "バックアップのメモ（任意）")
            Add("An toàn", "安全")
            Add("Lý do", "理由")
            Add("Ghi chú", "メモ")
            Add("Nội dung", "内容")
            Add("(chưa có summary)", "（summary なし）")
            Add("Bản backup này chưa có summary.txt", "このバックアップには summary.txt がありません")
            Add("Ghi chú / Nội dung", "メモ / 内容")
            Add("file", "ファイル")
            Add("Hủy giữa chừng", "途中で中止")
            Add("Thành công, compile OK", "成功（コンパイルOK）")
            Add("Thành công, compile có lỗi", "成功（コンパイルエラーあり）")
            Add("Thành công, chưa compile được", "成功（コンパイル未実施）")
            Add("Mở file", "ファイルを開く")
            Add("Mở thư mục chứa file", "ファイルの場所を開く")
            Add("Sao chép đường dẫn", "パスをコピー")
            Add("Sao chép đường dẫn thư mục .AllowedFolder", ".AllowedFolder フォルダーのパスをコピー")
            Add("Mở file A (cũ)", "ファイルAを開く（旧）")
            Add("Mở file B (mới)", "ファイルBを開く（新）")
            Add("Mở thư mục chứa file A", "ファイルAの場所を開く")
            Add("Mở thư mục chứa file B", "ファイルBの場所を開く")
            Add("Sao chép đường dẫn A", "Aのパスをコピー")
            Add("Sao chép đường dẫn B", "Bのパスをコピー")
            Add("Đã mở file", "ファイルを開きました")
            Add("Đã mở thư mục chứa file", "ファイルの場所を開きました")
            Add("Đã sao chép đường dẫn", "パスをコピーしました")
            Add("File không còn trên đĩa", "ファイルがディスク上にありません")
            Add("Không mở được thư mục chứa file", "ファイルの場所を開けません")
            Add("Không sao chép được đường dẫn", "パスをコピーできません")
            Add("Mặc định", "既定")
            Add("Bấm Đổi rồi chọn Mặc định hoặc Chọn thư mục...", "「変更」から「既定」または「フォルダーを選択...」を選んでください")
            Add("Không nạp được cặp này, file hoặc thư mục không còn hoặc không cùng loại", "このペアを読み込めません。ファイルまたはフォルダーが存在しないか、種類が異なります")
            Add("Chọn file VBA", "VBAファイルを選択")
            Add("Chọn thư mục code", "コードフォルダーを選択")
            Add("File Excel có VBA (*.xlsm;*.xlam)|*.xlsm;*.xlam|Tất cả file|*.*", "VBA付きExcelファイル (*.xlsm;*.xlam)|*.xlsm;*.xlam|すべてのファイル|*.*")
            Add("File VBA của CAD (*.dvb)|*.dvb|Tất cả file|*.*", "CADのVBAファイル (*.dvb)|*.dvb|すべてのファイル|*.*")
            Add("Chưa chọn file", "ファイル未選択")
            Add("Chưa chọn thư mục", "フォルダー未選択")
            Add("Đã làm mới danh sách lúc {0}", "一覧を更新しました（{0}）")
            Add("Đã làm mới lúc {0}", "更新しました（{0}）")
            Add("Sẵn sàng", "準備完了")
            Add("Export lần cuối {0}", "前回のエクスポート {0}")
            Add("Chưa export lần nào", "エクスポート履歴なし")
            Add("Chưa chọn file VBA", "VBAファイルが未選択です")
            Add("Hãy chọn file VBA và thư mục code trước", "先にVBAファイルとコードフォルダーを選択してください")
            Add("Chỉ hỗ trợ file .xlsm và .xlam", ".xlsm と .xlam のみ対応しています")
            Add("Chế độ CAD chỉ hỗ trợ file .dvb", "CADモードは .dvb のみ対応しています")
            Add("Đang export", "エクスポート中")
            Add("Đang import", "インポート中")
            Add("Đang backup", "バックアップ中")
            Add("Lỗi không mong đợi: {0}", "予期しないエラー：{0}")
            Add("Export thất bại", "エクスポートに失敗しました")
            Add("Import thất bại", "インポートに失敗しました")
            Add("Khôi phục thất bại", "復元に失敗しました")
            Add("... và {0} file khác", "… 他 {0} 件")
            Add("Các file sau trong thư mục code đã bị sửa và sẽ bị ghi đè bằng code trong file VBA:", "コードフォルダー内の次のファイルは変更されており、VBAファイルのコードで上書きされます：")
            Add("Tiếp tục export?", "エクスポートを続行しますか？")
            Add("Xác nhận ghi đè", "上書きの確認")
            Add("Đã hủy export", "エクスポートを中止しました")
            Add("Đã export {0} component lúc {1}", "{0} 個のコンポーネントをエクスポートしました（{1}）")
            Add("Dọn file thừa trước khi export", "エクスポート前の不要ファイルの整理")
            Add("Thư mục code còn {0} file không thuộc project VBA hiện tại", "コードフォルダーに、現在のVBAプロジェクトに含まれないファイルが {0} 件あります")
            Add("Thư mục code: {0}", "コードフォルダー：{0}")
            ' Vùng thả khi kéo file vào cửa sổ (DropPlanner)
            Add("Thả để chọn {0}", "{0} を選択するにはここにドロップ")
            Add("File CAD (.dvb)", "CAD ファイル (.dvb)")
            Add("File Excel có VBA (.xlsm, .xlam)", "VBA 付き Excel ファイル (.xlsm, .xlam)")
            Add("Thư mục sẽ vào thẻ Thư mục code", "フォルダーは「コードフォルダー」カードに入ります")
            Add("File sẽ vào thẻ File VBA", "ファイルは「VBAファイル」カードに入ります")
            Add("Thả để chọn thư mục", "フォルダーを選択するにはここにドロップ")
            Add("Không hỗ trợ file {0}", "{0} ファイルは未対応です")
            Add("Không hỗ trợ file này", "このファイルは未対応です")
            Add("Chỉ nhận .xlsm · .xlam · .dvb", "対応: .xlsm · .xlam · .dvb")
            Add("Không đọc được mục đang kéo", "ドラッグ中の項目を読み取れません")
            Add("Cả hai mục phải hợp lệ", "両方の項目が有効である必要があります")
            Add("Chỉ nhận 1 mục mỗi lần", "一度に受け付けるのは1件のみです")
            Add("Bạn đang kéo {0} file", "{0} 個のファイルをドラッグしています")
            Add("Bạn đang kéo {0} thư mục", "{0} 個のフォルダーをドラッグしています")
            Add("Bạn đang kéo {0} mục", "{0} 件をドラッグしています")
            Add("Hai thẻ phải cùng loại", "2つのカードは同じ種類にしてください")
            Add("Không thể so sánh file với thư mục", "ファイルとフォルダーは比較できません")
            Add("Hỗ trợ .xlsm, .xlam, .xlsx, .xls, .dvb và file text", "対応: .xlsm, .xlam, .xlsx, .xls, .dvb およびテキストファイル")
            Add("Hai file phải cùng loại", "2つのファイルは同じ種類にしてください")
            Add("Excel, .dvb hoặc file text cùng đuôi", "Excel、.dvb、または同じ拡張子のテキストファイル")
            Add("Chỉ nhận tối đa 2 mục", "一度に受け付けるのは最大2件です")
            Add("File A (cũ): {0}", "ファイルA（旧）: {0}")
            Add("File B (mới): {0}", "ファイルB（新）: {0}")
            Add("Sửa lúc {0}", "更新: {0}")
            Add("Tự xếp theo ngày sửa:", "更新日時で自動振り分け:")
            Add("cũ vào A, mới vào B", "古い方がA、新しい方がB")
            Add("Thả để đặt làm File A (cũ)", "ファイルA（旧）に設定するにはここにドロップ")
            Add("Thả để đặt làm File B (mới)", "ファイルB（新）に設定するにはここにドロップ")
            Add("Thả để thay File A", "ファイルAを置き換えるにはここにドロップ")
            Add("Thả để thay File B", "ファイルBを置き換えるにはここにドロップ")
            Add("{0} thay cho {1}", "{0} が {1} を置き換え")
            Add("Rê vào đây để đặt làm File A", "ここにドラッグしてファイルAに設定")
            Add("Rê vào đây để đặt làm File B", "ここにドラッグしてファイルBに設定")
            Add("Rê vào đây để thay File A", "ここにドラッグしてファイルAを置換")
            Add("Rê vào đây để thay File B", "ここにドラッグしてファイルBを置換")
            Add("Thả ở ngoài thẻ: vào File A", "カード外にドロップ: ファイルAへ")
            Add("Thả ở ngoài thẻ: thay File B", "カード外にドロップ: ファイルBを置換")
            Add("Chỉ nhận một file hoặc một thư mục mỗi lần thả", "一度にドロップできるのはファイル1つまたはフォルダー1つです")
            Add("Chọn file cần xóa để thư mục code chỉ chứa code của lần export này. File bị xóa được chuyển vào Thùng rác.", "今回のエクスポートのコードだけが残るよう、削除するファイルを選んでください。削除したファイルはごみ箱に移動されます。")
            Add("Đã export trước đây, nay không còn trong project", "以前エクスポート済みで、現在はプロジェクトにありません")
            Add("Chưa từng export, có thể bạn mới tạo để Import", "未エクスポート（インポート用に新規作成した可能性あり）")
            Add("đề xuất xóa", "削除を推奨")
            Add("giữ nguyên", "そのまま保持")
            Add("Luôn giữ nguyên: thư mục .vbasync_backup, .vbasync_base, manifest và mọi file không phải .bas .cls .frm .frx", "常に保持：.vbasync_backup、.vbasync_base、マニフェスト、および .bas .cls .frm .frx 以外のすべてのファイル")
            Add("Export (Xóa file)", "エクスポート（ファイル削除）")
            Add("Export (Không xóa file)", "エクスポート（削除しない）")
            Add("export", "エクスポート")
            Add("sửa lúc", "更新")
            Add("Đã export {0} component, xóa {1} file thừa lúc {2}", "{0} 個のコンポーネントをエクスポートし、不要ファイル {1} 件を削除しました（{2}）")
            Add("Giữ log (ngày)", "ログ保存期間（日）")
            Add("Mở thư mục log", "ログフォルダーを開く")
            Add("Số dòng giống nhau quanh mỗi đoạn khác biệt khi ẩn", "非表示時に差分の前後に残す同一行数")
            Add("Xuất...", "書き出し...")
            Add("Nhập...", "読み込み...")
            Add("Xuất bộ màu", "配色の書き出し")
            Add("Nhập bộ màu", "配色の読み込み")
            Add("Bộ màu VbaSync", "VbaSync 配色")
            Add("Bộ màu của tôi", "マイ配色")
            Add("Đặt tên cho bộ màu", "配色に名前を付ける")
            Add("Tên này hiện trong danh sách ""Bộ màu của tôi"" khi người khác nhập file.", "この名前は、ファイルを読み込んだときに「マイ配色」の一覧に表示されます。")
            Add("Tên bộ màu", "配色名")
            Add("Hãy nhập tên bộ màu", "配色名を入力してください")
            Add("Tiếp tục: chọn nơi lưu", "続行：保存先を選ぶ")
            Add("Đã xuất bộ màu ra file:", "配色をファイルに書き出しました：")
            Add("Nhập bộ màu ""{0}"" (tone {1})?", "配色「{0}」（{1}トーン）を読み込みますか？")
            Add("Bộ màu được lưu vào ""Bộ màu của tôi"" và áp vào khung xem trước. Bấm Lưu ở Cài đặt mới có hiệu lực.", "配色は「マイ配色」に保存され、プレビューに適用されます。設定の「保存」を押すと有効になります。")
            Add("Áp cả font và cỡ chữ trong file", "ファイル内のフォントとサイズも適用する")
            Add("Bộ màu này dành cho tone {0}, còn tone hiện tại là {1}.", "この配色は {0} トーン用で、現在のトーンは {1} です。")
            Add("Vẫn nhập? Bộ màu sẽ nằm trong danh sách của tone {0} và dùng khi bạn đổi tone.", "読み込みますか？配色は {0} トーンの一覧に入り、トーンを変更したときに使われます。")
            Add("File không phải bộ màu của VbaSync", "VbaSync の配色ファイルではありません")
            Add("Tone trong file phải là Light hoặc Dark", "ファイル内のトーンは Light か Dark にしてください")
            Add("Bộ màu chưa có tên", "配色に名前がありません")
            Add("Thiếu thành phần {0}", "要素 {0} がありません")
            Add("Mã màu không hợp lệ ở {0}", "{0} の色コードが不正です")
            Add("Không đọc được file: {0}", "ファイルを読み込めません：{0}")
            Add("Không lưu được bộ màu: {0}", "配色を保存できません：{0}")
            Add("Không ghi được file: {0}", "ファイルを書き込めません：{0}")
            Add("Không ghi được vào thư mục code:", "コードフォルダーに書き込めません：")
            Add("Không đọc được file trong thư mục code:", "コードフォルダー内のファイルを読み込めません：")
            Add("Import dừng, có file không hợp lệ", "インポートを中止しました（無効なファイルあり）")
            Add("Không import được vì có file không hợp lệ (file VBA gốc chưa bị thay đổi):", "無効なファイルがあるためインポートできません（元のVBAファイルは変更されていません）：")
            Add("Import dừng", "インポートを中止")
            Add("Không có file nào để import", "インポートするファイルがありません")
            Add("Đã hủy import", "インポートを中止しました")
            Add("Import {0} file vào {1}:", "{0} 件のファイルを {1} にインポートします：")
            Add("Bỏ qua (file đã xóa trong thư mục code): {0}", "スキップ（コードフォルダーで削除済み）：{0}")
            Add("Cảnh báo: các ký tự sau không lưu được trong CP932 (VBA tiếng Nhật), sẽ bị thay bằng dấu ?", "警告：次の文字はCP932（日本語VBA）で保存できないため「?」に置き換えられます")
            Add("File VBA sẽ được backup trước khi import.", "インポート前にVBAファイルをバックアップします。")
            Add("Không backup (đang tắt tùy chọn Backup).", "バックアップしません（バックアップのオプションがオフです）。")
            Add("Tiếp tục?", "続行しますか？")
            Add("Xác nhận import", "インポートの確認")
            Add("File VBA gốc chưa bị thay đổi.", "元のVBAファイルは変更されていません。")
            Add("Không tạo được bản sao đã import.", "インポート済みのコピーを作成できません。")
            Add("Không ghi được vào file VBA (đang mở ở chương trình khác?):", "VBAファイルに書き込めません（他のプログラムで開いていませんか？）：")
            Add("Đã import {0} file lúc {1} (đã backup)", "{0} 件のファイルをインポートしました（{1}・バックアップ済み）")
            Add("Đã import {0} file lúc {1}", "{0} 件のファイルをインポートしました（{1}）")
            Add("Lỗi sau khi import:", "インポート後にエラーが発生しました：")
            Add("Reference bị thiếu", "参照設定の不足")
            Add("Project VBA có Reference bị thiếu (MISSING):", "VBAプロジェクトに参照不可（MISSING）の参照設定があります：")
            Add("  ... và {0} reference khác", "  … 他 {0} 件")
            Add("Import vẫn chạy được, nhưng code dùng reference này sẽ báo lỗi khi compile.", "インポートは実行できますが、この参照設定を使うコードはコンパイル時にエラーになります。")
            Add("Export vẫn chạy được. Hãy sửa reference trong VBA IDE (Tools > References) trước khi import.", "エクスポートは実行できます。インポート前に、VBA IDE（ツール > 参照設定）で修正してください。")
            Add("Tiếp tục import?", "インポートを続行しますか？")
            Add("Tiếp tục export?", "エクスポートを続行しますか？")
            Add("Đang compile", "コンパイル中")
            Add("Compile OK", "コンパイル成功")
            Add("Compile có lỗi", "コンパイルエラーあり")
            Add("Chưa compile được", "コンパイル未実施")
            Add("Đã import và lưu, nhưng VBA báo lỗi khi compile:", "インポートと保存は完了しましたが、VBAのコンパイルでエラーが発生しました：")
            Add("Vị trí: {0}", "場所：{0}")
            Add("Hãy sửa code trong thư mục rồi import lại.", "フォルダー内のコードを修正してから、再度インポートしてください。")
            Add("Chưa có bản backup nào", "バックアップがありません")
            Add("Lưu ý: bản backup là file {0}, sẽ ghi đè lên {1}.", "注意：バックアップは {0} です。{1} に上書きされます。")
            Add("Ghi đè {0} bằng bản backup lúc {1}?", "{0} をバックアップ（{1}）で上書きしますか？")
            Add("Trạng thái hiện tại của file sẽ được backup trước, nên vẫn quay lại được.", "現在のファイルは先にバックアップされるため、元に戻せます。")
            Add("Xác nhận khôi phục", "復元の確認")
            Add("Đã hủy khôi phục", "復元を中止しました")
            Add("Đang gỡ project khỏi BricsCAD", "BricsCADからプロジェクトを解除中")
            Add("Đã khôi phục backup lúc {0} ngày {1}", "バックアップを復元しました（{1} {0}）")
            Add("Không khôi phục được (file đang mở ở chương trình khác?):", "復元できません（他のプログラムで開いていませんか？）：")
            Add("Đã gỡ project khỏi BricsCAD nhưng không nạp lại được:", "BricsCADからプロジェクトを解除しましたが、再読み込みできません：")
            Add("Hãy nạp lại file .dvb bằng lệnh VBALOAD.", ".dvb ファイルを VBALOAD コマンドで読み込み直してください。")
            Add("Nạp lại project", "プロジェクトの再読み込み")
            Add("Chưa có log", "ログがありません")
            Add("Đang xử lý, vui lòng đợi xong rồi đóng", "処理中です。完了してから閉じてください")
            Add("{0} file xung đột:", "競合ファイル {0} 件：")
            Add("{0} đã sửa ở cả hai bên. Hãy so sánh trước khi import", "{0} は両方で変更されています。インポート前に比較してください")
            Add("Đã mở thư mục code", "コードフォルダーを開きました")
            Add("Thư mục chưa tồn tại (dữ liệu giả)", "フォルダーが存在しません")
            Add("Đã lưu cài đặt", "設定を保存しました")
            Add("Thay đổi giao diện sẽ được áp dụng khi mở lại VbaSync", "外観の変更はVbaSyncを再起動すると反映されます")
            Add("Cần khởi động lại VbaSync để áp dụng thay đổi giao diện.", "外観の変更を反映するには、VbaSyncの再起動が必要です。")
            Add("Khởi động lại ngay?", "今すぐ再起動しますか？")
            Add("Không khởi động lại được: {0}", "再起動できません：{0}")
            Add("{0} file đã chọn đang bị ẩn", "選択済みの {0} 件が非表示です")
            Add("Có", "はい")
            Add("Không", "いいえ")

            ' ===== Cửa sổ so sánh =====
            Add("Compare", "比較")
            Add("Đầu", "先頭")
            Add("Trước", "前へ")
            Add("Sau", "次へ")
            Add("Cuối", "末尾")
            Add("Ẩn dòng giống nhau", "同じ行を隠す")
            Add("Di chuyển", "移動")
            Add("Xuất HTML", "HTML出力")
            Add("Làm mới (F5)", "更新 (F5)")
            Add("So sánh (F5)", "比較する (F5)")
            Add("Chọn hai file cùng loại rồi bấm So sánh", "同じ種類のファイルを2つ選び、「比較する」を押してください")
            Add("Chỉ hỗ trợ file .xlsm, .xlam, .xlsx, .dvb và file text (txt, csv, bas, lsp, json...)", ".xlsm、.xlam、.xlsx、.dvb とテキストファイル（txt、csv、bas、lsp、json など）のみ対応しています")
            Add("Hai file phải cùng loại: Excel (.xlsm/.xlam/.xlsx), .dvb, hoặc file text cùng đuôi", "2つのファイルは同じ種類にしてください：Excel（.xlsm/.xlam/.xlsx）、.dvb、または同じ拡張子のテキストファイル")
            Add("Chọn file", "ファイルを選択")
            Add("File hỗ trợ", "対応ファイル")
            Add("File text", "テキストファイル")
            Add("Tất cả file", "すべてのファイル")
            Add("Kéo thả file vào đây hoặc bấm Đổi", "ここにファイルをドロップ、または「変更」を押します")
            Add("Kéo thả thư mục vào đây hoặc bấm Đổi", "ここにフォルダーをドロップ、または「変更」を押します")
            Add("Chỉ nhận một file mỗi lần thả", "一度にドロップできるファイルは1つだけです")
            Add("Hãy thả một file, không phải thư mục", "フォルダーではなくファイルをドロップしてください")
            Add("Hãy thả một thư mục", "フォルダーをドロップしてください")
            Add("Thả 1–2 file hoặc 2 thư mục vào đây", "ここに1～2個のファイルまたは2つのフォルダーをドロップ")
            Add("Không đọc được mục vừa thả", "ドロップした項目を読み取れません")
            Add("Không thể so sánh file với thư mục, hai thẻ phải cùng loại", "ファイルとフォルダーは比較できません。両方のカードを同じ種類にしてください")
            Add("Kéo thả file hoặc thư mục vào đây hoặc bấm Đổi", "ここにファイルまたはフォルダーをドロップ、または「変更」を押します")
            Add("Thư mục A · Cũ", "フォルダー A · 旧")
            Add("Thư mục B · Mới", "フォルダー B · 新")
            Add("{0} file so sánh được", "比較可能なファイル {0} 件")
            Add("⚠ Có thư mục con chứa file, các file đó không được so sánh", "⚠ ファイルを含むサブフォルダーがあります（比較対象外）")
            Add("[Thư mục]", "[フォルダー]")
            Add("Chọn thư mục...", "フォルダーを選択...")
            Add("Chọn file khác nhau", "差異のあるファイルを選択")
            Add("Hai thư mục giống nhau", "2つのフォルダーは同じです")
            Add("Có {0} file khác nhau", "差異のあるファイルが {0} 件あります")
            Add("Phiên bản", "バージョン")
            Add("Xóa chọn (bỏ file đang chọn ở các thẻ)", "選択を解除（カードで選択中のファイルを外す）")
            Add("Đã bỏ chọn file và thư mục ở tab Sync", "Syncタブのファイルとフォルダーの選択を解除しました")
            Add("Đã bỏ chọn hai file ở tab Compare", "Compareタブの2つのファイルの選択を解除しました")
            Add("Chỉ nhận tối đa 2 file mỗi lần thả", "一度にドロップできるファイルは最大2つです")
            Add("Hãy thả file, không phải thư mục", "フォルダーではなくファイルをドロップしてください")
            Add("Chỉ nhận file .xlsm, .xlam hoặc .dvb", ".xlsm、.xlam、.dvb のファイルのみ受け付けます")
            Add("Thả 1 hoặc 2 file vào đây", "ここに1つまたは2つのファイルをドロップ")
            Add("Thả 1 file .xlsm, .xlam hoặc .dvb vào đây", ".xlsm / .xlam / .dvb ファイルを1つここにドロップ")
            Add("Đã xếp theo LastWriteTime: file cũ hơn vào A, file mới hơn vào B · Bấm So sánh để bắt đầu", "LastWriteTime順に配置しました：古いファイルはA、新しいファイルはB · 「比較する」を押して開始")
            Add("Xuất HTML ({0})", "HTML出力 ({0})")
            Add("Chưa có bản lưu code trong file VBA, hãy Export hoặc mở so sánh một lần trước", "VBAファイル内のコードの保存分がありません。先にエクスポートするか、比較画面を一度開いてください")
            Add("Không có trong file VBA", "VBAファイルにありません")
            Add("Xuất báo cáo HTML", "HTMLレポートを出力")
            Add("Không lưu được báo cáo", "レポートを保存できません")
            Add("Đã xuất báo cáo: {0}", "レポートを出力しました：{0}")
            Add("Tạo lúc {0}", "作成日時：{0}")
            Add("{0} component có khác biệt", "差分のあるコンポーネント：{0}件")
            Add("{0} dòng giống nhau", "同じ内容の{0}行")
            Add("A {0} dòng", "A {0}行")
            Add("{0} dòng", "{0}行")
            Add("Thu nhỏ chữ", "文字を縮小")
            Add("Đoạn khác biệt trước", "前の差分")
            Add("Đoạn khác biệt đầu", "最初の差分")
            Add("Đoạn khác biệt cuối", "最後の差分")
            Add("Đoạn khác biệt sau", "次の差分")
            Add("Phóng to chữ", "文字を拡大")
            Add("Về cỡ chữ mặc định (Ctrl+0)", "既定の文字サイズに戻す (Ctrl+0)")
            Add("B {0} dòng", "B {0}行")
            Add("Từ nguyên vẹn", "単語単位")
            Add("Phân biệt hoa thường", "大文字小文字を区別")
            Add("Vòng lại", "折り返し")
            Add("Cả hai", "両方")
            Add("Cũ", "旧")
            Add("Không tìm thấy", "見つかりません")
            Add("Đã đến kết quả cuối", "最後の結果です")
            Add("Đã đến kết quả đầu", "最初の結果です")
            Add("Bỏ qua", "無視")
            Add("Khoảng trắng đầu/cuối", "行頭・行末の空白")
            Add("Hoa thường", "大文字小文字")
            Add("Dòng trống", "空行")
            Add("Bỏ qua thụt lề và khoảng trắng thừa ở hai đầu dòng", "行の両端のインデントと余分な空白を無視します")
            Add("Bỏ qua khác biệt chữ hoa và chữ thường", "大文字と小文字の違いを無視します")
            Add("Bỏ qua dòng trống thêm hoặc bớt", "追加または削除された空行を無視します")
            Add("Giống nhau khi bỏ qua các mục đã chọn", "選択した項目を無視すると同じ内容です")
            Add("‹ File trước", "‹ 前のファイル")
            Add("File sau ›", "次のファイル ›")
            Add("Cũ · code trong file VBA", "旧 · VBAファイル内のコード")
            Add("Cũ · code trong file VBA (đọc lúc {0})", "旧 · VBAファイル内のコード（{0} 読み込み）")
            Add("Cũ · bản lưu lúc {0}", "旧 · {0} 保存分")
            Add("Mới · file trong thư mục code", "新 · コードフォルダー内のファイル")
            Add("Thêm", "追加")
            Add("Xóa", "削除")
            Add("Copy", "コピー")
            Add("File {0} / {1}", "ファイル {0} / {1}")
            Add("Lines: {0}", "{0} 行")
            Add("Không có trong file VBA", "VBAファイルにありません")
            Add("Không có file", "ファイルなし")
            Add("Giao diện", "レイアウト")
            Add("Giao diện (.frx)", "レイアウト (.frx)")
            Add("Ô trong sheet", "シートのセル")
            Add("Định dạng và bố cục", "書式とレイアウト")
            Add("Chỉ hỗ trợ file .xlsm, .xlam, .xlsx, .xls, .dvb và file text (txt, csv, bas, lsp, json...)", ".xlsm、.xlam、.xlsx、.xls、.dvb とテキストファイル（txt、csv、bas、lsp、json など）のみ対応しています")
            Add("Hai file phải cùng loại: Excel (.xlsm/.xlam/.xlsx/.xls), .dvb, hoặc file text cùng đuôi", "2つのファイルは同じ種類にしてください：Excel（.xlsm/.xlam/.xlsx/.xls）、.dvb、または同じ拡張子のテキストファイル")
            Add("File Excel đặt mật khẩu mở", "パスワード付きExcelファイル")
            Add("Nhập mật khẩu mở file", "ファイルを開くパスワードを入力")
            Add("Mật khẩu chỉ dùng một lần để mở file khi so sánh, không được lưu lại.", "パスワードは比較時にファイルを開くために1回だけ使用し、保存されません。")
            Add("File đặt mật khẩu mở, chờ nhập mật khẩu", "ファイルにパスワードが設定されています。入力を待っています")
            Add("Đang chuyển sang định dạng đọc được", "読み取り可能な形式に変換しています")
            Add("Đã hủy: file đặt mật khẩu mở và chưa nhập mật khẩu", "キャンセル：ファイルにパスワードが設定されていますが入力されていません")
            Add("Đối tượng và quy tắc", "オブジェクトとルール")
            Add("Sheet", "シート")
            Add("Tên vùng", "名前の定義")
            Add("Khác (chưa đọc cụ thể)", "その他（詳細未解析）")
            Add("Đang đọc nội dung workbook", "ブックの内容を読み込み中")
            Add("Có khác nhau (chưa đọc được cụ thể): {0}", "相違あり（詳細は読み取れません）: {0}")
            Add("Không đọc được", "読み込めません")
            Add("Xuống dòng lẫn lộn", "改行コード混在")
            Add("Đang đọc file VBA, vui lòng đợi xong rồi đóng", "VBAファイルを読み込み中です。完了してから閉じてください")
            Add("Đang đọc code trong file VBA", "VBAファイルのコードを読み込み中")
            Add("Không đọc được file VBA", "VBAファイルを読み込めません")
            Add("Làm mới thất bại", "更新に失敗しました")
            Add("File đã xóa khỏi thư mục code, import sẽ bỏ qua", "コードフォルダーから削除済みのファイルです。インポートではスキップされます")
            Add("File chưa có trong file VBA, import sẽ thêm mới", "VBAファイルにないファイルです。インポートで新規追加されます")
            Add("Hai bên giống nhau", "両方とも同じ内容です")
            Add("File này đang được chọn để import", "このファイルはインポート対象です")
            Add("File này không chọn để import", "このファイルはインポート対象外です")
            Add("File không có trong thư mục code", "コードフォルダーにファイルがありません")
            Add("Không mở được file, máy chưa có ứng dụng mặc định cho loại này", "ファイルを開けません。この種類の既定のアプリがありません")

            ' ===== Cài đặt =====
            Add("Chung", "一般")
            Add("Giao diện code", "コードの外観")
            Add("Khôi phục mặc định", "既定に戻す")
            Add("Lưu", "保存")
            Add("Lịch sử file gần đây (tối đa)", "最近使うファイルの履歴数（最大）")
            Add("Hủy", "キャンセル")
            Add("Tone màu ứng dụng", "テーマ")
            Add("Sáng", "ライト")
            Add("Tối", "ダーク")
            Add("Ngôn ngữ ứng dụng", "言語")
            Add("Số bản backup giữ lại", "バックアップの保持数")
            Add("Bộ màu có sẵn", "配色セット")
            Add("Thành phần của code", "コードの要素")
            Add("Màu chữ", "文字色")
            Add("Màu nền", "背景色")
            Add("In đậm", "太字")
            Add("In nghiêng", "斜体")
            Add("Đặt lại thành phần này", "この要素を初期化")
            Add("Font chữ code", "コードのフォント")
            Add("Cỡ chữ", "文字サイズ")
            Add("Không kiểm tra được bản mới:" & vbCrLf & "{0}", "最新版を確認できませんでした：" & vbCrLf & "{0}")
            Add("Chưa có bản phát hành hợp lệ trên GitHub Releases.", "GitHub Releases に有効なリリースがまだありません。")
            Add("Bạn đang dùng bản mới nhất (Version {0}).", "最新版をご利用中です（Version {0}）。")
            Add("Có bản mới {0} (hiện tại {1})." & vbCrLf & "Tải về và cập nhật?" & vbCrLf & "Ứng dụng sẽ tự khởi động lại, thay đổi chưa lưu trong Cài đặt sẽ mất.",
                "新しいバージョン {0} があります（現在 {1}）。" & vbCrLf & "ダウンロードして更新しますか？" & vbCrLf & "アプリは自動的に再起動し、設定の未保存の変更は失われます。")
            Add("Bạn đã cập nhật bản mới nhất (Version {0}).", "最新版に更新しました（Version {0}）。")
            Add("Preview…", "プレビュー…")
            Add("Preview", "プレビュー")
            Add("Khác biệt", "差分")
            Add("Hiện công thức", "数式を表示")
            Add("Chồng lớp", "重ね表示")
            Add("Hiện bảo vệ ô", "セル保護を表示")
            Add("Khoanh dữ liệu sai", "不正データを丸で囲む")
            Add("màu hệ thống", "システム色")
            Add("đen", "黒")
            Add("trắng", "白")
            Add("xám", "灰色")
            Add("xám nhạt", "薄い灰色")
            Add("xám đậm", "濃い灰色")
            Add("nâu", "茶色")
            Add("đỏ", "赤")
            Add("đỏ nhạt", "薄い赤")
            Add("đỏ đậm", "濃い赤")
            Add("cam", "オレンジ")
            Add("cam nhạt", "薄いオレンジ")
            Add("cam đậm", "濃いオレンジ")
            Add("vàng", "黄")
            Add("vàng nhạt", "薄い黄")
            Add("vàng đậm", "濃い黄")
            Add("xanh lá", "緑")
            Add("xanh lá nhạt", "薄い緑")
            Add("xanh lá đậm", "濃い緑")
            Add("xanh lơ", "水色")
            Add("xanh lơ nhạt", "薄い水色")
            Add("xanh lơ đậm", "濃い水色")
            Add("xanh dương", "青")
            Add("xanh dương nhạt", "薄い青")
            Add("xanh dương đậm", "濃い青")
            Add("tím", "紫")
            Add("tím nhạt", "薄い紫")
            Add("tím đậm", "濃い紫")
            Add("hồng", "ピンク")
            Add("hồng nhạt", "薄いピンク")
            Add("hồng đậm", "濃いピンク")
            Add("Thanh cuộn", "スクロールバー")
            Add("Màn hình nền", "デスクトップ")
            Add("Thanh tiêu đề đang dùng", "アクティブなタイトルバー")
            Add("Thanh tiêu đề không dùng", "非アクティブなタイトルバー")
            Add("Thanh menu", "メニューバー")
            Add("Nền cửa sổ", "ウィンドウの背景")
            Add("Viền cửa sổ", "ウィンドウの枠")
            Add("Chữ menu", "メニューの文字")
            Add("Chữ cửa sổ", "ウィンドウの文字")
            Add("Chữ thanh tiêu đề", "タイトルバーの文字")
            Add("Nền chọn", "選択の背景")
            Add("Chữ chọn", "選択の文字")
            Add("Màu nút", "ボタンの色")
            Add("Bóng nút", "ボタンの影")
            Add("Chữ xám", "灰色の文字")
            Add("Chữ nút", "ボタンの文字")
            Add("Sáng nút", "ボタンのハイライト")
            Add("Bóng đậm 3D", "3D濃い影")
            Add("Sáng 3D", "3D明るい色")
            Add("Chữ chú giải", "ヒントの文字")
            Add("Nền chú giải", "ヒントの背景")
            Add("Control thêm", "追加コントロール")
            Add("Control xóa", "削除コントロール")
            Add("Control sửa", "変更コントロール")
            Add("Đối tượng không tồn tại", "オブジェクトが存在しません")
            Add("{b2}Control thêm  {b3}Control xóa  {b1}Control sửa  {or}Khung cam: đang chọn (bấm control hoặc dòng bảng)", "{b2}追加  {b3}削除  {b1}変更  {or}オレンジ枠: 選択中（コントロールまたは表の行をクリック）")
            Add("cuối", "末尾")
            Add("Trong file", "ファイル内")
            Add("Tệp", "ファイル")
            Add("Sheet khác: không vẽ trên lưới này", "別シート: この枠には描きません")
            Add("Ghi chú chuỗi", "スレッドコメント")
            Add("Quy tắc định dạng có điều kiện của ô", "セルの条件付き書式ルール")
            Add("bỏ qua", "対象外")
            Add("liên kết ô", "リンクセル")
            Add("Hiện True/False của quy tắc", "ルールの True/False を表示")
            Add("Hiện tất cả ghi chú", "すべてのメモを表示")
            Add("True/False: kết quả từng quy tắc tại ô đang xem, theo thứ tự ưu tiên; ? = chưa tính được", "True/False: 表示中セルでの各ルールの結果（優先順）。? = 未計算")
            Add("Ghi chú nền vàng, ghi chú chuỗi nền xanh nhạt (kèm trả lời »); cỡ hộp theo Anchor VML", "メモは黄色、スレッドコメントは薄い青（返信は »）。ボックスの大きさは VML の Anchor に従う")
            Add("Dòng tiêu đề", "見出し行")
            Add("tổng", "集計")
            Add("Tùy chọn kiểu", "スタイルオプション")
            Add("sọc hàng", "縞模様（行）")
            Add("sọc cột", "縞模様（列）")
            Add("cột đầu", "最初の列")
            Add("cột cuối", "最後の列")
            Add("Vùng lọc", "フィルター範囲")
            Add("Lọc cột", "列の絞り込み")
            Add("Vùng sắp xếp", "並べ替え範囲")
            Add("động", "動的")
            Add("theo màu", "色で絞り込み")
            Add("Điều kiện lọc", "絞り込み条件")
            Add("Chưa lọc", "未絞り込み")
            Add("Định dạng có điều kiện tính trên giá trị đã lưu; chưa vẽ bộ biểu tượng", "条件付き書式は保存値に対して計算（アイコンセット未描画）")
            Add("Bảo vệ: {hat}sọc = khóa  {lv}chấm xanh lục = mở khóa  {dr}chấm đỏ = ẩn công thức", "保護：{hat}斜線＝ロック  {lv}緑点＝ロック解除  {dr}赤点＝数式非表示")
            Add("Khung nhìn: {bold}đường đậm = cố định  {dash}nét đứt = vùng in, ngắt trang  vùng mờ = ngoài vùng in", "ウィンドウ枠：{bold}太線＝固定  {dash}破線＝印刷範囲・改ページ  薄い部分＝印刷範囲外")
            Add("{b1}Ô sửa  {b2}Ô thêm  {b3}Ô xóa  {or}Viền cam: ô đang xem", "{b1}変更  {b2}追加  {b3}削除  {or}オレンジ枠：表示中のセル")
            Add("Đơn vị điểm (pt) như trong VBE; control vẽ gần giống Windows", "単位はVBEと同じポイント(pt)。コントロールはWindowsに近い見た目で描画")
            Add("ListView, TreeView, ảnh chỉ là khung giữ chỗ; control ẩn vẽ nét chấm", "ListView・TreeView・画像は枠のみ、非表示のコントロールは点線")
            Add("Chữ trong ô là giá trị đã lưu, áp định dạng số; không tính lại công thức", "セルの文字は保存値に表示形式を適用したもの。数式は再計算しません")
            Add("Chữ trong ô là địa chỉ ô", "セルの文字はセル番地です")
            Add("{tri}Góc xanh dương: khác bên kia  {or}Viền cam: vùng đang xem", "{tri}青い角：相手側と異なる  {or}オレンジ枠：表示中の範囲")
            Add("Vị trí theo độ rộng cột, chiều cao hàng thật của sheet", "位置はシートの実際の列幅と行の高さから計算")
            Add("Vị trí tính theo cột 64 px, hàng 20 px (chưa theo độ rộng cột thật)", "位置は列64px・行20pxで計算（実際の列幅は未反映）")
            Add("Hình vẽ theo dạng và màu trong file; hiệu ứng, chữ nghệ thuật chưa vẽ; ảnh, biểu đồ là khung giữ chỗ", "図形はファイル内の形状と色で描画。効果・ワードアートは未対応、画像とグラフは枠のみ")
            Add("Thẻ dựng từ dòng văn bản; điều kiện chưa tính trên giá trị ô thật", "テキスト行から作成したカード。条件は実際のセル値では未評価")
            Add("{b2}Xanh lục: thêm  {b3}Đỏ: bỏ  {b1}Xanh dương: đổi", "{b2}緑：追加  {b3}赤：削除  {b1}青：変更")
            Add("Thanh tab dựng từ danh sách sheet", "シート一覧から作成したタブ")
            Add("{b2}Xanh lục: sheet thêm  {b3}Đỏ: sheet bỏ  {b1}Xanh dương: đổi trạng thái hoặc màu tab  ↔ đổi vị trí", "{b2}緑：追加シート  {b3}赤：削除シート  {b1}青：表示状態・タブ色の変更  ↔順序変更")
            Add("Hiện in ấn và khung nhìn", "印刷とウィンドウ枠を表示")
            Add("Cố định", "固定")
            Add("cột", "列")
            Add("hàng", "行")
            Add("Ẩn đường lưới", "枠線を非表示")
            Add("Vùng in", "印刷範囲")
            Add("Ngắt trang hàng", "改ページ（行）")
            Add("Ngắt trang cột", "改ページ（列）")
            Add("Giấy ngang", "横向き")
            Add("bên kia", "相手側")
            Add("Ảnh", "画像")
            Add("Nhóm hình", "図形グループ")
            Add("[Workbook] Danh sách sheet", "[ブック] シート一覧")
            Add("[Tên vùng]", "[名前の定義]")
            Add("[Khác] Phần chưa đọc cụ thể", "[その他] 詳細未解析の部分")
            Add("‹ Trước", "‹ 前へ")
            Add("Đóng", "閉じる")
            Add("giữa", "間")
            Add("ngoài khoảng", "範囲外")
            Add("Danh sách", "リスト")
            Add("Số nguyên", "整数")
            Add("Số thập phân", "小数点数")
            Add("Ngày", "日付")
            Add("Giờ", "時刻")
            Add("Độ dài chữ", "文字列の長さ")
            Add("Công thức tùy chỉnh", "ユーザー設定")
            Add("Bất kỳ giá trị", "すべての値")
            Add("Sau ›", "次へ ›")
            Add("Định dạng số", "数値の書式")
            Add("Phông chữ", "フォント")
            Add("Đường viền", "罫線")
            Add("Căn lề (ngang, dọc)", "配置（横・縦）")
            Add("Bảo vệ ô (khóa, ẩn)", "セルの保護（ロック・非表示）")
            Add("Kiểu ô (style)", "セルのスタイル")
            Add("Độ rộng cột", "列の幅")
            Add("Chiều cao hàng", "行の高さ")
            Add("Ô gộp", "セルの結合")
            Add("Hiện địa chỉ ô", "セル番地を表示")
            Add("Chữ trong ô là giá trị lưu trong file (chưa áp định dạng số, không tính lại công thức); màu theme xấp xỉ; góc xanh là ô có định dạng khác bên kia; viền cam là vùng của dòng đang xem", "セル内の文字はファイルに保存された値です（表示形式は未適用、数式は再計算しません）。テーマ色は近似色、青い角は相手側と書式が異なるセル、オレンジ枠は表示中の行の範囲です")
            Add("Khối", "ブロック")
            Add("Tác giả", "作成者")
            Add("Giá trị ô", "セルの値")
            Add("Công thức", "数式")
            Add("Chứa chữ", "指定の文字列を含む")
            Add("Không chứa chữ", "指定の文字列を含まない")
            Add("Bắt đầu bằng", "次の文字で始まる")
            Add("Kết thúc bằng", "次の文字で終わる")
            Add("Giá trị trùng", "重複する値")
            Add("Giá trị duy nhất", "一意の値")
            Add("Ô trống", "空白セル")
            Add("Ô không trống", "空白でないセル")
            Add("Top/Bottom", "上位/下位")
            Add("Dưới trung bình", "平均より下")
            Add("Trên trung bình", "平均より上")
            Add("Khoảng thời gian", "期間")
            Add("Thang màu", "カラースケール")
            Add("Thanh dữ liệu", "データバー")
            Add("Bộ biểu tượng", "アイコンセット")
            Add("Định dạng có điều kiện", "条件付き書式")
            Add("Vùng áp dụng", "適用範囲")
            Add("Quy tắc", "ルール")
            Add("dừng nếu đúng", "真の場合は停止")
            Add("Kiểm tra dữ liệu", "データの入力規則")
            Add("Cho phép", "入力値の種類")
            Add("Nguồn", "元の値")
            Add("vùng khác, chưa có giá trị", "別の範囲を参照（値は未取得）")
            Add("Điều kiện", "条件")
            Add("Cho phép trống", "空白を無視する")
            Add("Thông báo nhập", "入力時メッセージ")
            Add("Thông báo lỗi", "エラーメッセージ")
            Add("Liên kết", "ハイパーリンク")
            Add("Hiển thị", "表示文字列")
            Add("Đích", "リンク先")
            Add("Vị trí trong file", "ファイル内の位置")
            Add("Chú giải", "ヒント")
            Add("Bảng", "テーブル")
            Add("Tên", "名前")
            Add("Vùng", "範囲")
            Add("Cột", "列")
            Add("Kiểu bảng", "テーブルスタイル")
            Add("Dòng tổng", "集計行")
            Add("Bộ lọc", "フィルター")
            Add("và", "かつ")
            Add("hoặc", "または")
            Add("Sắp xếp", "並べ替え")
            Add("Khóa", "キー")
            Add("giảm dần", "降順")
            Add("tăng dần", "昇順")
            Add("Trường hàng", "行フィールド")
            Add("Trường cột", "列フィールド")
            Add("Phạm vi", "適用範囲（スコープ）")
            Add("Toàn workbook", "ブック全体")
            Add("Tham chiếu", "参照範囲")
            Add("ẩn", "非表示")
            Add("(không có ở bên Cũ)", "（旧にはありません）")
            Add("(không có ở bên Mới)", "（新にはありません）")
            Add("Mẫu: đúng điều kiện", "例：条件に一致")
            Add("Mẫu: không đúng", "例：条件に不一致")
            Add("bỏ", "削除")
            Add("Thả xuống", "ドロップダウン")
            Add("Biểu đồ", "グラフ")
            Add("tiêu đề", "タイトル")
            Add("chuỗi", "系列")
            Add("chưa vẽ lại biểu đồ", "グラフは再描画していません")
            Add("Hình có ảnh bên trong; chưa hiện ảnh thật, so qua mã băm trong bảng thành phần", "図形内に画像があります。実際の画像は未表示で、要素の表のハッシュで比較します")
            Add("Nội dung ghi chú", "コメントの内容")
            Add("Thanh tab sheet", "シートタブ")
            Add("Danh sách sheet", "シート一覧")
            Add("(trống)", "（空）")
            Add("(không có)", "（なし）")
            Add("(không có vị trí)", "（位置情報なし）")
            Add("(thêm)", "（追加）")
            Add("(xóa)", "（削除）")
            Add("Sửa", "変更")
            Add("Ô", "セル")
            Add("Thành phần", "要素")
            Add("Control", "コントロール")
            Add("Thuộc tính", "プロパティ")
            Add("dòng", "行")
            Add("Giá trị tính sẵn lưu trong file; Preview không tính lại công thức", "ファイルに保存済みの値を表示します。プレビューでは数式を再計算しません")
            Add("Chưa vẽ hình minh họa cho loại này, chỉ liệt kê thành phần khác nhau của dòng", "この種類は図を描画せず、行の違う要素だけを一覧表示します")
            Add("Chồng lớp: Cũ nét đỏ đứt, Mới nét xanh liền", "重ね表示：旧は赤の破線、新は青の実線")
            Add("Chữ trong ô là địa chỉ ô; màu theme xấp xỉ; góc xanh là ô có định dạng khác bên kia; viền cam là vùng của dòng đang xem", "セル内の文字はセル番地です。テーマ色は近似色です。青い角は相手側と書式が異なるセル、オレンジ枠は表示中の行の範囲です")
            Add("Dòng này không có neo ô để vẽ, chỉ có bảng thành phần", "この行には描画できるセルのアンカーがないため、要素の表のみです")
            Add("Tự động", "自動")
            Add("Tự động (theo đuôi file)", "自動（拡張子に従う）")
            Add("Văn bản thường", "プレーンテキスト")
            Add("Văn bản thường (không tô màu)", "プレーンテキスト（色分けなし）")
            Add("Không ghi được vào thư mục chứa ứng dụng nên không thể cập nhật:" & vbCrLf & "{0}", "アプリのフォルダーに書き込めないため更新できません：" & vbCrLf & "{0}")
            Add("Cập nhật không thành công, ứng dụng cũ vẫn được giữ nguyên:" & vbCrLf & "{0}", "更新に失敗しました。元のアプリはそのまま残っています：" & vbCrLf & "{0}")
            Add("Xem trước", "プレビュー")
            Add("Màu trình bày code trong cửa sổ Compare", "比較画面でのコード表示色")
            Add("Tùy chọn chung", "全般設定")
            Add("Không áp dụng", "なし")
            Add("Trắng (mặc định)", "白（既定）")
            Add("Chọn màu...", "色を選択...")
            Add("Tùy chỉnh", "カスタム")
            Add("Theo nền khung code", "コード背景に合わせる")
            Add("Văn bản thường", "通常テキスト")
            Add("Từ khóa (Sub, If, Dim…)", "キーワード（Sub, If, Dim…）")
            Add("Chú thích ( ' … )", "コメント（' …）")
            Add("Chuỗi ký tự ( ""…"" )", "文字列（""…""）")
            Add("Số", "数値")
            Add("Chỉ thị ( #If, Attribute )", "ディレクティブ（#If, Attribute）")
            Add("Nền khung code", "コード背景")
            Add("Đưa mọi cài đặt (tone màu, ngôn ngữ, màu code, font, số bản backup, lịch sử gần đây) về mặc định?", "すべての設定（テーマ、言語、コードの色、フォント、バックアップ保持数、ファイル履歴数）を既定に戻しますか？")
            Add("Thay đổi chỉ có hiệu lực sau khi bấm Lưu.", "変更は「保存」を押すと反映されます。")

            ' ===== Mật khẩu, khôi phục =====
            Add("Project VBA đang khóa", "VBAプロジェクトがロックされています")
            Add("Nhập mật khẩu project VBA", "VBAプロジェクトのパスワードを入力")
            Add("Mật khẩu chỉ dùng một lần để mở khóa khi export hoặc import, không được lưu lại.", "パスワードはエクスポート／インポート時のロック解除にのみ使用し、保存されません。")
            Add("File: {0}", "ファイル：{0}")
            Add("File A: {0}", "ファイルA：{0}")
            Add("File B: {0}", "ファイルB：{0}")
            Add("Mật khẩu", "パスワード")
            Add("Hiện mật khẩu", "パスワードを表示")
            Add("Mật khẩu chưa đúng, thử lại (lần {0}/{1})", "パスワードが違います。もう一度入力してください（{0}/{1} 回目）")
            Add("Chọn bản backup để khôi phục", "復元するバックアップを選択")
            Add("Thời điểm", "日時")
            Add("File", "ファイル")
            Add("Kích thước", "サイズ")
            Add("Khôi phục", "復元")

            ' ===== Lỗi từ Excel / BricsCAD / dịch vụ import =====
            Add("Không tìm thấy file: {0}", "ファイルが見つかりません：{0}")
            Add("Lỗi khi export: {0}", "エクスポート中にエラーが発生しました：{0}")
            Add("Lỗi khi import: {0}", "インポート中にエラーが発生しました：{0}")
            Add("Đang export {0} ({1}/{2})", "{0} をエクスポート中（{1}/{2}）")
            Add("Đang import {0} ({1}/{2})", "{0} をインポート中（{1}/{2}）")
            Add("Đang lưu", "保存中")
            Add("Không còn file backup: {0}", "バックアップファイルが見つかりません：{0}")

            Add("BricsCAD đang mở nhưng chưa cho điều khiển từ bên ngoài (đang bận, hoặc đang chạy bằng quyền khác với VbaSync).", "BricsCADは起動していますが、外部から操作できません（処理中、またはVbaSyncと異なる権限で実行中）。")
            Add("Hãy đợi BricsCAD xong việc đang làm rồi thử lại.", "BricsCADの処理が完了してから、もう一度お試しください。")
            Add("Đang mở BricsCAD ẩn (có thể mất một lúc)", "BricsCADを非表示で起動中（時間がかかる場合があります）")
            Add("BricsCAD do VbaSync mở đã được đóng nên thay đổi chưa lưu đã bị bỏ, file .dvb chưa bị thay đổi.", "VbaSyncが起動したBricsCADは終了したため、未保存の変更は破棄されました。.dvb ファイルは変更されていません。")
            Add("Không mở được BricsCAD:", "BricsCADを起動できません：")
            Add("BricsCAD đã tắt ngay sau khi mở. Hãy thử mở BricsCAD bằng tay rồi thử lại.", "BricsCADが起動直後に終了しました。手動でBricsCADを起動してから、もう一度お試しください。")
            Add("Đang đợi BricsCAD khởi động ({0}s)", "BricsCADの起動を待機中（{0}秒）")
            Add("Đã mở BricsCAD nhưng sau {0} giây vẫn chưa điều khiển được. Hãy kiểm tra BricsCAD rồi thử lại.", "BricsCADを起動しましたが、{0}秒経っても操作できません。BricsCADの状態を確認して、もう一度お試しください。")
            Add("Không tìm thấy BricsCAD đã cài trên máy này (không có khai báo {0}). Hãy mở BricsCAD bằng tay rồi thử lại.", "このPCにインストールされたBricsCADが見つかりません（{0} の登録がありません）。手動でBricsCADを起動してから、もう一度お試しください。")
            Add("Đang nạp project vào BricsCAD", "BricsCADにプロジェクトを読み込み中")
            Add("BricsCAD không nạp được file {0}:", "BricsCADが {0} を読み込めません：")
            Add("Đã nạp {0} nhưng không thấy project trong BricsCAD", "{0} を読み込みましたが、BricsCAD内にプロジェクトが見つかりません")
            Add("Project VBA trong file .dvb đang khóa bằng mật khẩu, chưa hỗ trợ project khóa của CAD", ".dvb 内のVBAプロジェクトはパスワードでロックされています。CADのロック済みプロジェクトは未対応です")
            Add("Không truy cập được project VBA trong BricsCAD:", "BricsCAD内のVBAプロジェクトにアクセスできません：")
            Add("Project trong BricsCAD có thay đổi chưa lưu, import lúc này sẽ lẫn với thay đổi đó.", "BricsCAD内のプロジェクトに未保存の変更があります。今インポートすると、その変更と混在します。")
            Add("Hãy lưu (hoặc bỏ) thay đổi trong VBA IDE rồi thử lại. File .dvb chưa bị thay đổi.", "VBA IDEで変更を保存（または破棄）してから、もう一度お試しください。.dvb ファイルは変更されていません。")
            Add("Code trong BricsCAD có thể đã bị sửa một phần nhưng chưa lưu vào file .dvb. Đừng lưu project trong VBA IDE; hãy nạp lại file .dvb hoặc dùng Khôi phục backup.", "BricsCAD内のコードは一部変更されている可能性がありますが、.dvb ファイルには保存されていません。VBA IDEでプロジェクトを保存せず、.dvb ファイルを読み込み直すか、バックアップから復元してください。")
            Add("Không tìm thấy lệnh Save của VBA IDE trong BricsCAD nên chưa lưu được file .dvb.", "BricsCADのVBA IDEに保存コマンドが見つからず、.dvb ファイルを保存できません。")
            Add("Hãy bấm Save trong VBA IDE.", "VBA IDEで「保存」を押してください。")
            Add("Lệnh Save của VBA IDE đang trỏ tới project khác ({0}) nên không lưu để tránh ghi nhầm file.", "VBA IDEの保存コマンドが別のプロジェクト（{0}）を指しているため、誤って上書きしないよう保存しませんでした。")
            Add("Hãy chọn project {0} trong VBA IDE rồi bấm Save.", "VBA IDEでプロジェクト {0} を選択してから「保存」を押してください。")
            Add("BricsCAD chưa xác nhận đã lưu file .dvb sau {0} giây.", "BricsCADが {0} 秒経っても .dvb ファイルの保存を確認しません。")
            Add("BricsCAD không gỡ được project để khôi phục (đóng form/cửa sổ code của project rồi thử lại):", "復元のためにBricsCADからプロジェクトを解除できません（プロジェクトのフォーム／コードウィンドウを閉じてから、もう一度お試しください）：")

            Add("Đang mở Excel", "Excelを起動中")
            Add("Đang đóng Excel", "Excelを終了中")
            Add("Đang so sánh", "比較中")
            Add("Đang hủy", "中止中")
            Add("Đang hủy {0}", "{0}を中止しています")
            Add("export", "エクスポート")
            Add("import", "インポート")
            Add("so sánh", "比較")
            Add("Hủy import", "インポートの中止")
            Add("Hủy import?", "インポートを中止しますか？")
            Add("File VBA và thư mục code sẽ không bị thay đổi (bản backup đã tạo vẫn được giữ).", "VBAファイルとコードフォルダーは変更されません（作成済みのバックアップは残ります）。")
            Add("Đã hủy so sánh", "比較を中止しました")
            Add("Tùy chọn", "オプション")
            Add("Loại file so sánh", "比較ファイルの種類")
            Add("Text, thư mục", "テキスト・フォルダー")
            Add("(áp cho Code và Giao diện)", "（コードとレイアウトに適用）")
            Add("Tùy chọn so sánh", "比較オプション")
            Add("Đối tượng so sánh", "比較対象")
            Add("Đối tượng", "対象")
            Add("Code VBA", "VBAコード")
            Add("Code", "コード")
            Add("Workbook", "ブック")
            Add("Giao diện UserForm", "UserFormのレイアウト")
            Add("Control, vị trí, Caption, Font... đọc từ file .frx", "コントロール、位置、Caption、Fontなど（.frxから読み取り）")
            Add("Module, Class, UserForm, ThisWorkbook, Sheet", "Module、Class、UserForm、ThisWorkbook、Sheet")
            Add("Module, Class, UserForm, ThisDrawing", "Module、Class、UserForm、ThisDrawing")
            Add("Nội dung workbook", "ブックの内容")
            Add("Chọn phần cần so bên dưới (bỏ bớt để so nhanh hơn với file lớn)", "下の比較する部分を選択（大きいファイルは減らすと速くなります）")
            Add("Giá trị và công thức", "値と数式")
            Add("Giá trị ô, công thức, tên vùng, danh sách sheet", "セルの値、数式、名前の定義、シート一覧")
            Add("Font, nền, viền, số, căn lề, ô gộp, độ rộng cột, chiều cao hàng, in ấn", "フォント、塗りつぶし、罫線、表示形式、配置、セル結合、列幅、行の高さ、印刷")
            Add("Hình, biểu đồ, ghi chú, nút macro, validation, định dạng có điều kiện, bảng, pivot", "図、グラフ、コメント、マクロボタン、入力規則、条件付き書式、テーブル、ピボット")
            Add("Bỏ qua khi so sánh", "比較時に無視")
            Add("Khoảng trắng đầu/cuối dòng", "行頭・行末の空白")
            Add("Khác biệt hoa/thường", "大文字小文字の違い")
            Add("Dòng chú thích, comment", "コメント行")
            Add("Đặt lại mặc định", "既定に戻す")
            Add("OK", "OK")
            Add("Mở rộng", "展開")
            Add("giá trị", "値")
            Add("định dạng", "書式")
            Add("đối tượng", "オブジェクト")
            Add("(chưa chọn)", "（未選択）")
            Add("(không)", "（なし）")
            Add("Tùy chọn đã đổi, bấm So sánh để cập nhật", "オプションが変更されました。「比較」を押して更新してください")
            Add("Không có đối tượng nào áp dụng cho loại file này (file không có VBA), hãy chọn Workbook trong Tùy chọn so sánh", "このファイルに適用できる対象がありません（VBAなし）。比較オプションで「ブック」を選択してください")
            Add("Project .dvb đã gỡ khỏi BricsCAD, hãy nạp lại nếu cần", ".dvb プロジェクトをBricsCADから解除しました。必要に応じて読み込み直してください")
            Add("Đang gỡ project gốc khỏi BricsCAD", "元のプロジェクトをBricsCADから解除中")
            Add("Mở Excel và file", "Excelとファイルを開く")
            Add("Mở Excel, mở bản sao tạm", "Excelを起動し、一時コピーを開く")
            Add("Mở BricsCAD và nạp project", "BricsCADを起動し、プロジェクトを読み込む")
            Add("Export component", "コンポーネントをエクスポート")
            Add("Import component", "コンポーネントをインポート")
            Add("Backup file", "ファイルをバックアップ")
            Add("Compile VBA", "VBAをコンパイル")
            Add("Lưu và đóng", "保存して終了")
            Add("Đóng Excel", "Excelを終了")
            Add("Đóng BricsCAD", "BricsCADを終了")
            Add("File A · code VBA", "ファイルA · VBAコード")
            Add("File B · code VBA", "ファイルB · VBAコード")
            Add("Nội dung workbook A, B", "ブックの内容 A、B")
            Add("Đang đợi BricsCAD khởi động ({0}s)", "BricsCADの起動を待っています（{0}秒）")
            Add("Đang mở file (chỉ đọc)", "ファイルを開いています（読み取り専用）")
            Add("Đang mở bản sao tạm của file", "ファイルの一時コピーを開いています")
            Add("Không khởi tạo được Excel.", "Excelを起動できません。")
            Add("Máy đã cài Excel chưa?", "Excelはインストールされていますか？")
            Add("Không mở được file bằng Excel (file hỏng, hoặc đặt mật khẩu mở file).", "Excelでファイルを開けません（ファイルが破損しているか、パスワードが設定されています）。")
            Add("Chưa cho phép truy cập project VBA từ bên ngoài.", "VBAプロジェクトへの外部からのアクセスが許可されていません。")
            Add("Trong Excel: File > Options > Trust Center > Trust Center Settings > Macro Settings, bật 'Trust access to the VBA project object model', rồi thử lại.", "Excelで［ファイル］＞［オプション］＞［トラスト センター］＞［トラスト センターの設定］＞［マクロの設定］を開き、「VBA プロジェクト オブジェクト モデルへのアクセスを信頼する」をオンにしてから、もう一度お試しください。")
            Add("Project VBA đang khóa bằng mật khẩu nên không export được.", "VBAプロジェクトがパスワードでロックされているため、エクスポートできません。")
            Add("Project VBA đang khóa bằng mật khẩu nên không import được.", "VBAプロジェクトがパスワードでロックされているため、インポートできません。")
            Add("Mở khóa trong VBA IDE (Tools > VBAProject Properties > Protection), lưu thành bản sao rồi thử lại.", "VBA IDEでロックを解除し（ツール＞VBAProjectのプロパティ＞保護）、コピーとして保存してから、もう一度お試しください。")
            Add("Trong file VBA không có {0} nên không thay được nội dung", "VBAファイルに {0} がないため、内容を置き換えられません")
            Add("{0} là Document trong file VBA nên không import như module", "{0} はVBAファイル内のドキュメントのため、モジュールとしてインポートできません")
            Add("Excel không import được {0}:", "Excelが {0} をインポートできません：")
            Add("Import {0} ra tên {1} thay vì {2} (kiểm tra dòng Attribute VB_Name trong file)", "{0} をインポートした結果、名前が {2} ではなく {1} になりました（ファイル内の Attribute VB_Name の行を確認してください）")
            Add("Chi tiết từ VBE:", "VBEの詳細：")
            Add("Project VBA đang khóa, chờ nhập mật khẩu", "VBAプロジェクトがロックされています。パスワード入力待ち")
            Add("Đã hủy: project VBA đang khóa và chưa nhập mật khẩu", "中止しました：VBAプロジェクトがロックされており、パスワードが未入力です")
            Add("Đang mở khóa project, vui lòng không thao tác bàn phím và chuột", "プロジェクトのロックを解除中です。キーボードとマウスを操作しないでください")
            Add("Không điều khiển được hộp thoại mật khẩu của Excel (không thấy hộp thoại, hoặc gõ phím không vào).", "Excelのパスワード入力画面を操作できません（画面が見つからないか、キー入力が届きません）。")
            Add("Hãy mở khóa thủ công trong VBA IDE (Tools > VBAProject Properties > Protection), lưu thành bản sao rồi thử lại.", "VBA IDEで手動でロックを解除し（ツール＞VBAProjectのプロパティ＞保護）、コピーとして保存してから、もう一度お試しください。")
            Add("Nhập sai mật khẩu {0} lần, đã dừng", "パスワードを {0} 回間違えたため、中止しました")
            Add("File đang được mở ở chương trình khác (thường là Excel).", "ファイルが他のプログラム（通常はExcel）で開かれています。")
            Add("Hãy đóng file rồi thử lại.", "ファイルを閉じてから、もう一度お試しください。")

            Add("{0}: tên không hợp lệ làm tên component VBA (phải bắt đầu bằng chữ, chỉ gồm chữ, số, dấu _, tối đa 31 ký tự; không có khoảng trắng hay dấu -). Nếu đây là bản sao file (kiểu ""- コピー""), hãy đổi tên hoặc xóa file",
                "{0}：VBAコンポーネント名として無効です（先頭は文字、使用できるのは文字・数字・「_」のみ、31文字以内、空白や「-」は使用不可）。ファイルのコピー（例：「- コピー」）の場合は、名前を変更するか削除してください")
            Add("{0}: tên file là ""{1}"" nhưng trong file ghi Attribute VB_Name = ""{2}"". Hãy đổi tên file thành {3} hoặc sửa dòng Attribute cho khớp",
                "{0}：ファイル名は「{1}」ですが、ファイル内の Attribute VB_Name は「{2}」です。ファイル名を {3} に変更するか、Attribute の行を修正して一致させてください")
        End Sub

    End Module

End Namespace
