-- Chuẩn bị: bảng tài khoản dùng cho kịch bản chuyển tiền (chạy lại không lỗi)
IF OBJECT_ID(N'dbo.Accounts', N'U') IS NULL
BEGIN
    CREATE TABLE Accounts (
        AccountId INT PRIMARY KEY,
        Balance DECIMAL(18, 2) NOT NULL
    );
    INSERT INTO Accounts (AccountId, Balance) VALUES (1, 1000), (2, 0);
END
GO

-- A. Giao dịch chuyển tiền đảm bảo Atomicity
BEGIN TRY
    BEGIN TRANSACTION;

    -- Trừ tiền tài khoản nguồn
    UPDATE Accounts
    SET Balance = Balance - 500
    WHERE AccountId = 1;

    -- Kiểm tra logic số dư
    IF (SELECT Balance FROM Accounts WHERE AccountId = 1) < 0
    BEGIN
        THROW 50001, N'Số dư không đủ để thực hiện giao dịch.', 1;
    END

    -- Cộng tiền tài khoản đích
    UPDATE Accounts
    SET Balance = Balance + 500
    WHERE AccountId = 2;

    COMMIT TRANSACTION;
    PRINT N'Giao dịch chuyển tiền thành công!';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
    BEGIN
        ROLLBACK TRANSACTION;
    END

    PRINT N'Giao dịch thất bại, đã rollback toàn bộ: ' + ERROR_MESSAGE();
END CATCH;
GO

-- B. Tạo Non-Clustered Index với kỹ thuật Covering Index (triệt tiêu Key Lookup)
CREATE NONCLUSTERED INDEX IX_Employees_DepartmentId_Salary
ON Employees (DepartmentId)
INCLUDE (FullName, Salary);