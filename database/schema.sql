-- Chạy trong database CheckIn (CREATE DATABASE CheckIn;)
CREATE TABLE Companies (
    Id      UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    Code    NVARCHAR(30)     NOT NULL UNIQUE,   -- mã công ty
    Name    NVARCHAR(200)    NOT NULL,
    Mst     NVARCHAR(30)     NULL,              -- mã số thuế
    Address NVARCHAR(500)    NULL               -- địa chỉ
);

CREATE TABLE Roles (
    Id          UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    Code        NVARCHAR(30)     NOT NULL UNIQUE,   -- mã vai trò (ADMIN, STAFF, ...)
    Name        NVARCHAR(100)    NOT NULL,
    Description NVARCHAR(300)    NULL
);

CREATE TABLE Permissions (
    Id   UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    Code NVARCHAR(50)     NOT NULL UNIQUE,   -- mã quyền (order.create, ...)
    Name NVARCHAR(100)    NOT NULL
);

-- Một vai trò có nhiều quyền
CREATE TABLE RolePermissions (
    RoleId       UNIQUEIDENTIFIER NOT NULL REFERENCES Roles(Id),
    PermissionId UNIQUEIDENTIFIER NOT NULL REFERENCES Permissions(Id),
    PRIMARY KEY (RoleId, PermissionId)
);

CREATE TABLE Users (
    Id           UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    Name         NVARCHAR(100)    NOT NULL,
    Phone        NVARCHAR(30)     NOT NULL UNIQUE,
    PasswordHash NVARCHAR(200)    NOT NULL,
    RoleId       UNIQUEIDENTIFIER NOT NULL REFERENCES Roles(Id),     -- mọi tài khoản đều có vai trò
    Status       NVARCHAR(20)     NOT NULL,   -- Active | Inactive | Blocked | Left
    CompanyId    UNIQUEIDENTIFIER NOT NULL REFERENCES Companies(Id)  -- mọi tài khoản đều thuộc một công ty
);
CREATE INDEX IX_Users_Role ON Users(RoleId);
CREATE INDEX IX_Users_Company ON Users(CompanyId);

CREATE TABLE OrderStatuses (
    Id          UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    Code        NVARCHAR(30)     NOT NULL UNIQUE,   -- mã trạng thái: New, Assigned, Accepted, CheckedIn, Completed, Cancelled
    Name        NVARCHAR(100)    NOT NULL,          -- tên hiển thị
    Description NVARCHAR(300)    NULL,
    SortOrder   INT              NOT NULL
);

CREATE TABLE OrderTypes (
    Id          UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    Code        NVARCHAR(30)     NOT NULL UNIQUE,   -- mã loại đơn: AirportPickup, AirportDropoff, City, RoundTrip
    Name        NVARCHAR(100)    NOT NULL,          -- tên hiển thị
    Description NVARCHAR(300)    NULL,
    SortOrder   INT              NOT NULL
);

CREATE TABLE Orders (
    Id       UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    Code     NVARCHAR(30)     NOT NULL,
    PickupAt DATETIMEOFFSET   NOT NULL,
    DriverId UNIQUEIDENTIFIER NULL REFERENCES Users(Id),
    Status   NVARCHAR(20)     NOT NULL,   -- mã trạng thái, xem bảng OrderStatuses
    Version  INT              NOT NULL,
    Data     NVARCHAR(MAX)    NOT NULL   -- chi tiết đơn + lịch sử (JSON)
);
CREATE INDEX IX_Orders_PickupAt ON Orders(PickupAt);
CREATE INDEX IX_Orders_Driver ON Orders(DriverId, PickupAt);

-- Nâng cấp database đã có sẵn (chạy sau khi tạo bảng ở trên):
--   INSERT INTO Companies(Id,Code,Name,Mst,Address)
--       VALUES(NEWID(),'DEFAULT',N'Công ty mặc định',NULL,NULL);
--   ALTER TABLE Users ADD CompanyId UNIQUEIDENTIFIER NULL REFERENCES Companies(Id);
--   UPDATE Users SET CompanyId = (SELECT Id FROM Companies WHERE Code='DEFAULT') WHERE CompanyId IS NULL;
--   ALTER TABLE Users ALTER COLUMN CompanyId UNIQUEIDENTIFIER NOT NULL;
--   CREATE INDEX IX_Users_Company ON Users(CompanyId);
--   ALTER TABLE Users ADD Status NVARCHAR(20) NULL;
--   UPDATE Users SET Status = CASE WHEN Active = 1 THEN 'Active' ELSE 'Blocked' END WHERE Status IS NULL;
--   ALTER TABLE Users ALTER COLUMN Status NVARCHAR(20) NOT NULL;
--   ALTER TABLE Users DROP COLUMN Active;
-- Vai trò cũ lưu bằng chuỗi 'Admin' / 'Driver':
--   INSERT INTO Roles(Id,Code,Name,Description) VALUES
--       ('0192f1a0-0000-4000-8000-000000000001','ADMIN',N'Quản lý',N'Toàn quyền trên hệ thống'),
--       ('0192f1a0-0000-4000-8000-000000000002','STAFF',N'Nhân viên',N'Nhận đơn và hoàn thành chuyến đi');
--   ALTER TABLE Users ADD RoleId UNIQUEIDENTIFIER NULL REFERENCES Roles(Id);
--   UPDATE Users SET RoleId = CASE WHEN Role = 'Admin'
--       THEN '0192f1a0-0000-4000-8000-000000000001'
--       ELSE '0192f1a0-0000-4000-8000-000000000002' END WHERE RoleId IS NULL;
--   ALTER TABLE Users ALTER COLUMN RoleId UNIQUEIDENTIFIER NOT NULL;
--   ALTER TABLE Users DROP COLUMN Role;
--   CREATE INDEX IX_Users_Role ON Users(RoleId);
-- Bảng trạng thái đơn được ứng dụng tự tạo khi chạy lần đầu, không cần chạy tay.
