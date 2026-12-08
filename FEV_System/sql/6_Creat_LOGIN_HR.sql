/* ============================================================
   FILE    : 6_Creat_LOGIN_HR.sql
   DATABASE: ATTENDANCE
   目的    :
     hruser (SQL Server 認証) の作成と権限設定
   権限方針:
     work_logs, leave_requests : SELECT / INSERT / UPDATE / DELETE (全権限)
     attendance_logs           : SELECT / INSERT のみ
                                 UPDATE / DELETE は明示的に DENY
     employee                  : SELECT のみ (SP 内部 JOIN 用)
     SP_WorkLogs_*             : EXECUTE 権限
     SP_Leave_*                : EXECUTE 権限
     SP_Attendance_*           : EXECUTE 権限
     SP_Expense_*              : EXECUTE 権限
     SP_Activity_*             : EXECUTE 権限
     SP_GetPending*            : EXECUTE 権限
     SP_GetRejected*           : EXECUTE 権限
   ============================================================ */

------------------------------------------------------------
-- 1. hruser の接続を強制切断 (アクティブセッションがある場合)
------------------------------------------------------------
USE master;
GO

DECLARE @spid INT;
DECLARE kill_cursor CURSOR FOR
    SELECT session_id
    FROM sys.dm_exec_sessions
    WHERE login_name = N'hruser';

OPEN kill_cursor;
FETCH NEXT FROM kill_cursor INTO @spid;
WHILE @@FETCH_STATUS = 0
BEGIN
    EXEC('KILL ' + @spid);
    FETCH NEXT FROM kill_cursor INTO @spid;
END
CLOSE kill_cursor;
DEALLOCATE kill_cursor;
GO

------------------------------------------------------------
-- 2. DROP USER + LOGIN (既存の場合)
------------------------------------------------------------
USE ATTENDANCE;
GO

IF EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'hruser')
BEGIN
    DROP USER hruser;
END;
GO

USE master;
GO

IF EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'hruser')
BEGIN
    DROP LOGIN hruser;
END;
GO

------------------------------------------------------------
-- 3. CREATE LOGIN hruser (SQL Server 認証)
------------------------------------------------------------
CREATE LOGIN hruser
WITH PASSWORD     = 'HrUser@12345',   -- <<<< 本番環境では必ず変更すること
     CHECK_POLICY     = OFF,
     CHECK_EXPIRATION = OFF;

ALTER LOGIN hruser
WITH DEFAULT_DATABASE = ATTENDANCE;
GO

------------------------------------------------------------
-- 4. MAP LOGIN → DATABASE USER
------------------------------------------------------------
USE ATTENDANCE;
GO

CREATE USER hruser FOR LOGIN hruser;
GO

------------------------------------------------------------
-- 5. 上位ロールから除外 (既存の場合)
------------------------------------------------------------
IF IS_ROLEMEMBER('db_owner',      'hruser') = 1  ALTER ROLE db_owner      DROP MEMBER hruser;
IF IS_ROLEMEMBER('db_ddladmin',   'hruser') = 1  ALTER ROLE db_ddladmin   DROP MEMBER hruser;
IF IS_ROLEMEMBER('db_datareader', 'hruser') = 1  ALTER ROLE db_datareader DROP MEMBER hruser;
IF IS_ROLEMEMBER('db_datawriter', 'hruser') = 1  ALTER ROLE db_datawriter DROP MEMBER hruser;
GO

------------------------------------------------------------
-- 6. テーブル個別権限
--    work_logs, leave_requests : 全権限 (SELECT / INSERT / UPDATE / DELETE)
--    attendance_logs           : SELECT & INSERT のみ / UPDATE・DELETE は DENY
--    employee                  : SELECT のみ (SP 内部 JOIN 用)
------------------------------------------------------------
GRANT SELECT ON dbo.work_logs      TO hruser;
GRANT INSERT ON dbo.work_logs      TO hruser;
GRANT UPDATE ON dbo.work_logs      TO hruser;
GRANT DELETE ON dbo.work_logs      TO hruser;

GRANT SELECT ON dbo.leave_requests TO hruser;
GRANT INSERT ON dbo.leave_requests TO hruser;
GRANT UPDATE ON dbo.leave_requests TO hruser;
GRANT DELETE ON dbo.leave_requests TO hruser;

GRANT SELECT ON dbo.attendance_logs TO hruser;
GRANT INSERT ON dbo.attendance_logs TO hruser;
DENY  UPDATE ON dbo.attendance_logs TO hruser;  -- 将来ロール経由で付与されても DENY が優先
DENY  DELETE ON dbo.attendance_logs TO hruser;

GRANT SELECT ON dbo.employee TO hruser;
GO

------------------------------------------------------------
-- 7. SP EXECUTE 権限
------------------------------------------------------------

-- work_logs 関連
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
GO

GRANT SELECT ON dbo.vw_work_logs_detail TO hruser;
GO

-- leave_requests 関連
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

-- attendance_logs 関連
GRANT EXECUTE ON dbo.SP_Attendance_GetByEmpsAndDateRange TO hruser;
GO

-- monthly_incexp 関連
GRANT EXECUTE ON dbo.SP_Expense_Insert      TO hruser;
GRANT EXECUTE ON dbo.SP_Expense_Update      TO hruser;
GRANT EXECUTE ON dbo.SP_Expense_Delete      TO hruser;
GRANT EXECUTE ON dbo.SP_Expense_GetByMonth  TO hruser;
GRANT EXECUTE ON dbo.SP_Expense_GetByPeriod TO hruser;
GO

-- user_activity_logs 関連
GRANT EXECUTE ON dbo.SP_Activity_Insert      TO hruser;
GRANT EXECUTE ON dbo.SP_Activity_GetByPeriod TO hruser;
GRANT EXECUTE ON dbo.SP_Activity_GetSummary  TO hruser;
GO

------------------------------------------------------------
-- 8. FINAL CHECK: ユーザー確認
------------------------------------------------------------
SELECT
    DB_NAME()   AS database_name,
    dp.name     AS db_user,
    dp.type_desc
FROM sys.database_principals dp
WHERE dp.name = N'hruser';
GO

------------------------------------------------------------
-- 9. FINAL CHECK: 権限一覧確認
--    期待結果:
--      work_logs, leave_requests : SELECT/INSERT/UPDATE/DELETE = GRANT
--      attendance_logs           : SELECT/INSERT = GRANT / UPDATE/DELETE = DENY
--      employee                  : SELECT = GRANT
--      SP_*                      : EXECUTE = GRANT
------------------------------------------------------------
SELECT
    perm.permission_name,
    perm.state_desc          AS grant_status,
    ISNULL(obj.name, '(DB)') AS object_name,
    obj.type_desc            AS object_type
FROM sys.database_permissions perm
LEFT JOIN sys.objects obj ON perm.major_id = obj.object_id
WHERE perm.grantee_principal_id = USER_ID(N'hruser')
ORDER BY obj.name, perm.permission_name;
GO

PRINT N'6_Creat_LOGIN_HR.sql 完了: hruser の作成と権限設定が完了しました。';
GO
