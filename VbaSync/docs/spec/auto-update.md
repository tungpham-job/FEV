# Tự cập nhật (Check for Update)

Nút chữ xanh "Check for Update" ở chân cửa sổ Cài đặt (v1.20.0). Code: `Core/UpdateService.vb`, phần giao diện trong `Forms/SettingsForm.vb` (vùng `Check for Update`). Nguồn: GitHub Releases của `tungpham-job/FEV` (repo công khai, gọi API không cần token, giới hạn 60 lần/giờ/IP).

## Quy ước phát hành (bắt buộc để app nhận ra bản mới)
- Tag: `vbasync-vX.Y.Z` (ví dụ `vbasync-v1.20.1`). Repo FEV chứa nhiều công cụ nên tiền tố `vbasync-v` để không lẫn; tag khác bị bỏ qua. Số phải trùng `<Version>` trong `VbaSync.vbproj`.
- Asset `VbaSync.exe` (bắt buộc) và `VbaSync.exe.sha256` (một dòng hex SHA-256). Cả hai do `build_release.bat` tạo trong thư mục `release`. Nếu GitHub trả `digest` sha256 cho asset thì dùng digest, nếu không thì đọc file `.sha256`. Không có SHA-256 thì app coi là chưa có bản hợp lệ và không cập nhật.
- Release ở trạng thái draft hoặc prerelease bị bỏ qua. Nhiều release hợp lệ thì lấy số lớn nhất.
- Các bước: chạy `build_release.bat`, tạo Release mới trên GitHub với tag trên, kéo `release\VbaSync.exe` và `release\VbaSync.exe.sha256` vào phần Assets.

## Luồng chạy
1. Bấm chữ: hỏi GitHub ở luồng nền (chữ đổi thành "Checking..."). Lỗi mạng hoặc dữ liệu hỏng thì hiện thông báo lỗi.
2. So số phiên bản (3 số) với bản đang chạy. Không có bản mới thì báo đang dùng bản mới nhất.
3. Có bản mới thì hỏi Có/Không, nội dung 3 dòng: `Có bản mới x (hiện tại y).` / `Tải về và cập nhật?` / `Ứng dụng sẽ tự khởi động lại, thay đổi chưa lưu trong Cài đặt sẽ mất.` Có thì kiểm tra thư mục chứa exe ghi được, tải về `VbaSync.exe.new` cạnh exe (chữ hiện "Downloading n%").
4. Kiểm tra toàn vẹn, bất kỳ lỗi nào thì xóa file tạm và dừng: đúng kích thước, đúng SHA-256, đầu file là `MZ`, `FileVersion` trong file khớp tag.
5. Thay exe: đổi tên `VbaSync.exe` đang chạy thành `VbaSync.exe.bak` (Windows cho đổi tên exe đang chạy), đổi `.new` thành `VbaSync.exe`, chạy bản mới với tham số `--updated`. Bản mới còn sống sau 4 giây thì app cũ thoát. Bản mới thấy tham số `--updated` thì hiện một lần `Bạn đã cập nhật bản mới nhất (Version x).` sau khi cửa sổ chính hiện (`MainForm.OnShown`).
6. Rollback: đổi tên lỗi, không chạy được bản mới, hoặc bản mới thoát trong 4 giây thì xóa bản mới, đổi `.bak` về `VbaSync.exe`, báo lỗi, app cũ vẫn chạy. `VbaSync.exe.bak` được giữ lại sau khi cập nhật thành công, dùng để quay về thủ công (đổi tên lại), bị ghi đè ở lần cập nhật sau.

## An toàn
- Chỉ HTTPS tới `github.com`, `*.github.com`, `*.githubusercontent.com` (có chuyển hướng tới nơi lưu asset), TLS 1.2.
- Biến môi trường `VBASYNC_UPDATE_API` chỉ nhận địa chỉ `http://127.0.0.1...` (dùng kiểm thử), địa chỉ khác bị bỏ qua.
- File exe chưa ký số: kiểm tra toàn vẹn dựa vào SHA-256 do chính release cung cấp, nên chỉ chống file hỏng hoặc tải dở, không chống người có quyền sửa release. Chưa kiểm chứng việc SmartScreen/chống virus có chặn bản tải về hay không.
- Thư mục chứa exe không ghi được (ví dụ Program Files) thì không cập nhật và báo rõ, không tự xin quyền admin.

## Kiểm thử đã làm (v1.20.0)
- 32 ca với server GitHub giả lập cục bộ: chọn bản mới nhất, bỏ draft/prerelease/tag lạ, thiếu SHA, JSON hỏng, sai hash/kích thước/MZ/phiên bản, URL ngoài, 404, Install trên exe đang chạy thật, rollback khi bản mới thoát ngay hoặc thiếu `.new`.
- Giao diện: bấm chữ trong SettingsForm thật hiện hộp thoại xác nhận (đã thử trường hợp có bản mới).
- Chưa kiểm chứng: lần chạy trên GitHub Releases thật (khi viết chưa có release nào trong repo), bấm "Có" trong giao diện (tự thay exe thật và khởi động lại), tiếng Nhật của các thông báo, và máy bị chặn mạng/proxy.
- Trình tự cài (v1.67.1): bản cũ đổi tên exe thành .bak, đặt bản mới, mở `VbaSync.exe --updated <pid>`, chờ 1,5 giây xem bản mới có chết không rồi `Application.Exit`; bản mới `WaitForOldExit(pid, 20 giây)` rồi mới hiện form; hết hạn mà bản cũ còn chạy thì `RestoreOld`. Chưa kiểm chứng trên luồng cập nhật thật.