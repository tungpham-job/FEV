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
2. Hai thẻ hai phía: trái `File VBA` (viền trên xanh lá `#1B7A4A` khi chọn Excel, xanh dương `#0B5CAD` khi chọn CAD), phải `Thư mục code` (viền trên cam `#9A4B00` ở cả hai chế độ; đã đổi so với mockup, mockup vẫn là xanh dương), mỗi thẻ có tên và đường dẫn. Thẻ trái có nút `Đổi ▾`, thẻ phải có `Mở` và `Đổi ▾`. Ở giữa: `Export →` (`#0B5CAD`), `← Import (n)` (`#9A4B00`).
3. Dải cảnh báo hồng khi có file xung đột, kèm `So sánh ngay`. Ẩn khi không có.
4. `Chọn file đã sửa`, `Chọn tất cả`, `Bỏ chọn`. Bên phải: `⟳ Làm mới`, ô tìm tên file, `Xem khác biệt`.
5. ListView: checkbox | Tên file | Loại | Trạng thái (nhãn màu) | Sửa lúc | Dòng.
6. Dưới cùng: số lượng Tất cả / Đã sửa / Mới / Xung đột dạng chữ (chỉ để thông báo, không bấm được, không lọc), thông báo trạng thái, checkbox `Backup trước khi import` (mặc định bật), `Khôi phục backup`, `Xem log`.

Hành vi:
- `Đổi ▾` trên mỗi thẻ: danh sách gần đây (nhớ cặp file và thư mục code) và `Chọn khác...`.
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
| Đổi | Không đổi | Đã sửa | cam |
| Không đổi | Đổi | Cần export lại (chưa có trong mockup) | đề xuất: tím |
| Đổi | Đổi, hai bên khác nhau | Xung đột | đỏ |
| Chỉ có trong thư mục | không có | Mới | xanh dương |

- Hai bên cùng đổi nhưng giống nhau: coi là Không đổi và cập nhật manifest.
- `Chọn file đã sửa` chọn Đã sửa và Mới, không chọn Xung đột.
- Chưa quyết định: xử lý khi component bị xóa ở một bên.
- Chuẩn hóa xuống dòng và dòng trống thừa (đầu code `.frm`, cuối file) trước khi tính SHA256.

## Cửa sổ so sánh (mockup `Compare.dc.html`: kiểu Compare của Notepad++, phong cách C)
- Cửa sổ riêng, kích thước mockup 1280×760.
- Đầu cửa sổ: tên file, `‹ File trước`, vị trí (File n / tổng), `File sau ›` (chỉ duyệt các file khác Không đổi), `✕ Đóng`. Hai thẻ Cũ / Mới như màn hình chính, giữa là `← Import file này` và `Giữ bản trong file`. Hàng nút điều hướng có `⟳ Làm mới` (đọc lại hai bên).
- Trái: Cũ (code trong file Excel/CAD). Phải: Mới (file trong thư mục).
- Số dòng, cột icon, dòng trống màu xám để canh thẳng hàng, hai bên cuộn đồng bộ.
- Đã sửa: xanh dương `#CCE5FF`, icon ⇕, phần khác trong dòng tô `#8CC4F5`.
- Thêm: xanh lá `#D8FBD8`, icon ✚. Xóa: hồng `#FFD9D9`, icon ▬. Dòng đệm: `#E0E0E0`.
- Compare NavBar bên phải: bản đồ hai cột, bấm để tới đoạn khác biệt.
- Nút: `⏮ Đầu`, `▲ Trước`, `▼ Sau`, `⏭ Cuối` (chuyển giữa các đoạn khác biệt, có cuộn tới đoạn đó), vị trí đoạn (n / tổng), `Chỉ hiện dòng khác`.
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

## Chưa quyết định (hỏi người dùng trước khi làm phần liên quan)
- Thư mục lưu backup và số bản giữ lại (giai đoạn 4).
- Tên file manifest (giai đoạn 2).
- Nơi lưu danh sách gần đây và log (giai đoạn 1–2).
- Nội dung màn hình `Cài đặt`.
- Màu và cách hiển thị trạng thái "Cần export lại", gồm cả số đếm ở dòng dưới cùng (giai đoạn 3).
- Xử lý khi component bị xóa ở một bên (giai đoạn 3).
- Có được dùng thư viện DiffPlex không (giai đoạn 5).
- Ứng dụng CAD có phải BricsCAD không (giai đoạn 6).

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
