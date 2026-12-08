/* ============================================================
   FILE    : 4_Creat_SP_user_activity_logs.sql
   DATABASE: ATTENDANCE
   SP 一覧 :
     SP_Activity_Insert      : ユーザー操作ログを記録 (Fire-and-forget)
     SP_Activity_GetByPeriod : 期間・ユーザー・フォームでフィルターして取得 (未使用、将来用)
     SP_Activity_GetSummary  : フォーム別・ユーザー別利用統計を取得 (未使用、将来用)
   ============================================================ */

USE ATTENDANCE;
GO

-- 既存 SP を削除する
IF OBJECT_ID(N'dbo.SP_Activity_Insert',      N'P') IS NOT NULL DROP PROCEDURE dbo.SP_Activity_Insert;
IF OBJECT_ID(N'dbo.SP_Activity_GetByPeriod', N'P') IS NOT NULL DROP PROCEDURE dbo.SP_Activity_GetByPeriod;
IF OBJECT_ID(N'dbo.SP_Activity_GetSummary',  N'P') IS NOT NULL DROP PROCEDURE dbo.SP_Activity_GetSummary;
GO


/* ============================================================
   SP名  : SP_Activity_Insert
   機能  : ユーザー操作ログを記録する
   特徴  : Fire-and-forget — 失敗してもメイン業務処理を止めない
           OUTPUT パラメーター無し / エラー時は黙って終了
   引数  :
     @LoginUser     : ログインユーザー名
     @FormName      : フォーム名
     @ButtonCaption : 実行ボタン名
     @StartDay      : 対象期間開始 (NULL可)
     @EndDay        : 対象期間終了 (NULL可)
     @WorkDetails   : 追加情報 (NULL可)
   ============================================================ */
CREATE PROCEDURE dbo.SP_Activity_Insert
    @LoginUser     NVARCHAR(100),
    @FormName      NVARCHAR(100),
    @ButtonCaption NVARCHAR(100),
    @StartDay      DATE          = NULL,
    @EndDay        DATE          = NULL,
    @WorkDetails   NVARCHAR(MAX) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    -- バリデーション (失敗時は黙って終了 = 業務処理を止めない)
    IF NULLIF(LTRIM(RTRIM(@LoginUser)),     N'') IS NULL RETURN;
    IF NULLIF(LTRIM(RTRIM(@FormName)),      N'') IS NULL RETURN;
    IF NULLIF(LTRIM(RTRIM(@ButtonCaption)), N'') IS NULL RETURN;

    BEGIN TRY
        INSERT INTO dbo.user_activity_logs
            (login_user, form_name, button_caption, start_day, end_day, work_details)
        VALUES
            (@LoginUser, @FormName, @ButtonCaption, @StartDay, @EndDay, @WorkDetails);
    END TRY
    BEGIN CATCH
        -- ログ記録失敗は無視 (業務処理を止めないため)
        RETURN;
    END CATCH;
END
GO


/* ============================================================
   SP名  : SP_Activity_GetByPeriod
   機能  : 期間指定で操作ログを取得する
           ユーザー・フォームでさらにフィルター可能
           ※ 現在 VBA 未使用 — 将来の管理画面向け
   引数  :
     @DateFrom  : 開始日 (必須)
     @DateTo    : 終了日 (必須)
     @LoginUser : ユーザーフィルター (NULL=全員)
     @FormName  : フォームフィルター (NULL=全フォーム)
   ============================================================ */
CREATE PROCEDURE dbo.SP_Activity_GetByPeriod
    @DateFrom  DATE,
    @DateTo    DATE,
    @LoginUser NVARCHAR(100) = NULL,
    @FormName  NVARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        log_id,
        login_user,
        form_name,
        button_caption,
        start_day,
        end_day,
        work_details,
        action_at
    FROM dbo.user_activity_logs
    WHERE action_at >= @DateFrom
      AND action_at <  DATEADD(DAY, 1, @DateTo)
      AND (@LoginUser IS NULL OR login_user = @LoginUser)
      AND (@FormName  IS NULL OR form_name  = @FormName)
    ORDER BY action_at DESC;
END
GO


/* ============================================================
   SP名  : SP_Activity_GetSummary
   機能  : フォーム別・ユーザー別の利用統計を取得する
           「誰がどのフォームを何回使ったか」
           ※ 現在 VBA 未使用 — 将来の管理画面向け
   引数  :
     @DateFrom : 開始日 (必須)
     @DateTo   : 終了日 (必須)
   出力  :
     form_name   : フォーム名
     login_user  : ユーザー名
     usage_count : 利用回数
     first_used  : 初回利用日時
     last_used   : 最終利用日時
   ============================================================ */
CREATE PROCEDURE dbo.SP_Activity_GetSummary
    @DateFrom  DATE,
    @DateTo    DATE
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        form_name,
        login_user,
        COUNT(*)       AS usage_count,
        MIN(action_at) AS first_used,
        MAX(action_at) AS last_used
    FROM dbo.user_activity_logs
    WHERE action_at >= @DateFrom
      AND action_at <  DATEADD(DAY, 1, @DateTo)
    GROUP BY form_name, login_user
    ORDER BY form_name, usage_count DESC;
END
GO


-- GRANT EXECUTE
GRANT EXECUTE ON dbo.SP_Activity_Insert      TO hruser;
GRANT EXECUTE ON dbo.SP_Activity_GetByPeriod TO hruser;
GRANT EXECUTE ON dbo.SP_Activity_GetSummary  TO hruser;
GO

PRINT N'4_Creat_SP_user_activity_logs.sql 作成完了';
PRINT N'  - SP_Activity_Insert      : ログ記録 OK';
PRINT N'  - SP_Activity_GetByPeriod : 期間別取得 OK (将来用)';
PRINT N'  - SP_Activity_GetSummary  : 利用統計 OK (将来用)';
PRINT N'  - GRANT hruser            : 権限付与 OK';
GO
