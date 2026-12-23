# ORM trong Web API: EF Core và Dapper — Sổ tay tra cứu (Mục 09)

> **Dùng khi:** cần nhớ cách nối Web API với database (DbContext trong DI, CRUD async, cập nhật / xóa, migration lúc deploy), viết query Dapper, sửa N+1, chống SQL injection, đo hiệu năng, ôn phỏng vấn.
> **Phiên bản:** .NET 10 · EF Core 10.0.14 (`Microsoft.EntityFrameworkCore.Sqlite` + `.Design`) · Dapper 2.1.86 · SQLite. SQL trong sổ tay là **SQLite**, có ghi chú khác biệt SQL Server / PostgreSQL.
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** `src/09_Orm_WebApi` — `Program.cs`, `Data/AppDbContext.cs`, `Data/EfQueries.cs`, `Data/DapperQueries.cs`, `Controllers/` (`TodosController`, `CategoriesController`, `DevController`, `BenchController`), `Migrations/`, `postman/`. Entity: `TodoItem`, `Category` (1 category – n todo). Nền tảng EF: [mục 06](../06_EFCore_Basics/CHEATSHEET.md), [mục 07](../07_EFCore_Advanced/CHEATSHEET.md).

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. DbContext trong DI và lifetime Scoped](#1-dbcontext-trong-di-và-lifetime-scoped)
  - [2. Đăng ký DbContext và connection string](#2-đăng-ký-dbcontext-và-connection-string)
  - [3. DbContext ngoài request](#3-dbcontext-ngoài-request)
  - [4. CRUD async với EF Core](#4-crud-async-với-ef-core)
  - [5. DTO và overposting](#5-dto-và-overposting)
  - [6. Phân trang và lọc](#6-phân-trang-và-lọc)
  - [7. Chiến lược cập nhật và xóa](#7-chiến-lược-cập-nhật-và-xóa)
  - [8. Lỗi database và xung đột](#8-lỗi-database-và-xung-đột)
  - [9. Migration trong vòng đời ứng dụng](#9-migration-trong-vòng-đời-ứng-dụng)
  - [10. Dapper: micro-ORM](#10-dapper-micro-orm)
  - [11. N+1 trong API](#11-n1-trong-api)
  - [12. SQL injection](#12-sql-injection)
- **Thực hành**
  - [13. Dapper: tham số, ghi, JOIN, transaction](#13-dapper-tham-số-ghi-join-transaction)
  - [14. Buổi 23: API Todo, migration và rollback](#14-buổi-23-api-todo-migration-và-rollback)
  - [15. Buổi 24: sửa N+1, Dapper và đo](#15-buổi-24-sửa-n1-dapper-và-đo)
  - [16. Đo hiệu năng](#16-đo-hiệu-năng)
- **Tra cứu**
  - [17. EF Core hay Dapper](#17-ef-core-hay-dapper)
  - [18. Lệnh dotnet ef](#18-lệnh-dotnet-ef)
  - [19. Exception và mã lỗi theo database](#19-exception-và-mã-lỗi-theo-database)
  - [20. Bẫy hay gặp](#20-bẫy-hay-gặp)
  - [21. Câu hỏi phỏng vấn](#21-câu-hỏi-phỏng-vấn)
  - [22. Nguồn](#22-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Đăng ký DbContext với SQLite | `AddDbContext<AppDbContext>(o => o.UseSqlite(cfg.GetConnectionString("TodoDb")))` | [2](#2-đăng-ký-dbcontext-và-connection-string) |
| Dùng DbContext trong Singleton / `BackgroundService` | `IServiceScopeFactory.CreateAsyncScope()` hoặc `IDbContextFactory<T>` | [3](#3-dbcontext-ngoài-request) |
| GET danh sách chỉ đọc | `AsNoTracking().OrderBy(t => t.Id).ToListAsync(ct)` | [4](#4-crud-async-với-ef-core) |
| POST trả 201 + `Location` | `Add` → `SaveChangesAsync` → `CreatedAtAction(nameof(GetById), new { id }, dto)` | [4](#4-crud-async-với-ef-core) |
| Không cho client chọn Id / sửa trường cấm | Nhận DTO không có `Id` (hoặc `todo.Id = 0`) | [5](#5-dto-và-overposting) |
| PUT có 404 tự nhiên | `FindAsync` → `null` thì 404 → gán property → `SaveChangesAsync` | [7](#7-chiến-lược-cập-nhật-và-xóa) |
| DELETE / PATCH một lệnh, vẫn biết 404 | `Where(...).ExecuteDeleteAsync()` / `ExecuteUpdateAsync(...)` trả `0` → 404 | [7](#7-chiến-lược-cập-nhật-và-xóa) |
| Trùng unique → 409 | Giữ unique index + bắt `DbUpdateException` (SQLite 19, SQL Server 2627 / 2601, PG `23505`) | [8](#8-lỗi-database-và-xung-đột) |
| Rollback migration | `dotnet ef database update <TênTrước>` rồi `migrations remove` | [9](#9-migration-trong-vòng-đời-ứng-dụng) |
| Deploy migration lên production | `migrations script -i` hoặc `migrations bundle` | [9](#9-migration-trong-vòng-đời-ứng-dụng) |
| CI: quên tạo migration? | `dotnet ef migrations has-pending-model-changes` | [18](#18-lệnh-dotnet-ef) |
| Query Dapper có tham số | `conn.QueryAsync<T>("... WHERE Id = @Id", new { Id = id })` | [10](#10-dapper-micro-orm) |
| JOIN → nhiều object với Dapper | `QueryAsync<A, B, A>(sql, map, splitOn: "Id")` | [13](#13-dapper-tham-số-ghi-join-transaction) |
| Sửa N+1 | Projection `Select(c => new Dto { Total = c.Todos.Count })` / `JOIN` + `GROUP BY` | [11](#11-n1-trong-api) |
| Tên cột / `ORDER BY` động | Whitelist (`switch`), không nối chuỗi | [12](#12-sql-injection) |
| Đo hiệu năng tin được | `-c Release`, tắt log SQL, chạy nháp, BenchmarkDotNet | [16](#16-đo-hiệu-năng) |

---

## 1. DbContext trong DI và lifetime Scoped

**Là gì** — Mục 08 giữ dữ liệu trong `TodoStore` (Singleton, RAM). Mục 09 thay bằng `AppDbContext` đăng ký qua `AddDbContext` → lifetime mặc định **Scoped**: mỗi request một instance.

| | Mục 08: `TodoStore` | Mục 09: `AppDbContext` |
|---|---|---|
| Dữ liệu nằm ở | RAM của process — restart là mất | File `todo.db` (SQLite) |
| Đăng ký | `AddSingleton<TodoStore>()` | `AddDbContext<AppDbContext>(...)` → **Scoped** |
| Dùng chung giữa request | Có — phải thread-safe (`ConcurrentDictionary`) | Không — mỗi request một instance |
| Sinh Id | `Interlocked.Increment` | Database (`INTEGER PRIMARY KEY AUTOINCREMENT`) |

**Vì sao Scoped**
- `DbContext` **không thread-safe** → không dùng chung giữa các request chạy song song.
- Change Tracker giữ mọi entity đã nạp → sống lâu thì phình bộ nhớ, dữ liệu cũ.
- Một request = một **unit of work**: nạp → sửa → `SaveChanges` → hết request DI dispose context, connection về pool.

**Sơ đồ**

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
| `AddSingleton` | **Sai** — captive dependency. Development: `Cannot consume scoped service 'AppDbContext' from singleton 'TodoRepository'` (đã thử). Production không kiểm tra → một context dùng chung mọi request |

**Lưu ý**
- EF Core có kiểm tra dùng song song: hai thao tác cùng lúc trên một context → `A second operation was started on this context instance...` (vd. `Task.WhenAll` hai query). Sửa: tuần tự, hoặc mỗi task một context từ factory.
- Lifetime chi tiết (captive dependency, `ValidateScopes`): mục 10.

→ README [2.A](README.md#a-từ-todostore-sang-dbcontext-buổi-23), [4.A](README.md#a-inject-dbcontext-vào-service-singleton-buổi-23)

## 2. Đăng ký DbContext và connection string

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

// AppDbContext nhận options qua constructor — không còn OnConfiguring như mục 06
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

**`dotnet ef` lấy DbContext từ đâu** — tool build project rồi chạy phần builder của `Program.cs` để lấy `AppDbContext` từ DI → không cần `IDesignTimeDbContextFactory`. Cần package `Microsoft.EntityFrameworkCore.Design` ở startup project.

**Lưu ý**
- `GetConnectionString("TodoDb")` = `Configuration["ConnectionStrings:TodoDb"]` → ghi đè được bằng mọi nguồn config: biến môi trường `ConnectionStrings__TodoDb`, user-secrets... Mật khẩu thật không để trong `appsettings.json`.
- Đường dẫn tương đối `todo.db` tính theo thư mục làm việc: `dotnet ef ... --project <dir>` và `dotnet run --project <dir>` đều dùng thư mục project (đã thử) → file nằm cạnh `.csproj`. SQLite tạo thêm `todo.db-shm`, `todo.db-wal` khi chạy — cả ba nằm trong `.gitignore`.
- EF không tự làm connection pool: pool là việc của driver ADO.NET (cấu hình qua connection string). EF mở connection ngay trước mỗi thao tác và đóng ngay sau.

→ README [2.B](README.md#b-đăng-ký-dbcontext-và-connection-string-buổi-23)

## 3. DbContext ngoài request

**Là gì** — Singleton / `BackgroundService` không có scope của request → tự tạo scope hoặc dùng factory.

**Cú pháp**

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

| Cách | Đăng ký | Dùng khi |
|---|---|---|
| `IServiceScopeFactory.CreateAsyncScope()` | có sẵn | Background job, cần cả các service scoped khác |
| `IDbContextFactory<T>` | `AddDbContextFactory<T>` | Cần nhiều context song song, Blazor Server; tự `using var db = factory.CreateDbContext()` |
| `AddDbContextPool<T>` | thay `AddDbContext` | Tải cao: tái dùng instance context (pool mặc định tối đa **1024**), reset state khi trả về |
| `AddPooledDbContextFactory<T>` | factory + pool | Vừa cần factory vừa cần pool |

**Lưu ý** — Context lấy từ pool sống qua nhiều request → không giữ state riêng theo request (tenant id...) trong field của context; `OnConfiguring` chỉ chạy một lần.

## 4. CRUD async với EF Core

**Là gì** — Năm endpoint của `TodosController`, dùng API **async**: chờ I/O không giữ thread của thread pool. Truyền `CancellationToken` để hủy query khi client ngắt kết nối.

| Endpoint | EF Core | SQL (SQLite, đã xem log) | Kết quả |
|---|---|---|---|
| `GET /api/todos` | `AsNoTracking().OrderBy(t => t.Id).ToListAsync()` | `SELECT ... ORDER BY "Id"` | 200 + list |
| `GET /api/todos/5` | `FindAsync(id)` (tìm trong Change Tracker trước) | `SELECT ... WHERE "Id" = @id LIMIT 1` | 200 / 404 |
| `POST /api/todos` | `Add(todo)` + `SaveChangesAsync()` → `todo.Id` đã có giá trị | `INSERT ... RETURNING "Id"` | 201 + `Location` |
| `PUT /api/todos/5` | tìm → gán property → `SaveChangesAsync()` | `UPDATE ... SET <cột đổi>` | 204 / 404 |
| `DELETE /api/todos/5` | `Where(...).ExecuteDeleteAsync()` | `DELETE ... WHERE "Id" = @id` | 204 / 404 |

**Cú pháp** (code thật của mục)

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
        todo.Id = 0; // không cho client chọn Id
        db.Todos.Add(todo);
        await db.SaveChangesAsync(); // todo.Id đã có giá trị
        return CreatedAtAction(nameof(GetById), new { id = todo.Id }, todo);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, TodoItem input)
    {
        var existing = await db.Todos.FirstOrDefaultAsync(x => x.Id == id);
        if (existing is null) return NotFound();

        existing.Title = input.Title; // chỉ gán property được phép sửa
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
}
```

**Lưu ý**
- `.Result` / `.Wait()` trên query async chặn thread, nguy cơ deadlock và cạn thread pool → `await` suốt chuỗi.
- Query không `OrderBy` → thứ tự không được đảm bảo; phân trang sai.
- Trả entity có navigation ra JSON → vòng lặp `Category → Todos → Category` → DTO, hoặc `[JsonIgnore]` như `TodoItem.Category`.

→ README [2.C](README.md#c-crud-bằng-ef-core-async-buổi-23)

## 5. DTO và overposting

**Là gì**
- Nhận entity trực tiếp → client gửi được mọi trường (`id`, `categoryId`...) = **overposting**. Đo thật: body `"id": 50` → EF `INSERT` đúng Id 50; `"id": 1` đã tồn tại → UNIQUE constraint → **500**.
- Trả entity → lộ cột nội bộ, vòng lặp navigation khi serialize.
- DTO tách hợp đồng API khỏi schema DB: đổi DB không làm vỡ client.

**Cú pháp**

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

→ README [4.E](README.md#e-client-tự-gửi-id-khi-post-buổi-23-gặp-khi-làm-bài)

## 6. Phân trang và lọc

**Cú pháp** — offset (`Skip` / `Take`)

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

**Keyset (seek) pagination** — trang sau bắt đầu từ khóa cuối của trang trước:

```csharp
var items = await db.Todos.AsNoTracking()
    .Where(t => t.Id > lastId)
    .OrderBy(t => t.Id)
    .Take(size)
    .ToListAsync();
```

| | Offset (`Skip`) | Keyset (`Where Id > last`) |
|---|---|---|
| Nhảy tới trang N | Được | Không (chỉ trang kế) |
| Trang sâu | Chậm dần — DB vẫn đọc qua các dòng bị bỏ | Nhanh như nhau nhờ index |
| Có dòng thêm / xóa giữa hai lần gọi | Lặp hoặc sót dòng | Ổn định |

**Lưu ý** — Luôn `OrderBy` theo khóa duy nhất (hoặc thêm `Id` làm tiêu chí phụ); chặn `size` tối đa.

## 7. Chiến lược cập nhật và xóa

**Là gì** — Bốn cách cập nhật, khác nhau ở số lệnh SQL, cột bị ghi và cách biết "không tồn tại".

| Cách | Viết | SQL | Không tồn tại | Ghi chú |
|---|---|---|---|---|
| **Tracked** | `FindAsync` → gán → `SaveChangesAsync` | SELECT + `UPDATE` cột đổi | Biết → 404 | Dễ đọc, chỉ sửa field cho phép. Dùng cho PUT |
| **`Update(entity)`** | `db.Todos.Update(input)` → `SaveChangesAsync` | `UPDATE` **mọi cột** | `DbUpdateConcurrencyException` → 500 | Ghi đè cả cột client không gửi |
| **`Attach` + `IsModified`** | `Attach(new TodoItem { Id = id })` + đánh dấu cột | `UPDATE` cột chọn | Exception như trên | Cập nhật một phần không SELECT |
| **`ExecuteUpdateAsync`** (EF 7+) | `Where(...).ExecuteUpdateAsync(s => s.SetProperty(...))` | 1 `UPDATE` chạy ngay | Trả `0` → 404 | Không qua Change Tracker / `SaveChanges`; hợp hàng loạt |

**Cú pháp**

```csharp
// PATCH /api/todos/5/done — một lệnh, vẫn biết 404
var rows = await db.Todos.Where(t => t.Id == id)
    .ExecuteUpdateAsync(s => s.SetProperty(t => t.IsDone, true));
return rows == 0 ? NotFound() : NoContent();

// Dựa trên giá trị cũ
await db.Todos.Where(t => t.CategoryId == 3)
    .ExecuteUpdateAsync(s => s.SetProperty(t => t.Title, t => t.Title + " (cũ)"));
```

| Xóa | SQL | Ghi chú |
|---|---|---|
| `FindAsync` → `Remove` → `SaveChangesAsync` | SELECT + DELETE | Cascade với con đang track, chạy SaveChanges interceptor (soft delete, audit) |
| `Where(...).ExecuteDeleteAsync()` | 1 DELETE | Nhanh, trả số dòng; chỉ cascade ở mức DB |

**Ví dụ** (đo thật) — PUT viết `input.Id = id; db.Todos.Update(input); SaveChangesAsync()` với id `99999` → **500** `DbUpdateConcurrencyException: The database operation was expected to affect 1 row(s), but actually affected 0 row(s)`.

**Lưu ý về `ExecuteUpdate` / `ExecuteDelete`**
- Chạy **ngay**, hoàn toàn không biết Change Tracker: entity đang track không được cập nhật; trộn với `SaveChanges` sau đó có thể **ghi đè** thay đổi vừa làm.
- **Không** tự mở transaction: hai lệnh `Execute*` liền nhau mà lệnh sau lỗi thì lệnh trước vẫn còn → cần thì `BeginTransactionAsync`.
- Không áp concurrency token tự động → tự thêm token vào `Where` rồi kiểm tra số dòng.
- Không chạy SaveChanges interceptor; chỉ provider quan hệ.

→ README [2.C](README.md#c-crud-bằng-ef-core-async-buổi-23), [4.B](README.md#b-update-với-entity-tự-tạo-cho-id-không-tồn-tại-buổi-23)

## 8. Lỗi database và xung đột

**Là gì** — Lỗi từ database lộ ra dưới dạng exception của `SaveChanges`; API phải chuyển thành mã HTTP đúng thay vì 500.

| Exception | Khi nào | Trả về |
|---|---|---|
| `DbUpdateConcurrencyException` | `UPDATE/DELETE` ảnh hưởng 0 dòng (không tồn tại, hoặc concurrency token lệch) | 404 hoặc 409 |
| `DbUpdateException` (inner: lỗi UNIQUE) | Trùng khóa / unique index | 409 Conflict |
| `DbUpdateException` (inner: lỗi FK) | `CategoryId` không tồn tại | 400 / 422 |

**Cú pháp**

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

**Optimistic concurrency (hai người cùng sửa)** — thêm concurrency token; EF đưa giá trị gốc vào `WHERE`, lệch → 0 dòng → `DbUpdateConcurrencyException` → trả **409**.

```csharp
// SQL Server: rowversion tự tăng
[Timestamp] public byte[] RowVersion { get; set; } = null!;

// SQLite / PostgreSQL không có rowversion: token tự quản
[ConcurrencyCheck] public Guid Version { get; set; }
// mỗi lần sửa: todo.Version = Guid.NewGuid();
```

**Lưu ý** — Kiểm tra trước (`AnyAsync`) để trả lỗi rõ ràng **và** vẫn giữ unique index + bắt exception: hai request chen nhau thì kiểm tra trước vẫn lọt. Chi tiết concurrency: [mục 07](../07_EFCore_Advanced/CHEATSHEET.md).

## 9. Migration trong vòng đời ứng dụng

**Là gì** — Migration = file C# (`Up` / `Down`) sinh từ khác biệt giữa model và `ModelSnapshot`. `migrations add` **chưa đụng database**; `database update` mới chạy `Up` và ghi vào `__EFMigrationsHistory`.

**Bảng hệ thống**
- `__EFMigrationsHistory`: migration nào đã chạy (kèm phiên bản EF).
- `__EFMigrationsLock` (**EF 9+**): khóa để hai tiến trình không chạy migration cùng lúc.

**Sơ đồ** — đưa migration tới production

```mermaid
flowchart LR
    A["Dev sửa entity"] --> B["migrations add"]
    B --> C["Commit + PR"]
    C --> D["CI: build + has-pending-model-changes"]
    D --> E["Tạo artefact: script -i hoặc bundle"]
    E --> F["Deploy step: chạy script / efbundle vào DB"]
    F --> G["Deploy app mới"]
```

| Cách áp | Ưu | Nhược | Dùng khi |
|---|---|---|---|
| `dotnet ef database update` trên máy dev | Nhanh | Cần source + SDK | Local |
| `Database.MigrateAsync()` lúc app khởi động | Đơn giản, tự động | App cần quyền DDL; nhiều instance tranh nhau; migrate lỗi = app không lên | Dev, demo, app 1 instance |
| `migrations script -i` | DBA review được SQL, chạy lại an toàn | Thêm bước thủ công / pipeline | Production có DBA |
| `migrations bundle` | Một file chạy, không cần SDK | Vẫn cần quyền DDL lúc deploy | CI/CD tự động |

**Cú pháp**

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
dotnet ef migrations bundle --self-contained -o efbundle
./efbundle --connection "Data Source=/data/todo.db"
```

**Quy tắc rollback**
- Migration **chưa** lên DB dùng chung → `database update <TênTrước>` + `migrations remove` thoải mái.
- **Đã** lên DB người khác / production → không xóa, tạo migration mới để sửa.
- `remove` chỉ xóa file + khôi phục snapshot, **không** sửa code model → tự xóa property tương ứng.
- Đọc `Down` trước khi rollback: `DropColumn` = **mất dữ liệu cột**. SQLite không `ALTER` đủ → EF dựng lại cả bảng (`ef_temp_Todos`, chép dữ liệu, xóa bảng cũ, đổi tên — thấy trong log `-v`).

**Lưu ý** — Cảnh báo `The Entity Framework tools version '10.0.3' is older than that of the runtime '10.0.14'` vô hại; hết bằng `dotnet tool update -g dotnet-ef`. Bộ lệnh đầy đủ: [18](#18-lệnh-dotnet-ef); cơ chế snapshot: [mục 06](../06_EFCore_Basics/CHEATSHEET.md).

→ README [2.D](README.md#d-vòng-đời-migration-buổi-23), [4.C](README.md#c-migrations-remove--xóa-file-migration-đã-áp-dụng-buổi-23), [4.D](README.md#d-rollback-làm-mất-dữ-liệu-buổi-23)

## 10. Dapper: micro-ORM

**Là gì** — Tập **extension method trên `IDbConnection`**. Bạn viết SQL, Dapper gửi tham số và map cột → property (theo tên, không phân biệt hoa thường). Không `DbContext`, không Change Tracker, không migration, không LINQ.

```powershell
dotnet add package Dapper --version 2.1.86
```

**Các method**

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

**Cú pháp** (code thật của mục)

```csharp
public class DapperQueries(IConfiguration configuration)
{
    private readonly string _cs = configuration.GetConnectionString("TodoDb")!;

    private SqliteConnection CreateConnection() => new(_cs);

    public async Task<List<TodoItem>> GetAllTodosAsync()
    {
        await using var conn = CreateConnection(); // đóng → Dapper tự mở / đóng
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

**Quy tắc map**

| Tình huống | Kết quả |
|---|---|
| Cột `Title` ↔ property `Title` / `title` | Map (không phân biệt hoa thường) |
| Cột tính toán không có alias (`COUNT(t.Id)`) | **Bỏ qua im lặng** → property giữ `0` (đã thử) → đặt `AS Total` |
| Cột `snake_case` (`is_done`) ↔ `IsDone` | Không map → alias, hoặc `DefaultTypeMap.MatchNamesWithUnderscores = true;` |
| SQLite trả số nguyên `Int64`, map vào property `int` | Tự chuyển |
| SQLite `Int64` map vào `record (int Id, ...)` qua constructor | **Lỗi** `A parameterless default constructor or one matching signature (System.Int64 Id, ...) is required` (đã thử) → class `{ get; set; }` hoặc tham số `long` |
| `bool` lưu `INTEGER 0/1` (SQLite) | Tự chuyển sang `bool` (đã thử) |

**Lưu ý**
- Connection đang đóng → Dapper tự mở rồi tự đóng sau lệnh. `await using` để dispose → connection trả về pool.
- Viết rõ danh sách cột thay vì `SELECT *`; sai tên cột chỉ lộ lúc chạy (thường là dữ liệu sai, không exception).
- Tham số, ghi, JOIN, transaction: [13](#13-dapper-tham-số-ghi-join-transaction).

→ README [2.E](README.md#e-dapper-buổi-24), [4.H](README.md#h-tên-cột-không-khớp-tên-property-buổi-24), [4.I](README.md#i-map-vào-record--constructor-với-sqlite-buổi-24)

## 11. N+1 trong API

**Là gì** — 1 query lấy danh sách cha + **N** query lấy dữ liệu con (mỗi dòng cha một query). Số query tăng theo số dòng, mỗi query thêm một vòng đi-về database.

Sinh ra khi:
- Query **trong vòng lặp** (`foreach` rồi `await db.Todos.Where(...)`) — như `EfQueries.GetSummaryNPlusOneAsync`.
- **Lazy loading** (mục 07): truy cập navigation trong vòng lặp → khó thấy hơn vì không có dòng query nào trong code.

**Nhận biết** — bật log SQL (`Microsoft.EntityFrameworkCore.Database.Command` mức `Information`), thấy **cùng một câu SQL lặp lại** chỉ khác tham số. Đo thật: 50 category → **51** câu; sửa xong còn **1**.

```csharp
// N+1 (EfQueries.GetSummaryNPlusOneAsync)
var categories = await db.Categories.AsNoTracking().OrderBy(c => c.Id).ToListAsync();
foreach (var c in categories)
{
    var todos = await db.Todos.AsNoTracking().Where(t => t.CategoryId == c.Id).ToListAsync();
    // ... đếm Total, Done
}
```

**Sửa — EF Core projection (1 query)**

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
-- SQL EF sinh ra (đã xem log)
SELECT "c"."Id", "c"."Name", (
    SELECT COUNT(*) FROM "Todos" AS "t" WHERE "c"."Id" = "t"."CategoryId") AS "Total", (
    SELECT COUNT(*) FROM "Todos" AS "t0" WHERE "c"."Id" = "t0"."CategoryId" AND "t0"."IsDone") AS "Done"
FROM "Categories" AS "c"
ORDER BY "c"."Id"
```

**Sửa — Dapper JOIN + GROUP BY (1 query)**

```sql
SELECT c.Id, c.Name,
       COUNT(t.Id) AS Total,
       COALESCE(SUM(t.IsDone), 0) AS Done
FROM Categories c
LEFT JOIN Todos t ON t.CategoryId = c.Id
GROUP BY c.Id, c.Name
ORDER BY c.Id;
```

**Ví dụ** — dữ liệu mẫu và kết quả (cả hai cách giống nhau)

| Categories.Id | Name | | Todos.Id | Title | IsDone | CategoryId |
|---|---|---|---|---|---|---|
| 1 | Work | | 1 | Viết báo cáo | 1 | 1 |
| 2 | Home | | 2 | Họp team | 0 | 1 |
| 3 | Empty | | 3 | Đi chợ | 1 | 2 |

| Id | Name | Total | Done |
|---|---|---|---|
| 1 | Work | 2 | 1 |
| 2 | Home | 1 | 1 |
| 3 | Empty | 0 | 0 |

| Cách sửa | Khi nào |
|---|---|
| Projection `Select` | Cần vài cột / số tổng hợp — tốt nhất cho API đọc |
| `Include` | Cần entity con đầy đủ (để sửa, hoặc trả cả graph); nhiều collection → `AsSplitQuery` (mục 07) |
| SQL `JOIN` + `GROUP BY` (Dapper) | Báo cáo, tự kiểm soát SQL |

**Lưu ý**
- `LEFT JOIN` để giữ category không có todo. `COUNT(*)` ra **1** cho `Empty` (đếm dòng NULL của LEFT JOIN) → `COUNT(t.Id)`. `SUM` trên toàn NULL ra `NULL` → `COALESCE(..., 0)`.
- Đo thật: N+1 6.61 ms so với 1 query 0.542 ms (~×12), và tệ dần theo số dòng.

→ README [2.G](README.md#g-n1-query-buổi-24)

## 12. SQL injection

**Là gì** — Nối chuỗi input vào SQL → input trở thành **lệnh**. Tham số → database coi input là **dữ liệu**.

**Cú pháp**

```csharp
// SAI
var sql = $"SELECT * FROM Todos WHERE Title = '{title}'";
await conn.QueryAsync<TodoItem>(sql);

// ĐÚNG
await conn.QueryAsync<TodoItem>("SELECT * FROM Todos WHERE Title = @Title", new { Title = title });
```

**Ví dụ** (đã thử) — `title = x' OR '1'='1`:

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
| EF `FromSqlRaw("..." + input)` / `ExecuteSqlRaw` với chuỗi tự nối | **Không** |
| Dapper `@Param` + object | Có |
| Dapper chuỗi tự nối / `$"..."` | **Không** — Dapper không tự bảo vệ |

**Lưu ý** — Tên bảng, tên cột, `ORDER BY` động không tham số hóa được → so với **whitelist** (`switch` trên giá trị cho phép). Validate input là lớp phụ, không thay được tham số.

→ README [4.G](README.md#g-nối-chuỗi-vào-sql-buổi-24)

---

## 13. Dapper: tham số, ghi, JOIN, transaction

**Ghi dữ liệu**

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

**Tham số**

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

- PostgreSQL với Npgsql: `IN @Ids` vẫn chạy, nhưng cách tự nhiên là `WHERE id = ANY(@Ids)` truyền thẳng mảng.

**Multi-mapping (JOIN → nhiều object)** — `splitOn` = tên cột **bắt đầu** object thứ hai (mặc định `"Id"`).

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

**Nhiều result set**

```csharp
using var multi = await conn.QueryMultipleAsync(
    "SELECT COUNT(*) FROM Todos; SELECT Id, Name FROM Categories ORDER BY Id;");
var total = await multi.ReadSingleAsync<int>();
var categories = (await multi.ReadAsync<Category>()).ToList();
```

**Transaction**

```csharp
await using var conn = CreateConnection();
await conn.OpenAsync(); // transaction cần connection mở sẵn
await using var tx = await conn.BeginTransactionAsync();

await conn.ExecuteAsync("INSERT INTO Categories (Name) VALUES (@Name)", new { Name = "Mới" }, tx);
await conn.ExecuteAsync("UPDATE Todos SET CategoryId = NULL WHERE CategoryId = @Id", new { Id = 3 }, tx);

await tx.CommitAsync(); // không commit → dispose tự rollback
```

- Quên truyền `tx` vào lệnh khi đã mở transaction → provider báo lỗi (SQL Server) hoặc lệnh chạy ngoài ý muốn. Luôn truyền tham số `transaction`.

**Dùng chung với EF Core**

```csharp
using Microsoft.EntityFrameworkCore.Storage; // GetDbTransaction()

var conn = db.Database.GetDbConnection(); // cùng connection với DbContext (không dispose nó)
var tx = db.Database.CurrentTransaction?.GetDbTransaction();
var list = await conn.QueryAsync<CategorySummary>(sql, transaction: tx);
```

## 14. Buổi 23: API Todo, migration và rollback

**Mục tiêu** — API CRUD chạy trên database thật, 9 request Postman xanh (`baseUrl = http://localhost:5077`).

```powershell
# trong src/09_Orm_WebApi
dotnet ef migrations add InitialCreate
dotnet ef database update
# migration thứ hai rồi rollback
dotnet ef migrations add AddPriority
dotnet ef migrations list
dotnet ef database update
dotnet ef migrations remove          # thử khi đã áp dụng → bị từ chối
dotnet ef database update InitialCreate
dotnet ef migrations remove          # giờ mới được
```

**Kết quả đo thật**

| Thử | Kết quả |
|---|---|
| Bảng sau `database update` đầu | `Todos`, `__EFMigrationsHistory`, `__EFMigrationsLock`, `sqlite_sequence` (SQLite lưu giá trị `AUTOINCREMENT`) |
| Tắt app chạy lại, GET danh sách | Còn dữ liệu; Id mới tiếp tục từ giá trị lớn nhất **từng có** — `AUTOINCREMENT` không dùng lại Id đã xóa |
| `migrations remove` khi `AddPriority` đã áp dụng | `The migration '..._AddPriority' has already been applied to the database. Revert it and try again. ...` |
| `database update InitialCreate` | `Down` → `DropColumn` → SQLite dựng lại bảng, cột `Priority` mất cùng dữ liệu; `migrations list`: `InitialCreate`, `AddPriority (Pending)` |
| PUT bằng `Update(input)` với id `99999` | **500** `DbUpdateConcurrencyException ... affected 0 row(s)` |
| POST body có `"id": 1` đã tồn tại | **500** UNIQUE constraint ([5](#5-dto-và-overposting)) |

→ README [3.A](README.md#a-api-todo-trên-ef-core-migration-và-rollback-buổi-23)

## 15. Buổi 24: sửa N+1, Dapper và đo

**Mục tiêu** — bảng so sánh EF Core (tracking / `AsNoTracking`) và Dapper trên cùng dữ liệu.

| Endpoint | Làm gì |
|---|---|
| `POST api/dev/seed` | **Xóa sạch** Todos / Categories rồi sinh 50 × 40 = 2000 todo |
| `GET api/categories/summary` | Thống kê theo category (ban đầu là bản N+1) |
| `GET api/bench?iterations=100` | Chạy nháp mỗi cách một lần rồi đo trung bình, mỗi lần một scope mới (như một request) |

**Kết quả đo thật** — Release, tắt log SQL, `iterations=100`, SQLite, 2000 todo / 50 category:

| Kịch bản | Số dòng | EF tracking (ms) | EF AsNoTracking (ms) | Dapper (ms) |
|---|---|---|---|---|
| Danh sách todo | 2000 | 4.35 | 2.32 | 1.98 |
| Todo theo id | 1 | — | 0.161 | 0.023 |
| Thống kê — N+1 | 50 | — | 6.61 | — |
| Thống kê — 1 query | 50 | — | 0.542 | 0.438 |

**Rút ra**
- Tracking ≈ **×2** so với `AsNoTracking` (tạo snapshot, đăng ký 2000 entity). Lúc soạn bài có lần đo ra ~×6 — số dao động theo GC, luôn chạy nhiều lần.
- `AsNoTracking` chỉ chậm hơn Dapper ~**15%** với list lớn → phần lớn "EF chậm" là do tracking.
- Query nhỏ (theo id) chênh lớn nhất về tỉ lệ (~×7) vì chi phí cố định của EF (tạo `DbContext`, dựng query) — nhưng đều < 1 ms.
- N+1 ≈ **×12** so với 1 query, tăng tuyến tính theo số dòng.
- Quên alias `AS Total` trong Dapper → **không lỗi**, `Total` = 0.
- Bench khi log SQL còn bật → EF chậm ~**gấp đôi** (danh sách tracking 17.9 → 10.5 ms khi tắt log), Dapper không bị ảnh hưởng → so sánh lệch.

→ README [3.B](README.md#b-dapper-sửa-n1-và-đo-hiệu-năng-buổi-24), [2.F](README.md#f-ef-core-hay-dapper-buổi-24)

## 16. Đo hiệu năng

**Stopwatch** (đo nhanh trong app — như `BenchController`)

```csharp
await RunInScope(run); // chạy nháp: JIT, mở pool, EF biên dịch query
var sw = Stopwatch.StartNew();
for (var i = 0; i < iterations; i++)
{
    await RunInScope(run); // mỗi lần một scope = một request
}
var avgMs = sw.Elapsed.TotalMilliseconds / iterations;

// .NET 7+: không cần tạo object Stopwatch
var start = Stopwatch.GetTimestamp();
await DoWorkAsync();
var elapsed = Stopwatch.GetElapsedTime(start);
```

**BenchmarkDotNet** (đo nghiêm túc) — tự warmup, nhiều lần lặp, tính trung bình + sai số + bộ nhớ cấp phát.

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

| Cột kết quả | Nghĩa |
|---|---|
| `Mean` | Thời gian trung bình |
| `Error` / `StdDev` | Độ dao động |
| `Ratio` | So với benchmark `Baseline` |
| `Allocated` | Bộ nhớ cấp phát mỗi lần (cần `[MemoryDiagnoser]`) |

**Quy tắc đo**

| Làm | Không làm |
|---|---|
| `-c Release` | Đo bản Debug |
| Chạy nháp trước, lấy trung bình nhiều lần | Lấy số lần chạy đầu (JIT, mở connection) |
| Tắt log SQL (`Microsoft.EntityFrameworkCore.Database.Command` → `Warning`; config tự reload) | Đo khi log console bật — EF chậm gấp đôi, Dapper không bị → so sánh lệch |
| So **tỉ lệ**, ghi rõ điều kiện đo | So số tuyệt đối giữa các máy |
| Đo trước khi tối ưu | Đoán "EF chậm" rồi viết lại bằng Dapper |

**Lưu ý** — Benchmark `EfTracking` dùng chung một `_db`: từ lần thứ 2 entity đã được track → đo sai. Benchmark tracking thật thì tạo context mới mỗi lần hoặc `ChangeTracker.Clear()`.

→ README [4.F](README.md#f-đo-hiệu-năng-khi-log-sql-còn-bật--bản-debug--lần-chạy-đầu-buổi-24)

---

## 17. EF Core hay Dapper

| | EF Core | Dapper |
|---|---|---|
| Viết SQL | EF sinh từ LINQ | Tự viết |
| Kiểm tra lúc compile | Có (LINQ, tên property) | Không — sai tên cột chỉ lộ lúc chạy |
| Change Tracker, `SaveChanges` | Có | Không — ghi bằng `ExecuteAsync` |
| Migration, quan hệ, `Include` | Có | Không (tự JOIN + multi-mapping `splitOn`) |
| Đổi database | Đổi provider, LINQ giữ nguyên | Viết lại SQL theo dialect |
| Overhead | Lớn hơn (dựng query, tracking) | Gần ADO.NET thuần |
| Hợp với | CRUD, nghiệp vụ nhiều bảng, ghi dữ liệu, team ít SQL | Query đọc phức tạp, báo cáo, chỗ cần tốc độ tối đa |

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

Hai cái dùng chung được trong một project: EF Core cho ghi + CRUD, Dapper cho vài query đọc nặng (CQRS kiểu nhẹ), cùng connection qua `db.Database.GetDbConnection()`. EF cũng có raw SQL (`FromSql`, `SqlQuery<T>`) cho chỗ LINQ khó viết mà không cần thêm Dapper.

→ README [2.F](README.md#f-ef-core-hay-dapper-buổi-24)

## 18. Lệnh dotnet ef

Chạy trong thư mục project (hoặc thêm `--project`, `--startup-project`).

| Lệnh | Làm gì |
|---|---|
| `dotnet ef migrations add <Tên>` | So model với snapshot → sinh migration (`Up` / `Down`) + cập nhật snapshot. Chưa đụng DB |
| `dotnet ef migrations list` | Liệt kê, cái chưa áp dụng có `(Pending)` |
| `dotnet ef database update` | Chạy `Up` của migration pending, ghi `__EFMigrationsHistory` |
| `dotnet ef database update <Tên>` | Rollback: chạy `Down` các migration **sau** `<Tên>` |
| `dotnet ef database update 0` | Rollback hết — chỉ còn bảng hệ thống |
| `dotnet ef migrations remove` | Xóa migration cuối **chưa áp dụng** + khôi phục snapshot |
| `dotnet ef migrations script -i -o migrate.sql` | Script idempotent cho production |
| `dotnet ef migrations bundle --self-contained -o efbundle` | File chạy độc lập cho pipeline |
| `dotnet ef migrations has-pending-model-changes` (EF 8+) | CI: model đổi mà quên tạo migration? |
| `dotnet ef ... -v` | Log chi tiết (thấy SQL dựng lại bảng của SQLite) |
| `dotnet tool update -g dotnet-ef` | Cập nhật tool cho khớp runtime |

## 19. Exception và mã lỗi theo database

| Database | Lớp exception (inner) | Unique | FK |
|---|---|---|---|
| SQLite | `SqliteException` | `SqliteErrorCode` 19 (`SQLITE_CONSTRAINT` — gồm cả FK, NOT NULL) | 19 |
| SQL Server | `SqlException` | `Number` 2627 / 2601 | 547 |
| PostgreSQL | `PostgresException` | `SqlState` `"23505"` | `"23503"` |

| Exception EF | Trả về |
|---|---|
| `DbUpdateConcurrencyException` | 404 (không tồn tại) / 409 (token lệch) |
| `DbUpdateException` + unique | 409 |
| `DbUpdateException` + FK | 400 / 422 |
| `A second operation was started on this context instance` | Lỗi code: dùng context song song |

## 20. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| App không khởi động: `Cannot consume scoped service 'AppDbContext' from singleton` | Inject `DbContext` vào Singleton (captive dependency) | Service đăng ký Scoped; Singleton dùng `IServiceScopeFactory` / `IDbContextFactory` | [4.A](README.md#a-inject-dbcontext-vào-service-singleton-buổi-23) |
| PUT id không tồn tại → 500 `DbUpdateConcurrencyException`, cột bị ghi đè | `Update()` entity client gửi | Tìm trước rồi gán, hoặc `ExecuteUpdateAsync` + kiểm tra số dòng | [4.B](README.md#b-update-với-entity-tự-tạo-cho-id-không-tồn-tại-buổi-23) |
| `migrations remove` bị từ chối / DB lệch code | Xóa migration đã áp dụng | Rollback trước; đã lên DB dùng chung thì tạo migration mới | [4.C](README.md#c-migrations-remove--xóa-file-migration-đã-áp-dụng-buổi-23) |
| Mất dữ liệu cột sau rollback | `Down` = `DropColumn` (SQLite dựng lại bảng) | Đọc `Down`, backup, review `migrations script` | [4.D](README.md#d-rollback-làm-mất-dữ-liệu-buổi-23) |
| Client chọn được Id; trùng Id → 500 | POST thẳng entity có `id` | `todo.Id = 0` hoặc DTO không có `Id` | [4.E](README.md#e-client-tự-gửi-id-khi-post-buổi-23-gặp-khi-làm-bài) |
| Kết luận "EF chậm hơn nhiều" | Đo khi log SQL bật / Debug / lần chạy đầu | Release, tắt log, chạy nháp, BenchmarkDotNet | [4.F](README.md#f-đo-hiệu-năng-khi-log-sql-còn-bật--bản-debug--lần-chạy-đầu-buổi-24) |
| `x' OR '1'='1` trả mọi dòng | Nối chuỗi vào SQL | Tham số `@Ten` | [4.G](README.md#g-nối-chuỗi-vào-sql-buổi-24) |
| Property Dapper = 0 / rỗng, không exception | Tên cột không khớp property | Alias `AS`, liệt kê cột rõ ràng | [4.H](README.md#h-tên-cột-không-khớp-tên-property-buổi-24) |
| `A parameterless default constructor or one matching signature (System.Int64 ...)` | Map `record` với SQLite (`Int64` ≠ `int`) | Class có setter hoặc tham số `long` | [4.I](README.md#i-map-vào-record--constructor-với-sqlite-buổi-24) |
| JSON lặp vô hạn / lộ dữ liệu | Trả entity có navigation | DTO, hoặc `[JsonIgnore]` | — |
| Phân trang lặp / sót dòng | Query không `OrderBy` | Luôn `OrderBy` theo khóa | — |
| Category rỗng có `Total = 1` | `COUNT(*)` với `LEFT JOIN` | `COUNT(t.Id)` | — |
| Thread pool cạn, deadlock | `.Result` / `.Wait()` trên query async | `await` suốt chuỗi | — |
| `A second operation was started on this context instance` | `Task.WhenAll` nhiều query trên cùng context | Tuần tự, hoặc mỗi task một context từ factory | — |
| Lệnh Dapper chạy ngoài transaction / lỗi | Mở transaction nhưng quên truyền `tx` | Luôn `transaction: tx` | — |
| Thay đổi của `ExecuteUpdate` bị ghi đè | Trộn `ExecuteUpdate` với entity đang track rồi `SaveChanges` | Không trộn; hoặc nạp lại entity | — |

## 21. Câu hỏi phỏng vấn

1. **`DbContext` nên đăng ký lifetime gì? Vì sao?** Scoped (mặc định của `AddDbContext`): một request = một context = một unit of work. Không thread-safe, Change Tracker giữ mọi entity → không được sống lâu hay dùng chung. Inject vào Singleton là captive dependency. → [1](#1-dbcontext-trong-di-và-lifetime-scoped)
2. **`BackgroundService` muốn dùng `DbContext`?** Inject `IServiceScopeFactory`, mỗi lần làm việc `CreateAsyncScope()` rồi lấy context; cần nhiều context song song thì `IDbContextFactory<T>`. → [3](#3-dbcontext-ngoài-request)
3. **`AddDbContextPool` khác `AddDbContext`?** Pool tái dùng instance context (mặc định tối đa 1024), giảm chi phí khởi tạo ở tải cao; khác connection pool của driver. Không giữ state theo request trong context. → [3](#3-dbcontext-ngoài-request)
4. **`AsNoTracking` là gì, khi nào dùng?** Query không đưa entity vào Change Tracker → nhanh, ít bộ nhớ; dùng cho query chỉ đọc. Đo ở mục này (2000 dòng): tracking 4.35 ms, `AsNoTracking` 2.32 ms, Dapper 1.98 ms. → [15](#15-buổi-24-sửa-n1-dapper-và-đo)
5. **Vì sao API nhận / trả DTO thay vì entity?** Chống overposting (client gửi `id`, trường cấm), không lộ cột nội bộ, tránh vòng lặp navigation, tách hợp đồng API khỏi schema. → [5](#5-dto-và-overposting)
6. **Cập nhật entity trong EF Core có những cách nào?** Tracked (tìm → gán → `SaveChanges`, chỉ cột đổi, biết 404); `Update()` (mọi cột, id không có → `DbUpdateConcurrencyException`); `Attach` + `IsModified`; `ExecuteUpdateAsync` (1 lệnh ngay, bỏ qua Change Tracker, trả số dòng). → [7](#7-chiến-lược-cập-nhật-và-xóa)
7. **`ExecuteUpdate` / `ExecuteDelete` cần lưu ý gì?** Chạy ngay, không đồng bộ entity đang track, không tự mở transaction, không áp concurrency token, không chạy SaveChanges interceptor. → [7](#7-chiến-lược-cập-nhật-và-xóa)
8. **Vì sao web API nên async? Gọi `.Result` có sao?** Async trả thread về pool khi chờ I/O → phục vụ nhiều request hơn; truyền `CancellationToken`. `.Result` chặn thread, nguy cơ deadlock / cạn pool. → [4](#4-crud-async-với-ef-core)
9. **`Task.WhenAll` hai query trên cùng `DbContext`?** Lỗi `A second operation was started...` vì không thread-safe. Tuần tự, hoặc mỗi task một context từ factory. → [1](#1-dbcontext-trong-di-và-lifetime-scoped)
10. **Hai request cùng tạo bản ghi trùng unique?** Kiểm tra trước (`AnyAsync`) cho thông báo rõ **và** giữ unique index + bắt `DbUpdateException` (SQLite 19, SQL Server 2627 / 2601, PG `23505`) → 409. → [8](#8-lỗi-database-và-xung-đột)
11. **Hai người cùng sửa một bản ghi (lost update)?** Optimistic concurrency: token (`[Timestamp]` rowversion, hoặc `[ConcurrencyCheck]` tự quản ở SQLite) → lệch thì `DbUpdateConcurrencyException` → 409. → [8](#8-lỗi-database-và-xung-đột)
12. **Offset hay keyset pagination?** Offset nhảy trang được nhưng trang sâu chậm, dễ lặp / sót khi dữ liệu đổi; keyset (`Where Id > last`) nhanh đều nhờ index, chỉ đi trang kế. → [6](#6-phân-trang-và-lọc)
13. **N+1 là gì? Phát hiện và sửa?** 1 query danh sách + 1 query mỗi dòng; log SQL thấy câu lặp lại. Mục này: 50 category → 51 câu, chậm ~×12 (6.61 vs 0.542 ms). Sửa: projection `Select`, `Include`, hoặc `JOIN` + `GROUP BY`. → [11](#11-n1-trong-api)
14. **EF Core và Dapper khác nhau? Khi nào dùng Dapper?** EF: LINQ kiểm tra lúc compile, tracking, migration, quan hệ. Dapper: tự viết SQL, gần ADO.NET, sai tên cột lộ lúc chạy. Mặc định EF; Dapper cho query đọc nặng đã **đo** thấy chậm. Dùng chung được. → [17](#17-ef-core-hay-dapper)
15. **SQL injection? EF Core và Dapper có tự chống không?** Nối chuỗi → input thành lệnh. EF LINQ / `FromSql($"...")` an toàn, `FromSqlRaw` với chuỗi nối thì không; Dapper chỉ an toàn khi dùng `@Param`. Tên cột động → whitelist. → [12](#12-sql-injection)
16. **Migration trên production chạy thế nào? Có nên `Migrate()` lúc khởi động?** Tiện cho Dev / app một instance, nhưng cần quyền DDL, nhiều instance tranh nhau, lỗi thì app không lên. Production: `migrations script -i` hoặc `bundle` trong bước deploy. → [9](#9-migration-trong-vòng-đời-ứng-dụng)
17. **Migration đã lên production bị sai?** Không xóa; tạo migration mới để sửa. Rollback thì đọc `Down` trước (`DropColumn` mất dữ liệu). Migration chỉ ở máy mình thì `database update <TênTrước>` + `remove`. → [9](#9-migration-trong-vòng-đời-ứng-dụng)
18. **Dapper với transaction cần lưu ý gì?** Connection mở sẵn, `BeginTransactionAsync()`, **mọi lệnh truyền `transaction: tx`**; không `Commit` thì dispose tự rollback. → [13](#13-dapper-tham-số-ghi-join-transaction)
19. **Đo hiệu năng query thế nào cho đáng tin?** Release, tắt log SQL, chạy nháp, lấy trung bình nhiều lần hoặc BenchmarkDotNet (`[MemoryDiagnoser]`); so tỉ lệ, ghi điều kiện đo. Log bật làm EF chậm gấp đôi. → [16](#16-đo-hiệu-năng)

## 22. Nguồn

- DbContext lifetime, cấu hình, factory: https://learn.microsoft.com/en-us/ef/core/dbcontext-configuration/
- Design-time DbContext (`dotnet ef` lấy context từ đâu): https://learn.microsoft.com/en-us/ef/core/cli/dbcontext-creation
- Pooling, compiled query, connection pooling: https://learn.microsoft.com/en-us/ef/core/performance/advanced-performance-topics
- Tracking vs no-tracking: https://learn.microsoft.com/en-us/ef/core/querying/tracking
- `ExecuteUpdate` / `ExecuteDelete`: https://learn.microsoft.com/en-us/ef/core/saving/execute-insert-update-delete
- Concurrency conflicts: https://learn.microsoft.com/en-us/ef/core/saving/concurrency
- Phân trang (offset vs keyset): https://learn.microsoft.com/en-us/ef/core/querying/pagination
- Raw SQL và SQL injection: https://learn.microsoft.com/en-us/ef/core/querying/sql-queries
- Migrations — quản lý và áp dụng: https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/managing · https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying
- `dotnet ef` CLI: https://learn.microsoft.com/en-us/ef/core/cli/dotnet
- SQLite provider, giới hạn `ALTER TABLE`: https://learn.microsoft.com/en-us/ef/core/providers/sqlite/limitations
- Web API với EF Core (tutorial): https://learn.microsoft.com/en-us/aspnet/core/tutorials/first-web-api
- Dapper: https://github.com/DapperLib/Dapper
- BenchmarkDotNet: https://github.com/dotnet/BenchmarkDotNet
