# So sánh bản vẽ .dwg (tab Compare, giai đoạn 1, từ 1.68.0)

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

## Hiển thị
- Mỗi đối tượng một dòng trong cửa sổ so sánh hiện có; cặp đã ghép cùng thứ tự. Thanh trạng thái ghi số sửa/thêm/xóa và cách ghép.
- Cặp bằng nhau trong sai số ghi cùng một dòng. Các ô "Bỏ qua" của tab Compare không áp cho bản vẽ; nút Tùy chọn mờ khi chọn hai file .dwg.
- Cột "Đối tượng A/B" (cột số dòng) là số đối tượng.
- Bản vẽ chỉ bị dời cả khối (vẽ lại, cùng nội dung) được coi là Giống.

## Đã kiểm (bản sao file mẫu, BricsCAD V21, `test/auto/GroupQ.ps1`)
- Sửa trên bản cũ (dời 1 block, đổi 1 thuộc tính, xóa 1 block, thêm 1 chữ): ra đúng Sửa 2, thêm 1, xóa 1, ghép 64 handle.
- "Vẽ lại" **giả lập** (copy mọi đối tượng, xóa bản cũ, dời 100,50): ra Giống.
- Thư mục: Chỉ có ở A / B, Giống, Khác nhau; không sót tiến trình BricsCAD; 6 lượt đọc khoảng 12 giây.

## Chưa kiểm chứng
- Cặp cũ/mới thật; bản vẽ do tool vẽ lại thật (đối tượng tách/gộp, tên block khác kiểu).
- Cửa sổ chính thao tác thật (chọn file, kéo thả, nhấp đôi), tiếng Nhật, bản vẽ rất lớn, AutoCAD (đang dùng BricsCAD).
- Chưa có hộp thoại tiến độ/nút Hủy khi đọc bản vẽ; chỉ hiện ở thanh trạng thái.

## Giai đoạn sau
Preview có hình (A | B, Hợp nhất, Chỉ khác biệt), danh sách khác biệt theo đối tượng, Tùy chọn so sánh riêng cho CAD (mockup `test/samples/mockup_dwg/Compare_DWG_TheoApp.html`).
