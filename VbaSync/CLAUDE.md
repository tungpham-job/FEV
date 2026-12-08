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
  docs/mockup/        Main.dc.html, Compare.dc.html, ảnh chụp màn hình
  src/VbaSync/
    Forms/            MainForm, CompareForm
    Core/             Manifest, StatusDetector, DiffEngine, Backup
    Hosts/            IVbaHost, ExcelHost, CadHost
  test/samples/       bản sao file .xlsm / .dvb để thử
```

## Màn hình chính (đã chốt)
Từ trên xuống:
1. Loại dự án: nút `Excel (.xlsm .xlam)` / `CAD (.dvb)`, bên phải hiện tên ứng dụng.
2. File VBA: ô đường dẫn, `Chọn file...`, `Gần đây ▾` (nhớ cả thư mục code).
3. Thư mục lưu code: ô đường dẫn, `Chọn thư mục...`, `Mở`.
4. `Export →`, `← Import (n)`, `Làm mới`, checkbox `Backup file trước khi import` (mặc định bật).
5. `Chọn file đã sửa`, `Chọn tất cả`, `Bỏ chọn`, ô tìm tên file, `Xem khác biệt`, `Khôi phục backup`.
6. ListView: checkbox Import | Tên file | Loại | Trạng thái | Sửa lần cuối | Số dòng.
7. Khung log có giờ.
8. Thanh trạng thái: thông báo bên trái, tổng số file theo trạng thái bên phải.

Loại: Module (`.bas`), Class (`.cls`), UserForm (`.frm` + `.frx`), Document (`ThisWorkbook`, `Sheet`, `ThisDrawing`).

## Trạng thái file
So với hash lưu trong manifest lúc export/import gần nhất:

| File trong thư mục | Code trong Excel/CAD | Trạng thái | Màu |
|---|---|---|---|
| Không đổi | Không đổi | Không đổi | xám / trắng |
| Đổi | Không đổi | Đã sửa | cam |
| Không đổi | Đổi | Cần export lại (chưa có trong mockup) | đề xuất: tím |
| Đổi | Đổi, hai bên khác nhau | Xung đột | đỏ |
| Chỉ có trong thư mục | không có | Mới | xanh dương |

- Hai bên cùng đổi nhưng giống nhau: coi là Không đổi và cập nhật manifest.
- `Chọn file đã sửa` chọn Đã sửa và Mới, không chọn Xung đột.
- Chưa quyết định: xử lý khi component bị xóa ở một bên.
- Chuẩn hóa xuống dòng và dòng trống thừa (đầu code `.frm`, cuối file) trước khi tính SHA256.

## Cửa sổ so sánh (đã chốt, kiểu Compare của Notepad++)
- Trái: Cũ (code trong file Excel/CAD). Phải: Mới (file trong thư mục).
- Số dòng, cột icon, dòng trống màu xám để canh thẳng hàng, hai bên cuộn đồng bộ.
- Đã sửa: xanh dương `#CCE5FF`, icon ⇕, phần khác trong dòng tô `#8CC4F5`.
- Thêm: xanh lá `#D8FBD8`, icon ✚. Xóa: hồng `#FFD9D9`, icon ▬. Dòng đệm: `#E0E0E0`.
- Compare NavBar bên phải: bản đồ hai cột, bấm để tới đoạn khác biệt.
- Nút: Đầu, Khác biệt trước, Khác biệt sau, Cuối (có cuộn tới đoạn đó), `Chỉ hiện dòng khác`.
- `Giữ bản trong file` (bỏ tick file này), `← Import file này` (tick chọn, chưa import ngay).
- Thanh dưới: số dòng sửa/thêm/xóa, kiểu xuống dòng, encoding.
- Thuật toán diff: đề xuất thư viện DiffPlex (hỏi người dùng trước khi thêm package).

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
6. Cảnh báo ký tự không lưu được trong CP932 (ví dụ tiếng Việt có dấu).
7. Lưu, cập nhật manifest, ghi log.

## CAD (.dvb): CHƯA KIỂM CHỨNG
- Giả định ứng dụng là BricsCAD, cần người dùng xác nhận.
- Cần chạy trong VBA IDE của CAD và xem kết quả trước khi viết `CadHost`:
```vb
Sub TestVbeAccess()
    Dim p As Object, c As Object
    For Each p In Application.VBE.VBProjects
        Debug.Print p.Name, p.FileName
        For Each c In p.VBComponents
            Debug.Print "   " & c.Name, c.Type
        Next
    Next
End Sub
```
- Sau đó thử truy cập từ ứng dụng ngoài và thử lưu `.dvb` bằng code.
- Dự phòng: tool import xong, người dùng tự bấm Save trong VBA IDE.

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
