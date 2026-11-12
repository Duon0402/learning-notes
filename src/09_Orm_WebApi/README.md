# Mục 9: Object Relational Mapping — Web API trên EF Core, Migration & Dapper

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Object Relational Mapping · Kế hoạch TECH: buổi #23–24
>
> Phiên bản: .NET 10, EF Core 10.0.14, Dapper 2.1.86, SQLite. (Mục 06–07 dùng EF Core 8 — cách dùng giống nhau.)
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - *(Buổi 23)* Thay `TodoStore` in-memory của mục 08 bằng **EF Core + SQLite**: dữ liệu còn sau khi restart app. Hiểu vì sao `DbContext` là **Scoped** chứ không Singleton như `TodoStore`.
  - *(Buổi 23)* Viết CRUD bằng EF Core **async**, chọn đúng cách cập nhật / xóa.
  - *(Buổi 23)* Vòng đời migration: thêm, xem, áp dụng, **rollback**, xóa — và khi nào **không** được xóa.
  - *(Buổi 24)* Biết dùng **Dapper** (micro-ORM): tự viết SQL, Dapper map kết quả thành object. Hiểu khi nào chọn Dapper, khi nào chọn EF Core.
  - *(Buổi 24)* Nhận ra **N+1** qua log SQL và sửa thành một query.
  - *(Buổi 24)* Đo thật thay vì đoán: EF Core (tracking / không tracking) và Dapper chênh nhau bao nhiêu.

- **Vị trí trong lộ trình**:
  - Nối hai mảng đã học riêng: Web API (mục 08) và EF Core (mục 06–07) thành một API chạy trên database thật.
  - Sau mục này: Dependency Injection (buổi 25–28) — lifetime, Service layer, Repository.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Từ `TodoStore` sang `DbContext` (buổi 23)

| | Mục 08: `TodoStore` | Mục 09: `AppDbContext` |
|---|---|---|
| Dữ liệu nằm ở | RAM của process — restart là mất | File `todo.db` (SQLite) |
| Đăng ký | `AddSingleton<TodoStore>()` | `AddDbContext<AppDbContext>(...)` → **Scoped** |
| Dùng chung giữa request | Có — nên phải thread-safe (`ConcurrentDictionary`) | Không — mỗi request một instance |
| Sinh Id | `Interlocked.Increment` | Database (`INTEGER PRIMARY KEY AUTOINCREMENT`) |

Vì sao `DbContext` là Scoped:
- `DbContext` **không thread-safe** — hai request dùng chung một instance cùng lúc sẽ lỗi.
- Change Tracker giữ mọi entity đã nạp → sống cả đời app thì phình mãi, dữ liệu cũ.
- Một request = một **unit of work**: nạp, sửa, `SaveChanges()` một lần, hết request DI dispose context (trả connection).

Hệ quả: **service Singleton không được nhận `DbContext`** qua constructor (bẫy 4.A).

### B. Đăng ký `DbContext` và connection string (buổi 23)

```json
// appsettings.json
"ConnectionStrings": {
  "TodoDb": "Data Source=todo.db"
}
```

```csharp
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("TodoDb")));
```

- `GetConnectionString("TodoDb")` = `Configuration["ConnectionStrings:TodoDb"]` → ghi đè được bằng mọi nguồn config (mục 08: biến môi trường `ConnectionStrings__TodoDb`...).
- `AppDbContext` nhận `DbContextOptions<AppDbContext>` qua constructor — không còn `OnConfiguring` như mục 06.
- **`dotnet ef` lấy `DbContext` từ đâu?** Tool build project rồi chạy phần builder của `Program.cs` để lấy service đã đăng ký — không cần `IDesignTimeDbContextFactory`. Cần package `Microsoft.EntityFrameworkCore.Design` trong project.
- Đường dẫn tương đối `todo.db` tính theo thư mục làm việc: `dotnet ef ... --project <dir>` và `dotnet run --project <dir>` đều dùng thư mục project (đã thử) → file nằm cạnh `.csproj`. SQLite tạo thêm `todo.db-shm`, `todo.db-wal` khi app chạy — cả ba đã có trong `.gitignore`.

### C. CRUD bằng EF Core (async) (buổi 23)

| Endpoint | EF Core | SQL sinh ra (đã xem log) |
|---|---|---|
| GET danh sách | `await _db.Todos.AsNoTracking().OrderBy(t => t.Id).ToListAsync()` | `SELECT ... ORDER BY "Id"` |
| GET theo id | `await _db.Todos.FindAsync(id)` → `null` thì 404 | `SELECT ... WHERE "Id" = @id LIMIT 1` (tìm trong Change Tracker trước) |
| POST | `_db.Todos.Add(todo); await _db.SaveChangesAsync();` → `todo.Id` đã có giá trị | `INSERT ... RETURNING "Id"` |
| PUT | tìm → gán property → `SaveChangesAsync()` | `UPDATE ... SET <cột đã đổi>` |
| DELETE | `ExecuteDeleteAsync()` trả số dòng bị xóa → `0` thì 404 | `DELETE ... WHERE "Id" = @id` |

Ba cách cập nhật / xóa:

| Cách | Viết | Đặc điểm |
|---|---|---|
| **Tracked** (nạp rồi sửa) | `var t = await FindAsync(id); t.Title = ...; SaveChangesAsync()` | 2 lệnh SQL; biết được "không tồn tại" → 404; `UPDATE` chỉ các cột đổi |
| **`Update()` / `Remove()` entity tự tạo** | `_db.Todos.Update(input); SaveChangesAsync()` | 1 lệnh SQL, `UPDATE` **mọi cột**; id không tồn tại → **exception** (bẫy 4.B) |
| **`ExecuteUpdateAsync` / `ExecuteDeleteAsync`** (EF 7+) | `_db.Todos.Where(t => t.Id == id).ExecuteDeleteAsync()` | 1 lệnh SQL chạy **ngay**, bỏ qua Change Tracker và `SaveChanges`; trả số dòng ảnh hưởng |

Bài này dùng: PUT → tracked (dễ đọc, có 404 tự nhiên); DELETE → `ExecuteDeleteAsync` (một lệnh, vẫn biết 404).

### D. Vòng đời migration (buổi 23)

| Lệnh (chạy trong thư mục project) | Làm gì |
|---|---|
| `dotnet ef migrations add <Tên>` | So model hiện tại với `ModelSnapshot` → sinh file migration (`Up` / `Down`) + cập nhật snapshot. **Chưa đụng database** |
| `dotnet ef migrations list` | Liệt kê migration, cái chưa áp dụng có `(Pending)` |
| `dotnet ef database update` | Chạy `Up` của mọi migration chưa áp dụng, ghi vào `__EFMigrationsHistory` |
| `dotnet ef database update <Tên>` | **Rollback**: chạy `Down` của các migration **sau** `<Tên>`, xóa chúng khỏi `__EFMigrationsHistory` |
| `dotnet ef database update 0` | Rollback hết — chỉ còn các bảng hệ thống |
| `dotnet ef migrations remove` | Xóa file migration **cuối cùng** + khôi phục snapshot. Từ chối nếu migration đó đã áp dụng vào database |
| `dotnet ef migrations script` | Sinh file SQL — cách deploy migration lên production thường dùng |
| `dotnet ef migrations has-pending-model-changes` (EF 8+) | Kiểm tra model đã đổi mà **quên tạo migration** chưa — hợp để chạy trong CI |

Bảng hệ thống EF tạo trong database:
- `__EFMigrationsHistory`: migration nào đã chạy (kèm phiên bản EF).
- `__EFMigrationsLock` (**EF 9+**): khóa để hai tiến trình không chạy migration cùng lúc.

SQLite không hỗ trợ đủ `ALTER TABLE`: rollback một migration thêm cột → `Down` gọi `DropColumn` → EF **dựng lại bảng** (tạo `ef_temp_Todos`, chép dữ liệu, xóa bảng cũ, đổi tên) — đã thấy trong log `-v`. Dữ liệu của cột bị xóa thì **mất**.

> Quy tắc: migration **chưa** lên database dùng chung (chỉ ở máy mình) → rollback + `remove` thoải mái. Đã lên database người khác / production → **không** xóa, tạo migration mới để sửa.

### E. Dapper (buổi 24)

Dapper là tập **extension method trên `IDbConnection`** — không có `DbContext`, không Change Tracker, không migration, không LINQ. Bạn viết SQL, Dapper chạy và map từng dòng thành object.

| Method | Dùng khi | Trả về |
|---|---|---|
| `QueryAsync<T>(sql, param)` | Nhiều dòng | `IEnumerable<T>` |
| `QueryFirstOrDefaultAsync<T>` | Lấy dòng đầu, không có thì `default` | `T?` |
| `QuerySingleOrDefaultAsync<T>` | Đúng 0 hoặc 1 dòng (nhiều hơn → exception) | `T?` |
| `ExecuteAsync(sql, param)` | `INSERT` / `UPDATE` / `DELETE` | Số dòng bị ảnh hưởng |
| `ExecuteScalarAsync<T>` | Một giá trị (`COUNT(*)`, Id vừa tạo...) | `T` |

```csharp
await using var conn = new SqliteConnection(connectionString);

// Tham số: @Pattern trong SQL ↔ property Pattern của object ẩn danh → query có tham số, chống SQL injection
var categories = await conn.QueryAsync<Category>(
    "SELECT Id, Name FROM Categories WHERE Name LIKE @Pattern", new { Pattern = "%1%" });

// Truyền thẳng entity: @Title, @IsDone lấy từ property cùng tên
var rows = await conn.ExecuteAsync(
    "INSERT INTO Todos (Title, IsDone) VALUES (@Title, @IsDone)", todo);
```

- **Map theo tên cột** (không phân biệt hoa thường): cột `Title` → property `Title`. Tên khác nhau thì đặt alias `AS`.
- Connection đang đóng → Dapper tự mở rồi tự đóng sau lệnh. `await using` để dispose → connection trả về pool.
- SQLite lưu `bool` thành `INTEGER` 0/1 — Dapper tự chuyển sang `bool` (đã thử).

### F. EF Core hay Dapper? (buổi 24)

| | EF Core | Dapper |
|---|---|---|
| Viết SQL | EF sinh từ LINQ | Tự viết |
| Kiểm tra lúc compile | Có (LINQ, tên property) | Không — sai tên cột chỉ lộ ra lúc chạy |
| Change Tracker, `SaveChanges` | Có | Không — ghi bằng `ExecuteAsync` |
| Migration, quan hệ, `Include` | Có | Không (quan hệ: tự JOIN, multi-mapping `splitOn`) |
| Overhead | Lớn hơn (dựng query, tracking) | Gần như ADO.NET thuần |
| Hợp với | CRUD, nghiệp vụ nhiều bảng, team ít SQL | Query đọc phức tạp, báo cáo, chỗ cần tốc độ tối đa |

Hai cái **dùng chung được trong một project**: EF Core cho ghi + CRUD, Dapper cho vài query đọc nặng. Cùng connection với EF: `_db.Database.GetDbConnection()`.

Kết quả đo ở bước 5 (mục 3.B): phần lớn "EF chậm" đến từ **tracking**. Đọc danh sách với `AsNoTracking()`, EF chỉ chậm hơn Dapper một chút; chênh lệch rõ nhất ở query nhỏ (lấy theo id) vì EF có chi phí cố định cho mỗi `DbContext` / mỗi query.

### G. N+1 query (buổi 24)

**N+1** = 1 query lấy danh sách cha + **N** query lấy dữ liệu con, mỗi dòng cha một query. Số query tăng theo số dòng → chậm dần khi dữ liệu lớn, mỗi query thêm một vòng đi-về database.

Sinh ra khi:
- Query **trong vòng lặp** (`foreach` rồi `await _db.Todos.Where(...)`) — như `EfQueries.GetSummaryNPlusOneAsync`.
- **Lazy loading** (mục 07): truy cập navigation trong vòng lặp → mỗi lần một query, khó thấy hơn vì không có dòng query nào trong code.

Nhận biết: bật log SQL (`Microsoft.EntityFrameworkCore.Database.Command` mức `Information`), thấy **cùng một câu SQL lặp lại** với tham số khác nhau.

Cách sửa — đưa hết về **một** query:

| Cách | Khi nào | SQL |
|---|---|---|
| **Projection** `Select(c => new Dto { Total = c.Todos.Count })` | Chỉ cần vài cột / số tổng hợp | 1 query, subquery `COUNT(*)` |
| `Include(c => c.Todos)` | Cần entity con đầy đủ | 1 query `JOIN` (hoặc `AsSplitQuery` — mục 07) |
| SQL `JOIN` + `GROUP BY` (Dapper) | Báo cáo, tự kiểm soát SQL | 1 query |

SQL EF sinh cho projection (đã xem log):

```sql
SELECT "c"."Id", "c"."Name", (
    SELECT COUNT(*) FROM "Todos" AS "t" WHERE "c"."Id" = "t"."CategoryId") AS "Total", (
    SELECT COUNT(*) FROM "Todos" AS "t0" WHERE "c"."Id" = "t0"."CategoryId" AND "t0"."IsDone") AS "Done"
FROM "Categories" AS "c"
ORDER BY "c"."Id"
```

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. API Todo trên EF Core, migration và rollback (buổi 23)

Mục tiêu: **API CRUD chạy trên database thật, test đủ 4 endpoint**.

**Đã tạo sẵn** (phần khung — bạn đọc qua):
- Project `src/09_Orm_WebApi` (`OrmWebApi`, .NET 10), đã thêm vào solution, đã cài `Microsoft.EntityFrameworkCore.Sqlite` + `.Design` 10.0.14.
- `Models/TodoItem.cs` (chép từ 08), `Data/AppDbContext.cs` (constructor + `DbSet<TodoItem> Todos`).
- `appsettings.json`: connection string `TodoDb`.
- `Controllers/TodosController.cs`: constructor nhận `AppDbContext`, 5 action đang `throw new NotImplementedException()` kèm `TODO`.
- `postman/OrmWebApi.postman_collection.json`: 9 request có test, `baseUrl = http://localhost:5077`.

**Bước 1 — đăng ký `DbContext` (tự viết).** Trong `Program.cs`, chỗ `TODO (bước 1)`: `AddDbContext` + `UseSqlite` + `GetConnectionString` (mục 2.B).

**Bước 2 — migration đầu tiên (tự gõ).** Trong thư mục `src/09_Orm_WebApi`:

```powershell
dotnet ef migrations add InitialCreate
dotnet ef database update
```

Mở `Migrations/..._InitialCreate.cs` xem `Up` / `Down`. Mở `todo.db` (VS Code extension SQLite Viewer, DB Browser for SQLite...) xem có những bảng nào.

> Cảnh báo `The Entity Framework tools version '10.0.3' is older than that of the runtime '10.0.14'` là vô hại; muốn hết thì `dotnet tool update -g dotnet-ef`.

**Bước 3 — viết 5 action (tự viết).** Theo bảng mục 2.C, dùng bản **async** (`ToListAsync`, `FindAsync`, `SaveChangesAsync`...). Kết quả như mục 08: 200 / 201 + `Location` / 204 / 404.

**Bước 4 — test.** Chạy profile `http`, import collection Postman, chạy bằng Collection Runner — 9 request xanh hết. Rồi **tắt app, chạy lại**, GET danh sách.

**Bước 5 — migration thứ hai rồi rollback (tự gõ).**
1. Thêm `public int Priority { get; set; }` vào `TodoItem` → `dotnet ef migrations add AddPriority` → xem `Up` / `Down`.
2. `dotnet ef migrations list` → `dotnet ef database update` → `migrations list` lần nữa.
3. Thử `dotnet ef migrations remove` ngay lúc này.
4. Rollback: `dotnet ef database update InitialCreate` → `migrations list`.
5. `dotnet ef migrations remove` → xóa luôn property `Priority` khỏi `TodoItem` (`remove` chỉ khôi phục snapshot, không sửa code model).

**Đoán trước khi chạy:**
1. Sau bước 2, `todo.db` có những bảng nào?
2. Bước 4: tắt app chạy lại, GET danh sách còn dữ liệu không? Id của item tạo tiếp theo bắt đầu từ đâu?
3. Bước 5.3: `migrations remove` khi `AddPriority` đã áp dụng — chuyện gì xảy ra?
4. Bước 5.4: rollback xong, cột `Priority` và dữ liệu trong cột đó ra sao? `migrations list` hiện gì?
5. Đổi PUT thành `input.Id = id; _db.Todos.Update(input); await _db.SaveChangesAsync();` (không tìm trước) rồi PUT id `99999` — nhận gì?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. `Todos`, `__EFMigrationsHistory`, `__EFMigrationsLock` và `sqlite_sequence` (bảng nội bộ SQLite lưu giá trị `AUTOINCREMENT`).
2. Còn — dữ liệu nằm trong file. Id tiếp tục tăng từ giá trị lớn nhất **từng có** (kể cả item đã xóa) — `AUTOINCREMENT` không dùng lại Id.
3. Bị từ chối: `The migration '..._AddPriority' has already been applied to the database. Revert it and try again. If the migration has been applied to other databases, consider reverting its changes using a new migration instead.`
4. `Down` chạy `DropColumn` → SQLite dựng lại bảng, cột `Priority` biến mất cùng dữ liệu của nó. `migrations list`: `InitialCreate`, `AddPriority (Pending)` — file vẫn còn, chỉ database lùi lại.
5. **500** `DbUpdateConcurrencyException: The database operation was expected to affect 1 row(s), but actually affected 0 row(s)` — `Update()` không kiểm tra tồn tại, `UPDATE ... WHERE "Id" = 99999` không khớp dòng nào. (Nhớ trả code về cách tracked sau khi thử.)

</details>

### B. Dapper, sửa N+1 và đo hiệu năng (buổi 24)

Mục tiêu: **bảng so sánh thời gian chạy giữa EF Core và Dapper**.

**Đã tạo sẵn:**
- Package `Dapper` 2.1.86.
- Entity `Category` (1 – n `TodoItem`), `TodoItem` thêm `CategoryId` (nullable) + navigation `Category` (`[JsonIgnore]`), `DbSet<Category> Categories`.
- `Models/CategorySummary.cs`: kết quả thống kê (`Id`, `Name`, `Total`, `Done`).
- `Data/EfQueries.cs`: danh sách, theo id, **thống kê N+1** đã viết sẵn; `GetSummaryAsync` là `TODO`.
- `Data/DapperQueries.cs`: `CreateConnection()` sẵn; 3 method `TODO`.
- `Controllers/CategoriesController.cs`: `GET api/categories/summary` đang gọi bản N+1.
- `Controllers/DevController.cs`: `POST api/dev/seed` — **xóa sạch** Todos / Categories rồi sinh 50 × 40 = 2000 todo.
- `Controllers/BenchController.cs`: `GET api/bench?iterations=100` — chạy mỗi cách một lần nháp rồi đo trung bình, mỗi lần một scope mới (như một request). Method nào chưa viết hiện `"chưa viết"`.
- `EfQueries`, `DapperQueries` đã đăng ký Scoped trong `Program.cs`; request mẫu trong `OrmWebApi.http`.

**Bước 1 — migration (tự gõ).** `dotnet ef migrations add AddCategory` → đọc `Up` (thêm cột, tạo bảng, index, foreign key) → `dotnet ef database update`.

**Bước 2 — thấy N+1.** Chạy app, gọi `POST api/dev/seed`, rồi `GET api/categories/summary`. Đếm số lệnh `Executed DbCommand` trong console.

**Bước 3 — sửa N+1 bằng EF (tự viết).** Viết `EfQueries.GetSummaryAsync` bằng projection (mục 2.G), đổi `CategoriesController` sang gọi nó. Gọi lại endpoint: JSON giống hệt, log còn mấy query?

**Bước 4 — Dapper (tự viết).** Viết 3 method trong `DapperQueries`:
- `GetAllTodosAsync`: `SELECT` mọi cột của `Todos`, `ORDER BY Id`.
- `GetTodoByIdAsync`: `WHERE Id = @Id`, tham số `new { Id = id }`.
- `GetSummaryAsync`: `Categories LEFT JOIN Todos` + `GROUP BY`, alias cột `AS Total`, `AS Done` cho khớp `CategorySummary`. Gợi ý `Done`: `IsDone` là 0/1 → `SUM`; category không có todo thì `SUM` ra `NULL` → `COALESCE(..., 0)`.

**Bước 5 — đo.**
1. Tắt log SQL: thêm `"Microsoft.EntityFrameworkCore.Database.Command": "Warning"` vào `LogLevel` trong `appsettings.Development.json` (không cần restart — config tự reload, mục 08).
2. Chạy bản Release: `dotnet run -c Release` (trong thư mục project).
3. Gọi `GET api/bench?iterations=100` **hai lần**, lấy số của lần thứ hai (lần đầu còn ấm máy).
4. Điền bảng:

| Kịch bản | Số dòng | EF Core tracking (ms) | EF Core AsNoTracking (ms) | Dapper (ms) |
|---|---|---|---|---|
| Danh sách todo | 2000 | 4.35 | 2.32 | 1.98 |
| Todo theo id | 1 | — | 0.161 | 0.023 |
| Thống kê category — N+1 | 50 | — | 6.61 | — |
| Thống kê category — 1 query | 50 | — | 0.542 | 0.438 |

**Đoán trước khi chạy:**
1. Bước 2: endpoint thống kê với 50 category chạy bao nhiêu câu SQL?
2. Danh sách 2000 todo: xếp hạng EF tracking, EF `AsNoTracking`, Dapper. Chênh nhau nhiều không?
3. Thống kê: bản N+1 chậm hơn bản 1 query khoảng bao nhiêu lần?
4. Bước 4: `GetSummaryAsync` quên alias (`COUNT(t.Id)` không có `AS Total`) — lỗi gì?
5. Chạy bench khi log SQL **còn bật** thì số đo thay đổi thế nào?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. **51** câu: 1 lấy danh sách category + 50 câu `SELECT ... FROM "Todos" WHERE "CategoryId" = @id`, giống hệt nhau trừ tham số. Bước 3 xong còn **1**.
2. Xem bảng ở bước 5 (đo trên project này: Release, tắt log, `iterations=100`, lần chạy thứ ba — máy khác sẽ ra số khác, quan trọng là **tỉ lệ**):
   - EF tracking chậm nhất, khoảng **gấp đôi** `AsNoTracking` — phải tạo snapshot và đăng ký 2000 entity vào Change Tracker. (Lúc soạn bài có lần đo ra gấp ~6 — số đo dao động theo GC, nên luôn chạy nhiều lần.)
   - `AsNoTracking` chỉ chậm hơn Dapper khoảng **15%** với danh sách lớn.
   - Query nhỏ (theo id) chênh nhiều nhất về tỉ lệ (~7 lần: 0.16 vs 0.02 ms) — chi phí cố định của EF (tạo `DbContext`, dựng query) lớn so với bản thân query. Nhưng đều dưới 1 ms.
3. Khoảng **12 lần** (6.6 vs 0.54 ms), và càng nhiều category càng tệ — N+1 tăng tuyến tính theo số dòng, bản 1 query gần như không đổi.
4. **Không lỗi gì** — cột không khớp tên property nào thì Dapper bỏ qua, `Total` giữ giá trị mặc định `0` (bẫy 4.H).
5. Chậm đi khoảng **gấp đôi** ở các kịch bản EF — ghi log ra console tốn thời gian hơn cả query. Dapper không bị ảnh hưởng vì không đi qua logging của EF → so sánh bị lệch (bẫy 4.F).

</details>

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Inject `DbContext` vào service Singleton (buổi 23)

- **Vấn đề**: giữ thói quen mục 08 — `AddSingleton<TodoRepository>()` nhận `AppDbContext` qua constructor → app không khởi động (Development): `Cannot consume scoped service 'AppDbContext' from singleton 'TodoRepository'` (đã thử). Ở Production không có kiểm tra này → một `DbContext` dùng chung cho mọi request (captive dependency).
- **Best Practice**: service dùng `DbContext` đăng ký **Scoped** (`AddScoped`). Chi tiết lifetime ở buổi 25.

### B. `Update()` với entity tự tạo cho id không tồn tại (buổi 23)

- **Vấn đề**: `_db.Todos.Update(input)` không kiểm tra id có trong database → `SaveChanges` ném `DbUpdateConcurrencyException` → client nhận **500** thay vì 404. Ngoài ra `UPDATE` ghi đè **mọi cột** bằng dữ liệu client gửi.
- **Best Practice**: tìm trước (`FindAsync`) → 404 nếu không có → gán từng property cho phép sửa. Hoặc `ExecuteUpdateAsync` rồi kiểm tra số dòng ảnh hưởng.

### C. `migrations remove` / xóa file migration đã áp dụng (buổi 23)

- **Vấn đề**: `remove` khi migration đã chạy vào database → bị từ chối. Xóa file bằng tay thì database và code lệch nhau (history có migration mà code không có, snapshot sai).
- **Best Practice**: chỉ ở máy mình: `database update <TênTrước>` rồi `migrations remove`. Đã lên database dùng chung: **không xóa**, tạo migration mới để sửa.

### D. Rollback làm mất dữ liệu (buổi 23)

- **Vấn đề**: `Down` của migration thêm cột là `DropColumn` — rollback là mất dữ liệu cột đó. Với SQLite còn dựng lại cả bảng.
- **Best Practice**: đọc `Down` trước khi rollback; database thật thì backup trước, hoặc sinh `migrations script` để review SQL.

### E. Client tự gửi `id` khi POST (buổi 23, gặp khi làm bài)

- **Vấn đề**: POST thẳng entity vào `Add()`. Body có `"id": 50` → EF thấy khóa khác 0 nên `INSERT` đúng Id 50 (client chọn được Id); `"id": 1` đã tồn tại → `DbUpdateException` (UNIQUE constraint) → **500** (đã thử). Mục 08 không gặp vì `TodoStore.Add` tự gán Id mới.
- **Best Practice**: gán `todo.Id = 0` trước `Add()` để database tự sinh. Cách chuẩn hơn: nhận **DTO** không có trường `Id` (vd. `CreateTodoRequest { Title }`) rồi map sang entity — client không gửi được những trường không được phép (overposting).

### F. Đo hiệu năng khi log SQL còn bật / bản Debug / lần chạy đầu (buổi 24)

- **Vấn đề**: bật log SQL mức `Information`, các kịch bản EF chậm gần gấp đôi (đã thử: danh sách tracking 17.9 → 10.5 ms khi tắt log) trong khi Dapper không bị log → kết luận sai "EF chậm hơn nhiều". Lần chạy đầu còn JIT, mở connection, EF biên dịch query.
- **Best Practice**: tắt log, chạy `-c Release`, chạy nháp trước rồi mới đo, đo nhiều lần lấy trung bình. Đo nghiêm túc thì dùng **BenchmarkDotNet**.

### G. Nối chuỗi vào SQL (buổi 24)

- **Vấn đề**: `$"SELECT ... WHERE Title = '{title}'"` → gửi `title = x' OR '1'='1` là lấy được **mọi dòng** (đã thử). Dapper không tự bảo vệ chuỗi bạn tự nối.
- **Best Practice**: luôn dùng tham số `@Title` + `new { Title = title }`. EF Core an toàn với LINQ và `FromSql($"...")` (tự thành tham số), nhưng `FromSqlRaw` với chuỗi tự nối thì cũng dính.

### H. Tên cột không khớp tên property (buổi 24)

- **Vấn đề**: Dapper map theo tên; cột không khớp property nào thì bị **bỏ qua im lặng** — property giữ giá trị mặc định (`0`, `""`), không exception (đã thử). Lỗi chỉ lộ ra khi dữ liệu sai.
- **Best Practice**: đặt alias `AS TenProperty` cho cột tính toán; viết rõ danh sách cột thay vì `SELECT *`; kiểm tra kết quả bằng test.

### I. Map vào `record` / constructor với SQLite (buổi 24)

- **Vấn đề**: `record CategorySummary(int Id, string Name, int Total, int Done)` → `InvalidOperationException: A parameterless default constructor or one matching signature (System.Int64 Id, System.String Name, System.Int64 Total, System.Int64 Done) is required` (đã thử). SQLite trả mọi số nguyên là `Int64`; khi map qua constructor, Dapper đòi **đúng kiểu**.
- **Best Practice**: với SQLite, dùng class có property `{ get; set; }` (Dapper tự chuyển `Int64` → `int`) — như `CategorySummary` đã tạo sẵn; hoặc khai báo tham số constructor là `long`. SQL Server trả `int` cho cột `INT` nên ít gặp.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1 (buổi 23): Vì sao `DbContext` đăng ký Scoped, không Singleton như `TodoStore` của mục 08?**

- **Trả lời**:
  - `DbContext` không thread-safe, và Change Tracker giữ mọi entity đã nạp — dùng chung cả app thì lỗi khi nhiều request chạy song song, bộ nhớ phình, dữ liệu cũ.
  - Scoped = mỗi request một context: nạp → sửa → `SaveChanges` một lần (unit of work), hết request thì dispose. `TodoStore` dùng chung được vì tự lo thread-safe và không có Change Tracker.

**Câu hỏi 2 (buổi 23): Rollback migration thế nào? Khi nào được `migrations remove`, khi nào phải tạo migration mới?**

- **Trả lời**:
  - `dotnet ef database update <MigrationTrước>` chạy `Down` của các migration phía sau (`update 0` để lùi hết). File migration vẫn còn, chỉ database lùi lại.
  - `migrations remove` chỉ dùng cho migration **chưa áp dụng** (rollback trước). Migration đã lên database dùng chung / production thì không xóa — tạo migration mới để sửa.

**Câu hỏi 3 (buổi 23): Cập nhật bằng cách "tìm rồi gán property", bằng `Update()` và bằng `ExecuteUpdateAsync` khác nhau thế nào?**

- **Trả lời**:
  - Tìm rồi gán: 2 lệnh SQL, biết được không tồn tại (404), chỉ `UPDATE` cột đã đổi, chỉ sửa property cho phép.
  - `Update()`: 1 lệnh, `UPDATE` mọi cột theo object client gửi, id không có → `DbUpdateConcurrencyException`.
  - `ExecuteUpdateAsync`: 1 lệnh chạy ngay, bỏ qua Change Tracker / `SaveChanges`, trả số dòng ảnh hưởng — hợp cập nhật hàng loạt.

**Câu hỏi 4 (buổi 24): N+1 là gì? Nhận biết và sửa thế nào?**

- **Trả lời**:
  - 1 query lấy danh sách cha rồi thêm 1 query cho **mỗi** dòng để lấy dữ liệu con → N+1 query, tăng theo số dòng. Thường do query trong vòng lặp hoặc lazy loading.
  - Nhận biết: log SQL thấy cùng một câu lặp lại với tham số khác nhau. Sửa: gom về một query — projection `Select` (cần số tổng hợp / vài cột), `Include` (cần entity con), hoặc SQL `JOIN` + `GROUP BY`.

**Câu hỏi 5 (buổi 24): Khi nào chọn Dapper, khi nào chọn EF Core?**

- **Trả lời**:
  - EF Core: CRUD và nghiệp vụ nhiều bảng — có LINQ kiểm tra lúc compile, Change Tracker, migration, quan hệ.
  - Dapper: query đọc phức tạp, báo cáo, chỗ cần tốc độ tối đa — tự viết SQL, overhead gần như ADO.NET, nhưng không kiểm tra lúc compile và không có tracking / migration.
  - Dùng chung được: EF cho ghi, Dapper cho vài query đọc nặng. Đo thật: phần lớn chênh lệch đến từ tracking — `AsNoTracking` đã gần bằng Dapper.

**Câu hỏi 6 (buổi 24): Viết SQL với Dapper làm sao tránh SQL injection?**

- **Trả lời**:
  - Không nối chuỗi giá trị vào SQL; dùng tham số `@Ten` trong SQL và truyền object `new { Ten = ... }`. Dapper gửi giá trị dưới dạng parameter → database coi là dữ liệu, không phải lệnh SQL.

---

## 6. Các buổi trong mục

- [x] **Buổi 23:** Nối API Todo với EF Core + SQLite, bỏ in-memory; thực hành thêm và rollback migration *(mục 2.A–D, 3.A, 4.A–E)*
- [x] **Buổi 24:** Dapper — viết lại vài query, đo hiệu năng so với EF Core, tối ưu một endpoint bị N+1 *(🟡 Nên học · mục 2.E–G, 3.B, 4.F–I)*
