# CLAUDE.md — FEV システム 作業ルール

## 基本ルール
- コード内コメント・MsgBox → **日本語** / Claude との会話 → **ベトナム語**
- **修正した function/sub のみ返す** — full file は明示的に要求された場合のみ
- コメント追加・リファクタ・フォーマット変更は **confirm なしで行わない**
- 複数の design choice → **コード前に必ず confirm**

## VBA 規約
- `Select` / `Activate` 禁止 / `MsgBox` は常に `vbSystemModal`
- DB: `GetSharedConnection()` / `ReleaseSharedConnection()` (引数なし)
- パラメータ: `Parameters.Refresh` 禁止 → `.Parameters.Append .CreateParameter(...)` を使用
- Output パラメータ: `.Parameters("@Name").Value` (Execute後) / 小数型: `NumericScale` / `Precision` も設定
- エラー処理パターン:
  ```vb
  On Error GoTo ErrHandle
  GoTo Cleanup
  ErrHandle: MsgBox Err.Description, vbCritical + vbSystemModal
  Cleanup:
      ' rs/cmd を Close/Nothing
      Call ReleaseSharedConnection
  ```
- ListView col1 は常に `lvwColumnLeft` (右揃え→ Error 35604)
- 四捨五入は `WorksheetFunction.Round` — VBA の `Round` は銀行丸め (M_社員収支グラフ: `Round2`)
- Dictionary の Variant 値 (`dict(k)("x")`) を `ByRef ... As Double` 引数へ直接渡さない (ByRef argument type mismatch) → `Dim d As Double: d = CDbl(...)` を経由する

## SQL 規約
- SP のみ (inline SQL 禁止) / `SET NOCOUNT ON / XACT_ABORT ON → TRY → TRAN → COMMIT → CATCH → ROLLBACK`
- **例外**: `monthly_incexp` のみ soft delete (`is_deleted BIT`)

---

## シート・定数クイックリファレンス

| 変数 | シート | 用途 |
|---|---|---|
| `SD` | 処理データ | マスター設定 / R最初行=3 |
| `SA` | 管理 | 収支グラフ出力先 |
| `SI` | 受付台帳 | 案件・受注データ |
| `SP` | DEV設定 | SP_DEPART / excelDic ソース |
| `ST` | 勤務設定 | 勤怠・Named Range |

**SD 主要列:** HAI=2 / SEIBUN=12 / KAIHATSU=22 / UNIT_PRICE=47 / LOCKDAY=51 / DATE_YEAR_START=53 / TARGET_INCOME=55 / HOLIDAYLIST=100

**SP_DEPART:** DEPT_CODE=col84 (DSN/DEV/EST/HFD) / BUSINESS=col86 (設計/開発/積算/北古川)
⚠️ non-breaking space (Asc=-96) は `Trim()` で除去不可 → `InStr`=0 の原因

---

## 重要パターン・注意点

### BuildDynamicExportArrayForWork
```vb
' ❌ AutoFilter 有効時に hidden row を無視する
lngLastRowSI = SI.Cells(SI.Rows.Count, 1).End(xlUp).row
' ✅ AutoFilter の影響を受けない
lngLastRowSI = SI.UsedRange.row + SI.UsedRange.Rows.Count - 1
```

### DrawCompanyChart — IsFiltered 順序
高インデックス → 低インデックスの順で呼ぶ (Excel が再インデックスするため)
```vb
sc(12).IsFiltered = True  ' → sc(11) → sc(10) → sc(9) → sc(7) → sc(6) → sc(5)
```
sc(13) 達成率は常時表示 — IsFiltered しない

### CountWorkingDays (E_操作)
`dtFrom~dtTo` に本日が含まれる場合 `dtEffectiveTo = Date` で補正 (未来日をカウントしない)

### MN_CLR_* 定数 (M_社員収支グラフ)
`MN_CLR_INCOME=7816451` / `MN_CLR_EXPENSE=6842840` / `MN_CLR_WARNING=255`
⚠️ `MN_CLR_LABEL` は存在しない (旧 md の誤記)

---

## 締め日 CSV 実データによる月境界計算 (S39)

- `GetLockDayArray()` (E_操作): FEV締め日CSV → `Date()` 配列
- `GetActualCloseDay(strYM, arrLockDays, intFallback)` (M_社員) / `GetActualCloseDayByYM` (M_会社): 各月の実際の締め日を取得
- `GetPeriodBoundaries` に `arrLockDays()` 追加 / 各Export関数に `arrLockDays` 伝播
- `DEBUG_CLOSEDAY As Boolean = False`: True で年別出力時に月境界を Debug.Print

## 期間選択コンボ (S39 — Frm_3/4/6)

| フォーム | コントロール | 条件 |
|---|---|---|
| Frm_3/4 | `cmbLockPeriod` | 月集計用 |
| Frm_4/6 | `cmbFiscalYear` | 年集計用 |

- Frm_4 初期化順序: `LoadFiscalYearCombo` → `LoadLockPeriodCombo` (最後が txt を設定)
- `m_bLoadingCombo`: Change 多重発火防止フラグ

---

## インボイス発行済ログ (S41-S43 — B_発注処理)

- `ImportInvoiceXlsx`: xlsx選択 → col2 → `Like "FEV-####-???-*"` / `FVN-*` → Dictionary重複排除 → `m_dictInvoice` → `Frm_8InvoiceImport.Show`
- `m_dictInvoice` (Private) + `GetInvoiceDict()` + `ClearInvoiceDict()`: フォームとのデータ受け渡し
- `Frm_8InvoiceImport`: txtEndDay(DTPicker) / txtName / lbOrderCount / txtFileName(Locked=True) / cmdImport / cmdCancel
  - `.Show` 前: `txtFileName.value = Mid(strFilePath, InStrRev(strFilePath, "\") + 1)`
  - cmdImport: `strTime = Format(txtEndDay, "yyyy/mm/dd")` → `WriteMultiLogToCSV(..., strTime)`
- `WriteMultiLogToCSV(strUserName, arrOrderNums, Action, Remarks, Optional strTime="")`:
  - 1回のOpen/Close で一括書込 / `LOF(FileNo)=0` でヘッダー判定
  - `strTime` 指定時: `strDateTime = strTime & " " & Format(Now+dblDiffClock/24, "hh:nn:ss")`

---

## 他の作業 (work_ot=0, hatchuno='') 承認フロー (S44)

### 設計方針
| 条件 | 種別 | status |
|---|---|---|
| `work_ot=0 AND hatchuno 値あり` | 通常定時 | NULL — 承認不要 |
| `work_ot=0 AND hatchuno=''` | 他の作業 | 0/1/2 — 承認フロー |
| `work_ot IN (1,2)` | 残業/休日 | 0/1/2 — 承認フロー |

### CK_work_logs_status (新)
```sql
CHECK (
    (work_ot=0 AND NULLIF(LTRIM(RTRIM(hatchuno)),'') IS NOT NULL AND status IS NULL)
    OR (work_ot=0 AND NULLIF(LTRIM(RTRIM(hatchuno)),'') IS NULL AND (status IS NULL OR status IN (0,1,2)))
    OR (work_ot IN (1,2) AND status IN (0,1,2))
)
```

### 共通 WHERE パターン (GetAllByStatus / GetByDate / GetByMonth / UpdateStatusBatch)
```sql
WHERE (work_ot > 0 OR (work_ot=0 AND NULLIF(LTRIM(RTRIM(hatchuno)), N'') IS NULL))
```

### SP_WorkLogs_Insert
```sql
DECLARE @IsOtherWork BIT = 0;
IF @WorkOt=0 AND NULLIF(LTRIM(RTRIM(@Hatchuno)),'') IS NULL SET @IsOtherWork=1;
IF @WorkOt>0 OR @IsOtherWork=1 SET @NewStatus=0; ELSE SET @NewStatus=NULL;
```

### VBA — Frm_0WorkLog
- `LoadTodayFromDB`: `bIsOtherWork = (intWorkOt=0 And Len(Trim(OrderNumber))=0)` → status表示条件に `Or bIsOtherWork`
- `DeleteRemovedRecords`: ElseIf で hatchuno='' を `"|0"` として追加 (Or条件だと重複PK violation)
  ```vb
  If Len(Trim(oItem.Text)) > 0 Then
      strKeepKeys = strKeepKeys & Trim(oItem.Text) & "|" & intOtItem
  ElseIf intOtItem = 0 Then
      strKeepKeys = strKeepKeys & "|0"
  End If
  ```
- `CheckNippouWarning`: `bHasOtherPending = (arrHours(5)="1")` → True なら `GoTo NextDay` (承認待ち中は誤警告を避ける)

### VBA — Frm_2Approval
- `PopulateOtRequests`: `strHatchuno="" And intSt=0` → `vbRed` (申請中) / 承認済・却下は通常OTと同色
- `lstOTRegister_DblClick`: hatchuno='' → `lbOrderNumber=""` / `lbIdNumber=work_id(Tag)` → Frm_JobDetails の `SetupFormNoOrderNumber+LoadWorkLogToFormID`
- `LoadOtMonthCalendar`: `If IsNull(rs("status").value) Then GoTo NextOTRecord`

### SP_GetPendingApprovalsCount → GET_PENDINGSQL_ALL
- `pending_ot_count` / `pending_other_count` / `pending_leave_count` / `total_pending_count`
- 表示: `"残業:N件 / 他の作業:N件 / 休暇:N件"`

---

## バックアップ管理 (S45)

```sql
-- 1_Creat_DB_* / 3_Creat_TB_* 先頭に追加
USE master;
EXEC master.dbo.SP_BackupAttendance;
GO
```
- `master` DB に格納 / DB存在確認+BACKUP+VERIFYONLY / Express対応(COMPRESSION不使用)
- ファイル名: `C:\mssql\ATTENDANCE_MYSERVER_YYYYMMDD.bak` / `FORMAT, INIT` で競合回避
- VBS(`SVR_BackupATTENDANCE.vbs`) から SQLCMD 経由で `BACKUP_ATTENDANCE.sql` を実行

## Frm_8InvoiceImport — txtEndDay 初期値算出 (S46)

- `m_dtSuggestEndDay As Date` (B_発注処理 モジュールレベル Private)
- `ImportInvoiceXlsx` 先頭で **`m_dtSuggestEndDay = 0` リセット** (前回値キャリオーバー防止)
- wbSrc が開いている間に col13(完了確認日) の最大日 `dtMaxCol13` を収集
- `GetLockDayPeriodList()` の各期間 `[dtStart, dtEnd]` と照合 → マッチした `dtEnd` を `m_dtSuggestEndDay` に保存
- マッチなし or col13データなし → fallback: `m_dtSuggestEndDay = Date` (今日)
- `GetSuggestEndDay() As Date`: accessor — `Frm_8InvoiceImport.UserForm_Initialize` で使用
  ```vb
  txtEndDay.value = GetSuggestEndDay()
  ```

## SHOW_OFFDATEPEOPLE — 不在日行のソート (S46)

`<不在日>` 行は `X完了予定 = 0` を設定することで `結合表示` の Sort ascending で必ずグループ先頭に来る:
```vb
Cells(tempYKS, 工程表.X作業内容).value = "<不在日>"
Cells(tempYKS, 工程表.X開始予定).value = 1
Cells(tempYKS, 工程表.X完了予定).value = 0   ' ← Sort先頭化
```

## LoadWorkLogToLstMonth — 未来日 warning 除外 (S46)

`lbNippouNotification` の警告チェック: `CheckNippouWarning` と基準を統一し、**未来日は bWarning 対象外**:
```vb
If Not bIsHoliday Then
    If dtCurrent < Date Then   ' ← 追加: 未来日はスキップ
        If bLeaveApproved Then ... Else ...
    End If
End If
```
⚠️ データなし分岐(`Else`)はもともと `If dtCurrent < Date Then` があるので変更不要

## SORT_SAGYOUPEOPLE — 完了予定日 sort key (S45)
```
sort key: "grp_isMulti_ord_YYYYMMDD|名前"
```
- `arrSI` を引数に追加 / MOJI caller も更新
- SI col14 (完了予定) を `COL_SORTROW` 経由で取得 / 配制分は `GetTeamValue` で分解
- 日付なし → `"99991231"` (末尾) / ⚠️ `結合表示` の `.Sort` が最終表示順を決定

---

## Mod_CloudSync — Google Drive ZIP Upload (S48 / S50 コード照合済み)

### 現行構成 (Mod_CloudSync.txt を直接確認)

| 項目 | 内容 |
|---|---|
| 認証 | **Service Account** — `GetValidAccessToken()` → `GetServiceAccountToken(sSaJsonPath)` / JSON = `fileDic("FEV同期INI")\fev-gdrive-sync.json` / PowerShell (WScript.Shell.Exec) で JWT(RS256)署名 / `m_sSaToken` + `m_dSaExpiry` でキャッシュ (5分バッファ) |
| Drive FolderId | `fileDic("FEV同期フォルダID")` (SYシート参照なし) |
| 進捗表示 | `UploadProgress(pct, msg)` → `Frm_Data.lbStatus.Caption` + `Frm_Progress` (ProgressBar1 / FrameRun) / 開始時 `Frm_Data.Hide` → `Frm_Progress.Show vbModeless` / 終了時 `Frm_Data.m_blnResuming = True` → `Frm_Data.Show` |
| 戻り値 | shareLink 文字列 (失敗時 `""`) / `sFolder` は呼び出し元から受け取る |
| Flag | `GetOrCreateFlagFolder` / `UploadFlagToDrive`: Drive の `Flag/` サブフォルダに ZIP と同名 .txt (日本側 GDriveSync 検出用) |
| ログ | `LogMsg` → SD `COL_SYNCTIME` / `COL_SYNCLOG` / `ClearLog` / `ExportSyncLogToTxt(sZipPath)` で 1回だけ txt 出力 / **`LogLink` は廃止** (「発注番号: …」「共有リンク: …」を `LogMsg` で記録) |
| INI / UNC | `ExportIniFile` (DATA_SYNC.ini を UTF-8 BOMなしで `fileDic("FEV同期INI")` へ書出し) / `CopyConfigToSvr` → `CopyFolderToFolder(A, B, flgLog)` — **`FoldaChk(False)` = False (仙台サーバー到達不可) なら静かにスキップ (S50)** |
| fileDic キー | `FEV同期INI` / `FEV同期INIsvr` / `FEV同期ログ` / `FEV同期ログsvr` / `FEV同期フォルダID` / `完了_確認済` / `完了データ` |

### FunctionCursor_Before / After (Error 49)
`FunctionCursor_Before` は `Application.EnableEvents = False` にする。成功パスも必ず `ErrHandle:` を通し、
**MsgBox / `Frm_Data.Show` の前に `FunctionCursor_After`** を呼ぶこと
(EnableEvents=False のまま呼び出し元へ戻ると `txtLink = UploadFolderToDrive(...)` の TextBox 代入で 実行時エラー 49)

### ⚠️ Application.Wait 使用について
`Sleep(kernel32) + DoEvents` が理想だが現状 `Application.Wait` を使用。
"Not Responding" 問題が発生した場合は切り替えること。

### Public関数
```vb
UploadFolderToDrive(sFolder As String) As String             ' メイン。戻り値=shareLink or ""
ExportIniFile()                                              ' DATA_SYNC.ini 書出し
CopyConfigToSvr()                                            ' CopyFolderToFolder(FEV同期INI → FEV同期INIsvr, False)
CopyFolderToFolder(strPathA, strPathB, flgLog) As Boolean    ' FoldaChk(False)=False → スキップ
ClearLog()                                                   ' SD同期列クリア（COL_SYNCTIME〜COL_SYNCLOG）
```

### ZipFolder — 実装ルール（S48）
- PowerShell は `Shell ... vbMinimizedNoFocus` で起動（`vbHide` 禁止 → AV誤検知）
- `.ps1` + `.done` 一時ファイル方式（COM deadlock 回避）
- **`Compress-Archive` 禁止** — `[` `]` 含むパス（例: `_[重要]完了ファイル`）でワイルドカード展開が起き ZIP生成失敗
- **`[System.IO.Compression.ZipFile]::CreateFromDirectory` を使用**:
  - `.NET` レベルでパスを扱うため特殊文字の影響なし
  - `CompressionLevel::Fastest` — `.dwg`/`.xlsm`/`.pdf` は既圧縮のため `Optimal` との差は1-3%
  - `includeBaseDirectory=$true` — ZIP内に `FEV-2026-DEV-0036\...` の構造を保持
- polling は `Application.Wait 1秒×120回`

```powershell
# 生成される PS スクリプトのパターン
Add-Type -Assembly 'System.IO.Compression.FileSystem'
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    'C:\...\FEV-2026-DEV-0036',
    'C:\TEMP\FEV-2026-DEV-0036_20260922.zip',
    [System.IO.Compression.CompressionLevel]::Fastest,
    $true
)
```

### ExportSyncLogToTxt（S48）
- アップロード完了後に **1回だけ呼び出し** SD内容→txt一括出力
- 出力先: `fileDic("FEV同期ログ")` フォルダ（key を SP sheet に追加すること）
- ファイル名: ZIPと同名 `.txt`（例: `FEV-2026-DEV-0036_20260922_094430.txt`）
- フォルダ未存在時: `MkDirIfNotExist` で作成（`On Error GoTo ErrCreateFolder` でラップ必須）

### FormatFolderSize / FormatFileSize（S48）
```vb
' Long(2GB上限) → Currency(922TB対応)
' FileLen → FSO.GetFile.Size
' Dir("*.*") → Dir("*", vbNormal+vbHidden+vbSystem)
' FormatFileSize: Byte/KB/MB/GB の4段階
' GetFolderBytes: subfolder名を先収集してから再帰（Dir二重使用回避）
```

### SD シート定数（処理データ.COL_SYNC*）
- `COL_SYNCTIME` — タイムスタンプ列
- `COL_SYNCLOG`  — ログメッセージ列（共有リンクもここに記録）
- `COL_SYNCLINK` — **廃止**

---

## Frm_InputKotei — Join/Support mode 判定 (S48)

### UserForm_Activate での判定方法
`IsSupportTeamCol12` は **C_工程表専用**（strWorkType=col6 を渡す）。
`Frm_InputKotei.UserForm_Activate` では `HasCol12Prefix` で col12 prefix を直接読む:

```vb
blnHasHai    = HasCol12Prefix(strCol12Raw, "配")
blnHasSeibun = HasCol12Prefix(strCol12Raw, "制分")
blnHasDev    = HasCol12Prefix(strCol12Raw, "開発")
blnIsJoin    = (blnHasHai And blnHasSeibun And Not blnHasDev)
blnIsSupport = (blnHasDev And (blnHasHai Or blnHasSeibun))
```

### checkbox event fire 防止
`UserForm_Activate` 中に `.value` を代入すると `_Click` が発火する → guard 必須:
```vb
Private Sub chkJointTeam_Click()
    If m_blnActivating Then Exit Sub  ' ← 必須
    ...
Private Sub chkAllMember_Click()
    If m_blnActivating Then Exit Sub  ' ← 必須
    ...
```

### lbxName 選択復元 — exact match
`Like "*name*"` は部分一致誤マッチを起こす（例: "トゥアン" が "トゥアン(V)" にマッチ）。
`IsNameInPlusList` / `IsNameInCrossCol12` で完全一致チェックに統一:
```vb
' ❌ 禁止
strTeamName Like "*" & strItemName & "*"
' ✅ 使用
IsNameInPlusList(strItemName, strTeamName)      ' "A + B + C" 形式
IsNameInCrossCol12(strItemName, m_strCrossCol12) ' "配:A|制分:B" 形式
```

---

## Support Team Mode — 工程表 cross-team (S47)

### 概念定義

**Order (案件)** は必ず1つのチームに属する — `発注番号` から判定:
- `TOKEN3 = DSN/EST` → 設計側 (配Gr / 制分Gr)
- `TOKEN3 = DEV` → 開発側 (開発Gr)

**Owner team** = その order の発注番号が属するチーム
**Owner-team member** = owner team に所属するメンバー（通常の担当者）

**Cross-team member** = owner team とは **異なるチーム** のメンバーで、その案件を **支援** するために追加アサインされた人
- 例: DEV order (開発) に 設計チームの トゥアン(V) が支援参加
- 例: DSN order (設計) に 開発チームの トゥン が支援参加

**3つのモードの違い:**

| モード | 担当者構成 | 工程表での表示 | col12 format |
|---|---|---|---|
| **1-team** | owner team のみ | owner チームの工程表のみ | `"トゥン + シ"` (区切り `+`) |
| **Join team** | 設計内の 配Gr + 制分Gr が共同 | 設計工程表に両チームの行 | `"配:田中\|制分:アン"` (separator `\|`) |
| **Support** | owner team + **他チームの支援者** | owner工程表 + **支援者の工程表にも表示** | `"開発:トゥン\|配:トゥアン"` (separator `\|`) |

**Join team との本質的な違い:**
- Join team: 同じ **設計サイド** 内の2グループ (配Gr と 制分Gr) が協働 → `strWorkType="配制分"`
- Support: **設計サイド ↔ 開発サイド** をまたぐ支援 → `strWorkType ≠ "配制分"`

**支援される側 (cross-team member) の制約:**
- 支援先 order の工程表に自分の行が表示される → **進捗確認のみ**
- `btnKoutei_Click` で工程を変更しようとすると **ブロック** される
- `Frm_InputKotei` を開けるのは **owner team の工程表からのみ**

---

### 3モード識別 (Frm_InputKotei)
```
1-team : chkJointTeam=False & chkAllMember=False → col12 = "トゥン + シ"
Join   : chkJointTeam=True  & chkAllMember=False → col12 = "配:田中|制分:アン"  (strWorkType="配制分")
Support: chkJointTeam=False & chkAllMember=True  → col12 = "開発:トゥン|配:トゥアン"
```
同時 True なし。Frm_InputKotei の判定は col12 prefix 直接読み (S48 / 下記)。`IsSupportTeamCol12` は C_工程表専用で `strWorkType` を必ず渡すこと（配制分との混同防止）。

### IsSupportTeamCol12 の呼び出し (C_工程表 全8箇所)
```vb
IsSupportTeamCol12(strTanto, Group, strWorkType)          ' RUNKOTEI
IsSupportTeamCol12(strTanto, strOrderGroup, strWorkType)  ' MOJI / DrawGanttBar
```
`strWorkType="配制分"` → 即 False。`strWorkType` を省略してはいけない。

### Frm_InputKotei モジュール変数 (3個)
```vb
Private m_Group         As String   ' UserForm_Activate で確定したグループ
Private m_strCrossCol12 As String   ' cross-team パーツ "配:ビェン|制分:チャン"
Private m_blnActivating As Boolean  ' True 中は lbxName_Change を抑制
```
`m_blnActivating`: Activate 先頭 True / 末尾 False / lbxName_Change 先頭でガード
→ LoadAllMembersToLbx の `.Clear`/`.AddItem` イベントで `m_strCrossCol12` が上書きされるのを防ぐ

### AddStarOrdered (C_工程表)
```vb
' ※番号は必ず1回の AddStarOrdered で統一（2段呼び禁止）
Call AddStarOrdered(arrYA, arrYAHaiSeibun, arrYASupport, blnIndividual)
```
SK 上→下走査で初登場 YA に連番割り当て → 再走査で既存 `" ※n"` 除去後に書き込み。

### col12 format — GetTeamValue / SetTeamValue との関係
- `IsSupportTeamCol12=True` の row: `GetTeamValue(strTanto, strOrderGroup)` で owner part のみ取得
- `SetTeamValue` は Join team mode (配制分) 専用 — Support mode では `BuildSupportCol12` を使うこと
- cross-team row の STAD/ENDD: owner の col13/14 を直接使用（`GetTeamValue` で owner part を取得）

### NEW_KOUTEI block edit ロジック
```vb
' SK.Range("U1") のシートサイド vs order owner サイドを比較
' 不一致 → MsgBox + Exit Sub（逆チームの工程表からの edit をすべてブロック）
If strSheetGroup <> strOwnerSide Then Exit Sub
```
owner row を逆チームのシートで見ている場合もブロック対象。

---

## 集計期間の範囲チェック (S50 — E_操作 / Frm_4HoursExport / Frm_6AmountExport)

- `GetReportPeriodLimit(ByRef dtMin, ByRef dtMax) As Boolean` (E_操作)
  - 下限 = `GetFiscalYearList()` の最初の年度開始日 `(1, 2)` / 上限 = `GetLockDayArray()` のうち **`< Date` の最新の締め日** (未締めの月を含めない)
  - 制限なし (False): 締め日CSVなし / 締め済みの月なし / `dtMin > dtMax`
- `ConfirmReportPeriod(ByRef d1, ByRef d2, ByRef bChanged) As Boolean` (E_操作)
  - 範囲外なら MsgBox: **OK=範囲内に修正 (`bChanged=True`) / キャンセル=修正せず続行**
  - 期間全体が範囲外で修正不能な場合は 「このまま出力しますか?」(はい/いいえ) → いいえ=`False` (中止)
  - **入力欄 (txtStartDay / txtEndDay) の更新は呼び出し側**で行う (Frm_4: TextBox / Frm_6: DTPicker — どちらも Date を代入可)
- 呼び出し: `Frm_4HoursExport.cmdMonthlyReport_Click` / `cmdYearlyReport_Click` (`d1 > d2` チェック直後) / `Frm_6AmountExport.cmdAmountReport_Click`
- コンボ (`cmbLockPeriod` / `cmbFiscalYear`) は未変更 — 範囲外の選択はボタン押下時に警告
- ⚠️ 現年度の既定期間 (年度末が締め日) は 上限を超えるため、毎回この警告が出る (仕様)

## 収支グラフ — 売上目標・売上・達成率・稼働率 (M_社員収支グラフ / S50)

### 共通ヘルパー (Private)
| 関数 | 内容 |
|---|---|
| `Round2(dbl)` | `WorksheetFunction.Round(dbl, 2)` — 四捨五入 |
| `CalcTargetH(目標VND, 単価, 社員数, 対象人数, 月数)` | `Round2( Round2(目標 ÷ 単価 ÷ 社員数 × 対象人数) × 月数 )` — **月額を先に四捨五入してから月数を乗算** / 算出不可=0 |
| `GetMonthlyTargetH(dtFrom, dtTo, …, lngMemberCount)` | 月別用: 月数 = `BuildMonthArray(dtFrom, dtTo, arrTmp, Day(dtFrom))` → `CalcTargetH` / chart の line・右ラベル・`GetMonthlyCommonMax(SA, dblTargetH)` に使用 |
| `BuildKashorituText(実績H, 人数, dtFrom, dtTo)` | 稼働率の表示文字列 (年別/月別 共通 — 同じ入力なら同じ結果) |
| `SumNormalHours(dictMonths)` | 年別: 月別 Dictionary の **全キー** の `totalNormal` を合算 (arrMonths ではなく dict 全体) |

入力: `SD(R最初行, COL_TARGET_INCOME)` / `COL_UNIT_PRICE` / `Employee_GetActiveCount()`

### 計算式
| 項目 | 月別 `WriteTargetIncomeNoteMonthly` | 年別 `WriteTargetIncomeNoteYearly` |
|---|---|---|
| 売上目標 | `CalcTargetH(…, 月数=集計月数)` | `CalcTargetH(…, 月数=1)` (月額) |
| 売上 | 計上工数 + 未計上工数 (各 `Round2` → 合算 `Round2`) | 月平均売上 = `Round2( Round2(未計上+FVN+FEV) ÷ 集計月数 )` / 集計月数 = 支出列≠0 の行数 / 値は合計行から取得 |
| 達成率（%） | `Round2(売上 ÷ 売上目標 × 100)` | `Round2(月平均売上 ÷ 売上目標 × 100)` |
| 稼働率（%） | `BuildKashorituText(dictAgg.totalNormal, 人数, dtFrom, dtTo)` | `BuildKashorituText(SumNormalHours(dictMonths), 人数, dtFrom, dtTo)` |

**稼働率（%）＝ 実績工数 ÷ (人数 × 出勤日数 × 8時間)**
- 実績工数 = `totalNormal` = `work_ot=0` の **生時間** (定時+発注外 / 係数適用前 / 残業・休日出勤は含まない)
- 人数 = 個人=1 / チーム=`colEmpNos.Count` / 全社=`GetEmployeeNosByTeam("全社")` (SD_EMPLOYHAI/SEIBUN/KAIHATSU Named Range の和集合 — `Employee_GetActiveCount()` と一致しない場合あり)
- 出勤日数 = `CountWorkingDays(dtFrom, dtTo)` — **休暇は控除しない** (M_会社収支グラフ の稼働率と同定義 / 月別の標準工数表 `出勤時間(定時)` は休暇控除あり → 別物)
- 各値を `Round2` してから割り、結果も `Round2` (表示 `Format(x, "0.00")`)

### note の出力位置
- 月別: 支出表最終行 + 2 から 売上目標 / 売上 / 達成率 / 稼働率 (稼働率が算出不可なら3行) — **戻り値 = `lngTableEndRow + 2 + 行数`** を呼び出し側が `lngNextRow` に使う (ブロック間隔・背景・印刷範囲)
- 年別: 合計行 + 2 から 売上目標 / 月平均売上 / 達成率 / 稼働率 (稼働率は最後に書いた行の次行)
- note 全体は `売上目標 / 単価 / 社員数 > 0` のときのみ出力 (稼働率もこの条件に従う)
- 呼び出し側: ExportEmployeeMonthly / ExportTeamMonthly は `dictAgg(key)("totalNormal")` を `Double` 変数経由で渡す / ExportEmployeeYearly は `dictMonthly(strEmpNo)` (無ければ `Nothing`) / WriteYearlyTeamBlock は `dictTeamMonths`

### 未計上の定義 (月別 = 年別)
`LookupSIValues(…, dtFrom, dtTo)` — 期間は **集計期間**:
- FEV-*: `完了確認日` が空 **または集計期間外** → 実績=0 → 未計上 (係数適用後の個人工数)
- FVN-*: 計上工数 = 0 → 未計上
- 月別 `WriteIncomeTable` は合計で、年別 `BuildMiKeijoByWorkMonthDict` は **作業月別** に集計 (合計は一致)
- ⚠️ 旧: 年別は期間 2000〜2099 で判定 → 期間外に確認された案件の工数が 収入・未計上 のどちらにも入らず 月別と不一致だった
- 年別の未計上列は `dMK` を `dictMiKeijoByWorkMonth` で上書き (WriteYearlyEmployeeBlock)

### 月別 収入ラベル
`dblIncomeDisplayTotal = dblIncomeKeijo + dblIncomeMiKeijo` (積み上げ高さ = 凡例 = note の売上 と一致)。
旧 `If < 実績 Then = 実績` は削除済み。表の `実績工数(個人)` 合計列は別物 (計上+未計上 と一致しない場合あり)。

### 売上目標 line
- 月別: tmp col `CHART_TMP_COL+8` (収入・支出の2行とも `dblTargetH`) → Series 8 `xlLine` / 年別: tmp col +5 (`lngTmpCols = 5`) → `sc(5)`
- 色 `CLR_TGT_INC` (Public Const @ M_会社収支グラフ / 現行 `vbBlue`) / Weight 1.5 / `msoLineDash` / MarkerStyle なし
- ⚠️ `For Each s In .SeriesCollection` が全 series の線を非表示にするため、Series 8 は後で `.Format.line` を個別設定する (`.Visible = msoTrue`)
- 月別 右ラベル: `DrawChartCustomLabels(…, Optional dblTargetH)` が "売上目標" 行を追加
- 軸: `GetMonthlyCommonMax(ws, Optional dblExtraMax)` に目標を渡して軸上限に含める (年別の社員別は `GetYearlyCommonMax` に目標未反映 → 目標が軸を超えると線が切れる)
- 月別 Series 8 は **系列線のみ** (Trendlines 延長版は削除済み — `Trendlines` / `blnTrend` はコード内に存在しない)。2カテゴリ (収入/支出) のため線は両カラムの中心間のみ。**全幅延長 (Trendlines / 線 Shape) は採用しない** (複雑化のため見送り)。将来必要になれば `PlotArea.InsideLeft/Top/Width/Height` から線 Shape を描く方式 (`DrawYearlySumLabels` と同じ座標方式) を検討

### タイトル
チーム別 Export: `FEV収支一覧_工数_(<strTeamLabel>)月別` / `…年別` (社員別 Export は `FEV収支一覧_工数_月別` / `…年別` のまま)

## 工程表 ガントバー色 (C_工程表 DrawGanttBar / S50)

- 色: 個人=オレンジ (`COLOR_GANTT_RUNNING` / 完了済=青 `PASSED`) / チーム作業=薄色 (`COLOR_GANTT_TEAMRUNNING`=黄 / `TEAMPASSED`=薄青)
- `isTeamWork` 判定 (優先順):
  1. `blnSupportMode` (呼び出し側の `IsSupportTeamCol12`) → True
  2. col12 に `|` あり → `HasCol12Prefix` で 配+制分(開発なし)=Join / 開発+(配 or 制分)=Support → True
  3. 個人表示 (`SD.COL_GROUPVIEW`) かつ `arrYA` に YA あり (同一チーム内の複数担当) → True
  4. それ以外 → False (1名のみ = オレンジ)
- ⚠️ **col6 (`strWorkType="配制分"`) は判定に使わない** — dirty data で 1名担当でも黄色になった
- `arrYA` (RUNKOTEI): 個人表示で同一チーム複数担当の YA を追加 (AddStarOrdered の ※ 対象 + 上記3) — `ReDim Preserve arrYA(k)` / `arrYA(k) = YA` / `k = k + 1` の3行は **削除しない**
- `HasCol12Prefix(strCol12, strPrefix)`: C_工程表 **Public** (Frm_InputKotei にも Private 同名あり)

## 作業ログ・発注処理 (Frm_0WorkLog / B_発注処理 / H_ロボコピー / S48〜S50)

### Frm_0WorkLog
- **保留** (S48): `arrWorkCache(9)` = `INPUT_MEMO` (SI col21) / `RenderLstWork` Case0・Case1 は `InStr(arrWorkCache(9,i), "保留") > 0 → GoTo NextRow` (Case2 = chkShowAll は保留を含む) / `IsHoldInWorkCache` + `btnAdd_Click` で保留中は日報入力不可 (`InStr` を使う — 値は "保留中" もある)
- **休暇申請 午前/午後の分割** (S50): `ValidateDateRange(emp, 開始, 終了, intStartType, intEndType, bIsRenkyu)` が既存申請を **1回** 取得 (`Leave_GetByEmpAndYear`) → 日付ごとに bit-OR (終日=1 / AM=2 / PM=4) → `IsConflict(intExistBit, intNewOfday)`:
  新=終日(0) → 既存あれば競合 / 新=AM(1) → `(bit And 3) > 0` / 新=PM(2) → `(bit And 5) > 0` / 連休で開始日=終了日かつ AM≠PM は `intNewOfday = -1` で両区分をチェック
- **UserForm_Activate の重複呼出し** (S50): `cmbName = peopleNamePC` が `cmbName_Change` を発火し `LoadLeaveRequests` / `LoadWorkLogToLstMonth` を呼ぶため、Activate 末尾の同呼び出しはコメントアウト (`CheckNippouWarning` は `LoadWorkLogToLstMonth` 内 → 日報警告 MsgBox が2回出ていた)

### B_発注処理
- `UPDATE_STATUS`: `FoldaChk(True)` (冒頭 / `flgDevTest=False` 時) → `UpdateCompletedConfirmedStatus` → `CheckStatusMatchFolder` ×3 (`"取消_確認済"` / `"発注_受付済"` / `"完了"`) → `OptimizeCode_End` (`UpdateCompletedConfirmedStatus` 内の FoldaChk は削除)
- `GetStatusDict(strStatus)` / `CheckStatusMatchFolder(strStatus, strFolderKey)`: SI の処理状況=strStatus の発注番号が `fileDic(strFolderKey)` の CSV に存在するか (**Excel→フォルダ方向のみ**) / 不一致のときだけ MsgBox 「状況不一致」 / `Like ORDERNUMBER_KEY2 & "*"` (FVN-*) は対象外
- `UpdateCompletedConfirmedStatus`: `完了_確認済` の CSV row25 (確認日) が日付でない → 更新せず `strWarn` に集約し最後に MsgBox 1回 「確認日未記入」

### H_ロボコピー `CopyFolderWithRobocopy(strSrc, strDst, bMirror) As Boolean`
- 旧版 (`strLogSaveFolder` / `strLogDelFolder` 付・同期実行・exit code 判定) はコメントアウトで保持
- 新版: 確認 MsgBox → `WScript.Shell.Run "powershell.exe -NoExit -Command ...", 1, False` (**VBA はブロックしない**) → robocopy exit code ≤7 は緑「コピー成功 : 日時」/ ≥8 は赤「コピー失敗 : 日時」
- パスは **single quote** で囲む (`` `" `` エスケープだと コピー先が空になる) / `/NP` なし (ファイル別 % 表示) / ログファイル (`Robocopy_*.txt`) なし / 全件=`/MIR` / 差分=`/E /XO`
- 戻り値は「起動できたか」のみ — 呼び出し側 (`COPY_FILE` 等) は完了後の MsgBox / Explorer 起動を行わない

---

## GDriveSync — PowerShell / Google Drive 作業ルール

### ファイル構成ルール

- `GDriveSync.ps1` と `DATA_SYNC.ini` は**同一フォルダに配置** — スクリプトは `$MyInvocation` で INI を自動検索
- 出力ファイル (VBA): **UTF-8 BOM+CRLF** / Python `open(encoding='utf-8-sig')` で生成
- `bash cat << 'EOF'` での VBA ファイル生成 → **禁止** (BOM なし)

### PowerShell 禁止パターン

| 禁止 | 代替 |
|---|---|
| `PowerShell -Command "..."` | `-EncodedCommand`（Base64）または `-File script.ps1` |
| `Compress-Archive -Path "...\*"` | `Get-ChildItem -LiteralPath \| Compress-Archive` |
| `Expand-Archive` | `[System.IO.Compression.ZipFile]::ExtractToDirectory` — 特殊文字パス対応 |
| `RTrim($s, "\")` (PS には存在しない) | `.TrimEnd('\')` を使用 |

### VBA 追加禁止パターン (GDriveSync関連)

| 禁止 | 代替 |
|---|---|
| `RTrim(s, "\")` | `Right()`/`Left()` で末尾 `\` を除去 |
| `Shell.Application.BrowseForFolder` | `Application.FileDialog(msoFileDialogFolderPicker)` |

### Google Drive API 規約

- **ZIP アップロード**: multipart/related — メタデータ JSON + バイナリ本体
- **公開リンク**: `permissions.create` で `type=anyone / role=reader` → URL は `https://drive.google.com/uc?export=download&id={fileId}`
- **ファイル一覧**: `files.list?q='folderId' in parents` — `trashed=false` を必ず付ける
- **ファイルサイズ確認**: `files.get?fields=size` — ダウンロード後の整合性チェックに使用
- **DELETE**: Drive API v3 `files/{fileId}` DELETE — レスポンスボディなし（204）

### PowerShell 技術制約

- `Set-StrictMode -Version Latest` + `$ErrorActionPreference = "Stop"` を必ず先頭に設定
- `Invoke-RestMethod` / `Invoke-WebRequest` のタイムアウト: デフォルトは無制限 → 明示的に `-TimeoutSec` を指定
- UNC パスが到達不能の場合 → `LogDir` フォールバックは `DownloadDir` にログを書く（スクリプト停止しない）
- **ZIP 解凍**: `[System.IO.Compression.ZipFile]::ExtractToDirectory` を使用
  - 上書きが必要な場合は `ZipFile::OpenRead` + `ExtractToFile($entry, $path, $true)` でエントリごとに処理
- **ファイルサイズ比較**: Drive API `size` フィールドは文字列 → `[long]` キャストして比較
- `pending_delete.json` の読み書き: `ConvertTo-Json` / `ConvertFrom-Json` を使用、ファイル不在時は空配列扱い

### ログ規約 (GDriveSync)

```
[yyyy/MM/dd HH:mm:ss][LEVEL] メッセージ
```
- LEVEL: `INFO` / `WARN` / `ERROR`
- UNC `LogDir` に書き出し。到達不能時は `DownloadDir` にフォールバック（`Init-Log` で判定）
- ログファイル名: `Sync_GoogleDrive_yyyyMMdd.txt`（日次、追記モード）

### ファイル命名規約 (GDriveSync)

| 種別 | 形式 | 例 |
|---|---|---|
| ZIP | `FEV-{yyyy}-{code}-{number}_{yyyymmdd}_{HHmmss}.zip` | `FEV-2026-DSN-0208_20260922_164122.zip` |
| Flag | 同名・拡張子 `.txt`、Drive の `Flag/` サブフォルダ | `FEV-2026-DSN-0208_20260922_164122.txt` |
| 解凍リスト | 同名・拡張子 `.txt`、`ListDir` フォルダ | `FEV-2026-DSN-0208_20260922_164122.txt` |
| ログ | `Sync_GoogleDrive_yyyyMMdd.txt` | `Sync_GoogleDrive_20260922.txt` |
| 削除待ち | `pending_delete.json`、`DownloadDir` 直下 | — |

- **年の抽出**: `FEV-{yyyy}-` → `^\FEV-(\d{4})-` でマッチ
- **Base name**: `_yyyymmdd_HHmmss` サフィックスを除去 → `^(.+)_\d{8}_\d{6}$`
- **重複削除**: base name でグループ化 → 名前降順ソート（タイムスタンプ = 名前順）→ 先頭のみ保持
