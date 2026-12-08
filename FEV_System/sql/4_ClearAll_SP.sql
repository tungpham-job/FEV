USE ATTENDANCE;
GO

BEGIN TRANSACTION;

DECLARE @sql NVARCHAR(MAX) = '';
DECLARE @count INT = 0;

-- Đếm số SP
SELECT @count = COUNT(*)
FROM sys.procedures
WHERE is_ms_shipped = 0;

PRINT 'Total Stored Procedures: ' + CAST(@count AS VARCHAR(10));

-- Tạo DROP statements
SELECT @sql = @sql + 
    'DROP PROCEDURE [' + SCHEMA_NAME(schema_id) + '].[' + name + '];' + CHAR(13)
FROM sys.procedures
WHERE is_ms_shipped = 0
ORDER BY name;

-- Hiển thị
PRINT @sql;

-- Thực thi
BEGIN TRY
    EXEC sp_executesql @sql;
    
    -- Kiểm tra
    SELECT @count = COUNT(*)
    FROM sys.procedures
    WHERE is_ms_shipped = 0;
    
    IF @count = 0
    BEGIN
        PRINT 'All procedures deleted successfully.';
        COMMIT TRANSACTION;
    END
    ELSE
    BEGIN
        PRINT 'Warning: ' + CAST(@count AS VARCHAR(10)) + ' procedures remaining.';
        ROLLBACK TRANSACTION;
    END
END TRY
BEGIN CATCH
    PRINT 'Error occurred: ' + ERROR_MESSAGE();
    ROLLBACK TRANSACTION;
END CATCH;
