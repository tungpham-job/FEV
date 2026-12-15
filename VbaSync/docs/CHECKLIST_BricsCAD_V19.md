# Checklist thử VbaSync trên BricsCAD V19 (x86)

Mục đích: kiểm chứng các điểm chưa kiểm chứng của chế độ CAD (`.dvb`) trước khi giới thiệu cho cấp trên.
Cột "Mong đợi" là hành vi theo thiết kế (đặc tả và code), chưa phải kết quả đã kiểm chứng. Kết quả thật ghi vào cột "Kết quả", ghi "chưa kiểm chứng" nếu không thử được.

## 0. Quy tắc an toàn (bắt buộc)
- Chỉ thử trên **bản sao** `.dvb`, ví dụ `C:\VbaSyncV19\QASProject.dvb` (chép từ `Desktop\Cad\QASProject.dvb`). **Không** thử trên `C:\fdis\_Bricscad\DVB\FDIS.DVB` hay file đang dùng thật.
- Trước khi thử: lưu và đóng các bản vẽ quan trọng (mục M sẽ cố ý mở bản vẽ chưa lưu: dùng bản vẽ thử, không dùng bản vẽ thật).
- Chép sẵn một bản gốc để quay lại: `QASProject_org.dvb`.
- Đóng VbaSync cũ, build bản mới nhất (`build.bat`), ghi số phiên bản: ______
- Log của VbaSync: `%APPDATA%\VbaSync\vbasync.log` (mở khi có lỗi, dán dòng liên quan vào cột Ghi chú).

## 1. Ghi lại môi trường
| Mục | Giá trị |
|---|---|
| BricsCAD: Help > About (phiên bản, Platinum/Pro, ja_JP) | |
| Thư mục cài đặt (`Program Files` hay `Program Files (x86)`) → x86 hay x64 | |
| `Application.Version` (PowerShell: `(GetActiveObject 'BricscadApp.AcadApplication').Version`) | |
| VBE: Help > About VBA (phiên bản, 32-bit hay 64-bit) | |
| Windows, .NET Framework 4.8 có sẵn | |
| Ghi chú: lần kiểm chứng ngày 2026-12-09 (memory) ghi exe ở `Program Files (x86)\Bricsys\BricsCAD V19 ja_JP` nhưng `Application.Version` = "21.1"; cần xác nhận máy thử đang dùng đúng V19 | |

## 2. Kịch bản thử
Mỗi dòng: thử, ghi kết quả thật, đánh Đạt (O) hoặc Lỗi (X).

### A. Kết nối và Export
| # | Cách thử | Mong đợi | Kết quả | O/X |
|---|---|---|---|---|
| A1 | Mở BricsCAD, mở VbaSync, chọn bản sao `QASProject.dvb` (chưa nạp vào BricsCAD) | Tool tự nạp (`LoadDVB`), Export xong thì gỡ; không báo lỗi; project `default` bị bỏ qua | | |
| A2 | Export (Sync) | 65 component (theo lần thử trước), không sót, file `.bas/.cls/.frm+.frx` | | |
| A3 | Mở một file `.frm` bằng editor | CP932, CRLF, chữ Nhật không vỡ | | |
| A4 | Export lần hai, không sửa gì | Tất cả "Không đổi" | | |
| A5 | Thử khi BricsCAD **chưa mở** | Báo lỗi dễ hiểu (tool không tự mở BricsCAD) | | |
| A6 | Thử khi đang nạp thêm project khác (vd `FDIS.DVB`) | Project khác không bị đụng tới; Export đúng project đã chọn | | |

### B. Import (bản tạm), lưu, compile
| # | Cách thử | Mong đợi | Kết quả | O/X |
|---|---|---|---|---|
| B1 | Sửa 1 `.bas` (thêm một dòng chú thích) rồi Import, bật backup | Backup tạo ở `.vbasync_backup\yyyyMMdd_HHmmss\`; Import xong, báo thành công | | |
| B2 | Sau B1, **mở lại** `.dvb` bằng BricsCAD / kiểm tra bằng Compare | Dòng đã sửa có trong file `.dvb` (xác nhận lệnh Save của VBE thật sự lưu trên V19) | | |
| B3 | Có hộp thoại xác nhận nào xuất hiện trong BricsCAD khi tool gỡ DVB? (script cũ cần bấm "はい") | Ghi rõ có/không, nội dung hộp thoại, tool xử lý hay treo | | |
| B4 | Thời gian từ lúc bấm Import đến lúc xong | Ghi giây (Save chờ tối đa 20 giây) | | |
| B5 | Sau Import, project gốc còn nạp trong BricsCAD không | Theo code: có thể bị gỡ, tool báo "hãy nạp lại nếu cần" và cố nạp lại; ghi hành vi thật | | |
| B6 | Import nhiều file cùng lúc (Module + Class + Document `ThisDrawing`) | Cả ba cập nhật đúng; ThisDrawing thay nội dung, không nhân đôi | | |
| B7 | Import module **mới** (thêm `Demo_Moi.bas` vào thư mục code) | Module mới xuất hiện trong project | | |
| B8 | Compile sau Import: ghi thông báo (OK hay lỗi) | Theo đặc tả: compile trên CAD **chưa kiểm chứng**; ghi rõ có chạy được không | | |

### C. Lỗi compile và reference
| # | Cách thử | Mong đợi | Kết quả | O/X |
|---|---|---|---|---|
| C1 | Cố ý thêm lỗi cú pháp vào một `.bas`, Import | Báo lỗi compile và vị trí; file vẫn lưu (theo thiết kế), BricsCAD không treo hộp thoại | | |
| C2 | Sửa lại lỗi, Import | "Compile OK" | | |
| C3 | Thử với project có Reference MISSING (nếu có) | Hỏi Tiếp tục/Hủy; chọn Hủy thì không thay đổi gì | | |

### D. An toàn dữ liệu
| # | Cách thử | Mong đợi | Kết quả | O/X |
|---|---|---|---|---|
| D1 | Nạp `.dvb` vào BricsCAD, sửa code trong VBE **không lưu**, rồi Import bằng VbaSync | Từ chối chạy (project có thay đổi chưa lưu) | | |
| D2 | Hủy giữa chừng khi Import (nút Hủy) | File `.dvb` gốc không đổi (so với `QASProject_org.dvb`) | | |
| D3 | Import thất bại cố ý (vd đóng BricsCAD giữa chừng, **chỉ trên bản sao**) | File gốc không hỏng; ghi tình trạng BricsCAD và bản tạm | | |
| D4 | Khôi phục backup (Khôi phục từ backup) | File về đúng trạng thái trước Import; so với `QASProject_org.dvb` | | |
| D5 | Project khóa mật khẩu (nếu có bản sao thử) | Báo lỗi rõ ràng (chưa hỗ trợ) | | |

### E. UserForm: import lặp lại
| # | Cách thử | Mong đợi | Kết quả | O/X |
|---|---|---|---|---|
| E1 | Sửa một `.frm` (đổi Caption một control), Import | Form thay đúng, không có `Frm_xxx1` | | |
| E2 | Không đóng BricsCAD, sửa `.frm` thêm lần nữa, Import lần 2 và 3 | Không sinh bản nhân đôi (`Frm_xxx1`); số component không tăng | | |
| E3 | Mở form trong VBE sau import | Giao diện đúng, `.frx` không hỏng | | |
| E4 | Import form có tên tiếng Nhật trong Caption | Không vỡ chữ | | |

### F. Mã hóa ký tự
| # | Cách thử | Mong đợi | Kết quả | O/X |
|---|---|---|---|---|
| F1 | Lưu `.bas` bằng UTF-8 (editor) có chữ Nhật, Import | Tự nhận UTF-8, lưu lại CP932 + CRLF, chữ Nhật đúng | | |
| F2 | Thêm một ký tự không có trong CP932 (vd chữ Việt có dấu) | Có cảnh báo, ký tự thành `?` | | |
| F3 | Export lại sau F1 | Hai lần Export giống nhau (Export → Import → Export) | | |

### G. Compare và Preview với dvb
| # | Cách thử | Mong đợi | Kết quả | O/X |
|---|---|---|---|---|
| G1 | Compare `QASProject.dvb` với `QASProject_edit.dvb` | Liệt kê đúng component khác (code, `MainFrm [Giao diện]`) | | |
| G2 | Mở Preview ở `MainFrm [Giao diện]` | Hai khung Cũ|Mới, control mới (Label 更新テスト) hiện chữ và màu; nút không bị che (bản 1.37.1) | | |
| G3 | Bấm control đã sửa / control thêm | Hiện chú thích nổi (Cũ → Mới) và khung cam; bảng dưới chọn đúng dòng (bản 1.38.0) | | |
| G4 | Xem cột màu | Mã `&H...&` kèm `#RRGGBB` và tên màu | | |
| G5 | So sánh hình Preview với form thật mở trong BricsCAD | Ghi chỗ khác (font, kích thước, control ẩn) | | |
| G6 | Chế độ Chồng lớp | Chỉ khung sơ đồ (đã chốt không làm control thật) | | |

### H. Độ bền (BricsCAD sập)
| # | Cách thử | Mong đợi | Kết quả | O/X |
|---|---|---|---|---|
| H1 | Mở một **bản vẽ thử** có chỉnh sửa chưa lưu, chạy Import 5 lần liên tiếp (sửa nhỏ mỗi lần) | Bản vẽ không bị đóng hay đổi; BricsCAD không sập (tool chỉ thao tác project VBA; chưa kiểm chứng) | | |
| H2 | Mở và đóng bản vẽ giữa các lần Import | Không sập | | |
| H3 | Nếu BricsCAD sập: ghi thao tác cuối, thông báo của VbaSync, trạng thái `.dvb` gốc và bản tạm, nội dung `vbasync.log` | | | |

### I. Tương thích bit
| # | Cách thử | Mong đợi | Kết quả | O/X |
|---|---|---|---|---|
| I1 | VbaSync chạy được trên máy có BricsCAD x86 (exe .NET Framework 4.8) | Nối COM được (BricsCAD là out-of-process); ghi nếu lỗi `Class not registered` | | |
| I2 | Máy x64 + Excel x64 và BricsCAD x86 cùng lúc (nếu có) | Cả Excel và CAD chạy được | | |

## 3. Việc cần xác nhận bằng cách thử
- Lệnh Save của VBE (Id = 3) trên V19: có lưu thật không, có hộp thoại nào chặn không (B2, B3).
- Compile trên CAD (B8, C1).
- Import form nhiều lần trong một phiên (E2).
- Có an toàn với bản vẽ chưa lưu và khi BricsCAD sập không (H1 đến H3).

## 4. Kết luận (điền sau khi thử)
- Ngày thử, người thử: ______
- Các mục Đạt: ______
- Các mục Lỗi (kèm mã mục và dòng log): ______
- Điều vẫn chưa kiểm chứng: ______
- Quyết định: ______ (dùng được / dùng với hạn chế / cần sửa trước)

## 5. Kết quả thử ngày 2026-12-15 (v1.38.0, bản sao `C:\VbaSyncV19\QASProject.dvb`)
Môi trường: BricsCAD Platinum V19 ja_JP, file chạy 19.2.14.65424, x86 (PE 0x14C), `Application.Version` = "21.1", VBE 7.01. VbaSync.exe là AnyCPU (MSIL), nối COM tới BricsCAD x86 bình thường. BricsCAD do tôi tự mở (PID riêng), project `FDIS_Project` (`C:\fdis\_Bricscad\DVB\FDIS.DVB`) tự nạp khi khởi động nhưng không bị đụng tới (giờ sửa file không đổi). File trên Desktop và `test\samples` không đổi.

| Mục | Kết quả | Ghi chú |
|---|---|---|
| A1 | Đạt | Tự nạp bản sao, export, rồi gỡ; project `default` và `FDIS_Project` không bị đụng |
| A2 | Đạt | 64 component (44 .bas, 2 .cls, 18 .frm), 65 sau khi thêm Demo_Moi.bas. Khoảng 6 giây khi BricsCAD đã mở |
| A3 | Đạt | CP932, CRLF, không BOM, chữ Nhật đúng |
| A4 | Đạt | Export lần hai: 64 "Không đổi" |
| A5 | Khác thiết kế | Khi BricsCAD **chưa mở**, tool **tự khởi động BricsCAD** (sẵn sàng sau 9 giây) rồi đóng sau khi xong; tổng thời gian export khoảng 62 giây. Đặc tả `cad.md` ghi "không tự mở BricsCAD", cần sửa tài liệu |
| A6 | Đạt | FDIS_Project đang nạp, không bị thay đổi |
| B1, B2 | Đạt | Sau Import, mở lại bằng export thấy dòng đã sửa; `.dvb` đổi giờ và dung lượng. Lệnh Save của VBE (Id=3) lưu thật trên V19 |
| B3 | Đạt | Không có hộp thoại xác nhận "はい" nào xuất hiện trong BricsCAD khi import (theo dõi cửa sổ liên tục) |
| B4 | Đạt | Mỗi lần Import 1 file khoảng 3 đến 5 giây, Save gần như tức thì (log "saved after 0.0s") |
| B5 | Đạt | Project gốc đang nạp và đã lưu: tool gỡ rồi import bản tạm, không treo; thông báo "Project .dvb đã gỡ khỏi BricsCAD, hãy nạp lại nếu cần". Tool **không** nạp lại |
| B6, B7 | Đạt | 6 file một lượt (2 module, 2 class gồm ThisDrawing, 1 module mới...): đủ, không nhân đôi |
| B8 | Đạt một phần | Compile chạy được trên CAD ("CAD compile: OK") **nhưng xem lỗi C1** |
| C1 | **LỖI, đã sửa ở 1.38.1, thử lại đạt** | Thêm dòng sai cú pháp: BricsCAD hiện hộp thoại "Compile error: Syntax error" nhưng VbaSync báo **"Compile OK"**, hộp thoại **vẫn mở** trong BricsCAD. Nguyên nhân: `VbeCompiler.Compile` chỉ chờ 300 ms sau `Execute()`; trên V19 hộp thoại xuất hiện sau khoảng 0,4 giây |
| C2 | Đạt | Sửa lại lỗi, Import: "Compile OK" |
| C3 | Chưa thử | Không có project mẫu thiếu Reference |
| D1 | Đạt | Project đang nạp có thay đổi chưa lưu: Import từ chối, `.dvb` không đổi |
| D2 | Chưa thử | Nút Hủy giữa chừng chưa tự động hóa được |
| D3 | Đạt | Tắt cưỡng bức BricsCAD ngay sau khi Import bắt đầu: báo lỗi rõ ("không nạp được bản sao tạm... RPC"), `.dvb` gốc không đổi (so băm) |
| D4 | Đạt | Khôi phục từ backup bằng `BackupService.Restore`: file trùng băm với file trong backup; trạng thái trước khi khôi phục được backup lại; giữ tối đa 10 bản (bản cũ nhất bị xóa theo cấu hình). Đường UI chưa thử khi BricsCAD đang nạp project |
| D5 | Chưa thử | Không có project khóa mật khẩu |
| E1 | Đạt | Import form lần đầu trong một phiên BricsCAD: đúng, không nhân đôi |
| E2, E3 | **LỖI, đã sửa ở 1.38.1, thử lại 4 lần liên tiếp đạt** | Import cùng form lần hai trở đi: "Import thất bại", lỗi `0x800A004B (CTL_E_PATHFILEACCESSERROR)` khi đổi tên form cũ thành `zzOld`. Tái hiện bằng COM thuần (không qua VbaSync). Khởi động lại BricsCAD thì lần đầu thành công, lần hai lỗi lại. `.dvb` không bị hỏng (Import bị từ chối). Thử trên form khác cũng vậy. Xóa form cũ rồi mới import thì **chạy được** trong trạng thái lỗi (chưa đưa vào code) |
| F1 | Đạt | File UTF-8 (chữ Nhật, bán góc, ①) được lưu thành CP932 đúng |
| F2 | Đạt | Ký tự tiếng Việt thành `?` như thiết kế. Cảnh báo trên giao diện chưa quan sát |
| F3 | Chưa thử | Vòng Export, Import, Export đầy đủ |
| G1 | Đạt | Compare hai file .dvb: 82 component, 1 khác (`MainFrm [Giao diện]`) |
| G2, G3, G4 | Đạt | Preview: Label 更新テスト vẽ chữ đỏ, nút không bị che; bảng ghi Caption, ForeColor (`#FF0000 · đỏ`), BackColor, BorderColor kèm màu hệ thống; dòng tô màu theo trạng thái. Chữ trong Label bị cắt vì Preview chưa áp AutoSize (nhận xét) |
| G5, G6 | Chưa so pixel | G6 Chồng lớp: chỉ khung, như đã chốt |
| H1 | Đạt | Bản vẽ có 2 đối tượng chưa lưu, Import 5 lần liên tiếp: bản vẽ không đổi, BricsCAD không sập |
| H2 | Đạt | 3 lần mở/đóng bản vẽ giữa các lần Import: không sập |
| H3 | Đạt (D3) | Xem D3 |
| I1 | Đạt | VbaSync AnyCPU nối BricsCAD x86 bình thường |
| I2 | Chưa thử | Không có Excel x64 song song |

### Kết luận tạm
- **Dùng được** cho đường chính: Export, sửa module/class/ThisDrawing, Import một lần cho mỗi form, Compare, Preview, backup và khôi phục, an toàn khi BricsCAD sập hoặc project chưa lưu.
- **Hai lỗi cần sửa trước khi dùng thật:** (1) phát hiện lỗi compile trên CAD (C1); (2) import lại UserForm lần hai trong một phiên BricsCAD (E2).
- **Tạm thời khi dùng:** với UserForm, chỉ import một lần mỗi phiên BricsCAD, hoặc khởi động lại BricsCAD trước lần import form tiếp theo. Sau mỗi Import hãy kiểm tra BricsCAD có hộp thoại nào mở không.
- Chưa thử: C3, D2, D5, F3, I2, cảnh báo ký tự ngoài CP932 trên giao diện.

### Sau khi sửa (v1.38.1, thử lại ngày 2026-12-15)
- C1: lỗi cú pháp được báo "Compile có lỗi", không còn hộp thoại mở; sửa lại thì "Compile OK".
- E2/E3: import cùng một form 4 lần liên tiếp trong một phiên đều đúng (không nhân đôi, caption đúng).
- Import 5 file một lượt (module, class, ThisDrawing, module mới) vẫn đúng.
- Kiểm tra lại A5: khi VbaSync tự khởi động BricsCAD rồi đóng, không còn tiến trình bricscad.exe sót lại (tiến trình ẩn thấy trước đó không tái hiện được, nhiều khả năng do script thử). Export lần này mất khoảng 15 giây, không phải 62 giây.
