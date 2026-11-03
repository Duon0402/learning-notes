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