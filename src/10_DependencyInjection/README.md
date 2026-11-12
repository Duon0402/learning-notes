# Mục 10: Dependency Injection — Lifetime, Service layer, Repository

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Dependency Injection · Kế hoạch TECH: buổi #25–28
>
> Phiên bản: .NET 10, DI container có sẵn của ASP.NET Core (`Microsoft.Extensions.DependencyInjection`), EF Core 10.0.14 + SQLite, Scrutor 7.0.0.
>
> Mục này có 2 project: [LifetimeLab/](LifetimeLab/) (lab lifetime, buổi 25) và [TodoApi/](TodoApi/) (API Todo chép từ mục 09, refactor dần ở buổi 26–28: Controller → Service → Repository).
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - *(Buổi 25)* Phân biệt 3 lifetime **Transient / Scoped / Singleton** bằng thí nghiệm, không học thuộc.
  - *(Buổi 25)* Hiểu **captive dependency**: vì sao Development báo lỗi mà Production im lặng, và lỗi nào **không môi trường nào báo**.
  - *(Buổi 25)* Biết cách đúng để service sống lâu (Singleton, `BackgroundService`) dùng service Scoped như `DbContext`.
  - *(Buổi 26)* Tách **Service layer**: controller chỉ lo HTTP, nghiệp vụ và truy cập dữ liệu nằm trong service.
  - *(Buổi 26)* Biết cách service báo "không tìm thấy / vi phạm quy tắc" cho controller **mà không dính tới HTTP**.
  - *(Buổi 26)* Đăng ký DI cho cả project gọn trong một extension method, chọn đúng lifetime.
  - *(Buổi 27)* Hiểu **Repository** và **Unit of Work** giải quyết vấn đề gì, và vì sao **EF Core đã có sẵn cả hai**.
  - *(Buổi 27)* Nhận ra các kiểu repository bọc EF Core **làm hại** (generic repository, `SaveChanges` trong repository, trả `IEnumerable`) và kiểu **có ích**.
  - *(Buổi 27)* Tự đưa ra quan điểm: project của mình có nên thêm tầng repository không.
  - *(Buổi 28)* Cài đặt thiết kế buổi 27: Controller → Service → Repository, `IUnitOfWork` lưu một lần ở cuối nghiệp vụ.
  - *(Buổi 28)* Đăng ký DI tự động bằng **Scrutor** thay cho từng dòng `AddScoped` — và biết các bẫy của việc quét assembly.

- **Vị trí trong lộ trình**:
  - Dựa trên mục 08 (Web API) và mục 09 (API trên EF Core): `DbContext` Scoped ở mục 09 chính là ví dụ đầu tiên về lifetime.
  - Sau mục này: Caching (buổi 29–30) — `IMemoryCache` là Singleton, lại gặp câu hỏi lifetime.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. 3 lifetime (buổi 25)

DI container giữ hai loại "kho" instance:
- **Root provider**: sống cả đời app — nơi giữ Singleton.
- **Scope**: ASP.NET Core tạo **một scope cho mỗi request** (`HttpContext.RequestServices`), hết request thì dispose — nơi giữ Scoped.

| Lifetime | Đăng ký | Tạo instance mới khi | Ví dụ hay gặp |
|---|---|---|---|
| **Transient** | `AddTransient<I, T>()` | **Mỗi lần** được inject / resolve | Service nhẹ, không giữ state (mapper, validator) |
| **Scoped** | `AddScoped<I, T>()` | Mỗi **scope** (mỗi request) — trong một request dùng chung | `DbContext`, service nghiệp vụ, unit of work |
| **Singleton** | `AddSingleton<I, T>()` | **Một lần** cho cả app | Cache, config, `HttpClient` handler, `ILogger<T>` |

Kết quả thí nghiệm `/lifetimes` (đã chạy — mỗi ô là Guid của instance, viết tắt):

| | Request 1: endpoint / reporter | Request 2: endpoint / reporter |
|---|---|---|
| Transient | `9ec9…` / `d4c1…` — **khác nhau** | `7882…` / `7942…` — khác nhau |
| Scoped | `9d44…` / `9d44…` — **giống nhau** | `8767…` / `8767…` — giống nhau, **khác request 1** |
| Singleton | `99a0…` / `99a0…` | `99a0…` / `99a0…` — **mãi một instance** |

Container cũng lo **dispose**: instance `IDisposable` được dispose khi scope tạo ra nó kết thúc (Scoped / Transient → hết request; Singleton → app tắt).

### B. Captive dependency (buổi 25)

**Quy tắc:** một service chỉ nên phụ thuộc vào service sống **lâu bằng hoặc lâu hơn** nó: Singleton → chỉ Singleton; Scoped → Scoped, Singleton; Transient → gì cũng được.

Vi phạm → service sống ngắn bị **"bắt giữ"** (captive) bên trong service sống lâu: nó được tạo một lần lúc tạo Singleton rồi sống theo Singleton.

| Tình huống (đã thử) | Development | Production |
|---|---|---|
| Singleton nhận **Scoped** qua constructor | App **không khởi động**: `Cannot consume scoped service 'IScopedOperation' from singleton 'StatsCache'` | **Không lỗi** — mọi request dùng chung một instance Scoped |
| `BackgroundService` nhận Scoped qua constructor | Không khởi động: `... from singleton 'Microsoft.Extensions.Hosting.IHostedService'` | Không lỗi — mọi vòng lặp cùng một instance |
| Lấy Scoped từ root: `app.Services.GetRequiredService<IScopedOperation>()` | `Cannot resolve scoped service 'IScopedOperation' from root provider.` | Không lỗi — instance đó sống như Singleton |
| Singleton nhận **Transient** qua constructor | **Không lỗi** | **Không lỗi** — Transient bị giữ mãi, cả hai môi trường |

Vì sao hai môi trường khác nhau: `CreateBuilder` bật **`ValidateScopes`** (kiểm tra Scoped bị lấy từ root / bị Singleton giữ) và **`ValidateOnBuild`** (kiểm tra cả cây phụ thuộc lúc `Build()`) **chỉ khi Development** — vì kiểm tra tốn chi phí. Bật ở mọi môi trường:

```csharp
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateScopes = true;
    options.ValidateOnBuild = true;
});
```

(Đã thử: bật xong, Production cũng không khởi động khi có captive Scoped.) **Transient trong Singleton không bị kiểm tra nào bắt** — phải tự để ý.

Hậu quả thật của captive dependency với `DbContext`: một context dùng chung cho mọi request → lỗi khi chạy song song (`A second operation was started on this context instance...`), Change Tracker phình, dữ liệu cũ.

### C. Cách sửa (buổi 25)

| Cách | Khi nào |
|---|---|
| **Hạ lifetime** service phụ thuộc xuống Scoped | Service đó không thật sự cần sống cả đời app |
| **`IServiceScopeFactory`**: tự tạo scope, lấy service từ scope, dispose scope khi xong | Singleton / `BackgroundService` thật sự cần sống lâu nhưng mỗi lần làm việc cần service Scoped |
| `IDbContextFactory<T>` (`AddDbContextFactory`) | Riêng cho EF Core: tự tạo `DbContext` khi cần |

```csharp
public class SomeSingleton
{
    private readonly IServiceScopeFactory _scopeFactory;   // IServiceScopeFactory là Singleton → inject an toàn

    public SomeSingleton(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task DoWorkAsync()
    {
        await using var scope = _scopeFactory.CreateAsyncScope();   // giống một "request" riêng
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // ... dùng db; hết khối using → scope dispose → db dispose
    }
}
```

Code chạy lúc khởi động (seed dữ liệu, migrate) trong `Program.cs` cũng vậy: `using var scope = app.Services.CreateScope();` rồi lấy service từ `scope.ServiceProvider`, **không** lấy thẳng từ `app.Services`.

### D. Vì sao tách Service layer (buổi 26)

Trước khi tách, `CategoriesController.Delete` làm tất cả: tìm category, kiểm tra quy tắc "còn todo thì không xóa", xóa, lưu, rồi chọn status code. Sau khi tách:

| | Controller | Service |
|---|---|---|
| Lo việc | **HTTP**: route, model binding, validate request, chọn status code (200 / 201 / 204 / 404 / 409) | **Nghiệp vụ**: quy tắc, truy vấn, ghi dữ liệu |
| Phụ thuộc | Interface của service (`ITodoService`) | `AppDbContext` (sau này: Repository) |
| Biết về HTTP? | Có | **Không** — không `IActionResult`, không `HttpContext`, không status code |

Lợi ích:
- **Dùng lại**: cùng một `TodoService` gọi được từ Controller, Minimal API, `BackgroundService`, message consumer (track Microservices).
- **Test được**: unit test service không cần dựng web server; controller test được bằng service giả (mock) — buổi 50–51.
- **Một chỗ cho quy tắc**: quy tắc "còn todo thì không xóa" nằm trong `CategoryService`, ai gọi xóa cũng phải qua nó.
- Controller chỉ phụ thuộc **interface** → đổi cách cài đặt (EF Core → Dapper, thêm cache) không phải sửa controller.

### E. Service báo kết quả cho controller thế nào (buổi 26)

Service không được trả `NotFound()` / `Conflict()` (đó là HTTP). Các cách hay dùng:

| Cách | Ví dụ | Hợp khi |
|---|---|---|
| `null` / `bool` | `GetByIdAsync` → `null`; `UpdateAsync` → `false` = không tồn tại | Chỉ có 2 khả năng — đơn giản nhất |
| **enum kết quả** | `DeleteCategoryResult { Deleted, NotFound, HasTodos }` | Vài khả năng rõ ràng; controller `switch` sang status code |
| Exception tự định nghĩa + xử lý tập trung | `throw new NotFoundException(...)` → middleware / `IExceptionHandler` đổi thành 404 | Nhiều tầng gọi lồng nhau; code chính gọn — nhưng dùng exception cho luồng bình thường thì tốn và khó theo dõi |
| Result pattern | `Result<T>` mang `IsSuccess`, `Error` (tự viết hoặc thư viện) | Project lớn muốn thống nhất một kiểu trả lỗi |

Bài này dùng `null` / `bool` / enum — đủ rõ, không thêm thư viện.

```csharp
// Controller: chỉ "dịch" kết quả nghiệp vụ sang HTTP
var result = await _categoryService.DeleteAsync(id);
return result switch
{
    DeleteCategoryResult.NotFound => NotFound(),
    DeleteCategoryResult.HasTodos => Conflict(new { message = "..." }),
    _ => NoContent()
};
```

### F. Đăng ký DI cho cả project (buổi 26)

```csharp
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddScoped<ITodoService, TodoService>();
        services.AddScoped<ICategoryService, CategoryService>();
        return services;   // trả về để gọi nối tiếp được
    }
}

// Program.cs
builder.Services.AddApplicationServices();
```

- **Lifetime**: service dùng `AppDbContext` (Scoped) → service cũng **Scoped** (buổi 25: Singleton giữ Scoped là captive dependency).
- **Controller không phải service đăng ký trong DI** — MVC tự tạo controller mỗi request và lấy tham số constructor từ DI. Vì vậy `ValidateOnBuild` **không kiểm tra** constructor của controller: quên đăng ký `ITodoService` thì app vẫn khởi động, chỉ lỗi khi gọi endpoint (đã thử).
- Extension method: `Program.cs` gọn, mỗi tầng / module có hàm `AddXxx()` riêng — cách các thư viện vẫn làm (`AddControllers()`, `AddDbContext()`...). Buổi 28 thay danh sách đăng ký tay bằng Scrutor (quét assembly).

### G. Repository và Unit of Work là gì (buổi 27)

- **Repository**: một "bộ sưu tập trong bộ nhớ" của một loại đối tượng — `Add`, `Remove`, lấy theo điều kiện — che đi việc dữ liệu thật nằm ở database nào, viết SQL gì.
- **Unit of Work**: ghi nhận mọi thay đổi trong một nghiệp vụ, rồi **lưu tất cả trong một transaction** — hoặc tất cả thành công, hoặc không gì cả.

```
Service ──► Repository (TodoRepository, CategoryRepository)   ← lấy / thêm / xóa
       └──► Unit of Work.Commit()                              ← lưu mọi thay đổi một lần
```

### H. EF Core đã là Repository + Unit of Work (buổi 27)

| Pattern | Trong EF Core |
|---|---|
| Repository | `DbSet<TodoItem>` — `Add`, `Remove`, `Find`, LINQ `Where`... |
| Unit of Work | `DbContext` — Change Tracker ghi nhận thay đổi, **`SaveChanges()` lưu tất cả trong một transaction** |

Đã thử: thêm 2 todo rồi `SaveChanges()` một lần, todo thứ hai vi phạm `NOT NULL` → `SQLite Error 19: 'NOT NULL constraint failed: Todos.Title'` và todo thứ nhất **cũng không được lưu** (rollback cả lô).

DI giúp UoW chạy đúng: `AppDbContext` là Scoped → mọi service / repository trong **một request** nhận **cùng một** context (đã thử: `ReferenceEquals` = `true`; request khác thì `ContextId` khác).

### I. Repository bọc EF Core: kiểu gây hại (buổi 27)

**Generic repository** — `IRepository<T>` với `GetAll`, `GetById`, `Add`, `Update`, `Delete`, `Save` cho mọi entity:

| Vấn đề | Vì sao |
|---|---|
| Lặp lại thứ `DbSet<T>` đã có | Thêm một tầng mà không thêm khả năng nào |
| Mất các tính năng EF | `Include`, projection `Select`, `AsNoTracking`, `ExecuteDeleteAsync`... không có trong interface chung → hoặc bỏ không dùng (chậm hơn, N+1), hoặc thêm dần tham số cho đến khi interface phình to |
| Trả `IEnumerable<T>` | `.Where` chạy **trong bộ nhớ**: đã thử `GetAll().Where(t => t.IsDone).Count()` → SQL `SELECT ... FROM "Todos"` **không có `WHERE`**, kéo cả bảng về |
| Trả `IQueryable<T>` | SQL đúng (`SELECT COUNT(*) ... WHERE "t"."IsDone"`), nhưng service lại viết LINQ của EF → abstraction "thủng", không còn che được gì |
| `Save()` trong từng repository | Phá Unit of Work: đã thử `categoryRepo.Save()` thành công rồi `todoRepo.Save()` lỗi → category **đã lưu**, todo không → dữ liệu nửa vời |

### J. Khi nào repository có ích (buổi 27)

**Repository riêng theo nghiệp vụ** (không generic), method đặt tên theo **ý định**, cài đặt bên trong dùng đủ sức mạnh của EF Core:

```csharp
public interface ICategoryRepository
{
    Task<Category?> GetByIdAsync(int id);
    Task<bool> HasTodosAsync(int categoryId);            // ý định rõ, query tối ưu bên trong
    Task<List<CategorySummary>> GetSummaryAsync();       // projection một query — service không cần biết
    void Add(Category category);
    void Remove(Category category);
}
// Không có Save(): lưu bằng Unit of Work (DbContext.SaveChangesAsync) ở service
```

Có giá trị khi:
- Query phức tạp / lặp lại ở nhiều service → đặt tên, gom một chỗ.
- Trộn nguồn dữ liệu: EF Core cho ghi, Dapper cho một query nặng (mục 09) — service không cần biết.
- DDD: repository theo **aggregate root**, chặn việc sửa entity con không qua root.
- Muốn unit test service bằng mock repository (dù thường test với SQLite in-memory / Testcontainers thực tế hơn — buổi 52).

Ba lựa chọn hay gặp:

| | Service dùng thẳng `DbContext` | Repository riêng theo nghiệp vụ + `DbContext` làm UoW | Generic repository + class UoW tự viết |
|---|---|---|---|
| Code | Ít nhất | Vừa | Nhiều nhất |
| Dùng hết tính năng EF | ✅ | ✅ (bên trong repository) | ❌ thường mất |
| Service phụ thuộc EF | Có | Không | Không |
| Hợp với | CRUD, project nhỏ – vừa | Nghiệp vụ nhiều, query phức tạp, nhiều nguồn dữ liệu | Hiếm khi đáng — thường là thói quen từ thời ADO.NET |

### K. Ba tầng sau khi refactor (buổi 28)

```
TodosController ──► ITodoService ──► ITodoRepository ──► AppDbContext.Todos
  (HTTP)              (nghiệp vụ)  └─► IUnitOfWork ─────► AppDbContext.SaveChangesAsync()
```

| Tầng | Biết gì | Không biết gì |
|---|---|---|
| Controller | HTTP: route, status code, `IActionResult` | EF, SQL |
| Service | Nghiệp vụ: "category còn todo thì không xóa", `todo.Id = 0` | `AppDbContext`, LINQ của EF |
| Repository | Cách lấy / ghi dữ liệu bằng EF: `AsNoTracking`, `FindAsync`, projection, `ExecuteDeleteAsync` | HTTP, quy tắc nghiệp vụ |

- Repository **chỉ đánh dấu** thay đổi (`Add`, `Remove`, sửa entity đang tracking); **service** gọi `IUnitOfWork.SaveChangesAsync()` một lần.
- `UnitOfWork` chỉ bọc `AppDbContext.SaveChangesAsync()`. Vì `AppDbContext` Scoped nên repository và `UnitOfWork` trong một request dùng **cùng một** context (buổi 27).
- Đã thử: `repo.Add(todo)` mà không `SaveChanges` → database **0 dòng**, `todo.Id` vẫn `0`.
- Ngoại lệ: `ExecuteDeleteAsync` / `ExecuteUpdateAsync` chạy SQL **ngay**, không qua Change Tracker → nằm **ngoài** Unit of Work (đã thử: xóa xong không `SaveChanges`, todo vẫn mất). Dùng được cho thao tác đơn lẻ (`DELETE /todos/{id}`), nhưng không rollback cùng các thay đổi khác.

Tách tracking / không tracking bằng **tên method**: `GetByIdAsync` (AsNoTracking, để đọc) và `FindForUpdateAsync` (tracking, để sửa rồi lưu).

### L. Scrutor: quét assembly để đăng ký (buổi 28)

Trước (buổi 26) — mỗi class một dòng, thêm class mới phải nhớ sửa:

```csharp
services.AddScoped<ITodoService, TodoService>();
services.AddScoped<ICategoryService, CategoryService>();
// + 3 dòng repository, UnitOfWork...
```

Sau — [Extensions/ServiceCollectionExtensions.cs](TodoApi/Extensions/ServiceCollectionExtensions.cs), package `Scrutor` 7.0.0:

```csharp
services.Scan(scan => scan
    .FromAssemblyOf<TodoService>()                       // 1. Quét assembly nào
    .AddClasses(classes => classes.InNamespaces(          // 2. Lấy class nào
        typeof(TodoService).Namespace!,
        typeof(TodoRepository).Namespace!))
    .AsImplementedInterfaces()                           // 3. Đăng ký dưới service type nào
    .WithScopedLifetime());                              // 4. Lifetime
```

Kết quả (đã in `IServiceCollection`): đúng 5 đăng ký `ICategoryService → CategoryService`, `ITodoService → TodoService`, `ICategoryRepository`, `ITodoRepository`, `IUnitOfWork` — tất cả Scoped.

| Bước | Lựa chọn hay gặp |
|---|---|
| Nguồn | `FromAssemblyOf<T>()`, `FromAssemblies(...)`, `FromApplicationDependencies()` |
| Lọc class | `InNamespaces(...)`, `Where(t => t.Name.EndsWith("Service"))`, `AssignableTo<IMarker>()` |
| Service type | `AsImplementedInterfaces()` · `AsMatchingInterface()` (chỉ `IFoo` cho `Foo`) · `AsSelf()` · `AsSelfWithInterfaces()` |
| Trùng đăng ký | `UsingRegistrationStrategy(Append / Skip / Replace / Throw)` — mặc định Append |
| Lifetime | `WithScopedLifetime()` / `WithTransientLifetime()` / `WithSingletonLifetime()` |

### M. Scrutor chỉ là đăng ký tay viết gọn (buổi 28)

- Scrutor chỉ **thêm `ServiceDescriptor`** vào `IServiceCollection` lúc khởi động — runtime vẫn là container mặc định của ASP.NET Core, không chậm thêm khi resolve.
- `ValidateOnBuild` (Development) vẫn bắt lỗi thiếu đăng ký: đã thử chỉ quét namespace `Services` (quên `Repositories`) → `builder.Build()` ném `AggregateException: ... Unable to resolve service for type 'TodoApi.Repositories.ICategoryRepository' while attempting to activate 'TodoApi.Services.CategoryService'`.
- Đổi lại: nhìn file đăng ký **không còn thấy danh sách** service — phải hiểu quy ước (namespace / hậu tố tên) mới biết class nào được đăng ký.

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Lab lifetime và captive dependency — `LifetimeLab` (buổi 25)

**Đã tạo sẵn:**
- Project `src/10_DependencyInjection/LifetimeLab` (`DependencyInjectionLab`, .NET 10), đã thêm vào solution.
- `Services/Operation.cs`: class `Operation` mang `OperationId` (Guid), 3 interface `ITransientOperation` / `IScopedOperation` / `ISingletonOperation`.
- `Services/OperationReporter.cs`: nơi inject thứ hai trong cùng request.
- `Services/StatsCache.cs`: service sẽ là Singleton nhưng nhận `IScopedOperation` — **cố ý gây captive dependency**.
- `Workers/ReportWorker.cs`: `BackgroundService` chạy mỗi 3 giây, phần lấy service đang `TODO`.
- `Program.cs`: endpoint `/lifetimes`, `/cache` sẵn; các `TODO (bước N)` cho phần đăng ký. Request mẫu trong `DependencyInjectionLab.http`.

**Bước 1 — đăng ký 3 lifetime (tự viết).** Trong `Program.cs`: `Operation` qua 3 interface với 3 lifetime, `OperationReporter` Scoped. Chạy app, gọi `/lifetimes` **hai lần**.

**Bước 2 — gây captive dependency.** Đăng ký `StatsCache` là **Singleton**.
1. Chạy bình thường (Development) — app có lên không?
2. Chạy giả lập Production (PowerShell, đứng ở thư mục gốc `learning-notes`):
   ```powershell
   $env:ASPNETCORE_ENVIRONMENT = "Production"
   dotnet run --project src/10_DependencyInjection/LifetimeLab --no-launch-profile --urls http://localhost:5246
   ```
   Gọi `/cache` hai lần. (Xong thì `Remove-Item Env:ASPNETCORE_ENVIRONMENT` hoặc mở terminal mới.)

> Phải có `--no-launch-profile`: không có thì `dotnet run` lấy profile trong `launchSettings.json`, profile đó đặt `ASPNETCORE_ENVIRONMENT=Development` **ghi đè** biến bạn vừa set (bẫy 4.E).

**Bước 3 — sửa `StatsCache` (tự viết).** Nhận `IServiceScopeFactory` thay vì `IScopedOperation`; mỗi lần `GetOperationId()` tạo scope mới, lấy `IScopedOperation` từ scope (mục 2.C). Chạy lại Production, gọi `/cache` hai lần.

**Bước 4 — background job dùng service Scoped (tự viết).** Trong `ReportWorker`: inject `IServiceScopeFactory`, mỗi vòng lặp tạo scope, lấy `IScopedOperation`, log `OperationId`. Đăng ký `AddHostedService<ReportWorker>()`. Xem console vài vòng.

**Bước 5 — bật kiểm tra ở mọi môi trường (tự viết).** Thêm `UseDefaultServiceProvider` (mục 2.B). Tạm trả `StatsCache` về nhận `IScopedOperation` (hoặc thêm một Singleton nhận Scoped), chạy Production như bước 2.

**Đoán trước khi chạy:**
1. Bước 1: trong **một** request, 2 Guid của Transient giống hay khác? Scoped? Giữa **hai** request thì sao?
2. Bước 2.1: app báo lỗi lúc **khởi động** hay lúc **gọi `/cache`**? Lỗi gì?
3. Bước 2.2 (Production): gọi `/cache` hai lần, hai Guid giống hay khác? Có lỗi không?
4. Đổi `StatsCache` nhận `ITransientOperation` thay vì `IScopedOperation`, chạy Development — có lỗi không?
5. Bước 4: nếu `ReportWorker` nhận thẳng `IScopedOperation` qua constructor thì sao?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. Transient: **khác** nhau ngay trong một request (mỗi lần inject một instance). Scoped: **giống** nhau trong một request, **khác** giữa hai request. Singleton: giống nhau mãi.
2. Lúc **khởi động** — `ValidateOnBuild` kiểm tra cả cây phụ thuộc trong `Build()`: `Cannot consume scoped service 'IScopedOperation' from singleton 'StatsCache'`. App không lên.
3. **Giống nhau**, không lỗi — `IScopedOperation` bị giữ trong Singleton, mọi request dùng chung. Sau bước 3 thì mỗi lần một Guid mới.
4. **Không lỗi** ở cả Development lẫn Production — Transient bị giữ mãi nhưng không kiểm tra nào bắt (bẫy 4.B).
5. Development: app không khởi động — `Cannot consume scoped service 'IScopedOperation' from singleton 'Microsoft.Extensions.Hosting.IHostedService'`. Production: chạy, nhưng mọi vòng lặp cùng một Guid.

</details>

### B. Tách Service layer cho `TodoApi` (buổi 26)

> Buổi 26–28: phần này đã làm nhiều ở công việc → **Claude viết code**, mình đọc thay đổi và trả lời câu hỏi. Các bước dưới đây mô tả việc đã làm; code hiện tại của `TodoApi` là trạng thái sau buổi 28 (mục 3.D).

**Đã tạo sẵn:**
- Mục 10 giờ có 2 project: `LifetimeLab/` (lab buổi 25, đã chuyển vào đây) và **`TodoApi/`** (chép từ mục 09, namespace `TodoApi`, cổng **5088**). Bỏ phần Dapper / bench — mục 09 vẫn giữ.
- `TodoApi` ở trạng thái **trước khi tách**: `TodosController`, `CategoriesController` dùng thẳng `AppDbContext`. `CategoriesController` có thêm `GET` danh sách, `POST` tạo category và quy tắc **xóa category còn todo → 409 Conflict**.
- `Services/ITodoService.cs`, `ICategoryService.cs` (kèm enum `DeleteCategoryResult`): interface đã viết sẵn, chú thích ý nghĩa giá trị trả về.
- `Services/TodoService.cs`, `CategoryService.cs`: constructor nhận `AppDbContext`, các method `TODO`.
- `Extensions/ServiceCollectionExtensions.cs`: `AddApplicationServices()` rỗng, `TODO`.
- `TodoApi.http`: request cho categories (tạo, xóa 404 / 409 / 204, seed); `postman/TodoApi.postman_collection.json`: 9 request Todo.

**Bước 0 — tạo database.** Đứng ở thư mục gốc `learning-notes`:

```powershell
dotnet ef database update --project src/10_DependencyInjection/TodoApi
```

**Bước 1 — viết service.** Chuyển logic từ hai controller sang `TodoService`, `CategoryService` — giữ nguyên cách query của mục 09, chỉ đổi kiểu trả về theo interface. Quy tắc "còn todo thì không xóa" trả `DeleteCategoryResult.HasTodos`.

**Bước 2 — controller chỉ gọi service.** Hai controller nhận `ITodoService` / `ICategoryService` thay cho `AppDbContext`; mỗi action: gọi service → đổi kết quả thành status code (mục 2.E). Xong bước này, controller **không còn** `using Microsoft.EntityFrameworkCore` hay `TodoApi.Data`.

**Bước 3 — đăng ký.** Điền `AddApplicationServices()`, gọi trong `Program.cs` ở chỗ `TODO (bước 3)`.

**Bước 4 — test.** Chạy profile `http` (cổng 5088). Postman: import collection, chạy 9 request Todo — phải xanh như trước khi refactor. File `.http`: seed → tạo category rỗng → xóa category có todo (409) → xóa category rỗng (204) → xóa id không tồn tại (404).

`DevController` (seed) vẫn dùng thẳng `AppDbContext` — công cụ dev, không phải nghiệp vụ, để nguyên.

**Đoán trước khi chạy:**
1. Làm xong bước 1–2 nhưng **quên bước 3**: app có khởi động không? Lỗi gì, lúc nào?
2. Đăng ký `AddSingleton<ITodoService, TodoService>()`: chuyện gì xảy ra (Development)?
3. Hai service phụ thuộc lẫn nhau qua constructor (A cần B, B cần A): chuyện gì xảy ra?
4. Vì sao `CategoryService.DeleteAsync` trả enum mà không trả `bool` như `TodoService.DeleteAsync`?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. App **vẫn khởi động** (controller không được `ValidateOnBuild` kiểm tra). Gọi `/api/todos` → **500**: `Unable to resolve service for type 'TodoApi.Services.ITodoService' while attempting to activate 'TodoApi.Controllers.TodosController'.`
2. App **không khởi động**: `Cannot consume scoped service 'TodoApi.Data.AppDbContext' from singleton 'TodoApi.Services.ITodoService'.` — captive dependency của buổi 25.
3. App không khởi động (Development): `A circular dependency was detected for the service of type '...A'.` — container không thể tạo A khi chưa có B và ngược lại.
4. Xóa category có **3 kết quả** (xóa được / không tồn tại / còn todo) → controller cần phân biệt để trả 204 / 404 / 409; `bool` chỉ chứa được 2.

</details>

### C. Thí nghiệm Repository / Unit of Work và quan điểm (buổi 27)

> Claude chạy thí nghiệm trên bản sao `TodoApi` (thêm tạm `Repo<T>` generic có `Add`, `SaveAsync`, `GetAllEnumerable`, `GetAllQueryable`), bật log SQL. Bạn đoán trước rồi đối chiếu.

**Đoán:**
1. Thêm todo hợp lệ A và todo không hợp lệ B (Title `null`), gọi `SaveChanges()` **một lần**. A có được lưu không?
2. `categoryRepo.Add(...)` + `categoryRepo.Save()`, rồi `todoRepo.Add(B không hợp lệ)` + `todoRepo.Save()`. Category có được lưu không?
3. Repository trả `IEnumerable<TodoItem> GetAll()`, service viết `GetAll().Where(t => t.IsDone).Count()`. SQL gửi xuống có `WHERE` không? Nếu trả `IQueryable<TodoItem>` thì sao?
4. Trong một request, `TodoRepository` và `CategoryRepository` nhận `AppDbContext` qua constructor — cùng một instance hay hai instance?

<details>
<summary>Kết quả (đã chạy)</summary>

1. **Không** — `SaveChanges()` là một transaction: B lỗi (`NOT NULL constraint failed: Todos.Title`) → cả lô rollback, A không được lưu. `DbContext` chính là Unit of Work.
2. **Có** — category đã lưu ở lần `Save()` đầu (transaction riêng), todo lỗi ở lần sau → dữ liệu nửa vời. Repository tự `Save()` phá Unit of Work.
3. `IEnumerable`: SQL `SELECT "t"."Id", "t"."CategoryId", "t"."IsDone", "t"."Title" FROM "Todos" AS "t"` — **không có `WHERE`**, kéo cả bảng rồi lọc trong bộ nhớ. `IQueryable`: `SELECT COUNT(*) FROM "Todos" AS "t" WHERE "t"."IsDone"` — đúng, nhưng service đang viết LINQ của EF.
4. **Cùng một instance** (`ReferenceEquals` = `true`) — `AppDbContext` Scoped; vì vậy một `SaveChanges()` lưu được thay đổi của cả hai repository.

</details>

**Quan điểm của tôi** (kết quả buổi 27):

- **Không dùng generic repository quanh EF Core.**
  - Ban đầu tôi nghĩ nên dùng vì `GetAll`, `GetById`, `Add`, `Update`, `Delete` lặp lại ở mọi service, viết generic thì đỡ công. Nhưng các hàm đó `DbSet<T>` đã có sẵn (`FindAsync`, `ToListAsync`, `Add`, `Remove`, Change Tracker tự phát hiện sửa), nên generic repo không bớt được code lặp mà còn thêm một tầng phải bảo trì.
  - Cái giá đã thấy trong thí nghiệm: `Save()` trong repository phá Unit of Work (dữ liệu nửa vời); trả `IEnumerable` kéo cả bảng về; interface chung mất `Include`, projection, `AsNoTracking` — hoặc phải trả `IQueryable` và lớp bọc bị thủng.
- **CRUD nhỏ – vừa:** service dùng thẳng `AppDbContext` (`DbSet` là repository, `DbContext` là Unit of Work).
- **Nghiệp vụ nhiều / query phức tạp / trộn EF + Dapper:** repository **riêng theo nghiệp vụ**, method đặt tên theo ý định (`HasTodosAsync`, `GetSummaryAsync`), bên trong dùng đủ tính năng EF, trả kết quả đã lọc, **không có `Save()`** — service gọi `SaveChangesAsync()` một lần ở cuối nghiệp vụ.
- Generic repository chỉ đáng cân nhắc khi team / framework đã thống nhất dùng (vd. ABP) — khi đó vẫn giữ các nguyên tắc trên.

### D. Repository + `IUnitOfWork`, đăng ký bằng Scrutor (buổi 28)

> Claude viết code; thí nghiệm Scrutor chạy trên bản sao `TodoApi` (in `IServiceCollection` sau từng kiểu `Scan`).

Thay đổi trong [TodoApi/](TodoApi/):

| File | Thay đổi |
|---|---|
| `Repositories/ITodoRepository.cs`, `TodoRepository.cs` | Mới — `GetAllAsync`, `GetByIdAsync`, `FindForUpdateAsync`, `Add`, `DeleteByIdAsync` |
| `Repositories/ICategoryRepository.cs`, `CategoryRepository.cs` | Mới — `GetAllAsync`, `GetSummaryAsync`, `FindAsync`, `HasTodosAsync`, `Add`, `Remove` |
| `Repositories/IUnitOfWork.cs`, `UnitOfWork.cs` | Mới — `SaveChangesAsync()` bọc `AppDbContext` |
| `Services/TodoService.cs`, `CategoryService.cs` | Bỏ `AppDbContext`, nhận repository + `IUnitOfWork` |
| `Extensions/ServiceCollectionExtensions.cs` | `AddScoped` từng dòng → `services.Scan(...)` |
| `TodoApi.csproj` | Thêm `Scrutor` 7.0.0 |

Controller và `ITodoService` / `ICategoryService` **không đổi một dòng** — tách tầng đúng thì sửa tầng dưới không lan lên trên. Đã chạy lại: Todo 200 / 201 / 204 / 404, PUT id không tồn tại 404; Category POST 201, DELETE còn todo 409, rỗng 204, không tồn tại 404; summary 200.

`DevController` (seed dữ liệu khi học) vẫn dùng thẳng `AppDbContext` — công cụ dev, không đáng thêm tầng.

**Đoán:**
1. Bỏ bộ lọc `InNamespaces`, chỉ còn `.AddClasses().AsImplementedInterfaces()` — ngoài 5 service / repository, còn class nào của project bị đăng ký?
2. `Program.cs` đã có `AddScoped<ITodoService, TodoService>()` rồi gọi thêm `Scan(...)`. Có bao nhiêu đăng ký `ITodoService`?
3. Class `ClockAndId : IClock, IIdGen`, quét bằng `AsImplementedInterfaces().WithScopedLifetime()`. Trong **một scope**, resolve `IClock` và `IIdGen` — cùng instance không?
4. Quên quét namespace `Repositories`. Lỗi xuất hiện lúc nào: lúc build, lúc khởi động, hay lúc gọi API?
5. `todoRepo.DeleteByIdAsync(id)` (bên trong `ExecuteDeleteAsync`) mà service **không** gọi `SaveChangesAsync()`. Todo còn trong database không?

<details>
<summary>Kết quả (đã chạy)</summary>

1. `AppDbContext` bị đăng ký **7 lần** dưới các interface nó implement: `IDisposable`, `IAsyncDisposable`, `IInfrastructure<IServiceProvider>`, `IDbContextDependencies`, `IDbSetCache`, `IDbContextPoolable`, `IResettableService`. Controller không bị đăng ký (`ControllerBase` không implement interface nào). → Luôn lọc (namespace / hậu tố / interface đánh dấu).
2. **2** — mặc định `RegistrationStrategy.Append`; resolve `ITodoService` lấy cái cuối, `IEnumerable<ITodoService>` nhận cả hai. `UsingRegistrationStrategy(RegistrationStrategy.Skip)` → còn 1.
3. **Không** (`False`) — `AsImplementedInterfaces` tạo một đăng ký riêng cho mỗi interface → 2 instance. Muốn chung một instance: `AsSelfWithInterfaces()` → `True`.
4. **Lúc khởi động** (`builder.Build()`) ở Development — `ValidateOnBuild` kiểm tra `CategoryService` cần `ICategoryRepository` mà không có. Production không validate → lỗi 500 lúc gọi API (buổi 25).
5. **Không còn** — `ExecuteDeleteAsync` chạy `DELETE` ngay, không chờ `SaveChanges` → nằm ngoài Unit of Work.

</details>

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Singleton (hoặc `BackgroundService`) nhận service Scoped qua constructor (buổi 25)

- **Vấn đề**: Development báo lỗi ngay, nhưng Production **im lặng** — instance Scoped (thường là `DbContext`) bị mọi request / mọi vòng lặp dùng chung → lỗi chạy song song, dữ liệu cũ, rò bộ nhớ. Bug chỉ lộ ra khi có tải thật.
- **Best Practice**: Singleton / hosted service dùng `IServiceScopeFactory` tạo scope cho mỗi lần làm việc; bật `ValidateScopes` + `ValidateOnBuild` ở mọi môi trường để lỗi lộ sớm.

### B. Singleton nhận service Transient (buổi 25)

- **Vấn đề**: không môi trường nào báo lỗi (đã thử), nhưng Transient chỉ được tạo một lần và sống mãi trong Singleton. Nếu Transient đó giữ state hoặc lại phụ thuộc vào thứ không thread-safe → lỗi khó tìm.
- **Best Practice**: khi đăng ký Singleton, đọc constructor của nó — mọi phụ thuộc phải là Singleton thật sự an toàn khi dùng chung.

### C. Lấy service Scoped thẳng từ `app.Services` (buổi 25)

- **Vấn đề**: code seed / migrate lúc khởi động viết `app.Services.GetRequiredService<AppDbContext>()` → Development: `Cannot resolve scoped service ... from root provider`; Production: chạy được nhưng `DbContext` đó nằm ở root, sống như Singleton và chỉ được dispose khi app tắt.
- **Best Practice**: `using var scope = app.Services.CreateScope();` rồi `scope.ServiceProvider.GetRequiredService<AppDbContext>()`.

### D. Resolve Transient `IDisposable` từ root (buổi 25)

- **Vấn đề**: container giữ tham chiếu tới mọi instance `IDisposable` nó tạo để dispose sau. Lấy từ root thì "sau" là **lúc app tắt** (đã thử: resolve 1000 lần từ `app.Services` → `created = 1000`, `disposed = 0`) → rò bộ nhớ. Lấy trong request thì dispose ngay khi hết request.
- **Best Practice**: chỉ resolve trong scope (request, hoặc scope tự tạo); service cần tạo nhiều instance tạm thì dùng factory và tự dispose.

### E. Thử Production bằng `dotnet run` nhưng vẫn chạy Development (buổi 25, gặp khi soạn bài)

- **Vấn đề**: `$env:ASPNETCORE_ENVIRONMENT = "Production"` rồi `dotnet run` → log vẫn `Hosting environment: Development`, vì profile trong `launchSettings.json` ghi đè biến môi trường. Kết luận sai "Production cũng báo lỗi".
- **Best Practice**: `dotnet run --no-launch-profile`, hoặc `--launch-profile` một profile Production; luôn đọc dòng `Hosting environment:` trong log để chắc.

### F. Tạo scope trong constructor của Singleton (buổi 25, gặp khi làm bài)

- **Vấn đề**: "sửa" captive bằng cách inject `IServiceScopeFactory` nhưng gọi `CreateScope().ServiceProvider.GetRequiredService<IScopedOperation>()` **trong constructor** rồi lưu vào field → constructor của Singleton chạy một lần → vẫn một instance Scoped dùng mãi (Production: mọi request cùng Guid). Tệ hơn: constructor giờ chỉ còn `IServiceScopeFactory` nên **`ValidateOnBuild` không còn bắt được** — lỗi bị giấu đi. Scope cũng không bao giờ được dispose.
- **Best Practice**: field chỉ giữ **factory**; tạo scope **bên trong method**, mỗi lần làm việc một scope, bọc `using` để dispose.

### G. Service biết về HTTP (buổi 26)

- **Vấn đề**: service trả `IActionResult`, nhận `HttpContext`, hay ném exception mang status code → service chỉ dùng được từ controller (không từ background job, consumer, Minimal API), unit test phải dựng HTTP.
- **Best Practice**: service trả kiểu nghiệp vụ (`TodoItem?`, `bool`, enum, `Result<T>`); controller là nơi duy nhất đổi kết quả sang status code.

### H. Quên đăng ký service — app vẫn khởi động (buổi 26)

- **Vấn đề**: controller không nằm trong DI container nên `ValidateOnBuild` không kiểm tra constructor của nó → thiếu đăng ký chỉ lộ ra khi gọi đúng endpoint đó (500, đã thử). Endpoint ít dùng có thể lọt lên production.
- **Best Practice**: gom đăng ký vào `AddApplicationServices()` để dễ rà; có integration test gọi qua mọi endpoint (buổi 52); buổi 28 dùng Scrutor để không phải nhớ đăng ký tay.

### I. Đăng ký service dùng `DbContext` là Singleton (buổi 26)

- **Vấn đề**: `AddSingleton<ITodoService, TodoService>()` trong khi `TodoService` nhận `AppDbContext` → captive dependency (Development: app không khởi động, đã thử; Production: một `DbContext` cho mọi request).
- **Best Practice**: lifetime của service ≤ lifetime của thứ nó phụ thuộc — dùng `DbContext` thì Scoped.

### J. Service phụ thuộc vòng tròn (buổi 26)

- **Vấn đề**: `TodoService` cần `CategoryService` và `CategoryService` cần `TodoService` → `A circular dependency was detected` (đã thử). Thường là dấu hiệu chia trách nhiệm chưa rõ.
- **Best Practice**: tách phần dùng chung ra service thứ ba mà cả hai cùng phụ thuộc; hoặc để một bên gọi thẳng dữ liệu nó cần thay vì gọi service kia.

### K. Repository tự gọi `SaveChanges()` (buổi 27)

- **Vấn đề**: mỗi repository có `Save()` → một nghiệp vụ chạm 2 repository thành 2 transaction; lỗi ở giữa để lại dữ liệu nửa vời (đã thử).
- **Best Practice**: repository chỉ thêm / sửa / xóa trong Change Tracker; **service** gọi `SaveChangesAsync()` một lần ở cuối nghiệp vụ (hoặc qua `IUnitOfWork.SaveChangesAsync()` nếu không muốn service thấy `DbContext`).

### L. Repository trả `IEnumerable<T>` (buổi 27)

- **Vấn đề**: mọi `Where` / `Count` / `OrderBy` phía sau chạy trong bộ nhớ sau khi đã kéo **cả bảng** (đã thử: SQL không có `WHERE`). Dữ liệu nhỏ thì không thấy, lên vài trăm nghìn dòng là sập.
- **Best Practice**: điều kiện lọc nằm **trong** method repository (`GetDoneTodosAsync()`, `CountDoneAsync()`), trả kết quả đã lọc (`List<T>`, số...).

### M. Generic repository làm mất tính năng EF Core (buổi 27)

- **Vấn đề**: `IRepository<T>.GetById / GetAll` không có `Include`, projection, `AsNoTracking`, `ExecuteDelete` → hoặc chịu chậm (thêm query, N+1), hoặc thêm dần `includes`, `asNoTracking`, `selector`... cho đến khi interface còn phức tạp hơn chính `DbSet<T>`.
- **Best Practice**: repository riêng theo nghiệp vụ, method theo ý định; bên trong dùng thoải mái API của EF.

### N. Repository trả `IQueryable<T>` "cho linh hoạt" (buổi 27)

- **Vấn đề**: SQL đúng, nhưng service viết `Include`, `AsNoTracking`, LINQ chỉ EF dịch được → service vẫn phụ thuộc EF, đổi nguồn dữ liệu là vỡ; query rải khắp service — đúng thứ repository định gom lại.
- **Best Practice**: đã cho service dùng `IQueryable` thì dùng thẳng `DbContext` cho thật thà; còn đã có repository thì giữ query bên trong nó.

### O. Quét không lọc (buổi 28)

- **Vấn đề**: `.AddClasses().AsImplementedInterfaces()` đăng ký mọi class có interface: `AppDbContext` thành `IDisposable`, `IAsyncDisposable`... (đã thử: 7 đăng ký thừa); class tiện ích, class của test... cũng vào container.
- **Best Practice**: lọc bằng namespace (`InNamespaces`), hậu tố tên (`Where(t => t.Name.EndsWith("Service"))`) hoặc interface đánh dấu (`AssignableTo<IScopedService>()`).

### P. Vừa đăng ký tay vừa quét (buổi 28)

- **Vấn đề**: mặc định Append → đăng ký trùng (đã thử: 2 đăng ký `ITodoService`). Lifetime khác nhau giữa hai đăng ký thì cái cuối thắng — rất khó đoán.
- **Best Practice**: một nguồn đăng ký cho mỗi service; nếu cần đăng ký tay riêng (factory, lifetime khác) thì đặt **trước** `Scan` và dùng `UsingRegistrationStrategy(RegistrationStrategy.Skip)`.

### Q. Một class nhiều interface với `AsImplementedInterfaces` (buổi 28)

- **Vấn đề**: mỗi interface một đăng ký → cùng scope (thậm chí Singleton) vẫn ra 2 instance (đã thử: `ReferenceEquals` = `False`). State trong class bị tách đôi.
- **Best Practice**: dùng `AsSelfWithInterfaces()` khi class cần là một instance cho mọi interface; `AsMatchingInterface()` khi chỉ muốn `IFoo` cho `Foo`.

### R. `ExecuteDeleteAsync` / `ExecuteUpdateAsync` trong repository (buổi 28)

- **Vấn đề**: chạy SQL ngay, không qua Change Tracker → không nằm trong Unit of Work; nghiệp vụ lỗi ở bước sau thì phần đã xóa / sửa **không rollback** (đã thử: không `SaveChanges` mà todo vẫn mất).
- **Best Practice**: chỉ dùng cho thao tác đơn lẻ; cần nhiều bước cùng thành công / thất bại thì `Remove` + `SaveChanges`, hoặc bọc `BeginTransactionAsync()`. Ghi chú rõ ở interface repository (như `ITodoRepository.DeleteByIdAsync`).

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1 (buổi 25): Transient, Scoped, Singleton khác nhau thế nào? Cho ví dụ mỗi loại.**

- **Trả lời**:
  - Transient: mỗi lần inject một instance mới — service nhẹ, không state (validator, mapper).
  - Scoped: một instance cho mỗi scope (mỗi request), dùng chung trong request — `DbContext`, service nghiệp vụ.
  - Singleton: một instance cả đời app — cache, config, `ILogger<T>`; phải thread-safe vì mọi request dùng chung.

**Câu hỏi 2 (buổi 25): Captive dependency là gì? Vì sao Development báo lỗi mà Production thì không?**

- **Trả lời**:
  - Service sống lâu (Singleton) giữ một service sống ngắn hơn (Scoped / Transient) qua constructor → service sống ngắn bị kéo dài thành Singleton, vd. một `DbContext` dùng chung cho mọi request.
  - `ValidateScopes` / `ValidateOnBuild` chỉ bật mặc định ở Development (vì tốn chi phí) → Production không kiểm tra, lỗi âm thầm. Bật ở mọi môi trường bằng `UseDefaultServiceProvider`. Transient trong Singleton thì không kiểm tra nào bắt.

**Câu hỏi 3 (buổi 25): `BackgroundService` (hoặc một Singleton) cần dùng `DbContext` thì làm thế nào?**

- **Trả lời**:
  - Không inject `DbContext` qua constructor. Inject `IServiceScopeFactory`, mỗi lần làm việc `CreateAsyncScope()`, lấy `DbContext` từ `scope.ServiceProvider`, xong thì dispose scope — mỗi lần chạy như một request riêng.
  - Riêng EF Core có thể dùng `IDbContextFactory<T>` để tự tạo và dispose context.

**Câu hỏi 4 (buổi 26): Vì sao tách Service layer? Controller làm gì, service làm gì?**

- **Trả lời**:
  - Controller chỉ lo HTTP: nhận request, validate, gọi service, đổi kết quả sang status code. Service lo nghiệp vụ và truy cập dữ liệu, không biết gì về HTTP.
  - Lợi ích: dùng lại service ở nơi khác (Minimal API, background job, consumer), unit test service / mock service khi test controller, quy tắc nghiệp vụ nằm một chỗ, đổi cách cài đặt không phải sửa controller.

**Câu hỏi 5 (buổi 26): Service báo "không tìm thấy" hay "vi phạm quy tắc" cho controller thế nào mà không dính tới HTTP?**

- **Trả lời**:
  - Trả kiểu nghiệp vụ: `null` / `bool` khi chỉ có 2 khả năng, enum kết quả khi có nhiều khả năng, hoặc Result pattern; controller `switch` sang 404 / 409...
  - Hoặc ném exception tự định nghĩa (`NotFoundException`) rồi xử lý tập trung bằng middleware / `IExceptionHandler` — gọn nhưng dùng exception cho luồng bình thường thì tốn và khó theo dõi.

**Câu hỏi 6 (buổi 26): Service dùng `DbContext` đăng ký lifetime gì? Đăng ký cho cả project thế nào cho gọn?**

- **Trả lời**:
  - Scoped — `DbContext` là Scoped, service sống lâu hơn (Singleton) sẽ giữ nó thành captive dependency.
  - Gom các dòng `AddScoped<IXxxService, XxxService>()` vào một extension method `AddApplicationServices(this IServiceCollection)`, `Program.cs` chỉ gọi một dòng. Project lớn dùng Scrutor quét assembly để tự đăng ký.

**Câu hỏi 7 (buổi 27): Repository và Unit of Work là gì? EF Core có sẵn chưa?**

- **Trả lời**:
  - Repository: tập hợp đối tượng kiểu "trong bộ nhớ" (thêm, xóa, lấy theo điều kiện), che chi tiết lưu trữ. Unit of Work: ghi nhận thay đổi của một nghiệp vụ và lưu tất cả trong một transaction.
  - EF Core có sẵn cả hai: `DbSet<T>` là repository, `DbContext` + `SaveChanges()` là Unit of Work (một transaction cho cả lô thay đổi); `DbContext` Scoped nên mọi nơi trong một request dùng chung.

**Câu hỏi 8 (buổi 27): Có nên bọc generic repository quanh EF Core không? Quan điểm của bạn?**

- **Trả lời** (quan điểm đã chốt: mục 3.C):
  - Generic repository thường **không nên**: lặp lại `DbSet<T>`, mất tính năng EF (`Include`, projection, `AsNoTracking`, bulk), dễ trả `IEnumerable` kéo cả bảng hoặc trả `IQueryable` làm abstraction thủng; `Save()` trong repository phá Unit of Work.
  - Project CRUD nhỏ – vừa: service dùng thẳng `DbContext` là đủ. Nghiệp vụ nhiều, query phức tạp, trộn EF + Dapper, DDD: repository riêng theo nghiệp vụ, method theo ý định, `DbContext` làm Unit of Work.

**Câu hỏi 9 (buổi 27): Nếu có repository, ai gọi `SaveChanges()`? Vì sao?**

- **Trả lời**:
  - Service (hoặc `IUnitOfWork` mà service gọi), một lần ở cuối nghiệp vụ — vì một nghiệp vụ có thể chạm nhiều repository, cần lưu chung một transaction. Repository tự `Save()` thì lỗi giữa chừng để lại dữ liệu nửa vời.
  - Không chia "một bảng thì repository lưu, nhiều bảng thì service lưu": repository không biết mình đang nằm trong nghiệp vụ nào; nghiệp vụ một bảng hôm nay mai thêm bảng thứ hai (vd. ghi log, audit) là thành hai transaction mà không ai để ý. Một quy tắc duy nhất — service lưu — thì không phải nhớ ngoại lệ.

**Câu hỏi 10 (buổi 28): Sau khi refactor, Controller, Service, Repository mỗi tầng làm gì? Ai gọi `SaveChanges`?**

- **Trả lời**:
  - Controller: HTTP (route, nhận request, trả status code). Service: nghiệp vụ, không biết EF. Repository: lấy / ghi dữ liệu bằng EF, method đặt tên theo ý định.
  - Repository chỉ đánh dấu thay đổi; service gọi `IUnitOfWork.SaveChangesAsync()` một lần cuối nghiệp vụ — một transaction cho mọi repository vì cùng `AppDbContext` Scoped.

**Câu hỏi 11 (buổi 28): Scrutor làm gì? Được và mất gì so với `AddScoped` từng dòng?**

- **Trả lời**:
  - Quét assembly lúc khởi động, lọc class, tự thêm đăng ký (`AsImplementedInterfaces`, lifetime). Runtime vẫn là container mặc định.
  - Được: thêm service mới không phải sửa file đăng ký, không quên đăng ký. Mất: không nhìn thấy danh sách đăng ký; quét không lọc thì đăng ký thừa (vd. `AppDbContext` thành `IDisposable`); đăng ký tay + quét thì trùng.

**Câu hỏi 12 (buổi 28): Class `A : IX, IY` đăng ký bằng `AsImplementedInterfaces().WithScopedLifetime()`. Trong một request, `IX` và `IY` có cùng instance không? Muốn cùng thì làm sao?**

- **Trả lời**:
  - Không — mỗi interface một đăng ký riêng → 2 instance.
  - Dùng `AsSelfWithInterfaces()`: đăng ký `A` một lần, các interface trỏ về cùng instance đó.

---

## 6. Các buổi trong mục

- [x] **Buổi 25:** Scoped, Transient, Singleton và lỗi captive dependency *(mục 2.A–C, 3.A, 4.A–F)*
- [x] **Buổi 26:** Tách Service layer, đăng ký DI cho toàn bộ project *(mục 2.D–F, 3.B, 4.G–J)*
- [x] **Buổi 27:** Repository pattern và Unit of Work — có nên dùng cùng EF Core không *(mục 2.G–J, 3.C, 4.K–N)*
- [x] **Buổi 28:** Refactor project theo Service và Repository, dùng Scrutor auto-registration *(mục 2.K–M, 3.D, 4.O–R)*
