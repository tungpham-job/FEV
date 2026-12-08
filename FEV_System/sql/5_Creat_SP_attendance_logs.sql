/* ============================================================
   FILE    : 5_Creat_SP_attendance_logs.sql
   DATABASE: ATTENDANCE
   SP 一覧 :
     SP_Attendance_GetByEmpsAndDateRange : 複数社員・期間指定で勤怠ログを日別集計して取得
                                           (日別 MIN/MAX で出退社時刻を算出)
   ============================================================ */

USE ATTENDANCE;
GO

-- 既存 SP を削除する
IF OBJECT_ID(N'dbo.SP_Attendance_GetByEmpsAndDateRange', N'P') IS NOT NULL
    DROP PROCEDURE dbo.SP_Attendance_GetByEmpsAndDateRange;
GO


/* ============================================================
   SP名  : SP_Attendance_GetByEmpsAndDateRange
   機能  : 複数社員・指定期間の勤怠ログを日別に集計して取得する
           各社員・各日について MIN(打刻時刻)=出社 / MAX(打刻時刻)=退社 として返す
   引数  :
     @EmployeeNos : 社員番号の CSV (例: "001,002,003")
     @DateFrom    : 開始日
     @DateTo      : 終了日
   出力列:
     device_name   : MCC 名
     employee_no   : 社員番号
     employee_name : 社員名
     work_date     : 勤務日 (DATE)
     time_in       : 出社時刻 (HH:mm:ss)
     time_out      : 退社時刻 (HH:mm:ss)
   ============================================================ */
CREATE PROCEDURE dbo.SP_Attendance_GetByEmpsAndDateRange
    @EmployeeNos NVARCHAR(MAX),
    @DateFrom    DATE,
    @DateTo      DATE
AS
BEGIN
    SET NOCOUNT ON;

    -- バリデーション
    IF NULLIF(LTRIM(RTRIM(@EmployeeNos)), N'') IS NULL
    BEGIN
        RAISERROR(N'エラー: 社員番号が指定されていません。', 16, 1); RETURN;
    END
    IF @DateFrom IS NULL OR @DateTo IS NULL
    BEGIN
        RAISERROR(N'エラー: 日付範囲が指定されていません。', 16, 1); RETURN;
    END

    -- CSV を TABLE に変換して集計
    ;WITH ParsedEmps AS (
        SELECT LTRIM(RTRIM(value)) AS employee_no
        FROM STRING_SPLIT(@EmployeeNos, ',')
        WHERE LTRIM(RTRIM(value)) <> N''
    )
    SELECT
        a.device_name,
        a.employee_no,
        e.employee_name,
        CAST(a.attendance_time AS DATE)                    AS work_date,
        CONVERT(VARCHAR(8), MIN(a.attendance_time), 108)   AS time_in,
        CONVERT(VARCHAR(8), MAX(a.attendance_time), 108)   AS time_out
    FROM dbo.attendance_logs a
    INNER JOIN ParsedEmps p ON a.employee_no = p.employee_no
    LEFT  JOIN dbo.employee e ON a.employee_no = e.employee_no
    WHERE a.attendance_time >= @DateFrom
      AND a.attendance_time <  DATEADD(DAY, 1, @DateTo)
    GROUP BY
        a.device_name,
        a.employee_no,
        e.employee_name,
        CAST(a.attendance_time AS DATE)
    ORDER BY
        TRY_CONVERT(INT, a.employee_no),
        work_date;
END
GO


-- GRANT EXECUTE
GRANT EXECUTE ON dbo.SP_Attendance_GetByEmpsAndDateRange TO hruser;
GO

PRINT N'5_Creat_SP_attendance_logs.sql 作成完了';
PRINT N'  - SP_Attendance_GetByEmpsAndDateRange : 複数社員・期間指定 勤怠ログ取得 OK';
PRINT N'  - GRANT hruser                        : 権限付与 OK';
GO
