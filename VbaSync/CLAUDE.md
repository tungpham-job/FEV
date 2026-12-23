# VBA Export / Import Tool

Ứng dụng Windows để export code VBA ra file text, sửa bên ngoài (Claude Code), so sánh và import ngược lại.
Hỗ trợ Excel (`.xlsm`, `.xlam`) trước, CAD VBA (`.dvb`) sau.

## Quy tắc làm việc
- Trả lời và giải thích bằng tiếng Việt.
- Khi sửa code, chỉ hiển thị Function/Sub đã sửa, không in cả file trừ khi được yêu cầu.
- Không tự ý refactor hay đổi format code không liên quan.
- Làm từng giai đoạn. Build và chờ người dùng test xong mới sang giai đoạn sau.
- Chỉ test trên bản sao của file Excel/CAD, không bao giờ trên file gốc đang dùng.
- Điều gì chưa kiểm chứng được thì nói rõ, không đoán.

## Công nghệ
- VB.NET WinForms, .NET Framework 4.8. Đây là exe độc lập, không phải phần của Support_tools.hta.
- Đề xuất: project kiểu SDK, gọi COM bằng late binding (`CreateObject`) để build được bằng `dotnet build` và không phụ thuộc phiên bản Office. Chỉ đặt `Option Strict Off` ở file làm việc với COM.
- Giao diện và thông báo: tiếng Việt. Thông báo trạng thái không kết thúc bằng dấu chấm.

## Cấu trúc đề xuất
```
VbaSync/
  CLAUDE.md
  docs/mockup/        Main.dc.html, Compare.dc.html, Main.png, Compare.png
  src/VbaSync/
    Forms/            MainForm, CompareForm
    Core/             Manifest, StatusDetector, DiffEngine, Backup
    Hosts/            IVbaHost, ExcelHost, CadHost
  test/samples/       bản sao file .xlsm / .dvb để thử
```

## Tài liệu đặc tả (docs/spec/, chỉ đọc file liên quan tới việc đang làm)
- main-screen.md: đọc khi sửa màn hình chính (tab Sync), danh sách file, bảng trạng thái file, backup/log ở thanh dưới.
- sync.md: đọc khi sửa chế độ Sync, công tắc tab, nhớ file trên thẻ, F5, danh sách Gần đây.
- export-import.md: đọc khi sửa Export, Import, backup, khôi phục, kiểm tra Reference và compile.
- cad.md: đọc khi làm việc với `.dvb` và BricsCAD (`CadHost`, kết quả đã kiểm chứng).
- compare.md: đọc khi sửa cửa sổ so sánh (`CompareForm`, `DiffView`), tab Compare, Find, Xuất HTML, thuật toán diff.
- compare-options.md: đọc khi sửa Tùy chọn so sánh (đối tượng, mục Bỏ qua, dòng chú thích) của tab Compare.
- compare-dwg.md: đọc khi sửa so sánh bản vẽ .dwg (`DwgCompare`, `DxfReader`, `CadHost.SaveAsDxf`).
- syntax-highlight.md: đọc khi thêm/sửa tô màu cú pháp (`CodeLexer`, `VbaHighlighter`), file text mới (`.py .js ...`).
- auto-update.md: đọc khi sửa `Check for Update` (`UpdateService`), quy ước tag/asset GitHub Releases, `build_release.bat`.
- settings.md: đọc khi sửa Cài đặt, tone Sáng/Tối, ngôn ngữ Nhật (`Loc.vb`), Giao diện code.
- frx-layout.md: đọc khi sửa so sánh giao diện UserForm từ `.frx` (`FrxLayout`, `FrxComctl`).
- workbook-compare.md: đọc khi sửa so nội dung workbook Excel (`XlsxReader`), `.xls`, file đặt mật khẩu mở.
- progress-cancel.md: đọc khi sửa hộp thoại tiến độ, nút Hủy (`CancelSource`), Import CAD trên bản tạm.
- legacy-formats.md: đọc khi sửa việc nhận `.xls`/`.doc` ở Sync (`LegacyFiles`), kế hoạch giai đoạn 2 (Import) và kế hoạch test.
- decisions.md: các điểm đã chốt/chưa chốt (backup, manifest, nơi lưu log...).
- CHANGELOG.md: nhật ký mọi phiên bản (v7.25 đến nay, gồm cả v7.x của giao diện Sync/Compare/Cài đặt); tìm theo từ khóa trước khi sửa một tính năng cũ.
- _MIGRATION.md: bảng đối chiếu nội dung CLAUDE.md cũ (bản sao `_CLAUDE.md.bak`) sang nơi mới; không cần đọc khi làm việc thường.

## Quy tắc chung khác
- Chuỗi giao diện mới phải thêm vào bảng dịch Nhật `Core/Loc.vb` (xem settings.md), chưa có thì hiện tiếng Việt.
- Điều chưa kiểm chứng ghi rõ trong từng file đặc tả và phải giữ lời "chưa kiểm chứng", không viết thành khẳng định.

## Đánh số phiên bản (SemVer MAJOR.MINOR.PATCH)
- Từ khi đặt lại về **1.0.0**, đánh số theo SemVer; các ghi chú `v7.x` trong docs/spec/CHANGELOG.md là lịch sử theo cách đánh số cũ.
- MAJOR: thay đổi lớn hoặc phá vỡ tương thích ngược (đặt MINOR và PATCH về 0).
- MINOR: thêm tính năng hoặc cải tiến vẫn tương thích (đặt PATCH về 0).
- PATCH: sửa lỗi nhỏ hoặc chỉnh sửa không đổi tính năng.
- Mỗi lần ra phiên bản: sửa `<Version>` trong `VbaSync.vbproj`, thêm ghi chú vào `docs/spec/CHANGELOG.md` (thay vì CLAUDE.md; nếu ghi chú đổi đặc tả hiện hành thì sửa luôn file chủ đề tương ứng) và `docs/CHECKLIST_TEST.md`, báo kèm Summary gợi ý.

## Git
- `VbaSync` nằm trong thư mục `GitHub\FEV`. Kiểm tra `git status` trước, nếu đã thuộc repo thì không chạy `git init`.
- Không commit file trong `test/samples/`.

## Giai đoạn
| # | Nội dung | Xong khi |
|---|---|---|
| 1 | Project và màn hình chính (dữ liệu giả) | Build được, giao diện giống mockup |
| 2 | Export `.xlsm` / `.xlam` | Đủ mọi loại component, chữ Nhật không vỡ, không sót `EXCEL.EXE` |
| 3 | Manifest và trạng thái | Đúng mọi trường hợp trong bảng trạng thái |
| 4 | Import, backup, khôi phục | Export → import → export cho kết quả giống nhau, VBA compile được |
| 5 | Cửa sổ so sánh | Đúng thêm/sửa/xóa, NavBar và các nút hoạt động |
| 6 | CAD `.dvb` | Theo kết quả kiểm chứng |

Sau này (chưa làm): nhiều file cùng lúc, kiểm tra References bị thiếu, commit Git.

Cập nhật docs/spec/CHANGELOG.md thay vì CLAUDE.md khi ra phiên bản mới.
