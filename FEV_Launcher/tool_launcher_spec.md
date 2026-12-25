# FURU Tool Launcher: mô tả ứng dụng

> Bản nháp v0.2, 2026-12-25. Tên ứng dụng là tên tạm.
> Ứng dụng riêng, không thuộc FEV システム. Khi bắt đầu code, chuyển file này sang repository riêng.
> Mục đánh dấu **[Giả định]** là do Claude đề xuất, chưa được xác nhận.

## 1. Mục đích

Ứng dụng Windows chạy nền, tập hợp các tool nội bộ (exe, bat, hta) vào một cửa sổ mở bằng phím tắt.
Admin quản lý tool một lần, thay đổi được đưa đến máy của toàn bộ nhân viên.

## 2. Các quyết định đã chốt

| Hạng mục | Quyết định |
|---|---|
| Công nghệ | C# WPF (.NET) |
| Vị trí tool trên máy cá nhân | `C:\tool\FURU_TOOLS\_SysApps`, chạy thẳng từ đây |
| Thư mục nguồn | `E:\FDIS\__realsync_FDIS\FURU_TOOLS\_SysApps`, chỉ admin của ứng dụng được ghi |
| Đưa file về máy | Cơ chế đồng bộ sẵn có, tự chạy khi mở máy. Chép cả thư mục con mới; file đã xóa ở nguồn cũng bị xóa trên máy nhân viên |
| Phát hành danh mục | File JSON nằm trong thư mục đồng bộ |
| Thời điểm nhân viên nhận thay đổi | Lần mở máy sau |
| Phạm vi quản lý của admin | Cả file tool và danh mục |
| Đăng nhập admin | Một mật khẩu chung |
| Quyền xem tab | Mọi người thấy tất cả các tab |
| Phạm vi giao diện | Thống nhất toàn công ty |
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
                   │  Đồng bộ sẵn có, chạy khi mở máy
                   ▼
Máy nhân viên:  C:\tool\FURU_TOOLS\_SysApps  →  Launcher đọc và hiển thị
```

- Đường dẫn nguồn là mục thiết lập trên máy admin, giá trị mặc định như trên.

- Launcher của nhân viên chỉ đọc thư mục cục bộ, nên vẫn dùng được khi mất mạng.
- Launcher chỉ ghi vào thư mục nguồn khi admin phát hành.
- Launcher không thay thế cơ chế đồng bộ hiện có.

### Cấu trúc thư mục [Giả định]

```
_SysApps\
├─ (các tool hiện có, giữ nguyên vị trí)
└─ _launcher\
   ├─ catalog.json      tab, tool, giao diện, mật khẩu dạng băm
   ├─ icons\            icon tùy chọn của tool
   └─ update\           version.json và bộ cài launcher mới
```

Thiết lập cá nhân nằm ngoài thư mục đồng bộ để không bị ghi đè: `%AppData%\FuruToolLauncher\user.json`.

## 4. Phân quyền

| Thao tác | Nhân viên | Admin |
|---|:-:|:-:|
| Mở tool, xem mọi tab | ✓ | ✓ |
| Chọn tab mặc định khi mở | ✓ | ✓ |
| Đổi phím tắt | ✓ | ✓ |
| Ghim tool yêu thích | ✓ | ✓ |
| Thêm, sửa, xóa, sắp xếp tool | | ✓ |
| Thêm, đổi tên, sắp xếp tab **[Giả định]** | | ✓ |
| Số cột, kích thước ô, màu nền, độ trong suốt | | ✓ |
| Bật hoặc tắt chạy cùng Windows | | ✓ |
| Đổi mật khẩu admin | | ✓ |

Khi chưa đăng nhập admin, Launcher không hiện nút hay menu thêm, sửa, xóa, sắp xếp. Phần xử lý lưu và phát hành cũng kiểm tra lại trạng thái đăng nhập, không chỉ ẩn nút.

## 5. Chức năng

### 5.1 Chạy nền
- Chạy cùng Windows, mặc định bật, áp dụng toàn công ty.
- Mỗi người dùng chỉ có một tiến trình; mở lần hai thì hiện cửa sổ đang có.
- Bấm trái icon khay: hiện hoặc ẩn cửa sổ. Bấm phải: Mở, Thiết lập, Đăng nhập Admin, Thoát.
- Windows 11 có thể giấu icon mới trong menu `^`; người dùng cần kéo icon ra ngoài nếu muốn luôn thấy.

### 5.2 Phím tắt
- Mặc định `Ctrl+Space`.
- Phím tắt có hiệu lực toàn Windows, nên khi Launcher chạy, `Ctrl+Space` không còn tác dụng trong ứng dụng khác: Excel (chọn cả cột), VBA Editor và Visual Studio (gợi ý code), bộ gõ có gán phím này. Ai cần các chức năng đó thì đổi phím tắt của Launcher.
- Đổi bằng cách nhấn tổ hợp phím trong ô thiết lập.
- Nếu tổ hợp đã bị ứng dụng khác chiếm: báo lỗi và giữ phím cũ.

### 5.3 Cửa sổ chính

```
┌────────────────────────────────┐
│ [★] [設計] [開発]            ⚙ │
├────────────────────────────────┤
│ [icon] Tool A   [icon] Tool B  │
│ [icon] Tool C   [icon] Tool D  │
└────────────────────────────────┘
```

- Hiện sát khay hệ thống trên màn hình đang dùng.
- Tự ẩn khi mở tool, bấm ra ngoài hoặc nhấn `Esc`. Không tự ẩn khi đang mở màn hình thiết lập.
- Ô tool nằm ngang: icon bên trái, tên bên phải. Tên dài thì cắt bằng `…`.
- Nhiều tool hơn chiều cao cửa sổ thì cuộn dọc.
- Giao diện tiếng Việt. Tên tool và tên tab nhập được tiếng Việt và tiếng Nhật, kể cả trộn lẫn; dùng font hiển thị đủ cả hai (Segoe UI, dự phòng Yu Gothic UI).

### 5.4 Giao diện do admin chỉnh
- Số cột: 2, 3 hoặc 4.
- Chiều rộng và chiều cao ô, tính bằng pixel; cửa sổ tự co giãn theo.
- Màu nền và độ trong suốt. Độ trong suốt chỉ áp dụng cho nền, chữ và icon luôn rõ.
- Màu chữ tự chọn sáng hoặc tối theo màu nền **[Giả định]**.
- Xem trước ngay trên máy admin, chỉ áp dụng cho mọi người khi bấm phát hành.

### 5.5 Mở tool
- Hỗ trợ `.exe`, `.bat`, `.hta`.
- Thư mục làm việc là thư mục chứa tool, để tool dùng đường dẫn tương đối vẫn chạy đúng.
- Không tìm thấy file (chưa đồng bộ xong): ô bị mờ, bấm vào thì hiện thông báo.

### 5.6 Tool yêu thích
- Bấm phải vào ô để ghim hoặc bỏ ghim; tool đã ghim hiện ở tab ★.
- Lưu theo ID của tool, nên đổi tên hoặc chuyển tab không làm mất ghim.
- Tool bị admin xóa thì tự biến mất khỏi tab ★.

### 5.7 Quản lý và phát hành
- Thêm: chọn file hoặc cả thư mục tool, nhập tên, chọn tab và icon. Icon mặc định lấy từ exe.
- Sửa: tên, icon, tab, thứ tự, thay file mới.
- Xóa: gỡ khỏi danh mục và xóa file ở nguồn; đồng bộ sẽ xóa file trên máy nhân viên ở lần mở máy sau. Hộp xác nhận nêu rõ điều này.
- Trước khi xóa hoặc thay file, lưu bản sao vào `%LocalAppData%\FuruToolLauncher\archive` trên máy admin để khôi phục khi cần **[Giả định]**.
- Khi vào chế độ quản lý, đọc danh mục từ thư mục nguồn, vì bản trên máy admin chỉ mới bằng lần mở máy gần nhất.
- Thay đổi và file mới được giữ ở dạng nháp trong `%LocalAppData%\FuruToolLauncher\draft` cho đến khi bấm **Phát hành**. Không để nháp trong `C:\tool`, vì đồng bộ xóa mọi file không có ở nguồn.

Trình tự phát hành:
1. Kiểm tra kết nối và quyền ghi vào thư mục nguồn.
2. So sánh `revision`; nếu admin khác vừa phát hành thì dừng và yêu cầu tải lại.
3. Sao lưu `catalog.json` hiện tại.
4. Đưa file từ nháp vào `C:\tool\FURU_TOOLS\_SysApps`, rồi chép từ đó sang thư mục nguồn. **Chỉ chép file đã thay đổi, không chép đè cả thư mục**, để không ghi bản cũ lên thay đổi của admin khác.
5. Ghi `catalog.json` mới vào nguồn, qua file tạm rồi đổi tên, để danh mục không trỏ đến file chưa có.
6. Sau khi danh mục mới đã ghi thành công, xóa ở nguồn các file của tool bị gỡ.
7. Cập nhật danh mục trên máy admin. Nếu một bước thất bại thì dừng, báo lỗi và giữ nháp để phát hành lại.

### 5.8 Nạp danh mục
- Đọc khi khởi động và theo dõi thay đổi của `catalog.json`, vì launcher có thể khởi động trước khi đồng bộ xong.
- File lỗi hoặc đang ghi dở: dùng bản hợp lệ gần nhất.

### 5.9 Tự cập nhật launcher
- Khi khởi động, so phiên bản đang chạy với `update\version.json`.
- Có bản mới: kiểm tra SHA-256 của bộ cài, cài im lặng rồi tự mở lại.
- Cập nhật thất bại: tiếp tục dùng bản cũ và ghi log.

## 6. Dữ liệu

### catalog.json

```json
{
  "schemaVersion": 1,
  "revision": 12,
  "publishedAt": "2026-12-25T10:00:00+09:00",
  "publishedBy": "PC名\\ユーザー名",
  "runAtStartup": true,
  "appearance": {
    "columns": 3,
    "tileWidth": 200,
    "tileHeight": 48,
    "backgroundColor": "#1F2937",
    "backgroundOpacity": 0.85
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
      "icon": "sample.png",
      "order": 1
    }
  ]
}
```

Các file JSON lưu bằng UTF-8 để giữ đúng tiếng Việt và tiếng Nhật.

`path` là đường dẫn tương đối so với `_SysApps`. Launcher từ chối đường dẫn trỏ ra ngoài thư mục này.

### user.json

```json
{ "defaultTabId": "design", "hotkey": "Ctrl+Space", "favorites": ["GUID"] }
```

## 7. Bảo mật

- Mật khẩu chung chỉ khóa màn hình quản lý. **Lớp bảo vệ thật là quyền ghi trên thư mục nguồn LAN**: chỉ tài khoản Windows của admin được ghi, nhân viên chỉ được đọc.
- Nếu nhân viên cũng ghi được vào thư mục nguồn, họ có thể sửa tool hoặc danh mục mà không cần mật khẩu.
- Không lưu mật khẩu dạng chữ. Đổi mật khẩu khi có admin nghỉ việc.
- Vì dùng chung mật khẩu, `publishedBy` ghi tài khoản Windows để biết ai đã phát hành.

## 8. Cài đặt

- Bộ cài: Inno Setup. Ứng dụng đóng gói kèm .NET, máy nhân viên không cần cài runtime.
- **Cài theo từng người dùng** (`%LocalAppData%\Programs`): IT chạy bộ cài trong tài khoản Windows của nhân viên, không chạy bằng tài khoản quản trị khác.
  - Lý do: nếu cài vào `Program Files`, mỗi lần tự cập nhật đều cần quyền quản trị, nên nhân viên không tự cập nhật được.
  - Không dùng tác vụ SYSTEM để cập nhật từ `C:\tool`: nếu người dùng ghi được vào đó, họ có thể chạy file tùy ý với quyền cao nhất.
- Gỡ cài đặt: xóa ứng dụng và mục khởi động, không đụng đến `C:\tool\FURU_TOOLS`.

## 9. Ngoài phạm vi bản đầu

Ô tìm kiếm, mô tả khi rê chuột, giới hạn tab theo bộ phận, thống kê sử dụng, cập nhật tức thời, tài khoản admin riêng.

## 10. Thứ tự triển khai

1. **Khung chạy nền**: icon khay, phím tắt, cửa sổ góc phải tự ẩn.
2. **Hiển thị và mở tool**: đọc `catalog.json` viết tay, tab, ô tool, mở exe/bat/hta.
3. **Thiết lập cá nhân**: tab mặc định, phím tắt, tool yêu thích.
4. **Quản trị**: đăng nhập, quản lý tool và tab, giao diện, phát hành.
5. **Bộ cài và tự cập nhật**.
6. **Chạy thử** trên vài máy 設計 và 開発 trước khi cài toàn công ty.

## 11. Tiêu chí nghiệm thu

- [ ] Sau khi đăng nhập Windows, icon xuất hiện và phím tắt mở được cửa sổ.
- [ ] Mở được cả ba loại exe, bat, hta từ `_SysApps`, kể cả khi mất mạng.
- [ ] Không đăng nhập thì không vào được phần quản lý và giao diện.
- [ ] Admin phát hành thêm, sửa, xóa; máy khác nhận đúng sau khi khởi động lại.
- [ ] Tool bị xóa biến mất cả khỏi danh mục và ổ đĩa của máy nhân viên.
- [ ] Nháp chưa phát hành vẫn còn sau khi máy admin khởi động lại và đồng bộ.
- [ ] Tên tool tiếng Việt và tiếng Nhật nhập, lưu và hiển thị đúng.
- [ ] Hai admin phát hành cùng lúc không ghi đè lẫn nhau.
- [ ] Phím tắt, tab mặc định và tool yêu thích còn nguyên sau khi đồng bộ và cập nhật.
- [ ] Launcher tự cập nhật bằng tài khoản không có quyền quản trị.

## 12. Cần xác nhận trước khi triển khai

| # | Câu hỏi | Ảnh hưởng |
|---|---|---|
| 1 | `E:` là ổ mạng hay ổ gắn trực tiếp trên một máy? Mọi máy admin có thấy cùng đường dẫn này không? | Admin chỉ phát hành được từ máy truy cập được `E:` |
| 2 | Quyền Windows của thư mục nguồn đã chặn nhân viên ghi chưa? | Bảo mật (mục 7) |
| 3 | Các mục **[Giả định]** còn lại có đúng ý không? | Cấu trúc và cách lưu trữ |
