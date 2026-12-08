/* ============================================================
   FILE    : 4_Creat_SP_monthly_incexp.sql
   DATABASE: ATTENDANCE
   SP 一覧 :
     SP_Expense_Insert      : 月次収支レコードを新規登録 (is_income で固定費/その他収入を区別)
     SP_Expense_Update      : 月次収支レコードを更新
     SP_Expense_Delete      : 月次収支レコードを論理削除 (is_deleted=1)
     SP_Expense_GetByMonth  : 指定月・is_income 区分で取得
     SP_Expense_GetByPeriod : 期間別・月別集計 (amount_fixed / amount_income_other)
   備考    :
     monthly_incexp はシステム唯一のソフトデリートテーブル (is_deleted BIT)
     is_income=0 → 固定費 (category_code=3)
     is_income=1 → その他収入 (category_code=4)
   ============================================================ */

USE ATTENDANCE;
GO

-- 既存 SP を削除する
IF OBJECT_ID(N'dbo.SP_Expense_Insert',      N'P') IS NOT NULL DROP PROCEDURE dbo.SP_Expense_Insert;
IF OBJECT_ID(N'dbo.SP_Expense_Update',      N'P') IS NOT NULL DROP PROCEDURE dbo.SP_Expense_Update;
IF OBJECT_ID(N'dbo.SP_Expense_Delete',      N'P') IS NOT NULL DROP PROCEDURE dbo.SP_Expense_Delete;
IF OBJECT_ID(N'dbo.SP_Expense_GetByMonth',  N'P') IS NOT NULL DROP PROCEDURE dbo.SP_Expense_GetByMonth;
IF OBJECT_ID(N'dbo.SP_Expense_GetByPeriod', N'P') IS NOT NULL DROP PROCEDURE dbo.SP_Expense_GetByPeriod;
GO


/* ============================================================
   SP名  : SP_Expense_Insert
   機能  : 月次収支レコードを新規登録する
   引数  :
     @YearMonth    : 対象年月 ('YYYY-MM' 形式)
     @IsIncome     : 0=支出(固定費) / 1=収入(その他収入)
     @Amount       : 金額 (0以上)
     @Memo         : 備考
     @CreatedBy    : 登録者
   戻り値:
     @ResultCode   : 0=成功 -1=エラー
     @ResultMsg    : 処理結果メッセージ
     @NewExpenseId : 登録した expense_id
   備考  :
     category_code は is_income から自動設定
     is_income=0 → category_code=3 (固定費)
     is_income=1 → category_code=4 (その他)
   ============================================================ */
CREATE PROCEDURE dbo.SP_Expense_Insert
    @YearMonth      CHAR(7),
    @IsIncome       BIT            = 0,
    @Amount         DECIMAL(18, 2),
    @Memo           NVARCHAR(500)  = NULL,
    @CreatedBy      NVARCHAR(100),
    @ResultCode     INT            OUTPUT,
    @ResultMsg      NVARCHAR(500)  OUTPUT,
    @NewExpenseId   BIGINT         OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SELECT @ResultCode = -1, @ResultMsg = N'', @NewExpenseId = 0;

    -- バリデーション
    IF NULLIF(LTRIM(RTRIM(@YearMonth)), N'') IS NULL
    BEGIN SET @ResultMsg = N'エラー: 年月が入力されていません。'; RETURN; END
    IF @YearMonth NOT LIKE N'[0-9][0-9][0-9][0-9]-[0-1][0-9]'
    BEGIN SET @ResultMsg = N'エラー: 年月の形式が正しくありません (YYYY-MM)。'; RETURN; END
    IF @Amount IS NULL OR @Amount < 0
    BEGIN SET @ResultMsg = N'エラー: 金額は 0 以上で入力してください。'; RETURN; END
    IF NULLIF(LTRIM(RTRIM(@CreatedBy)), N'') IS NULL
    BEGIN SET @ResultMsg = N'エラー: 登録者が指定されていません。'; RETURN; END

    -- category_code を is_income から自動設定
    DECLARE @CategoryCode TINYINT = CASE WHEN @IsIncome = 1 THEN 4 ELSE 3 END;

    BEGIN TRY
        BEGIN TRANSACTION;
        INSERT INTO dbo.monthly_incexp
            (year_month, category_code, is_income, amount, memo, created_by)
        VALUES
            (@YearMonth, @CategoryCode, @IsIncome, @Amount, @Memo, @CreatedBy);
        SET @NewExpenseId = SCOPE_IDENTITY();
        COMMIT TRANSACTION;
        SET @ResultCode = 0;
        SET @ResultMsg  = N'登録完了: ' + @YearMonth + N' / ID=' + CAST(@NewExpenseId AS NVARCHAR);
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        SET @ResultCode = -1;
        SET @ResultMsg  = N'システムエラー: ' + ERROR_MESSAGE();
    END CATCH;
END
GO


/* ============================================================
   SP名  : SP_Expense_Update
   機能  : 月次収支レコードを更新する (論理削除済みは更新不可)
   引数  :
     @ExpenseId  : 更新対象の expense_id
     @Amount     : 金額 (0以上)
     @Memo       : 備考
     @UpdatedBy  : 更新者
   戻り値:
     @ResultCode : 0=成功 -1=エラー
     @ResultMsg  : 処理結果メッセージ
   ============================================================ */
CREATE PROCEDURE dbo.SP_Expense_Update
    @ExpenseId   BIGINT,
    @Amount      DECIMAL(18, 2),
    @Memo        NVARCHAR(500) = NULL,
    @UpdatedBy   NVARCHAR(100),
    @ResultCode  INT            OUTPUT,
    @ResultMsg   NVARCHAR(500)  OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SELECT @ResultCode = -1, @ResultMsg = N'';

    IF NOT EXISTS (SELECT 1 FROM dbo.monthly_incexp WHERE expense_id = @ExpenseId AND is_deleted = 0)
    BEGIN SET @ResultMsg = N'エラー: 指定 ID が見つかりません。'; RETURN; END
    IF @Amount IS NULL OR @Amount < 0
    BEGIN SET @ResultMsg = N'エラー: 金額は 0 以上で入力してください。'; RETURN; END

    BEGIN TRY
        BEGIN TRANSACTION;
        UPDATE dbo.monthly_incexp
        SET amount     = @Amount,
            memo       = @Memo,
            updated_by = @UpdatedBy,
            updated_at = SYSDATETIME()
        WHERE expense_id = @ExpenseId AND is_deleted = 0;
        COMMIT TRANSACTION;
        SET @ResultCode = 0;
        SET @ResultMsg  = N'更新完了: ID=' + CAST(@ExpenseId AS NVARCHAR);
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        SET @ResultCode = -1;
        SET @ResultMsg  = N'システムエラー: ' + ERROR_MESSAGE();
    END CATCH;
END
GO


/* ============================================================
   SP名  : SP_Expense_Delete
   機能  : 月次収支レコードを論理削除する (is_deleted=1)
           物理削除は禁止 — monthly_incexp は soft delete のみ
   引数  :
     @ExpenseId  : 削除対象の expense_id
     @DeletedBy  : 操作者
   戻り値:
     @ResultCode : 0=成功 -1=エラー
     @ResultMsg  : 処理結果メッセージ
   ============================================================ */
CREATE PROCEDURE dbo.SP_Expense_Delete
    @ExpenseId   BIGINT,
    @DeletedBy   NVARCHAR(100),
    @ResultCode  INT            OUTPUT,
    @ResultMsg   NVARCHAR(500)  OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SELECT @ResultCode = -1, @ResultMsg = N'';

    IF NOT EXISTS (SELECT 1 FROM dbo.monthly_incexp WHERE expense_id = @ExpenseId AND is_deleted = 0)
    BEGIN SET @ResultMsg = N'エラー: 指定 ID が見つかりません。'; RETURN; END
    IF NULLIF(LTRIM(RTRIM(@DeletedBy)), N'') IS NULL
    BEGIN SET @ResultMsg = N'エラー: 操作者が指定されていません。'; RETURN; END

    BEGIN TRY
        BEGIN TRANSACTION;
        UPDATE dbo.monthly_incexp
        SET is_deleted = 1,
            updated_by = @DeletedBy,
            updated_at = SYSDATETIME()
        WHERE expense_id = @ExpenseId AND is_deleted = 0;
        COMMIT TRANSACTION;
        SET @ResultCode = 0;
        SET @ResultMsg  = N'削除完了: ID=' + CAST(@ExpenseId AS NVARCHAR);
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        SET @ResultCode = -1;
        SET @ResultMsg  = N'システムエラー: ' + ERROR_MESSAGE();
    END CATCH;
END
GO


/* ============================================================
   SP名  : SP_Expense_GetByMonth
   機能  : 指定月・is_income 区分の収支レコードを取得する
   引数  :
     @YearMonth : 対象年月 ('YYYY-MM' 形式)
     @IsIncome  : 0=支出(固定費) / 1=収入(その他収入)
   ============================================================ */
CREATE PROCEDURE dbo.SP_Expense_GetByMonth
    @YearMonth  CHAR(7),
    @IsIncome   BIT = 0
AS
BEGIN
    SET NOCOUNT ON;

    IF NULLIF(LTRIM(RTRIM(@YearMonth)), N'') IS NULL
    BEGIN RAISERROR(N'エラー: 年月が指定されていません。', 16, 1); RETURN; END
    IF @YearMonth NOT LIKE N'[0-9][0-9][0-9][0-9]-[0-1][0-9]'
    BEGIN RAISERROR(N'エラー: 年月の形式が正しくありません (YYYY-MM)。', 16, 1); RETURN; END

    SELECT
        expense_id,
        year_month,
        is_income,
        amount,
        memo,
        created_by,
        created_at
    FROM dbo.monthly_incexp
    WHERE year_month = @YearMonth
      AND is_income  = @IsIncome
      AND is_deleted = 0
    ORDER BY expense_id ASC;
END
GO


/* ============================================================
   SP名  : SP_Expense_GetByPeriod
   機能  : 期間内の月次収支を月別に集計して取得する
           BuildCompanyIncExpTable() での収支グラフ用途
   引数  :
     @DateFrom : 開始日
     @DateTo   : 終了日
   出力  :
     year_month          : 年月 ('YYYY-MM')
     amount_fixed        : 固定費合計 (is_income=0)
     amount_income_other : その他収入合計 (is_income=1)
   ============================================================ */
CREATE PROCEDURE dbo.SP_Expense_GetByPeriod
    @DateFrom  DATE,
    @DateTo    DATE
AS
BEGIN
    SET NOCOUNT ON;

    IF @DateFrom IS NULL OR @DateTo IS NULL
    BEGIN RAISERROR(N'エラー: 日付範囲が指定されていません。', 16, 1); RETURN; END
    IF @DateFrom > @DateTo
    BEGIN RAISERROR(N'エラー: 開始日が終了日より後になっています。', 16, 1); RETURN; END

    DECLARE @YmFrom CHAR(7) = CONVERT(CHAR(7), @DateFrom, 120);
    DECLARE @YmTo   CHAR(7) = CONVERT(CHAR(7), @DateTo,   120);

    SELECT
        year_month,
        SUM(CASE WHEN is_income = 0 THEN amount ELSE 0 END) AS amount_fixed,
        SUM(CASE WHEN is_income = 1 THEN amount ELSE 0 END) AS amount_income_other
    FROM dbo.monthly_incexp
    WHERE year_month >= @YmFrom
      AND year_month <= @YmTo
      AND is_deleted  = 0
    GROUP BY year_month
    ORDER BY year_month;
END
GO


-- GRANT EXECUTE
GRANT EXECUTE ON dbo.SP_Expense_Insert      TO hruser;
GRANT EXECUTE ON dbo.SP_Expense_Update      TO hruser;
GRANT EXECUTE ON dbo.SP_Expense_Delete      TO hruser;
GRANT EXECUTE ON dbo.SP_Expense_GetByMonth  TO hruser;
GRANT EXECUTE ON dbo.SP_Expense_GetByPeriod TO hruser;
GO

PRINT N'4_Creat_SP_monthly_incexp.sql 作成完了';
PRINT N'  - SP_Expense_Insert      : 月次収支登録 OK';
PRINT N'  - SP_Expense_Update      : 月次収支更新 OK';
PRINT N'  - SP_Expense_Delete      : 月次収支論理削除 OK';
PRINT N'  - SP_Expense_GetByMonth  : 月指定取得 OK';
PRINT N'  - SP_Expense_GetByPeriod : 期間別月次集計 OK';
PRINT N'  - GRANT hruser           : 権限付与 OK';
GO
