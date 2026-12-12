# VBA Export / Import Tool

Ứng dụng Windows để export code VBA ra file text, sửa bên ngoài (Claude Code), so sánh và import ngược lại.
Hỗ trợ Excel (`.xlsm`, `.xlam`) trước, CAD VBA (`.dvb`) sau.

## Quy tắc làm việc
- Trả lời và giải thích bằng tiếng Việt.
- Khi sửa code, chỉ hiển thị Function/Sub đã sửa, không in cả file trừ khi được yêu cầu.
- Không tự ý refactor hay đổi format code không liên quan.
- Làm từng giai đoạn. Build và chờ người dùng test xong mới sang giai đoạn sau.
- Chỉ test trên bản sao của file Excel/CAD, không bao giờ trên file gốc đang dùng.
- Điều gì chưa kiểm chứng được thì nói rõ, không đoán.

## Công nghệ
- VB.NET WinForms, .NET Framework 4.8. Đây là exe độc lập, không phải phần của Support_tools.hta.
- Đề xuất: project kiểu SDK, gọi COM bằng late binding (`CreateObject`) để build được bằng `dotnet build` và không phụ thuộc phiên bản Office. Chỉ đặt `Option Strict Off` ở file làm việc với COM.
- Giao diện và thông báo: tiếng Việt. Thông báo trạng thái không kết thúc bằng dấu chấm.

## Cấu trúc đề xuất
```
VbaSync/
  CLAUDE.md
  docs/mockup/        Main.dc.html, Compare.dc.html, Main.png, Compare.png
  src/VbaSync/
    Forms/            MainForm, CompareForm
    Core/             Manifest, StatusDetector, DiffEngine, Backup
    Hosts/            IVbaHost, ExcelHost, CadHost
  test/samples/       bản sao file .xlsm / .dvb để thử
```

## Màn hình chính (đã chốt: phương án C "Hai phía", mockup `Main.dc.html`)
Kích thước mockup 1200×760. Link bên trong các file `.dc.html` còn trỏ tên cũ (`OptionC`, `CompareC`), bỏ qua. Mockup chỉ để tham khảo giao diện, dữ liệu trong đó là ví dụ.

Nền `#EEF1F0`, khung trắng bo góc. Từ trên xuống:
1. Tiêu đề `VbaSync`, phụ đề `Đồng bộ code VBA`, bên phải: `Excel` / `CAD` (nút đang chọn nền `#143D36`), `Cài đặt`.
2. Hai thẻ hai phía: trái `File VBA` (viền trên xanh lá `#1B7A4A` khi chọn Excel, xanh dương `#0B5CAD` khi chọn CAD), phải `Thư mục code` (viền trên cam `#9A4B00` ở cả hai chế độ; đã đổi so với mockup, mockup vẫn là xanh dương), mỗi thẻ có tên và đường dẫn. Thẻ trái có nút `Đổi ▾`, thẻ phải có `Mở` và `Đổi ▾`. Ở giữa, căn giữa hai thẻ: `Export →` (cam `#9A4B00`), `← Import (n)` (cùng màu thẻ File VBA: xanh lá khi Excel, xanh dương khi CAD).
3. Dải cảnh báo hồng khi có file xung đột, kèm `So sánh ngay`. Ẩn khi không có.
4. `Chọn file đã sửa`, `Chọn tất cả`, `Bỏ chọn`.
5. ListView: checkbox | Tên file | Loại | Trạng thái (nhãn màu) | Sửa lúc | Dòng.
5b. Hàng lọc dưới danh sách. Trái: `↻ Làm mới`, ô tìm tên file, `Xem khác biệt`. Phải: bốn nút lọc Tất cả / Đã sửa / Mới / Xung đột kèm số đếm (bấm để lọc, kết hợp với ô tìm; tick được giữ khi lọc và làm mới).
6. Dưới cùng: thông báo trạng thái, checkbox `Backup trước khi import` (mặc định bật), `Khôi phục backup`, `Xem log`.

Hành vi:
- `Đổi ▾` trên mỗi thẻ: danh sách gần đây (nhớ cặp file và thư mục code) và `Chọn file...` (thẻ Thư mục code của Sync: `Chọn thư mục...`; v7.42.4 đổi từ `Chọn khác...`). Mỗi mục có ✕ ở cuối dòng (v7.11, `Controls/RecentMenu.vb`): bấm ✕ chỉ quên mục khỏi danh sách (không xóa file thật), menu vẫn mở. Tab Sync và Compare có danh sách Gần đây riêng (Sync: `recent.json` + `recent_cad.json`; Compare: `recent_compare.json`, ghi mỗi khi chọn file ở A/B, kể cả file text; lần đầu chưa có file thì chép sẵn từ Sync một lần), xóa ở tab này không mất ở tab kia; xóa một file ở Sync bỏ khỏi cả hai danh sách Excel và CAD của Sync; xóa một thư mục code bỏ mọi cặp file + thư mục dùng thư mục đó khỏi danh sách của loại file đang chọn.
- `Mở` trên thẻ Thư mục code: mở thư mục bằng Explorer.
- Nhấp đúp vào dòng: mở cửa sổ so sánh.
- `Import` bị mờ khi chưa tick file nào. `Xem khác biệt` bị mờ khi file đang chọn là Không đổi (nhấp đúp cũng không mở).
- "File đang chọn" là dòng được bấm, khác với checkbox dùng cho Import.
- `Khôi phục backup`: cho chọn bản backup (ngày giờ), hỏi xác nhận trước khi ghi đè.
- `Xem log`: mở log.

Loại: Module (`.bas`), Class (`.cls`), UserForm (`.frm` + `.frx`), Document (`ThisWorkbook`, `Sheet`, `ThisDrawing`).

## Trạng thái file
So với hash lưu trong manifest lúc export/import gần nhất:

| File trong thư mục | Code trong Excel/CAD | Trạng thái | Màu |
|---|---|---|---|
| Không đổi | Không đổi | Không đổi | xám / trắng |
| Đổi | Không đổi | Đã sửa | vàng nghệ |
| Không đổi | Đổi | (không phát hiện, xem bên dưới) | |
| Đổi | Đổi, hai bên khác nhau | (không phát hiện, xem bên dưới) | |
| Chỉ có trong thư mục | không có | Mới | xanh lá |
| Có trong manifest, mất trong thư mục | | Đã xóa | xám |

- Giai đoạn 3 chỉ so thư mục với manifest. Không đọc code trong Excel/CAD để phát hiện thay đổi (hash vbaProject.bin đổi sau mỗi lần lưu nên báo sai), nên không có trạng thái "Cần export lại" và "Xung đột" chưa được phát hiện (nút lọc Xung đột luôn 0).
- `Chọn file đã sửa` chỉ chọn Đã sửa (không chọn Mới vì import file mới dễ lỗi, không chọn Xung đột).
- Component bị xóa trong thư mục: hiện dòng cảnh báo "Đã xóa", không tự xóa trong Excel/CAD.
- Chuẩn hóa xuống dòng và dòng trống thừa (đầu code `.frm`, cuối file) trước khi tính SHA256.

## Cửa sổ so sánh (mockup `Compare.dc.html`: kiểu Compare của Notepad++, phong cách C)
- Cửa sổ riêng, kích thước mockup 1280×760.
- Đầu cửa sổ: tên file, `‹ File trước`, vị trí (File n / tổng), `File sau ›` (chỉ duyệt các file khác Không đổi), `✕ Đóng`. Hai thẻ Cũ / Mới như màn hình chính, giữa là `← Import file này` và `Giữ bản trong file`. Hàng nút điều hướng có `⟳ Làm mới` (đọc lại hai bên).
- Trái: Cũ (code trong file Excel/CAD). Phải: Mới (file trong thư mục).
- Số dòng, cột icon, dòng trống màu xám để canh thẳng hàng, hai bên cuộn đồng bộ.
- Đã sửa: xanh dương `#CCE5FF`, icon ⇕, phần khác trong dòng tô `#8CC4F5`.
- Thêm: xanh lá `#D8FBD8`, icon ✚. Xóa: hồng `#FFD9D9`, icon ▬. Dòng đệm: `#E0E0E0`.
- Compare NavBar bên phải: bản đồ hai cột, bấm để tới đoạn khác biệt.
- Nút: `⏮ Đầu`, `▲ Trước`, `▼ Sau`, `⏭ Cuối` (chuyển giữa các đoạn khác biệt, có cuộn tới đoạn đó), vị trí đoạn (n / tổng), `Ẩn dòng giống nhau`.
- `Giữ bản trong file` (bỏ tick file này), `← Import file này` (tick chọn, chưa import ngay).
- Thanh dưới: số dòng sửa/thêm/xóa, kiểu xuống dòng, encoding.
- Dòng Di chuyển (v7.6): đoạn từ 3 dòng có nội dung liên tiếp bị xóa ở một chỗ và thêm ở chỗ khác (`RowKind.Moved`, vàng, icon ⇄, hai bên) thay cho Xóa + Thêm; tính là đoạn khác biệt (NavBar, ▲ ▼), thanh dưới có `Di chuyển: n dòng`. Nếu khớp thẳng không thấy thì thử trượt ranh giới đoạn xóa/thêm (End Sub, dòng trống) rồi so lại. Hạn chế: ranh giới đoạn có thể bị xoay (ví dụ hiện `End Sub` + dòng trống + `Sub Gamma`...), đoạn bị sửa đồng thời khi di chuyển không nhận.
- Thanh `Find` (v7.7, Ctrl+F): 1 hàng dọc theo cạnh dưới khung code (tiêu đề `Find` cả Việt lẫn Nhật), thứ tự: ô Text (ComboBox có lịch sử), `n / tổng`, ▲ ▼, checkbox `Từ nguyên vẹn` / `Phân biệt hoa thường` / `Vòng lại` (mặc định tắt), ô chọn bên Cả hai / Cũ / Mới, ✕ đỏ canh phải; chỉ ✕ mới tắt (Esc vẫn đóng cả cửa sổ như cũ). Kết quả hiện tại tô cam, các kết quả khác vàng nhạt; mỗi kết quả cũng có vạch vàng/cam trên Compare NavBar ở cột của bên đang chọn. Enter / Shift+Enter, ▲ ▼ chuyển kết quả. Lịch sử (tối đa 20, mới nhất trên cùng) chỉ nhớ trong cửa sổ Compare đang mở. Tìm trong chữ đang hiển thị (tab = 4 khoảng trắng), chỉ các hàng đang hiện (tính cả chế độ `Ẩn dòng giống nhau`).
- `Xuất HTML` (v7.9, thống nhất v7.9.1): trong cửa sổ so sánh chỉ xuất file đang xem. Ở màn hình chính, danh sách chỉ chọn từng dòng (không Ctrl/Shift + click). Tab Sync (v7.19): nút `Xuất HTML (n)` xuất các dòng đã tích checkbox (cùng dấu tick với Import, bỏ qua dòng Không đổi, n chỉ đếm dòng xuất được) thành một báo cáo có mục lục; n = 0 thì nút mờ. Tab Compare: xuất dòng đang chọn (một component, bỏ qua dòng Giống). Tab Sync lấy "Cũ" từ bản lưu `.vbasync_base` (chưa có thì báo, không mở Excel), "Mới" từ file trong thư mục code, mỗi component ghi `LastWriteTime` của file Mới cạnh tiêu đề. Logic ở `ReportFactory` (`Forms/ReportSaver.vb`). `Core/ReportBuilder.vb` tạo một file HTML tự chứa, luôn nền trắng (`color-scheme: light`) bất kể tone ứng dụng, style tối giản, hai khung Cũ | Mới mỗi khung 50% chiều rộng trình duyệt (thanh cuộn ngang riêng, cuộn đồng bộ), ký hiệu ≠ + − ⇄ là SVG nét đậm chèn sẵn (không cần script), cỡ chữ mặc định 13.3px, Ctrl + cuộn chuột / nút A− A+ ↺ để zoom. Tiêu đề + dòng tóm tắt của component được ghim (sticky) trên cùng khi cuộn, component sau thay component trước; cụm điều khiển canh phải tiêu đề: checkbox, rồi ⏮ ▲ ▼ ⏭ và vị trí `n / tổng` (cập nhật khi cuộn) nhảy giữa các đoạn khác biệt, đoạn đang xem có vạch đen ở mép trái hai khung, mỗi component có Compare NavBar riêng ở bên phải khung code (ghim theo khi cuộn, bản đồ hai cột Cũ/Mới, bấm hoặc kéo để nhảy); cột số dòng và icon không bị bôi chọn khi copy. Mỗi component có dòng tóm tắt ký hiệu màu (chỉ loại có dòng) và checkbox `Ẩn dòng giống nhau` riêng (mặc định bật: giữ 3 dòng giống nhau quanh mỗi đoạn khác biệt, phần còn lại thay bằng `< ... n dòng giống nhau ... >`; bỏ tick thì hiện đủ mọi dòng; không có script thì hiện đủ mọi dòng). Thẻ File có `LastWriteTime:  yyyy/MM/dd HH:mm:ss` (giữ tiếng Anh ở cả Việt lẫn Nhật). Lưu bằng `ReportSaver` (SaveFileDialog, mặc định Desktop, tên `Compare_tênfile_yyyyMMdd_HHmmss.html`, UTF-8 BOM); không tự mở. Cửa sổ so sánh dùng các ô Bỏ qua đang chọn, tab Compare dùng các ô Bỏ qua đã lưu trong settings.
- Hàng `Bỏ qua` (v7.5): ba ô `Khoảng trắng đầu/cuối`, `Hoa thường`, `Dòng trống` (kèm `Ẩn dòng giống nhau`), nhớ trong `settings.json` (`IgnoreSpace/IgnoreCase/IgnoreBlank`). `DiffEngine.Compare(old, new, DiffOptions)` so theo khóa đã chuẩn hóa nhưng vẫn hiện chữ gốc; dòng chỉ khác do tùy chọn hiện bình thường, không tô màu, không tính là đoạn khác biệt. Chỉ ảnh hưởng khung chi tiết, danh sách ở Compare hai file vẫn so nghiêm ngặt.
- Thuật toán diff: dùng thư viện DiffPlex 1.9.0 (đã được người dùng đồng ý). Có `nuget.config` ở thư mục gốc trỏ tới nuget.org vì máy chỉ có nguồn offline.
- Nút `← Import file này` cùng màu thẻ File VBA (xanh lá khi Excel), thẻ Mới viền cam, giống màn hình chính. Code "Cũ" lấy từ bản lưu `.vbasync_base\` trong thư mục code (ghi lúc export, cập nhật lúc import, nằm trong backup) nên không mở Excel và không hỏi mật khẩu. Nút `Làm mới` mới đọc trực tiếp từ file VBA. Chưa có bản lưu thì lần mở đầu tiên đọc trực tiếp rồi lưu lại. Hạn chế: sửa code trực tiếp trong Excel sau lần export cuối sẽ không hiện ở Compare cho tới khi bấm `Làm mới`.

## Export
1. Kiểm tra trước: đã bật *Trust access to the VBA project object model*, project không khóa mật khẩu, file không bị người khác mở.
2. Mở file với macro và event bị tắt (`AutomationSecurity = 3`, `EnableEvents = False`).
3. Export từng `VBComponent`. Giữ CP932 và CRLF.
4. Nếu file trong thư mục đang là Đã sửa hoặc Xung đột, hỏi xác nhận trước khi ghi đè.
5. Ghi manifest (JSON) trong thư mục code.
6. Đóng và giải phóng COM, không để sót `EXCEL.EXE`. Không đóng Excel do người dùng tự mở.

## Import
1. Backup file (kèm ngày giờ).
2. Làm trên bản tạm. Tất cả thành công mới ghi đè file gốc.
3. Module, Class, UserForm: đổi tên và xóa component cũ rồi import (tránh sinh `Module11`).
4. Document module: không xóa/import. Thay nội dung bằng `DeleteLines` + `AddFromString`, bỏ phần header của `.cls`.
5. File Xung đột: hỏi xác nhận.
6. File trong thư mục có thể là CP932 hoặc UTF-8 (tự nhận biết); khi import đổi sang CP932 + CRLF. Cảnh báo ký tự không lưu được trong CP932 (ví dụ tiếng Việt có dấu), ký tự đó thành `?`.
6b. Trước Export/Import kiểm tra Reference MISSING (`VbeCompiler.MissingReferences`), có thì hỏi Tiếp tục/Hủy. Sau khi import xong và trước khi lưu, compile bằng lệnh Debug > Compile của VBA IDE (ID 578); lỗi compile hiện trong hộp thoại của IDE nên luồng nền đọc rồi đóng hộp thoại đó. Compile lỗi thì vẫn lưu, báo lỗi và vị trí trên VbaSync. Đã kiểm chứng trên Excel; CAD chưa kiểm chứng (không tìm thấy lệnh thì bỏ qua, ghi "Chưa compile được").
7. Lưu, cập nhật manifest, ghi log. Backup gồm file Excel và manifest; `Khôi phục backup` ghi đè cả hai và backup trạng thái hiện tại trước. Chưa kiểm tra compile VBA sau import.

## Chế độ Sync (gộp Excel và CAD, v7.1)
- Đầu cửa sổ có công tắc chuyển tab `Sync` | `Compare` (v7.12, `Controls/SegmentedTabs.vb`): một khay trắng viền xám cao 34px (bằng nút Cài đặt), hai ô rộng bằng nhau 120px, ô đang chọn nền xanh lá đậm chữ trắng đậm; mờ khi đang bận. Không còn nút `Excel` / `CAD`. Loại Excel hay CAD tự suy ra từ đuôi file đang chọn (`.dvb` là CAD): màu thẻ File VBA (xanh lá / xanh dương), màu nút Import và host đổi theo. Chưa chọn file thì hai thẻ màu xám, Export và Import mờ.
- Nhớ file trên thẻ (v7.14): `settings.json` lưu `SyncFile`/`SyncDir` (mỗi lần `ApplyPaths`) và `CompareFileA`/`CompareFileB` (mỗi lần chọn, đổi bên). Mở tool thì nạp lại đúng các file đó; file đã mất thì thẻ hiện "Chưa chọn file" (File A/B không còn so sánh được với nhau thì bỏ File B). Lần đầu sau khi nâng cấp (`SyncSaved` = False) Sync vẫn lấy file gần nhất trong danh sách gần đây như trước. Tham số dòng lệnh (tự khởi động lại) được ưu tiên hơn.
- Phím F5: ở tab Sync là `Làm mới`, ở tab Compare là `So sánh (F5)` (so sánh lại hai file đang chọn; không làm gì nếu chưa đủ hai file hoặc đang bận).
- Danh sách gần đây vẫn lưu ở hai file (`recent.json`, `recent_cad.json`) nhưng menu `Đổi ▾` hiện gộp, có nhãn `[Excel]` / `[CAD]`, danh sách ghi gần nhất nằm trên. Khi mở app: nạp file gần nhất của danh sách ghi mới nhất. Khởi động lại sau khi đổi tone/ngôn ngữ truyền `"file" "thư mục code"` qua dòng lệnh (thay cho `/cad`).

## Chế độ Compare (so sánh hai file VBA, v7.3)
- Nút `Compare` ở đầu cửa sổ chuyển sang màn hình `ComparePanel`: hai thẻ File A (Cũ) và File B (Mới) cùng loại (Excel với Excel, CAD với CAD; chọn khác loại thì báo lỗi), nút `So sánh` và `Đổi bên`, danh sách component với kết quả Khác nhau / Giống / Chỉ có ở A / Chỉ có ở B và số dòng hai bên, nút lọc, ô tìm, `Xem khác biệt` (nhấp đúp cũng mở). Hai tab độc lập, không tự chép file giữa Sync và Compare.
- File text (v7.10): tab Compare còn nhận các file text `.txt .csv .bas .cls .frm .lsp .scr .dcl .dxf .vbs .hta .json .xml .ini .md .log .sql .bat .ps1` (bảng đuôi và tên loại ở `CompareService.TextTypes`, thêm đuôi mới chỉ cần thêm vào bảng đó); hai file phải cùng đuôi (không trộn với `.xlsm/.xlam/.dvb`). `CompareService.RunText` đọc thẳng nội dung (`Normalizer.ReadNormalized`, không mở Excel/CAD), kết quả là 1 dòng (tên chung, hoặc `A ⇄ B` nếu khác tên), thẻ file text viền xám đậm.
- Kéo thả (v7.10): thả file từ Explorer vào thẻ (`CardPanel.FilesDropped`, viền đậm khi rê vào, thả ở đâu trong thẻ cũng được). Compare: thẻ A/B nhận 1 file (kiểm tra cùng loại như khi chọn); Sync: thẻ File VBA nhận 1 file `.xlsm/.xlam/.dvb`, thẻ Thư mục code nhận 1 thư mục. Thả nhiều mục thì báo lỗi. Thẻ chưa chọn hiện gợi ý "Kéo thả ... vào đây hoặc bấm Đổi".
- `CompareService` export từng file ra thư mục tạm (dùng lại ExcelHost/CadHost, hỏi mật khẩu riêng cho từng file), đọc và chuẩn hóa nội dung rồi xóa thư mục tạm; không ghi gì vào hai file, không ghi manifest hay backup.
- Chi tiết mở bằng `CompareForm` ở chế độ hai file (constructor riêng): nhãn A/B, không có nút Import/Giữ bản trong file và Làm mới. Hạn chế: nội dung đọc một lần lúc bấm `So sánh`; muốn đọc lại thì bấm `So sánh` lần nữa.

## CAD (.dvb): BricsCAD (đã kiểm chứng trên BricsCAD Platinum 21.1, VBA 32-bit)
- `CadHost` nối BricsCAD đang chạy qua COM `BricscadApp.AcadApplication` (GetActiveObject, không tự mở BricsCAD). Tìm project theo `FileName`; project `default` không có file nên bỏ qua. File `.dvb` chưa nạp thì tool tự `LoadDVB` rồi `UnloadDVB` sau khi xong.
- Export: giống Excel (CP932, CRLF, `.frm` + `.frx`, `ThisDrawing` là Document).
- Import: sửa trực tiếp project trong BricsCAD (không có bản sao tạm). Từ chối chạy nếu project có thay đổi chưa lưu. Lỗi giữa chừng thì hoàn nguyên file đang xử lý và báo code trong BricsCAD có thể đã sửa một phần nhưng chưa lưu. Lưu bằng lệnh Save của VBE (`CommandBars.FindControl(Missing, 3)`, caption `&Save <tên project>` phải khớp tên project, đợi `Saved = True` tối đa 20 giây); `VBProject` không có `.Save`.
- Khôi phục backup: gỡ project (`UnloadDVB`), ghi đè file, nạp lại (`LoadDVB`).
- Project khóa mật khẩu của CAD: chưa hỗ trợ (báo lỗi). Mỗi chế độ có danh sách gần đây riêng (`recent_cad.json`).
- Chưa kiểm chứng: compile VBA sau import, file `.dvb` ở chế độ chỉ đọc, nhiều project cùng tên.
## Cài đặt (mockup `Settings1.dc.html`, nút `Cài đặt` ở màn hình chính)
- Lưu ở `%APPDATA%\VbaSync\settings.json` (`AppSettings`), hộp thoại `Setting` 860×600, tab dọc bên trái (mockup `Settings3.html` kiểu C), mở mặc định ở tab `Chung`: Tone màu (Sáng/Tối, icon), Ngôn ngữ (cờ Việt/Nhật), số bản backup giữ lại (1–50, mặc định 10), `Lịch sử file gần đây (tối đa)` (v7.15, `RecentKeep`, 1–50, mặc định 10, áp dụng cho mọi danh sách Gần đây; giảm số thì cắt mục cũ nhất khi mở lại hoặc khi thêm mục mới). Tab thứ hai: `Giao diện code` (v7.16, trước là `Màu code`; cột tab rộng 150px, hộp thoại 888×600). Nút `Cài đặt` ở màn hình chính là icon bánh răng.
- Tone Sáng/Tối (`Palette` chọn bảng màu lúc khởi động, mockup `Dark_*.html`): đổi tone hoặc ngôn ngữ thì sau khi Lưu, app hỏi và tự khởi động lại (truyền `/cad` để mở lại đúng chế độ). Tone Tối dùng bộ màu code riêng (`DarkStyles`, mặc định kiểu VS Code Dark); thanh tiêu đề và thanh cuộn tối nhờ DWM và `DarkMode_Explorer` (tùy phiên bản Windows, chưa kiểm chứng trên máy khác).
- Ngôn ngữ Nhật (`Core/Loc.vb`): mã nguồn vẫn viết tiếng Việt, chuỗi được dịch ở nơi hiển thị bằng `Loc.T` (bảng dịch trong `Loc.Load`, khóa là câu tiếng Việt, `{0}` là phần thay đổi; dịch từng dòng, rồi từng đoạn ` · `, rồi từng câu). `Loc.Apply(form)` dịch Label/CheckBox/nút/tiêu đề cột; nút, thẻ, ô chọn tự dịch khi vẽ. Chuỗi mới thêm vào code phải thêm vào bảng, chưa có thì hiện tiếng Việt. Font Nhật: Yu Gothic UI. Ngôn ngữ chốt lúc khởi động. Log và nội dung lỗi do Windows/Excel/BricsCAD trả về giữ nguyên. Bản dịch do Claude soạn, chưa được người Nhật kiểm tra.
- `Giao diện code`: màu chữ, màu nền, in đậm/nghiêng cho Văn bản thường, Từ khóa, Chú thích, Chuỗi, Số, Chỉ thị, và Nền khung code; font (mặc định Consolas) và cỡ chữ; khung xem trước. Màu nền các dòng khác biệt (sửa/thêm/xóa/đệm) cố định, không chỉnh.
- Cửa sổ Compare tô màu cú pháp VBA bằng `VbaHighlighter` (từng dòng, không giữ trạng thái). Cài đặt có hiệu lực ở cửa sổ Compare mở sau khi lưu.
- Chưa kiểm chứng: font tỉ lệ (không monospace) kết hợp in đậm/nghiêng có thể lệch bôi chọn, hiệu năng tô màu với file rất lớn.

## Chưa quyết định (hỏi người dùng trước khi làm phần liên quan)
- (đã chốt) Backup: thư mục con `.vbasync_backup\yyyyMMdd_HHmmss\` trong thư mục code; số bản giữ lại mặc định 10, sau này chỉnh được ở `Cài đặt`.
- Tên file manifest (giai đoạn 2).
- Nơi lưu danh sách gần đây và log (giai đoạn 1–2).
- Nội dung màn hình `Cài đặt`.
- Ứng dụng CAD có phải BricsCAD không (giai đoạn 6).

## Đánh số phiên bản (SemVer MAJOR.MINOR.PATCH)
- Từ khi đặt lại về **1.0.0**, đánh số theo SemVer; các ghi chú `v7.x` bên dưới là lịch sử theo cách đánh số cũ.
- MAJOR: thay đổi lớn hoặc phá vỡ tương thích ngược (đặt MINOR và PATCH về 0).
- MINOR: thêm tính năng hoặc cải tiến vẫn tương thích (đặt PATCH về 0).
- PATCH: sửa lỗi nhỏ hoặc chỉnh sửa không đổi tính năng.
- Mỗi lần ra phiên bản: sửa `<Version>` trong `VbaSync.vbproj`, thêm ghi chú vào đây và `docs/CHECKLIST_TEST.md`, báo kèm Summary gợi ý.

## Git
- `VbaSync` nằm trong thư mục `GitHub\FEV`. Kiểm tra `git status` trước, nếu đã thuộc repo thì không chạy `git init`.
- Không commit file trong `test/samples/`.

## Giai đoạn
| # | Nội dung | Xong khi |
|---|---|---|
| 1 | Project và màn hình chính (dữ liệu giả) | Build được, giao diện giống mockup |
| 2 | Export `.xlsm` / `.xlam` | Đủ mọi loại component, chữ Nhật không vỡ, không sót `EXCEL.EXE` |
| 3 | Manifest và trạng thái | Đúng mọi trường hợp trong bảng trạng thái |
| 4 | Import, backup, khôi phục | Export → import → export cho kết quả giống nhau, VBA compile được |
| 5 | Cửa sổ so sánh | Đúng thêm/sửa/xóa, NavBar và các nút hoạt động |
| 6 | CAD `.dvb` | Theo kết quả kiểm chứng |

Sau này (chưa làm): nhiều file cùng lúc, kiểm tra References bị thiếu, commit Git.

- v7.25 màu trạng thái: Đã sửa hổ phách (v7.26: #A86200 trên #FFE9B8, tone Tối #FFB224 trên #4F3A0C), Mới xanh lá (#14653C trên #DDF3E6), Xung đột giữ đỏ; tab Compare: cột "Trạng thái" (trước là Kết quả), Khác nhau vàng nghệ, Chỉ có ở A xanh lá, Chỉ có ở B xanh dương.

- v7.27 kéo thả: thả vào bất cứ đâu trong cửa sổ (viền xanh 3px + nhãn gợi ý khi rê file vào). Sync: 1 file .xlsm/.xlam/.dvb vào thẻ File VBA, thư mục code tự là `src\<tên file>` cạnh file (hoặc cặp đã nhớ). Compare: thả 2 file thì LastWriteTime cũ hơn vào A, mới hơn vào B; thả 1 file thì vào A nếu trống, rồi B (cả hai đã có thì thay B); thả đúng thẻ nào thì vào thẻ đó. Thẻ có dòng `LastWriteTime:  yyyy/MM/dd HH:mm:ss` (`CardPanel.Stamp`, cao 100px). `Chọn thư mục...` của thẻ Thư mục code dùng hộp thoại Select Folder kiểu Explorer (`Controls/FolderPicker.vb`, COM IFileOpenDialog, lỗi thì dùng FolderBrowserDialog).

- v7.28 nút Xóa chọn (thùng rác, `_btnClean`, Segoe MDL2 U+E74D) đứng trước nút Cài đặt: Sync bỏ file + thư mục code (danh sách trống, lưu trạng thái chưa chọn); Compare bỏ File A/B và kết quả; không đụng file trên đĩa, danh sách Gần đây giữ nguyên; mờ khi tab hiện tại chưa có gì chọn hoặc đang bận. Hai tab độc lập hoàn toàn (v7.29): chọn bằng Đổi hoặc thả file chỉ đổ vào thẻ của tab đang mở; vào tab Compare không còn tự lấy file từ Sync.

- v7.30 phiên bản trong Cài đặt: cuối cột tab hiện `VbaSync / Phiên bản x.y / Build yyyy/MM/dd`. Số phiên bản khai báo một chỗ: thẻ `<Version>` trong `VbaSync.vbproj` (đọc bằng `Core/AppInfo.vb`); mỗi lần ra phiên bản mới phải sửa số này. Ngày build lấy từ ngày ghi của file .exe.

- v7.31 nhớ cửa sổ: `settings.json` lưu `MainBounds/MainMaximized` và `CompareBounds/CompareMaximized` (dạng `x,y,w,h`, ghi khi đóng cửa sổ, `Core/WindowMemory.vb`). Mở lại đúng chỗ và kích thước, phóng to thì phóng to lại; vị trí không còn nằm trong màn hình nào thì đưa vào giữa màn hình gần nhất; kích thước không nhỏ hơn MinimumSize. Cửa sổ Compare chưa nhớ gì thì căn giữa cửa sổ chính như cũ.

- v7.32 Compare thư mục: thẻ A/B nhận file hoặc thư mục (kéo thả, `Đổi ▾` > `Chọn thư mục...` dùng `FolderPicker`); hai thẻ phải cùng loại (file với thư mục thì báo lỗi), thả 2 thư mục thì cũ vào A, mới vào B theo LastWriteTime. `CompareService.RunFolders` so theo tên file, chỉ file text cấp trên cùng (bảng `TextTypes`), bỏ thư mục bắt đầu bằng dấu chấm (`.vbasync_base`, `.vbasync_backup`) và `.frx`; có thư mục con chứa file thì thẻ hiện dòng đỏ `⚠ Có thư mục con chứa file...` (`CardPanel.Warning`, thẻ cao 106px). Thẻ thư mục hiện `LastWriteTime` kèm số file so sánh được. Bảng Compare có cột `Chọn` (dòng Giống không tick được) và nút `Chọn file khác nhau` (chỉ Khác nhau) / `Chọn tất cả` (mọi dòng khác Giống) / `Bỏ chọn` (theo bộ lọc và ô tìm); `Xuất HTML (n)` xuất các dòng đã tick (`CompareItem.Checked`) thay cho dòng đang chọn.

- v7.33 Build Release một file: `build_release.bat` build Release vào `release\VbaSync.exe` (bỏ `.pdb`, `DiffPlex.dll` và `.config`). `DiffPlex.dll` được nhúng làm EmbeddedResource (target `EmbedDiffPlex` trong `VbaSync.vbproj`), `Program.vb` nạp lại bằng `AssemblyResolve` (đăng ký trước `RunApp`). Đã thử: chép riêng exe vào thư mục trống, chạy được và DiffPlex nạp từ bộ nhớ. Chưa thử trên máy sạch thật (thiếu .NET Framework 4.8 thì không chạy được).

- v7.34 tab Compare: cột đầu của danh sách hiện `Tên file` khi so sánh thư mục hoặc file text, `Tên component` khi so sánh file Excel/CAD. Màu viền thẻ theo loại: thư mục cam (`Palette.Orange`), Excel xanh lá, CAD xanh dương, file text tím nhạt (`Palette.Violet`: `#9B86D6` Sáng, `#B7A6EA` Tối), chưa chọn xám nhạt.

- v7.35: phím Space ở danh sách tab Sync và Compare tick/bỏ tick dòng đang chọn từ bất kỳ cột nào (Compare: dòng Giống không tick được). Rà soát bản dịch Nhật ("Chọn" dùng 「」 thay cho ［］ khi nhắc tên nút, thêm nhãn "Lịch sử file gần đây"). Checklist kiểm tra (đã tự test và việc người dùng cần làm tay): `docs/CHECKLIST_TEST.md`.

- v7.36: caption hai tab đổi thành `SYNC MODE` / `COMPARE MODE` (mỗi ô rộng 165px, `Controls/SegmentedTabs.vb` nhận độ rộng ô qua tham số); trạng thái của dòng không đổi ở tab Compare đổi từ `Giống` thành `Giống nhau`.

- v7.37 Gần đây theo cặp (thay cho các mô tả cũ về Gần đây ở trên): mỗi mục là một cặp, bấm là nạp cả hai thẻ, ✕ xóa nguyên cặp, nhãn loại có màu (Excel xanh lá, CAD xanh dương, Text tím `Palette.VioletText`, Thư mục cam; vẽ đè bằng sự kiện `RenderItemText` trong `RecentMenu`). Sync: ghi cặp (file VBA + thư mục code) ngay khi bấm Export/Import (sau các hộp thoại xác nhận), thả hoặc chọn file thì thẻ phải nạp thư mục đã nhớ của file đó, chưa có cặp thì để trống, không còn tự tạo `src\<tên file>`; nút `Mặc định` trong menu Đổi của thẻ Thư mục code (mờ khi chưa chọn file) mới điền `src\<tên file>` cạnh file. Compare: ghi cặp A ⇄ B (`recent_compare.json`: File = A, Dir = B, `RecentList.AddPair/RemovePair`) khi bấm So sánh, không ghi khi mới chọn file; mục lẻ của bản cũ bị bỏ khi mở, không còn chép sẵn từ Sync.

- v7.38 menu chuột phải ở dòng danh sách (`Core/ShellActions.vb`: `OpenFile`/`RevealFile`/`CopyPath`, trả về thông báo lỗi hoặc Nothing). Sync: chuột phải chọn dòng rồi hiện `Mở file` (Enter), `Mở thư mục chứa file`, `Sao chép đường dẫn` (Ctrl+C) cho file trong thư mục code; Enter/Ctrl+C hoạt động khi danh sách có focus; dòng Đã xóa thì Mở file mờ. Đã bỏ nút `Mở` ở thẻ Thư mục code (mở thư mục bằng cách chuột phải). Compare: thư mục và file text có mục A/B cho Mở file, Mở thư mục chứa file, Sao chép đường dẫn (bên không có file thì mờ); Excel/CAD chỉ có Mở thư mục chứa file và Sao chép đường dẫn A/B (không có Mở file).

- v7.39 summary.txt trong mỗi bản backup (`Core/BackupSummary.vb`): tool ghi lúc backup (thời điểm, lý do Import hoặc Backup an toàn trước khi Khôi phục, file VBA + KB, thư mục code, phiên bản tool, máy / người dùng, Ghi chú, danh sách file import kèm loại và trạng thái; bản an toàn có thêm `Khôi phục từ`), rồi thêm dòng `Kết quả` khi import xong (Thành công kèm compile OK / compile có lỗi / chưa compile được; Lỗi: ...; Hủy giữa chừng). Luôn viết tiếng Việt, UTF-8 BOM, không chép nội dung code, không ghi số dòng. Hộp thoại Xác nhận import (khi tick Backup) có ô `Ghi chú cho bản backup (tùy chọn)` (`MessageDialog.ShowWithNote`, tối đa 200 ký tự, Enter trong ô không chốt hộp thoại). Hộp thoại Khôi phục 760×380 (v7.39.1): cột Thời điểm / Lý do (Import, An toàn) / Ghi chú-Nội dung / Kết quả / Kích thước, nút `Xem Summary` góc dưới trái mở summary.txt của dòng đang chọn bằng ứng dụng mặc định (mờ với bản cũ chưa có summary), không còn khung chi tiết; bản backup cũ chưa có summary.txt vẫn khôi phục, cột mới để trống. Bản backup an toàn tự ghi ghi chú `Trước khi khôi phục bản HH:mm`. Hiện chưa có: summary của backup khi Export (Export không backup), sửa summary sau khi tạo.

- v7.40 tinh chỉnh tone Tối theo báo cáo rà soát tương phản: nền nút đặc có chữ trắng dùng `Palette.BtnGreen/BtnBlue/BtnOrange` (Tối: #1A7F4F / #2B6CB8 / #B45309, chữ trắng ≥ 4.5:1; `Palette.Green/Blue/Orange` vẫn dùng cho chữ và viền thẻ), `Line` #3E4C4F, `BtnBorder` #5A6A6D, `RowCurrent` và `ListSelect` #2B4A50, `DisabledFore` #7A878B. Tìm (Ctrl+F) tone Tối: kết quả thường nền #4E4510, kết quả hiện tại nền #5F3A00 kèm viền cam 2px (`DiffColors.HitCurBorder`) để màu chữ code vẫn đọc được. Ô Ghi chú của hộp thoại Xác nhận import tự vẽ khung viền bằng `BtnBorder` (nền `Palette.Bg` ở tone Tối). Checkbox giữ ô xanh dương mặc định của Windows (đã chốt, không vẽ lại). Tab Giao diện code: danh sách Bộ màu có sẵn theo tone (`AppSettings.PresetNames`): Sáng có Giống VBA Editor (mặc định) và GitHub Light, Tối có Giống VS Code (mặc định) và GitHub Dark (`PresetStyle`, `ApplyPreset`, `CurrentPresetName`; chỉnh tay thì ô hiện Tùy chỉnh). Mã màu GitHub ghi theo hiểu biết, chưa đối chiếu với file theme gốc.

- v7.41 Bộ màu có sẵn (tab Giao diện code) có 4 bộ mỗi tone theo thứ tự: Sáng `VS Code Light`, `GitHub Light`, `Xcode Light`, `Solarized Light`; Tối `VS Code Dark`, `GitHub Dark`, `Night Owl`, `Ayu Mirage` (bảng `PresetColors` trong `AppSettings.vb`; thay cho mô tả danh sách 2 bộ ở v7.40). VS Code là bộ mặc định (`DefaultStyle`) nên `Khôi phục mặc định` đưa Tối về VS Code Dark và Sáng về VS Code Light. Mã màu các bộ ghi theo hiểu biết, chưa đối chiếu với file theme gốc.

- v7.42 dọn file thừa, nút xanh lá, bố cục Giao diện code, Xuất/Nhập bộ màu, cài đặt mới:
  - Export (Sync): sau khi đọc xong project VBA, nếu thư mục code còn `.bas/.cls/.frm` ở cấp trên cùng mà project không có (`ExportService.FindStale`), hiện hộp thoại `StaleFilesDialog`: nhóm "đã export trước đây" (có trong manifest cũ) tick sẵn, nhóm "chưa từng export" (có thể file mới tạo để Import) không tick; `.frx` đi kèm `.frm` thừa được xóa theo. Nút `Export (Xóa file)` (xanh lá, mờ khi không tick gì), `Export (Không xóa file)` (vàng, `ButtonKind.Amber`), `Hủy`. File xóa luôn vào Thùng rác (`ExportService.DeleteStale`). Không bao giờ đụng `.vbasync_backup`, `.vbasync_base`, manifest và file không phải `.bas .cls .frm .frx`. `.frx` lẻ không có `.frm` thừa không xét. Không có file thừa thì Export như cũ, không hỏi.
  - Nút chính trong hộp thoại (`MessageDialog`, `PasswordForm`) đổi từ xanh dương sang xanh lá (`ButtonKind.Green`).
  - Giao diện code: hàng trên cùng gồm Bộ màu có sẵn, Font chữ code, Cỡ chữ; nét gạch mờ rồi phần tùy chỉnh theo thành phần. Cài đặt cao 660 (trước 600).
  - Xuất/Nhập bộ màu (`Core/ThemeLibrary.vb`): nút `Xuất...` `Nhập...` góc dưới bên trái khung nội dung. File JSON `{Format:"VbaSyncTheme", Version, Name, Tone, Font, FontSize, Styles}`; Xuất ghi bộ màu của tone đang chọn (tên bộ màu = tên file). Nhập kiểm tra định dạng, thiếu thành phần, mã màu `#RRGGBB`; lưu bản sao vào `%APPDATA%\VbaSync\themes\` và hiện ở mục "Bộ màu của tôi" trong ô Bộ màu có sẵn (có ✕ để xóa); tên trùng thì thêm " (2)". Nhập file khác tone: hỏi, chỉ lưu vào danh sách của tone đó. Ô tick "Áp cả font và cỡ chữ" mặc định tắt.
  - Tab Chung có thêm `Giữ log (ngày)` (mặc định 30, 1–365, `AppData.PurgeLog` chạy khi mở tool), nút `Mở thư mục log`, `Số dòng giống nhau quanh mỗi đoạn khác biệt khi ẩn` (mặc định 3, 0–20, `AppSettings.ContextLines`). Thay đổi hành vi: `Ẩn dòng giống nhau` ở cửa sổ so sánh trước đây ẩn hết dòng giống nhau (0 dòng quanh), nay giữ 3 dòng như báo cáo HTML; đặt 0 để về như cũ.

- v7.42.1 đặt tên bộ màu khi Xuất: bấm `Xuất...` hiện `Forms/NameDialog.vb` (ô nhập sẵn tên bộ màu đang dùng, để trống nếu là Tùy chỉnh; bắt buộc nhập, tối đa 60 ký tự, bỏ khoảng trắng đầu/cuối; Enter = tiếp tục, Esc = hủy) rồi mới hiện hộp thoại Lưu file (tên file gợi ý = tên bộ màu, ký tự không hợp lệ thay bằng `_`). Tên được ghi vào trường `Name` của file, không còn lấy theo tên file.

- v7.42.2 sửa lỗi hộp chọn màu (và mọi menu mở từ `DropBox`) hiện hai lần: `DropBox.OnMouseUp` gọi `OnClick` thủ công trong khi `Control` đã tự phát Click khi nhả chuột nên Click chạy 2 lần. Đã bỏ lời gọi thủ công (phím Space/Enter vẫn gọi `OnClick` ở `OnKeyUp`).

- v7.42.3 nút đang chọn ở Cài đặt > Chung (Tone, Ngôn ngữ, `IconToggle`): nền xanh nhạt (`Palette.BadgeGreenBack`) và viền đậm 3px (Sáng `Palette.Dark`, Tối `Palette.BadgeGreenFore`); bỏ quầng sáng `SelGlow`. Nút chưa chọn giữ viền 2px.

- v7.42.4 menu Đổi ▾: mục Chọn khác... đổi thành Chọn file... ở các thẻ chọn file (Sync thẻ File VBA, Compare thẻ A/B); thẻ Thư mục code của Sync đổi thành Chọn thư mục... (vì mục này chọn thư mục). RecentMenu.Populate có tham số otherCaption.

- v7.42.5 nút chuyển MODE (SegmentedTabs) đổi sang dạng viên thuốc: viền màu nhấn 2px bao cả cụm (Sáng Palette.Green, Tối Palette.BadgeGreenFore), ô đang chọn tô đặc (Sáng Palette.Dark, Tối Palette.BtnGreen) chữ trắng đậm, ô còn lại chữ màu nhấn, rê chuột nền xanh nhạt; không có icon, caption vẫn SYNC MODE / COMPARE MODE. Thay cho mô tả khay trắng viền xám ở v7.12.

- v7.42.6 nút Đặt lại thành phần này (Giao diện code) đặt lại cả Màu chữ, Màu nền, In đậm, In nghiêng của thành phần đang chọn về **bộ màu đã chọn gần nhất** (có sẵn hoặc của tôi, SettingsForm._baseStyles theo tone, chụp lúc mở nếu màu đang khớp một bộ, và mỗi lần áp/nhập bộ màu); chưa có bộ gốc (đang Tùy chỉnh từ lúc mở) hoặc sau Khôi phục mặc định thì về mặc định VS Code của tone. Bộ gốc chỉ nhớ trong lần mở Cài đặt, không lưu vào settings.

- v7.42.19 giờ luôn hiện đủ `HH:mm:ss`: Làm mới (F5/nút) ở Sync báo `Đã làm mới danh sách lúc HH:mm:ss`; Làm mới trong cửa sổ so sánh chi tiết báo `Đã làm mới lúc HH:mm:ss` (lần đọc đầu khi mở cửa sổ không báo); thông báo Export/Import, `Export lần cuối`, thẻ Cũ (`đọc lúc`, `bản lưu lúc HH:mm:ss dd/MM`), cột Thời điểm hộp thoại Khôi phục (`yyyy-MM-dd HH:mm:ss`), ghi chú `Trước khi khôi phục bản HH:mm:ss`, nhãn ngày trong hộp thoại dọn file thừa (`yyyy/MM/dd HH:mm:ss`) đều đổi từ `HH:mm` sang `HH:mm:ss`.

- v7.42.18 `vbasync.log` ghi bằng tiếng Anh ở cả giao diện Việt lẫn Nhật (74 dòng `AppData.Log` đổi lời văn; file vẫn UTF-8 không BOM), để không lỗi font khi mở bằng Notepad tiếng Nhật. Dòng log cũ trong file giữ nguyên tiếng Việt. Còn tiếng Việt trong log: nội dung do Windows/Excel/BricsCAD/chính code trả về (`ex.Message`, `ex.ToString()`, `_LastCompile.Note/Message`), thông báo tiến trình CAD khi khôi phục backup (`GetApp(Sub(m) Log(m))`) và lý do hủy ở `FinishCancel`. `summary.txt` của backup vẫn tiếng Việt.

- v7.42.17 tooltip (ToolTip) ở giao diện tiếng Việt vẽ lại bằng font Arial 9pt (`Controls/TipFont.vb`, `TipFont.Apply(tip)`: OwnerDraw + sự kiện Popup/Draw), vì ToolTip mặc định dùng font hệ thống (máy Windows tiếng Nhật là MS UI Gothic nên chữ Việt có dấu lỗi). Áp cho mọi ToolTip trong `MainForm`, `SettingsForm`, `CompareForm`; giao diện tiếng Nhật giữ tooltip mặc định (Arial không có chữ Nhật). Ngôn ngữ chốt lúc khởi động nên không đổi giữa chừng.

- v7.42.16 thẻ Thư mục code (Sync) có nút Copy vuông chỉ có biểu tượng (`_btnDirCopy`, Segoe MDL2 U+E8C8, dự phòng 📋) bên trái "Đổi ▼": chép đường dẫn `<thư mục code>\.AllowedFolder` vào clipboard (`ShellActions.CopyPath`, thư mục chưa tồn tại vẫn chép), thanh trạng thái "Đã sao chép đường dẫn", gợi ý "Sao chép đường dẫn thư mục .AllowedFolder", mờ khi chưa chọn thư mục code.

- v7.42.15 file code đổi tiếp từ `<code>\.vbasync_export\` sang `<code>\.AllowedFolder\.vbasync_export\` (chỉ đổi `ExportService.CodeDirOf`, hằng `AllowedFolderName`); mọi chỗ ở v7.42.13 (Export, danh sách/trạng thái, Import, dọn file thừa, chuột phải, Xem khác biệt, Xuất HTML Sync) tự theo. `.vbasync.json`, `.vbasync_base\`, `.vbasync_backup\` vẫn ở `<code>\`. Không tự chuyển file cũ: thư mục đã Export bằng v7.42.13 có file ở `<code>\.vbasync_export\` thì tool không còn thấy chúng cho tới khi Export lại (file cũ nằm nguyên ở đó). Thay cho đường dẫn nêu ở v7.42.13.

- v7.42.14 nút "Đổi ▼" dời lên góc trên bên phải các thẻ (Sync: File VBA và Thư mục code; Compare: File A và File B) bằng `CardPanel.ButtonsTopRight` (mặc định False nên thẻ ở cửa sổ so sánh chi tiết `CompareForm` không đổi); hai dòng đầu của thẻ (caption, tên) chừa chỗ cho nút, ba dòng dưới (đường dẫn, LastWriteTime, cảnh báo) dùng hết chiều rộng. Thẻ File VBA có thêm nút vuông biểu tượng thư mục (`_btnFileOpen`, Segoe MDL2 U+ED25, dự phòng 📂) bên trái "Đổi ▼": mở Explorer ở thư mục chứa file VBA và chọn sẵn file (`ShellActions.RevealFile`), gợi ý "Mở thư mục chứa file", mờ khi chưa chọn file. Đã chụp thẻ ở tab Sync để kiểm tra; tab Compare chưa chụp được.

- v7.42.13 Sync: file code (`.bas .cls .frm .frx`) chuyển từ `<code>\` sang `<code>\.vbasync_export\` (`ExportService.CodeDirOf`, hằng `ExportDirName`), để chia sẻ riêng thư mục này cho Claude sửa mà không đụng các thành phần khác. `<code>` vẫn là thư mục chọn ở thẻ phải và vẫn chứa `.vbasync.json`, `.vbasync_base\`, `.vbasync_backup\`. Đổi theo: Export (ghi file, phát hiện ghi đè), danh sách và trạng thái (`LoadEntries`), Import (`Prepare`, `CommitManifest`), dọn file thừa (`FindStale/DeleteStale`), menu chuột phải (Mở file, Mở thư mục chứa file, Sao chép đường dẫn), cửa sổ Compare ở Sync và Xuất HTML Sync. Không tự chuyển file cũ: thư mục đã dùng bản trước có file code ở `<code>\` thì tool không còn thấy chúng (danh sách trống tới khi Export lại; file cũ nằm nguyên ở đó, tự chép vào `.vbasync_export` nếu cần giữ bản đã sửa). Tab Compare không đổi. Đã thử bằng script trên bản sao .xlsm: Export, sửa, Import đúng bố cục, `.vbasync_base` cập nhật, không file nào khác bị ghi.

- v7.42.12 CAD mở ẩn và tự đóng (`Hosts/CadHost.vb`): BricsCAD đang chạy (người dùng mở) thì nối vào và để nguyên, không đóng, không ẩn; chưa chạy thì VbaSync mở với `WindowStyle = Hidden`, nối COM được thì đặt `app.Visible = False` (không ẩn được thì thu gọn), xong Export/Import thì `Quit`, đợi tối đa 10 giây, quá hạn chỉ dừng đúng tiến trình đã mở (kiểm tra tên `bricscad` và giờ bắt đầu khớp). Chỉ đóng khi chính VbaSync mở (`Session.LaunchedByUs`); mở lỗi giữa chừng cũng đóng. Import lỗi giữa chừng trên bản do VbaSync mở: thay đổi chưa lưu bị bỏ theo BricsCAD (file .dvb nguyên vẹn). Khôi phục backup (`UnloadIfLoaded`/`Reload`) vẫn chỉ nối vào BricsCAD đang chạy, không tự mở. Đã thử bằng script: mở ẩn, Visible=False, Quit, 4/4 lần ổn (nối COM 7,5 đến 8 giây, thoát sau 2 giây). Chưa kiểm chứng: Export/Import/Compare thật ở dạng ẩn trên file .dvb, lệnh Save và compile của VBE khi cửa sổ ẩn, Quit có hỏi lưu khi bản vẽ có thay đổi, người dùng mở BricsCAD đúng lúc bản ẩn đang chạy. Compare hai file .dvb mở/đóng BricsCAD hai lần (mỗi file một lần).

- v7.42.11 Compare nhận thêm file `.prm` (loại `PRM`, text CP932 dạng `A:...`, thêm vào bảng `CompareService.TextTypes`).

- v7.42.8 Cài đặt > Giao diện code: hai nhãn `Bộ màu có sẵn` và `Thành phần của code` in đậm, cùng font, cỡ (10.5), màu `Palette.Ink` như tiêu đề ở tab Chung (v7.42.10; các nhãn khác giữ thường, màu xám).

- v7.42.7 báo cáo HTML (ReportBuilder) tô màu cú pháp code bằng bộ **VS Code Light cố định** (AppSettings.PresetStyle(VsCodeLight, ...): chữ thường #000000, từ khóa #0000FF, chú thích #008000, chuỗi #A31515, số #098658, chỉ thị #AF00DB), không phụ thuộc tone hay Giao diện code trong Cài đặt. Dùng VbaHighlighter.Tokenize trên cả dòng rồi ghép với đoạn khác biệt trong dòng (.hl). Font vẫn Consolas, cỡ chữ vẫn do báo cáo quản lý (zoom).

- v1.1.0 giao diện UserForm đọc trực tiếp từ `.frx` (không mở Excel/CAD): `Core/FrxLayout.vb` đọc OLE Compound File + MS-OFORMS (vị trí, kích thước, Caption, Font, màu, TabIndex, Visible...; control ActiveX như ListView chỉ có Left/Top/Width/Height, phần còn lại so bằng mã băm) thành văn bản `[Loại] Form > Control` + thuộc tính để diff như code. Danh sách Sync có thêm dòng `<tên> [Giao diện]` (loại `Giao diện (.frx)`, cột Dòng = số control) ngay sau dòng `.frm`: không có checkbox (hiện "—"), chỉ xem (nhấp đúp / `Xem khác biệt` mở cửa sổ so sánh chỉ gồm thuộc tính control; nút `← Import file này` mờ). Import UserForm vẫn chọn qua dòng `.frm` (import cả `.frm` + `.frx`). `Chọn file đã sửa`, `Chọn tất cả`, `Bỏ chọn`, Space, `Import (n)`, `Xuất HTML (n)` bỏ qua dòng giao diện; bộ lọc vẫn đếm dòng này; chuột phải mở/sao chép đường dẫn `.frx`. `.frx` được lưu thêm vào `.vbasync_base` lúc Export, Import và lần đọc trực tiếp ở Compare (`SnapshotStore.ReadLayout/ReadLayouts`; `ReadAll` bỏ `.frx`); UserForm đã export bằng bản cũ chưa có `.frx` trong base thì dòng giao diện là Không đổi cho tới lần Export/Import kế tiếp. Tab Compare (hai file Excel/CAD hoặc hai thư mục) cũng có dòng `[Giao diện]` cho mỗi `.frm` có `.frx`; ở tab này dòng đó vẫn tick được (chỉ để Xuất HTML). Đã kiểm chứng trên `fr_SetType.frx` (23 control, đối chiếu với Excel Designer: 414 giá trị khớp, 8 chỗ chỉ khác cách ghi) và trên bản sao đã sửa (đúng 4 thay đổi, không báo thừa). Chưa kiểm chứng: MultiPage/TabStrip/Image/SpinButton/ScrollBar, `.frx` của BricsCAD, form khác ngoài mẫu. Không đọc được `.frx` thì bỏ dòng giao diện và ghi log, không ảnh hưởng phần còn lại.

- v1.1.1: bỏ việc Chọn file đã sửa tự tick .frm khi chỉ dòng giao diện Đã sửa (không ai sửa trực tiếp .frx, nên không cần import riêng trường hợp chỉ .frx đổi). Dòng giao diện vẫn hiện để xem.


- v1.2.0: ẩn dòng `[Giao diện]` ở tab Sync (ExportService.LoadEntries không gọi AddLayoutEntry nữa); chỉ còn ở tab Compare (hai file Excel/CAD hoặc hai thư mục). Phần lưu `.frx` vào `.vbasync_base` và xử lý dòng giao diện trong Sync vẫn còn trong code nhưng không được dùng. Các mô tả dòng giao diện ở Sync trong ghi chú v1.1.0 và v1.1.1 không còn áp dụng.


- v1.2.1: gỡ hẳn phần dòng giao diện ở Sync (không còn `AddLayoutEntry`, `SnapshotStore.ReadLayout/ReadLayouts`, `FileEntry.LayoutOf/IsLayout`, không lưu `.frx` vào `.vbasync_base` lúc Export/Import/đọc trực tiếp). Dòng `[Giao diện]` chỉ còn ở tab Compare (`CompareService`, đọc `.frx` trực tiếp từ file/thư mục). Ghi chú v1.1.0, v1.1.0/v1.1.1, v1.2.0 về Sync không còn áp dụng; `SnapshotStore.ReadAll` không còn bỏ qua `.frx` (base không chứa `.frx` nữa).


- v1.3.0 đọc `.frx` đầy đủ hơn (tab Compare, dòng `[Giao diện]`), kiểm chứng trên form thử tạo bằng Excel 32-bit (bản sao trong scratchpad, không đụng file người dùng):
  - Forms 2.0 thêm MultiPage (storage con có TabStrip ẩn + các Page; Caption/ControlTipText/Accelerator/Visible/Enabled của trang lấy từ TabStrip ẩn, thứ tự và TransitionEffect/Period từ stream `x`), Page, TabStrip (`Tab(i).Name/Caption/ControlTipText/Tag/Accelerator/Visible/Enabled`), Image, ScrollBar, SpinButton, Frame lồng Frame, RefEdit (lưu dạng TextBox). Thêm mặc định MousePointer, KeepScrollBarsVisible, Picture* của Frame/Page, MultiLine (bit 31), Locked/WordWrap của CommandButton. Đối chiếu Excel: 462/462 giá trị khớp; sửa 60 thuộc tính đều được báo đúng, không báo thừa.
  - Common Controls (`Core/FrxComctl.vb`, định dạng không có tài liệu, dò bằng cách đổi từng thuộc tính trong Excel): ProgressBar, Slider, TreeView, ListView, StatusBar, Toolbar, TabStrip (Common Controls), ImageList, FlatScrollBar, DTPicker, MonthView, UpDown. Đọc cờ chung (BorderStyle, Enabled, Appearance, MousePointer, OLEDragMode/DropMode), ForeColor/BackColor và các thuộc tính chính của từng control; chuỗi trong bộ sưu tập (cột, panel, nút, tab, CustomFormat, PathSeparator) hiện thành `Text(i)`; phần chưa giải mã so bằng `Data` (mã băm đã bỏ byte rác là địa chỉ bộ nhớ, trước đây làm ActiveX luôn báo đổi sau mỗi lần lưu). Đối chiếu Excel: 521/521 giá trị khớp; 160 bước sửa từng thuộc tính đều báo đúng chỗ.
  - Chưa đọc được: Font của control ActiveX (đổi Font trong Excel không làm đổi dữ liệu lưu, chưa rõ lưu ở đâu), UpDown Wrap/Alignment/Enabled (nằm chung byte rác), màu lịch của DTPicker/MonthView, MonthColumns/Rows/StartOfWeek, chi tiết cột/panel/nút (chỉ thấy chữ và `Data` đổi). Animation bị Windows chặn nên chưa thử. MonthView có thể bị Excel tự xê 0.25pt vị trí/kích thước khi lưu. Đổi Font của Frame làm Excel ghi Font vào Frame con (hiện thành thay đổi ở Frame con). Chưa thử trên máy Office 64-bit (không có Common Controls) và `.frx` của BricsCAD.

- v1.3.1 kiểm chứng `.frx` của BricsCAD (V19 ja_JP, VBA 32-bit) trên bản sao `QASProject.dvb` (`MainFrm`, 40 control: CommandButton, Label, TextBox, ComboBox, CheckBox, Frame, ImageList có ảnh): định dạng giống Excel, FrxLayout đọc không cần sửa; 1054/1054 giá trị khớp BricsCAD (kể cả Font); sửa 11 thuộc tính trên bản sao thì báo đúng, các TabIndex khác đổi theo là do BricsCAD đánh số lại. Thêm mặc định `MaxLength` cho ComboBox. Lưu ý: máy có cả BricsCAD V13 (đăng ký COM) và V19; script thử dùng V19. Chưa thử MultiPage/TabStrip/ActiveX khác trong BricsCAD.


- v1.4.0 kiểm chứng nhóm 1 + 2 trên BricsCAD V19 (form thử ``frTest`` thêm bằng script vào bản sao ``QASProject.dvb`` trong scratchpad, không lưu .dvb; BricsCAD mở ẩn và đóng đúng tiến trình đã mở): định dạng ``.frx`` và dữ liệu Common Controls giống hệt Excel. Đối chiếu giá trị BricsCAD: 584/584 khớp; sửa thuộc tính nhóm 1 đều báo đúng; 135 bước dò ActiveX cho kết quả giống Excel. Thêm giải mã MorphData: ``TripleState`` (CheckBox/OptionButton/ToggleButton lưu ở trường MultiSelect), ``Alignment`` (bit 13), ``ColumnHeads`` (bit 10), ``IntegralHeight`` (bit 11), ``MatchRequired`` (bit 12), ``DragBehavior`` (19), ``EnterKeyBehavior`` (20), ``EnterFieldBehavior`` (21), ``TabKeyBehavior`` (22), ``SelectionMargin`` (26), ``AutoWordSelect`` (27), ``HideSelection`` (29), ``AutoTab`` (30). Đã kiểm chứng bằng dữ liệu: TripleState, Alignment, ColumnHeads, HideSelection; các bit còn lại theo tài liệu MS-OFORMS và giá trị mặc định khớp. Chưa kiểm chứng trên BricsCAD: byte rác ActiveX giữa hai phiên BricsCAD khác nhau (chỉ thử trong một phiên; trên Excel đã thử hai phiên).

- v1.5.0 nhóm 3 (thử trên BricsCAD V19, bản sao .dvb trong scratchpad, không lưu): CommonDialog (`COMDLG32.OCX`) đọc được FontBold/FontItalic/CancelError/PrinterDefault (cờ ở 0x1C), FromPage, ToPage, Min, Max, Copies, HelpCommand, MaxFileSize, FilterIndex, Orientation, HelpContext, Flags, FontSize, Color và các chuỗi DefaultExt, DialogTitle, FileName, Filter, FontName, HelpFile, HelpKey, InitDir (mặt nạ ở 0x48, chuỗi nối theo thứ tự tên ABC); WebBrowser (`Shell.Explorer.2`, định dạng riêng: kích thước ở byte 4/8, cờ Offline/Silent/RegisterAsBrowser/RegisterAsDropTarget ở byte 0x44). 43/43 giá trị khớp BricsCAD, 29 bước dò đều báo đúng. FontStrikethru/FontUnderline của CommonDialog (bit 2, 3) suy theo vị trí, chưa thử. MSFlexGrid, MaskEdBox, RichTextBox bị Windows chặn tạo (cờ an toàn ActiveX, như Animation) nên không thêm vào form được và chưa giải mã (không đổi thiết lập bảo mật để thử); file có các control này vẫn so bằng `Data`. Mã băm `Data` của Common Controls giờ bỏ hẳn byte đã giải mã (trước là thay bằng 0), nên đổi chuỗi đã đọc không kéo theo dòng `Data`; giá trị `Data` khác bản trước nên lần so đầu giữa file cũ và mới không bị ảnh hưởng (cả hai bên cùng tính lại).

- v1.6.0 lưới an toàn khi so giao diện `.frx` (không bỏ sót thay đổi):
  - Control ActiveX chưa hỗ trợ: tên lấy từ registry của máy (CLSID → ProgID, cả nhánh 32/64 bit), ví dụ `[MSFlexGrid (MSFlexGridLib.MSFlexGrid.1) · chưa hỗ trợ]`; không có trong registry thì `[ActiveX chưa hỗ trợ {CLSID}]`; control Forms 2.0 lạ: `[Control Forms chưa hỗ trợ #n]`. Control chưa hỗ trợ chỉ hiện vị trí/kích thước/TabIndex... (site) và mã băm, không đoán thuộc tính.
  - Dòng `Data` đổi tên thành `(Phần chưa đọc được) = n byte, mã ...`. Thêm dòng này khi: control còn byte chưa dùng hoặc đọc lố, khối thuộc tính không khớp kích thước, lỗi giải mã một control, phần cuối stream `f`/`o` (`[f]`, `[o]`); stream lạ trong file: `(Stream chưa đọc) <đường dẫn>` (bỏ CompObj).
  - Cả file không đọc được (hỏng, không phải OLE): vẫn có dòng `[Giao diện]` với `[Giao diện không đọc được] <tên>` và `(Toàn bộ .frx) = n byte, mã ...` (trước đây dòng giao diện biến mất).
  - Khi so (tab Compare): `FrxLayout.OpaqueNote` liệt kê control có phần chưa đọc được khác nhau, lưu ở `CompareItem.Note`; cửa sổ so sánh chi tiết hiện `Có khác nhau (chưa đọc được cụ thể): tên1, tên2` ở thanh trạng thái (chữ đỏ), báo cáo HTML thêm vào dòng tóm tắt (`ReportFile.Note`).
  - Đã thử bằng dữ liệu tổng hợp trên bản sao: đổi CLSID của ProgressBar thành MSFlexGrid → hiện đúng tên; sửa 1 byte trong dữ liệu control đó → `Có khác nhau (chưa đọc được cụ thể): pb1`; file cắt cụt / file rác → dòng dự phòng. Các kiểm tra cũ (Excel 521, BricsCAD 584/43, MainFrm 1057, mẫu fr_SetType, Excel hai phiên) không đổi, không phát sinh báo sai. Chưa xem trong giao diện (cửa sổ so sánh, HTML). Chữ trong văn bản giao diện (`(Phần chưa đọc được)`...) giữ tiếng Việt ở cả giao diện Nhật; thông báo thanh trạng thái có bản dịch.

- v1.7.0 đọc thêm các mục còn thiếu của ActiveX (dò trên bản sao Excel, đối chiếu lại dữ liệu dò của BricsCAD):
  - Font riêng của control ActiveX: khối StdFont ngay sau chữ ký cuối (`Font.Name/Size/Bold/Italic/Underline/Strikethrough/Charset`). Chỉ có khi control có font riêng (gán đối tượng Font mới); đổi thuộc tính của font chung (`.Object.Font.Size = ...` khi chưa có font riêng) không được lưu, nên không có gì để so.
  - Bộ sưu tập (chỉ nhận khi đọc khớp trọn vẹn, nếu không vẫn so bằng mã băm): StatusBar `SimpleText`, `Panels.Count`, `Panel(i).Style/Alignment/Bevel/Enabled/AutoSize/Visible/Width/MinWidth/Text/Key/Tag/ToolTipText` (bỏ qua chữ đang hiển thị của panel ngày giờ vì đổi theo ngày lưu); Toolbar `Buttons.Count`, `Button(i).Enabled/Visible/Style/Value/Width/Caption/Key/Tag/Description/ToolTipText`; TabStrip (Common Controls) `Tabs.Count`, `Tab(i).Caption/Key/Tag/ToolTipText`; ListView `ColumnHeaders.Count`, `Column(i).Alignment/Width/Text/Key/Tag` (nằm sau Font).
  - UpDown `Alignment`, `Orientation`, `Wrap`, `Enabled` (chỉ đọc đúng bit, phần còn lại của byte 0x48/0x4C là rác); MonthView `MonthColumns`, `MonthRows`, `StartOfWeek`, `SelStart`, `SelEnd`, màu `MonthBackColor/TitleForeColor/TitleBackColor/TrailingForeColor`; DTPicker màu lịch `Calendar*Color` (mặt nạ + danh sách màu ngay trước chữ ký cuối) và `CustomFormat`; TreeView `PathSeparator` (rỗng = "\"); Toolbar `ButtonWidth/ButtonHeight`; StatusBar và TabStrip CC `ShowTips`.
  - Đã kiểm chứng bằng dữ liệu: các cờ TextBox/ComboBox lấy theo MS-OFORMS (`EnterKeyBehavior`, `TabKeyBehavior`, `EnterFieldBehavior`, `DragBehavior`, `SelectionMargin`, `AutoWordSelect`, `AutoTab`, `IntegralHeight`, `MatchRequired`), `FontStrikethru/FontUnderline` của CommonDialog, `ListView.BorderStyle` (lần dò trước đặt trùng mặc định).
  - Kết quả: 72 bước dò mới đều báo đúng tên và giá trị; giá trị Excel 523/523, BricsCAD 588/588 và 43/43, MainFrm 1057/1057; Excel hai phiên không báo sai. Còn lại: thêm mới một mục vào bộ sưu tập vẫn kèm dòng `(Phần chưa đọc được)` đổi (vài byte chưa rõ nghĩa trong bản ghi); `Image` của Tab/Button và ảnh trong ImageList so bằng mã băm; MSFlexGrid, MaskEdBox, RichTextBox, Animation vẫn chưa giải mã (Windows chặn tạo trên máy này).

- v1.8.0 tab Compare so nội dung workbook Excel (giai đoạn 1), đọc thẳng gói Open XML (`Core/XlsxReader.vb`, không mở Excel, đọc được cả khi file đang mở): nhận thêm `.xlsx` (không có VBA thì không mở Excel). Dòng mới sau các component VBA: `[Workbook] Danh sách sheet` (tên · hiện/ẩn/ẩn sâu · màu tab, theo thứ tự, không đánh số để chèn sheet chỉ đổi đúng dòng đó), `[Tên vùng]` (tên (Workbook | Sheet: X) = tham chiếu · ẩn), `[Sheet] <tên> · Giá trị` (mỗi ô có giá trị/công thức một dòng `A1 = giá trị   [=công thức]`; chuỗi trong ngoặc kép, ô định dạng ngày hiện `yyyy/MM/dd`; công thức mảng `[{=...}] (mảng ref)`, công thức chia sẻ ghi ô gốc `(chia sẻ #n cho ref)` và ô con `[= công thức chia sẻ #n]` thay vì dịch lại tham chiếu), `[Khác] Phần chưa đọc cụ thể` (lưới an toàn).
  - Lưới an toàn so theo bản chất, không theo tên file trong gói (Excel đánh số lại các phần khi lưu): mỗi sheet một dòng "thiết lập sheet (ngoài giá trị ô)" (định dạng ô so theo nội dung style thay vì số thứ tự; bỏ ô đang chọn, vị trí cuộn, tab đang chọn, vùng dữ liệu, mã nhận dạng/đường dẫn theo lần lưu, r:id/shapeId; các danh sách như ô gộp, cột... sắp xếp trước khi so); control ActiveX trên sheet so theo tên (control MS Forms giải mã bằng bộ đọc .frx, bỏ byte đệm rác; nhiều control trùng tên thì gộp); hình vẽ/comment/bảng/thiết lập in... gom theo sheet + loại; phần gắn workbook (theme, liên kết ngoài, pivot...) gom theo loại; phần còn sót theo đường dẫn. Bỏ qua: docProps, calcChain, sharedStrings (đã phản ánh qua ô), vbaProject*.bin (code so qua export), file .rels, [Content_Types].xml, ảnh xem trước của control ActiveX (Excel vẽ lại mỗi lần lưu). Khác nhau thì ghi chú `Có khác nhau (chưa đọc được cụ thể): <tên phần>`. File không đọc được (mật khẩu mở file, hỏng) thì một dòng `[Khác]` với mã băm cả file.
  - Sửa lỗi đọc `.frx`: một số file lưu thông tin tab của MultiPage ngay trong stream `o` của form chứa nó; trước đây bộ đọc báo lỗi giải mã rồi băm nguyên khối (có byte đệm rác) nên cùng một form export hai lần bị báo khác. Nay đọc như TabStrip (tên trang từ đây), và độ dài chuỗi trong mảng chuỗi của TabStrip là số ký tự (chữ Nhật trước đây đọc sai).
  - Đã thử trên bản sao `耐震計算ソフト.xlsm` (23 sheet, 140 control ActiveX trên sheet): lưu lại không sửa → 26/26 Giống nhau; sửa ô, thêm công thức, thêm tên vùng, thêm sheet, ẩn sheet, màu tab, độ rộng cột → báo đúng; hai bản `.xlsm` giống nhau (có VBA, export qua Excel) → 132/132 Giống nhau; file hỏng → dòng dự phòng. Đọc nội dung workbook ~0,6 giây. Chưa xem trong giao diện; chưa thử `.xlsx` lớn (hàng trăm nghìn ô); `.xls` chưa hỗ trợ. Giai đoạn 2-3 (định dạng ô, bố cục, in ấn, bảo vệ, comment, validation, định dạng có điều kiện, bảng, hình, biểu đồ...) chưa giải mã cụ thể, hiện chỉ báo qua lưới an toàn.


- v1.9.0 so workbook Excel giai đoạn 2 (định dạng và bố cục, `XlsxReader`): mỗi worksheet có thêm dòng `[Sheet] <tên> · Định dạng` (loại `Định dạng và bố cục`, cột Dòng = số dòng) ngay sau dòng `· Giá trị`:
  - Định dạng từng ô: `A1:C1 : số ... · font{...} · nền{...} · viền{...} · căn(...) · bảo vệ(locked=0) · kiểu có tên ...` (các ô liền nhau cùng định dạng trong một hàng gộp thành một dòng; style so theo nội dung nên Excel đánh số lại không gây báo sai; bỏ ô có định dạng mặc định). Chữ có định dạng riêng từng đoạn (rich text) hoặc phiên âm furigana ghi kèm `chữ định dạng riêng si{...}`.
  - Bố cục: thuộc tính sheet (`sheetPr`: màu tab, codeName...), mặc định hàng/cột, `Cột A:C : rộng ... · ẩn · nhóm n` (khoảng cột được mở rộng rồi gộp lại), `Hàng n : cao ... · ẩn · nhóm`, chỉ chiều cao đặt tay (chiều cao tự động đổi theo nội dung nên bỏ), `Ô gộp A1:B2`, `Khung nhìn` (zoom, đường lưới, tiêu đề, cố định dòng/cột; bỏ ô đang chọn và vị trí cuộn), `In ấn` (lề, giấy, hướng, tỉ lệ, đầu/cuối trang, ngắt trang), `Bảo vệ sheet`, phiên âm, bỏ qua cảnh báo lỗi.
  - Các phần này không còn đưa vào mã băm của dòng `[Khác]` (tránh báo trùng); phần nằm ngoài (hình vẽ, comment, validation, conditional formatting, bảng, in ấn phụ như printerSettings...) vẫn qua lưới an toàn cho tới giai đoạn 3.
  - Đã thử trên bản sao `耐震計算ソフト` (23 sheet): lưu lại không sửa 49/49 Giống nhau; sửa trong Excel (đậm, nền vàng, viền, định dạng số, căn giữa, ô gộp, độ rộng cột, chiều cao hàng, ẩn hàng/cột, Locked, chữ đỏ một ký tự, hướng giấy, lề, zoom, ẩn đường lưới, Protect) đều báo đúng chỗ. Chưa xem trong giao diện; chưa so định nghĩa kiểu có tên (cellStyles), dxfs, theme.


- v1.10.0 so workbook Excel giai đoạn 3 (đối tượng và quy tắc, `XlsxReader`): mỗi worksheet có thêm dòng `[Sheet] <tên> · Đối tượng` (loại `Đối tượng và quy tắc`) sau dòng `· Định dạng`, mỗi mục một dòng, sắp xếp theo nội dung (Excel đánh số lại mã khi lưu):
  - `Liên kết : hyperlink(...) → đích`, `Kiểm tra dữ liệu : dataValidation(...){formula1 ...}`, `Định dạng có điều kiện : conditionalFormatting(...){cfRule(dxf=<định dạng thật>...)}` (số dxf được thay bằng nội dung dxf), `Bộ lọc`, `Sắp xếp`, `Bảng : table(...)` (bỏ id bảng, dxf thay bằng nội dung), `Ghi chú A1 (tác giả) : "chữ"` (kèm mã băm định dạng chữ nếu có).
  - Hình/ảnh/biểu đồ/nhóm trong drawing: `Hình "tên" [sp|pic|graphicFrame|grpSp|cxnSp] <neo> A1+offset → B2+offset ... chữ "..." macro ... ảnh <mã> biểu đồ <loại> ser{công thức vùng} tiêu đề "..." · chi tiết <mã>`. Ảnh so theo mã băm nội dung, biểu đồ bỏ bộ nhớ đệm giá trị; mã chi tiết bỏ id hình, creationId, mã liên kết.
  - Không còn đưa vào mã băm `[Khác]`: hyperlinks, dataValidations, conditionalFormatting, autoFilter, sortState, tableParts, drawing, legacyDrawing, bảng/comment/drawing/chart; khai báo namespace và `mc:Ignorable` ở gốc sheet cũng bỏ (đổi theo nội dung). Vẫn qua lưới an toàn: VML (hình ghi chú, control biểu mẫu và macro gán), threaded comment, pivot, slicer, extLst (x14 conditional formatting/validation), liên kết ngoài, phần phụ của bảng/biểu đồ.
  - Đã thử trên bản sao `耐震計算ソフト` (23 sheet, có 278 hình/ảnh, 58 validation, ghi chú, liên kết): lưu lại không sửa 72/72 Giống nhau; thêm trong Excel conditional formatting, validation dạng danh sách, hyperlink, comment, table, hình có chữ, biểu đồ cột đều báo đúng. Chưa xem trong giao diện; chưa thử: pivot, slicer, form control gán macro, SmartArt, threaded comment, chart nhiều trục/combo.


- v1.11.0 so workbook Excel giai đoạn 4 (`XlsxReader`, thêm vào dòng `[Sheet] <tên> · Đối tượng`):
  - VML của sheet (`Hình VML [Button|Checkbox|Note|Pict...] Anchor=... FmlaMacro=<macro gán> FmlaLink=<ô liên kết> FmlaRange ... chữ "..." · chi tiết <mã>`): hộp ghi chú, control biểu mẫu (nút gán macro, checkbox, danh sách, scrollbar...) và vị trí control ActiveX; ảnh xem trước bỏ qua. VML không phải XML chuẩn thì vẫn so bằng mã băm như trước.
  - Ghi chú dạng chuỗi (`Ghi chú chuỗi A1 (người, thời điểm) : "..."`), pivot table (`Pivot : pivotTableDefinition(...)` bỏ số phiên bản/mã cache; `Pivot cache : nguồn · trường · recordCount · dữ liệu <mã>`), slicer của sheet, và các phần mở rộng x14: `Mở rộng (conditionalFormattings|dataValidations|sparklineGroups)` (thanh dữ liệu, bộ biểu tượng, sparkline...). Các phần này không còn vào mã băm `[Khác]`; gốc sheet bỏ khai báo namespace/Ignorable.
  - Đã thử trên bản sao `耐震計算ソフト`: lưu lại không sửa 72/72 Giống nhau; thêm trong Excel nút gán macro, checkbox có ô liên kết, thanh dữ liệu, ghi chú dạng chuỗi, pivot table (kèm sheet mới) đều báo đúng. Chưa thử: slicer, timeline, SmartArt, form control danh sách/scrollbar, pivot nhiều cache dùng chung, workbook có kết nối dữ liệu ngoài (connections), cache pivot của slicer ở mức workbook (vẫn qua lưới an toàn), `persons` (vẫn qua lưới an toàn). Control ActiveX/biểu mẫu còn báo thêm ở `[Khác]` (`ActiveX <tên>`) vì dữ liệu control lưu riêng.


- v1.12.0 tab Compare nhận `.xls` và file Excel đặt mật khẩu mở file (`.xls/.xlsx/.xlsm/.xlam`):
  - File Open XML không mã hóa (ZIP, `FileProbe.IsZip`) vẫn đọc thẳng như v1.8 (không mở Excel). `.xls` hoặc file đặt mật khẩu mở (OLE có `EncryptedPackage`, hoặc `.xls` có bản ghi FilePass 0x002F: `FileProbe.IsEncryptedWorkbook`) thì Excel mở chỉ đọc (macro/sự kiện tắt) rồi lưu thành `converted.xlsm` tạm không mật khẩu (`Hosts/ExcelConverter.vb`), đọc bằng `XlsxReader`, xóa thư mục tạm; file gốc không bị ghi. Nếu MỘT bên phải qua Excel thì CẢ HAI bên đều qua Excel để so cùng một cách (tránh khác biệt do lưu lại).
  - Mật khẩu mở file: hộp thoại `PasswordForm` kiểu file (tiêu đề "File Excel đặt mật khẩu mở"), tối đa 3 lần, hủy thì dừng; mật khẩu chỉ nhớ trong bộ nhớ suốt một lần so sánh để không hỏi lại khi đọc code VBA và nội dung của cùng một file, không lưu, không ghi log. `CompareService.Run(..., openPasswordProvider)` (tham số tùy chọn); `ExcelHost.OpenPasswordProvider`/`OpenWorkbook` dùng chung cho đọc code VBA. Mật khẩu project VBA vẫn hỏi riêng như trước.
  - Code VBA của `.xls` đọc qua Excel như `.xlsm`; `.xlsx` (kể cả có mật khẩu) không có VBA. So `.xlsx` với `.xls` sẽ thấy các module Document của `.xls` là "Chỉ có ở B" và nhiều khác biệt thật do định dạng `.xls` (độ rộng cột mặc định, công thức/ảnh làm tròn...).
  - Sửa báo sai khi file đi qua Excel: bỏ mã ngẫu nhiên `uniqueId` của biểu đồ, `id` của trường chữ `a:fld`, đánh số lại `axId/crossAx` của biểu đồ.
  - Đã thử trên bản sao (script): `.xls` ↔ bản sao `.xls` 96/96 Giống nhau; `.xls` ↔ `.xls` có mật khẩu cùng nội dung 96/96 Giống nhau (hỏi mật khẩu 1 lần); `.xlsx` ↔ `.xlsx` có mật khẩu 72/72 Giống nhau; sai mật khẩu 3 lần báo lỗi, không có hộp thoại thì báo lỗi; không sót EXCEL.EXE. Chưa thử: giao diện hộp thoại mật khẩu thật, mật khẩu chỉnh sửa (write reservation), `.xlsb`, `.xls` hỏng, file đang mở trong Excel của người dùng (bị chặn như export), file rất lớn.


- v1.12.1 tab Compare nhận thêm file text `.lst` (CP932, cột ngăn cách bằng tab) và `.cui` (XML UTF-8 của BricsCAD) qua bảng `CompareService.TextTypes` (loại `LST`, `CUI`): so từng dòng, so thư mục, kéo thả, xuất HTML như file text khác. Đã thử trên bản sao `B_MEMLIST.LST` và `fdis.cui` (sửa một dòng ở bản sao: báo đúng 1 dòng khác, chữ Nhật không vỡ). So thông minh `.cui` theo menu/macro chưa làm; BricsCAD ghi lại `.cui` khác thứ tự thì sẽ báo nhiều dòng khác (chưa kiểm chứng).
