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
3. Giống hệt trong sai số 0.01 → ký hiệu thiết bị (PARTS, DEVICE, DEVICE1, DEVICE2) → cùng nội dung khác chỗ → cùng loại/block/lớp gần nhất (trong 2% đường chéo) → đổi lớp tại chỗ → còn lại là Thêm/Xóa. Tên đối tượng hiển thị ghép từ các giá trị này, giá trị trùng nhau chỉ ghi một lần (v1.72.1).
- Tên block bỏ mốc thời gian 14 chữ số ở cuối; block ẩn danh gộp theo 2 ký tự đầu.

## Preview (`Forms/DwgPreviewForm.vb`, `Controls/DwgView.vb`)
- Mở từ nút Preview của cửa sổ Compare. Hình vẽ từ nét đọc trong DXF (`DwgEntity.Prims`), font MS Gothic; không vẽ kiểu nét, độ dày, màu gốc, nền hatch.
- Bản vẽ lại có độ dời: bản B được vẽ lùi theo độ dời để chồng khớp bản A.
- Loại "Di chuyển": chỉ khác tọa độ.
- Luồng (từ 1.71.0, giống Excel): danh sách → cửa sổ Compare (mỗi đối tượng một dòng, ghép đúng theo `DwgResult.Rows`, mỗi hàng khác là một khối) → nút **Preview** hoặc chuột phải mở hình ở đúng chỗ khác. Mục trước/sau và Xuất HTML chỉ ở cửa sổ Compare. Chú thích màu dưới Preview là ô màu (`PvNoteBox`).

## Tùy chọn (`Forms/DwgOptionsDialog.vb`, `DwgOptions`, lưu `CmpDwg` trong settings.json)
- Đối tượng: Hình học, Block và thuộc tính, Chữ, Kích thước, Layer, Khung tên (block có thuộc tính TITLE...), Hatch và loại khác, Định dạng (mặc định tắt; mục con Màu, Kiểu nét, Độ dày, Kiểu chữ).
- Định dạng so trên chính đối tượng (mã DXF 62/420, 6, 48, 370, kiểu chữ 7 và file font). Đổi màu/kiểu nét ở bảng layer khi đối tượng để ByLayer thì **không** thấy. Font đổi giữa chừng trong MTEXT, kiểu kích thước (DIMSTYLE) chưa so. Định dạng bên trong block chỉ báo "đã đổi".
- Bỏ qua: sai số (mặc định 0.01, đơn vị mm khi bản vẽ dùng mm), dời cả bản vẽ, text 全角/半角, khoảng trắng đầu/cuối trong text (mặc định bật), text hoa/thường, layer tắt/đóng băng, layer theo tên, đối tượng trùng khít, thuộc tính block theo tên, TEXT = MTEXT.
- TEXT = MTEXT: so chữ, cao chữ và tâm dòng chữ ước lượng (lệch tối đa 1,5 lần cao chữ); chỉ là gần đúng.
- Luôn bỏ qua: ngày lưu, biến hệ thống, thứ tự vẽ, handle; chiều vẽ của đoạn thẳng và polyline, điểm đầu của polyline kín.
- Cột "Đối tượng A/B" đếm đối tượng trong phạm vi đã chọn. Thư mục chỉ có .dwg thì nút Tùy chọn mở hộp thoại CAD; thư mục lẫn file text thì mở hộp thoại text.
- Chưa có: Bố cục in, định nghĩa layer, ảnh và XREF (không làm theo yêu cầu).

## Đã kiểm (bản sao file mẫu, BricsCAD V21, `test/auto/GroupQ.ps1`)
- Sửa trên bản cũ (dời 1 block, đổi 1 thuộc tính, xóa 1 block, thêm 1 chữ): ra đúng Sửa 2, thêm 1, xóa 1, ghép 64 handle.
- "Vẽ lại" **giả lập** (copy mọi đối tượng, xóa bản cũ, dời 100,50): ra Giống.
- Thư mục: Chỉ có ở A / B, Giống, Khác nhau; không sót tiến trình BricsCAD; 6 lượt đọc khoảng 12 giây.

## Chưa kiểm chứng
- Cặp cũ/mới thật; bản vẽ do tool vẽ lại thật (đối tượng tách/gộp, tên block khác kiểu).
- Cửa sổ chính thao tác thật (chọn file, kéo thả, nhấp đôi), tiếng Nhật, bản vẽ rất lớn, AutoCAD (đang dùng BricsCAD).
- Chưa có hộp thoại tiến độ/nút Hủy khi đọc bản vẽ; chỉ hiện ở thanh trạng thái.

- v1.73.5: cột Khối và Loại vẽ nhãn (CellPainting, `PaintBadge`): Sửa #0B5CAD/#D6E8FB, Thêm #1B7A4A/#D5F0E0, Xóa #C0182B/#FBDCE0, Di chuyển #8A6700/#FCEDB5; tone Tối pha với nền bảng.

- v1.73.12: TEXT canh Fit (72=5)/Aligned (72=3) vẽ giữa hai điểm 10 và 11; hệ số bề ngang 41 được áp. Mã \W trong MTEXT chưa xử lý; tỉ lệ cỡ chữ MS Gothic so với font CAD chưa chỉnh.

- v1.73.15: `DwgOptions.IgnoreBlockName`. Ghép block đổi tên: (1) cùng vị trí + cùng mã băm nội dung (`RenamedInPlace`), (2) cùng ký hiệu thiết bị, (3) cùng handle khi đã ở chế độ handle (block đổi tên không tính vào ngưỡng xác định chế độ). Block không ký hiệu vừa đổi tên vừa dời chỗ trên bản vẽ lại vẫn ra Xóa + Thêm. Mốc thời gian 14 chữ số và phần sau 2 ký tự đầu của block ẩn danh vẫn luôn bỏ qua.

- v1.73.17: `ComparePanel.ApplyColumnMode` dùng bốn cột nhóm khi mọi mục đều là bản vẽ (`CompareItem.Drawing`), ngược lại giữ Dòng A/B. Nhóm: Block (gồm khung tên); Chữ (TEXT, MTEXT, đường dẫn chú thích); Kích thước; Hình học (còn lại, gồm hatch và loại khác). Bấm tiêu đề cột sắp xếp theo tổng số chỗ khác.
