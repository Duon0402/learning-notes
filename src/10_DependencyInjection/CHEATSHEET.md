# Dependency Injection — Sổ tay tra cứu (Mục 10)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md).
>
> Phiên bản: .NET 10, container có sẵn `Microsoft.Extensions.DependencyInjection`, EF Core 10, Scrutor 7.0.0. Các snippet đăng ký / resolve đã chạy thử trên project nháp .NET 10.

## Mục lục
- [1. Khái niệm DI](#1-khái-niệm-di)
- [2. Lifetime](#2-lifetime)
- [3. API đăng ký](#3-api-đăng-ký)
- [4. Resolve service](#4-resolve-service)
- [5. Captive dependency và kiểm tra scope](#5-captive-dependency-và-kiểm-tra-scope)
- [6. Dùng Scoped trong Singleton và BackgroundService](#6-dùng-scoped-trong-singleton-và-backgroundservice)
- [7. Service layer](#7-service-layer)
- [8. Repository và Unit of Work](#8-repository-và-unit-of-work)
- [9. Decorator pattern](#9-decorator-pattern)
- [10. Scrutor](#10-scrutor)
- [11. Options và DI](#11-options-và-di)
- [12. Bẫy hay gặp](#12-bẫy-hay-gặp)
- [13. Câu hỏi phỏng vấn hay gặp](#13-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Khái niệm DI

### 1.1 DI, IoC, DIP
| Khái niệm | Ý nghĩa ngắn |
|---|---|
| **Dependency Inversion (DIP)** | Chữ D trong SOLID: module cấp cao phụ thuộc **abstraction** (interface), không phụ thuộc class cụ thể |
| **Inversion of Control (IoC)** | Class không tự tạo phụ thuộc; "ai đó" bên ngoài tạo và đưa vào |
| **Dependency Injection (DI)** | Một cách làm IoC: phụ thuộc được **truyền vào** (thường qua constructor) |
| **DI container** | Thứ tự động tạo object và cả cây phụ thuộc của nó (`IServiceProvider`) |

```csharp
// ❌ Tự new: dính chặt EmailSender, không thay / mock được
public class OrderService
{
    private readonly EmailSender _sender = new EmailSender();
}

// ✅ Constructor injection: phụ thuộc interface, container truyền vào
public class OrderService(INotifier notifier)
{
    public Task PlaceAsync(Order order) => notifier.SendAsync($"Order {order.Id} placed");
}
```

Lợi ích: thay cài đặt không sửa code dùng (Email → SMS), unit test bằng mock, quản lý vòng đời + dispose tập trung.

### 1.2 Container hoạt động thế nào
```mermaid
flowchart LR
    A["IServiceCollection - danh sách ServiceDescriptor"] -->|"builder.Build()"| B["IServiceProvider - root"]
    B -->|"mỗi request"| C["Scope - HttpContext.RequestServices"]
    C --> D["Resolve TodosController"]
    D --> E["cần ITodoService → TodoService"]
    E --> F["cần AppDbContext"]
```

- `ServiceDescriptor` = (service type, implementation, lifetime).
- Constructor nhiều overload → container chọn constructor có **nhiều tham số resolve được nhất**.
- Container mặc định **chỉ** hỗ trợ constructor injection (không property injection) — đủ cho hầu hết app; cần hơn thì Autofac.

---

## 2. Lifetime

### 2.1 Ba lifetime
| Lifetime | Đăng ký | Instance mới khi | Ví dụ |
|---|---|---|---|
| **Transient** | `AddTransient<I, T>()` | **Mỗi lần** inject / resolve | Service nhẹ, không state (mapper, validator) |
| **Scoped** | `AddScoped<I, T>()` | Mỗi **scope** = mỗi HTTP request | `DbContext`, service nghiệp vụ, repository, unit of work |
| **Singleton** | `AddSingleton<I, T>()` | **Một lần** cả đời app (phải thread-safe) | Cache, config, `ILogger<T>`, `IHttpClientFactory` |

```mermaid
flowchart TB
    subgraph ROOT["Root provider - sống cả đời app"]
        S["Singleton - 1 instance"]
        subgraph R1["Scope request 1"]
            SC1["Scoped A"]
            T1["Transient x"]
            T2["Transient y"]
        end
        subgraph R2["Scope request 2"]
            SC2["Scoped B"]
            T3["Transient z"]
        end
    end
```

**Ví dụ** — lab `/lifetimes`: endpoint và `OperationReporter` cùng inject 3 service, in Guid:

| | Trong 1 request | Giữa 2 request |
|---|---|---|
| Transient | **Khác** nhau | Khác |
| Scoped | **Giống** nhau | **Khác** |
| Singleton | Giống | Giống mãi |

### 2.2 Chọn lifetime
| Câu hỏi | Lifetime |
|---|---|
| Giữ state dùng chung toàn app (cache, counter), thread-safe? | Singleton |
| Dùng `DbContext` hoặc dữ liệu riêng của request (user hiện tại)? | Scoped |
| Nhẹ, không state, rẻ để tạo? | Transient (hoặc Scoped cũng được) |
| Không chắc? | **Scoped** — an toàn nhất cho web app |

### 2.3 Dispose
Container dispose instance `IDisposable` / `IAsyncDisposable` **mà nó tạo ra**, khi scope chứa nó kết thúc.

| Instance | Dispose khi |
|---|---|
| Scoped / Transient resolve trong request | Hết request |
| Singleton, hoặc Transient resolve từ **root** | App tắt |
| `AddSingleton(new Foo())` — tự new rồi đưa vào | **Không** bao giờ (bạn tự lo) |

---

## 3. API đăng ký

### 3.1 Các dạng `Add*`
```csharp
services.AddScoped<ITodoService, TodoService>();       // interface → class
services.AddScoped<OperationReporter>();               // class không interface
services.AddSingleton(new AppClock());                 // instance có sẵn (container không dispose)
services.AddScoped<IGreeter>(sp =>                     // factory: tham số không phải service
    new Greeter(sp.GetRequiredService<IClock>(), "Xin chào"));
services.AddScoped(typeof(IRepository<>), typeof(Repository<>));   // open generic
services.AddHostedService<ReportWorker>();             // BackgroundService (sống như Singleton)
services.AddHttpClient<GitHubClient>();                // typed HttpClient qua IHttpClientFactory
```

**Một instance cho hai interface** (forwarding):
```csharp
services.AddSingleton<ClockAndId>();
services.AddSingleton<IClock>(sp => sp.GetRequiredService<ClockAndId>());
services.AddSingleton<IIdGen>(sp => sp.GetRequiredService<ClockAndId>());
// resolve IClock và IIdGen → ReferenceEquals = true
```

### 3.2 Trùng đăng ký: `Add` / `TryAdd` / `Replace`
```csharp
using Microsoft.Extensions.DependencyInjection.Extensions;

services.AddSingleton<INotifier, EmailNotifier>();
services.AddSingleton<INotifier, SmsNotifier>();                          // thêm cái thứ 2
services.TryAddSingleton<INotifier, EmailNotifier>();                     // đã có INotifier → bỏ qua
services.TryAddEnumerable(ServiceDescriptor.Singleton<INotifier, SmsNotifier>()); // cặp này có rồi → bỏ qua
services.Replace(ServiceDescriptor.Scoped<IGreeter, Greeter2>());         // thay đăng ký đầu tiên
services.RemoveAll<IGreeter>();                                           // xóa hết
```

| API | Đã có service type đó thì |
|---|---|
| `Add...` | **Thêm** nữa — inject đơn lẻ nhận cái **cuối** |
| `TryAdd...` | Bỏ qua |
| `TryAddEnumerable` | Bỏ qua nếu **cùng cặp** service + implementation |
| `Replace` | Thay |

Thư viện dùng `TryAdd...` để app có thể đăng ký trước, ghi đè mặc định.

### 3.3 Nhiều cài đặt: `IEnumerable<T>`
```csharp
public class NotificationService(IEnumerable<INotifier> notifiers)
{
    public async Task BroadcastAsync(string msg)
    {
        foreach (var n in notifiers) await n.SendAsync(msg);   // theo thứ tự đăng ký
    }
}
```
**Ví dụ** — đăng ký Email rồi Sms: `GetServices<INotifier>()` → `EmailNotifier, SmsNotifier`; `GetRequiredService<INotifier>()` → `SmsNotifier` (cái cuối).

### 3.4 Keyed services (.NET 8+)
Nhiều cài đặt cùng interface, chọn theo **key**.

```csharp
services.AddKeyedSingleton<INotifier, EmailNotifier>("email");
services.AddKeyedSingleton<INotifier, SmsNotifier>("sms");

public class AlertService([FromKeyedServices("sms")] INotifier notifier) { }

app.MapGet("/keyed", ([FromKeyedServices("sms")] INotifier n) => n.GetType().Name);   // → "SmsNotifier"
var email = provider.GetRequiredKeyedService<INotifier>("email");
```
Đăng ký keyed **không** xuất hiện trong `IEnumerable<INotifier>` (không key).

### 3.5 Gom đăng ký bằng extension method
```csharp
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddScoped<ITodoService, TodoService>();       // dùng DbContext → Scoped
        services.AddScoped<ICategoryService, CategoryService>();
        return services;                                       // để gọi nối tiếp
    }
}
// Program.cs: builder.Services.AddApplicationServices().AddInfrastructure(builder.Configuration);
```

---

## 4. Resolve service

| Cách | Ví dụ | Ghi chú |
|---|---|---|
| **Constructor injection** | `public TodoService(AppDbContext db)` | Cách chuẩn |
| Tham số action / minimal API | `([FromServices] StatsCache cache) => ...` | Minimal API tự suy, không cần attribute |
| Tham số `InvokeAsync` của middleware | `InvokeAsync(HttpContext ctx, AppDbContext db)` | Cho service Scoped |
| `GetRequiredService<T>()` | `sp.GetRequiredService<IClock>()` | Thiếu → **exception** |
| `GetService<T>()` | `sp.GetService<IClock>()` | Thiếu → `null` |
| `ActivatorUtilities.CreateInstance<T>(sp, args)` | Tạo class chưa đăng ký, trộn tham số tay + DI | Ít dùng |

**Service Locator** (inject `IServiceProvider` rồi tự `GetService` khắp nơi) = anti-pattern: giấu phụ thuộc, khó test, `ValidateOnBuild` không thấy. Chỉ dùng ở chỗ hạ tầng (factory, middleware, tạo scope).

---

## 5. Captive dependency và kiểm tra scope

### 5.1 Quy tắc
Chỉ phụ thuộc service sống **lâu bằng hoặc lâu hơn** mình.

| Service | Được phụ thuộc |
|---|---|
| Singleton | Singleton |
| Scoped | Scoped, Singleton |
| Transient | Gì cũng được |

Vi phạm → service ngắn hạn bị **"bắt giữ"** trong service dài hạn: tạo một lần, sống mãi.

```mermaid
flowchart LR
    S["StatsCache - Singleton, sống cả app"] -->|"giữ trong field"| D["AppDbContext - Scoped"]
    R1["Request 1"] --> S
    R2["Request 2"] --> S
    R3["Request 3"] --> S
    D -.->|"mọi request dùng chung 1 context"| X["Lỗi song song, dữ liệu cũ, tracker phình"]
```

### 5.2 Môi trường nào báo lỗi
| Tình huống | Development | Production |
|---|---|---|
| Singleton nhận **Scoped** qua constructor | Không khởi động: `Cannot consume scoped service ... from singleton ...` | Không lỗi — dùng chung một instance |
| `BackgroundService` nhận Scoped | Không khởi động (`... from singleton 'IHostedService'`) | Không lỗi |
| `app.Services.GetRequiredService<Scoped>()` | `Cannot resolve scoped service ... from root provider` | Không lỗi — sống như Singleton |
| Singleton nhận **Transient** | **Không lỗi** | **Không lỗi** — không kiểm tra nào bắt |
| A cần B, B cần A | `A circular dependency was detected ... A -> B -> A` | Lỗi khi resolve |

### 5.3 Bật kiểm tra ở mọi môi trường
`CreateBuilder` chỉ bật ở Development (vì tốn chi phí). Bật luôn:

```csharp
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateScopes = true;    // chặn Scoped lấy từ root / bị Singleton giữ
    options.ValidateOnBuild = true;   // dựng thử cả cây phụ thuộc trong Build()
});
```

| Option | Bắt được | Không bắt được |
|---|---|---|
| `ValidateScopes` | Scoped trong Singleton, Scoped từ root | Transient trong Singleton |
| `ValidateOnBuild` | Thiếu đăng ký, phụ thuộc vòng, lỗi lifetime — **ngay lúc `Build()`** | Constructor của **controller** (không đăng ký trong DI), service resolve bằng `GetService` |

---

## 6. Dùng Scoped trong Singleton và BackgroundService

### 6.1 Ba cách sửa
| Cách | Khi nào |
|---|---|
| Hạ lifetime xuống Scoped | Service không thật sự cần sống cả đời app |
| `IServiceScopeFactory` → tạo scope **mỗi lần làm việc** | Singleton / `BackgroundService` thật sự sống lâu |
| `IDbContextFactory<T>` (`AddDbContextFactory`) | Riêng EF Core: tự tạo `DbContext` khi cần |

### 6.2 Singleton dùng `IServiceScopeFactory`
```csharp
public class StatsCache(IServiceScopeFactory scopeFactory)    // Singleton giữ FACTORY, không giữ Scoped
{
    public async Task<int> CountTodosAsync()
    {
        await using var scope = scopeFactory.CreateAsyncScope();     // tạo scope TRONG method
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Todos.CountAsync();
    }                                                                // hết using → dispose scope + db
}
```

### 6.3 `BackgroundService`
```csharp
public class ReportWorker(IServiceScopeFactory scopeFactory, ILogger<ReportWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            await using var scope = scopeFactory.CreateAsyncScope();   // mỗi vòng một scope
            var service = scope.ServiceProvider.GetRequiredService<ITodoService>();
            logger.LogInformation("Pending: {Count}", await service.CountPendingAsync());
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
// Program.cs: builder.Services.AddHostedService<ReportWorker>();
```

```mermaid
sequenceDiagram
    participant W as ReportWorker - Singleton
    participant F as IServiceScopeFactory
    participant S as Scope
    participant D as AppDbContext
    loop mỗi tick
        W->>F: CreateAsyncScope
        F-->>W: scope mới
        W->>S: GetRequiredService
        S-->>W: context mới
        W->>D: query
        W->>S: dispose scope
        S->>D: dispose
    end
```

### 6.4 Code khởi động (seed, migrate)
```csharp
var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
}
```
Không lấy thẳng `app.Services.GetRequiredService<AppDbContext>()`.

```powershell
# Thử Production — cần --no-launch-profile, không thì launchSettings ghi đè về Development
$env:ASPNETCORE_ENVIRONMENT = "Production"
dotnet run --project src/10_DependencyInjection/LifetimeLab --no-launch-profile --urls http://localhost:5246
Remove-Item Env:ASPNETCORE_ENVIRONMENT
```

---

## 7. Service layer

### 7.1 Chia việc
Controller chỉ lo **HTTP**; nghiệp vụ nằm trong **service** — dùng lại được từ controller, minimal API, background job, message consumer; test không cần web server.

| | Controller | Service |
|---|---|---|
| Lo việc | **HTTP**: route, binding, validate request, status code | **Nghiệp vụ**: quy tắc, truy vấn, ghi dữ liệu |
| Phụ thuộc | Interface service (`ITodoService`) | Repository / `AppDbContext` |
| Biết HTTP? | Có | **Không** — không `IActionResult`, `HttpContext`, status code |

### 7.2 Service báo kết quả không dính HTTP
| Cách | Ví dụ | Hợp khi |
|---|---|---|
| `null` / `bool` | `GetByIdAsync` → `null`; `UpdateAsync` → `false` | Chỉ 2 khả năng |
| **enum kết quả** | `DeleteCategoryResult { Deleted, NotFound, HasTodos }` | Vài khả năng rõ ràng |
| Exception + xử lý tập trung | `NotFoundException` → `IExceptionHandler` đổi thành 404 | Nhiều tầng lồng nhau (tốn, khó theo dõi) |
| Result pattern | `Result<T>` (`IsSuccess`, `Error`) | Project lớn muốn thống nhất |

```csharp
public enum DeleteCategoryResult { Deleted, NotFound, HasTodos }

// Controller chỉ "dịch" kết quả nghiệp vụ sang HTTP
var result = await _categoryService.DeleteAsync(id);
return result switch
{
    DeleteCategoryResult.NotFound => NotFound(),
    DeleteCategoryResult.HasTodos => Conflict(new { message = "Category vẫn còn todo" }),
    _ => NoContent()
};
```

---

## 8. Repository và Unit of Work

### 8.1 Định nghĩa
- **Repository**: "bộ sưu tập trong bộ nhớ" của một loại entity — `Add`, `Remove`, lấy theo điều kiện — che việc dữ liệu nằm ở DB nào, SQL gì.
- **Unit of Work**: ghi nhận mọi thay đổi trong một nghiệp vụ, rồi **lưu tất cả trong một transaction**.

| Pattern | Trong EF Core |
|---|---|
| Repository | `DbSet<T>` — `Add`, `Remove`, `Find`, LINQ |
| Unit of Work | `DbContext` — Change Tracker + `SaveChanges()` trong **một transaction** |

**Ví dụ** — thêm todo A hợp lệ + todo B vi phạm `NOT NULL`, gọi `SaveChanges()` một lần → lỗi, **A cũng không được lưu** (rollback cả lô).

`AppDbContext` Scoped → mọi repository / UoW trong **một request** nhận **cùng một** context.

### 8.2 Ba tầng
```mermaid
flowchart LR
    C["TodosController - HTTP"] --> S["ITodoService - nghiệp vụ"]
    S --> R["ITodoRepository"]
    S --> U["IUnitOfWork"]
    R --> DB["AppDbContext.Todos"]
    U --> SV["AppDbContext.SaveChangesAsync"]
```

| Tầng | Biết | Không biết |
|---|---|---|
| Controller | Route, status code, `IActionResult` | EF, SQL |
| Service | Quy tắc nghiệp vụ | `AppDbContext`, LINQ của EF |
| Repository | `AsNoTracking`, `FindAsync`, projection, `ExecuteDeleteAsync` | HTTP, quy tắc nghiệp vụ |

### 8.3 Code mẫu
```csharp
public interface ICategoryRepository          // riêng theo nghiệp vụ, method theo ý định
{
    Task<Category?> FindAsync(int id);
    Task<bool> HasTodosAsync(int categoryId);
    Task<List<CategorySummary>> GetSummaryAsync();
    void Add(Category category);
    void Remove(Category category);
}                                             // KHÔNG có Save()

public class UnitOfWork(AppDbContext db) : IUnitOfWork
{
    public Task<int> SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}
```

```csharp
public class CategoryService(ICategoryRepository categories, IUnitOfWork unitOfWork) : ICategoryService
{
    public async Task<DeleteCategoryResult> DeleteAsync(int id)
    {
        var category = await categories.FindAsync(id);
        if (category is null) return DeleteCategoryResult.NotFound;
        if (await categories.HasTodosAsync(id)) return DeleteCategoryResult.HasTodos;

        categories.Remove(category);            // repository chỉ ĐÁNH DẤU
        await unitOfWork.SaveChangesAsync();    // service lưu MỘT lần cuối nghiệp vụ
        return DeleteCategoryResult.Deleted;
    }
}
```

```mermaid
sequenceDiagram
    participant S as CategoryService
    participant R as CategoryRepository
    participant U as UnitOfWork
    participant DB as AppDbContext
    S->>R: FindAsync id
    R->>DB: query tracking
    S->>R: Remove category
    R->>DB: đánh dấu Deleted, chưa có SQL
    S->>U: SaveChangesAsync
    U->>DB: DELETE trong 1 transaction
```

- Tách tracking bằng tên method: `GetByIdAsync` (AsNoTracking, để đọc) vs `FindForUpdateAsync` (tracking, để sửa).
- `ExecuteDeleteAsync` / `ExecuteUpdateAsync` chạy SQL **ngay**, ngoài Change Tracker → **ngoài** UoW, không rollback cùng thay đổi khác.

### 8.4 Generic repository — tranh luận
```csharp
public interface IRepository<T>               // kiểu hay gặp — thường gây hại với EF Core
{
    IEnumerable<T> GetAll();
    T? GetById(int id);
    void Add(T entity);
    void Update(T entity);
    void Delete(T entity);
    void Save();
}
```

| Vấn đề | Vì sao |
|---|---|
| Lặp `DbSet<T>` | Thêm tầng, không thêm khả năng |
| Mất tính năng EF | Không có `Include`, projection, `AsNoTracking` → chậm, N+1 |
| Trả `IEnumerable<T>` | `GetAll().Where(...)` lọc **trong RAM** — SQL không `WHERE`, kéo cả bảng |
| Trả `IQueryable<T>` | SQL đúng nhưng service lại viết LINQ của EF → abstraction thủng |
| `Save()` trong repo | Phá UoW: repo 1 lưu xong, repo 2 lỗi → dữ liệu nửa vời |

| | Service dùng thẳng `DbContext` | Repository theo nghiệp vụ + `DbContext` làm UoW | Generic repo + UoW tự viết |
|---|---|---|---|
| Code | Ít nhất | Vừa | Nhiều nhất |
| Dùng hết tính năng EF | ✅ | ✅ (trong repository) | ❌ thường mất |
| Service phụ thuộc EF | Có | Không | Không |
| Hợp với | CRUD nhỏ – vừa | Nghiệp vụ nhiều, query phức tạp, EF + Dapper, DDD aggregate | Hiếm khi đáng |

Câu trả lời phỏng vấn gọn: *"EF Core đã là Repository + UoW. Tôi chỉ thêm repository riêng theo nghiệp vụ khi query phức tạp / lặp lại hoặc trộn nguồn dữ liệu; không dùng generic repository bọc EF."*

---

## 9. Decorator pattern

### 9.1 Khái niệm
Bọc một service bằng class cùng interface để **thêm hành vi** (log, cache, retry, đo thời gian) mà không sửa class gốc — Open/Closed principle.

```mermaid
classDiagram
    class ITodoService {
        +GetByIdAsync(id)
    }
    class TodoService
    class CachedTodoService {
        -ITodoService inner
    }
    ITodoService <|.. TodoService
    ITodoService <|.. CachedTodoService
    CachedTodoService o-- ITodoService : bọc
```

```csharp
public class CachedTodoService(ITodoService inner, IMemoryCache cache) : ITodoService
{
    public Task<TodoDto?> GetByIdAsync(int id)
        => cache.GetOrCreateAsync($"todo:{id}", _ => inner.GetByIdAsync(id));
    // các method khác: gọi thẳng inner
}
```

### 9.2 Đăng ký decorator
**Không thư viện** — đăng ký class gốc dưới chính nó, interface trỏ tới decorator:
```csharp
services.AddScoped<TodoService>();
services.AddScoped<ITodoService>(sp => new CachedTodoService(
    sp.GetRequiredService<TodoService>(),
    sp.GetRequiredService<IMemoryCache>()));
```

**Scrutor**:
```csharp
services.AddScoped<ITodoService, TodoService>();
services.Decorate<ITodoService, CachedTodoService>();        // ném lỗi nếu chưa có ITodoService
services.Decorate<ITodoService, LoggingTodoService>();       // bọc tiếp: Logging → Cached → TodoService
bool ok = services.TryDecorate<ITodoService, CachedTodoService>();   // không ném, trả false
```
Decorator đăng ký **sau cùng** nằm **ngoài cùng** (chạy đầu tiên).

---

## 10. Scrutor

### 10.1 Quét assembly để đăng ký
```csharp
services.Scan(scan => scan
    .FromAssemblyOf<TodoService>()                      // 1. assembly
    .AddClasses(classes => classes.InNamespaces(        // 2. lọc class
        typeof(TodoService).Namespace!,
        typeof(TodoRepository).Namespace!))
    .AsImplementedInterfaces()                          // 3. service type
    .WithScopedLifetime());                             // 4. lifetime
```
**Kết quả**: đúng 5 đăng ký Scoped — `ITodoService`, `ICategoryService`, `ITodoRepository`, `ICategoryRepository`, `IUnitOfWork`.

| Bước | Lựa chọn |
|---|---|
| Nguồn | `FromAssemblyOf<T>()`, `FromAssemblies(...)`, `FromApplicationDependencies()` |
| Lọc | `InNamespaces(...)`, `Where(t => t.Name.EndsWith("Service"))`, `AssignableTo<IMarker>()` |
| Trùng | `UsingRegistrationStrategy(RegistrationStrategy.Skip)` — `Append` (mặc định) / `Skip` / `Replace` / `Throw`; đặt **trước** `As...` |
| Service type | `AsImplementedInterfaces()` · `AsMatchingInterface()` (chỉ `IFoo` cho `Foo`) · `AsSelf()` · `AsSelfWithInterfaces()` (một instance cho mọi interface) |
| Lifetime | `WithScopedLifetime()` / `WithTransientLifetime()` / `WithSingletonLifetime()` |

Đăng ký theo marker interface:
```csharp
public interface IScopedService { }                 // marker rỗng
public class TodoService : ITodoService, IScopedService { }

services.Scan(s => s.FromAssemblyOf<TodoService>()
    .AddClasses(c => c.AssignableTo<IScopedService>())
    .AsMatchingInterface()
    .WithScopedLifetime());
```

### 10.2 Đánh đổi
| Được | Mất |
|---|---|
| Thêm class mới không phải sửa file đăng ký | Nhìn file không còn thấy danh sách — phải hiểu quy ước |
| `Program.cs` gọn | Quét không lọc → đăng ký thừa (vd. `AppDbContext` thành `IDisposable`) |
| Resolve không chậm hơn — Scrutor chỉ thêm `ServiceDescriptor` lúc khởi động | Lỗi lọc sai chỉ lộ ra nhờ `ValidateOnBuild` / test |

---

## 11. Options và DI

Options pattern (chi tiết ở Mục 08) chính là DI: `Configure<T>` / `AddOptions<T>` đăng ký `IOptions<T>` (Singleton), `IOptionsSnapshot<T>` (Scoped), `IOptionsMonitor<T>` (Singleton).

```csharp
builder.Services.AddOptions<SmtpOptions>()
    .BindConfiguration("Smtp")
    .ValidateDataAnnotations()
    .ValidateOnStart();

public class EmailNotifier(IOptions<SmtpOptions> options) : INotifier      // Singleton → IOptions / IOptionsMonitor
{
    private readonly SmtpOptions _smtp = options.Value;
}
```

| Service tiêu thụ | Inject |
|---|---|
| Singleton, config không đổi | `IOptions<T>` |
| Singleton, cần giá trị mới | `IOptionsMonitor<T>` (`CurrentValue`) |
| Scoped / Transient, cần giá trị mới mỗi request | `IOptionsSnapshot<T>` |
| Singleton + `IOptionsSnapshot<T>` | ❌ captive — Dev báo lỗi |

Cấu hình options phụ thuộc service khác: `AddOptions<T>().Configure<IHostEnvironment>((o, env) => o.Root = env.ContentRootPath)`.

---

## 12. Bẫy hay gặp

- **Singleton / `BackgroundService` nhận Scoped** — Prod im lặng dùng chung `DbContext` → `IServiceScopeFactory` + bật `ValidateScopes` / `ValidateOnBuild` ([README 4.A](README.md))
- **Singleton nhận Transient** — không môi trường nào báo, Transient sống mãi → đọc constructor của mọi Singleton ([README 4.B](README.md))
- **Lấy Scoped thẳng từ `app.Services`** — Dev lỗi, Prod sống như Singleton → `app.Services.CreateScope()` ([README 4.C](README.md))
- **Resolve Transient `IDisposable` từ root** — chỉ dispose khi app tắt → rò bộ nhớ → resolve trong scope ([README 4.D](README.md))
- **`dotnet run` thử Production vẫn ra Development** — launch profile ghi đè → `--no-launch-profile`, đọc dòng `Hosting environment:` ([README 4.E](README.md))
- **Tạo scope trong constructor Singleton** — vẫn captive, còn giấu khỏi `ValidateOnBuild` → giữ factory, tạo scope trong method + `using` ([README 4.F](README.md))
- **Service biết HTTP** — trả `IActionResult` / nhận `HttpContext` → trả `null` / `bool` / enum / `Result<T>` ([README 4.G](README.md))
- **Quên đăng ký service** — app vẫn khởi động (controller không được validate), 500 khi gọi endpoint → gom `AddApplicationServices()`, integration test, Scrutor ([README 4.H](README.md))
- **Service dùng `DbContext` đăng ký Singleton** — captive dependency → Scoped ([README 4.I](README.md))
- **Phụ thuộc vòng tròn** — `A circular dependency was detected` → tách phần chung ra service thứ ba ([README 4.J](README.md))
- **Repository tự `SaveChanges()`** — 2 transaction, dữ liệu nửa vời → service gọi `IUnitOfWork.SaveChangesAsync()` một lần ([README 4.K](README.md))
- **Repository trả `IEnumerable<T>`** — kéo cả bảng rồi lọc trong RAM → lọc trong method repo, trả kết quả đã lọc ([README 4.L](README.md))
- **Generic repository** — mất `Include`, projection, `AsNoTracking` → repo riêng theo nghiệp vụ ([README 4.M](README.md))
- **Repository trả `IQueryable<T>`** — service vẫn phụ thuộc EF → dùng thẳng `DbContext` hoặc giữ query trong repo ([README 4.N](README.md))
- **Scrutor quét không lọc** — `AppDbContext` thành `IDisposable`... (7 đăng ký thừa) → `InNamespaces` / hậu tố / `AssignableTo` ([README 4.O](README.md))
- **Vừa đăng ký tay vừa quét** — Append → 2 đăng ký, cái cuối thắng → một nguồn; hoặc đăng ký tay trước `Scan` + `RegistrationStrategy.Skip` ([README 4.P](README.md))
- **Một class nhiều interface + `AsImplementedInterfaces`** — 2 instance, state tách đôi → `AsSelfWithInterfaces()` ([README 4.Q](README.md))
- **`ExecuteDeleteAsync` / `ExecuteUpdateAsync` trong repository** — chạy ngay, ngoài UoW, không rollback → chỉ cho thao tác đơn lẻ, hoặc `Remove` + `SaveChanges` / `BeginTransactionAsync()` ([README 4.R](README.md))
- **Service Locator** — inject `IServiceProvider` rồi `GetService` khắp nơi → giấu phụ thuộc, khó test → constructor injection
- **Đăng ký Singleton bằng instance tự `new`** — container không dispose → dùng `AddSingleton<T>()` để container quản lý, hoặc tự dispose
- **Inject quá nhiều phụ thuộc (constructor 8–10 tham số)** — class làm quá nhiều việc → tách service (Single Responsibility)
- **Forwarding sai: `AddSingleton<IA, Impl>()` + `AddSingleton<IB, Impl>()`** — 2 instance khác nhau → đăng ký `Impl` một lần rồi `sp => sp.GetRequiredService<Impl>()`

---

## 13. Câu hỏi phỏng vấn hay gặp

**Câu 1: DI, IoC và Dependency Inversion khác nhau thế nào?**
- DIP (chữ D trong SOLID): module cấp cao phụ thuộc abstraction, không phụ thuộc class cụ thể.
- IoC: class không tự tạo phụ thuộc, bên ngoài tạo và đưa vào.
- DI: một cách làm IoC — phụ thuộc được truyền vào, thường qua constructor; DI container tự dựng cả cây phụ thuộc.
→ xem [mục 1](#1-khái-niệm-di)

**Câu 2: Lợi ích của DI là gì?**
Thay cài đặt không sửa code dùng (Email → SMS), unit test dễ bằng mock, vòng đời và dispose được quản lý tập trung, phụ thuộc của class hiện rõ trên constructor. → xem [mục 1](#1-khái-niệm-di)

**Câu 3: Ba lifetime Transient, Scoped, Singleton khác nhau thế nào? Lấy ví dụ.**
- Transient: instance mới mỗi lần inject — service nhẹ, không state.
- Scoped: một instance mỗi scope = mỗi HTTP request — `DbContext`, service nghiệp vụ, repository.
- Singleton: một instance cả đời app, phải thread-safe — cache, config, `IHttpClientFactory`.
Lab `/lifetimes`: trong một request Transient khác Guid, Scoped giống; giữa hai request Scoped khác, Singleton giống mãi. → xem [mục 2](#2-lifetime)

**Câu 4: Captive dependency là gì? Ví dụ thực tế?**
Service sống lâu giữ service sống ngắn hơn → service ngắn bị "bắt giữ", sống mãi. Ví dụ Singleton nhận `DbContext` (Scoped) qua constructor → mọi request dùng chung một context: lỗi song song, dữ liệu cũ, tracker phình.
Quy tắc: chỉ phụ thuộc service sống lâu bằng hoặc lâu hơn mình. → xem [mục 5](#5-captive-dependency-và-kiểm-tra-scope)

**Câu 5: Vì sao captive dependency chạy Dev thì lỗi mà Production lại không lỗi?**
`CreateBuilder` chỉ bật `ValidateScopes` / `ValidateOnBuild` ở Development (vì tốn chi phí). Production không kiểm → dùng chung một instance im lặng. Muốn bắt mọi môi trường thì bật tay trong `UseDefaultServiceProvider`.
Bẫy: Singleton nhận **Transient** thì không môi trường nào báo lỗi. → xem [mục 5](#5-captive-dependency-và-kiểm-tra-scope)

**Câu 6: Trong `BackgroundService` hoặc Singleton muốn dùng service Scoped thì làm sao?**
Inject `IServiceScopeFactory`, tạo scope **trong method** mỗi lần làm việc (`CreateAsyncScope()` + `await using`), lấy service từ scope đó. Riêng EF có thể dùng `IDbContextFactory<T>`.
Không tạo scope trong constructor Singleton — vẫn captive, còn giấu khỏi `ValidateOnBuild`. → xem [mục 6](#6-dùng-scoped-trong-singleton-và-backgroundservice)

**Câu 7: Đăng ký hai cài đặt cho cùng một interface thì inject nhận cái nào? Muốn lấy tất cả hoặc chọn một thì sao?**
Inject đơn lẻ nhận cái đăng ký **cuối**. Inject `IEnumerable<T>` nhận tất cả theo thứ tự đăng ký. Muốn chọn theo tên → keyed services (.NET 8+): `AddKeyedSingleton<I, T>("sms")` + `[FromKeyedServices("sms")]`. → xem [mục 3](#3-api-đăng-ký)

**Câu 8: `Add...`, `TryAdd...`, `Replace` khác nhau thế nào?**
`Add` thêm nữa (cái cuối thắng khi inject đơn lẻ), `TryAdd` bỏ qua nếu service type đã có, `TryAddEnumerable` bỏ qua nếu cùng cặp service + implementation, `Replace` thay đăng ký. Thư viện dùng `TryAdd` để app ghi đè được mặc định. → xem [mục 3](#3-api-đăng-ký)

**Câu 9: Service Locator là gì, vì sao bị coi là anti-pattern?**
Inject `IServiceProvider` rồi tự `GetService` khắp nơi. Phụ thuộc bị giấu khỏi constructor, khó test, `ValidateOnBuild` không kiểm được. Chỉ chấp nhận ở chỗ hạ tầng: factory, middleware, tạo scope. → xem [mục 4](#4-resolve-service)

**Câu 10: Container có tự dispose service không?**
Có, với instance `IDisposable` / `IAsyncDisposable` **do nó tạo**: Scoped / Transient trong request dispose khi hết request; Singleton dispose khi app tắt. Instance tự `new` rồi `AddSingleton(obj)` thì container không dispose.
Bẫy: resolve Transient disposable từ root → chỉ dispose khi app tắt → rò bộ nhớ. → xem [mục 2](#2-lifetime)

**Câu 11: Có nên viết Repository / Unit of Work bọc EF Core không?**
EF Core đã là Repository (`DbSet<T>`) + Unit of Work (`DbContext` + `SaveChanges` trong một transaction). Generic repository thường gây hại: mất `Include`, projection, `AsNoTracking`; trả `IEnumerable<T>` thì lọc trong RAM; `Save()` trong repo phá UoW.
Chỉ thêm repository **riêng theo nghiệp vụ** khi query phức tạp / lặp lại hoặc trộn EF + Dapper. → xem [mục 8](#8-repository-và-unit-of-work)

**Câu 12: Vì sao repository không nên tự gọi `SaveChanges()`?**
Một nghiệp vụ dùng nhiều repository: repo 1 lưu xong, repo 2 lỗi → dữ liệu nửa vời. Repository chỉ đánh dấu thay đổi; service gọi `IUnitOfWork.SaveChangesAsync()` **một lần** cuối nghiệp vụ để tất cả nằm trong một transaction. → xem [mục 8](#8-repository-và-unit-of-work)

**Câu 13: Decorator pattern là gì? Đăng ký decorator trong DI thế nào?**
Bọc service bằng class cùng interface để thêm hành vi (cache, log, retry) mà không sửa class gốc — Open/Closed. Không thư viện: đăng ký class gốc dưới chính nó, interface trỏ factory tạo decorator. Với Scrutor: `services.Decorate<ITodoService, CachedTodoService>()`; decorator đăng ký sau cùng nằm ngoài cùng. → xem [mục 9](#9-decorator-pattern)

**Câu 14: Muốn một class implement hai interface mà cả hai trả về cùng một instance Singleton thì đăng ký thế nào?**
Đăng ký class một lần, rồi forward từng interface về nó:
```csharp
services.AddSingleton<ClockAndId>();
services.AddSingleton<IClock>(sp => sp.GetRequiredService<ClockAndId>());
services.AddSingleton<IIdGen>(sp => sp.GetRequiredService<ClockAndId>());
```
Viết `AddSingleton<IA, Impl>()` + `AddSingleton<IB, Impl>()` sẽ tạo hai instance khác nhau. Với Scrutor dùng `AsSelfWithInterfaces()`. → xem [mục 3](#3-api-đăng-ký)

**Câu 15: Quên đăng ký service mà controller cần thì khi nào mới phát hiện? Làm sao phát hiện sớm?**
Controller không được đăng ký trong DI nên `ValidateOnBuild` không kiểm constructor của nó → app vẫn khởi động, gọi endpoint mới 500. Phát hiện sớm: gom đăng ký vào extension `AddApplicationServices()`, viết integration test gọi endpoint, hoặc quét bằng Scrutor theo quy ước. → xem [mục 5](#5-captive-dependency-và-kiểm-tra-scope)
