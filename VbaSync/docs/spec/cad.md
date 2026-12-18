# CAD (.dvb) và BricsCAD

<!-- Chép nguyên văn từ CLAUDE.md cũ (bản sao lưu: docs/spec/_CLAUDE.md.bak). Không diễn đạt lại. -->

## CAD (.dvb): BricsCAD (đã kiểm chứng trên BricsCAD Platinum 21.1, VBA 32-bit)
- `CadHost` nối BricsCAD đang chạy qua COM `BricscadApp.AcadApplication` (GetActiveObject, khi BricsCAD chưa chạy thì tool tự khởi động rồi đóng sau khi xong (đo trên V19: sẵn sàng sau khoảng 9 giây; xong thì đóng, đã kiểm tra không còn tiến trình sót)). Tìm project theo `FileName`; project `default` không có file nên bỏ qua. File `.dvb` chưa nạp thì tool tự `LoadDVB` rồi `UnloadDVB` sau khi xong.
- Export: giống Excel (CP932, CRLF, `.frm` + `.frx`, `ThisDrawing` là Document).
- Import: sửa trực tiếp project trong BricsCAD (không có bản sao tạm). Từ chối chạy nếu project có thay đổi chưa lưu. Lỗi giữa chừng thì hoàn nguyên file đang xử lý và báo code trong BricsCAD có thể đã sửa một phần nhưng chưa lưu. Lưu bằng lệnh Save của VBE (`CommandBars.FindControl(Missing, 3)`, caption `&Save <tên project>` phải khớp tên project, đợi `Saved = True` tối đa 20 giây); `VBProject` không có `.Save`.
- Khôi phục backup: gỡ project (`UnloadDVB`), ghi đè file, nạp lại (`LoadDVB`).
- Project khóa mật khẩu của CAD: chưa hỗ trợ (báo lỗi). Mỗi chế độ có danh sách gần đây riêng (`recent_cad.json`).
- Chưa kiểm chứng: compile VBA sau import, file `.dvb` ở chế độ chỉ đọc, nhiều project cùng tên.
- Compare hai file .dvb (v1.39.1): CadHost.BeginBatch mở BricsCAD một lần cho cả hai file (nạp, export, gỡ từng file; đóng sau cùng nếu do VbaSync mở). Chưa kiểm chứng khi BricsCAD của người dùng đang mở.
- Nhiều cửa sổ BricsCAD (v1.39.2): kết nối COM (`GetActiveObject`) do hệ thống chọn cửa sổ; VbaSync chỉ gỡ project do chính nó nạp (nhận theo đường dẫn đầy đủ) và chỉ đóng/Quit đúng tiến trình do nó mở (kiểm PID). Đã thử với cửa sổ khác mở sẵn A, B, C bản sao; chưa kiểm chứng khi người dùng mở cửa sổ mới đúng lúc VbaSync đang chờ khởi động.
- Khởi động ẩn (v1.39.3): VbaSync chạy `bricscad.exe /automation` (không dựng khung chính, không cửa sổ chào). Compile, lưu và phát hiện lỗi compile đã thử đúng trong chế độ này. Chưa kiểm chứng: hộp thoại bất ngờ lúc khởi động, V20 trở lên hoặc 64-bit.

- Kiểm tự động bằng ``test/auto/GroupF.ps1`` (2026-12, BricsCAD V19 x86, bản sao QASProject.dvb): Export/Export lặp/Import/lỗi compile/Hủy khi khởi động/BricsCAD đang mở sẵn đều đạt (chi tiết ở docs/CHECKLIST_AUTOTEST.md). Phần "BricsCAD của người dùng đang mở" của dòng Compare v1.39.1 vẫn chưa kiểm chứng (mới thử Export/Import). BricsCAD khi khởi động tự nạp project ``FDIS.DVB`` trong profile của người dùng; VbaSync không ghi vào đó.

- Kiểm tự động bằng ``test/auto/GroupG.ps1`` (2026-12, BricsCAD V19 x86, bản sao QASProject.dvb): khôi phục backup (UnloadIfLoaded, Restore, Reload) khi BricsCAD của người dùng đang mở đạt; Compare hai .dvb khi BricsCAD đang mở đạt (kết quả giống lúc không mở); mở thêm BricsCAD lúc VbaSync đang khởi động và đang đợi đều không bị nối nhầm hay đóng nhầm. Project CAD khóa mật khẩu vẫn chưa kiểm chứng (88 file .dvb của máy đều không khóa, cần file khóa để chạy ``-LockedDvb``). Chi tiết ở docs/CHECKLIST_AUTOTEST.md.