# Dependency Injection — Sổ tay tra cứu (Mục 10)

> **Dùng khi:** cần nhớ lại lifetime, captive dependency, API đăng ký / resolve của container .NET, cách dùng Scoped trong Singleton / `BackgroundService`, Service layer, Repository / Unit of Work, Scrutor; ôn phỏng vấn.
> **Phiên bản:** .NET 10, container có sẵn `Microsoft.Extensions.DependencyInjection`, EF Core 10.0.14 + SQLite, Scrutor 7.0.0.
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** [LifetimeLab/](LifetimeLab/) (lab lifetime, captive dependency, `ReportWorker`), [TodoApi/](TodoApi/) (Controller → Service → Repository, `Extensions/ServiceCollectionExtensions.cs` dùng Scrutor).

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. DI, IoC, DIP](#1-di-ioc-dip)
  - [2. Container hoạt động thế nào](#2-container-hoạt-động-thế-nào)
  - [3. Ba lifetime](#3-ba-lifetime)
  - [4. Dispose](#4-dispose)
  - [5. Captive dependency](#5-captive-dependency)
  - [6. ValidateScopes và ValidateOnBuild](#6-validatescopes-và-validateonbuild)
- **Thực hành**
  - [7. Đăng ký service](#7-đăng-ký-service)
  - [8. Trùng đăng ký và nhiều cài đặt](#8-trùng-đăng-ký-và-nhiều-cài-đặt)
  - [9. Keyed services](#9-keyed-services)
  - [10. Resolve service](#10-resolve-service)
  - [11. Scoped trong Singleton và BackgroundService](#11-scoped-trong-singleton-và-backgroundservice)
  - [12. Service layer](#12-service-layer)
  - [13. Repository và Unit of Work](#13-repository-và-unit-of-work)
  - [14. Decorator pattern](#14-decorator-pattern)
  - [15. Scrutor](#15-scrutor)
  - [16. Options và DI](#16-options-và-di)
- **Tra cứu**
  - [17. Chọn cái nào](#17-chọn-cái-nào)
  - [18. Bảng API](#18-bảng-api)
  - [19. Bẫy hay gặp](#19-bẫy-hay-gặp)
  - [20. Câu hỏi phỏng vấn](#20-câu-hỏi-phỏng-vấn)
  - [21. Nguồn](#21-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Đăng ký interface → class | `services.AddScoped<ITodoService, TodoService>()` | [7](#7-đăng-ký-service) |
| Service dùng `DbContext` | Đăng ký **Scoped** | [3](#3-ba-lifetime) |
| Truyền tham số không phải service | Factory: `AddScoped<IGreeter>(sp => new Greeter(sp.GetRequiredService<IClock>(), "Xin chào"))` | [7](#7-đăng-ký-service) |
| Đăng ký generic cho mọi `T` | `AddScoped(typeof(IRepository<>), typeof(Repository<>))` | [7](#7-đăng-ký-service) |
| Một instance cho hai interface | Đăng ký class một lần + forward `sp => sp.GetRequiredService<Impl>()` | [7](#7-đăng-ký-service) |
| Thư viện đăng ký mặc định, app ghi đè được | `TryAddScoped<I, T>()` | [8](#8-trùng-đăng-ký-và-nhiều-cài-đặt) |
| Lấy mọi cài đặt của một interface | Inject `IEnumerable<INotifier>` | [8](#8-trùng-đăng-ký-và-nhiều-cài-đặt) |
| Chọn cài đặt theo tên | `AddKeyedSingleton<I, T>("sms")` + `[FromKeyedServices("sms")]` | [9](#9-keyed-services) |
| Singleton / `BackgroundService` cần `DbContext` | Inject `IServiceScopeFactory`, `CreateAsyncScope()` **trong method** | [11](#11-scoped-trong-singleton-và-backgroundservice) |
| Seed / migrate lúc khởi động | `using var scope = app.Services.CreateScope();` | [11](#11-scoped-trong-singleton-và-backgroundservice) |
| Bắt captive dependency ở mọi môi trường | `builder.Host.UseDefaultServiceProvider(o => { o.ValidateScopes = true; o.ValidateOnBuild = true; })` | [6](#6-validatescopes-và-validateonbuild) |
| Thử Production bằng `dotnet run` | `$env:ASPNETCORE_ENVIRONMENT = "Production"` + `--no-launch-profile` | [6](#6-validatescopes-và-validateonbuild) |
| Gom đăng ký của một tầng | Extension `AddApplicationServices(this IServiceCollection)` | [7](#7-đăng-ký-service) |
| Đăng ký tự động theo quy ước | Scrutor `services.Scan(...)` | [15](#15-scrutor) |
| Thêm cache / log quanh service | Decorator, Scrutor `services.Decorate<I, CachedX>()` | [14](#14-decorator-pattern) |
| Service báo "không tìm thấy / vi phạm" | Trả `null` / `bool` / enum / `Result<T>`, controller đổi sang status code | [12](#12-service-layer) |

---

## 1. DI, IoC, DIP

**Là gì**

| Khái niệm | Ý nghĩa ngắn |
|---|---|
| **Dependency Inversion (DIP)** | Chữ D trong SOLID: module cấp cao phụ thuộc **abstraction** (interface), không phụ thuộc class cụ thể |
| **Inversion of Control (IoC)** | Class không tự tạo phụ thuộc; "ai đó" bên ngoài tạo và đưa vào |
| **Dependency Injection (DI)** | Một cách làm IoC: phụ thuộc được **truyền vào** (thường qua constructor) |
| **DI container** | Thứ tự động tạo object và cả cây phụ thuộc của nó (`IServiceProvider`) |

**Cú pháp**

```csharp
// Sai: tự new, dính chặt EmailSender, không thay / mock được
public class OrderService
{
    private readonly EmailSender _sender = new EmailSender();
}

// Đúng: constructor injection, phụ thuộc interface, container truyền vào
public class OrderService(INotifier notifier)
{
    public Task PlaceAsync(Order order) => notifier.SendAsync($"Order {order.Id} placed");
}
```

**Lưu ý**
- Lợi ích: thay cài đặt không sửa code dùng (Email → SMS), unit test bằng mock, quản lý vòng đời + dispose tập trung, phụ thuộc hiện rõ trên constructor.
- Constructor 8–10 tham số = class làm quá nhiều việc → tách (Single Responsibility), không phải lỗi của DI.

## 2. Container hoạt động thế nào

**Là gì** — `IServiceCollection` là danh sách `ServiceDescriptor` (service type, implementation / factory / instance, lifetime). `Build()` biến danh sách thành `IServiceProvider` gốc (**root**). ASP.NET Core tạo **một scope cho mỗi request** (`HttpContext.RequestServices`), hết request thì dispose scope.

**Sơ đồ**

```mermaid
flowchart LR
    A["IServiceCollection - danh sách ServiceDescriptor"] -->|"builder.Build()"| B["IServiceProvider - root"]
    B -->|"mỗi request"| C["Scope - HttpContext.RequestServices"]
    C --> D["Resolve TodosController"]
    D --> E["cần ITodoService → TodoService"]
    E --> F["cần AppDbContext"]
```

**Lưu ý**
- Nhiều constructor → container chọn constructor có **nhiều tham số resolve được nhất**; hai constructor ngang nhau mà không cái nào là "siêu tập" của cái kia → exception. `ActivatorUtilities` thì có thể chỉ định bằng `[ActivatorUtilitiesConstructor]`.
- Container mặc định **chỉ** hỗ trợ constructor injection (không property injection, không đặt tên trừ keyed service, không async factory) — đủ cho hầu hết app; cần hơn thì Autofac / thư viện khác.
- Đăng ký xong mới `Build()`; sau `Build()` sửa `IServiceCollection` không còn tác dụng.

→ README [2.A](README.md#a-3-lifetime-buổi-25)

## 3. Ba lifetime

**Là gì**

| Lifetime | Đăng ký | Instance mới khi | Ví dụ |
|---|---|---|---|
| **Transient** | `AddTransient<I, T>()` | **Mỗi lần** inject / resolve | Service nhẹ, không state (mapper, validator) |
| **Scoped** | `AddScoped<I, T>()` | Mỗi **scope** = mỗi HTTP request; trong request dùng chung | `DbContext`, service nghiệp vụ, repository, unit of work |
| **Singleton** | `AddSingleton<I, T>()` | **Một lần** cả đời app (phải thread-safe) | Cache, config, `ILogger<T>`, `IHttpClientFactory` |

**Sơ đồ**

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

**Ví dụ** (đo thật, lab `/lifetimes` — endpoint và `OperationReporter` cùng inject 3 service, in Guid viết tắt)

| | Request 1: endpoint / reporter | Request 2: endpoint / reporter |
|---|---|---|
| Transient | `9ec9…` / `d4c1…` — **khác nhau** | `7882…` / `7942…` — khác nhau |
| Scoped | `9d44…` / `9d44…` — **giống nhau** | `8767…` / `8767…` — giống nhau, **khác request 1** |
| Singleton | `99a0…` / `99a0…` | `99a0…` / `99a0…` — **mãi một instance** |

**Lưu ý**
- Ngoài web (console, worker) không có scope tự động: Scoped resolve từ root sống như Singleton → phải tự `CreateScope()` ([11](#11-scoped-trong-singleton-và-backgroundservice)).
- `AddHostedService<T>()` đăng ký `IHostedService` **Singleton**; typed `HttpClient` (`AddHttpClient<T>()`) đăng ký client **Transient**.
- Chọn lifetime: xem bảng [17](#17-chọn-cái-nào).

→ README [2.A](README.md#a-3-lifetime-buổi-25), [3.A](README.md#a-lab-lifetime-và-captive-dependency--lifetimelab-buổi-25)

## 4. Dispose

**Là gì** — Container dispose instance `IDisposable` / `IAsyncDisposable` **mà nó tạo ra** (kể cả qua factory), khi scope chứa nó kết thúc.

| Instance | Dispose khi |
|---|---|
| Scoped / Transient resolve trong request | Hết request |
| Singleton, hoặc Transient / Scoped resolve từ **root** | App tắt |
| `AddSingleton(new Foo())` — tự new rồi đưa vào | **Không** bao giờ (bạn tự lo) |

**Ví dụ** (đo thật) — resolve Transient disposable 1000 lần từ `app.Services` → `created = 1000`, `disposed = 0`: container giữ tham chiếu tới lúc app tắt → rò bộ nhớ.

**Lưu ý**
- Code dùng service **không** tự `Dispose()` service được inject — container là chủ.
- Scope tự tạo phải bọc `using` / `await using`; scope có service chỉ implement `IAsyncDisposable` thì dùng `CreateAsyncScope()` + `await using` (dispose đồng bộ sẽ ném lỗi).

→ README [4.D](README.md#d-resolve-transient-idisposable-từ-root-buổi-25)

## 5. Captive dependency

**Là gì** — Service sống lâu giữ service sống ngắn hơn qua constructor → service ngắn bị **"bắt giữ"**: tạo một lần, sống theo service dài. Quy tắc: chỉ phụ thuộc service sống **lâu bằng hoặc lâu hơn** mình.

| Service | Được phụ thuộc |
|---|---|
| Singleton | Singleton |
| Scoped | Scoped, Singleton |
| Transient | Gì cũng được |

**Sơ đồ**

```mermaid
flowchart LR
    S["StatsCache - Singleton, sống cả app"] -->|"giữ trong field"| D["AppDbContext - Scoped"]
    R1["Request 1"] --> S
    R2["Request 2"] --> S
    R3["Request 3"] --> S
    D -.->|"mọi request dùng chung 1 context"| X["Lỗi song song, dữ liệu cũ, tracker phình"]
```

**Ví dụ** (đã thử ở LifetimeLab / TodoApi)

| Tình huống | Development | Production |
|---|---|---|
| Singleton nhận **Scoped** qua constructor | Không khởi động: `Cannot consume scoped service 'IScopedOperation' from singleton 'StatsCache'` | Không lỗi — `/cache` hai lần ra **cùng** Guid |
| `BackgroundService` nhận Scoped | Không khởi động: `... from singleton 'Microsoft.Extensions.Hosting.IHostedService'` | Không lỗi — mọi vòng lặp cùng một Guid |
| `app.Services.GetRequiredService<IScopedOperation>()` | `Cannot resolve scoped service 'IScopedOperation' from root provider.` | Không lỗi — sống như Singleton |
| Singleton nhận **Transient** | **Không lỗi** | **Không lỗi** — không kiểm tra nào bắt |
| `AddSingleton<ITodoService, TodoService>()` (cần `AppDbContext`) | `Cannot consume scoped service 'TodoApi.Data.AppDbContext' from singleton 'TodoApi.Services.ITodoService'.` | Một `DbContext` cho mọi request |
| A cần B, B cần A | `A circular dependency was detected for the service of type '...A'.` | Lỗi khi resolve |

**Lưu ý**
- Hậu quả thật với `DbContext` dùng chung: `A second operation was started on this context instance...` khi chạy song song, Change Tracker phình, dữ liệu cũ.
- Cách sửa: [11](#11-scoped-trong-singleton-và-backgroundservice). Vì sao Dev bắt được mà Prod không: [6](#6-validatescopes-và-validateonbuild).

→ README [2.B](README.md#b-captive-dependency-buổi-25), [4.A](README.md#a-singleton-hoặc-backgroundservice-nhận-service-scoped-qua-constructor-buổi-25), [4.B](README.md#b-singleton-nhận-service-transient-buổi-25)

## 6. ValidateScopes và ValidateOnBuild

**Là gì** — Hai option của container. `WebApplication.CreateBuilder` / Host **chỉ bật ở Development** (vì kiểm tra tốn chi phí) → Production lỗi âm thầm.

| Option | Bắt được | Không bắt được |
|---|---|---|
| `ValidateScopes` | Scoped bị Singleton giữ, Scoped lấy từ root | Transient trong Singleton |
| `ValidateOnBuild` | Thiếu đăng ký, phụ thuộc vòng, (cùng `ValidateScopes`) lỗi lifetime — **ngay lúc `Build()`** | Constructor của **controller** (không đăng ký trong DI), service resolve bằng `GetService` / scope tự tạo trong code |

**Cú pháp** — bật ở mọi môi trường:

```csharp
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateScopes = true;    // chặn Scoped lấy từ root / bị Singleton giữ
    options.ValidateOnBuild = true;   // dựng thử cả cây phụ thuộc trong Build()
});
```

**Ví dụ** (đã thử)
- Bật xong, Production cũng không khởi động khi có captive Scoped.
- Quên đăng ký `ITodoService` → app **vẫn khởi động**, gọi `/api/todos` mới **500**: `Unable to resolve service for type 'TodoApi.Services.ITodoService' while attempting to activate 'TodoApi.Controllers.TodosController'.`
- Scrutor quên quét `Repositories` → `builder.Build()` ném `AggregateException: ... Unable to resolve service for type 'TodoApi.Repositories.ICategoryRepository' while attempting to activate 'TodoApi.Services.CategoryService'` (Development).

**Thử Production bằng `dotnet run`**

```powershell
# Cần --no-launch-profile, không thì launchSettings ghi đè về Development
$env:ASPNETCORE_ENVIRONMENT = "Production"
dotnet run --project src/10_DependencyInjection/LifetimeLab --no-launch-profile --urls http://localhost:5246
Remove-Item Env:ASPNETCORE_ENVIRONMENT
```

**Lưu ý**
- Luôn đọc dòng `Hosting environment:` trong log để chắc đang chạy môi trường nào.
- Muốn `ValidateOnBuild` kiểm cả controller: `AddControllers().AddControllersAsServices()` (controller thành service trong DI).

→ README [2.B](README.md#b-captive-dependency-buổi-25), [4.E](README.md#e-thử-production-bằng-dotnet-run-nhưng-vẫn-chạy-development-buổi-25-gặp-khi-soạn-bài), [4.H](README.md#h-quên-đăng-ký-service--app-vẫn-khởi-động-buổi-26)

---

## 7. Đăng ký service

**Cú pháp**

```csharp
services.AddScoped<ITodoService, TodoService>();       // interface → class
services.AddScoped<OperationReporter>();               // class không interface
services.AddSingleton(new AppClock());                 // instance có sẵn (container không dispose)
services.AddScoped<IGreeter>(sp =>                     // factory: tham số không phải service
    new Greeter(sp.GetRequiredService<IClock>(), "Xin chào"));
services.AddScoped(typeof(IRepository<>), typeof(Repository<>));   // open generic
services.AddHostedService<ReportWorker>();             // BackgroundService (Singleton)
services.AddHttpClient<GitHubClient>();                // typed HttpClient qua IHttpClientFactory
```

**Một instance cho hai interface** (forwarding):

```csharp
services.AddSingleton<ClockAndId>();
services.AddSingleton<IClock>(sp => sp.GetRequiredService<ClockAndId>());
services.AddSingleton<IIdGen>(sp => sp.GetRequiredService<ClockAndId>());
// resolve IClock và IIdGen → ReferenceEquals = true
```

Viết `AddSingleton<IClock, ClockAndId>()` + `AddSingleton<IIdGen, ClockAndId>()` → **hai** instance khác nhau.

**Gom đăng ký bằng extension method** (TodoApi buổi 26):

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

**Lưu ý**
- Mỗi tầng / module một hàm `AddXxx()` — cách thư viện vẫn làm (`AddControllers()`, `AddDbContext()`). Buổi 28 thay danh sách tay bằng Scrutor ([15](#15-scrutor)).
- Factory chạy mỗi lần container cần tạo instance (theo lifetime); container vẫn dispose kết quả của factory.
- Không gọi `services.BuildServiceProvider()` trong lúc đăng ký để lấy service: tạo container thứ hai → Singleton bị nhân đôi (analyzer ASP.NET Core cảnh báo ASP0000). Dùng factory `sp => ...` hoặc `AddOptions<T>().Configure<TDep>(...)`.

→ README [2.F](README.md#f-đăng-ký-di-cho-cả-project-buổi-26)

## 8. Trùng đăng ký và nhiều cài đặt

**Cú pháp**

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
| `Replace` | Thay (đăng ký đầu tiên của service type đó) |
| `RemoveAll<T>` | Xóa mọi đăng ký của service type |

**Nhiều cài đặt: `IEnumerable<T>`**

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

**Lưu ý** — Thư viện dùng `TryAdd...` để app đăng ký trước được, ghi đè mặc định. Test integration dùng `RemoveAll` / `Replace` để thay service thật bằng bản giả.

## 9. Keyed services

**Là gì** — (.NET 8+) Nhiều cài đặt cùng interface, chọn theo **key**.

**Cú pháp**

```csharp
services.AddKeyedSingleton<INotifier, EmailNotifier>("email");
services.AddKeyedSingleton<INotifier, SmsNotifier>("sms");

public class AlertService([FromKeyedServices("sms")] INotifier notifier) { }

app.MapGet("/keyed", ([FromKeyedServices("sms")] INotifier n) => n.GetType().Name);   // → "SmsNotifier"
var email = provider.GetRequiredKeyedService<INotifier>("email");
```

**Lưu ý**
- Có đủ `AddKeyedTransient` / `AddKeyedScoped` / `AddKeyedSingleton`; implementation nhận lại key của mình bằng tham số `[ServiceKey] object key`.
- Đăng ký keyed **không** xuất hiện trong `IEnumerable<INotifier>` (không key).
- Key là chuỗi "ma thuật" rải trong code → chỉ dùng khi thật sự cần chọn cài đặt lúc inject; nhiều khi strategy / factory rõ ràng hơn.

## 10. Resolve service

**Cú pháp**

| Cách | Ví dụ | Ghi chú |
|---|---|---|
| **Constructor injection** | `public TodoService(AppDbContext db)` | Cách chuẩn |
| Tham số action / Minimal API | `([FromServices] StatsCache cache) => ...` | Minimal API tự suy kiểu đã đăng ký, không cần attribute |
| Tham số `InvokeAsync` của middleware | `InvokeAsync(HttpContext ctx, AppDbContext db)` | Middleware theo quy ước là Singleton → Scoped phải lấy ở đây, không ở constructor |
| `GetRequiredService<T>()` | `sp.GetRequiredService<IClock>()` | Thiếu → **exception** |
| `GetService<T>()` | `sp.GetService<IClock>()` | Thiếu → `null` |
| `GetServices<T>()` | `sp.GetServices<INotifier>()` | Mọi cài đặt |
| `ActivatorUtilities.CreateInstance<T>(sp, args)` | Tạo class **chưa đăng ký**, trộn tham số tay + DI | Ít dùng; hạ tầng |

**Lưu ý** — **Service Locator** (inject `IServiceProvider` rồi tự `GetService` khắp nơi) = anti-pattern: giấu phụ thuộc, khó test, `ValidateOnBuild` không thấy. Chỉ dùng ở chỗ hạ tầng (factory, middleware, tạo scope).

## 11. Scoped trong Singleton và BackgroundService

**Là gì** — Ba cách sửa captive dependency:

| Cách | Khi nào |
|---|---|
| Hạ lifetime service phụ thuộc xuống Scoped | Service không thật sự cần sống cả đời app |
| `IServiceScopeFactory` → tạo scope **mỗi lần làm việc** | Singleton / `BackgroundService` thật sự sống lâu |
| `IDbContextFactory<T>` (`AddDbContextFactory`) | Riêng EF Core: tự tạo `DbContext` khi cần |

**Cú pháp — Singleton**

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

**Cú pháp — `BackgroundService`**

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

**Sơ đồ**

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

**Code khởi động (seed, migrate)**

```csharp
var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
}
```

Không lấy thẳng `app.Services.GetRequiredService<AppDbContext>()` (Dev lỗi, Prod sống như Singleton, chỉ dispose khi app tắt).

**Ví dụ** (đo thật) — sửa `StatsCache` sang `IServiceScopeFactory` → Production gọi `/cache` mỗi lần một Guid mới; `ReportWorker` mỗi vòng một `OperationId` mới.

**Lưu ý**
- `IServiceScopeFactory` là Singleton → inject vào Singleton an toàn.
- **Không** tạo scope trong constructor Singleton rồi lưu service vào field: vẫn captive (mọi request cùng Guid), scope không bao giờ dispose, và constructor chỉ còn `IServiceScopeFactory` nên `ValidateOnBuild` **không bắt được nữa**.

→ README [2.C](README.md#c-cách-sửa-buổi-25), [4.C](README.md#c-lấy-service-scoped-thẳng-từ-appservices-buổi-25), [4.F](README.md#f-tạo-scope-trong-constructor-của-singleton-buổi-25-gặp-khi-làm-bài)

## 12. Service layer

**Là gì** — Controller chỉ lo **HTTP**; nghiệp vụ nằm trong **service** — dùng lại được từ controller, Minimal API, background job, message consumer; test không cần web server; quy tắc nằm một chỗ; đổi cài đặt (EF → Dapper, thêm cache) không sửa controller.

| | Controller | Service |
|---|---|---|
| Lo việc | **HTTP**: route, binding, validate request, status code (200 / 201 / 204 / 404 / 409) | **Nghiệp vụ**: quy tắc, truy vấn, ghi dữ liệu |
| Phụ thuộc | Interface service (`ITodoService`) | Repository / `AppDbContext` |
| Biết HTTP? | Có | **Không** — không `IActionResult`, `HttpContext`, status code |

**Service báo kết quả không dính HTTP**

| Cách | Ví dụ | Hợp khi |
|---|---|---|
| `null` / `bool` | `GetByIdAsync` → `null`; `UpdateAsync` → `false` | Chỉ 2 khả năng |
| **enum kết quả** | `DeleteCategoryResult { Deleted, NotFound, HasTodos }` | Vài khả năng rõ ràng |
| Exception + xử lý tập trung | `NotFoundException` → `IExceptionHandler` đổi thành 404 | Nhiều tầng lồng nhau (tốn, khó theo dõi) |
| Result pattern | `Result<T>` (`IsSuccess`, `Error`) | Project lớn muốn thống nhất |

**Cú pháp**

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

**Ví dụ** — xóa category có **3 kết quả** (xóa được / không tồn tại / còn todo) → 204 / 404 / 409, `bool` không chứa đủ nên dùng enum. Sau khi tách, controller không còn `using Microsoft.EntityFrameworkCore`. `DevController` (seed) vẫn dùng thẳng `AppDbContext` — công cụ dev, không đáng thêm tầng.

→ README [2.D](README.md#d-vì-sao-tách-service-layer-buổi-26), [2.E](README.md#e-service-báo-kết-quả-cho-controller-thế-nào-buổi-26), [4.G](README.md#g-service-biết-về-http-buổi-26)

## 13. Repository và Unit of Work

**Là gì**
- **Repository**: "bộ sưu tập trong bộ nhớ" của một loại entity — `Add`, `Remove`, lấy theo điều kiện — che việc dữ liệu nằm ở DB nào, SQL gì.
- **Unit of Work**: ghi nhận mọi thay đổi trong một nghiệp vụ, rồi **lưu tất cả trong một transaction** — hoặc tất cả, hoặc không gì cả.

| Pattern | Trong EF Core |
|---|---|
| Repository | `DbSet<T>` — `Add`, `Remove`, `Find`, LINQ |
| Unit of Work | `DbContext` — Change Tracker + `SaveChanges()` trong **một transaction** |

**Ví dụ** (đã chạy)
- Thêm todo A hợp lệ + todo B `Title = null`, `SaveChanges()` một lần → `SQLite Error 19: 'NOT NULL constraint failed: Todos.Title'`, **A cũng không được lưu** (rollback cả lô).
- `AppDbContext` Scoped → `TodoRepository` và `CategoryRepository` trong một request nhận **cùng một** context (`ReferenceEquals` = `true`); request khác thì `ContextId` khác.
- `repo.Add(todo)` không `SaveChanges` → database **0 dòng**, `todo.Id` vẫn `0`.

**Sơ đồ** — ba tầng sau refactor (buổi 28)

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
| Service | Quy tắc nghiệp vụ ("category còn todo thì không xóa", `todo.Id = 0`) | `AppDbContext`, LINQ của EF |
| Repository | `AsNoTracking`, `FindAsync`, projection, `ExecuteDeleteAsync` | HTTP, quy tắc nghiệp vụ |

**Cú pháp**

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

**Generic repository — vì sao thường gây hại** (thí nghiệm buổi 27)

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

| Vấn đề | Vì sao / đo thật |
|---|---|
| Lặp `DbSet<T>` | Thêm tầng, không thêm khả năng |
| Mất tính năng EF | Không có `Include`, projection, `AsNoTracking`, `ExecuteDelete` → chậm, N+1, hoặc interface phình dần |
| Trả `IEnumerable<T>` | `GetAll().Where(t => t.IsDone).Count()` → SQL `SELECT "t"."Id", "t"."CategoryId", "t"."IsDone", "t"."Title" FROM "Todos" AS "t"` — **không `WHERE`**, lọc trong RAM |
| Trả `IQueryable<T>` | SQL đúng `SELECT COUNT(*) FROM "Todos" AS "t" WHERE "t"."IsDone"`, nhưng service viết LINQ của EF → abstraction thủng |
| `Save()` trong repo | `categoryRepo.Save()` thành công, `todoRepo.Save()` lỗi → category **đã lưu**, todo không → dữ liệu nửa vời |

**Lưu ý**
- Tách tracking bằng tên method: `GetByIdAsync` (AsNoTracking, để đọc) vs `FindForUpdateAsync` (tracking, để sửa).
- `ExecuteDeleteAsync` / `ExecuteUpdateAsync` chạy SQL **ngay**, ngoài Change Tracker → **ngoài** UoW (đã thử: không `SaveChanges` mà todo vẫn mất), không rollback cùng thay đổi khác.
- Repository riêng theo nghiệp vụ có ích khi: query phức tạp / lặp lại, trộn EF + Dapper, DDD aggregate root, muốn mock repository khi unit test.
- Sau refactor, controller và `ITodoService` / `ICategoryService` **không đổi một dòng**; mọi request Todo / Category trả đúng status như trước.
- Chọn kiểu nào: bảng [17](#17-chọn-cái-nào). Câu trả lời phỏng vấn gọn: *"EF Core đã là Repository + UoW. Tôi chỉ thêm repository riêng theo nghiệp vụ khi query phức tạp / lặp lại hoặc trộn nguồn dữ liệu; không dùng generic repository bọc EF."*

→ README [2.G](README.md#g-repository-và-unit-of-work-là-gì-buổi-27), [2.H](README.md#h-ef-core-đã-là-repository--unit-of-work-buổi-27), [2.I](README.md#i-repository-bọc-ef-core-kiểu-gây-hại-buổi-27), [2.J](README.md#j-khi-nào-repository-có-ích-buổi-27), [2.K](README.md#k-ba-tầng-sau-khi-refactor-buổi-28), [3.C](README.md#c-thí-nghiệm-repository--unit-of-work-và-quan-điểm-buổi-27)

## 14. Decorator pattern

**Là gì** — Bọc một service bằng class cùng interface để **thêm hành vi** (log, cache, retry, đo thời gian) mà không sửa class gốc — Open/Closed principle.

**Sơ đồ**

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

**Cú pháp**

```csharp
public class CachedTodoService(ITodoService inner, IMemoryCache cache) : ITodoService
{
    public Task<TodoDto?> GetByIdAsync(int id)
        => cache.GetOrCreateAsync($"todo:{id}", _ => inner.GetByIdAsync(id));
    // các method khác: gọi thẳng inner
}
```

Không thư viện — đăng ký class gốc dưới chính nó, interface trỏ tới decorator:

```csharp
services.AddScoped<TodoService>();
services.AddScoped<ITodoService>(sp => new CachedTodoService(
    sp.GetRequiredService<TodoService>(),
    sp.GetRequiredService<IMemoryCache>()));
```

Scrutor:

```csharp
services.AddScoped<ITodoService, TodoService>();
services.Decorate<ITodoService, CachedTodoService>();        // ném lỗi nếu chưa có ITodoService
services.Decorate<ITodoService, LoggingTodoService>();       // bọc tiếp: Logging → Cached → TodoService
bool ok = services.TryDecorate<ITodoService, CachedTodoService>();   // không ném, trả false
```

**Lưu ý** — Decorator đăng ký **sau cùng** nằm **ngoài cùng** (chạy đầu tiên). Decorator cache là Scoped thì cache phải là `IMemoryCache` (Singleton) bên ngoài, không phải field của decorator.

## 15. Scrutor

**Là gì** — Quét assembly lúc khởi động, lọc class, tự thêm `ServiceDescriptor`. Runtime vẫn là container mặc định → resolve **không chậm hơn**.

**Cú pháp** (TodoApi, `Extensions/ServiceCollectionExtensions.cs`)

```csharp
services.Scan(scan => scan
    .FromAssemblyOf<TodoService>()                      // 1. assembly
    .AddClasses(classes => classes.InNamespaces(        // 2. lọc class
        typeof(TodoService).Namespace!,
        typeof(TodoRepository).Namespace!))
    .AsImplementedInterfaces()                          // 3. service type
    .WithScopedLifetime());                             // 4. lifetime
```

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

**Ví dụ** (đã in `IServiceCollection`)

| Thử | Kết quả |
|---|---|
| Quét có `InNamespaces` | Đúng 5 đăng ký Scoped: `ITodoService`, `ICategoryService`, `ITodoRepository`, `ICategoryRepository`, `IUnitOfWork` |
| Bỏ bộ lọc | `AppDbContext` đăng ký thêm **7 lần**: `IDisposable`, `IAsyncDisposable`, `IInfrastructure<IServiceProvider>`, `IDbContextDependencies`, `IDbSetCache`, `IDbContextPoolable`, `IResettableService`; controller không bị đăng ký |
| `AddScoped<ITodoService, TodoService>()` + `Scan` | **2** đăng ký (Append); `Skip` → còn 1 |
| `ClockAndId : IClock, IIdGen` + `AsImplementedInterfaces()` | Cùng scope: `ReferenceEquals` = `False`; `AsSelfWithInterfaces()` → `True` |
| Quên namespace `Repositories` | Dev: lỗi ở `builder.Build()`; Prod: 500 lúc gọi API |

**Đánh đổi**

| Được | Mất |
|---|---|
| Thêm class mới không phải sửa file đăng ký | Nhìn file không còn thấy danh sách — phải hiểu quy ước |
| `Program.cs` gọn | Quét không lọc → đăng ký thừa |
| Resolve không chậm hơn | Lỗi lọc sai chỉ lộ ra nhờ `ValidateOnBuild` / test |

→ README [2.L](README.md#l-scrutor-quét-assembly-để-đăng-ký-buổi-28), [2.M](README.md#m-scrutor-chỉ-là-đăng-ký-tay-viết-gọn-buổi-28), [3.D](README.md#d-repository--iunitofwork-đăng-ký-bằng-scrutor-buổi-28)

## 16. Options và DI

**Là gì** — Options pattern (chi tiết ở Mục 08) chính là DI: `Configure<T>` / `AddOptions<T>` đăng ký `IOptions<T>` (Singleton), `IOptionsSnapshot<T>` (Scoped), `IOptionsMonitor<T>` (Singleton).

**Cú pháp**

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
| Singleton + `IOptionsSnapshot<T>` | Sai — captive, Dev báo lỗi |

**Lưu ý** — Cấu hình options phụ thuộc service khác: `AddOptions<T>().Configure<IHostEnvironment>((o, env) => o.Root = env.ContentRootPath)` (thay vì `BuildServiceProvider()`).

---

## 17. Chọn cái nào

**Lifetime**

| Câu hỏi | Lifetime |
|---|---|
| Giữ state dùng chung toàn app (cache, counter), thread-safe? | Singleton |
| Dùng `DbContext` hoặc dữ liệu riêng của request (user hiện tại)? | Scoped |
| Nhẹ, không state, rẻ để tạo? | Transient (hoặc Scoped cũng được) |
| Phụ thuộc thứ gì đó Scoped? | Scoped (lifetime mình ≤ lifetime thứ mình phụ thuộc) |
| Không chắc? | **Scoped** — an toàn nhất cho web app |

**Service sống lâu cần service Scoped**

| Tình huống | Chọn |
|---|---|
| Service không thật cần sống lâu | Hạ xuống Scoped |
| Singleton / `BackgroundService` thật | `IServiceScopeFactory`, scope trong method |
| Chỉ cần `DbContext` | `IDbContextFactory<T>` |

**Tầng truy cập dữ liệu**

| | Service dùng thẳng `DbContext` | Repository theo nghiệp vụ + `DbContext` làm UoW | Generic repo + UoW tự viết |
|---|---|---|---|
| Code | Ít nhất | Vừa | Nhiều nhất |
| Dùng hết tính năng EF | Có | Có (trong repository) | Thường mất |
| Service phụ thuộc EF | Có | Không | Không |
| Hợp với | CRUD nhỏ – vừa | Nghiệp vụ nhiều, query phức tạp, EF + Dapper, DDD aggregate | Hiếm khi đáng (trừ framework đã thống nhất, vd. ABP) |

**Đăng ký**

| Cách | Hợp khi |
|---|---|
| `AddScoped` từng dòng trong `AddXxx()` | Ít service, muốn nhìn thấy danh sách |
| Scrutor `Scan` theo namespace / hậu tố / marker | Nhiều service theo quy ước rõ |
| Keyed services | Chọn một cài đặt theo key lúc inject |
| `IEnumerable<T>` | Chạy **tất cả** cài đặt (broadcast, pipeline) |

## 18. Bảng API

| API | Làm gì | Ghi chú |
|---|---|---|
| `Add{Transient,Scoped,Singleton}<I, T>()` | Thêm đăng ký | Trùng → cái cuối thắng khi inject đơn |
| `Add...(sp => ...)` | Factory | Container vẫn dispose kết quả |
| `AddSingleton(instance)` | Instance có sẵn | Container **không** dispose |
| `Add...(typeof(I<>), typeof(T<>))` | Open generic | |
| `TryAdd...` / `TryAddEnumerable` / `Replace` / `RemoveAll` | Kiểm soát trùng | Namespace `...DependencyInjection.Extensions` |
| `AddKeyed...<I, T>(key)` | Keyed service | `[FromKeyedServices(key)]`, `GetRequiredKeyedService` |
| `AddHostedService<T>()` | `BackgroundService` | Singleton |
| `GetRequiredService<T>()` / `GetService<T>()` / `GetServices<T>()` | Resolve | Ném / `null` / tất cả |
| `CreateScope()` / `CreateAsyncScope()` | Tạo scope | Bọc `using` / `await using` |
| `ActivatorUtilities.CreateInstance<T>(sp, args)` | Tạo class chưa đăng ký | |
| `UseDefaultServiceProvider(o => ...)` | `ValidateScopes`, `ValidateOnBuild` | Mặc định chỉ bật ở Development |
| Scrutor `Scan(...)` | Quét assembly | Mặc định `RegistrationStrategy.Append` |
| Scrutor `Decorate<I, D>()` / `TryDecorate` | Decorator | Ném / trả `false` khi chưa có `I` |

## 19. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Dev không khởi động `Cannot consume scoped service ... from singleton`; Prod im lặng dùng chung `DbContext` | Singleton / `BackgroundService` nhận Scoped | `IServiceScopeFactory`; bật `ValidateScopes` + `ValidateOnBuild` mọi môi trường | [4.A](README.md#a-singleton-hoặc-backgroundservice-nhận-service-scoped-qua-constructor-buổi-25) |
| Transient có state bị dùng chung, không môi trường nào báo | Singleton nhận Transient | Đọc constructor của mọi Singleton | [4.B](README.md#b-singleton-nhận-service-transient-buổi-25) |
| `Cannot resolve scoped service ... from root provider` | Lấy Scoped thẳng từ `app.Services` | `app.Services.CreateScope()` | [4.C](README.md#c-lấy-service-scoped-thẳng-từ-appservices-buổi-25) |
| Bộ nhớ tăng mãi, `created = 1000`, `disposed = 0` | Resolve Transient `IDisposable` từ root | Resolve trong scope | [4.D](README.md#d-resolve-transient-idisposable-từ-root-buổi-25) |
| Thử Production vẫn `Hosting environment: Development` | Launch profile ghi đè biến môi trường | `--no-launch-profile` | [4.E](README.md#e-thử-production-bằng-dotnet-run-nhưng-vẫn-chạy-development-buổi-25-gặp-khi-soạn-bài) |
| Đã dùng `IServiceScopeFactory` mà vẫn cùng Guid, `ValidateOnBuild` không báo | Tạo scope trong constructor Singleton | Giữ factory, tạo scope trong method + `using` | [4.F](README.md#f-tạo-scope-trong-constructor-của-singleton-buổi-25-gặp-khi-làm-bài) |
| Service chỉ gọi được từ controller, test phải dựng HTTP | Service trả `IActionResult` / nhận `HttpContext` | Trả `null` / `bool` / enum / `Result<T>` | [4.G](README.md#g-service-biết-về-http-buổi-26) |
| App khởi động được nhưng endpoint 500 `Unable to resolve service` | Quên đăng ký; controller không được validate | `AddApplicationServices()`, integration test, Scrutor | [4.H](README.md#h-quên-đăng-ký-service--app-vẫn-khởi-động-buổi-26) |
| `Cannot consume scoped service 'AppDbContext' from singleton 'ITodoService'` | Service dùng `DbContext` đăng ký Singleton | Scoped | [4.I](README.md#i-đăng-ký-service-dùng-dbcontext-là-singleton-buổi-26) |
| `A circular dependency was detected` | A cần B, B cần A | Tách phần chung ra service thứ ba | [4.J](README.md#j-service-phụ-thuộc-vòng-tròn-buổi-26) |
| Dữ liệu nửa vời khi lỗi giữa nghiệp vụ | Repository tự `SaveChanges()` | Service gọi `IUnitOfWork.SaveChangesAsync()` một lần | [4.K](README.md#k-repository-tự-gọi-savechanges-buổi-27) |
| SQL không có `WHERE`, kéo cả bảng | Repository trả `IEnumerable<T>` | Lọc trong method repo, trả kết quả đã lọc | [4.L](README.md#l-repository-trả-ienumerablet-buổi-27) |
| Chậm, N+1, interface repo phình | Generic repository mất `Include`, projection, `AsNoTracking` | Repo riêng theo nghiệp vụ | [4.M](README.md#m-generic-repository-làm-mất-tính-năng-ef-core-buổi-27) |
| Service vẫn viết LINQ của EF | Repository trả `IQueryable<T>` | Dùng thẳng `DbContext` hoặc giữ query trong repo | [4.N](README.md#n-repository-trả-iqueryablet-cho-linh-hoạt-buổi-27) |
| `AppDbContext` thành `IDisposable`... (7 đăng ký thừa) | Scrutor quét không lọc | `InNamespaces` / hậu tố / `AssignableTo` | [4.O](README.md#o-quét-không-lọc-buổi-28) |
| 2 đăng ký cùng service, cái cuối thắng | Vừa đăng ký tay vừa quét (Append) | Một nguồn; hoặc tay trước `Scan` + `RegistrationStrategy.Skip` | [4.P](README.md#p-vừa-đăng-ký-tay-vừa-quét-buổi-28) |
| State tách đôi, `ReferenceEquals` = `False` | Một class nhiều interface + `AsImplementedInterfaces` | `AsSelfWithInterfaces()` | [4.Q](README.md#q-một-class-nhiều-interface-với-asimplementedinterfaces-buổi-28) |
| Đã xóa dù nghiệp vụ lỗi / chưa `SaveChanges` | `ExecuteDeleteAsync` / `ExecuteUpdateAsync` ngoài UoW | Chỉ cho thao tác đơn lẻ; hoặc `Remove` + `SaveChanges` / `BeginTransactionAsync()` | [4.R](README.md#r-executedeleteasync--executeupdateasync-trong-repository-buổi-28) |
| Phụ thuộc ẩn, khó test | Service Locator (`IServiceProvider.GetService` khắp nơi) | Constructor injection | — |
| Singleton không bao giờ được dispose | `AddSingleton(new Foo())` | `AddSingleton<Foo>()` hoặc tự dispose | — |
| Constructor 8–10 tham số | Class làm quá nhiều việc | Tách service (SRP) | — |
| Hai instance thay vì một | `AddSingleton<IA, Impl>()` + `AddSingleton<IB, Impl>()` | Đăng ký `Impl` một lần rồi forward | — |
| Singleton bị nhân đôi, cảnh báo ASP0000 | Gọi `BuildServiceProvider()` lúc đăng ký | Factory `sp => ...` / `Configure<TDep>` | — |

## 20. Câu hỏi phỏng vấn

1. **DI, IoC và Dependency Inversion khác nhau thế nào?** DIP: module cấp cao phụ thuộc abstraction. IoC: class không tự tạo phụ thuộc. DI: một cách làm IoC — truyền phụ thuộc vào (thường qua constructor); container dựng cả cây. → [1](#1-di-ioc-dip)
2. **Lợi ích của DI?** Thay cài đặt không sửa code dùng, test bằng mock, vòng đời / dispose tập trung, phụ thuộc hiện rõ trên constructor. → [1](#1-di-ioc-dip)
3. **Ba lifetime khác nhau thế nào? Ví dụ.** Transient mỗi lần inject một instance (mapper); Scoped một instance mỗi request (`DbContext`); Singleton một instance cả app, phải thread-safe (cache). Lab: trong request Transient khác Guid, Scoped giống; giữa hai request Scoped khác, Singleton giống mãi. → [3](#3-ba-lifetime)
4. **Captive dependency là gì?** Service sống lâu giữ service sống ngắn qua constructor → service ngắn sống mãi; vd. Singleton giữ `DbContext` → mọi request dùng chung context. Quy tắc: chỉ phụ thuộc thứ sống lâu bằng hoặc hơn. → [5](#5-captive-dependency)
5. **Vì sao Dev báo lỗi mà Production không?** `ValidateScopes` / `ValidateOnBuild` chỉ bật ở Development; bật tay bằng `UseDefaultServiceProvider`. Singleton nhận Transient thì không môi trường nào báo. → [6](#6-validatescopes-và-validateonbuild)
6. **`BackgroundService` / Singleton cần `DbContext` thì làm sao?** Inject `IServiceScopeFactory`, `CreateAsyncScope()` trong method mỗi lần làm việc; hoặc `IDbContextFactory<T>`. Không tạo scope trong constructor. → [11](#11-scoped-trong-singleton-và-backgroundservice)
7. **Hai cài đặt cùng interface thì inject nhận cái nào?** Cái đăng ký cuối; `IEnumerable<T>` nhận tất cả theo thứ tự; chọn theo tên thì keyed services (.NET 8+). → [8](#8-trùng-đăng-ký-và-nhiều-cài-đặt), [9](#9-keyed-services)
8. **`Add`, `TryAdd`, `TryAddEnumerable`, `Replace`?** Thêm nữa / bỏ qua nếu service type đã có / bỏ qua nếu cùng cặp service + implementation / thay. Thư viện dùng `TryAdd` để app ghi đè được. → [8](#8-trùng-đăng-ký-và-nhiều-cài-đặt)
9. **Service Locator là gì, vì sao anti-pattern?** Inject `IServiceProvider` rồi `GetService` khắp nơi: giấu phụ thuộc, khó test, validate không thấy. Chỉ dùng ở hạ tầng. → [10](#10-resolve-service)
10. **Container có tự dispose không?** Có, với instance nó tạo (kể cả factory), khi scope kết thúc; Singleton khi app tắt; instance tự `new` thì không. Transient disposable từ root → rò bộ nhớ. → [4](#4-dispose)
11. **Container chọn constructor nào? Có property injection không?** Constructor có nhiều tham số resolve được nhất; mơ hồ thì ném lỗi. Container mặc định chỉ có constructor injection. → [2](#2-container-hoạt-động-thế-nào)
12. **Đăng ký generic repository cho mọi entity, hoặc service cần tham số cấu hình?** Open generic `AddScoped(typeof(IRepository<>), typeof(Repository<>))`; tham số không phải service thì factory `sp => new X(sp.GetRequiredService<...>(), "giá trị")`. → [7](#7-đăng-ký-service)
13. **Một class hai interface, cùng một instance Singleton?** Đăng ký class một lần rồi forward từng interface `sp => sp.GetRequiredService<Impl>()`; Scrutor `AsSelfWithInterfaces()`. → [7](#7-đăng-ký-service)
14. **Vì sao tách Service layer? Service báo lỗi thế nào?** Controller lo HTTP, service lo nghiệp vụ — dùng lại, test được, quy tắc một chỗ. Service trả `null` / `bool` / enum / `Result<T>`, controller đổi sang 404 / 409. → [12](#12-service-layer)
15. **Có nên bọc Repository / UoW quanh EF Core?** EF đã là Repository (`DbSet`) + UoW (`DbContext`). Generic repo mất `Include` / projection / `AsNoTracking`, `IEnumerable` lọc trong RAM, `Save()` phá UoW. Chỉ thêm repo riêng theo nghiệp vụ khi query phức tạp / trộn nguồn. → [13](#13-repository-và-unit-of-work)
16. **Ai gọi `SaveChanges()`?** Service (qua `IUnitOfWork`), một lần cuối nghiệp vụ — mọi repository chung một `DbContext` Scoped nên một transaction. Repository tự lưu → dữ liệu nửa vời. → [13](#13-repository-và-unit-of-work)
17. **Decorator là gì, đăng ký thế nào?** Class cùng interface bọc service gốc để thêm cache / log (Open/Closed). Không thư viện: factory; Scrutor `Decorate<I, D>()`, đăng ký sau nằm ngoài cùng. → [14](#14-decorator-pattern)
18. **Scrutor làm gì? Được / mất?** Quét assembly thêm đăng ký lúc khởi động, runtime vẫn container mặc định. Được: không quên đăng ký; mất: không thấy danh sách, quét không lọc thì thừa, tay + quét thì trùng. → [15](#15-scrutor)
19. **Quên đăng ký service controller cần thì phát hiện lúc nào?** Controller không nằm trong DI nên `ValidateOnBuild` không kiểm → 500 khi gọi endpoint. Sớm hơn: extension `AddXxx()`, integration test, `AddControllersAsServices()`. → [6](#6-validatescopes-và-validateonbuild)
20. **Singleton cần cấu hình thay đổi lúc chạy thì inject gì?** `IOptionsMonitor<T>`; `IOptionsSnapshot<T>` là Scoped nên inject vào Singleton là captive. → [16](#16-options-và-di)

## 21. Nguồn

- .NET — Dependency injection (tổng quan, lifetime, dispose, keyed services): https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection
- .NET — Dependency injection guidelines (captive dependency, dispose, anti-pattern): https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection-guidelines
- ASP.NET Core — Dependency injection (scope validation, middleware, controller): https://learn.microsoft.com/en-us/aspnet/core/fundamentals/dependency-injection
- Dùng service Scoped trong `BackgroundService`: https://learn.microsoft.com/en-us/dotnet/core/extensions/scoped-service
- Hosted services trong ASP.NET Core: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/host/hosted-services
- Options pattern: https://learn.microsoft.com/en-us/dotnet/core/extensions/options
- EF Core — DbContext lifetime, configuration, `IDbContextFactory`: https://learn.microsoft.com/en-us/ef/core/dbcontext-configuration/
- Repository / Unit of Work với EF Core (.NET microservices guide): https://learn.microsoft.com/en-us/dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/infrastructure-persistence-layer-design
- Mã nguồn container: https://github.com/dotnet/runtime/tree/main/src/libraries/Microsoft.Extensions.DependencyInjection
- Scrutor: https://github.com/khellang/Scrutor
