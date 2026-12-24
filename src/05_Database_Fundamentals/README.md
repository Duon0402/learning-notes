# Mục 5: Database Fundamentals & Thiết Kế Dữ Liệu Quan Hệ

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Database Fundamentals · Kế hoạch TECH: buổi #5–12
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - Hiểu sâu sắc bản chất lưu trữ và truy xuất của Hệ quản trị cơ sở dữ liệu quan hệ (RDBMS), cách dữ liệu được tổ chức vật lý trên đĩa cứng thông qua Data Pages và Extents.
  - Làm chủ kỹ thuật thiết kế mô hình dữ liệu quan hệ chuẩn mực: 1-1 (One-to-One), 1-N (One-to-Many), N-N (Many-to-Many) kết hợp bảng trung gian (Junction Table).
  - Áp dụng 5 loại ràng buộc toàn vẹn dữ liệu (Constraints): Primary Key, Foreign Key, Unique, Check, Not Null / Default.
  - Nắm vững 4 đặc tính ACID trong giao dịch (Transactions) và cơ chế vận hành của Clustered Index vs. Non-Clustered Index.

- **Vị trí trong lộ trình (`aspnet-core.pdf`)**:
  - Nằm trong nhánh bắt buộc **Databases & ORMs**.
  - Là nền tảng bắt buộc trước khi bước vào Entity Framework Core và Dapper.
  - Hiểu rõ cấu trúc bảng và Index giúp tránh bẫy hiệu năng Full Table Scan khi thực thi các truy vấn LINQ/SQL.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Tổ chức lưu trữ vật lý: Data Pages & Extents

- Trong các RDBMS hiện đại, dữ liệu không được ghi rải rác từng dòng mà được quản lý theo từng khối gọi là **Data Page**.
- Trong SQL Server, kích thước chuẩn của một Data Page là 8 KB.
- Một **Extent** gồm 8 Data Pages liên tiếp, tương đương 64 KB.
- Khi thực hiện truy vấn, Database Engine nạp các Data Page cần thiết vào bộ đệm RAM (Buffer Pool) trước khi xử lý.
- Thiết kế kiểu dữ liệu quá lớn hoặc dư thừa sẽ làm giảm số lượng bản ghi trên một Page, dẫn đến tăng số lượt đọc đĩa I/O vật lý.

### B. 5 Ràng buộc toàn vẹn dữ liệu cốt lõi (Constraints)

- **Primary Key (PK)**:
  - Định danh duy nhất cho từng bản ghi.
  - Bắt buộc mang tính duy nhất (`UNIQUE`) và không được chứa giá trị `NULL`.
  - Trong SQL Server, Primary Key mặc định tạo một Unique Index; mặc định thường là Clustered Index nếu bảng chưa có Clustered Index khác.

- **Foreign Key (FK)**:
  - Thiết lập mối liên kết toàn vẹn tham chiếu giữa hai bảng.
  - Ngăn chặn việc tạo dữ liệu mồ côi hoặc xóa bản ghi cha khi bản ghi con đang tham chiếu.
  - Các chính sách thường gặp: `ON DELETE NO ACTION`, `CASCADE`, `SET NULL`.

- **Unique Constraint**:
  - Bảo đảm dữ liệu trên một hoặc một nhóm cột không bị trùng lặp.
  - Khác với Primary Key, Unique Constraint có quy tắc xử lý `NULL` phụ thuộc vào từng RDBMS.

- **Check Constraint**:
  - Ràng buộc biểu thức logic để kiểm tra tính hợp lệ của giá trị trước khi ghi dữ liệu.
  - Ví dụ: `Price > 0`, `Age >= 18`.

- **Not Null & Default**:
  - `NOT NULL`: Bảo đảm cột không chứa giá trị `NULL`.
  - `DEFAULT`: Tự động điền giá trị mặc định khi câu lệnh INSERT không cung cấp giá trị cho cột đó.

### C. Thiết kế mối quan hệ (Relational Modeling)

- **Quan hệ 1 - 1 (One-to-One)**:
  - Tách bảng nhằm bảo mật dữ liệu nhạy cảm hoặc tối ưu hóa hiệu năng.
  - Ví dụ: `Users` và `UserProfiles`.
  - Bảng con chứa Foreign Key trỏ về Primary Key của bảng cha, đồng thời đặt ràng buộc `UNIQUE` lên cột Foreign Key đó.

- **Quan hệ 1 - N (One-to-Many)**:
  - Quan hệ phổ biến nhất trong thiết kế cơ sở dữ liệu.
  - Ví dụ: `Departments` và `Employees`.
  - Đặt Foreign Key ở phía "Nhiều" (bảng `Employees`) trỏ về Primary Key của phía "Một" (bảng `Departments`).

- **Quan hệ N - N (Many-to-Many)**:
  - Hai thực thể có thể liên kết với nhiều bản ghi của nhau.
  - Ví dụ: `Employees` và `Projects`.
  - Bắt buộc phân rã thành một bảng trung gian (Junction / Bridge Table), ví dụ `ProjectAssignments`.
  - Bảng trung gian chứa 2 Foreign Keys trỏ về 2 bảng gốc.
  - Cặp 2 FK thường được kết hợp làm Composite Primary Key để tránh trùng lặp quan hệ.

### D. Cơ chế Indexing: Clustered vs. Non-Clustered Index

- **Clustered Index**:
  - Xác định cách các dòng dữ liệu được tổ chức theo thứ tự của khóa Clustered Index trong cấu trúc B-Tree.
  - Trong SQL Server, mỗi bảng chỉ có duy nhất 1 Clustered Index vì dữ liệu của bảng chỉ có một cấu trúc tổ chức vật lý theo khóa Clustered.
  - Các trang lá (Leaf Nodes) của Clustered Index chính là Data Pages chứa toàn bộ dữ liệu thực tế của bảng.

- **Non-Clustered Index**:
  - Tạo ra một cấu trúc B-Tree độc lập với cấu trúc dữ liệu chính.
  - Các trang lá chứa giá trị của cột được đánh chỉ mục kèm theo Row Locator trỏ về dòng dữ liệu thực tế.
  - Hiện tượng **Key Lookup** xuất hiện khi câu truy vấn sử dụng Non-Clustered Index nhưng cần thêm các cột không có sẵn trong Index.

### E. Giao dịch dữ liệu (Transactions) & Đặc tính ACID

- **Atomicity (Tính nguyên tử)**:
  - Toàn bộ các thao tác trong Transaction cùng thành công (`COMMIT`).
  - Nếu có một thao tác lỗi, toàn bộ dữ liệu phải được hoàn tác về trạng thái ban đầu (`ROLLBACK`).

- **Consistency (Tính nhất quán)**:
  - Dữ liệu chuyển từ trạng thái hợp lệ này sang trạng thái hợp lệ khác.
  - Không vi phạm bất kỳ Constraint nào được thiết lập.

- **Isolation (Tính cô lập)**:
  - Các Transaction chạy đồng thời được kiểm soát để tránh ảnh hưởng không mong muốn đến dữ liệu của nhau.
  - Các mức độ cô lập phổ biến:
    - `Read Uncommitted`
    - `Read Committed`
    - `Repeatable Read`
    - `Serializable`

- **Durability (Tính bền vững)**:
  - Khi Transaction đã `COMMIT` thành công, dữ liệu phải được bảo đảm tồn tại kể cả khi hệ thống gặp sự cố.
  - RDBMS sử dụng Transaction Log (ví dụ Write-Ahead Logging - WAL) để hỗ trợ bảo đảm tính bền vững.

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Kịch bản 1: Thiết kế Schema chuẩn (scripts/01_schema_constraints.sql)

```sql
-- 1. Bảng phía "Một": Danh mục phòng ban
CREATE TABLE Departments (
    DepartmentId INT IDENTITY(1,1),
    DepartmentCode VARCHAR(10) NOT NULL,
    DepartmentName NVARCHAR(100) NOT NULL,
    CreatedAt DATETIME2 DEFAULT SYSUTCDATETIME(),

    -- Constraints
    CONSTRAINT PK_Departments PRIMARY KEY (DepartmentId),
    CONSTRAINT UQ_Departments_Code UNIQUE (DepartmentCode)
);

-- 2. Bảng phía "Nhiều": Nhân viên (Quan hệ 1-N với Departments)
CREATE TABLE Employees (
    EmployeeId INT IDENTITY(1,1),
    DepartmentId INT NOT NULL,
    Email VARCHAR(150) NOT NULL,
    FullName NVARCHAR(100) NOT NULL,
    Salary DECIMAL(18,2) NOT NULL,
    IsActive BIT DEFAULT 1,

    -- Constraints
    CONSTRAINT PK_Employees PRIMARY KEY (EmployeeId),
    CONSTRAINT UQ_Employees_Email UNIQUE (Email),
    CONSTRAINT FK_Employees_Departments FOREIGN KEY (DepartmentId)
        REFERENCES Departments(DepartmentId),
    CONSTRAINT CK_Employees_Salary CHECK (Salary > 0)
);

-- 3. Bảng quan hệ 1-1: Thông tin cá nhân nhạy cảm
CREATE TABLE EmployeeProfiles (
    EmployeeId INT NOT NULL,
    CitizenIdNumber VARCHAR(20) NOT NULL,
    HomeAddress NVARCHAR(250) NULL,
    EmergencyContact VARCHAR(20) NULL,

    -- Constraints
    CONSTRAINT PK_EmployeeProfiles PRIMARY KEY (EmployeeId),
    CONSTRAINT FK_EmployeeProfiles_Employees FOREIGN KEY (EmployeeId)
        REFERENCES Employees(EmployeeId) ON DELETE CASCADE,
    CONSTRAINT UQ_EmployeeProfiles_CitizenId UNIQUE (CitizenIdNumber)
);

-- 4. Bảng dự án
CREATE TABLE Projects (
    ProjectId INT IDENTITY(1,1),
    ProjectCode VARCHAR(20) NOT NULL,
    ProjectName NVARCHAR(150) NOT NULL,

    CONSTRAINT PK_Projects PRIMARY KEY (ProjectId),
    CONSTRAINT UQ_Projects_ProjectCode UNIQUE (ProjectCode)
);

-- 5. Bảng trung gian (Junction Table): Quan hệ N-N giữa Employees và Projects
CREATE TABLE ProjectAssignments (
    EmployeeId INT NOT NULL,
    ProjectId INT NOT NULL,
    Role NVARCHAR(50) NOT NULL,
    AssignedDate DATE DEFAULT CAST(GETDATE() AS DATE),

    -- Composite Primary Key & Foreign Keys
    CONSTRAINT PK_ProjectAssignments PRIMARY KEY (EmployeeId, ProjectId),
    CONSTRAINT FK_ProjectAssignments_Employees FOREIGN KEY (EmployeeId)
        REFERENCES Employees(EmployeeId) ON DELETE CASCADE,
    CONSTRAINT FK_ProjectAssignments_Projects FOREIGN KEY (ProjectId)
        REFERENCES Projects(ProjectId) ON DELETE CASCADE
);
```

### B. Kịch bản 2: Transaction & Covering Index (scripts/02_transactions_indexes.sql)

```sql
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
```

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Bẫy lạm dụng Index (Over-Indexing)

- **Vấn đề**:
  - Non-Clustered Index giúp tăng tốc đáng kể các truy vấn `SELECT`.
  - Tuy nhiên, quá nhiều Index sẽ làm chậm các thao tác `INSERT`, `UPDATE`, `DELETE`.

- **Nguyên nhân kỹ thuật**:
  - Database Engine phải cập nhật các cấu trúc B-Tree liên quan mỗi khi dữ liệu thay đổi.
  - Điều này làm tăng chi phí ghi dữ liệu, dung lượng lưu trữ và chi phí bảo trì Index.

- **Best Practice**:
  - Chỉ tạo Index khi có nhu cầu truy vấn thực tế.
  - Ưu tiên các cột thường xuyên xuất hiện trong `WHERE`, `JOIN`, `ORDER BY`.
  - Đánh giá độ chọn lọc (Selectivity) và Cardinality của cột trước khi quyết định tạo Index.
  - Kiểm tra Execution Plan để xác định Index có thực sự cải thiện hiệu năng hay không.

### B. Bẫy quên tạo Index trên cột Foreign Key

- **Vấn đề**:
  - Nhiều RDBMS không tự động tạo Index trên cột Foreign Key.
  - Điều này có thể khiến truy vấn JOIN hoặc thao tác kiểm tra tham chiếu khi xóa/cập nhật bản ghi cha phải quét nhiều dữ liệu.

- **Nguyên nhân kỹ thuật**:
  - Primary Key thường tự động tạo Unique Index.
  - Foreign Key chỉ đảm bảo tính toàn vẹn tham chiếu, không đồng nghĩa với việc tự động tạo Index.

- **Best Practice**:
  - Chủ động đánh giá và tạo Non-Clustered Index cho các cột Foreign Key thường xuyên được sử dụng trong truy vấn.
  - Không nên máy móc tạo Index cho mọi FK nếu không có nhu cầu truy vấn tương ứng.
  - Kiểm tra Execution Plan để phát hiện Full Table Scan hoặc các thao tác đọc dữ liệu không cần thiết.

### C. Bẫy xóa dây chuyền không kiểm soát (CASCADE DELETE)

- **Vấn đề**:
  - Thiết lập `ON DELETE CASCADE` tiện lợi nhưng có thể gây mất dữ liệu nghiêm trọng trong môi trường Production.
  - Khi xóa nhầm một bản ghi cha, toàn bộ dữ liệu con liên quan có thể bị xóa theo.

- **Nguyên nhân kỹ thuật**:
  - Database Engine tự động thực hiện thao tác xóa trên các bản ghi con khi bản ghi cha bị xóa.
  - Quá trình này có thể lan truyền qua nhiều tầng quan hệ Foreign Key.

- **Best Practice**:
  - Ưu tiên `ON DELETE NO ACTION` trong SQL Server khi không muốn cho phép xóa bản ghi cha còn dữ liệu con tham chiếu.
  - Cân nhắc sử dụng Soft Delete (`IsDeleted = 1`) đối với dữ liệu nghiệp vụ cần lưu lịch sử.
  - Chỉ sử dụng `CASCADE DELETE` khi quan hệ dữ liệu thực sự phù hợp với hành vi xóa dây chuyền.
  - Kiểm tra kỹ phạm vi ảnh hưởng trước khi thực hiện thao tác DELETE trên dữ liệu Production.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

### A. Indexing & Query Performance

**Câu hỏi 1: Tại sao trong một bảng dữ liệu quan hệ chỉ có thể tồn tại duy nhất một Clustered Index, trong khi có thể tạo được nhiều Non-Clustered Indexes?**

**Trả lời:**
- Clustered Index quyết định cách dữ liệu của bảng được tổ chức theo khóa Clustered Index.
- Trong SQL Server, mỗi bảng chỉ có một Clustered Index vì dữ liệu chỉ có một cấu trúc tổ chức chính.
- Ngược lại, Non-Clustered Index là các cấu trúc B-Tree độc lập với dữ liệu chính.
- Do đó, một bảng có thể tạo nhiều Non-Clustered Indexes để phục vụ các mẫu truy vấn khác nhau.

**Câu hỏi 2: Hiện tượng Key Lookup trong truy vấn cơ sở dữ liệu là gì và làm thế nào để triệt tiêu nó?**

**Trả lời:**
- Key Lookup xảy ra khi truy vấn sử dụng Non-Clustered Index để tìm kiếm nhưng các cột cần lấy trong `SELECT` không có sẵn trong Index.
- Database Engine phải sử dụng Row Locator để truy cập Clustered Index và lấy các cột còn thiếu.
- Quá trình này phát sinh thêm thao tác đọc dữ liệu và có thể làm giảm hiệu năng khi số lượng bản ghi cần lookup lớn.
- Cách khắc phục là sử dụng **Covering Index** với từ khóa `INCLUDE (Column1, Column2)` để bổ sung các cột cần thiết vào Index.

### B. Transactions & Isolation Levels

**Câu hỏi 3: Sự khác biệt giữa mức độ cô lập giao dịch `Read Committed` và `Repeatable Read` là gì?**

**Trả lời:**

- **Read Committed**:
  - Chỉ cho phép đọc dữ liệu đã được commit.
  - Không ngăn chặn hoàn toàn hiện tượng Non-Repeatable Read.
  - Một transaction có thể đọc cùng một dòng dữ liệu hai lần nhưng nhận được hai giá trị khác nhau nếu transaction khác cập nhật và commit dữ liệu ở giữa.

- **Repeatable Read**:
  - Bảo đảm dữ liệu đã đọc không bị transaction khác thay đổi theo cách gây ra Non-Repeatable Read trong thời gian transaction hiện tại còn hoạt động.
  - Trong cơ chế khóa truyền thống, shared lock trên các dòng đã đọc được giữ đến khi transaction kết thúc.
  - Tuy nhiên, vẫn có thể xảy ra Phantom Read khi transaction khác thêm các dòng mới thỏa mãn điều kiện truy vấn.

- **Kết luận**:
  - `Read Committed` có mức độ cô lập thấp hơn và thường cho phép concurrency cao hơn.
  - `Repeatable Read` cung cấp khả năng bảo vệ dữ liệu đã đọc tốt hơn nhưng có thể làm giảm concurrency và tăng nguy cơ blocking.

---