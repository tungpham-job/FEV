# VbaSync: điều chỉnh cửa sổ Main

## 1. Phạm vi
- Chỉ sửa **cửa sổ Main**: bố trí hàng nút dưới danh sách file và thêm lọc theo trạng thái.
- Không sửa cửa sổ Compare, không đổi logic Export, Import, backup, nhận diện trạng thái.
- Giữ nguyên màu sắc, font, kiểu nút như app hiện tại.
- Không refactor, không format lại code ngoài phần cần sửa.
- Trước khi viết code: đọc code hiện tại, nêu kế hoạch và các file sẽ sửa, chờ tôi duyệt.

## 2. Bố cục từ trên xuống
1. Tiêu đề, nút `Excel` / `CAD` / `Cài đặt` (giữ nguyên)
2. Hai thẻ File VBA, Thư mục code và hai nút `Export →`, `← Import (n)` (giữ nguyên)
3. Khung cảnh báo xung đột, chỉ hiện khi có file xung đột (giữ nguyên)
4. `Chọn file đã sửa`, `Chọn tất cả`, `Bỏ chọn` (giữ vị trí; phần bên phải hàng này để trống)
5. Danh sách file
6. **Hàng mới**
7. Hàng cuối: thông báo bên trái; `Backup trước khi import`, `Khôi phục backup`, `Xem log` bên phải

### Hàng mới (số 6)
| Dồn về cạnh trái | Dồn về cạnh phải |
|---|---|
| `Làm mới`, ô `Tìm tên file...`, `Xem khác biệt` | `Tất cả: n`, `Đã sửa: n`, `Mới: n`, `Xung đột: n` |

- Ba control bên trái **được chuyển** từ hàng số 4 xuống, giữ nguyên chức năng.
- Bốn bộ đếm **được chuyển** từ hàng cuối lên và đổi từ chữ thành **nút bấm**. Bỏ dấu `|` ngăn cách ở hàng cuối.
- Khi đổi kích thước cửa sổ: danh sách file co giãn, hàng mới luôn nằm ngay dưới danh sách, các nút không đè lên nhau.

## 3. Nút lọc trạng thái
- Chỉ một nút được chọn tại một thời điểm. Mặc định `Tất cả`.
- Bấm `Đã sửa` / `Mới` / `Xung đột`: danh sách chỉ hiện file có trạng thái đó.
- Bấm `Tất cả`: hiện lại mọi file, kể cả `Không đổi` và `Cần export lại`.
- Nút đang chọn: tô nền nhạt và viền theo màu trạng thái. Nút không chọn: nền trắng, viền xám.
  | Nút | Màu chữ, viền khi chọn | Nền khi chọn |
  |---|---|---|
  | Tất cả | #17211F | #E3E6EA |
  | Đã sửa | #8A4300 | #FDEFD9 |
  | Mới | #0A4F96 | #E1EEFB |
  | Xung đột | #A1131F | #FDE3E5 |
- Số trên nút tính trên **toàn bộ danh sách**, không đổi theo bộ lọc hay ô tìm kiếm.
- Nút có số 0 thì mờ và không bấm được (trừ `Tất cả`).
- Sau `Làm mới`, Export hoặc Import: giữ bộ lọc đang chọn. Nếu số của bộ lọc đó thành 0 thì quay về `Tất cả`.
- Khi đổi file VBA hoặc thư mục code: về `Tất cả`, xóa ô tìm kiếm.

## 4. Quan hệ với các chức năng khác
- **Tìm kiếm** kết hợp với bộ lọc: file phải thỏa cả hai. Không phân biệt hoa thường.
- **Không có file khớp:** hiện chữ "Không có file nào phù hợp" trong vùng danh sách.
- **Dấu tick** phải được giữ khi lọc hoặc tìm kiếm. Lưu trạng thái tick trong dữ liệu, không chỉ trên dòng đang hiển thị.
- `Chọn tất cả`: tick thêm các file **đang hiện**, không đổi tick của file đang ẩn.
- `Chọn file đã sửa`: giữ tiêu chí chọn hiện tại, nhưng chỉ áp dụng cho file đang hiện.
- `Bỏ chọn`: bỏ **tất cả** tick, kể cả file đang ẩn.
- `← Import (n)`: n gồm cả file đã tick đang bị ẩn.
- Có file đã tick bị ẩn: hàng cuối hiện "n file đã tick đang bị bộ lọc ẩn" (không có dấu chấm cuối). Hết ẩn thì trở lại thông báo trước đó.
- `Xem khác biệt`: khóa nếu dòng đang chọn bị ẩn hoặc là file `Không đổi`.
- Cột đang sắp xếp giữ nguyên khi lọc.

## 5. Cập nhật tài liệu
Sau khi tôi test đạt, cập nhật phần mô tả màn hình Main trong `CLAUDE.md`:
- Vị trí mới của `Làm mới`, ô tìm kiếm, `Xem khác biệt`.
- Bộ đếm là nút lọc (thay cho mô tả "chữ thường, không lọc").
- Màu: `Export →` và viền thẻ Thư mục code màu nâu cam; `← Import` màu xanh lá (theo app hiện tại).

## 6. Kiểm tra (chỉ trên bản sao file Excel)
- [ ] Bấm `Mới` chỉ còn file mới; bấm `Tất cả` hiện đủ
- [ ] Nút có số 0 không bấm được
- [ ] Lọc `Mới` rồi gõ tìm kiếm: kết quả thỏa cả hai
- [ ] Tick 1 file, đổi sang bộ lọc khác rồi quay lại: tick còn nguyên, có thông báo khi bị ẩn
- [ ] `Chọn tất cả` khi đang lọc `Mới`: chỉ tick file mới
- [ ] `Bỏ chọn` xóa cả tick đang ẩn
- [ ] Import khi đang lọc: đúng các file đã tick được import
- [ ] Phóng to, thu nhỏ cửa sổ: hàng mới không bị che, không đè nút
