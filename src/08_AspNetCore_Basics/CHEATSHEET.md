# ASP.NET Core Basics — Sổ tay tra cứu (Mục 08)

> **Dùng khi:** cần nhớ lại `Program.cs`, thứ tự middleware, configuration / Options, Controller / Minimal API, routing, model binding, filter, ProblemDetails, CORS, health check; ôn phỏng vấn.
> **Phiên bản:** .NET 10 (`Microsoft.NET.Sdk.Web`, `net10.0`) · Microsoft.AspNetCore.OpenApi 10.0.12 (theo `AspNetCoreBasics.csproj`).
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** `src/08_AspNetCore_Basics/` — `Program.cs`, `Middlewares/RequestLoggingMiddleware.cs`, `Filters/LogActionArgumentsAttribute.cs`, `Controllers/TodosController.cs`, `Endpoints/TodoEndpoints.cs`, `Services/TodoStore.cs`, `AspNetCoreBasics.http`, `postman/`.

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Hosting và Kestrel](#1-hosting-và-kestrel)
  - [2. Program.cs: hai giai đoạn](#2-programcs-hai-giai-đoạn)
  - [3. Middleware pipeline](#3-middleware-pipeline)
  - [4. Configuration](#4-configuration)
  - [5. Options pattern](#5-options-pattern)
  - [6. Environments](#6-environments)
  - [7. Logging](#7-logging)
  - [8. Controller và ApiController](#8-controller-và-apicontroller)
  - [9. Minimal API](#9-minimal-api)
  - [10. Routing](#10-routing)
  - [11. Model binding](#11-model-binding)
  - [12. Validation](#12-validation)
  - [13. Kết quả trả về](#13-kết-quả-trả-về)
  - [14. Xử lý lỗi và ProblemDetails](#14-xử-lý-lỗi-và-problemdetails)
  - [15. Filters](#15-filters)
  - [16. Middleware hay filter](#16-middleware-hay-filter)
  - [17. Static files](#17-static-files)
  - [18. CORS](#18-cors)
  - [19. Health checks](#19-health-checks)
- **Thực hành**
  - [20. Viết middleware](#20-viết-middleware)
  - [21. Viết filter](#21-viết-filter)
  - [22. Lab Todo API: kết quả đo](#22-lab-todo-api-kết-quả-đo)
- **Tra cứu**
  - [23. Controller hay Minimal API](#23-controller-hay-minimal-api)
  - [24. Middleware có sẵn và thứ tự](#24-middleware-có-sẵn-và-thứ-tự)
  - [25. Lệnh hay dùng](#25-lệnh-hay-dùng)
  - [26. Bẫy hay gặp](#26-bẫy-hay-gặp)
  - [27. Câu hỏi phỏng vấn](#27-câu-hỏi-phỏng-vấn)
  - [28. Nguồn](#28-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Đăng ký service | `builder.Services.AddX()` — **trước** `builder.Build()` | [2](#2-programcs-hai-giai-đoạn) |
| Thêm middleware | `app.UseX()` / `app.Use(async (ctx, next) => …)` — thứ tự quan trọng | [3](#3-middleware-pipeline) |
| Middleware dạng class | `RequestDelegate next` + `InvokeAsync(HttpContext)`, `app.UseMiddleware<T>()` | [20](#20-viết-middleware) |
| Dùng `DbContext` (Scoped) trong middleware | Nhận ở **tham số `InvokeAsync`**, không ở constructor | [20](#20-viết-middleware) |
| Đổi cổng | `dotnet run --urls "http://localhost:5000"` · `ASPNETCORE_URLS` · `ASPNETCORE_HTTP_PORTS` | [1](#1-hosting-và-kestrel) |
| Ghi đè config bằng biến môi trường | `Greeting__Message` (`__` thay `:`) | [4](#4-configuration) |
| Ghi đè config bằng command line | `dotnet run -- --Greeting:Message=abc` | [4](#4-configuration) |
| Secret khi dev | `dotnet user-secrets init` → `dotnet user-secrets set "Jwt:Key" "…"` | [4](#4-configuration) |
| Config thành class, sai thì dừng app | `AddOptions<T>().BindConfiguration("X").ValidateDataAnnotations().ValidateOnStart()` | [5](#5-options-pattern) |
| Config mới trong Singleton | `IOptionsMonitor<T>.CurrentValue` | [5](#5-options-pattern) |
| Kiểm tra môi trường | `app.Environment.IsDevelopment()`; mặc định `Production` | [6](#6-environments) |
| Log có cấu trúc | `logger.LogInformation("Order {OrderId}", id)` — không `$"…"` | [7](#7-logging) |
| Controller API | `[ApiController]` + `[Route("api/[controller]")]` + `ControllerBase` | [8](#8-controller-và-apicontroller) |
| Nhóm endpoint Minimal API | `app.MapGroup("/api/todos")` | [9](#9-minimal-api) |
| Validate ở Minimal API (.NET 10) | `builder.Services.AddValidation()` | [12](#12-validation) |
| Chỉ khớp id số | `{id:int}` → `/abc` ra 404 | [10](#10-routing) |
| Lấy header | `[FromHeader(Name = "X-Tenant")]` | [11](#11-model-binding) |
| Tạo mới trả 201 + `Location` | `CreatedAtAction(nameof(GetById), new { id }, item)` / `TypedResults.Created(url, item)` | [13](#13-kết-quả-trả-về) |
| Lỗi toàn cục trả ProblemDetails | `AddProblemDetails()` + `AddExceptionHandler<T>()` + `app.UseExceptionHandler()` | [14](#14-xử-lý-lỗi-và-problemdetails) |
| Filter cần DI | `[ServiceFilter(typeof(F))]` + `AddScoped<F>()` hoặc `[TypeFilter(typeof(F))]` | [15](#15-filters) |
| "Filter" cho Minimal API | `.AddEndpointFilter(...)` | [15](#15-filters) |
| Cho frontend khác origin gọi API | `AddCors(...)` + `app.UseCors("Frontend")` trước auth | [18](#18-cors) |
| Liveness / readiness | `AddHealthChecks()` + `MapHealthChecks("/health")` | [19](#19-health-checks) |

---

## 1. Hosting và Kestrel

**Là gì** — App ASP.NET Core là một **console app** tự host web server **Kestrel** bên trong. Trước Kestrel có thể đặt reverse proxy (IIS, Nginx, YARP, load balancer) lo TLS, nén, cân bằng tải. **Generic Host** (`IHost`) lo DI, config, logging, vòng đời app; `WebApplication` là Generic Host + web.

**Sơ đồ**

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

**Cú pháp — đổi URL / cổng**

```powershell
dotnet run --urls "http://localhost:5000"           # tham số
$env:ASPNETCORE_URLS = "http://+:5000"               # biến môi trường (nhiều URL cách bằng ;)
$env:ASPNETCORE_HTTP_PORTS = "8080"                  # chỉ cổng, nghe mọi địa chỉ; ASPNETCORE_URLS (nếu có) thắng
```

```csharp
app.Run("http://localhost:3000");                    // hoặc app.Urls.Add(...)
```

**Lưu ý**
- `Properties/launchSettings.json` chỉ dùng khi `dotnet run` / IDE trên máy dev (lab: `http://localhost:5264`) — **không** đi theo khi deploy.
- Endpoint khai trong `appsettings.json` (`"Kestrel": { "Endpoints": … }`) thắng `--urls`.
- Kiểu cũ (`Startup.cs` với `ConfigureServices` / `Configure`) vẫn chạy, nhưng template từ .NET 6 dùng **minimal hosting** trong `Program.cs`.

## 2. Program.cs: hai giai đoạn

**Là gì** — `builder.Build()` chia file làm hai: trước đó đăng ký **service** (app cần gì), sau đó dựng **pipeline** và **endpoint** (mỗi request đi qua đâu). `Build()` tạo DI container rồi khóa danh sách service.

**Cú pháp**

```csharp
var builder = WebApplication.CreateBuilder(args);   // config, logging, Kestrel, DI mặc định
builder.Services.AddControllers();                  // Add...: đăng ký service — TRƯỚC Build()
builder.Services.AddOpenApi();

var app = builder.Build();                          // tạo DI container, khóa service

if (app.Environment.IsDevelopment())
    app.MapOpenApi();                               // GET /openapi/v1.json
app.UseHttpsRedirection();                          // Use...: middleware — thứ tự QUAN TRỌNG
app.MapControllers();                               // Map...: endpoint — thứ tự không quan trọng
app.Run();                                          // chặn tới khi app tắt; code sau chỉ chạy lúc shutdown
```

| Loại | Ví dụ | Thứ tự có quan trọng? |
|---|---|---|
| Service | `builder.Services.AddX()` | Gần như không — trùng kiểu thì cái **sau cùng** thắng; `TryAdd...` bỏ qua nếu đã có |
| Middleware | `app.UseX()`, `app.Use(...)` | **Có** — vào theo thứ tự viết, ra ngược lại |
| Endpoint | `app.MapGet(...)`, `app.MapControllers()` | Không — chọn theo route; trùng route → `AmbiguousMatchException` khi có request |

> Service và endpoint là **danh sách để tra cứu**, middleware là **dây chuyền chạy theo thứ tự**.

**`CreateBuilder(args)` làm sẵn gì**
- **Configuration**: `appsettings.json` → `appsettings.{Env}.json` → User Secrets (Dev) → biến môi trường → command line (mục 4).
- **Environment** từ `ASPNETCORE_ENVIRONMENT` (không có → `Production`).
- **Logging**: Console, Debug, EventSource, EventLog (chỉ Windows). **Kestrel**. **DI** với service mặc định của framework.
- Ở Development: bật `ValidateScopes` / `ValidateOnBuild` cho DI và **Developer Exception Page**.

**Cặp `Add` / `Use` / `Map`** — một tính năng thường có 2 nửa: `builder.Services.AddX()` (đồ nghề) + `app.UseX()` / `app.MapX()` (dùng đồ nghề).

| Thiếu nửa `Add` | Hậu quả (đã thử) |
|---|---|
| `MapOpenApi()` không có `AddOpenApi()` | App chạy, `/openapi/v1.json` trả **404** (im lặng) |
| `MapControllers()` không có `AddControllers()` | `InvalidOperationException: Unable to find the required services...` lúc khởi động |
| `UseExceptionHandler()` không có `AddProblemDetails()` / handler | Lỗi lúc khởi động |

**Lưu ý — file của template `webapi` (.NET 10)**

| File | Vai trò |
|---|---|
| `Program.cs` | Điểm khởi động (top-level statements) |
| `appsettings.json` / `appsettings.Development.json` | Cấu hình chung / ghi đè khi chạy Development |
| `Properties/launchSettings.json` | Profile chạy local (`http`, `https`), URL, `ASPNETCORE_ENVIRONMENT` — chỉ máy dev |
| `*.http` | Gửi request thử ngay trong IDE |
| `*.csproj` | SDK `Microsoft.NET.Sdk.Web` — kéo theo toàn bộ ASP.NET Core |

Template .NET 9+ không còn Swagger UI; tài liệu OpenAPI dạng JSON ở `/openapi/v1.json` (chỉ Development).

→ README [2.A](README.md#a-hai-giai-đoạn-của-programcs), [2.B](README.md#b-webapplicationcreatebuilderargs-âm-thầm-làm-gì), [2.C](README.md#c-ba-loại-lệnh-và-thứ-tự), [2.D](README.md#d-cặp-add--map--use), [2.E](README.md#e-các-file-của-template-webapi-net-10)

## 3. Middleware pipeline

**Là gì** — Middleware là một bước trong dây chuyền xử lý request: làm gì đó → gọi `next` → làm gì đó khi response quay về. Không gọi `next` = **short-circuit** (dừng ở đây, trả response luôn). Request đi vào theo thứ tự đăng ký, response đi ra theo thứ tự ngược lại.

**Sơ đồ**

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

**`WebApplication` tự thêm middleware** (tài liệu Microsoft):

| Tự thêm | Khi nào | Vị trí |
|---|---|---|
| `UseDeveloperExceptionPage` | Environment = Development | Đầu tiên |
| `UseRouting` | Có endpoint và bạn chưa tự gọi | Thứ hai |
| `UseAuthentication` / `UseAuthorization` | Đã `AddAuthentication` / `AddAuthorization` và bạn chưa tự gọi | Ngay sau `UseRouting` |
| `UseEndpoints` | Có endpoint | Cuối cùng |

→ `Map...` viết ở đâu cũng chạy **cuối**; middleware của bạn nằm giữa `UseRouting` và `UseEndpoints`.

**Ví dụ** (đo thật, README 3.B) — hai middleware inline `[A]`, `[B]`, gọi `/weatherforecast`:

```
[A] -> /weatherforecast
[B] ->
warn: ...HttpsRedirectionMiddleware[3] Failed to determine the https port for redirect.
[B] <-
[A] <-
```

| Thử | Kết quả |
|---|---|
| Chuyển `app.MapGet(...)` lên trước hai `app.Use` | Không đổi — endpoint luôn chạy cuối |
| Xóa `await next()` trong `[A]` | **200, body rỗng** — `[B]` và endpoint không chạy (short-circuit) |

Dòng `warn` vì profile `http` không có cổng HTTPS để chuyển hướng.

**Cú pháp — rẽ nhánh pipeline**

| Hàm | Ý nghĩa |
|---|---|
| `app.Use(...)` | Middleware có `next` |
| `app.Run(context => ...)` | Middleware **cuối** (terminal), không có `next` |
| `app.Map("/path", branch => ...)` | Rẽ nhánh pipeline theo path, không quay lại |
| `app.MapWhen(predicate, branch => ...)` | Rẽ nhánh theo điều kiện, không quay lại |
| `app.UseWhen(predicate, branch => ...)` | Rẽ nhánh theo điều kiện, rồi **nhập lại** pipeline chính |

**`HttpContext` hay dùng**

| Thuộc tính | Chứa |
|---|---|
| `Request` (`Path`, `Method`, `Query`, `Headers`, `Body`) | Dữ liệu request |
| `Response` (`StatusCode`, `Headers`, `Body`, `HasStarted`, `OnStarting`) | Dữ liệu response |
| `User` | `ClaimsPrincipal` sau authentication |
| `RequestServices` | DI scope của request |
| `RequestAborted` | `CancellationToken` hủy khi client ngắt |
| `Items` | Túi dữ liệu dùng chung trong một request |
| `TraceIdentifier` | Id của request (`traceId` trong ProblemDetails) |

**Lưu ý**
- Middleware cần biết endpoint đã chọn (CORS, auth, rate limiter) phải đứng **sau** routing — mặc định đã đúng.
- Header / status chỉ sửa được **trước** khi response bắt đầu gửi; sau đó → `Headers are read-only, response has already started`.
- Thứ tự chuẩn và bảng middleware có sẵn: [24](#24-middleware-có-sẵn-và-thứ-tự). Cách viết middleware: [20](#20-viết-middleware).

→ README [2.C](README.md#c-ba-loại-lệnh-và-thứ-tự), [3.B](README.md#b-thí-nghiệm-thứ-tự-middleware)

## 4. Configuration

**Là gì** — Mọi nguồn được làm phẳng thành **key → string**, cấp lồng nhau nối bằng `:`. Nguồn đọc **sau** ghi đè nguồn trước, **theo từng key** (không thay cả section). Key không phân biệt hoa thường.

**Sơ đồ**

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
| 4 | Biến môi trường | `Greeting__Message` (`__` thay `:` vì nhiều hệ điều hành không cho `:` trong tên biến) |
| 5 | Command line | `dotnet run -- --Greeting:Message=abc` (phần sau `--` mới là tham số của app) |

**Cú pháp — đọc từ `IConfiguration`**

| Cách | Key không tồn tại |
|---|---|
| `config["Greeting:Message"]` | `null` (luôn `string?`) |
| `config.GetValue<int>("Greeting:MaxItems")` | `default(T)` — `0`, **không lỗi** |
| `config.GetValue("Greeting:MaxItems", 10)` | `10` |
| `config.GetSection("Greeting").Get<GreetingOptions>()` | `null` nếu thiếu cả section |
| `config.GetConnectionString("Default")` | đọc `ConnectionStrings:Default` |

**Ví dụ** (đo thật, README 3.C) — `Greeting:Message` đặt ở cả 4 nguồn (`appsettings.json`, `appsettings.Development.json`, `environmentVariables` của profile, command line), `/config` trả:

| Key | Giá trị | Vì sao |
|---|---|---|
| `Message` | `"Từ command line"` | Nguồn cuối thắng |
| `MaxItems` | `5` | Chỉ có trong `appsettings.json`; nguồn sau không ghi đè key này |
| `MaxItems` sau khi sửa file lúc app đang chạy | Đổi theo | JSON nạp với `reloadOnChange: true` |

**Secret**

| Môi trường | Để secret ở đâu |
|---|---|
| Dev | User Secrets: `dotnet user-secrets init` (thêm `UserSecretsId` vào `.csproj`), lưu ở `%APPDATA%\Microsoft\UserSecrets\<id>\secrets.json` — ngoài repo |
| Server / container | Biến môi trường, Docker / K8s secret |
| Cloud | Azure Key Vault, AWS Secrets Manager... |

**Lưu ý**
- `dotnet run` lấy profile **đầu tiên** trong `launchSettings.json` → `environmentVariables` của profile cũng là nguồn 4. Visual Studio: tham số app đặt trong `"commandLineArgs"`.
- Thêm nguồn: `builder.Configuration.AddJsonFile("extra.json", optional: true)` — nguồn thêm sau ghi đè nguồn trước.
- Không bao giờ để mật khẩu / API key trong `appsettings.json` (lộ cả trong lịch sử Git).

→ README [2.F](README.md#f-configuration--key-value-từ-nhiều-nguồn-buổi-20), [3.C](README.md#c-đọc-config-từ-nhiều-nguồn-buổi-20)

## 5. Options pattern

**Là gì** — Gom một section config thành class có kiểu, inject `IOptions<T>` thay vì rải chuỗi key khắp code; validate được lúc khởi động.

**Cú pháp**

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

**Ba interface**

| Interface | Lifetime | Sửa file khi đang chạy | Đọc | Dùng khi |
|---|---|---|---|---|
| `IOptions<T>` | Singleton | Không — giữ giá trị cũ | `.Value` | Config không đổi (phổ biến nhất) |
| `IOptionsSnapshot<T>` | Scoped | Có — đọc lại mỗi request | `.Value` | Cần giá trị mới mỗi request; **không** inject vào Singleton |
| `IOptionsMonitor<T>` | Singleton | Có — luôn mới | `.CurrentValue`, `OnChange(...)` | Singleton / background service cần giá trị mới |

**Ví dụ** (đo thật, README 3.D) — endpoint `/options` in `MaxItems` từ cả ba, sửa file `5 → 7` khi app đang chạy:

| | `IOptions` | `IOptionsSnapshot` | `IOptionsMonitor` |
|---|---|---|---|
| Trước khi sửa | 5 | 5 | 5 |
| Sau khi sửa | **5** | 7 | 7 |

**Validation phức tạp** — implement `IValidateOptions<T>`, đăng ký `AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>()`:

```csharp
public class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
        => string.IsNullOrWhiteSpace(options.Issuer)
            ? ValidateOptionsResult.Fail("Issuer trống")
            : ValidateOptionsResult.Success;
}
```

**Lưu ý**
- Không có `ValidateOnStart()` → lỗi chỉ ném ra khi `.Value` được đọc lần đầu (lúc có request).
- `[Required]` trên `string`: thiếu key → `""` → **bị chặn** (`[Required]` coi `null`, `""`, chuỗi toàn khoảng trắng là sai). `[Required]` trên `int`: thiếu key → `0` → **không bị chặn** → dùng `[Range(1, ...)]` hoặc `int?` + `[Required]` (đã thử).
- **Named options**: `Configure<T>("name", section)` → `IOptionsSnapshot<T>.Get("name")` / `IOptionsMonitor<T>.Get("name")`; `IOptions<T>` không hỗ trợ tên.

→ README [2.G](README.md#g-options-pattern--đọc-config-thành-class-buổi-20), [3.D](README.md#d-options-pattern-buổi-20), [4.E](README.md#e-thiếu-hoặc-gõ-sai-key-config--app-vẫn-chạy-với-giá-trị-rỗng-buổi-20)

## 6. Environments

**Là gì** — Đọc từ `ASPNETCORE_ENVIRONMENT` (hoặc `DOTNET_ENVIRONMENT`, hoặc `--environment`), mặc định **`Production`**. Giá trị chuẩn: `Development`, `Staging`, `Production`.

**Cú pháp**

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

**Lưu ý** — Server không đặt biến môi trường → app chạy `Production`: `/openapi/v1.json` biến mất, `appsettings.Development.json` không được đọc. `dotnet run --no-launch-profile` để thử như Production trên máy dev.

→ README [4.D](README.md#d-dựa-vào-launchsettingsjson-khi-deploy)

## 7. Logging

**Là gì** — Inject `ILogger<T>` (category = tên đầy đủ của class). Dùng **message template** với placeholder, không nội suy chuỗi — để log có cấu trúc (xem Mục 16) và không tốn cấp phát khi level bị tắt.

**Cú pháp**

```csharp
public class OrderService(ILogger<OrderService> logger)
{
    public void Place(int orderId, decimal total)
    {
        logger.LogInformation("Order {OrderId} placed, total {Total}", orderId, total);   // đúng
        // logger.LogInformation($"Order {orderId} placed");                              // sai: mất cấu trúc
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

**Lưu ý**
- Category khớp **tiền tố dài nhất** thắng; log dưới mức tối thiểu bị bỏ.
- Provider mặc định: Console, Debug, EventSource, EventLog (chỉ Windows). Đổi: `builder.Logging.ClearProviders()`, `builder.Logging.AddJsonConsole()`.
- Log sẵn của framework cho request / response: `AddHttpLogging()` + `app.UseHttpLogging()`.

## 8. Controller và ApiController

**Là gì** — Controller = class kế thừa `ControllerBase` (không View), mỗi action public là một endpoint. Cần hai nửa: `builder.Services.AddControllers()` + `app.MapControllers()`. Controller được **tạo mới mỗi request**.

**Cú pháp**

```csharp
[ApiController]
[Route("api/[controller]")]                      // [controller] = tên class bỏ "Controller" → api/Todos
public class TodosController(ITodoService service) : ControllerBase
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
```

**`[ApiController]` bật** (đã thử khi bỏ attribute):

| Hành vi | Có | Không có |
|---|---|---|
| Tham số class | Lấy từ **JSON body** | Lấy từ query/form → body bị bỏ qua, object rỗng |
| Dữ liệu sai | **400** tự động, action không chạy | Action chạy, phải tự check `ModelState.IsValid` |
| Routing | Bắt buộc attribute routing | Có thể conventional |
| Lỗi 4xx (`NotFound()`...) | Body **ProblemDetails** (`type`, `title`, `status`, `traceId`) | Body rỗng |

**Ví dụ** — bỏ `[ApiController]` rồi POST `{ "title": "abc" }` → item tạo ra có `title` **rỗng**, trả 200; thêm `[FromBody]` thì nhận body nhưng vẫn phải tự kiểm `ModelState`.

**Lưu ý**
- Không giữ dữ liệu trong field controller; dữ liệu dùng chung nằm trong service (Singleton cho lab in-memory, DB cho thật) **inject qua constructor** — không tự `new` (biến thể đã gặp: `AddSingleton<TodoStore>()` nhưng constructor viết `_store = new TodoStore();` → POST xong GET ra `[]`).
- Singleton bị nhiều request dùng song song → cấu trúc lưu phải thread-safe (`ConcurrentDictionary`, `Interlocked.Increment`, `TryUpdate`) — xem [26](#26-bẫy-hay-gặp).
- Đặt một lần cho cả assembly: `[assembly: ApiController]`.

→ README [2.H](README.md#h-controller-based-api-buổi-21), [4.I](README.md#i-lưu-dữ-liệu-trong-field-của-controller-buổi-21), [4.K](README.md#k-quên-apicontroller-buổi-21)

## 9. Minimal API

**Là gì** — Khai báo endpoint bằng lambda / method trong `Map...`, không cần controller; nhóm bằng `MapGroup`. Nhẹ, khởi động nhanh, hỗ trợ Native AOT. **Không tự validate** trừ khi bật `AddValidation()` (.NET 10).

**Cú pháp**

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

Gom endpoint vào extension cho `Program.cs` gọn (lab: `Endpoints/TodoEndpoints.cs`, `/api/minimal/todos`):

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

**Lưu ý**
- Trả nhiều loại kết quả → khai kiểu `Results<Ok<T>, NotFound>`: compiler chặn trả kiểu ngoài danh sách, OpenAPI liệt kê đủ status.
- Áp chung cho cả nhóm: `group.RequireAuthorization()`, `group.AddEndpointFilter<T>()`, `group.WithTags(...)`.
- So sánh với Controller: [23](#23-controller-hay-minimal-api).

→ README [2.O](README.md#o-minimal-api-vs-controller-buổi-22)

## 10. Routing

**Là gì** — Endpoint routing: `UseRouting` so URL với danh sách endpoint, chọn một endpoint; `UseEndpoints` chạy endpoint đó. Khớp URL **không phân biệt hoa thường** (`/API/TODOS/1` vẫn khớp).

**Cú pháp — attribute routing (controller)**

| Viết | Ý nghĩa |
|---|---|
| `[Route("api/[controller]")]` trên class | Tiền tố chung |
| `[HttpGet]` | `GET api/todos` |
| `[HttpGet("{id}")]` | `GET api/todos/5`; `/abc` → **400** (route khớp, convert lỗi) |
| `[HttpGet("{id:int}")]` | Chỉ khớp số nguyên; `/abc` → **404** |
| `[HttpGet("search")]` + `string q` | `GET api/todos/search?q=abc` |
| `[HttpGet("~/health-check")]` | `~/` bỏ qua tiền tố của controller |
| `[HttpGet("{id:int}", Name = "GetTodo")]` | Đặt tên route → `CreatedAtRoute("GetTodo", ...)` |

**Route template**

| Template | Khớp | Ghi chú |
|---|---|---|
| `{id}` | `/5`, `/abc` | Bắt buộc |
| `{slug?}` | `/`, `/abc` | Tùy chọn → tham số `string?` |
| `{page:int=1}` | `/`, `/3` | Giá trị mặc định |
| `{*path}` | `/a/b/c.txt` | Catch-all — lấy cả phần còn lại |
| `{id:int:min(1)}` | `/5` (không `/0`) | Ghép nhiều constraint |

**Route constraint**

| Constraint | Ví dụ | Khớp |
|---|---|---|
| `int`, `long`, `decimal`, `double`, `bool` | `{id:int}` | Kiểu số / bool |
| `guid` | `{id:guid}` | GUID |
| `datetime` | `{date:datetime}` | Ngày giờ |
| `alpha` | `{name:alpha}` | Chỉ chữ cái a-z |
| `min(n)`, `max(n)`, `range(a,b)` | `{age:range(18,120)}` | Khoảng giá trị số |
| `minlength(n)`, `maxlength(n)`, `length(a,b)` | `{slug:length(3,50)}` | Độ dài chuỗi |
| `regex(...)` | `{code:regex(^\\d{{3}}$)}` | Biểu thức chính quy |

**Ví dụ** (đo thật, README 3.E) — `GET /api/todos/abc`: có `:int` → **404** body rỗng; bỏ `:int` → **400** `"The value 'abc' is not valid."`.

**Lưu ý** — Constraint dùng để **chọn route**, không phải để validate input — sai constraint → 404, không phải 400. Validate bằng DataAnnotations ([12](#12-validation)).

→ README [2.I](README.md#i-attribute-routing-buổi-21)

## 11. Model binding

**Là gì** — Framework lấy dữ liệu từ request (route, query, body, header, form) và DI, chuyển thành tham số có kiểu của action / handler.

| Nguồn | Attribute | Tự suy khi (`[ApiController]` / Minimal API) |
|---|---|---|
| Route | `[FromRoute]` | Tên tham số có trong route template |
| Query | `[FromQuery]` | Kiểu đơn giản không có trong route |
| Body (JSON) | `[FromBody]` | Kiểu class — **một** body / action |
| Header | `[FromHeader(Name = "X-Tenant")]` | Không bao giờ — phải ghi rõ |
| Form | `[FromForm]`, `IFormFile` | `IFormFile` tự suy |
| DI | `[FromServices]` | Service đã đăng ký (tự suy) |
| Keyed DI | `[FromKeyedServices("sms")]` | Phải ghi rõ |

Kiểu đặc biệt bind tự động: `HttpContext`, `HttpRequest`, `HttpResponse`, `CancellationToken` (= `RequestAborted`), `ClaimsPrincipal`.

**Minimal API — thứ tự suy nguồn** (tài liệu Microsoft): attribute `From*` ghi rõ → kiểu đặc biệt → có `BindAsync` → `string` / có `TryParse` (tên trong route → route, không thì query) → service trong DI → **body**.

**Cú pháp**

```csharp
[HttpGet("{id:int}")]
public ActionResult<TodoDto> Get(
    int id,                                          // route
    [FromQuery] string? q,                           // ?q=...
    [FromHeader(Name = "X-Tenant")] string? tenant,  // header
    CancellationToken ct)                            // hủy khi client ngắt
```

```csharp
// Minimal API: gom nhiều tham số vào một record
public record Paging(int Page = 1, int PageSize = 20);
app.MapGet("/products", ([AsParameters] Paging p) => p);   // GET /products?page=3 → {"page":3,"pageSize":20}
```

**Lưu ý** — Chỉ **một** tham số đọc từ body mỗi action (body là stream, đọc một lần).

→ README [2.J](README.md#j-model-binding--lấy-dữ-liệu-từ-đâu-buổi-21)

## 12. Validation

**Là gì** — Đặt attribute DataAnnotations lên model; framework kiểm sau model binding. Controller có `[ApiController]` tự trả 400; Minimal API .NET 10 phải bật `AddValidation()`.

**Cú pháp**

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
| `[Required]` | Khác null; chuỗi khác rỗng / khoảng trắng |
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

Lab (đo thật): POST `{ "isDone": true }` vào controller → 400 `"errors": { "Title": ["The Title field is required."] }`, action không chạy. POST `{}` vào `/api/minimal/todos` không có `AddValidation()` → **201** với `title` rỗng; có → **400**.

| | Controller | Minimal API (.NET 10) |
|---|---|---|
| Bật validate | `[ApiController]` | `builder.Services.AddValidation()` |
| Kết quả sai | 400 `ValidationProblemDetails` | 400 `ValidationProblemDetails` |
| Tự kiểm tra | `ModelState.IsValid` | Endpoint filter / FluentValidation |

**Lưu ý**
- `[Required]` trên `int` **không** bắt được thiếu field (thiếu → `0`, vẫn hợp lệ) → dùng `int?` + `[Required]` hoặc `[Range(1, ...)]`.
- Controller + `<Nullable>enable</Nullable>`: property `string` không nullable được coi như `[Required]`.
- Quy tắc phức tạp / cần DI: thư viện **FluentValidation** (`AbstractValidator<T>`).

→ README [3.E](README.md#e-crud-api-bằng-controller-buổi-21), [4.O](README.md#o-minimal-api-không-tự-validate-buổi-22)

## 13. Kết quả trả về

**Là gì** — Status code là hợp đồng với client: 201 nói "đã tạo, địa chỉ ở `Location`", 204 "xong, không có body", 404 "không có". Đừng trả 200 cho mọi thứ.

**Cú pháp — helper của `ControllerBase`**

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

| Kiểu khai báo action | Ghi chú |
|---|---|
| `ActionResult<T>` | Trả được `T` lẫn `NotFound()`; OpenAPI biết kiểu — **nên dùng** |
| `IActionResult` | Mất thông tin kiểu; dùng khi không có body (`NoContent`) |
| `T` | Luôn 200, không trả được 404 |

Khai báo status cho OpenAPI: `[ProducesResponseType<TodoDto>(StatusCodes.Status200OK)]`, `[ProducesResponseType(StatusCodes.Status404NotFound)]`.

**`TypedResults` vs `Results` (Minimal API)**

| | `Results.Ok(x)` | `TypedResults.Ok(x)` |
|---|---|---|
| Kiểu trả về | `IResult` | `Ok<T>` cụ thể |
| OpenAPI tự biết status / kiểu | Không | Có |
| Unit test kiểm tra kiểu | Khó | Dễ (`Assert.IsType<Ok<TodoDto>>`) |

**Ví dụ — CRUD của lab**

| Method | Route | Kết quả |
|---|---|---|
| GET | `/api/todos` | 200 + danh sách |
| GET | `/api/todos/{id:int}` | 200 + item · 404 |
| POST | `/api/todos` | 201 + `Location: .../api/Todos/1` · 400 thiếu `title` |
| PUT | `/api/todos/{id:int}` | 204 · 404 |
| DELETE | `/api/todos/{id:int}` | 204 · 404 |

→ README [2.K](README.md#k-kiểu-trả-về-và-status-code-buổi-21), [4.L](README.md#l-trả-sai-status-code-buổi-21)

## 14. Xử lý lỗi và ProblemDetails

**Là gì** — **ProblemDetails** (RFC 9457) là định dạng lỗi chuẩn `application/problem+json`: `type`, `title`, `status`, `detail`, `instance` + mở rộng (`traceId`, `errors`). `UseExceptionHandler` đặt đầu pipeline bắt exception của mọi thứ phía sau; `IExceptionHandler` (.NET 8+) là chỗ viết logic map exception → response.

**Cú pháp**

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

**Sơ đồ**

```mermaid
flowchart LR
    A["Endpoint ném exception"] --> B["UseExceptionHandler"]
    B --> C{"IExceptionHandler nào trả true?"}
    C -->|"có"| D["Response do handler ghi"]
    C -->|"không"| E["ProblemDetails 500 mặc định"]
```

**Lưu ý**
- Nhiều `IExceptionHandler` chạy theo thứ tự đăng ký tới khi một cái trả `true`.
- Production không trả stack trace cho client — chỉ log phía server.
- Middleware tự log mà bắt exception thì `catch` → log `-> 500` → `throw;` để `UseExceptionHandler` vẫn xử lý (bẫy 4.P).
- Exception filter (mục 15) chỉ bắt lỗi trong MVC; lỗi toàn cục dùng `UseExceptionHandler`.

## 15. Filters

**Là gì** — Filter là "middleware riêng của MVC": chỉ chạy cho request vào **controller**, sau khi đã chọn action — thấy được action, tham số đã bind, `ModelState`, kết quả. Minimal API có **endpoint filter** riêng.

**Sơ đồ**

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

**Năm loại filter**

| Loại | Interface (sync / async) | Chạy | Dùng cho |
|---|---|---|---|
| Authorization | `IAuthorizationFilter` / `IAsyncAuthorizationFilter` | Đầu tiên | Kiểm tra quyền; gán `context.Result` để chặn |
| Resource | `IResourceFilter` / `IAsyncResourceFilter` | Trước **model binding**, sau cùng khi ra | Cache, short-circuit sớm |
| Action | `IActionFilter` / `IAsyncActionFilter` | Quanh action, thấy `ActionArguments` | Log tham số, validate thêm |
| Exception | `IExceptionFilter` / `IAsyncExceptionFilter` | Khi action / filter ném exception | Đổi exception thành response |
| Result | `IResultFilter` / `IAsyncResultFilter` | Quanh việc ghi kết quả — chỉ khi action / action filter tạo ra result | Thêm header, bọc response |

Base class tiện: `ActionFilterAttribute` (gộp action + result, dùng như attribute).

**Gắn filter**

| Phạm vi | Viết |
|---|---|
| Action / Controller | `[LogActionArguments]` trên method / class |
| Global | `AddControllers(o => o.Filters.Add<TimingFilter>())` |
| Filter cần DI, đăng ký trong DI | `[ServiceFilter(typeof(TimingFilter))]` + `AddScoped<TimingFilter>()` |
| Filter cần DI, không đăng ký | `[TypeFilter(typeof(ApiKeyAuthFilter))]` |

**Endpoint filter (Minimal API)**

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

**Lưu ý**
- Thứ tự cùng loại: **Global → Controller → Action** khi vào, ngược lại khi ra; đổi bằng `Order`.
- `[ApiController]` thêm `ModelStateInvalidFilter` chạy **đầu tiên** trong action filter → dữ liệu sai thì action filter của bạn **không chạy** (đã thử).
- Attribute không nhận constructor injection → dùng `ServiceFilter` / `TypeFilter` / `RequestServices`.
- Code filter mẫu: [21](#21-viết-filter).

→ README [2.M](README.md#m-filters-và-attributes-buổi-22)

## 16. Middleware hay filter

**Là gì** — Việc liên quan **HTTP nói chung** → middleware; việc cần biết **action / tham số / ModelState** → filter.

| | Middleware | Filter |
|---|---|---|
| Chạy cho | **Mọi** request (controller, Minimal API, file tĩnh, 404) | Chỉ request vào controller |
| Thấy được | `HttpContext` (URL, header, body thô, status) | Thêm: action, `ActionArguments`, `ModelState`, kết quả |
| Phạm vi | Toàn app, theo thứ tự `Program.cs` | Global / controller / action |
| Exception | `UseExceptionHandler` bắt mọi thứ phía sau | Exception filter chỉ bắt lỗi trong MVC (không bắt lỗi middleware) |
| Ví dụ | Log request, exception toàn cục, CORS, auth | Log tham số, quyền theo action, đổi kết quả |

**Sơ đồ** (đo thật: POST hợp lệ vào `/api/todos`) — filter nằm **bên trong** middleware:

```mermaid
sequenceDiagram
    participant MW as Middleware
    participant F as Action filter
    participant A as Action
    MW->>F: phần trước next
    F->>A: OnActionExecuting
    A-->>F: OnActionExecuted
    F-->>MW: phần sau next (log 201)
```

**Ví dụ** (đo thật, README 3.F)
- POST `{}` vào `/api/todos`: filter **không** in gì (400 từ `ModelStateInvalidFilter`), middleware vẫn log `-> 400`.
- Gọi `/api/minimal/todos`: filter `LogActionArguments` **không** chạy, middleware **có** chạy.

→ README [2.N](README.md#n-middleware-hay-filter-buổi-22)

## 17. Static files

**Là gì** — File trong `wwwroot/` được phục vụ trực tiếp, không qua controller.

**Cú pháp**

```csharp
app.UseDefaultFiles();     // "/" → index.html (phải đứng TRƯỚC UseStaticFiles)
app.UseStaticFiles();      // wwwroot/css/site.css → GET /css/site.css
// .NET 9+: app.MapStaticAssets(); — nén + fingerprint lúc build
```

**Lưu ý** — File tĩnh qua `UseStaticFiles` mặc định **không** qua authorization (đứng trước `UseAuthorization`) — không để file nhạy cảm trong `wwwroot`.

## 18. CORS

**Là gì** — Trình duyệt chặn JS gọi API khác **origin** (scheme + host + port). CORS là header server trả về để cho phép. Request "không đơn giản" (PUT, DELETE, header tùy ý, `Content-Type: application/json`) → trình duyệt gửi **preflight** `OPTIONS` trước.

**Sơ đồ**

```mermaid
sequenceDiagram
    participant B as Browser - port 3000
    participant S as API - port 5000
    B->>S: OPTIONS /api/todos - Origin, Access-Control-Request-Method
    S-->>B: 204 + Access-Control-Allow-Origin, Allow-Methods
    B->>S: PUT /api/todos/1
    S-->>B: 200 + Access-Control-Allow-Origin
```

**Cú pháp**

```csharp
builder.Services.AddCors(o => o.AddPolicy("Frontend", p => p
    .WithOrigins("http://localhost:3000")
    .AllowAnyHeader()
    .AllowAnyMethod()));

app.UseCors("Frontend");                     // sau routing, TRƯỚC auth
// hoặc theo endpoint: app.MapGet(...).RequireCors("Frontend"); controller: [EnableCors("Frontend")]
```

**Lưu ý**
- `AllowAnyOrigin()` + `AllowCredentials()` **không được phép** (spec cấm, `Build()` policy ném exception) → liệt kê origin cụ thể.
- CORS chỉ là luật của **trình duyệt** — Postman / server-to-server không bị chặn; không phải cơ chế bảo mật, không thay auth.

## 19. Health checks

**Là gì** — Endpoint để load balancer / Kubernetes biết app còn sống và sẵn sàng.

**Cú pháp**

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

**Lưu ý** — EF Core có sẵn: package `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore` → `.AddDbContextCheck<AppDbContext>()`. Liveness mà kiểm DB → DB chết làm app restart liên tục vô ích.

---

## 20. Viết middleware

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

**Convention-based class** (lab: `Middlewares/RequestLoggingMiddleware.cs`, log `HTTP POST /api/todos -> 201 in 12 ms`)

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

**Lưu ý**
- Status code / thời gian xử lý đọc **sau** `await next(context)`; đọc trước luôn ra 200.
- Nhận Scoped qua constructor (đã thử): Development báo `Cannot resolve scoped service ... from root provider`; **Production không báo gì**, một instance bị mọi request dùng chung (captive dependency).
- Log status trong `finally` khi có exception → log `-> 200` trong khi client nhận 500 (đã thử) → tách `catch` như mẫu trên.
- Dùng `->` thay `→` trong log: console Windows có thể hiện thành `â†’`.
- Framework có sẵn: `UseHttpLogging()`, `UseExceptionHandler()` — tự viết để hiểu cơ chế.

→ README [2.L](README.md#l-tự-viết-middleware-buổi-22), [4.M](README.md#m-nhận-service-scoped-qua-constructor-của-middleware-buổi-22), [4.N](README.md#n-đọc-status-code-trước-khi-gọi-next-buổi-22), [4.P](README.md#p-log-status-code-trong-finally-khi-có-exception-buổi-22-gặp-khi-làm-bài)

## 21. Viết filter

**Action filter (attribute)** — lab: `Filters/LogActionArgumentsAttribute.cs`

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

**Async action filter** (cần DI → `ServiceFilter` / `TypeFilter` / đăng ký global)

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

**Lưu ý** — Async filter: gọi `await next()` **đúng một lần**; không gọi = short-circuit. Không implement cả bản sync lẫn async trong một class (framework chỉ gọi bản async).

## 22. Lab Todo API: kết quả đo

Tóm tắt số đo của README mục 3 (lab chạy `http://localhost:5264`).

| Thí nghiệm | Kết quả | Mục |
|---|---|---|
| 2 middleware `[A]`, `[B]` | Vào A → B → endpoint, ra B → A | [3](#3-middleware-pipeline) |
| Bỏ `await next()` ở `[A]` | 200, body rỗng | [3](#3-middleware-pipeline) |
| `Greeting:Message` ở 4 nguồn | `"Từ command line"`; `MaxItems = 5` từ `appsettings.json` | [4](#4-configuration) |
| Sửa `MaxItems` 5 → 7 lúc chạy | `IOptions` 5, `IOptionsSnapshot` 7, `IOptionsMonitor` 7 | [5](#5-options-pattern) |
| Field `List<TodoItem>` trong controller | POST rồi GET → `[]` | [8](#8-controller-và-apicontroller) |
| `GET /api/todos/abc` | `{id:int}` → 404 · `{id}` → 400 `"The value 'abc' is not valid."` | [10](#10-routing) |
| POST thiếu `title` (controller) | 400, action không chạy | [12](#12-validation) |
| Bỏ `[ApiController]`, POST `{ "title": "abc" }` | 200, `title` rỗng | [8](#8-controller-và-apicontroller) |
| POST hợp lệ: thứ tự log | Middleware trước → filter `OnActionExecuting` → action → `OnActionExecuted` → middleware sau (201) | [16](#16-middleware-hay-filter) |
| POST `{}` (controller) | Filter không in gì, middleware log `-> 400` | [16](#16-middleware-hay-filter) |
| POST `{}` (Minimal API) | Không `AddValidation()` → 201 · có → 400 | [12](#12-validation) |
| Gọi `/api/minimal/todos` | Filter không chạy, middleware có chạy | [16](#16-middleware-hay-filter) |
| `MapOpenApi()` thiếu `AddOpenApi()` | `/openapi/v1.json` → 404 | [2](#2-programcs-hai-giai-đoạn) |
| Scoped qua constructor middleware | Dev lỗi, Prod im lặng dùng chung | [20](#20-viết-middleware) |
| Exception + log trong `finally` | Log 200, client nhận 500 | [20](#20-viết-middleware) |

`TodoStore` an toàn khi nhiều request: `ConcurrentDictionary<int, TodoItem>`, `Interlocked.Increment(ref _nextId)`, `TryUpdate(id, item, existing)`; controller dùng luôn `bool` của `Update` / `Delete` để chọn 204 / 404 thay vì `GetById` rồi mới ghi.

Test: [postman/AspNetCoreBasics.postman_collection.json](postman/AspNetCoreBasics.postman_collection.json) (Collection Runner) hoặc `AspNetCoreBasics.http`.

→ README [3.E](README.md#e-crud-api-bằng-controller-buổi-21), [3.F](README.md#f-middleware-filter-và-minimal-api-buổi-22)

---

## 23. Controller hay Minimal API

| | Controller | Minimal API |
|---|---|---|
| Khai báo | Class + attribute | Lambda / method trong `Map...` |
| Nhóm | Controller class | `MapGroup("/prefix")` |
| Binding | Model binding + suy luận `[ApiController]` | Tự suy: route / query (kiểu đơn giản) → DI → body (class) |
| Validate `[Required]` | Tự động | .NET 10: `builder.Services.AddValidation()` |
| "Filter" | Authorization / resource / action / exception / result | Endpoint filter `.AddEndpointFilter(...)` |
| Kết quả | `Ok()`, `CreatedAtAction()` | `TypedResults.Ok()`, `TypedResults.Created()` |
| Native AOT | Không | Có |
| Hợp với | API lớn, team quen MVC, nhiều filter | Microservice nhỏ, khởi động nhanh, AOT |

Một app dùng được cả hai cùng lúc (lab: `/api/todos` và `/api/minimal/todos` dùng chung `TodoStore`).

→ README [2.O](README.md#o-minimal-api-vs-controller-buổi-22)

## 24. Middleware có sẵn và thứ tự

**Thứ tự chuẩn** (tài liệu Microsoft, rút gọn)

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

| Đăng ký | Việc |
|---|---|
| `UseExceptionHandler()` | Bắt exception → trả ProblemDetails / trang lỗi |
| `UseStatusCodePages()` | Response 4xx/5xx rỗng → thêm body (ProblemDetails nếu có `AddProblemDetails`) |
| `UseHsts()` / `UseHttpsRedirection()` | Bắt buộc HTTPS |
| `UseStaticFiles()` | Trả file trong `wwwroot` |
| `UseRouting()` | Chọn endpoint (tự thêm) |
| `UseCors(...)` | Thêm header CORS |
| `UseAuthentication()` / `UseAuthorization()` | Xác thực / phân quyền |
| `UseRateLimiter()` (+ `AddRateLimiter`) | Giới hạn số request |
| `UseResponseCompression()` | Nén gzip / brotli |
| `UseOutputCache()` (+ `AddOutputCache`) | Cache response phía server |
| `UseHttpLogging()` (+ `AddHttpLogging`) | Log request/response |

## 25. Lệnh hay dùng

```powershell
dotnet new webapi -o src/08_AspNetCore_Basics -n AspNetCoreBasics      # template có OpenAPI
dotnet new webapi --use-controllers -o MyApi                           # template dùng Controller
dotnet sln learning-notes.slnx add src/08_AspNetCore_Basics/AspNetCoreBasics.csproj
dotnet run --project src/08_AspNetCore_Basics -- --Greeting:Message="Từ command line"
dotnet run --no-launch-profile                                         # bỏ qua launchSettings.json
dotnet run --urls "http://localhost:5000"
dotnet watch                                                           # hot reload
dotnet user-secrets init
dotnet user-secrets set "Jwt:Key" "dev-only-value"
dotnet user-secrets list
```

```http
### Gửi thử trong file .http (VS / VS Code / Rider)
POST http://localhost:5264/api/todos
Content-Type: application/json

{ "title": "Học ASP.NET Core" }
```

| URL (lab, Development) | Trả |
|---|---|
| `GET /weatherforecast` | Mảng JSON 5 phần tử |
| `GET /openapi/v1.json` | Tài liệu OpenAPI (không có Swagger UI từ .NET 9) |
| `GET /config`, `GET /options` | Giá trị config / Options |
| `/api/todos`, `/api/minimal/todos` | CRUD Todo (Controller / Minimal API) |

## 26. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| `InvalidOperationException` (collection read-only) | `Add...` sau `Build()` | Mọi `Add...` trước `Build()` | [4.A](README.md#a-đăng-ký-service-sau-builderbuild) |
| Token hợp lệ vẫn bị từ chối | `UseAuthorization` trước `UseAuthentication` | Theo thứ tự chuẩn | [4.B](README.md#b-sai-thứ-tự-middleware) |
| Response rỗng / `Headers are read-only` | Quên `await next()` / sửa header sau khi đã gửi | Làm trước `next()` hoặc `Response.OnStarting(...)` | [4.C](README.md#c-quên-await-next-hoặc-ghi-response-sau-khi-đã-gửi) |
| Server mất `/openapi`, không đọc `appsettings.Development.json` | Dựa vào `launchSettings.json` khi deploy → chạy `Production` | Biến môi trường của nơi deploy | [4.D](README.md#d-dựa-vào-launchsettingsjson-khi-deploy) |
| Giá trị `0` / `null` im lặng | Gõ sai key config | Options + `ValidateOnStart()`; `int` dùng `[Range(1, ...)]` / `int?` | [4.E](README.md#e-thiếu-hoặc-gõ-sai-key-config--app-vẫn-chạy-với-giá-trị-rỗng-buổi-20) |
| Biến môi trường không có tác dụng | Tên biến dùng `:` | `Greeting__Message` | [4.F](README.md#f-biến-môi-trường-viết--thay-vì-__-buổi-20) |
| Secret lộ trong Git | Để trong `appsettings.json` | User Secrets / biến môi trường / Key Vault | [4.G](README.md#g-commit-secret-vào-appsettingsjson-buổi-20) |
| Sửa config không thấy giá trị mới | `IOptions<T>` | `IOptionsSnapshot<T>` / `IOptionsMonitor<T>` | [4.H](README.md#h-dùng-ioptionst-nhưng-mong-đợi-nhận-giá-trị-mới-buổi-20) |
| Lỗi scope / giá trị cũ trong Singleton | `IOptionsSnapshot<T>` inject vào Singleton (captive) | `IOptionsMonitor<T>` | — |
| POST xong GET ra `[]` | Dữ liệu trong field controller / tự `new` store | Service Singleton inject qua constructor | [4.I](README.md#i-lưu-dữ-liệu-trong-field-của-controller-buổi-21) |
| Mất dữ liệu, trùng Id khi nhiều request | `List<T>` / `_nextId++` trong Singleton; kiểm tra rồi ghi 2 bước | `ConcurrentDictionary`, `Interlocked.Increment`, `TryUpdate` | [4.J](README.md#j-listt-trong-service-singleton-khi-nhiều-request-cùng-lúc-buổi-21) |
| Body bị bỏ qua, dữ liệu sai vẫn vào action | Quên `[ApiController]` | Luôn gắn (hoặc `[assembly: ApiController]`) | [4.K](README.md#k-quên-apicontroller-buổi-21) |
| Client phải đoán kết quả | Trả 200 cho mọi thứ | 201 + `Location` / 204 / 404 / 409 | [4.L](README.md#l-trả-sai-status-code-buổi-21) |
| Dev: `Cannot resolve scoped service`; Prod: dùng chung `DbContext` | Scoped qua constructor middleware | Tham số `InvokeAsync` hoặc `IMiddleware` | [4.M](README.md#m-nhận-service-scoped-qua-constructor-của-middleware-buổi-22) |
| Log status luôn 200 | Đọc status trước `next` | Đọc sau `await next(context)` | [4.N](README.md#n-đọc-status-code-trước-khi-gọi-next-buổi-22) |
| Minimal API POST `{}` vẫn 201 | Minimal API không tự validate | `builder.Services.AddValidation()` (.NET 10) | [4.O](README.md#o-minimal-api-không-tự-validate-buổi-22) |
| Log 200, client nhận 500 | Log status trong `finally` khi có exception | `catch` log `-> 500` rồi `throw;` | [4.P](README.md#p-log-status-code-trong-finally-khi-có-exception-buổi-22-gặp-khi-làm-bài) |
| 404 khó hiểu khi input sai | Dùng route constraint để validate | Constraint để chọn route; validate bằng DataAnnotations (400) | — |
| Preflight bị chặn, thiếu header CORS | `UseCors` sau `UseAuthorization` / sau endpoint | Đặt trước auth | — |
| Exception lúc dựng policy / trình duyệt từ chối | `AllowAnyOrigin()` + `AllowCredentials()` | `WithOrigins(...)` cụ thể | — |
| Lỗi middleware / Minimal API không được bắt | Dùng exception filter để bắt mọi lỗi | `UseExceptionHandler` + `IExceptionHandler` | — |
| Log mất cấu trúc, tốn cấp phát | Nội suy chuỗi `$"Order {id}"` | Message template `"Order {OrderId}", id` | — |
| Lỗi lúc gọi action (không phải lúc khởi động) | `ServiceFilter` mà quên đăng ký filter | `AddScoped<TFilter>()` hoặc `TypeFilter` | — |

## 27. Câu hỏi phỏng vấn

1. **Kestrel là gì? Vì sao vẫn đặt reverse proxy phía trước?** Web server có sẵn chạy trong process app. Reverse proxy (IIS, Nginx, LB) lo TLS, cân bằng tải, nhiều app chung cổng; IIS mặc định host in-process. → [1](#1-hosting-và-kestrel)
2. **`Program.cs` có mấy giai đoạn? Vì sao `Add...` trước, `Use` / `Map` sau `Build()`?** `Build()` tạo DI container và khóa danh sách service; pipeline / endpoint chỉ có trên `app` do `Build()` tạo ra. → [2](#2-programcs-hai-giai-đoạn)
3. **Middleware là gì? Thứ tự có quan trọng không?** Một bước: làm việc → `await next` → làm tiếp khi response quay về; không gọi `next` là short-circuit. Thứ tự rất quan trọng: vào theo thứ tự đăng ký, ra ngược lại; `UseExceptionHandler` đầu, Authentication trước Authorization. → [3](#3-middleware-pipeline), [24](#24-middleware-có-sẵn-và-thứ-tự)
4. **`app.Use`, `app.Run`, `app.Map`, `UseWhen` khác gì?** `Use` có `next`; `Run` là middleware cuối; `Map` / `MapWhen` rẽ nhánh không quay lại; `UseWhen` rẽ nhánh rồi nhập lại. → [3](#3-middleware-pipeline)
5. **Vì sao `MapGet` đặt ở đâu cũng được?** `WebApplication` tự thêm `UseRouting` ở đầu và `UseEndpoints` ở cuối; `Map...` chỉ đăng ký endpoint. → [3](#3-middleware-pipeline)
6. **Viết custom middleware thế nào? Inject `DbContext` vào middleware ra sao?** Class có `RequestDelegate next` + `InvokeAsync`, `UseMiddleware<T>()`. Tạo một lần như Singleton → Scoped nhận ở tham số `InvokeAsync`; cần lifetime Scoped cho cả middleware thì `IMiddleware` + đăng ký DI. → [20](#20-viết-middleware)
7. **Configuration đọc từ đâu, nguồn nào thắng?** `appsettings.json` → `appsettings.{Env}.json` → User Secrets (Dev) → biến môi trường → command line; nguồn sau thắng theo từng key; biến môi trường dùng `__`. → [4](#4-configuration)
8. **`IOptions`, `IOptionsSnapshot`, `IOptionsMonitor` khác nhau thế nào?** Singleton giữ giá trị đầu; Scoped đọc lại mỗi request (không vào Singleton); Singleton luôn mới với `CurrentValue` / `OnChange`. → [5](#5-options-pattern)
9. **Làm sao app báo lỗi ngay khi config sai?** `AddOptions<T>().BindConfiguration(...).ValidateDataAnnotations().ValidateOnStart()`; `[Required]` trên `int` không bắt được thiếu key. → [5](#5-options-pattern)
10. **Secret để ở đâu? Environment mặc định là gì?** Dev: User Secrets; server: biến môi trường / K8s secret; cloud: Key Vault. Không có `ASPNETCORE_ENVIRONMENT` → `Production`; `launchSettings.json` không đi theo khi deploy. → [4](#4-configuration), [6](#6-environments)
11. **`[ApiController]` làm gì?** Class lấy từ body, dữ liệu sai tự 400 `ValidationProblemDetails`, bắt buộc attribute routing, lỗi 4xx dạng ProblemDetails. → [8](#8-controller-và-apicontroller)
12. **Vì sao không lưu dữ liệu trong field controller? Lưu trong Singleton cần chú ý gì?** Controller tạo mới mỗi request. Singleton bị nhiều thread dùng → cấu trúc thread-safe, tránh "kiểm tra rồi ghi" hai bước. → [8](#8-controller-và-apicontroller)
13. **Controller và Minimal API: khi nào dùng cái nào?** Controller: API lớn, nhiều filter, team quen MVC. Minimal API: nhẹ, AOT, microservice; validate phải bật `AddValidation()`. Dùng chung được. → [23](#23-controller-hay-minimal-api)
14. **Model binding lấy dữ liệu từ đâu? `[FromBody]` dùng mấy lần?** Route, query, body, header, form, DI; header phải ghi rõ. Chỉ một tham số body mỗi action. → [11](#11-model-binding)
15. **`{id}` và `{id:int}` khác gì khi gọi `/api/todos/abc`?** `{id}` khớp route, convert lỗi → 400; `{id:int}` không khớp → 404. Constraint để chọn route, không để validate. → [10](#10-routing)
16. **POST tạo mới nên trả gì? `ActionResult<T>` khác `IActionResult`?** 201 + `Location` qua `CreatedAtAction`. `ActionResult<T>` giữ kiểu cho OpenAPI và trả được cả `NotFound()`. → [13](#13-kết-quả-trả-về)
17. **Xử lý exception toàn cục thế nào?** `AddProblemDetails()` + `AddExceptionHandler<T>()` + `UseExceptionHandler()` đầu pipeline; handler trả ProblemDetails (RFC 9457), không lộ stack trace ở Production. → [14](#14-xử-lý-lỗi-và-problemdetails)
18. **Kể các loại filter và thứ tự.** Authorization → Resource → (model binding) → Action → Result; Exception khi có lỗi. Cùng loại: Global → Controller → Action. Filter cần DI: `ServiceFilter` / `TypeFilter`. → [15](#15-filters)
19. **Middleware và filter khác nhau thế nào?** Middleware cho mọi request, chỉ thấy `HttpContext`; filter chỉ cho controller, thấy action / tham số / `ModelState` / kết quả; filter nằm bên trong middleware. → [16](#16-middleware-hay-filter)
20. **Lỗi CORS xử lý thế nào? CORS có phải bảo mật không?** `AddCors` với `WithOrigins` cụ thể, `UseCors` trước auth, kiểm tra preflight `OPTIONS`; không ghép `AllowAnyOrigin` với `AllowCredentials`. Chỉ là luật trình duyệt, không thay auth. Liveness / readiness: liveness nhẹ không gọi DB, readiness kiểm phụ thuộc. → [18](#18-cors), [19](#19-health-checks)

## 28. Nguồn

- Middleware: https://learn.microsoft.com/aspnet/core/fundamentals/middleware/ · viết middleware: https://learn.microsoft.com/aspnet/core/fundamentals/middleware/write · `IMiddleware`: https://learn.microsoft.com/aspnet/core/fundamentals/middleware/extensibility
- `WebApplication` / `WebApplicationBuilder` (middleware tự thêm, cổng): https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis/webapplication
- Kestrel: https://learn.microsoft.com/aspnet/core/fundamentals/servers/kestrel
- Configuration: https://learn.microsoft.com/aspnet/core/fundamentals/configuration/ · Options: https://learn.microsoft.com/aspnet/core/fundamentals/configuration/options · User Secrets: https://learn.microsoft.com/aspnet/core/security/app-secrets
- Environments: https://learn.microsoft.com/aspnet/core/fundamentals/environments · Logging: https://learn.microsoft.com/aspnet/core/fundamentals/logging/
- Web API với controller: https://learn.microsoft.com/aspnet/core/web-api/ · Routing: https://learn.microsoft.com/aspnet/core/fundamentals/routing · Model binding: https://learn.microsoft.com/aspnet/core/mvc/models/model-binding · Validation: https://learn.microsoft.com/aspnet/core/mvc/models/validation
- Minimal API: https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis/overview · parameter binding: https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis/parameter-binding · responses / `TypedResults`: https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis/responses · endpoint filter: https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis/min-api-filters
- Xử lý lỗi, ProblemDetails, `IExceptionHandler`: https://learn.microsoft.com/aspnet/core/fundamentals/error-handling
- Filters: https://learn.microsoft.com/aspnet/core/mvc/controllers/filters
- Static files: https://learn.microsoft.com/aspnet/core/fundamentals/static-files · CORS: https://learn.microsoft.com/aspnet/core/security/cors · Health checks: https://learn.microsoft.com/aspnet/core/host-and-deploy/health-checks
