# PROJECT_CONTEXT.md — FEV システム プロジェクト概要

## システム概要
Excel VBA + SQL Server (ATTENDANCE DB) による日本語職場管理システム。
作業ログ・勤怠・承認ワークフロー・収支グラフ・請求書インポートを統合。

---

## ファイル状態テーブル (最新版)

| ファイル | バージョン | 主な内容・変更点 |
|---|---|---|
| `M_会社収支グラフ.txt` | **v9** | ChartDisplayMode 3mode / 14 Series / ResolveLabelOverlaps / GetActualCloseDayByYM + GetPeriodBoundaries(arrLockDays) + DEBUG_CLOSEDAY (S39) / **CLR_TGT_INC = `Public Const` (現行 vbBlue) — M_社員収支グラフ と共用 (S50)** |
| `Frm_6AmountExport.txt` | **v4** | opt_ShowAll 3ボタン + chkShowOther / cmbFiscalYear (S39) / **cmdAmountReport_Click: ConfirmReportPeriod で集計期間チェック (S50)** |
| `Frm_4HoursExport.txt` | - | cmbLockPeriod + cmbFiscalYear / cmbStartDay廃止 / ApplyDatePeriod直接txt設定 (S39) / **cmdMonthlyReport_Click・cmdYearlyReport_Click: ConfirmReportPeriod で集計期間チェック (S50)** |
| `Frm_3WorkExport.txt` | - | cmbLockPeriod (S39) |
| `M_社員収支グラフ.txt` | **v11** | YR_SHOW_TOTAL_LABEL / MN_CLR_* / FormatKosu bugfix / GetActualCloseDay + BuildAggregationDictByMonth/BuildIncomeByMonthDict/WriteYearlyEmployeeBlock/WriteYearlyTeamBlock(arrLockDays) + DEBUG_CLOSEDAY (S39) / **S50: ①売上目標 line (月別=Series 8 / 年別=sc(5), 色 CLR_TGT_INC — 月別の Trendlines 延長は削除済み・系列線のみ) ②Round2 + CalcTargetH(月額を先に四捨五入→×月数) + GetMonthlyTargetH + GetMonthlyCommonMax(ws, Optional dblExtraMax) ③WriteTargetIncomeNoteMonthly(…, dblNormalHours) / WriteTargetIncomeNoteYearly(…, dictMonths, dtFrom, dtTo): 売上目標・売上(月平均売上)・達成率（%）・稼働率（%）を表下に出力 ④BuildKashorituText + SumNormalHours (稼働率: 年別/月別共通) ⑤BuildMiKeijoByWorkMonthDict: LookupSIValues を集計期間 dtFrom〜dtTo で判定 (旧: 2000〜2099) → 月別 WriteIncomeTable と未計上が一致 ⑥月別 DrawMonthlyChart: 収入ラベル = 計上+未計上 (max(…,実績) の If 削除) ⑦チーム別タイトル `(<チーム名>)月別/年別`** |
| `E_操作.txt` | - | CountWorkingDays本日補正 / BuildHolidayDict() (S38) / GetLockDayArray + GetLockDayPeriodList + GetFiscalYearList (S39) / ExportToNewExcel: GetSaveAsFilename (S40) / **GetReportPeriodLimit + ConfirmReportPeriod (集計期間の範囲チェック) (S50)** |
| `B_発注処理.txt` | - | ImportInvoiceXlsx + m_dictInvoice + GetInvoiceDict/ClearInvoiceDict (S42) / WriteMultiLogToCSV Optional strTime (S42) / WriteLogToCSV bugfix (S41) / **m_dtSuggestEndDay + GetSuggestEndDay() + col13最大日→締め日算出ロジック + 関数先頭リセット (S46)** / **GetStatusDict + CheckStatusMatchFolder (Excel処理状況⇔管理フォルダCSV照合 / FVN*除外) 新規 → UPDATE_STATUS: FoldaChk(True)を冒頭へ移動 + UpdateCompletedConfirmedStatus後に3状況を照合 / UpdateCompletedConfirmedStatus: 確認日(row25)未記入を strWarn に集約し MsgBox 1回 / COPY_FILE 等: CopyFolderWithRobocopy(src, dst, bMirror) 呼出しのみ (S50)** |
| `H_ロボコピー.txt` | **改修(S50)** | CopyFolderWithRobocopy(strSrc, strDst, bMirror) As Boolean: 旧版(strLogSaveFolder/strLogDelFolder付・同期実行・exit code判定)はコメントアウトで保持 / 新版=PowerShell `-NoExit -Command` を WScript.Shell.Run(bWaitOnReturn=False)で起動 → robocopy exit code ≤7 は緑「コピー成功 : 日時」/ ≥8 は赤「コピー失敗 : 日時」/ パスは single quote で囲む / ログファイル(Robocopy_*.txt)なし / 戻り値は起動可否のみ |
| `Frm_8InvoiceImport.txt` | **新規(S42)** | txtEndDay/txtName/lbOrderCount/txtFileName(Locked=True)/cmdImport/cmdCancel / **UserForm_Initialize: txtEndDay.value = GetSuggestEndDay() (S46)** |
| `C_工程表.txt` | - | WriteTextAndColor bugfix / blnMiwariateAri (S38) / SORT_SAGYOUPEOPLE: arrSI+完了予定sort key (S45) / SHOW_OFFDATEPEOPLE: X完了予定=0 で不在日行をグループ先頭へ (S46) / **Support Team Mode全実装 (S47): RUNKOTEI arrYASupport+cross-team entries生成 / MOJI strOrderGroup+blnIsCrossRow+col1担当=ownerのみ / NEW_KOUTEI シートサイド比較でblock / DrawGanttBar blnSupportMode→黄色 / AddStarOrdered 1pass連番** / **DrawGanttBar: isTeamWork を col12 prefix で判定 (col6="配制分" 判定は廃止 — dirty data) + HasCol12Prefix を Public 追加 (S50)** |
| `D_案件管理.txt` | - | GET_PENDINGSQL_ALL: 残業/他の作業/休暇を分離表示 (S44) |
| `A_初期設定.txt` | - | OtToStr/OtFromStr: 0=定時/1=残業/2=休日 (work_ot=9廃止) / **IsSupportTeamCol12(strCell, strOwnerGroup, Optional strWorkType) As Boolean: strWorkType="配制分"→即False (S47)** / **GetCrossTeamEntries(strCell, strOwnerGroup) As String(): cross-team member → "グループ名\|メンバー名" 配列 (S47)** / **BuildSupportCol12(strOwnerGroup, strOwnerMembers, strCrossCol12) As String: "開発:トゥン\|配:トゥアン" 形式 col12 構築 (S47)** |
| `Frm_0WorkLog.txt` | - | LoadTodayFromDB: bIsOtherWork (S44) / DeleteRemovedRecords: ElseIf hatchuno=''→"\|0" (S45) / CheckNippouWarning: bHasOtherPending (S45) / **LoadWorkLogToLstMonth: 警告チェックに `If dtCurrent < Date` 追加 → 未来日を lbNippouNotification 対象外に (S46)** / **保留(INPUT_MEMO col21): arrWorkCache(9)追加 + RenderLstWork除外 + IsHoldInWorkCache + btnAdd_Click guard (S48) / ValidateDateRange(…,intStartType,intEndType,bIsRenkyu)+IsConflict: 午前・午後の分割休暇申請を許可 (S50) / UserForm_Activate: LoadLeaveRequests・LoadWorkLogToLstMonth の重複呼出しをコメントアウト (cmbName_Change が呼ぶため。日報警告 MsgBox 二重表示の解消) (S50)** |
| `Frm_2Approval.txt` | - | PopulateOtRequests: hatchuno=''→vbRed (S44) / lstOTRegister_DblClick: work_id対応 (S44) / LoadOtMonthCalendar: NULLガード (S44) |
| `Mod_CloudSync.txt` | **新規(S48)→S50コード照合** | Google Drive ZIP upload module — FEV統合版。UploadFolderToDrive(sFolder) → 戻り値=shareLink。**認証=Service Account (GetValidAccessToken→GetServiceAccountToken: JSON=fileDic("FEV同期INI")\fev-gdrive-sync.json / PowerShell で JWT RS256署名 / m_sSaToken キャッシュ)**。DriveフォルダID=fileDic("FEV同期フォルダID")。進捗=UploadProgress(Frm_Data.lbStatus + Frm_Progress)。Flag/ サブフォルダ(GetOrCreateFlagFolder/UploadFlagToDrive)。ログ=LogMsg→SD(処理データ)の COL_SYNCTIME+COL_SYNCLOG / **LogLink廃止(COL_SYNCLINK廃止・「発注番号:」「共有リンク:」を LogMsg で記録)** / ExportSyncLogToTxt(sZipPath)で SD→txt 一括出力(fileDic("FEV同期ログ"))。**FunctionCursor_After は ErrHandle: 内(MsgBox/Frm_Data.Show の前)で呼ぶ — EnableEvents=False のまま戻ると Error 49 (S48)**。ZipFolder: ZipFile::CreateFromDirectory+Fastest+includeBaseDirectory=$true / GetFolderBytes: Currency+FSO.GetFile.Size / FormatFileSize: Byte/KB/MB/GB。ExportIniFile(DATA_SYNC.ini書出し) / CopyConfigToSvr→**CopyFolderToFolder(A,B,flgLog): FoldaChk(False)=False なら静かにスキップ (S50)** |
| `Mod_DB_leave.txt` | - | GetPendingApprovalsCount: arrResult(3)→(0)残業/(1)他の作業/(2)休暇/(3)合計 (S44) |
| `Mod_DB_Work.txt` | - | WorkLogs_GetAllByStatus / WorkLogs_UpdateHatchuno |
| `Frm_EditLockDay.txt` | **新規(S38)** | 締め日CSV編集フォーム |
| `Frm_EditHoliday.txt` | **新規(S38)** | 休日CSV編集 / AddRowToListView: 土日以外→vbRed (S39) |
| `Frm_InputKotei.txt` | **大幅改修(S47~S48)** | 3モード分離: 1-team(chkJointTeam=False&chkAllMember=False) / Join(chkJointTeam=True) / Support(chkAllMember=True) — 同時Trueなし / m_Group+m_strCrossCol12+m_blnActivating / chkAllMember_Click+7 Private helper / lbxName_Change: row0特殊ロジック撤廃→For i=0~ListCount単純集計 / cmdInputKotei_Click: blnSupport分岐でBuildSupportCol12→col12書込 / UserForm_Activate: m_blnActivating=Trueで lbxName_Change抑制 / **S48 bugfix↓** |
| `M_売上費用一覧.txt` | - | ExportToNewExcel_WorkReport1/2: GetSaveAsFilename (S40) / **WorkReport1: 設計規定工数 列の合計(SUM) + 合計ラベル位置の優先順 設計規定工数→指示工数→計上工数 (S50)** |
| `M_社員の作業リスト化.txt` | - | BuildDataDict: work_ot=0 hatchuno=''→発注外工数に集計 |
| `4_Creat_SP_work_logs.sql` | - | 他の作業承認フロー全SP修正 (S44) / @KeepTable: NOT NULL DEFAULT N'' (S45) / **SP_WorkLogs_GetHoursByMonth WorkHours CTE: hours_normal に他の作業承認済(work_ot=0, hatchuno='', status=1)を加算 (S46)** / **SP_WorkLogs_UpdateHatchuno: 変更先と同日・同社員・同work_ot が既存なら work_hours 合算+旧行削除(Merge) — UQ_work_logs_nodup 違反回避 (S50 — .sql 未アップロードのため DB 反映状況は要確認)** |
| `4_Creat_SP_leave_requests.sql` | - | SP_GetPendingApprovalsCount: pending_other_count追加 (S44) |
| `3_Creat_TB_work_logs.sql` | - | CK_work_logs_status: 3分岐に変更(定時/他の作業/OT) (S44) |
| `BACKUP_ATTENDANCE.sql` | **新規(S45)** | ATTENDANCE フルバックアップ / YYYYMMDD / VBS+SQLCMD経由実行 |
| `SP_BackupAttendance.sql` | **新規(S45)** | master DBにSP作成 / 1_Creat_DB_*/3_Creat_TB_*先頭から呼び出し |
| `0_Creat_SP_BackupAttendance.sql` | **新規(S45)** | SP_BackupAttendance作成スクリプト |

---

## 設計メモ

### 他の作業 識別方法
`work_ot=0 AND hatchuno=''` で識別。`work_ot=9` は使用しない。
OtToStr/OtFromStr は 0/1/2 のみ対応 (9は廃止)。

### DeleteRemovedRecords strKeepKeys 形式
`"FEV-2026-DEV-0015|0, FEV-2026-DEV-0015|1, |0"`
→ 他の作業 (hatchuno='') は `"|0"` で表現 / `@KeepTable` PRIMARY KEY は `NOT NULL DEFAULT N''`

### Frm_4HoursExport コンボ初期化順序
`LoadFiscalYearCombo` → `LoadLockPeriodCombo` の順 (cmbLockPeriod_Change が最後に発火して txtStart/End を正しく設定)

### Support Team Mode — 3モード分類 (S47)

**概念定義:**
- **Owner team**: 発注番号 TOKEN3 が属するチーム (DSN/EST→設計側 / DEV→開発側)
- **Owner-team member**: owner team に所属する通常の担当者
- **Cross-team member**: owner team とは **異なるチーム** のメンバーで支援参加する人
  - 例: DEV order に 設計チームの トゥアン(V) が支援 → トゥアンは cross-team member
  - cross-team member には owner チームの工程表で **参照のみ**（edit ブロック）

**3モードの違い:**

| モード | 担当者構成 | col12 | strWorkType |
|---|---|---|---|
| 1-team | owner team のみ | `"トゥン + シ"` | `"配"` / `""` など |
| Join team | 設計内 配Gr+制分Gr 協働 | `"配:田中\|制分:アン"` | **`"配制分"`** |
| Support | owner team + **他チーム支援者** | `"開発:トゥン\|配:トゥアン"` | `"配"` / `""` など |

Join team と Support は col12 の `|` format が同じため **`strWorkType="配制分"` で分類**。

| Mode | chkJointTeam | chkAllMember | col12 format | col6 (strWorkType) |
|---|---|---|---|---|
| 1-team | False | False | `"トゥン + シ"` | `"配"` / `"制分"` / `""` |
| Join team (配制分) | True | False | `"配:田中\|制分:アン"` | `"配制分"` |
| Support | False | True | `"開発:トゥン\|配:トゥアン"` | `"配"` / `"制分"` / `""` |

**Frm_InputKotei での Join/Support 判定（S48修正後）:**
`IsSupportTeamCol12` は **C_工程表でのみ使用**（strWorkType=col6 を渡す）。
`UserForm_Activate` では `HasCol12Prefix` で col12 の prefix を直接読んで判定する:
- `blnIsJoin    = (blnHasHai And blnHasSeibun And Not blnHasDev)` → 配+制分のみ
- `blnIsSupport = (blnHasDev And (blnHasHai Or blnHasSeibun))` → 開発+設計サイド

| col12 例 | Join | Support |
|---|---|---|
| `"配:田中\|制分:アン"` | ✅ | ❌ |
| `"開発:トゥン\|配:トゥアン"` | ❌ | ✅ |
| `"開発:トゥン\|制分:ビン"` | ❌ | ✅ |
| `"トゥン + シ"` (no `\|`) | ❌ | ❌ (1-team) |

**工程表 cross-team 行の動作:**
- `arrSortName` へ cross-team member 分のエントリを追加 (RUNKOTEI)
- `currentGroup` は `SD_SORTNAME` から取得 / `blnIsCrossRow = IsSupportTeamCol12 And currentGroup <> strOrderGroup`
- X担当 col1: owner row → `GetTeamValue(strTanto, strOrderGroup)` で owner member のみ表示
- STAD/ENDD: cross-team row は owner の col13/14 を直接使用（共有）
- Gantt bar: `blnSupportMode=True` → `COLOR_GANTT_TEAMRUNNING`（薄オレンジ）

**NEW_KOUTEI block edit:**
- `SK.Range("U1")` のシートサイド（設計/開発）vs order owner サイドを比較
- 不一致 → MsgBox + Exit Sub（逆チームのシートから owner row もブロック）

**AddStarOrdered (※連番):**
- `arrYA`（個人表示時のみ）/ `arrYAHaiSeibun` / `arrYASupport` を一括で 1 pass 処理
- SK を上→下走査: X作業内容が有効な行の初登場 YA に `starNum` を割り当て → `dictOrder`
- 再走査: 既存 `" ※n"` を除去してから `" ※n"` + col30 を書き込み
- 結果: sheet 表示順で `※1, ※2, ※3...` と連番

### 売上目標・売上・達成率・稼働率 (M_社員収支グラフ / S50) — 詳細は CLAUDE.md
- 売上目標(H): `CalcTargetH` = Round2(Round2(目標VND ÷ 単価 ÷ 社員数 × 対象人数) × 月数) / 年別=月額(月数1) / 月別=月額×集計月数(`BuildMonthArray`)
- 売上: 月別 = 計上工数 + 未計上工数 / 年別 = 月平均売上 = (未計上+FVN+FEV) ÷ 集計月数(支出≠0の月)
- 達成率（%）= 売上(or 月平均売上) ÷ 売上目標 / 稼働率（%）= 定時+発注外の生時間 ÷ (人数 × CountWorkingDays × 8) — 休暇は控除しない / すべて四捨五入(小数第2位)後の値で次の計算
- 未計上の定義: `LookupSIValues(…, dtFrom, dtTo)` (集計期間基準) — 月別 WriteIncomeTable / 年別 BuildMiKeijoByWorkMonthDict で共通

### 集計期間の範囲チェック (S50)
`GetReportPeriodLimit` = [最初の年度開始日, 今日より前の最新の締め日] / `ConfirmReportPeriod` が範囲外を確認 (OK=修正 / キャンセル=そのまま続行)。
呼び出し: Frm_4HoursExport (月別・年別ボタン) / Frm_6AmountExport (cmdAmountReport)

### SORT_SAGYOUPEOPLE sort key
`"grp_isMulti_ord_YYYYMMDD|名前"` / 完了予定なし→`"99991231"` / `結合表示` の `.Sort` が最終表示順を決定

### SP_BackupAttendance 呼び出し
```sql
USE master;
EXEC master.dbo.SP_BackupAttendance;
GO
```
1_Creat_DB_* / 3_Creat_TB_* 先頭に追加。`SP_BackupAttendance.sql` を先に実行しておくこと。

---

## セッション履歴 (S38以降)

**S38:** WriteTextAndColor bugfix / blnMiwariateAri+MIWARIATE_MSG / BuildHolidayDict() / GenerateLockDayList削除 / Frm_EditLockDay・Frm_EditHoliday新規
**S39:** cmbLockPeriod/cmbFiscalYear追加(Frm_3/4/6) / GetLockDayArray+GetLockDayPeriodList+GetFiscalYearList / 年別出力CSV実データ月境界計算 / DEBUG_CLOSEDAY / AddRowToListView vbRed
**S40:** ExportToNewExcel系: FolderPicker→GetSaveAsFilename
**S41:** ImportInvoiceXlsx / WriteMultiLogToCSV / WriteLogToCSV bugfix
**S42:** ImportInvoiceXlsx→Frm_8InvoiceImport連携 / m_dictInvoice+アクセサ / WriteMultiLogToCSV Optional strTime
**S43:** Frm_8InvoiceImport: txtFileName(Locked=True)追加
**S44:** 他の作業(hatchuno='')承認フロー全実装 — CK_work_logs_status変更 / SP群修正 / Frm_0WorkLog+Frm_2Approval対応 / SP_GetPendingApprovalsCount分離
**S45:** SORT_SAGYOUPEOPLE 完了予定sort key / CheckNippouWarning bHasOtherPending / DeleteRemovedRecords ElseIf / @KeepTable NOT NULL / BACKUP_ATTENDANCE.sql+SP_BackupAttendance新規
**S46:** Frm_8InvoiceImport txtEndDay初期値: col13最大日→GetLockDayPeriodList()で締め日算出(m_dtSuggestEndDay+GetSuggestEndDay()) / SHOW_OFFDATEPEOPLE X完了予定=0で不在日行をsort先頭へ / SP_WorkLogs_GetHoursByMonth hours_normalに他の作業承認済を加算 / LoadWorkLogToLstMonth 未来日warning除外(dtCurrent < Date)
**S47:** Support Team Mode 全実装 — A_初期設定: IsSupportTeamCol12(strWorkType=Optional)+GetCrossTeamEntries+BuildSupportCol12 / Frm_InputKotei: 3モード完全分離+chkAllMember_Click+m_blnActivating(lbxName_Change抑制)+lbxName_Change row0ロジック撤廃+7helper / C_工程表: RUNKOTEI arrYASupport+cross-team entries+IsSupportTeamCol12全8箇所にstrWorkType追加 / MOJI blnIsCrossRow+col1owner表示+Gantt黄色(blnSupportMode) / NEW_KOUTEI シートサイド比較block / AddStarOrdered 1pass連番(既存※除去+視覚順割当)
**S48:** Frm_InputKotei bugfix 3件 — ①IsNameInPlusList+IsNameInCrossCol12(exact match) / ②HasCol12Prefix+blnIsJoin/blnIsSupport直接判定(IsSupportTeamCol12廃止) / ③chkJointTeam_Click+chkAllMember_Click m_blnActivating guard / Frm_0WorkLog: CACHE_COLS 9→10(index9=INPUT_MEMO col21) / RenderLstWork Case0+1保留除外(InStr>0) / IsHoldInWorkCache新規+btnAdd_Click保留guard / Mod_CloudSync多数fix: LogLink廃止→LogMsgで発注番号・共有リンクを記録(COL_SYNCLINK廃止) / ExportSyncLogToTxt新規(SD→txt一括出力、fileDic("FEV同期ログ")) / FunctionCursor_After を ErrHandle 内(MsgBox前)で呼ぶ形に変更(Error49回避) / ZipFolder: Compress-Archive→[System.IO.Compression.ZipFile]::CreateFromDirectory+Fastest+includeBaseDirectory=$true([]特殊文字対応) / FormatFileSize Long→Currency+GB単位追加 / GetFolderBytes Long→Currency+FSO.GetFile.Size+Dir("*")全属性+subfolder先収集方式
**S49:** GDriveSync — 残タスク: Invoke-RealSync(Case11実装待ち・RealSync.exe情報要) / Task Schedulerセットアップスクリプト未作成
**S50:** Frm_0WorkLog: ValidateDateRange+IsConflict(午前/午後の分割休暇申請)/UserForm_Activate 重複呼出しコメントアウト / B_発注処理: GetStatusDict+CheckStatusMatchFolder(FVN*除外)+UPDATE_STATUS照合/FoldaChk移動/確認日未記入 strWarn / H_ロボコピー: CopyFolderWithRobocopy 非同期PowerShell化(緑「コピー成功」・赤「コピー失敗」) / C_工程表: DrawGanttBar isTeamWork=col12 prefix判定+HasCol12Prefix Public / M_売上費用一覧: WorkReport1 設計規定工数 SUM / E_操作+Frm_4HoursExport+Frm_6AmountExport: 集計期間チェック(GetReportPeriodLimit+ConfirmReportPeriod) / M_社員収支グラフ: 売上目標line(月別Series 8は系列線のみ・Trendlines延長コード削除)・売上目標/売上/達成率/稼働率 note・Round2/CalcTargetH・年別未計上定義を集計期間基準に統一・月別収入ラベル=計上+未計上 / M_会社収支グラフ: CLR_TGT_INC Public Const(vbBlue) / Mod_CloudSync: md をコード照合に更新 / SP_WorkLogs_UpdateHatchuno Merge版

**GetAllLeaveDataFromSQL: bugfix strRangeReason 追加 — 社員切り替え時に strReason が次社員の値で上書きされ reason が化ける問題を修正 (S51)**
