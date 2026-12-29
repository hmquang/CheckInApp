-- Chạy trong database CheckIn (CREATE DATABASE CheckIn;)
CREATE TABLE Users (
    Id           UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    Name         NVARCHAR(100)    NOT NULL,
    Phone        NVARCHAR(30)     NOT NULL UNIQUE,
    PasswordHash NVARCHAR(200)    NOT NULL,
    Role         NVARCHAR(20)     NOT NULL,
    Active       BIT              NOT NULL
);

CREATE TABLE Orders (
    Id       UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    Code     NVARCHAR(30)     NOT NULL,
    PickupAt DATETIMEOFFSET   NOT NULL,
    DriverId UNIQUEIDENTIFIER NULL REFERENCES Users(Id),
    Status   NVARCHAR(20)     NOT NULL,
    Version  INT              NOT NULL,
    Data     NVARCHAR(MAX)    NOT NULL   -- chi tiết đơn + lịch sử (JSON)
);
CREATE INDEX IX_Orders_PickupAt ON Orders(PickupAt);
CREATE INDEX IX_Orders_Driver ON Orders(DriverId, PickupAt);
