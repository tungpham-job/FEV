/* =====================================================
   FILE: Creat_TB_leave_requests.sql
   DATABASE: ATTENDANCE
   TABLE: leave_requests
   機能:
     - 従業員の休暇申請を管理する
     - 物理削除方式 (is_deleted なし)
     - 承認フロー対応 (status: 申請中/承認/却下)
   変更:
     - leave_type: 0=有給 1=無給 2=特別 (半休を分離)
     - leave_ofday: 0=終日 1=AM休 2=PM休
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

IF OBJECT_ID(N'dbo.vw_leave_requests_detail', N'V') IS NOT NULL
    DROP VIEW dbo.vw_leave_requests_detail;
GO

--------------------------------------------------------
-- 2. テーブル削除
--------------------------------------------------------
IF OBJECT_ID(N'dbo.leave_requests', N'U') IS NOT NULL
    DROP TABLE dbo.leave_requests;
GO

--------------------------------------------------------
-- 3. leave_requests テーブル作成
--------------------------------------------------------
CREATE TABLE dbo.leave_requests
(
    -- PK
    leave_id     BIGINT          IDENTITY(1,1)   NOT NULL,

    -- 社員番号 (FK → employee)
    employee_no  NVARCHAR(50)                    NOT NULL,

    -- 休暇日
    leave_date   DATE                            NOT NULL,

    -- 休暇種別
    -- 0=有給 1=無給 2=特別
    leave_type   TINYINT                         NOT NULL
                 CONSTRAINT DF_leave_type DEFAULT 0,

    -- 休暇区分 (全日・半日)
    -- 0=終日 1=AM休 2=PM休
    leave_ofday  TINYINT                         NOT NULL
                 CONSTRAINT DF_leave_ofday DEFAULT 0,

    -- 申請理由
    reason       NVARCHAR(500)                   NULL,

    -- 承認ステータス
    -- 0=申請中 1=承認 2=却下
    status       TINYINT                         NOT NULL
                 CONSTRAINT DF_leave_status DEFAULT 0,

    -- 承認者・承認日時
    approved_by  NVARCHAR(50)                    NULL,
    approved_at  DATETIME2(0)                    NULL,
	reject_reason NVARCHAR(500)                  NULL,

    -- 登録・更新日時
    created_at   DATETIME2(0)                    NOT NULL
                 CONSTRAINT DF_leave_created DEFAULT SYSDATETIME(),
    updated_at   DATETIME2(0)                    NULL,

    -- PK 制約
    CONSTRAINT PK_leave_requests
        PRIMARY KEY (leave_id),

    -- FK 制約: employee テーブルとの整合性
    CONSTRAINT FK_leave_employee
        FOREIGN KEY (employee_no)
        REFERENCES dbo.employee (employee_no),

    -- 値チェック制約
    CONSTRAINT CK_leave_type
        CHECK (leave_type IN (0, 1, 2)),

    CONSTRAINT CK_leave_ofday
        CHECK (leave_ofday IN (0, 1, 2)),

    CONSTRAINT CK_leave_status
        CHECK (status IN (0, 1, 2))
);
GO

--------------------------------------------------------
-- 4. 重複防止ユニークインデックス
--    同一社員・同一日・同一種別・同一区分の重複申請を防ぐ
--    AM休 と PM休 は同日に並存可能
--------------------------------------------------------
DROP INDEX IF EXISTS UQ_leave_emp_date_type_ofday ON dbo.leave_requests;
GO

CREATE UNIQUE INDEX UQ_leave_emp_date_type_ofday
ON dbo.leave_requests (employee_no, leave_date, leave_type, leave_ofday);
GO

--------------------------------------------------------
-- 5. 検索・集計用インデックス
--------------------------------------------------------
DROP INDEX IF EXISTS IDX_leave_employee ON dbo.leave_requests;
DROP INDEX IF EXISTS IDX_leave_date ON dbo.leave_requests;
DROP INDEX IF EXISTS IDX_leave_employee_date ON dbo.leave_requests;
DROP INDEX IF EXISTS IDX_leave_approved ON dbo.leave_requests;
GO

-- 社員別検索用
CREATE INDEX IDX_leave_employee
ON dbo.leave_requests (employee_no);
GO

-- 日付範囲検索用
CREATE INDEX IDX_leave_date
ON dbo.leave_requests (leave_date);
GO

-- 社員+日付の複合インデックス (月別集計・カレンダー表示用)
CREATE INDEX IDX_leave_employee_date
ON dbo.leave_requests (employee_no, leave_date);
GO

-- 承認済みのみのフィルタードインデックス (カレンダー表示の高速化)
CREATE INDEX IDX_leave_approved
ON dbo.leave_requests (employee_no, leave_date, leave_type, leave_ofday)
WHERE status = 1;
GO

--------------------------------------------------------
-- 6. 確認用ビュー
--    employee テーブルと結合して表示名・種別ラベルを付加する
--------------------------------------------------------
CREATE VIEW dbo.vw_leave_requests_detail
AS
SELECT
    lr.leave_id,
    lr.employee_no,
    e.employee_name,
    lr.leave_date,
    lr.leave_type,
    CASE lr.leave_type
        WHEN 0 THEN N'有給'
        WHEN 1 THEN N'無給'
        WHEN 2 THEN N'特別'
        ELSE        N'不明'
    END AS leave_type_label,
    lr.leave_ofday,
    CASE lr.leave_ofday
        WHEN 0 THEN N'終日'
        WHEN 1 THEN N'AM休'
        WHEN 2 THEN N'PM休'
        ELSE        N'不明'
    END AS leave_ofday_label,
    lr.reason,
    lr.status,
    CASE lr.status
        WHEN 0 THEN N'申請中'
        WHEN 1 THEN N'承認'
        WHEN 2 THEN N'却下'
        ELSE        N'不明'
    END AS status_label,
    lr.approved_by,
    lr.approved_at,
    lr.created_at,
    lr.updated_at
FROM dbo.leave_requests lr
JOIN dbo.employee e ON lr.employee_no = e.employee_no;
GO

--------------------------------------------------------
-- 7. 完了メッセージ
--------------------------------------------------------
PRINT N'テーブル leave_requests の作成が完了しました。';
PRINT N'  - leave_type             : 0=有給 1=無給 2=特別';
PRINT N'  - leave_ofday            : 0=終日 1=AM休 2=PM休';
PRINT N'  - UQ_leave_emp_date_type_ofday : 重複防止 OK';
PRINT N'  - IDX_leave_employee           : 社員別検索 OK';
PRINT N'  - IDX_leave_date               : 日付検索 OK';
PRINT N'  - IDX_leave_employee_date      : 月別集計 OK';
PRINT N'  - IDX_leave_approved           : 承認済フィルター OK';
PRINT N'  - vw_leave_requests_detail     : 確認用ビュー OK';
GO
