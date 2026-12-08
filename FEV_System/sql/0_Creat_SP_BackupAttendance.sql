-- ============================================================
-- SP名   : SP_BackupAttendance
-- 格納先  : master データベース
-- 機能   : ATTENDANCE データベースをフルバックアップする
-- 呼び出し: EXEC master.dbo.SP_BackupAttendance;
-- 注意   : 1_Creat_DB_* / 3_Creat_TB_* 実行前に自動呼び出し
-- ============================================================

USE master;
GO

CREATE OR ALTER PROCEDURE dbo.SP_BackupAttendance
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE
        @strDateTime NVARCHAR(15),
        @bkFilePath  NVARCHAR(200),
        @bkFile      NVARCHAR(500),
        @strQuery    NVARCHAR(MAX);

    -- バックアップ日時 (YYYYMMDD_HHMMSS)
    SET @strDateTime = CONVERT(NVARCHAR(8), CURRENT_TIMESTAMP, 112)
                     + N'_'
                     + REPLACE(CONVERT(NVARCHAR(8), CURRENT_TIMESTAMP, 108), N':', N'');

    SET @bkFilePath = N'C:\mssql\';
    SET @bkFile     = @bkFilePath + N'ATTENDANCE_MYSERVER_' + @strDateTime + N'.bak';

    PRINT N'バックアップ開始: ' + @bkFile;

    -- Step 1: ATTENDANCE DB が存在するか確認
    IF NOT EXISTS (
        SELECT 1 FROM sys.databases WHERE name = N'ATTENDANCE'
    )
    BEGIN
        PRINT N'ATTENDANCE データベースが存在しません。バックアップをスキップします。';
        RETURN;
    END

    -- Step 2: フルバックアップ実行
    SET @strQuery =
        N'BACKUP DATABASE ATTENDANCE '
      + N'TO DISK = ''' + @bkFile + N''' '
      + N'WITH FORMAT, INIT, STATS = 10;';

    EXEC sp_executesql @strQuery;

    IF @@ERROR <> 0
    BEGIN
        PRINT N'バックアップに失敗しました。処理を中断します。';
        RETURN;
    END

    PRINT N'バックアップ完了: ' + @bkFile;

    -- Step 3: バックアップ検証
    SET @strQuery =
        N'RESTORE VERIFYONLY FROM DISK = ''' + @bkFile + N''';';

    EXEC sp_executesql @strQuery;

    IF @@ERROR <> 0
    BEGIN
        PRINT N'バックアップ検証に失敗しました。ファイルを確認してください。';
        RETURN;
    END

    PRINT N'バックアップ検証 OK: ' + @bkFile;

    -- Step 4: 保存済みバックアップ一覧 (直近 10 件)
    SELECT TOP 10
        bs.backup_finish_date                                      AS バックアップ日時,
        CAST(bs.backup_size / 1024.0 / 1024.0 AS DECIMAL(10, 2)) AS サイズMB,
        bmf.physical_device_name                                  AS ファイルパス
    FROM msdb.dbo.backupset bs
    INNER JOIN msdb.dbo.backupmediafamily bmf
        ON bs.media_set_id = bmf.media_set_id
    WHERE bs.database_name = N'ATTENDANCE'
      AND bs.type          = N'D'
    ORDER BY bs.backup_finish_date DESC;

END
GO

PRINT N'SP_BackupAttendance を master に作成しました。';
PRINT N'呼び出し: EXEC master.dbo.SP_BackupAttendance;';
GO
