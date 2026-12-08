/* =====================================================
   FILE: Creat_ATTENDANCE.sql
   Mục đích:
     Tạo Database + Table 
	 - Phục vụ đồng bộ log chấm công từ thiết bị Hikvision
	 - Phục vụ viết nhật ký công việc
   ===================================================== */

-- ★ 実行前にバックアップを取得する
USE master;
EXEC master.dbo.SP_BackupAttendance;
GO

--------------------------------------------------------
-- 1. TẠO DATABASE (nếu chưa tồn tại)
--------------------------------------------------------
USE master;
GO

IF NOT EXISTS (
    SELECT name FROM sys.databases WHERE name = N'ATTENDANCE'
)
BEGIN
    CREATE DATABASE ATTENDANCE;
END
GO

USE ATTENDANCE;
GO

--------------------------------------------------------
-- 2. TẠO BẢNG employee
--------------------------------------------------------
IF OBJECT_ID('dbo.employee', 'U') IS NOT NULL
    DROP TABLE dbo.employee;
GO

CREATE TABLE dbo.employee (
    employee_id   INT IDENTITY PRIMARY KEY,
    employee_no   NVARCHAR(50) NOT NULL,
    employee_name NVARCHAR(200) NOT NULL,
    is_active     BIT NOT NULL DEFAULT 1,
    created_at    DATETIME2(0) NOT NULL DEFAULT SYSDATETIME(),
    updated_at    DATETIME2(0) NULL
);
GO

CREATE UNIQUE INDEX UQ_employee_no
ON dbo.employee(employee_no);
GO

--------------------------------------------------------
-- 2. TẠO BẢNG attendance_logs
--------------------------------------------------------
IF OBJECT_ID(N'dbo.attendance_logs', N'U') IS NOT NULL
BEGIN
    DROP TABLE dbo.attendance_logs;
END
GO

CREATE TABLE dbo.attendance_logs
(
    -- Khóa chính kỹ thuật
    attendance_id BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,

	-- Thông tin MCC
	device_name   NVARCHAR(100) NOT NULL,

    -- Thông tin nhân sự
    employee_no NVARCHAR(50) NOT NULL,

    -- Thời gian chấm công (lấy từ ISAPI)
    attendance_time DATETIME2(0) NOT NULL,

	-- Thông tin sự kiện ISAPI
    event_major INT NOT NULL,
    event_minor INT NOT NULL,

    -- Log JSON gốc để audit / debug
    raw_json NVARCHAR(MAX) NOT NULL,

    -- Thời điểm ghi vào DB
    created_at DATETIME2(0) NOT NULL
        CONSTRAINT DF_attendance_logs_created_at
        DEFAULT SYSDATETIME()
);
GO

--------------------------------------------------------
-- 3. UNIQUE INDEX – CHỐNG TRÙNG LOG (CỰC KỲ QUAN TRỌNG)
--------------------------------------------------------
/*
  Nguyên tắc chống trùng:
    - Cùng nhân viên
	- Cùng MCC
    - Cùng thời điểm
    - Cùng loại sự kiện (minor)

  → DB đảm nhiệm chống trùng, code không cần check
*/
CREATE UNIQUE INDEX UQ_attendance_logs_nodup
ON dbo.attendance_logs(employee_no,device_name,attendance_time,event_minor);
GO

--------------------------------------------------------
-- 4. INDEX PHỤC VỤ SYNC & BÁO CÁO
--------------------------------------------------------

-- Tối ưu truy vấn theo thời gian
CREATE INDEX IDX_attendance_logs_time
ON dbo.attendance_logs(attendance_time);
GO

CREATE INDEX IDX_attendance_logs_employee_time
ON dbo.attendance_logs(employee_no, attendance_time);
GO

CREATE INDEX IDX_attendance_logs_device_time
ON dbo.attendance_logs(device_name, attendance_time);
GO


--------------------------------------------------------
-- 5. (TÙY CHỌN) VIEW PHỤC VỤ DEBUG / KIỂM TRA LOG
--------------------------------------------------------
IF OBJECT_ID(N'dbo.vw_attendance_logs_latest', N'V') IS NOT NULL
BEGIN
    DROP VIEW dbo.vw_attendance_logs_latest;
END
GO

CREATE VIEW dbo.vw_attendance_logs_latest
AS
SELECT
    a.attendance_id,
    a.employee_no,
    e.employee_name,
    a.device_name,
    a.attendance_time,
    a.created_at
FROM dbo.attendance_logs a
JOIN dbo.employee e
    ON a.employee_no = e.employee_no;
GO

--------------------------------------------------------
-- 6. KẾT THÚC
--------------------------------------------------------
PRINT 'The database ATTENDANCE have been successfully created.';
GO
