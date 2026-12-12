# Đối chiếu CLAUDE.md cũ sang cấu trúc mới

Bản sao lưu cũ: `_CLAUDE.md.bak` (348 dòng). Mỗi dòng bên dưới là một heading hoặc gạch đầu dòng cấp 1 của bản cũ.

| Dòng cũ | Nội dung (đầu dòng) | Nơi hiện nay |
|---|---|---|
| 1 | # VBA Export / Import Tool | CLAUDE.md:1 |
| 6 | ## Quy tắc làm việc | CLAUDE.md:6 |
| 7 | - Trả lời và giải thích bằng tiếng Việt. | CLAUDE.md:7 |
| 8 | - Khi sửa code, chỉ hiển thị Function/Sub đã sửa, không in c | CLAUDE.md:8 |
| 9 | - Không tự ý refactor hay đổi format code không liên quan. | CLAUDE.md:9 |
| 10 | - Làm từng giai đoạn. Build và chờ người dùng test xong mới  | CLAUDE.md:10 |
| 11 | - Chỉ test trên bản sao của file Excel/CAD, không bao giờ tr | CLAUDE.md:11 |
| 12 | - Điều gì chưa kiểm chứng được thì nói rõ, không đoán. | CLAUDE.md:12 |
| 14 | ## Công nghệ | CLAUDE.md:14 |
| 15 | - VB.NET WinForms, .NET Framework 4.8. Đây là exe độc lập, k | CLAUDE.md:15 |
| 16 | - Đề xuất: project kiểu SDK, gọi COM bằng late binding (`Cre | CLAUDE.md:16 |
| 17 | - Giao diện và thông báo: tiếng Việt. Thông báo trạng thái k | CLAUDE.md:17 |
| 19 | ## Cấu trúc đề xuất | CLAUDE.md:19 |
| 31 | ## Màn hình chính (đã chốt: phương án C "Hai phía", mockup ` | main-screen.md:5 |
| 35 | 1. Tiêu đề `VbaSync`, phụ đề `Đồng bộ code VBA`, bên phải: ` | main-screen.md:9 |
| 36 | 2. Hai thẻ hai phía: trái `File VBA` (viền trên xanh lá `#1B | main-screen.md:10 |
| 37 | 3. Dải cảnh báo hồng khi có file xung đột, kèm `So sánh ngay | main-screen.md:11 |
| 38 | 4. `Chọn file đã sửa`, `Chọn tất cả`, `Bỏ chọn`. | main-screen.md:12 |
| 39 | 5. ListView: checkbox \| Tên file \| Loại \| Trạng thái (nhãn m | main-screen.md:13 |
| 40 | 5b. Hàng lọc dưới danh sách. Trái: `↻ Làm mới`, ô tìm tên fi | main-screen.md:14 |
| 41 | 6. Dưới cùng: thông báo trạng thái, checkbox `Backup trước k | main-screen.md:15 |
| 44 | - `Đổi ▾` trên mỗi thẻ: danh sách gần đây (nhớ cặp file và t | main-screen.md:18 |
| 45 | - `Mở` trên thẻ Thư mục code: mở thư mục bằng Explorer. | main-screen.md:19 |
| 46 | - Nhấp đúp vào dòng: mở cửa sổ so sánh. | main-screen.md:20 |
| 47 | - `Import` bị mờ khi chưa tick file nào. `Xem khác biệt` bị  | main-screen.md:21 |
| 48 | - "File đang chọn" là dòng được bấm, khác với checkbox dùng  | main-screen.md:22 |
| 49 | - `Khôi phục backup`: cho chọn bản backup (ngày giờ), hỏi xá | main-screen.md:23 |
| 50 | - `Xem log`: mở log. | main-screen.md:24 |
| 54 | ## Trạng thái file | main-screen.md:28 |
| 66 | - Giai đoạn 3 chỉ so thư mục với manifest. Không đọc code tr | main-screen.md:40 |
| 67 | - `Chọn file đã sửa` chỉ chọn Đã sửa (không chọn Mới vì impo | main-screen.md:41 |
| 68 | - Component bị xóa trong thư mục: hiện dòng cảnh báo "Đã xóa | main-screen.md:42 |
| 69 | - Chuẩn hóa xuống dòng và dòng trống thừa (đầu code `.frm`,  | main-screen.md:43 |
| 71 | ## Cửa sổ so sánh (mockup `Compare.dc.html`: kiểu Compare củ | compare.md:5 |
| 72 | - Cửa sổ riêng, kích thước mockup 1280×760. | compare.md:6 |
| 73 | - Đầu cửa sổ: tên file, `‹ File trước`, vị trí (File n / tổn | compare.md:7 |
| 74 | - Trái: Cũ (code trong file Excel/CAD). Phải: Mới (file tron | compare.md:8 |
| 75 | - Số dòng, cột icon, dòng trống màu xám để canh thẳng hàng,  | compare.md:9 |
| 76 | - Đã sửa: xanh dương `#CCE5FF`, icon ⇕, phần khác trong dòng | compare.md:10 |
| 77 | - Thêm: xanh lá `#D8FBD8`, icon ✚. Xóa: hồng `#FFD9D9`, icon | compare.md:11 |
| 78 | - Compare NavBar bên phải: bản đồ hai cột, bấm để tới đoạn k | compare.md:12 |
| 79 | - Nút: `⏮ Đầu`, `▲ Trước`, `▼ Sau`, `⏭ Cuối` (chuyển giữa cá | compare.md:13 |
| 80 | - `Giữ bản trong file` (bỏ tick file này), `← Import file nà | compare.md:14 |
| 81 | - Thanh dưới: số dòng sửa/thêm/xóa, kiểu xuống dòng, encodin | compare.md:15 |
| 82 | - Dòng Di chuyển (v7.6): đoạn từ 3 dòng có nội dung liên tiế | compare.md:16 |
| 83 | - Thanh `Find` (v7.7, Ctrl+F): 1 hàng dọc theo cạnh dưới khu | compare.md:17 |
| 84 | - `Xuất HTML` (v7.9, thống nhất v7.9.1): trong cửa sổ so sán | compare.md:18 |
| 85 | - Hàng `Bỏ qua` (v7.5): ba ô `Khoảng trắng đầu/cuối`, `Hoa t | compare.md:19 |
| 86 | - Thuật toán diff: dùng thư viện DiffPlex 1.9.0 (đã được ngư | compare.md:20 |
| 87 | - Nút `← Import file này` cùng màu thẻ File VBA (xanh lá khi | compare.md:21 |
| 89 | ## Export | export-import.md:5 |
| 90 | 1. Kiểm tra trước: đã bật *Trust access to the VBA project o | export-import.md:6 |
| 91 | 2. Mở file với macro và event bị tắt (`AutomationSecurity =  | export-import.md:7 |
| 92 | 3. Export từng `VBComponent`. Giữ CP932 và CRLF. | export-import.md:8 |
| 93 | 4. Nếu file trong thư mục đang là Đã sửa hoặc Xung đột, hỏi  | export-import.md:9 |
| 94 | 5. Ghi manifest (JSON) trong thư mục code. | export-import.md:10 |
| 95 | 6. Đóng và giải phóng COM, không để sót `EXCEL.EXE`. Không đ | export-import.md:11 |
| 97 | ## Import | export-import.md:13 |
| 98 | 1. Backup file (kèm ngày giờ). | export-import.md:14 |
| 99 | 2. Làm trên bản tạm. Tất cả thành công mới ghi đè file gốc. | export-import.md:15 |
| 100 | 3. Module, Class, UserForm: đổi tên và xóa component cũ rồi  | export-import.md:16 |
| 101 | 4. Document module: không xóa/import. Thay nội dung bằng `De | export-import.md:17 |
| 102 | 5. File Xung đột: hỏi xác nhận. | export-import.md:18 |
| 103 | 6. File trong thư mục có thể là CP932 hoặc UTF-8 (tự nhận bi | export-import.md:19 |
| 104 | 6b. Trước Export/Import kiểm tra Reference MISSING (`VbeComp | export-import.md:20 |
| 105 | 7. Lưu, cập nhật manifest, ghi log. Backup gồm file Excel và | export-import.md:21 |
| 107 | ## Chế độ Sync (gộp Excel và CAD, v7.1) | sync.md:5 |
| 108 | - Đầu cửa sổ có công tắc chuyển tab `Sync` \| `Compare` (v7.1 | sync.md:6 |
| 109 | - Nhớ file trên thẻ (v7.14): `settings.json` lưu `SyncFile`/ | sync.md:7 |
| 110 | - Phím F5: ở tab Sync là `Làm mới`, ở tab Compare là `So sán | sync.md:8 |
| 111 | - Danh sách gần đây vẫn lưu ở hai file (`recent.json`, `rece | sync.md:9 |
| 113 | ## Chế độ Compare (so sánh hai file VBA, v7.3) | compare.md:23 |
| 114 | - Nút `Compare` ở đầu cửa sổ chuyển sang màn hình `ComparePa | compare.md:24 |
| 115 | - File text (v7.10): tab Compare còn nhận các file text `.tx | compare.md:25 |
| 116 | - Kéo thả (v7.10): thả file từ Explorer vào thẻ (`CardPanel. | compare.md:26 |
| 117 | - `CompareService` export từng file ra thư mục tạm (dùng lại | compare.md:27 |
| 118 | - Chi tiết mở bằng `CompareForm` ở chế độ hai file (construc | compare.md:28 |
| 120 | ## CAD (.dvb): BricsCAD (đã kiểm chứng trên BricsCAD Platinu | cad.md:5 |
| 121 | - `CadHost` nối BricsCAD đang chạy qua COM `BricscadApp.Acad | cad.md:6 |
| 122 | - Export: giống Excel (CP932, CRLF, `.frm` + `.frx`, `ThisDr | cad.md:7 |
| 123 | - Import: sửa trực tiếp project trong BricsCAD (không có bản | cad.md:8 |
| 124 | - Khôi phục backup: gỡ project (`UnloadDVB`), ghi đè file, n | cad.md:9 |
| 125 | - Project khóa mật khẩu của CAD: chưa hỗ trợ (báo lỗi). Mỗi  | cad.md:10 |
| 126 | - Chưa kiểm chứng: compile VBA sau import, file `.dvb` ở chế | cad.md:11 |
| 127 | ## Cài đặt (mockup `Settings1.dc.html`, nút `Cài đặt` ở màn  | settings.md:5 |
| 128 | - Lưu ở `%APPDATA%\VbaSync\settings.json` (`AppSettings`), h | settings.md:6 |
| 129 | - Tone Sáng/Tối (`Palette` chọn bảng màu lúc khởi động, mock | settings.md:7 |
| 130 | - Ngôn ngữ Nhật (`Core/Loc.vb`): mã nguồn vẫn viết tiếng Việ | settings.md:8 |
| 131 | - `Giao diện code`: màu chữ, màu nền, in đậm/nghiêng cho Văn | settings.md:9 |
| 132 | - Cửa sổ Compare tô màu cú pháp VBA bằng `VbaHighlighter` (t | settings.md:10 |
| 133 | - Chưa kiểm chứng: font tỉ lệ (không monospace) kết hợp in đ | settings.md:11 |
| 135 | ## Chưa quyết định (hỏi người dùng trước khi làm phần liên q | decisions.md:5 |
| 136 | - (đã chốt) Backup: thư mục con `.vbasync_backup\yyyyMMdd_HH | decisions.md:6 |
| 137 | - Tên file manifest (giai đoạn 2). | decisions.md:7 |
| 138 | - Nơi lưu danh sách gần đây và log (giai đoạn 1–2). | decisions.md:8 |
| 139 | - Nội dung màn hình `Cài đặt`. | decisions.md:9 |
| 140 | - Ứng dụng CAD có phải BricsCAD không (giai đoạn 6). | decisions.md:10 |
| 142 | ## Đánh số phiên bản (SemVer MAJOR.MINOR.PATCH) | CLAUDE.md:51 |
| 143 | - Từ khi đặt lại về **1.0.0**, đánh số theo SemVer; các ghi  | CLAUDE.md (viết lại có chủ ý: ghi chú phiên bản nay thêm vào docs/spec/CHANGELOG.md) |
| 144 | - MAJOR: thay đổi lớn hoặc phá vỡ tương thích ngược (đặt MIN | CLAUDE.md:53 |
| 145 | - MINOR: thêm tính năng hoặc cải tiến vẫn tương thích (đặt P | CLAUDE.md:54 |
| 146 | - PATCH: sửa lỗi nhỏ hoặc chỉnh sửa không đổi tính năng. | CLAUDE.md:55 |
| 147 | - Mỗi lần ra phiên bản: sửa `<Version>` trong `VbaSync.vbpro | CLAUDE.md (viết lại có chủ ý: ghi chú phiên bản nay thêm vào docs/spec/CHANGELOG.md) |
| 149 | ## Git | CLAUDE.md:58 |
| 150 | - `VbaSync` nằm trong thư mục `GitHub\FEV`. Kiểm tra `git st | CLAUDE.md:59 |
| 151 | - Không commit file trong `test/samples/`. | CLAUDE.md:60 |
| 153 | ## Giai đoạn | CLAUDE.md:62 |
| 165 | - v7.25 màu trạng thái: Đã sửa hổ phách (v7.26: #A86200 trên | CHANGELOG.md:7 |
| 167 | - v7.27 kéo thả: thả vào bất cứ đâu trong cửa sổ (viền xanh  | CHANGELOG.md:9 |
| 169 | - v7.28 nút Xóa chọn (thùng rác, `_btnClean`, Segoe MDL2 U+E | CHANGELOG.md:11 |
| 171 | - v7.30 phiên bản trong Cài đặt: cuối cột tab hiện `VbaSync  | CHANGELOG.md:13 |
| 173 | - v7.31 nhớ cửa sổ: `settings.json` lưu `MainBounds/MainMaxi | CHANGELOG.md:15 |
| 175 | - v7.32 Compare thư mục: thẻ A/B nhận file hoặc thư mục (kéo | CHANGELOG.md:17 |
| 177 | - v7.33 Build Release một file: `build_release.bat` build Re | CHANGELOG.md:19 |
| 179 | - v7.34 tab Compare: cột đầu của danh sách hiện `Tên file` k | CHANGELOG.md:21 |
| 181 | - v7.35: phím Space ở danh sách tab Sync và Compare tick/bỏ  | CHANGELOG.md:23 |
| 183 | - v7.36: caption hai tab đổi thành `SYNC MODE` / `COMPARE MO | CHANGELOG.md:25 |
| 185 | - v7.37 Gần đây theo cặp (thay cho các mô tả cũ về Gần đây ở | CHANGELOG.md:27 |
| 187 | - v7.38 menu chuột phải ở dòng danh sách (`Core/ShellActions | CHANGELOG.md:29 |
| 189 | - v7.39 summary.txt trong mỗi bản backup (`Core/BackupSummar | CHANGELOG.md:31 |
| 191 | - v7.40 tinh chỉnh tone Tối theo báo cáo rà soát tương phản: | CHANGELOG.md:33 |
| 193 | - v7.41 Bộ màu có sẵn (tab Giao diện code) có 4 bộ mỗi tone  | CHANGELOG.md:35 |
| 195 | - v7.42 dọn file thừa, nút xanh lá, bố cục Giao diện code, X | CHANGELOG.md:37 |
| 202 | - v7.42.1 đặt tên bộ màu khi Xuất: bấm `Xuất...` hiện `Forms | CHANGELOG.md:44 |
| 204 | - v7.42.2 sửa lỗi hộp chọn màu (và mọi menu mở từ `DropBox`) | CHANGELOG.md:46 |
| 206 | - v7.42.3 nút đang chọn ở Cài đặt > Chung (Tone, Ngôn ngữ, ` | CHANGELOG.md:48 |
| 208 | - v7.42.4 menu Đổi ▾: mục Chọn khác... đổi thành Chọn file.. | CHANGELOG.md:50 |
| 210 | - v7.42.5 nút chuyển MODE (SegmentedTabs) đổi sang dạng viên | CHANGELOG.md:52 |
| 212 | - v7.42.6 nút Đặt lại thành phần này (Giao diện code) đặt lạ | CHANGELOG.md:54 |
| 214 | - v7.42.19 giờ luôn hiện đủ `HH:mm:ss`: Làm mới (F5/nút) ở S | CHANGELOG.md:56 |
| 216 | - v7.42.18 `vbasync.log` ghi bằng tiếng Anh ở cả giao diện V | CHANGELOG.md:58 |
| 218 | - v7.42.17 tooltip (ToolTip) ở giao diện tiếng Việt vẽ lại b | CHANGELOG.md:60 |
| 220 | - v7.42.16 thẻ Thư mục code (Sync) có nút Copy vuông chỉ có  | CHANGELOG.md:62 |
| 222 | - v7.42.15 file code đổi tiếp từ `<code>\.vbasync_export\` s | CHANGELOG.md:64 |
| 224 | - v7.42.14 nút "Đổi ▼" dời lên góc trên bên phải các thẻ (Sy | CHANGELOG.md:66 |
| 226 | - v7.42.13 Sync: file code (`.bas .cls .frm .frx`) chuyển từ | CHANGELOG.md:68 |
| 228 | - v7.42.12 CAD mở ẩn và tự đóng (`Hosts/CadHost.vb`): BricsC | CHANGELOG.md:70 |
| 230 | - v7.42.11 Compare nhận thêm file `.prm` (loại `PRM`, text C | CHANGELOG.md:72 |
| 232 | - v7.42.8 Cài đặt > Giao diện code: hai nhãn `Bộ màu có sẵn` | CHANGELOG.md:74 |
| 234 | - v7.42.7 báo cáo HTML (ReportBuilder) tô màu cú pháp code b | CHANGELOG.md:76 |
| 236 | - v1.1.0 giao diện UserForm đọc trực tiếp từ `.frx` (không m | frx-layout.md:5 |
| 238 | - v1.1.1: bỏ việc Chọn file đã sửa tự tick .frm khi chỉ dòng | frx-layout.md:7 |
| 241 | - v1.2.0: ẩn dòng `[Giao diện]` ở tab Sync (ExportService.Lo | frx-layout.md:10 |
| 244 | - v1.2.1: gỡ hẳn phần dòng giao diện ở Sync (không còn `AddL | frx-layout.md:13 |
| 247 | - v1.3.0 đọc `.frx` đầy đủ hơn (tab Compare, dòng `[Giao diệ | frx-layout.md:16 |
| 252 | - v1.3.1 kiểm chứng `.frx` của BricsCAD (V19 ja_JP, VBA 32-b | frx-layout.md:21 |
| 255 | - v1.4.0 kiểm chứng nhóm 1 + 2 trên BricsCAD V19 (form thử ` | frx-layout.md:24 |
| 257 | - v1.5.0 nhóm 3 (thử trên BricsCAD V19, bản sao .dvb trong s | frx-layout.md:26 |
| 259 | - v1.6.0 lưới an toàn khi so giao diện `.frx` (không bỏ sót  | frx-layout.md:28 |
| 266 | - v1.7.0 đọc thêm các mục còn thiếu của ActiveX (dò trên bản | frx-layout.md:35 |
| 273 | - v1.8.0 tab Compare so nội dung workbook Excel (giai đoạn 1 | workbook-compare.md:5 |
| 279 | - v1.9.0 so workbook Excel giai đoạn 2 (định dạng và bố cục, | workbook-compare.md:11 |
| 286 | - v1.10.0 so workbook Excel giai đoạn 3 (đối tượng và quy tắ | workbook-compare.md:18 |
| 293 | - v1.11.0 so workbook Excel giai đoạn 4 (`XlsxReader`, thêm  | workbook-compare.md:25 |
| 299 | - v1.12.0 tab Compare nhận `.xls` và file Excel đặt mật khẩu | workbook-compare.md:31 |
| 307 | - v1.12.1 tab Compare nhận thêm file text `.lst` (CP932, cột | CHANGELOG.md:78 |
| 309 | - v1.13.0 hộp thoại tiến độ cho Export, Import (Excel và CAD | progress-cancel.md:5 |
| 314 | - v1.14.0 nút Hủy trên hộp thoại tiến độ (Export, Import Exc | progress-cancel.md:10 |
| 322 | - v1.14.1 sửa nút Hủy của hộp thoại tiến độ bị khung vẽ che  | progress-cancel.md:18 |
| 324 | - v1.15.0 Import CAD (`.dvb`) làm trên bản sao tạm và có nút | progress-cancel.md:20 |
| 327 | - v1.16.0 nút lọc Tất cả ở tab Sync và tab Compare còn trả d | CHANGELOG.md:80 |
| 329 | - v1.17.0 Tùy chọn so sánh ở tab Compare (mockup `docs/mocku | compare-options.md:5 |
| 334 | - v1.17.1 hộp thoại Tùy chọn so sánh chia Frame (mockup `doc | compare-options.md:10 |
| 336 | - v1.17.2 chữ "Mở rộng" ở dòng tóm tắt Tùy chọn so sánh (tab | compare-options.md:12 |
| 338 | - v1.17.3 chữ "Mở rộng" ở dòng tóm tắt Tùy chọn so sánh bỏ g | compare-options.md:14 |
| 340 | - v1.17.4 chữ "Mở rộng" ở dòng tóm tắt Tùy chọn so sánh đổi  | compare-options.md:16 |
| 342 | - v1.18.0 Compare thêm `.py .js .css .html .htm .yaml .yml`  | syntax-highlight.md:5 |
| 344 | - v1.19.0 tô màu nhiều dòng (thay cho câu "chưa hỗ trợ" ở v1 | syntax-highlight.md:7 |
| 346 | - v1.19.1 cửa sổ so sánh: ô Ẩn dòng giống nhau dời lên hàng  | CHANGELOG.md:82 |
| 348 | - v1.19.2 hàng nút điều hướng của cửa sổ so sánh: ô `Ẩn dòng | CHANGELOG.md:84 |

Kết quả kiểm tra: 170 mục đối chiếu; mọi dòng không rỗng của bản cũ còn nguyên văn ở nơi mới, trừ 2 dòng (143, 147) được viết lại có chủ ý; 82/82 số phiên bản vX.Y(.Z) và 643/643 tên đặt trong dấu backtick còn trong CLAUDE.md mới hoặc docs/spec/.
