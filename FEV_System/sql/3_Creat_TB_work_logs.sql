/* =====================================================
   FILE: 3_Creat_TB_work_logs.sql
   DATABASE: ATTENDANCE
   TABLE: work_logs
   機能:
     - 従業員の日別作業実績を管理する
     - 物理削除方式 (is_deleted なし)
     - 残業承認フロー対応
   ルール:
     - work_ot = 0 (通常勤務) → status = NULL (承認不要)
     - work_ot > 0 (残業)     → status = 0/1/2 (承認必要)
   ===================================================== */

-- ★ 実行前にバックアップを取得する
USE master;
EXEC master.dbo.SP_BackupAttendance;
GO

--------------------------------------------------------
-- 1. ビュー削除
--------------------------------------------------------
USE ATTENDANCE;
GO

IF OBJECT_ID(N'dbo.vw_work_logs_detail', N'V') IS NOT NULL
    DROP VIEW dbo.vw_work_logs_detail;
GO

--------------------------------------------------------
-- 2. テーブル削除
--------------------------------------------------------
IF OBJECT_ID(N'dbo.work_logs', N'U') IS NOT NULL
    DROP TABLE dbo.work_logs;
GO

--------------------------------------------------------
-- 3. work_logs テーブル作成
--------------------------------------------------------
CREATE TABLE dbo.work_logs
(
    -- PK
    work_id         BIGINT          IDENTITY(1,1)   NOT NULL,

    -- 社員番号 (FK → employee)
    employee_no     NVARCHAR(50)                    NOT NULL,

    -- 作業日
    work_time       DATE                            NOT NULL,

    -- 実績作業時間
    work_hours      DECIMAL(4, 1)                   NOT NULL,

    -- 作業種別
    -- 0=通常 1=残業 2=休日出勤
    work_ot         TINYINT                         NOT NULL
                    CONSTRAINT DF_work_logs_work_ot DEFAULT 0,

    -- 発注番号 (重複チェックキー)
    hatchuno        NVARCHAR(100)                   NULL,

    -- 作業内容
    sagyo_naiyo     NVARCHAR(200)                   NULL,

    -- 作業説明
    sagyo_setsumei  NVARCHAR(500)                   NULL,

    -- 依頼者
    irai_sha        NVARCHAR(100)                   NULL,

    -- 所属部署
    busho           NVARCHAR(100)                   NULL,

    -- ★ 承認関連カラム (残業のみ有効)
    -- 承認ステータス
    -- NULL = 承認不要 (通常勤務)
    -- 0 = 申請中 / 1 = 承認済 / 2 = 却下
    status          TINYINT                         NULL,

    -- 承認者
    approved_by     NVARCHAR(50)                    NULL,

    -- 承認日時
    approved_at     DATETIME2(0)                    NULL,

    -- 却下理由
    reject_reason   NVARCHAR(500)                   NULL,

    -- 登録・更新日時
    created_at      DATETIME2(0)                    NOT NULL
                    CONSTRAINT DF_work_logs_created_at DEFAULT SYSDATETIME(),
    updated_at      DATETIME2(0)                    NULL,

    -- PK 制約
    CONSTRAINT PK_work_logs
        PRIMARY KEY (work_id),

    -- FK 制約: employee テーブルとの整合性
    CONSTRAINT FK_work_logs_employee
        FOREIGN KEY (employee_no)
        REFERENCES dbo.employee (employee_no),

    -- 値チェック制約
    CONSTRAINT CK_work_logs_hours
        CHECK (work_hours >= 0.5 AND work_hours <= 24.0),

    CONSTRAINT CK_work_logs_ot
        CHECK (work_ot IN (0, 1, 2)),

    -- ★ status チェック制約
    -- 定時 (work_ot=0) + 発注あり    : status = NULL (承認不要)
    -- 他の作業 (work_ot=0) + 発注なし : status = NULL or 0/1/2 (承認フロー可)
    -- 残業 (work_ot=1/2)             : status = 0/1/2 (承認必要)
    CONSTRAINT CK_work_logs_status
        CHECK (
            (work_ot = 0 AND NULLIF(LTRIM(RTRIM(hatchuno)), N'') IS NOT NULL AND status IS NULL)
            OR
            (work_ot = 0 AND NULLIF(LTRIM(RTRIM(hatchuno)), N'') IS NULL AND (status IS NULL OR status IN (0, 1, 2)))
            OR
            (work_ot IN (1, 2) AND status IN (0, 1, 2))
        )
);
GO

--------------------------------------------------------
-- 4. 重複防止ユニークインデックス
--    hatchuno NOT NULL の場合のみ重複チェックを行う
--    hatchuno IS NULL の場合はスキップ (複数登録可能)
--------------------------------------------------------
DROP INDEX IF EXISTS UQ_work_logs_nodup ON dbo.work_logs;
GO
CREATE UNIQUE INDEX UQ_work_logs_nodup
ON dbo.work_logs (employee_no, hatchuno, work_time, work_ot)
WHERE hatchuno IS NOT NULL;
GO

--------------------------------------------------------
-- 5. 検索・集計用インデックス
--------------------------------------------------------
DROP INDEX IF EXISTS IDX_work_logs_time ON dbo.work_logs;
DROP INDEX IF EXISTS IDX_work_logs_employee_time ON dbo.work_logs;
DROP INDEX IF EXISTS IDX_work_logs_hatchuno ON dbo.work_logs;
DROP INDEX IF EXISTS IDX_work_logs_status ON dbo.work_logs;
DROP INDEX IF EXISTS IDX_work_logs_pending_ot ON dbo.work_logs;
GO

-- 日付範囲検索用
CREATE INDEX IDX_work_logs_time
ON dbo.work_logs (work_time);
GO

-- 社員+日付の複合インデックス (月別集計・個人実績表示用)
CREATE INDEX IDX_work_logs_employee_time
ON dbo.work_logs (employee_no, work_time);
GO

-- 発注番号検索用
CREATE INDEX IDX_work_logs_hatchuno
ON dbo.work_logs (hatchuno);
GO

-- ★ 承認ステータス検索用 (Filtered Index - 残業のみ)
-- 承認待ち一覧、月別承認状況などに使用
CREATE INDEX IDX_work_logs_status
ON dbo.work_logs (status, work_ot, work_time)
WHERE work_ot > 0;
GO

-- ★ 社員別の承認待ち残業検索用 (Filtered Index)
-- 個人の承認状況確認に使用
CREATE INDEX IDX_work_logs_pending_ot
ON dbo.work_logs (employee_no, status, work_time)
WHERE work_ot > 0 AND status = 0;
GO

--------------------------------------------------------
-- 6. 確認用ビュー
--    employee テーブルと結合して表示名・種別ラベルを付加する
--------------------------------------------------------
CREATE VIEW dbo.vw_work_logs_detail
AS
SELECT
    w.work_id,
    w.employee_no,
    e.employee_name,
    w.hatchuno,
    w.sagyo_naiyo,
    w.sagyo_setsumei,
    w.irai_sha,
    w.busho,
    w.work_time,
    w.work_hours,
    w.work_ot,
    CASE w.work_ot
        WHEN 0 THEN N'通常勤務'
        WHEN 1 THEN N'残業'
        WHEN 2 THEN N'休日出勤'
        ELSE        N'不明'
    END AS work_ot_label,
    -- ★ 承認関連 (残業のみ有効)
    w.status,
    CASE 
        WHEN w.work_ot = 0 THEN NULL  -- 通常勤務は承認不要
        WHEN w.status = 0 THEN N'申請中'
        WHEN w.status = 1 THEN N'承認済'
        WHEN w.status = 2 THEN N'却下'
        ELSE N'不明'
    END AS status_label,
    w.approved_by,
    w.approved_at,
    w.reject_reason,
    w.created_at,
    w.updated_at
FROM dbo.work_logs w
JOIN dbo.employee e ON w.employee_no = e.employee_no;
GO

--------------------------------------------------------
-- 7. 権限付与
--------------------------------------------------------
GRANT SELECT ON dbo.vw_work_logs_detail TO hruser;
GO

--------------------------------------------------------
-- 8. 完了メッセージ
--------------------------------------------------------
PRINT N'テーブル work_logs の作成が完了しました。';
PRINT N'';
PRINT N'【カラム構成】';
PRINT N'  - 基本カラム: work_id, employee_no, work_time, work_hours, work_ot';
PRINT N'  - 作業情報: hatchuno, sagyo_naiyo, sagyo_setsumei, irai_sha, busho';
PRINT N'  - 承認関連: status, approved_by, approved_at, reject_reason';
PRINT N'';
PRINT N'【インデックス】';
PRINT N'  - UQ_work_logs_nodup          : hatchuno ベース重複防止';
PRINT N'  - IDX_work_logs_time          : 日付検索';
PRINT N'  - IDX_work_logs_employee_time : 月別集計';
PRINT N'  - IDX_work_logs_hatchuno      : 発注番号検索';
PRINT N'  - IDX_work_logs_status        : 残業承認検索 (Filtered)';
PRINT N'  - IDX_work_logs_pending_ot    : 社員別承認待ち検索 (Filtered)';
PRINT N'';
PRINT N'【ルール】';
PRINT N'  - work_ot = 0 (通常勤務) → status = NULL (承認不要)';
PRINT N'  - work_ot > 0 (残業)     → status = 0/1/2 (承認フロー)';
GO
