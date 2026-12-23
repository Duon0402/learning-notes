# SQL và Database Fundamentals — Sổ tay tra cứu (Mục 05)

> **Dùng khi:** cần tra cú pháp SQL (DDL, DML, JOIN, GROUP BY, CTE, window function), thiết kế bảng / quan hệ / chuẩn hóa, index, transaction và isolation; ôn phỏng vấn.
> **Phiên bản:** dialect **T-SQL (SQL Server)** giống README và `scripts/` (README không ghi version; ví dụ tham chiếu SQL Server 2022). Chỗ PostgreSQL khác đáng kể ghi **PG:**.
> **Bài học đầy đủ:** [README.md](README.md) · **Code:** `scripts/01_schema_constraints.sql` (schema nhân sự), `scripts/02_transactions_indexes.sql` (chuyển tiền + covering index).

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Lưu trữ vật lý: page, extent, buffer pool](#1-lưu-trữ-vật-lý-page-extent-buffer-pool)
  - [2. Constraints và quan hệ](#2-constraints-và-quan-hệ)
  - [3. Chuẩn hóa 1NF đến 3NF](#3-chuẩn-hóa-1nf-đến-3nf)
  - [4. Index](#4-index)
  - [5. Transaction, ACID, isolation](#5-transaction-acid-isolation)
  - [6. Lock, deadlock, concurrency](#6-lock-deadlock-concurrency)
- **Thực hành (SQL)**
  - [7. Dữ liệu mẫu dùng xuyên suốt](#7-dữ-liệu-mẫu-dùng-xuyên-suốt)
  - [8. DDL và kiểu dữ liệu](#8-ddl-và-kiểu-dữ-liệu)
  - [9. DML thêm sửa xóa](#9-dml-thêm-sửa-xóa)
  - [10. SELECT cơ bản](#10-select-cơ-bản)
  - [11. JOIN](#11-join)
  - [12. GROUP BY và hàm tổng hợp](#12-group-by-và-hàm-tổng-hợp)
  - [13. Subquery và CTE](#13-subquery-và-cte)
  - [14. Window functions](#14-window-functions)
  - [15. Set operations, CASE, NULL, hàm hay dùng](#15-set-operations-case-null-hàm-hay-dùng)
  - [16. View, stored procedure, function, trigger](#16-view-stored-procedure-function-trigger)
  - [17. Kịch bản của bài: schema nhân sự, chuyển tiền, covering index](#17-kịch-bản-của-bài-schema-nhân-sự-chuyển-tiền-covering-index)
- **Tra cứu**
  - [18. T-SQL và PostgreSQL khác nhau](#18-t-sql-và-postgresql-khác-nhau)
  - [19. So sánh nhanh: chọn cái nào](#19-so-sánh-nhanh-chọn-cái-nào)
  - [20. Bẫy hay gặp](#20-bẫy-hay-gặp)
  - [21. Câu hỏi phỏng vấn](#21-câu-hỏi-phỏng-vấn)
  - [22. Nguồn](#22-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Cú pháp | Xem |
|---|---|---|
| Lấy Id vừa insert | `INSERT ... OUTPUT inserted.Id VALUES (...)` · PG `RETURNING Id` | [9](#9-dml-thêm-sửa-xóa) |
| Thêm nếu chưa có (upsert) | `MERGE ... WITH (HOLDLOCK)` · PG `INSERT ... ON CONFLICT` | [9](#9-dml-thêm-sửa-xóa) |
| Phân trang | `ORDER BY ..., Id OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY` | [10](#10-select-cơ-bản) |
| Giữ mọi dòng bảng trái | `LEFT JOIN ... ON ... AND <điều kiện bảng phải>` | [11](#11-join) |
| Tìm dòng không có cặp | `WHERE NOT EXISTS (SELECT 1 ...)` (không `NOT IN`) | [13](#13-subquery-và-cte) |
| Lọc theo kết quả tổng hợp | `GROUP BY ... HAVING COUNT(*) >= 2` | [12](#12-group-by-và-hàm-tổng-hợp) |
| Đếm con sau LEFT JOIN | `COUNT(cột_bảng_phải)` (không `COUNT(*)`) | [12](#12-group-by-và-hàm-tổng-hợp) |
| Top-N mỗi nhóm | CTE + `ROW_NUMBER() OVER (PARTITION BY ... ORDER BY ...)` → `WHERE rn = 1` | [14](#14-window-functions) |
| Running total, so với kỳ trước | `SUM(x) OVER (ORDER BY ... ROWS ...)`, `LAG(x)` | [14](#14-window-functions) |
| Duyệt cây cha – con | Recursive CTE (PG `WITH RECURSIVE`) | [13](#13-subquery-và-cte) |
| Thay NULL / chống chia 0 | `COALESCE(a, b)`, `x / NULLIF(y, 0)` | [15](#15-set-operations-case-null-hàm-hay-dùng) |
| Quan hệ N-N | Bảng trung gian, PK ghép từ 2 FK | [2](#2-constraints-và-quan-hệ) |
| Bỏ Key Lookup | Covering index: `CREATE INDEX ... ON T (Key) INCLUDE (Col1, Col2)` | [4](#4-index) |
| Unique nhưng cho nhiều NULL (SQL Server) | Filtered unique index `WHERE Col IS NOT NULL` | [4](#4-index) |
| Transaction an toàn (T-SQL) | `SET XACT_ABORT ON` + `TRY/CATCH` + `IF @@TRANCOUNT > 0 ROLLBACK; THROW;` | [5](#5-transaction-acid-isolation) |
| Chống lost update | Ghi atomic `UPDATE ... SET Stock = Stock - 1 WHERE ... AND Stock > 0`, hoặc `ROWVERSION` | [6](#6-lock-deadlock-concurrency) |
| Dynamic SQL không bị injection | `sp_executesql` + tham số, `QUOTENAME` cho tên đối tượng | [16](#16-view-stored-procedure-function-trigger) |
| Xem plan | SSMS `Ctrl+M`, `SET STATISTICS IO ON` · PG `EXPLAIN ANALYZE` | [4](#4-index) |

---

## 1. Lưu trữ vật lý: page, extent, buffer pool

**Là gì** — RDBMS không ghi rải rác từng dòng mà quản lý dữ liệu theo khối **page**.

| Đơn vị | SQL Server | PostgreSQL |
|---|---|---|
| Page | **8 KB** | 8 KB (mặc định, đổi được lúc build) |
| Extent | **8 page liên tiếp = 64 KB** | Không có khái niệm extent |
| Bộ đệm trên RAM | Buffer pool | Shared buffers |

**Sơ đồ**

```mermaid
flowchart LR
    Q["Query"] --> BP{"Page có trong buffer pool?"}
    BP -->|"Có: logical read"| R["Xử lý trên RAM"]
    BP -->|"Không: physical read"| D["Đọc page 8 KB từ đĩa"] --> R
```

**Lưu ý**
- Engine nạp các page cần vào **buffer pool** trước khi xử lý; `SET STATISTICS IO ON` cho biết số logical / physical reads.
- Kiểu dữ liệu quá rộng (`NVARCHAR(MAX)` cho mọi cột, `BIGINT` khi `INT` đủ) → ít dòng trên một page → nhiều page phải đọc → nhiều I/O.
- Index cũng là các page tổ chức thành B-Tree (mục 4).

→ README [2.A](README.md#a-tổ-chức-lưu-trữ-vật-lý-data-pages--extents)

## 2. Constraints và quan hệ

### 2.1 Năm loại constraint

| Constraint | Đảm bảo | Ví dụ |
|---|---|---|
| `PRIMARY KEY` | Duy nhất + NOT NULL, 1 PK/bảng | `CONSTRAINT PK_Employees PRIMARY KEY (EmpId)` |
| `FOREIGN KEY` | Giá trị phải tồn tại ở bảng cha (hoặc NULL) | `FOREIGN KEY (DeptId) REFERENCES Departments(DeptId)` |
| `UNIQUE` | Không trùng | `CONSTRAINT UQ_Employees_Email UNIQUE (Email)` |
| `CHECK` | Biểu thức logic đúng | `CHECK (Salary > 0)` |
| `NOT NULL` / `DEFAULT` | Không rỗng / giá trị mặc định | `IsActive BIT NOT NULL DEFAULT 1` |

- SQL Server: PK mặc định tạo **clustered** unique index (nếu bảng chưa có clustered index). `UNIQUE` tạo non-clustered unique index.
- `UNIQUE` và NULL: SQL Server chỉ cho **1** NULL; PG cho nhiều NULL (PG 15+ có `NULLS NOT DISTINCT`). SQL Server muốn nhiều NULL → filtered unique index `WHERE Email IS NOT NULL`.
- **FK không tự tạo index** (cả SQL Server lẫn PG) → tự tạo index cho cột FK hay join/xóa cha.
- Đặt tên constraint rõ ràng (`PK_`, `FK_`, `UQ_`, `CK_`, `DF_`) để dễ `DROP`/đọc lỗi.

### 2.2 Hành vi ON DELETE / ON UPDATE

| Tùy chọn | Xóa dòng cha đang có con |
|---|---|
| `NO ACTION` (mặc định) | Báo lỗi, không xóa |
| `CASCADE` | Xóa luôn các dòng con |
| `SET NULL` | Cột FK ở con thành NULL (cột phải nullable) |
| `SET DEFAULT` | Cột FK ở con về giá trị default |

```sql
CONSTRAINT FK_Profiles_Employees FOREIGN KEY (EmpId)
    REFERENCES Employees(EmpId) ON DELETE CASCADE
```
SQL Server không cho nhiều đường cascade tới cùng một bảng (lỗi "may cause cycles or multiple cascade paths"). Dữ liệu nghiệp vụ quan trọng: ưu tiên `NO ACTION` + soft delete (`IsDeleted`). Xem [README 4.C](README.md#c-bẫy-xóa-dây-chuyền-không-kiểm-soát-cascade-delete).

### 2.3 Thiết kế quan hệ 1-1, 1-N, N-N

| Quan hệ | Cách làm | Ví dụ |
|---|---|---|
| 1-1 | FK ở bảng phụ + `UNIQUE` trên FK (thường FK chính là PK) | `Employees` – `EmployeeProfiles` |
| 1-N | FK đặt ở phía **nhiều** | `Departments` – `Employees` |
| N-N | Bảng trung gian (junction) chứa 2 FK, PK ghép từ 2 FK | `Employees` – `ProjectAssignments` – `Projects` |

```mermaid
erDiagram
    Employees ||--o| EmployeeProfiles : "1-1"
    Departments ||--o{ Employees : "1-N"
    Employees ||--o{ ProjectAssignments : "N-N"
    Projects ||--o{ ProjectAssignments : "N-N"
    ProjectAssignments {
        int EmployeeId PK, FK
        int ProjectId PK, FK
        nvarchar Role
    }
```
Ký hiệu crow's foot: `||` đúng 1, `o|` 0 hoặc 1, `o{` 0 hoặc nhiều, `|{` 1 hoặc nhiều.

→ README [2.B](README.md#b-5-ràng-buộc-toàn-vẹn-dữ-liệu-cốt-lõi-constraints), [2.C](README.md#c-thiết-kế-mối-quan-hệ-relational-modeling), [4.C](README.md#c-bẫy-xóa-dây-chuyền-không-kiểm-soát-cascade-delete)

## 3. Chuẩn hóa 1NF đến 3NF

**Là gì** — Chuẩn hóa = tách bảng để **mỗi sự thật chỉ lưu một chỗ**, tránh dị thường khi thêm/sửa/xóa (update anomaly). Mẹo nhớ: mọi cột phụ thuộc vào "the key (1NF), the whole key (2NF), and nothing but the key (3NF)".

### 3.1 Dữ liệu chưa chuẩn hóa

| OrderId | CustomerName | CustomerCity | Products |
|--------:|--------------|--------------|----------|
| 1 | Lan | Hà Nội | Bút x2, Vở x5 |
| 2 | Lan | Hà Nội | Bút x1 |

Vấn đề: cột `Products` chứa nhiều giá trị; tên/thành phố khách lặp lại → đổi thành phố phải sửa nhiều dòng.

### 3.2 1NF — giá trị nguyên tử

Mỗi ô một giá trị, không có nhóm lặp (`Phone1, Phone2, Phone3` cũng vi phạm 1NF). Mỗi dòng có khóa xác định.

| OrderId | ProductId | ProductName | Qty | CustomerId | CustomerName | CustomerCity |
|--------:|----------:|-------------|----:|-----------:|--------------|--------------|
| 1 | 10 | Bút | 2 | 7 | Lan | Hà Nội |
| 1 | 11 | Vở  | 5 | 7 | Lan | Hà Nội |
| 2 | 10 | Bút | 1 | 7 | Lan | Hà Nội |

PK = `(OrderId, ProductId)`.

### 3.3 2NF — không phụ thuộc một phần khóa

Đã 1NF + mọi cột không khóa phụ thuộc **toàn bộ** khóa ghép. Ở trên: `ProductName` chỉ phụ thuộc `ProductId`; `CustomerId, CustomerName, CustomerCity` chỉ phụ thuộc `OrderId` → tách:

- `Products(ProductId, ProductName)`
- `Orders(OrderId, CustomerId, CustomerName, CustomerCity)`
- `OrderItems(OrderId, ProductId, Qty)` — `Qty` phụ thuộc cả cặp khóa

### 3.4 3NF — không phụ thuộc bắc cầu

Đã 2NF + cột không khóa không phụ thuộc vào cột không khóa khác. Trong `Orders`: `OrderId → CustomerId → CustomerName, CustomerCity` (bắc cầu) → tách `Customers`.

| Bảng | Cột |
|---|---|
| Customers | CustomerId, Name, City |
| Orders | OrderId, CustomerId, OrderDate |
| Products | ProductId, Name, Price |
| OrderItems | OrderId, ProductId, Qty, UnitPrice |

```mermaid
erDiagram
    Customers ||--o{ Orders : "đặt"
    Orders ||--|{ OrderItems : "gồm"
    Products ||--o{ OrderItems : "xuất hiện trong"
    Customers {
        int CustomerId PK
        nvarchar Name
        nvarchar City
    }
    Orders {
        int OrderId PK
        int CustomerId FK
        datetime2 OrderDate
    }
    OrderItems {
        int OrderId PK, FK
        int ProductId PK, FK
        int Qty
        decimal UnitPrice
    }
    Products {
        int ProductId PK
        nvarchar Name
        decimal Price
    }
```
`OrderItems.UnitPrice` **không** vi phạm chuẩn: đó là giá **tại thời điểm mua** (một sự thật khác `Products.Price` hiện tại).

### 3.5 Denormalization

Cố ý lặp dữ liệu để đọc nhanh (tránh JOIN nặng, báo cáo, cột tổng `OrderTotal`). Đánh đổi: phải tự đồng bộ khi ghi. Chỉ làm khi đo được vấn đề hiệu năng đọc. OLTP thường 3NF; báo cáo/OLAP thường denormalize (star schema).

## 4. Index

Ví dụ dùng bảng mẫu `Employees` / `Departments` ở [mục 7](#7-dữ-liệu-mẫu-dùng-xuyên-suốt).

**Là gì** — Index = cấu trúc **B-Tree** sắp theo khóa, giúp tìm dòng mà không quét cả bảng. Đọc nhanh hơn, đổi lại ghi chậm hơn và tốn dung lượng. Dữ liệu lưu theo **page 8 KB** (SQL Server).

### 4.1 Clustered vs Non-clustered

```mermaid
flowchart TD
    subgraph CI["Clustered index theo EmpId"]
        R["Root: 1..3 / 4..5"] --> L1["Leaf page: dòng đầy đủ EmpId 1-3"]
        R --> L2["Leaf page: dòng đầy đủ EmpId 4-5"]
    end
    subgraph NCI["Non-clustered index theo Name"]
        NR["Root: A..C / D..E"] --> NL1["Leaf: An→1, Bình→2, Chi→3"]
        NR --> NL2["Leaf: Dũng→4, Em→5"]
    end
    NL1 -.->|"Key Lookup bằng EmpId"| L1
```

| | Clustered | Non-clustered |
|---|---|---|
| Leaf chứa | **Toàn bộ dòng** (chính là bảng) | Cột khóa index + row locator (khóa clustered) |
| Số lượng / bảng | Tối đa 1 | Nhiều (SQL Server tới 999) |
| Mặc định tạo bởi | `PRIMARY KEY` | `UNIQUE`, `CREATE INDEX` |
| Chọn khóa tốt | Hẹp, duy nhất, tăng dần, ít đổi (`INT IDENTITY`) | Cột hay lọc/join/sort |

- Khóa clustered là `GUID` ngẫu nhiên (`NEWID()`) → chèn vào giữa B-Tree → page split, phân mảnh. Dùng `INT/BIGINT IDENTITY` hoặc `NEWSEQUENTIALID()` / GUID v7.
- **PG:** không có clustered index thật; bảng là heap, mọi index đều "secondary" (`CLUSTER` chỉ sắp một lần).

**Cú pháp**
```sql
CREATE [UNIQUE] [CLUSTERED | NONCLUSTERED] INDEX IX_Table_Cols
ON Table (Col1 [ASC|DESC], Col2)
[INCLUDE (Col3, Col4)]
[WHERE <filter>];

DROP INDEX IX_Table_Cols ON Table;
```

### 4.2 Seek, Scan, Key Lookup

| Toán tử trong execution plan | Nghĩa | Tốt/xấu |
|---|---|---|
| Index Seek | Đi thẳng xuống B-Tree tới khoảng cần | Tốt cho truy vấn chọn lọc |
| Index Scan / Table Scan | Đọc toàn bộ index/bảng | Xấu nếu chỉ cần ít dòng |
| Key Lookup | Seek ở NCI rồi quay về clustered lấy cột thiếu (từng dòng) | Tốn khi nhiều dòng |

Xem plan: SSMS `Ctrl+M` (actual plan), `SET STATISTICS IO ON` (số logical reads). **PG:** `EXPLAIN ANALYZE`.

### 4.3 Covering index (INCLUDE)

Index chứa **đủ mọi cột** query cần → không cần Key Lookup.
```sql
-- Query: SELECT Name, Salary FROM Employees WHERE DeptId = 1;
CREATE NONCLUSTERED INDEX IX_Employees_DeptId
ON Employees (DeptId)
INCLUDE (Name, Salary);
```
| | Key column | `INCLUDE` column |
|---|---|---|
| Nằm ở | Mọi tầng B-Tree, được sắp xếp | Chỉ ở leaf |
| Dùng cho | `WHERE`, `JOIN`, `ORDER BY` | Chỉ để trả về ở `SELECT` |

**PG 11+:** cũng có `INCLUDE`.

### 4.4 Composite index và quy tắc left-most prefix

Index `(LastName, FirstName)` sắp theo `LastName` trước, trong cùng `LastName` mới sắp `FirstName` (như danh bạ).

| Điều kiện | Seek được? |
|---|---|
| `WHERE LastName = 'Nguyễn'` | Có |
| `WHERE LastName = 'Nguyễn' AND FirstName = 'An'` | Có |
| `WHERE FirstName = 'An'` | **Không** (thường scan) |
| `WHERE LastName LIKE 'Ng%' AND FirstName = 'An'` | Seek theo `LastName`, `FirstName` chỉ lọc thêm |

Thứ tự cột: cột lọc bằng (`=`) đặt trước, cột lọc khoảng (`>`, `BETWEEN`) / sort đặt sau.

### 4.5 Filtered / unique index

```sql
CREATE UNIQUE NONCLUSTERED INDEX UX_Employees_Email
ON Employees (Email) WHERE Email IS NOT NULL;      -- unique nhưng cho nhiều NULL

CREATE NONCLUSTERED INDEX IX_Orders_Pending
ON Orders (CreatedAt) WHERE Status = 'Pending';    -- index nhỏ cho tập hay truy vấn
```
**PG:** gọi là partial index, cú pháp `CREATE INDEX ... WHERE ...` giống vậy.

### 4.6 SARGable

SARGable (Search ARGument able) = điều kiện viết sao cho engine **seek** được trên index. Quy tắc: **không bọc cột trong hàm/phép tính**, đưa phép tính sang phía hằng số.

| Không SARGable (scan) | SARGable (seek) |
|---|---|
| `WHERE YEAR(CreatedAt) = 2026` | `WHERE CreatedAt >= '2026-01-01' AND CreatedAt < '2027-01-01'` |
| `WHERE Salary * 1.1 > 2000` | `WHERE Salary > 2000 / 1.1` |
| `WHERE LEFT(Name, 2) = 'Ng'` | `WHERE Name LIKE 'Ng%'` |
| `WHERE Name LIKE '%An'` | Không seek được — cần full-text / cột đảo ngược |
| `WHERE ISNULL(DeptId, 0) = 1` | `WHERE DeptId = 1` |
| `WHERE Phone = 0987` (cột `VARCHAR`, so với số) | `WHERE Phone = '0987'` — tránh implicit conversion |

### 4.7 Khi nào tạo index

- Nên: cột trong `WHERE`, `JOIN` (đặc biệt FK), `ORDER BY`/`GROUP BY` thường xuyên; độ chọn lọc cao (nhiều giá trị khác nhau).
- Không nên: bảng rất nhỏ; cột ít giá trị khác nhau (`IsActive`, `Gender`) trừ khi filtered; bảng ghi nhiều đọc ít; index trùng lặp (`(A)` thừa khi đã có `(A, B)`).
- Mỗi index làm chậm `INSERT/UPDATE/DELETE` → xem [README 4.A](README.md#a-bẫy-lạm-dụng-index-over-indexing).

→ README [2.D](README.md#d-cơ-chế-indexing-clustered-vs-non-clustered-index), [4.A](README.md#a-bẫy-lạm-dụng-index-over-indexing), [4.B](README.md#b-bẫy-quên-tạo-index-trên-cột-foreign-key), [5.A](README.md#a-indexing--query-performance)

## 5. Transaction, ACID, isolation

Ví dụ dùng bảng mẫu `Employees` / `Departments` ở [mục 7](#7-dữ-liệu-mẫu-dùng-xuyên-suốt).

### 5.1 ACID

| Tính chất | Ý nghĩa | Cơ chế |
|---|---|---|
| **A**tomicity | Tất cả thành công hoặc không gì cả | `ROLLBACK`, transaction log |
| **C**onsistency | Từ trạng thái hợp lệ sang trạng thái hợp lệ | Constraints, logic |
| **I**solation | Transaction đồng thời không thấy "dở dang" của nhau | Lock / row versioning (MVCC) |
| **D**urability | Đã `COMMIT` thì không mất kể cả khi sập | Write-Ahead Log ghi đĩa trước |

### 5.2 Cú pháp transaction

```sql
SET XACT_ABORT ON;              -- lỗi runtime bất kỳ → rollback cả transaction
BEGIN TRY
    BEGIN TRANSACTION;

    UPDATE Accounts SET Balance = Balance - 500 WHERE AccountId = 1;
    UPDATE Accounts SET Balance = Balance + 500 WHERE AccountId = 2;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;   -- transaction có thể đã bị rollback sẵn
    THROW;                                      -- ném lại lỗi cho ứng dụng
END CATCH;
```
- Không có `XACT_ABORT ON`, một số lỗi (vd. vi phạm constraint) chỉ hủy **câu lệnh đó**, transaction vẫn chạy tiếp → dữ liệu nửa vời.
- `SAVE TRANSACTION sp1;` / `ROLLBACK TRANSACTION sp1;` — rollback một phần.
- **PG:** `BEGIN; ... COMMIT;` — lỗi bất kỳ làm transaction "aborted", mọi lệnh sau bị từ chối tới khi `ROLLBACK`.

```mermaid
stateDiagram-v2
    [*] --> Active : BEGIN TRAN
    Active --> Committed : COMMIT
    Active --> RolledBack : ROLLBACK hoặc lỗi
    Committed --> [*]
    RolledBack --> [*]
```

### 5.3 Các hiện tượng khi chạy đồng thời

| Hiện tượng | Mô tả | Ví dụ |
|---|---|---|
| Dirty read | Đọc dữ liệu T2 **chưa commit** (T2 rollback → đọc phải dữ liệu "ma") | T2 sửa lương = 9999, T1 đọc 9999, T2 rollback |
| Non-repeatable read | Đọc **cùng dòng** 2 lần ra giá trị khác (T2 sửa + commit ở giữa) | T1 đọc 1500, T2 sửa 1600, T1 đọc lại 1600 |
| Phantom read | Chạy **cùng điều kiện** 2 lần ra số dòng khác (T2 thêm/xóa dòng) | `COUNT(*) WHERE DeptId=1` lần 1 = 3, lần 2 = 4 |
| Lost update | Hai T cùng đọc rồi ghi, T sau đè mất thay đổi của T trước | Cả hai đọc tồn kho 10, cùng ghi 9 → mất 1 lượt trừ |

### 5.4 Isolation levels

| Mức (SQL Server) | Dirty read | Non-repeatable | Phantom | Cơ chế |
|---|:---:|:---:|:---:|---|
| `READ UNCOMMITTED` (= `NOLOCK`) | Có | Có | Có | Không lấy shared lock |
| `READ COMMITTED` **(mặc định)** | Không | Có | Có | Shared lock nhả ngay sau khi đọc |
| `REPEATABLE READ` | Không | Không | Có | Giữ shared lock tới hết transaction |
| `SNAPSHOT` | Không | Không | Không | Row versioning, đọc bản chụp đầu transaction; ghi trùng → lỗi update conflict |
| `SERIALIZABLE` | Không | Không | Không | Range lock (khóa cả khoảng khóa) |

```sql
SET TRANSACTION ISOLATION LEVEL REPEATABLE READ;
BEGIN TRAN;
    SELECT Salary FROM Employees WHERE EmpId = 2;
    -- ...
COMMIT;
```
- `READ_COMMITTED_SNAPSHOT ON` (RCSI): Read Committed dùng row versioning → reader không chặn writer. Azure SQL bật mặc định.
- Mức càng cao → càng ít hiện tượng, nhưng càng nhiều blocking/deadlock, concurrency thấp.
- **PG:** dùng MVCC, mặc định `READ COMMITTED`; `READ UNCOMMITTED` hoạt động như `READ COMMITTED`; `REPEATABLE READ` của PG là snapshot nên **chặn cả phantom**; `SERIALIZABLE` có thể báo lỗi serialization failure → ứng dụng phải retry.

→ README [2.E](README.md#e-giao-dịch-dữ-liệu-transactions--đặc-tính-acid), [5.B](README.md#b-transactions--isolation-levels)

## 6. Lock, deadlock, concurrency

Ví dụ dùng bảng mẫu `Employees` / `Departments` ở [mục 7](#7-dữ-liệu-mẫu-dùng-xuyên-suốt).

### 6.1 Các loại lock (SQL Server)

| Lock | Lấy khi | Tương thích với S | Tương thích với X |
|---|---|:---:|:---:|
| Shared (S) | Đọc | Có | Không |
| Update (U) | Đọc để chuẩn bị sửa (`UPDLOCK`) | Có | Không |
| Exclusive (X) | Ghi (`INSERT/UPDATE/DELETE`) | Không | Không |
| Intent (IS, IX) | Đặt ở cấp table/page báo hiệu có lock ở cấp dưới | — | — |

Độ hạt: row → page → table. Quá nhiều row lock (~5000) trên một đối tượng → **lock escalation** lên table lock.

```sql
-- Đọc rồi sửa an toàn (chống lost update) — pessimistic
BEGIN TRAN;
SELECT Stock FROM Products WITH (UPDLOCK, ROWLOCK) WHERE ProductId = 10;
UPDATE Products SET Stock = Stock - 1 WHERE ProductId = 10;
COMMIT;
```
**PG:** `SELECT ... FOR UPDATE`. Cách gọn nhất là ghi atomic một câu: `UPDATE Products SET Stock = Stock - 1 WHERE ProductId = 10 AND Stock > 0;`

### 6.2 Deadlock

Hai transaction giữ lock mà bên kia cần và chờ nhau vô hạn. Engine phát hiện, chọn một **victim** để rollback (SQL Server lỗi **1205**, PG `40P01`) → ứng dụng nên retry.

```mermaid
sequenceDiagram
    participant T1 as Transaction 1
    participant A as Dòng A
    participant B as Dòng B
    participant T2 as Transaction 2
    T1->>A: UPDATE A - giữ X lock
    T2->>B: UPDATE B - giữ X lock
    T1->>B: UPDATE B - chờ T2
    T2->>A: UPDATE A - chờ T1
    Note over T1,T2: Chờ vòng tròn = deadlock
    A-->>T2: Engine chọn T2 làm victim, rollback
    B-->>T1: T1 lấy được lock, chạy tiếp
```
Phòng tránh:
- Truy cập các bảng/dòng **theo cùng thứ tự** trong mọi transaction.
- Transaction **ngắn**, không chờ người dùng/gọi API bên trong transaction.
- Index tốt để lock ít dòng hơn; cân nhắc RCSI/SNAPSHOT để reader không chặn writer.
- Retry khi gặp lỗi deadlock.

Blocking ≠ deadlock: blocking là chờ bình thường và sẽ hết; deadlock là chờ vòng tròn không bao giờ hết.

### 6.3 Optimistic vs Pessimistic concurrency

| | Pessimistic | Optimistic |
|---|---|---|
| Ý tưởng | Khóa trước, sửa sau | Không khóa; khi ghi kiểm tra version |
| Cách làm | `UPDLOCK`, `FOR UPDATE` | Cột `ROWVERSION` / version, `WHERE Version = @old` |
| Khi xung đột | Bên sau phải chờ | Bên sau nhận lỗi, reload và thử lại |
| Hợp với | Xung đột thường xuyên, giao dịch ngắn | Xung đột hiếm, web app (EF Core hỗ trợ qua concurrency token, phải cấu hình) |

```sql
UPDATE Employees
SET Salary = @NewSalary
WHERE EmpId = @Id AND RowVer = @OriginalRowVer;   -- RowVer ROWVERSION

IF @@ROWCOUNT = 0
    THROW 50002, N'Dữ liệu đã bị người khác thay đổi.', 1;
```

---

## 7. Dữ liệu mẫu dùng xuyên suốt

Mọi ví dụ bên dưới chạy trên 2 bảng này (trừ khi ghi khác). `Dũng` không thuộc phòng nào, phòng `Sales` không có ai — cố ý để thấy rõ khác biệt giữa các loại JOIN.

**Departments**

| DeptId | Name  |
|-------:|-------|
| 1      | IT    |
| 2      | HR    |
| 3      | Sales |

**Employees**

| EmpId | Name | DeptId | Salary | ManagerId |
|------:|------|-------:|-------:|----------:|
| 1     | An   | 1      | 2000   | NULL      |
| 2     | Bình | 1      | 1500   | 1         |
| 3     | Chi  | 2      | 1200   | 1         |
| 4     | Dũng | NULL   | 1000   | 2         |
| 5     | Em   | 1      | 1500   | 1         |

```mermaid
erDiagram
    Departments ||--o{ Employees : "có"
    Employees |o--o{ Employees : "quản lý"
    Departments {
        int DeptId PK
        nvarchar Name
    }
    Employees {
        int EmpId PK
        nvarchar Name
        int DeptId FK
        int Salary
        int ManagerId FK
    }
```

## 8. DDL và kiểu dữ liệu

**Là gì** — DDL (Data Definition Language) = định nghĩa cấu trúc: `CREATE`, `ALTER`, `DROP`, `TRUNCATE`.

### 8.1 Kiểu dữ liệu hay dùng

| Nhu cầu | SQL Server | PostgreSQL | Ghi chú |
|---|---|---|---|
| Số nguyên | `INT`, `BIGINT` | `integer`, `bigint` | |
| Tiền, số chính xác | `DECIMAL(18,2)` | `numeric(18,2)` | Không dùng `FLOAT` cho tiền |
| Chuỗi Unicode | `NVARCHAR(n)` | `varchar(n)`, `text` | SQL Server: `VARCHAR` không chắc giữ được tiếng Việt |
| Ngày giờ | `DATETIME2`, `DATETIMEOFFSET` | `timestamp`, `timestamptz` | Lưu UTC |
| Ngày | `DATE` | `date` | |
| Bool | `BIT` | `boolean` | |
| GUID | `UNIQUEIDENTIFIER` | `uuid` | |
| Tự tăng | `INT IDENTITY(1,1)` | `INT GENERATED ALWAYS AS IDENTITY` | PG cũ: `SERIAL` |
| Version cho concurrency | `ROWVERSION` | cột hệ thống `xmin` | |

### 8.2 CREATE TABLE

**Cú pháp**
```sql
CREATE TABLE TableName (
    Column1 DataType [NOT NULL | NULL] [DEFAULT value],
    ...,
    CONSTRAINT PK_Name PRIMARY KEY (Column1),
    CONSTRAINT FK_Name FOREIGN KEY (ColX) REFERENCES Other(Id)
);
```
**Ví dụ**
```sql
CREATE TABLE Departments (
    DeptId INT IDENTITY(1,1) NOT NULL,
    Name NVARCHAR(100) NOT NULL,
    CONSTRAINT PK_Departments PRIMARY KEY (DeptId),
    CONSTRAINT UQ_Departments_Name UNIQUE (Name)
);

CREATE TABLE Employees (
    EmpId INT IDENTITY(1,1) NOT NULL,
    Name NVARCHAR(100) NOT NULL,
    DeptId INT NULL,
    Salary INT NOT NULL CONSTRAINT CK_Employees_Salary CHECK (Salary > 0),
    ManagerId INT NULL,
    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Employees_CreatedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_Employees PRIMARY KEY (EmpId),
    CONSTRAINT FK_Employees_Departments FOREIGN KEY (DeptId) REFERENCES Departments(DeptId),
    CONSTRAINT FK_Employees_Manager FOREIGN KEY (ManagerId) REFERENCES Employees(EmpId)
);
```

### 8.3 ALTER TABLE

```sql
ALTER TABLE Employees ADD Phone VARCHAR(20) NULL;                 -- thêm cột
ALTER TABLE Employees ADD Status INT NOT NULL
    CONSTRAINT DF_Employees_Status DEFAULT 1;                     -- NOT NULL trên bảng có dữ liệu: phải có DEFAULT
ALTER TABLE Employees ALTER COLUMN Phone VARCHAR(30) NULL;        -- đổi kiểu
ALTER TABLE Employees DROP CONSTRAINT DF_Employees_Status;        -- phải drop default trước
ALTER TABLE Employees DROP COLUMN Status;                         -- xóa cột
ALTER TABLE Employees ADD CONSTRAINT CK_Employees_Phone CHECK (LEN(Phone) >= 9);
EXEC sp_rename 'Employees.Phone', 'PhoneNumber', 'COLUMN';        -- đổi tên cột
```
**PG:** `ALTER TABLE ... ALTER COLUMN Phone TYPE varchar(30)`, `ALTER TABLE ... RENAME COLUMN Phone TO PhoneNumber`.

### 8.4 DROP vs TRUNCATE vs DELETE

| Lệnh | Xóa gì | `WHERE` | Trigger | Reset `IDENTITY` | Ghi chú |
|---|---|---|---|---|---|
| `DELETE FROM T WHERE ...` | Dòng | Có | Có | Không | Log từng dòng, chậm với bảng lớn |
| `TRUNCATE TABLE T` | Toàn bộ dòng | Không | Không | Có | Nhanh (dealloc page), bị chặn nếu bảng bị FK tham chiếu |
| `DROP TABLE T` | Cả bảng + cấu trúc | Không | Không | — | Mất cả index, constraint |

Cả ba đều rollback được nếu nằm trong transaction (SQL Server và PG).

## 9. DML thêm sửa xóa

### 9.1 INSERT

**Cú pháp**
```sql
INSERT INTO Table (Col1, Col2) VALUES (v1, v2), (v3, v4);   -- nhiều dòng một lệnh
INSERT INTO Table (Col1, Col2) SELECT a, b FROM Other WHERE ...;
```
**Ví dụ** — lấy lại Id vừa sinh:
```sql
INSERT INTO Departments (Name)
OUTPUT inserted.DeptId, inserted.Name
VALUES (N'Finance');
```
| DeptId | Name    |
|-------:|---------|
| 4      | Finance |

- Một dòng: `SELECT SCOPE_IDENTITY()` cũng được. Tránh `@@IDENTITY` (bị ảnh hưởng bởi trigger).
- **PG:** `INSERT ... RETURNING DeptId, Name;`

### 9.2 UPDATE

**Cú pháp**
```sql
UPDATE Table SET Col1 = v1, Col2 = v2 WHERE <điều kiện>;
```
**Ví dụ** — tăng 10% lương phòng IT (UPDATE có JOIN, cú pháp T-SQL):
```sql
UPDATE e
SET e.Salary = e.Salary * 1.1
FROM Employees e
JOIN Departments d ON d.DeptId = e.DeptId
WHERE d.Name = 'IT';
```
| EmpId | Name | Salary trước | Salary sau |
|------:|------|------:|------:|
| 1 | An   | 2000 | 2200 |
| 2 | Bình | 1500 | 1650 |
| 5 | Em   | 1500 | 1650 |

**PG:** `UPDATE Employees e SET Salary = e.Salary * 1.1 FROM Departments d WHERE d.DeptId = e.DeptId AND d.Name = 'IT';`

### 9.3 DELETE

```sql
DELETE FROM Employees WHERE DeptId IS NULL;          -- xóa Dũng

DELETE e                                             -- DELETE có JOIN (T-SQL)
FROM Employees e
JOIN Departments d ON d.DeptId = e.DeptId
WHERE d.Name = 'HR';
```
Mẹo an toàn: viết `SELECT` với cùng `WHERE` trước, kiểm tra số dòng, rồi mới đổi thành `DELETE`/`UPDATE` (và chạy trong `BEGIN TRAN` để có thể `ROLLBACK`).

### 9.4 Upsert

```sql
-- SQL Server: MERGE
MERGE Departments AS t
USING (VALUES (N'IT'), (N'Marketing')) AS s(Name)
    ON t.Name = s.Name
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Name) VALUES (s.Name);
```
```sql
-- PostgreSQL: ON CONFLICT (cần UNIQUE trên Name)
INSERT INTO Departments (Name) VALUES ('IT'), ('Marketing')
ON CONFLICT (Name) DO NOTHING;      -- hoặc DO UPDATE SET ... = EXCLUDED....
```
Kết quả: chỉ thêm `Marketing`, `IT` đã có thì bỏ qua. `MERGE` dưới tải đồng thời cần `WITH (HOLDLOCK)` để tránh race tạo trùng.

## 10. SELECT cơ bản

### 10.1 Thứ tự viết và thứ tự thực thi logic

**Cú pháp (thứ tự viết)**
```sql
SELECT [DISTINCT] [TOP (n)] cột, biểu_thức AS alias
FROM bảng
[JOIN bảng2 ON ...]
[WHERE điều_kiện_dòng]
[GROUP BY cột]
[HAVING điều_kiện_nhóm]
[ORDER BY cột [ASC|DESC]]
[OFFSET n ROWS FETCH NEXT m ROWS ONLY];
```

Engine xử lý **logic** theo thứ tự khác (optimizer có thể đổi cách chạy vật lý, nhưng kết quả phải như thứ tự này):

```mermaid
flowchart LR
    A["1 FROM / JOIN"] --> B["2 WHERE"] --> C["3 GROUP BY"] --> D["4 HAVING"] --> E["5 SELECT"] --> F["6 DISTINCT"] --> G["7 ORDER BY"] --> H["8 TOP / OFFSET"]
```

Hệ quả:
- Alias đặt ở `SELECT` **không** dùng được trong `WHERE`/`GROUP BY`/`HAVING` (chưa tồn tại), **dùng được** trong `ORDER BY`.
- `WHERE` không dùng được hàm tổng hợp (`COUNT`, `SUM`) — vì chưa group. Dùng `HAVING`.
- Window function chỉ dùng được ở `SELECT` và `ORDER BY`.

### 10.2 WHERE và toán tử

| Toán tử | Ví dụ | Ghi chú |
|---|---|---|
| So sánh | `Salary >= 1500`, `Name <> 'An'` | `<>` chuẩn, `!=` cũng chạy |
| `AND` / `OR` / `NOT` | `DeptId = 1 AND Salary > 1500` | `AND` ưu tiên hơn `OR`, nên dùng ngoặc |
| `BETWEEN` | `Salary BETWEEN 1200 AND 1500` | **Bao gồm** hai đầu |
| `IN` | `DeptId IN (1, 2)` | Cẩn thận `NOT IN` + `NULL` (mục 13.3) |
| `LIKE` | `Name LIKE 'D%'` | `%` = 0..n ký tự, `_` = đúng 1 ký tự |
| `IS NULL` | `DeptId IS NULL` | Không dùng `= NULL` |
| `EXISTS` | `EXISTS (SELECT 1 ...)` | Xem mục 13 |

**Ví dụ**
```sql
SELECT Name FROM Employees
WHERE Name LIKE 'D%' OR Salary BETWEEN 1200 AND 1500;
```
| Name |
|------|
| Bình |
| Chi  |
| Dũng |
| Em   |

Collation mặc định của SQL Server thường **không phân biệt hoa thường** (`'an' = 'An'` là true); PG phân biệt (dùng `ILIKE` hoặc `lower()`).

### 10.3 ORDER BY, DISTINCT, TOP, phân trang

**Cú pháp**
```sql
SELECT TOP (n) ... ORDER BY ...;                                    -- n dòng đầu
SELECT ... ORDER BY ... OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY; -- phân trang
```
**Ví dụ** — trang 2, mỗi trang 2 dòng, lương giảm dần:
```sql
SELECT Name, Salary
FROM Employees
ORDER BY Salary DESC, EmpId          -- thêm cột duy nhất để thứ tự ổn định
OFFSET 2 ROWS FETCH NEXT 2 ROWS ONLY;
```
| Name | Salary |
|------|-------:|
| Em   | 1500   |
| Chi  | 1200   |

- `OFFSET/FETCH` bắt buộc có `ORDER BY`. Không `ORDER BY` thì thứ tự dòng **không được đảm bảo**.
- Thiếu cột phân định (tie-breaker) → dòng có thể lặp/mất giữa các trang.
- `OFFSET` lớn chậm (vẫn phải đọc qua các dòng bị bỏ) → bảng lớn dùng keyset pagination: `WHERE (Salary, EmpId) < (@lastSalary, @lastId)` (PG hỗ trợ so sánh tuple; T-SQL phải viết `Salary < @s OR (Salary = @s AND EmpId > @id)` tùy chiều sắp xếp).
- `NULL` khi `ORDER BY ASC`: SQL Server xếp **đầu**, PG xếp **cuối** (PG có `NULLS FIRST/LAST`).
- **PG:** `LIMIT 2 OFFSET 2` thay cho `TOP`/`OFFSET FETCH` (PG cũng hỗ trợ `OFFSET ... FETCH`).

`SELECT DISTINCT Salary FROM Employees ORDER BY Salary;` → `1000, 1200, 1500, 2000` (bỏ trùng 1500).

## 11. JOIN

Ký hiệu trong sơ đồ: xanh = dòng có trong kết quả, xám nét đứt = bị loại, cam = có trong kết quả nhưng phía kia điền `NULL`. Mũi tên = cặp dòng khớp điều kiện `ON e.DeptId = d.DeptId`.

### 11.1 INNER JOIN

Chỉ giữ cặp dòng **khớp ở cả hai bảng**.

**Cú pháp**
```sql
SELECT ... FROM A INNER JOIN B ON A.key = B.key;   -- INNER có thể bỏ: JOIN
```
**Ví dụ**
```sql
SELECT e.Name, d.Name AS Dept
FROM Employees e
INNER JOIN Departments d ON d.DeptId = e.DeptId;
```
| Name | Dept |
|------|------|
| An   | IT   |
| Bình | IT   |
| Chi  | HR   |
| Em   | IT   |

```mermaid
flowchart LR
    subgraph E["Employees"]
        e1["An · 1"]
        e2["Bình · 1"]
        e3["Chi · 2"]
        e4["Dũng · NULL"]
        e5["Em · 1"]
    end
    subgraph D["Departments"]
        d1["1 IT"]
        d2["2 HR"]
        d3["3 Sales"]
    end
    e1 --> d1
    e2 --> d1
    e5 --> d1
    e3 --> d2
    classDef keep fill:#c8e6c9,stroke:#2e7d32,color:#000
    classDef drop fill:#eeeeee,stroke:#9e9e9e,color:#666,stroke-dasharray: 4 4
    class e1,e2,e3,e5,d1,d2 keep
    class e4,d3 drop
```
Dũng (`DeptId NULL`) và Sales (không ai) bị loại.

### 11.2 LEFT JOIN

Giữ **mọi dòng bảng trái**; không khớp → cột bảng phải là `NULL`.

**Cú pháp**
```sql
SELECT ... FROM A LEFT [OUTER] JOIN B ON A.key = B.key;
```
**Ví dụ**
```sql
SELECT e.Name, d.Name AS Dept
FROM Employees e
LEFT JOIN Departments d ON d.DeptId = e.DeptId;
```
| Name | Dept |
|------|------|
| An   | IT   |
| Bình | IT   |
| Chi  | HR   |
| Dũng | NULL |
| Em   | IT   |

```mermaid
flowchart LR
    subgraph E["Employees - bảng trái"]
        e1["An · 1"]
        e2["Bình · 1"]
        e3["Chi · 2"]
        e4["Dũng · NULL"]
        e5["Em · 1"]
    end
    subgraph D["Departments - bảng phải"]
        d1["1 IT"]
        d2["2 HR"]
        d3["3 Sales"]
    end
    e1 --> d1
    e2 --> d1
    e5 --> d1
    e3 --> d2
    e4 -.-> n1["NULL"]
    classDef keep fill:#c8e6c9,stroke:#2e7d32,color:#000
    classDef nul fill:#ffe0b2,stroke:#ef6c00,color:#000
    classDef drop fill:#eeeeee,stroke:#9e9e9e,color:#666,stroke-dasharray: 4 4
    class e1,e2,e3,e5,d1,d2 keep
    class e4,n1 nul
    class d3 drop
```

### 11.3 RIGHT JOIN

Ngược với LEFT: giữ **mọi dòng bảng phải**. Thực tế hay viết lại thành LEFT JOIN (đổi chỗ bảng) cho dễ đọc.

```sql
SELECT e.Name, d.Name AS Dept
FROM Employees e
RIGHT JOIN Departments d ON d.DeptId = e.DeptId;
```
| Name | Dept  |
|------|-------|
| An   | IT    |
| Bình | IT    |
| Em   | IT    |
| Chi  | HR    |
| NULL | Sales |

Dũng bị loại (không khớp phòng nào), Sales được giữ với `Name = NULL`.

### 11.4 FULL OUTER JOIN

Giữ **mọi dòng của cả hai bảng**, phía không khớp điền `NULL`.

```sql
SELECT e.Name, d.Name AS Dept
FROM Employees e
FULL OUTER JOIN Departments d ON d.DeptId = e.DeptId;
```
| Name | Dept  |
|------|-------|
| An   | IT    |
| Bình | IT    |
| Chi  | HR    |
| Dũng | NULL  |
| Em   | IT    |
| NULL | Sales |

```mermaid
flowchart LR
    subgraph E["Employees"]
        e1["An · 1"]
        e2["Bình · 1"]
        e3["Chi · 2"]
        e4["Dũng · NULL"]
        e5["Em · 1"]
    end
    subgraph D["Departments"]
        d1["1 IT"]
        d2["2 HR"]
        d3["3 Sales"]
    end
    e1 --> d1
    e2 --> d1
    e5 --> d1
    e3 --> d2
    e4 -.-> n1["NULL"]
    n2["NULL"] -.-> d3
    classDef keep fill:#c8e6c9,stroke:#2e7d32,color:#000
    classDef nul fill:#ffe0b2,stroke:#ef6c00,color:#000
    class e1,e2,e3,e5,d1,d2 keep
    class e4,d3,n1,n2 nul
```
Dùng khi đối soát hai nguồn dữ liệu (dòng nào chỉ có ở bên A, dòng nào chỉ có ở bên B).

### 11.5 Anti join — tìm dòng không có cặp

**Ví dụ** — phòng ban chưa có nhân viên:
```sql
SELECT d.Name
FROM Departments d
LEFT JOIN Employees e ON e.DeptId = d.DeptId
WHERE e.EmpId IS NULL;          -- lọc trên cột NOT NULL của bảng phải (PK)
```
| Name  |
|-------|
| Sales |

Cách tương đương, thường rõ nghĩa hơn: `WHERE NOT EXISTS (SELECT 1 FROM Employees e WHERE e.DeptId = d.DeptId)`.

### 11.6 Điều kiện ở ON hay WHERE với LEFT JOIN

| Viết | Ý nghĩa |
|---|---|
| `LEFT JOIN e ON ... AND e.Salary >= 1500` | Lọc bảng phải **trước khi** ghép, vẫn giữ mọi dòng trái |
| `LEFT JOIN e ON ... WHERE e.Salary >= 1500` | Lọc **sau khi** ghép → dòng `NULL` bị loại → thành INNER JOIN |

```sql
SELECT d.Name AS Dept, e.Name
FROM Departments d
LEFT JOIN Employees e ON e.DeptId = d.DeptId AND e.Salary >= 1500;
```
| Dept  | Name |
|-------|------|
| IT    | An   |
| IT    | Bình |
| IT    | Em   |
| HR    | NULL |
| Sales | NULL |

Đổi `AND e.Salary >= 1500` sang `WHERE` → chỉ còn 3 dòng IT (mất HR, Sales).

### 11.7 SELF JOIN

Join bảng với chính nó (cần alias khác nhau). Hay dùng cho quan hệ cha–con trong cùng bảng.

**Ví dụ** — nhân viên và quản lý:
```sql
SELECT e.Name, m.Name AS Manager
FROM Employees e
LEFT JOIN Employees m ON m.EmpId = e.ManagerId;
```
| Name | Manager |
|------|---------|
| An   | NULL    |
| Bình | An      |
| Chi  | An      |
| Dũng | Bình    |
| Em   | An      |

### 11.8 CROSS JOIN

Tích Descartes: mọi dòng A × mọi dòng B (m × n dòng). Dùng sinh tổ hợp (size × màu, ngày × phòng).

```sql
SELECT s.Size, c.Color
FROM (VALUES ('S'), ('M')) AS s(Size)
CROSS JOIN (VALUES (N'Đỏ'), (N'Xanh')) AS c(Color);
```
| Size | Color |
|------|-------|
| S    | Đỏ    |
| S    | Xanh  |
| M    | Đỏ    |
| M    | Xanh  |

### 11.9 CROSS APPLY / OUTER APPLY (T-SQL)

Join với một subquery **được phép tham chiếu dòng hiện tại bên trái** (correlated). `CROSS APPLY` ~ inner, `OUTER APPLY` ~ left. **PG:** `JOIN LATERAL` / `LEFT JOIN LATERAL ... ON true`.

```sql
-- Người lương cao nhất mỗi phòng
SELECT d.Name AS Dept, t.Name, t.Salary
FROM Departments d
OUTER APPLY (
    SELECT TOP (1) e.Name, e.Salary
    FROM Employees e
    WHERE e.DeptId = d.DeptId
    ORDER BY e.Salary DESC
) t;
```
| Dept  | Name | Salary |
|-------|------|-------:|
| IT    | An   | 2000   |
| HR    | Chi  | 1200   |
| Sales | NULL | NULL   |

### 11.10 Tóm tắt

| JOIN | Dòng trái không khớp | Dòng phải không khớp | Số dòng với dữ liệu mẫu |
|---|---|---|---:|
| `INNER` | Loại | Loại | 4 |
| `LEFT` | Giữ (phải = NULL) | Loại | 5 |
| `RIGHT` | Loại | Giữ (trái = NULL) | 5 |
| `FULL` | Giữ | Giữ | 6 |
| `CROSS` | — (không có ON) | — | 5 × 3 = 15 |

Một dòng trái khớp nhiều dòng phải → dòng trái **bị nhân bản** (IT xuất hiện 3 lần). Cẩn thận khi `SUM` sau JOIN 1-N.

## 12. GROUP BY và hàm tổng hợp

### 12.1 Hàm tổng hợp

| Hàm | Ý nghĩa | NULL |
|---|---|---|
| `COUNT(*)` | Đếm dòng | Đếm cả dòng có NULL |
| `COUNT(col)` | Đếm giá trị khác NULL | Bỏ qua NULL |
| `COUNT(DISTINCT col)` | Đếm giá trị khác nhau | Bỏ qua NULL |
| `SUM`, `AVG`, `MIN`, `MAX` | Tổng, trung bình, nhỏ nhất, lớn nhất | Bỏ qua NULL |
| `STRING_AGG(col, ', ')` | Nối chuỗi | Bỏ qua NULL |

```sql
SELECT COUNT(*) AS AllRows, COUNT(DeptId) AS WithDept, COUNT(DISTINCT DeptId) AS Depts
FROM Employees;
```
| AllRows | WithDept | Depts |
|--------:|---------:|------:|
| 5       | 4        | 2     |

### 12.2 GROUP BY

Gom các dòng cùng giá trị thành 1 nhóm; mỗi nhóm ra **1 dòng**. Cột trong `SELECT` phải nằm trong `GROUP BY` hoặc nằm trong hàm tổng hợp.

**Cú pháp**
```sql
SELECT col, AGG(x) FROM T [WHERE ...] GROUP BY col [HAVING AGG(x) ...];
```
**Ví dụ**
```sql
SELECT DeptId, COUNT(*) AS Cnt, SUM(Salary) AS Total, AVG(Salary) AS AvgSal, MAX(Salary) AS MaxSal
FROM Employees
GROUP BY DeptId;
```
| DeptId | Cnt | Total | AvgSal | MaxSal |
|-------:|----:|------:|-------:|-------:|
| NULL   | 1   | 1000  | 1000   | 1000   |
| 1      | 3   | 5000  | 1666   | 2000   |
| 2      | 1   | 1200  | 1200   | 1200   |

- `NULL` tạo thành **một nhóm riêng**.
- SQL Server: `AVG` trên cột `INT` trả về `INT` (cắt phần thập phân: 1666, không phải 1666.67). Muốn chính xác: `AVG(CAST(Salary AS DECIMAL(18,2)))` hoặc `AVG(Salary * 1.0)`. **PG** trả `numeric` (1666.67).

```mermaid
flowchart LR
    R["5 dòng Employees"] --> W["WHERE: lọc dòng"] --> G["GROUP BY DeptId: 3 nhóm"] --> H["HAVING: lọc nhóm"] --> S["SELECT: 1 dòng mỗi nhóm"]
```

### 12.3 HAVING vs WHERE

**Ví dụ** — phòng có ít nhất 2 người lương từ 1200:
```sql
SELECT DeptId, COUNT(*) AS Cnt
FROM Employees
WHERE Salary >= 1200        -- lọc dòng trước khi group
GROUP BY DeptId
HAVING COUNT(*) >= 2;       -- lọc nhóm sau khi group
```
| DeptId | Cnt |
|-------:|----:|
| 1      | 3   |

| | `WHERE` | `HAVING` |
|---|---|---|
| Lọc | Từng dòng | Từng nhóm |
| Chạy | Trước `GROUP BY` | Sau `GROUP BY` |
| Hàm tổng hợp | Không | Có |
| Hiệu năng | Lọc sớm → ít dữ liệu để group | Điều kiện không cần tổng hợp thì đặt ở `WHERE` |

### 12.4 STRING_AGG và COUNT sau LEFT JOIN

```sql
SELECT d.Name,
       STRING_AGG(e.Name, ', ') WITHIN GROUP (ORDER BY e.Name) AS Members,
       COUNT(e.EmpId) AS Cnt          -- không dùng COUNT(*)
FROM Departments d
LEFT JOIN Employees e ON e.DeptId = d.DeptId
GROUP BY d.DeptId, d.Name;
```
| Name  | Members      | Cnt |
|-------|--------------|----:|
| IT    | An, Bình, Em | 3   |
| HR    | Chi          | 1   |
| Sales | NULL         | 0   |

`COUNT(*)` ở đây sẽ ra Sales = **1** (đếm dòng NULL do LEFT JOIN sinh ra). **PG:** `STRING_AGG(e.Name, ', ' ORDER BY e.Name)`; Sales cũng ra `NULL`.

## 13. Subquery và CTE

### 13.1 Subquery vô hướng (scalar)

Trả về đúng 1 giá trị, dùng như hằng số.

```sql
SELECT Name, Salary
FROM Employees
WHERE Salary > (SELECT AVG(Salary) FROM Employees);   -- AVG = 1440
```
| Name | Salary |
|------|-------:|
| An   | 2000   |
| Bình | 1500   |
| Em   | 1500   |

### 13.2 Subquery tương quan (correlated)

Subquery tham chiếu cột của query ngoài → về logic chạy **lại cho từng dòng** ngoài.

```sql
-- Người lương cao nhất trong phòng của mình
SELECT e.Name, e.DeptId, e.Salary
FROM Employees e
WHERE e.Salary = (SELECT MAX(x.Salary) FROM Employees x WHERE x.DeptId = e.DeptId);
```
| Name | DeptId | Salary |
|------|-------:|-------:|
| An   | 1      | 2000   |
| Chi  | 2      | 1200   |

Dũng bị loại vì `x.DeptId = NULL` không bao giờ true.

### 13.3 IN, EXISTS, NOT EXISTS

```sql
SELECT d.Name FROM Departments d
WHERE EXISTS (SELECT 1 FROM Employees e WHERE e.DeptId = d.DeptId);      -- IT, HR

SELECT d.Name FROM Departments d
WHERE NOT EXISTS (SELECT 1 FROM Employees e WHERE e.DeptId = d.DeptId);  -- Sales

SELECT Name FROM Departments
WHERE DeptId NOT IN (SELECT DeptId FROM Employees);                       -- 0 dòng!
```
| | `IN` | `EXISTS` |
|---|---|---|
| Kiểm tra | Giá trị nằm trong danh sách | Có ít nhất 1 dòng thỏa |
| Dừng sớm | — | Dừng ở dòng khớp đầu tiên |
| `NOT` + NULL | `NOT IN` gặp 1 NULL → **rỗng** | `NOT EXISTS` an toàn |

`NOT IN (1, 1, 2, 1, NULL)` ⇔ `DeptId <> 1 AND ... AND DeptId <> NULL` → `UNKNOWN` → không dòng nào qua. Luôn dùng `NOT EXISTS`.

### 13.4 Derived table

Subquery ở `FROM`, phải có alias.
```sql
SELECT t.DeptId, t.Total
FROM (SELECT DeptId, SUM(Salary) AS Total FROM Employees GROUP BY DeptId) AS t
WHERE t.Total > 1100;
```

### 13.5 CTE

`WITH` đặt tên cho một kết quả tạm, dùng trong **một** câu lệnh ngay sau. Dễ đọc hơn subquery lồng nhau; không tự cache kết quả.

**Cú pháp**
```sql
WITH Cte1 AS (SELECT ...),
     Cte2 AS (SELECT ... FROM Cte1)
SELECT ... FROM Cte2;
```
**Ví dụ** — nhân viên lương từ mức trung bình phòng trở lên:
```sql
WITH DeptStats AS (
    SELECT DeptId, AVG(Salary) AS AvgSal
    FROM Employees
    GROUP BY DeptId
)
SELECT e.Name, e.Salary, s.AvgSal
FROM Employees e
JOIN DeptStats s ON s.DeptId = e.DeptId
WHERE e.Salary >= s.AvgSal;
```
| Name | Salary | AvgSal |
|------|-------:|-------:|
| An   | 2000   | 1666   |
| Chi  | 1200   | 1200   |

T-SQL: câu lệnh **trước** `WITH` phải kết thúc bằng `;`.

### 13.6 Recursive CTE

Duyệt cây/phân cấp (sơ đồ tổ chức, danh mục cha–con). Gồm phần **anchor** (điểm bắt đầu) `UNION ALL` phần **recursive** (join với chính CTE) — lặp đến khi không sinh thêm dòng.

```sql
WITH Org AS (
    SELECT EmpId, Name, ManagerId, 0 AS Lvl            -- anchor: sếp cao nhất
    FROM Employees WHERE ManagerId IS NULL
    UNION ALL
    SELECT e.EmpId, e.Name, e.ManagerId, o.Lvl + 1     -- recursive: cấp dưới
    FROM Employees e
    JOIN Org o ON e.ManagerId = o.EmpId
)
SELECT * FROM Org ORDER BY Lvl, EmpId;
```
| EmpId | Name | ManagerId | Lvl |
|------:|------|----------:|----:|
| 1     | An   | NULL      | 0   |
| 2     | Bình | 1         | 1   |
| 3     | Chi  | 1         | 1   |
| 5     | Em   | 1         | 1   |
| 4     | Dũng | 2         | 2   |

```mermaid
flowchart TD
    An["An - Lvl 0"] --> Binh["Bình - Lvl 1"]
    An --> Chi["Chi - Lvl 1"]
    An --> Em["Em - Lvl 1"]
    Binh --> Dung["Dũng - Lvl 2"]
```
- SQL Server giới hạn mặc định 100 vòng (`OPTION (MAXRECURSION n)`, 0 = không giới hạn). Dữ liệu có vòng lặp → lỗi.
- **PG:** phải viết `WITH RECURSIVE`.

## 14. Window functions

**Là gì** — Tính toán trên một "cửa sổ" các dòng liên quan **mà không gộp dòng** (khác `GROUP BY`: 5 dòng vào → 5 dòng ra).

**Cú pháp**
```sql
FUNC(...) OVER (
    [PARTITION BY col]          -- chia nhóm, mỗi nhóm tính riêng
    [ORDER BY col]              -- thứ tự trong nhóm
    [ROWS BETWEEN ... AND ...]  -- khung (frame) cho hàm tổng hợp
)
```

### 14.1 ROW_NUMBER, RANK, DENSE_RANK

```sql
SELECT Name, Salary,
       ROW_NUMBER() OVER (ORDER BY Salary DESC, EmpId) AS RowNum,
       RANK()       OVER (ORDER BY Salary DESC) AS Rnk,
       DENSE_RANK() OVER (ORDER BY Salary DESC) AS DenseRnk
FROM Employees;
```
| Name | Salary | RowNum | Rnk | DenseRnk |
|------|-------:|-------:|----:|---------:|
| An   | 2000   | 1      | 1   | 1        |
| Bình | 1500   | 2      | 2   | 2        |
| Em   | 1500   | 3      | 2   | 2        |
| Chi  | 1200   | 4      | **4** | **3**  |
| Dũng | 1000   | 5      | 5   | 4        |

| Hàm | Khi hòa | Dãy |
|---|---|---|
| `ROW_NUMBER` | Vẫn đánh số khác nhau (tùy thứ tự) | 1, 2, 3, 4 |
| `RANK` | Cùng hạng, **nhảy** số sau | 1, 2, 2, 4 |
| `DENSE_RANK` | Cùng hạng, **không nhảy** | 1, 2, 2, 3 |

### 14.2 PARTITION BY và aggregate OVER

```sql
SELECT Name, DeptId, Salary,
       SUM(Salary) OVER (PARTITION BY DeptId) AS DeptTotal,
       ROW_NUMBER() OVER (PARTITION BY DeptId ORDER BY Salary DESC, EmpId) AS RnInDept
FROM Employees
WHERE DeptId IS NOT NULL;
```
| Name | DeptId | Salary | DeptTotal | RnInDept |
|------|-------:|-------:|----------:|---------:|
| An   | 1      | 2000   | 5000      | 1        |
| Bình | 1      | 1500   | 5000      | 2        |
| Em   | 1      | 1500   | 5000      | 3        |
| Chi  | 2      | 1200   | 1200      | 1        |

**Top-N mỗi nhóm** (câu phỏng vấn kinh điển) — window function không dùng được trong `WHERE`, nên bọc CTE:
```sql
WITH Ranked AS (
    SELECT Name, DeptId, Salary,
           ROW_NUMBER() OVER (PARTITION BY DeptId ORDER BY Salary DESC, EmpId) AS rn
    FROM Employees
    WHERE DeptId IS NOT NULL
)
SELECT Name, DeptId, Salary FROM Ranked WHERE rn = 1;   -- An (1, 2000), Chi (2, 1200)
```
Muốn lấy **cả** người đồng hạng → dùng `RANK()`/`DENSE_RANK()` thay `ROW_NUMBER()`.

### 14.3 LAG, LEAD, running total

Bảng mẫu **Sales**: `(SaleMonth, Amount)` = `(1,100) (2,150) (3,120) (4,200)`.

```sql
SELECT SaleMonth, Amount,
       LAG(Amount)  OVER (ORDER BY SaleMonth) AS Prev,
       LEAD(Amount) OVER (ORDER BY SaleMonth) AS Next,
       Amount - LAG(Amount) OVER (ORDER BY SaleMonth) AS Diff,
       SUM(Amount) OVER (ORDER BY SaleMonth
                         ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS RunningTotal
FROM Sales;
```
| SaleMonth | Amount | Prev | Next | Diff | RunningTotal |
|----------:|-------:|-----:|-----:|-----:|-------------:|
| 1 | 100 | NULL | 150  | NULL | 100 |
| 2 | 150 | 100  | 120  | 50   | 250 |
| 3 | 120 | 150  | 200  | -30  | 370 |
| 4 | 200 | 120  | NULL | 80   | 570 |

- `LAG(col, n, default)` / `LEAD(col, n, default)`: lấy giá trị dòng trước/sau n dòng.
- Khung `ROWS BETWEEN 2 PRECEDING AND CURRENT ROW` → trung bình trượt 3 kỳ.
- `ORDER BY` trong `OVER` mà không ghi frame → mặc định `RANGE ... CURRENT ROW` (các dòng hòa nhau được cộng cùng lúc, và chậm hơn `ROWS` trên SQL Server). Nên ghi `ROWS` rõ ràng.
- Hàm khác: `FIRST_VALUE`, `LAST_VALUE`, `NTILE(n)`, `SUM(x) OVER ()` (tổng toàn bảng → tính %).

## 15. Set operations, CASE, NULL, hàm hay dùng

### 15.1 UNION, UNION ALL, INTERSECT, EXCEPT

Ghép kết quả **theo chiều dọc**. Các query phải cùng số cột, kiểu tương thích; tên cột lấy từ query đầu.

Bảng mẫu: `A(X) = 1, 2, 2, 3` và `B(X) = 2, 3, 4`.

| Phép | Ý nghĩa | Kết quả |
|---|---|---|
| `A UNION B` | Hợp, bỏ trùng | 1, 2, 3, 4 |
| `A UNION ALL B` | Hợp, giữ trùng (nhanh, không sort) | 1, 2, 2, 3, 2, 3, 4 |
| `A INTERSECT B` | Có ở cả hai (bỏ trùng) | 2, 3 |
| `A EXCEPT B` | Có ở A, không có ở B (bỏ trùng) | 1 |

```sql
SELECT X FROM A
UNION ALL
SELECT X FROM B
ORDER BY X;            -- ORDER BY chỉ đặt một lần, ở cuối
```
Không cần bỏ trùng → luôn dùng `UNION ALL`. **PG** có thêm `INTERSECT ALL`, `EXCEPT ALL`; Oracle dùng `MINUS`.

| | `JOIN` | `UNION` |
|---|---|---|
| Ghép | Theo chiều ngang (thêm cột) | Theo chiều dọc (thêm dòng) |

### 15.2 CASE

**Cú pháp**
```sql
CASE WHEN cond1 THEN v1 WHEN cond2 THEN v2 ELSE v3 END     -- searched
CASE col WHEN 'a' THEN v1 WHEN 'b' THEN v2 ELSE v3 END     -- simple
```
**Ví dụ**
```sql
SELECT Name, Salary,
       CASE WHEN Salary >= 2000 THEN N'Cao'
            WHEN Salary >= 1500 THEN N'Trung bình'
            ELSE N'Thấp' END AS Band
FROM Employees;
```
| Name | Salary | Band |
|------|-------:|------|
| An   | 2000 | Cao |
| Bình | 1500 | Trung bình |
| Chi  | 1200 | Thấp |
| Dũng | 1000 | Thấp |
| Em   | 1500 | Trung bình |

`WHEN` xét từ trên xuống, dừng ở nhánh đúng đầu tiên. Thiếu `ELSE` → `NULL`. Kết hợp với aggregate để pivot: `SUM(CASE WHEN DeptId = 1 THEN 1 ELSE 0 END) AS ItCount`.

### 15.3 NULL và logic 3 giá trị

`NULL` = "không biết". Mọi so sánh với `NULL` (kể cả `NULL = NULL`) cho `UNKNOWN`; `WHERE` chỉ giữ dòng `TRUE`.

| Biểu thức | Kết quả |
|---|---|
| `NULL = NULL` | UNKNOWN |
| `NULL + 1`, `'a' + NULL` | NULL |
| `TRUE AND UNKNOWN` | UNKNOWN |
| `FALSE AND UNKNOWN` | FALSE |
| `TRUE OR UNKNOWN` | TRUE |
| `NOT UNKNOWN` | UNKNOWN |

| Hàm | Ý nghĩa | Ghi chú |
|---|---|---|
| `col IS NULL` / `IS NOT NULL` | Kiểm tra NULL | Cách đúng duy nhất |
| `COALESCE(a, b, c)` | Giá trị khác NULL đầu tiên | Chuẩn ANSI, có cả ở PG |
| `ISNULL(a, b)` | Như COALESCE 2 tham số | Chỉ T-SQL, kiểu trả về theo `a` |
| `NULLIF(a, b)` | `NULL` nếu `a = b` | Chống chia 0: `x / NULLIF(y, 0)` |
| `CONCAT(a, b)` | Nối chuỗi, coi NULL là rỗng | `+` gặp NULL ra NULL |

Ví dụ: `SELECT Name, COALESCE(CAST(DeptId AS VARCHAR(10)), 'Chưa có') FROM Employees` → Dũng hiện `Chưa có`.

### 15.4 Hàm chuỗi, ngày, chuyển kiểu

| Việc | SQL Server | PostgreSQL |
|---|---|---|
| Độ dài | `LEN(s)` (bỏ space cuối) | `length(s)` |
| Cắt | `SUBSTRING(s, 1, 3)`, `LEFT(s, 3)` | giống |
| Hoa/thường, trim | `UPPER`, `LOWER`, `TRIM` | giống |
| Thay thế | `REPLACE(s, 'a', 'b')` | giống |
| Nối | `CONCAT(a, b)`, `a + b` | `CONCAT(a, b)`, `a \|\| b` |
| Giờ hiện tại UTC | `SYSUTCDATETIME()` | `now()` (timestamptz) |
| Cộng thời gian | `DATEADD(DAY, 7, d)` | `d + INTERVAL '7 days'` |
| Khoảng cách | `DATEDIFF(DAY, d1, d2)` | `d2::date - d1::date` |
| Lấy phần | `YEAR(d)`, `DATEPART(MONTH, d)` | `EXTRACT(YEAR FROM d)` |
| Chuyển kiểu | `CAST(x AS INT)`, `TRY_CAST(x AS INT)` | `CAST(x AS int)`, `x::int` |

## 16. View, stored procedure, function, trigger

### 16.1 View

Một câu `SELECT` được đặt tên, dùng như bảng ảo. Không lưu dữ liệu (trừ indexed view / materialized view). Dùng để đơn giản hóa query lặp lại, ẩn cột nhạy cảm.

**Cú pháp và ví dụ**
```sql
CREATE OR ALTER VIEW dbo.vw_EmployeeDept
AS
SELECT e.EmpId, e.Name, d.Name AS Dept
FROM Employees e
LEFT JOIN Departments d ON d.DeptId = e.DeptId;
GO
SELECT * FROM dbo.vw_EmployeeDept WHERE Dept = 'IT';   -- An, Bình, Em
```
- View không được có `ORDER BY` (trừ khi có `TOP`) — sắp xếp ở query dùng view.
- Indexed view (SQL Server, cần `WITH SCHEMABINDING` + unique clustered index) / **PG** `MATERIALIZED VIEW` + `REFRESH MATERIALIZED VIEW`: lưu kết quả thật, đọc nhanh, tốn chi phí ghi/refresh.

### 16.2 Stored procedure

Khối T-SQL lưu trên server, có tham số vào/ra, có thể chứa nhiều câu lệnh, transaction, logic điều kiện.

**Cú pháp và ví dụ**
```sql
CREATE OR ALTER PROCEDURE dbo.usp_GetEmployeesByDept
    @DeptId INT,
    @MinSalary INT = 0,          -- tham số có giá trị mặc định
    @Total INT OUTPUT            -- tham số ra
AS
BEGIN
    SET NOCOUNT ON;              -- bỏ thông báo "n rows affected"
    SELECT EmpId, Name, Salary
    FROM Employees
    WHERE DeptId = @DeptId AND Salary >= @MinSalary;

    SET @Total = @@ROWCOUNT;
END;
GO

DECLARE @t INT;
EXEC dbo.usp_GetEmployeesByDept @DeptId = 1, @MinSalary = 1500, @Total = @t OUTPUT;
SELECT @t AS Total;
```
| EmpId | Name | Salary |
|------:|------|-------:|
| 1 | An   | 2000 |
| 2 | Bình | 1500 |
| 5 | Em   | 1500 |

`Total = 3`.

| Ưu | Nhược |
|---|---|
| Plan được cache, ít round-trip | Logic nghiệp vụ phân tán vào DB, khó test/version/review |
| Phân quyền: cho `EXECUTE` mà không cho truy cập bảng | Khó debug, khó chuyển DB khác |
| Xử lý dữ liệu lớn ngay tại DB | Parameter sniffing |

**Parameter sniffing**: plan được tạo theo giá trị tham số **lần gọi đầu** rồi cache; giá trị sau có phân phối khác hẳn → plan tệ. Xử lý: `OPTION (RECOMPILE)`, `OPTIMIZE FOR`, tách proc.

**Dynamic SQL an toàn** — luôn tham số hóa bằng `sp_executesql`, không nối chuỗi giá trị:
```sql
DECLARE @sql NVARCHAR(MAX) = N'SELECT EmpId, Name FROM Employees WHERE Name = @Name';
EXEC sp_executesql @sql, N'@Name NVARCHAR(100)', @Name = @SearchName;
-- Tên cột/bảng động: không tham số hóa được → whitelist + QUOTENAME(@col)
```
**PG:** `CREATE PROCEDURE` (gọi bằng `CALL`, từ PG 11) chủ yếu cho việc cần commit bên trong; trả dữ liệu thường dùng `FUNCTION`.

### 16.3 Function (UDF)

| Loại | Trả về | Dùng ở |
|---|---|---|
| Scalar function | 1 giá trị | `SELECT`, `WHERE` (cẩn thận hiệu năng: chạy mỗi dòng, cột bọc hàm không SARGable) |
| Inline table-valued function | 1 bảng (một câu `SELECT`) | `FROM`, `JOIN`, `APPLY` — như view có tham số, hiệu năng tốt |
| Multi-statement TVF | Bảng biến | Thường chậm hơn inline |

```sql
CREATE OR ALTER FUNCTION dbo.fn_Tax (@Salary DECIMAL(18,2))
RETURNS DECIMAL(18,2)
AS
BEGIN
    RETURN CASE WHEN @Salary > 1500 THEN @Salary * 0.1 ELSE 0 END;
END;
GO

CREATE OR ALTER FUNCTION dbo.fn_EmployeesByDept (@DeptId INT)
RETURNS TABLE
AS
RETURN (SELECT EmpId, Name, Salary FROM Employees WHERE DeptId = @DeptId);
GO

SELECT Name, dbo.fn_Tax(Salary) AS Tax FROM dbo.fn_EmployeesByDept(1);
```
| Name | Tax |
|------|----:|
| An   | 200.00 |
| Bình | 0.00 |
| Em   | 0.00 |

| | Stored procedure | Function |
|---|---|---|
| Gọi | `EXEC` | Trong câu `SELECT` |
| Sửa dữ liệu (`INSERT/UPDATE`) | Được | Không (T-SQL) |
| Transaction, `TRY/CATCH` | Được | Không |
| Trả về | Nhiều result set, `OUTPUT` | 1 giá trị hoặc 1 bảng |

### 16.4 Trigger

Code chạy **tự động** khi có `INSERT/UPDATE/DELETE` trên bảng. Bảng ảo: `inserted` (giá trị mới), `deleted` (giá trị cũ). `UPDATE` có cả hai.

| Loại | Chạy khi | Dùng cho |
|---|---|---|
| `AFTER` (`FOR`) | Sau khi lệnh thành công, trong cùng transaction | Audit log, đồng bộ dữ liệu |
| `INSTEAD OF` | **Thay cho** lệnh gốc | Cho phép `INSERT/UPDATE` qua view phức tạp, chặn xóa cứng → soft delete |

```sql
CREATE OR ALTER TRIGGER dbo.TR_Employees_SalaryAudit
ON Employees
AFTER UPDATE
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO SalaryAudit (EmpId, OldSalary, NewSalary, ChangedAt)
    SELECT d.EmpId, d.Salary, i.Salary, SYSUTCDATETIME()
    FROM inserted i
    JOIN deleted d ON d.EmpId = i.EmpId          -- set-based: xử lý được nhiều dòng
    WHERE i.Salary <> d.Salary;
END;
```
Sau `UPDATE Employees SET Salary = Salary + 100 WHERE DeptId = 1`, **SalaryAudit**:

| EmpId | OldSalary | NewSalary |
|------:|----------:|----------:|
| 1 | 2000 | 2100 |
| 2 | 1500 | 1600 |
| 5 | 1500 | 1600 |

- Trigger SQL Server chạy **một lần mỗi câu lệnh**, không phải mỗi dòng → không viết `SELECT @id = EmpId FROM inserted` (chỉ lấy được 1 dòng).
- Hạn chế dùng: logic ẩn, khó debug, kéo dài transaction, dễ gây deadlock. Ưu tiên xử lý ở tầng ứng dụng (vd. EF Core interceptor cho audit).
- **PG:** trigger gọi một `FUNCTION ... RETURNS trigger`, có `FOR EACH ROW` (dùng `NEW`/`OLD`) hoặc `FOR EACH STATEMENT`.

## 17. Kịch bản của bài: schema nhân sự, chuyển tiền, covering index

**Kịch bản 1: schema chuẩn** (`scripts/01_schema_constraints.sql`) — đủ 5 loại constraint và 3 kiểu quan hệ.

```mermaid
erDiagram
    Departments ||--o{ Employees : "1-N"
    Employees ||--o| EmployeeProfiles : "1-1, CASCADE"
    Employees ||--o{ ProjectAssignments : "N-N, CASCADE"
    Projects ||--o{ ProjectAssignments : "N-N, CASCADE"
    Departments {
        int DepartmentId PK
        varchar DepartmentCode UK
        nvarchar DepartmentName
        datetime2 CreatedAt
    }
    Employees {
        int EmployeeId PK
        int DepartmentId FK
        varchar Email UK
        decimal Salary
        bit IsActive
    }
    EmployeeProfiles {
        int EmployeeId PK, FK
        varchar CitizenIdNumber UK
    }
    ProjectAssignments {
        int EmployeeId PK, FK
        int ProjectId PK, FK
        nvarchar Role
        date AssignedDate
    }
    Projects {
        int ProjectId PK
        varchar ProjectCode UK
    }
```

| Bảng | Điểm cần thấy |
|---|---|
| `Departments` | `IDENTITY(1,1)`, `UQ_Departments_Code`, `CreatedAt DEFAULT SYSUTCDATETIME()` |
| `Employees` | FK tới `Departments` (mặc định `NO ACTION`), `UQ_Employees_Email`, `CK_Employees_Salary CHECK (Salary > 0)`, `IsActive DEFAULT 1` |
| `EmployeeProfiles` | 1-1: `EmployeeId` vừa là PK vừa là FK, `ON DELETE CASCADE` |
| `ProjectAssignments` | N-N: PK ghép `(EmployeeId, ProjectId)`, 2 FK `ON DELETE CASCADE` |

**Kịch bản 2: transaction và covering index** (`scripts/02_transactions_indexes.sql`)

```sql
BEGIN TRY
    BEGIN TRANSACTION;
    UPDATE Accounts SET Balance = Balance - 500 WHERE AccountId = 1;
    IF (SELECT Balance FROM Accounts WHERE AccountId = 1) < 0
    BEGIN
        THROW 50001, N'Số dư không đủ để thực hiện giao dịch.', 1;
    END
    UPDATE Accounts SET Balance = Balance + 500 WHERE AccountId = 2;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    PRINT N'Giao dịch thất bại, đã rollback toàn bộ: ' + ERROR_MESSAGE();
END CATCH;
GO

CREATE NONCLUSTERED INDEX IX_Employees_DepartmentId_Salary
ON Employees (DepartmentId)
INCLUDE (FullName, Salary);   -- SELECT FullName, Salary ... WHERE DepartmentId = @d: không Key Lookup
```

**Lưu ý**
- Bảng `Accounts` không được tạo trong `scripts/` → phải tự tạo trước khi chạy kịch bản 2.
- Script dùng `THROW` trong `TRY` để rollback khi số dư âm; bản đầy đủ hơn thêm `SET XACT_ABORT ON` và `THROW;` trong `CATCH` để báo lỗi cho ứng dụng (mục 5).
- Cả hai FK của `ProjectAssignments` cùng `CASCADE` từ hai bảng cha khác nhau nên không vướng lỗi "multiple cascade paths"; nhưng xóa một `Employees` sẽ xóa luôn profile và assignment (mục 2).

→ README [3.A](README.md#a-kịch-bản-1-thiết-kế-schema-chuẩn-scripts01_schema_constraintssql), [3.B](README.md#b-kịch-bản-2-transaction--covering-index-scripts02_transactions_indexessql)

---

## 18. T-SQL và PostgreSQL khác nhau

| Việc | SQL Server | PostgreSQL |
|---|---|---|
| Lấy n dòng | `SELECT TOP (10) ...` | `... LIMIT 10` |
| Phân trang | `OFFSET 20 ROWS FETCH NEXT 10 ROWS ONLY` | `LIMIT 10 OFFSET 20` (hoặc cú pháp chuẩn) |
| Tự tăng | `IDENTITY(1,1)` | `GENERATED ALWAYS AS IDENTITY` |
| Trả về sau ghi | `OUTPUT inserted.*` | `RETURNING *` |
| Upsert | `MERGE` | `INSERT ... ON CONFLICT` |
| NULL thay thế | `ISNULL`, `COALESCE` | `COALESCE` |
| Nối chuỗi | `+`, `CONCAT` | `\|\|`, `CONCAT` |
| Recursive CTE | `WITH` | `WITH RECURSIVE` |
| Correlated join | `CROSS/OUTER APPLY` | `JOIN LATERAL` |
| Định danh có khoảng trắng | `[Order Details]` | `"Order Details"` |
| Hoa thường tên bảng | Không phân biệt | Tên không quote bị hạ thường: `Employees` = `employees` |
| So sánh chuỗi | Thường không phân biệt hoa thường | Phân biệt (`ILIKE` để bỏ qua) |
| Biến, khối lệnh | `DECLARE @x INT;` trực tiếp | Chỉ trong `DO $$ ... $$` / function |
| Tách batch | `GO` (lệnh của SSMS/sqlcmd, không phải T-SQL) | Không có |
| NULL khi `ORDER BY ASC` | Đầu | Cuối |
| `AVG(int)` | `INT` (cắt thập phân) | `numeric` |

## 19. So sánh nhanh: chọn cái nào

| Cặp | Khác biệt cốt lõi |
|---|---|
| `PRIMARY KEY` vs `UNIQUE` | 1 PK / bảng, không NULL, mặc định clustered vs nhiều UNIQUE, NULL theo luật từng RDBMS, mặc định non-clustered |
| Clustered vs non-clustered | Leaf là chính dòng dữ liệu, tối đa 1 vs B-Tree riêng + row locator, nhiều |
| Key column vs `INCLUDE` | Sắp xếp ở mọi tầng, dùng để seek / sort vs chỉ ở leaf, để trả về |
| `DELETE` vs `TRUNCATE` vs `DROP` | Xóa dòng có `WHERE` vs xóa hết nhanh, reset identity vs xóa cả bảng |
| `WHERE` vs `HAVING` | Lọc dòng trước group vs lọc nhóm sau group |
| `INNER` vs `LEFT JOIN` | Chỉ cặp khớp vs giữ mọi dòng trái |
| `IN` / `NOT IN` vs `EXISTS` / `NOT EXISTS` | So giá trị, `NOT IN` gặp NULL ra rỗng vs kiểm tra tồn tại, an toàn với NULL |
| `UNION` vs `UNION ALL` | Bỏ trùng (tốn sort) vs giữ nguyên |
| CTE vs subquery vs temp table | Đặt tên cho dễ đọc, không cache vs lồng trong câu vs lưu thật, có thể index |
| `ROW_NUMBER` vs `RANK` vs `DENSE_RANK` | 1, 2, 3, 4 vs 1, 2, 2, 4 vs 1, 2, 2, 3 |
| `COALESCE` vs `ISNULL` | Chuẩn ANSI, nhiều tham số vs chỉ T-SQL, 2 tham số, kiểu theo tham số đầu |
| View vs stored procedure vs function | `SELECT` đặt tên vs khối lệnh có transaction, `EXEC` vs dùng trong `SELECT`, không sửa dữ liệu |
| `ON DELETE NO ACTION` vs `CASCADE` | Chặn xóa cha còn con vs xóa dây chuyền |
| `READ COMMITTED` vs `REPEATABLE READ` | Chặn dirty read vs chặn thêm non-repeatable read (còn phantom ở SQL Server) |
| Pessimistic vs optimistic | Khóa trước (`UPDLOCK`, `FOR UPDATE`) vs kiểm version khi ghi (`ROWVERSION`) |
| Normalize vs denormalize | Mỗi sự thật một chỗ (OLTP) vs lặp dữ liệu để đọc nhanh (báo cáo) |

## 20. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| `WHERE Phone = NULL` luôn rỗng | So sánh với NULL ra `UNKNOWN` | `IS NULL` | — |
| `NOT IN (subquery)` trả 0 dòng | Subquery có một `NULL` | `NOT EXISTS` (mục 13) | — |
| LEFT JOIN thành INNER JOIN | Điều kiện bảng phải đặt ở `WHERE` | Chuyển vào `ON` (mục 11) | — |
| Phòng không có ai vẫn đếm 1 | `COUNT(*)` sau LEFT JOIN đếm dòng NULL | `COUNT(cột_bảng_phải)` (mục 12) | — |
| Tổng bị cộng lặp | `SUM` sau JOIN 1-N, dòng cha bị nhân bản | Aggregate trong subquery / CTE rồi mới join | — |
| "Invalid column name" với alias | Alias `SELECT` dùng trong `WHERE` | Lặp biểu thức hoặc bọc CTE / derived table | — |
| Trung bình mất phần thập phân | `AVG` cột `INT` trên SQL Server | `AVG(Salary * 1.0)` | — |
| Dòng lặp / mất giữa các trang | Phân trang không có tie-breaker | `ORDER BY Salary DESC, EmpId` | — |
| Có index mà vẫn scan | Hàm bọc cột trong `WHERE` | Viết SARGable (mục 4) | — |
| Scan vì implicit conversion | So `VARCHAR` với `NVARCHAR` / số; tham số .NET `string` mặc định `NVARCHAR` | Khai báo đúng kiểu tham số | — |
| JOIN và xóa cha chậm | Quên index cột FK (FK không tự tạo index) | Tạo index cho FK hay join / xóa | [4.B](README.md#b-bẫy-quên-tạo-index-trên-cột-foreign-key) |
| `INSERT` / `UPDATE` chậm dần | Lạm dụng index | Chỉ tạo index phục vụ query thật, xem execution plan | [4.A](README.md#a-bẫy-lạm-dụng-index-over-indexing) |
| Xóa nhầm cha mất cả cây dữ liệu | `ON DELETE CASCADE` bừa bãi | `NO ACTION` + soft delete | [4.C](README.md#c-bẫy-xóa-dây-chuyền-không-kiểm-soát-cascade-delete) |
| Page split, phân mảnh | GUID ngẫu nhiên làm clustered key | `IDENTITY` hoặc GUID tuần tự | — |
| Đọc dữ liệu bẩn, trùng / thiếu dòng | `NOLOCK` khắp nơi | RCSI / SNAPSHOT | — |
| Lỗi giữa chừng mà transaction không rollback hết | Thiếu `SET XACT_ABORT ON` | Bật `XACT_ABORT` | — |
| "no corresponding BEGIN TRANSACTION" | `ROLLBACK` trong `CATCH` không kiểm `@@TRANCOUNT` | `IF @@TRANCOUNT > 0 ROLLBACK` | — |
| Blocking, deadlock | Transaction dài / gọi API trong transaction | Transaction ngắn, cùng thứ tự truy cập | — |
| Audit thiếu dòng | Trigger `SELECT @id = ... FROM inserted` chỉ lấy 1 dòng | Viết set-based | — |
| SQL injection | Nối chuỗi tạo dynamic SQL | `sp_executesql` có tham số, `QUOTENAME` | — |
| Sửa / xóa cả bảng | `UPDATE` / `DELETE` quên `WHERE` | `SELECT` kiểm tra trước, chạy trong `BEGIN TRAN` | — |
| Lỗi khi thêm cột `NOT NULL` | Bảng có dữ liệu, không có `DEFAULT` | Thêm `DEFAULT`, hoặc nullable → backfill → `NOT NULL` | — |
| Lỗi "multiple cascade paths" | Hai đường `CASCADE` tới cùng một bảng (SQL Server) | Đổi một đường sang `NO ACTION`, xử lý ở ứng dụng | — |

## 21. Câu hỏi phỏng vấn

1. **INNER JOIN và LEFT JOIN khác nhau? Điều kiện bảng phải ở `ON` hay `WHERE`?** INNER chỉ giữ cặp khớp; LEFT giữ mọi dòng trái (phải = NULL). Điều kiện bảng phải ở `ON` lọc trước khi ghép; ở `WHERE` biến thành INNER. Dòng trái khớp nhiều dòng phải bị nhân bản. → [11](#11-join)
2. **`WHERE` và `HAVING`? Thứ tự thực thi logic của SELECT?** `FROM/JOIN → WHERE → GROUP BY → HAVING → SELECT → DISTINCT → ORDER BY → TOP/OFFSET`. `WHERE` lọc dòng, không dùng aggregate; `HAVING` lọc nhóm. Alias dùng được ở `ORDER BY`, không ở `WHERE`. → [10](#10-select-cơ-bản), [12](#12-group-by-và-hàm-tổng-hợp)
3. **`DELETE`, `TRUNCATE`, `DROP`?** DELETE theo dòng, có trigger, log từng dòng; TRUNCATE xóa hết nhanh, reset identity, bị chặn khi có FK tham chiếu; DROP xóa cả bảng. Cả ba rollback được trong transaction. → [8](#8-ddl-và-kiểu-dữ-liệu)
4. **Vì sao `= NULL` luôn rỗng? `NOT IN` khác `NOT EXISTS`?** So sánh với NULL ra UNKNOWN; dùng `IS NULL`. `NOT IN` gặp một NULL trả 0 dòng; `NOT EXISTS` an toàn. → [13](#13-subquery-và-cte), [15](#15-set-operations-case-null-hàm-hay-dùng)
5. **`UNION` và `UNION ALL`?** UNION bỏ trùng (tốn sort), UNION ALL giữ nguyên; không cần bỏ trùng thì dùng UNION ALL. → [15](#15-set-operations-case-null-hàm-hay-dùng)
6. **`ROW_NUMBER`, `RANK`, `DENSE_RANK`?** Lương 2000, 1500, 1500, 1200 → 1, 2, 3, 4 / 1, 2, 2, 4 / 1, 2, 2, 3. Window function không gộp dòng. → [14](#14-window-functions)
7. **Lấy người lương cao nhất mỗi phòng?** CTE với `ROW_NUMBER() OVER (PARTITION BY DeptId ORDER BY Salary DESC, EmpId)` rồi `WHERE rn = 1`; lấy cả đồng hạng thì `RANK`; cách khác: correlated subquery, `OUTER APPLY` + `TOP (1)`. → [14](#14-window-functions)
8. **PRIMARY KEY khác UNIQUE thế nào?** PK: 1 / bảng, không NULL, mặc định clustered (SQL Server). UNIQUE: nhiều, NULL theo luật RDBMS (SQL Server 1 NULL, PG nhiều), mặc định non-clustered. → [2](#2-constraints-và-quan-hệ)
9. **Thiết kế quan hệ 1-1, 1-N, N-N?** 1-1: FK + UNIQUE (thường FK là PK). 1-N: FK ở phía nhiều. N-N: bảng trung gian 2 FK, PK ghép. → [2](#2-constraints-và-quan-hệ)
10. **Chuẩn hóa 1NF, 2NF, 3NF? Khi nào denormalize?** 1NF giá trị nguyên tử; 2NF không phụ thuộc một phần khóa ghép; 3NF không phụ thuộc bắc cầu. Denormalize khi đo được vấn đề đọc, chấp nhận tự đồng bộ khi ghi. → [3](#3-chuẩn-hóa-1nf-đến-3nf)
11. **Dữ liệu lưu vật lý thế nào? Page, extent?** SQL Server: page 8 KB, extent = 8 page = 64 KB; engine nạp page vào buffer pool. Kiểu dữ liệu rộng → ít dòng / page → nhiều I/O. → [1](#1-lưu-trữ-vật-lý-page-extent-buffer-pool)
12. **Clustered và non-clustered index?** Clustered: leaf là chính dòng, tối đa 1 / bảng, nên khóa hẹp, duy nhất, tăng dần. Non-clustered: B-Tree riêng, leaf có key + row locator, nhiều / bảng. → [4](#4-index)
13. **Key Lookup là gì? Covering index?** Seek ở non-clustered rồi quay về clustered lấy cột thiếu cho từng dòng. Thêm cột cần trả về bằng `INCLUDE` để index "phủ" query. → [4](#4-index)
14. **Query chậm, điều tra thế nào?** Xem plan (Scan thay Seek? Key Lookup?), viết SARGable, tránh implicit conversion, index cho cột lọc / join (FK), covering index, composite theo left-most prefix. → [4](#4-index)
15. **Có nên index mọi cột?** Không: mỗi index làm chậm ghi, tốn dung lượng; bỏ cột ít giá trị khác nhau (trừ filtered), bảng nhỏ, index trùng lặp. → [4](#4-index)
16. **ACID là gì? Transaction chuyển tiền viết thế nào?** Atomicity, Consistency, Isolation, Durability (WAL). T-SQL: `SET XACT_ABORT ON` + `TRY ... COMMIT` + `CATCH` có `IF @@TRANCOUNT > 0 ROLLBACK; THROW;`. → [5](#5-transaction-acid-isolation)
17. **Isolation level? Dirty / non-repeatable / phantom read?** READ UNCOMMITTED bị cả ba; READ COMMITTED (mặc định) chặn dirty; REPEATABLE READ chặn thêm non-repeatable; SNAPSHOT / SERIALIZABLE chặn cả phantom. PG: REPEATABLE READ chặn cả phantom. → [5](#5-transaction-acid-isolation)
18. **Deadlock là gì? Khác blocking? Phòng tránh?** Chờ vòng tròn; engine chọn victim (SQL Server 1205, PG `40P01`). Blocking tự hết, deadlock không. Cùng thứ tự truy cập, transaction ngắn, index tốt, retry. → [6](#6-lock-deadlock-concurrency)
19. **Hai người mua sản phẩm cuối cùng? Optimistic vs pessimistic?** Ghi atomic `UPDATE ... WHERE Stock > 0` rồi kiểm số dòng; pessimistic khóa trước (`UPDLOCK`, `FOR UPDATE`); optimistic kiểm version khi ghi (`ROWVERSION`), lỗi thì reload và thử lại. → [6](#6-lock-deadlock-concurrency)
20. **Stored procedure và function khác nhau? Parameter sniffing?** Procedure `EXEC`, sửa dữ liệu, transaction, nhiều result set; function dùng trong `SELECT`, không sửa dữ liệu. Sniffing: plan theo tham số lần đầu, giá trị sau lệch → `OPTION (RECOMPILE)`, `OPTIMIZE FOR`. → [16](#16-view-stored-procedure-function-trigger)

## 22. Nguồn

- SQL Server — Pages and extents architecture guide: https://learn.microsoft.com/en-us/sql/relational-databases/pages-and-extents-architecture-guide
- SQL Server — Index architecture and design guide: https://learn.microsoft.com/en-us/sql/relational-databases/sql-server-index-design-guide
- SQL Server — Create indexes with included columns: https://learn.microsoft.com/en-us/sql/relational-databases/indexes/create-indexes-with-included-columns
- SQL Server — Primary and foreign key constraints: https://learn.microsoft.com/en-us/sql/relational-databases/tables/primary-and-foreign-key-constraints
- SQL Server — Transaction locking and row versioning guide: https://learn.microsoft.com/en-us/sql/relational-databases/sql-server-transaction-locking-and-row-versioning-guide
- T-SQL — `SET TRANSACTION ISOLATION LEVEL`: https://learn.microsoft.com/en-us/sql/t-sql/statements/set-transaction-isolation-level-transact-sql · `SET XACT_ABORT`: https://learn.microsoft.com/en-us/sql/t-sql/statements/set-xact-abort-transact-sql
- T-SQL — `SELECT` (thứ tự xử lý logic): https://learn.microsoft.com/en-us/sql/t-sql/queries/select-transact-sql · `OVER` clause: https://learn.microsoft.com/en-us/sql/t-sql/queries/select-over-clause-transact-sql
- PostgreSQL — Transaction isolation: https://www.postgresql.org/docs/current/transaction-iso.html · Indexes: https://www.postgresql.org/docs/current/indexes.html · Constraints: https://www.postgresql.org/docs/current/ddl-constraints.html
- PostgreSQL — Window functions: https://www.postgresql.org/docs/current/tutorial-window.html · `INSERT ... ON CONFLICT`: https://www.postgresql.org/docs/current/sql-insert.html
