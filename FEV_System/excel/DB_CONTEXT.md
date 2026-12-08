# DB_CONTEXT.md — FEV データベース設計

## 接続情報
- **DB**: `ATTENDANCE` / SQL Server 2016+
- **接続**: ADODB / `GetSharedConnection()` / `ReleaseSharedConnection()`
- **ユーザー**: `hruser` (SELECT権限)

---

## テーブル一覧

### `attendance_logs` — 勤怠打刻ログ (MCC打刻生ログ)

| 列名 | 型 | 備考 |
|---|---|---|
| attendance_id | BIGINT IDENTITY | PK |
| device_name | NVARCHAR(100) | MCC名 |
| employee_no | NVARCHAR(50) | 社員番号 |
| attendance_time | DATETIME2(0) | 打刻日時 (出退勤区別なし) |
| event_major | INT | ISAPI イベント種別 (major) |
| event_minor | INT | ISAPI イベント種別 (minor) |
| raw_json | NVARCHAR(MAX) | 生ログ JSON (audit用) |
| created_at | DATETIME2(0) | DB記録日時 |

**UNIQUE INDEX**: `(employee_no, device_name, attendance_time, event_minor)` — DB側で重複防止  
**SP出力**: `SP_Attendance_GetByEmpsAndDateRange` は日別 MIN(attendance_time)/MAX(attendance_time) を time_in/time_out として集計して返す

---

### `work_logs` — 作業ログ (物理削除、is_deleted なし)

| 列名 | 型 | 備考 |
|---|---|---|
| work_id | BIGINT IDENTITY | PK |
| employee_no | NVARCHAR(50) | FK → employee |
| work_time | DATE | 作業日 |
| work_hours | DECIMAL(4,1) | 工数 (0.5~24.0) |
| work_ot | TINYINT | 0=通常定時 / 1=残業 / 2=休日出勤 |
| hatchuno | NVARCHAR(100) | 発注番号 (NULL可) — 空文字=他の作業 |
| sagyo_naiyo | NVARCHAR(200) | 作業内容 |
| sagyo_setsumei | NVARCHAR(500) | 作業説明 |
| irai_sha | NVARCHAR(100) | 依頼者 |
| busho | NVARCHAR(100) | 所属部署 |
| status | TINYINT | NULL=承認不要(通常定時+発注あり) / 0=申請中 / 1=承認済 / 2=却下 |
| approved_by | NVARCHAR(50) | 承認者 |
| approved_at | DATETIME2(0) | 承認日時 |
| reject_reason | NVARCHAR(500) | 却下理由 |
| created_at | DATETIME2(0) | |
| updated_at | DATETIME2(0) | |

**作業種別と承認フローの判定:**

| 条件 | 種別 | status |
|---|---|---|
| `work_ot=0 AND hatchuno IS NOT NULL (値あり)` | 通常定時 (発注あり) | NULL — 承認不要 |
| `work_ot=0 AND hatchuno IS NULL OR ''` | 他の作業 | 0/1/2 — 承認フロー |
| `work_ot=1` | 残業 | 0/1/2 — 承認フロー |
| `work_ot=2` | 休日出勤 | 0/1/2 — 承認フロー |

**制約 `CK_work_logs_status`:**
```sql
CHECK (
    (work_ot=0 AND NULLIF(LTRIM(RTRIM(hatchuno)),'') IS NOT NULL AND status IS NULL)
    OR (work_ot=0 AND NULLIF(LTRIM(RTRIM(hatchuno)),'') IS NULL AND (status IS NULL OR status IN (0,1,2)))
    OR (work_ot IN (1,2) AND status IN (0,1,2))
)
```

**他の作業の共通WHERE パターン (各SP内):**
```sql
WHERE (work_ot > 0 OR (work_ot=0 AND NULLIF(LTRIM(RTRIM(hatchuno)), N'') IS NULL))
```

---

### `monthly_incexp` — 月次収支 (**soft delete のみ、物理削除禁止**)
旧名: `monthly_expenses`

| 列名 | 型 | 備考 |
|---|---|---|
| expense_id | BIGINT IDENTITY | PK |
| year_month | CHAR(7) | 'yyyy-mm' 形式 |
| category_code | TINYINT | 1=給与 / 2=税金 / 3=固定費 / 4=その他 |
| is_income | BIT | **0=Chi/支出 / 1=Thu/収入** |
| amount | DECIMAL(18,2) | ≥ 0 |
| memo | NVARCHAR(500) | |
| created_by | NVARCHAR(100) | |
| created_at | DATETIME2(0) | |
| updated_by | NVARCHAR(100) | |
| updated_at | DATETIME2(0) | |
| is_deleted | BIT | 0=有効 / 1=削除済 |

**Index**: `IDX_incexp_yearmonth(year_month)` / `IDX_incexp_ym_active(year_month, is_income, expense_id) WHERE is_deleted=0`

**Views**:
- `vw_monthly_incexp_detail`: 明細 (is_deleted=0)
- `vw_monthly_incexp_summary`: 月別集計 → `amount_fixed` / `amount_income_other`

**集計ルール**: `is_income=0` → 固定費(amount_fixed) / `is_income=1` → その他収入(amount_income_other)

---

### `leave_requests` — 休暇申請

| 列名 | 型 | 備考 |
|---|---|---|
| leave_id | BIGINT IDENTITY | PK |
| employee_no | NVARCHAR(50) | FK → employee |
| leave_date | DATE | 休暇日 |
| leave_type | TINYINT | 0=有給 / 1=無給 / 2=特別 |
| leave_ofday | TINYINT | 0=終日 / 1=AM休 / 2=PM休 |
| reason | NVARCHAR(500) | 申請理由 |
| status | TINYINT | 0=申請中 / 1=承認済 / 2=却下 |
| approved_by | NVARCHAR(50) | |
| approved_at | DATETIME2(0) | |
| reject_reason | NVARCHAR(500) | |
| created_at | DATETIME2(0) | |

---

### `user_activity_logs` — 操作ログ

| 列名 | 型 | 備考 |
|---|---|---|
| log_id | BIGINT IDENTITY | PK |
| login_user | NVARCHAR(100) | |
| form_name | NVARCHAR(100) | フォーム名 |
| button_caption | NVARCHAR(100) | 実行ボタン名 |
| start_day | DATE | 対象期間開始 |
| end_day | DATE | 対象期間終了 |
| work_details | NVARCHAR(MAX) | 追加情報 |
| action_at | DATETIME2(0) | 操作日時 |

---

## Stored Procedure 一覧

### monthly_incexp 関連 (SP_Expense_*)
**⚠️ SP名は `SP_Expense_*` のまま変更なし (VBA関数名のみ変更)**

| SP名 | VBA関数 | 主要パラメータ / 備考 |
|---|---|---|
| `SP_Expense_Insert` | `Expense_Insert(...)` | @YearMonth CHAR(7), @IsIncome BIT, @Amount DECIMAL, @Memo, @CreatedBy |
| `SP_Expense_Update` | `Expense_Update(...)` | @ExpenseId BIGINT, @Amount, @Memo, @UpdatedBy |
| `SP_Expense_Delete` | `Expense_Delete(...)` | @ExpenseId BIGINT, @DeletedBy → soft delete |
| `SP_Expense_GetByMonth` | `Expense_GetByMonth(...)` | @YearMonth CHAR(7), @IsIncome BIT |
| `SP_Expense_GetByPeriod` | `IncExp_GetByPeriod(dtFrom, dtTo)` / `IncExp_GetByPeriodAsDict(dtFrom, dtTo)` | 月別集計: amount_fixed / amount_income_other |

**SP_Expense_GetByPeriod 出力:**
```sql
SELECT year_month,
    SUM(CASE WHEN is_income=0 THEN amount ELSE 0 END) AS amount_fixed,
    SUM(CASE WHEN is_income=1 THEN amount ELSE 0 END) AS amount_income_other
WHERE year_month BETWEEN @YmFrom AND @YmTo
GROUP BY year_month ORDER BY year_month
```

---

### work_logs 関連 (SP_WorkLogs_*)

| SP名 | VBA使用 | 用途 |
|---|---|---|
| `SP_WorkLogs_Insert` | ✅ | 作業実績登録 (重複チェック・上書きモード付き) / **`@IsOtherWork`で他の作業判定→status=0設定** |
| `SP_WorkLogs_Update` | ⚠️ 未使用 | 作業実績更新 |
| `SP_WorkLogs_DeleteByDate` | ✅ | 指定社員・指定日の全実績を物理削除 |
| `SP_WorkLogs_DeleteRemoved` | ✅ | 指定キー以外の実績を一括物理削除 / hatchuno=''(他の作業)は`\|0`形式でKeepKeys / **@KeepTable: `hatchuno NOT NULL DEFAULT N''` (S45)** |
| `SP_WorkLogs_GetByEmp` | ✅ | 社員別取得 (全work_ot) |
| `SP_WorkLogs_GetById` | ✅ | work_id 指定取得 |
| `SP_WorkLogs_GetSummaryByHatchuno` | ✅ | 発注番号別集計 |
| `SP_WorkLogs_ExistsToday` | ✅ | 当日データ存在確認 |
| `SP_WorkLogs_GetSummaryByHatchunoAndEmployee` | ✅ | 発注番号別・社員別工数集計 |
| `SP_WorkLogs_GetHoursByMonth` | ✅ | 月別工数＋休暇情報を日別集計 / **WorkHours CTE: `has_ot_pending`/`has_ot_rejected`に他の作業(hatchuno='')を含む** / **`hours_normal`: 発注あり(常時) + 他の作業承認済(hatchuno='', status=1) を加算 (S46)** |
| `SP_WorkLogs_GetNoHatchuno` | ✅ | 発注番号なし実績取得 |
| `SP_WorkLogs_GetByDateAndStatus` | ✅ | 日付指定の OT 一覧 / **他の作業(hatchuno='')を含む** |
| `SP_WorkLogs_GetByMonthAndStatus` | ✅ | 月指定の OT 一覧 / **他の作業(hatchuno='')を含む** |
| `SP_WorkLogs_GetAllByStatus` | ✅ | 全期間申請取得 / **`work_ot>0 OR (work_ot=0 AND hatchuno='')` — 他の作業を含む** |
| `SP_WorkLogs_GetMonthSummary` | ✅ | 月別 OT 承認状況サマリー (Frm_2Approval lstMonth) / **他の作業追加 + `status IS NOT NULL`フィルタ** |
| `SP_WorkLogs_UpdateStatusBatch` | ✅ | 一括承認/却下 / **他の作業(hatchuno='')を含む** |
| `SP_WorkLogs_GetByEmpsAndDateRange` | ✅ | 複数社員・期間指定で実績+休暇情報を一括取得 / **定時(発注あり)=全件 / OT=承認済のみ / 他の作業=全件** |
| `SP_WorkLogs_GetByEmpsAndDateRangeForPerson` | ✅ | 社員別・発注番号別工数集計 (hatchuno IS NOT NULL のみ) |
| `SP_WorkLogs_GetByHatchuno` | ✅ | 発注番号指定で全社員実績取得 |
| `SP_WorkLogs_GetNormalSumByDateRange` | ✅ | 通常勤務(work_ot=0)日別合計 → BuildNormalHoursByMonth で使用 / work_ot=0 は定時+他の作業両方を含む |
| `SP_WorkLogs_UpdateHatchuno` | ✅ | 発注番号一括変更 (S37) |
| `SP_Employee_GetActiveCount` | ✅ | is_active=1 の社員数取得 |

---

### attendance_logs 関連 (SP_Attendance_*)

| SP名 | VBA使用 | 用途 | VBA関数 |
|---|---|---|---|
| `SP_Attendance_GetByEmpsAndDateRange` | ✅ | 複数社員・期間指定で日別出退勤ログ取得 (MIN/MAX集計) | `Attendance_GetByEmpsAndDateRange` |

---

### leave_requests 関連 (SP_Leave_*)

| SP名 | VBA使用 | 用途 |
|---|---|---|
| `SP_Leave_Insert` | ✅ | 休暇申請登録 |
| `SP_Leave_Delete` | ✅ | 休暇申請削除 (申請中・却下のみ可) |
| `SP_Leave_GetByEmp` | ✅ | 社員別取得 |
| `SP_Leave_GetAllByDateRange` | ✅ | 全社員・期間指定の休暇取得 (工程表カレンダー用) |
| `SP_Leave_UpdateStatusBatch` | ✅ | 一括承認/却下 |
| `SP_Leave_GetByDateAndStatus` | ✅ | 日付指定の申請一覧 |
| `SP_Leave_GetByMonthAndStatus` | ✅ | 月指定の申請一覧 |
| `SP_Leave_GetAllByStatus` | ✅ | 全期間取得 (@Status=NULL=全て/0/1/2) — optFilterPending / optFilterRejected / optFilterAll 用 |
| `SP_Leave_GetMonthSummary` | ✅ | 月別サマリー (Frm_2Approval カレンダー用) |
| `SP_GetPendingApprovalsCount` | ✅ | 承認待ち件数取得 / **出力: `pending_ot_count`(残業) / `pending_other_count`(他の作業) / `pending_leave_count`(休暇) / `total_pending_count` / `has_pending`** |
| `SP_GetRejectedApprovalsByEmployee` | ✅ | 社員別却下件数取得 |
| ~~`SP_Leave_Approve`~~ | ❌ 廃止 | 単件承認/却下 — `SP_Leave_UpdateStatusBatch` で代替。VBA 未使用のため削除済み |
| ~~`SP_Leave_Update`~~ | ❌ 廃止 | 申請内容更新 — VBA 未使用のため削除済み |

---

### user_activity_logs 関連 (SP_Activity_*)

| SP名 | VBA使用 | 用途 |
|---|---|---|
| `SP_Activity_Insert` | ✅ | 操作ログ記録 (Fire-and-forget、失敗しても業務を止めない) |
| `SP_Activity_GetByPeriod` | ⚠️ 未使用 | 期間別ログ取得 — 将来の管理画面向けに保持 |
| `SP_Activity_GetSummary` | ⚠️ 未使用 | フォーム×ユーザー利用統計 — 将来の管理画面向けに保持 |

---

### バックアップ管理 (master DB)

| SP名 | 格納DB | 用途 |
|---|---|---|
| `SP_BackupAttendance` | **master** | ATTENDANCE フルバックアップ / `C:\mssql\ATTENDANCE_MYSERVER_YYYYMMDD.bak` / DB存在確認+BACKUP+VERIFYONLY / Express対応(COMPRESSION不使用) / `@@ERROR`チェックで失敗時RAISERROR |

**呼び出しパターン:** 1_Creat_DB_* / 3_Creat_TB_* 先頭に追加
```sql
USE master;
EXEC master.dbo.SP_BackupAttendance;
GO
```

**バックアップスクリプト:** `BACKUP_ATTENDANCE.sql` — VBS(`SVR_BackupATTENDANCE.vbs`)からSQLCMD経由で実行 / PRINT/STATS省略(SQLCMD用簡略版)

---

## 収支データの流れ

```
SI (受付台帳) — 発注番号 FEV-2026-{TOKEN3}-{NO}
  TOKEN3 → SP_DEPART (col84=CODE, col86=カテゴリ)
  完了確認日 × 計上工数 × UNIT_PRICE → BuildIncomeByMonth() → 月別カテゴリ別売上

monthly_incexp (DB)
  is_income=0 → 固定費 (strYm <= strSettleYm のみ計上)
  is_income=1 → その他収入

BuildCompanyIncExpTable()
  売上(SI) + 費用(DB) → arrOut(COL_OUT_*) → WriteTableToSA() → DrawCompanyChart()
```

## 発注番号 → カテゴリ マッピング (SP_DEPART)

| 発注番号 TOKEN3 | SP col84 | SP col86 | VBA定数 |
|---|---|---|---|
| DSN | DSN | 設計 | CAT_SEKKEI |
| DEV | DEV | 開発 | CAT_KAIHATSU |
| EST | EST | 積算 | CAT_SEKISAN |
| HFD | HFD | 北古川 | CAT_KITAFURUKAWA |

## excelDic (A_初期設定 で初期化)
`{"SI ヘッダー名" → Array(列番号, 列幅, 書式)}` — SP sheet DEV設定.XタイトルEXCEL から読み込み
→ `BuildDynamicExportArrayForWork` で SI の列を動的マッピング
→ `excelDic.Count=0` なら初期化未実行 → `InitExcel` を呼ぶこと
