/* ============================================================
   FILE    : 4_Creat_SP_leave_requests.sql
   DATABASE: ATTENDANCE
   SP 一覧 :
     SP_Leave_Insert              : 休暇申請を新規登録
     SP_Leave_Delete              : 休暇申請を物理削除 (申請中・却下のみ)
     SP_Leave_GetByEmp            : 社員・期間・ステータスで取得
     SP_Leave_GetAllByDateRange   : 全社員の指定期間の休暇申請を取得
     SP_Leave_UpdateStatusBatch   : 複数申請のステータスを一括変更 (承認/却下)
     SP_Leave_GetByDateAndStatus  : 指定日の申請一覧を取得
     SP_Leave_GetByMonthAndStatus : 指定月の申請一覧を取得
     SP_Leave_GetAllByStatus      : 全期間の申請一覧を取得 (ステータスでフィルター可)
     SP_Leave_GetMonthSummary     : 月別・日付ごとの申請件数サマリーを取得
     SP_GetPendingApprovalsCount  : 承認待ち件数を取得 (残業 + 休暇)
     SP_GetRejectedApprovalsByEmployee : 指定社員の却下件数を取得
   ============================================================ */

USE ATTENDANCE;
GO

-- 既存 SP を削除する
IF OBJECT_ID(N'dbo.SP_Leave_Insert',                    N'P') IS NOT NULL DROP PROCEDURE dbo.SP_Leave_Insert;
IF OBJECT_ID(N'dbo.SP_Leave_Delete',                    N'P') IS NOT NULL DROP PROCEDURE dbo.SP_Leave_Delete;
IF OBJECT_ID(N'dbo.SP_Leave_GetByEmp',                  N'P') IS NOT NULL DROP PROCEDURE dbo.SP_Leave_GetByEmp;
IF OBJECT_ID(N'dbo.SP_Leave_GetAllByDateRange',          N'P') IS NOT NULL DROP PROCEDURE dbo.SP_Leave_GetAllByDateRange;
IF OBJECT_ID(N'dbo.SP_Leave_UpdateStatusBatch',          N'P') IS NOT NULL DROP PROCEDURE dbo.SP_Leave_UpdateStatusBatch;
IF OBJECT_ID(N'dbo.SP_Leave_GetByDateAndStatus',         N'P') IS NOT NULL DROP PROCEDURE dbo.SP_Leave_GetByDateAndStatus;
IF OBJECT_ID(N'dbo.SP_Leave_GetByMonthAndStatus',        N'P') IS NOT NULL DROP PROCEDURE dbo.SP_Leave_GetByMonthAndStatus;
IF OBJECT_ID(N'dbo.SP_Leave_GetAllByStatus',             N'P') IS NOT NULL DROP PROCEDURE dbo.SP_Leave_GetAllByStatus;
IF OBJECT_ID(N'dbo.SP_Leave_GetMonthSummary',            N'P') IS NOT NULL DROP PROCEDURE dbo.SP_Leave_GetMonthSummary;
IF OBJECT_ID(N'dbo.SP_GetPendingApprovalsCount',         N'P') IS NOT NULL DROP PROCEDURE dbo.SP_GetPendingApprovalsCount;
IF OBJECT_ID(N'dbo.SP_GetRejectedApprovalsByEmployee',   N'P') IS NOT NULL DROP PROCEDURE dbo.SP_GetRejectedApprovalsByEmployee;
GO


/* ============================================================
   SP名  : SP_Leave_Insert
   機能  : 休暇申請を新規登録する
   引数  :
     @EmployeeNo : 社員番号
     @LeaveDate  : 休暇日
     @LeaveType  : 休暇種別 (0=有給 1=無給 2=特別)
     @LeaveOfday : 休暇区分 (0=終日 1=AM休 2=PM休)
     @Reason     : 申請理由
   戻り値:
     @ResultCode : 0=成功 -1=エラー 2=重複スキップ
     @ResultMsg  : 処理結果メッセージ
     @NewLeaveId : 登録した leave_id
   ============================================================ */
CREATE PROCEDURE dbo.SP_Leave_Insert
    @EmployeeNo  NVARCHAR(50),
    @LeaveDate   DATE,
    @LeaveType   TINYINT       = 0,
    @LeaveOfday  TINYINT       = 0,
    @Reason      NVARCHAR(500) = NULL,
    @ResultCode  INT           OUTPUT,
    @ResultMsg   NVARCHAR(500) OUTPUT,
    @NewLeaveId  BIGINT        OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SELECT @ResultCode = -1, @ResultMsg = N'', @NewLeaveId = 0;

    -- バリデーション
    IF NULLIF(LTRIM(RTRIM(@EmployeeNo)), N'') IS NULL
    BEGIN
        SELECT @ResultCode = -1, @ResultMsg = N'エラー: 社員番号が入力されていません。'; RETURN;
    END
    IF @LeaveDate IS NULL
    BEGIN
        SELECT @ResultCode = -1, @ResultMsg = N'エラー: 休暇日が入力されていません。'; RETURN;
    END
    IF @LeaveType NOT IN (0, 1, 2)
    BEGIN
        SELECT @ResultCode = -1, @ResultMsg = N'エラー: 休暇種別が正しくありません。(0=有給 1=無給 2=特別)'; RETURN;
    END
    IF @LeaveOfday NOT IN (0, 1, 2)
    BEGIN
        SELECT @ResultCode = -1, @ResultMsg = N'エラー: 休暇区分が正しくありません。(0=終日 1=AM休 2=PM休)'; RETURN;
    END
    IF NOT EXISTS (SELECT 1 FROM dbo.employee WHERE employee_no = @EmployeeNo AND is_active = 1)
    BEGIN
        SELECT @ResultCode = -1, @ResultMsg = N'エラー: 社員番号 [' + @EmployeeNo + N'] が見つかりません。'; RETURN;
    END

    -- 重複チェック: 同一社員・同一日・同一種別・同一区分
    IF EXISTS (
        SELECT 1 FROM dbo.leave_requests
        WHERE employee_no = @EmployeeNo
          AND leave_date  = @LeaveDate
          AND leave_type  = @LeaveType
          AND leave_ofday = @LeaveOfday
    )
    BEGIN
        SELECT @ResultCode = 2,
               @ResultMsg  = N'スキップ: 同一の休暇申請が既に存在します。';
        RETURN;
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        INSERT INTO dbo.leave_requests
            (employee_no, leave_date, leave_type, leave_ofday, reason, status)
        VALUES
            (@EmployeeNo, @LeaveDate, @LeaveType, @LeaveOfday, @Reason, 0);

        SET @NewLeaveId = SCOPE_IDENTITY();
        SET @ResultCode = 0;
        SET @ResultMsg  = N'登録完了: 休暇申請を登録しました。(ID=' + CAST(@NewLeaveId AS NVARCHAR) + N')';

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
   SP名  : SP_Leave_Delete
   機能  : 休暇申請を物理削除する
   制約  : 申請中（0）または却下（2）のみ削除可能 / 承認済みは削除不可
   引数  :
     @LeaveId : 申請ID
   戻り値:
     @ResultCode : 0=成功 -1=エラー
     @ResultMsg  : 処理結果メッセージ
   ============================================================ */
CREATE PROCEDURE dbo.SP_Leave_Delete
    @LeaveId     BIGINT,
    @ResultCode  INT           OUTPUT,
    @ResultMsg   NVARCHAR(500) OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SELECT @ResultCode = -1, @ResultMsg = N'';

    IF NOT EXISTS (SELECT 1 FROM dbo.leave_requests WHERE leave_id = @LeaveId)
    BEGIN
        SET @ResultMsg = N'エラー: 指定された申請ID [' + CAST(@LeaveId AS NVARCHAR) + N'] が見つかりません。'; RETURN;
    END

    -- 申請中（0）または却下（2）のみ削除可能
    IF NOT EXISTS (SELECT 1 FROM dbo.leave_requests WHERE leave_id = @LeaveId AND status IN (0, 2))
    BEGIN
        SET @ResultMsg = N'エラー: 承認済みの申請は削除できません。'; RETURN;
    END

    BEGIN TRY
        BEGIN TRANSACTION;
        DELETE FROM dbo.leave_requests WHERE leave_id = @LeaveId;
        SET @ResultCode = 0;
        SET @ResultMsg  = N'削除完了: 申請ID=' + CAST(@LeaveId AS NVARCHAR) + N' を削除しました。';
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
   SP名  : SP_Leave_GetByEmp
   機能  : 社員・期間・ステータスで休暇申請一覧を取得する
   引数  :
     @EmployeeNo : 社員番号 (NULL=全員)
     @DateFrom   : 開始日   (NULL=制限なし)
     @DateTo     : 終了日   (NULL=制限なし)
     @Status     : ステータス (NULL=全件 / 0=申請中 / 1=承認済 / 2=却下)
   ============================================================ */
CREATE PROCEDURE dbo.SP_Leave_GetByEmp
    @EmployeeNo  NVARCHAR(50) = NULL,
    @DateFrom    DATE         = NULL,
    @DateTo      DATE         = NULL,
    @Status      TINYINT      = NULL
AS
BEGIN
    SET NOCOUNT ON;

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
            WHEN 1 THEN N'承認済'
            WHEN 2 THEN N'却下'
            ELSE        N'不明'
        END AS status_label,
        lr.approved_by,
        lr.approved_at,
        lr.reject_reason,
        lr.created_at,
        lr.updated_at
    FROM dbo.leave_requests lr
    JOIN dbo.employee e ON lr.employee_no = e.employee_no
    WHERE (@EmployeeNo IS NULL OR lr.employee_no = @EmployeeNo)
      AND (@DateFrom   IS NULL OR lr.leave_date  >= @DateFrom)
      AND (@DateTo     IS NULL OR lr.leave_date  <= @DateTo)
      AND (@Status     IS NULL OR lr.status      = @Status)
    ORDER BY lr.leave_date DESC, lr.employee_no ASC;
END
GO


/* ============================================================
   SP名  : SP_Leave_GetAllByDateRange
   機能  : 全社員の指定期間の休暇申請を取得する (承認済みのみ)
           工程表カレンダー表示用
   引数  :
     @DateFrom : 開始日
     @DateTo   : 終了日
   出力  :
     employee_no : 社員番号
     leave_date  : 休暇日
     leave_ofday : 0=終日 1=半休AM 2=半休PM
     reason      : 理由
   ============================================================ */
CREATE PROCEDURE dbo.SP_Leave_GetAllByDateRange
    @DateFrom   DATE,
    @DateTo     DATE
AS
BEGIN
    SET NOCOUNT ON;

    IF @DateFrom IS NULL OR @DateTo IS NULL
    BEGIN
        RAISERROR(N'エラー: 日付範囲が指定されていません。', 16, 1);
        RETURN;
    END

    -- 承認済み休暇のみ取得
    SELECT
        employee_no,
        leave_date,
        leave_ofday,
        ISNULL(reason, N'休暇') AS reason
    FROM dbo.leave_requests
    WHERE leave_date >= @DateFrom
      AND leave_date <= @DateTo
      AND status = 1  -- 承認済みのみ
    ORDER BY employee_no, leave_date, leave_ofday;
END
GO


/* ============================================================
   SP名  : SP_Leave_UpdateStatusBatch
   機能  : 複数申請のステータスを一括変更する (承認 / 却下)
   引数  :
     @LeaveIds     : 対象 leave_id の CSV 文字列
     @NewStatus    : 1=承認 / 2=却下
     @ApprovedBy   : 承認者
     @RejectReason : 却下理由 (却下時必須)
   戻り値:
     @ResultCode  : 0=成功 -1=エラー
     @ResultMsg   : 処理結果メッセージ
     @UpdatedCount: 更新件数
   ============================================================ */
CREATE PROCEDURE dbo.SP_Leave_UpdateStatusBatch
    @LeaveIds      NVARCHAR(MAX),
    @NewStatus     TINYINT,
    @ApprovedBy    NVARCHAR(50),
    @RejectReason  NVARCHAR(500) = NULL,
    @ResultCode    INT           OUTPUT,
    @ResultMsg     NVARCHAR(500) OUTPUT,
    @UpdatedCount  INT           OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SELECT @ResultCode = -1, @ResultMsg = N'', @UpdatedCount = 0;

    -- バリデーション
    IF NULLIF(LTRIM(RTRIM(@LeaveIds)), N'') IS NULL
    BEGIN
        SET @ResultMsg = N'エラー: 申請IDが指定されていません。'; RETURN;
    END
    IF @NewStatus NOT IN (1, 2)
    BEGIN
        SET @ResultMsg = N'エラー: ステータスは 1=承認 / 2=却下 を指定してください。'; RETURN;
    END
    IF @NewStatus = 2 AND NULLIF(LTRIM(RTRIM(@RejectReason)), N'') IS NULL
    BEGIN
        SET @ResultMsg = N'エラー: 却下理由を入力してください。'; RETURN;
    END
    IF NULLIF(LTRIM(RTRIM(@ApprovedBy)), N'') IS NULL
    BEGIN
        SET @ResultMsg = N'エラー: 承認者が指定されていません。'; RETURN;
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        -- CSV を TABLE に変換
        DECLARE @IdTable TABLE (leave_id BIGINT);
        INSERT INTO @IdTable (leave_id)
        SELECT CAST(value AS BIGINT)
        FROM STRING_SPLIT(@LeaveIds, ',')
        WHERE LTRIM(RTRIM(value)) <> ''
          AND ISNUMERIC(value) = 1;

        IF NOT EXISTS (SELECT 1 FROM @IdTable)
        BEGIN
            SET @ResultMsg = N'エラー: 有効な申請IDがありません。';
            ROLLBACK TRANSACTION;
            RETURN;
        END

        -- 一括更新
        UPDATE dbo.leave_requests
        SET status        = @NewStatus,
            approved_by   = @ApprovedBy,
            approved_at   = SYSDATETIME(),
            reject_reason = CASE WHEN @NewStatus = 2 THEN @RejectReason ELSE NULL END,
            updated_at    = SYSDATETIME()
        WHERE leave_id IN (SELECT leave_id FROM @IdTable);

        SET @UpdatedCount = @@ROWCOUNT;

        IF @UpdatedCount = 0
        BEGIN
            SET @ResultMsg = N'エラー: 更新対象の申請が見つかりませんでした。';
            ROLLBACK TRANSACTION;
            RETURN;
        END

        SET @ResultCode = 0;
        SET @ResultMsg  = CAST(@UpdatedCount AS NVARCHAR) + N'件を' +
                          CASE @NewStatus
                              WHEN 1 THEN N'承認しました。'
                              WHEN 2 THEN N'却下しました。'
                          END;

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
   SP名  : SP_Leave_GetByDateAndStatus
   機能  : 指定日の休暇申請一覧を取得する
   引数  :
     @LeaveDate : 対象日 (必須)
     @Status    : ステータス (NULL=全て / 0=申請中 / 1=承認済 / 2=却下)
   ============================================================ */
CREATE PROCEDURE dbo.SP_Leave_GetByDateAndStatus
    @LeaveDate  DATE,
    @Status     TINYINT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @LeaveDate IS NULL
    BEGIN
        RAISERROR(N'エラー: 日付が指定されていません。', 16, 1); RETURN;
    END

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
            ELSE N'不明'
        END AS leave_type_label,
        lr.leave_ofday,
        CASE lr.leave_ofday
            WHEN 0 THEN N'終日'
            WHEN 1 THEN N'AM休'
            WHEN 2 THEN N'PM休'
            ELSE N'不明'
        END AS leave_ofday_label,
        lr.reason,
        lr.status,
        CASE lr.status
            WHEN 0 THEN N'申請中'
            WHEN 1 THEN N'承認済'
            WHEN 2 THEN N'却下'
            ELSE N'不明'
        END AS status_label,
        lr.approved_by,
        lr.approved_at,
        lr.reject_reason,
        lr.created_at
    FROM dbo.leave_requests lr
    JOIN dbo.employee e ON lr.employee_no = e.employee_no
    WHERE lr.leave_date = @LeaveDate
      AND (@Status IS NULL OR lr.status = @Status)
    ORDER BY lr.status ASC, lr.employee_no ASC, lr.leave_ofday ASC;
END
GO


/* ============================================================
   SP名  : SP_Leave_GetByMonthAndStatus
   機能  : 指定月の休暇申請一覧を取得する
   引数  :
     @YearMonth : 対象年月 ('YYYY-MM' 形式)
     @Status    : ステータス (NULL=全て / 0=申請中 / 1=承認済 / 2=却下)
   ============================================================ */
CREATE PROCEDURE dbo.SP_Leave_GetByMonthAndStatus
    @YearMonth  NVARCHAR(7),
    @Status     TINYINT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF NULLIF(LTRIM(RTRIM(@YearMonth)), N'') IS NULL
    BEGIN
        RAISERROR(N'エラー: 年月が指定されていません。', 16, 1); RETURN;
    END

    DECLARE @DateFrom DATE = CAST(@YearMonth + '-01' AS DATE);
    DECLARE @DateTo   DATE = EOMONTH(@DateFrom);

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
            ELSE N'不明'
        END AS leave_type_label,
        lr.leave_ofday,
        CASE lr.leave_ofday
            WHEN 0 THEN N'終日'
            WHEN 1 THEN N'AM休'
            WHEN 2 THEN N'PM休'
            ELSE N'不明'
        END AS leave_ofday_label,
        lr.reason,
        lr.status,
        CASE lr.status
            WHEN 0 THEN N'申請中'
            WHEN 1 THEN N'承認済'
            WHEN 2 THEN N'却下'
            ELSE N'不明'
        END AS status_label,
        lr.approved_by,
        lr.approved_at,
        lr.reject_reason,
        lr.created_at
    FROM dbo.leave_requests lr
    JOIN dbo.employee e ON lr.employee_no = e.employee_no
    WHERE lr.leave_date >= @DateFrom
      AND lr.leave_date <= @DateTo
      AND (@Status IS NULL OR lr.status = @Status)
    ORDER BY lr.leave_date ASC, lr.status ASC, lr.employee_no ASC, lr.leave_ofday ASC;
END
GO


/* ============================================================
   SP名  : SP_Leave_GetAllByStatus
   機能  : 全期間の休暇申請一覧を取得する (ステータスでフィルター可)
           optFilterPending など「全期間の申請中」表示用途に使用
   引数  :
     @Status : NULL=全て / 0=申請中 / 1=承認済 / 2=却下
   ============================================================ */
CREATE PROCEDURE dbo.SP_Leave_GetAllByStatus
    @Status TINYINT = NULL
AS
BEGIN
    SET NOCOUNT ON;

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
            ELSE N'不明'
        END AS leave_type_label,
        lr.leave_ofday,
        CASE lr.leave_ofday
            WHEN 0 THEN N'終日'
            WHEN 1 THEN N'AM休'
            WHEN 2 THEN N'PM休'
            ELSE N'不明'
        END AS leave_ofday_label,
        lr.reason,
        lr.status,
        CASE lr.status
            WHEN 0 THEN N'申請中'
            WHEN 1 THEN N'承認済'
            WHEN 2 THEN N'却下'
            ELSE N'不明'
        END AS status_label,
        lr.approved_by,
        lr.approved_at,
        lr.reject_reason,
        lr.created_at
    FROM dbo.leave_requests lr
    JOIN dbo.employee e ON lr.employee_no = e.employee_no
    WHERE (@Status IS NULL OR lr.status = @Status)
    ORDER BY lr.leave_date ASC, lr.employee_no ASC, lr.leave_ofday ASC;
END
GO


/* ============================================================
   SP名  : SP_Leave_GetMonthSummary
   機能  : 月別・日付ごとの休暇申請件数サマリーを取得する
           Frm_2Approval の月カレンダー表示用
   引数  :
     @YearMonth : 対象年月 ('YYYY-MM' 形式)
   出力  :
     leave_date     : 日付
     total_count    : 合計件数
     status_0_count : 申請中件数
     status_1_count : 承認済件数
     status_2_count : 却下件数
   ============================================================ */
CREATE PROCEDURE dbo.SP_Leave_GetMonthSummary
    @YearMonth  NVARCHAR(7)
AS
BEGIN
    SET NOCOUNT ON;

    IF NULLIF(LTRIM(RTRIM(@YearMonth)), N'') IS NULL
    BEGIN
        RAISERROR(N'エラー: 年月が指定されていません。', 16, 1); RETURN;
    END

    DECLARE @DateFrom DATE = CAST(@YearMonth + '-01' AS DATE);
    DECLARE @DateTo   DATE = EOMONTH(@DateFrom);

    SELECT
        leave_date,
        COUNT(*)                                          AS total_count,
        SUM(CASE WHEN status = 0 THEN 1 ELSE 0 END)      AS status_0_count,
        SUM(CASE WHEN status = 1 THEN 1 ELSE 0 END)      AS status_1_count,
        SUM(CASE WHEN status = 2 THEN 1 ELSE 0 END)      AS status_2_count
    FROM dbo.leave_requests
    WHERE leave_date >= @DateFrom
      AND leave_date <= @DateTo
    GROUP BY leave_date
    ORDER BY leave_date;
END
GO


/* ============================================================
   SP名  : SP_GetPendingApprovalsCount
   機能  : 承認待ち件数を取得する (残業申請 + 他の作業申請 + 休暇申請)
           工程表・承認フォームの通知バッジ表示用
   引数  : なし
   出力  :
     pending_ot_count    : 残業申請の承認待ち件数 (work_ot > 0)
     pending_other_count : 他の作業申請の承認待ち件数 (work_ot=0, hatchuno='')
     pending_leave_count : 休暇申請の承認待ち件数
     total_pending_count : 合計承認待ち件数
     has_pending         : 承認待ちがあるか (1=あり / 0=なし)
   ============================================================ */
CREATE PROCEDURE dbo.SP_GetPendingApprovalsCount
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @OTCount    INT;
    DECLARE @OtherCount INT;
    DECLARE @LeaveCount INT;
    DECLARE @TotalCount INT;
    DECLARE @HasPending BIT;

    -- 残業/休日出勤 (work_ot > 0)
    SELECT @OTCount    = COUNT(*) FROM dbo.work_logs
    WHERE status = 0 AND work_ot > 0;

    -- 他の作業 (work_ot=0, hatchuno が NULL または空文字)
    SELECT @OtherCount = COUNT(*) FROM dbo.work_logs
    WHERE status = 0 AND work_ot = 0 AND NULLIF(LTRIM(RTRIM(hatchuno)), N'') IS NULL;

    -- 休暇
    SELECT @LeaveCount = COUNT(*) FROM dbo.leave_requests WHERE status = 0;

    SET @TotalCount = @OTCount + @OtherCount + @LeaveCount;
    SET @HasPending = CASE WHEN @TotalCount > 0 THEN 1 ELSE 0 END;

    SELECT
        @OTCount    AS pending_ot_count,
        @OtherCount AS pending_other_count,
        @LeaveCount AS pending_leave_count,
        @TotalCount AS total_pending_count,
        @HasPending AS has_pending;
END
GO


/* ============================================================
   SP名  : SP_GetRejectedApprovalsByEmployee
   機能  : 指定社員の却下された申請件数を取得する (残業 + 休暇)
           ログイン時の却下通知表示用
   引数  :
     @EmployeeNo : 社員番号
   出力  :
     employee_no          : 社員番号
     employee_name        : 社員名
     rejected_ot_count    : 却下された残業申請件数
     rejected_leave_count : 却下された休暇申請件数
     total_rejected_count : 合計却下件数
     has_rejected         : 却下された申請があるか (1=あり / 0=なし)
   ============================================================ */
CREATE PROCEDURE dbo.SP_GetRejectedApprovalsByEmployee
    @EmployeeNo NVARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;

    IF NULLIF(LTRIM(RTRIM(@EmployeeNo)), N'') IS NULL
    BEGIN
        RAISERROR(N'エラー: 社員番号が指定されていません。', 16, 1); RETURN;
    END
    IF NOT EXISTS (SELECT 1 FROM dbo.employee WHERE employee_no = @EmployeeNo)
    BEGIN
        RAISERROR(N'エラー: 社員番号が見つかりません。', 16, 1); RETURN;
    END

    DECLARE @OTCount      INT;
    DECLARE @LeaveCount   INT;
    DECLARE @TotalCount   INT;
    DECLARE @HasRejected  BIT;
    DECLARE @EmployeeName NVARCHAR(100);

    SELECT @EmployeeName = employee_name FROM dbo.employee WHERE employee_no = @EmployeeNo;
    SELECT @OTCount    = COUNT(*) FROM dbo.work_logs      WHERE employee_no = @EmployeeNo AND status = 2;
    SELECT @LeaveCount = COUNT(*) FROM dbo.leave_requests WHERE employee_no = @EmployeeNo AND status = 2;

    SET @TotalCount  = @OTCount + @LeaveCount;
    SET @HasRejected = CASE WHEN @TotalCount > 0 THEN 1 ELSE 0 END;

    SELECT
        @EmployeeNo   AS employee_no,
        @EmployeeName AS employee_name,
        @OTCount      AS rejected_ot_count,
        @LeaveCount   AS rejected_leave_count,
        @TotalCount   AS total_rejected_count,
        @HasRejected  AS has_rejected;
END
GO


-- GRANT EXECUTE
GRANT EXECUTE ON dbo.SP_Leave_Insert                    TO hruser;
GRANT EXECUTE ON dbo.SP_Leave_Delete                    TO hruser;
GRANT EXECUTE ON dbo.SP_Leave_GetByEmp                  TO hruser;
GRANT EXECUTE ON dbo.SP_Leave_GetAllByDateRange         TO hruser;
GRANT EXECUTE ON dbo.SP_Leave_UpdateStatusBatch         TO hruser;
GRANT EXECUTE ON dbo.SP_Leave_GetByDateAndStatus        TO hruser;
GRANT EXECUTE ON dbo.SP_Leave_GetByMonthAndStatus       TO hruser;
GRANT EXECUTE ON dbo.SP_Leave_GetAllByStatus            TO hruser;
GRANT EXECUTE ON dbo.SP_Leave_GetMonthSummary           TO hruser;
GRANT EXECUTE ON dbo.SP_GetPendingApprovalsCount        TO hruser;
GRANT EXECUTE ON dbo.SP_GetRejectedApprovalsByEmployee  TO hruser;
GO

GRANT SELECT ON dbo.vw_leave_requests_detail TO hruser;
GO

PRINT N'4_Creat_SP_leave_requests.sql 作成完了';
PRINT N'  - SP_Leave_Insert                    : 休暇申請登録 OK';
PRINT N'  - SP_Leave_Delete                    : 休暇申請削除 OK';
PRINT N'  - SP_Leave_GetByEmp                  : 社員別取得 OK';
PRINT N'  - SP_Leave_GetAllByDateRange         : 全社員・期間指定取得 OK';
PRINT N'  - SP_Leave_UpdateStatusBatch         : 一括承認/却下 OK';
PRINT N'  - SP_Leave_GetByDateAndStatus        : 日付指定取得 OK';
PRINT N'  - SP_Leave_GetByMonthAndStatus       : 月指定取得 OK';
PRINT N'  - SP_Leave_GetAllByStatus            : 全期間取得 OK';
PRINT N'  - SP_Leave_GetMonthSummary           : 月別サマリー取得 OK';
PRINT N'  - SP_GetPendingApprovalsCount        : 承認待ち件数取得 OK';
PRINT N'  - SP_GetRejectedApprovalsByEmployee  : 却下件数取得 OK';
PRINT N'  - GRANT hruser                       : 権限付与 OK';
GO
