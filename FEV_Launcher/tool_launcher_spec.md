# FURU Tool Launcher: mô tả ứng dụng

> Bản nháp v0.7, 2026-12-25.
> Ứng dụng riêng, không thuộc FEV システム. Khi bắt đầu code, chuyển file này sang repository riêng.
> Mục đánh dấu **[Giả định]** là do Claude đề xuất, chưa được xác nhận.

## 1. Mục đích

Ứng dụng Windows chạy nền, tập hợp các tool nội bộ (exe, bat, cmd, com, ps1, msi, msc, scr, hta, html, lnk, url) vào một cửa sổ mở bằng phím tắt.
Admin quản lý tool một lần, thay đổi được đưa đến máy của toàn bộ nhân viên.

## 2. Các quyết định đã chốt

| Hạng mục | Quyết định |
|---|---|
| Tên ứng dụng | FURU Tool Launcher |
| Công nghệ | C# WPF (.NET) |
| Vị trí tool trên máy cá nhân | `C:\tool\FURU_TOOLS\_SysApps`, chạy thẳng từ đây |
| Thư mục nguồn | `E:\FDIS\__realsync_FDIS\FURU_TOOLS\_SysApps`, chỉ admin của ứng dụng được ghi |
| Đưa file về máy | Cơ chế đồng bộ sẵn có, tự chạy khi mở máy. Chép cả thư mục con mới; file đã xóa ở nguồn cũng bị xóa trên máy nhân viên |
| Phát hành danh mục | File JSON nằm trong thư mục đồng bộ |
| Báo có bản mới | Mỗi khi mở cửa sổ, launcher so với thư mục nguồn và nhắc cập nhật |
| Thời điểm nhân viên nhận thay đổi | Khi bấm Check for Update hoặc Cập nhật, hoặc lần mở máy sau |
| Phạm vi quản lý của admin | Cả file tool và danh mục |
| Đăng nhập admin | Một mật khẩu chung |
| Quyền xem tab | Mọi người thấy tất cả các tab |
| Phạm vi giao diện | Admin đặt mặc định toàn công ty; mỗi người tự chỉnh được bản riêng |
| Icon | Khay hệ thống, góc dưới bên phải |
| Cửa sổ | Hiện ở góc phải, tự ẩn |
| Phím tắt mặc định | `Ctrl+Shift+Z`, mỗi người tự đổi được |
| Ngôn ngữ | Giao diện tiếng Việt; tên tool nhập được tiếng Việt và tiếng Nhật |
| Cài đặt | IT chạy `setup.bat` một lần trên mỗi máy, bằng Run as administrator (`uninstall.bat` cũng vậy); không có quyền thì báo và đóng |
| Chức năng thêm ở bản đầu | Tool yêu thích, tự cập nhật launcher |

## 3. Kiến trúc

```
Máy admin:      C:\tool\FURU_TOOLS\_SysApps
                   │  Launcher chép khi admin bấm Phát hành
                   ▼
Thư mục nguồn:  E:\FDIS\__realsync_FDIS\FURU_TOOLS\_SysApps
                   │  Launcher sao chép mirror khi người dùng cập nhật, hoặc FDIS-Update khi mở máy
                   ▼
Máy nhân viên:  C:\tool\FURU_TOOLS\_SysApps  →  Launcher đọc và hiển thị
```

- Đường dẫn nguồn là mục thiết lập trên máy admin, giá trị mặc định như trên.
- Thư mục ứng dụng chọn được trong tab Hệ thống (cần đăng nhập admin), mặc định `C:\tool\FURU_TOOLS\_SysApps`. Thiết lập này chỉ lưu trên từng máy và không phát hành, vì chính danh mục nằm trong thư mục đó. Thư mục không có `FuruToolLauncher\catalog.json` thì báo lỗi và giữ thư mục cũ.

- Launcher hiển thị và chạy tool từ thư mục cục bộ, nên vẫn dùng được khi mất mạng. Thư mục nguồn chỉ được đọc để kiểm tra có bản mới (mục 5.9).
- Launcher chỉ ghi vào thư mục nguồn khi admin phát hành.
- Launcher sao chép mirror từ thư mục nguồn về thư mục ứng dụng khi người dùng yêu cầu cập nhật (mục 5.9). Launcher không gọi FDIS-Update, vì chương trình đó đồng bộ cả nhiều thư mục khác.

### Cấu trúc thư mục [Giả định]

```
_SysApps\
├─ (các tool hiện có, giữ nguyên vị trí)
└─ FuruToolLauncher\
   ├─ catalog.json      tab, tool, giao diện, mật khẩu dạng băm
   ├─ icons\            icon tùy chọn của tool
   ├─ FuruToolLauncher.exe   launcher, do build_release.bat chép lên
```

Thiết lập cá nhân nằm ngoài thư mục đồng bộ để không bị ghi đè: `%AppData%\FuruToolLauncher\user.json`.

## 4. Phân quyền

| Thao tác | Nhân viên | Admin |
|---|:-:|:-:|
| Mở tool, xem mọi tab | ✓ | ✓ |
| Chọn tab mặc định khi mở | ✓ | ✓ |
| Đổi phím tắt | ✓ | ✓ |
| Ghim tool yêu thích, chia nhóm, thêm tool từ máy của mình | ✓ | ✓ |
| Đặt phím tắt riêng cho tool trong tab ★ (từ 1.22.0) | ✓ | ✓ (khi chưa đăng nhập) |
| Xuất và nhập thiết lập cá nhân (từ 1.22.0; ở trang Giới thiệu từ 1.22.2) | ✓ | ✓ |
| Chỉnh nhóm mặc định của tab ★ | | ✓ |
| Thêm, sửa, xóa, sắp xếp tool | | ✓ |
| Thêm, đổi tên, sắp xếp tab **[Giả định]** | | ✓ |
| Chỉnh giao diện của riêng mình | ✓ | ✓ |
| Đặt giao diện mặc định toàn công ty | | ✓ |
| Đổi mật khẩu admin | | ✓ |

Thiết lập lần đầu: khi thư mục nguồn đọc được mà chưa có mật khẩu ở nguồn, trên máy hay trong bản nháp, tab Giới thiệu cho tạo mật khẩu admin (ít nhất 8 ký tự). Danh mục đầu tiên có hai tab 設計 và 開発. Mật khẩu có hiệu lực từ lần phát hành đầu tiên.

Khi chưa đăng nhập admin, Launcher không hiện nút hay menu thêm, sửa, xóa, sắp xếp. Phần xử lý lưu và phát hành cũng kiểm tra lại trạng thái đăng nhập, không chỉ ẩn nút.

## 5. Chức năng

### 5.1 Chạy nền
- Luôn chạy cùng Windows, không có mục tắt trong launcher. `setup.bat` đặt shortcut trong thư mục Startup dùng chung của máy. Người dùng vẫn tắt được trong Task Manager.
- Mỗi người dùng chỉ có một tiến trình; mở lần hai thì hiện cửa sổ đang có.
- Bấm trái icon khay: hiện hoặc ẩn cửa sổ. Bấm phải: Mở, Thiết lập, Thoát; khi đang đăng nhập admin có thêm Đăng xuất.
- Windows 11 có thể giấu icon mới trong menu `^`; người dùng cần kéo icon ra ngoài nếu muốn luôn thấy.

### 5.2 Phím tắt
- Mặc định `Ctrl+Shift+Z` từ bản 1.21.0. Không có trong danh sách phím tắt của Windows, Excel (bản Windows) và BricsCAD V13, V19 (kiểm tra 2026-12-26). Một số ứng dụng khác dùng phím này để làm lại (redo). Bản 1.20.0 dùng `Win+Shift+Z`; máy chưa tự đổi phím sẽ chuyển sang phím mới khi cập nhật.
- Trước bản 1.20.0 mặc định là `Ctrl+Space`, trùng với Excel (chọn cả cột), VBA Editor và Visual Studio (gợi ý code). Thiết lập cũ đang là `Ctrl+Space` được chuyển một lần sang phím mới; ai muốn dùng tiếp thì chọn lại được.
- Phím tắt có hiệu lực toàn Windows, nên khi Launcher chạy, tổ hợp đã chọn không còn tác dụng trong ứng dụng khác.
- Đổi bằng cách nhấn tổ hợp phím trong ô thiết lập.
- Nếu trùng với phím tắt mà Windows hoặc ứng dụng khác đang chạy đã đăng ký, hoặc trùng với chức năng quen thuộc (ví dụ `Ctrl+C`, `Ctrl+F`, `Win+E`): dòng ghi chú dưới ô chuyển thành cảnh báo chữ đỏ và giữ phím cũ. Đổi được thì hiện "Đổi thành công" chữ xanh lá.
- Windows không cho biết phím tắt riêng bên trong từng ứng dụng (ví dụ lệnh tự đặt trong CAD), nên launcher không phát hiện được trường hợp này.

### 5.2.1 Phím tắt riêng của tool (từ 1.22.0)
- Mỗi người tự đặt phím tắt cho tool **đang có trong tab ★** của mình (tool cá nhân, tool công ty đã ghim, tool của nhóm mặc định). Nhấn phím ở bất kỳ đâu là mở tool, không cần hiện launcher.
- Phím luôn là `Ctrl+Alt` và một chữ cái hoặc chữ số (36 phím), chọn từ bảng phím. Phím đã dùng bị gạch ngang; bấm vào thì hiện lý do chữ đỏ: đang mở launcher, đang dùng cho tool khác, trùng chức năng quen thuộc (ví dụ `Ctrl+Alt+V` dán đặc biệt của Excel), hoặc Windows hay ứng dụng khác đang chạy đã đăng ký. Chọn được thì hiện chữ xanh lá.
- Từ 1.32.0, trong cửa sổ Thêm và Sửa tool bảng phím thu thành một dòng: phím đang đặt (hoặc "Không đặt"), nút **Đặt phím…** / **Đổi phím…** và **Xóa phím**. Chọn được một phím thì bảng tự đóng; bấm phím đã dùng thì bảng giữ mở và hiện lý do. Popup đặt phím từ menu chuột phải vẫn hiện bảng ngay.
- Đặt ở hai chỗ: cửa sổ **Thêm tool** / **Sửa tool** ở trang Cá nhân, hoặc bấm phải vào tool trong tab ★ chọn **Đặt phím tắt…** để mở popup đặt nhanh. Bấm phải ở các tab khác, trong kết quả tìm và trong danh sách gần đây không có mục này. Admin đang đăng nhập không đặt phím.
- Tab ★ hiện phím dưới tên tool, chữ nhỏ trong khung viền mảnh (ô thấp hơn 42 px thì không có khung). Trang Cá nhân ghi phím ở đầu dòng phụ của tool.
- Trang Cá nhân có nút **× Xóa phím tắt** (màu đen, trước **＋ Thêm tool**) để xóa phím của mọi tool, hỏi lại kèm danh sách trước khi xóa. Bỏ ghim hoặc xóa tool khỏi tab ★ thì phím của tool đó cũng bị bỏ.
- Phím mở launcher không được trùng với phím của tool. Lúc khởi động, phím bị ứng dụng khác chiếm thì báo ở khay hệ thống và ghi log.

### 5.3 Cửa sổ chính

```
┌────────────────────────────────┐
│ [★] [設計] [開発]         🔍 ⚙ │
├────────────────────────────────┤
│ [icon] Tool A   [icon] Tool B  │
│ [icon] Tool C   [icon] Tool D  │
│ < Gần đây                      │
└────────────────────────────────┘
```

- **Tools gần đây** (từ 1.22.0): dòng chữ `< Gần đây` (từ 1.22.5; trước đó `< Tools gần đây`) ở góc dưới bên trái, chỉ có ở tab ★ (các tab khác vẫn giữ chỗ để cửa sổ cao bằng nhau). Bấm vào thì cửa sổ rộng thêm về bên trái để hiện 10 tool mở gần nhất, mới nhất ở trên, kèm thời điểm mở (ví dụ "10 phút trước"); chiều cao giữ nguyên, nhiều dòng thì cuộn. Dòng chữ đổi thành `> Gần đây` (từ 1.22.4; trước đó `> Tools gần đây`), bấm lần nữa để thu lại. Bấm vào tool để mở; bấm phải có **Mở** và **Ghim vào yêu thích** (tool đã có trong tab ★ thì mục này bị làm mờ). Tool bị xóa khỏi danh mục thì không hiện. Mỗi lần mở launcher, danh sách thu lại. Từ 1.27.2 cửa sổ luôn chừa sẵn chỗ trong suốt cho danh sách ở bên trái (bấm xuyên qua được), nên mở hoặc thu không làm cửa sổ đổi kích thước; trước đó phần bên phải bị hụt một khung hình khi thu.
- **Tìm nhanh** (từ 1.22.0): bấm kính lúp, hoặc mở launcher rồi gõ luôn tên tool. Ô tìm thay chỗ hàng tab và tìm ở mọi tab, kết quả chia theo tab (tool cá nhân và tool chỉ có trong nhóm mặc định nằm ở nhóm ★ Yêu thích). Không phân biệt hoa thường, không cần gõ dấu tiếng Việt, kana nửa và đủ độ rộng như nhau; nhiều từ thì tên phải có đủ các từ. Phím mũi tên để chọn, Enter để mở, Esc để thoát ô tìm (Esc lần nữa để ẩn launcher). Từ 1.23.0: chữ khớp trong tên được tô cam, ô đang chọn có viền cam, hàng dưới cùng nhắc các phím; không có kết quả thì ghi "Không có tool nào khớp "…"" và "Thử gõ ít chữ hơn."
- **Tên và nền ô** (từ 1.23.0): tên dài tự thu chữ còn 82 % (không dưới 12 px) và xuống 2 dòng, rê chuột thì hiện tên đầy đủ; ô quá thấp thì giữ một dòng. Ô tool không có nền, chỉ hiện nền khi rê chuột; icon có bóng. Các tab nằm trong một rãnh chung, tab đang chọn là nút nổi có chữ đậm (từ 1.33.0; trước đó là gạch chân cam); nhiều tab thì xuống dòng trong cùng rãnh.
- **Tab ★ trống** (từ 1.23.0): hình ngôi sao, "Chưa có tool yêu thích" và "Mở một tab, bấm phải vào tool rồi chọn Ghim vào yêu thích." Từ 1.33.0 có thêm hai nút: **Xem tool ở …** mở tab đầu tiên có tool, **Thêm tool riêng…** mở hộp thêm tool ở trang Cá nhân.
- **Máy chưa có danh mục** (từ 1.33.0): "Máy này chưa có danh sách tool" và nút **Cập nhật** chạy cập nhật ngay, tiến trình hiện trên dải cập nhật. Lúc này không hiện dải báo bản mới. Trước đó chỉ có lời hướng dẫn vào Giới thiệu và đường dẫn `catalog.json`.

- Luôn hiện ở góc dưới bên phải của màn hình chính, kể cả khi máy có nhiều màn hình và đang làm việc ở màn hình khác.
- Tự ẩn khi mở tool, bấm ra ngoài hoặc nhấn `Esc`. Không tự ẩn khi đang mở màn hình thiết lập. Từ 1.29.2, bấm bánh răng trên launcher thì cửa sổ Thiết lập mở ở trang **Giới thiệu**, kể cả khi đang mở sẵn ở trang khác (trước đó là trang Cá nhân). Sửa, xóa tool từ menu chuột phải và mục Thiết lập ở khay không đổi.
- Ô tool nằm ngang: icon bên trái, tên bên phải. Tên dài thì cắt bằng `…`.
- Cửa sổ cao cố định theo số hàng đã chọn (mục 5.4), giống nhau ở mọi tab, kể cả tab ít tool hoặc trống. Nhiều tool hơn thì cuộn dọc.
- Giao diện tiếng Việt. Tên tool và tên tab nhập được tiếng Việt và tiếng Nhật, kể cả trộn lẫn; chữ Latin và tiếng Việt dùng Arial, tiếng Nhật dùng BIZ UDPGothic (dự phòng Meiryo UI, Yu Gothic UI), thống nhất ở mọi cửa sổ và menu. Rê chuột vào tool không hiện chú thích.

### 5.4 Quản lý Giao diện
Màn hình này mở được cho mọi người. Giá trị gốc của ứng dụng (từ 1.22.6): 2 cột, 5 hàng, ô 200 × 46 px, chữ 16 px, icon 36 px, nền `#1F2937`, bật hiệu ứng chuyển động (trước đó: 3 cột, ô cao 48, chữ 14, icon 28). Giá trị gốc dùng khi catalog.json chưa có mục `appearance` hoặc thiếu một trường, và là giá trị nút **Khôi phục giao diện mặc định** đưa về khi đăng nhập admin. Catalog đã phát hành kèm `appearance` thì máy nhân viên dùng giá trị trong catalog. Các mục chỉnh:
- Số cột: 1 đến 5 (trước 1.26.0: tối đa 4; launcher cũ nhận giao diện 5 cột thì hiện 4 cột). Màn hình không đủ rộng thì các ô thu hẹp lại, tên tool xuống dòng theo chiều rộng thật. Cửa sổ rộng tối thiểu 260 px để đủ chỗ cho tab và nút thiết lập **[Giả định]**.
- Số hàng: 5, 10, 15 hoặc 20; mặc định 5. Ở tab ★, tiêu đề nhóm cũng tính vào chiều cao này. Màn hình không đủ chỗ thì launcher cao hết mức có thể, phần còn lại cuộn dọc, và trang Giao diện ghi: "Màn hình này chỉ đủ chỗ cho N hàng (thay đổi chiều cao ô để tăng giảm số hàng)".
- Chiều rộng và chiều cao ô, tính bằng pixel; cửa sổ tự co giãn theo.
- Kích thước chữ trên launcher (tên tool và tên tab): thanh trượt, 11 đến 22 px **[Giả định]**.
- Kích thước icon: thanh trượt, 16 đến 80 px. Icon luôn vừa trong ô: kéo icon lớn hơn thì ô tự cao thêm, kéo ô thấp xuống thì icon tự nhỏ lại.
- Màu nền, chọn bằng một trong ba cách:
  - màu có sẵn trong danh sách;
  - màu tùy ý qua bảng chọn màu hoặc nhập mã `#RRGGBB`;
  - **Lấy màu trên màn hình**: nút chỉ có icon, tên nút hiện khi rê chuột. Bấm nút rồi bấm vào điểm bất kỳ trên màn hình, kể cả ngoài launcher và trên màn hình phụ; `Esc` để hủy.
- Nền launcher luôn đặc 100 % (từ 1.35.0). Thanh **Độ đậm của nền** (20 đến 100 %, mặc định 85 %) đã bỏ; giá trị `backgroundOpacity` còn trong `catalog.json` hoặc `user.json` cũ bị bỏ qua.
- Kích thước chọn nhanh (từ 1.23.0): **Gọn** (ô 180 × 40, chữ 14, icon 28), **Vừa** (200 × 46, 16, 36, là giá trị gốc), **Lớn** (248 × 60, 18, 46). Không đổi số cột, số hàng và màu.
- **Viền ô khi chỉnh kích thước** (từ 1.24.0): khi kéo một trong bốn thanh trượt kích thước hoặc bấm Gọn, Vừa, Lớn, launcher hiện viền nét đứt màu cam quanh ô có tool, viền mờ ở ô trống, và nhãn rộng × cao (theo thiết lập) ở ô đầu tiên. Giữ chuột thì viền còn hiện; thả ra khoảng 1 giây thì mất. Viền vẽ đè lên, không làm ô đổi kích thước. Không hiện khi chỉnh màu, số cột, số hàng, và không hiện khi dùng bình thường.
- Trang chia thành năm khung: Bố cục, Kích thước, Màu nền, Màu chữ (từ 1.28.0), Hiệu ứng.
- Độ đậm của nút: bỏ từ 1.25.0, cố định 100 %. Giá trị `buttonOpacity` còn trong `catalog.json` hoặc `user.json` cũ bị bỏ qua. Chữ và icon luôn đậm.
- **Màu chữ** (từ 1.28.0): áp dụng cho tên tool, tab, tên nhóm, phím tắt, kính lúp, bánh răng và dòng "Gần đây".
  - **Tự động** (mặc định): chọn trắng hoặc `#22282E`, màu nào dễ đọc trên màu nền.
  - Màu có sẵn: `#FFFFFF`, `#FFE9A8`, `#BFE3FF`, `#22282E`, `#0B2A5B`; hoặc màu tùy ý, như Màu nền. Chọn một màu thì tắt Tự động.
  - **Hiệu ứng chữ**: Không, Bóng (mặc định), Viền. Chữ sáng thì bóng, viền tối; chữ tối thì ngược lại.
  - Dòng báo dưới cùng cho biết chữ có dễ đọc trên màu nền hay không. Chỉ báo, không chặn.
  - Lưu ở `appearance`: `textColor` (`"auto"` hoặc `#RRGGBB`), `textEffect` (`"none"`, `"shadow"`, `"outline"`). Thiếu hoặc sai thì dùng mặc định của công ty, rồi đến Tự động và Bóng. Admin đặt được mặc định cho toàn công ty.
- Màu tùy ý nằm cùng hàng với các màu có sẵn (từ 1.28.0).
- **Hiệu ứng chuyển động**: nút gạt bật tắt, mặc định bật (xem 5.4.0).

Phạm vi áp dụng:
- Chưa đăng nhập admin: thay đổi chỉ áp dụng cho tài khoản Windows đang dùng, lưu ngay vào `user.json`.
- Đã đăng nhập admin: đang sửa giao diện mặc định của công ty, xem trước ngay trên máy admin và có hiệu lực sau khi phát hành.
- Người chưa tự chỉnh dùng giao diện mặc định. Người đã tự chỉnh giữ bản của mình khi admin đổi mặc định **[Giả định]**; nút **Khôi phục giao diện mặc định** xóa bản riêng. Từ 1.22.4 nút này nằm ở đáy trang Giao diện, ngoài vùng cuộn, cạnh dưới ngang nút Đăng nhập/Đăng xuất (trước đó tên là **Khôi phục mặc định** và nằm cuối nội dung trang).
- Riêng nút gạt hiệu ứng luôn chỉ áp dụng cho tài khoản Windows đang dùng, kể cả khi đăng nhập admin; lưu ngay vào `user.json` và không nằm trong bản nháp. **Khôi phục giao diện mặc định** bật lại hiệu ứng.

### 5.4.0 Hiệu ứng
**Chuyển động**

| Khi | Hiệu ứng | Thời lượng |
|---|---|---|
| Mở launcher | trượt lên 16 px từ phía khay, kèm hiện dần | trượt 150 ms, hiện dần 100 ms (từ 1.31.1, trước đó 250 và 167 ms) |
| Ẩn launcher | trượt xuống 16 px, kèm mờ dần | 100 ms (từ 1.31.1, trước đó 167 ms) |
| Chuyển tab | tool của tab mới trượt vào từ phía tab vừa bấm | 200 ms |
| Rê chuột vào ô tool | nền ô sáng lên và nở ra 104 %, mỗi bên không quá 4 px; icon nhấc lên 2 px, bóng đậm hơn (từ 1.29.3, trước đó icon cũng phóng 104 % nên nét vẽ bị mờ); chữ đứng yên (từ 1.28.4, trước đó cả ô nở nên chữ có bóng hoặc viền bị nhòe) | 120 ms |
| Bấm giữ ô tool | ô lún nhẹ còn 97 % (không theo nút gạt) | ngay |

Từ 1.31.1, khởi động xong thì launcher dựng sẵn cửa sổ (không hiện, không lấy focus) để lần mở đầu tiên đỡ chậm.

- Bấm tool thì tool mở ngay, không đợi launcher ẩn xong. Mở lại trong lúc đang ẩn thì launcher hiện lại ngay.
- Chỉ theo nút gạt trong trang Giao diện, không phụ thuộc cài đặt hiệu ứng của Windows (Settings > Accessibility > Visual effects).

**Nền launcher** (từ 1.35.0): đặc 100 %, không làm mờ và không chụp màn hình. Trước đó launcher tự chụp, làm mờ phần màn hình phía sau (nút gạt **Hiệu ứng mờ nền Acrylic**) và chụp lại mỗi giây khi đang hiện; đã bỏ để nhẹ máy. Mục `acrylic` trong `user.json` cũ được xóa ở lần lưu sau.

**Sửa tool khi ổ mạng chậm** (từ 1.35.1): cửa sổ Sửa tool đọc file hiện tại của tool ở luồng khác. Quá 0,2 giây thì cửa sổ hiện trước, ghi "Đang đọc file…"; quá 8 giây thì ghi "Ổ mạng không trả lời nên chưa đọc được file.". Hộp chọn file, thư mục chờ ổ mạng tối đa 1 giây.

### 5.4.0.1 Màu của Thiết lập theo màu nền Launcher (từ 1.31.0)

- Cửa sổ Thiết lập, mọi hộp thoại, thông báo "Đang mở…", menu chuột phải, chú thích và menu ở khay lấy màu từ màu nền đang chọn cho Launcher, đổi ngay khi đổi màu. Đang đăng nhập admin thì theo màu trong bản nháp. Chế độ sáng tối của Windows không còn ảnh hưởng (1.27.0 đến 1.30.0 theo Windows).
- Nền đậm 100 %; chữ tự chọn trắng hoặc `#22282E`, không bóng, không viền. Màu chữ và hiệu ứng chữ của Launcher không áp dụng.
- Nút màu cam giữ một màu `#A94F1D`; nền gần màu đó thì nút, ô đang chọn, công tắc và thanh trượt có viền để không chìm.
- Mọi dòng chữ đạt tương phản ít nhất 4,5 trên mọi màu nền; nền lưng chừng làm chữ khó đọc thì Thiết lập chỉnh nền đậm hoặc nhạt đi một chút. Màu báo đúng, nhắc, lỗi khó thấy trên nền đó thì dùng màu chữ.

### 5.4.1 Tab Giới thiệu
- Luôn hiện trong cửa sổ thiết lập, là tab cuối cùng.
- Bố cục từ 1.22.3: thông tin ứng dụng nằm giữa phần trống phía trên mục **Sao lưu thiết lập** (mục 5.6.0, ở cuối trang, không đặt trong khung), căn giữa theo chiều ngang: logo lớn, tên ứng dụng, `Version`, `Build`, rồi hai nút **Mở hướng dẫn sử dụng** và **Check for Update** cạnh nhau. Kết quả kiểm tra cập nhật hiện ngay dưới hai nút. (1.22.2: phiên bản ở đầu trang, đăng nhập ở giữa; trước đó: đăng nhập ở trên, phiên bản sát cạnh dưới.)
- **Đăng nhập admin** (từ 1.22.3): nút **Đăng nhập admin** (trước 1.33.0 là **Đăng nhập**) ở góc dưới bên trái cửa sổ Thiết lập, có ở mọi trang. Bấm vào thì hiện popup **Đăng nhập admin** có ô mật khẩu và hai nút **Xác nhận**, **Hủy** (Enter là Xác nhận, Esc là Hủy). Sai mật khẩu thì báo chữ đỏ trong popup và giữ popup. Thư mục nguồn chưa có danh mục thì popup thành **Tạo mật khẩu admin**, có thêm ô nhập lại. Không kết nối được thư mục nguồn thì popup ghi rõ đường dẫn; máy chưa có danh mục thì không có ô mật khẩu. Đăng nhập xong, nút đổi thành **Đăng xuất** ở cùng chỗ, cạnh dưới ngang với nút **Xuất…**. Đây là nơi duy nhất để đăng nhập; menu icon khay không có mục đăng nhập. Từ 1.29.0, đăng nhập xong thì nút **Đăng xuất** không giữ focus, để Enter không đăng xuất nhầm.
- **Mở hướng dẫn sử dụng** mở `C:\tool\FURU_TOOLS\_SysApps\FuruToolLauncher\Manual.html` (thư mục ứng dụng của máy này) bằng trình duyệt mặc định. File nằm trong folder `setup`; `build_release.bat` chép nó (từ 1.36.1 cả `setup.bat`) lên `_SysApps\FuruToolLauncher` ở thư mục nguồn, rồi Check for Update hoặc FDIS-Update đưa về từng máy. Máy chưa có file thì báo "Chưa có hướng dẫn sử dụng" kèm đường dẫn và nhắc bấm Check for Update.
- Nút **Check for Update**: so phiên bản launcher và danh sách tool với thư mục nguồn, không có gì mới thì hiện "Bạn đang dùng phiên bản mới nhất". Nút này so từng file, nên phát hiện cả file bị thiếu hoặc thừa trên máy. Có khác biệt thì hiện popup hỏi có cập nhật không, không liệt kê file: **Đồng ý** thì sao chép, xong rồi đóng và mở lại cửa sổ Thiết lập với thông báo "Bạn đã cập nhật lên phiên bản mới nhất"; **Hủy** thì đóng popup. Chạy xong mà máy vẫn chưa có bản mới thì báo rõ.
- **Thanh tiến trình** (từ 1.28.2): trong lúc Check for Update chạy, dưới hai nút có thanh mỏng rộng bằng hai nút, thay cho dòng kết quả. Lúc so với thư mục nguồn chưa biết có bao nhiêu file nên một đoạn thanh chạy qua lại, kèm "Đã so N file". Lúc chép, thanh chạy theo phần trăm: "Đang cập nhật 12/48 file", số phần trăm và tên file vừa xử lý (file chép và file xóa đều tính). Khi chuẩn bị mở launcher mới thì thanh lại chạy qua lại. Xong hoặc lỗi thì thanh ẩn, hiện dòng kết quả như trước. Không có nút Hủy, vì dừng giữa chừng thì danh mục và file trên máy có thể không khớp. Nút **Cập nhật** trên dải thông báo của launcher không có thanh này.
- Thông tin ứng dụng: tên ứng dụng, `Version` và `Build` (ngày build), ví dụ:

```
FURU Tool Launcher
Version 1.1.1
Build 2026/12/25
```

- `Version` và `Build` lấy từ thông tin nhúng trong file exe khi build, không ghi cố định trong giao diện. `Version` cũng là số dùng để so với launcher ở thư mục nguồn.

### 5.5 Mở tool
- Hỗ trợ `.exe`, `.bat`, `.cmd`, `.com`, `.ps1`, `.msi`, `.msc`, `.scr`, `.hta`, `.html` (`.htm`) và shortcut `.lnk`, `.url`. Từ 1.36.0 thêm file tài liệu `.xlsx`, `.xlsm`, `.xls`, `.xlsb`, `.docx`, `.doc`, `.pptx`, `.ppt`, `.pdf`, `.csv`, `.txt`, `.dwg`, `.dxf`, mở bằng phần mềm mặc định của máy; chưa chọn icon thì là ô màu ghi loại file.
- `.ps1` chạy bằng Windows PowerShell với `-ExecutionPolicy Bypass` cho riêng lần chạy đó, vì Windows mặc định mở `.ps1` bằng Notepad. Chính sách đặt bằng Group Policy vẫn được ưu tiên. Các loại khác mở như khi bấm đúp.
- `.url` mở địa chỉ web bằng trình duyệt mặc định; nếu trỏ đến file thì xử lý như `.lnk`.
- `.html` mở bằng trình duyệt mặc định của máy.
- Shortcut chạy đúng file đích, tham số (ví dụ `RealSync.exe -r`) và thư mục làm việc ghi trong shortcut. Launcher chỉ phát hành file shortcut, không chép file đích; máy nhân viên phải có file đích ở cùng đường dẫn (file đích ngoài ổ C thì xem 5.5.1). Thiếu file đích thì báo lỗi kèm đường dẫn.
- Thư mục làm việc là thư mục chứa tool, để tool dùng đường dẫn tương đối vẫn chạy đúng.
- Thư mục: bấm vào thì mở bằng Explorer. Thư mục có thể ở ổ `C:\`, ổ mạng (ví dụ `E:\`) hoặc `\\máy chủ`; launcher chỉ lưu đường dẫn, không chép nội dung. Ô không bị mờ khi thiếu thư mục, vì kiểm tra ổ mạng mất kết nối làm launcher hiện chậm; bấm vào mới báo lỗi.
- Không tìm thấy file (chưa đồng bộ xong): icon bị mờ, tên vẫn rõ, dưới tên ghi "Chưa có file trên máy" (tool cá nhân: "Không tìm thấy file"); bấm vào thì hiện hộp "Máy này chưa có (tên tool)" kèm nút **Cập nhật** (trước 1.34.0 là **Cập nhật ngay**). Từ 1.34.0 đường dẫn của file nằm trong **Chi tiết**, gập sẵn, có nút **Sao chép đường dẫn** để gửi cho người quản lý; hộp báo thiếu file của tool cá nhân cũng vậy.
- **Báo đang mở** (từ 1.23.0): launcher ẩn ngay khi bấm, nên tool chưa hiện cửa sổ sau 0,3 giây thì góc dưới bên phải màn hình chính hiện ô "Đang mở <tên tool>…". Ô tự ẩn khi có cửa sổ mới hiện lên trước, hoặc sau 5 giây; không nhận chuột, không lấy focus. Có cả khi mở bằng phím tắt riêng; không có khi đang mở Thiết lập, vì lúc đó launcher không ẩn.
- **Font và dấu tiếng Việt** (từ 1.28.1): mọi cửa sổ, kể cả ô "Đang mở…", dùng font chung Arial (chữ Nhật: BIZ UDPGothic, Meiryo UI, Yu Gothic UI). Tên tool, tab, nhóm và tool yêu thích được gộp chữ với dấu thành một ký tự (Unicode NFC) khi đọc và khi lưu, nên tên gõ bằng bộ gõ kiểu Unicode tổ hợp vẫn hiện đúng. (1.28.0: ô "Đang mở…" dùng font mặc định Yu Gothic UI, dấu rời trong "Tạo" hiện thành ô vuông.)

### 5.5.1 File ngoài ổ C (từ 1.36.0)
File ở ổ mạng, `\\máy chủ` hoặc ổ khác ổ `C:\` không được mở trực tiếp: launcher chép về thư mục temp rồi chạy bản sao.
- **Thư mục temp** nằm cạnh thư mục ứng dụng (`C:\tool\FURU_TOOLS\temp`), nên Check for Update và phát hành không đụng tới. Mỗi file hoặc thư mục gốc có một thư mục con `fl-<mã>`.
- **Chép gì**: tool riêng và file tài liệu chỉ chép một file. Chương trình của tool công ty chép cả thư mục chứa nó (gồm thư mục con) hoặc chỉ một file, admin chọn; không chọn thì cả thư mục. Gốc ổ đĩa và các thư mục chung không chép cả thư mục được.
- **Ghi đè**: bản sao sửa được. Lần mở sau chép lại những file khác bản gốc (dung lượng hoặc ngày sửa), nên phần đã sửa bị ghi đè; không có gì lưu ngược về ổ mạng. Bản sao đang mở mà cần thay thì báo "Hãy đóng file rồi mở lại".
- **Đang tải**: quá 0,3 giây thì góc dưới bên phải hiện ô có thanh tiến trình và nút **Hủy tải**.
- **Mất kết nối**: đã tải trọn lần trước thì hỏi **Mở bản cũ** kèm thời điểm tải; chưa thì báo lỗi.
- **Shortcut** trỏ đến file ngoài ổ C: chép file đích rồi chạy bản sao với tham số của shortcut. Trỏ đến thư mục hoặc địa chỉ web: mở như thường.
- **Dọn**: khi launcher khởi động, xóa thư mục `fl-<mã>` không tải và không sửa quá 7 ngày; thư mục khác không bị đụng.
- **Tool công ty**: chọn file ngoài ổ C thì admin chọn **Giữ ở ổ mạng** (mặc định; danh mục lưu đường dẫn đầy đủ, `remote: true`, không chép vào bộ tool) hoặc **Chép một bản** vào bộ tool như trước.
- **Giới hạn**: chương trình hay file `.bat` tự ghi sẵn đường dẫn ổ mạng để gọi file khác thì phần đó vẫn chạy từ ổ mạng. Launcher bản cũ hơn 1.36.0 không hiện tool loại mới hoặc tool giữ ở ổ mạng: cập nhật mọi máy trước khi phát hành các tool này.

### 5.6 Tool yêu thích
- Bấm phải vào ô để ghim hoặc bỏ ghim; tool đã ghim vào nhóm đầu tiên của tab ★.
- Trang **Cá nhân** trong Thiết lập có phần **Tool yêu thích** (trước 1.33.0 là **Giao diện yêu thích**), bố cục như trang Tools: cột trái là nhóm (thêm, sửa tên, xóa, đổi thứ tự), cột phải là tool của nhóm. Mọi nhân viên dùng được, lưu ngay.
- **Danh sách tool** (từ 1.32.0, ở trang Cá nhân và Tools): đổi thứ tự bằng kéo thả dòng (có tay kéo ở đầu dòng; dòng đích được gạch cam, kéo gần mép thì tự cuộn), thay cho nút ↑ ↓; không còn đổi thứ tự tool bằng bàn phím. **Sửa** và **Xóa** là nút biểu tượng, luôn hiện ở mọi dòng, rê chuột thì hiện chú thích. 
- **Danh sách nhóm và tab** ở cột trái (từ 1.33.0): cũng kéo thả để đổi thứ tự, không còn nút ↑ ↓. Dòng đang chọn có icon **Sửa** và **Xóa**; tay kéo hiện khi rê chuột hoặc đang chọn. Chưa xóa được thì icon Xóa mờ và chú thích nói lý do.
- **+ Thêm tool** thêm file (cùng các loại file ở 5.5) hoặc thư mục, ở ổ bất kỳ kể cả ổ mạng (trước 1.36.0 file phải ở ổ `C:\`). File ở ổ `C:\` và thư mục được mở tại chỗ; file ngoài ổ `C:\` theo 5.5.1. Không phát hành.
- Nút **＋ Thêm tool** ở góc dưới bên phải launcher (từ 1.36.0) mở ngay cửa sổ thêm tool riêng. Không hiện khi đang tìm, khi admin đăng nhập, hoặc máy chưa có danh mục.
- Icon của tool cá nhân chọn theo hai cách: file `.ico` hoặc `.png` (tối đa 1 MB), hoặc lấy từ file exe hay shortcut. Chưa chọn thì dùng icon mặc định (thư mục dùng icon thư mục).
- Tool công ty đã ghim chỉ đổi được nhóm và thứ tự; tên và icon do admin quản lý. Ô nhập không sửa được thì hiện nền xám, chữ xám.
- Tab ★ hiện nhóm mặc định (5.6.1) trước, rồi đến mọi nhóm cá nhân, mỗi nhóm cá nhân có tiêu đề. Nhóm trống không hiện; nếu chỉ có một nhóm cá nhân mà nhóm mặc định trống thì không hiện tiêu đề. Luôn còn ít nhất một nhóm cá nhân.
- Bấm phải vào tool cá nhân trên launcher để sửa hoặc xóa. Xóa chỉ gỡ khỏi yêu thích, không xóa file gốc.
- Tool công ty được lưu theo ID, nên đổi tên hoặc chuyển tab không làm mất ghim.
- Tool bị admin xóa thì tự biến mất khỏi tab ★.

### 5.6.0 Xuất, nhập thiết lập (từ 1.22.0)
- Từ 1.22.2, hai nút **Nhập…** và **Xuất…** nằm ở mục **Sao lưu thiết lập** cuối trang Giới thiệu, kèm ghi chú "Xuất/Nhập toàn bộ thiết lập ở trang Cá nhân và Giao diện". Trang Cá nhân (tiêu đề "Thiết lập Cá nhân") không còn hai nút này. Khi đang đăng nhập admin hai nút vẫn hiện, và chỉ xuất, nhập thiết lập riêng của tài khoản đang dùng; giao diện mặc định của công ty không nằm trong file.
- **Xuất…** lưu toàn bộ thiết lập ở trang Cá nhân và Giao diện vào một file `.json` (mặc định `FuruToolLauncher_<tên máy>_yyyyMMdd.json` trong Documents, ví dụ `FuruToolLauncher_F00328_20261226.json`, để biết thiết lập lấy từ máy nào; từ 1.22.1): tab mặc định, phím mở launcher, các nhóm và tool yêu thích kèm icon của tool cá nhân, phím tắt riêng, giao diện và hai hiệu ứng. Không có thư mục ứng dụng, thư mục nguồn và danh sách gần đây, vì các mục đó gắn với từng máy.
- **Nhập…** hỏi lại một lần, tóm tắt nội dung file và liệt kê tool cá nhân chưa có trên máy này (vẫn được nhập), rồi thay toàn bộ. Trước khi thay, thiết lập hiện tại được lưu thành `thiet-lap-truoc-khi-nhap.json` cạnh `user.json`; muốn quay lại thì nhập file đó. File không phải file thiết lập hoặc xuất từ launcher mới hơn thì báo lỗi và không đổi gì. Phím mở launcher trong file đang bị ứng dụng khác chiếm thì giữ phím cũ.

### 5.6.1 Nhóm mặc định của tab ★
- Nhóm chung toàn công ty, nằm trong `catalog.json`. Hiện ở đầu tab ★, không có tiêu đề. Không ai xóa hay đổi tên được nhóm, kể cả admin. Nhóm chưa có tool thì không hiện.
- Khi chưa đăng nhập admin: trang **Cá nhân** không hiện nhóm này, chỉ có các nhóm cá nhân. Bấm phải vào tool của nhóm trên launcher chỉ có **Mở**.
- Khi đăng nhập admin: trang **Cá nhân** chỉ hiện nhóm **Mặc định**, tab ★ của launcher cũng vậy. Các nhóm cá nhân bị ẩn, không bị thay đổi và hiện lại khi đăng xuất.
- **+ Thêm tool**: chọn trong danh sách tool công ty đã có, hoặc **Thêm file hoặc thư mục…**. File mới có thể chỉ thuộc nhóm mặc định (không hiện ở trang Tools và các tab), hoặc thuộc thêm một tab.
- Admin bấm phải vào tool trên launcher để thêm vào hoặc bỏ khỏi nhóm mặc định, thay cho mục ghim.
- Xóa tool công ty chỉ gỡ khỏi nhóm. Xóa tool chỉ thuộc nhóm mặc định là gỡ hẳn khỏi danh mục, hỏi xóa file như ở 5.7.
- Mọi thay đổi nằm trong bản nháp và có hiệu lực sau khi phát hành.
- Tool nhân viên đã ghim mà cũng có trong nhóm mặc định thì chỉ hiện ở nhóm mặc định. Admin gỡ ra thì tool hiện lại ở nhóm cá nhân.

### 5.7 Quản lý và phát hành
- Trang **Tools** trong cửa sổ Thiết lập gồm hai cột: cột trái là danh sách tab kèm số tool, nút **+ Thêm tab** và icon Sửa, Xóa ở dòng đang chọn, kéo thả để đổi thứ tự (từ 1.33.0); cột phải là các tool của tab đó. Nút **+ Thêm tool** ở góc trên chọn sẵn tab đang xem.
- Chỉ xóa được tab không còn tool. Tab ★ luôn có và không chỉnh ở đây.
- Thêm: chọn file hoặc cả thư mục tool, nhập tên, chọn tab và icon.
- **Sửa tool** (từ 1.29.0): trên mục File hoặc thư mục có khung **Đang dùng** gồm icon, tên, tab và đường dẫn đầy đủ của tool như đang lưu; khung giữ nguyên trong lúc sửa. File không có trên máy thì khung ghi rõ. Thêm tool không có khung này.
- **Thay file…** và **Chọn thư mục…** (từ 1.29.0) mở tại thư mục đang được chọn (chọn file thì chọn sẵn file đó); chọn lại rồi thì theo lựa chọn mới nhất.
- Khi cần chép, mặc định **Chỉ file này** (từ 1.29.0, trước đó mặc định chép cả thư mục chứa file). Tool cần file đi kèm thì admin chọn **Chép cả thư mục chứa file**.
- **Không cho trùng** (từ 1.30.0), báo ngay dưới ô và không cho lưu:
  - Tool riêng: file hoặc thư mục đã có ở một tool riêng khác (có nút mở tool đó để sửa), ở nhóm mặc định, hoặc ở tool công ty (có nút ghim tool công ty thay vì thêm mới); tên đã có ở tool riêng hoặc tool công ty. Chỉ cùng tên file với tool mặc định nhưng khác thư mục thì nhắc, vẫn lưu được.
  - Admin: tên đã có trong danh mục; đường dẫn đã có trong danh mục, hoặc chép riêng một file giống hệt (cùng tên, cùng nội dung) file của tool khác.
  - Tool đang trùng từ trước vẫn giữ, chỉ bị chặn khi sửa rồi lưu lại. Phím tắt, tên tab, tên nhóm trùng đã bị chặn từ trước.
- **Tool riêng đã có trong Mặc định** (từ 1.30.0): coi là trùng khi cùng đường dẫn, cùng tên file, hoặc cùng tên hiển thị. Ở tab ★ có dải nhắc "N tool riêng đã có ở Mặc định." với nút **Xem**, và ô tool riêng bị trùng có viền nét đứt, dòng "Đã có ở Mặc định". Hộp **Xem** liệt kê từng cặp và lý do, có **Đóng** (tạm ẩn dải, lần mở launcher sau nhắc lại; dấu trên ô vẫn còn) và **Bỏ ghim** (bỏ mọi tool trong danh sách, file trên máy không bị xóa; phím tắt riêng chuyển sang tool mặc định nếu tool đó chưa có phím). Đang đăng nhập admin thì không nhắc.
- **Chọn thư mục…** thêm một thư mục để nhân viên mở nhanh (mục 5.5). Chỉ phát hành đường dẫn, nên máy nhân viên phải mở được đúng đường dẫn đó, kể cả chữ ổ đĩa. Xóa tool loại này không bao giờ xóa thư mục thật.
- Sửa: tên, icon, tab, thứ tự, thay file mới, đổi qua lại giữa file và thư mục.
- Icon chọn theo một trong ba cách:
  1. Chọn trong danh sách có sẵn của launcher, qua popup **Chọn icon** (xem 5.7.1).
  2. Dùng file `.ico` hoặc `.png`, tối đa 1 MB **[Giả định]**. File được chép vào `FuruToolLauncher\icons`.
  3. Lấy icon từ file exe hoặc shortcut. Chỉ dùng được khi tool là `.exe`, `.scr`, `.lnk` hoặc `.url`; icon được trích ra và lưu vào `FuruToolLauncher\icons`.
- Khi thêm tool mới, mặc định là cách 3 với `.exe`, `.scr`, `.lnk`, `.url` có icon và cách 1 với các loại còn lại **[Giả định]**.
- Thay file của tool đang dùng cách 3 thì trích lại icon. Thay sang loại không phải `.exe`, `.scr`, `.lnk`, `.url` thì chuyển về cách 1.
- Chọn file đã có sẵn trong `_SysApps`: chỉ đăng ký vào danh mục, không chép lại.
- Không cho chép cả thư mục với ổ đĩa, Desktop, Downloads, Documents, thư mục Windows; chỉ chép được riêng file. Shortcut luôn chỉ chép riêng file.
- Xóa: gỡ khỏi danh mục, có ô chọn xóa cả file ở nguồn (file trên máy nhân viên bị xóa ở lần đồng bộ tiếp theo). Ô này được chọn sẵn với tool do launcher chép vào, bỏ chọn với tool có sẵn từ trước. Thư mục còn tool khác dùng thì chỉ xóa file của tool; file mà tool khác đang dùng thì không xóa.
- Trước khi xóa hoặc thay file, lưu bản sao vào `%LocalAppData%\FuruToolLauncher\archive` trên máy admin để khôi phục khi cần **[Giả định]**.
- Khi vào chế độ quản lý, đọc danh mục từ thư mục nguồn, vì bản trên máy admin chỉ mới bằng lần mở máy gần nhất.
- Thay đổi và file mới được giữ ở dạng nháp trong `%LocalAppData%\FuruToolLauncher\draft` cho đến khi bấm **Phát hành**. Không để nháp trong `C:\tool`, vì đồng bộ xóa mọi file không có ở nguồn.

Trình tự phát hành:
1. Kiểm tra kết nối và quyền ghi vào thư mục nguồn.
2. So sánh `revision`; nếu admin khác vừa phát hành thì dừng và yêu cầu tải lại.
3. Sao lưu `catalog.json` hiện tại.
4. Chép file từ nháp sang thư mục nguồn, bản cũ được lưu vào `archive`. **Chỉ chép file đã thay đổi, không chép đè cả thư mục**, để không ghi bản cũ lên thay đổi của admin khác.
5. Kiểm tra mọi tool đều có file ở nguồn, rồi ghi `catalog.json` mới vào nguồn, qua file tạm rồi đổi tên, để danh mục không trỏ đến file chưa có.
6. Sau khi danh mục mới đã ghi thành công, xóa ở nguồn các file của tool bị gỡ.
7. Chép file mới và danh mục vào `C:\tool\FURU_TOOLS\_SysApps` của máy admin.

Lỗi trước khi ghi danh mục thì dừng, báo lỗi và giữ nháp để phát hành lại. Lỗi ở bước 6 và 7 chỉ là cảnh báo vì danh mục đã phát hành. Trong lúc phát hành, file `FuruToolLauncher\publish.lock` ngăn admin khác phát hành cùng lúc.

### 5.7.1 Popup Chọn icon
- Bố cục ba phần: nhóm icon bên trái; danh sách icon và ô tìm theo tên ở giữa; xem trước và màu nền bên phải.
- 202 icon, chia 5 nhóm: Điện, thiết kế (44); Tài liệu (33); Dữ liệu (36); Hệ thống (38); Chung (51). Danh sách chuẩn nằm trong biến `LIB` của `mockup/index.html`.
- Ô tìm không phân biệt chữ hoa, chữ thường và dấu tiếng Việt.
- Màu nền: 16 màu có sẵn, màu tùy ý (bảng chọn màu hoặc mã `#RRGGBB`), hoặc lấy màu trên màn hình.
- Ký hiệu mặc định màu trắng, tự đổi sang đen khi nền sáng **[Giả định]**.
- Chỉ áp dụng khi bấm **Chọn**; **Hủy** hoặc `Esc` giữ icon cũ và không đóng form Thêm/Sửa tool.
- Phần lớn icon lấy từ font có sẵn của Windows (Segoe Fluent Icons, dự phòng Segoe MDL2 Assets), không đóng gói font theo ứng dụng. Icon ngành điện và một số icon khác là hình vẽ riêng của ứng dụng.

### 5.8 Nạp danh mục
- Đọc khi khởi động và theo dõi thay đổi của `catalog.json`, vì launcher có thể khởi động trước khi đồng bộ xong, hoặc đang chạy khi file được chép về.
- File lỗi hoặc đang ghi dở: dùng bản hợp lệ gần nhất.

### 5.9 Kiểm tra và báo bản mới
- Chạy mỗi khi cửa sổ launcher được mở. Cửa sổ hiện ngay, việc kiểm tra chạy ngầm.
- Đọc hai file trong `FuruToolLauncher` của thư mục nguồn `E:\FDIS\__realsync_FDIS\FURU_TOOLS\_SysApps`:
  - `FuruToolLauncher.exe`: so phiên bản với launcher đang chạy. Launcher chạy ở nơi khác, ví dụ từ thư mục build, thì chỉ so danh mục.
  - `catalog.json`: so `revision` với bản trong `C:\tool`. File trên máy bị mất hoặc hỏng thì cũng tính là có bản mới, dù launcher vẫn chạy được bằng bản dự phòng.
- Có bản mới: hiện dải thông báo trong cửa sổ (phần tool vẫn đủ số hàng đã chọn, cửa sổ cao thêm), ghi "Có bản cập nhật mới.", nhắc "Đóng các phần mềm đang chạy từ Launcher." (từ 1.29.1; trước đó "Hãy đóng tool trước." dễ hiểu nhầm là đóng Launcher) và có nút **Cập nhật**. Từ 1.23.0 dải nằm gọn một dòng, cùng tông màu với launcher, có chấm cam. Từ 1.25.0 nút **Cập nhật** màu cam có viền theo màu chữ, để không chìm khi nền launcher cũng màu cam hoặc đỏ.
- **Tiến trình trên dải** (từ 1.28.3): bấm **Cập nhật** (ở dải hoặc ở hộp báo thiếu file) thì nút ẩn đi và dải thành hai dòng: dòng trên ghi việc đang làm, dòng dưới là thanh rộng hết dải. Lúc so với nguồn: "Đang kiểm tra thư mục nguồn…", thanh chạy qua lại, "Đóng các phần mềm đang chạy từ Launcher." và "Đã so N file". Lúc chép: "Đang cập nhật 12/48 file", thanh theo phần trăm, tên file và số phần trăm. Lúc chuẩn bị launcher mới: "Đang chuẩn bị mở launcher bản mới…". Dải cao thêm trong lúc chạy nên các ô tool bị đẩy xuống; phần tool vẫn đủ số hàng. Launcher ẩn đi thì việc cập nhật vẫn chạy, mở lại là thấy tiến trình hiện tại; cập nhật chạy từ trang Giới thiệu cũng hiện trên dải. Xong: dải ghi "Đã cập nhật xong." khoảng 3 giây rồi theo trạng thái mới. Lỗi: dải giữ câu đầu của lỗi bằng màu cảnh báo, nút thành **Thử lại**; hộp báo lỗi đầy đủ vẫn hiện như trước. Thanh dùng màu nhấn và màu chữ của launcher. Không có nút Hủy.
- Không bắt buộc cập nhật: người dùng vẫn mở tool được. Dải thông báo hiện lại ở mỗi lần mở cho đến khi cập nhật xong **[Giả định]**.
- Không đọc được `E:\` trong 3 giây **[Giả định]**: bỏ qua, không báo lỗi, launcher vẫn dùng bình thường.
- Icon nằm ở ổ mạng được đọc ngầm: tạm hiện icon mặc định, đọc xong mới thay, nên mất kết nối không làm cửa sổ hiện chậm.
- Cập nhật là **sao chép mirror** từ thư mục nguồn về thư mục ứng dụng, hai thư mục chọn ở trang Hệ thống. File và thư mục không có ở nguồn thì bị xóa trên máy này, kể cả file người dùng tự để vào đó.
- Thứ tự: chép file, chép `catalog.json`, xóa, rồi thay launcher. Có file chưa chép được (tool đang mở) thì giữ danh mục cũ, không xóa gì và nêu tên file.
- Nguồn bị mất `catalog.json`: admin đăng nhập trên máy còn giữ danh mục rồi phát hành lại, không cần sửa gì trước.
- Từ chối đồng bộ, không thay đổi gì, khi: không kết nối được hoặc không đọc hết thư mục nguồn; nguồn chưa có `catalog.json`; hai thư mục trùng hoặc lồng nhau; thư mục đích có file nhưng không phải thư mục tool; admin đang phát hành.
- Không đi theo liên kết thư mục trên máy này, và không xóa file exe của launcher đang chạy khi nguồn không có file đó.
- FDIS-Update (`C:\tool\realsync_FDIS\RealSync.exe -r`) vẫn tự chạy khi khởi động máy và đồng bộ cả thư mục này, độc lập với launcher.
- Bản launcher mới đã có trên máy này thì dải thông báo không hiện nữa; bấm **Check for Update** sẽ hỏi để dùng ngay.
- Cập nhật lỗi hoặc dừng giữa chừng: dải thông báo vẫn còn vì phiên bản trên máy chưa đổi.

### 5.10 Tự cập nhật launcher
Launcher nằm trong `_SysApps\FuruToolLauncher` nên file exe được chép cùng các tool. Windows không cho ghi đè exe đang chạy nên launcher đổi tên file cũ thành `.old~`, đặt file mới vào, mở bản mới rồi thoát; bản mới xóa file cũ. Phần mềm diệt virus có thể chặn file vừa chép trong vài giây nên việc mở được thử lại trong khoảng 10 giây.

- Đang mở hộp thoại khác thì chưa mở lại và báo ở trang Giới thiệu.
- Nếu admin đang sửa dở, bản nháp vẫn được giữ, nhưng phải đăng nhập lại.

Phát hành launcher mới:
1. Tăng `Version` trong `FuruToolLauncher.csproj` (chỉ số lớn hơn mới được báo là bản mới).
2. Chạy `build_release.bat` để tạo file exe và chép lên thư mục nguồn.

## 6. Dữ liệu

### catalog.json

```json
{
  "schemaVersion": 1,
  "revision": 12,
  "publishedAt": "2026-12-25T10:00:00+09:00",
  "publishedBy": "PC名\\ユーザー名",
  "appearance": {
    "columns": 2,
    "rows": 5,
    "tileWidth": 200,
    "tileHeight": 46,
    "backgroundColor": "#1F2937",
    "backgroundOpacity": 0.85,
    "textColor": "auto",
    "textEffect": "shadow",
    "fontSize": 16,
    "iconSize": 36
  },
  "admin": { "algorithm": "PBKDF2-SHA256", "iterations": 600000, "salt": "...", "hash": "..." },
  "tabs": [
    { "id": "design", "name": "設計", "order": 1 },
    { "id": "dev", "name": "開発", "order": 2 }
  ],
  "tools": [
    {
      "id": "GUID",
      "name": "サンプルツール",
      "tabId": "design",
      "path": "SampleTool\\Sample.exe",
      "managed": true,
      "iconSource": "exe",
      "icon": "GUID.png",
      "order": 1
    }
  ],
  "defaultGroup": ["GUID của tool"]
}
```

Các file JSON lưu bằng UTF-8 để giữ đúng tiếng Việt và tiếng Nhật.

`path` là đường dẫn tương đối so với `_SysApps`. Launcher từ chối đường dẫn trỏ ra ngoài thư mục này. Riêng tool có `"isFolder": true` thì `path` là đường dẫn đầy đủ của một thư mục, ví dụ `E:\\図面`; launcher trước 1.18.0 bỏ qua các tool đó.

### user.json

```json
{ "format": 2, "defaultTabId": "design", "hotkey": "Ctrl+Alt+L", "appearance": null,
  "favoriteGroups": [
    { "name": "Chung", "tools": [
      { "id": "GUID của tool công ty" },
      { "id": "GUID", "name": "Máy tính", "path": "C:\\Windows\\System32\\calc.exe", "iconSource": "exe", "icon": "xxx.png" } ] } ] }
```

Tool cá nhân là thư mục có thêm `"isFolder": true`.

Từ 1.22.0 có thêm `"toolHotkeys": { "ID tool": "Ctrl+Alt+D" }` (phím tắt riêng, mục 5.2.1; phím sai hoặc trùng bị bỏ qua và ghi log) và `"recent": [ { "id": "ID tool", "at": "thời điểm mở" } ]` (tối đa 10, mới nhất trước). Hai mục này chỉ được ghi khi có nội dung. File xuất ở mục 5.6.0 có dạng `{ "type": "FuruToolLauncher.settings", "version": 1, "app": "1.22.0", "settings": { …các mục ở trang Cá nhân và Giao diện… }, "icons": { "tên file": "nội dung base64" } }`.

`appearance` là `null` khi dùng mặc định của công ty; khi tự chỉnh thì có cùng cấu trúc với `appearance` trong `catalog.json`.

Icon của tool cá nhân nằm trong `%AppData%\FuruToolLauncher\icons`. Danh sách `favorites` của bản trước 1.8.0 được chuyển vào nhóm Chung.

`defaultGroup` là ID các tool của nhóm mặc định, theo thứ tự hiện. Tool chỉ thuộc nhóm này có `tabId` là `$favorites`; launcher trước 1.10.0 bỏ qua các tool đó.

`managed` là `true` với tool do launcher chép vào nguồn.

`iconSource` là `builtin`, `file` hoặc `exe`. Với `builtin`, `icon` là mã icon có sẵn và có thêm `iconColor` (màu nền, ví dụ `#2F6D8C`); với hai loại còn lại, `icon` là tên file trong `FuruToolLauncher\icons`.

## 7. Bảo mật

- Mật khẩu chung chỉ khóa màn hình quản lý. **Lớp bảo vệ thật là quyền ghi trên thư mục nguồn LAN**: nhân viên đã bị chặn ghi, chỉ máy tính của admin sửa được.
- Nếu nhân viên cũng ghi được vào thư mục nguồn, họ có thể sửa tool hoặc danh mục mà không cần mật khẩu.
- Không lưu mật khẩu dạng chữ. Đổi mật khẩu khi có admin nghỉ việc.
- Vì dùng chung mật khẩu, `publishedBy` ghi tài khoản Windows để biết ai đã phát hành.

## 8. Cài đặt

- Tên phát hành trong thông tin file exe: `FurukawaDenki(FEV)`, khai báo ở `Company` trong `FuruToolLauncher.csproj`.
- Folder `setup` gồm `setup.bat`, `uninstall.bat`, `FuruToolLauncher.exe` gộp một file, `catalog.json`, `Manual.html` (hướng dẫn sử dụng, từ 1.22.3) và bộ cài .NET 11 Desktop Runtime. `setup.bat` cài .NET 11 nếu thiếu, chép exe và `catalog.json` vào `C:\tool\FURU_TOOLS\_SysApps\FuruToolLauncher` (danh mục trên máy mới hơn thì giữ nguyên; phải có cùng file ở thư mục nguồn, nếu không FDIS-Update khi mở máy sẽ xóa), tạo shortcut trong Start Menu và Startup dùng chung của máy và trên Desktop của tài khoản đang đăng nhập, mở launcher bằng quyền của tài khoản đó, rồi hiện hộp thông báo thành công hoặc thất bại kèm lý do. Chạy `build_release.bat` để tạo exe này trong folder `setup` cùng `catalog.json`, rồi chép cả hai cùng `Manual.html` lên `_SysApps\FuruToolLauncher` ở thư mục nguồn (`Manual.html` luôn được ghi đè bằng bản trong `setup`; thiếu file này thì build báo lỗi). `setup.bat` cũng chép `Manual.html` về máy nếu có. `catalog.json` đã có ở nguồn thì không bị ghi đè; bản trong `setup` lấy lần lượt từ nguồn, từ máy này, từ bản dự phòng của launcher, không có thì tạo danh mục trống. Các bản sau được cập nhật bằng Check for Update (mục 5.10).
- `uninstall.bat` hỏi lại, đóng launcher, xóa shortcut trong Start Menu, Startup và trên Desktop của mọi tài khoản, rồi xóa file exe, `catalog.json`, `Manual.html` và icon của launcher. Giữ lại: các tool khác trong `_SysApps`, .NET 11, thiết lập cá nhân, bản nháp và bản sao lưu của admin. FDIS-Update có thể chép lại các file của launcher khi mở máy, nhưng không có shortcut nên launcher không tự chạy.
- Cài và gỡ cần quyền quản trị; cập nhật thì không, vì nhân viên ghi được vào `C:\tool`. Trên máy nhiều người dùng chung, ai cũng thay được file mà người khác sẽ chạy; cần IT đánh giá.
- File exe chưa có chữ ký số nên phần mềm diệt virus có thể chặn. Ngày 2026-12-25, ウイルスバスター クラウド đã chặn bộ cài kiểu cũ (Inno Setup, bỏ từ 1.19.0).

## 9. Ngoài phạm vi bản đầu

Mô tả khi rê chuột, giới hạn tab theo bộ phận, thống kê sử dụng, tài khoản admin riêng.

## 10. Thứ tự triển khai

1. **Khung chạy nền**: icon khay, phím tắt, cửa sổ góc phải tự ẩn.
2. **Hiển thị và mở tool**: đọc `catalog.json` viết tay, tab, ô tool, mở exe/bat/hta.
3. **Thiết lập cá nhân**: tab mặc định, phím tắt, tool yêu thích.
4. **Quản trị**: đăng nhập, quản lý tool và tab, giao diện, phát hành.
5. **Cài đặt và cập nhật**: báo bản mới, sao chép từ thư mục nguồn, tự cập nhật launcher.
6. **Chạy thử** trên vài máy 設計 và 開発 trước khi cài toàn công ty.

## 11. Tiêu chí nghiệm thu

- [ ] Sau khi đăng nhập Windows, icon xuất hiện và phím tắt mở được cửa sổ.
- [ ] Mở được các loại exe, bat, cmd, com, ps1, msi, msc, scr, hta, html, lnk, url từ `_SysApps`, kể cả khi mất mạng.
- [ ] Không đăng nhập thì không vào được phần quản lý tool, tab, hệ thống; chỉ chỉnh được giao diện của riêng mình.
- [ ] Admin đổi giao diện mặc định: người chưa tự chỉnh nhận giao diện mới, người đã tự chỉnh không bị thay đổi.
- [ ] Lấy đúng màu tại điểm bấm, kể cả trên màn hình phụ và khi Windows phóng to 125 % hoặc 150 %.
- [ ] Icon hiển thị đúng với cả ba cách chọn.
- [ ] Admin phát hành thêm, sửa, xóa; máy khác nhận đúng sau khi bấm Check for Update hoặc khởi động lại.
- [ ] Khi nguồn có bản mới, mở launcher thì thấy dải thông báo; cập nhật xong thì dải biến mất.
- [ ] Khi không truy cập được `E:\`, launcher mở ngay, không treo và không báo lỗi.
- [ ] Tool bị xóa biến mất cả khỏi danh mục và ổ đĩa của máy nhân viên.
- [ ] Nháp chưa phát hành vẫn còn sau khi máy admin khởi động lại và đồng bộ.
- [ ] Tên tool tiếng Việt và tiếng Nhật nhập, lưu và hiển thị đúng.
- [ ] Hai admin phát hành cùng lúc không ghi đè lẫn nhau.
- [ ] Phím tắt, tab mặc định và tool yêu thích còn nguyên sau khi đồng bộ và cập nhật.
- [ ] Khởi động lại máy và đăng nhập, launcher tự chạy dù không mở tay.
- [ ] Launcher tự cập nhật bằng tài khoản không có quyền quản trị.

## 12. Cần xác nhận trước khi triển khai

| # | Câu hỏi | Ảnh hưởng |
|---|---|---|
| 1 | `E:` là ổ mạng hay ổ gắn trực tiếp trên một máy? Mọi máy admin có thấy cùng đường dẫn này không? | Admin chỉ phát hành được từ máy truy cập được `E:` |
| 2 | Mọi máy nhân viên có đọc được thư mục nguồn trên `E:\` không? | Báo bản mới (mục 5.9) |
| 3 | Phần mềm diệt virus trên máy nhân viên có chấp nhận launcher không? Cần ký số file exe, hoặc IT đăng ký ngoại lệ | Cài đặt, tự cập nhật |
| 4 | Các mục **[Giả định]** còn lại có đúng ý không? | Cấu trúc và cách lưu trữ |
