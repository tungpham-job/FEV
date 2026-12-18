# Checklist automation test các lỗi có thể mắc phải (VbaSync 1.60.10)

Nguồn: `docs/mockup/RaSoat_Loi.html` (mã H-xx, C-xx, U-xx). Báo cáo dựa trên đọc mã, **chưa tái hiện bằng chạy**; mỗi test đầu tiên nên chạy để xác nhận lỗi có thật (đỏ) trước khi sửa. Mục "nghi ngờ" có thể ra xanh ngay.

## Quy ước chung
- Test chạy trên BẢN SAO fixture trong thư mục tạm, không bao giờ trên file thật (`FDIS.DVB`, `FEV案件管理システム.xlsm`...). Không mở `.dvb` thật.
- Test COM dùng instance riêng (`CreateObject`). Trước/sau mỗi test chụp danh sách PID `EXCEL/WINWORD/bricscad`; assert không có tiến trình mới còn sót và PID của người dùng không đổi.
- Test settings: sao lưu byte `%APPDATA%\VbaSync\settings.json` trước, khôi phục sau (`try/finally`).
- Test UI: dựng form bằng reflection như harness hiện có (form ngoài màn hình, chỉ `DrawToBitmap`, không chụp màn hình). Mỗi test UI chạy tone Sáng và Tối, vi và ja.
- Mỗi test ghi PASS/FAIL + giá trị đo; chạy một lệnh duy nhất cho nhóm Unit (không cần Office), nhóm COM và nhóm UI tách riêng.
- Ưu tiên: P1 = Nghiêm trọng, P2 = Trung bình, P3 = Nhẹ.

## Nhóm A - Unit, không cần Office (chạy nhanh, làm trước)
| Mã | Lỗi | Fixture | Assert | Ưu tiên |
|---|---|---|---|---|
| T-C03 | C-03 | xlsx numFmt `0.00E+00`, `General" kg"` | text ô là số nguyên văn, A1=45000.5 vs 45000.50001 → Khác nhau | P2 |
| T-C04 | C-04 | A1=`a\nb` (chữ) vs A1=`a`+LF+`b` | CompareService trả Khác nhau | P2 |
| T-C13 | C-13 | JSON release có tag `vbasync-v99999999999.0` + tag hợp lệ | PickLatest trả bản hợp lệ, không ném | P2 |
| T-C02 | C-02 | settings.json/manifest cắt dở, rỗng | Load không ném, giữ `.bak`; ReplaceAll lỗi thì snapshot cũ còn | P1 |
| T-C11 | C-11 | settings.json một trường sai kiểu | các trường hợp lệ còn nguyên | P2 |
| T-C01 | C-01 | module UTF-8 có `😀 ①` | Prepare đưa vào Lossy; Import→Export không ghi đè im lặng | P1 |
| T-H14 | H-14/C-08 | `.bas` UTF-16LE, UTF-8 BOM, UTF-8 không BOM tiếng Việt, CP932, LF/CR lẫn | từ chối/cảnh báo UTF-16; CP932 round-trip đúng; CRLF chuẩn | P2 |
| T-C12 | C-12 | Run với progress=Nothing, host giả | không NRE | P2 |
| T-C14 | C-14 | `"a\r\nb\r\n"` | LinesA=2 ở cả hai đường tính | P3 |
| T-C15 | C-15 | serial 59, 61, 45000.000001 | ngày đúng, giờ không bị nuốt | P3 |
| T-C20 | C-20 | cột A rỗng nhiều hàng | cảnh báo hoặc không ghép nhầm | P3 |
| T-C22 | C-22 | tên 2 dấu cách, mảng Items ngắn | Write→Read khớp, không IndexOutOfRange | P3 |
| T-C25 | C-25 | dữ liệu ngẫu nhiên × tập tùy chọn | `AreEquivalent == (Compare.Hunks=0)` | P3 |
| T-H22 | H-22 | chuỗi thật host phát | Percent tăng đơn điệu, về 100 khi Complete | P3 |
| T-C06 | C-06 | 20.000 dòng "End If"/"x" xáo trộn; dòng 300 KB | <5 s, Rows.Count đúng | P2 |
| T-C05 | C-05 | workbook.xml entity lồng; entry nén 1 GB | Read xong <10 s, bộ nhớ dưới ngưỡng, trả fallback | P2 |
| T-C18 | C-18 | docx 0 byte, cụt "PK" | lỗi thân thiện hoặc fallback | P3 |
| T-C19 | C-19 | zip entry dùng `\` | đọc được ô | P3 |
| T-C16/17 | C-16, C-17 | `.frx` Caption "テスト" nén; FAT vòng | đọc đúng; <1 s, <50 MB, Failed=True | P3 |
| T-C07 | C-07 | Language=ja, 8 luồng × 100k chuỗi | không ném lỗi, dịch ổn định | P2 |
| T-C24 | C-24 | Build song song 2 bộ dữ liệu | HTML = chạy tuần tự | P3 |
| T-H17 | H-17 | KillIfSame với StartTime khác | không kill | P3 |

## Nhóm B - Backup / Import / Restore (file giả, host giả hoặc Excel của test)
| Mã | Lỗi | Cách làm | Assert | Ưu tiên |
|---|---|---|---|---|
| T-H03 | H-03 | BackupKeep=3, backup A/B/C, ép host.Import lỗi sớm, chạy 3 lần | A/B/C còn nguyên hoặc backup thừa bị xóa | P1 |
| T-H04 | H-04 | tạo safety, Create keep+1 lần | safety còn | P1 |
| T-H05 | H-05 | tiêm lỗi IO ở File.Copy lần 2 / ổ nhỏ | không còn thư mục dở, hash backup == nguồn, List không liệt kê bản cụt | P1 |
| T-H06 | H-06 | tiêm lỗi bước copy manifest; Restore khi file bị khóa | file/manifest/snapshot cùng đổi hoặc không đổi; không backup thừa | P2 |
| T-H07 | H-07 | đổi file gốc trong lúc host chạy chậm | FinishImport phát hiện, dừng | P2 |
| T-H08 | H-08 | file gốc ReadOnly, ACL chặn Delete, source cụt | gốc không cụt, tmp dọn, báo lỗi rõ | P2 |
| T-H09 | H-09 | fixture ReadOnly | báo rõ trước khi mở Excel/tạo backup | P2 |
| T-H12 | H-12 | Prepare → sửa file → CommitManifest | hash = nội dung đã import | P2 |
| T-H13 | H-13 | khóa manifest.json khi import | thông báo nói file VBA đã ghi, chỉ manifest lỗi | P2 |
| T-H16 | H-16 | thư mục có file stale + .frx sửa | manifest giữ entry; .frx vào danh sách xác nhận | P2 |
| T-C09 | C-09 | đổi 1 byte .frx | LoadEntries Modified hoặc cảnh báo | P2 |
| T-H20 | H-20 | `Error.bas`, `Sheet1.bas`, `module1.bas` | lỗi rõ, gốc nguyên vẹn | P3 |
| T-C21 | C-21 | thư mục ~200 ký tự + tên Nhật | lỗi rõ, rollback đúng | P3 |

## Nhóm C - COM thật (máy cô lập, instance riêng, chỉ bản sao)
| Mã | Lỗi | Assert | Ưu tiên |
|---|---|---|---|
| T-H01 | H-01 | fixture khóa mật khẩu giả `test123`, Notepad chiếm focus giữa chừng: Notepad không nhận ký tự; không gõ khi foreground lệch | P1 |
| T-H02 | H-02 | hộp thoại không phải VBE không bị đóng (chỉ BricsCAD do test mở) | P1 |
| T-H10 | H-10 | ép GetPid=0 + Excel treo: Hủy xong ≤10 s, không tiến trình mồ côi | P2 |
| T-H11 | H-11 | fixture mã hóa mật khẩu mở: kết thúc <30 s, lỗi rõ, không còn EXCEL.EXE | P2 |
| T-H15 | H-15 | Import CAD rồi Hủy: project vẫn nạp hoặc có cảnh báo, BricsCAD không treo | P2 |
| T-H18 | H-18 | PERSONAL.XLSB có MsgBox: Hủy/timeout xử lý được | P3 |
| T-H19 | H-19 | Compare chậm rồi StartExport: bị từ chối | P3 |

## Nhóm D - UI bằng reflection + DrawToBitmap
| Mã | Lỗi | Assert | Ưu tiên |
|---|---|---|---|
| T-U01 | U-01 | SetBusy(True), đổi ô tick: `_btnImport.Enabled=False`, `_grid.Enabled=False`, `_txtSearch.Enabled=False`; SetBusy(False) trả đúng theo dữ liệu | P2 |
| T-U02 | U-02 | `FormClosingEventArgs(WindowsShutDown)` khi `_busy`: theo quyết định chốt (cần user quyết) | P2 |
| T-U03 | U-03 | 5 lần Begin/Reveal/Finish: số handler Move/Resize không tăng; `Width+=1` sau Finish không ném | P2 |
| T-U04 | U-04 | ActiveControl=nút No, Enter → DialogResult=No (cả nút Hủy của CompareOptionsDialog) | P2 |
| T-U05 | U-05 | mỗi form × 3 vị trí focus × Esc → Cancel/đóng; RestoreForm rỗng → OK mờ | P2 |
| T-U06 | U-06 | Ctrl+F rồi Esc: chỉ đóng Find; Esc lần 2 đóng form | P2 |
| T-U07 | U-07 | Lines 9/10/100 sort tăng = 9,10,100; sau RefreshGrid glyph khớp thứ tự | P2 |
| T-U08 | U-08 | CellDoubleClick(0,0) ở ComparePanel không mở CompareForm | P2 |
| T-U09-12 | U-09..U-12 | lặp N lần (5000 paint, 200 drag, 300 dialog, 30 preview), `GetGuiResources` trước/sau tăng < ngưỡng | P3 |
| T-U13 | U-13 | 100 lần HandleDragOver 2000 path <200 ms | P3 |
| T-U14 | U-14 | thư mục 20000 file / không quyền: <300 ms, không ném | P3 |
| T-U15 | U-15 | 50000 dòng SetSearch <50 ms; "Không tìm thấy" xóa khi có kết quả | P3 |
| T-U16 | U-16 | đóng CompareForm ngay sau Shown: MainForm.Visible=True | P3 |
| T-U17-20 | U-17..U-20 | ja: chuỗi update theo quy ước; Compare bận không mở Settings; ReportFactory ném IOException có thông báo; Suspend/Resume Progress hiện đúng 1 lần | P3 |
| T-LOC | quét Loc | mọi literal tiếng Việt trong SetMessage/MessageDialog.Show, bật ja: kết quả khác gốc, không còn chữ Việt có dấu | P2 |
| T-DPI | DPI/chữ Nhật cắt | DrawToBitmap 100/125/150% × Sáng/Tối × vi/ja; `TextRenderer.MeasureText` ≤ kích thước control (chưa có bằng chứng lỗi, cần chạy) | P2 |

## Thứ tự đề xuất
1. Nhóm A (không cần Office): T-C02, T-C01, T-C04, T-C03, T-C13, T-H14, T-C12, T-C05, T-C06.
2. Nhóm B: T-H03, T-H04, T-H05 (rủi ro mất dữ liệu). Đã viết, xem kết quả cuối file.
3. Nhóm D: T-U01, T-U04, T-U05, T-U08, T-LOC.
4. Nhóm C chỉ chạy ở máy cô lập, sau khi người dùng đồng ý.
5. Sửa lỗi theo từng giai đoạn, mỗi lần một nhóm, build và chờ người dùng thử trước khi sang nhóm sau.

## Câu hỏi cần người dùng chốt trước khi viết test
- U-02: khi Windows tắt máy lúc đang bận, vẫn chặn hay cho thoát và hủy nền?
- U-17: chuỗi "Checking.../Downloading..." giữ tiếng Anh có chủ ý không?
- H-14: file UTF-16 thì từ chối hay tự nhận dạng?

## Kết quả chạy nhóm A (2026-12-18, VbaSync 1.60.10)
Script: `test/auto/GroupA.ps1` (nạp VbaSync.exe bằng reflection, không cần Office). Chạy:
```
powershell -STA -NoProfile -ExecutionPolicy Bypass -File test\auto\GroupA.ps1 -Exe <đường dẫn VbaSync.exe> [-Only T-C03,T-C04]
```
FAIL = lỗi tái hiện được (kỳ vọng vì chưa sửa). Kết quả ghi thêm ở `test/auto/GroupA.result.csv`. Script sao lưu và khôi phục `settings.json` thật (đã kiểm hash trước/sau).

| Mã | Kết quả | Ghi chú |
|---|---|---|
| T-C01 | FAIL | Prepare có đưa vào Lossy, nhưng hash manifest là của file gốc có emoji, khác bản Excel sẽ trả về |
| T-C02 | FAIL | settings.json/manifest hỏng không được lưu bản .bak; ReplaceAll lỗi giữa chừng đã xóa snapshot cũ |
| T-C03 | FAIL | `0.00E+00` bị in như ngày; hai số khác nhau 0,00001 báo Giống nhau |
| T-C04 | FAIL | ô `a\nb` (chữ) và ô có xuống dòng thật ra cùng chuỗi |
| T-C05 | PASS | **Phát hiện C-05 về entity DTD không đúng**: reader đã giới hạn (log báo vượt MaxCharactersFromEntities, rơi về phần dự phòng). Phần zip bomb 1 GB chưa test |
| T-C06 | PASS | 20.000 dòng lặp xáo trộn <5 s và dòng 150.000 ký tự <3 s (nghi ngờ C-06 chưa được chứng minh ở quy mô này) |
| T-C07 | FAIL | Loc.T chế độ Nhật ném InvalidOperationException/NullReferenceException khi 8 luồng gọi song song |
| T-C11 | FAIL | một trường sai kiểu làm mất Language="ja" |
| T-C12 | PASS | chỉ đường xlsx (không qua host); ca Excel/CAD thuộc nhóm C |
| T-C13 | FAIL | PickLatest ném OverflowException, kiểm tra cập nhật hỏng |
| T-C14 | FAIL | CompareService đếm 3 dòng, Normalizer đếm 2 (văn bản 2 dòng) |
| T-C15 | FAIL | serial 59 ra 1900/02/27 (Excel: 02/28); chênh 0,86 giây bị nuốt |
| T-C18 | FAIL | .docx 0 byte và cụt ném IOException thô |
| T-C19 | FAIL | entry zip dùng `\` làm cả sheet rơi vào "Phần khác" (ít gặp) |
| T-C25 | PASS | 400 ca ngẫu nhiên: AreEquivalent khớp Compare |
| T-H14 | FAIL | UTF-16LE có BOM giải mã ra rác có NUL (phần UTF-8, CP932, CRLF chưa báo lỗi riêng vì kiểm tuần tự, sửa UTF-16 rồi chạy lại để xem tiếp) |
| T-C09, T-C16, T-C17, T-C20, T-C22, T-C24, T-H17, T-H22 | SKIP | lý do ghi trong script: thuộc nhóm B, cần dựng CFB nhị phân, cần chốt hành vi mong muốn, hoặc hàm chưa có để test |

Lưu ý khi viết fixture xlsx: `xf` thiếu `fontId` làm reader ném "Value cannot be null (key)" rồi rơi về phần dự phòng; file Excel thật luôn có fontId nên chỉ ghi nhận, không tính là lỗi.

### Sau khi sửa nhóm dễ (1.60.11)
PASS 13, FAIL 3 (T-C01, T-C02, T-C11), SKIP 8. Đã sửa: T-C03, T-C04, T-C07, T-C13, T-C14, T-C15, T-C18, T-C19, T-H14. T-C15 đổi nội dung: bỏ ca chênh 0,86 giây (Excel cũng hiển thị cùng giờ, không phải lỗi), thay bằng serial 61.

### Sau 1.60.12
Nhóm A: PASS 16, FAIL 0, SKIP 8. T-C01, T-C02, T-C11 đã sửa. T-C01 kiểm bằng `ExportService.KeepLocal` (không chạy Export thật qua Excel, nhóm C).

## Kết quả chạy nhóm B (2026-12-18, VbaSync 1.60.12, chưa sửa lỗi nào)
Script `test/auto/GroupB.ps1` (không cần Office, chạy trong thư mục tạm, `settings.json` thật không đổi). PASS 2, FAIL 6, SKIP 7. Kết quả ở mức hàm Core; luồng MainForm chưa chạy thật.

| Mã | Kết quả | Ghi nhận |
|---|---|---|
| T-H03 | FAIL | backup A/B (nội dung khác) bị Prune đẩy mất sau 3 lần Create cùng nội dung; còn lại C,C,C |
| T-H04 | FAIL | backup an toàn của Restore bị Prune xóa sau 4 lần Create (keep=3) |
| T-H05 | FAIL | Create lỗi ở bước copy manifest để lại 1 thư mục dở; List vẫn liệt kê và Restore dùng được bản cụt |
| T-H05b (mới) | FAIL | Create 3 lần trong cùng giây, keep=1: còn Y thay vì Z (tên bù giây được dùng lại sau Prune nên bản mới bị xóa ngay; chỉ xảy ra khi hai Create cách nhau dưới 1 giây, thực tế hiếm) |
| T-H06 | FAIL | Restore lỗi ở bước manifest: file VBA đã bị ghi đè nhưng manifest giữ cũ (lệch trạng thái), kèm 1 backup an toàn |
| T-H06b | PASS | file VBA bị khóa: Restore dừng ngay, không tạo backup thừa |
| T-H08 | PASS | `ReplaceFileSafely` với file gốc bị khóa hoặc ReadOnly: file giữ nguyên, `.vbasync_tmp` được dọn (ca source cụt, ACL chặn Delete chưa thử) |
| T-H12 | FAIL | `CommitManifest` ghi hash của file sửa sau `Prepare`, nên file đó thành "Không đổi" dù chưa vào VBA |
| T-H07, T-H09, T-H13, T-H16, T-C09, T-H20, T-C21 | SKIP | cần host thật hoặc dựng form; lý do ghi trong script |

Lưu ý: T-H03 và T-H04 phải chờ 1,1 giây giữa các lần Create (script đã có) vì tên thư mục backup theo giây.
### Sau 1.60.13
Nhóm B: PASS 8, FAIL 0, SKIP 7. Đã sửa T-H03, T-H04, T-H05, T-H05b, T-H06, T-H12. Script T-H05 cũng được sửa (đếm List bị bọc mảng nên báo thừa 1 bản).

### Sau 1.60.22
Nhóm A: PASS 17, SKIP 7. T-H17 đã viết và PASS (tiến trình powershell do test mở).

## Kết quả chạy nhóm C, chặng 1 (2026-12-18, VbaSync 1.60.22, Excel thật chạy ẩn)
Script `test/auto/GroupC.ps1`: dựng fixture .xlsm bằng một instance Excel riêng (có Module, Class, UserForm), gọi `ExcelHost` thật qua reflection, và dựng `MainForm` ngoài màn hình (Location -20000) để chạy `StartImport` thật, tự bấm Có ở các hộp thoại. Không hiện cửa sổ nào, không đụng Excel của người dùng (lúc chạy không có EXCEL.EXE nào khác). Chụp và khôi phục cả `%APPDATA%\VbaSync` (settings, recent). **8 PASS, 0 FAIL.**

| Mã | Kết quả | Ghi nhận |
|---|---|---|
| T-G00 | PASS | dựng được fixture (Excel đã bật Trust access to VBA project) |
| T-G01 | PASS | Export hai lần: file text giống nhau, Overwrites = 0, có `.frx` |
| T-G02 | PASS | sửa Mod1.bas, Import qua ExcelHost: compile chạy không lỗi, manifest Không đổi, Export lại thấy code mới |
| T-G03 | PASS | `StartImport` thật qua MainForm: file VBA được ghi, backup có, không bị báo nhầm "file bị đổi" (kiểm tra giờ ghi của 1.60.14 không báo sai với Excel) |
| T-G04 | PASS | H-09: file ReadOnly báo ngay, không tạo backup |
| T-G05 | PASS | H-07: đổi giờ ghi file gốc giữa chừng, Import dừng, manifest và file giữ nguyên |
| T-G06 | PASS | H-13: khóa manifest, thông báo "Import xong, lỗi manifest", file VBA đã ghi |
| T-G99 | PASS | không còn EXCEL.EXE mới sau khi chạy |

Phát hiện phụ:
- Excel xuất `.frx` không ổn định: cùng một UserForm, mỗi lần Export khác nhau 7-8 byte (cùng kích thước 2584). Hệ quả cho C-09: nếu theo dõi `.frx` bằng hash byte thì mỗi lần Export sẽ báo "Đã sửa" giả. Cần cách so khác (bỏ qua vùng đổi hoặc hash phần nội dung) trước khi làm C-09.
- Lần chạy đầu của script để lại mục thừa trong `recent.json` (do chỉ sao lưu settings.json); đã dọn tay và script giờ sao lưu cả thư mục.

Chưa làm trong chặng 1: H-01 (gõ mật khẩu, Notepad giành focus) và H-02 vì cần fixture khóa mật khẩu VBA: Excel không cho đặt mật khẩu project bằng object model, phải điều khiển hộp thoại; chưa kiểm chứng. Word và BricsCAD cũng chưa chạy.

## Kết quả chạy nhóm C, chặng 2 (VbaSync 1.60.23, Excel thật chạy ẩn)
GroupC giờ 12 PASS (GroupA 17 PASS/7 SKIP, GroupB 8 PASS/7 SKIP không đổi). `AppData` giữ nguyên, không sót EXCEL.EXE.

| Mã | Kết quả | Ghi nhận |
|---|---|---|
| T-G07 | FAIL rồi PASS | **Lỗi thật H-11**: trước 1.60.23, Export file đặt mật khẩu mở treo 63.9 giây không hộp thoại nào (phải Hủy). Sau sửa: hiện hộp hỏi mật khẩu, Hủy thì báo rõ sau 4.5 giây |
| T-G07b | PASS | nhập đúng mật khẩu: Export đủ Mod1.bas, Cls1.cls, frmTest.frm |
| T-G08 | PASS | Excel treo (mở file mã hóa không có hàm hỏi), Hủy + watchdog 3 giây: `KillRegistered` dừng đúng 1 tiến trình, 3.1 giây, không sót |
| T-G09 | PASS | như T-G08 nhưng ép `GetPid` = 0 (H-10): vẫn dừng được, 3.1 giây, không sót |

Chưa kiểm chứng: lúc `GetPid` = 0 thật, `ResolvePid` có lấy đúng PID thay thế hay không (T-G09 ép cờ ở `GetPid` nên `ResolvePid` tìm tiến trình mới duy nhất rồi đăng ký, đó là đường được chạy; chưa thử trường hợp có Excel của người dùng khởi động cùng lúc). Word và BricsCAD chưa chạy.

## Kết quả chạy nhóm D, chặng 3: đo U-11..U-14, U-16 (VbaSync 1.60.24)
Script ``test/auto/GroupD.ps1`` (không cần Excel): dựng form ngoài màn hình, đo ``GetGuiResources`` và handle sau GC (3 lần Collect). **6 PASS** sau khi sửa (trước khi sửa: T-U13 và T-U16 FAIL, T-U12b FAIL nay vẫn ghi nhận).

| Mã | Đo được | Kết luận |
|---|---|---|
| T-U11 | MessageDialog x300: GDI 43->43, USER 77->77, handle -1; StaleFilesDialog x100 và SettingsForm x100: GDI +0, USER +0, handle -1 | Không rò, không cần sửa |
| T-U12 | PreviewForm x30: GDI +0, USER +0, handle -11 | Không rò |
| T-U12b | 3 Preview mở cùng lúc đều ở 208,78 | Chồng khít (vị trí nhớ lần trước). Hành vi mong muốn chưa chốt (chặng 4); đề xuất xếp lệch 32 px khi đã có Preview khác đang mở |
| T-U13 | trước: 2000 file thật, 100 lần HandleDragOver = 7016 ms (70 ms/lần); sau: lần đầu 126-135 ms, 99 lần lặp ~70 ms tổng (<1 ms/lần) | **Lỗi thật, đã sửa 1.60.24** (cache kết quả DropPlanner theo key). Ảnh hưởng chủ yếu khi kéo hàng nghìn file; kéo 1-2 file không thấy khác biệt |
| T-U14 | ScanFolder 20000 file: 62-67 ms; SetCard 6-58 ms; thư mục không quyền (deny ACL) và không tồn tại: không ném | Không cần sửa. Quét vẫn trên luồng UI nhưng dưới ngưỡng 300 ms với 20000 file (ổ SSD/cache nóng); ổ mạng chậm chưa đo |
| T-U16 | dlg đóng ngay sau Shown: MainForm.Visible = False | **Lỗi thật (tái hiện bằng form giả đóng ngay), đã sửa 1.60.24**. Chưa chứng minh được luồng thật của CompareForm có thể đóng đủ nhanh để gặp lỗi, nên mức ảnh hưởng thực tế nhỏ |

Giới hạn của phép đo: chưa kéo thả thật bằng chuột (DragEventArgs dựng tay); ổ mạng chậm và ổ HDD chưa đo; handle .NET đã Dispose trong script nhưng không đo bộ nhớ managed.

## Kết quả chặng 4 (VbaSync 1.60.25)
GroupA 17 PASS/7 SKIP, GroupB 8 PASS/7 SKIP, GroupC 12 PASS, GroupD 9 PASS. ``AppData`` giữ nguyên, không sót EXCEL.EXE.

| Mã | Quyết định | Kết quả |
|---|---|---|
| H-16 | giữ nguyên | không làm |
| C-09 | giữ nguyên (không theo dõi .frx) | không làm |
| H-18 | chỉ ghi nhận | chưa tái hiện, chưa kiểm chứng |
| H-19 (T-H19) | từ chối khi Compare bận | PASS |
| H-20 (T-H20) | kiểm tra trước Import | PASS; phát hiện Excel nhận Error/Property/Class/Step/Name/Time/Object/Application/Err làm tên component nên không chặn |
| C-21 (T-C21) | kiểm tra trước, báo rõ | PASS (334 ký tự báo, đường dẫn ngắn không báo) |
| U-12 (T-U12b) | xếp lệch 32 px | PASS: 208,78 / 240,110 / 272,142, vị trí nhớ giữ 208,78 |

Giới hạn: T-H19 đặt cờ bận của ComparePanel bằng reflection (chưa chạy Compare thật chậm); T-C21 kiểm hàm PathCheck, chưa tạo cây thư mục sâu thật; U-12 chưa thử bằng chuột.

## Kết quả nhóm E: H-01, H-02 (VbaSync 1.60.25, Excel thật, không đổi code)
Script `test/auto/GroupE.ps1` (mặc định dùng bản sao `test/samples/FEV案件管理システム.xlsm`, project VBA đang khóa: `Protection` = 1). Mật khẩu thử là chuỗi giả sai, nên **đường đúng mật khẩu chưa chạy** (không có mật khẩu thật). Script hiện một cửa sổ thử "VbaSync-canary" để giả làm ứng dụng của người dùng. **5 PASS.** Chạy lại T-K02/T-K03 hai lần cho kết quả giống nhau. File mẫu, `%APPDATA%\VbaSync` giữ nguyên, không sót EXCEL.EXE.

| Mã | Kết quả | Số đo |
|---|---|---|
| T-K01 (H-02) | PASS | Hộp thoại #32770 có sẵn của tiến trình không bị `DialogWatcher` đóng, không bị đọc chữ; hộp thoại mới sau khi watcher chạy bị đóng và đọc được. Thử trên tiến trình của chính script (không dùng BricsCAD) |
| T-K02 | PASS | Export file khóa, mật khẩu sai: hỏi đúng 3 lần, báo "Nhập sai mật khẩu 3 lần, đã dừng" sau 10-11 giây, không sót Excel |
| T-K03 (H-01) | PASS | Cửa sổ khác cướp focus liên tục (34-35 lần thành công lúc hộp mật khẩu đang hiện): 0 ký tự và không Enter nào lọt sang cửa sổ đó; Export dừng sau 8,5 giây với thông báo "Không điều khiển được hộp thoại mật khẩu của Excel" |
| T-K04 | PASS | Đối chứng: `NativeWin.TypeText` với đích không phải foreground trả False và không gõ; với đích đúng foreground gõ được (cửa sổ thử nhận "abc"), chứng tỏ cửa sổ thử bắt được phím |

Giới hạn: H-02 chỉ kiểm logic `DialogWatcher` với tiến trình giả lập, chưa chạy trên BricsCAD thật (không mở .dvb). H-01 còn một khe nhỏ giữa lúc kiểm foreground và lúc gửi phím từng ký tự (không đo được bằng script); đường đúng mật khẩu và Word chưa thử. Lần chạy đầu của T-K02 ngay sau T-K01 từng thất bại vì hộp thoại thử của T-K01 còn chiếm foreground; chạy riêng thì đạt.

## Kết quả nhóm F: BricsCAD thật (VbaSync 1.60.25, BricsCAD V19 ja_JP x86, không đổi code)
Script ``test/auto/GroupF.ps1``: gọi ``CadHost`` thật, chỉ trên BẢN SAO ``test/samples/QASProject.dvb`` (64 component) trong thư mục tạm; nếu máy đang có tiến trình bricscad của người dùng thì cả nhóm SKIP. **6 PASS.** File mẫu, ``%APPDATA%\VbaSync`` giữ nguyên, không sót tiến trình bricscad, ``FDIS.DVB`` thật của người dùng không bị đổi (kiểm ngày ghi).

| Mã | Kết quả | Số đo |
|---|---|---|
| T-F01 | PASS | Export 64 component (Module 44, UserForm 18, Class 1, Document 1) trong 10-15 giây gồm cả thời gian khởi động BricsCAD; BricsCAD tự đóng; bản sao không đổi |
| T-F02 | PASS | Export hai lần: file text giống nhau (không tính .frx), Overwrites = 0 |
| T-F03 | PASS | Import vào bản sao tạm: file .dvb đưa vào không bị ghi, bản sao tạm khác gốc, compile ``Ran=True HasError=False``, Export lại thấy hàm mới (12 giây) |
| T-F04 | PASS | Import code sai cú pháp: compile ``HasError=True``, ``Compile error: Syntax error``, vị trí lỗi báo đúng module/dòng; hộp thoại lỗi bị đóng, không treo, BricsCAD tự đóng (12,5 giây) |
| T-F05 | PASS | Hủy khi BricsCAD đang khởi động (3,5 giây sau khi bắt đầu): dừng trong 3 giây bằng ``HostCancelException``, không sót tiến trình |
| T-F06 | PASS | **BricsCAD đang mở sẵn** (do test tự mở ở tiến trình riêng, đã nạp một project): Export rồi Import (có lỗi compile) không đóng BricsCAD đó, danh sách project của nó giữ nguyên, project do VbaSync nạp được gỡ, compile vẫn phát hiện lỗi |

Phát hiện: BricsCAD mỗi lần khởi động tự nạp ``C:\fdis\_Bricscad\DVB\FDIS.DVB`` (project khởi động của người dùng). Test và VbaSync không ghi gì vào file đó (ngày ghi không đổi) và BricsCAD đóng không lưu.
Phát hiện phụ (lỗi của chính script, không phải của app): giữ "người dùng" và CadHost trong cùng một tiến trình PowerShell làm danh sách project đọc ra rỗng, vì CadHost giải phóng đối tượng COM dùng chung; phần "người dùng" phải chạy ở tiến trình riêng. Trong app thật hai việc ở hai tiến trình khác nhau nên không gặp.
Giới hạn: chỉ BricsCAD V19 x86; chưa thử khi người dùng mở cửa sổ BricsCAD mới đúng lúc VbaSync đang chờ khởi động; hộp thoại của người dùng đang mở sẵn trong BricsCAD chưa dựng được để thử ``DialogWatcher`` (chỉ chứng minh danh sách project và tiến trình giữ nguyên); khôi phục backup (UnloadDVB/LoadDVB) và project CAD khóa mật khẩu chưa chạy.

### Kết quả nhóm G (BricsCAD thật, tình huống còn lại)

Script ``test/auto/GroupG.ps1``: gọi ``CadHost``, ``BackupService``, ``CompareService`` thật, chỉ trên BẢN SAO ``QASProject.dvb`` trong thư mục tạm; "BricsCAD của người dùng" do test tự mở ở tiến trình riêng (chỉ dừng đúng PID đó). Máy có bricscad thật của người dùng thì cả nhóm SKIP. **4 PASS, 1 SKIP.** Sau chạy: ``FDIS.DVB`` không đổi ngày ghi, file mẫu không đổi, không sót bricscad, ``%APPDATA%\VbaSync`` giữ nguyên.

| Mã | Kết quả | Số đo |
|---|---|---|
| T-G01 | PASS | Khôi phục backup CAD: chưa có BricsCAD thì ``UnloadIfLoaded`` trả False trong 0 giây và không mở BricsCAD; file chưa nạp thì không gỡ gì; file đang nạp thì gỡ đúng project đó (project khác giữ nguyên), ``Backup.Restore`` ghi đè đúng bản backup (hash bằng bản gốc) và tạo backup an toàn, ``Reload`` nạp lại (đọc được 64 component), BricsCAD không bị đóng. File đang nạp không bị khóa độc quyền |
| T-G02 | SKIP | Cần file .dvb khóa mật khẩu (``-LockedDvb``). Đã quét 88 file .dvb thật của máy (bản sao, dưới 1,6 MB): cả 88 đều ``Protection=0``, không file nào khóa; không dựng được file khóa bằng cách ghép dòng CMG/DPB/GC (độ dài khác nhau) |
| T-G03 | PASS | Người dùng mở thêm BricsCAD 2,5 giây sau khi VbaSync bắt đầu mở: Export xong 64 component sau 21 giây, BricsCAD của người dùng còn chạy, không bị nạp project của VbaSync. Log không có dòng "skipped a BricsCAD window" nên chưa gặp tình huống cửa sổ kia đăng ký COM trước (cửa sổ VbaSync đã sẵn sàng sau 8 giây) |
| T-G03b | PASS | Người dùng mở BricsCAD trước, VbaSync Export ngay sau 1,5 giây: báo ngay (0,3 giây) "BricsCAD đang mở nhưng chưa cho điều khiển từ bên ngoài... hãy đợi", không treo, không đóng BricsCAD đó |
| T-G04 | PASS | Compare hai .dvb (A và B đã Import thêm một hàm): không có BricsCAD người dùng 12 giây, có BricsCAD đang nạp A 2 giây; kết quả giống hệt (Different=3 Same=61), project A của người dùng vẫn nạp, project B được gỡ, số project không đổi |

Phát hiện phụ: sau Import một module vào .dvb, hai UserForm không được sửa (TeikakuInputFrm, HBreakerInputFrm) cũng bị Compare báo Different vì VBE đổi hoa/thường tên biến (``LST1`` thành ``Lst1``), cùng số dòng. Import rỗng (không module nào) thì không đổi. Đây là hành vi của BricsCAD VBE, không phải lỗi so sánh.
Lưu ý trình tự: VbaSync tự đóng BricsCAD của nó bằng ``Quit``; trong T-G03 log ghi "stopped BricsCAD launched by VbaSync" (dừng theo PID sau thời hạn đợi) thay vì "closed", chưa tìm hiểu vì sao.
Giới hạn: chỉ BricsCAD V19 x86; project CAD khóa mật khẩu chưa chạy được (không có file mẫu khóa); chưa thử khôi phục khi project đang có thay đổi chưa lưu hay đang mở form/cửa sổ code; cửa sổ BricsCAD của người dùng đăng ký COM trước cửa sổ VbaSync chưa tái hiện được.
### Nhóm H (Word thật): script đã viết, chưa hoàn tất

``test/auto/GroupH.ps1`` (T-H01..T-H09). Đã chạy được và đạt: T-H01 Export .docm (14 component, 6 giây), T-H02 Export hai lần giống nhau, T-H03 Import vào bản sao tạm (compile chạy không lỗi, Export lại thấy hàm mới), T-H04 code sai cú pháp (compile báo "構文エラー" kèm module/dòng), T-H05 Hủy khi Word đang khởi động (3 giây), T-H06 Word đang mở sẵn (file đang mở bị chặn rõ ràng, file khác Export/Import được, Word đó không bị đóng), T-H07 file .doc (Export 14 component, ConvertToTemp ra .docx). **T-H08 (file đặt mật khẩu mở) bị treo ở bước dựng fixture** (``SaveAs2`` sau khi đặt ``Password`` trong chính script, trước khi gọi WordHost), chưa chạy tới phần kiểm tra app; T-H09 (project VBA Word khóa) SKIP vì chưa có file khóa. Chưa kết luận gì về WordHost với file đặt mật khẩu mở.