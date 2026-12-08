/* =====================================================
   FILE: Creat_EMPLOYEE.sql
   Mục đích:
     - Thêm thông tin nhân viên vào bảng employee
   ===================================================== */

USE ATTENDANCE;
GO

--------------------------------------------------------
-- 1. INSERT EMPLOYEE (chỉ insert những employee_no chưa tồn tại)
--------------------------------------------------------

INSERT INTO dbo.employee (employee_no, employee_name)
SELECT v.employee_no, v.employee_name
FROM (VALUES
    (N'1',  N'Phạm Thanh Tùng'),
    (N'3',  N'Phạm Quang Viên'),
    (N'4',  N'Dương Huyền Trân'),
    (N'5',  N'Tôn Nữ Hoàng Thi'),
    (N'6',  N'Nguyễn Trí Trung'),
    (N'7',  N'Lê Anh Đức'),
    (N'8',  N'Nguyễn Văn Đức'),
    (N'9',  N'Nguyễn Xuân Vinh'),
    (N'10', N'Trần Quốc Tuấn'),
    (N'11', N'Đoàn Ngọc Sỹ'),
    (N'12', N'Lê Trần Khánh Nguyên'),
    (N'13', N'Nguyễn Hoàng Vũ'),
    (N'14', N'Lê Viết Tuấn'),
    (N'15', N'Nguyễn Đức Hoàng'),
    (N'16', N'Nguyễn Hoàng Thiên'),
    (N'17', N'Lê Cảnh Đức'),
    (N'18', N'Thủy Ngọc Cao Miên'),
    (N'19', N'Phạm Trường Nha')
) v(employee_no, employee_name)
WHERE NOT EXISTS (
    SELECT 1
    FROM dbo.employee e
    WHERE e.employee_no = v.employee_no
);
GO

PRINT 'Insert Employee OK';
GO
