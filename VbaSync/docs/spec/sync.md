# Chế độ Sync

<!-- Chép nguyên văn từ CLAUDE.md cũ (bản sao lưu: docs/spec/_CLAUDE.md.bak). Không diễn đạt lại. -->

## Chế độ Sync (gộp Excel và CAD, v7.1)
- Đầu cửa sổ có công tắc chuyển tab `Sync` | `Compare` (v7.12, `Controls/SegmentedTabs.vb`): một khay trắng viền xám cao 34px (bằng nút Cài đặt), hai ô rộng bằng nhau 120px, ô đang chọn nền xanh lá đậm chữ trắng đậm; mờ khi đang bận. Không còn nút `Excel` / `CAD`. Loại Excel hay CAD tự suy ra từ đuôi file đang chọn (`.dvb` là CAD): màu thẻ File VBA (xanh lá / xanh dương), màu nút Import và host đổi theo. Chưa chọn file thì hai thẻ màu xám, Export và Import mờ.
- Nhớ file trên thẻ (v7.14): `settings.json` lưu `SyncFile`/`SyncDir` (mỗi lần `ApplyPaths`) và `CompareFileA`/`CompareFileB` (mỗi lần chọn, đổi bên). Mở tool thì nạp lại đúng các file đó; file đã mất thì thẻ hiện "Chưa chọn file" (File A/B không còn so sánh được với nhau thì bỏ File B). Lần đầu sau khi nâng cấp (`SyncSaved` = False) Sync vẫn lấy file gần nhất trong danh sách gần đây như trước. Tham số dòng lệnh (tự khởi động lại) được ưu tiên hơn.
- Phím F5: ở tab Sync là `Làm mới`, ở tab Compare là `So sánh (F5)` (so sánh lại hai file đang chọn; không làm gì nếu chưa đủ hai file hoặc đang bận).
- Danh sách gần đây vẫn lưu ở hai file (`recent.json`, `recent_cad.json`) nhưng menu `Đổi ▾` hiện gộp, có nhãn `[Excel]` / `[CAD]`, danh sách ghi gần nhất nằm trên. Khi mở app: nạp file gần nhất của danh sách ghi mới nhất. Khởi động lại sau khi đổi tone/ngôn ngữ truyền `"file" "thư mục code"` qua dòng lệnh (thay cho `/cad`).
- Kéo thả (v1.40.0): khi kéo file từ Explorer vào cửa sổ chính, cửa sổ mờ đi và hai thẻ thành vùng thả (`DropPlanner.ForSync`): 1 file .xlsm/.xlam/.dvb vào thẻ File VBA; 1 thư mục vào thẻ Thư mục code (thả ở đâu trong cửa sổ cũng nhận); 1 file cùng 1 thư mục thả cùng lúc nhận cả hai (`MainForm.HandleSyncDrop`); file sai đuôi hoặc từ 2 mục cùng loại trở lên thì thẻ đỏ và không thả được. Chưa kiểm chứng với kéo thật bằng chuột.
