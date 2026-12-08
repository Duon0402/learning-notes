# ASP.NET Core Basics — Sổ tay tra cứu (Mục 08)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md).
>
> Phiên bản: .NET 10 (`Microsoft.NET.Sdk.Web`). Các snippet đã build và gọi thử trên một project nháp .NET 10.

## Mục lục
- [1. Hosting và Program.cs](#1-hosting-và-programcs)
- [2. Middleware pipeline](#2-middleware-pipeline)
- [3. Configuration](#3-configuration)
- [4. Options pattern](#4-options-pattern)
- [5. Environments và Logging](#5-environments-và-logging)
- [6. Controller và Minimal API](#6-controller-và-minimal-api)
- [7. Routing](#7-routing)
- [8. Model binding và Validation](#8-model-binding-và-validation)
- [9. Kết quả trả về và ProblemDetails](#9-kết-quả-trả-về-và-problemdetails)
- [10. Filters](#10-filters)
- [11. Static files, CORS, Health checks](#11-static-files-cors-health-checks)
- [12. Lệnh hay dùng](#12-lệnh-hay-dùng)
- [13. Bẫy hay gặp](#13-bẫy-hay-gặp)
- [14. Câu hỏi phỏng vấn hay gặp](#14-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Hosting và Program.cs

### 1.1 Hosting model
App ASP.NET Core là một **console app** tự host web server **Kestrel** bên trong. Trước Kestrel có thể đặt reverse proxy (IIS, Nginx, YARP, load balancer) lo TLS, nén, cân bằng tải.

```mermaid
flowchart LR
    C["Client"] --> P["Reverse proxy - IIS / Nginx / LB"]
    P --> K["Kestrel"]
    C -.->|"chạy thẳng"| K
    K --> PL["Middleware pipeline"]
    PL --> E["Endpoint - controller / minimal API"]
```

| Kiểu | Mô tả |
|---|---|
| Kestrel trực tiếp | Dev, container, sau load balancer |
| IIS **in-process** (mặc định trên IIS) | App chạy trong process `w3wp.exe`, nhanh nhất trên IIS |
| IIS out-of-process | IIS chỉ là reverse proxy, chuyển request sang Kestrel |
| Container | Image .NET 8+ mặc định nghe cổng **8080** (`ASPNETCORE_HTTP_PORTS`) |

- **Generic Host** (`IHost`) lo DI, config, logging, vòng đời app; `WebApplication` là Generic Host + web.
- Kiểu cũ (`Startup.cs` với `ConfigureServices` / `Configure`) vẫn chạy, nhưng template từ .NET 6 dùng **minimal hosting** trong `Program.cs`.

### 1.2 Hai giai đoạn của `Program.cs`
`builder.Build()` chia file làm hai: trước đó đăng ký **service**, sau đó dựng **pipeline** và **endpoint**. Sau `Build()` danh sách service bị khóa.

```csharp
var builder = WebApplication.CreateBuilder(args);   // config, logging, Kestrel, DI mặc định
builder.Services.AddControllers();                  // Add...: đăng ký service — TRƯỚC Build()
builder.Services.AddOpenApi();

var app = builder.Build();                          // tạo DI container, khóa service

if (app.Environment.IsDevelopment())
    app.MapOpenApi();                               // GET /openapi/v1.json
app.UseHttpsRedirection();                          // Use...: middleware — thứ tự QUAN TRỌNG
app.MapControllers();                               // Map...: endpoint — thứ tự không quan trọng
app.Run();                                          // chặn tới khi app tắt
```

| Loại | Ví dụ | Thứ tự có quan trọng? |
|---|---|---|
| Service | `builder.Services.AddX()` | Gần như không — trùng kiểu thì cái **sau cùng** thắng; `TryAdd...` bỏ qua nếu đã có |
| Middleware | `app.UseX()`, `app.Use(...)` | **Có** — vào theo thứ tự viết, ra ngược lại |
| Endpoint | `app.MapGet(...)`, `app.MapControllers()` | Không — chọn theo route; trùng route → `AmbiguousMatchException` |

### 1.3 `CreateBuilder(args)` làm sẵn gì
- **Configuration**: `appsettings.json` → `appsettings.{Env}.json` → User Secrets (Dev) → biến môi trường → command line.
- **Environment** từ `ASPNETCORE_ENVIRONMENT` (không có → `Production`).
- **Logging**: Console, Debug, EventSource. **Kestrel**. **DI** với service mặc định của framework.
- Ở Development: bật `ValidateScopes` / `ValidateOnBuild` cho DI và **Developer Exception Page**.

### 1.4 Cặp `Add` / `Use` / `Map`
Một tính năng thường có 2 nửa: `builder.Services.AddX()` (đồ nghề) + `app.UseX()` / `app.MapX()` (dùng đồ nghề).

| Thiếu nửa `Add` | Hậu quả |
|---|---|
| `MapOpenApi()` không có `AddOpenApi()` | App chạy, `/openapi/v1.json` trả **404** (im lặng) |
| `MapControllers()` không có `AddControllers()` | `InvalidOperationException` lúc khởi động |
| `UseExceptionHandler()` không có `AddProblemDetails()` / handler | Lỗi lúc khởi động |

### 1.5 Đổi URL / cổng
```powershell
dotnet run --urls "http://localhost:5000"           # tham số
$env:ASPNETCORE_URLS = "http://+:5000"               # biến môi trường
```
`Properties/launchSettings.json` chỉ dùng khi `dotnet run` / IDE trên máy dev — **không** đi theo khi deploy.

---

## 2. Middleware pipeline

### 2.1 Khái niệm
Middleware là một bước trong dây chuyền xử lý request: làm gì đó → gọi `next` → làm gì đó khi response quay về. Không gọi `next` = **short-circuit** (dừng ở đây, trả response luôn).

```mermaid
sequenceDiagram
    participant C as Client
    participant A as Middleware A
    participant B as Middleware B
    participant E as Endpoint
    C->>A: request
    A->>B: await next
    B->>E: await next
    E-->>B: response
    B-->>A: chạy phần sau next
    A-->>C: response
```

### 2.2 Thứ tự chuẩn
```mermaid
flowchart LR
    A["ExceptionHandler"] --> B["HSTS"] --> C["HttpsRedirection"] --> D["StaticFiles"]
    D --> E["Routing - tự thêm"] --> F["CORS"] --> G["Authentication"] --> H["Authorization"]
    H --> I["Middleware tự viết"] --> J["Endpoint"]
```

```csharp
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler();      // đầu tiên: bắt exception của mọi thứ phía sau
    app.UseHsts();
}
app.UseHttpsRedirection();
app.UseStaticFiles();               // file tĩnh trả sớm, không qua auth
app.UseCors("Frontend");
app.UseAuthentication();            // "bạn là ai"
app.UseAuthorization();             // "bạn được làm gì" — luôn SAU Authentication
app.UseRequestLogging();            // middleware tự viết
app.MapControllers();
```

- `WebApplication` tự thêm `UseRouting` ở **đầu** và `UseEndpoints` ở **cuối** → `Map...` viết ở đâu cũng chạy cuối.
- Middleware cần biết endpoint đã chọn (CORS, auth, rate limiter) phải đứng **sau** routing — mặc định đã đúng.

### 2.3 Middleware có sẵn hay dùng

| Đăng ký | Việc |
|---|---|
| `UseExceptionHandler()` | Bắt exception → trả ProblemDetails / trang lỗi |
| `UseStatusCodePages()` | Response 4xx/5xx rỗng → thêm body (ProblemDetails nếu có `AddProblemDetails`) |
| `UseHsts()` / `UseHttpsRedirection()` | Bắt buộc HTTPS |
| `UseStaticFiles()` | Trả file trong `wwwroot` |
| `UseCors(...)` | Thêm header CORS |
| `UseAuthentication()` / `UseAuthorization()` | Xác thực / phân quyền |
| `UseRateLimiter()` (+ `AddRateLimiter`) | Giới hạn số request |
| `UseResponseCompression()` | Nén gzip / brotli |
| `UseHttpLogging()` (+ `AddHttpLogging`) | Log request/response |

### 2.4 Viết middleware: 3 cách

| Cách | Đăng ký | Dùng khi |
|---|---|---|
| Inline `app.Use(async (context, next) => ...)` | — | Thử nhanh, vài dòng |
| Convention-based class (`RequestDelegate next` + `InvokeAsync`) | `app.UseMiddleware<T>()` | Phổ biến nhất — tạo **một lần**, sống như Singleton |
| `IMiddleware` | **Phải** `AddScoped<T>()`... + `UseMiddleware<T>()` | Cần lifetime Scoped / Transient |

**Inline**
```csharp
app.Use(async (context, next) =>
{
    Console.WriteLine($"[A] -> {context.Request.Path}");
    await next(context);              // không gọi = short-circuit (200, body rỗng)
    Console.WriteLine("[A] <-");      // response đã quay về
});
```

**Convention-based class** (primary constructor C# 12)
```csharp
public class RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
{
    // Singleton (ILogger, IOptions) → constructor; Scoped (DbContext) → tham số InvokeAsync
    public async Task InvokeAsync(HttpContext context)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            await next(context);
            logger.LogInformation("{Method} {Path} -> {StatusCode} in {ElapsedMs} ms",
                context.Request.Method, context.Request.Path, context.Response.StatusCode, sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "{Method} {Path} -> 500", context.Request.Method, context.Request.Path);
            throw;                    // để UseExceptionHandler xử lý tiếp
        }
    }
}

public static class RequestLoggingExtensions
{
    public static IApplicationBuilder UseRequestLogging(this IApplicationBuilder app)
        => app.UseMiddleware<RequestLoggingMiddleware>();
}
```

**Short-circuit** — chặn request thiếu header:
```csharp
app.Use(async (context, next) =>
{
    if (!context.Request.Headers.ContainsKey("X-Api-Key"))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;                       // không gọi next → endpoint không chạy
    }
    await next(context);
});
```

| Hàm | Ý nghĩa |
|---|---|
| `app.Use(...)` | Middleware có `next` |
| `app.Run(context => ...)` | Middleware **cuối**, không có `next` |
| `app.Map("/path", branch => ...)` | Rẽ nhánh pipeline theo path |
| `app.UseWhen(predicate, branch => ...)` | Rẽ nhánh theo điều kiện, rồi **nhập lại** pipeline chính |

---

## 3. Configuration

### 3.1 Key-value từ nhiều nguồn
Mọi nguồn được làm phẳng thành **key → string**, cấp lồng nhau nối bằng `:`. Nguồn đọc **sau** ghi đè nguồn trước, **theo từng key** (không thay cả section). Key không phân biệt hoa thường.

```mermaid
flowchart LR
    A["appsettings.json"] --> B["appsettings.Env.json"] --> C["User Secrets - chỉ Dev"] --> D["Biến môi trường"] --> E["Command line"]
    E --> R["IConfiguration - nguồn cuối thắng"]
```

| # | Nguồn | Cách viết key `Greeting:Message` |
|---|---|---|
| 1 | `appsettings.json` | `"Greeting": { "Message": "..." }` |
| 2 | `appsettings.{Environment}.json` | như trên |
| 3 | User Secrets (chỉ Development) | `dotnet user-secrets set "Greeting:Message" "..."` |
| 4 | Biến môi trường | `Greeting__Message` (`__` thay `:`) |
| 5 | Command line | `dotnet run -- --Greeting:Message=abc` |

**Ví dụ** — ghi đè theo từng key:
```json
// appsettings.json
{ "Greeting": { "Message": "A", "MaxItems": 5 } }
```
Chạy `dotnet run -- --Greeting:Message=B` → `Message = "B"`, `MaxItems = 5` (vẫn lấy từ file).

### 3.2 Đọc từ `IConfiguration`

| Cách | Key không tồn tại |
|---|---|
| `config["Greeting:Message"]` | `null` |
| `config.GetValue<int>("Greeting:MaxItems")` | `default(T)` — `0`, **không lỗi** |
| `config.GetValue("Greeting:MaxItems", 10)` | `10` |
| `config.GetSection("Greeting").Get<GreetingOptions>()` | `null` nếu thiếu cả section |
| `config.GetConnectionString("Default")` | đọc `ConnectionStrings:Default` |

- File JSON nạp với `reloadOnChange: true` → sửa file khi đang chạy, `IConfiguration` nhận giá trị mới.
- Thêm nguồn: `builder.Configuration.AddJsonFile("extra.json", optional: true)` — nguồn thêm sau ghi đè nguồn trước.

### 3.3 Secret
| Môi trường | Để secret ở đâu |
|---|---|
| Dev | User Secrets: `dotnet user-secrets init` (thêm `UserSecretsId` vào `.csproj`), lưu ở `%APPDATA%\Microsoft\UserSecrets\<id>\secrets.json` |
| Server / container | Biến môi trường, Docker / K8s secret |
| Cloud | Azure Key Vault, AWS Secrets Manager... |

Không bao giờ để mật khẩu / API key trong `appsettings.json` (lộ cả trong lịch sử Git).

---

## 4. Options pattern

### 4.1 Bind section thành class
Gom một section config thành class có kiểu, inject `IOptions<T>` thay vì rải chuỗi key khắp code.

```csharp
public class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required] public string Issuer { get; set; } = string.Empty;
    [Range(1, 1440)] public int ExpiryMinutes { get; set; }
}
```

```csharp
// Ngắn, không validate
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));

// Đầy đủ, có validate
builder.Services.AddOptions<JwtOptions>()
    .BindConfiguration(JwtOptions.SectionName)       // = .Bind(builder.Configuration.GetSection(...))
    .ValidateDataAnnotations()                       // [Required], [Range]...
    .Validate(o => o.ExpiryMinutes <= 1440, "ExpiryMinutes tối đa 1 ngày")
    .ValidateOnStart();                              // sai config → app dừng lúc khởi động
```

```csharp
public class TokenService(IOptions<JwtOptions> options)
{
    private readonly JwtOptions _jwt = options.Value;
}
```

### 4.2 Ba interface

| Interface | Lifetime | Sửa file khi đang chạy | Đọc | Dùng khi |
|---|---|---|---|---|
| `IOptions<T>` | Singleton | ❌ giữ giá trị cũ | `.Value` | Config không đổi (phổ biến nhất) |
| `IOptionsSnapshot<T>` | Scoped | ✅ đọc lại mỗi request | `.Value` | Cần giá trị mới mỗi request; **không** inject vào Singleton |
| `IOptionsMonitor<T>` | Singleton | ✅ luôn mới | `.CurrentValue`, `OnChange(...)` | Singleton / background service cần giá trị mới |

- **Named options**: `Configure<T>("name", section)` → `IOptionsSnapshot<T>.Get("name")` / `IOptionsMonitor<T>.Get("name")`.
- Validation phức tạp: implement `IValidateOptions<T>`, đăng ký `AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>()`.

```csharp
public class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
        => string.IsNullOrWhiteSpace(options.Issuer)
            ? ValidateOptionsResult.Fail("Issuer trống")
            : ValidateOptionsResult.Success;
}
```

> Không có `ValidateOnStart()` → lỗi chỉ ném ra khi `.Value` được đọc lần đầu (lúc có request).

---

## 5. Environments và Logging

### 5.1 Environment
Đọc từ `ASPNETCORE_ENVIRONMENT` (hoặc `DOTNET_ENVIRONMENT`), mặc định **`Production`**. Giá trị chuẩn: `Development`, `Staging`, `Production`.

```csharp
if (app.Environment.IsDevelopment()) { app.MapOpenApi(); }
if (app.Environment.IsEnvironment("Testing")) { /* ... */ }
var name = builder.Environment.EnvironmentName;
```

| Development | Production |
|---|---|
| Developer Exception Page (stack trace) | Trang lỗi chung / ProblemDetails |
| Đọc User Secrets | Không |
| DI kiểm tra `ValidateScopes` / `ValidateOnBuild` | Tắt (trừ khi bật tay) |
| `appsettings.Development.json` | `appsettings.Production.json` |

### 5.2 Logging cơ bản
Inject `ILogger<T>` (category = tên class). Dùng **message template** với placeholder, không nội suy chuỗi — để log có cấu trúc (xem Mục 16).

```csharp
public class OrderService(ILogger<OrderService> logger)
{
    public void Place(int orderId, decimal total)
    {
        logger.LogInformation("Order {OrderId} placed, total {Total}", orderId, total);   // ✅
        // logger.LogInformation($"Order {orderId} placed");                              // ❌ mất cấu trúc
    }
}
```

| Level | Dùng khi |
|---|---|
| `Trace` / `Debug` | Chi tiết khi dev |
| `Information` | Luồng bình thường (request, đơn hàng tạo) |
| `Warning` | Bất thường nhưng vẫn chạy (retry, dữ liệu lạ) |
| `Error` | Thao tác thất bại (exception đã bắt) |
| `Critical` | App sắp sập |

```json
"Logging": {
  "LogLevel": {
    "Default": "Information",
    "Microsoft.AspNetCore": "Warning"
  }
}
```
Category khớp **tiền tố dài nhất** thắng; log dưới mức tối thiểu bị bỏ.

---

## 6. Controller và Minimal API

### 6.1 Controller
```csharp
[ApiController]
[Route("api/[controller]")]                      // [controller] = tên class bỏ "Controller" → api/Todos
public class TodosController(ITodoService service) : ControllerBase   // ControllerBase: không View
{
    [HttpGet("{id:int}")]
    public async Task<ActionResult<TodoDto>> GetById(int id)
    {
        var todo = await service.GetByIdAsync(id);
        if (todo is null) return NotFound();
        return todo;                             // ngầm thành Ok(todo)
    }

    [HttpPost]
    public async Task<ActionResult<TodoDto>> Create(CreateTodoRequest request)
    {
        var created = await service.CreateAsync(request);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }
}
// Program.cs: builder.Services.AddControllers(); ... app.MapControllers();
```

**`[ApiController]` bật:**

| Hành vi | Có | Không có |
|---|---|---|
| Tham số class | Lấy từ **JSON body** | Lấy từ query/form → body bị bỏ qua |
| Dữ liệu sai | **400** tự động, action không chạy | Action chạy, phải tự check `ModelState.IsValid` |
| Routing | Bắt buộc attribute routing | Có thể conventional |
| Lỗi 4xx | Body **ProblemDetails** | Body rỗng |

Controller được **tạo mới mỗi request** → không giữ dữ liệu trong field; dữ liệu dùng chung nằm trong service inject qua constructor.

### 6.2 Minimal API
```csharp
var todos = app.MapGroup("/api/todos").WithTags("Todos");

todos.MapGet("/{id:int}", async Task<Results<Ok<TodoDto>, NotFound>> (int id, ITodoService service) =>
    await service.GetByIdAsync(id) is { } todo ? TypedResults.Ok(todo) : TypedResults.NotFound());

todos.MapPost("/", async (CreateTodoRequest request, ITodoService service) =>
{
    var created = await service.CreateAsync(request);
    return TypedResults.Created($"/api/todos/{created.Id}", created);
});
```

Gom endpoint vào extension cho `Program.cs` gọn:
```csharp
public static class TodoEndpoints
{
    public static IEndpointRouteBuilder MapTodoEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/todos");
        group.MapGet("/", (ITodoService s) => s.GetAllAsync());
        return app;
    }
}
// Program.cs: app.MapTodoEndpoints();
```

### 6.3 So sánh

| | Controller | Minimal API |
|---|---|---|
| Khai báo | Class + attribute | Lambda / method trong `Map...` |
| Nhóm | Controller class | `MapGroup("/prefix")` |
| Binding | Model binding + suy luận `[ApiController]` | Tự suy: route → query → body (class) → DI |
| Validate `[Required]` | Tự động | .NET 10: `builder.Services.AddValidation()` |
| "Filter" | Authorization / resource / action / exception / result | Endpoint filter `.AddEndpointFilter(...)` |
| Kết quả | `Ok()`, `CreatedAtAction()` | `TypedResults.Ok()`, `TypedResults.Created()` |
| Native AOT | Không | Có |
| Hợp với | API lớn, team quen MVC, nhiều filter | Microservice nhỏ, khởi động nhanh, AOT |

Một app dùng được cả hai cùng lúc.

---

## 7. Routing

### 7.1 Attribute routing (controller)

| Viết | Ý nghĩa |
|---|---|
| `[Route("api/[controller]")]` trên class | Tiền tố chung |
| `[HttpGet]` | `GET api/todos` |
| `[HttpGet("{id}")]` | `GET api/todos/5`; `/abc` → **400** (route khớp, convert lỗi) |
| `[HttpGet("{id:int}")]` | Chỉ khớp số nguyên; `/abc` → **404** |
| `[HttpGet("search")]` + `string q` | `GET api/todos/search?q=abc` |
| `[HttpGet("~/health-check")]` | `~/` bỏ qua tiền tố của controller |
| `[HttpGet("{id:int}", Name = "GetTodo")]` | Đặt tên route → `CreatedAtRoute("GetTodo", ...)` |

Khớp URL **không phân biệt hoa thường**.

### 7.2 Route template

| Template | Khớp | Ghi chú |
|---|---|---|
| `{id}` | `/5`, `/abc` | Bắt buộc |
| `{slug?}` | `/`, `/abc` | Tùy chọn → tham số `string?` |
| `{page:int=1}` | `/`, `/3` | Giá trị mặc định |
| `{*path}` | `/a/b/c.txt` | Catch-all — lấy cả phần còn lại |
| `{id:int:min(1)}` | `/5` (không `/0`) | Ghép nhiều constraint |

### 7.3 Route constraint

| Constraint | Ví dụ | Khớp |
|---|---|---|
| `int`, `long`, `decimal`, `double`, `bool` | `{id:int}` | Kiểu số / bool |
| `guid` | `{id:guid}` | GUID |
| `datetime` | `{date:datetime}` | Ngày giờ |
| `alpha` | `{name:alpha}` | Chỉ chữ cái a-z |
| `min(n)`, `max(n)`, `range(a,b)` | `{age:range(18,120)}` | Khoảng giá trị số |
| `minlength(n)`, `maxlength(n)`, `length(a,b)` | `{slug:length(3,50)}` | Độ dài chuỗi |
| `regex(...)` | `{code:regex(^\\d{{3}}$)}` | Biểu thức chính quy |

Constraint dùng để **chọn route**, không phải để validate input — sai constraint → 404, không phải 400.

---

## 8. Model binding và Validation

### 8.1 Nguồn dữ liệu

| Nguồn | Attribute | Tự suy khi (`[ApiController]` / Minimal API) |
|---|---|---|
| Route | `[FromRoute]` | Tên tham số có trong route template |
| Query | `[FromQuery]` | Kiểu đơn giản không có trong route |
| Body (JSON) | `[FromBody]` | Kiểu class — **một** body / action |
| Header | `[FromHeader(Name = "X-Tenant")]` | Không bao giờ — phải ghi rõ |
| Form | `[FromForm]`, `IFormFile` | Controller: `IFormFile` tự suy |
| DI | `[FromServices]` | Service đã đăng ký (tự suy) |
| Keyed DI | `[FromKeyedServices("sms")]` | Phải ghi rõ |

Kiểu đặc biệt bind tự động: `HttpContext`, `HttpRequest`, `CancellationToken`, `ClaimsPrincipal`.

```csharp
// Minimal API: gom nhiều tham số vào một record
public record Paging(int Page = 1, int PageSize = 20);
app.MapGet("/products", ([AsParameters] Paging p) => p);   // GET /products?page=3 → {"page":3,"pageSize":20}
```

```csharp
[HttpGet("{id:int}")]
public ActionResult<TodoDto> Get(
    int id,                                          // route
    [FromQuery] string? q,                           // ?q=...
    [FromHeader(Name = "X-Tenant")] string? tenant,  // header
    CancellationToken ct)                            // hủy khi client ngắt
```

### 8.2 Validation bằng DataAnnotations
```csharp
public class CreateTodoRequest
{
    [Required, StringLength(100, MinimumLength = 3)]
    public string Title { get; set; } = string.Empty;

    [Range(1, 5)]
    public int Priority { get; set; } = 1;

    [EmailAddress]
    public string? AssigneeEmail { get; set; }
}
```

| Attribute | Kiểm tra |
|---|---|
| `[Required]` | Khác null; chuỗi khác rỗng |
| `[StringLength(max, MinimumLength = n)]`, `[MinLength]`, `[MaxLength]` | Độ dài chuỗi / collection |
| `[Range(a, b)]` | Khoảng giá trị |
| `[EmailAddress]`, `[Phone]`, `[Url]` | Định dạng |
| `[RegularExpression("...")]` | Regex |
| `[Compare(nameof(Password))]` | Hai field bằng nhau |
| `IValidatableObject.Validate(...)` | Quy tắc nhiều field |

**Ví dụ** — POST `{"title":"ok","priority":9}` → 400:
```json
{
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": { "Priority": ["The field Priority must be between 1 and 5."] }
}
```

| | Controller | Minimal API (.NET 10) |
|---|---|---|
| Bật validate | `[ApiController]` | `builder.Services.AddValidation()` |
| Kết quả sai | 400 `ValidationProblemDetails` | 400 `ValidationProblemDetails` |
| Tự kiểm tra | `ModelState.IsValid` | Endpoint filter / FluentValidation |

- `[Required]` trên `int` **không** bắt được thiếu field (thiếu → `0`, vẫn hợp lệ) → dùng `int?` + `[Required]` hoặc `[Range(1, ...)]`.
- Controller + `<Nullable>enable</Nullable>`: property `string` không nullable được coi như `[Required]`.
- Quy tắc phức tạp / cần DI: thư viện **FluentValidation** (`AbstractValidator<T>`).

---

## 9. Kết quả trả về và ProblemDetails

### 9.1 Helper của `ControllerBase`

| Helper | Status | Dùng khi |
|---|---|---|
| `Ok(data)` / `return data;` | 200 | Đọc thành công |
| `CreatedAtAction(nameof(GetById), new { id }, item)` | 201 + `Location` | Tạo mới |
| `Accepted()` | 202 | Nhận việc, xử lý sau |
| `NoContent()` | 204 | PUT / DELETE thành công |
| `BadRequest(...)` / `ValidationProblem(ModelState)` | 400 | Dữ liệu sai |
| `Unauthorized()` | 401 | Chưa đăng nhập |
| `Forbid()` | 403 | Đăng nhập rồi nhưng không đủ quyền (cần auth scheme) |
| `NotFound()` | 404 | Không có resource |
| `Conflict(...)` | 409 | Trùng / vi phạm quy tắc |
| `UnprocessableEntity(...)` | 422 | Đúng cú pháp, sai nghiệp vụ |
| `Problem(title: "...", statusCode: 409)` | tùy | Trả ProblemDetails tự đặt |
| `StatusCode(503)` | tùy | Status bất kỳ |
| `File(bytes, "application/pdf", "a.pdf")` | 200 | Tải file |

| Kiểu khai báo | Ghi chú |
|---|---|
| `ActionResult<T>` | Trả được `T` lẫn `NotFound()`; OpenAPI biết kiểu — **nên dùng** |
| `IActionResult` | Mất thông tin kiểu; dùng khi không có body (`NoContent`) |
| `T` | Luôn 200, không trả được 404 |

Khai báo status cho OpenAPI: `[ProducesResponseType<TodoDto>(StatusCodes.Status200OK)]`, `[ProducesResponseType(StatusCodes.Status404NotFound)]`.

### 9.2 `TypedResults` vs `Results` (Minimal API)

| | `Results.Ok(x)` | `TypedResults.Ok(x)` |
|---|---|---|
| Kiểu trả về | `IResult` | `Ok<T>` cụ thể |
| OpenAPI tự biết status / kiểu | ❌ | ✅ |
| Unit test kiểm tra kiểu | Khó | Dễ (`Assert.IsType<Ok<TodoDto>>`) |

Nhiều kết quả → `Results<Ok<TodoDto>, NotFound, ValidationProblem>` làm kiểu trả về; compiler chặn trả kiểu ngoài danh sách.

### 9.3 ProblemDetails (RFC 9457)
Định dạng lỗi chuẩn `application/problem+json`: `type`, `title`, `status`, `detail`, `instance` + mở rộng (`traceId`, `errors`).

```csharp
builder.Services.AddProblemDetails();                        // định dạng ProblemDetails cho mọi lỗi
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

app.UseExceptionHandler();                                   // exception chưa bắt → 500 ProblemDetails
app.UseStatusCodePages();                                    // 404/405 rỗng → body ProblemDetails
```

```csharp
public class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger, IProblemDetailsService problemDetails)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken ct)
    {
        logger.LogError(exception, "Unhandled exception");
        httpContext.Response.StatusCode = exception is KeyNotFoundException ? 404 : 500;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = { Title = "Có lỗi xảy ra" }
        });                                                  // true = đã xử lý, dừng chuỗi handler
    }
}
```

**Ví dụ** — `GET /boom` (endpoint ném exception):
```json
{ "type": "https://tools.ietf.org/html/rfc9110#section-15.6.1", "title": "Có lỗi xảy ra", "status": 500, "traceId": "00-c740...-00" }
```

```mermaid
flowchart LR
    A["Endpoint ném exception"] --> B["UseExceptionHandler"]
    B --> C{"IExceptionHandler nào trả true?"}
    C -->|"có"| D["Response do handler ghi"]
    C -->|"không"| E["ProblemDetails 500 mặc định"]
```

Production không trả stack trace cho client — chỉ log phía server.

---

## 10. Filters

### 10.1 Filter pipeline
Filter là "middleware riêng của MVC": chỉ chạy cho request vào **controller**, sau khi đã chọn action — thấy được action, tham số đã bind, `ModelState`, kết quả.

```mermaid
flowchart TB
    M["Middleware pipeline"] --> R["Routing chọn action"]
    R --> AU["Authorization filter"]
    AU --> RS["Resource filter - trước"]
    RS --> MB["Model binding + validation"]
    MB --> AC["Action filter - OnActionExecuting"]
    AC --> ACT["ACTION"]
    ACT --> AC2["Action filter - OnActionExecuted"]
    AC2 --> RE["Result filter - trước / sau ghi kết quả"]
    RE --> RS2["Resource filter - sau"]
    ACT -.->|"exception"| EX["Exception filter"]
```

### 10.2 Năm loại filter

| Loại | Interface (sync / async) | Chạy | Dùng cho |
|---|---|---|---|
| Authorization | `IAuthorizationFilter` / `IAsyncAuthorizationFilter` | Đầu tiên | Kiểm tra quyền; gán `context.Result` để chặn |
| Resource | `IResourceFilter` / `IAsyncResourceFilter` | Trước **model binding**, sau cùng khi ra | Cache, short-circuit sớm |
| Action | `IActionFilter` / `IAsyncActionFilter` | Quanh action, thấy `ActionArguments` | Log tham số, validate thêm |
| Exception | `IExceptionFilter` / `IAsyncExceptionFilter` | Khi action / filter ném exception | Đổi exception thành response |
| Result | `IResultFilter` / `IAsyncResultFilter` | Quanh việc ghi kết quả (chỉ khi action thành công) | Thêm header, bọc response |

Base class tiện: `ActionFilterAttribute` (gộp action + result, dùng như attribute).

**Action filter (attribute)**
```csharp
public class LogActionArgumentsAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        var logger = context.HttpContext.RequestServices
            .GetRequiredService<ILogger<LogActionArgumentsAttribute>>();
        logger.LogInformation("{Action} args {@Args}", context.ActionDescriptor.DisplayName, context.ActionArguments);
    }

    public override void OnActionExecuted(ActionExecutedContext context) { /* context.Result, context.Exception */ }
}
```

**Authorization filter** — chặn bằng cách gán `Result`:
```csharp
public class ApiKeyAuthFilter : IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (!context.HttpContext.Request.Headers.ContainsKey("X-Api-Key"))
            context.Result = new UnauthorizedResult();   // short-circuit: action không chạy
    }
}
```

**Exception filter**
```csharp
public class NotFoundExceptionFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is KeyNotFoundException)
        {
            context.Result = new NotFoundObjectResult(new { message = context.Exception.Message });
            context.ExceptionHandled = true;
        }
    }
}
```

**Async action filter**
```csharp
public class TimingFilter(ILogger<TimingFilter> logger) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var sw = Stopwatch.StartNew();
        var executed = await next();                  // chạy action
        logger.LogInformation("Action took {Ms} ms", sw.ElapsedMilliseconds);
    }
}
```

### 10.3 Gắn filter

| Phạm vi | Viết |
|---|---|
| Action / Controller | `[LogActionArguments]` trên method / class |
| Global | `AddControllers(o => o.Filters.Add<TimingFilter>())` |
| Filter cần DI, đăng ký trong DI | `[ServiceFilter(typeof(TimingFilter))]` + `AddScoped<TimingFilter>()` |
| Filter cần DI, không đăng ký | `[TypeFilter(typeof(ApiKeyAuthFilter))]` |

- Thứ tự cùng loại: **Global → Controller → Action** khi vào, ngược lại khi ra; đổi bằng `Order`.
- `[ApiController]` thêm `ModelStateInvalidFilter` chạy **đầu tiên** trong action filter → dữ liệu sai thì action filter của bạn không chạy.
- Attribute không nhận constructor injection → dùng `ServiceFilter` / `TypeFilter` / `RequestServices`.

### 10.4 Middleware hay Filter?

| | Middleware | Filter |
|---|---|---|
| Chạy cho | **Mọi** request (controller, minimal API, file tĩnh, 404) | Chỉ request vào controller |
| Thấy được | `HttpContext` | Thêm: action, `ActionArguments`, `ModelState`, kết quả |
| Phạm vi | Toàn app, theo thứ tự `Program.cs` | Global / controller / action |
| Exception | `UseExceptionHandler` bắt mọi thứ phía sau | Exception filter chỉ bắt lỗi trong MVC (không bắt lỗi middleware) |
| Ví dụ | Log request, exception toàn cục, CORS, auth | Log tham số, quyền theo action, đổi kết quả |

```mermaid
sequenceDiagram
    participant MW as Middleware
    participant F as Action filter
    participant A as Action
    MW->>F: phần trước next
    F->>A: OnActionExecuting
    A-->>F: OnActionExecuted
    F-->>MW: phần sau next
```

### 10.5 Endpoint filter (Minimal API)
```csharp
todos.MapPost("/", (CreateTodoRequest dto) => TypedResults.Created("/api/todos/1", dto))
    .AddEndpointFilter(async (context, next) =>
    {
        var dto = context.GetArgument<CreateTodoRequest>(0);   // tham số theo vị trí
        if (dto.Title == "bad")
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["Title"] = ["Không hợp lệ"] });
        return await next(context);
    })
    .AddEndpointFilter<LogEndpointFilter>();
```

```csharp
public class LogEndpointFilter(ILogger<LogEndpointFilter> logger) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        logger.LogInformation("Before {Path}", context.HttpContext.Request.Path);
        var result = await next(context);
        logger.LogInformation("After");
        return result;
    }
}
```
Gắn cho cả nhóm: `app.MapGroup("/api").AddEndpointFilter<LogEndpointFilter>()`.

---

## 11. Static files, CORS, Health checks

### 11.1 Static files
File trong `wwwroot/` được phục vụ trực tiếp, không qua controller.

```csharp
app.UseDefaultFiles();     // "/" → index.html (phải đứng TRƯỚC UseStaticFiles)
app.UseStaticFiles();      // wwwroot/css/site.css → GET /css/site.css
// .NET 9+: app.MapStaticAssets(); — nén + fingerprint lúc build
```
File tĩnh mặc định **không** qua authorization (đứng trước `UseAuthorization`) — không để file nhạy cảm trong `wwwroot`.

### 11.2 CORS
Trình duyệt chặn JS gọi API khác **origin** (scheme + host + port). CORS là header server trả về để cho phép. Request "không đơn giản" (PUT, DELETE, header tùy ý, JSON) → trình duyệt gửi **preflight** `OPTIONS` trước.

```mermaid
sequenceDiagram
    participant B as Browser - port 3000
    participant S as API - port 5000
    B->>S: OPTIONS /api/todos - Origin, Access-Control-Request-Method
    S-->>B: 204 + Access-Control-Allow-Origin, Allow-Methods
    B->>S: PUT /api/todos/1
    S-->>B: 200 + Access-Control-Allow-Origin
```

```csharp
builder.Services.AddCors(o => o.AddPolicy("Frontend", p => p
    .WithOrigins("http://localhost:3000")
    .AllowAnyHeader()
    .AllowAnyMethod()));

app.UseCors("Frontend");                     // sau routing, TRƯỚC auth
// hoặc theo endpoint: app.MapGet(...).RequireCors("Frontend"); controller: [EnableCors("Frontend")]
```

- `AllowAnyOrigin()` + `AllowCredentials()` **không được phép** (spec cấm) → liệt kê origin cụ thể.
- CORS chỉ là luật của **trình duyệt** — Postman / server-to-server không bị chặn; không phải cơ chế bảo mật.

### 11.3 Health checks
Endpoint để load balancer / Kubernetes biết app còn sống và sẵn sàng.

```csharp
builder.Services.AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy())
    .AddCheck<DbHealthCheck>("db", tags: ["ready"]);

app.MapHealthChecks("/health");                                    // liveness
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = c => c.Tags.Contains("ready")                     // readiness: chỉ check có tag "ready"
});
```

```csharp
public class DbHealthCheck(AppDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
        => await db.Database.CanConnectAsync(ct)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Không kết nối được DB");
}
```

| Kết quả | HTTP | Body |
|---|---|---|
| `Healthy` | 200 | `Healthy` |
| `Degraded` | 200 | `Degraded` |
| `Unhealthy` | 503 | `Unhealthy` |

| Probe | Hỏi | Check gì |
|---|---|---|
| Liveness | "Process còn sống?" — chết thì restart | Rất nhẹ, không gọi DB |
| Readiness | "Nhận traffic được chưa?" — chưa thì rút khỏi LB | DB, Redis, queue |

EF Core có sẵn: package `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore` → `.AddDbContextCheck<AppDbContext>()`.

---

## 12. Lệnh hay dùng

```powershell
dotnet new webapi -o src/08_AspNetCore_Basics -n AspNetCoreBasics      # template có OpenAPI
dotnet new webapi --use-controllers -o MyApi                           # template dùng Controller
dotnet run --project src/08_AspNetCore_Basics -- --Greeting:Message="Từ command line"
dotnet run --no-launch-profile                                         # bỏ qua launchSettings.json
dotnet watch                                                           # hot reload
dotnet user-secrets init
dotnet user-secrets set "Jwt:Key" "dev-only-value"
dotnet user-secrets list
```

```http
### Gửi thử trong file .http (VS / VS Code / Rider)
POST http://localhost:5000/api/todos
Content-Type: application/json

{ "title": "Học ASP.NET Core", "priority": 2 }
```

OpenAPI JSON (Development): `GET /openapi/v1.json` — template .NET 9+ không còn Swagger UI.

---

## 13. Bẫy hay gặp

- **`Add...` sau `Build()`** — `InvalidOperationException` (collection read-only) → mọi `Add...` trước `Build()` ([README 4.A](README.md))
- **Sai thứ tự middleware** — `UseAuthorization` trước `UseAuthentication` → token hợp lệ vẫn bị từ chối → theo thứ tự chuẩn ở 2.2 ([README 4.B](README.md))
- **Quên `await next()` / sửa header sau khi gửi** — response rỗng / `Headers are read-only` → làm trước `next()` hoặc `Response.OnStarting(...)` ([README 4.C](README.md))
- **Dựa vào `launchSettings.json` khi deploy** — server chạy `Production` → đặt biến môi trường của nơi deploy ([README 4.D](README.md))
- **Gõ sai key config** — trả `0` / `null` im lặng → Options + `ValidateOnStart()`; `[Required]` trên `int` không chặn được, dùng `[Range(1, ...)]` hoặc `int?` ([README 4.E](README.md))
- **Biến môi trường dùng `:`** — không tạo được biến → viết `Greeting__Message` ([README 4.F](README.md))
- **Commit secret vào `appsettings.json`** — lộ cả trong lịch sử Git → User Secrets / biến môi trường / Key Vault ([README 4.G](README.md))
- **`IOptions<T>` mong giá trị mới** — giữ giá trị cũ tới khi restart → `IOptionsSnapshot<T>` / `IOptionsMonitor<T>` ([README 4.H](README.md))
- **`IOptionsSnapshot<T>` inject vào Singleton** — Scoped trong Singleton (captive) → `IOptionsMonitor<T>`
- **Lưu dữ liệu trong field controller** — mất sau mỗi request → service inject qua constructor ([README 4.I](README.md))
- **`List<T>` / `_nextId++` trong Singleton** — mất dữ liệu, trùng Id khi nhiều request → `ConcurrentDictionary`, `Interlocked.Increment` ([README 4.J](README.md))
- **Quên `[ApiController]`** — body bị bỏ qua, dữ liệu sai vẫn vào action → luôn gắn (hoặc `[assembly: ApiController]`) ([README 4.K](README.md))
- **Trả 200 cho mọi thứ** — client phải đoán → 201 + `Location` / 204 / 404 / 409 ([README 4.L](README.md))
- **Scoped qua constructor middleware** — Dev lỗi, Prod dùng chung một instance → nhận ở tham số `InvokeAsync` ([README 4.M](README.md))
- **Đọc status trước `next`** — luôn ra 200 → đọc sau `await next(context)` ([README 4.N](README.md))
- **Minimal API không tự validate** — POST `{}` vẫn 201 → `builder.Services.AddValidation()` (.NET 10) ([README 4.O](README.md))
- **Log status trong `finally` khi có exception** — log 200, client nhận 500 → `catch` log `-> 500` rồi `throw;` ([README 4.P](README.md))
- **Dùng route constraint để validate** — `{age:range(18,120)}` sai → 404 khó hiểu → constraint để chọn route, validate bằng DataAnnotations (400)
- **`UseCors` đặt sau `UseAuthorization` / sau endpoint** — preflight bị chặn, thiếu header CORS → đặt trước auth
- **`AllowAnyOrigin()` + `AllowCredentials()`** — exception / trình duyệt từ chối → `WithOrigins(...)` cụ thể
- **Exception filter để bắt mọi lỗi** — không bắt lỗi trong middleware hay minimal API → lỗi toàn cục dùng `UseExceptionHandler` + `IExceptionHandler`
- **Nội suy chuỗi trong log** — `$"Order {id}"` mất cấu trúc, tốn cấp phát khi level tắt → message template `"Order {OrderId}", id`
- **`ServiceFilter` mà quên đăng ký filter** — lỗi lúc gọi action, không phải lúc khởi động → `AddScoped<TFilter>()` hoặc dùng `TypeFilter`

---

## 14. Câu hỏi phỏng vấn hay gặp

**Câu 1: Middleware là gì? Thứ tự middleware có quan trọng không?**
Middleware là một bước trong pipeline: làm việc gì đó → `await next(context)` → làm tiếp khi response quay về. Không gọi `next` là short-circuit.
Thứ tự **rất quan trọng**: request đi vào theo thứ tự đăng ký, response đi ra theo thứ tự ngược lại. Ví dụ `UseExceptionHandler` phải đứng đầu để bắt lỗi của mọi thứ phía sau, `UseAuthentication` phải trước `UseAuthorization`. → xem [mục 2](#2-middleware-pipeline)

**Câu 2: Cách viết một custom middleware? Inject service Scoped (như `DbContext`) vào middleware thế nào?**
Cách phổ biến: class có constructor nhận `RequestDelegate next` và method `InvokeAsync(HttpContext)`, đăng ký bằng `app.UseMiddleware<T>()`.
Middleware kiểu này được tạo **một lần**, sống như Singleton → service Scoped phải nhận ở **tham số `InvokeAsync`**, không nhận qua constructor. Cần lifetime Scoped / Transient cho cả middleware thì implement `IMiddleware` và đăng ký nó vào DI. → xem [mục 2](#2-middleware-pipeline)

**Câu 3: Configuration trong ASP.NET Core đọc từ đâu, nguồn nào thắng?**
Thứ tự mặc định: `appsettings.json` → `appsettings.{Env}.json` → User Secrets (chỉ Dev) → biến môi trường → command line. Nguồn đọc **sau** ghi đè nguồn trước, **theo từng key**.
Biến môi trường dùng `__` thay `:` (`Greeting__Message`). → xem [mục 3](#3-configuration)

**Câu 4: `IOptions`, `IOptionsSnapshot`, `IOptionsMonitor` khác nhau thế nào?**
- `IOptions<T>`: Singleton, đọc một lần, sửa file không thấy giá trị mới.
- `IOptionsSnapshot<T>`: Scoped, đọc lại mỗi request; không inject được vào Singleton.
- `IOptionsMonitor<T>`: Singleton, luôn có giá trị mới (`CurrentValue`, `OnChange`) → dùng trong Singleton / background service.
→ xem [mục 4](#4-options-pattern)

**Câu 5: Làm sao để app báo lỗi ngay khi config sai, thay vì chạy rồi mới lỗi?**
Dùng Options pattern + validate: `AddOptions<T>().BindConfiguration(...).ValidateDataAnnotations().ValidateOnStart()`. Thiếu `ValidateOnStart()` thì lỗi chỉ ném ra khi `.Value` được đọc lần đầu.
Bẫy: `[Required]` trên `int` không bắt được thiếu key (thiếu → `0`) → dùng `[Range(1, ...)]` hoặc `int?`. → xem [mục 4](#4-options-pattern)

**Câu 6: Secret (connection string, API key) nên để ở đâu?**
Không để trong `appsettings.json` vì lộ cả trong lịch sử Git. Dev dùng User Secrets, server / container dùng biến môi trường hoặc Docker / K8s secret, cloud dùng Key Vault / Secrets Manager. → xem [mục 3](#3-configuration)

**Câu 7: `[ApiController]` làm gì?**
- Tham số kiểu class tự lấy từ JSON body.
- Dữ liệu sai → tự trả **400** `ValidationProblemDetails`, action không chạy (không cần check `ModelState.IsValid`).
- Bắt buộc attribute routing; lỗi 4xx có body ProblemDetails.
→ xem [mục 6](#6-controller-và-minimal-api)

**Câu 8: Controller và Minimal API khác nhau thế nào, khi nào dùng cái nào?**
Controller: class + attribute, có đủ 5 loại filter, hợp API lớn và team quen MVC. Minimal API: lambda trong `Map...`, nhẹ, khởi động nhanh, hỗ trợ Native AOT, hợp microservice nhỏ; nhóm bằng `MapGroup`, filter bằng endpoint filter.
Một app có thể dùng cả hai. → xem [mục 6](#6-controller-và-minimal-api)

**Câu 9: Model binding lấy dữ liệu từ đâu? `[FromBody]` dùng được mấy lần trong một action?**
Route, query, body, header, form, DI. Với `[ApiController]` / Minimal API: tên có trong route → route; kiểu đơn giản → query; kiểu class → body. Header phải ghi rõ `[FromHeader]`.
Chỉ **một** tham số đọc từ body trong mỗi action (body là stream, đọc một lần). → xem [mục 8](#8-model-binding-và-validation)

**Câu 10: `{id}` và `{id:int}` khác nhau gì khi gọi `/api/todos/abc`?**
`{id}` khớp route nhưng convert sang `int` lỗi → **400**. `{id:int}` không khớp route → **404**.
Route constraint dùng để **chọn route**, không phải để validate input. Validate dùng DataAnnotations / FluentValidation. → xem [mục 7](#7-routing)

**Câu 11: Xử lý exception toàn cục trong ASP.NET Core thế nào?**
`AddProblemDetails()` + `AddExceptionHandler<GlobalExceptionHandler>()` + `app.UseExceptionHandler()` đặt đầu pipeline. Handler implement `IExceptionHandler`, log lỗi, đặt status code, trả ProblemDetails (RFC 9457).
Production không trả stack trace cho client, chỉ log phía server. → xem [mục 9](#9-kết-quả-trả-về-và-problemdetails)

**Câu 12: Middleware và Filter khác nhau thế nào? Khi nào dùng cái nào?**
Middleware chạy cho **mọi** request, chỉ thấy `HttpContext`. Filter chỉ chạy cho request vào controller, sau khi chọn action, thấy được action, `ActionArguments`, `ModelState`, kết quả.
Việc toàn cục (log request, exception, CORS, auth) → middleware. Việc gắn với action (log tham số, quyền theo action) → filter. Exception filter không bắt được lỗi ở middleware. → xem [mục 10](#10-filters)

**Câu 13: Kể các loại filter và thứ tự chạy.**
Authorization → Resource → (model binding) → Action → Action thực thi → Result; Exception filter chạy khi action / filter ném lỗi. Cùng loại: Global → Controller → Action khi vào, ngược lại khi ra.
Filter cần DI: `[ServiceFilter]` (phải đăng ký trong DI) hoặc `[TypeFilter]`. → xem [mục 10](#10-filters)

**Câu 14: Frontend gọi API bị lỗi CORS, bạn xử lý thế nào? CORS có phải cơ chế bảo mật không?**
Thêm policy `AddCors` với `WithOrigins(...)` cụ thể, `app.UseCors(...)` đặt sau routing, **trước** auth. Request PUT / DELETE / JSON có preflight `OPTIONS`, nên kiểm tra preflight có trả header không. Không được ghép `AllowAnyOrigin()` với `AllowCredentials()`.
CORS chỉ là luật của **trình duyệt**; Postman, server-to-server không bị chặn → không thay được auth. → xem [mục 11](#11-static-files-cors-health-checks)

**Câu 15: Liveness và readiness health check khác nhau thế nào?**
Liveness: "process còn sống không?" — rất nhẹ, không gọi DB; fail thì restart. Readiness: "nhận traffic được chưa?" — kiểm DB, Redis, queue; fail thì rút khỏi load balancer, không restart.
Nếu liveness kiểm DB, DB chết sẽ làm restart app liên tục vô ích. → xem [mục 11](#11-static-files-cors-health-checks)
