# Export và Import

<!-- Chép nguyên văn từ CLAUDE.md cũ (bản sao lưu: docs/spec/_CLAUDE.md.bak). Không diễn đạt lại. -->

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

## Kiểm tra Reference và compile (v1.59.0)
Xem mục v1.59.0 trong CHANGELOG.md: hộp thoại Reference đầy đủ, hộp thoại lỗi compile mặc định Hủy import (`ImportCancelOnCompileError`), huy hiệu Reference/Compile ở thanh dưới.
