# So sánh bản vẽ .dwg (tab Compare, từ 1.68.0; Preview và tùy chọn từ 1.69.0)

Mã: `Core/DwgCompare.vb` (ghép cặp, dựng dòng kết quả), `Core/DxfReader.vb` (đọc DXF), `CadHost.SaveAsDxf`.

## Phạm vi
- Chọn hai file `.dwg`, hoặc hai thư mục (cấp trên cùng, ghép theo tên file; thư mục vẫn gồm cả file text như trước).
- Cần BricsCAD: chép bản vẽ vào thư mục tạm, mở bản sao, `SaveAs` DXF 2013 (mã 61), đọc DXF rồi xóa thư mục tạm. File gốc không bị mở hay ghi.
- Chỉ so đối tượng **model space**: block + thuộc tính, chữ, chữ nhiều dòng, kích thước, đường/tròn/cung/polyline, leader, vùng tô, hatch (mẫu và điểm), loại khác so số hình học.
- Block có thêm mã băm "Nội dung block": định nghĩa block bị sửa trong khi block chèn không đổi vẫn hiện là Khác nhau.
- Chưa so: bố cục in (paper space), màu/kiểu nét/độ dày/font, ảnh, XREF, bảng layer.

## Ghép cặp
1. Handle trùng và cùng loại, cùng block: chỉ dùng khi ít nhất một nửa số đối tượng khớp (bản sửa trên bản cũ).
2. Ngược lại coi là bản vẽ vẽ lại: không dùng handle, ước lượng độ dời chung từ các đối tượng có nội dung duy nhất (cần ít nhất 3 và đa số đồng ý).
3. Giống hệt trong sai số 0.01 → ký hiệu thiết bị (PARTS, DEVICE, DEVICE1, DEVICE2) → cùng nội dung khác chỗ → cùng loại/block/lớp gần nhất (trong 2% đường chéo) → đổi lớp tại chỗ → còn lại là Thêm/Xóa.
- Tên block bỏ mốc thời gian 14 chữ số ở cuối; block ẩn danh gộp theo 2 ký tự đầu.

## Preview (`Forms/DwgPreviewForm.vb`, `Controls/DwgView.vb`)
- Nhấp đúp / Xem khác biệt trên dòng bản vẽ. Hình vẽ từ nét đọc trong DXF (`DwgEntity.Prims`), font MS Gothic; không vẽ kiểu nét, độ dày, màu gốc, nền hatch.
- Bản vẽ lại có độ dời: bản B được vẽ lùi theo độ dời để chồng khớp bản A.
- Loại "Di chuyển": chỉ khác tọa độ. Xuất HTML trong Preview là báo cáo dạng chữ (mỗi đối tượng một dòng).

## Tùy chọn (`Forms/DwgOptionsDialog.vb`, `DwgOptions`, lưu `CmpDwg` trong settings.json)
- Đối tượng: Hình học, Block và thuộc tính, Chữ, Kích thước, Lớp, Khung tên (block có thuộc tính TITLE...), Hatch và loại khác.
- Bỏ qua: sai số (mặc định 0.01), dời cả bản vẽ, toàn góc/nửa góc, hoa thường, lớp tắt/đóng băng, lớp theo tên.
- Cột "Đối tượng A/B" đếm đối tượng trong phạm vi đã chọn. Thư mục chỉ có .dwg thì nút Tùy chọn mở hộp thoại CAD; thư mục lẫn file text thì mở hộp thoại text.
- Chưa có: Định dạng và Bố cục in (mockup có, chưa đọc dữ liệu này).

## Đã kiểm (bản sao file mẫu, BricsCAD V21, `test/auto/GroupQ.ps1`)
- Sửa trên bản cũ (dời 1 block, đổi 1 thuộc tính, xóa 1 block, thêm 1 chữ): ra đúng Sửa 2, thêm 1, xóa 1, ghép 64 handle.
- "Vẽ lại" **giả lập** (copy mọi đối tượng, xóa bản cũ, dời 100,50): ra Giống.
- Thư mục: Chỉ có ở A / B, Giống, Khác nhau; không sót tiến trình BricsCAD; 6 lượt đọc khoảng 12 giây.

## Chưa kiểm chứng
- Cặp cũ/mới thật; bản vẽ do tool vẽ lại thật (đối tượng tách/gộp, tên block khác kiểu).
- Cửa sổ chính thao tác thật (chọn file, kéo thả, nhấp đôi), tiếng Nhật, bản vẽ rất lớn, AutoCAD (đang dùng BricsCAD).
- Chưa có hộp thoại tiến độ/nút Hủy khi đọc bản vẽ; chỉ hiện ở thanh trạng thái.
