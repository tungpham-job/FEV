# Cài đặt, tone, ngôn ngữ, giao diện code

<!-- Chép nguyên văn từ CLAUDE.md cũ (bản sao lưu: docs/spec/_CLAUDE.md.bak). Không diễn đạt lại. -->

## Cài đặt (mockup `Settings1.dc.html`, nút `Cài đặt` ở màn hình chính)
- Lưu ở `%APPDATA%\VbaSync\settings.json` (`AppSettings`), hộp thoại `Setting` 860×600, tab dọc bên trái (mockup `Settings3.html` kiểu C), mở mặc định ở tab `Chung`: Tone màu (Sáng/Tối, icon), Ngôn ngữ (cờ Việt/Nhật), số bản backup giữ lại (1–50, mặc định 10), `Lịch sử file gần đây (tối đa)` (v7.15, `RecentKeep`, 1–50, mặc định 10, áp dụng cho mọi danh sách Gần đây; giảm số thì cắt mục cũ nhất khi mở lại hoặc khi thêm mục mới). Tab thứ hai: `Giao diện code` (v7.16, trước là `Màu code`; cột tab rộng 150px, hộp thoại 888×600). Nút `Cài đặt` ở màn hình chính là icon bánh răng.
- Tone Sáng/Tối (`Palette` chọn bảng màu lúc khởi động, mockup `Dark_*.html`): đổi tone hoặc ngôn ngữ thì sau khi Lưu, app hỏi và tự khởi động lại (truyền `/cad` để mở lại đúng chế độ). Tone Tối dùng bộ màu code riêng (`DarkStyles`, mặc định kiểu VS Code Dark); thanh tiêu đề và thanh cuộn tối nhờ DWM và `DarkMode_Explorer` (tùy phiên bản Windows, chưa kiểm chứng trên máy khác).
- Ngôn ngữ Nhật (`Core/Loc.vb`): mã nguồn vẫn viết tiếng Việt, chuỗi được dịch ở nơi hiển thị bằng `Loc.T` (bảng dịch trong `Loc.Load`, khóa là câu tiếng Việt, `{0}` là phần thay đổi; dịch từng dòng, rồi từng đoạn ` · `, rồi từng câu). `Loc.Apply(form)` dịch Label/CheckBox/nút/tiêu đề cột; nút, thẻ, ô chọn tự dịch khi vẽ. Chuỗi mới thêm vào code phải thêm vào bảng, chưa có thì hiện tiếng Việt. Font Nhật: Yu Gothic UI. Ngôn ngữ chốt lúc khởi động. Log và nội dung lỗi do Windows/Excel/BricsCAD trả về giữ nguyên. Bản dịch do Claude soạn, chưa được người Nhật kiểm tra.
- `Giao diện code`: màu chữ, màu nền, in đậm/nghiêng cho Văn bản thường, Từ khóa, Chú thích, Chuỗi, Số, Chỉ thị, và Nền khung code; font (mặc định Consolas) và cỡ chữ; khung xem trước. Màu nền các dòng khác biệt (sửa/thêm/xóa/đệm) cố định, không chỉnh.
- Cửa sổ Compare tô màu cú pháp VBA bằng `VbaHighlighter` (từng dòng, không giữ trạng thái). Cài đặt có hiệu lực ở cửa sổ Compare mở sau khi lưu.
- Chưa kiểm chứng: font tỉ lệ (không monospace) kết hợp in đậm/nghiêng có thể lệch bôi chọn, hiệu năng tô màu với file rất lớn.
- v1.28.0: `Loc.EntryNames` dịch nhãn cuối tên mục Excel ("· Giá trị/Định dạng/Đối tượng"); RoundButton không được `Loc.Apply` dịch, phải gọi `Loc.T` khi tạo nút. Nội dung dòng do XlsxReader sinh (Cột, Hàng, Ô gộp...) chưa dịch.
- v1.29.0: `Loc.TData` dịch nội dung dòng XlsxReader khi hiển thị (bảng tiền tố/từ khóa trong Loc.vb); thêm từ khóa mới vào XlsxReader thì thêm vào bảng này.
- Khôi phục mặc định (v1.64.0): ngoài cài đặt, còn xóa vị trí/kích thước đã nhớ của cửa sổ chính, Compare, Preview và bỏ phóng to; sau Lưu đặt lại luôn các cửa sổ đang mở (SettingsForm.ResetOpenWindows, cỡ trong DefaultClientSize). Chưa kiểm chứng trên cửa sổ đang mở bằng chuột thật.
- Khôi phục mặc định (v1.65.1): ngôn ngữ về Tiếng Nhật, tone về Sáng. Lần chạy đầu khi chưa có settings.json vẫn dùng Tiếng Việt (AppSettings.Language mặc định i); muốn đổi cả giá trị này cần quyết định riêng.
- Mặc định (v1.67.0): ngôn ngữ `ja`, tone Sáng; máy mới và Khôi phục mặc định cho cùng kết quả (`AppSettings.DefaultLanguage` / `DefaultTheme`). File settings.json đã có `vi` giữ nguyên.
- v1.73.0: tab Chung chia 3 nhóm Ứng dụng / Dữ liệu và log / Compare. AppSettings.SkipCompareWhenPreview (mặc định True) = checkbox "Bỏ qua hiện Form Compare khi có Preview".

- v1.73.1: `Loc.TWord` / `Loc.TWordSig` dịch phần mô tả của dòng DocxReader khi hiển thị (cửa sổ Compare, báo cáo, Preview), giữ nguyên chữ của tài liệu; thêm từ khóa mới vào DocxReader thì thêm vào đây.

- v1.73.3 (tab Chung): tên nhóm đậm màu Ink, nhãn hàng không đậm.

- v1.73.4 (tab Chung): tên nhóm 10.5pt đậm.

- v1.73.9: font giao diện lấy từ `Loc.FontName`; tooltip vẽ qua `TipFont.Apply` (tooltip hiện bằng `Show()` phải gán chữ vào `Tag`).

- v1.73.10: tab Giao diện code chia 2 nhóm bằng `AddGroup` (dùng chung với tab Chung); khung Xem trước cao 188.

## Tab Giới thiệu (v1.74.0)
- Tab cuối, căn giữa: icon 96 px, "VbaSync", Version, Build, hai nút "Mở hướng dẫn sử dụng" và "Check for Update" (cùng một kiểu, v1.75.1). Ba nút dưới cùng của cửa sổ giữ nguyên.
- "Check for Update" nay là nút trên tab này (trước là liên kết ở góc dưới bên trái); tiến độ (Checking..., Downloading %, Installing...) hiện trên chữ của nút. Hành vi cập nhật xem auto-update.md.
- Hướng dẫn: `src\VbaSync\Resources\Manual.html` (nhúng trong exe), ghi ra `Manual.html` trong thư mục dữ liệu rồi mở bằng trình duyệt mặc định. ảnh nằm trong biến `IMG` cuối file, thẻ `<img data-img="tên">`. Sửa tính năng đổi giao diện hoặc thao tác thì sửa cả hướng dẫn.

Hướng dẫn sử dụng: hai file nhúng Manual.html (vi) và Manual.ja.html (ja), chọn theo Loc.IsJa (ngôn ngữ lúc khởi động). Sửa nội dung thì sửa cả hai.
