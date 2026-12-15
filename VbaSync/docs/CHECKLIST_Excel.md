# Checklist thử VbaSync cho Excel (Sync và Compare)

Mục đích: kiểm chứng chế độ Excel (`.xlsm`, `.xlam`, `.xlsx`, `.xls`) ở mức kỹ như đã thử với CAD (xem `CHECKLIST_BricsCAD_V19.md`), để làm báo cáo tổng hợp Excel + CAD.
Cột "Mong đợi" là hành vi theo thiết kế (đặc tả và code), chưa phải kết quả đã kiểm chứng. Kết quả thật ghi vào cột "Kết quả", ghi "chưa kiểm chứng" nếu không thử được. Mục có dấu ★ là điểm CAD từng lộ lỗi, cần thử kỹ cho Excel.

## 0. Quy tắc an toàn (bắt buộc)
- Chỉ thử trên **bản sao**, ví dụ `C:\VbaSyncXl\` (chép từ `test\samples\耐震計算ソフト_old.xlsm`, `..._old _edit.xlsm`). **Không** thử trên file Excel đang dùng thật. File trong `test\samples\` giữ nguyên (so băm trước và sau).
- Chép sẵn bản gốc để quay lại và so băm: `Sample_org.xlsm`.
- Bản mẫu cần: (a) `.xlsm` có nhiều loại component (module, class, UserForm có `.frx`, ThisWorkbook, nhiều Sheet), (b) `.xlam`, (c) `.xlsx` không VBA, (d) `.xls`, (e) `.xlsm` đặt mật khẩu mở file, (f) `.xlsm` khóa mật khẩu project VBA (mẫu `FEV案件管理システム.xlsm`), (g) file có Reference MISSING (tự tạo: thêm Reference rồi đổi tên/xóa thư viện, hoặc dùng bản có sẵn nếu có), (h) file tạo mới nhỏ (4 component) để thử nhanh.
- Trước khi thử: ghi các Excel đang mở của người dùng (nếu có). Không đóng, không đụng tới. Sau mỗi lượt thử đếm `EXCEL.EXE` (chỉ dừng tiến trình do chính script thử mở).
- Cài đặt Excel: bật *Trust access to the VBA project object model* (Trust Center → Macro Settings).
- Đóng VbaSync cũ, build bản mới nhất (`build.bat`), ghi số phiên bản: ______
- Log: `%APPDATA%\VbaSync\vbasync.log`. Trước khi thử với ngôn ngữ Nhật: sao lưu `%APPDATA%\VbaSync\settings.json`, thử xong khôi phục (phải về `"Language":"vi"`).
- Máy thử: ghi phiên bản Excel (32/64-bit), Windows, .NET 4.8.

## 1. Ghi lại môi trường
| Mục | Giá trị |
|---|---|
| Excel: File > Account (phiên bản, 32 hay 64-bit) | |
| `Application.Version` (qua COM) | |
| Trust access to VBA project object model | Bật / Tắt |
| Windows, .NET Framework 4.8 | |
| Các Excel đang mở của người dùng khi thử (số, file) | |
| Phiên bản VbaSync | |

## 2. SYNC MODE

### A. Kết nối và Export
| # | Cách thử | Mong đợi | Kết quả | O/X |
|---|---|---|---|---|
| A1 | Chọn bản sao `.xlsm` (chưa mở trong Excel), Export | Đủ mọi loại component: `.bas`, `.cls`, `.frm`+`.frx`, ThisWorkbook, Sheet; không báo lỗi | | |
| A2 | Đếm component trong VBE của file và so với số file export | Bằng nhau, không sót | | |
| A3 | Mở `.bas`/`.frm` bằng editor | CP932, CRLF, không BOM, chữ Nhật không vỡ | | |
| A4 | Export lần hai, không sửa gì | Tất cả "Không đổi" (kể cả `.frx`) | | |
| A5 | Sau Export, đếm `EXCEL.EXE` | Không sót | | |
| A6 | ★ Export khi người dùng đang mở **một Excel khác** (file khác) | Excel của người dùng giữ nguyên (không bị đóng, không mất file đang mở); VbaSync không đóng nó | | |
| A7 | ★ Export file **đang mở** trong Excel của người dùng (bản sao) | Báo lỗi hoặc hướng dẫn rõ ràng; không treo; không đóng Excel của người dùng; ghi hành vi thật | | |
| A8 | Export `.xlam` | Đủ component, add-in không bị kích hoạt, không treo | | |
| A9 | Export `.xls` (có VBA) | Chạy được hoặc báo rõ; ghi hành vi thật | | |
| A10 | Export `.xlsx` (không VBA) | Báo "không có VBA" rõ ràng, không lỗi COM | | |
| A11 | ★ Export file có `Workbook_Open`, `Auto_Open`, sự kiện | Macro và sự kiện **không chạy** (`AutomationSecurity=3`, `EnableEvents=False`); không có hộp thoại từ macro | | |
| A12 | ★ Export khi *Trust access* bị **tắt** | Thông báo dễ hiểu (hướng dẫn bật), không treo | | |
| A13 | Project VBA khóa mật khẩu (`FEV案件管理システム.xlsm`) | Báo lỗi rõ ràng (chưa hỗ trợ), không dò mật khẩu, không sót EXCEL | | |
| A14 | File đặt mật khẩu **mở** file | Hộp thoại mật khẩu (nếu thiết kế hỗ trợ) hoặc báo rõ; ghi hành vi thật | | |
| A15 | File chỉ đọc / nằm ở thư mục mạng hoặc OneDrive (nếu có) | Export được; Import ghi nhận lỗi quyền nếu có | | |
| A16 | Thời gian Export (file ~4 MB, nhiều component) | Ghi giây | | |
| A17 | Tên file/thư mục chứa chữ Nhật và khoảng trắng | Chạy đúng | | |
| A18 | Thư mục code đã có file Đã sửa/Mới, Export lại | Hỏi xác nhận trước khi ghi đè | | |

### B. Import, backup, lưu
| # | Cách thử | Mong đợi | Kết quả | O/X |
|---|---|---|---|---|
| B1 | Sửa 1 `.bas` (thêm dòng chú thích), Import, bật backup | Backup `.vbasync_backup\yyyyMMdd_HHmmss\` (file Excel + manifest); báo thành công | | |
| B2 | Mở lại file bằng Excel / Export lại | Dòng sửa có trong file; Export lại cho "Không đổi" (**vòng Export → Import → Export giống nhau**) | | |
| B3 | Import 1 file: ghi thời gian | Ghi giây | | |
| B4 | Sửa module + class + UserForm + ThisWorkbook + một Sheet cùng lúc, Import | Cả năm cập nhật đúng; Document thay nội dung bằng `DeleteLines`+`AddFromString`, không nhân đôi | | |
| B5 | Thêm module mới (`Demo_Moi.bas`) và class mới | Xuất hiện trong project, tên đúng | | |
| B6 | ★ Sau mỗi Import, đếm component | Không có `Module11`, `Class11`, `Frm_xxx1`, không còn `zzOld*` | | |
| B7 | ★ Import module có `Attribute VB_Name` khác tên file | Báo lỗi rõ (tên khác), file không bị ghi | | |
| B8 | Import file `.bas` đang là Đã xóa (file bị xóa khỏi thư mục) | Hành vi đúng đặc tả (không xóa component trong file, hoặc hỏi); ghi hành vi thật | | |
| B9 | ★ Import khi file Excel đang mở trong Excel của người dùng (bản sao) | Từ chối hoặc báo rõ; **không** ghi đè file đang mở; ghi hành vi thật | | |
| B10 | ★ Import khi file có thay đổi chưa lưu (mở trong Excel, sửa VBA không lưu) | Từ chối chạy hoặc cảnh báo (tương tự CAD D1) | | |
| B11 | File gốc có sheet, ActiveX, pivot, hình, định dạng điều kiện; Import một module rồi so nội dung workbook | `Compare` workbook (v1.8 đến 1.11): tất cả "Giống nhau" ngoài code (Import không làm hỏng dữ liệu) | | |
| B12 | Định dạng lưu: `.xlsm` sau Import vẫn là `.xlsm`; `.xlam` vẫn `.xlam` | Đúng định dạng, mở được trong Excel | | |
| B13 | Import `.xlam` | Cập nhật đúng; add-in không bị kích hoạt trong lúc Import | | |
| B14 | Import `.xls` | Hành vi đúng hoặc báo rõ | | |
| B15 | Sau Import, đếm `EXCEL.EXE` | Không sót | | |
| B16 | ★ Import form có control (nút, ListBox, MultiPage) | Form đúng, `.frx` không hỏng, mở form trong VBE thấy đúng | | |

### C. Compile và Reference
| # | Cách thử | Mong đợi | Kết quả | O/X |
|---|---|---|---|---|
| C1 | ★ Thêm lỗi cú pháp (`x = = 1 +`) vào `.bas`, Import | Báo "Compile có lỗi" kèm nội dung; **không** báo "Compile OK"; không còn hộp thoại treo trong Excel | | |
| C2 | Lỗi compile kiểu khác: gọi Sub không tồn tại, `Option Explicit` thiếu biến | Báo lỗi compile | | |
| C3 | Sửa lại lỗi, Import | "Compile OK" | | |
| C4 | ★ File có Reference MISSING | Hỏi Tiếp tục/Hủy trước Export/Import; chọn Hủy thì không thay đổi gì | | |
| C5 | Thời gian chờ compile (file lớn) | Không bị bỏ sót lỗi do chờ ngắn (300 ms trên Excel) | | |
| C6 | Lỗi compile ở module khác (không phải module vừa Import) | Báo đúng, ghi vị trí | | |

### D. An toàn dữ liệu
| # | Cách thử | Mong đợi | Kết quả | O/X |
|---|---|---|---|---|
| D1 | Hủy giữa chừng khi Import (nút Hủy) | File gốc không đổi (so băm với `Sample_org.xlsm`); không sót `EXCEL.EXE` | | |
| D2 | ★ Import thất bại cố ý (dừng tiến trình Excel **do script thử mở**, chỉ trên bản sao) | Báo lỗi rõ; file gốc không hỏng (so băm); tình trạng bản tạm | | |
| D3 | Khôi phục backup (UI và `BackupService.Restore`) | File và manifest về đúng trạng thái trước Import (so băm); trạng thái hiện tại được backup trước | | |
| D4 | Backup giữ tối đa N bản (mặc định 10) | Bản cũ nhất bị xóa | | |
| D5 | Import cùng một form lần 2, 3, 4 liên tiếp | Không lỗi (không có hiện tượng 0x800A004B như CAD); không nhân đôi | | |
| D6 | ★ Excel của người dùng đang mở khi VbaSync Import file khác | Excel đó nguyên vẹn | | |
| D7 | File xung đột (code trong Excel đã đổi, thư mục cũng đổi) | Theo thiết kế hiện tại (chưa phát hiện xung đột); ghi hành vi thật | | |
| D8 | Chạy Import hai lần song song (mở hai VbaSync) | Không hỏng file; ghi hành vi thật | | |

### E. Mã hóa ký tự
| # | Cách thử | Mong đợi | Kết quả | O/X |
|---|---|---|---|---|
| E1 | `.bas` UTF-8 (không BOM) có chữ Nhật, bán góc `ｱｲｳ`, `①` | Nhận UTF-8, lưu CP932 + CRLF, đúng | | |
| E2 | `.bas` UTF-8 BOM, và LF thay CRLF | Chuẩn hóa về CP932 + CRLF | | |
| E3 | Thêm ký tự không có trong CP932 (tiếng Việt có dấu) | Có cảnh báo hiển thị trên giao diện; ký tự thành `?` | | |
| E4 | Export → Import → Export | Hai lần Export giống nhau | | |
| E5 | Chữ Nhật trong Caption của UserForm | Không vỡ sau Import | | |

### F. Giao diện Sync
| # | Cách thử | Mong đợi | Kết quả | O/X |
|---|---|---|---|---|
| F1 | Bảng trạng thái: Không đổi/Đã sửa/Mới/Đã xóa, màu, lọc, tìm tên | Đúng bảng trạng thái | | |
| F2 | Chọn file, tick nhiều file, `Import` mờ khi chưa tick; Space tick/bỏ tick | Đúng đặc tả | | |
| F3 | F5 làm mới; nhớ file trên thẻ; danh sách Gần đây (✕ quên mục) | Đúng | | |
| F4 | Đổi ngôn ngữ Nhật rồi thử Export/Import | Thông báo tiếng Nhật đúng, không lẫn tiếng Việt (nhớ khôi phục `settings.json`) | | |
| F5 | Xuất HTML ở tab Sync | Tạo file, mở đúng | | |

## 3. COMPARE MODE

Dữ liệu thử Compare: `耐震計算ソフト_old.xlsm` so `耐震計算ソフト_old _edit.xlsm` (mẫu có sẵn), và một cặp **UserForm** do ta tự tạo (xem mục 4: chuẩn bị). Mọi thao tác chỉ đọc.

### G. Compare code và workbook
| # | Cách thử | Mong đợi | Kết quả | O/X |
|---|---|---|---|---|
| G1 | So hai `.xlsm` khác nhau | Liệt kê đúng component khác (code, giao diện form, workbook) | | |
| G2 | So file với chính nó | Tất cả "Giống nhau" | | |
| G3 | Cửa sổ so sánh: thêm/sửa/xóa/di chuyển, NavBar, Find, tô cú pháp | Đúng | | |
| G4 | Tùy chọn bỏ qua khoảng trắng, hoa/thường, dòng trống, chú thích | Đúng | | |
| G5 | `.xlsm` với `.xlsx`, `.xls`, file đặt mật khẩu mở | Hỏi mật khẩu một lần, không sót EXCEL; sai mật khẩu 3 lần báo lỗi | | |
| G6 | File đang mở trong Excel của người dùng (so chỉ đọc) | So được (đọc Open XML); Excel không bị đụng | | |
| G7 | So hai thư mục code | Giống / Khác / Chỉ A / Chỉ B | | |
| G8 | Xuất HTML | Báo cáo đúng | | |

### H. Preview UserForm: v1.37.1 (thứ tự vẽ theo z-order) và v1.38.0 (chú thích nổi, tên màu)
| # | Cách thử | Mong đợi | Kết quả | O/X |
|---|---|---|---|---|
| H1 | Mở Preview ở `[Giao diện]` của một UserForm khác nhau | Hai khung Cũ \| Mới, control hiện đúng chữ và màu | | |
| H2 | ★ v1.37.1: form có control chồng nhau (Frame chứa control, Label đè lên Image) | Thứ tự vẽ theo z-order thật (control phía sau không che control phía trước) | | |
| H3 | Form có Frame/MultiPage chứa con | Con vẽ trong khung cha, đúng vị trí | | |
| H4 | Thêm Label mới (Caption Nhật, ForeColor đỏ, BackColor hệ thống) vào form bản mới | Label hiện chữ và màu đúng; khung màu thể hiện "Control thêm" | | |
| H5 | ★ v1.38.0: **chú thích nổi**: bấm control thêm / xóa / sửa | Hiện callout Cũ → Mới đúng nội dung; không bị cắt ở mép; `&` trong Caption hiện đúng (không thành `_`) | | |
| H6 | ★ Callout cho control ở sát mép phải/dưới của form | Callout nằm trong vùng nhìn thấy (không văng ra ngoài) | | |
| H7 | ★ Chú thích màu (legend `Control thêm / xóa / sửa / khung cam`) | Đúng màu, đúng nghĩa | | |
| H8 | ★ Tên màu: `&H000000FF&` | Hiện `#FF0000 · đỏ` | | |
| H9 | ★ Tên màu hệ thống: `&H8000000F&`, `&H80000006&`, `&H80000005&` | Hiện tên màu hệ thống (Màu nút, Viền cửa sổ...) | | |
| H10 | Màu không có tên gần (màu bất kỳ) | Hiện `#RRGGBB` và tên gần nhất hợp lý | | |
| H11 | Bảng thuộc tính: dòng thêm/xóa liệt kê Caption, ForeColor, BackColor, Font... | Đủ thuộc tính chính | | |
| H12 | Dòng bảng tô màu theo trạng thái; bấm control chọn đúng dòng; bấm dòng thì control sáng | Đúng hai chiều | | |
| H13 | Thay đổi vị trí/kích thước control (Left/Top/Width/Height) | Hiện control ở vị trí mới và dấu vết vị trí cũ (nếu có) | | |
| H14 | Nhiều khối khác biệt (block 1/N); bấm mũi tên chuyển khối | Chuyển đúng, giữ chọn | | |
| H15 | Form có control ActiveX khó (TabStrip, MultiPage, ListView, ImageList) | Vẽ hoặc báo "không vẽ được"; không crash; ghi cái nào chưa vẽ | | |
| H16 | Label có `AutoSize`/`WordWrap` | Chữ không bị cắt sai (CAD từng thấy cắt chữ) | | |
| H17 | So sánh pixel Preview với form thật mở trong Excel | Ghi chỗ khác (font, kích thước, control ẩn) | | |
| H18 | Chế độ Chồng lớp | Chỉ khung sơ đồ (đã chốt) | | |
| H19 | Ngôn ngữ Nhật: tên màu, legend, callout | Dịch Nhật đủ, không lẫn tiếng Việt | | |
| H20 | Tông Tối | Callout, legend, màu nền đọc được | | |
| H21 | Đổi cỡ cửa sổ / phóng to / đa màn hình DPI khác nhau | Callout và canvas không lệch | | |
| H22 | Form rất lớn (hàng chục control) | Không chậm bất thường (ghi giây), callout không chồng nhau | | |

### I. Preview các loại khác (hồi quy, ngoài UserForm)
| # | Cách thử | Mong đợi | Kết quả | O/X |
|---|---|---|---|---|
| I1 | Preview Ô, Định dạng, Hình, Điều kiện, Kiểm tra dữ liệu, Ghi chú | Vẫn đúng như v1.22 đến v1.33 | | |
| I2 | Cũ \| Mới cho Sheet có định dạng có điều kiện | Áp màu theo quy tắc | | |

## 4. Chuẩn bị dữ liệu cho phần Compare/Preview UserForm
- Tạo cặp form bằng script trên **bản sao**: mở bằng COM (macro tắt), sửa form trong bản B: (1) thêm Label đỏ/Caption Nhật, (2) đổi Caption và BackColor (hệ thống và RGB) của một nút, (3) đổi vị trí/kích thước, (4) xóa một control, (5) thêm Frame có con, (6) đổi thứ tự z-order (`ZOrder`), (7) thêm MultiPage/TabStrip. Lưu thành `Form_A.xlsm` và `Form_B.xlsm`.
- Hoặc dùng cặp có sẵn nếu đã có form khác nhau trong `耐震計算ソフト_old` và `_old _edit`.

## 5. Việc cần xác nhận bằng cách thử
- Có để sót `EXCEL.EXE` hay đụng Excel của người dùng không (A5, A6, D6, B15).
- Có thể Import trên file đang mở không (A7, B9).
- Compile báo lỗi đúng không, kể cả lỗi hộp thoại muộn (C1, C5).
- Vòng Export → Import → Export giống nhau (B2, E4).
- Preview UserForm: z-order, callout, tên màu (H2, H5, H8, H9).

## 6. Kết luận (điền sau khi thử)
- Ngày thử, người thử: ______
- Các mục Đạt: ______
- Các mục Lỗi (kèm mã mục và dòng log): ______
- Điều vẫn chưa kiểm chứng: ______
- Quyết định: ______ (dùng được / dùng với hạn chế / cần sửa trước)

## 7. Kết quả thử ngày 2026-12-15 (v1.38.0 đến 1.38.2, bản sao trong `C:\VbaSyncXl\`)
Môi trường: Excel 16.0.20625 (Click-to-Run), **32-bit (x86)**, Trust access đã bật. Máy không có Excel nào do người dùng mở; Excel "của người dùng" trong các thử nghiệm A6/A7/B9 là tiến trình tôi tự mở (PID riêng). `test\samples\` không đổi (so băm), `settings.json` về `"Language":"vi"`, không sót `EXCEL.EXE` hay `bricscad.exe`. File thử chính: bản sao `耐震計算ソフト_old.xlsm` (77 component: 24 module, 29 UserForm, 24 Document; 23 sheet).

| Mục | Kết quả | Ghi chú |
|---|---|---|
| A1, A2 | Đạt | 77 component, đúng bằng số đếm độc lập qua COM (24 module + 29 form + 24 document, 0 class). Khoảng 11 giây |
| A3 | Đạt | CP932, CRLF, không BOM |
| A4, A5 | Đạt | Export lần hai: 77 "Không đổi"; không sót EXCEL.EXE |
| A6 | Đạt | Excel khác đang mở (file khác): Export đúng, Excel đó không bị đóng |
| A7 | Đạt | Export file đang mở trong Excel: từ chối, báo "File đang được mở ở chương trình khác...", Excel đó vẫn sống |
| A8 | Đạt | `.xlam` (5 component) export đúng |
| A9, A10 | Đạt (từ chối rõ) | Sync chỉ hỗ trợ `.xlsm/.xlam/.dvb`: `.xls`, `.xlsx` báo "Chỉ hỗ trợ file .xlsm, .xlam và .dvb" (Compare vẫn đọc được hai loại này, xem G5) |
| A11 | Chưa kiểm chứng | Chưa có file có `Workbook_Open` để quan sát (code đặt `AutomationSecurity=3`, `EnableEvents=False`) |
| A12 | Chưa thử | Tắt Trust access trong Trust Center thuộc cài đặt người dùng, không đổi |
| A13 | Đạt một phần | File khóa mật khẩu project (`FEV案件管理システム.xlsm`): Export thất bại an toàn sau 3 lần sai ("Nhập sai mật khẩu 3 lần, đã dừng"), không dò mật khẩu, không sót EXCEL, mất khoảng 58 giây. Đường nhập đúng mật khẩu chưa thử (không có mật khẩu) |
| A14 | Đạt một phần | File đặt mật khẩu mở (`openpw.xlsm`, mật khẩu thử `pw123`): Export thất bại an toàn ("đặt mật khẩu mở file"), mất khoảng 52 giây. Chưa thử nhập đúng mật khẩu qua giao diện |
| A15 | Chưa thử | Thư mục mạng/OneDrive |
| A16 | Đạt | 11 giây (77 component, 4 MB) |
| A17 | Đạt | Tên chứa chữ Nhật (`K自立.bas`, `K壁掛け.bas`) |
| A18 | Chưa thử riêng | |
| B1, B2 | Đạt | Backup đủ (file, manifest, `base`, `summary.txt`); Export lại sau Import: tất cả "Không đổi" |
| B3 | Đạt | 1 file khoảng 10 giây; 6 file khoảng 11 giây |
| B4 | Đạt | Module + form + ThisWorkbook + Sheet cùng lúc: đủ 5 file, không nhân đôi |
| B5, B6 | Đạt | Module mới thêm đúng (78, 81 component); không có `Module11`, `zzOld`, `Frm_xxx1` |
| B7 | Chưa thử | `Attribute VB_Name` khác tên file |
| B8 | Đạt | File bị xóa khỏi thư mục: bỏ qua, ghi rõ "Bỏ qua (file đã xóa...)", component trong Excel giữ nguyên |
| B9 | Đạt | Import khi file đang mở trong Excel: từ chối, file không đổi, Excel không bị đụng (B10 cũng được chặn vì lý do này) |
| B11 | Đạt | So bản gốc với bản sau nhiều lần Import: mọi phần workbook "Giống nhau" ngoài code đã sửa. Chỉ khác dòng `[Khác] Phần chưa đọc cụ thể` = metadata `workbook.xml` do Excel ghi lại (rupBuild, codeName GUID, `absPath` là thư mục tạm, vị trí cửa sổ), không phải dữ liệu |
| B12, B13 | Đạt | `.xlsm` vẫn là macroEnabled.main, `.xlam` vẫn là addin.macroEnabled.main; Import form và module đúng |
| B14 | Không áp dụng | `.xls` không hỗ trợ Import |
| B15 | Đạt | Không sót EXCEL.EXE sau mọi lần Import |
| B16 | Đạt | Form (UserForm) Import đúng, caption đúng (kể cả chữ Nhật) |
| C1 | **LỖI, đã sửa ở 1.38.2** | Lần đầu: dòng sai cú pháp vẫn báo "Compile OK" vì hộp thoại hiện sau khoảng 0,8 giây (project 77 component) còn tool chỉ chờ 300 ms. Đã đo bằng COM: hộp thoại xuất hiện ở 780 ms; compile đúng thì lệnh Compile chuyển sang mờ ở 650 ms. Sau sửa: báo "Compile có lỗi" |
| C2 | Đạt (sau sửa) | Gọi Sub không tồn tại, biến chưa khai báo (có `Option Explicit`): đều báo "Compile có lỗi" |
| C3 | Đạt | Sửa lại: "Compile OK" |
| C4 | Chưa thử | Reference MISSING (không có file mẫu); file mẫu có 7 Reference, không cái nào lỗi |
| C5 | Đạt (sau sửa) | Chờ theo tín hiệu, không phụ thuộc kích thước project |
| C6 | Chưa thử riêng | |
| D1 | Đạt | Hủy sau 2,5 giây và 6 giây: "Đã hủy import", file không đổi (so băm), không sót EXCEL |
| D2 | Đạt, đã chỉnh thông điệp | Dừng EXCEL.EXE do VbaSync mở giữa chừng: file gốc không đổi; thông điệp trước đây báo nhầm "Chưa cho phép truy cập project VBA", đã sửa ở 1.38.2 thành "Excel đã bị đóng giữa chừng... File gốc không bị thay đổi" |
| D3 | Đạt | `BackupService.Restore`: file và manifest trùng băm với bản backup; trạng thái hiện tại được backup trước khi khôi phục. Đường UI chưa thử |
| D4 | Đạt | Giữ tối đa 10 bản. Lưu ý: khôi phục từ bản cũ nhất thì bản đó bị xóa luôn (do bản backup mới đẩy nó ra khỏi giới hạn 10) |
| D5 | Đạt | Import cùng một form 4 lần liên tiếp: đều thành công, 78 component, không lỗi 0x800A004B như CAD |
| D6 | Đạt | Excel khác đang mở (A6) nguyên vẹn |
| D7, D8 | Chưa thử | Xung đột; hai VbaSync chạy song song |
| E1, E2 | Đạt | UTF-8 không BOM và có BOM + LF: lưu CP932 + CRLF, chữ Nhật, bán góc, `①`, `㈱` đúng |
| E3 | Đạt | Tiếng Việt có dấu: hộp thoại xác nhận cảnh báo rõ ("các ký tự sau không lưu được trong CP932... thay bằng dấu ?", liệt kê ký tự), kết quả thành `?` |
| E4 | Đạt | Export, Import, Export: "Không đổi" |
| E5 | Đạt | |
| F1, F2 | Đạt | Bảng trạng thái, nút lọc (Đã sửa 1, Mới 1, Xung đột 0), Import chọn 3 file đúng; chọn dòng "Đã xóa" được bỏ qua có thông báo |
| F4 | Đạt | Tiếng Nhật: hộp thoại xác nhận, thông báo kết quả, nút はい/いいえ đều Nhật; `settings.json` đã khôi phục |
| F3, F5 | Chưa thử riêng | |

### Compare mode
| Mục | Kết quả | Ghi chú |
|---|---|---|
| G1 | Đạt | `Sample_org` so `Sample`: đúng 5 component khác (ThisWorkbook, Sheet1, form, 2 module) + 4 file mới; khoảng 22 giây |
| G2 | Đạt | Hai file giống hệt (bản sao): 178/178 Giống nhau. Chọn cùng một file làm A và B thì không chạy (không báo gì) |
| G3, G4, G8 | Chưa thử riêng | Đã thử ở các phiên bản trước |
| G5 | Đạt | `.xls` với bản sao `.xls`: 12/12 Giống nhau (Excel mở chỉ đọc, không sót EXCEL.EXE); `.xlsx` với `.xlsm`: đúng "Chỉ có ở B" cho phần VBA. Mật khẩu mở file qua giao diện chưa thử |
| G6 | Đạt (khác đặc tả) | File đang mở trong Excel: Compare từ chối rõ ("File đang được mở ở chương trình khác"). Đặc tả `workbook-compare.md` nói đọc Open XML được cả khi file đang mở, nhưng với `.xlsm` có VBA thì cần mở bằng Excel nên bị từ chối |
| G7 | Chưa thử | So thư mục (đã thử ở phiên bản trước) |
| H1 | Đạt | Cặp `Form_A/Form_B.xlsm` (tạo bằng script, 8 control): hai khung Cũ \| Mới đúng chữ và màu, 9 khối, 31 dòng thuộc tính |
| H2 | Đạt | v1.37.1: `LblBase` đưa lên trước bằng ZOrder: bản Mới vẽ ベース đè lên 重なり (bản Cũ ngược lại) |
| H3 | Đạt | TextBox trong Frame vẽ trong khung cha, vị trí đổi 10→30, 20→40 đúng |
| H4 | Đạt | Label_New (caption `更新テスト & Test`, ForeColor đỏ) thêm: viền xanh "Control thêm", chữ đỏ |
| H5 | Đạt | v1.38.0: chú thích nổi cho control thêm, sửa; hai bên Cũ và Mới, kèm khung cam. Control xóa (CheckBox1) viền đỏ nét đứt |
| H7 | Đạt | Legend "Control thêm / xóa / sửa / Khung cam" đúng màu |
| H8, H9, H10 | Đạt | `&H000000FF&` → `#FF0000 · đỏ`; `&H0000FFFF&` → `#FFFF00 · vàng`; `&H8000000F&` → "Màu nút · màu hệ thống"; `&H80000006&` → "Viền cửa sổ"; `&H80000012&` → "Chữ nút" |
| H11, H12 | Đạt | Bảng thuộc tính đầy đủ; chọn dòng thì control sáng khung cam và hiện chú thích |
| H19 | Đạt | Tiếng Nhật: callout, legend, tên màu ("ボタンの色 · システム色", "赤", "黄") đều Nhật. Còn dòng `Left 190, Top 140, 130 × 24` và `… +3` giữ nguyên tiếng Anh/ký hiệu |
| H6, H13, H14..H18, H20..H22, I1, I2 | Chưa thử | |

### Điểm cần lưu ý từ lần thử Preview (chưa sửa)
- Preview vẽ `&` trong Caption của nút literal ("O&K 保存"); Windows hiển thị `&K` thành chữ K gạch chân. Chỉ ảnh hưởng độ giống.
- Callout dài bị cắt bằng dấu "…" ở mép phải (vd dòng BackColor); callout che các control bên dưới.
- Bản "Control thêm" liệt kê cả các thuộc tính mặc định (Font.Bold False, Enabled True...) nên dài; chỉ cần "… +n" như hiện tại.

### Kết luận tạm (Excel)
- **Dùng được** cho đường chính: Export, Import nhiều loại component (module, class, UserForm, ThisWorkbook, Sheet), `.xlsm` và `.xlam`, backup và khôi phục, Hủy giữa chừng, an toàn khi Excel bị dừng hoặc file đang mở trong Excel, Compare và Preview UserForm (1.37.1, 1.38.0).
- **Một lỗi thật đã tìm và sửa ở 1.38.2:** bỏ sót lỗi compile trên project lớn (báo nhầm "Compile OK"). Cùng cơ chế làm V19 bị lỗi, nhưng ở Excel mốc là 0,8 giây.
- Chưa thử: mật khẩu mở file/project (đường nhập đúng), Reference MISSING, macro tự chạy khi mở file (`Workbook_Open`), thư mục mạng, xung đột, hai VbaSync song song, Preview ở mép form/DPI/tông Tối.