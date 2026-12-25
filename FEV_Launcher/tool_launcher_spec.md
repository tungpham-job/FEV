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
| Thời điểm nhân viên nhận thay đổi | Khi bấm Check for Update hoặc Cập nhật ngay, hoặc lần mở máy sau |
| Phạm vi quản lý của admin | Cả file tool và danh mục |
| Đăng nhập admin | Một mật khẩu chung |
| Quyền xem tab | Mọi người thấy tất cả các tab |
| Phạm vi giao diện | Admin đặt mặc định toàn công ty; mỗi người tự chỉnh được bản riêng |
| Icon | Khay hệ thống, góc dưới bên phải |
| Cửa sổ | Hiện ở góc phải, tự ẩn |
| Phím tắt mặc định | `Ctrl+Space`, mỗi người tự đổi được |
| Ngôn ngữ | Giao diện tiếng Việt; tên tool nhập được tiếng Việt và tiếng Nhật |
| Cài đặt | IT cài trong tài khoản Windows của từng nhân viên |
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
   └─ update\           version.json và bộ cài launcher mới (nếu dùng bộ cài)
```

Thiết lập cá nhân nằm ngoài thư mục đồng bộ để không bị ghi đè: `%AppData%\FuruToolLauncher\user.json`.

## 4. Phân quyền

| Thao tác | Nhân viên | Admin |
|---|:-:|:-:|
| Mở tool, xem mọi tab | ✓ | ✓ |
| Chọn tab mặc định khi mở | ✓ | ✓ |
| Đổi phím tắt | ✓ | ✓ |
| Ghim tool yêu thích, chia nhóm, thêm tool từ máy của mình | ✓ | ✓ |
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
- Luôn chạy cùng Windows, không có mục tắt trong launcher. Bộ cài đăng ký trong danh sách khởi động của tài khoản Windows đó (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`); mỗi lần chạy, launcher ghi lại nếu mục này bị mất hoặc sai đường dẫn. Launcher không bật lại nếu người dùng tắt trong Task Manager.
- Mỗi người dùng chỉ có một tiến trình; mở lần hai thì hiện cửa sổ đang có.
- Bấm trái icon khay: hiện hoặc ẩn cửa sổ. Bấm phải: Mở, Thiết lập, Thoát; khi đang đăng nhập admin có thêm Đăng xuất.
- Windows 11 có thể giấu icon mới trong menu `^`; người dùng cần kéo icon ra ngoài nếu muốn luôn thấy.

### 5.2 Phím tắt
- Mặc định `Ctrl+Space`.
- Phím tắt có hiệu lực toàn Windows, nên khi Launcher chạy, `Ctrl+Space` không còn tác dụng trong ứng dụng khác: Excel (chọn cả cột), VBA Editor và Visual Studio (gợi ý code), bộ gõ có gán phím này. Ai cần các chức năng đó thì đổi phím tắt của Launcher.
- Đổi bằng cách nhấn tổ hợp phím trong ô thiết lập.
- Nếu trùng với phím tắt mà Windows hoặc ứng dụng khác đang chạy đã đăng ký, hoặc trùng với chức năng quen thuộc (ví dụ `Ctrl+C`, `Ctrl+F`, `Win+E`): dòng ghi chú dưới ô chuyển thành cảnh báo chữ đỏ và giữ phím cũ. Đổi được thì hiện "Đổi thành công" chữ xanh lá.
- Windows không cho biết phím tắt riêng bên trong từng ứng dụng (ví dụ lệnh tự đặt trong CAD), nên launcher không phát hiện được trường hợp này.

### 5.3 Cửa sổ chính

```
┌────────────────────────────────┐
│ [★] [設計] [開発]            ⚙ │
├────────────────────────────────┤
│ [icon] Tool A   [icon] Tool B  │
│ [icon] Tool C   [icon] Tool D  │
└────────────────────────────────┘
```

- Luôn hiện ở góc dưới bên phải của màn hình chính, kể cả khi máy có nhiều màn hình và đang làm việc ở màn hình khác.
- Tự ẩn khi mở tool, bấm ra ngoài hoặc nhấn `Esc`. Không tự ẩn khi đang mở màn hình thiết lập.
- Ô tool nằm ngang: icon bên trái, tên bên phải. Tên dài thì cắt bằng `…`.
- Cửa sổ cao cố định theo số hàng đã chọn (mục 5.4), giống nhau ở mọi tab, kể cả tab ít tool hoặc trống. Nhiều tool hơn thì cuộn dọc.
- Giao diện tiếng Việt. Tên tool và tên tab nhập được tiếng Việt và tiếng Nhật, kể cả trộn lẫn; chữ Latin và tiếng Việt dùng Arial, tiếng Nhật dùng BIZ UDPGothic (dự phòng Meiryo UI, Yu Gothic UI), thống nhất ở mọi cửa sổ và menu. Rê chuột vào tool không hiện chú thích.

### 5.4 Quản lý Giao diện
Màn hình này mở được cho mọi người. Các mục chỉnh:
- Số cột: 1, 2, 3 hoặc 4. Cửa sổ rộng tối thiểu 260 px để đủ chỗ cho tab và nút thiết lập **[Giả định]**.
- Số hàng: 5, 10, 15 hoặc 20; mặc định 5. Ở tab ★, tiêu đề nhóm cũng tính vào chiều cao này. Màn hình không đủ chỗ thì launcher cao hết mức có thể, phần còn lại cuộn dọc, và trang Giao diện ghi: "Màn hình này chỉ đủ chỗ cho N hàng (thay đổi chiều cao ô để tăng giảm số hàng)".
- Chiều rộng và chiều cao ô, tính bằng pixel; cửa sổ tự co giãn theo.
- Kích thước chữ trên launcher (tên tool và tên tab): thanh trượt, 11 đến 22 px **[Giả định]**.
- Kích thước icon: thanh trượt, 16 đến 80 px, mặc định 28. Icon luôn vừa trong ô: kéo icon lớn hơn thì ô tự cao thêm, kéo ô thấp xuống thì icon tự nhỏ lại.
- Màu nền, chọn bằng một trong ba cách:
  - màu có sẵn trong danh sách;
  - màu tùy ý qua bảng chọn màu hoặc nhập mã `#RRGGBB`;
  - **Lấy màu trên màn hình**: nút chỉ có icon, tên nút hiện khi rê chuột. Bấm nút rồi bấm vào điểm bất kỳ trên màn hình, kể cả ngoài launcher và trên màn hình phụ; `Esc` để hủy.
- Độ đậm của nền: thanh trượt, 20 đến 100 %.
- Độ đậm của nút (ô tool và nút tab): thanh trượt, 0 đến 100 %. Chữ và icon luôn đậm.
- Màu chữ tự chọn sáng hoặc tối theo màu nền **[Giả định]**.
- **Hiệu ứng chuyển động**: nút gạt bật tắt, mặc định bật (xem 5.4.0).
- **Hiệu ứng mờ nền Acrylic**: nút gạt bật tắt, mặc định bật (xem 5.4.0).

Phạm vi áp dụng:
- Chưa đăng nhập admin: thay đổi chỉ áp dụng cho tài khoản Windows đang dùng, lưu ngay vào `user.json`.
- Đã đăng nhập admin: đang sửa giao diện mặc định của công ty, xem trước ngay trên máy admin và có hiệu lực sau khi phát hành.
- Người chưa tự chỉnh dùng giao diện mặc định. Người đã tự chỉnh giữ bản của mình khi admin đổi mặc định **[Giả định]**; nút **Khôi phục mặc định** xóa bản riêng.
- Riêng hai nút gạt hiệu ứng luôn chỉ áp dụng cho tài khoản Windows đang dùng, kể cả khi đăng nhập admin; lưu ngay vào `user.json` và không nằm trong bản nháp. **Khôi phục mặc định** bật lại cả hai.

### 5.4.0 Hiệu ứng
**Chuyển động**

| Khi | Hiệu ứng | Thời lượng |
|---|---|---|
| Mở launcher | trượt lên 16 px từ phía khay, kèm hiện dần | 250 ms |
| Ẩn launcher | trượt xuống 16 px, kèm mờ dần | 167 ms |
| Chuyển tab | tool của tab mới trượt vào từ phía tab vừa bấm | 200 ms |
| Rê chuột vào ô tool | ô nở ra 104 %, mỗi bên không quá 4 px | 120 ms |

- Bấm tool thì tool mở ngay, không đợi launcher ẩn xong. Mở lại trong lúc đang ẩn thì launcher hiện lại ngay.
- Chỉ theo nút gạt trong trang Giao diện, không phụ thuộc cài đặt hiệu ứng của Windows (Settings > Accessibility > Visual effects).

**Mờ nền Acrylic**
- Phần màn hình phía sau launcher được làm mờ, màu nền phủ lên trên. **Độ đậm của nền** càng thấp thì càng thấy rõ.
- Launcher tự chụp và làm mờ phần màn hình phía sau, không dùng Acrylic có sẵn của Windows, vì loại đó thành màu đặc khi máy tắt Transparency effects hoặc bật tiết kiệm pin.
- Ảnh chỉ được chụp khi mở launcher, khi bật nút gạt và khi đóng Thiết lập, nên nền không đổi theo nếu phía sau có video hay cửa sổ đang chạy. Ảnh thu nhỏ còn 130 dòng, chỉ giữ trong bộ nhớ và bỏ khi launcher ẩn.
- Không chụp được thì nền chỉ trong suốt như khi tắt nút gạt.

### 5.4.1 Tab Giới thiệu
- Luôn hiện trong cửa sổ thiết lập, là tab cuối cùng.
- Phần trên: đăng nhập admin. Khi đã đăng nhập thì ẩn phần này; nút **Đăng xuất** nằm ở góc dưới bên trái cửa sổ Thiết lập. Đây là nơi duy nhất để đăng nhập; menu icon khay không có mục đăng nhập.
- Cùng hàng với thông tin ứng dụng, sát lề phải, có nút **Check for Update**: so phiên bản launcher và danh sách tool với thư mục nguồn, không có gì mới thì hiện "Bạn đang dùng phiên bản mới nhất". Nút này so từng file, nên phát hiện cả file bị thiếu hoặc thừa trên máy. Có khác biệt thì hiện popup hỏi có cập nhật không, không liệt kê file: **Đồng ý** thì sao chép, xong rồi đóng và mở lại cửa sổ Thiết lập với thông báo "Bạn đã cập nhật lên phiên bản mới nhất"; **Hủy** thì đóng popup. Chạy xong mà máy vẫn chưa có bản mới thì báo rõ. Nút này, logo và nút Đăng xuất có cạnh dưới ngang nhau.
- Sát cạnh dưới cửa sổ: tên ứng dụng, `Version` và `Build` (ngày build), ví dụ:

```
FURU Tool Launcher
Version 1.1.1
Build 2026/12/25
```

- `Version` và `Build` lấy từ thông tin nhúng trong file exe khi build, không ghi cố định trong giao diện. `Version` cũng là số dùng để so với `version.json`.

### 5.5 Mở tool
- Hỗ trợ `.exe`, `.bat`, `.cmd`, `.com`, `.ps1`, `.msi`, `.msc`, `.scr`, `.hta`, `.html` (`.htm`) và shortcut `.lnk`, `.url`.
- `.ps1` chạy bằng Windows PowerShell với `-ExecutionPolicy Bypass` cho riêng lần chạy đó, vì Windows mặc định mở `.ps1` bằng Notepad. Chính sách đặt bằng Group Policy vẫn được ưu tiên. Các loại khác mở như khi bấm đúp.
- `.url` mở địa chỉ web bằng trình duyệt mặc định; nếu trỏ đến file thì xử lý như `.lnk`.
- `.html` mở bằng trình duyệt mặc định của máy.
- Shortcut chạy đúng file đích, tham số (ví dụ `RealSync.exe -r`) và thư mục làm việc ghi trong shortcut. Launcher chỉ phát hành file shortcut, không chép file đích; máy nhân viên phải có file đích ở cùng đường dẫn. Thiếu file đích thì báo lỗi kèm đường dẫn.
- Thư mục làm việc là thư mục chứa tool, để tool dùng đường dẫn tương đối vẫn chạy đúng.
- Thư mục: bấm vào thì mở bằng Explorer. Thư mục có thể ở ổ `C:\`, ổ mạng (ví dụ `E:\`) hoặc `\\máy chủ`; launcher chỉ lưu đường dẫn, không chép nội dung. Ô không bị mờ khi thiếu thư mục, vì kiểm tra ổ mạng mất kết nối làm launcher hiện chậm; bấm vào mới báo lỗi.
- Không tìm thấy file (chưa đồng bộ xong): ô bị mờ, bấm vào thì hiện thông báo kèm nút **Cập nhật ngay**.

### 5.6 Tool yêu thích
- Bấm phải vào ô để ghim hoặc bỏ ghim; tool đã ghim vào nhóm đầu tiên của tab ★.
- Trang **Cá nhân** trong Thiết lập có phần **Giao diện yêu thích**, bố cục như trang Tools: cột trái là nhóm (thêm, sửa tên, xóa, đổi thứ tự), cột phải là tool của nhóm. Mọi nhân viên dùng được, lưu ngay.
- **+ Thêm tool** thêm file có sẵn trong ổ `C:\` của máy (cùng các loại file ở 5.5), hoặc một thư mục ở ổ bất kỳ kể cả ổ mạng. Launcher mở tại chỗ, không chép và không phát hành.
- Icon của tool cá nhân chọn theo hai cách: file `.ico` hoặc `.png` (tối đa 1 MB), hoặc lấy từ file exe hay shortcut. Chưa chọn thì dùng icon mặc định (thư mục dùng icon thư mục).
- Tool công ty đã ghim chỉ đổi được nhóm và thứ tự; tên và icon do admin quản lý. Ô nhập không sửa được thì hiện nền xám, chữ xám.
- Tab ★ hiện nhóm mặc định (5.6.1) trước, rồi đến mọi nhóm cá nhân, mỗi nhóm cá nhân có tiêu đề. Nhóm trống không hiện; nếu chỉ có một nhóm cá nhân mà nhóm mặc định trống thì không hiện tiêu đề. Luôn còn ít nhất một nhóm cá nhân.
- Bấm phải vào tool cá nhân trên launcher để sửa hoặc xóa. Xóa chỉ gỡ khỏi yêu thích, không xóa file gốc.
- Tool công ty được lưu theo ID, nên đổi tên hoặc chuyển tab không làm mất ghim.
- Tool bị admin xóa thì tự biến mất khỏi tab ★.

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
- Trang **Tools** trong cửa sổ Thiết lập gồm hai cột: cột trái là danh sách tab kèm số tool, nút **+ Thêm tab** và các nút ↑ ↓ Sửa Xóa cho tab đang chọn; cột phải là các tool của tab đó. Nút **+ Thêm tool** ở góc trên chọn sẵn tab đang xem.
- Chỉ xóa được tab không còn tool. Tab ★ luôn có và không chỉnh ở đây.
- Thêm: chọn file hoặc cả thư mục tool, nhập tên, chọn tab và icon.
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
  - `FuruToolLauncher.exe`: so phiên bản với launcher đang chạy. Launcher cài bằng bộ cài thì so `update\version.json`.
  - `catalog.json`: so `revision` với bản trong `C:\tool`.
- Có bản mới: hiện dải thông báo trong cửa sổ (phần tool vẫn đủ số hàng đã chọn, cửa sổ cao thêm), ghi "Có bản cập nhật mới.", nhắc đóng các tool đang mở và có nút **Cập nhật ngay**.
- Không bắt buộc cập nhật: người dùng vẫn mở tool được. Dải thông báo hiện lại ở mỗi lần mở cho đến khi cập nhật xong **[Giả định]**.
- Không đọc được `E:\` trong 3 giây **[Giả định]**: bỏ qua, không báo lỗi, launcher vẫn dùng bình thường.
- Cập nhật là **sao chép mirror** từ thư mục nguồn về thư mục ứng dụng, hai thư mục chọn ở trang Hệ thống. File và thư mục không có ở nguồn thì bị xóa trên máy này, kể cả file người dùng tự để vào đó.
- Thứ tự: chép file, chép `catalog.json`, xóa, rồi thay launcher. Có file chưa chép được (tool đang mở) thì giữ danh mục cũ, không xóa gì và nêu tên file.
- Nguồn bị mất `catalog.json`: admin đăng nhập trên máy còn giữ danh mục rồi phát hành lại, không cần sửa gì trước.
- Từ chối đồng bộ, không thay đổi gì, khi: không kết nối được hoặc không đọc hết thư mục nguồn; nguồn chưa có `catalog.json`; hai thư mục trùng hoặc lồng nhau; thư mục đích có file nhưng không phải thư mục tool; admin đang phát hành.
- Không đi theo liên kết thư mục trên máy này, và không xóa file exe của launcher đang chạy khi nguồn không có file đó.
- FDIS-Update (`C:\tool\realsync_FDIS\RealSync.exe -r`) vẫn tự chạy khi khởi động máy và đồng bộ cả thư mục này, độc lập với launcher.
- Bản launcher mới đã có trên máy này thì dải thông báo không hiện nữa; bấm **Check for Update** sẽ hỏi để dùng ngay.
- Cập nhật lỗi hoặc dừng giữa chừng: dải thông báo vẫn còn vì phiên bản trên máy chưa đổi.

### 5.10 Tự cập nhật launcher
**Launcher chạy từ `_SysApps\FuruToolLauncher` (cài bằng `setup.bat`):** file exe được chép cùng các tool. Windows không cho ghi đè exe đang chạy nên launcher đổi tên file cũ thành `.old~`, đặt file mới vào, mở bản mới rồi thoát; bản mới xóa file cũ. Phần mềm diệt virus có thể chặn file vừa chép trong vài giây nên việc mở được thử lại trong khoảng 10 giây.

**Launcher cài bằng bộ cài** cập nhật gồm 2 bước liền nhau:
1. Sao chép mirror từ thư mục nguồn về thư mục ứng dụng.
2. Nếu `C:\tool\FURU_TOOLS\_SysApps\FuruToolLauncher\update` có phiên bản mới hơn bản đang chạy thì cài bộ cài ở đó.

- **Người dùng yêu cầu** (chọn **Đồng ý** trong Check for Update, hoặc bấm **Cập nhật ngay**): xong bước 1 là làm ngay bước 2, dù launcher hay cửa sổ Thiết lập đang mở. Có cửa sổ tiến trình khi cài. Đang mở hộp thoại khác thì chưa cài và báo ở trang Giới thiệu. Bản chạy từ thư mục build cũng cài được theo cách này, vào `C:\tool\FuruToolLauncher`.
- **File được chép về từ nơi khác** (FDIS-Update khi khởi động máy): launcher so phiên bản mỗi 10 giây và tự cài im lặng khi launcher đang ẩn và cửa sổ Thiết lập đã đóng. Chỉ áp dụng cho launcher đã cài bằng bộ cài.
- Khi cài: chép bộ cài sang `%LocalAppData%\FuruToolLauncher\update`, kiểm tra SHA-256, thoát launcher, cài, rồi tự mở lại và báo ở khay hệ thống. Nếu bộ cài chưa chép xong nên SHA-256 chưa khớp, chờ rồi kiểm tra lại.
- Bộ cài kiểm tra mọi file đều thay được rồi mới bắt đầu; có file đang bị khóa thì không thay đổi gì.
- Nếu admin đang sửa dở, bản nháp vẫn được giữ, nhưng phải đăng nhập lại.
- Cập nhật thất bại: bản cũ được mở lại, báo ở khay hệ thống và ghi log (`log.txt` và `update\setup.log`). Tự thử lại sau 4 giờ hoặc khi có bộ cài khác; bấm Check for Update thì thử lại ngay.

Phát hành launcher mới:
1. Tăng `Version` trong `FuruToolLauncher.csproj` (chỉ số lớn hơn mới được cài).
2. Chạy `build_setup.bat` để tạo `FuruToolLauncher-Setup.exe` và `version.json` trong `dist\update`.

3. Trên máy admin, chép `FuruToolLauncher-Setup.exe` vào `FuruToolLauncher\update` ở thư mục nguồn trước, chép `version.json` sau cùng.

`version.json`: `{ "version": "1.18.2", "file": "FuruToolLauncher-Setup.exe", "sha256": "..." }`

## 6. Dữ liệu

### catalog.json

```json
{
  "schemaVersion": 1,
  "revision": 12,
  "publishedAt": "2026-12-25T10:00:00+09:00",
  "publishedBy": "PC名\\ユーザー名",
  "appearance": {
    "columns": 3,
    "rows": 5,
    "tileWidth": 200,
    "tileHeight": 48,
    "backgroundColor": "#1F2937",
    "backgroundOpacity": 0.85,
    "buttonOpacity": 1.0,
    "fontSize": 14,
    "iconSize": 28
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
{ "defaultTabId": "design", "hotkey": "Ctrl+Space", "appearance": null,
  "favoriteGroups": [
    { "name": "Chung", "tools": [
      { "id": "GUID của tool công ty" },
      { "id": "GUID", "name": "Máy tính", "path": "C:\\Windows\\System32\\calc.exe", "iconSource": "exe", "icon": "xxx.png" } ] } ] }
```

Tool cá nhân là thư mục có thêm `"isFolder": true`.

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

- Tên phát hành (cột 発行元 trong Control Panel): `FurukawaDenki(FEV)`, khai báo ở `AppPublisher` của bộ cài và `Company` của launcher.
- **Đang thử thay cho bộ cài:** folder `setup` gồm `setup.bat`, `FuruToolLauncher.exe` gộp một file, `catalog.json` và bộ cài .NET 11 Desktop Runtime. `setup.bat` cài .NET 11 nếu thiếu, chép exe và `catalog.json` vào `C:\tool\FURU_TOOLS\_SysApps\FuruToolLauncher` (danh mục trên máy mới hơn thì giữ nguyên; phải có cùng file ở thư mục nguồn, nếu không FDIS-Update khi mở máy sẽ xóa), tạo shortcut trong Start Menu và Startup dùng chung của máy và trên Desktop của tài khoản đang đăng nhập, mở launcher bằng quyền của tài khoản đó, rồi hiện hộp thông báo thành công hoặc thất bại kèm lý do. Chạy `build_release.bat` để tạo exe này trong folder `setup` cùng `catalog.json`, rồi chép cả hai lên `_SysApps\FuruToolLauncher` ở thư mục nguồn. `catalog.json` đã có ở nguồn thì không bị ghi đè; bản trong `setup` lấy lần lượt từ nguồn, từ máy này, từ bản dự phòng của launcher, không có thì tạo danh mục trống. Các bản sau được cập nhật bằng Check for Update (mục 5.10).
- Bộ cài: Inno Setup 7 (`installer\FuruToolLauncher.iss`), giao diện tiếng Nhật hoặc tiếng Anh theo Windows vì Inno Setup không có sẵn tiếng Việt. Ứng dụng đóng gói kèm .NET, máy nhân viên không cần cài runtime.
- Thư mục cài: `C:\tool\FuruToolLauncher`, giống nhau trên mọi máy để IT đăng ký ngoại lệ diệt virus bằng một đường dẫn. Nằm ngoài `C:\tool\FURU_TOOLS` nên FDIS-Update không xóa. Máy đã cài bản cũ vẫn giữ thư mục cũ khi cài đè hoặc tự cập nhật; muốn chuyển thì gỡ bản cũ trước.
- Máy có nhiều tài khoản Windows dùng chung thư mục này: người khác đang mở launcher thì chưa cập nhật được, và gỡ ở một tài khoản là gỡ cho cả máy.
- **Đăng ký chạy cùng Windows theo từng người dùng**: IT chạy bộ cài trong tài khoản Windows của nhân viên, không chạy bằng tài khoản quản trị khác.
  - Lý do: nếu cài vào `Program Files`, mỗi lần tự cập nhật đều cần quyền quản trị, nên nhân viên không tự cập nhật được.
  - Không dùng tác vụ SYSTEM để cập nhật từ `C:\tool`: nếu người dùng ghi được vào đó, họ có thể chạy file tùy ý với quyền cao nhất.
- Gỡ cài đặt: xóa ứng dụng và mục khởi động, không đụng đến `C:\tool\FURU_TOOLS` và thiết lập cá nhân.
- SHA-256 chỉ phát hiện file chép dở hoặc hỏng. Bộ cài chưa có chữ ký số, nên Windows SmartScreen có thể cảnh báo khi IT chạy nếu file được tải từ mạng.

## 9. Ngoài phạm vi bản đầu

Ô tìm kiếm, mô tả khi rê chuột, giới hạn tab theo bộ phận, thống kê sử dụng, tài khoản admin riêng.

## 10. Thứ tự triển khai

1. **Khung chạy nền**: icon khay, phím tắt, cửa sổ góc phải tự ẩn.
2. **Hiển thị và mở tool**: đọc `catalog.json` viết tay, tab, ô tool, mở exe/bat/hta.
3. **Thiết lập cá nhân**: tab mặc định, phím tắt, tool yêu thích.
4. **Quản trị**: đăng nhập, quản lý tool và tab, giao diện, phát hành.
5. **Bộ cài và cập nhật**: báo bản mới, sao chép từ thư mục nguồn, tự cập nhật launcher.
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
| 3 | Phần mềm diệt virus trên máy nhân viên có chấp nhận bộ cài không? Ngày 2026-12-25, ウイルスバスター クラウド trên máy build ngắt bộ cài 1.14.0 khi ghi mục khởi động và xóa mục đó. Cần ký số bộ cài và launcher, hoặc IT đăng ký ngoại lệ | Cài đặt, chạy cùng Windows, tự cập nhật |
| 4 | Các mục **[Giả định]** còn lại có đúng ý không? | Cấu trúc và cách lưu trữ |
