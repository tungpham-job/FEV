# Cửa sổ so sánh và chế độ Compare (nền tảng)

<!-- Chép nguyên văn từ CLAUDE.md cũ (bản sao lưu: docs/spec/_CLAUDE.md.bak). Không diễn đạt lại. -->

## Cửa sổ so sánh (mockup `Compare.dc.html`: kiểu Compare của Notepad++, phong cách C)
- Cửa sổ riêng, kích thước mockup 1280×760.
- Đầu cửa sổ: tên file, `‹ File trước`, vị trí (File n / tổng), `File sau ›` (chỉ duyệt các file khác Không đổi), `✕ Đóng`. Hai thẻ Cũ / Mới như màn hình chính, giữa là `← Import file này` và `Giữ bản trong file`. Hàng nút điều hướng có `⟳ Làm mới` (đọc lại hai bên).
- Trái: Cũ (code trong file Excel/CAD). Phải: Mới (file trong thư mục).
- Số dòng, cột icon, dòng trống màu xám để canh thẳng hàng, hai bên cuộn đồng bộ.
- Đã sửa: xanh dương `#CCE5FF`, icon ⇕, phần khác trong dòng tô `#8CC4F5`.
- Thêm: xanh lá `#D8FBD8`, icon ✚. Xóa: hồng `#FFD9D9`, icon ▬. Dòng đệm: `#E0E0E0`.
- Compare NavBar bên phải: bản đồ hai cột, bấm để tới đoạn khác biệt. Cột rộng 96 px (v1.38.3; trước là 132 px); nút Chọn/Bỏ chọn trên cột (chế độ Sync) xếp hai hàng, icon trên chữ dưới, 84 × 64 px.
- Nút: `⏮ Đầu`, `▲ Trước`, `▼ Sau`, `⏭ Cuối` (chuyển giữa các đoạn khác biệt, có cuộn tới đoạn đó), vị trí đoạn (n / tổng), `Ẩn dòng giống nhau`.
- `Giữ bản trong file` (bỏ tick file này), `← Import file này` (tick chọn, chưa import ngay).
- Thanh dưới: số dòng sửa/thêm/xóa, kiểu xuống dòng, encoding.
- Dòng Di chuyển (v7.6): đoạn từ 3 dòng có nội dung liên tiếp bị xóa ở một chỗ và thêm ở chỗ khác (`RowKind.Moved`, vàng, icon ⇄, hai bên) thay cho Xóa + Thêm; tính là đoạn khác biệt (NavBar, ▲ ▼), thanh dưới có `Di chuyển: n dòng`. Nếu khớp thẳng không thấy thì thử trượt ranh giới đoạn xóa/thêm (End Sub, dòng trống) rồi so lại. Hạn chế: ranh giới đoạn có thể bị xoay (ví dụ hiện `End Sub` + dòng trống + `Sub Gamma`...), đoạn bị sửa đồng thời khi di chuyển không nhận.
- Thanh `Find` (v7.7, Ctrl+F): 1 hàng dọc theo cạnh dưới khung code (tiêu đề `Find` cả Việt lẫn Nhật), thứ tự: ô Text (ComboBox có lịch sử), `n / tổng`, ▲ ▼, checkbox `Từ nguyên vẹn` / `Phân biệt hoa thường` / `Vòng lại` (mặc định tắt), ô chọn vùng tìm Mới / Cũ / Cả hai (mặc định Mới; từ v1.65.0, trước đó chỉ có Cũ / Mới), ✕ đỏ canh phải; chỉ ✕ mới tắt (Esc vẫn đóng cả cửa sổ như cũ). Kết quả hiện tại tô cam, các kết quả khác vàng nhạt; mỗi kết quả cũng có vạch vàng/cam trên Compare NavBar ở cột của bên đang chọn. Enter / Shift+Enter, ▲ ▼ chuyển kết quả. Lịch sử (tối đa 20, mới nhất trên cùng) chỉ nhớ trong cửa sổ Compare đang mở. Tìm trong chữ đang hiển thị (tab = 4 khoảng trắng), chỉ các hàng đang hiện (tính cả chế độ `Ẩn dòng giống nhau`).
- `Xuất HTML` (v7.9, thống nhất v7.9.1): trong cửa sổ so sánh chỉ xuất file đang xem. Ở màn hình chính, danh sách chỉ chọn từng dòng (không Ctrl/Shift + click). Tab Sync (v7.19): nút `Xuất HTML (n)` xuất các dòng đã tích checkbox (cùng dấu tick với Import, bỏ qua dòng Không đổi, n chỉ đếm dòng xuất được) thành một báo cáo có mục lục; n = 0 thì nút mờ. Tab Compare: xuất dòng đang chọn (một component, bỏ qua dòng Giống). Tab Sync lấy "Cũ" từ bản lưu `.vbasync_base` (chưa có thì báo, không mở Excel), "Mới" từ file trong thư mục code, mỗi component ghi `LastWriteTime` của file Mới cạnh tiêu đề. Logic ở `ReportFactory` (`Forms/ReportSaver.vb`). `Core/ReportBuilder.vb` tạo một file HTML tự chứa, luôn nền trắng (`color-scheme: light`) bất kể tone ứng dụng, style tối giản, hai khung Cũ | Mới mỗi khung 50% chiều rộng trình duyệt (thanh cuộn ngang riêng, cuộn đồng bộ), ký hiệu ≠ + − ⇄ là SVG nét đậm chèn sẵn (không cần script), cỡ chữ mặc định 13.3px, Ctrl + cuộn chuột / nút A− A+ ↺ để zoom. Tiêu đề + dòng tóm tắt của component được ghim (sticky) trên cùng khi cuộn, component sau thay component trước; cụm điều khiển canh phải tiêu đề: checkbox, rồi ⏮ ▲ ▼ ⏭ và vị trí `n / tổng` (cập nhật khi cuộn) nhảy giữa các đoạn khác biệt, đoạn đang xem có vạch đen ở mép trái hai khung, mỗi component có Compare NavBar riêng ở bên phải khung code (ghim theo khi cuộn, bản đồ hai cột Cũ/Mới, bấm hoặc kéo để nhảy); cột số dòng và icon không bị bôi chọn khi copy. Mỗi component có dòng tóm tắt ký hiệu màu (chỉ loại có dòng) và checkbox `Ẩn dòng giống nhau` riêng (mặc định bật: giữ 3 dòng giống nhau quanh mỗi đoạn khác biệt, phần còn lại thay bằng `< ... n dòng giống nhau ... >`; bỏ tick thì hiện đủ mọi dòng; không có script thì hiện đủ mọi dòng). Thẻ File có `LastWriteTime:  yyyy/MM/dd HH:mm:ss` (giữ tiếng Anh ở cả Việt lẫn Nhật). Lưu bằng `ReportSaver` (SaveFileDialog, mặc định Desktop, tên `Compare_tênfile_yyyyMMdd_HHmmss.html`, UTF-8 BOM); không tự mở. Cửa sổ so sánh dùng các ô Bỏ qua đang chọn, tab Compare dùng các ô Bỏ qua đã lưu trong settings.
- Hàng `Bỏ qua` (v7.5): ba ô `Khoảng trắng đầu/cuối`, `Hoa thường`, `Dòng trống` (kèm `Ẩn dòng giống nhau`), nhớ trong `settings.json` (`IgnoreSpace/IgnoreCase/IgnoreBlank`). `DiffEngine.Compare(old, new, DiffOptions)` so theo khóa đã chuẩn hóa nhưng vẫn hiện chữ gốc; dòng chỉ khác do tùy chọn hiện bình thường, không tô màu, không tính là đoạn khác biệt. Chỉ ảnh hưởng khung chi tiết, danh sách ở Compare hai file vẫn so nghiêm ngặt.
- Thuật toán diff: dùng thư viện DiffPlex 1.9.0 (đã được người dùng đồng ý). Có `nuget.config` ở thư mục gốc trỏ tới nuget.org vì máy chỉ có nguồn offline.
- Nút `← Import file này` cùng màu thẻ File VBA (xanh lá khi Excel), thẻ Mới viền cam, giống màn hình chính. Code "Cũ" lấy từ bản lưu `.vbasync_base\` trong thư mục code (ghi lúc export, cập nhật lúc import, nằm trong backup) nên không mở Excel và không hỏi mật khẩu. Nút `Làm mới` mới đọc trực tiếp từ file VBA. Chưa có bản lưu thì lần mở đầu tiên đọc trực tiếp rồi lưu lại. Hạn chế: sửa code trực tiếp trong Excel sau lần export cuối sẽ không hiện ở Compare cho tới khi bấm `Làm mới`.

## Chế độ Compare (so sánh hai file VBA, v7.3)
- Nút `Compare` ở đầu cửa sổ chuyển sang màn hình `ComparePanel`: hai thẻ File A (Cũ) và File B (Mới) cùng loại (Excel với Excel, CAD với CAD; chọn khác loại thì báo lỗi), nút `So sánh` và `Đổi bên`, danh sách component với kết quả Khác nhau / Giống / Chỉ có ở A / Chỉ có ở B và số dòng hai bên, nút lọc, ô tìm, `Xem khác biệt` (nhấp đúp cũng mở). Hai tab độc lập, không tự chép file giữa Sync và Compare.
- File text (v7.10): tab Compare còn nhận các file text `.txt .csv .bas .cls .frm .lsp .scr .dcl .dxf .vbs .hta .json .xml .ini .md .log .sql .bat .ps1` (bảng đuôi và tên loại ở `CompareService.TextTypes`, thêm đuôi mới chỉ cần thêm vào bảng đó); hai file phải cùng đuôi (không trộn với `.xlsm/.xlam/.dvb`). `CompareService.RunText` đọc thẳng nội dung (`Normalizer.ReadNormalized`, không mở Excel/CAD), kết quả là 1 dòng (tên chung, hoặc `A ⇄ B` nếu khác tên), thẻ file text viền xám đậm.
- Kéo thả (v7.10): thả file từ Explorer vào thẻ (`CardPanel.FilesDropped`, viền đậm khi rê vào, thả ở đâu trong thẻ cũng được). Compare: thẻ A/B nhận 1 file (kiểm tra cùng loại như khi chọn); Sync: thẻ File VBA nhận 1 file `.xlsm/.xlam/.dvb`, thẻ Thư mục code nhận 1 thư mục. Thả nhiều mục thì báo lỗi. Thẻ chưa chọn hiện gợi ý "Kéo thả ... vào đây hoặc bấm Đổi".
- `CompareService` export từng file ra thư mục tạm (dùng lại ExcelHost/CadHost, hỏi mật khẩu riêng cho từng file), đọc và chuẩn hóa nội dung rồi xóa thư mục tạm; không ghi gì vào hai file, không ghi manifest hay backup.
- Chi tiết mở bằng `CompareForm` ở chế độ hai file (constructor riêng): nhãn A/B, không có nút Import/Giữ bản trong file và Làm mới. Hạn chế: nội dung đọc một lần lúc bấm `So sánh`; muốn đọc lại thì bấm `So sánh` lần nữa.
- Ô Ngôn ngữ code (v1.21.0): `DropBox` sau "Ẩn dòng giống nhau"; Nothing = tự động theo đuôi file; chọn thì áp cho mọi file của cửa sổ, không lưu vào settings; Xuất HTML dùng ngôn ngữ đó.
- Preview (v1.22.0): `DiffView.PreviewRequested` (menu chuột phải, bật theo `CompareForm.IsPreviewType`) → `Forms/PreviewForm.vb` (`PvCellGrid`, `PvFormCanvas`); dựng từ văn bản so sánh (`_lastOld/_lastNew`) và danh sách `DiffRow` khác biệt, không mở Excel.
- Preview (v1.23.0): thêm `PvFmtGrid` (Định dạng) và `PvShapeCanvas` (hình theo neo) trong `Forms/PreviewParts.vb`; `PvSheetFmt.Parse` đọc dòng Cột/Hàng/Ô gộp/định dạng ô.
- Preview (v1.24.0): `Forms/PreviewCards.vb` thêm `PvNode` (đọc chuỗi Flat của XlsxReader), `PvCardBuilder` (dựng thẻ: định dạng có điều kiện, kiểm tra dữ liệu, ghi chú, liên kết, bảng, bộ lọc, sắp xếp, pivot, tên vùng, thanh tab) và `PvCardView` (vẽ thẻ, cuộn). `PreviewForm`: kind 5 cho `SheetsType`/`NamesType`; kind 4 chuyển sang chế độ thẻ khi dòng không có neo hình (`RowHasAnchor`). Chưa kiểm chứng: định dạng có điều kiện không tính trên giá trị ô thật; icon set chỉ ghi tên; Pivot và ghi chú threaded chưa thử file thật.
- Preview (v1.25.0): đếm theo khối khác biệt như Compare (`DiffView.Hunks` → `PreviewForm(blocks)`); khối nhiều dòng vẽ/liệt kê đồng thời, tối đa 60 dòng đầu. Chưa kiểm chứng: khối rất dài; UserForm chọn theo dòng đầu của khối.
- Preview (v1.26.0): nút "Preview" ở chân cửa sổ Compare, sau dòng chữ tên mục (`CompareForm._btnPreview`), mở khối đang chọn.
- Preview (v1.27.0): `PreviewForm(..., valuesA, valuesB)` nhận text mục Giá trị cùng sheet để `PvFmtGrid` vẽ chữ thật; `FmtKeyName` đổi tên thành phần Định dạng. Chưa kiểm chứng: chưa áp định dạng số, chưa tính lại công thức.
- v1.29.0: khi ngôn ngữ Nhật, `CompareForm.LocalizeData` dịch chữ hiển thị các dòng Định dạng/Đối tượng/Sheet/Tên vùng/Khác bằng `Loc.TData` (qua `DiffEngine.Retext`); Preview luôn dùng hàng gốc `_origRows`. Thanh trên: Preview, Xuất HTML, vạch ngăn, nhóm điều hướng file.
- v1.30.0 Preview chính xác hơn: `PvGeom` (hình học cột/hàng thật cho hình và lưới), `PvNumFmt` (Forms/PreviewNumFmt.vb, định dạng số/ngày), `PvColors.ReadTheme` + tint HLS + indexed, `DrawCellText` (xuống dòng, xoay, thụt lề, thu nhỏ, ###). `PreviewForm` có thêm tham số `fmtTextA/B`, `themeA/B`.
- v1.31.0 Preview Ô: khi có mục Định dạng cùng sheet, `PreviewForm` (kind 1) dùng `PvFmtGrid` với `ValueMode/OtherValues/ShowFormula`; `CompareForm.ShowPreview` truyền `fmtA/B` + theme cho mục `Ô trong sheet`. Chữ tràn qua `PvPendText`.
- v1.32.0 Preview: `PvCond` (Forms/PreviewCond.vb) áp định dạng có điều kiện lên lưới Ô/Định dạng; `PvFmtGrid.Cond/ShowProtect`; `PvSheetFmt.SheetProtected`, `PvFmt.Locked/HiddenFormula`.
- v1.33.0 Preview: `PvExtras` (Forms/PreviewExtras.vb) cho kiểm tra dữ liệu/ghi chú/liên kết; `PvFmtGrid.Extras/ShowInvalid`, `DrawExtras`, `DrawTip`.
- v1.34.0 Preview: `PvDraw` (Forms/PreviewDraw.vb) vẽ hình/control VML/UserForm; `PvShape` đọc `dạng{...}`; `PvItem.Props`, `PvFormCanvas.FormBack`.
- v1.35.0 Preview: `PvSheetFmt.FreezeCols/FreezeRows/Zoom/ShowGrid/Landscape/RowBreaks/ColBreaks/PrintAreas` + `ViewItems()`, `PvFmtGrid.ShowView/DrawView`, `PvTab.Moved`, `PvCard.OtherRange`.
- v1.35.1: `DiffView` có hai thanh cuộn ngang riêng (`_hbar` khung Cũ, `_hbar2` khung Mới), truy cập qua `HBar(side)`.
- v1.36.0 Preview: ghi chú dưới cửa sổ là `PvNoteBox` (mã {hat}... vẽ ô mẫu), cửa sổ tự cao thêm qua `PreviewForm.AdjustNote`.

- v1.37.0 Preview: `PvCond.Trace` (True/False từng quy tắc), `PvExtras` (ghi chú chuỗi, cỡ hộp VML, loại liên kết, `FilterBlocks` cho số hàng xanh), `PvShape.Macro/LinkCell`, thẻ Bảng/Bộ lọc/Sắp xếp đầy đủ trong `PreviewCards.vb`.
- v1.37.1 Preview UserForm: vẽ theo thứ tự xếp lớp (`ZOrder` do `FrxParser.Emit` xuất, `PreviewForm.ByZOrder`); `AddLooks` liệt kê chữ/màu của control thêm/xóa.
- v1.38.0 Preview UserForm: `PvItem.Tip/TipState` + `PreviewForm.BuildTips` + `PvFormCanvas.DrawCallout` (chú thích nổi), `AddRow(..., state)` tô dòng bảng, `ColorText/ColorNote`, `PvDraw.ColorName/SystemColorName`; dòng chú thích màu ở `_note`.
- v1.39.0 Chú thích nổi ở chế độ hai cửa sổ: bên không có control chỉ hiện khung nét đứt và nhãn "Đối tượng không tồn tại" (`PvFormCanvas.Missing`); control sửa hiện thuộc tính của riêng từng bên (`PvItem.TipSide`, `BuildSideTips`); Chồng lớp giữ hộp "Cũ → Mới".
- v1.39.4: nhãn "Đối tượng không tồn tại" ở cửa sổ Preview hai bên dùng màu đỏ (khung nét đứt đỏ, viền, chữ, icon đỏ).
- v1.39.5: thanh nút trên cùng: nhóm Ẩn dòng giống nhau + ô ngôn ngữ xuống hàng hai (căn trái) khi không đủ chỗ; Preview và Xuất HTML cùng chiều rộng.
- Kéo thả (v1.40.0, thay cho viền đậm của v7.10 ở cửa sổ chính): khi kéo file từ Explorer vào cửa sổ chính, cửa sổ mờ đi và hai thẻ A/B thành vùng thả (`DropPlanner.ForCompare`): 1 mục vào A nếu A trống, không thì thay B, rê vào thẻ nào vào thẻ đó; 2 file hoặc 2 thư mục hợp lệ thì hiện mục sẽ vào A (cũ) và B (mới) theo ngày sửa; sai loại, không hỗ trợ hoặc từ 3 mục thì thẻ đỏ và không thả được. Chưa kiểm chứng với kéo thật bằng chuột.
- Word (v1.42.0): tab Compare nhận `.docm/.dotm/.doc` (hai file Word với nhau); đối tượng Code và Giao diện (không có Workbook); `.docx/.dotx`, file `~$`, `Normal.dotm` bị từ chối; mở file đặt mật khẩu mở hoặc project đặt mật khẩu thì hỏi như Excel. Chưa kiểm chứng: so nội dung văn bản (W3).
- Nội dung văn bản Word (v1.43.0): `.docx/.dotx/.docm/.dotm/.doc`, mục "Nội dung văn bản" trong Tùy chọn (Word). Đọc bằng `DocxReader` (ZIP/OOXML); `.doc` và file đặt mật khẩu mở qua `WordHost.ConvertToTemp`. Chưa kiểm chứng: file rất lớn, SmartArt, trường phức tạp.
- Word (v1.44.0): 5 nhóm so sánh (Nội dung chính, Header/footer và thiết lập trang, Hình nổi/ảnh/control, Bình luận, Định dạng chữ) do `DocxReader.Read(path, opts)`; Tùy chọn Word có "Nội dung văn bản" (3 mục con), "Định dạng chữ", "Hình nổi, ảnh và control", mặc định chỉ Code. Chưa kiểm chứng: ảnh VML, Preview Word, Track Changes.
- Preview Word P2a (v1.45.0): `DocPreviewForm` (Forms/PreviewDoc.vb, `PvDocView`) cho nhóm "Nội dung chính"; `CompareForm.IsDocPreviewItem` bật menu Preview theo Loại `DocxReader.TextType`. Vị trí báo theo cấu trúc (đoạn, bảng/hàng), không theo trang và dòng thật. Chưa kiểm chứng: tài liệu rất dài, ô gộp, bản Nhật.
- Preview Word P2b (v1.46.0): `DocPreviewForm(..., cards:=True)` cho Loại `DocxReader.NoteType` (Bình luận) dạng thẻ. Chưa có vị trí bình luận trong bài, chưa tô chữ khác trong thẻ.
- Preview Word P2c (v1.47.0): `DocPreviewForm` cho Loại `DocxReader.AuxType` (Vùng phụ); mục "Thiết lập trang" vẽ khung trang tỉ lệ thật với lề nét đứt. Chưa kiểm chứng: nhiều section khác nhau, header trang chẵn/lẻ.
- Preview Word P2d (v1.48.0): Loại `DocxReader.FormatType` đọc thêm styles.xml/theme (định dạng hiệu lực mỗi đoạn); `DocPreviewForm(..., formatText:=True)` vẽ chữ thật. Chưa tính kiểu bảng, numbering.xml.
- Preview Word P2e (v1.49.0): `DocPreviewForm(..., objects:=True)` cho Loại `DocxReader.ObjectType`, khung trang A4 giả định, vị trí xấp xỉ, chưa có ảnh thu nhỏ. Đủ 5 nhóm Word đều có Preview.
- Preview Word và Preview Excel/UserForm dùng chung quy ước: hàng cuối có ghi chú trái, nút ‹ Trước / Sau › / Đóng sát phải theo đúng thứ tự và kích thước (tối thiểu rộng 90), Esc đóng, cỡ mở 1040 x 700 (v1.49.3). Cửa sổ Preview mới nào cũng phải theo quy ước này.
- Nhóm Định dạng chữ (v1.49.4) so sánh CHỈ theo định dạng, không theo chữ: TextA/TextB chứa dòng định dạng, DisplayA/DisplayB chứa dòng có chữ để vẽ Preview. Giới hạn: thêm/xóa đoạn làm số dòng khác; đổi vị trí chữ đậm trong đoạn (cùng tập định dạng) không phát hiện.
- Cô lập Word (v1.49.5): mỗi lần so sánh/Export/Import tool tạo tiến trình WINWORD riêng (`CreateObject`), chỉ thoát/kill đúng PID của mình (PID chỉ nhận khi có đúng một tiến trình Word mới, rồi xác minh bằng cửa sổ tài liệu); file đang mở ở Word khác bị từ chối chứ không đóng hộ.
- Thống nhất Excel và Word (v1.49.6): ô ngôn ngữ ẩn khi mục không phải code; chế độ hai file dùng nhãn "Mục"; Preview Word có chú thích màu bằng `PvNoteBox`; màu Sửa của mọi Preview là xanh dương, thanh cam là khối đang xem (xem mockup `ExcelWord_Compare_Preview_GopChung.html`, bước 3 đến 6 chưa làm).

## Bảng chi tiết khối trong Preview Word (v1.51.0)
- Dưới khung A | B của `DocPreviewForm` có bảng Vị trí / Thành phần / Cũ / Mới / Loại liệt kê các hàng khác nhau của khối đang xem (xem CHANGELOG v1.51.0). Bấm dòng để cuộn tới hàng đó; tối đa 300 dòng mỗi khối.
- Excel Preview chưa có bảng này (bước 5 của lộ trình: danh sách khối bên trái và "Ẩn phần giống nhau").

## Danh sách khối trong Preview Excel (v1.52.0)
- `PreviewForm` có danh sách "Khối / Vị trí" bên trái hai khung A | B; bấm khối để xem, đồng bộ với nút Trước/Sau (xem CHANGELOG v1.52.0).
- "Ẩn phần giống nhau" chỉ ở mục Danh sách sheet (ẩn sheet không đổi khỏi thanh tab, mặc định tắt).

## Khung chung PreviewShell (v1.53.0)
- `PreviewForm` (Excel) và `DocPreviewForm` (Word) kế thừa `Forms\PreviewShell.vb`: chung thiết lập cửa sổ, hàng đầu với tiêu đề, ba nút Trước/Sau/Đóng, Esc. Hàng ghi chú dưới và phần giữa do từng form dựng (khác nhau có chủ ý, xem CHANGELOG v1.53.0).
- Thêm nút hoặc tùy chọn chung cho cả hai cửa sổ Preview thì sửa ở `PreviewShell`.

## Thanh lọc và zoom trong Preview (v1.55.0)
- Thanh lọc `PvFilterBar` (Forms\PreviewFilter.vb) nằm giữa khung A | B và bảng chi tiết, ở cả `PreviewForm` và `DocPreviewForm`: chip Tất cả/Sửa/Thêm/Xóa (kèm số lượng) và ô tìm; bộ lọc giữ khi chuyển khối. Chip chỉ có ở Word, Ô, Giao diện UserForm và Danh sách sheet; Định dạng / Đối tượng / Khác chỉ có ô tìm. Dòng "… và n dòng nữa" (khối quá dài) chỉ hiện khi không lọc, lọc chạy trên toàn bộ dòng đã nạp (tối đa 300 dòng mỗi khối ở Word).
- `PreviewShell.MinimumSize` = 760x550 (thanh lọc 30 px).
- Zoom: Ctrl + lăn chuột trên khung A hoặc B (cả hai khung cùng zoom), Ctrl + 0 về 100%, Ctrl + (+/-). Cơ chế ở `PreviewShell` (`IMessageFilter` + `ZoomTargets/ApplyZoom/OnTargetWheel` để form con cài). Word dùng `ScaleTransform`; Excel/UserForm dùng `PvZoomHost` (Forms\PreviewZoom.vb) + `UserZoom` trên khung vẽ; thẻ `PvCardView` vẽ ảnh tạm rồi phóng. Hệ quả cho code: mọi chỗ trước đây dùng `_scA.Parent`/`_canvA.Parent` để lấy panel của khung phải dùng `PaneOf(control)` vì nay còn một lớp `PvZoomHost`.
- `DocPreviewForm.Rebuild` chỉ dựng lại danh sách đoạn khi đổi ô "Ẩn phần giống nhau" (`BuildItems`, khóa `_itemsKey`); chuyển khối chỉ đổi thanh cam và cuộn.
## Preview Word đợt B (v1.56.0)
- Bình luận: neo đoạn + tô chữ khác; Hình: ảnh thu nhỏ Cũ/Mới; mọi Preview Word: dải bản đồ khác biệt `PvDiffStrip` (xem CHANGELOG v1.56.0). Dữ liệu neo và ảnh thu nhỏ đi qua `WorkbookPart.Display` (chỉ Preview dùng), không đổi văn bản so sánh hay báo cáo HTML.

## Preview đợt C (v1.57.0)
- Ô chọn kiểu xem `PvViewMode`: `A | B`, `Hợp nhất`, `Chỉ khác biệt`. Bảng hỗ trợ: Word Nội dung chính/Vùng phụ: cả 3 (Chỉ khác biệt là mặc định, ẩn đoạn giống nhau, ngữ cảnh 2 dòng); UserForm kind 2: cả 3; Hình kind 4: A | B và Hợp nhất (chồng lớp); Excel ô: cả 3 (Chỉ khác biệt mới làm mờ, chưa ẩn hàng/cột); còn lại chỉ A | B.
- Word: `PvDocView.MergeMode` vẽ một cột từ `OldSegs/NewSegs`; số thứ tự `NumCtx` trong `DocxReader` (nhãn + ký tự 31 + cấp; dòng tiêu đề bảng ghi `tb` + ký tự 31 + 1/0 cho có/không viền) đi qua `Display` (`keepText` cho mọi nhóm trừ Định dạng).
- Chưa kiểm chứng: xem mục `Chưa kiểm chứng` ở v1.57.0 trong CHANGELOG.md.

## Hợp nhất và Chỉ khác biệt đợt C bước 1A (v1.58.0)
- Có ở: Excel Ô, Giao diện UserForm (từ v1.57.0), Định dạng, Tên vùng, Sheet, Đối tượng dạng thẻ; Word Nội dung và Bình luận. Chưa có Vùng phụ (Word) ở Hợp nhất theo ghi nhận hiện tại, chưa kiểm chứng riêng. Không có: Excel Đối tượng dạng hình có neo (chỉ Hợp nhất), Định dạng của ô trong mục Ô, Word Hình và Định dạng chữ (đã chốt không làm Hình).
- Khung màu: Sửa xanh dương, Thêm xanh lục, Xóa đỏ (giống các Preview khác); khung cam vẫn là vùng đang xem.
- Dòng dính tên Module/Sub (v1.66.0, `Controls/DiffViewSticky.vb`): xem CHANGELOG v1.66.0 và mockup `docs/mockup/Compare_TenSubSticky_A.html`. Chỉ cho file `.bas`/`.frm`/`.cls` (`CompareForm.ApplyScopeOwner`), mỗi khung tính riêng theo dòng thật gần nhất từ đầu khung trở lên; nút ⤒ đưa dòng khai báo lên đầu khung (hai khung chung thanh cuộn dọc). Chưa kiểm chứng bằng chuột thật.

- v1.73.0: khi bật SkipCompareWhenPreview, nhấp đúp dòng ở tab Compare có Preview sẽ mở thẳng Preview (CompareForm.BuildDirectPreview, cửa sổ Compare được dựng nhưng không hiện). Nút xem khác biệt vẫn mở cửa sổ Compare.

- v1.73.6: nhãn loại khác biệt (`PvBadge`) dùng chung cho Preview DWG, Excel, Word. Khối lẫn nhiều loại hiện màu Sửa.

- v1.73.13: chữ trong `DiffView` vẽ bằng `TextRenderer` nên `TextFlags` phải có `PreserveGraphicsClipping`, nếu thiếu thì `SetClip` không có tác dụng với chữ.

- v1.73.14 (Xuất HTML): cuộn ngang hai khung độc lập qua `.hbar`; `.file.wr` = tự xuống dòng, JS canh chiều cao hàng hai bên. Cột `td.n`/`td.i` là sticky nên bảng dùng `border-collapse:separate`.

- Cột số dòng (v1.73.21): bề rộng = 3 px + số chữ số của dòng lớn nhất trong hai file (tối thiểu 2) + 2 px; cột ký hiệu 14 px. Báo cáo HTML dùng cùng cách tính (biến CSS `--dg` theo từng file).
