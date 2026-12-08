# ORM trong Web API: EF Core và Dapper — Sổ tay tra cứu (Mục 09)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md).
>
> Phiên bản: .NET 10, EF Core 10.0.14, Dapper 2.1.86, SQLite. SQL trong sổ tay là **SQLite**, có ghi chú khác biệt SQL Server / PostgreSQL. Entity dùng trong ví dụ là `TodoItem` và `Category` (1 category – n todo) của mục này. Nền tảng EF: [mục 06](../06_EFCore_Basics/CHEATSHEET.md), [mục 07](../07_EFCore_Advanced/CHEATSHEET.md).

## Mục lục

- [1. DbContext trong DI](#1-dbcontext-trong-di)
- [2. CRUD Web API async với EF Core](#2-crud-web-api-async-với-ef-core)
- [3. Chiến lược cập nhật và xóa](#3-chiến-lược-cập-nhật-và-xóa)
- [4. Xử lý lỗi database trong API](#4-xử-lý-lỗi-database-trong-api)
- [5. Migration trong vòng đời ứng dụng](#5-migration-trong-vòng-đời-ứng-dụng)
- [6. Dapper](#6-dapper)
- [7. EF Core hay Dapper](#7-ef-core-hay-dapper)
- [8. N+1 trong API](#8-n1-trong-api)
- [9. SQL injection](#9-sql-injection)
- [10. Đo hiệu năng](#10-đo-hiệu-năng)
- [11. Bẫy hay gặp](#11-bẫy-hay-gặp)
- [12. Câu hỏi phỏng vấn hay gặp](#12-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. DbContext trong DI

### 1.1 Đăng ký

**Cú pháp** (code thật của mục)
```json
// appsettings.json
"ConnectionStrings": {
  "TodoDb": "Data Source=todo.db"
}
```

```csharp
// Program.cs
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("TodoDb")));

// AppDbContext nhận options qua constructor — không còn OnConfiguring
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<TodoItem> Todos => Set<TodoItem>();
    public DbSet<Category> Categories => Set<Category>();
}
```

| Provider | Package | Connection string mẫu |
|---|---|---|
| SQLite | `Microsoft.EntityFrameworkCore.Sqlite` | `Data Source=todo.db` |
| SQL Server | `Microsoft.EntityFrameworkCore.SqlServer` | `Server=localhost;Database=Todo;Trusted_Connection=True;TrustServerCertificate=True` |
| PostgreSQL | `Npgsql.EntityFrameworkCore.PostgreSQL` | `Host=localhost;Port=5432;Database=todo;Username=postgres;Password=...` |

> `GetConnectionString("TodoDb")` = `Configuration["ConnectionStrings:TodoDb"]` → ghi đè được bằng biến môi trường `ConnectionStrings__TodoDb`, user-secrets... Mật khẩu thật không để trong `appsettings.json`.

### 1.2 Lifetime: vì sao Scoped

- `DbContext` **không thread-safe** → không dùng chung giữa các request chạy song song.
- Change Tracker giữ mọi entity đã nạp → sống lâu thì phình bộ nhớ, dữ liệu cũ.
- Một request = một **unit of work**: nạp → sửa → `SaveChanges` → hết request DI dispose context, connection về pool.

```mermaid
sequenceDiagram
    participant C as Client
    participant K as Kestrel / DI
    participant Ctl as TodosController
    participant Ctx as AppDbContext
    participant DB as SQLite
    C->>K: PUT /api/todos/5
    K->>K: tạo scope cho request
    K->>Ctx: new AppDbContext(options)
    K->>Ctl: new TodosController(ctx)
    Ctl->>Ctx: FirstOrDefaultAsync(id 5)
    Ctx->>DB: SELECT ... WHERE Id = @id
    Ctl->>Ctx: SaveChangesAsync()
    Ctx->>DB: UPDATE Todos SET ...
    Ctl-->>C: 204 No Content
    K->>Ctx: Dispose khi hết scope
```

| Service dùng `DbContext` đăng ký | Kết quả |
|---|---|
| `AddScoped` | Đúng — cùng scope với context |
| `AddTransient` | Được — nhận context của scope hiện tại |
| `AddSingleton` | **Sai** — captive dependency. Development: `Cannot consume scoped service 'AppDbContext' from singleton ...` |

### 1.3 Dùng DbContext ngoài request

```csharp
// BackgroundService / Singleton: tự tạo scope
public class CleanupJob(IServiceScopeFactory scopeFactory) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await using (var scope = scopeFactory.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await db.Todos.Where(t => t.IsDone).ExecuteDeleteAsync(ct);
            }
            await Task.Delay(TimeSpan.FromHours(1), ct);
        }
    }
}
```

| Cách | Dùng khi |
|---|---|
| `IServiceScopeFactory.CreateAsyncScope()` | Background job, cần cả các service scoped khác |
| `IDbContextFactory<T>` (`AddDbContextFactory`) | Cần nhiều context song song, Blazor Server |
| `AddDbContextPool<T>` | Tải cao, tái dùng instance context |

### 1.4 `dotnet ef` lấy DbContext từ đâu

Tool build project, chạy phần builder của `Program.cs` để lấy `AppDbContext` từ DI → không cần `IDesignTimeDbContextFactory`. Cần package `Microsoft.EntityFrameworkCore.Design` ở startup project.

---

## 2. CRUD Web API async với EF Core

### 2.1 Bảng tóm tắt

| Endpoint | EF Core | SQL (SQLite) | Kết quả |
|---|---|---|---|
| `GET /api/todos` | `AsNoTracking().OrderBy(t => t.Id).ToListAsync()` | `SELECT ... ORDER BY "Id"` | 200 + list |
| `GET /api/todos/5` | `FindAsync(id)` / `FirstOrDefaultAsync` | `SELECT ... WHERE "Id" = @id LIMIT 1` | 200 / 404 |
| `POST /api/todos` | `Add(todo)` + `SaveChangesAsync()` | `INSERT ... RETURNING "Id"` | 201 + `Location` |
| `PUT /api/todos/5` | tìm → gán property → `SaveChangesAsync()` | `UPDATE ... SET <cột đổi>` | 204 / 404 |
| `DELETE /api/todos/5` | `Where(...).ExecuteDeleteAsync()` | `DELETE ... WHERE "Id" = @id` | 204 / 404 |

### 2.2 Controller (code thật của mục)

```csharp
[ApiController]
[Route("api/[controller]")]
public class TodosController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<TodoItem>>> GetAll(CancellationToken ct)
        => await db.Todos.AsNoTracking().OrderBy(t => t.Id).ToListAsync(ct);

    [HttpGet("{id:int}")]
    public async Task<ActionResult<TodoItem>> GetById(int id)
    {
        var todo = await db.Todos.FindAsync(id);
        return todo is null ? NotFound() : todo;
    }

    [HttpPost]
    public async Task<ActionResult<TodoItem>> Add(TodoItem todo)
    {
        todo.Id = 0;                         // không cho client chọn Id
        db.Todos.Add(todo);
        await db.SaveChangesAsync();         // todo.Id đã có giá trị
        return CreatedAtAction(nameof(GetById), new { id = todo.Id }, todo);
    }
}
```

```csharp
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, TodoItem input)
    {
        var existing = await db.Todos.FirstOrDefaultAsync(x => x.Id == id);
        if (existing is null) return NotFound();

        existing.Title = input.Title;        // chỉ gán property được phép sửa
        existing.IsDone = input.IsDone;
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var deleted = await db.Todos.Where(x => x.Id == id).ExecuteDeleteAsync();
        return deleted == 0 ? NotFound() : NoContent();
    }
```

### 2.3 DTO thay vì entity

Nhận entity trực tiếp → client gửi được mọi trường (`id`, `categoryId`...) = **overposting**; trả entity → lộ cột nội bộ, vòng lặp navigation khi serialize.

```csharp
public record CreateTodoRequest(string Title, int? CategoryId);
public record TodoResponse(int Id, string Title, bool IsDone);

[HttpPost]
public async Task<ActionResult<TodoResponse>> Create(CreateTodoRequest req)
{
    var todo = new TodoItem { Title = req.Title, CategoryId = req.CategoryId };
    db.Todos.Add(todo);
    await db.SaveChangesAsync();
    var res = new TodoResponse(todo.Id, todo.Title, todo.IsDone);
    return CreatedAtAction(nameof(GetById), new { id = todo.Id }, res);
}
```

### 2.4 Phân trang và lọc

```csharp
[HttpGet("paged")]
public async Task<IActionResult> GetPaged(int page = 1, int size = 20, bool? done = null)
{
    size = Math.Clamp(size, 1, 100);
    var query = db.Todos.AsNoTracking();
    if (done is not null) query = query.Where(t => t.IsDone == done);

    var total = await query.CountAsync();
    var items = await query.OrderBy(t => t.Id)
        .Skip((page - 1) * size).Take(size)
        .Select(t => new TodoResponse(t.Id, t.Title, t.IsDone))
        .ToListAsync();
    return Ok(new { total, page, size, items });
}
```

> Luôn dùng API **async** (`ToListAsync`, `SaveChangesAsync`...) trong web: chờ I/O không giữ thread pool. Truyền `CancellationToken` để hủy query khi client ngắt kết nối.

---

## 3. Chiến lược cập nhật và xóa

| Cách | Viết | SQL | Không tồn tại | Ghi chú |
|---|---|---|---|---|
| **Tracked** | `FindAsync` → gán → `SaveChangesAsync` | SELECT + `UPDATE` cột đổi | Biết → 404 | Dễ đọc, chỉ sửa field cho phép. Dùng cho PUT |
| **`Update(entity)`** | `db.Todos.Update(input)` → `SaveChangesAsync` | `UPDATE` **mọi cột** | `DbUpdateConcurrencyException` → 500 | Ghi đè cả cột client không gửi |
| **`Attach` + `IsModified`** | `Attach(new TodoItem { Id = id })` + đánh dấu cột | `UPDATE` cột chọn | Exception như trên | Cập nhật một phần không SELECT |
| **`ExecuteUpdateAsync`** | `Where(...).ExecuteUpdateAsync(s => s.SetProperty(...))` | 1 `UPDATE` chạy ngay | Trả `0` → 404 | Bỏ qua Change Tracker, interceptor; hợp hàng loạt |

```csharp
// PATCH /api/todos/5/done — một lệnh, vẫn biết 404
var rows = await db.Todos.Where(t => t.Id == id)
    .ExecuteUpdateAsync(s => s.SetProperty(t => t.IsDone, true));
return rows == 0 ? NotFound() : NoContent();
```

| Xóa | SQL | Ghi chú |
|---|---|---|
| `FindAsync` → `Remove` → `SaveChangesAsync` | SELECT + DELETE | Cascade với con đang track, chạy interceptor (soft delete, audit) |
| `Where(...).ExecuteDeleteAsync()` | 1 DELETE | Nhanh, trả số dòng; chỉ cascade ở mức DB |

---

## 4. Xử lý lỗi database trong API

| Exception | Khi nào | Trả về |
|---|---|---|
| `DbUpdateConcurrencyException` | `UPDATE/DELETE` ảnh hưởng 0 dòng (không tồn tại, hoặc concurrency token lệch) | 404 hoặc 409 |
| `DbUpdateException` (inner: lỗi UNIQUE) | Trùng khóa / unique index | 409 Conflict |
| `DbUpdateException` (inner: lỗi FK) | `CategoryId` không tồn tại | 400 / 422 |

```csharp
try
{
    await db.SaveChangesAsync();
}
catch (DbUpdateException ex) when (ex.InnerException is SqliteException { SqliteErrorCode: 19 })
{
    return Conflict("Dữ liệu vi phạm ràng buộc (UNIQUE / FOREIGN KEY).");
}
```

| Database | Mã lỗi unique |
|---|---|
| SQLite | `SqliteErrorCode` 19 (`SQLITE_CONSTRAINT`, gồm cả FK, NOT NULL) |
| SQL Server | `SqlException.Number` 2627 / 2601 |
| PostgreSQL | `PostgresException.SqlState` `"23505"` |

> Tốt hơn: kiểm tra trước (`AnyAsync`) để trả lỗi rõ ràng, **và** vẫn giữ unique index + bắt exception cho trường hợp 2 request chen nhau.

---

## 5. Migration trong vòng đời ứng dụng

### 5.1 Lệnh hay dùng (chạy trong thư mục project)

| Lệnh | Làm gì |
|---|---|
| `dotnet ef migrations add <Tên>` | Sinh migration từ khác biệt model ↔ snapshot. Chưa đụng DB |
| `dotnet ef migrations list` | Liệt kê, cái chưa áp dụng có `(Pending)` |
| `dotnet ef database update` | Áp dụng migration pending |
| `dotnet ef database update <Tên>` | Rollback về sau `<Tên>` (chạy `Down` các migration phía sau) |
| `dotnet ef database update 0` | Rollback hết |
| `dotnet ef migrations remove` | Xóa migration cuối **chưa áp dụng** |
| `dotnet ef migrations script -i -o migrate.sql` | Script idempotent cho production |
| `dotnet ef migrations bundle --self-contained -o efbundle` | File chạy độc lập cho pipeline |
| `dotnet ef migrations has-pending-model-changes` | CI: quên tạo migration? |

Bộ lệnh đầy đủ + cơ chế snapshot: [mục 06 — 10](../06_EFCore_Basics/CHEATSHEET.md#10-migrations).

### 5.2 Áp migration ở đâu

```mermaid
flowchart LR
    A["Dev sửa entity"] --> B["migrations add"]
    B --> C["Commit + PR"]
    C --> D["CI: build + has-pending-model-changes"]
    D --> E["Tạo artefact: script -i hoặc bundle"]
    E --> F["Deploy step: chạy script / efbundle vào DB"]
    F --> G["Deploy app mới"]
```

| Cách | Ưu | Nhược | Dùng khi |
|---|---|---|---|
| `dotnet ef database update` trên máy dev | Nhanh | Cần source + SDK | Local |
| `Database.MigrateAsync()` lúc app khởi động | Đơn giản, tự động | App cần quyền DDL; nhiều instance tranh nhau; lỗi migrate = app không lên | Dev, demo, app 1 instance |
| `migrations script -i` | DBA review được SQL, chạy lại an toàn | Thêm bước thủ công/pipeline | Production có DBA |
| `migrations bundle` | Một file chạy, không cần SDK | Vẫn cần quyền DDL lúc deploy | CI/CD tự động |

```csharp
// Chỉ tự migrate ở Development
if (app.Environment.IsDevelopment())
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
}
```

```powershell
./efbundle --connection "Data Source=/data/todo.db"
```

### 5.3 Quy tắc rollback

- Migration **chưa** lên DB dùng chung → `database update <TênTrước>` + `migrations remove` thoải mái.
- **Đã** lên DB người khác / production → không xóa, tạo migration mới để sửa.
- Đọc `Down` trước khi rollback: `DropColumn` = **mất dữ liệu cột**. SQLite không `ALTER` đủ → EF dựng lại cả bảng (`ef_temp_Todos`).
- Bảng hệ thống: `__EFMigrationsHistory` (đã chạy gì), `__EFMigrationsLock` (EF 9+, chống migrate song song).

---

## 6. Dapper

Micro-ORM: tập **extension method trên `IDbConnection`**. Bạn viết SQL, Dapper gửi tham số và map cột → property (theo tên, không phân biệt hoa thường). Không Change Tracker, không migration, không LINQ.

```powershell
dotnet add package Dapper --version 2.1.86
```

### 6.1 Các method

| Method | 0 dòng | 1 dòng | Nhiều dòng | Trả về |
|---|---|---|---|---|
| `QueryAsync<T>` | Rỗng | 1 phần tử | Tất cả | `IEnumerable<T>` |
| `QueryFirstAsync<T>` | Exception | Dòng đó | Dòng đầu | `T` |
| `QueryFirstOrDefaultAsync<T>` | `default` | Dòng đó | Dòng đầu | `T?` |
| `QuerySingleAsync<T>` | Exception | Dòng đó | Exception | `T` |
| `QuerySingleOrDefaultAsync<T>` | `default` | Dòng đó | **Exception** | `T?` |
| `ExecuteAsync` | — | — | — | Số dòng bị ảnh hưởng |
| `ExecuteScalarAsync<T>` | — | — | — | Cột đầu dòng đầu |
| `QueryMultipleAsync` | — | — | — | Đọc nhiều result set |

### 6.2 Query cơ bản (code thật của mục)

```csharp
public class DapperQueries(IConfiguration configuration)
{
    private readonly string _cs = configuration.GetConnectionString("TodoDb")!;

    private SqliteConnection CreateConnection() => new(_cs);

    public async Task<List<TodoItem>> GetAllTodosAsync()
    {
        await using var conn = CreateConnection();   // đóng → Dapper tự mở/đóng
        var sql = "SELECT Id, Title, IsDone, CategoryId FROM Todos ORDER BY Id";
        return (await conn.QueryAsync<TodoItem>(sql)).ToList();
    }

    public async Task<TodoItem?> GetTodoByIdAsync(int id)
    {
        await using var conn = CreateConnection();
        return await conn.QuerySingleOrDefaultAsync<TodoItem>(
            "SELECT Id, Title, IsDone, CategoryId FROM Todos WHERE Id = @Id", new { Id = id });
    }
}
```

### 6.3 Ghi dữ liệu

```csharp
// INSERT lấy Id vừa tạo
var newId = await conn.ExecuteScalarAsync<long>(
    "INSERT INTO Todos (Title, IsDone) VALUES (@Title, @IsDone) RETURNING Id", todo);

// UPDATE / DELETE → số dòng
var rows = await conn.ExecuteAsync(
    "UPDATE Todos SET IsDone = @IsDone WHERE Id = @Id", new { Id = 5, IsDone = true });

// Truyền list → chạy lệnh 1 lần cho mỗi phần tử (không phải bulk insert)
var count = await conn.ExecuteAsync(
    "INSERT INTO Categories (Name) VALUES (@Name)",
    new[] { new { Name = "Work" }, new { Name = "Home" } });
```

| Lấy Id vừa INSERT | Cú pháp |
|---|---|
| SQLite (3.35+), PostgreSQL | `INSERT ... RETURNING Id` |
| SQL Server | `INSERT ... OUTPUT INSERTED.Id VALUES ...` hoặc `; SELECT CAST(SCOPE_IDENTITY() AS int)` |

### 6.4 Tham số

```csharp
// Object ẩn danh / entity: @Ten ↔ property Ten
await conn.QueryAsync<TodoItem>("SELECT * FROM Todos WHERE Title LIKE @Pattern", new { Pattern = "%báo cáo%" });

// IN list: Dapper tự mở rộng @Ids thành (@Ids1, @Ids2, ...)
await conn.QueryAsync<TodoItem>("SELECT * FROM Todos WHERE Id IN @Ids", new { Ids = new[] { 1, 2, 3 } });

// DynamicParameters: thêm kiểu, hướng (output chỉ có ở SQL Server / stored procedure)
var p = new DynamicParameters();
p.Add("Done", true, DbType.Boolean);
var done = await conn.QueryAsync<TodoItem>("SELECT * FROM Todos WHERE IsDone = @Done", p);

// Stored procedure (SQL Server / PostgreSQL)
await conn.QueryAsync<TodoItem>("dbo.GetTodos", new { CategoryId = 1 }, commandType: CommandType.StoredProcedure);
```

> PostgreSQL với Npgsql: `IN @Ids` vẫn chạy, nhưng cách tự nhiên là `WHERE id = ANY(@Ids)` truyền thẳng mảng.

### 6.5 Multi-mapping (JOIN → nhiều object)

`splitOn` = tên cột **bắt đầu** object thứ hai (mặc định `"Id"`).

```csharp
var sql = """
    SELECT t.Id, t.Title, t.IsDone, t.CategoryId, c.Id, c.Name
    FROM Todos t
    JOIN Categories c ON c.Id = t.CategoryId
    """;
var todos = await conn.QueryAsync<TodoItem, Category, TodoItem>(
    sql,
    (todo, category) => { todo.Category = category; return todo; },
    splitOn: "Id");
```

```mermaid
flowchart LR
    R["Dòng: t.Id, t.Title, t.IsDone, t.CategoryId | c.Id, c.Name"] -->|"cột trước splitOn"| A["TodoItem"]
    R -->|"từ cột Id thứ hai"| B["Category"]
    A --> M["map: todo.Category = category"]
    B --> M
```

### 6.6 Nhiều result set

```csharp
using var multi = await conn.QueryMultipleAsync(
    "SELECT COUNT(*) FROM Todos; SELECT Id, Name FROM Categories ORDER BY Id;");
var total = await multi.ReadSingleAsync<int>();
var categories = (await multi.ReadAsync<Category>()).ToList();
```

### 6.7 Transaction

```csharp
await using var conn = CreateConnection();
await conn.OpenAsync();                              // transaction cần connection mở sẵn
await using var tx = await conn.BeginTransactionAsync();

await conn.ExecuteAsync("INSERT INTO Categories (Name) VALUES (@Name)", new { Name = "Mới" }, tx);
await conn.ExecuteAsync("UPDATE Todos SET CategoryId = NULL WHERE CategoryId = @Id", new { Id = 3 }, tx);

await tx.CommitAsync();                              // không commit → dispose tự rollback
```

> Quên truyền `tx` vào lệnh khi đã mở transaction → provider báo lỗi (SQL Server) hoặc lệnh chạy ngoài ý muốn. Luôn truyền tham số `transaction`.

### 6.8 Quy tắc map

| Tình huống | Kết quả |
|---|---|
| Cột `Title` ↔ property `Title` / `title` | Map (không phân biệt hoa thường) |
| Cột tính toán không có alias (`COUNT(t.Id)`) | **Bỏ qua im lặng** → property giữ `0` → đặt `AS Total` |
| Cột `snake_case` (`is_done`) ↔ `IsDone` | Không map → alias, hoặc `DefaultTypeMap.MatchNamesWithUnderscores = true;` |
| SQLite trả số nguyên là `Int64`, map vào class `int` | Tự chuyển |
| SQLite `Int64` map vào `record (int Id, ...)` qua constructor | **Lỗi** — constructor cần đúng kiểu → dùng class `{ get; set; }` hoặc tham số `long` |
| `bool` lưu `INTEGER 0/1` (SQLite) | Tự chuyển sang `bool` |

### 6.9 Dùng chung với EF Core

```csharp
using Microsoft.EntityFrameworkCore.Storage;   // GetDbTransaction()

var conn = db.Database.GetDbConnection();   // cùng connection với DbContext (không dispose nó)
var tx = db.Database.CurrentTransaction?.GetDbTransaction();
var list = await conn.QueryAsync<CategorySummary>(sql, transaction: tx);
```

---

## 7. EF Core hay Dapper

| | EF Core | Dapper |
|---|---|---|
| Viết SQL | EF sinh từ LINQ | Tự viết |
| Kiểm tra lúc compile | Có (LINQ, tên property) | Không — sai tên cột chỉ lộ lúc chạy |
| Change Tracker, `SaveChanges` | Có | Không — ghi bằng `ExecuteAsync` |
| Migration, quan hệ, `Include` | Có | Không (tự JOIN + multi-mapping) |
| Đổi database | Đổi provider, LINQ giữ nguyên | Viết lại SQL theo dialect |
| Overhead | Lớn hơn (dựng query, tracking) | Gần ADO.NET thuần |
| Hợp với | CRUD, nghiệp vụ nhiều bảng, ghi dữ liệu | Query đọc phức tạp, báo cáo, chỗ cần tốc độ tối đa |

```mermaid
flowchart TD
    Q["Cần truy cập dữ liệu"] --> W{"Ghi dữ liệu / CRUD / nghiệp vụ?"}
    W -->|"có"| EF["EF Core"]
    W -->|"không, chỉ đọc"| R{"Query phức tạp, báo cáo, cực nóng?"}
    R -->|"không"| EFN["EF Core + AsNoTracking / Select"]
    R -->|"có"| M{"Đo rồi, EF vẫn chậm hoặc SQL khó viết bằng LINQ?"}
    M -->|"có"| DP["Dapper"]
    M -->|"chưa đo"| EFN
```

> Hai cái dùng chung được trong một project: EF Core cho ghi + CRUD, Dapper cho vài query đọc nặng (CQRS kiểu nhẹ). Kết quả đo của mục: phần lớn "EF chậm" là do **tracking** — `AsNoTracking` chỉ chậm hơn Dapper ~15% với list lớn.

---

## 8. N+1 trong API

### 8.1 Dấu hiệu

1 query lấy danh sách + 1 query cho mỗi dòng. Log SQL thấy **cùng một câu lặp lại** chỉ khác tham số. Ở mục này: 50 category → **51** câu SQL.

```csharp
// N+1 (EfQueries.GetSummaryNPlusOneAsync)
var categories = await db.Categories.AsNoTracking().OrderBy(c => c.Id).ToListAsync();
foreach (var c in categories)
{
    var todos = await db.Todos.AsNoTracking().Where(t => t.CategoryId == c.Id).ToListAsync();
    // ... đếm Total, Done
}
```

### 8.2 Sửa — dữ liệu mẫu và kết quả

**Categories**

| Id | Name |
|---|---|
| 1 | Work |
| 2 | Home |
| 3 | Empty |

**Todos**

| Id | Title | IsDone | CategoryId |
|---|---|---|---|
| 1 | Viết báo cáo | 1 | 1 |
| 2 | Họp team | 0 | 1 |
| 3 | Đi chợ | 1 | 2 |

**EF Core — projection (1 query)**
```csharp
var result = await db.Categories.OrderBy(c => c.Id).Select(c => new CategorySummary
{
    Id = c.Id,
    Name = c.Name,
    Total = c.Todos.Count,
    Done = c.Todos.Count(t => t.IsDone)
}).ToListAsync();
```

```sql
-- SQL EF sinh ra
SELECT "c"."Id", "c"."Name", (
    SELECT COUNT(*) FROM "Todos" AS "t" WHERE "c"."Id" = "t"."CategoryId") AS "Total", (
    SELECT COUNT(*) FROM "Todos" AS "t0" WHERE "c"."Id" = "t0"."CategoryId" AND "t0"."IsDone") AS "Done"
FROM "Categories" AS "c"
ORDER BY "c"."Id"
```

**Dapper — JOIN + GROUP BY (1 query)**
```sql
SELECT c.Id, c.Name,
       COUNT(t.Id) AS Total,
       COALESCE(SUM(t.IsDone), 0) AS Done
FROM Categories c
LEFT JOIN Todos t ON t.CategoryId = c.Id
GROUP BY c.Id, c.Name
ORDER BY c.Id;
```

**Kết quả** (cả hai cách)

| Id | Name | Total | Done |
|---|---|---|---|
| 1 | Work | 2 | 1 |
| 2 | Home | 1 | 1 |
| 3 | Empty | 0 | 0 |

> `LEFT JOIN` để giữ category không có todo. `COUNT(*)` sẽ ra **1** cho `Empty` (đếm dòng NULL của LEFT JOIN) → phải `COUNT(t.Id)`. `SUM` trên toàn NULL ra `NULL` → `COALESCE(..., 0)`.

| Cách sửa | Khi nào |
|---|---|
| Projection `Select` | Cần vài cột / số tổng hợp — tốt nhất cho API đọc |
| `Include` | Cần entity con đầy đủ (để sửa, hoặc trả cả graph) |
| SQL `JOIN` + `GROUP BY` (Dapper) | Báo cáo, tự kiểm soát SQL |

---

## 9. SQL injection

Nối chuỗi input vào SQL → input trở thành **lệnh**. Tham số → database coi input là **dữ liệu**.

```csharp
// SAI
var sql = $"SELECT * FROM Todos WHERE Title = '{title}'";
await conn.QueryAsync<TodoItem>(sql);

// ĐÚNG
await conn.QueryAsync<TodoItem>("SELECT * FROM Todos WHERE Title = @Title", new { Title = title });
```

**Ví dụ** — `title = x' OR '1'='1`:

```sql
-- Chuỗi tự nối thành
SELECT * FROM Todos WHERE Title = 'x' OR '1'='1'
```

| Cách | Kết quả |
|---|---|
| Nối chuỗi | Trả **mọi dòng** (điều kiện luôn đúng) |
| Tham số `@Title` | 0 dòng — tìm todo có tiêu đề đúng bằng chuỗi `x' OR '1'='1` |

| API | An toàn? |
|---|---|
| EF LINQ | Có — luôn tham số hóa |
| EF `FromSql($"...")`, `ExecuteSqlAsync($"...")` | Có — giá trị nội suy thành tham số |
| EF `FromSqlRaw("..." + input)` | **Không** |
| Dapper `@Param` + object | Có |
| Dapper chuỗi tự nối / `$"..."` | **Không** — Dapper không tự bảo vệ |

> Tên bảng, tên cột, `ORDER BY` động không tham số hóa được → so với **whitelist** (`switch` trên giá trị cho phép). Validate input là lớp phụ, không thay được tham số.

---

## 10. Đo hiệu năng

### 10.1 Stopwatch (đo nhanh trong app — như `BenchController`)

```csharp
await RunInScope(run);                       // chạy nháp: JIT, mở pool, EF biên dịch query
var sw = Stopwatch.StartNew();
for (var i = 0; i < iterations; i++)
{
    await RunInScope(run);                   // mỗi lần một scope = một request
}
var avgMs = sw.Elapsed.TotalMilliseconds / iterations;
```

```csharp
// .NET 7+: không cần tạo object Stopwatch
var start = Stopwatch.GetTimestamp();
await DoWorkAsync();
var elapsed = Stopwatch.GetElapsedTime(start);
```

### 10.2 BenchmarkDotNet (đo nghiêm túc)

Tự chạy warmup, nhiều lần lặp, tính trung bình + sai số + bộ nhớ cấp phát.

```powershell
dotnet new console -n OrmBench
dotnet add package BenchmarkDotNet
dotnet run -c Release
```

```csharp
[MemoryDiagnoser]
public class TodoListBench
{
    private AppDbContext _db = null!;

    [GlobalSetup]
    public void Setup() => _db = new AppDbContext(
        new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=todo.db").Options);

    [Benchmark(Baseline = true)]
    public Task<List<TodoItem>> EfNoTracking() => _db.Todos.AsNoTracking().ToListAsync();

    [Benchmark]
    public Task<List<TodoItem>> EfTracking() => _db.Todos.ToListAsync();
}

// Program.cs
BenchmarkRunner.Run<TodoListBench>();
```

> Benchmark `EfTracking` dùng chung một `_db`: từ lần thứ 2, entity đã được track → đo sai. Benchmark tracking thật thì tạo context mới mỗi lần hoặc `ChangeTracker.Clear()`.

| Cột kết quả | Nghĩa |
|---|---|
| `Mean` | Thời gian trung bình |
| `Error` / `StdDev` | Độ dao động |
| `Ratio` | So với benchmark `Baseline` |
| `Allocated` | Bộ nhớ cấp phát mỗi lần (cần `[MemoryDiagnoser]`) |

### 10.3 Kết quả đo ở mục này

Release, tắt log SQL, `iterations=100`, SQLite, 2000 todo / 50 category:

| Kịch bản | Số dòng | EF tracking (ms) | EF AsNoTracking (ms) | Dapper (ms) |
|---|---|---|---|---|
| Danh sách todo | 2000 | 4.35 | 2.32 | 1.98 |
| Todo theo id | 1 | — | 0.161 | 0.023 |
| Thống kê — N+1 | 50 | — | 6.61 | — |
| Thống kê — 1 query | 50 | — | 0.542 | 0.438 |

Rút ra: tracking ≈ ×2; N+1 ≈ ×12 và tệ dần theo dữ liệu; EF có chi phí cố định mỗi query nên chênh lệch tỉ lệ lớn nhất ở query nhỏ (nhưng vẫn < 1 ms).

### 10.4 Quy tắc đo

| Làm | Không làm |
|---|---|
| `-c Release` | Đo bản Debug |
| Chạy nháp trước, lấy trung bình nhiều lần | Lấy số lần chạy đầu (JIT, mở connection) |
| Tắt log SQL (`Database.Command` → `Warning`) | Đo khi log console bật — EF chậm gấp đôi, Dapper không bị → so sánh lệch |
| So **tỉ lệ**, ghi rõ điều kiện đo | So số tuyệt đối giữa các máy |
| Đo trước khi tối ưu | Đoán "EF chậm" rồi viết lại bằng Dapper |

---

## 11. Bẫy hay gặp

- **Inject `DbContext` vào Singleton** — captive dependency, Development không khởi động được → service dùng context đăng ký Scoped; Singleton thì `IServiceScopeFactory` / `IDbContextFactory` ([README 4.A](README.md#a-inject-dbcontext-vào-service-singleton-buổi-23)).
- **`Update()` entity client gửi với id không tồn tại** — `DbUpdateConcurrencyException` → 500, ghi đè mọi cột → tìm trước rồi gán, hoặc `ExecuteUpdateAsync` + kiểm tra số dòng ([README 4.B](README.md#b-update-với-entity-tự-tạo-cho-id-không-tồn-tại-buổi-23)).
- **Xóa migration đã áp dụng** — `remove` bị từ chối, xóa tay thì lệch → rollback trước; đã lên DB dùng chung thì tạo migration mới ([README 4.C](README.md#c-migrations-remove--xóa-file-migration-đã-áp-dụng-buổi-23)).
- **Rollback làm mất dữ liệu** — `Down` của thêm cột là `DropColumn` → đọc `Down`, backup, review bằng `migrations script` ([README 4.D](README.md#d-rollback-làm-mất-dữ-liệu-buổi-23)).
- **Client tự gửi `id` khi POST** — EF `INSERT` đúng Id đó, trùng → 500 → `todo.Id = 0` hoặc nhận DTO không có `Id` ([README 4.E](README.md#e-client-tự-gửi-id-khi-post-buổi-23-gặp-khi-làm-bài)).
- **Đo khi log SQL bật / bản Debug / lần chạy đầu** — kết luận sai "EF chậm" → Release, tắt log, chạy nháp, BenchmarkDotNet ([README 4.F](README.md#f-đo-hiệu-năng-khi-log-sql-còn-bật--bản-debug--lần-chạy-đầu-buổi-24)).
- **Nối chuỗi vào SQL** — SQL injection → tham số `@Ten` ([README 4.G](README.md#g-nối-chuỗi-vào-sql-buổi-24)).
- **Tên cột không khớp property (Dapper)** — bỏ qua im lặng, giá trị mặc định → alias `AS`, liệt kê cột rõ ràng ([README 4.H](README.md#h-tên-cột-không-khớp-tên-property-buổi-24)).
- **Map `record` với SQLite** — `Int64` không khớp constructor `int` → class có setter hoặc tham số `long` ([README 4.I](README.md#i-map-vào-record--constructor-với-sqlite-buổi-24)).
- **Trả entity có navigation ra JSON** — vòng lặp `Category → Todos → Category`, lộ dữ liệu → DTO, hoặc `[JsonIgnore]` như `TodoItem.Category`.
- **Query không `OrderBy`** — thứ tự kết quả không được đảm bảo, phân trang sai → luôn `OrderBy` theo khóa.
- **`COUNT(*)` với `LEFT JOIN`** — category rỗng ra 1 → `COUNT(t.Id)`.
- **Gọi `.Result` / `.Wait()` trên query async** — chặn thread, nguy cơ deadlock → `await` suốt chuỗi.
- **`Task.WhenAll` nhiều query trên cùng `DbContext`** — `A second operation was started...` → tuần tự, hoặc mỗi task một context từ factory.
- **Dapper: mở transaction nhưng quên truyền `tx`** — lệnh chạy ngoài transaction / lỗi → luôn truyền `transaction: tx`.

---

## 12. Câu hỏi phỏng vấn hay gặp

**Câu 1: `DbContext` nên đăng ký lifetime gì? Vì sao?**
Scoped (mặc định của `AddDbContext`): một request = một context = một unit of work. `DbContext` không thread-safe và Change Tracker giữ mọi entity đã nạp, nên không được sống lâu hay dùng chung giữa các request.
Inject vào Singleton là captive dependency; Development báo `Cannot consume scoped service ... from singleton`. → xem [mục 1](#1-dbcontext-trong-di)

**Câu 2: Trong `BackgroundService` (Singleton) muốn dùng `DbContext` thì làm thế nào?**
Inject `IServiceScopeFactory`, mỗi lần làm việc thì `CreateAsyncScope()` rồi lấy `DbContext` từ scope đó. Cần nhiều context chạy song song thì dùng `IDbContextFactory<T>` (`AddDbContextFactory`). → xem [mục 1](#1-dbcontext-trong-di)

**Câu 3: `AsNoTracking` là gì, khi nào dùng?**
Query không đưa entity vào Change Tracker → nhanh hơn, ít bộ nhớ hơn. Dùng cho query chỉ đọc (GET list, báo cáo).
Kết quả đo ở mục này với 2000 dòng: tracking 4.35 ms, `AsNoTracking` 2.32 ms, Dapper 1.98 ms → phần lớn "EF chậm" là do tracking. → xem [mục 10](#10-đo-hiệu-năng)

**Câu 4: Vì sao API nên nhận / trả DTO thay vì entity?**
- Nhận entity → **overposting**: client gửi được cả `id`, `categoryId`… mà bạn không muốn cho sửa.
- Trả entity → lộ cột nội bộ, vòng lặp navigation khi serialize JSON (`Category → Todos → Category`).
- DTO tách hợp đồng API khỏi schema DB, đổi DB không làm vỡ client.
→ xem [mục 2](#2-crud-web-api-async-với-ef-core)

**Câu 5: Cập nhật một entity trong EF Core có những cách nào?**
- Tracked: tìm → gán property → `SaveChangesAsync`; chỉ `UPDATE` cột đổi, biết được 404. Dùng cho PUT thông thường.
- `Update(entity)`: `UPDATE` mọi cột; id không tồn tại → `DbUpdateConcurrencyException`.
- `ExecuteUpdateAsync`: một lệnh `UPDATE` chạy ngay, bỏ qua Change Tracker và interceptor, trả số dòng → hợp cập nhật hàng loạt.
→ xem [mục 3](#3-chiến-lược-cập-nhật-và-xóa)

**Câu 6: Vì sao web API nên dùng async (`ToListAsync`, `SaveChangesAsync`)? Gọi `.Result` có sao không?**
Async giải phóng thread về thread pool trong lúc chờ I/O → server phục vụ được nhiều request hơn với cùng số thread. Nên truyền `CancellationToken` để hủy query khi client ngắt.
`.Result` / `.Wait()` chặn thread, có nguy cơ deadlock và cạn thread pool → `await` suốt chuỗi. → xem [mục 2](#2-crud-web-api-async-với-ef-core)

**Câu 7: Chạy `Task.WhenAll` hai query trên cùng một `DbContext` thì sao?**
Lỗi `A second operation was started on this context instance...` vì `DbContext` không thread-safe. Sửa: chạy tuần tự, hoặc mỗi task một context riêng lấy từ `IDbContextFactory`. → xem [mục 11](#11-bẫy-hay-gặp)

**Câu 8: N+1 là gì? Phát hiện và sửa thế nào?**
1 query lấy danh sách + 1 query cho mỗi dòng. Dấu hiệu: log SQL thấy cùng một câu lặp lại chỉ khác tham số. Ở mục này 50 category → 51 câu SQL, chậm ~×12 so với 1 query (6.61 ms vs 0.542 ms).
Sửa: projection `Select` (tốt nhất cho API đọc), `Include` khi cần entity con đầy đủ, hoặc `JOIN` + `GROUP BY` bằng SQL. → xem [mục 8](#8-n1-trong-api)

**Câu 9: EF Core và Dapper khác nhau thế nào? Khi nào dùng Dapper?**
EF Core: LINQ kiểm tra lúc compile, Change Tracker, migration, quan hệ, đổi DB dễ. Dapper: micro-ORM, tự viết SQL, map kết quả, gần ADO.NET thuần, sai tên cột chỉ lộ lúc chạy.
Mặc định dùng EF cho ghi / CRUD; Dapper cho query đọc phức tạp, báo cáo, chỗ đã **đo** thấy EF chậm. Hai cái dùng chung một project được. → xem [mục 7](#7-ef-core-hay-dapper)

**Câu 10: SQL injection là gì? EF Core và Dapper có tự chống không?**
Nối chuỗi input vào SQL → input thành lệnh (`x' OR '1'='1` trả mọi dòng). Chống bằng tham số: database coi input là dữ liệu.
- EF LINQ, `FromSql($"...")`, `ExecuteSqlAsync($"...")`: an toàn (nội suy thành tham số). `FromSqlRaw("..." + input)`: không an toàn.
- Dapper chỉ an toàn khi dùng `@Param`; tự nối chuỗi thì Dapper không bảo vệ.
- Tên cột / `ORDER BY` động không tham số hóa được → so với whitelist.
→ xem [mục 9](#9-sql-injection)

**Câu 11: Migration trên production nên chạy thế nào? Có nên gọi `Database.Migrate()` lúc app khởi động?**
`MigrateAsync()` lúc khởi động tiện cho Dev / demo / app một instance, nhưng app cần quyền DDL, nhiều instance có thể tranh nhau, migrate lỗi thì app không lên.
Production: sinh `migrations script -i` (idempotent, DBA review được) hoặc `migrations bundle` rồi chạy trong bước deploy, trước khi deploy app mới. → xem [mục 5](#5-migration-trong-vòng-đời-ứng-dụng)

**Câu 12: Migration đã lên production bị sai thì làm gì?**
Không xóa migration đã áp dụng. Tạo migration mới để sửa. Trước khi rollback phải đọc `Down`: ví dụ `DropColumn` làm mất dữ liệu cột. Migration chưa lên DB dùng chung thì `database update <TênTrước>` + `migrations remove` thoải mái. → xem [mục 5](#5-migration-trong-vòng-đời-ứng-dụng)

**Câu 13: Hai request cùng tạo bản ghi trùng giá trị unique, xử lý thế nào?**
Kiểm tra trước bằng `AnyAsync` để trả lỗi rõ ràng, **và** vẫn giữ unique index trong DB, bắt `DbUpdateException` có inner là lỗi unique (SQL Server 2627 / 2601, PostgreSQL `23505`, SQLite 19) → trả 409. Chỉ kiểm tra trước thì hai request chen nhau vẫn lọt. → xem [mục 4](#4-xử-lý-lỗi-database-trong-api)

**Câu 14: Dùng Dapper với transaction cần lưu ý gì?**
Connection phải mở sẵn, `BeginTransactionAsync()`, và **mọi lệnh phải truyền `transaction: tx`**; quên truyền thì lệnh chạy ngoài transaction hoặc provider báo lỗi. Không `Commit` thì dispose tự rollback. → xem [mục 6](#6-dapper)

**Câu 15: Bạn đo hiệu năng một query thế nào để kết quả đáng tin?**
Chạy bản Release, tắt log SQL, chạy nháp trước (JIT, mở pool), lấy trung bình nhiều lần, hoặc dùng BenchmarkDotNet (`[MemoryDiagnoser]`). So tỉ lệ và ghi rõ điều kiện đo. Đo khi log console bật làm EF chậm gấp đôi → kết luận sai. → xem [mục 10](#10-đo-hiệu-năng)
