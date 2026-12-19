# Hỗ trợ .xls và .doc ở tab Sync (demo, chưa chính thức)

Đọc khi sửa việc nhận file `.xls` (Excel 97-2003) và `.doc` (Word 97-2003) ở Sync, `LegacyFiles`, `DropPlanner.SyncFileOk`, `WordFiles.HasWordMacroExt`.

## Quyết định (hướng A)
Hỗ trợ trực tiếp trên định dạng gốc, không tự chuyển sang `.xlsm`/`.docm`. Làm từng giai đoạn, build và chờ người dùng test xong mới sang giai đoạn sau.

| Giai đoạn | Nội dung | Trạng thái |
|---|---|---|
| 1 | Mở cổng nhận file + Export. Import và Khôi phục backup bị chặn (`LegacyFiles.WriteBlockedMessage`) | Đã code (1.61.0), chờ người dùng test |
| 2 | Import vào bản sao tạm cùng định dạng, backup, khôi phục | Chưa làm |
| 3 | Trường hợp đặc biệt: khóa VBA, mật khẩu mở, UserForm, chữ Nhật | Chưa làm |

## Giai đoạn 1: những gì đổi
- `DropPlanner.SyncFileOk`, `MainForm.IsSupportedFile`, bộ lọc hộp chọn file: nhận `.xls` và `.doc`.
- `WordFiles.HasWordMacroExt` nhận thêm `.doc` (chế độ Word, nhãn [Word]); `WordFiles.Reject` không còn từ chối `.doc`. `.docx`/`.dotx` vẫn bị từ chối (không có macro). `.xlsx` vẫn không nhận ở Sync.
- `LegacyFiles` (mới): `IsLegacy`, `IsXls`, `WriteBlockedMessage`.
- `StartImport` và `StartRestore` thoát ngay với file `.xls`/`.doc`, báo "Import và Khôi phục backup chưa hỗ trợ file .xls/.doc, hãy lưu thành .xlsm/.docm". Không ghi gì vào file gốc.
- Export dùng lại `ExcelHost.Export` / `WordHost.Export` (mở chỉ đọc), đã đo trên bản sao: `連絡表.xls` 19 component, `010.doc` 14 component.

## Kế hoạch test giai đoạn 1 (chỉ trên bản sao)
Tự động (`test/auto/GroupI.ps1`):
1. Cổng kéo thả: `.xls`, `.doc`, `.docm`, `.xlsm` được nhận; `.docx`, `.xlsx`, `~$x.xls`, `~$x.doc` bị từ chối.
2. Export `.xls`: đủ số component như `ExcelHost.Export`, có tên chữ Nhật (`自動抽出.bas`, `盤区分情報.bas`), `.frm` có `.frx` đi kèm.
3. Export `.doc`: đủ 14 component.
4. Export hai lần liên tiếp cho kết quả giống nhau (hash từng file).
5. Hash file gốc không đổi, không có file `.xlsm`/`.docm` sinh cạnh file.
6. Không còn EXCEL/WINWORD của test sau khi chạy.
7. Máy đang có Excel/Word của người dùng thì SKIP.
Thủ công bằng chuột thật (có thể do script hỗ trợ):
8. Kéo `.xls` và `.doc` vào thẻ File VBA: thẻ sáng đúng màu (xanh Excel, xanh dương Word), thả xong thẻ đổi file.
9. Export bằng chuột; bảng hiện đủ file; Hủy giữa chừng đóng được Excel/Word.
10. Sửa một file `.bas` ngoài, bấm Làm mới: hiện "Đã sửa"; bấm Import: chỉ hiện thông báo chặn, file gốc không đổi (hash).
11. Bấm Khôi phục backup: chỉ hiện thông báo chặn.
12. `.xlsm`/`.docm` vẫn Export và Import bình thường (không hồi quy).

## Kế hoạch test giai đoạn 2 (Import), phải qua hết mới giao
Nguyên tắc an toàn: chỉ test trên bản sao; Import luôn vào bản sao tạm cùng định dạng rồi mới thay file; có backup trước khi thay; kiểm tra compile trước khi thay.
A. Kiểm chứng kỹ thuật trước khi viết Import:
 - `Workbook.Save()` / `Document.Save()` trên `.xls`/`.doc` giữ đúng định dạng cũ, không hộp thoại, không đổi đuôi.
 - Mở file `.xls`/`.doc` đọc-ghi tắt macro/sự kiện; `Import` component đè module cùng tên không để lại module trùng.
B. Test chức năng:
 - Export → sửa → Import → Export lại phải khớp từng file (cả `.xls` lẫn `.doc`).
 - Import file mới (thêm module), Import UserForm có `.frx`.
 - Lỗi cú pháp: Import báo lỗi, file gốc không bị đổi (hash), bản tạm bị xóa.
 - Hủy giữa chừng: file gốc không đổi.
 - File đang mở ở Excel/Word khác: báo rõ, không ghi.
 - Backup tạo đúng; Khôi phục backup trả lại file giống hệt (hash) và có safety backup.
 - Chữ Nhật trong code và tên component không vỡ (CP932).
 - So trước/sau Import bằng Compare: chỉ khác module vừa import, giao diện UserForm và nội dung workbook/văn bản không đổi.
 - Dung lượng và số lần Import liên tiếp (5 lần) không làm file phình bất thường.
C. Hồi quy: `.xlsm`, `.xlam`, `.docm`, `.dotm`, `.dvb` Import vẫn đạt (GroupA-H).

## Chưa kiểm chứng
- Import/Khôi phục trên `.xls`/`.doc` (đang chặn).
- `.xls`/`.doc` khóa VBA hoặc đặt mật khẩu mở ở Sync.
- Kéo thả `.xls` bằng chuột thật (mới kiểm bằng code).
