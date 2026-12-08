/* =====================================================
   FILE: 2_Creat_TB_user_activity_logs.sql
   DATABASE: ATTENDANCE
   TABLE: user_activity_logs
   機能:
     - FEV案件管理システム.xlsm の特定フォームでの
       「実行ボタン」操作を記録する (使用統計用)
   対象フォーム:
     - Frm_3WorkExport
     - Frm_4PeopleExport
     - Frm_5AttendanceReport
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

IF OBJECT_ID(N'dbo.vw_user_activity_logs', N'V') IS NOT NULL
    DROP VIEW dbo.vw_user_activity_logs;
GO

--------------------------------------------------------
-- 2. テーブル削除
--------------------------------------------------------
IF OBJECT_ID(N'dbo.user_activity_logs', N'U') IS NOT NULL
    DROP TABLE dbo.user_activity_logs;
GO

--------------------------------------------------------
-- 3. user_activity_logs テーブル作成
--------------------------------------------------------
CREATE TABLE dbo.user_activity_logs
(
    -- PK
    log_id          BIGINT          IDENTITY(1,1)   NOT NULL,

    -- 誰が (ログインユーザー名)
    login_user    NVARCHAR(100)                   NOT NULL,

    -- どのフォームで
    -- Frm_3WorkExport / Frm_4PeopleExport / Frm_5AttendanceReport
    form_name       NVARCHAR(100)                   NOT NULL,

    -- 何を (実行ボタンの Caption)
    -- 例: "出力実行", "エクスポート"
    button_caption  NVARCHAR(100)                   NOT NULL,

    -- 期間: 開始日 (txtStartDay の yyyy-mm-dd)
    start_day       DATE                            NULL,

    -- 期間: 終了日 (txtEndDay の yyyy-mm-dd)
    end_day         DATE                            NULL,

    -- 操作の詳細情報 (自由テキスト / 省略可)
    work_details    NVARCHAR(MAX)                   NULL,

    -- 操作日時 (いつ)
    action_at       DATETIME2(0)                    NOT NULL
                    CONSTRAINT DF_user_activity_at DEFAULT SYSDATETIME(),

    -- PK 制約
    CONSTRAINT PK_user_activity_logs
        PRIMARY KEY (log_id)
);
GO

--------------------------------------------------------
-- 4. 検索・集計用インデックス
--------------------------------------------------------

-- 期間検索用 (action_at で最近の操作を絞り込み)
CREATE INDEX IDX_activity_action_at
ON dbo.user_activity_logs (action_at DESC);
GO

-- ユーザー別の利用状況用
CREATE INDEX IDX_activity_user
ON dbo.user_activity_logs (login_user, action_at DESC);
GO

-- フォーム別の利用統計用
CREATE INDEX IDX_activity_form
ON dbo.user_activity_logs (form_name, action_at DESC);
GO

--------------------------------------------------------
-- 5. 確認用ビュー
--------------------------------------------------------
CREATE VIEW dbo.vw_user_activity_logs
AS
SELECT
    log_id,
    login_user,
    form_name,
    button_caption,
    start_day,
    end_day,
    work_details,
    -- 補助: 詳細情報の文字数
    ISNULL(LEN(work_details), 0) AS work_details_count,
    action_at
FROM dbo.user_activity_logs;
GO

--------------------------------------------------------
-- 6. 権限付与
--------------------------------------------------------
GRANT SELECT ON dbo.vw_user_activity_logs TO hruser;
GO

--------------------------------------------------------
-- 7. 完了メッセージ
--------------------------------------------------------
PRINT N'テーブル user_activity_logs の作成が完了しました。';
PRINT N'';
PRINT N'【記録対象】';
PRINT N'  - Frm_3WorkExport';
PRINT N'  - Frm_4PeopleExport';
PRINT N'  - Frm_5AttendanceReport';
PRINT N'';
PRINT N'【カラム構成】';
PRINT N'  - login_user    : 誰が (ログインユーザー名)';
PRINT N'  - form_name       : どのフォームで';
PRINT N'  - button_caption  : 何を (ボタンのキャプション)';
PRINT N'  - start_day       : 期間開始日';
PRINT N'  - end_day         : 期間終了日';
PRINT N'  - work_details    : 操作の詳細情報';
PRINT N'  - action_at       : いつ';
GO
