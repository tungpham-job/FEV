/* =====================================================
   FILE: 3_Creat_TB_monthly_incexp.sql  (v4)
   DATABASE: ATTENDANCE
   TABLE: monthly_incexp  (旧 monthly_expenses をリネーム)
   変更点 v4:
     - テーブル名: monthly_expenses → monthly_incexp
     - is_income BIT NOT NULL DEFAULT 0 追加
       0 = Chi/支出 → 固定費として集計
       1 = Thu/収入 → その他収入として集計
     - category_code は後方互換のため残す
   ===================================================== */

-- ★ 実行前にバックアップを取得する
USE master;
EXEC master.dbo.SP_BackupAttendance;
GO

/* 既存 DB への移行 (初回のみ実行):
   EXEC sp_rename 'dbo.monthly_expenses', 'monthly_incexp';
   ALTER TABLE dbo.monthly_incexp
   ADD is_income BIT NOT NULL CONSTRAINT DF_incexp_is_income DEFAULT 0;
*/
USE ATTENDANCE;
GO

IF OBJECT_ID(N'dbo.vw_monthly_incexp_detail',  N'V') IS NOT NULL DROP VIEW dbo.vw_monthly_incexp_detail;
IF OBJECT_ID(N'dbo.vw_monthly_incexp_summary', N'V') IS NOT NULL DROP VIEW dbo.vw_monthly_incexp_summary;
-- 旧ビューも削除
IF OBJECT_ID(N'dbo.vw_monthly_expenses_detail',  N'V') IS NOT NULL DROP VIEW dbo.vw_monthly_expenses_detail;
IF OBJECT_ID(N'dbo.vw_monthly_expenses_summary', N'V') IS NOT NULL DROP VIEW dbo.vw_monthly_expenses_summary;
GO

IF OBJECT_ID(N'dbo.monthly_incexp', N'U') IS NOT NULL DROP TABLE dbo.monthly_incexp;
GO

CREATE TABLE dbo.monthly_incexp
(
    expense_id      BIGINT          IDENTITY(1,1)   NOT NULL,
    year_month      CHAR(7)                         NOT NULL,
    category_code   TINYINT                         NOT NULL,
    is_income       BIT                             NOT NULL
                    CONSTRAINT DF_incexp_is_income  DEFAULT 0,
    amount          DECIMAL(18, 2)                  NOT NULL,
    memo            NVARCHAR(500)                   NULL,
    created_by      NVARCHAR(100)                   NULL,
    created_at      DATETIME2(0)                    NOT NULL
                    CONSTRAINT DF_incexp_created_at DEFAULT SYSDATETIME(),
    updated_by      NVARCHAR(100)                   NULL,
    updated_at      DATETIME2(0)                    NULL,
    is_deleted      BIT                             NOT NULL
                    CONSTRAINT DF_incexp_is_deleted DEFAULT 0,

    CONSTRAINT PK_monthly_incexp    PRIMARY KEY (expense_id),
    CONSTRAINT CK_incexp_category   CHECK (category_code IN (1, 2, 3, 4)),
    CONSTRAINT CK_incexp_amount     CHECK (amount >= 0),
    CONSTRAINT CK_incexp_year_month CHECK (year_month LIKE N'[0-9][0-9][0-9][0-9]-[0-1][0-9]')
);
GO

DROP INDEX IF EXISTS IDX_incexp_yearmonth ON dbo.monthly_incexp;
DROP INDEX IF EXISTS IDX_incexp_category  ON dbo.monthly_incexp;
DROP INDEX IF EXISTS IDX_incexp_ym_active ON dbo.monthly_incexp;
GO

CREATE INDEX IDX_incexp_yearmonth ON dbo.monthly_incexp (year_month);
GO
CREATE INDEX IDX_incexp_category  ON dbo.monthly_incexp (category_code);
GO
CREATE INDEX IDX_incexp_ym_active
ON dbo.monthly_incexp (year_month, is_income, expense_id)
WHERE is_deleted = 0;
GO

CREATE VIEW dbo.vw_monthly_incexp_detail AS
SELECT
    expense_id,
    year_month,
    is_income,
    CASE is_income WHEN 1 THEN N'収入' ELSE N'支出' END AS direction_label,
    amount,
    memo,
    created_by,
    created_at,
    updated_by,
    updated_at
FROM dbo.monthly_incexp
WHERE is_deleted = 0;
GO

CREATE VIEW dbo.vw_monthly_incexp_summary AS
SELECT
    year_month,
    SUM(CASE WHEN is_income = 0 THEN amount ELSE 0 END) AS amount_fixed,
    SUM(CASE WHEN is_income = 1 THEN amount ELSE 0 END) AS amount_income_other
FROM dbo.monthly_incexp
WHERE is_deleted = 0
GROUP BY year_month;
GO

GRANT SELECT ON dbo.vw_monthly_incexp_detail  TO hruser;
GRANT SELECT ON dbo.vw_monthly_incexp_summary TO hruser;
GO
PRINT N'monthly_incexp テーブル v4 作成完了';
GO
