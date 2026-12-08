/* ============================================================
   FILE    : 4_Creat_SP_work_logs.sql
   DATABASE: ATTENDANCE
   SP 一覧 :
     SP_WorkLogs_Insert                      : 作業実績を登録 (重複チェック・上書きモード付き)
     SP_WorkLogs_Update                      : 作業実績を更新 (未使用、将来用)
     SP_WorkLogs_DeleteByDate                : 指定社員・指定日の全実績を物理削除
     SP_WorkLogs_DeleteRemoved               : 指定キー以外の実績を一括物理削除
     SP_WorkLogs_GetByEmp                    : 社員・期間別に実績を取得
     SP_WorkLogs_GetById                     : work_id 指定で実績を取得
     SP_WorkLogs_GetSummaryByHatchuno        : 発注番号別 work_ot 別工数集計
     SP_WorkLogs_ExistsToday                 : 指定社員・指定日のデータ存在確認
     SP_WorkLogs_GetSummaryByHatchunoAndEmployee : 発注番号別・社員別工数集計
     SP_WorkLogs_GetHoursByMonth             : 指定期間の工数と休暇情報を日別に集計
     SP_WorkLogs_GetNoHatchuno               : 発注番号なしの実績を取得
     SP_WorkLogs_GetByDateAndStatus          : 日付指定の OT 申請一覧を取得
     SP_WorkLogs_GetByMonthAndStatus         : 月指定の OT 申請一覧を取得
     SP_WorkLogs_GetAllByStatus              : 全期間の OT 申請一覧を取得 (ステータスでフィルター可)
     SP_WorkLogs_GetMonthSummary             : 月別 OT 承認状況サマリーを取得
     SP_WorkLogs_UpdateStatusBatch           : OT 申請を一括承認/却下
     SP_WorkLogs_GetByEmpsAndDateRange       : 複数社員の実績 + 休暇情報を期間指定で一括取得
     SP_WorkLogs_GetByEmpsAndDateRangeForPerson : 社員別・発注番号別工数集計
     SP_WorkLogs_GetByHatchuno               : 発注番号指定で全社員の実績を取得
     SP_WorkLogs_GetNormalSumByDateRange     : 期間内の通常勤務 work_hours を日別集計
     SP_Employee_GetActiveCount              : is_active=1 の社員数を取得
	 SP_WorkLogs_UpdateHatchuno				 : 発注番号を変更
   ============================================================ */

USE ATTENDANCE;
GO

-- 既存 SP を削除する
IF OBJECT_ID(N'dbo.SP_WorkLogs_Insert',                       N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_Insert;
IF OBJECT_ID(N'dbo.SP_WorkLogs_Update',                       N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_Update;
IF OBJECT_ID(N'dbo.SP_WorkLogs_DeleteByDate',                 N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_DeleteByDate;
IF OBJECT_ID(N'dbo.SP_WorkLogs_DeleteRemoved',                N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_DeleteRemoved;
IF OBJECT_ID(N'dbo.SP_WorkLogs_GetByEmp',                     N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_GetByEmp;
IF OBJECT_ID(N'dbo.SP_WorkLogs_GetById',                      N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_GetById;
IF OBJECT_ID(N'dbo.SP_WorkLogs_GetSummaryByHatchuno',         N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_GetSummaryByHatchuno;
IF OBJECT_ID(N'dbo.SP_WorkLogs_ExistsToday',                  N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_ExistsToday;
IF OBJECT_ID(N'dbo.SP_WorkLogs_GetSummaryByHatchunoAndEmployee', N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_GetSummaryByHatchunoAndEmployee;
IF OBJECT_ID(N'dbo.SP_WorkLogs_GetHoursByMonth',              N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_GetHoursByMonth;
IF OBJECT_ID(N'dbo.SP_WorkLogs_GetNoHatchuno',                N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_GetNoHatchuno;
IF OBJECT_ID(N'dbo.SP_WorkLogs_GetByDateAndStatus',           N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_GetByDateAndStatus;
IF OBJECT_ID(N'dbo.SP_WorkLogs_GetByMonthAndStatus',          N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_GetByMonthAndStatus;
IF OBJECT_ID(N'dbo.SP_WorkLogs_GetAllByStatus',               N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_GetAllByStatus;
IF OBJECT_ID(N'dbo.SP_WorkLogs_GetMonthSummary',              N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_GetMonthSummary;
IF OBJECT_ID(N'dbo.SP_WorkLogs_UpdateStatusBatch',            N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_UpdateStatusBatch;
IF OBJECT_ID(N'dbo.SP_WorkLogs_GetByEmpsAndDateRange',        N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_GetByEmpsAndDateRange;
IF OBJECT_ID(N'dbo.SP_WorkLogs_GetByEmpsAndDateRangeForPerson', N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_GetByEmpsAndDateRangeForPerson;
IF OBJECT_ID(N'dbo.SP_WorkLogs_GetByHatchuno',                N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_GetByHatchuno;
IF OBJECT_ID(N'dbo.SP_WorkLogs_GetNormalSumByDateRange',      N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_GetNormalSumByDateRange;
IF OBJECT_ID(N'dbo.SP_Employee_GetActiveCount',               N'P') IS NOT NULL DROP PROCEDURE dbo.SP_Employee_GetActiveCount;
IF OBJECT_ID(N'dbo.SP_WorkLogs_UpdateHatchuno',               N'P') IS NOT NULL DROP PROCEDURE dbo.SP_WorkLogs_UpdateHatchuno;
GO

CREATE PROCEDURE dbo.SP_WorkLogs_Insert
    @EmployeeNo     NVARCHAR(50),
    @WorkTime       DATE,
    @WorkHours      DECIMAL(4,1),
    @WorkOt         TINYINT        = 0,
    @Hatchuno       NVARCHAR(100)  = NULL,
    @SagyoNaiyo     NVARCHAR(200)  = NULL,
    @SagyoSetsumei  NVARCHAR(500)  = NULL,
    @Iraisha        NVARCHAR(100)  = NULL,
    @Busho          NVARCHAR(100)  = NULL,
    @OverwriteMode  TINYINT        = 0,
    @ResultCode     INT            OUTPUT,
    @ResultMsg      NVARCHAR(500)  OUTPUT,
    @NewWorkId      BIGINT         OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SELECT @ResultCode = -1, @ResultMsg = N'', @NewWorkId = 0;

    -- バリデーション
    IF NULLIF(LTRIM(RTRIM(@EmployeeNo)), N'') IS NULL
    BEGIN
        SELECT @ResultCode = -1, @ResultMsg = N'エラー: 社員番号が入力されていません。'; RETURN;
    END
    IF @WorkTime IS NULL
    BEGIN
        SELECT @ResultCode = -1, @ResultMsg = N'エラー: 作業日が入力されていません。'; RETURN;
    END
    IF @WorkHours < 0.5 OR @WorkHours > 24.0
    BEGIN
        SELECT @ResultCode = -1, @ResultMsg = N'エラー: 作業時間は 0.5 から 24.0 の範囲で入力してください。'; RETURN;
    END
    IF @WorkOt NOT IN (0, 1, 2)
    BEGIN
        SELECT @ResultCode = -1, @ResultMsg = N'エラー: 作業種別は 0/1/2 を指定してください。'; RETURN;
    END
    IF NOT EXISTS (SELECT 1 FROM dbo.employee WHERE employee_no = @EmployeeNo AND is_active = 1)
    BEGIN
        SELECT @ResultCode = -1,
               @ResultMsg  = N'エラー: 社員番号 [' + @EmployeeNo + N'] はマスターに存在しないか無効です。'; RETURN;
    END

    -- 重複チェック
    DECLARE @ExistingId BIGINT = NULL;
    DECLARE @ExistingStatus TINYINT = NULL;

    -- 発注番号が実際に存在する場合のみ重複チェック (他の作業: hatchuno='' はスキップ)
    IF NULLIF(LTRIM(RTRIM(@Hatchuno)), N'') IS NOT NULL
    BEGIN
        SELECT 
            @ExistingId = work_id,
            @ExistingStatus = status
        FROM dbo.work_logs
        WHERE employee_no = @EmployeeNo
          AND hatchuno    = @Hatchuno
          AND work_time   = @WorkTime
          AND work_ot     = @WorkOt;
    END

    -- ★★★ status 決定ロジック ★★★
    -- 新規:
    --   work_ot = 0 → NULL (承認不要)
    --   work_ot > 0 → 0 (申請中)
    -- 上書き:
    --   既存 status = NULL → NULL のまま (work_ot=0 の場合)
    --   既存 status = 0 (申請中) → 0 のまま
    --   既存 status = 1 (承認済) → 1 のまま ★ 維持
    --   既存 status = 2 (却下)   → 0 (申請中) ★ リセット
    -- 他の作業判定: work_ot=0 かつ hatchuno が NULL または空文字
    DECLARE @IsOtherWork BIT = 0;
    IF @WorkOt = 0 AND NULLIF(LTRIM(RTRIM(@Hatchuno)), N'') IS NULL
        SET @IsOtherWork = 1;

    DECLARE @NewStatus TINYINT = NULL;
    
    IF @ExistingId IS NULL
    BEGIN
        -- 新規登録
        IF @WorkOt > 0 OR @IsOtherWork = 1
            SET @NewStatus = 0;   -- 申請中
        ELSE
            SET @NewStatus = NULL; -- 定時(発注あり): 承認不要
    END
    ELSE
    BEGIN
        -- 上書き
        IF @ExistingStatus = 2
            SET @NewStatus = 0   -- 却下 → 申請中
        ELSE
            SET @NewStatus = @ExistingStatus;  -- それ以外は維持
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        IF @ExistingId IS NULL
        BEGIN
            -- 新規登録
            INSERT INTO dbo.work_logs
                (employee_no, work_time, work_hours, work_ot,
                 hatchuno, sagyo_naiyo, sagyo_setsumei, irai_sha, busho,
                 status)
            VALUES
                (@EmployeeNo, @WorkTime, @WorkHours, @WorkOt,
                 @Hatchuno, @SagyoNaiyo, @SagyoSetsumei, @Iraisha, @Busho,
                 @NewStatus);

            SET @NewWorkId  = SCOPE_IDENTITY();
            SET @ResultCode = 0;
            
            IF @WorkOt > 0
                SET @ResultMsg = N'登録完了: 残業申請を登録しました。承認待ちです。(ID=' + CAST(@NewWorkId AS NVARCHAR) + N')';
            ELSE
                SET @ResultMsg = N'登録完了: 新規登録しました。(ID=' + CAST(@NewWorkId AS NVARCHAR) + N')';
        END
        ELSE IF @OverwriteMode = 1
        BEGIN
            -- ★★★ 上書き更新 (status を明示的に SET) ★★★
            UPDATE dbo.work_logs
            SET work_hours     = @WorkHours,
                hatchuno       = @Hatchuno,
                sagyo_naiyo    = @SagyoNaiyo,
                sagyo_setsumei = @SagyoSetsumei,
                irai_sha       = @Iraisha,
                busho          = @Busho,
                status         = @NewStatus,    -- ★ 明示的に設定
                updated_at     = SYSDATETIME()
            WHERE work_id      = @ExistingId;

            SET @NewWorkId  = @ExistingId;
            SET @ResultCode = 1;
            
            -- メッセージ
            IF @ExistingStatus = 2
                SET @ResultMsg = N'更新完了: 却下されたデータを再申請しました。(ID=' + CAST(@ExistingId AS NVARCHAR) + N')';
            ELSE IF @ExistingStatus = 1
                SET @ResultMsg = N'更新完了: 上書きしました。状態は[承認済]のままです。(ID=' + CAST(@ExistingId AS NVARCHAR) + N')';
            ELSE IF @ExistingStatus = 0
                SET @ResultMsg = N'更新完了: 上書きしました。状態は[申請中]のままです。(ID=' + CAST(@ExistingId AS NVARCHAR) + N')';
            ELSE
                SET @ResultMsg = N'更新完了: 既存レコードを上書きしました。(ID=' + CAST(@ExistingId AS NVARCHAR) + N')';
        END
        ELSE
        BEGIN
            -- スキップ
            SET @NewWorkId  = @ExistingId;
            SET @ResultCode = 2;
            SET @ResultMsg  = N'スキップ: 同一データが既に存在します。(ID=' + CAST(@ExistingId AS NVARCHAR) + N')';
        END

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        SET @ResultCode = -1;
        SET @ResultMsg  = N'システムエラー: ' + ERROR_MESSAGE();
    END CATCH;
END
GO


/* ============================================================
   SP名  : SP_WorkLogs_Update
   機能  : 作業実績を更新する
   引数  :
     @WorkId        : 更新対象の work_id
     @WorkHours     : 作業時間
     @WorkOt        : 作業種別 (0=通常 1=残業 2=休日出勤)
     @Hatchuno      : 発注番号
     @SagyoNaiyo    : 作業内容
     @SagyoSetsumei : 作業説明
     @Iraisha       : 依頼者
     @Busho         : 所属部署
   戻り値:
     @ResultCode    : 0=成功 -1=エラー
     @ResultMsg     : 処理結果メッセージ
   ============================================================ */
CREATE PROCEDURE dbo.SP_WorkLogs_Update
    @WorkId         BIGINT,
    @WorkHours      DECIMAL(4,1),
    @WorkOt         TINYINT,
    @Hatchuno       NVARCHAR(100)  = NULL,
    @SagyoNaiyo     NVARCHAR(200)  = NULL,
    @SagyoSetsumei  NVARCHAR(500)  = NULL,
    @Iraisha        NVARCHAR(100)  = NULL,
    @Busho          NVARCHAR(100)  = NULL,
    @ResultCode     INT            OUTPUT,
    @ResultMsg      NVARCHAR(500)  OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SELECT @ResultCode = -1, @ResultMsg = N'';

    -- 存在チェック (is_deleted なし)
    IF NOT EXISTS (SELECT 1 FROM dbo.work_logs WHERE work_id = @WorkId)
    BEGIN
        SET @ResultMsg = N'エラー: 指定された work_id [' + CAST(@WorkId AS NVARCHAR) + N'] が見つかりません。'; RETURN;
    END
    IF @WorkHours < 0.5 OR @WorkHours > 24.0
    BEGIN
        SET @ResultMsg = N'エラー: 作業時間は 0.5 から 24.0 の範囲で入力してください。'; RETURN;
    END
    IF @WorkOt NOT IN (0, 1, 2)
    BEGIN
        SET @ResultMsg = N'エラー: 作業種別は 0 / 1 / 2 を指定してください。'; RETURN;
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE dbo.work_logs
        SET work_hours     = @WorkHours,
            work_ot        = @WorkOt,
            hatchuno       = @Hatchuno,
            sagyo_naiyo    = @SagyoNaiyo,
            sagyo_setsumei = @SagyoSetsumei,
            irai_sha       = @Iraisha,
            busho          = @Busho,
            updated_at     = SYSDATETIME()
        WHERE work_id      = @WorkId;

        COMMIT TRANSACTION;
        SET @ResultCode = 0;
        SET @ResultMsg  = N'更新完了: work_id=' + CAST(@WorkId AS NVARCHAR) + N' を更新しました。';
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        SET @ResultCode = -1;
        SET @ResultMsg  = N'システムエラー: ' + ERROR_MESSAGE();
    END CATCH;
END
GO

/* ============================================================
   SP名  : SP_WorkLogs_DeleteRemoved
   機能  : 指定された employee_no + work_time のレコードのうち
           @KeepKeys に含まれないものを一括削除 (1回のDELETE)
   引数  :
     @EmployeeNo  : 社員番号
     @WorkTime    : 作業日
     @KeepKeys    : "hatchuno1|0,hatchuno2|1,..." 形式の文字列
                    空文字列 → 全削除
   戻り値:
     @DeletedCount : 削除件数
     @ResultCode   : 0=成功 -1=エラー
     @ResultMsg    : メッセージ
   ============================================================ */
CREATE PROCEDURE dbo.SP_WorkLogs_DeleteRemoved
    @EmployeeNo    NVARCHAR(50),
    @WorkTime      DATE,
    @KeepKeys      NVARCHAR(MAX),
    @DeletedCount  INT            OUTPUT,
    @ResultCode    INT            OUTPUT,
    @ResultMsg     NVARCHAR(500)  OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SELECT @DeletedCount = 0, @ResultCode = -1, @ResultMsg = N'';

    -- バリデーション
    IF NULLIF(LTRIM(RTRIM(@EmployeeNo)), N'') IS NULL
    BEGIN
        SET @ResultMsg = N'エラー: 社員番号が指定されていません。';
        RETURN;
    END

    IF @WorkTime IS NULL
    BEGIN
        SET @ResultMsg = N'エラー: 作業日が指定されていません。';
        RETURN;
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        IF NULLIF(LTRIM(RTRIM(@KeepKeys)), N'') IS NULL
        BEGIN
            -- ★ KeepKeys が空 → その日の全レコードを削除 ★
            DELETE FROM dbo.work_logs
            WHERE employee_no = @EmployeeNo
              AND work_time   = @WorkTime;
        END
        ELSE
        BEGIN
            -- ★ String を分解 → 残すキーをテーブル変数に格納 ★
            DECLARE @KeepTable TABLE (
                hatchuno NVARCHAR(100) NOT NULL DEFAULT N'',
                work_ot  TINYINT       NOT NULL,
                PRIMARY KEY (hatchuno, work_ot)
            );

            -- "FEV-001|0,FEV-002|1,|0" → 各行に分解
            -- hatchuno が空文字 (他の作業 work_ot=0) も正しく処理
            INSERT INTO @KeepTable (hatchuno, work_ot)
            SELECT 
                LEFT(value, CHARINDEX('|', value) - 1),
                CAST(SUBSTRING(value, CHARINDEX('|', value) + 1, 10) AS TINYINT)
            FROM STRING_SPLIT(@KeepKeys, ',')
            WHERE CHARINDEX('|', value) > 0;

            -- ★ 1回の DELETE で UI に存在しないレコードを全削除 ★
            DELETE FROM dbo.work_logs
            WHERE employee_no = @EmployeeNo
              AND work_time   = @WorkTime
              AND NOT EXISTS (
                  SELECT 1 
                  FROM @KeepTable k
                  WHERE k.hatchuno = work_logs.hatchuno
                    AND k.work_ot  = work_logs.work_ot
              );
        END

        SET @DeletedCount = @@ROWCOUNT;
        SET @ResultCode   = 0;
        SET @ResultMsg    = N'削除完了: ' + CAST(@DeletedCount AS NVARCHAR) + N' 件';

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        SET @ResultCode = -1;
        SET @ResultMsg  = N'システムエラー: ' + ERROR_MESSAGE();
    END CATCH;
END
GO


/* ============================================================
   SP名  : SP_WorkLogs_DeleteByDate
   機能  : 指定社員・指定日の全作業実績を物理削除する
   引数  :
     @EmployeeNo : 社員番号
     @WorkTime   : 削除対象の作業日
   戻り値:
     @ResultCode : 0=成功 -1=エラー
     @ResultMsg  : 処理結果メッセージ
     @DeletedCnt : 削除件数
   ============================================================ */
CREATE PROCEDURE dbo.SP_WorkLogs_DeleteByDate
    @EmployeeNo  NVARCHAR(50),
    @WorkTime    DATE,
    @ResultCode  INT           OUTPUT,
    @ResultMsg   NVARCHAR(500) OUTPUT,
    @DeletedCnt  INT           OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SELECT @ResultCode = -1, @ResultMsg = N'', @DeletedCnt = 0;

    IF NULLIF(LTRIM(RTRIM(@EmployeeNo)), N'') IS NULL
    BEGIN
        SET @ResultMsg = N'エラー: 社員番号が入力されていません。'; RETURN;
    END
    IF @WorkTime IS NULL
    BEGIN
        SET @ResultMsg = N'エラー: 作業日が入力されていません。'; RETURN;
    END

    IF NOT EXISTS (
        SELECT 1 FROM dbo.work_logs
        WHERE employee_no = @EmployeeNo
          AND work_time   = @WorkTime
    )
    BEGIN
        SET @ResultCode = 0;
        SET @ResultMsg  = N'対象データが存在しません。';
        SET @DeletedCnt = 0;
        RETURN;
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        -- 物理削除
        DELETE FROM dbo.work_logs
        WHERE employee_no = @EmployeeNo
          AND work_time   = @WorkTime;

        SET @DeletedCnt = @@ROWCOUNT;
        SET @ResultCode = 0;
        SET @ResultMsg  = N'削除完了: ' + CAST(@DeletedCnt AS NVARCHAR) + N' 件を削除しました。';

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        SET @ResultCode = -1;
        SET @ResultMsg  = N'システムエラー: ' + ERROR_MESSAGE();
    END CATCH;
END
GO

/* ============================================================
   SP名  : SP_WorkLogs_GetByEmp
   機能  : 社員別の作業実績を取得 (承認情報付き)
   引数  :
     @EmployeeNo : 社員番号 (NULL = 全員)
     @DateFrom   : 開始日 (NULL = 制限なし)
     @DateTo     : 終了日 (NULL = 制限なし)
   ============================================================ */
CREATE PROCEDURE dbo.SP_WorkLogs_GetByEmp
    @EmployeeNo NVARCHAR(50) = NULL,
    @DateFrom   DATE         = NULL,
    @DateTo     DATE         = NULL
AS
BEGIN
    SET NOCOUNT ON;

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
        -- ★ 承認関連 (新規追加)
        w.status,
        CASE 
            WHEN w.work_ot = 0 THEN NULL  -- 通常勤務は承認不要
            WHEN w.status = 0 THEN N'OT申請中'
            WHEN w.status = 1 THEN N'OT承認'
            WHEN w.status = 2 THEN N'OT却下'
            ELSE N'不明'
        END AS status_label,
        w.approved_by,
        w.approved_at,
        w.reject_reason,
        w.created_at,
        w.updated_at
    FROM dbo.work_logs w
    JOIN dbo.employee e ON w.employee_no = e.employee_no
    WHERE (@EmployeeNo IS NULL OR w.employee_no = @EmployeeNo)
      AND (@DateFrom   IS NULL OR w.work_time  >= @DateFrom)
      AND (@DateTo     IS NULL OR w.work_time  <= @DateTo)
    ORDER BY
        w.work_time   DESC,
        w.employee_no ASC,
        CASE WHEN w.work_ot = 0 THEN 0 ELSE 1 END ASC,  -- 定時を先、OT系を末尾へ
        w.hatchuno    ASC;
END
GO

/* =====================================================
   FILE: SP_WorkLogs_GetById.sql
   DATABASE: ATTENDANCE
   機能: work_id を指定して work_logs テーブルの全カラムを取得
   ===================================================== */
CREATE PROCEDURE dbo.SP_WorkLogs_GetById
    @WorkId BIGINT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        w.work_id,
        w.employee_no,
        e.employee_name,
        w.work_time,
        w.hatchuno,
        w.sagyo_naiyo,
        w.sagyo_setsumei,
        w.irai_sha,
        w.busho,
        w.work_hours,
        w.work_ot,
        CASE w.work_ot
            WHEN 0 THEN N'通常勤務'
            WHEN 1 THEN N'残業'
            WHEN 2 THEN N'休日出勤'
            ELSE        N'不明'
        END AS work_ot_label,
        w.status,
        CASE 
            WHEN w.status = 0 THEN N'申請中'
            WHEN w.status = 1 THEN N'承認済'
            WHEN w.status = 2 THEN N'却下'
            ELSE N''
        END AS status_label,
        w.approved_by,
        w.approved_at,
        w.reject_reason,
        w.created_at,
        w.updated_at
    FROM dbo.work_logs w
    LEFT JOIN dbo.employee e ON w.employee_no = e.employee_no
    WHERE w.work_id = @WorkId;
END
GO

/* ============================================================
   SP名  : SP_WorkLogs_GetSummaryByHatchuno
   機能  : 発注番号ごとに work_ot 別の work_hours を集計する
   引数  :
     @Hatchuno   : 発注番号
   出力列:
     hours_normal : 通常勤務合計 (work_ot=0)
     hours_ot     : 残業合計     (work_ot=1)
     hours_holiday   : 休日出勤合計 (work_ot=2)
   ============================================================ */
CREATE PROCEDURE dbo.SP_WorkLogs_GetSummaryByHatchuno
    @Hatchuno    NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        SUM(CASE WHEN work_ot = 0 THEN work_hours ELSE 0 END) AS hours_normal,
        SUM(CASE WHEN work_ot = 1 THEN work_hours ELSE 0 END) AS hours_ot,
        SUM(CASE WHEN work_ot = 2 THEN work_hours ELSE 0 END) AS hours_holiday
    FROM dbo.work_logs
    WHERE hatchuno = @Hatchuno;
END
GO


/* ============================================================
   SP名  : SP_WorkLogs_ExistsToday
   機能  : 指定社員・指定日の作業日誌が存在するか確認する
   引数  :
     @EmployeeNo : 社員番号
     @WorkTime   : 確認対象の作業日
   戻り値:
     @IsExists   : 1=存在する 0=存在しない
     @Count      : 該当件数
   ============================================================ */
CREATE PROCEDURE dbo.SP_WorkLogs_ExistsToday
    @EmployeeNo  NVARCHAR(50),
    @WorkTime    DATE,
    @IsExists    BIT     OUTPUT,
    @Count       INT     OUTPUT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT @IsExists = 0, @Count = 0;

    IF NULLIF(LTRIM(RTRIM(@EmployeeNo)), N'') IS NULL
    BEGIN
        SELECT @IsExists = 0, @Count = 0; RETURN;
    END
    IF @WorkTime IS NULL
    BEGIN
        SELECT @IsExists = 0, @Count = 0; RETURN;
    END

    -- 件数取得 (is_deleted なし)
    SELECT @Count = COUNT(1)
    FROM dbo.work_logs
    WHERE employee_no = @EmployeeNo
      AND work_time   = @WorkTime;

    IF @Count > 0
        SET @IsExists = 1;
END
GO

/* ============================================================
   SP名  : SP_WorkLogs_GetSummaryByHatchunoAndEmployee
   機能  : 発注番号別・社員別の工数集計
   引数  :
     @Hatchuno : 発注番号
   出力  :
     employee_no   : 社員番号
     hours_normal  : 通常勤務合計 (work_ot=0)
     hours_ot      : 残業合計 (work_ot=1)
	 hours_holiday    : 休日出勤 (work_ot=2)
   ============================================================ */
CREATE PROCEDURE dbo.SP_WorkLogs_GetSummaryByHatchunoAndEmployee
    @Hatchuno NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;

    -- バリデーション
    IF NULLIF(LTRIM(RTRIM(@Hatchuno)), N'') IS NULL
    BEGIN
        RAISERROR(N'エラー: 発注番号が指定されていません。', 16, 1);
        RETURN;
    END

    -- 社員別に通常勤務・残業を集計
    SELECT
        employee_no,
        ISNULL(SUM(CASE WHEN work_ot = 0 THEN work_hours ELSE 0 END), 0) AS hours_normal,
        ISNULL(SUM(CASE WHEN work_ot = 1 THEN work_hours ELSE 0 END), 0) AS hours_ot,
		ISNULL(SUM(CASE WHEN work_ot = 2 THEN work_hours ELSE 0 END), 0) AS hours_holiday
    FROM dbo.work_logs
    WHERE hatchuno = @Hatchuno
    GROUP BY employee_no
    ORDER BY employee_no;

END
GO


/* ============================================================
   SP名  : SP_WorkLogs_GetHoursByMonth
   機能  : 指定期間の工数と休暇/OT承認情報を日別に集計
   引数  :
     @EmployeeNo : 社員番号
     @DateFrom   : 開始日
     @DateTo     : 終了日
   出力  :
     work_time         : 日付
     hours_normal      : 定時工数合計 (work_ot=0)
     hours_ot_approved : 承認済み残業工数合計 (work_ot=1 AND status=1)
     leave_status      : 休暇状態
                         0 = 休暇なし
                         1 = 終日休暇
                         2 = 半休AM
                         3 = 半休PM
     leave_reason      : 休暇理由
     leave_approved    : 休暇承認済みフラグ (BIT)
                         1 = 承認済み (status=1)
                         0 = 申請中/却下 (表示しない)
     has_ot_pending    : 申請中 OT があるか (BIT)
     has_ot_rejected   : 却下 OT があるか (BIT)
   ============================================================ */
CREATE PROCEDURE dbo.SP_WorkLogs_GetHoursByMonth
    @EmployeeNo NVARCHAR(50),
    @DateFrom   DATE,
    @DateTo     DATE
AS
BEGIN
    SET NOCOUNT ON;

    -- バリデーション
    IF NULLIF(LTRIM(RTRIM(@EmployeeNo)), N'') IS NULL
    BEGIN
        RAISERROR(N'エラー: 社員番号が指定されていません。', 16, 1);
        RETURN;
    END;

    IF @DateFrom IS NULL OR @DateTo IS NULL
    BEGIN
        RAISERROR(N'エラー: 日付範囲が指定されていません。', 16, 1);
        RETURN;
    END;

    -- 日付マスタを生成 (CTE)
    ;WITH DateRange AS (
        SELECT @DateFrom AS work_date
        UNION ALL
        SELECT DATEADD(DAY, 1, work_date)
        FROM DateRange
        WHERE work_date < @DateTo
    ),
    -- 工数集計 (status 別)
    WorkHours AS (
        SELECT
            work_time,
            -- 通常工数 (work_ot=0 かつ発注あり)
            SUM(CASE 
					WHEN work_ot = 0 AND NULLIF(LTRIM(RTRIM(hatchuno)), N'') IS NOT NULL THEN work_hours
					WHEN work_ot = 0 AND NULLIF(LTRIM(RTRIM(hatchuno)), N'') IS NULL AND status = 1 THEN work_hours
					ELSE 0
				END) AS hours_normal,
            -- 承認済み残業のみ (work_ot>0 AND status=1)
            SUM(CASE 
					WHEN work_ot > 0 AND status = 1 THEN work_hours 
					ELSE 0 
				END) AS hours_ot_approved,
            -- 申請中: OT または 他の作業 (work_ot=0, hatchuno='')
            MAX(CASE 
					WHEN (work_ot > 0 OR (work_ot = 0 AND NULLIF(LTRIM(RTRIM(hatchuno)), N'') IS NULL)) AND status = 0 THEN 1 
					ELSE 0 
				END) AS has_ot_pending,
            -- 却下: OT または 他の作業 (work_ot=0, hatchuno='')
            MAX(CASE 
					WHEN (work_ot > 0 OR (work_ot = 0 AND NULLIF(LTRIM(RTRIM(hatchuno)), N'') IS NULL)) AND status = 2 THEN 1 
					ELSE 0 
				END) AS has_ot_rejected
        FROM dbo.work_logs
        WHERE employee_no = @EmployeeNo
          AND work_time >= @DateFrom
          AND work_time <= @DateTo
        GROUP BY work_time
    ),
    -- 休暇情報 (承認済み + 申請中も含む)
    LeaveInfo AS (
        SELECT
            leave_date,
            leave_ofday,
            reason,
            status AS leave_status_value
        FROM dbo.leave_requests
        WHERE employee_no = @EmployeeNo
          AND leave_date >= @DateFrom
          AND leave_date <= @DateTo
          AND status IN (0, 1)  -- 申請中 + 承認済 (却下は除外)
    )
    -- 結合して返す
    SELECT
        d.work_date AS work_time,
        ISNULL(w.hours_normal, 0) AS hours_normal,
        ISNULL(w.hours_ot_approved, 0) AS hours_ot_approved,
        CASE 
            WHEN l.leave_ofday = 0 THEN 1  -- 終日
            WHEN l.leave_ofday = 1 THEN 2  -- 半休AM
            WHEN l.leave_ofday = 2 THEN 3  -- 半休PM
            ELSE 0  -- 休暇なし
        END AS leave_status,
        ISNULL(l.reason, N'') AS leave_reason,
        -- ★ 休暇承認済みフラグ (Q3: 承認済みのみ表示)
        CASE 
            WHEN l.leave_status_value = 1 THEN CAST(1 AS BIT)
            ELSE CAST(0 AS BIT)
        END AS leave_approved,
        -- ★ OT 状態フラグ
        ISNULL(CAST(w.has_ot_pending AS BIT), CAST(0 AS BIT)) AS has_ot_pending,
        ISNULL(CAST(w.has_ot_rejected AS BIT), CAST(0 AS BIT)) AS has_ot_rejected
    FROM DateRange d
    LEFT JOIN WorkHours w ON d.work_date = w.work_time
    LEFT JOIN LeaveInfo l ON d.work_date = l.leave_date
    --WHERE w.hours_normal IS NOT NULL 
    --   OR w.hours_ot_approved IS NOT NULL 
    --   OR w.has_ot_pending = 1
    --   OR w.has_ot_rejected = 1
    --   OR l.leave_ofday IS NOT NULL
	WHERE w.work_time IS NOT NULL   -- has work_log
		OR l.leave_date IS NOT NULL  -- or has leave
    ORDER BY d.work_date
    OPTION (MAXRECURSION 366);

END
GO

/* =====================================================
   SP名  : SP_WorkLogs_GetNoHatchuno
   機能  : 発注番号なし (hatchuno IS NULL) の作業実績を取得
   引数  :
     @DateFrom : 開始日 (NULL = 制限なし)
     @DateTo   : 終了日 (NULL = 制限なし)
   戻り値: work_logs × employee JOIN (9列)
   ===================================================== */
CREATE PROCEDURE dbo.SP_WorkLogs_GetNoHatchuno
    @DateFrom DATE = NULL,
    @DateTo   DATE = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        w.employee_no,
        e.employee_name,
        w.work_time,
        w.work_hours,
        CASE w.work_ot
            WHEN 0 THEN N'通常勤務'
            WHEN 1 THEN N'残業'
            WHEN 2 THEN N'休日出勤'
            ELSE        N'不明'
        END AS work_ot_label,
        w.sagyo_naiyo,
        w.sagyo_setsumei,
        w.irai_sha,
        w.busho
    FROM dbo.work_logs w
    JOIN dbo.employee  e ON w.employee_no = e.employee_no
    WHERE w.hatchuno IS NULL
      AND (@DateFrom IS NULL OR w.work_time >= @DateFrom)
      AND (@DateTo   IS NULL OR w.work_time <= @DateTo)
    ORDER BY w.work_time ASC, w.employee_no ASC;
END
GO


/* ============================================================
   SP_WorkLogs_GetByDateAndStatus
   ============================================================ */
CREATE PROCEDURE dbo.SP_WorkLogs_GetByDateAndStatus
    @WorkDate DATE,
    @Status   INT = -1
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        w.work_id, w.employee_no, e.employee_name,
        w.hatchuno, w.sagyo_naiyo, w.sagyo_setsumei,
        w.irai_sha, w.busho,
        w.work_time, w.work_hours, w.work_ot,
        CASE w.work_ot
            WHEN 1 THEN N'残業'
            WHEN 2 THEN N'休日出勤'
            ELSE        N'不明'
        END AS work_ot_label,
        w.status,
        CASE 
            WHEN w.status = 0 THEN N'申請中'
            WHEN w.status = 1 THEN N'承認済'
            WHEN w.status = 2 THEN N'却下'
            ELSE N'不明'
        END AS status_label,
        w.approved_by, w.approved_at, w.reject_reason,
        w.created_at, w.updated_at
    FROM dbo.work_logs w
    JOIN dbo.employee e ON w.employee_no = e.employee_no
    WHERE (
        w.work_ot > 0
        OR (w.work_ot = 0 AND NULLIF(LTRIM(RTRIM(w.hatchuno)), N'') IS NULL)
    )
      AND w.work_time = @WorkDate
      AND (@Status = -1 OR w.status = @Status)
    ORDER BY w.employee_no, w.work_time, w.hatchuno;
END
GO


/* ============================================================
   SP_WorkLogs_GetByMonthAndStatus
   ============================================================ */
CREATE PROCEDURE dbo.SP_WorkLogs_GetByMonthAndStatus
    @YearMonth NVARCHAR(7),
    @Status    INT = -1
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @DateFrom DATE;
    DECLARE @DateTo DATE;
    
    SET @DateFrom = CAST(@YearMonth + '-01' AS DATE);
    SET @DateTo = EOMONTH(@DateFrom);

    SELECT
        w.work_id, w.employee_no, e.employee_name,
        w.hatchuno, w.sagyo_naiyo, w.sagyo_setsumei,
        w.irai_sha, w.busho,
        w.work_time, w.work_hours, w.work_ot,
        CASE w.work_ot
            WHEN 1 THEN N'残業'
            WHEN 2 THEN N'休日出勤'
            ELSE        N'不明'
        END AS work_ot_label,
        w.status,
        CASE 
            WHEN w.status = 0 THEN N'申請中'
            WHEN w.status = 1 THEN N'承認済'
            WHEN w.status = 2 THEN N'却下'
            ELSE N'不明'
        END AS status_label,
        w.approved_by, w.approved_at, w.reject_reason,
        w.created_at, w.updated_at
    FROM dbo.work_logs w
    JOIN dbo.employee e ON w.employee_no = e.employee_no
    WHERE (
        w.work_ot > 0
        OR (w.work_ot = 0 AND NULLIF(LTRIM(RTRIM(w.hatchuno)), N'') IS NULL)
    )
      AND w.work_time >= @DateFrom
      AND w.work_time <= @DateTo
      AND (@Status = -1 OR w.status = @Status)
    ORDER BY w.work_time DESC, w.employee_no, w.hatchuno;
END
GO

/* ============================================================
   SP名  : SP_WorkLogs_GetAllByStatus
   機能  : 全期間の残業申請 (work_ot > 0) を取得する (ステータスでフィルター可能)
           通常勤務 (work_ot=0) は対象外
   引数  :
     @Status : NULL=全て / 0=申請中 / 1=承認済 / 2=却下
   ============================================================ */
CREATE PROCEDURE dbo.SP_WorkLogs_GetAllByStatus
    @Status TINYINT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        wl.work_id,
        wl.employee_no,
        wl.work_time,
        wl.work_hours,
        wl.work_ot,
        wl.hatchuno,
        wl.sagyo_naiyo,
        wl.sagyo_setsumei,
        wl.status,
        CASE wl.status
            WHEN 0 THEN N'申請中'
            WHEN 1 THEN N'承認済'
            WHEN 2 THEN N'却下'
            ELSE N'不明'
        END AS status_label,
        wl.approved_by,
        wl.approved_at,
        wl.reject_reason
    FROM dbo.work_logs wl
    WHERE (
        wl.work_ot > 0
        OR (wl.work_ot = 0 AND NULLIF(LTRIM(RTRIM(wl.hatchuno)), N'') IS NULL)
    )
    AND (@Status IS NULL OR wl.status = @Status)
    ORDER BY wl.work_time ASC, wl.employee_no ASC;
END
GO

/* ============================================================
   SP_WorkLogs_GetMonthSummary
   出力: work_date, employee_no, status, cnt
   employee_no を返すことで VBA で department フィルタ可能
   ============================================================ */
CREATE PROCEDURE dbo.SP_WorkLogs_GetMonthSummary
    @YearMonth NVARCHAR(7)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @DateFrom DATE;
    DECLARE @DateTo DATE;
    
    SET @DateFrom = CAST(@YearMonth + '-01' AS DATE);
    SET @DateTo = EOMONTH(@DateFrom);

    SELECT
        work_time AS work_date,
        employee_no,
        status,
        COUNT(*) AS cnt
    FROM dbo.work_logs
    WHERE (
        work_ot > 0
        OR (work_ot = 0 AND NULLIF(LTRIM(RTRIM(hatchuno)), N'') IS NULL)
    )
      AND work_time >= @DateFrom
      AND work_time <= @DateTo
      AND status IS NOT NULL
    GROUP BY work_time, employee_no, status
    ORDER BY work_time, employee_no, status;
END
GO


/* ============================================================
   SP_WorkLogs_UpdateStatusBatch (CSV String 方式)
   ============================================================ */
CREATE PROCEDURE dbo.SP_WorkLogs_UpdateStatusBatch
    @IdList       NVARCHAR(MAX),
    @NewStatus    TINYINT,
    @ApprovedBy   NVARCHAR(50),
    @RejectReason NVARCHAR(500) = NULL,
    @ResultMsg    NVARCHAR(500) OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @ResultMsg = N'';

    IF NULLIF(LTRIM(RTRIM(@IdList)), N'') IS NULL
    BEGIN
        SET @ResultMsg = N'エラー: 更新対象が指定されていません。';
        RETURN;
    END

    IF @NewStatus NOT IN (1, 2)
    BEGIN
        SET @ResultMsg = N'エラー: ステータスは 1 (承認) または 2 (却下) を指定してください。';
        RETURN;
    END

    IF NULLIF(LTRIM(RTRIM(@ApprovedBy)), N'') IS NULL
    BEGIN
        SET @ResultMsg = N'エラー: 承認者が入力されていません。';
        RETURN;
    END

    IF @NewStatus = 2 AND NULLIF(LTRIM(RTRIM(@RejectReason)), N'') IS NULL
    BEGIN
        SET @ResultMsg = N'エラー: 却下理由を入力してください。';
        RETURN;
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        -- STRING_SPLIT で CSV → BIGINT
        ;WITH ParsedIds AS (
            SELECT TRY_CAST(LTRIM(RTRIM(value)) AS BIGINT) AS work_id
            FROM STRING_SPLIT(@IdList, ',')
            WHERE TRY_CAST(LTRIM(RTRIM(value)) AS BIGINT) IS NOT NULL
        )
        UPDATE w
        SET w.status        = @NewStatus,
            w.approved_by   = @ApprovedBy,
            w.approved_at   = SYSDATETIME(),
            w.reject_reason = CASE WHEN @NewStatus = 2 THEN @RejectReason ELSE NULL END,
            w.updated_at    = SYSDATETIME()
        FROM dbo.work_logs w
        INNER JOIN ParsedIds p ON w.work_id = p.work_id
        WHERE (
            w.work_ot > 0
            OR (w.work_ot = 0 AND NULLIF(LTRIM(RTRIM(w.hatchuno)), N'') IS NULL)
        );

        DECLARE @UpdatedCount INT = @@ROWCOUNT;

        COMMIT TRANSACTION;

        IF @NewStatus = 1
            SET @ResultMsg = N'承認完了: ' + CAST(@UpdatedCount AS NVARCHAR) + N' 件を承認しました。';
        ELSE
            SET @ResultMsg = N'却下完了: ' + CAST(@UpdatedCount AS NVARCHAR) + N' 件を却下しました。';

    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        SET @ResultMsg = N'システムエラー: ' + ERROR_MESSAGE();
    END CATCH;
END
GO


/* ============================================================
   SP名  : SP_WorkLogs_GetByEmpsAndDateRange
   機能  : 複数社員の作業実績 + 休暇情報を期間指定で一括取得
   引数  :
     @EmployeeNos : 社員番号の CSV (例: "001,002,003")
     @DateFrom    : 開始日
     @DateTo      : 終了日
   
	出力:
    - 全カラム (定時 + 承認済残業のみ)
		 work_ot = 0 → 全件 (status は NULL)
		 work_ot > 0 → status = 1 のみ
	- 休暇情報を SELECT
		leave_ofday: 0=終日, 1=半休AM, 2=半休PM (NULL = 休暇なし)
		leave_status: 0=申請中, 1=承認済, 2=却下 (NULL = 休暇なし)
		leave_reason  : 休暇理由 (例: "出張", "休暇")
		leave_approved: BIT (承認済かつ work_logs と同日)
	設計:
     - work_logs の各レコードに、その日の 休暇情報を追加
     - 同一社員の同日に承認済休暇があるかチェック
   ============================================================ */
CREATE PROCEDURE dbo.SP_WorkLogs_GetByEmpsAndDateRange
    @EmployeeNos NVARCHAR(MAX),
    @DateFrom    DATE,
    @DateTo      DATE
AS
BEGIN
    SET NOCOUNT ON;
    -- バリデーション
    IF NULLIF(LTRIM(RTRIM(@EmployeeNos)), N'') IS NULL
    BEGIN
        RAISERROR(N'エラー: 社員番号が指定されていません。', 16, 1);
        RETURN;
    END
    IF @DateFrom IS NULL OR @DateTo IS NULL
    BEGIN
        RAISERROR(N'エラー: 日付範囲が指定されていません。', 16, 1);
        RETURN;
    END
    ;WITH ParsedEmps AS (
        SELECT LTRIM(RTRIM(value)) AS employee_no
        FROM STRING_SPLIT(@EmployeeNos, ',')
        WHERE LTRIM(RTRIM(value)) <> N''
    ),
    LeaveInfo AS (
        SELECT 
            l.employee_no,
            l.leave_date,
            l.leave_ofday,
            l.leave_type,
            l.status AS leave_status,
            l.reason AS leave_reason
        FROM dbo.leave_requests l
        INNER JOIN ParsedEmps p ON l.employee_no = p.employee_no
        WHERE l.leave_date >= @DateFrom
          AND l.leave_date <= @DateTo
          AND l.status IN (0, 1)
    )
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
        w.status,
        w.approved_by,
        w.approved_at,
        -- ★ 休暇情報
        l.leave_ofday,
        l.leave_type,
        l.leave_status,
        l.leave_reason,
        CASE 
            WHEN l.leave_status = 1 THEN CAST(1 AS BIT)
            ELSE CAST(0 AS BIT)
        END AS leave_approved
    FROM dbo.work_logs w
    JOIN dbo.employee e ON w.employee_no = e.employee_no
    INNER JOIN ParsedEmps p ON w.employee_no = p.employee_no
    LEFT JOIN LeaveInfo l ON w.employee_no = l.employee_no 
                         AND w.work_time = l.leave_date
    WHERE w.work_time >= @DateFrom
      AND w.work_time <= @DateTo
      AND (
          (w.work_ot = 0 AND NULLIF(LTRIM(RTRIM(w.hatchuno)), N'') IS NOT NULL)   -- 定時(発注あり): 全件
          OR (w.work_ot > 0 AND w.status = 1)                                    -- OT: 承認済のみ
          OR (w.work_ot = 0 AND NULLIF(LTRIM(RTRIM(w.hatchuno)), N'') IS NULL)   -- 他の作業: 全件
      )
    
    UNION ALL
    
    -- 休暇のみのレコード (work_logs なし)
    SELECT
        NULL AS work_id,
        l.employee_no,
        e.employee_name,
        NULL AS hatchuno,
        NULL AS sagyo_naiyo,
        NULL AS sagyo_setsumei,
        NULL AS irai_sha,
        NULL AS busho,
        l.leave_date AS work_time,
        0 AS work_hours,
        -1 AS work_ot,
        N'休暇のみ' AS work_ot_label,
        NULL AS status,
        NULL AS approved_by,
        NULL AS approved_at,
        l.leave_ofday,
        l.leave_type,
        l.leave_status,
        l.leave_reason,
        CASE 
            WHEN l.leave_status = 1 THEN CAST(1 AS BIT)
            ELSE CAST(0 AS BIT)
        END AS leave_approved
    FROM LeaveInfo l
    JOIN dbo.employee e ON l.employee_no = e.employee_no
    WHERE NOT EXISTS (
        SELECT 1 FROM dbo.work_logs w
        WHERE w.employee_no = l.employee_no
          AND w.work_time = l.leave_date
    )
    
    ORDER BY 
        employee_no,
        work_time,
        work_ot,
        work_hours DESC;
END
GO


/* ============================================================
   SP名  : SP_WorkLogs_GetByEmpsAndDateRangeForPerson
   機能  : 社員別・発注番号別の作業時間集計を取得
           (通常勤務・残業時間を分けて集計)
   引数  :
     @EmployeeNo : 社員番号 (NULL = 全員)
     @DateFrom   : 開始日 (NULL = 制限なし)
     @DateTo     : 終了日 (NULL = 制限なし)
   ============================================================ */
CREATE PROCEDURE dbo.SP_WorkLogs_GetByEmpsAndDateRangeForPerson
    @EmployeeNo NVARCHAR(50) = NULL,
    @DateFrom   DATE         = NULL,
    @DateTo     DATE         = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT
        e.employee_name,
        w.hatchuno,
        -- 通常勤務時間合計
        SUM(CASE 
                WHEN w.work_ot = 0 THEN w.work_hours 
                ELSE 0 
            END) AS sum_work_hours,
        -- 残業時間合計 (work_ot=1)
        SUM(CASE 
                WHEN w.work_ot = 1 THEN w.work_hours 
                ELSE 0 
            END) AS sum_work_ot,
        -- 休日出勤時間合計 (work_ot=2)
        SUM(CASE 
                WHEN w.work_ot = 2 THEN w.work_hours 
                ELSE 0 
            END) AS sum_work_late
			
    FROM dbo.work_logs w
    JOIN dbo.employee e 
        ON w.employee_no = e.employee_no
    WHERE (@EmployeeNo IS NULL OR w.employee_no = @EmployeeNo)
      AND (@DateFrom   IS NULL OR w.work_time >= @DateFrom)
      AND (@DateTo     IS NULL OR w.work_time <= @DateTo)
      AND w.hatchuno IS NOT NULL
    GROUP BY
        w.employee_no,
        e.employee_name,
        w.hatchuno
    ORDER BY
        w.employee_no ASC,
        w.hatchuno    ASC;
END
GO


/* ============================================================
   SP名  : SP_WorkLogs_GetByHatchuno
   機能  : 指定発注番号に紐づく全社員の作業実績を取得
           IDX_work_logs_hatchuno を使用して効率的に検索
   引数  :
     @Hatchuno : 発注番号 (必須)
   出力列 (SP_WorkLogs_GetByEmp と同じ列順):
     work_id, employee_no, employee_name,
     hatchuno, sagyo_naiyo, sagyo_setsumei,
     irai_sha, busho, work_time, work_hours,
     work_ot, work_ot_label,
     status, status_label,
     approved_by, approved_at, reject_reason,
     created_at, updated_at
   ORDER BY: work_time ASC, work_ot ASC (日付昇順, 同日は定時→残業→休日)
   ============================================================ */
CREATE PROCEDURE dbo.SP_WorkLogs_GetByHatchuno
    @Hatchuno NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;

    -- バリデーション
    IF NULLIF(LTRIM(RTRIM(@Hatchuno)), N'') IS NULL
    BEGIN
        RAISERROR(N'エラー: 発注番号が指定されていません。', 16, 1);
        RETURN;
    END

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
        w.status,
        CASE
            WHEN w.work_ot = 0 THEN NULL
            WHEN w.status  = 0 THEN N'OT申請中'
            WHEN w.status  = 1 THEN N'OT承認'
            WHEN w.status  = 2 THEN N'OT却下'
            ELSE N'不明'
        END AS status_label,
        w.approved_by,
        w.approved_at,
        w.reject_reason,
        w.created_at,
        w.updated_at
    FROM dbo.work_logs w
    JOIN dbo.employee  e ON w.employee_no = e.employee_no
    WHERE w.hatchuno = @Hatchuno
    ORDER BY
        w.work_time ASC,   -- 日付昇順
        w.work_ot   ASC;   -- 同日: 定時(0)→残業(1)→休日出勤(2)
END
GO

-- ============================================================
-- SP: SP_WorkLogs_GetNormalSumByDateRange
-- 機能: 期間内の通常勤務(work_ot=0) work_hours を日別に集計
--       戻り値を VBA 側で締め日ベース月にバケット化する
-- ============================================================
CREATE OR ALTER PROCEDURE [dbo].[SP_WorkLogs_GetNormalSumByDateRange]
    @DateFrom   DATE,
    @DateTo     DATE
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        work_time,
        CAST(SUM(work_hours) AS DECIMAL(6,1)) AS daily_hours
    FROM  dbo.work_logs
    WHERE work_time BETWEEN @DateFrom AND @DateTo
      AND work_ot = 0
    GROUP BY work_time
    ORDER BY work_time ASC;
END
GO


-- ============================================================
-- SP: SP_Employee_GetActiveCount
-- 機能: is_active=1 の社員数を OUTPUT で返す
-- ============================================================
CREATE OR ALTER PROCEDURE [dbo].[SP_Employee_GetActiveCount]
    @ActiveCount INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT @ActiveCount = COUNT(*) FROM dbo.employee WHERE is_active = 1;
END
GO


-- ============================================================
-- SP: SP_WorkLogs_UpdateHatchuno
-- 機能: 発注番号を変更
--       変更先に同日・同社員・同work_otのレコードが既存の場合は
--       work_hours を合算して旧レコードを削除（Merge）
-- ============================================================
CREATE PROCEDURE dbo.SP_WorkLogs_UpdateHatchuno
    @OldHatchuno NVARCHAR(100),
    @NewHatchuno NVARCHAR(100),
    @StartDate   DATE,
    @EndDate     DATE
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

            -- ① 衝突する行（NewHatchuno が同日・同社員・同work_ot で既存）→ Merge
            UPDATE dst
            SET
                dst.work_hours = dst.work_hours + src.work_hours,
                dst.updated_at = SYSDATETIME()
            FROM dbo.work_logs AS dst
            INNER JOIN dbo.work_logs AS src
                ON  src.hatchuno    = @OldHatchuno
                AND src.work_time   = dst.work_time
                AND src.employee_no = dst.employee_no
                AND src.work_ot     = dst.work_ot
                AND src.work_time  >= @StartDate
                AND src.work_time  <= @EndDate
            WHERE dst.hatchuno = @NewHatchuno;

            -- ② Merge済みの旧レコードを削除
            DELETE src
            FROM dbo.work_logs AS src
            INNER JOIN dbo.work_logs AS dst
                ON  dst.hatchuno    = @NewHatchuno
                AND dst.work_time   = src.work_time
                AND dst.employee_no = src.employee_no
                AND dst.work_ot     = src.work_ot
            WHERE src.hatchuno   = @OldHatchuno
              AND src.work_time >= @StartDate
              AND src.work_time <= @EndDate;

            -- ③ 衝突しない行 → 通常 UPDATE
            UPDATE dbo.work_logs
            SET
                hatchuno   = @NewHatchuno,
                updated_at = SYSDATETIME()
            WHERE hatchuno  = @OldHatchuno
              AND work_time >= @StartDate
              AND work_time <= @EndDate;

            SELECT @@ROWCOUNT AS updated_count;

        COMMIT TRANSACTION;

    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO


-- GRANT EXECUTE
GRANT EXECUTE ON dbo.SP_WorkLogs_Insert                         TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_Update                         TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_DeleteByDate                   TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_DeleteRemoved                  TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_GetByEmp                       TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_GetById                        TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_GetSummaryByHatchuno           TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_ExistsToday                    TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_GetSummaryByHatchunoAndEmployee TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_GetHoursByMonth                TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_GetNoHatchuno                  TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_GetByDateAndStatus             TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_GetByMonthAndStatus            TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_GetAllByStatus                 TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_GetMonthSummary                TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_UpdateStatusBatch              TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_GetByEmpsAndDateRange          TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_GetByEmpsAndDateRangeForPerson TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_GetByHatchuno                  TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_GetNormalSumByDateRange        TO hruser;
GRANT EXECUTE ON dbo.SP_Employee_GetActiveCount                 TO hruser;
GRANT EXECUTE ON dbo.SP_WorkLogs_UpdateHatchuno                 TO hruser;
GO

GRANT SELECT ON dbo.vw_work_logs_detail TO hruser;
GO

PRINT N'4_Creat_SP_work_logs.sql 作成完了';
PRINT N'  - SP_WorkLogs_Insert                         : 作業実績登録 OK';
PRINT N'  - SP_WorkLogs_Update                         : 作業実績更新 OK';
PRINT N'  - SP_WorkLogs_DeleteByDate                   : 指定日全件削除 OK';
PRINT N'  - SP_WorkLogs_DeleteRemoved                  : 含まれないものを一括削除 OK';
PRINT N'  - SP_WorkLogs_GetByEmp                       : 社員別取得 OK';
PRINT N'  - SP_WorkLogs_GetById                        : work_id 指定取得 OK';
PRINT N'  - SP_WorkLogs_GetSummaryByHatchuno           : 発注番号別集計 OK';
PRINT N'  - SP_WorkLogs_ExistsToday                    : 当日データ存在確認 OK';
PRINT N'  - SP_WorkLogs_GetSummaryByHatchunoAndEmployee: 発注番号別・社員別工数集計 OK';
PRINT N'  - SP_WorkLogs_GetHoursByMonth                : 工数と休暇情報を日別集計 OK';
PRINT N'  - SP_WorkLogs_GetNoHatchuno                  : 発注番号なし実績取得 OK';
PRINT N'  - SP_WorkLogs_GetByDateAndStatus             : 日付指定 OT 取得 OK';
PRINT N'  - SP_WorkLogs_GetByMonthAndStatus            : 月指定 OT 取得 OK';
PRINT N'  - SP_WorkLogs_GetAllByStatus                 : 全期間 OT 取得 OK';
PRINT N'  - SP_WorkLogs_GetMonthSummary                : 月別承認状況サマリー OK';
PRINT N'  - SP_WorkLogs_UpdateStatusBatch              : 一括承認/却下 OK';
PRINT N'  - SP_WorkLogs_GetByEmpsAndDateRange          : 複数社員・期間指定一括取得 OK';
PRINT N'  - SP_WorkLogs_GetByEmpsAndDateRangeForPerson : 社員別・発注番号別集計 OK';
PRINT N'  - SP_WorkLogs_GetByHatchuno                  : 発注番号指定全社員取得 OK';
PRINT N'  - SP_WorkLogs_GetNormalSumByDateRange        : 通常勤務日別集計 OK';
PRINT N'  - SP_Employee_GetActiveCount                 : 在籍社員数取得 OK';
PRINT N'  - SP_WorkLogs_UpdateHatchuno                 : 発注番号を変更 OK';
PRINT N'  - GRANT hruser                               : 権限付与 OK';
GO
