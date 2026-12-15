# Phản hồi của cấp trên về VbaSync: tóm tắt và giải đáp

Nguồn: file tóm tắt của cấp trên `VbaSync_注意点とメリット・デメリット.md` (2026-12-15), viết sau khi xem bản giới thiệu.
Trạng thái: **Có** = tool đã làm (theo code/đặc tả), **Một phần**, **Chưa** = chưa hỗ trợ, **CKC** = chưa kiểm chứng (cần thử).

## A. Phần cấp trên nhận xét đúng (nên ghi nhận)
| Nhận xét | Giải đáp | Hành động |
|---|---|---|
| Hai case demo đều là .xlsm, chưa có ví dụ dvb | Đúng. Trước đây đã kiểm chứng export/ghi/lưu dvb trên BricsCAD, nhưng chưa đưa vào bản giới thiệu | Thêm demo .dvb sau khi thử V19 (checklist `CHECKLIST_BricsCAD_V19.md`) |
| Là bản nháp, có thể thay đổi | Đúng | Ghi rõ lộ trình; bản giới thiệu đã thêm trang 6 "Phạm vi hỗ trợ và điểm cần lưu ý" |
| COMPARE chủ yếu cho Excel | Đúng: ô, định dạng, hình, liên kết chỉ cho Excel. Với .dvb so sánh code và UserForm (Preview UserForm đã nâng cấp ở 1.37.1 và 1.38.0) | Đã ghi trong trang 6 |
| Preview là hỗ trợ, chưa vẽ biểu đồ/ảnh | Đúng, hiện khung giữ chỗ | Đã ghi |
| Không thay từng Sub | Đúng: đơn vị là module (file). Document module (Sheet, ThisWorkbook) thay nội dung bằng DeleteLines + AddFromString | Ghi là giới hạn; có thể cân nhắc làm sau |
| Không tạo mới .dvb | Đúng. Thêm module hoặc form mới vào project có sẵn thì được (demo `Demo_Moi.bas`) | Ghi là giới hạn |

## B. Phần cần chỉnh trong bản giới thiệu
| Vấn đề | Giải đáp | Đã sửa |
|---|---|---|
| "更新を自動確認" (tự kiểm tra cập nhật) khiến hiểu là tool tự liên lạc ra ngoài | **Sai**. Chỉ kiểm tra khi người dùng bấm "Check for Update" trong Cài đặt. Không có kiểm tra tự động lúc khởi động | Có: bản Việt và Nhật đều sửa thành "thủ công (nút trong Cài đặt)" |

## C. Các điểm cấp trên cần xác nhận (mục 4.1 đến 4.4)
### C1. BricsCAD (dvb)
| Câu hỏi | Giải đáp | Trạng thái |
|---|---|---|
| Lưu trên V19: lệnh Save (Id=3) có lưu không? Có hộp thoại "はい" khi gỡ DVB không? | Tool lưu bằng lệnh Save của VBE (Id=3), chờ `Saved = True` tối đa 20 giây. Đã kiểm chứng trên BricsCAD thử ngày 2026-12-09 (exe nằm trong thư mục V19 nhưng báo Application.Version "21.1", cần xác nhận lại phiên bản đúng). Tool **không** xử lý hộp thoại xác nhận khi gỡ DVB | CKC trên V19 (mục B2, B3) |
| Import lại cùng một UserForm trong một phiên: có sinh `Frm_xxx1` không? | Tool đổi tên rồi xóa component cũ trước khi import (để tránh `Module11`). Với BricsCAD import nhiều lần trong một phiên thì chưa thử | CKC (mục E) |
| BricsCAD có thể sập, ảnh hưởng bản vẽ chưa lưu | Tool chỉ thao tác project VBA, không mở hay đóng bản vẽ. Import làm trên **bản tạm** nên file `.dvb` gốc chỉ bị ghi khi mọi bước thành công. Hành vi khi BricsCAD sập giữa chừng chưa thử | CKC (mục D, H) |
| Project khác `default`: compile và chạy macro? | Tool có compile (Debug > Compile) và đọc lỗi, **không chạy macro**. Compile trên CAD ghi trong đặc tả là chưa kiểm chứng | CKC (mục B8, C) |
| x86/x64 | exe .NET Framework 4.8, nối BricsCAD qua COM (out-of-process), tìm đăng ký cả 32/64 bit nên khác bit vẫn nối được. Chưa thử trên V19 x86 | CKC (mục I) |
| Tool có gỡ project gốc khỏi BricsCAD sau import không? | Có thể: tool báo "Project .dvb đã gỡ khỏi BricsCAD, hãy nạp lại nếu cần" và cố nạp lại | Có (theo code) |
| Từ chối khi project có thay đổi chưa lưu | Có | Có (theo code) |

### C2. Mã hóa và xuống dòng
| Câu hỏi | Giải đáp | Trạng thái |
|---|---|---|
| Mã hóa khi xuất | **CP932 + CRLF** (như VBE) | Có |
| File sửa bằng UTF-8 có import được không | Được: tự nhận UTF-8/CP932, lưu lại thành CP932 + CRLF; ký tự không lưu được (ví dụ tiếng Việt có dấu) có cảnh báo và thành `?` | Có (theo đặc tả) |
| Git và `.frm` (Shift-JIS, `.gitattributes -text`) | Tool không quản lý Git. Nên giữ nguyên byte của `.frm` bằng `-text`, như kinh nghiệm fdis-src | Việc của người dùng; ghi trong trang 6 |

### C3. Vận hành
| Câu hỏi | Giải đáp | Trạng thái |
|---|---|---|
| Không dùng trên file thật | Đồng ý. Mọi demo chạy trên bản sao | Ghi trong trang 6 |
| File đang có người khác mở, luồng E:\fdis và C:\fdis | Export kiểm tra file không bị mở bởi người khác. Việc phản ánh lên E:\fdis vẫn theo quy trình hiện tại (C:\fdis kiểm tra, rồi công cụ phản ánh), VbaSync không thay đổi quy trình này | Có (kiểm tra mở file); quy trình giữ nguyên |
| Backup nằm ở đâu, bao nhiêu bản | `.vbasync_backup\yyyyMMdd_HHmmss\` trong thư mục code, mặc định giữ 10 bản, chỉnh 1–50 trong Cài đặt | Có |
| Reference thiếu: tự thêm không | **Không**. Chỉ báo và hỏi Tiếp tục/Hủy trước Export/Import | Có (báo), Chưa (tự thêm) |

### C4. Kết nối ngoài và an toàn
| Câu hỏi | Giải đáp | Trạng thái |
|---|---|---|
| Có kết nối ra ngoài không, tắt được không | Chỉ khi bấm "Check for Update" (không tự động, nên không cần tắt). HTTPS tới github.com, TLS 1.2, kiểm tra SHA-256, kích thước, MZ, số phiên bản. Chức năng chính (Sync, Compare) chạy hoàn toàn trên máy | Có |
| Nguồn exe, ký số, mã nguồn | **Exe chưa ký số**; kiểm tra toàn vẹn chỉ chống file hỏng, không chống người có quyền sửa release. Nguồn nằm ở repo công khai `tungpham-job/FEV` (tài khoản cá nhân), điểm này nên thống nhất với cấp trên (chuyển sang tài khoản/tổ chức công ty nếu cần) | Chưa ký số; CKC với SmartScreen/diệt virus |
| Có cần bật "Trust access to the VBA project object model" | Có với Excel; thiếu thì tool hiện hướng dẫn bật. Phạm vi thay đổi: chỉ một tùy chọn của Excel. BricsCAD không áp dụng mục này | Có (theo code) |

## D. So sánh với script tự viết
Cấp trên nhận xét: VbaSync mạnh ở "xuất, sửa, kiểm tra, nạp lại" hằng ngày và ở so sánh Excel; script hiện có mạnh ở thay từng Sub, tạo mới .dvb/UserForm và xử lý lỗi V19. **Đồng ý**. Đề xuất: dùng song song, bắt đầu từ công việc hằng ngày và so sánh, giữ script cho tạo mới và thay từng Sub cho đến khi thử xong V19.

## E. Kế hoạch tiếp theo
1. Thử trên bản sao .dvb với V19 (x86) theo `CHECKLIST_BricsCAD_V19.md`, gửi kết quả cho cấp trên (mục CKC ở trên).
2. Bổ sung trang demo .dvb vào bản giới thiệu (Việt và Nhật).
3. Cân nhắc làm sau (tùy ưu tiên): thay từng Sub, hỗ trợ xử lý hộp thoại gỡ DVB, tự thêm Reference.
4. Thống nhất nơi lưu nguồn/phát hành (tài khoản GitHub công ty hay cá nhân) và ký số exe nếu cần.

## F. Bản nháp trả lời cấp trên (tiếng Nhật)
> ご確認ありがとうございます。ご指摘の点について、実装を確認した結果をお知らせします。
>
> 【訂正】更新確認は自動ではなく、設定画面のボタンを押したときだけ GitHub に接続します（HTTPS、SHA-256 検証あり）。資料を修正しました。
>
> 【確認済み】インポートは一時コピー上で実行し、全工程が成功してから元ファイルを置き換えます。事前に自動バックアップ（既定10世代）を作成します。文字コードは CP932+CRLF で書き出し、インポート時は UTF-8 も自動判別します。参照設定の不足は通知して続行／中止を選べます（自動追加はしません）。
>
> 【未確認（今後の検証項目）】BricsCAD V19（x86）での保存・コンパイル、同一セッションでの UserForm 再インポート、異常終了時の動作。dvb のコピーで検証し、結果を共有します。
>
> 【現時点の制限】Sub 単位の部分差し替え、新規 dvb の作成は未対応です。当面は既存スクリプトと併用し、日常の「書き出し→編集→確認→反映」と Excel の比較から VbaSync を使う運用を提案します。資料には対応範囲と注意点のページ（6/6）を追加しました。
