# Checklist kiểm tra VbaSync (v7.35)

Chỉ test trên bản sao file Excel/CAD, không bao giờ trên file gốc.

## A. Việc Claude đã tự test (kết quả ngày 2026/12/10)

Script chạy bằng PowerShell nạp trực tiếp VbaSync.exe (reflection), không dùng chuột. Cấu hình `%APPDATA%\VbaSync\*.json` được sao lưu trước và khôi phục sau.

| # | Hạng mục | Kết quả |
|---|---|---|
| A1 | Build Debug và Release, không cảnh báo hay lỗi | PASS |
| A2 | Bản dịch: 369 mục, không khóa trùng khác nghĩa, placeholder `{n}` khớp, không lẫn chữ Việt, không rỗng | PASS |
| A3 | Dịch lúc chạy (chế độ Nhật): 11 câu mẫu gồm câu có tham số, câu ghép ` · ` | PASS |
| A4 | Quét mã nguồn tìm chuỗi tiếng Việt chưa có bản dịch: thiếu 1 nhãn Cài đặt, đã thêm. Còn lại là log, tên vùng code hoặc mảnh chuỗi ghép | PASS (sau sửa) |
| A5 | So sánh thư mục: Giống / Khác nhau / Chỉ A / Chỉ B | PASS |
| A6 | So sánh thư mục: bỏ `.frx` `.dvb` `.xlsm`, thư mục ẩn `.`, không đệ quy | PASS |
| A7 | Cảnh báo thư mục con có file; thư mục con rỗng thì không cảnh báo | PASS |
| A8 | File với thư mục báo lỗi; `.xlsm` với `.dvb` không so sánh được | PASS |
| A9 | Diff: sửa, thêm, xóa, di chuyển; bỏ qua hoa thường / khoảng trắng / dòng trống | PASS |
| A10 | Chuẩn hóa: CP932 và UTF-8, CRLF và LF cho cùng kết quả | PASS |
| A11 | Phím Space ở Compare: tick, bỏ tick, dòng Giống không tick, `Xuất HTML (n)` cập nhật | PASS |
| A12 | Excel (file tạo mới, không khóa mật khẩu, 4 component): Export, sửa module, Import, Export lại. Chữ Nhật giữ nguyên, CRLF, class không đổi, compile OK, không sót `EXCEL.EXE` | PASS |
| A13 | Release: chép riêng `VbaSync.exe` (515 KB) vào thư mục trống, mở được, DiffPlex nạp từ resource | PASS |
| A14 | Kéo thả giả lập (gọi `HandleDrop`): xếp A/B theo LastWriteTime, file+thư mục báo lỗi | PASS (từ các đợt trước) |
| A15 | Nhớ vị trí và kích thước cửa sổ chính (bình thường, ngoài màn hình, quá nhỏ, phóng to) | PASS (v7.31) |

Chưa tự test được (lý do):
- Phím Space ở tab Sync: cùng đoạn code với Compare nhưng chưa chạy thử (cần dữ liệu export thật trong tab Sync). Xem B4.
- File mẫu `test\samples\FEV案件管理システム.xlsm` có project khóa mật khẩu, Claude không có mật khẩu nên không export được. Không thử dò mật khẩu.
- BricsCAD: không tự động mở được trong phiên này.

## B. Việc bạn cần kiểm tra bằng tay

Đóng VbaSync, chạy `build.bat`, mở lại. Đánh dấu [x] khi xong.

### B1. Kéo thả bằng chuột thật
- [ ] Tab Sync: kéo 1 file `.xlsm` từ Explorer thả vào chỗ bất kỳ trong cửa sổ. Mong đợi: viền xanh 3px + gợi ý khi rê, thả xong file vào thẻ trái, thư mục `src\<tên file>` tự vào thẻ phải.
- [ ] Tab Sync: thả 2 file hoặc 1 thư mục. Mong đợi: báo lỗi, không đổi thẻ.
- [ ] Tab Compare: thả 2 file cùng loại. Mong đợi: file cũ hơn (LastWriteTime) vào A, mới hơn vào B.
- [ ] Tab Compare: thả 1 file lần lượt: vào A trước, rồi B; thả đúng thẻ nào thì vào thẻ đó.
- [ ] Tab Compare: thả 2 thư mục. Mong đợi: cũ vào A, mới vào B.
- [ ] Tab Compare: thả 1 file + 1 thư mục cùng lúc. Mong đợi: báo "Không thể so sánh file với thư mục...".
- [ ] Mở Explorer bằng quyền Administrator hoặc VbaSync bằng Admin: kéo thả có thể không hoạt động (giới hạn của Windows), ghi lại nếu gặp.

### B2. Hộp thoại chọn thư mục
- [ ] Tab Sync, `Đổi ▾` của thẻ Thư mục code > `Chọn thư mục...`: hộp thoại kiểu Explorer, chọn xong thẻ cập nhật.
- [ ] Tab Compare, `Đổi ▾` > `Chọn thư mục...`: chọn được, thẻ đổi sang cam.
- [ ] Mở lại hộp thoại: có nhớ thư mục đang chọn.

### B3. Tab Compare với thư mục
- [ ] Hai thư mục có file `.bas/.cls/.frm`: danh sách ra đúng Giống / Khác nhau / Chỉ A / Chỉ B.
- [ ] Cột đầu hiện "Tên file". Với 2 file Excel/CAD hiện "Tên component".
- [ ] Thư mục có thư mục con chứa file: dòng đỏ cảnh báo cuối thẻ, đọc không bị cắt.
- [ ] Thư mục chứa `.dvb`/`.xlsm`: các file đó không xuất hiện (đã chốt, không làm).
- [ ] Màu viền thẻ: thư mục cam, Excel xanh lá, CAD xanh biển, file text tím nhạt.
- [ ] Nhấp đúp dòng Khác nhau: mở cửa sổ so sánh đúng cặp file; dòng Chỉ A/Chỉ B: xem hiện gì, ghi lại.

### B4. Tick và Xuất HTML
- [ ] Sync và Compare: bấm dòng bất kỳ (cột nào cũng được) rồi nhấn Space: dòng được tick; nhấn lần nữa thì bỏ tick. Compare: dòng Giống không tick được.
- [ ] Tick bằng chuột ở cột Chọn, bấm nhanh nhiều dòng: không bị hai lần chạm.
- [ ] `Chọn file khác nhau` / `Chọn tất cả` / `Bỏ chọn` ở Compare; `Chọn file đã sửa` ở Sync.
- [ ] Gõ ô tìm làm ẩn dòng đã tick: hiện chữ đỏ "n file đã chọn đang bị ẩn" ở cả hai tab.
- [ ] `Xuất HTML (n)`: lưu file, mở bằng trình duyệt, kiểm tra mục lục, ⏮ ▲ ▼ ⏭, NavBar, `Ẩn dòng giống nhau`, nền trắng, thanh cuộn ngang.

### B5. Giao diện
- [ ] Tone Tối: thẻ tím/cam, pill trạng thái, cột Chọn, cảnh báo đỏ, dòng cảnh báo ẩn đều đọc được.
- [ ] Tiếng Nhật (Cài đặt > Ngôn ngữ > khởi động lại): đi qua Sync, Compare, cửa sổ so sánh, Cài đặt, các hộp thoại. Nhờ người Nhật đọc lại bản dịch (hiện do Claude soạn).
- [ ] Windows scale 125% và 150%: không cắt chữ ở thẻ (đặc biệt dòng cảnh báo, LastWriteTime), nút, danh sách.
- [ ] Nhãn góc dưới trái cửa sổ so sánh với tên file tiếng Nhật dài: không mất chữ, có `...` nếu quá dài.

### B6. Nhớ cửa sổ
- [ ] Đổi kích thước, di chuyển, đóng, mở lại: đúng chỗ. Phóng to rồi đóng, mở lại: phóng to.
- [ ] Cửa sổ Compare cũng nhớ riêng.
- [ ] Đang đặt cửa sổ ở màn hình phụ rồi rút màn hình đó, mở lại: cửa sổ vào màn hình còn lại.

### B7. Bản Release một file
- [ ] Chạy `build_release.bat` (khi VbaSync đang mở: nó tự đóng). Mong đợi: `release\VbaSync.exe` (có thể còn `VbaSync.exe.config`).
- [ ] Chép `VbaSync.exe` sang máy khác chưa cài gì thêm (có .NET Framework 4.8), mở được, so sánh hai file được (chứng tỏ DiffPlex đã nhúng).
- [ ] `build.bat` khi VbaSync đang mở: tự đóng, build xong, hỏi mở lại. Thử cả tình huống đang hiện hộp thoại (hỏi buộc đóng Y/N).

### B8. Excel thật (trên bản sao)
- [ ] File `.xlsm` khóa mật khẩu project: Export, Import hỏi mật khẩu, nhập sai 3 lần thì dừng, không sót `EXCEL.EXE` (kiểm tra Task Manager).
- [ ] File đang mở trong Excel: báo "File đang được mở ở chương trình khác", không đóng Excel của bạn.
- [ ] Import có lỗi compile: vẫn lưu, báo lỗi và vị trí; `Khôi phục backup` quay lại được.
- [ ] Reference MISSING: có hỏi Tiếp tục/Hủy.
- [ ] Export, Import không đổi gì, Export lại: kết quả giống nhau (trên file thật của bạn, bản sao).

### B9. BricsCAD `.dvb` (trên bản sao)
- [ ] Export, sửa, Import, Khôi phục backup (đã kiểm chứng ở giai đoạn 6, nên chạy lại sau các thay đổi gần đây).
- [ ] Chưa kiểm chứng trước đó: compile VBA sau import trên CAD, `.dvb` chỉ đọc, nhiều project cùng tên, project CAD khóa mật khẩu (báo lỗi là đúng).

### B10. Khác
- [ ] Danh sách Gần đây: bấm ✕ chỉ quên mục, menu vẫn mở; Sync và Compare độc lập.
- [ ] Nút thùng rác: xóa chọn ở tab đang mở, không đụng file trên đĩa.
- [ ] Hiệu năng: thư mục vài trăm file, file VBA lớn; ghi lại nếu chậm hoặc treo.

### B11. Gần đây theo cặp (v7.37)
- [ ] Sync: thả file chưa từng dùng: thẻ phải trống, dòng gợi ý `Bấm Đổi rồi chọn Mặc định...`; Đổi (thẻ phải) > `Mặc định` điền `src\<tên file>` cạnh file.
- [ ] Sync: Export/Import một cặp, thả lại file đó: thẻ phải tự nạp thư mục đã nhớ. Menu Đổi ở hai thẻ giống nhau, nhãn [Excel]/[CAD] có màu, ✕ xóa nguyên cặp.
- [ ] Compare: chọn hai file rồi chưa So sánh: Gần đây chưa có cặp; bấm So sánh: có cặp A ⇄ B; chọn cặp từ menu nạp cả hai thẻ; ✕ xóa nguyên cặp; mục lẻ cũ biến mất.
- [ ] Menu ở tone Tối: nhãn màu đọc được.

### B12. Menu chuột phải ở dòng (v7.38)
- [ ] Sync: chuột phải dòng: Mở file mở đúng ứng dụng mặc định, Mở thư mục chứa file chọn sẵn file trong Explorer, Sao chép đường dẫn dán ra đúng; Enter và Ctrl+C trên danh sách; dòng Đã xóa thì Mở file mờ. Thẻ Thư mục code không còn nút Mở.
- [ ] Compare thư mục: dòng Chỉ có ở A/B thì mục bên kia mờ; Compare Excel/CAD không có Mở file.
- [ ] Tone Tối và tiếng Nhật: menu đọc được.

### B13. summary.txt và hộp thoại Khôi phục (v7.39)
- [ ] Import có tick Backup: hộp thoại có ô Ghi chú; nhập ghi chú, Có. Mở `.vbasync_backup\<ngày giờ>\summary.txt` bằng Notepad: đủ ghi chú, danh sách file, dòng Kết quả.
- [ ] Import lỗi hoặc hủy giữa chừng (ví dụ nhấn Hủy ở hộp thoại mật khẩu): summary ghi Lỗi / Hủy giữa chừng.
- [ ] Khôi phục backup: cột Lý do, Ghi chú, Kết quả đúng; nút Xem Summary mở đúng summary.txt của dòng đang chọn (mờ ở bản cũ không có summary); sau khi khôi phục có thêm bản An toàn ghi `Trước khi khôi phục bản ...`.
- [ ] Tone Tối và tiếng Nhật: hộp thoại xác nhận và Khôi phục đọc được, ô ghi chú đúng màu.

### B14. Tone Tối tinh chỉnh và bộ màu có sẵn (v7.40)
- [ ] Tone Tối: nút Export, Import (Excel và CAD) chữ trắng đọc rõ; viền thẻ, nút, ô nhập thấy rõ hơn; dòng đang chọn trong danh sách dễ thấy; nút mờ vẫn phân biệt được.
- [ ] Tone Tối, cửa sổ Compare, Ctrl+F: kết quả hiện tại có viền cam và chữ code đọc được (chưa chụp thử cửa sổ này).
- [ ] Hộp thoại Xác nhận import ở tone Tối và Sáng: ô Ghi chú có viền đồng bộ với các ô khác.
- [ ] Cài đặt, Giao diện code: danh sách Bộ màu có sẵn có 2 mục theo tone; chọn GitHub Light / GitHub Dark thì khung xem trước và khung Compare đổi màu; chỉnh tay một màu thì ô hiện Tùy chỉnh; bấm Lưu rồi mở lại Compare thấy đúng màu.

### B15. Bộ màu có sẵn 4 kiểu mỗi tone (v7.41)
- [ ] Tone Sáng: menu Bộ màu có sẵn đúng thứ tự VS Code Light, GitHub Light, Xcode Light, Solarized Light; tone Tối: VS Code Dark, GitHub Dark, Night Owl, Ayu Mirage. Chọn từng bộ: khung xem trước đổi màu; Lưu rồi mở Compare thấy đúng màu.
- [ ] Khôi phục mặc định: Sáng về VS Code Light, Tối về VS Code Dark.

### B16. v7.42: dọn file thừa, Xuất/Nhập bộ màu, cài đặt mới
- [ ] Export vào thư mục có file thừa (xóa một component trong bản sao Excel rồi Export): hộp thoại dọn file thừa hiện đúng hai nhóm; `Export (Xóa file)` đưa file vào Thùng rác, thư mục `.vbasync_backup` còn nguyên; `Export (Không xóa file)` giữ file; `Hủy` không ghi gì.
- [ ] Thư mục không có file thừa: Export như cũ, không hiện hộp thoại.
- [ ] Hộp thoại thông báo, xác nhận, mật khẩu: nút chính xanh lá ở cả tone Sáng và Tối.
- [ ] Giao diện code: Font và Cỡ chữ ở hàng trên cùng; Xuất... / Nhập... ở góc dưới bên trái.
- [ ] Xuất bộ màu ra file, sửa tên, Nhập lại: hiện ở "Bộ màu của tôi", chọn áp được, ✕ xóa được; thử file JSON sai (báo một dòng); thử file tone khác.
- [ ] Tab Chung: Giữ log, Mở thư mục log, số dòng quanh khác biệt; sau Lưu, `Ẩn dòng giống nhau` ở cửa sổ so sánh và báo cáo HTML dùng đúng số dòng.
- [ ] (v7.42.1) Xuất...: hộp thoại đặt tên hiện trước hộp thoại Lưu file; để trống thì báo đỏ; tên có ký tự `/ \ :` vẫn nhập được, tên file gợi ý thay bằng `_`; Nhập lại file đó thì "Bộ màu của tôi" hiện đúng tên đã đặt (không phải tên file), kể cả khi đã đổi tên file.
- [ ] (v7.42.2) Giao diện code: bấm ô Màu chữ / Màu nền, chọn màu, bấm OK (hoặc Hủy) một lần là hộp chọn màu đóng ngay, không hiện lại; ô Bộ màu có sẵn / Font / Cỡ chữ mở menu một lần.
- [ ] (v7.42.3) Cài đặt > Chung: nút Tone và Ngôn ngữ đang chọn có nền xanh nhạt + viền dày 3px, nút còn lại nền thường, ở cả tone Sáng và Tối; bấm đổi qua lại thì đổi theo.
- [ ] (v7.42.4) Menu Đổi: thẻ File VBA (Sync) và thẻ A/B (Compare) có mục `Chọn file...`; thẻ Thư mục code (Sync) có `Chọn thư mục...`; bản Nhật hiện đúng ファイルを選択... / フォルダーを選択...; mở hộp thoại tương ứng như trước.
- [ ] (v7.42.5) Nút chuyển SYNC MODE / COMPARE MODE: dạng viên thuốc viền xanh, ô đang chọn tô đặc, ô kia chữ xanh; rê chuột ô kia nền xanh nhạt; mờ khi đang bận; đúng ở cả tone Sáng và Tối; thanh tiêu đề không bị lệch.
- [ ] (v7.42.6) Giao diện code: chọn bộ Solarized Light, sửa màu Chú thích, bấm `Đặt lại thành phần này` thì về màu Solarized (không về VS Code); các thành phần khác không đổi; mở Cài đặt lúc đang Tùy chỉnh thì nút về VS Code.
- [ ] (v7.42.7) Xuất HTML (Sync và Compare): code trong báo cáo có màu VS Code Light (từ khóa xanh dương, chú thích xanh lá, chuỗi đỏ nâu, số xanh ngọc) dù app đang tone Tối hoặc Giao diện code khác; đoạn khác biệt trong dòng vẫn có nền xanh nhạt; chọn/copy code vẫn đúng chữ.
- [ ] (v7.42.19) Sync: bấm Làm mới hoặc F5 thì thanh trạng thái hiện `Đã làm mới danh sách lúc hh:mm:ss`. Cửa sổ so sánh chi tiết (Sync, nhấp đúp dòng): bấm Làm mới hoặc F5 thì hiện `Đã làm mới lúc hh:mm:ss`, thẻ Cũ ghi `đọc lúc hh:mm:ss`. Sau Export/Import thông báo có giây; mở file đã export thì `Export lần cuối hh:mm:ss`; hộp thoại Khôi phục cột Thời điểm có giây; hộp thoại dọn file thừa có giây. Giao diện tiếng Nhật: câu Làm mới hiện đúng bản dịch.
- [ ] (v7.42.18) Làm vài thao tác (Export, Import, So sánh, Lưu cài đặt) rồi mở `vbasync.log` bằng Notepad: các dòng mới bằng tiếng Anh (ví dụ `Export done: 77 components, ...`), không có ô vuông; dòng cũ vẫn tiếng Việt; chuyển giao diện tiếng Nhật thì dòng mới vẫn tiếng Anh.
- [ ] (v7.42.17) Giao diện tiếng Việt: rê chuột vào nút thư mục (thẻ File VBA), nút Copy (thẻ Thư mục code), nút Cài đặt, nút Xóa chọn; tooltip hiện font Arial, chữ Việt có dấu không lỗi; thử thêm tooltip ở Cài đặt và cửa sổ Compare (nút Đầu/Trước/Sau/Cuối). Giao diện tiếng Nhật: tooltip vẫn đọc được.
- [ ] (v7.42.16) Thẻ Thư mục code: nút Copy (biểu tượng hai tờ giấy) bên trái "Đổi ▼"; mờ khi chưa chọn thư mục; bấm thì dán (Ctrl+V) ra `<thư mục code>\.AllowedFolder` đúng; thanh trạng thái báo "Đã sao chép đường dẫn"; rê chuột hiện gợi ý; đúng ở tone Tối và ngôn ngữ Nhật.
- [ ] (v7.42.15) Export vào `src\tên_file` (trên BẢN SAO): file `.bas .cls .frm .frx` nằm trong `src\tên_file\.AllowedFolder\.vbasync_export\`; `.vbasync.json`, `.vbasync_base`, `.vbasync_backup` vẫn ở `src\tên_file`; danh sách, trạng thái, Import, chuột phải (Mở file, Mở thư mục chứa file), Xem khác biệt, Xuất HTML đều đọc đúng thư mục mới. Thư mục cũ có file ở `.vbasync_export` trực tiếp: danh sách trống tới khi Export lại.
- [ ] (v7.42.14) Các thẻ: "Đổi ▼" ở góc trên bên phải ở cả SYNC MODE (File VBA, Thư mục code) và COMPARE MODE (File A, File B), menu Đổi vẫn mở đúng chỗ, kéo thả vào thẻ vẫn nhận; đường dẫn dài và dòng cảnh báo (thư mục có thư mục con) không bị cắt sớm; thu nhỏ cửa sổ thì nút vẫn dính góc phải. Nút thư mục ở thẻ File VBA: bấm mở Explorer và chọn sẵn file VBA; mờ khi chưa chọn file; rê chuột hiện gợi ý; đúng ở tone Tối và ngôn ngữ Nhật.
- [ ] (v7.42.13) Sync, trên BẢN SAO: Export vào thư mục `src\tên_file`: file `.bas .cls .frm .frx` nằm trong `src\tên_file\.vbasync_export\`, thư mục `src\tên_file` chỉ có `.vbasync.json`, `.vbasync_base`, `.vbasync_export` (và `.vbasync_backup` sau khi Import có backup). Sửa một file trong `.vbasync_export` thì danh sách báo Đã sửa; thêm file `.bas` mới vào đó thì báo Mới; Import đúng; chuột phải `Mở file` và `Mở thư mục chứa file` mở đúng `.vbasync_export`; `Xem khác biệt` và Xuất HTML (Sync) vẫn đúng. Thư mục có file code cũ ở cấp trên: danh sách trống tới khi Export lại.
- [ ] (v7.42.12) CAD mở ẩn, chỉ thử trên BẢN SAO .dvb: (a) tắt BricsCAD, bấm Export file .dvb: không có cửa sổ BricsCAD nào hiện trên màn hình/taskbar (có thể thoáng hiện vài giây lúc khởi động), export xong BricsCAD tự đóng, Task Manager không còn `bricscad.exe`. (b) Mở BricsCAD bằng tay rồi Export/Import: BricsCAD của bạn vẫn mở và hiện bình thường sau khi xong. (c) Import ở dạng ẩn: file .dvb được lưu, compile báo đúng, BricsCAD tự đóng. (d) Compare hai file .dvb khi BricsCAD tắt: ra kết quả, không sót `bricscad.exe`. (e) Khôi phục backup .dvb khi BricsCAD tắt: không tự mở BricsCAD.

### B17. Giao diện UserForm từ .frx (v1.1.0)
- [ ] Trên BẢN SAO file có UserForm: Export, rồi sửa `.frx` bằng cách export lại từ Excel đã đổi vị trí/Caption một control (hoặc thay `.frx` đã sửa vào `.AllowedFolder\.vbasync_export`). Danh sách Sync có dòng `<tên> [Giao diện]` ngay dưới `.frm`, cột Loại `Giao diện (.frx)`, cột Dòng `n control`, Trạng thái Đã sửa; ô Chọn hiện "—", bấm hoặc Space không tick được.
- [ ] (v1.1.1) `Chọn file đã sửa` KHÔNG tick `.frm` chỉ vì dòng giao diện Đã sửa; `Chọn tất cả` / `Bỏ chọn` không đụng dòng giao diện; `Import (n)` và `Xuất HTML (n)` không đếm dòng giao diện. Import `.frm` xong thì dòng giao diện về Không đổi.
- [ ] Nhấp đúp dòng giao diện hoặc `Xem khác biệt`: cửa sổ so sánh chỉ có thuộc tính control (Left/Top/Width/Height/Caption/Font/màu...), chỉ đúng các thuộc tính đã đổi được tô; nút `← Import file này` mờ; Xuất HTML trong cửa sổ đó chạy được.
- [ ] Chuột phải dòng giao diện: Mở thư mục chứa file / Sao chép đường dẫn trỏ đúng `.frx`.
- [ ] Thư mục đã Export bằng bản cũ (chưa có `.frx` trong `.vbasync_base`): dòng giao diện là Không đổi; sau một lần Export thì so được.
- [ ] Tab Compare: hai file Excel có UserForm (hoặc hai thư mục có `.frm` + `.frx`) có thêm dòng `[Giao diện]`; Khác nhau khi giao diện khác. Giao diện tiếng Nhật: tên loại và thông báo hiện bản dịch.


- [ ] (v1.2.0) Sync: danh sách KHÔNG có dòng [Giao diện] (các mục B17 về Sync không còn áp dụng); tab Compare vẫn có dòng [Giao diện] cho mỗi UserForm.

- [ ] (v1.2.1) Sync vẫn hoạt động như trước 1.1.0: Export, danh sách, Import, Xem khác biệt, Khôi phục backup; thư mục .vbasync_base chỉ chứa file text (không có .frx).

- [ ] (v1.3.0) Tab Compare, trên BẢN SAO hai file Excel có UserForm dùng MultiPage/TabStrip/Image/ScrollBar/SpinButton và ActiveX (ListView, TreeView, DTPicker...): sửa vài thuộc tính trong Excel rồi so sánh, dòng `[Giao diện]` báo đúng thuộc tính đã sửa; lưu lại file mà không sửa gì thì dòng giao diện vẫn Giống nhau (không còn báo `Data` của ActiveX đổi).

- [ ] (v1.3.1) Tab Compare với hai bản sao `.dvb` có UserForm (đã sửa giao diện ở một bản trong BricsCAD): dòng `[Giao diện]` báo đúng thuộc tính đã sửa, Font hiển thị đúng.

- [ ] (v1.4.0) Tab Compare với hai bản sao `.dvb` có UserForm dùng MultiPage/TabStrip/ListView/TreeView...: sửa thuộc tính trong BricsCAD (kể cả TripleState, Alignment của CheckBox, ColumnHeads của ListBox), so sánh thì dòng `[Giao diện]` báo đúng; lưu lại `.dvb` mà không sửa gì (mở BricsCAD lần khác) thì dòng giao diện vẫn Giống nhau.

- [ ] (v1.5.0) Tab Compare với hai bản sao `.dvb` (hoặc `.xlsm`) có UserForm dùng CommonDialog/WebBrowser: sửa DialogTitle, Filter, InitDir, CancelError... trong BricsCAD rồi so sánh, dòng `[Giao diện]` báo đúng tên thuộc tính và giá trị mới.

- [ ] (v1.6.0) Tab Compare, so hai thư mục (bản sao) chứa cùng UserForm `.frm` + `.frx`: (a) form có control lạ (ví dụ MSFlexGrid từ file cũ) hiện tên `... · chưa hỗ trợ`; sửa control đó rồi so: dòng `[Giao diện]` Khác nhau, mở chi tiết thì thanh dưới báo `Có khác nhau (chưa đọc được cụ thể): tên control` (chữ đỏ), Xuất HTML có câu này ở dòng tóm tắt; (b) thay `.frx` bằng file hỏng thì vẫn có dòng `[Giao diện]` và báo khác nhau; (c) giao diện tiếng Nhật hiện bản dịch.

- [ ] (v1.7.0) Tab Compare, form có ListView/StatusBar/Toolbar/TabStrip CC/DTPicker/MonthView/UpDown (bản sao): đổi Font của control (chọn font mới trong cửa sổ Properties), thêm/sửa cột, panel, nút, tab, đổi màu lịch, CustomFormat, Wrap của UpDown; so sánh thì dòng `[Giao diện]` hiện đúng tên thuộc tính (ví dụ `Column(1).Width`, `Panel(1).Text`, `Font.Name`); lưu lại không sửa gì thì Giống nhau.

- [ ] (v1.8.0) Tab Compare, hai bản sao file Excel (`.xlsx` hoặc `.xlsm`): (a) mở rồi lưu lại không sửa → mọi dòng `[Workbook]`, `[Tên vùng]`, `[Sheet] ... · Giá trị`, `[Khác]` đều Giống nhau; (b) sửa giá trị ô, công thức, thêm/sửa tên vùng, thêm/ẩn/đổi màu tab sheet → dòng tương ứng Khác nhau, mở chi tiết thấy đúng ô/tên; (c) đổi định dạng ô hoặc độ rộng cột → chỉ dòng `[Khác]` Khác nhau, thanh dưới ghi tên sheet; (d) chọn file `.xlsx` bằng Đổi ▾ và kéo thả được; (e) file có mật khẩu mở → dòng `[Khác]` báo không đọc được.
- [ ] (v1.9.0) Tab Compare, hai bản sao file Excel: sửa một ô (đậm, màu nền, viền, định dạng số), gộp ô, đổi độ rộng cột/chiều cao hàng, ẩn hàng/cột, đổi hướng giấy, zoom, Protect sheet → xuất hiện dòng `[Sheet] <tên> · Định dạng` khác nhau, mở chi tiết thấy đúng dòng `A1 : ...`, `Cột ...`, `Hàng ...`, `Ô gộp ...`, `In ấn : ...`; lưu lại không sửa thì dòng này Giống nhau
- [ ] (v1.10.0) Tab Compare, hai bản sao file Excel: thêm định dạng có điều kiện, kiểm tra dữ liệu (danh sách), liên kết, ghi chú, bảng, hình có chữ, biểu đồ, xóa/di chuyển một ảnh → dòng `[Sheet] <tên> · Đối tượng` khác nhau, mở chi tiết thấy đúng dòng `Định dạng có điều kiện`, `Kiểm tra dữ liệu`, `Liên kết`, `Ghi chú`, `Bảng`, `Hình ...`; lưu lại không sửa thì dòng này Giống nhau
- [ ] (v1.11.0) Tab Compare, hai bản sao file Excel: thêm nút gán macro, checkbox có ô liên kết, thanh dữ liệu, ghi chú chuỗi, pivot table → dòng `[Sheet] <tên> · Đối tượng` hiện `Hình VML [Button] ... FmlaMacro=...`, `Mở rộng (conditionalFormattings)`, `Ghi chú chuỗi`, `Pivot`, `Pivot cache`; lưu lại không sửa thì Giống nhau
- [ ] (v1.12.0) Tab Compare: (a) chọn hai bản sao `.xls` giống nhau → mọi dòng Giống nhau; (b) một file `.xlsx` hoặc `.xls` đặt mật khẩu mở → hiện hộp thoại "File Excel đặt mật khẩu mở", nhập đúng thì so sánh được, nhập sai 3 lần hoặc bấm Hủy thì báo lỗi; (c) so `.xlsx` với `.xls` cùng nội dung → có khác biệt do định dạng; (d) sau khi so không còn EXCEL.EXE
- [ ] (v1.12.1) Tab Compare: chọn/kéo thả hai bản sao `.lst` (hoặc `.cui`) → nhận được, so từng dòng, chữ Nhật không vỡ; hai bản giống nhau thì Giống nhau
- [ ] (v1.13.0) Export, Import, Compare (hai file Excel hoặc CAD; thử cả file lớn như 耐震計算ソフト): sau khoảng 0,5 giây hiện hộp thoại giữa cửa sổ, nền che mờ; danh sách bước ✔ xong / ▶ đang chạy (kèm `i/n · tên`) / bước chờ thụt lề không icon; % tăng dần; xong thì hộp thoại tự đóng. (a) thử tab Compare hai thư mục và hai file text: không hiện hộp thoại; (b) file có mật khẩu mở hoặc project khóa: hộp thoại ẩn khi hiện hộp mật khẩu rồi hiện lại, việc nhập mật khẩu tự động vẫn chạy được; (c) tone Tối và giao diện tiếng Nhật hiện đúng; (d) kéo cửa sổ khi đang chạy thì lớp che mờ đi theo.
- [ ] (v1.14.0) Bấm Hủy trên hộp thoại tiến độ: (a) Export giữa chừng → báo `Đã hủy export`, thư mục code và manifest không đổi, không sót EXCEL.EXE; (b) Import Excel → hỏi xác nhận; Có thì báo `Đã hủy import`, file VBA gốc giống hệt trước (so ngày giờ/băm), thư mục code không đổi, `summary.txt` của backup ghi "Hủy giữa chừng"; Không thì tiếp tục chạy; (c) Compare hai file lớn hoặc `.xls`/file mật khẩu → báo `Đã hủy so sánh`, kết quả cũ trên bảng giữ nguyên; (d) bấm Hủy lúc Excel đang mở file lâu: sau tối đa 3 giây Excel do VbaSync mở bị đóng, Excel của bạn đang mở thì không bị đụng; (e) Import `.dvb`: hộp thoại không có nút Hủy; (f) Import xong thì file gốc được thay bằng File.Replace, không còn file `.vbasync_tmp` cạnh file gốc.
- [ ] (v1.14.1) Nút Hủy trên hộp thoại tiến độ hiện đủ, không bị che phần trên (Export, Import, Compare).
- [ ] (v1.15.0) Import `.dvb` (bản sao): (a) Import thường → file `.dvb` được cập nhật, compile báo đúng, Export lại thấy code mới; (b) bản gốc đang nạp trong BricsCAD của bạn (không có thay đổi chưa lưu) → sau Import bản gốc bị gỡ khỏi BricsCAD, thanh trạng thái ghi "Project .dvb đã gỡ khỏi BricsCAD, hãy nạp lại nếu cần", BricsCAD của bạn vẫn mở; (c) bản gốc có thay đổi chưa lưu → bị từ chối, không gỡ gì; (d) bấm Hủy giữa chừng (hộp thoại xác nhận, Có) → file `.dvb` gốc giống hệt trước; BricsCAD do VbaSync mở đã đóng; (e) bấm Hủy lúc BricsCAD đang khởi động → sau tối đa 3 giây tiến trình BricsCAD do VbaSync mở bị dừng, BricsCAD của bạn không bị đụng.
- [ ] (v1.16.0) Tab Sync: sau Export, bấm tiêu đề cột (Tên file, Trạng thái...) để sắp xếp, rồi bấm nút lọc Tất cả → mũi tên sắp xếp biến mất và danh sách về đúng thứ tự lúc Export xong; dấu tick và dòng đang chọn được giữ. Tab Compare: tương tự, về thứ tự lúc Compare xong.
- [ ] (v1.17.0) Tab Compare, Tùy chọn so sánh: (a) dòng tóm tắt dưới hai thẻ đổi theo loại file (Excel / CAD / text, thư mục), bấm Mở rộng mở hộp thoại, OK xanh lá; (b) Excel: bỏ tick Workbook thì 3 mục con mờ, bỏ hết ba đối tượng thì OK mờ; (c) so hai file Excel chỉ chọn Workbook (không hiện bước đọc code, không mở Excel với .xlsm) và chỉ chọn Code (không đọc workbook); (d) Dòng chú thích, comment với .bas (dòng bắt đầu bằng ' hoặc Rem), .lsp (;), .cui (<!-- -->): file chỉ khác dòng chú thích hiện Giống nhau; chú thích cuối dòng code vẫn là Khác nhau; (e) mở cửa sổ chi tiết từ tab Compare: không còn hàng Bỏ qua, dòng chú thích không tô màu; Xuất HTML ghi các mục đã bỏ qua; (f) đổi tùy chọn sau khi đã so sánh thì thanh trạng thái nhắc bấm So sánh; mở lại tool vẫn nhớ tùy chọn; (g) tone Tối và tiếng Nhật.
- [ ] (v1.17.1) Hộp thoại Tùy chọn so sánh: tiêu đề "Loại file so sánh: ..." đúng theo loại file (Excel, CAD, Text/thư mục), hai nhóm nằm trong Frame có viền, mặc định chỉ Code bật (bấm Đặt lại mặc định để về mặc định), tick Workbook thì ba mục con bật.
- [ ] (v1.17.2) Tab Compare: chữ "Mở rộng" ở dòng tóm tắt không đậm và nằm giữa chiều cao khung.
- [ ] (v1.17.3) Tab Compare: chữ "Mở rộng" không có gạch chân.
- [ ] (v1.17.4) Tab Compare: dòng tóm tắt có nút "Tùy chọn" (icon thanh trượt) nằm giữa chiều cao khung, bấm mở hộp thoại, rê chuột hiện gợi ý, mờ khi đang so sánh; icon hiện đúng trên máy của bạn (nếu thiếu font thì hiện ⚙).

- [ ] v1.18.0: Tab Compare chọn 2 file `.py` (rồi `.js .css .html .yaml`): so sánh được, nhấp đúp mở cửa sổ chi tiết, code tô màu đúng ngôn ngữ (từ khóa, chú thích, chuỗi, số); `.txt` không tô màu; Excel/CAD vẫn tô kiểu VBA. Xuất HTML có tô màu. Tùy chọn "Dòng chú thích" bỏ qua `#` ở `.py/.yaml`, `//` ở `.js`.

- [ ] v1.19.0: so sánh hai file có `"""..."""` nhiều dòng (.py), `/* ... */` nhiều dòng (.sql .js .css), `<!-- ... -->` nhiều dòng (.html), here-string/`<# #>` (.ps1), block scalar `|` (.yaml): các dòng giữa tô đúng màu chuỗi/chú thích ở cả hai bên, kể cả khi bật "Ẩn dòng giống nhau" và trong báo cáo HTML.

- [ ] v1.19.1: cửa sổ so sánh: ô Ẩn dòng giống nhau nằm cùng hàng với ⏮ ▲ ▼ ⏭ và 
 / tổng; tick vẫn ẩn dòng giống nhau; cửa sổ hai file không còn hàng trống bên dưới.

- [ ] v1.19.2: cửa sổ so sánh: `n / tổng`, `Ẩn dòng giống nhau` và `File x / Y` cùng một trục giữa với các nút; hai nhãn in đậm cùng cỡ; ô tick cách `n / tổng` 64px; thử cả tab Sync và Compare, tone Tối, tiếng Nhật.
- [ ] v1.19.3: Cài đặt > Giao diện code: Font chữ code thẳng cột Màu chữ, Cỡ chữ thẳng cột Màu nền; cột trái và nút Xuất/Nhập rộng hơn, hai nút vừa khít bề ngang cột trái; Xem trước không bị cắt; thử tone Tối, tiếng Nhật.
- [ ] v1.19.4: Cài đặt: chân cửa sổ có `Check for Update` (xanh, gạch chân) ở góc trái, nút `Khôi phục mặc định` thẳng mép trái khung nội dung; ba dòng `VbaSync / Version / Build` và `Check for Update` giữ tiếng Anh khi đổi sang Việt/Nhật; nút Khôi phục/Hủy/Lưu vẫn đổi ngôn ngữ; thử tone Tối.
- [ ] v1.19.5: Cài đặt: khối `VbaSync / Version / Build` nằm gần `Check for Update` (khoảng ~24px), không chạm chữ xanh, không bị cắt ở đáy cửa sổ; thử tone Tối.
- [ ] v1.20.0: tạo Release thử `vbasync-v<số lớn hơn>` trên GitHub kèm `VbaSync.exe` và `VbaSync.exe.sha256` từ `build_release.bat`; trên BẢN SAO exe ở thư mục ghi được: Cài đặt > Check for Update hiện hộp xác nhận, bấm Có thì tải, app khởi động lại đúng phiên bản mới, còn `VbaSync.exe.bak`; thử khi đang là bản mới nhất, khi mất mạng, khi thư mục không ghi được, khi `.sha256` sai (phải bị chặn), thử tiếng Nhật.
- [ ] v1.20.1: chạy bản sao exe 1.20.0 ở thư mục ghi được, Cài đặt > Check for Update phải báo có bản 1.20.1; bấm Có thì tải, tự khởi động lại thành bản 1.20.1, còn `VbaSync.exe.bak` là bản 1.20.0.
- [ ] v1.20.2: chế độ Sáng: các nút Làm mới (F5), So sánh (F5), Xem khác biệt, Xuất HTML (khi bật), Lưu trong Cài đặt có màu xanh lá giống nút OK, chữ trắng đọc rõ; nút chưa bật vẫn xám, nút bị mờ vẫn mờ; chế độ Tối không đổi màu.
- [ ] v1.20.3: chế độ Tối: Làm mới (F5), So sánh (F5), Xem khác biệt, Xuất HTML (khi bật), Lưu trong Cài đặt cùng màu xanh lá với nút OK; nút chưa bật vẫn xám.
- [ ] v1.20.4: Làm mới (F5) ở tab Sync và cửa sổ so sánh: không tô nền, viền và chữ xanh lá, cả Sáng và Tối; rê chuột/nhấn có phủ nhẹ; khi bị tắt thì mờ; icon ↻ trong cửa sổ so sánh vẫn đúng chỗ; chữ xanh đọc rõ trên nền Tối.
- [ ] v1.20.5: Làm mới (F5), Xem khác biệt, Xuất HTML ở tab Sync, tab Compare và cửa sổ so sánh: không tô nền, viền và chữ xanh (Sáng #166A3F, Tối #4CC38A); Xem khác biệt/Xuất HTML khi chưa bật vẫn là nút thường xám, khi bật đổi sang viền xanh; rê chuột và nhấn có phủ nhẹ; icon ↻ đúng chỗ; So sánh (F5) và Lưu vẫn xanh đặc.
- [ ] v1.20.6: Check for Update: hộp thoại có bản mới hiện 3 dòng; bấm Có, sau khi ứng dụng khởi động lại hiện đúng một lần `Bạn đã cập nhật bản mới nhất (Version x)` (x = số bản mới); mở VbaSync bình thường không hiện; thử tiếng Nhật.
- [ ] v1.21.0: Compare: mở file .md thấy tô màu Markdown và ô "{ } Tự động: Markdown"; mở file .txt chứa VBA, chọn VBA thì tô màu, chọn Tự động thì hết; lựa chọn giữ khi bấm File sau/trước; Xuất HTML ra đúng màu theo ngôn ngữ đã chọn; đổi sáng/tối và tiếng Nhật không lỗi.
- [ ] v1.22.0: Compare: chuột phải dòng khác biệt thuộc sheet Excel có mục Preview…, dòng code VBA thì không có; Preview ô hiện đúng ô và Hiện công thức; Preview UserForm vẽ đúng vị trí, Chồng lớp, bấm control chọn dòng bảng và ngược lại, Trước/Sau; Định dạng/Đối tượng hiện bảng thành phần khác; đổi sáng/tối và tiếng Nhật không lỗi; mở nhiều cửa sổ Preview một lúc.
- [ ] v1.22.1: nhấp đúp dòng khác nhau ở tab Compare mở được cửa sổ so sánh (không báo lỗi); chuột phải dòng khác biệt thuộc sheet/giao diện có Preview…
- [ ] v1.23.0: Preview dòng Định dạng: lưới hiện đúng nền/viền/đậm/căn lề/ô gộp/độ rộng cột/chiều cao hàng, thử dòng Cột, Hàng, Ô gộp; Preview dòng Hình (Đối tượng): khung hình đúng vị trí tương đối, Chồng lớp, Trước/Sau; dòng không có neo chỉ hiện bảng; sáng/tối và tiếng Nhật.
- [ ] v1.24.0: Preview (chuột phải) cho Định dạng có điều kiện, Kiểm tra dữ liệu, Ghi chú, Liên kết, Bảng, Bộ lọc, Sắp xếp, Danh sách sheet (thanh tab), Tên vùng: thẻ hiện đúng Cũ | Mới, màu thêm/bỏ/đổi, cuộn được khi dài, nút Trước/Sau; dòng hình có neo vẫn vẽ khung như 1.23; biểu đồ hiện loại/tiêu đề ở dòng ghi chú; nhấp đúp vẫn chọn từ; sáng/tối và tiếng Nhật.
- [ ] v1.25.0: Preview mở bằng chuột phải: tiêu đề "Khối x / n" với n trùng số ở thanh điều hướng Compare (ví dụ 88), khối mở đúng khối chứa dòng đã chuột phải; khối nhiều dòng (ví dụ nhiều dòng `Ô gộp` liền nhau) ghi "· k dòng", bảng hiện đủ các dòng, Trước/Sau nhảy theo khối; thử Ô trong sheet, Định dạng, Hình, thẻ (định dạng có điều kiện, ghi chú...), Danh sách sheet.
- [ ] v1.26.0: cửa sổ Compare: nút "Preview" nằm ngay sau dòng chữ ở góc dưới bên trái, hiện với mục Excel/giao diện và ẩn với code VBA; bấm mở Preview ở khối đang chọn (số trùng 1 / N); mờ khi mục không có khác biệt; tên mục dài vẫn thấy nút; sáng/tối và tiếng Nhật.
- [ ] v1.27.0: Preview Định dạng: cột Thành phần hiện tên đầy đủ (Căn lề, Bảo vệ ô, Màu nền, Đường viền...); lưới hiện giá trị thật của ô, số căn phải, tích "Hiện địa chỉ ô" thì về địa chỉ; ô gộp hiện giá trị ô đầu; so khớp với Excel gốc; sáng/tối và tiếng Nhật.
- [ ] v1.27.1: chân trang cửa sổ Compare không bị dãn cao (cả khi chọn mục Excel có nút Preview và mục code VBA); nút Preview cùng kiểu với nút Xuất HTML (viền xanh, chữ đậm).
- [ ] v1.28.0: cài đặt ngôn ngữ Nhật rồi mở lại: nút Preview đứng trước HTML出力 ở cửa sổ Compare, chân trang bình thường; tên mục "[シート] ... · 値/書式/オブジェクト" ở danh sách so sánh, tiêu đề cửa sổ Compare/Preview và dòng chữ chân trang; cột loại tiếng Nhật; nút Preview 前へ/次へ/閉じる; thẻ (kiểm tra dữ liệu...) tiếng Nhật. Còn tiếng Việt: nội dung dòng Cột/Hàng/Ô gộp trong khung diff (dữ liệu).
- [ ] v1.29.0: ngôn ngữ Nhật, so sánh 2 file Excel: mục Định dạng hiện 列/行/結合セル/幅/配置/保護..., đoạn tô khác biệt vẫn đúng; mở Preview vẫn vẽ đúng (đọc hàng gốc); mục Đối tượng (hình, ghi chú, kiểm tra dữ liệu) và Sheet/Tên vùng cũng dịch; Xuất HTML hiện bản dịch. Thanh trên: Preview, Xuất HTML, vạch ngăn, File trước. Tiếng Việt: mọi thứ như cũ.
- [ ] v1.29.1: thanh trên Compare: Preview 16px Xuất HTML 16px vạch 16px File trước; không bị che ở cửa sổ nhỏ nhất.
- [ ] v1.30.0: Preview mục Đối tượng: hình nằm đúng cột/hàng (đối chiếu Excel thật, cột rộng/hàng cao khác mặc định); Preview mục Định dạng: số có dấu phẩy, %, ngày 年月日 và niên hiệu 令和, số âm đỏ, ### khi cột hẹp, màu theme/tint giống Excel, ô gộp viền đôi, chữ xoay/xuống dòng, thụt lề; so với Excel thật trên bản sao. Tiếng Nhật hiển thị bình thường.
- [ ] v1.31.0: Preview mục Giá trị (so hai file): ô hiện đúng định dạng số/nền/phông như Excel, cột/hàng thật; ô sửa tô xanh, thêm lục, xóa đỏ; thanh fx hiện công thức khi bật "Hiện công thức"; chữ dài tràn sang ô trống bên phải; mở bằng một file thì vẫn dùng lưới cũ.
- [ ] v1.32.0: Preview mục Giá trị (so hai file): ô có CF hiện đúng nền/màu chữ/thang màu/thanh dữ liệu như Excel; đổi ngưỡng CF giữa hai file thì tô khác nhau; sheet bảo vệ có ô "Hiện bảo vệ ô": sọc = khóa, chấm lục = mở khóa, chấm đỏ = ẩn công thức; so với Excel thật trên bản sao.
- [ ] v1.33.0: Preview mục Giá trị: ô có danh sách thả xuống hiện mũi tên + danh sách + thông báo nhập; ô có ghi chú có tam giác đỏ và hộp ghi chú cạnh ô; ô liên kết chữ xanh gạch chân; "Khoanh dữ liệu sai" khoanh đúng ô ngoài danh sách/ngoài khoảng số; so với Excel thật trên bản sao.
- [ ] v1.34.0: Preview mục Đối tượng: hình bo góc/tròn/mũi tên/đường/hộp chữ xoay đúng dạng và màu như Excel; nút/tick biểu mẫu vẽ kiểu Windows; ảnh/biểu đồ là khung giữ chỗ. Preview UserForm: nút, nhãn, ô chữ, combo, tick, nút chọn, khung nhóm giống VBE; control ẩn nét chấm; chồng lớp vẫn đúng.
- [ ] v1.35.0: Preview Ô/Định dạng của sheet có cố định ô, vùng in, ngắt trang, ẩn lưới: bật "Hiện in ấn và khung nhìn" thấy đường cố định, nét đứt vùng in (ngoài vùng mờ), ngắt trang, thanh tóm tắt khớp Excel. Danh sách sheet: đổi thứ tự có ↔. Tên vùng: lưới 7×7, vùng bên kia nét đứt.
- [ ] v1.35.1: Compare: kéo thanh cuộn ngang bên trái chỉ cuộn khung Cũ, bên phải chỉ cuộn khung Mới; Shift+lăn chuột, phím ←/→, Find, bôi chọn chữ vẫn đúng vị trí ở cả hai khung.
- [ ] v1.35.2: build.bat không còn cảnh báo BC40004; Preview mục Đối tượng vẫn viền đúng hình đang xem.
- [ ] v1.35.3: mở Preview, bấm Esc thì cửa sổ Preview đóng, cửa sổ Compare phía sau vẫn mở.
- [ ] v1.36.0: Preview mọi loại: ghi chú ngắn, mỗi ý một dòng, có ô màu mẫu đúng với màu trên lưới; bật Hiện bảo vệ ô + Hiện in ấn và khung nhìn thì cửa sổ cao thêm và đủ chữ, bỏ tick thì thu lại; bản Nhật không bị cắt.

- [ ] v1.37.0: Preview ô có định dạng có điều kiện: tick "Hiện True/False của quy tắc" thì hiện bảng True/False đúng thứ tự ưu tiên; tick "Hiện tất cả ghi chú" thì mọi ghi chú hiện cùng lúc, ghi chú chuỗi có trả lời; liên kết hiện nhãn Web/Email/Tệp/Trong file; nút/hình có macro hiện nhãn tên macro; thẻ Bảng/Bộ lọc/Sắp xếp đủ thông tin, Cũ/Mới tô theo từng cột; số hàng trong vùng đang lọc màu xanh; bản Nhật không bị cắt.
- [ ] v1.37.1: Compare .dvb (BricsCAD chạy, bản sao QASProject.dvb và QASProject_edit.dvb), mục MainFrm [Giao diện], bấm Preview: Label 更新テスト hiện đúng chữ đỏ trên nền trắng (không chỉ khung cam), các nút (データ読込, 作図...) vẫn hiện, bảng dưới ghi Caption, ForeColor, BackColor của Label15. Với file Excel có UserForm: hình vẽ giống Excel hơn, control không bị che.
- [ ] v1.38.0: Compare Excel và .dvb (bản sao), mục [Giao diện] bấm Preview: dưới cửa sổ có chú thích màu; bấm control đã sửa thì hiện chú thích nổi "Thuộc tính: Cũ → Mới"; control mới như Label 更新テスト hiện chữ, màu (kèm tên màu, vd đỏ, trắng); dòng bảng tô nền theo thêm/xóa/sửa; bấm dòng bảng thì khung cam nhảy tới control; thử cả Chồng lớp và chế độ Nhật.
- [ ] v1.38.1: CAD (bản sao .dvb): import cùng một UserForm 3 lần liên tiếp trong một phiên BricsCAD đều thành công; thêm dòng sai cú pháp vào .bas rồi Import thì báo "Compile có lỗi" (không phải "Compile OK") và không còn hộp thoại lỗi mở trong BricsCAD; Import nhiều file một lượt vẫn đúng.
- [ ] v1.38.2: Excel: thêm dòng sai cú pháp vào một `.bas` của file lớn (hàng chục component) rồi Import thì báo "Compile có lỗi" (không phải "Compile OK"); sửa lại thì "Compile OK". Dừng EXCEL.EXE do VbaSync mở giữa lúc Import thì báo "Excel đã bị đóng giữa chừng" và file gốc không đổi.
- [ ] v1.38.3: Cửa sổ so sánh (Sync, mở "Xem khác biệt"): cột NavBar hẹp hơn (vùng code rộng hơn), nút Chọn/Bỏ chọn ở trên cột NavBar hiện icon ở trên, chữ ở dưới, không bị cắt chữ, bấm đổi được trạng thái; thử cả chế độ Nhật ("対象" / "対象外"), nền tối, và khi cửa sổ thu nhỏ.
- [ ] v1.39.0: Preview UserForm (hai cửa sổ, không tick Chồng lớp): bấm control mới thêm (vd Label15 của QASProject_edit.dvb) thì bên Cũ chỉ hiện khung cam nét đứt và nhãn "Đối tượng không tồn tại", bên Mới hiện hộp thuộc tính; bấm control đã xóa thì ngược lại; bấm control đã sửa thì mỗi bên chỉ hiện thuộc tính khác nhau của bên đó, tiêu đề có (Cũ) / (Mới); bản Nhật; tick Chồng lớp vẫn hiện hộp "Cũ → Mới" như trước.
- [ ] v1.39.1: Compare hai file .dvb (bản sao) khi BricsCAD chưa chạy: log `%APPDATA%\VbaSync\vbasync.log` chỉ có một dòng "launching BricsCAD hidden" và một dòng "closed BricsCAD", kết quả so sánh như trước, không còn bricscad.exe sau khi xong; Hủy giữa chừng cũng không để sót bricscad.exe. Khi BricsCAD của bạn đang mở: Compare vẫn chạy, BricsCAD của bạn không bị đóng và project đã nạp được gỡ.
- [ ] v1.39.2: Compare hai file .dvb (bản sao) khi có cửa sổ BricsCAD khác đang mở sẵn: (a) cửa sổ đó có một file thứ ba, (b) cửa sổ đó đang mở sẵn chính file A (hoặc A và B): sau Compare cửa sổ không bị đóng, file thứ ba và file A/B mở sẵn vẫn còn, chỉ file do VbaSync nạp mới bị gỡ; mở hai cửa sổ BricsCAD cùng lúc rồi Compare: cả hai còn sống. Thử thêm: Compare hai file cùng tên project; không còn bricscad.exe sót khi BricsCAD chưa chạy trước đó.
- [ ] v1.39.2 (Excel): Compare hai file .xlsm (bản sao) khi Excel của bạn đang mở file thứ ba có chỉnh sửa chưa lưu: Excel của bạn không bị đóng, file thứ ba và thay đổi chưa lưu còn nguyên; nếu Excel của bạn đang mở sẵn file A hoặc B thì Compare báo file đang được mở và không đụng tới nó.
- [ ] v1.39.2 (Sync): Export và Import (bản sao) khi cửa sổ BricsCAD/Excel khác đang mở file thứ ba: cửa sổ đó không bị đóng, file thứ ba còn nguyên (kể cả thay đổi chưa lưu trong Excel); BricsCAD đang mở sẵn chính file đích: Import gỡ đúng file đó và báo, file khác không bị gỡ; Excel đang mở chính file đích thì Export/Import báo file đang mở.
- [ ] v1.39.3: Compare hoặc Export/Import một file .dvb khi BricsCAD chưa chạy: không thấy cửa sổ BricsCAD nào trên màn hình hay taskbar trong lúc chạy, xong thì không còn bricscad.exe; thử lại khi BricsCAD của bạn đang mở (cửa sổ đó không bị đóng, file của bạn không bị gỡ nhầm); Import file có dòng sai cú pháp báo "Compile có lỗi"; bấm Hủy giữa chừng không để sót bricscad.exe.
- [ ] v1.39.4: Preview UserForm hai cửa sổ, bấm control thêm hoặc xóa: bên không có control hiện khung nét đứt đỏ và nhãn viền đỏ có icon ⊘ và chữ đỏ, đọc rõ trên nền dải tối; thử bản Nhật và nền tối.
- [ ] v1.39.5: cửa sổ Compare (cả Sync và hai file): kéo thu hẹp từ rộng đến 1000 px, nút Preview và Xuất HTML không bị che, nhóm "Ẩn dòng giống nhau" + ô ngôn ngữ nhảy xuống hàng hai khi hẹp (dưới khoảng 1325 px) và về một hàng khi rộng; Preview và Xuất HTML cùng chiều rộng; thử bản Nhật, nền tối, Windows cỡ chữ lớn.
- [ ] v1.39.6: nhập sai mật khẩu project VBA hoặc mật khẩu mở file lần 2 và 3 (bản Việt và Nhật): dòng đỏ cách nút OK/Hủy, không chạm; file có tên rất dài: dòng "File: tên" một dòng, giữa tên là "…", rê chuột hiện tên đầy đủ, câu giải thích đủ hai dòng; Export vào thư mục có tên dài khi còn file thừa: dòng "Thư mục code: …" riêng, câu mô tả đủ, không cắt; Cài đặt bản Nhật: nhãn "最近使うファイルの履歴数（最大）" không chạm ô số, nút Sáng/Tối, cờ và ô số thẳng hàng
- [ ] v1.40.0: kéo thật từ Explorer vào cửa sổ chính (Sync): 1 file .dvb và .xlsm (thẻ File VBA sáng, thẻ Thư mục mờ), 1 thư mục (thẻ Thư mục code sáng, thả ở ngoài thẻ cũng nhận), 1 file cùng 1 thư mục (cả hai sáng, thả được), file .txt (thẻ đỏ, con trỏ cấm, thả không có tác dụng), 2 file hoặc 3 mục (đỏ); Compare: 1 mục khi A trống (vào A), khi A đã có (thay B), rê vào thẻ A hoặc B (vào đúng thẻ đó), 2 file/2 thư mục (hai thẻ ghi file cũ vào A, mới vào B kèm ngày sửa), file với thư mục hoặc 3 mục (đỏ); kiểm tra bản Nhật, kéo qua lại giữa thẻ và vùng ngoài thẻ không nháy; kéo ra khỏi cửa sổ hoặc nhấn Esc thì hiệu ứng tắt hết; thả xong thẻ trở lại bình thường, các nút trên thẻ hiện lại
- [ ] v1.41.0 Word (W1, chỉ thử trên bản sao): chọn và kéo thả file .docm/.dotm vào tab Sync (thẻ xanh, tiêu đề "Đồng bộ code Word VBA"); Export ra thư mục, sửa một module bằng editor rồi Import (hộp xác nhận, backup, compile báo đúng, file gốc cập nhật), Export lại; file đang mở trong Word thì báo "đang được mở ở chương trình khác"; không sót WINWORD.EXE trong Task Manager; kéo .docx, .doc, ~$..., Normal.dotm thì thẻ đỏ; project đặt mật khẩu (hộp nhập mật khẩu, thử sai, thử đúng); file có Reference thiếu; bản Nhật; Khôi phục backup
- [ ] v1.42.0 Word W2 (chỉ thử trên bản sao): tab Compare với 2 file .docm, .doc với .doc, .doc với .docm (xem cột Trạng thái, Xem khác biệt, Xuất HTML, giao diện UserForm); kéo 1 file Word (vào A trước), 2 file Word (xếp theo ngày), Word với Excel (đỏ), .docx (đỏ "Chưa hỗ trợ"); file đặt mật khẩu mở (Word_MatKhauMoFile_mo1234.docm và .doc, mật khẩu mo1234; thử sai rồi đúng, hủy); project đặt mật khẩu (Word_MatKhauProject_test1234.docm, mật khẩu test1234; thử sai rồi đúng) ở Sync Export/Import và Compare, không thao tác chuột bàn phím lúc đang mở khóa; không sót WINWORD.EXE; bản Nhật
- [ ] v1.43.0 Word W3 (chỉ thử trên bản sao): Tùy chọn Word tick "Nội dung văn bản" (bỏ Code) so 2 file .docx hoặc .docm có sửa chữ trong đoạn/bảng/đầu trang/chú thích; xem Xem khác biệt; .doc với .docm cùng nội dung ra Giống nhau; file đặt mật khẩu mở (mo1234); .docx với Excel bị từ chối; chỉ chọn Code với 2 file .docx thì báo thiếu đối tượng; không sót WINWORD.EXE; bản Nhật
- [ ] v1.44.0 Word gom nhóm (chỉ thử trên bản sao): hộp Tùy chọn Word mặc định chỉ tick Code; tick "Nội dung văn bản" thì ba mục con tự tick, bỏ cả ba thì OK bị khóa; so 2 file chỉ Nội dung chính, chỉ Header/footer, chỉ Bình luận; "Định dạng chữ" sau khi đổi đậm/cỡ một đoạn báo Khác nhau; "Hình nổi, ảnh và control" sau khi đổi một ảnh hoặc dời hộp văn bản báo Khác nhau; Xem khác biệt có dòng "■ Bảng n"; thứ tự 5 nhóm cố định; một bên không có bình luận thì "Chỉ B"; không sót WINWORD.EXE; bản Nhật
- [ ] Preview UserForm của Word (chuột phải dòng "[Giao diện (.frx)]" hoặc nút Preview) với .docm có sửa control: hai bên A/B, bảng thay đổi, Trước/Sau, Chồng lớp; thử UserForm khác của file thật; bản Nhật
- [ ] v1.45.0 Preview Word P2a (chỉ thử trên bản sao): Compare hai file Word chọn "Nội dung chính", chuột phải dòng hoặc nút Preview; kiểm tra mục lục phần có khác biệt (bấm nhảy), Trước/Sau, ô "Ẩn phần giống nhau" tắt/bật, cuộn chuột, chữ khác trong đoạn tô đậm, ô khác trong bảng, hàng thêm/xóa, nhãn Đ/h; tài liệu dài (cả trăm trang) xem có chậm không; bảng nhiều cột; bản Nhật; tone Tối
- [ ] v1.46.0 Preview Word P2b (chỉ thử trên bản sao): Compare hai file Word chọn "Bình luận", Preview dòng "[Word] Bình luận": thẻ A/B, thêm/xóa/sửa bình luận, Trước/Sau; file có nhiều bình luận, bình luận trả lời; bản Nhật
- [ ] v1.47.0 Preview Word P2c (chỉ thử trên bản sao): Compare chọn "Header, footer, thiết lập trang"; Preview dòng "[Word] Header, footer và thiết lập trang": mục lục phần, header/footer/chú thích, khung trang đổi dọc/ngang và lề; file nhiều section, trang đầu khác, trang chẵn lẻ; bản Nhật
- [ ] v1.48.0 Preview Word P2d (chỉ thử trên bản sao): Compare chọn "Định dạng chữ"; Preview: chữ vẽ đúng font/cỡ/đậm/nghiêng/gạch chân/màu, dòng chú thích bên dưới; file dùng kiểu Heading, danh sách, font không cài; so file docm cũ với 1.47.0 xem số khác biệt có đổi không; bản Nhật
- [ ] v1.49.0 Preview Word P2e (chỉ thử trên bản sao): Compare chọn "Hình nổi, ảnh và control"; Preview: khung trang với ô vị trí hình, ảnh nổi/trong dòng, hộp văn bản, đổi kích thước/vị trí, control ActiveX; giấy không phải A4; bản Nhật

## Word: checklist tổng hợp (v1.41.0 đến v1.49.0)
Chỉ thử trên bản sao. File mẫu có sẵn trong `C:\VbaSyncWord`: `c_010.docm/.doc`, `ed_010.docm`, `ed_form.docm`, `Word_MatKhauProject_test1234.docm`, `Word_MatKhauMoFile_mo1234.docm/.doc`, `a_doc.docx`/`b_doc.docx`, `ca/cb`, `ha/hb`, `fa/fb`, `feat/feat2.docx`.

### A. Nhận file và kéo thả
- [ ] Chọn bằng nút và kéo thả `.docm`, `.dotm` vào tab Sync: thẻ xanh, tiêu đề "Đồng bộ code Word VBA"
- [ ] Kéo thật từ Explorer: 1 file (vào thẻ File), 1 thư mục, file + thư mục, `.txt` (thẻ đỏ, không nhận)
- [ ] Tab Compare: 1 file Word (vào A trước, rồi thay B), 2 file (xếp theo ngày sửa, cũ vào A), rê vào thẻ A/B thì vào đúng thẻ
- [ ] Word với Excel hoặc file với thư mục: thẻ đỏ
- [ ] `~$...`, `Normal.dotm`: bị từ chối; `.docx` và `.doc`: Sync từ chối, Compare nhận (Compare nội dung)
### B. Sync (Export, Import, Khôi phục)
- [ ] Export `.docm` ra thư mục: đủ module, class, UserForm (.frm/.frx), chữ Nhật không vỡ
- [ ] Sửa một module bằng editor rồi Import: hộp xác nhận, backup tạo ra, báo compile đúng, file gốc cập nhật
- [ ] Export lại cho kết quả giống lần trước (không sai khác thừa)
- [ ] Khôi phục backup (nút Khôi phục) về đúng bản cũ
- [ ] File đang mở trong Word: báo "đang được mở ở chương trình khác", không làm hỏng
- [ ] Project có Reference thiếu (MISSING): báo rõ
- [ ] Lỗi cú pháp trong code Import: báo lỗi compile, không phá file
### C. Mật khẩu
- [ ] Mật khẩu project (`Word_MatKhauProject_test1234.docm`, mật khẩu test1234): thử sai rồi đúng, ở Sync Export/Import và Compare; không thao tác chuột bàn phím lúc đang mở khóa
- [ ] Mật khẩu mở file (`Word_MatKhauMoFile_mo1234.docm` và `.doc`, mật khẩu mo1234): sai rồi đúng, bấm Hủy
- [ ] Nhập sai lần 2 và 3: dòng đỏ cách nút OK/Hủy (bản Việt và Nhật)
- [ ] Import vào file có mật khẩu project (chưa kiểm chứng trước đây)
### D. Compare: Code và UserForm
- [ ] `.docm` với `.docm`, `.doc` với `.doc`, `.doc` với `.docm`: cột Trạng thái đúng (Giống/Khác/Chỉ A/Chỉ B), Xem khác biệt, Xuất HTML
- [ ] Dòng giao diện UserForm (`.frx`): sửa Left/Width/Caption (`ed_form.docm`) báo đúng các thay đổi
- [ ] Hộp Tùy chọn Word: mặc định chỉ tick Code; tick "Nội dung văn bản" thì 3 mục con tự tick; bỏ cả ba thì OK bị khóa
- [ ] Chỉ chọn Code với 2 file `.docx`: báo thiếu đối tượng
- [ ] Không sót `WINWORD.EXE` sau khi so sánh, nút Hủy khi đang chạy
### E. Compare: 5 nhóm nội dung
- [ ] Nội dung chính: sửa một chữ/ô bảng (`ed_010.docm`), Xem khác biệt có dòng "■ Bảng n"
- [ ] Header, footer, thiết lập trang: đổi header, thêm chú thích cuối, đổi hướng giấy/lề (`ha/hb`)
- [ ] Bình luận: thêm/xóa/sửa (`ca/cb`); một bên không có bình luận thì "Chỉ B"
- [ ] Định dạng chữ: đổi đậm/cỡ/font một đoạn (`fa/fb`) báo Khác nhau
- [ ] Hình nổi, ảnh và control: đổi ảnh, dời hộp văn bản (`feat/feat2`) báo Khác nhau
- [ ] Thứ tự 5 nhóm cố định; `.doc` với `.docm` cùng nội dung: Giống ở nhóm 1, 2, 4 (đã biết: ảnh VML của `.doc` có thể ra "Chỉ B")
- [ ] File đặt mật khẩu mở vẫn so sánh được nội dung
### F. Preview
- [ ] Mở: chuột phải dòng khác biệt hoặc nút Preview; Trước/Sau đếm khối, Đóng, cuộn chuột, đổi kích thước cửa sổ
- [ ] UserForm: hai bên A/B, bảng thay đổi, Chồng lớp (`ed_form.docm`)
- [ ] Nội dung chính (`a_doc/b_doc`): mục lục bấm nhảy, màu thêm/xóa/sửa, chữ khác tô đậm, bảng ô khác và hàng thêm, nhãn Đ/h, "Ẩn phần giống nhau" bật/tắt
- [ ] Bình luận (`ca/cb`): thẻ tác giả + nội dung, nhãn BL
- [ ] Header, footer, thiết lập trang (`ha/hb`): header/footer/chú thích, khung trang dọc sang ngang, lề
- [ ] Định dạng chữ (`fa/fb`): chữ đúng font/cỡ/đậm/nghiêng/gạch chân/màu, dòng chú thích
- [ ] Hình nổi, ảnh, control (`feat/feat2`): ô vị trí trên khung A4, nổi và trong dòng
### G. Giao diện và chưa kiểm chứng
- [ ] Tone Sáng và Tối; DPI 125% và 150%; bản Nhật (nhãn mới, các hộp thoại, Preview) chụp ảnh kiểm tra
- [ ] Tài liệu rất dài (vài chục trang): Preview có chậm không
- [ ] Bảng ô gộp/nhiều cột, nhiều section, header trang chẵn/lẻ, kiểu bảng và numbering trong Định dạng chữ, font không cài, giấy khác A4, ảnh VML của `.doc`
- [ ] Không sót `WINWORD.EXE`; file gốc không bị sửa hay khóa

### Kết quả chạy thử tự động (ngày 2026-12-17, bản sao trong C:\VbaSyncWord, v1.49.1)
Đạt (chạy bằng harness gọi thẳng lớp xử lý, không bằng chuột thật):
- [x] A. Quy tắc kéo thả (DropPlanner): Sync nhận `.docm/.dotm`, từ chối `.docx/.dotx/.doc/~$/Normal.dotm/2 file`; Compare: 1 file vào A, 2 file xếp theo ngày, Word với Excel và file với thư mục bị từ chối, `.docx/.doc` được nhận
- [x] B. Export/Import `.docm` (14 thành phần), Import có kiểm compile, file gốc không đổi, export lại có dòng đã thêm, báo lỗi compile đúng module và dòng, file đang mở ở Word báo lỗi, Khôi phục backup trả đúng file cũ, `.dotm` export được; không sót WINWORD.EXE
- [x] C. Mật khẩu project (sai rồi đúng, sai 3 lần, hủy), mật khẩu mở file `.docm` và `.doc` (mo1234)
- [x] D. Compare Code: docm/docm có sửa module, `.doc` với `.doc`, `.doc` với `.docm` cùng nội dung ra Giống, UserForm `.frx` sửa báo Khác, chỉ chọn Code với `.docx` báo thiếu đối tượng
- [x] E. 5 nhóm báo Khác đúng, một bên không có bình luận ra "Chỉ B", file mật khẩu mở so sánh được
- [x] F. Preview 5 nhóm: ảnh chụp ở tone Sáng và Tối, bản Việt và Nhật; tài liệu 3000 đoạn: mở Preview 4,7 giây, mỗi lần Sau khoảng 0,8 giây
Phát hiện và đã sửa ở 1.49.1: chữ đen trên nền Tối (Định dạng chữ), chữ Việt sót ở bản Nhật.
Quan sát chưa coi là lỗi: `.frx` của UserForm Word mỗi lần Export ra byte khác nhau (cùng file, 2 lần Export), nên so bằng byte không dùng được; `ed_010.docm` (sửa XML trực tiếp) Word không mở được nên không dùng cho so Code.
Chưa chạy được (cần người thử): kéo thả bằng chuột thật từ Explorer, DPI 125%/150%, hủy giữa chừng khi so sánh Word, Xuất HTML với file Word, Import vào file có mật khẩu project, Reference MISSING, bảng ô gộp, nhiều section, header trang chẵn/lẻ, font không cài, ảnh VML của `.doc`, ảnh Nhật các hộp thoại ngoài Preview
- [ ] v1.49.2: Compare đã có kết quả, mở Tùy chọn, đổi một đối tượng hoặc một mục Bỏ qua rồi OK thì danh sách trống và có dòng nhắc So sánh lại; mở Tùy chọn rồi OK không đổi gì thì danh sách giữ nguyên; bản Nhật; file Excel và file Word đều thử
- [ ] v1.49.3: mọi Preview Word (5 nhóm) và Preview UserForm/Excel: bấm Esc đóng được (cả khi đang chọn mục lục hoặc ô tick); nút ‹ Trước, Sau ›, Đóng cùng vị trí, cùng cỡ ở hai loại Preview; kéo rộng, thu hẹp cửa sổ và thử DPI 125%/150%: nút luôn thấy, ghi chú không đè lên nút; bản Nhật
- [ ] v1.49.4: Compare nhóm Định dạng chữ với 2 file chỉ khác chữ (ví dụ 009.doc và 010.doc) phải ra Giống; đổi cỡ, đậm, font một đoạn thì ra Khác và Preview vẽ đúng chữ; file tiếng Việt/Nhật đổi chữ vẫn Giống; thêm hoặc xóa một đoạn (chấp nhận báo Khác)
- [ ] v1.49.5 cô lập Word (chỉ thử trên bản sao, bằng Word THẬT của bạn): mở sẵn 2 file Word khác (một file gõ thêm chữ chưa lưu), chạy Compare, Export, Import và bấm Hủy giữa chừng: hai file đó vẫn mở, chữ chưa lưu còn, không hộp thoại lưu hiện ra, Word của bạn không thoát; so sánh với file bạn đang mở thì báo "đang được mở ở chương trình khác"; thử A và B cùng tên khác thư mục

## Word: checklist test lại các phần còn lại (v1.49.5, cần người thử)
Chỉ thử trên bản sao. Phần chạy tự động đã đạt nằm ở mục "Kết quả chạy thử tự động" phía trên. Mục dưới đây cần bạn thử bằng tay hoặc bằng Word thật.

### 1. Kéo thả bằng chuột thật
- [ ] Sync: kéo 1 `.docm` và 1 `.dotm` từ Explorer vào cửa sổ: thẻ File VBA sáng xanh, thả được
- [ ] Sync: kéo `.docx`, `.doc`, `~$...docm`, `Normal.dotm`, `.txt`, 2 file: thẻ đỏ, con trỏ cấm, thả không có tác dụng
- [ ] Compare: kéo 1 file vào A trước, rồi thay B; rê vào thẻ A hoặc B vào đúng thẻ đó
- [ ] Compare: kéo 2 file Word cùng lúc: cũ vào A, mới vào B kèm ngày sửa
- [ ] Compare: kéo Word với Excel, file với thư mục: thẻ đỏ "Hai file phải cùng loại"
- [ ] Kéo ra khỏi cửa sổ hoặc nhấn Esc: hiệu ứng tắt hết
### 2. Compare: tùy chọn (v1.49.2)
- [ ] Đã có kết quả, mở Tùy chọn, đổi một Đối tượng hoặc một mục Bỏ qua rồi OK: danh sách trống, ô tìm và bộ lọc về mặc định, dòng nhắc "bấm So sánh để chạy lại"
- [ ] Mở Tùy chọn rồi OK không đổi gì: giữ nguyên danh sách
- [ ] Thử cả Excel, Word và CAD; bản Nhật
### 3. Preview: nút và phím (v1.49.3)
- [ ] 5 Preview Word + Preview UserForm + Preview Excel: bấm Esc đóng được (cả khi đang chọn mục lục hoặc ô tick)
- [ ] `‹ Trước`, `Sau ›`, `Đóng` cùng vị trí, cùng cỡ, cùng thứ tự ở mọi Preview
- [ ] Kéo rộng, thu hẹp cửa sổ: nút luôn thấy, ghi chú không đè lên nút
- [ ] Cửa sổ mở đầu cùng cỡ ở Preview Word và Excel
- [ ] DPI 125% và 150% (máy của bạn): hàng cuối đủ chỗ, chữ không bị cắt
### 4. Định dạng chữ: chỉ so theo định dạng (v1.49.4)
- [ ] `009.doc` với `010.doc` (đúng cặp bạn đã gặp): nhóm Định dạng chữ không còn báo khác chỉ vì chữ "009" và "010"
- [ ] Đổi cỡ, đậm, nghiêng, font của một đoạn thì ra Khác, Preview vẽ đúng chữ và dòng chú thích
- [ ] File tiếng Việt, Nhật, Anh chỉ đổi chữ: Giống
- [ ] Thêm hoặc xóa một đoạn: báo Khác (đã biết, chấp nhận), ghi lại nếu bạn thấy phiền
- [ ] Đổi chỗ chữ đậm trong cùng một đoạn: ghi lại có phát hiện không (đã biết là không)
- [ ] "Xem khác biệt" nhóm này chỉ hiện dòng định dạng, bạn có thấy khó đọc không
### 5. Cô lập Word (v1.49.5, dùng Word thật của bạn)
- [ ] Mở sẵn 2 file Word khác, một file gõ thêm chữ chưa lưu; chạy Compare, Export, Import: hai file đó vẫn mở, chữ chưa lưu còn, không hộp thoại lưu hiện ra
- [ ] Bấm Hủy giữa chừng khi đang so sánh: Word của bạn không thoát, Word của tool biến mất khỏi Task Manager
- [ ] So sánh hoặc Export file bạn đang mở trong Word: báo "đang được mở ở chương trình khác", file đó không bị đóng
- [ ] Mở Word của bạn đúng lúc tool bắt đầu (bấm So sánh rồi mở ngay Word): Word của bạn không bị đóng
- [ ] A và B cùng tên khác thư mục; hoán đổi A/B: kết quả đối xứng, không lẫn
- [ ] Sau mỗi lần: không còn `WINWORD.EXE` của tool trong Task Manager
### 6. Sync, mật khẩu, Reference
- [ ] Import vào file có mật khẩu project: hộp nhập mật khẩu, thử sai rồi đúng, import thành công
- [ ] File có Reference thiếu (MISSING): báo rõ khi Export/Import, hỏi xác nhận
- [ ] Nhập sai mật khẩu lần 2 và 3 (bản Việt và Nhật): dòng đỏ cách nút OK/Hủy
- [ ] Khôi phục backup từ nút Khôi phục trên giao diện, chọn đúng bản
### 7. Compare: phần chưa chạy bằng giao diện
- [ ] Xuất HTML với file Word (chọn dòng, mở file HTML ra xem đủ nội dung)
- [ ] Xem khác biệt của 5 nhóm Word
- [ ] Phím tắt và nút: F5, Đổi bên, Tìm trong danh sách, bộ lọc Khác nhau / Chỉ A / Chỉ B
### 8. Preview: nội dung đặc biệt
- [ ] Tài liệu rất dài (vài chục trang): thời gian mở và bấm Trước/Sau (đo thử 3000 đoạn mất 4,7 giây mở, 0,8 giây mỗi lần Sau)
- [ ] Bảng ô gộp, bảng nhiều cột, nhiều section, header trang chẵn/lẻ, trang đầu khác
- [ ] Kiểu bảng và danh sách đánh số trong Định dạng chữ; font không cài trên máy
- [ ] Hình nổi: giấy không phải A4, ảnh trong header/footer, ảnh VML của `.doc` (có thể ra "Chỉ B")
- [ ] Bình luận có trả lời (thread), file nhiều bình luận
- [ ] Chữ Hàn, Trung, Thái, Ả Rập (chưa kiểm chứng); đoạn Nhật chỉ tô cả câu (đã biết)
### 9. Giao diện
- [ ] Tone Sáng và Tối ở mọi Preview Word (đã chụp ảnh, cần bạn xem trên màn hình thật)
- [ ] Bản Nhật: các hộp thoại ngoài Preview (Tùy chọn, mật khẩu, thông báo) có còn chữ Việt không
- [ ] Tab Compare và Sync ở DPI cao

### Kết quả chạy thử tự động mục "test lại các phần còn lại" (bản 1.49.5, 2026-12-17, chỉ trên bản sao)
- Mục 2 Tùy chọn Compare: không đổi thì giữ danh sách (đạt); đổi mục Bỏ qua thì danh sách về 0 dòng (đạt). Chưa thử Excel, CAD, bản Nhật.
- Mục 3 Preview Word: Esc đóng được ở 5 nhóm, tone Sáng/vi và Tối/ja (đạt). Nút Trước/Sau/Đóng cùng cỡ 90x34, cách nhau 8 px, neo phải ở 3 cỡ cửa sổ (1056x739, 900x600, 1300x800) (đạt). Cỡ mở đầu 1040x700 và cỡ tối thiểu 760x520 giống Preview Excel (đối chiếu mã nguồn). Chưa thử Preview Excel/UserForm bằng giao diện, chưa thử DPI 125/150.
- Mục 4 Định dạng chữ: c_010.docm với ed_010.docm = Giống (Nội dung chính = Khác); fa/fb = Khác; ml_a/ml_b (Việt, Nhật, Anh chỉ đổi chữ) = Giống; a_doc/b_doc = Khác (thêm đoạn, giới hạn đã biết). Chưa thử đúng cặp 009.doc và 010.doc thật của bạn.
- Mục 7 Xuất HTML: dựng báo cáo cho 5 nhóm Word và cặp Việt/Nhật/Anh, đủ nội dung, ký tự đúng (đạt). Gọi trực tiếp ReportBuilder, chưa qua hộp thoại Lưu của giao diện.
- Mục 8 Tài liệu 3000 đoạn: mở Preview 4,7 giây, 4 lần Sau 3,1 giây. Cặp .doc có file B chỉ chứa macro (nội dung rỗng): Nội dung chính = Khác, Định dạng chữ = Chỉ A (hơi lệch nhau giữa hai nhóm, chưa xử lý).
- Mục 5 Cô lập Word: xem kết quả v1.49.5 (Word giả lập), sau các lần chạy không còn WINWORD.EXE của tool.
- Chưa chạy (cần người): mục 1 kéo thả chuột thật, DPI, Word thật của bạn, mục 6 qua giao diện, bảng ô gộp, header chẵn/lẻ, font lạ, ảnh VML, chữ Hàn/Trung/Thái/Ả Rập.
- [ ] v1.49.6 (cần xem bằng mắt): Compare hai file Excel, mở mục Ô trong sheet, Định dạng, Giao diện, Đối tượng: không còn ô "Tự động: VBA"; mở mục Module, UserForm, Document: ô vẫn hiện và đổi được; nhãn "Mục n / m", nút "‹ Mục trước", "Mục sau ›"; Compare chế độ Sync vẫn ghi "File"; Preview Word 5 nhóm: dòng Sửa xanh dương (không còn vàng), có dòng chú thích 4 ô màu, nút không bị che, cả tone Tối và bản Nhật; Excel Preview không đổi

## v1.49.6 (bước 1 và 2 thống nhất Compare/Preview Excel và Word): checklist test
Chỉ thử trên bản sao. Mục đánh dấu [T] chạy được bằng máy; mục [M] cần bạn xem bằng mắt hoặc bằng thao tác thật.
### A. Compare hai file: ô ngôn ngữ ẩn hiện
- [ ] [T] Excel: mục Module, UserForm, Document: ô "Tự động: VBA" hiện, bấm đổi ngôn ngữ được
- [ ] [T] Excel: mục Giao diện (.frx), Định dạng và bố cục, Ô trong sheet, Đối tượng và quy tắc, Khác: ô ẩn
- [ ] [T] Word: mục Module hiện; Giao diện form, Nội dung chính, Bình luận, Header/footer, Định dạng chữ, Hình: ẩn
- [ ] [T] Chuyển qua lại giữa mục code và mục dữ liệu bằng ▲▼ hoặc nút Mục trước/sau: ô ẩn hiện đúng theo từng mục, bố cục thanh trên không nhảy
- [ ] [M] Chọn ngôn ngữ thủ công ở mục code, sang mục dữ liệu rồi quay lại: lựa chọn còn đúng
- [ ] [M] Class (Excel và Word): ô hiện (chưa có file mẫu để chạy máy)
### B. Nhãn "Mục"
- [ ] [T] Hai file: nhãn "Mục n / m", nút "‹ Mục trước", "Mục sau ›" (bản Việt); "項目 n / m", "前の項目", "次の項目" (bản Nhật)
- [ ] [T] Chế độ Sync (so với code trong thư mục): vẫn là "File n / m", "‹ File trước", "File sau ›", ô ngôn ngữ luôn hiện
- [ ] [M] Nút Mục trước/sau đủ rộng, chữ không bị cắt (Việt, Nhật)
### C. Preview Word: màu và chú thích
- [ ] [T] Dòng Sửa của Nội dung chính, Định dạng chữ là xanh dương, không còn vàng cam (đếm điểm ảnh)
- [ ] [T] Ghi chú có đủ 4 ô màu: Xanh dương, Xanh lục, Đỏ, Thanh cam (Việt và Nhật)
- [ ] [T] Ghi chú tối đa 3 dòng, nằm trong hàng cuối 56 px, không đè lên nút Trước/Sau/Đóng ở cỡ 760, 900, 1300
- [ ] [T] Esc đóng, nút Trước/Sau/Đóng cùng vị trí, cùng cỡ như trước
- [ ] [M] Tone Sáng và Tối: xanh dương dễ nhìn, phân biệt được với thanh cam khối đang xem
- [ ] [M] Chữ được tô trong dòng Sửa (từ khác nhau) vẫn đọc rõ
### D. Không hỏng chỗ khác (hồi quy)
- [ ] [T] Preview Excel (Ô, Định dạng, Giao diện): Esc đóng, nút và ghi chú không đổi
- [ ] [T] Đổi Tùy chọn Compare: xóa danh sách; OK không đổi: giữ danh sách
- [ ] [T] Xem khác biệt, Preview của cả 5 nhóm Word mở được, không lỗi
- [ ] [M] Excel Preview: màu Sửa, Thêm, Xóa không đổi so với trước

### Kết quả chạy máy cho v1.49.6 và v1.49.7 (2026-12-17, bản sao file, tone Sáng/Việt và Tối/Nhật)
- A và B (đạt): duyệt hết từng mục của 8 cặp file (2 cặp Excel, 6 cặp Word): ô ngôn ngữ hiện đúng với Module, UserForm, Document, ẩn với mọi mục dữ liệu; nhãn "Mục n / m" và nút Mục trước/sau đúng ở mọi mục; bản Nhật "項目 n / m"; chế độ Sync vẫn "File n / m", "‹ File trước", "File sau ›" và ô ngôn ngữ hiện. 208 phép kiểm, 0 lỗi. Chưa thử Class (không có file mẫu) và đổi ngôn ngữ thủ công.
- C (đạt sau khi sửa v1.49.7): 5 nhóm Word: dòng Sửa xanh dương (đếm vùng màu đặc: bản cũ 42 nghìn đến 138 nghìn điểm vàng cam, bản mới 0), có 4 ô màu trong ghi chú (Việt, Nhật), Esc đóng, nút 90x34 sát lề phải. Lỗi tìm thấy: ghi chú tràn ở cỡ 760 px (Việt 80 px, Nhật 64 px so với 50 px chỗ có), đã sửa ở v1.49.7 và đo lại ở 760, 900, 1056, 1300 px.
- D (đạt): Preview Excel (Ô trong sheet, Định dạng, Giao diện) mở được, Esc đóng, nút 90x34, cỡ 1056x741 và 1056x757 như trước; Tùy chọn Compare: không đổi giữ danh sách, đổi mục Bỏ qua xóa danh sách. Trong lúc test, Compare Word .docm chạy khi Word của bạn đang mở và không ảnh hưởng nó.
- Chưa kiểm chứng: mục [M] (xem bằng mắt trên màn hình thật, DPI 125% và 150%, độ rõ của xanh dương ở tone Tối, chữ trong nút Mục trước/sau ở bản Nhật); Class.

## Checklist v1.50.0 (sáu nhóm lớn Excel/Word trong Tùy chọn so sánh và danh sách)
Ký hiệu: [T] máy kiểm, [M] xem tay. Chỉ dùng bản sao file.
A. Hộp thoại Tùy chọn
- [T] Excel: khung có nhóm Code, Giao diện form, Nội dung, Định dạng và bố cục, Đối tượng, Khác; không có công tắc "Nội dung workbook"
- [T] Word: Nội dung (Nội dung chính, Bình luận), Định dạng và bố cục (Định dạng chữ, Header/footer...), Đối tượng (Hình nổi...); không có "Nội dung văn bản"
- [T] CAD chỉ Code và Giao diện form; Text không có khung Đối tượng
- [T] Không chữ nào tràn khung ở vi và ja; OK bật khi có Code
- [M] Bỏ hết tick thì OK mờ; Đặt lại mặc định về chỉ Code; chữ Nhật vừa khung
B. Dòng tóm tắt và danh sách
- [T] Tóm tắt dùng tên sáu nhóm; Word chọn một mục con thì ghi trong ngoặc
- [T] Cột Loại: "Code · Module", "Nội dung · Ô trong sheet", "Định dạng và bố cục", "Đối tượng", "Nội dung · Văn bản", "Định dạng và bố cục · Định dạng"
- [M] Cột Loại đủ rộng ở cửa sổ nhỏ; bấm tiêu đề cột Loại sắp xếp được
C. Tương thích
- [M] Settings đã lưu từ bản cũ mở ra đúng tick (Workbook cũ bật thì ba mục Excel hiện đúng); chạy so sánh Excel và Word ra cùng kết quả như bản 1.49.7

### Kết quả chạy máy cho v1.50.0 (2026-12-17)
- A (đạt): hộp thoại Excel, Word, CAD, Text dựng được ở vi và ja, 0 điều khiển tràn khung; ảnh chụp Excel và Word đúng bố cục sáu nhóm (đã sửa dòng "Khác" bị cắt chữ). B (đạt): GroupOf đúng cho 15 TypeName; tóm tắt đúng; TypeText đúng cột Loại.
- Chưa kiểm chứng: mục [M], bản Nhật trên màn hình thật (lệnh đổi ngôn ngữ trong script có thể chưa áp dụng), chạy Compare thật sau khi đổi, DPI 125/150.

## Checklist v1.51.0 (bảng chi tiết khối trong Preview Word)
Ký hiệu: [T] máy kiểm, [M] xem tay. Chỉ dùng bản sao file.
A. Bảng
- [T] Cả 5 nhóm Word (Nội dung chính, Bình luận, Header/footer, Định dạng chữ, Hình) mở Preview có bảng đủ 5 cột Vị trí, Thành phần, Cũ, Mới, Loại (vi và ja)
- [T] Số dòng bảng bằng số hàng khác nhau của khối; sang khối sau thì bảng đổi
- [T] Cỡ 760x520, 900x600, 1056x739, 1300x800: khung A | B còn cao tối thiểu 150 px, không đè lên bảng, tổng độ rộng cột không vượt bảng
- [T] Bấm dòng không lỗi; Esc đóng được; nút Trước/Sau/Đóng vẫn 90x34
- [T] Nhóm Định dạng chữ: Cũ và Mới có kiểu định dạng trong ngoặc vuông
- [M] Bấm dòng thì khung A | B cuộn tới hàng đó; Loại tô đúng màu xanh dương/xanh lục/đỏ ở tone Tối; chữ Nhật không bị cắt
- [M] Khối có rất nhiều dòng (trên 300) hiện "… và n dòng nữa"
B. Hồi quy
- [T] Preview Excel không đổi (1056x741/757)

### Kết quả chạy máy cho v1.51.0 (2026-12-17, bản sao file Word, Sáng/Việt và Tối/Nhật)
- A (đạt): 82 phép kiểm, 0 lỗi mỗi tone; bảng đúng số dòng, đổi khi sang khối sau, đủ cột ở 4 cỡ cửa sổ. Lỗi tìm thấy khi test: thanh cuộn ngang thừa (đã chừa lề cột), nhóm Định dạng chữ hai bên giống hệt nhau (đã thêm kiểu định dạng).
- Chưa kiểm chứng: mục [M], DPI 125/150, khối trên 300 dòng, hồi quy Preview Excel (chưa chạy lại lần này).

## Checklist v1.52.0 (danh sách khối và Ẩn phần giống nhau trong Preview Excel)
Ký hiệu: [T] máy kiểm, [M] xem tay. Chỉ dùng bản sao file.
A. Danh sách khối
- [T] Preview Ô trong sheet, Định dạng, Đối tượng, Sheet, Khác, Giao diện .frx đều có danh sách; số dòng bằng số khối; không nhãn trống
- [T] Khối đang xem được chọn sẵn; bấm khối cuối thì chuyển và tắt nút Sau; bấm Trước thì danh sách chọn lại đúng
- [T] Cỡ 760x520, 900x600, 1056x739, 1300x800: khung A | B còn từ 450 px, cột danh sách không vượt
- [T] Esc đóng, nút 90x34 như trước
B. Ẩn phần giống nhau
- [T] Chỉ có ở Danh sách sheet; bật thì tab giảm xuống chỉ còn sheet khác biệt, tắt thì đủ
- [T] Các loại khác không có ô này
- [M] Ở bản Nhật chữ ô tick vừa; thanh tab sau khi ẩn vẫn đúng màu thêm/bỏ
C. Hồi quy
- [M] Hiển thị Ô, Định dạng, Đối tượng, Giao diện của Preview giống bản 1.51.0 (chỉ hẹp đi 200 px)

### Kết quả chạy máy cho v1.52.0 (2026-12-17, bản sao file, Sáng/Việt và Tối/Nhật; file Sheet tự tạo từ bản sao plain.xlsx)
- A và B (đạt): 73 phép kiểm ở 5 nhóm (frx, Định dạng, Đối tượng, Ô, Khác) mỗi tone, cộng 57 phép ở nhóm Sheet; không lỗi thật. Hai báo "lỗi" mỗi tone là do script (PowerShell trải danh sách khi chỉ có một khối), đã đối chiếu: số dòng danh sách bằng số khối. Ô Ẩn phần giống nhau: tab bên A từ 2 xuống 0 khi bật.
- Chưa kiểm chứng: mục [M], DPI 125/150, file nhiều khối, nhóm Tên vùng (không có mẫu), hồi quy hình ảnh so với 1.51.0.

## Checklist v1.53.0 (khung chung PreviewShell, không đổi giao diện)
Ký hiệu: [T] máy kiểm, [M] xem tay. Chỉ dùng bản sao file. Mục tiêu: hai cửa sổ Preview chạy y như 1.52.0.
A. Word (5 nhóm)
- [T] Nút Trước/Sau/Đóng 90x34, sát lề phải; Esc đóng; ghi chú không đè nút ở 760, 900, 1056, 1300 px; bảng chi tiết đủ 5 cột; sang khối sau thì bảng đổi
B. Excel
- [T] Ô trong sheet, Định dạng, Đối tượng, Giao diện, Sheet, Khác: có danh sách khối, Trước/Sau đồng bộ, nút 90x34, Esc đóng, kích cỡ 1056x741 / 1056x741 / 1056x757 như trước
C. Xem tay
- [M] Hai cửa sổ có cùng hàng đầu, cùng cỡ chữ tiêu đề, nút Trước/Sau/Đóng cùng chỗ; bản Nhật; tone Tối; DPI 125% và 150%

### Kết quả chạy máy cho v1.53.0 (2026-12-17, bản sao file, Sáng/Việt và Tối/Nhật)
- Bộ kiểm cũ chạy lại sau khi đổi tên trường: Word và Excel 123 phép (Sáng) và 110 phép (Tối), 0 lỗi; bảng chi tiết Word 82 phép, 0 lỗi; danh sách khối Excel 73 phép và nhóm Sheet 57 phép, chỉ còn các báo giả của script đã biết khi một khối (đối chiếu: số dòng đúng). Cỡ Preview Excel 741/741/757 không đổi.
- Chưa kiểm chứng: so ảnh từng pixel với 1.52.0, mục [M], DPI 125/150.

## Checklist v1.54.0 (nhớ chế độ Sync / Compare khi mở lại)
Ký hiệu: [T] máy kiểm, [M] xem tay. Chỉ dùng bản sao file.
- [T] StartCompare=True: dựng MainForm thì vào Compare mode (công tắc ở ô Compare, panel Compare hiện, Sync ẩn); False: vào Sync mode
- [T] Đổi chế độ thì settings.json ghi ngay StartCompare đúng
- [M] Đóng app khi đang ở Compare mode, mở lại: vào Compare mode, hai file A và B vẫn như cũ, danh sách trống, thanh trạng thái "Bấm So sánh để bắt đầu"
- [M] Đóng app khi đang ở Sync mode, mở lại: vào Sync mode, file và thư mục như cũ
- [M] Nâng cấp từ bản cũ (settings chưa có khóa): vào Sync mode
- [M] Kill tiến trình VbaSync khi đang ở Compare mode, mở lại: vẫn vào Compare mode
- [M] Sau Check for Update (tự khởi động lại): vào đúng chế độ trước khi cập nhật

### Kết quả chạy máy cho v1.54.0 (2026-12-17)
- 6 phép kiểm đạt, 0 lỗi (3 lần dựng MainForm xen kẽ True/False/True, mỗi lần đổi chế độ rồi đọc settings.json). Settings thật của bạn đã sao lưu và khôi phục nguyên bytes sau test.
- Chưa kiểm chứng: các mục [M], nhất là khởi động lại thật, kill tiến trình, và Check for Update.

## Checklist v1.54.1 (màu CAD xanh ngọc)
Ký hiệu: [T] máy kiểm, [M] xem tay. Chỉ dùng bản sao file; không dùng FDIS.DVB thật.
- [T] Palette.Cad và BtnTeal đúng giá trị ở tone Sáng và Tối; CAD khác Word và Excel
- [T] Thẻ File A/B, danh sách Gần đây, vùng thả file của Compare: Excel xanh lục, Word xanh dương, CAD xanh ngọc, text tím, thư mục cam
- [T] Tab Sync: file .dvb thì thẻ File VBA xanh ngọc và nút Import teal; .xlsm xanh lục; (Word nút Import xanh dương)
- [T] Nút Teal vẽ ra đúng màu
- [M] Mở thật một .dvb bản sao ở Sync: thẻ, nút Import, chữ trên nút đọc rõ ở cả tone Sáng và Tối
- [M] Compare: chọn hai file .dvb bản sao, thẻ A/B xanh ngọc; mở cửa sổ xem khác biệt: thẻ xanh ngọc; hai file Word: thẻ xanh dương
- [M] Kéo thả một .dvb, một thư mục, một file text vào Compare: vùng thả có màu đúng từng loại
- [M] Màu CAD phân biệt được với Excel khi mù màu đỏ-lục (chưa kiểm chứng)

### Kết quả chạy máy cho v1.54.1 (2026-12-17, Sáng và Tối)
- Đạt: màu Palette.Cad/BtnTeal đúng ở hai tone; thẻ Compare, Gần đây, thả file đúng cho Excel, Word, CAD, text, thư mục; Sync .dvb thẻ xanh ngọc + nút Import Teal, .xlsm xanh lục; nút Teal vẽ đúng màu. Báo "lỗi" của script ở màu text Sáng là do danh sách Gần đây cố ý dùng chữ đậm hơn (#6A4FB8). Settings thật đã khôi phục nguyên bytes.
- Chưa kiểm chứng: mục [M], mở thật file .dvb, người mù màu.

## Checklist v1.55.0 (thanh lọc Sửa/Thêm/Xóa + ô tìm, zoom Preview, đo Word dài)
Ký hiệu: [T] máy kiểm, [M] xem tay. Chỉ dùng bản sao file; không dùng FDIS.DVB thật.
- [T] Word: bảng chi tiết có chip Tất cả/Sửa/Thêm/Xóa, số chip cộng lại bằng tổng; chip 0 dòng mờ; bấm chip lọc đúng; bấm lại chip đang chọn thì về Tất cả
- [T] Ô tìm thu hẹp bảng, không khớp thì hiện "Không có dòng nào khớp bộ lọc", xóa chữ thì trả đủ dòng; bộ lọc giữ khi bấm Trước/Sau
- [T] Excel: Ô, Giao diện UserForm, Danh sách sheet có chip; Định dạng / Đối tượng / Khác chỉ có ô tìm
- [T] Thanh lọc không đè bảng ở cỡ cửa sổ tối thiểu 760x550; Esc đóng Preview
- [T] Zoom 200/50/150/100% trên Word (Nội dung, Định dạng), Ô, Giao diện, Định dạng, Đối tượng (thẻ), Khác: nhãn "Zoom n%" hiện/ẩn đúng, khung vẽ to đúng, có thanh cuộn khi phóng to, 100% trả về vừa khung
- [T] Hai khung A và B cuộn cùng nhau khi phóng to; Ctrl + (+) tăng, Ctrl + 0 về 100%
- [T] Word 20.000 đoạn (bản sao): mở Preview dưới 0,3 giây, chuyển khối 12 ms, bộ nhớ khoảng 33 MB; bỏ ẩn phần giống nhau rồi Trước/Sau chỉ vài ms
- [M] Ctrl + lăn chuột bằng chuột thật trên khung A rồi khung B (cả hai khung cùng đổi zoom), lăn thường cuộn khi đang phóng to
- [M] Gõ trong ô tìm rồi Esc: chỉ xóa chữ; Esc lần hai đóng cửa sổ
- [M] Tone Tối và tiếng Nhật: chip, ô tìm, nhãn Zoom đọc rõ, không bị cắt
- [M] DPI 125% và 150%: thanh lọc và nhãn Zoom không đè nhau, chiều cao cửa sổ Excel còn vừa màn hình
- [M] Preview Giao diện của `.dvb` thật (bản sao): có thanh lọc và zoom giống Excel
- [M] Thẻ (Đối tượng) phóng to: chữ hơi mềm, chấp nhận được không (chưa kiểm chứng)
### Kết quả chạy máy cho v1.55.0 (2026-12-17, Sáng/Việt và Tối/Nhật)
- Đạt: zoom 144 phép kiểm, 0 lỗi ở cả hai tone (Word, Ô, Giao diện, Định dạng, Đối tượng, Khác); Chi tiết Word 82/0 lỗi; Preview Compare nhóm C/D 123 và 110 phép kiểm, 0 lỗi; lọc: chip cộng đúng tổng, ô tìm thu hẹp, báo không khớp, chip bật/tắt, thanh lọc không đè bảng ở 760x550. Word 20.000 đoạn: mở 0,18 đến 0,25 giây, chuyển khối 12 ms (4 ms sau khi sửa cache), bộ nhớ khoảng 33 MB.
- Báo FAIL còn lại là sai kỳ vọng của script, không phải lỗi app: t_xl5/t_xl5s "số khối 1 != n" (khối đơn), t_flt 4 mục từ khóa tìm (khối đầu không chứa từ khóa dự kiến; 'Font' khớp 6 dòng vì 2 control x 3 thuộc tính).
- Chưa kiểm chứng: mục [M], màn hình thật, DPI 125%/150%, `.dvb` thật, đổi zoom khi hiện đủ 20.000 đoạn mất 1 đến 2 giây. Settings thật đã khôi phục nguyên bytes.
## Checklist v1.55.1 (nhớ vị trí, kích thước Preview)
- [T] Đặt cỡ 900x620 ở Preview Word, đóng, mở lại Word và Excel: cùng cỡ 900x620; đổi ở Excel thì Word theo; `settings.json` có `PreviewBounds`
- [T] Excel không tự nới chiều cao khi đã có cỡ nhớ
- [M] Kéo Preview sang màn hình phụ, đóng, mở lại: đúng vị trí; phóng to rồi đóng: mở lại phóng to
- [M] Rút màn hình phụ rồi mở: cửa sổ vào màn hình còn lại
- [M] Lần đầu (xóa PreviewBounds khỏi settings): cỡ 1040x700 như cũ
- Chưa kiểm chứng: các mục [M]. Kết quả máy 2026-12-17: kích thước nhớ đúng (3 phép kiểm, 0 lỗi); settings thật đã khôi phục nguyên bytes.
## Checklist v1.55.2 (Xuất HTML tự mở trình duyệt)
- [M] Tab Sync: chọn dòng, Xuất HTML, lưu: báo cáo tự mở trong trình duyệt
- [M] Tab Compare: Xuất HTML (n) và nút Xuất HTML trong cửa sổ so sánh: cùng hành vi
- [M] Bấm Hủy ở hộp thoại Lưu: không mở gì, không báo lỗi
- [M] Lưu trùng tên file đang mở trong trình duyệt, hoặc lưu vào thư mục không ghi được: báo lỗi như cũ, không mở
- Chưa kiểm chứng: toàn bộ mục trên (cần thao tác hộp thoại Lưu bằng tay; máy test không tự bấm hộp thoại hệ thống).
## Checklist v1.56.0 (Preview Word đợt B: neo bình luận, ảnh thu nhỏ, bản đồ khác biệt)
Ký hiệu: [T] máy kiểm, [M] xem tay. Chỉ dùng bản sao file Word.
- [T] Bình luận: thẻ có dòng neo (“chữ” · Đoạn n) ở cả A và B; vị trí đoạn đổi đúng khi đoạn bị chèn (Đoạn 2 → Đoạn 3); chữ khác trong nội dung được tô
- [T] Hình: ảnh thu nhỏ Cũ/Mới hiện đúng, ghi kích thước px, bên B ghi "ảnh khác" và "to hơn 29%"; cửa sổ nhỏ nhất thì ảnh tự ẩn, chữ vẫn đủ
- [T] Dải bản đồ có ở mọi nhóm Preview Word; bấm dải nhảy đúng vị trí (20.000 đoạn: sai số dưới 1%); zoom 150% không hỏng
- [T] Nội dung chính, Định dạng chữ, Vùng phụ, Hình, Bình luận: mở, zoom 150/50/100%, Trước/Sau, cỡ nhỏ nhất 760x550 đều không lỗi (Sáng/Việt và Tối/Nhật, 18 + 10 phép kiểm, 0 lỗi)
- [M] Bình luận thật trong file Word của bạn (bản sao): neo đúng đoạn, bình luận phủ nhiều đoạn, bình luận trong bảng ("Bảng t, hàng r")
- [M] Hình thật (ảnh chụp, logo PNG/JPG, ảnh EMF): ảnh thu nhỏ đúng, ảnh khác/cùng ảnh đúng; file nhiều ảnh lớn: mở Compare có chậm không
- [M] Kéo dải bản đồ bằng chuột thật; nhìn dải ở tone Tối và DPI 125%/150%
- Chưa kiểm chứng: toàn bộ [M], bình luận trả lời lồng nhau, ảnh EMF/WMF, `.doc`.

### Kết quả chạy máy cho v1.56.0 (2026-12-17, Sáng/Việt và Tối/Nhật)
- Đạt: neo bình luận (ca/cb: p2 → p3), tô chữ khác, ảnh thu nhỏ (img_a 400x300 vs img_b 640x480, +29%), dải bản đồ trên huge_a/b 20.000 đoạn, 8 nhóm Word quét nhanh. Settings thật đã khôi phục nguyên bytes. Ghi chú: script test cũ (t_det, t_xl5...) đã bị dọn khỏi thư mục tạm nên hồi quy Excel đợt này không chạy lại; đợt B không đụng PreviewForm.

## Checklist v1.57.0 (Preview đợt C: ô chọn kiểu xem, số thứ tự và viền bảng Word)
- [ ] Preview Word Nội dung chính: góc phải thanh trên có ô `A | B / Hợp nhất / Chỉ khác biệt`, mặc định Chỉ khác biệt; A | B hiện đủ đoạn; Hợp nhất một cột, chữ xóa gạch đỏ, chữ thêm gạch chân xanh
- [ ] Danh sách đánh số trong Word hiện `1.`, `a)`, gạch đầu dòng và thụt theo cấp (so với Word thật); bảng có viền vẽ khung, bảng không viền chỉ kẻ mờ dưới hàng
- [ ] Bình luận, Định dạng, Hình (Word): Hợp nhất mờ, có lời giải thích khi rê chuột
- [ ] UserForm: Hợp nhất = chồng lớp như trước; Chỉ khác biệt làm mờ control không đổi; thẻ và Hình: các kiểu không hợp mờ
- [ ] Excel ô: Hợp nhất = một lưới, ô sửa ghi cũ → mới; Chỉ khác biệt làm mờ ô giống nhau
- [ ] Cửa sổ nhỏ nhất 760x550 vẫn thấy đủ ô chọn; zoom, bộ lọc, bản đồ, nhớ kích thước cửa sổ vẫn chạy
### Kết quả chạy máy cho v1.57.0 (2026-12-17, Sáng/Việt và Tối/Nhật, file Word tự dựng `C:\VbaSyncWord\c\num_a/b.docx` và bản sao Excel)
- Word: 8 kiểm tra 0 lỗi (mặc định Chỉ khác biệt, chuyển 3 kiểu, 6 nhãn số thứ tự, cờ viền bảng `True,True,True,False,True` đúng thứ tự bảng có/không viền); ảnh chụp xem đạt ở Sáng/Việt và Tối/Nhật, cửa sổ 760x550
- Excel/UserForm: 17 kiểm tra 0 lỗi (ô: 3 kiểu bật; UserForm: 3 kiểu bật; Định dạng và Đối tượng/thẻ: Hợp nhất và Chỉ khác biệt mờ)
- Hồi quy `t_mix` (8 nhóm Word) 18 kiểm tra 0 lỗi ở cả hai tone; `t_b` 10 kiểm tra (bản đồ khác biệt, ảnh, bình luận) 0 lỗi
- Chưa kiểm chứng: màn hình thật và DPI 125–150%, `.dvb` thật, file Word do Word tạo (nhiều kiểu danh sách Nhật, bảng gộp ô), ẩn hàng/cột giống nhau ở Excel

## Checklist v1.57.1 (Preview rộng tối thiểu 1040)
- [ ] Kéo thu nhỏ mọi Preview (Word, Excel, UserForm): không nhỏ hơn 1040 px rộng; chú thích Control sửa không che control ở UserForm
- [ ] Màn hình hẹp (laptop 125%): cửa sổ vẫn mở được, nút Đóng/Sau thấy đủ

## Checklist v1.57.2 (nút Xóa chọn khi mở tool)
- [ ] Đóng tool khi đang ở Compare có file ở hai thẻ, mở lại: nút thùng rác sáng; xóa chọn xong đóng mở lại: mờ
- [ ] Đóng tool ở Sync có file, mở lại: nút sáng theo file ở Sync
- Máy: 3 trường hợp (Compare có file, Compare không file, Sync) đúng Enabled

## Checklist v1.57.3 (vẽ lại cửa sổ chính sau khi đóng Compare)
- [ ] Compare một cặp file Word (.doc), Xem khác biệt, Ctrl+F, nhập chữ, bấm Esc: cửa sổ chính hiện đủ thẻ, thanh lọc, nút ngay, không cần mở cửa sổ khác
- [ ] Lặp lại 5 lần, và thử cả với cửa sổ phóng to

## Checklist v1.57.4 (danh sách Khối ngang khung A)
- [ ] Preview UserForm/Hình/Excel có danh sách Khối: cạnh dưới danh sách ngang cạnh dưới khung A · Cũ, ở cả cửa sổ nhỏ nhất và phóng to
- Máy: đo UserForm Sáng/Việt, chênh 1 px (viền), ảnh chụp đạt

## Checklist v1.57.5 (vẽ lại UserForm chính xác hơn)
- [ ] Preview `fr_KeisanKabekake`: nhãn `（㎝）` hiện một dòng `(㎝)`, không còn mảnh `(` lẻ loi; so với form thật trong Excel
- [ ] Form có nhãn Caption nhiều dòng (Label với xuống dòng): Preview hiện đủ các dòng; bảng khác biệt ghi `\n`
- [ ] Form dùng font `ＭＳ Ｐゴシック`/`MS UI Gothic`: độ rộng chữ gần form thật
- Máy: form trên bản sao 耐震計算ソフト, ảnh trước/sau đạt (nhãn đơn vị một dòng); chưa kiểm chứng nhãn có xuống dòng thật

## Checklist v1.57.6 (sao chép chữ trong bảng Preview)
- [ ] Bấm một ô trong bảng thuộc tính rồi Ctrl+C, dán sang Notepad: ra đúng chữ của ô
- [ ] Ctrl+Shift+C chép cả dòng (cột cách nhau Tab); chuột phải có 3 mục, Sao chép cả bảng có dòng tiêu đề
- [ ] Làm tương tự với danh sách Khối (Excel/UserForm) và Phần có khác biệt, bảng chi tiết (Word)
- Máy: Ctrl+C ô, Ctrl+Shift+C dòng, Ctrl+C ở danh sách Khối đúng (đã khôi phục clipboard của máy sau khi thử); chưa thử menu chuột phải và Preview Word bằng tay

## Checklist v1.57.7 (thứ tự Mục x / y)
- [ ] Sắp xếp bảng theo cột Loại, chọn dòng đầu rồi Xem khác biệt: hiện 1 / n; Mục sau đi đúng dòng kế bên dưới trong bảng
- [ ] Đang lọc Chỉ A/Chỉ B: chỉ duyệt các dòng đang hiện

## Checklist v1.58.0 (Hợp nhất / Chỉ khác biệt thêm nhóm)
- [ ] Excel Định dạng: Hợp nhất hiện một lưới (theo bên Mới), ô khác bên Cũ có góc và khung xanh; Chỉ khác biệt làm mờ ô giống, vùng đang xem không mờ
- [ ] Tên vùng: Hợp nhất hiện một thẻ, dòng Tham chiếu ghi cũ gạch đỏ rồi mới xanh lục; Chỉ khác biệt chỉ còn mục khác
- [ ] Danh sách sheet: Hợp nhất hiện một thanh tab (sheet đổi tên = tab đỏ cạnh tab xanh lục, sheet dời chỗ có ↔); Chỉ khác biệt chỉ còn tab có khác biệt
- [ ] Word Bình luận: Hợp nhất hiện tên tác giả, dòng neo rồi nội dung gộp chữ xóa/thêm; chuyển 3 kiểu không vỡ bố cục, zoom đúng
- [ ] Word Hình và Định dạng chữ vẫn chỉ có A | B (hai kiểu còn lại tắt mờ)
- Máy (bản sao file): Định dạng 3 kiểu không lỗi; Tên vùng, Sheet, Đối tượng dạng thẻ: Hợp nhất ẩn khung B, gộp đúng (Sheet: trạng thái tab 0,0,1,3,2 theo đúng thứ tự), Chỉ khác biệt còn 2 tab/2 mục; Word Bình luận (2 cặp file) 3 kiểu; hồi quy 19 + 8 + 18 kiểm tra không lỗi. Chưa thử DPI 125 đến 150 phần trăm, file Excel thật của bạn có Tên vùng khác nhau

## Checklist v1.58.1 (gập hàng/cột giống nhau)
- [ ] Excel mục Ô (chỉ bật Giá trị), Chỉ khác biệt: khối có hai ô cách xa nhau hiện cả hai ô, đoạn giống ở giữa gập thành thanh; số hàng/cột thật ở tiêu đề
- [ ] Bấm thanh gạch chéo: mở ra, cả hai khung A và B cùng mở; chuyển khối rồi quay lại thì gập lại
- [ ] A | B và Hợp nhất vẫn như bản 1.58.0 (cửa sổ 5 cột)
- Máy (bản sao file): 2 cặp file, Chỉ khác biệt bật gập, Expand mở đúng hàng 1 đến 3; hồi quy t_xl1 19 kiểm tra. Chưa thử khối rất nhiều ô khác, sheet rộng trên 12 cột khác nhau, DPI 125 đến 150 phần trăm

## Checklist v1.58.2 (số thứ tự kiểu Nhật)
- [ ] So sánh hai file Word có danh sách ①②③, 一二三, 甲乙丙, アイウ, イロハ: nhãn hiện đúng ký tự, không còn số thường
- [ ] Mẫu 第1条, (1) vẫn đúng
- Máy: file .docx tự dựng, 9 kiểu, mục 1 đến 3 và 10 đến 12 đúng như dự kiến. Chưa thử file Word thật của người Nhật, mục trên 20 hoặc quá bảng chữ

## Checklist v1.58.3 (ô gộp trong bảng Word)
- [ ] Bảng Word có ô gộp ngang (tiêu đề trải nhiều cột): Preview A | B và Hợp nhất vẽ một ô rộng, các hàng khác thẳng cột
- [ ] Ô gộp dọc: ô tiếp nối trống, không có đường ngang phía trên
- [ ] Bảng không gộp giữ nguyên như bản 1.58.2
- Máy: .docx tự dựng (tiêu đề gộp 3, gộp 2, gộp dọc, một ô đổi): A | B, Hợp nhất, Chỉ khác biệt đều chạy, ảnh chụp đúng. Chưa thử bảng gộp phức tạp (lồng nhau, gộp ngang kết hợp dọc), file Word thật, DPI 125 đến 150 phần trăm

## Checklist v1.59.0 (Reference, compile khi import)
- [ ] Import file có Reference MISSING (bản sao): hộp thoại liệt kê đủ Reference, MISSING màu đỏ; Enter = Hủy; Sao chép danh sách dán được; Tiếp tục thì import chạy
- [ ] Import với code có lỗi cú pháp (bản sao): hộp thoại hiện lỗi, component, dòng; Enter = Hủy import; file VBA gốc nguyên vẹn, thư mục code không bị thay đổi manifest
- [ ] Nút Mở file code mở đúng file trong thư mục code
- [ ] Chọn Vẫn ghi file: file được ghi, không hiện thêm hộp thoại cảnh báo lần hai, thanh dưới báo compile lỗi
- [ ] Bỏ tick Luôn hủy rồi import lỗi lần nữa: ghi file rồi mới báo như bản cũ
- [ ] Huy hiệu Reference OK / Compile OK hh:mm ở thanh dưới sau Export và Import; đổi file thì huy hiệu đổi theo
- Máy (bản sao Sample): ExcelHost.Import với BadTest.bas lỗi cú pháp trả CompName=BadTest, dòng 4, nội dung dòng đúng; đọc đủ 7 Reference; hai hộp thoại dựng và chụp ảnh đúng (tone Sáng, tiếng Nhật). Chưa thử luồng giao diện thật, Reference MISSING thật, Word, BricsCAD

## Checklist v1.59.1 (thanh trên cùng Preview)
- [ ] Excel Ô (Giá trị), Ô kèm Định dạng, Định dạng, Tên vùng, Sheet, Đối tượng, UserForm: bộ chọn sát phải, checkbox nằm trước bộ chọn
- [ ] Phóng to/thu nhỏ bằng Ctrl + lăn chuột: nhãn Zoom hiện giữa checkbox và bộ chọn
- [ ] Cửa sổ nhỏ nhất (1040 px) mà có nhiều checkbox: checkbox xuống dòng thứ hai, không đè lên tiêu đề; kéo rộng ra thì về một dòng
- [ ] Preview Sheet không còn checkbox Ẩn phần giống nhau; Chỉ khác biệt ẩn sheet giống nhau
- [ ] Word (Nội dung chính, Bình luận, Hình) và .dvb: bộ chọn sát phải như cũ
- Máy: Excel Ô (có/không Định dạng, rộng 1240 và 1040, có zoom), Word Nội dung chính. Chưa thử DPI 125 đến 150 phần trăm, tiếng Nhật, UserForm/.dvb thật

## Checklist v1.59.2 (nút khóa của bộ chọn kiểu xem)
- [ ] Ô kèm Định dạng (Hợp nhất và Chỉ khác biệt bị khóa): hai nút nền sọc chéo, chữ thường xám; A | B đậm
- [ ] Rê chuột lên nút khóa: con trỏ thường, không đổi nền, tooltip Không dùng được: ...; rê lên nút bấm được: bàn tay và nền xanh nhạt
- [ ] Tone Tối và tiếng Nhật: nút bấm được đậm, nút khóa sọc rõ, chữ không bị cắt
- [ ] Cửa sổ 1040 px: thanh trên vẫn gọn (checkbox xuống dòng nếu thiếu chỗ)
- Máy: dựng riêng bộ chọn 6 tình huống ở Sáng, Tối, tiếng Việt, tiếng Nhật (ảnh chụp đúng); chưa thử trong cửa sổ Preview thật

## Checklist v1.60.0 (Bỏ qua "Vị trí hàng" khi so sánh Excel)
- [ ] Tùy chọn so sánh (Excel): Frame "Bỏ qua khi so sánh" có hai nhóm "Áp cho Code, Giao diện, file text" và "Áp cho Nội dung workbook"; mục "Vị trí hàng" kèm chú thích, "Cột khóa" mặc định A
- [ ] Bỏ tick "Giá trị và công thức" thì "Vị trí hàng" và "Cột khóa" mờ; bỏ tick "Vị trí hàng" thì "Cột khóa" mờ
- [ ] Cặp A/B (chèn hàng 0807, đổi chỗ 0792-0794, SUM đổi): tắt thì ~104 dòng Sửa; bật khóa A chỉ còn Thêm 0807 và Sửa dòng SUM
- [ ] Dòng ghi chú của sheet nêu "đã ghép theo cột khóa", số hàng là số hàng sau khi căn; cột khóa trùng giá trị thì có thêm cảnh báo
- [ ] Dòng tóm tắt: "Bỏ qua: Vị trí hàng (khóa A)"; đổi tùy chọn khi có kết quả thì danh sách bị xóa để So sánh lại
- [ ] Cửa sổ Preview dạng Ô với kết quả đã căn hàng: xem hàng Thêm/Sửa hiển thị đúng
- [ ] Tiếng Nhật, tone Tối, file .xls và .xlsm
- Máy: chạy Compare trên bản sao A/B bằng script (kết quả đúng như trên, tắt thì như cũ); chụp hộp thoại Excel ba trạng thái. Chưa thử trong cửa sổ VbaSync thật, Preview, file lớn, cột khóa trùng nhiều, ô gộp
## Checklist v1.60.1 (tiêu đề nhóm trong Bỏ qua khi so sánh)
- [ ] Excel: "Áp dụng cho Code, Giao diện, file text"; nhóm "Áp dụng cho Nội dung workbook" chỉ hiện khi tick "Giá trị và công thức", bỏ tick thì ẩn và hộp thoại co lại
- [ ] Word, CAD: "Áp dụng cho Code, Giao diện" ở dòng riêng dưới tên Frame; Text, thư mục: "Áp dụng cho file text"
- [ ] Tiếng Nhật, tone Tối; tick lại "Giá trị và công thức" thì "Vị trí hàng" và "Cột khóa" giữ giá trị cũ
- Máy: chụp hộp thoại Excel (có/không tick Giá trị), Word, CAD, Text; chưa xem trong cửa sổ VbaSync thật, tiếng Nhật, tone Tối
## Checklist v1.60.2 (chú thích Vị trí hàng)
- [ ] Chú thích ô Vị trí hàng kết thúc "...không làm lệch hàng khác"; ô Cột khóa và nhãn nằm sát dưới dòng chú thích
- Máy: chụp hộp thoại Excel; chưa xem trong cửa sổ thật

## Checklist v1.60.3 (Cột khóa cùng hàng với chú thích)
- [ ] Ô Cột khóa và chú thích "Cột dùng để nhận ra..." cùng một hàng, chú thích bên phải ô chọn, không đè lên nhau
- Máy: chụp hộp thoại Excel (tiếng Việt và tiếng Nhật); chưa xem trong cửa sổ thật

## Checklist v1.60.4 (thụt lề trong khung Bỏ qua)
- [ ] Các ô tick, chú thích và hàng Cột khóa trong khung Bỏ qua thụt 20 px so với nhãn "Áp dụng cho ..." (Excel, Word, CAD, Text)
- [ ] Chú thích dài của Vị trí hàng xuống hai dòng khi hết chỗ, không bị cắt; tiếng Nhật, tone Tối
- Máy: chụp hộp thoại Excel và Word; chưa xem trong cửa sổ thật

## Checklist v1.60.5 (hộp thoại rộng 760 px)
- [ ] Hộp thoại Tùy chọn so sánh rộng 760 px (mọi loại file); chú thích Vị trí hàng vừa một dòng, không còn khoảng trống thừa trước hàng Cột khóa
- [ ] Tiếng Nhật, tone Tối, DPI 125 đến 150 phần trăm: chú thích vừa một dòng hoặc xuống hai dòng đủ chỗ, không bị cắt
- Máy: chụp hộp thoại Excel; chưa xem trong cửa sổ thật

## Checklist v1.60.6 (Esc đóng cửa sổ Setting)
- [ ] Mở Setting, bấm Esc: cửa sổ đóng như bấm Hủy (không lưu thay đổi)
- [ ] Đang mở danh sách thả xuống (preset màu, font, cỡ chữ) mà bấm Esc: chỉ đóng danh sách, cửa sổ Setting còn nguyên (chưa kiểm chứng)
- [ ] Đang gõ trong ô số (số bản backup...) bấm Esc: đóng cửa sổ
- Máy: gọi ProcessCmdKey bằng script (Esc trả True và DialogResult Cancel, phím khác không bị chặn); chưa thử bấm phím thật

## Checklist v1.60.7 (SYNC MODE: nút chọn nhanh mờ khi không có gì để chọn)
- [ ] Chưa chọn file VBA/thư mục: Chọn file đã sửa, Chọn tất cả, Bỏ chọn đều mờ
- [ ] Có danh sách nhưng không có file Đã sửa: Chọn file đã sửa mờ, Chọn tất cả sáng, Bỏ chọn mờ
- [ ] Có file Đã sửa: cả Chọn file đã sửa và Chọn tất cả sáng; tick một file thì Bỏ chọn sáng, bỏ tick hết thì mờ lại
- [ ] Đang Export/Import/làm mới: cả ba mờ, xong thì trở lại đúng trạng thái; đổi bộ lọc (Đã sửa, Mới, Xung đột) cập nhật theo file đang hiện
- [ ] Tone Tối, tiếng Nhật; COMPARE MODE không đổi
- Máy: dựng MainForm trong script, đặt danh sách giả (Unchanged/Modified), kiểm tra 6 trạng thái đúng; chưa thử bằng thao tác thật hay bộ lọc

## Checklist v1.60.8 (nút So sánh xám khi chưa đủ hai file)
- [ ] COMPARE MODE chưa chọn file A hoặc B: nút So sánh (F5) màu xám, chữ đậm, giống nút Export của SYNC MODE khi chưa có file
- [ ] Chọn đủ hai file: nút So sánh trở lại xanh; đang so sánh nút mờ nhưng vẫn xanh
- [ ] Tone Tối, tiếng Nhật
- Máy: kiểm Kind và Enabled ở ba trạng thái (không file, đủ hai file, chỉ file A) và chụp nút; chưa xem trong cửa sổ thật

## Checklist v1.60.9 (nhãn thông báo, Khôi phục backup, khối lọc Compare)
- [ ] SYNC MODE chưa chọn file VBA: thông báo "Hãy chọn file VBA" màu xanh lá (không còn đỏ)
- [ ] Nút Khôi phục backup mờ khi chưa chọn file VBA; chọn file thì sáng; đang Export/Import thì mờ
- [ ] COMPARE MODE vừa mở, chưa có kết quả: Khác nhau, Chỉ A, Chỉ B mờ; Tất cả sáng ở trạng thái đang chọn (giống SYNC MODE); có kết quả thì sáng theo số lượng
- [ ] Bấm Xóa chọn rồi quay lại: các nút lọc Compare mờ lại; tone Tối, tiếng Nhật
- Máy: dựng MainForm trong script, kiểm thông báo, nút Khôi phục (không file, có file, đang xử lý) và bốn nút lọc Compare; chưa xem trong cửa sổ thật

## Checklist v1.60.10 (chỉ tăng số phiên bản)
- [ ] Hộp thoại giới thiệu/Check for Update hiện 1.60.10; chức năng giữ nguyên như 1.60.9

## Checklist v1.60.11 (sửa lỗi nhóm dễ)
- [ ] Chạy `test/auto/GroupA.ps1`: 13 PASS, còn FAIL T-C01, T-C02, T-C11 (chưa sửa)
- [ ] So sánh Excel: ô có chữ `\n` khác ô xuống dòng thật; ô định dạng khoa học (1.23E+05) hiện số, không hiện ngày; ngày serial dưới 60 đúng
- [ ] Tiếng Nhật: mở Compare, Preview, đổi qua lại nhiều lần không lỗi, chữ dịch như trước
- [ ] File text UTF-16 (PowerShell Out-File) so sánh/import hiện đúng chữ
- [ ] Mở .docx 0 byte để so sánh: báo "File Word rỗng, bị cắt hoặc không phải .docx"
- Máy: chỉ chạy script nhóm A (reflection); chưa thử trong cửa sổ thật

## Checklist v1.60.12 (ghi file an toàn, ký tự ngoài CP932)
- [ ] Đổi cài đặt, đóng mở lại: cài đặt còn; không có file `settings.json.tmp` còn sót
- [ ] Sửa settings.json thành một trường sai kiểu (`BackupKeep: abc`): mở app, các cài đặt khác còn
- [ ] Làm hỏng manifest (cắt cụt `.vbasync.json`): có `.vbasync.json.corrupt` cạnh file
- [ ] Module có emoji: Import rồi Export ngay: file trong thư mục code còn emoji; sửa code trong Excel rồi Export: file được cập nhật bình thường
- Máy: kiểm bằng script nhóm A (16 PASS) và một lần Save/Load; chưa thử với Excel thật

## Checklist v1.60.13 (sửa lỗi backup)
- [ ] Import vài lần liên tiếp khi file VBA không đổi: các backup khác nội dung vẫn còn, chỉ giữ một bản trùng
- [ ] Khôi phục một backup rồi Import nhiều lần (vượt số backup giữ): backup an toàn của lần Khôi phục vẫn còn trong danh sách
- [ ] Khôi phục khi manifest bị khóa hoặc file VBA đang mở: báo lỗi, file VBA và thư mục code không đổi
- [ ] Import, sửa một file code trong lúc import chạy: file đó hiện Đã sửa sau khi xong
- [ ] Không còn thư mục .part trong .vbasync_backup
- Máy: kiểm bằng GroupB.ps1; chưa thử Import/Restore thật với Excel
## Checklist v1.60.14 (Import an toàn hơn)
- [ ] Đặt file bản sao thành Read-only rồi Import: báo ngay, không tạo backup, không mở Excel
- [ ] Import file lớn/chậm, trong lúc đó lưu file VBA từ chương trình khác: Import dừng, báo file bị đổi, file giữ thay đổi đó
- [ ] Import bình thường (không đụng file): vẫn thành công, không báo nhầm file bị đổi (Excel, Word, .dvb)
- [ ] Khóa .vbasync.json (mở chế độ không chia sẻ) khi Import: thông báo nói code đã vào file VBA, chỉ manifest lỗi
- Máy: chỉ build, chưa chạy thật

## Checklist v1.60.15 (an toàn khi gõ mật khẩu, Compile)
- [ ] Bản sao Excel khóa project (mật khẩu đã biết): Compare/Export vẫn mở khóa được, không báo nhầm không nhập được; thử cả Word
- [ ] Trong lúc VbaSync mở khóa, bấm sang Notepad: Notepad không nhận ký tự nào, VbaSync báo không mở khóa được
- [ ] BricsCAD (bản của test): mở sẵn một hộp thoại, chạy Import/Export có Compile: hộp thoại đó không bị đóng
- [ ] Compile bằng lỗi thật vẫn báo đúng thông báo lỗi
- Máy: chỉ build, chưa chạy thật

## Checklist v1.60.16 (giao diện)
- [ ] Sync: bấm Export/Import, trong lúc chạy bấm tick ô trong bảng: ô tick không đổi, nút Import vẫn mờ
- [ ] Hộp thoại Xác nhận import: Tab sang nút Không rồi Enter: ra Không (hủy); Enter ngay khi mở: vẫn ra nút mặc định; Esc: hủy
- [ ] Hộp thoại có ô Ghi chú: Enter trong ô ghi chú không chốt hộp thoại
- [ ] Bảng Sync: bấm tiêu đề Dòng: 9 đứng trước 10 và 100, cả hai chiều
- [ ] Xuất báo cáo vào thư mục không có quyền ghi: có thông báo lỗi, chuột về bình thường
- Máy: chỉ build, chưa xem trên cửa sổ thật

## Checklist v1.60.17 (phím Esc)
- [ ] Khôi phục backup: bấm vào danh sách rồi Esc: hộp đóng; chọn một bản, Tab sang nút rồi Esc: đóng
- [ ] Hộp nhập mật khẩu: Esc khi focus ở nút hoặc ở ô nhập: hủy
- [ ] Compare: Ctrl+F rồi Esc: chỉ thanh Find đóng; Esc lần nữa: cửa sổ đóng; không mở Find: Esc đóng cửa sổ như trước
- Máy: chỉ build và thử RestoreForm bằng reflection

## Checklist v1.60.18 (hộp tiến độ)
- [ ] Import chậm (>0,5 giây) vài lần liên tiếp rồi kéo/đổi kích thước cửa sổ chính: không lỗi, lớp che mờ vẫn đi theo cửa sổ khi đang chạy
- [ ] File khóa mật khẩu: hộp tiến độ ẩn lúc hỏi mật khẩu rồi hiện lại đúng một lần, không chớp, không biến mất
- Máy: chỉ build

## Checklist v1.60.19 (báo cáo, rò GDI)
- [ ] Compare (tab và cửa sổ so sánh): Xuất báo cáo vào thư mục không có quyền ghi: có thông báo lỗi, không hộp thoại lỗi chưa xử lý
- [ ] Kéo file vào cửa sổ chính nhiều lần (vài chục): lớp mờ vẫn đúng, hai thẻ vẫn sáng; Task Manager cột GDI objects không tăng đều
- [ ] Nút có biểu tượng + chữ (ví dụ nút trong tab Sync) vẫn vẽ đúng, rê chuột nhiều lần không tăng GDI
- Máy: chỉ build

## Checklist v1.60.20 (Find)
- [ ] Compare: Ctrl+F, gõ chuỗi không có: hiện Không tìm thấy đỏ; gõ lại chuỗi có kết quả hoặc xóa ô: dòng đỏ biến mất
- Máy: chỉ build

## Checklist v1.60.21 (tắt máy khi đang bận)
- [ ] Đang Import chậm, bấm nút đóng cửa sổ: vẫn bị chặn, có thông báo như cũ
- [ ] Đang Import/Compare, Windows Đăng xuất hoặc Tắt máy: VbaSync không hiện cảnh báo chặn tắt máy; sau khi đăng nhập lại, file VBA mở được, không còn EXCEL.EXE mồ côi
- Máy: chỉ build, chưa thử đăng xuất

## Checklist v1.60.22 (dừng tiến trình đúng)
- [ ] Export/Import/Compare với Excel và Word bình thường: không còn EXCEL.EXE/WINWORD.EXE do VbaSync mở sau khi xong
- [ ] Excel/Word của bạn đang mở sẵn: không bị đóng
- Máy: GroupA T-H17 PASS; chưa thử với Excel/Word thật

## Checklist v1.60.23 (mật khẩu mở file, dừng Excel treo)
- [ ] Sync, chọn bản sao .xlsm đặt mật khẩu mở file, Export: hiện hộp "File Excel đặt mật khẩu mở"; nhập đúng thì Export chạy bình thường
- [ ] Như trên, nhập sai 3 lần hoặc bấm Hủy: báo lỗi rõ, không treo, không còn EXCEL.EXE mồ côi
- [ ] Import file đặt mật khẩu mở: cũng hiện hộp hỏi mật khẩu trước khi backup/ghi
- [ ] Hủy giữa chừng khi Excel đang chạy: dừng trong khoảng 3 giây
- Máy: GroupC T-G07, T-G07b, T-G08, T-G09 PASS (Excel thật, chạy ẩn)

## Checklist v1.60.24 (kéo thả, mở cửa sổ so sánh)
- [ ] Kéo thả 1 file .xlsm vào cửa sổ: vùng thả và nhãn hiện như cũ; kéo thư mục chứa nhiều file thì không bị giật
- [ ] Tab Compare: kéo 2 file vào, nhãn/vùng thả đúng như cũ
- [ ] Mở rồi đóng cửa sổ so sánh bình thường: cửa sổ chính ẩn khi cửa sổ so sánh mở, hiện lại khi đóng
- Máy: GroupD T-U11..T-U16 (ngoài màn hình); chưa thử kéo thả thật bằng chuột

## Checklist v1.60.25 (chặng 4: tên component, đường dẫn dài, Compare bận, Preview)
- [ ] Thư mục code có Option.bas (hoặc Date.bas): Import báo rõ tên là từ khóa, file VBA không bị đổi, Excel không mở
- [ ] Có Mod1.bas và mod1.cls cùng lúc: Import báo trùng tên
- [ ] Error.bas, Name.bas vẫn import bình thường (Excel nhận các tên này)
- [ ] Thư mục code đặt sâu để đường dẫn > 259 ký tự: Export/Import báo "đường dẫn quá dài" kèm số ký tự phải rút
- [ ] Compare đang chạy, bấm Export (hoặc Import) ở tab Sync: báo "Compare đang chạy..." và không chạy
- [ ] Mở 2-3 Preview cùng lúc: các cửa sổ xếp lệch nhau, đóng hết rồi mở lại: cửa sổ đầu vẫn ở vị trí đã nhớ
- Máy: GroupD T-H19, T-H20, T-C21, T-U12b PASS; chưa thử bằng chuột trên màn hình thật

## Checklist v1.61.0 (Sync nhận .xls và .doc, giai đoạn 1: chỉ Export)
- [ ] Kéo `.xls` vào thẻ File VBA: thẻ xanh lá "Thả để chọn ...", thả xong hiện "Đồng bộ code Excel VBA"; kéo `.doc`: thẻ xanh dương, "Đồng bộ code Word VBA"
- [ ] Kéo `.xlsx`, `.docx`, `~$x.xls`: bị từ chối (thẻ đỏ), thẻ cũ giữ nguyên
- [ ] Chọn file bằng hộp thoại: bộ lọc mặc định thấy cả `.xls` và `.doc`
- [ ] Export `.xls` (bản sao): đủ component, tên chữ Nhật (自動抽出.bas...) không vỡ, UserForm có .frx; Excel tự đóng; file `.xls` không đổi
- [ ] Export `.doc` (bản sao): đủ component; Word tự đóng; file `.doc` không đổi; không sinh `.docm`/`.xlsm` cạnh file
- [ ] Sửa một file `.bas` ngoài, Làm mới: hiện Đã sửa; bấm Import: báo "Import và Khôi phục backup chưa hỗ trợ file .xls/.doc...", không mở hộp thoại, file gốc không đổi
- [ ] Bấm Khôi phục backup với `.xls`/`.doc`: báo cùng thông báo, không mở hộp thoại
- [ ] Hồi quy: `.xlsm`, `.docm`, `.dvb` Export/Import vẫn bình thường
- Máy: GroupI 6 PASS; chuột thật đạt với `.xls` và `.doc`; chưa thử Hủy giữa chừng Export `.xls`/`.doc`

## Checklist v1.62.0 (Sync nhận .xls và .doc, giai đoạn 2: Import và Khôi phục backup)
- [ ] .xls (bản sao): Export, sửa một .bas (thêm hàm, có chữ Nhật trong chú thích), Làm mới, tick, Import: hộp xác nhận có dòng lưu ý .xls/.doc; xong báo Compile OK; Export lại thấy hàm mới, các file khác không đổi
- [ ] Như trên với .doc (bản sao); file sau Import vẫn là .doc (mở bằng Word, không phải .docm)
- [ ] .doc: kích thước tăng sau Import đầu là bình thường; Import tiếp 4 lần kích thước gần như không đổi
- [ ] Import UserForm (.frm) của .xls/.doc: Compare trước/sau chỉ khác form đó, giao diện không đổi
- [ ] Sửa code sai cú pháp rồi Import: báo lỗi compile, mặc định không ghi file gốc (hash không đổi)
- [ ] Hủy giữa lúc Import: file gốc không đổi, không sót EXCEL/WINWORD
- [ ] Mở sẵn file trong Excel/Word rồi Import: báo file đang mở, không ghi
- [ ] Khôi phục backup: chọn bản vừa tạo, hash file trở về như lúc đầu, có thêm backup an toàn
- [ ] Hồi quy: .xlsm, .xlam, .docm, .dotm, .dvb Import/Khôi phục vẫn bình thường
- Máy: GroupJ 9 PASS, GroupI 6 PASS, GroupH/F/E/G đạt; chuột thật đạt với .xls và .doc (Import, Khôi phục); chưa thử file .xls/.doc khóa VBA hay mật khẩu mở

## Checklist v1.63.0 (Sync: .xls/.doc đặt mật khẩu mở file, khóa VBA; giai đoạn 3)
- [ ] Bản sao .xls đặt mật khẩu mở: Export hiện hộp nhập mật khẩu, nhập đúng thì Export xong (19 component với mẫu 連絡表.xls)
- [ ] Như trên với .doc (Word)
- [ ] Nhập sai 3 lần thì dừng có thông báo; bấm Hủy ở hộp nhập thì báo đã hủy; không treo, không sót EXCEL/WINWORD
- [ ] Sửa .bas, Import vào file mật khẩu mở (cả .xls và .doc): hỏi mật khẩu, Compile OK; mở file kết quả bằng Excel/Word vẫn bị hỏi mật khẩu (mật khẩu không bị gỡ)
- [ ] Khôi phục backup file mật khẩu mở: file về như cũ
- [ ] .xlsm/.xlam đặt mật khẩu mở: Import cũng hỏi mật khẩu (trước v1.63.0 báo lỗi)
- [ ] .doc khóa VBA ( 09_pass.doc bản sao): Export, Import hỏi mật khẩu project VBA, người dùng tự gõ
- [ ] .xls khóa VBA (cần có file mẫu): Export và Import hỏi mật khẩu project
- [ ] Hồi quy .xlsm/.docm/.dvb Export, Import
- Máy: GroupM 6 PASS, GroupJ 9 PASS, GroupC đạt; chưa thử bằng chuột thật và chưa có .xls khóa VBA

## Checklist v1.63.1 (sửa hộp Khôi phục backup; file khóa VBA .xls/.doc)
- [ ] Import một file (trạng thái cột trống cũng được) rồi bấm Khôi phục backup: mở hộp bình thường, không có hộp lỗi chưa xử lý, cột Nội dung hiện đúng tên file
- [ ] Khôi phục chọn bản vừa tạo: hash về như gốc
- [ ] 連絡表_pass.xls (bản sao): Export nhập mật khẩu VBA, ra 19 component; Import hỏi lại mật khẩu, Compile OK; Export không hộp nhập báo vẫn khóa
- [ ]  09_pass.doc (bản sao): như trên, 14 component
- [ ] Nhập sai mật khẩu VBA 3 lần: dừng có thông báo, không treo (chưa thử)
- Máy: GroupN 5 PASS; chuột thật đạt .xls và .doc khóa VBA (Export, Import, Khôi phục)

## Checklist v1.64.0 (Khôi phục mặc định đưa cả cửa sổ về mặc định)
- [ ] Kéo cửa sổ chính sang chỗ khác, đổi kích thước; mở Cài đặt, Khôi phục mặc định (câu hỏi có nhắc kích thước và vị trí cửa sổ), Có, Lưu: cửa sổ chính về 1200x760 giữa màn hình
- [ ] Như trên khi đang mở cửa sổ so sánh chi tiết (Compare) và Preview: về cỡ mặc định, bỏ phóng to
- [ ] Khôi phục mặc định rồi bấm Hủy (không Lưu): cửa sổ giữ nguyên
- [ ] Đóng và mở lại app sau Lưu: cửa sổ chính vẫn ở giữa, cỡ mặc định; mở cửa sổ Compare/Preview mới cũng cỡ mặc định
- [ ] Giao diện tiếng Nhật: câu xác nhận có bản dịch
- Máy: build 0 lỗi; ResetAll xóa vị trí (reflection); chưa thử cửa sổ đang mở bằng chuột

## Checklist v1.65.0 (Find: Mới / Cũ / Cả hai)
- [ ] Ctrl+F trong cửa sổ Compare: ô chọn vùng tìm mặc định **Mới**, danh sách đúng thứ tự Mới, Cũ, Cả hai
- [ ] Tìm một từ có ở cả hai bên: Mới chỉ tô khung phải, Cũ chỉ tô khung trái, Cả hai tô cả hai khung; bộ đếm n / tổng đúng
- [ ] Cả hai: ▲ ▼ / Enter đi lần lượt qua kết quả của hai khung, khung và NavBar cuộn tới đúng chỗ
- [ ] Đổi mục khi đang có từ tìm: kết quả cập nhật ngay; từ không có thì báo Không tìm thấy
- [ ] Giao diện tiếng Nhật: mục hiện 新規 / 旧 / 両方, chữ không bị cắt
- Máy: build 0 lỗi; GroupO 6 PASS; chưa thử bằng chuột thật

## Checklist v1.65.1 (Khôi phục mặc định: Nhật + Sáng)
- [ ] Đang Tiếng Việt, tone Tối: Cài đặt, Khôi phục mặc định, Có: nút Tiếng Nhật và tone Sáng được chọn
- [ ] Lưu: app hỏi khởi động lại, mở lại thì giao diện tiếng Nhật, tone Sáng
- [ ] Hủy (không Lưu): ngôn ngữ và tone giữ nguyên
- Máy: build 0 lỗi; ResetAll cho ja + Light (reflection); chưa thử bằng chuột thật

## Checklist v1.66.0 (Compare: dòng dính tên Module / Sub)
- [ ] Mở Compare một module/UserForm dài, cuộn xuống giữa một Sub: mỗi khung hiện dòng dính nền xanh nhạt với số dòng khai báo, nhãn loại, tên Module và chữ ký hàm
- [ ] Hai bên khác tên hàm (đổi tên Sub): mỗi khung hiện tên của bên mình, số dòng riêng
- [ ] Cuộn tới hàm chỉ có ở B: khung A (vùng đệm xám) không hiện dòng dính; B có tên hàm và nút
- [ ] Cuộn tới phần khai báo đầu module: không hiện dòng dính (ngoài hàm); ở dòng 1 cũng không hiện
- [ ] Bôi chọn: kéo chuột trên dòng dính chọn chữ, kéo ra ngoài mép phải thì chữ tự cuộn và chọn hết; kéo lại trái thì cuộn về; Ctrl+C dán ra đúng chữ; nhấp đúp chọn cả từ
- [ ] Bấm nút ⤒ ở khung A: dòng khai báo của A lên đầu khung, khung B cuộn theo tới dòng tương ứng, dòng dính biến mất; bấm ⤒ ở khung B tương tự; rê chuột vào nút hiện tooltip
- [ ] Cửa sổ nhỏ nhất: dòng dính một dòng, chữ cắt ở mép nút, nút vẫn hiện
- [ ] Tìm kiếm (Ctrl+F) vẫn thấy kết quả ở dòng đầu khung (không bị dòng dính che)
- [ ] File không phải .bas/.frm/.cls (ví dụ .txt, .xlsx): không có dòng dính; tone Tối và giao diện tiếng Nhật hiển thị đúng
- Máy: build 0 lỗi; GroupP 14 PASS; chưa thử bằng chuột thật

## Checklist v1.66.1 (sửa dòng dính)
- [ ] Chuyển tới mục tên có `< >` (Sheet ...<入力禁止>): không còn hộp thoại lỗi
- [ ] Dòng dính chỉ hiện khi dòng đầu khung là thân hàm; ẩn ở dòng khai báo, End Sub, dòng trống ngoài hàm
- [ ] Chữ trên dòng dính rõ nét, cùng font với khung code

## Checklist v1.66.2 (dòng dính theo ngôn ngữ chọn)
- [ ] So sánh file `.txt` chứa code VBA, chọn VBA ở ô giao diện code: có dòng dính `tên file › Sub ...`, không có nhãn loại; chọn Tự động / Văn bản thường / Python: dòng dính tắt
- [ ] File `.bas/.frm/.cls` ở Tự động: vẫn có nhãn Module/UserForm/Class
- [ ] Mục dữ liệu ([Sheet] ... · Giá trị, Định dạng, Đối tượng): không có dòng dính, không lỗi

## Checklist v1.66.3
- [ ] So hai file `.txt` khác tên, chọn VBA: dòng dính khung A hiện tên file A (bỏ đuôi), khung B hiện tên file B; tiêu đề cửa sổ vẫn là "A ⇄ B"
- [ ] Hai file cùng tên: hai khung cùng tên

## Checklist v1.67.0
- [ ] Đổi tên tạm %APPDATA%\VbaSync rồi mở VbaSync: giao diện tiếng Nhật, tone Sáng (xong thì khôi phục thư mục)
- [ ] Đổi sang tiếng Việt/tone Tối, bấm Khôi phục mặc định: về tiếng Nhật + tone Sáng, giống lần mở máy mới
- [ ] Người dùng đã lưu tiếng Việt: mở lại vẫn tiếng Việt

## Checklist v1.71.0 (luồng Compare → Preview của .dwg, làm trên bản sao)
- [ ] Nhấp đúp dòng bản vẽ mở cửa sổ Compare; nút Preview sáng, không có ô chọn ngôn ngữ
- [ ] Chỗ sửa/thêm/xóa/di chuyển ghép đúng cặp; số ở chú thích khớp dòng tóm tắt
- [ ] ▲▼ đi từng chỗ khác; bấm Preview (hoặc chuột phải → Preview) mở đúng khối đó
- [ ] Preview: chú thích là ô màu; không còn Mục trước/sau, Xuất HTML
- [ ] So thư mục: Mục trước/sau đổi file, Preview theo file đang xem; Xuất HTML ở Compare và ở tab

## Checklist v1.70.0 (Tùy chọn so sánh CAD, làm trên bản sao)
- [ ] Hộp thoại đúng như mockup, cả tiếng Nhật; bốn ô con của Định dạng mờ khi Định dạng tắt; tùy chọn được nhớ sau khi đóng app
- [ ] Bật Định dạng: đổi màu, kiểu nét, độ dày, kiểu chữ của đối tượng thì báo khác đúng mục; không đổi gì thì không báo khác giả
- [ ] 000-B001: bật "trùng khít" và kiểm tra số đối tượng giảm
- [ ] Thuộc tính theo tên, TEXT và MTEXT, khoảng trắng trong text
- [ ] So bản vẽ với chính bản sao của nó: ra Giống

## Checklist v1.69.0 (Preview bản vẽ, làm trên bản sao)
- [ ] Nhấp đúp dòng .dwg khác nhau: Preview mở, hình giống bản vẽ trong CAD (đường, chữ Nhật, kích thước, block, khung tên)
- [ ] A | B, Hợp nhất, Chỉ khác biệt; kéo chuột dời, lăn chuột phóng to quanh con trỏ; Toàn bản vẽ
- [ ] Chọn khối ở danh sách trái, ở bảng, nút Trước/Sau; Mục trước/Mục sau giữa các bản vẽ; lọc Di chuyển và ô tìm
- [ ] Dòng Chỉ A / Chỉ B: một bên trống
- [ ] Tùy chọn: bỏ từng đối tượng, đổi sai số, lớp theo tên; kết quả đổi đúng và được nhớ
- [ ] Tiếng Nhật, tone Tối, DPI 125% / 150%

## Checklist v1.68.0 (so sánh .dwg, làm trên bản sao)
- [ ] Tab Compare: chọn / kéo thả hai file .dwg, So sánh; nhấp đôi dòng mở cửa sổ so sánh, nội dung khác đúng với bản vẽ
- [ ] Hai thư mục .dwg: danh sách Khác nhau / Chỉ A / Chỉ B đúng, Xuất HTML mở được
- [ ] Cặp cũ/mới thật sửa trên bản cũ: số Sửa/Thêm/Xóa đúng
- [ ] Cặp do tool vẽ lại thật: kiểm tra ghép nhầm hoặc báo Thêm/Xóa sai, gửi lại mẫu
- [ ] BricsCAD đang mở sẵn bản vẽ khác: không bị đóng hay sửa; chưa mở: không còn tiến trình bricscad sau khi so
- [ ] Tiếng Nhật

## Checklist v1.67.3 (căn lề Sync / Compare)
- [ ] Sync mode và Compare mode: chữ tiêu đề, cạnh trái thẻ trái, cạnh trái danh sách thẳng một đường dọc
- [ ] Cạnh phải thẻ phải, cạnh phải danh sách, cạnh phải nút Cài đặt thẳng một đường dọc
- [ ] Thử tiếng Nhật, tone Tối, phóng to cửa sổ, DPI 125% / 150%

## Checklist v1.67.2 (Icon)
- [ ] Icon VbaSync ở Start menu, thanh tác vụ, Explorer (icon trung bình/lớn): bốn góc bo mịn, không bậc thang (nếu còn cũ thì ghim lại shortcut hoặc xóa cache icon)
- [ ] Tone Sáng và Tối của Windows đều nhìn ổn

## Checklist v1.67.1 (Check for Update, cần bản phát hành thật nên thử từ bản 1.67.1 lên bản kế)
- [ ] Bấm Update: cửa sổ cũ đóng hẳn rồi mới thấy cửa sổ mới; không có lúc hai cửa sổ cùng hiện; hộp thoại "đã cập nhật" chỉ hiện ở bản mới
- [ ] Để bản cũ đang bận (đang Import/Compare) rồi bấm Update: sau khoảng 20 giây bản mới tự thoát, bản cũ còn nguyên, VbaSync.exe là bản cũ, log có "Update rollback"
- [ ] Sau cập nhật thành công: VbaSync.exe.bak là bản cũ; lần cập nhật sau xóa .bak và .failed cũ
## v1.72.0 màu thẻ và nhãn loại file
- [ ] Sync: chọn file .dvb, thẻ File VBA và nút Import màu hồng mận; thử cả tone Tối.
- [ ] Compare: cặp .dwg thẻ xanh ngọc (thẻ chính và cửa sổ Compare), cặp .dvb thẻ hồng mận; kéo file vào cũng đúng màu.
- [ ] Menu Đổi: nhãn theo đuôi file, tên các dòng thẳng cột; cặp .xls với .xlsm hiện [XLS→XLSM]; thư mục hiện [Thư mục] (tiếng Nhật: [フォルダー]).

## v1.72.1 tên đối tượng DWG
- [ ] Preview DWG: block có PARTS trùng DEVICE chỉ hiện tên một lần (tiêu đề, cột Vị trí, cột Đối tượng); PARTS khác DEVICE vẫn hiện cả hai.

## v1.73.0 mở thẳng Preview
- [ ] Cài đặt > Chung: 3 nhóm, không chữ nào bị cắt (tiếng Việt và tiếng Nhật, tone Tối); checkbox mặc định chọn; Khôi phục mặc định thì chọn lại.
- [ ] Compare: nhấp đúp DWG, mục ô Excel, mục Word, giao diện UserForm: mở thẳng Preview, đóng thì về danh sách.
- [ ] Nhấp đúp module code: vẫn mở cửa sổ Compare.
- [ ] Bỏ chọn checkbox: nhấp đúp mở cửa sổ Compare như cũ.

## v1.73.1 rà tiếng Nhật
- [ ] Đổi sang tiếng Nhật, mở lại: Cài đặt, thẻ kéo thả, nút So sánh, chú thích Preview không bị cắt chữ.
- [ ] So sánh 2 file Word khác định dạng, thiết lập trang, hình: cửa sổ Compare, Preview, Xuất HTML hiện tiếng Nhật; chữ trong tài liệu giữ nguyên.
- [ ] Gây lỗi (file VBA Read-only rồi Import): thông báo hiện tiếng Nhật.
- [ ] Giao diện tiếng Việt không đổi.

## v1.73.2
- [ ] Preview Word tiếng Nhật: nhãn đoạn là 段1, 段2...; tiếng Việt vẫn là Đ1.

## v1.73.3
- [ ] Cài đặt > Chung: tên nhóm đậm chữ đen, nhãn không đậm, không bị cắt chữ (Việt, Nhật, tone Tối).

## v1.73.4
- [ ] Cài đặt > Chung: tên nhóm cùng cỡ với "Bộ màu có sẵn", không đè đường kẻ (Việt, Nhật).

## v1.73.5
- [ ] Preview DWG: nhãn cột Khối, Loại phân biệt rõ, cả khi dòng đang chọn; thu nhỏ cửa sổ không mất chữ; tone Tối.

## v1.73.6
- [ ] Preview Excel, Word, DWG: nhãn Khối/Loại rõ; chọn dòng và rê chuột qua bảng không mất chữ; tone Tối; tiếng Nhật.
- [ ] Preview giao diện UserForm: cột Loại (loại control) vẫn hiện như cũ.
- [ ] Chuột phải sao chép ô/dòng trong bảng vẫn chạy.

## v1.73.7
- [ ] Cài đặt: tiêu đề tab cỡ 11.5, không bị cắt chữ (tiếng Việt, tiếng Nhật, tone Tối).

## v1.73.8
- [ ] Cài đặt: tiêu đề tab cỡ 11.

## v1.73.9
- [ ] Tooltip (tiếng Việt, tiếng Nhật): đúng font, không cắt chữ; nhất là tooltip nhiều dòng và tooltip 'Về đầu hàm' trên dòng dính.
- [ ] Hộp thoại file thừa: tên file đúng font, không bị cắt.
- [ ] Báo cáo HTML: chữ ngoài code và nút dùng Arial (hoặc Yu Gothic UI), code vẫn Consolas.

## v1.73.10
- [ ] Cài đặt, tab Giao diện code: 2 nhóm có tiêu đề và đường kẻ; không chồng chữ, không cắt nút (tiếng Việt, tiếng Nhật, tone Tối).
- [ ] Chọn bộ màu, font, cỡ chữ, màu, đậm/nghiêng, Đặt lại, Xuất, Nhập vẫn chạy.

## v1.73.11
- [ ] Chế độ Compare: tiêu đề "So sánh file" / "ファイル比較"; về chế độ Sync tiêu đề như cũ.

## v1.73.12
- [ ] Preview DWG 000-A001: 'Furukawa Electric Co.' nằm dưới tên công ty, không đè ô 製図/設計/検図.
- [ ] Các chữ khác (canh trái, giữa, phải, trong block, xoay) không bị xê dịch; chữ có tỉ lệ ngang khác 1 hẹp/rộng gần như CAD.
- [ ] Compare hai bản vẽ: số khác biệt có chữ Fit không tăng bất thường.

## v1.73.13
- [ ] Compare code: kéo thanh cuộn ngang từng khung, chữ không đè cột số dòng/biểu tượng và không tràn sang khung bên kia.
- [ ] Dòng dính tên Sub/Function, tô chữ khác nhau, bôi chọn và Find vẫn đúng khi đã cuộn ngang.

## v1.73.14
- [ ] Báo cáo HTML (Edge/Chrome): thanh cuộn ngang ở đáy màn hình, kéo bên nào chỉ bên đó chạy; số dòng và biểu tượng đứng yên.
- [ ] Ô "Tự xuống dòng" đứng trước "Ẩn dòng giống nhau"; bật lên hai bên vẫn thẳng hàng, cả khi phóng to/thu nhỏ chữ.
- [ ] Báo cáo gộp nhiều component, bản tiếng Nhật, in ra giấy/PDF.

## v1.73.15
- [ ] DWG: đổi blockname (ví dụ QH_VT2_R-a → -b): một dòng Sửa, Thành phần "Tên block", đủ tên cũ và mới.
- [ ] Đánh dấu "Khác biệt tên block": không còn tính là khác; đổi thuộc tính vẫn hiện. Đóng mở lại app, ô giữ trạng thái.
- [ ] Hộp thoại tiếng Nhật; block động (dynamic block) không bị báo đổi tên nhầm.

## v1.73.16
- [ ] Preview DWG: danh sách bên trái ghi "Khối / Đối tượng" (tiếng Nhật: cùng từ với cột Đối tượng ở bảng dưới).

## v1.73.17
- [ ] So hai thư mục chỉ có .dwg: bốn cột nhóm và ghi chú ký hiệu hiện đúng; số khớp với Preview. Bản giống nhau hiện "–".
- [ ] So thư mục lẫn file text, hoặc file Excel/Word: vẫn là cột Dòng A/B, không có ghi chú.
- [ ] Bấm tiêu đề cột nhóm để sắp xếp; cửa sổ thu nhỏ; tone Tối; tiếng Nhật.

## v1.73.18
- [ ] Tiếng Nhật: cột, tùy chọn và Preview của .dwg ghi 寸法; cửa sổ Khôi phục cột dung lượng ghi サイズ.

## v1.73.19
- [ ] Danh sách .dwg: ký hiệu và màu ở cột nhóm, ghi chú giống Preview; ghi chú ngang mép dưới hàng nút. Kiểm tra cả tone Tối và tiếng Nhật.

## v1.73.20
- [ ] Xuất HTML, cuộn xuống: thanh A− / A+ trên cùng trắng đặc, không lộ code.

## v1.73.21
- [ ] Compare code: cột số hẹp, không cắt số ở file ngắn và file trên 1000 dòng; bôi chọn chữ, dòng dính tên Sub/Function, đổi cỡ chữ vẫn đúng.
- [ ] Xuất HTML: cột số hẹp, cuộn ngang, "Tự xuống dòng", A−/A+, in.

## v1.74.0
- [ ] Cài đặt > Giới thiệu: chuyển qua lại 3 tab, tone Tối, tiếng Nhật.
- [ ] "Mở hướng dẫn sử dụng" mở trang "đang soạn" trong trình duyệt.
- [ ] "Check for Update" trên nút: kiểm tra, báo kết quả, cập nhật được khi có bản mới.

## v1.75.0
- [ ] Cài đặt > Giới thiệu > Mở hướng dẫn sử dụng: trình duyệt hiện đủ 10 chương và ảnh, mục lục và phóng to ảnh chạy.
- [ ] Đọc nội dung, đối chiếu từng bước với thao tác thật.

## v1.75.1
- [ ] Tab Giới thiệu: hai nút cùng kiểu.

## v1.75.2
- [ ] Đọc lại hướng dẫn rút gọn, đối chiếu với thao tác thật.

## v1.75.3
- [ ] Mở hướng dẫn: mục 6 và 8 đủ ảnh, bấm phóng to được.

## v1.76.0
- [ ] Giao diện Nhật: Mở hướng dẫn hiện bản tiếng Nhật. Đổi sang Việt, khởi động lại: hiện bản tiếng Việt.

## v1.76.1
- [ ] Mở hướng dẫn: trình duyệt mở Manual.html (vi) hoặc Manual.ja.html (ja).
