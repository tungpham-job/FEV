# Màn hình chính và trạng thái file

<!-- Chép nguyên văn từ CLAUDE.md cũ (bản sao lưu: docs/spec/_CLAUDE.md.bak). Không diễn đạt lại. -->

## Màn hình chính (đã chốt: phương án C "Hai phía", mockup `Main.dc.html`)
Kích thước mockup 1200×760. Link bên trong các file `.dc.html` còn trỏ tên cũ (`OptionC`, `CompareC`), bỏ qua. Mockup chỉ để tham khảo giao diện, dữ liệu trong đó là ví dụ.

Nền `#EEF1F0`, khung trắng bo góc. Từ trên xuống:
1. Tiêu đề `VbaSync`, phụ đề `Đồng bộ code VBA`, bên phải: `Excel` / `CAD` (nút đang chọn nền `#143D36`), `Cài đặt`.
2. Hai thẻ hai phía: trái `File VBA` (viền trên xanh lá `#1B7A4A` khi chọn Excel, xanh ngọc `#0E7C86` khi chọn CAD, tone Tối `#2BB5C2`; từ v1.54.1, trước đó là xanh dương `#0B5CAD`), phải `Thư mục code` (viền trên cam `#9A4B00` ở cả hai chế độ; đã đổi so với mockup, mockup vẫn là xanh dương), mỗi thẻ có tên và đường dẫn. Thẻ trái có nút `Đổi ▾`, thẻ phải có `Mở` và `Đổi ▾`. Ở giữa, căn giữa hai thẻ: `Export →` (cam `#9A4B00`), `← Import (n)` (cùng màu thẻ File VBA: xanh lá khi Excel, xanh ngọc khi CAD, xanh dương khi Word).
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
