# Mục 8: ASP.NET Core Basics — Web API, `Program.cs` & Middleware Pipeline

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → ASP.NET Core Basics · Kế hoạch TECH: buổi #19–22
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - Hiểu một app ASP.NET Core khởi động thế nào: `Program.cs` làm những gì, theo thứ tự nào.
  - Phân biệt 3 loại lệnh trong `Program.cs`: đăng ký **service**, thêm **middleware**, khai báo **endpoint** — và loại nào phụ thuộc thứ tự.
  - Nắm mô hình **middleware pipeline**: request đi vào theo thứ tự đăng ký, response đi ra theo chiều ngược lại.
  - *(Buổi 20)* Đọc cấu hình từ nhiều nguồn, hiểu nguồn nào ghi đè nguồn nào, và đọc config thành class có kiểu bằng **Options pattern** (`IOptions<T>`).
  - *(Buổi 21)* Viết REST API bằng **Controller**: attribute routing, lấy dữ liệu từ route / query / body (model binding), trả đúng status code; hiểu vì sao dữ liệu in-memory phải nằm trong service Singleton.
  - *(Buổi 22)* Tự viết **middleware** dạng class, viết **filter** dạng attribute, phân biệt khi nào dùng cái nào; so sánh **Minimal API** với Controller để chọn đúng.

- **Vị trí trong lộ trình**:
  - Chặng **ASP.NET Core Basics** của roadmap: nền cho mọi chặng sau (DI, Caching, Logging, Testing...).
  - Sau mục này, buổi 23 nối API với EF Core đã học ở mục 6–7.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Hai giai đoạn của `Program.cs`

Dòng `var app = builder.Build();` chia file làm hai giai đoạn:

```
┌─ Giai đoạn 1: builder ─────────────────┐
│ Đăng ký service vào DI container,      │  ← "app cần những gì"
│ đọc config, cấu hình logging           │
└────────── builder.Build() ─────────────┘
┌─ Giai đoạn 2: app ─────────────────────┐
│ Middleware pipeline (Use...)           │  ← "mỗi request đi qua đâu"
│ Endpoint (Map...)                      │
│ app.Run() → bắt đầu nhận request       │
└────────────────────────────────────────┘
```

- `builder.Build()` dùng toàn bộ service đã đăng ký để **tạo DI container**. Sau đó danh sách service bị khóa — gọi `builder.Services.Add...` sau `Build()` ném `InvalidOperationException`.
- Pipeline và endpoint chỉ tồn tại trên `app` (kết quả của `Build()`), nên mọi `Use...` / `Map...` buộc phải đứng sau.

### B. `WebApplication.CreateBuilder(args)` âm thầm làm gì

- **Configuration**, đọc theo thứ tự (nguồn sau ghi đè nguồn trước):
  1. `appsettings.json`
  2. `appsettings.{Environment}.json`
  3. User Secrets (chỉ khi Environment là `Development`)
  4. Biến môi trường
  5. Tham số dòng lệnh (`args`)
- **Environment**: đọc từ biến `ASPNETCORE_ENVIRONMENT`; không có thì mặc định là `Production`.
- **Logging**: bật sẵn các provider Console, Debug, EventSource.
- **Web server**: cấu hình Kestrel.
- **DI container**: chuẩn bị sẵn các service mặc định của framework.

`app.Run()` khởi động Kestrel và **chặn** tại đó cho tới khi app tắt — code viết sau `app.Run()` chỉ chạy lúc shutdown.

### C. Ba loại lệnh và thứ tự

| Loại | Ví dụ | Thứ tự có quan trọng? |
|---|---|---|
| **Middleware** | `app.UseHttpsRedirection()`, `app.Use(...)` | ✅ **Có** — request đi qua theo đúng thứ tự viết, response đi ngược lại |
| **Endpoint** | `app.MapGet(...)`, `app.MapOpenApi()` | ❌ Không — endpoint được chọn theo **route khớp với URL** |
| **Service** | `builder.Services.AddOpenApi()` | ❌ Gần như không (ngoại lệ bên dưới) |

Vì sao `MapGet` đặt ở đâu cũng được? `WebApplication` tự thêm 2 middleware:

```
Request → [UseRouting]           ← tự thêm ở ĐẦU: tìm endpoint khớp URL
        → [Use... của bạn]       ← theo thứ tự viết
        → [UseEndpoints]         ← tự thêm ở CUỐI: chạy endpoint đã chọn
```

`Map...` chỉ đăng ký endpoint vào danh sách; endpoint luôn chạy ở **cuối** pipeline.

**Ngoại lệ cần nhớ:**
- **Service đăng ký 2 lần cùng kiểu:** inject nhận cái đăng ký **sau cùng**. `TryAdd...` thì ngược lại — đã có thì bỏ qua.
- **Hai endpoint trùng route:** không chọn theo thứ tự mà ném `AmbiguousMatchException` khi có request.

> Tóm gọn: **service và endpoint là danh sách để tra cứu, middleware là dây chuyền chạy theo thứ tự.**

### D. Cặp `Add...` / `Map...` / `Use...`

Một tính năng thường gồm hai nửa:
- **`builder.Services.AddX()`** — đăng ký service ("đồ nghề")
- **`app.MapX()` / `app.UseX()`** — dùng service đó để phục vụ request

Vd. `AddOpenApi()` đăng ký bộ sinh tài liệu OpenAPI; `MapOpenApi()` tạo endpoint `GET /openapi/v1.json` dùng bộ sinh đó.

Thiếu nửa `Add` thì tùy tính năng:
- `MapOpenApi()` không có `AddOpenApi()`: app vẫn chạy, nhưng `/openapi/v1.json` trả `404` vì không có tài liệu nào được đăng ký (đã thử) — lỗi "im lặng", dễ bỏ sót.
- `MapControllers()` không có `AddControllers()`: ném `InvalidOperationException` ngay lúc khởi động, báo thiếu service.

### E. Các file của template `webapi` (.NET 10)

| File | Vai trò |
|---|---|
| `Program.cs` | Điểm khởi động (top-level statements) |
| `appsettings.json` / `appsettings.Development.json` | Cấu hình chung / ghi đè khi chạy Development |
| `Properties/launchSettings.json` | Profile chạy local (`http`, `https`), URL, `ASPNETCORE_ENVIRONMENT`. **Chỉ dùng trên máy dev**, không đi theo khi deploy |
| `AspNetCoreBasics.http` | Gửi request thử ngay trong IDE |
| `AspNetCoreBasics.csproj` | SDK `Microsoft.NET.Sdk.Web` — kéo theo toàn bộ ASP.NET Core |

Template .NET 9+ không còn Swagger UI; tài liệu OpenAPI dạng JSON ở `/openapi/v1.json` (chỉ trong Development).

### F. Configuration — key-value từ nhiều nguồn (buổi 20)

Mọi nguồn được "làm phẳng" thành các cặp **key → value (chuỗi)**, cấp lồng nhau nối bằng dấu `:`:

```json
"Greeting": { "Message": "Xin chào", "MaxItems": 5 }
```
→ `Greeting:Message = "Xin chào"`, `Greeting:MaxItems = "5"`

Các nguồn mặc định (xem 2.B), **nguồn sau ghi đè nguồn trước** theo từng key:

| Thứ tự | Nguồn | Cách viết key `Greeting:Message` |
|---|---|---|
| 1 | `appsettings.json` | `"Greeting": { "Message": "..." }` |
| 2 | `appsettings.{Environment}.json` | như trên |
| 3 | User Secrets (chỉ Development) | `dotnet user-secrets set "Greeting:Message" "..."` |
| 4 | Biến môi trường | `Greeting__Message` — dùng `__` thay `:` vì nhiều hệ điều hành không cho `:` trong tên biến |
| 5 | Tham số dòng lệnh | `--Greeting:Message=...` |

- Ghi đè **theo từng key**, không thay cả section: command line đổi `Message` thì `MaxItems` vẫn lấy từ `appsettings.json`.
- Key **không phân biệt hoa thường**: `greeting:message` cũng đọc được.
- `dotnet run` lấy profile đầu tiên trong `launchSettings.json` → `environmentVariables` của profile đó cũng là biến môi trường (nguồn 4).
- Tham số dòng lệnh đi vào app qua biến `args` (tham số `string[] args` của `Main` mà top-level statements tự sinh) → `CreateBuilder(args)` thêm làm nguồn cuối. Với `dotnet run`, phần sau dấu `--` mới là tham số của app: `dotnet run -- --Greeting:Message=abc`. Chạy bằng Visual Studio thì đặt trong `"commandLineArgs"` của profile.

Các cách đọc trực tiếp từ `IConfiguration`:

| Cách | Kết quả khi key không tồn tại |
|---|---|
| `config["Greeting:Message"]` | `null` (luôn là `string?`) |
| `config.GetValue<int>("Greeting:MaxItems")` | `default(T)` — vd. `0`, **không báo lỗi** |
| `config.GetValue("Greeting:MaxItems", 10)` | giá trị mặc định truyền vào (`10`) |
| `config.GetSection("Greeting").Get<GreetingOptions>()` | `null` nếu cả section không có |

Mặc định file JSON được nạp với `reloadOnChange: true`: sửa `appsettings.json` khi app đang chạy thì `IConfiguration` nhận giá trị mới, không cần restart.

**User Secrets:** lưu secret khi dev **ngoài repo** (`%APPDATA%\Microsoft\UserSecrets\<UserSecretsId>\secrets.json`) để không lỡ commit mật khẩu / API key. Bật bằng `dotnet user-secrets init` (thêm `UserSecretsId` vào `.csproj`). Chỉ được đọc khi Environment là `Development`.

### G. Options pattern — đọc config thành class (buổi 20)

Thay vì rải chuỗi `"Greeting:Message"` khắp code, gom section thành một class:

```csharp
public class GreetingOptions
{
    public const string SectionName = "Greeting";

    public string Message { get; set; } = string.Empty;
    public int MaxItems { get; set; }
}

builder.Services.Configure<GreetingOptions>(builder.Configuration.GetSection(GreetingOptions.SectionName));
```

Rồi inject vào nơi cần dùng. Có 3 interface, khác nhau ở lifetime và việc có nhận giá trị mới khi file config thay đổi:

| Interface | Lifetime | Sửa file khi đang chạy | Dùng khi |
|---|---|---|---|
| `IOptions<T>` | Singleton | ❌ Giữ giá trị lúc đọc lần đầu | Config không đổi trong lúc chạy (phổ biến nhất) |
| `IOptionsSnapshot<T>` | Scoped | ✅ Đọc lại ở mỗi request | Cần giá trị mới mỗi request; **không** inject được vào Singleton |
| `IOptionsMonitor<T>` | Singleton | ✅ `CurrentValue` luôn mới, có `OnChange(...)` | Cần giá trị mới trong service Singleton / background service |

**Validate khi khởi động** — để thiếu hoặc sai config thì app dừng ngay thay vì chạy với giá trị `0` / `""`:

```csharp
builder.Services.AddOptions<GreetingOptions>()
    .Bind(builder.Configuration.GetSection(GreetingOptions.SectionName))
    .ValidateDataAnnotations()   // dùng [Required], [Range(1, 100)]... đặt trên property
    .ValidateOnStart();          // kiểm tra lúc khởi động, không đợi lần dùng đầu tiên
```

### H. Controller-based API (buổi 21)

Hai nửa trong `Program.cs`:

```csharp
builder.Services.AddControllers();   // đăng ký service của MVC (model binding, validation, JSON...)
app.MapControllers();                // quét các controller, đăng ký mỗi action thành một endpoint
```

Thiếu `AddControllers()` mà gọi `MapControllers()` → `InvalidOperationException: Unable to find the required services...` ngay lúc khởi động (đã thử).

Cấu trúc một controller:

```csharp
[ApiController]                      // bật các hành vi dành cho API (bảng dưới)
[Route("api/[controller]")]          // [controller] = tên class bỏ hậu tố "Controller" → api/Todos
public class TodosController : ControllerBase   // ControllerBase: không có View (dùng cho API)
{
    [HttpGet("{id:int}")]            // GET api/todos/5
    public ActionResult<TodoItem> GetById(int id) { ... }
}
```

**`[ApiController]` làm gì** (đã thử khi bỏ attribute này):

| Hành vi | Có `[ApiController]` | Không có |
|---|---|---|
| Tham số kiểu class (vd. `TodoItem item`) | Tự lấy từ **JSON body** | Lấy từ query / form → **JSON body bị bỏ qua**, object rỗng |
| Dữ liệu không hợp lệ (`[Required]` thiếu) | Tự trả **400** kèm danh sách lỗi, action không chạy | Action vẫn chạy, phải tự kiểm tra `ModelState.IsValid` |
| Route | Bắt buộc attribute routing | Có thể dùng conventional routing |
| Lỗi 4xx (`NotFound()`...) | Body dạng **ProblemDetails** (`type`, `title`, `status`, `traceId`) | Body rỗng |

**Controller được tạo mới cho mỗi request.** Field trong controller (vd. `private List<TodoItem> _items = new()`) mất sạch sau mỗi request → dữ liệu in-memory phải nằm trong một service đăng ký **Singleton** rồi inject qua constructor.

### I. Attribute routing (buổi 21)

| Viết | Ý nghĩa |
|---|---|
| `[Route("api/[controller]")]` trên class | Tiền tố chung cho mọi action |
| `[HttpGet]` | `GET api/todos` |
| `[HttpGet("{id}")]` | `GET api/todos/5` — `{id}` gắn vào tham số cùng tên |
| `[HttpGet("{id:int}")]` | Như trên, **chỉ khớp khi `id` là số nguyên** (route constraint) |
| `[HttpGet("search")]` + tham số `string q` | `GET api/todos/search?q=abc` — tham số không có trong route → lấy từ query string |

- So khớp URL **không phân biệt hoa thường**: `/API/TODOS/1` vẫn khớp.
- Constraint khác: `{id:guid}`, `{id:min(1)}`, `{name:alpha}`, `{slug:length(3,50)}`...
- Có constraint vs không (đã thử với `/api/todos/abc`):
  - `{id:int}` → **404**: không route nào khớp, action không được gọi.
  - `{id}` → route khớp, nhưng `"abc"` không chuyển được sang `int` → **400** `"The value 'abc' is not valid."`

### J. Model binding — lấy dữ liệu từ đâu (buổi 21)

| Nguồn | Attribute | `[ApiController]` tự suy ra khi |
|---|---|---|
| Route | `[FromRoute]` | Tên tham số có trong route template |
| Query string | `[FromQuery]` | Kiểu đơn giản (`int`, `string`...) không có trong route |
| Body (JSON) | `[FromBody]` | Kiểu phức tạp (class) |
| Header | `[FromHeader]` | Không bao giờ tự suy — phải ghi rõ |

Mỗi request chỉ có **một** body → chỉ một tham số `[FromBody]` cho mỗi action.

### K. Kiểu trả về và status code (buổi 21)

| Helper trong `ControllerBase` | Status | Dùng khi |
|---|---|---|
| `Ok(data)` (hoặc `return data;`) | 200 | Đọc thành công |
| `CreatedAtAction(nameof(GetById), new { id = item.Id }, item)` | 201 + header `Location: .../api/Todos/1` | Tạo mới — client biết ngay URL của resource vừa tạo |
| `NoContent()` | 204 | Cập nhật / xóa thành công, không cần trả body |
| `BadRequest(...)` | 400 | Dữ liệu sai (thường `[ApiController]` đã tự làm) |
| `NotFound()` | 404 | Không có resource với id đó |

Kiểu khai báo của action:
- **`ActionResult<TodoItem>`**: trả được cả `TodoItem` lẫn `NotFound()` — OpenAPI biết kiểu dữ liệu trả về. Nên dùng.
- `IActionResult`: trả được mọi thứ nhưng mất thông tin kiểu.

### L. Tự viết middleware (buổi 22)

| Cách | Viết thế nào | Dùng khi |
|---|---|---|
| Inline | `app.Use(async (context, next) => { ...; await next(); ... })` (buổi 19) | Thử nhanh, logic vài dòng |
| **Convention-based class** | Class có constructor nhận `RequestDelegate next` + method `InvokeAsync(HttpContext context, ...)`; đăng ký `app.UseMiddleware<T>()` | Cách phổ biến nhất |
| `IMiddleware` | Class implement `IMiddleware`, **phải** đăng ký vào DI (`AddScoped<T>()`...) rồi `app.UseMiddleware<T>()` | Cần middleware có lifetime Scoped / Transient |

```csharp
public class RequestLoggingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestLoggingMiddleware> _logger;   // Singleton → nhận ở constructor được

    public RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context /*, service Scoped nhận ở đây */)
    {
        // trước khi request đi tiếp
        await _next(context);
        // sau khi response quay về: context.Response.StatusCode đã có
    }
}
```

**Middleware convention-based chỉ được tạo một lần** khi app khởi động rồi dùng cho mọi request — giống Singleton. Vì vậy:
- Service **Singleton** (`ILogger<T>`, `IOptions<T>`...) → nhận qua **constructor**.
- Service **Scoped** (`DbContext`...) → nhận qua **tham số của `InvokeAsync`**, DI truyền vào mỗi request.
- Nhận Scoped qua constructor (đã thử): Development báo `Cannot resolve scoped service ... from root provider`; **Production không báo gì**, một instance Scoped bị dùng chung cho mọi request (captive dependency).

Quy ước hay dùng: viết extension method `app.UseRequestLogging()` bọc `app.UseMiddleware<RequestLoggingMiddleware>()` cho `Program.cs` dễ đọc.

Framework có sẵn: `app.UseHttpLogging()` (log request/response), `app.UseExceptionHandler()` (bắt exception, trả ProblemDetails) — tự viết ở buổi này để hiểu cơ chế.

### M. Filters và Attributes (buổi 22)

Filter là "middleware riêng của MVC": chỉ chạy cho request đi vào **controller**, sau khi đã chọn được action.

```
Request → [Middleware...] → Routing → MVC:
            Authorization filter   → kiểm tra quyền
            Resource filter        → trước model binding (vd. cache)
            (model binding + validation)
            Action filter          → trước / sau action, thấy được tham số đã bind
            ACTION
            Exception filter       → exception ném ra từ action / filter
            Result filter          → trước / sau khi ghi kết quả
```

Viết filter dạng attribute — kế thừa `ActionFilterAttribute`:

```csharp
public class LogActionArgumentsAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        // context.ActionArguments: tham số đã bind; context.ModelState: kết quả validate
    }

    public override void OnActionExecuted(ActionExecutedContext context) { }
}
```

| Gắn ở đâu | Viết | Áp dụng cho |
|---|---|---|
| Action | `[LogActionArguments]` trên method | Một action |
| Controller | `[LogActionArguments]` trên class | Mọi action của controller |
| Global | `AddControllers(o => o.Filters.Add<LogActionArgumentsAttribute>())` | Mọi action |

Filter cần service từ DI (vd. `ILogger<T>`): attribute không nhận constructor injection → dùng `[ServiceFilter(typeof(MyFilter))]` (filter đăng ký trong DI) hoặc `[TypeFilter(typeof(MyFilter))]`.

**`[ApiController]` cũng là một filter**: nó thêm `ModelStateInvalidFilter` (action filter chạy **đầu tiên**). Dữ liệu không hợp lệ → trả 400 ngay, các action filter của bạn **không chạy** (đã thử).

### N. Middleware hay Filter? (buổi 22)

| | Middleware | Filter |
|---|---|---|
| Chạy cho | **Mọi** request (controller, Minimal API, file tĩnh, 404...) | Chỉ request vào controller |
| Thấy được | `HttpContext` (URL, header, body thô, status code) | Thêm: action nào, tham số đã bind (`ActionArguments`), `ModelState`, kết quả action |
| Phạm vi | Toàn app, theo thứ tự trong `Program.cs` | Global / controller / action |
| Ví dụ | Log mọi request, bắt exception toàn cục, CORS, auth | Log tham số action, kiểm tra quyền theo action, đổi kết quả trả về |

Nguyên tắc: việc liên quan **HTTP nói chung** → middleware; việc cần biết **action / tham số / ModelState** → filter.

### O. Minimal API vs Controller (buổi 22)

```csharp
var todos = app.MapGroup("/api/minimal/todos");   // gom các endpoint chung tiền tố

todos.MapGet("/{id:int}", (int id, TodoStore store) =>
    store.GetById(id) is { } todo ? TypedResults.Ok(todo) : Results.NotFound());

todos.MapPost("/", (TodoItem todo, TodoStore store) =>
{
    var created = store.Add(todo);
    return TypedResults.Created($"/api/minimal/todos/{created.Id}", created);
});
```

| | Controller | Minimal API |
|---|---|---|
| Khai báo | Class + attribute (`[HttpGet]`...) | Lambda / method trong `Map...` |
| Nhóm endpoint | Một controller class | `MapGroup("/prefix")` |
| Lấy dữ liệu | Model binding + suy luận của `[ApiController]` | Tự suy luận: class → body, service đăng ký → DI, còn lại → route / query |
| Validate `[Required]`... | Tự động (`[ApiController]`) | **Không tự động** — .NET 10 bật bằng `builder.Services.AddValidation()` (đã thử: thiếu dòng này, POST `{}` vẫn trả 201) |
| "Filter" | Action / exception / result filter | Endpoint filter: `.AddEndpointFilter(...)` |
| Kết quả | `Ok()`, `CreatedAtAction()`... | `TypedResults.Ok()`, `TypedResults.Created()`... |
| Native AOT | Không hỗ trợ | Hỗ trợ |

Endpoint trả **nhiều loại kết quả** (vd. 200 hoặc 404) thì khai báo kiểu trả về bằng `Results<...>` — compiler kiểm tra, OpenAPI liệt kê đủ các status:

```csharp
todos.MapGet("/{id:int}", Results<Ok<TodoItem>, NotFound> (int id, TodoStore store) =>
    store.GetById(id) is { } todo ? TypedResults.Ok(todo) : TypedResults.NotFound());
```

Khi có nhiều endpoint, gom vào một extension method riêng (vd. `Endpoints/TodoEndpoints.cs` với `app.MapTodoEndpoints()`) để `Program.cs` không phình to — giống vai trò của một controller.

Chọn thế nào: API nhỏ / microservice gọn, cần khởi động nhanh hoặc AOT → **Minimal API**. API lớn, nhiều endpoint, team quen MVC, cần nhiều loại filter → **Controller**. Một app dùng được cả hai cùng lúc.

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Tạo project

Tại thư mục gốc `learning-notes`:

```powershell
dotnet new webapi -o src/08_AspNetCore_Basics -n AspNetCoreBasics
dotnet sln learning-notes.slnx add src/08_AspNetCore_Basics/AspNetCoreBasics.csproj
dotnet run --project src/08_AspNetCore_Basics
```

Kiểm tra:
- `http://localhost:5264/weatherforecast` → mảng JSON 5 phần tử
- `http://localhost:5264/openapi/v1.json` → tài liệu OpenAPI, có mục `/weatherforecast`

### B. Thí nghiệm thứ tự middleware

Thêm vào `Program.cs`, ngay sau `var app = builder.Build();`:

```csharp
app.Use(async (context, next) =>
{
    Console.WriteLine($"[A] -> {context.Request.Path}");
    await next(); // chuyển request cho middleware kế tiếp
    Console.WriteLine("[A] <-");
});

app.Use(async (context, next) =>
{
    Console.WriteLine("[B] ->");
    await next();
    Console.WriteLine("[B] <-");
});
```

Thử lần lượt (đoán kết quả trước khi chạy):
1. Gọi `/weatherforecast`, xem thứ tự in ra console.
2. Chuyển `app.MapGet(...)` lên **trước** hai `app.Use` — thứ tự có đổi không?
3. Xóa `await next();` trong `[A]` — trình duyệt nhận được gì?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. Console in:
   ```
   [A] -> /weatherforecast
   [B] ->
   warn: ...HttpsRedirectionMiddleware[3] Failed to determine the https port for redirect.
   [B] <-
   [A] <-
   ```
   Vào theo thứ tự A → B → `UseHttpsRedirection` → endpoint, ra theo chiều ngược lại. Dòng `warn` xuất hiện vì profile `http` không có cổng HTTPS để chuyển hướng.
2. Không đổi — endpoint luôn chạy ở cuối pipeline.
3. Status `200`, body rỗng. `[A]` không gọi `next()` nên `[B]` và endpoint không chạy (**short-circuit**); response chưa được ghi gì nên trả về mặc định.

</details>

### C. Đọc config từ nhiều nguồn (buổi 20)

**Bước 1 — `appsettings.json`.** Thêm section (ngang cấp `"Logging"`):

```json
"Greeting": {
  "Message": "Xin chào từ appsettings.json",
  "MaxItems": 5
}
```

Thêm endpoint vào `Program.cs`:

```csharp
app.MapGet("/config", (IConfiguration config) => new
{
    Message = config["Greeting:Message"],
    MaxItems = config.GetValue<int>("Greeting:MaxItems")
});
```

`IConfiguration` được inject thẳng vào tham số của handler. Chạy rồi gọi `/config`.

**Bước 2–4 — ghi đè `Greeting:Message`** bằng các nguồn khác:

| Bước | Nguồn | Cách làm |
|---|---|---|
| 2 | `appsettings.Development.json` | Thêm `"Greeting": { "Message": "Từ Development.json" }` |
| 3 | Biến môi trường | Thêm `"Greeting__Message": "Từ biến môi trường"` vào `environmentVariables` của profile `http` trong `launchSettings.json` |
| 4 | Tham số dòng lệnh | `dotnet run --project src/08_AspNetCore_Basics -- --Greeting:Message="Từ command line"` |

Đoán trước khi chạy:
1. Làm xong cả 4 bước, `/config` trả `Message` nào? `MaxItems` lấy từ đâu?
2. Sửa `MaxItems` trong `appsettings.json` **khi app đang chạy** rồi gọi lại `/config` (không restart) — giá trị có đổi không?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. `Message = "Từ command line"` — nguồn cuối cùng thắng. `MaxItems = 5` từ `appsettings.json`, vì các nguồn sau chỉ ghi đè key `Message`.
2. Có đổi — file JSON được nạp với `reloadOnChange: true`, `IConfiguration` luôn đọc giá trị mới.

</details>

### D. Options pattern (buổi 20)

**Bước 5 — đọc bằng class.** Thêm class `GreetingOptions` (mục 2.G) vào cuối `Program.cs`, đăng ký bằng `builder.Services.Configure<GreetingOptions>(...)` **trước** `Build()`, rồi thêm endpoint:

```csharp
app.MapGet("/options", (
    IOptions<GreetingOptions> options,
    IOptionsSnapshot<GreetingOptions> snapshot,
    IOptionsMonitor<GreetingOptions> monitor) => new
{
    Options = options.Value.MaxItems,
    Snapshot = snapshot.Value.MaxItems,
    Monitor = monitor.CurrentValue.MaxItems
});
```

(cần `using Microsoft.Extensions.Options;` ở đầu file)

**Bước 6 — đoán rồi thử:** gọi `/options`, sau đó sửa `MaxItems` trong `appsettings.json` khi app đang chạy và gọi lại. Cột nào đổi, cột nào không?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

Trước khi sửa: cả ba đều là `5`. Sau khi sửa thành `7`: `Options = 5`, `Snapshot = 7`, `Monitor = 7`. `IOptions<T>` là Singleton, đọc một lần rồi giữ nguyên; hai interface còn lại theo dõi thay đổi của file.

</details>

**Bước 7 — validate.** Đổi sang `AddOptions<GreetingOptions>().Bind(...).ValidateDataAnnotations().ValidateOnStart()`, thêm `[Range(1, 100)]` cho `MaxItems` (`using System.ComponentModel.DataAnnotations;`), đặt `MaxItems` thành `0` rồi chạy app — app có khởi động được không?

### E. CRUD API bằng Controller (buổi 21)

Mục tiêu: **4 nhóm endpoint CRUD** cho danh sách việc cần làm, dữ liệu lưu trong bộ nhớ, test bằng Postman.

**Bước 1 — model.** Tạo `Models/TodoItem.cs`:

```csharp
using System.ComponentModel.DataAnnotations;

namespace AspNetCoreBasics.Models;

public class TodoItem
{
    public int Id { get; set; }

    [Required, MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    public bool IsDone { get; set; }
}
```

**Bước 2 — nơi lưu dữ liệu (tự viết).** Tạo `Services/TodoStore.cs` với các method:

```csharp
IEnumerable<TodoItem> GetAll();
TodoItem? GetById(int id);
TodoItem Add(TodoItem item);          // gán Id mới rồi lưu
bool Update(int id, TodoItem item);   // false nếu không có id
bool Delete(int id);                  // false nếu không có id
```

Gợi ý: lưu bằng `ConcurrentDictionary<int, TodoItem>`, sinh Id bằng `Interlocked.Increment(ref _nextId)` (an toàn khi nhiều request cùng lúc — xem bẫy 4.J). Đăng ký trong `Program.cs`: `builder.Services.AddSingleton<TodoStore>();`

**Bước 3 — controller (tự viết).** `AddControllers()` + `MapControllers()` trong `Program.cs`, rồi tạo `Controllers/TodosController.cs` nhận `TodoStore` qua constructor, đủ các endpoint:

| Method | Route | Body | Kết quả |
|---|---|---|---|
| GET | `/api/todos` | — | 200 + danh sách |
| GET | `/api/todos/{id:int}` | — | 200 + item · 404 nếu không có |
| POST | `/api/todos` | `{ "title": "..." }` | 201 + header `Location` · 400 nếu thiếu `title` |
| PUT | `/api/todos/{id:int}` | `{ "title": "...", "isDone": true }` | 204 · 404 nếu không có |
| DELETE | `/api/todos/{id:int}` | — | 204 · 404 nếu không có |

**Bước 4 — test bằng Postman** (hoặc file `AspNetCoreBasics.http` ngay trong IDE): chạy hết bảng trên, kiểm tra **status code** chứ không chỉ body. Với POST, xem tab Headers để thấy `Location`.

**Đoán trước khi chạy:**
1. Thử chuyển dữ liệu từ `TodoStore` vào một field `List<TodoItem>` ngay trong controller. POST một item rồi GET danh sách — thấy gì?
2. `GET /api/todos/abc` trả gì? Bỏ `:int` khỏi route rồi gọi lại — có khác không?
3. POST body `{ "isDone": true }` (không có `title`) — action `Create` có chạy không?
4. Tạm xóa `[ApiController]` rồi POST `{ "title": "abc" }` — item được tạo có `title` là gì?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. Danh sách **rỗng** — controller được tạo mới mỗi request, field cũng mất theo. Đó là lý do cần `TodoStore` Singleton.
2. Có `:int`: **404** (body rỗng) — không route nào khớp. Không có `:int`: **400** kèm `"The value 'abc' is not valid."` — route khớp nhưng chuyển kiểu thất bại.
3. Không chạy — `[ApiController]` tự trả **400** với `"errors": { "Title": ["The Title field is required."] }`.
4. `title` **rỗng** — không có `[ApiController]` thì tham số class không lấy từ JSON body; `ModelState.IsValid` là `false` nhưng action vẫn chạy và trả 200. Thêm `[FromBody]` thì nhận được body nhưng vẫn phải tự kiểm tra `ModelState`.

</details>

### F. Middleware, filter và Minimal API (buổi 22)

Mục tiêu: **mini API quản lý task hoàn chỉnh, có middleware log request**.

**Bước 1 — middleware log request (tự viết).** Tạo `Middlewares/RequestLoggingMiddleware.cs` theo khung ở mục 2.L. Mỗi request log **một dòng** bằng `ILogger`:

```
HTTP POST /api/todos -> 201 in 12 ms
```

- Đo thời gian: `var sw = Stopwatch.StartNew();` trước `await _next(context)`, đọc `sw.ElapsedMilliseconds` sau.
- Status code đọc **sau** `await _next(context)`.
- Request ném exception cũng phải có log (xem bẫy 4.P).
- Dùng `->` thay vì `→`: console Windows có thể hiện sai ký tự Unicode thành `â†’`.
- Thêm extension method `UseRequestLogging()` và gọi trong `Program.cs`.
- Dọn dẹp: xóa 2 middleware thí nghiệm `[A]` / `[B]` của buổi 19.

**Bước 2 — filter dạng attribute (tự viết).** Tạo `Filters/LogActionArgumentsAttribute.cs` kế thừa `ActionFilterAttribute`, in tên action và tham số đã bind (`context.ActionArguments`). Gắn lên `TodosController`.

**Bước 3 — cùng API bằng Minimal API (tự viết).** Dùng `MapGroup("/api/minimal/todos")`, viết đủ 5 endpoint như bảng ở mục 3.E, dùng chung `TodoStore`. Chưa thêm `AddValidation()`.

**Bước 4 — test.** Gọi đủ các endpoint của cả hai bản (Postman hoặc `AspNetCoreBasics.http`), xem console. Collection Postman có sẵn test: import [postman/AspNetCoreBasics.postman_collection.json](postman/AspNetCoreBasics.postman_collection.json), chạy bằng Collection Runner.

**Đoán trước khi chạy:**
1. POST hợp lệ vào `/api/todos`: dòng log của middleware và của filter in ra theo thứ tự nào?
2. POST `{}` (thiếu `title`) vào `/api/todos`: filter của bạn có in gì không?
3. POST `{}` vào `/api/minimal/todos`: nhận status gì? Thêm `builder.Services.AddValidation();` rồi thử lại thì sao?
4. Gọi `/api/minimal/todos`: filter `LogActionArguments` có chạy không? Middleware log có chạy không?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. Middleware "trước" → filter `OnActionExecuting` → action → filter `OnActionExecuted` → middleware "sau" (kèm status 201). Filter nằm **bên trong** middleware.
2. **Không** — `ModelStateInvalidFilter` của `[ApiController]` chạy trước và trả 400 ngay. Middleware vẫn log `-> 400`.
3. Không có `AddValidation()`: **201** với `title` rỗng — Minimal API không tự validate. Có `AddValidation()`: **400**.
4. Filter **không** chạy (chỉ dành cho controller); middleware **có** chạy (mọi request). Muốn tương đương filter cho Minimal API thì dùng `.AddEndpointFilter(...)`.

</details>

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Đăng ký service sau `builder.Build()`

- **Vấn đề**: `builder.Services.AddX()` đặt sau `Build()` → `InvalidOperationException` (service collection đã read-only).
- **Best Practice**: mọi `Add...` nằm trước `Build()`, mọi `Use...` / `Map...` nằm sau.

### B. Sai thứ tự middleware

- **Vấn đề**: `UseAuthorization()` đặt trước `UseAuthentication()` → lúc kiểm tra quyền app chưa biết user là ai, request bị từ chối dù token hợp lệ.
- **Best Practice**: theo thứ tự chuẩn trong tài liệu Microsoft: exception handling → HTTPS redirection → static files → routing → CORS → authentication → authorization → endpoint.

### C. Quên `await next()` hoặc ghi response sau khi đã gửi

- **Vấn đề**:
  - Quên `await next()` → các middleware sau và endpoint không chạy, client nhận response rỗng.
  - Sửa header / status code **sau** `await next()` khi response đã bắt đầu gửi → `InvalidOperationException: Headers are read-only, response has already started`.
- **Best Practice**: chỉ cố ý short-circuit (vd. trả `401` sớm); việc cần làm với response thì làm trước `next()` hoặc đăng ký `context.Response.OnStarting(...)`.

### D. Dựa vào `launchSettings.json` khi deploy

- **Vấn đề**: URL và `ASPNETCORE_ENVIRONMENT` trong `launchSettings.json` chỉ có tác dụng khi chạy local. Lên server không đặt biến môi trường → app chạy `Production` (vd. `/openapi/v1.json` biến mất, `appsettings.Development.json` không được đọc).
- **Best Practice**: cấu hình môi trường thật bằng biến môi trường / cấu hình của nơi deploy.

### E. Thiếu hoặc gõ sai key config — app vẫn chạy với giá trị rỗng (buổi 20)

- **Vấn đề**: `config.GetValue<int>("Greeting:MaxItem")` (thiếu chữ `s`) trả `0`, `config["..."]` trả `null` — không exception nào. Lỗi chỉ lộ ra khi logic chạy sai.
- **Best Practice**: dùng Options pattern kèm `ValidateDataAnnotations()` + `ValidateOnStart()` để app dừng ngay lúc khởi động nếu config thiếu / sai.
- **Lưu ý khi chọn attribute** (đã thử):
  - `[Required]` trên `string`: thiếu key → property giữ `string.Empty` → **bị chặn**, vì `[Required]` coi `null`, `""` và chuỗi toàn khoảng trắng đều không hợp lệ.
  - `[Required]` trên `int`: thiếu key → `0` → **không bị chặn**, vì `int` không bao giờ `null`. Muốn bắt thiếu key thì dùng `[Range(1, ...)]` hoặc khai báo `int?` kèm `[Required]`.

### F. Biến môi trường viết `:` thay vì `__` (buổi 20)

- **Vấn đề**: tên biến có dấu `:` không đặt được trên nhiều nền tảng (vd. bash báo `export: 'Greeting:Message': not a valid identifier`). Biến không được tạo → app âm thầm dùng giá trị trong `appsettings.json`.
- **Best Practice**: luôn viết `Greeting__Message` — chạy được trên mọi nền tảng; ASP.NET Core tự đổi `__` thành `:`.

### G. Commit secret vào `appsettings.json` (buổi 20)

- **Vấn đề**: connection string có mật khẩu, API key nằm trong `appsettings.json` → lên Git là lộ, kể cả xóa ở commit sau vẫn còn trong lịch sử.
- **Best Practice**: dev dùng User Secrets; môi trường thật dùng biến môi trường hoặc kho secret (Azure Key Vault...). `appsettings.json` chỉ chứa giá trị không nhạy cảm.

### H. Dùng `IOptions<T>` nhưng mong đợi nhận giá trị mới (buổi 20)

- **Vấn đề**: sửa config khi đang chạy, `IOptions<T>` vẫn trả giá trị cũ cho tới khi restart.
- **Best Practice**: cần giá trị mới thì dùng `IOptionsSnapshot<T>` (theo request) hoặc `IOptionsMonitor<T>` (trong Singleton).

### I. Lưu dữ liệu trong field của controller (buổi 21)

- **Vấn đề**: `private List<TodoItem> _items = new();` trong controller → POST xong, GET lại thấy rỗng. Controller sống đúng một request.
  - Biến thể đã gặp khi làm bài: đăng ký `AddSingleton<TodoStore>()` nhưng trong constructor controller lại viết `_store = new TodoStore();` → mỗi request vẫn có một store mới, dòng đăng ký Singleton vô tác dụng (đã chạy: POST trả item, GET ngay sau trả `[]`).
- **Best Practice**: dữ liệu dùng chung giữa các request nằm trong service Singleton (lab) hoặc database (thật), **nhận qua tham số constructor** để DI truyền vào — không tự `new`.

### J. `List<T>` trong service Singleton khi nhiều request cùng lúc (buổi 21)

- **Vấn đề**: Singleton được mọi request dùng chung, các request chạy song song trên nhiều thread. `List<T>` / `Dictionary` không thread-safe → thêm cùng lúc có thể mất dữ liệu, trùng Id, hoặc ném exception khi vừa duyệt vừa thêm. `_nextId++` cũng không an toàn.
- **Best Practice**: dùng `ConcurrentDictionary`, `Interlocked.Increment`, hoặc bọc bằng `lock`.
- **Kiểm tra rồi mới ghi** ở 2 bước tách rời cũng là lỗi cùng loại, dù đã dùng `ConcurrentDictionary`:
  - Trong store: `TryGetValue(id, ...)` rồi `_todos[id] = item` → nếu request khác xóa item ở giữa, phép gán **thêm lại** item vừa bị xóa. Dùng `TryUpdate(id, item, existing)`: chỉ ghi khi giá trị hiện tại vẫn là `existing`.
  - Trong controller: gọi `GetById` để kiểm tra rồi mới `Update` / `Delete` → thừa một bước và vẫn có khe hở. Dùng luôn `bool` mà `Update` / `Delete` trả về để quyết định `204` hay `404`.

### K. Quên `[ApiController]` (buổi 21)

- **Vấn đề**: JSON body bị bỏ qua (object rỗng), dữ liệu sai vẫn vào action, trả 200 — không có lỗi nào báo hiệu.
- **Best Practice**: mọi API controller đều có `[ApiController]` (hoặc đặt một lần cho cả assembly: `[assembly: ApiController]`).

### L. Trả sai status code (buổi 21)

- **Vấn đề**: trả `200` cho mọi trường hợp, kể cả không tìm thấy (body `null`) hay vừa tạo mới → client phải đoán.
- **Best Practice**: GET không thấy → `404`; tạo mới → `201` + `Location`; cập nhật / xóa không cần body → `204`.

### M. Nhận service Scoped qua constructor của middleware (buổi 22)

- **Vấn đề**: middleware convention-based chỉ tạo một lần. Nhận `DbContext` (Scoped) ở constructor → Development: `InvalidOperationException: Cannot resolve scoped service ... from root provider`; Production: **không lỗi**, một `DbContext` bị mọi request dùng chung → lỗi luồng, dữ liệu cũ, rò bộ nhớ (đã thử cả hai môi trường).
- **Best Practice**: service Scoped đặt ở tham số `InvokeAsync(HttpContext context, AppDbContext db)`; hoặc dùng `IMiddleware` đăng ký Scoped.

### N. Đọc status code trước khi gọi `next` (buổi 22)

- **Vấn đề**: log `context.Response.StatusCode` ở đầu middleware luôn ra `200` (giá trị mặc định) — endpoint chưa chạy.
- **Best Practice**: thông tin của response (status, thời gian xử lý) đọc **sau** `await _next(context)`.

### O. Minimal API không tự validate (buổi 22)

- **Vấn đề**: quen Controller, chuyển sang Minimal API vẫn đặt `[Required]` và nghĩ đã an toàn → POST `{}` vẫn tạo được item với `title` rỗng.
- **Best Practice**: .NET 10 thêm `builder.Services.AddValidation();`. Phiên bản cũ hơn phải tự validate (hoặc dùng FluentValidation / endpoint filter).

### P. Log status code trong `finally` khi có exception (buổi 22, gặp khi làm bài)

- **Vấn đề**: bọc `await _next(context)` trong `try/finally` rồi log `context.Response.StatusCode` trong `finally` → request ném exception được log `-> 200`, trong khi client nhận **500** (đã thử cả Development lẫn Production). Exception thoát khỏi middleware **trước khi** ai gán status; tầng ngoài (developer exception page / server) mới đổi thành 500.
- **Best Practice**: tách hai nhánh — chạy xong bình thường thì log status thật; `catch (Exception ex)` thì `LogError(ex, "... -> 500 ...")` rồi `throw;` để tầng ngoài vẫn xử lý exception. Muốn chính tầng này quyết định response lỗi thì dùng `UseExceptionHandler` đặt ngoài cùng.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1: `builder.Services.AddOpenApi()` và `app.MapOpenApi()` khác nhau thế nào? Vì sao một dòng trước `Build()`, một dòng sau?**

- **Trả lời**:
  - `AddOpenApi()` đăng ký service sinh tài liệu vào DI container; `MapOpenApi()` tạo endpoint `/openapi/v1.json` dùng service đó.
  - `Build()` tạo DI container từ các service đã đăng ký rồi khóa danh sách lại, nên `Add...` phải đứng trước. Endpoint chỉ khai báo được trên `app` — thứ được tạo ra bởi `Build()` — nên `Map...` đứng sau.

**Câu hỏi 2: Chuyển `app.UseHttpsRedirection()` xuống sau `app.MapGet(...)` có ảnh hưởng gì không?**

- **Trả lời**:
  - Không. `Map...` chỉ đăng ký endpoint, còn endpoint luôn chạy ở cuối pipeline (`UseEndpoints` được tự thêm ở cuối). Thứ tự chỉ quan trọng **giữa các `Use...` với nhau**.

**Câu hỏi 3: Vì sao code viết sau `app.Run()` không chạy khi app đang phục vụ request?**

- **Trả lời**:
  - `app.Run()` khởi động web server và chặn luồng chính cho tới khi app tắt. Code phía sau chỉ chạy lúc shutdown.

**Câu hỏi 4 (buổi 20): Cùng key `Greeting:Message` có trong `appsettings.json`, `appsettings.Development.json`, biến môi trường và tham số dòng lệnh. App nhận giá trị nào? Các key khác trong section `Greeting` thì sao?**

- **Trả lời**:
  - Giá trị từ tham số dòng lệnh — nguồn nạp sau cùng ghi đè các nguồn trước.
  - Việc ghi đè tính **theo từng key**: các key khác trong `Greeting` vẫn lấy từ nguồn có chúng (vd. `appsettings.json`).

**Câu hỏi 5 (buổi 20): `IOptions<T>`, `IOptionsSnapshot<T>`, `IOptionsMonitor<T>` khác nhau thế nào?**

- **Trả lời**:
  - `IOptions<T>`: Singleton, đọc một lần, không nhận thay đổi khi file config đổi.
  - `IOptionsSnapshot<T>`: Scoped, đọc lại ở mỗi request; không inject được vào service Singleton.
  - `IOptionsMonitor<T>`: Singleton, `CurrentValue` luôn là giá trị mới nhất, có `OnChange` để phản ứng khi config đổi.

**Câu hỏi 6 (buổi 21): Vì sao không lưu danh sách todo trong một field của controller?**

- **Trả lời**:
  - Controller được tạo mới cho mỗi request rồi bỏ đi, field mất theo. Dữ liệu dùng chung phải nằm trong service Singleton (hoặc database) và được inject vào.
  - Vì Singleton bị nhiều request dùng cùng lúc, cấu trúc lưu trữ phải thread-safe.

**Câu hỏi 7 (buổi 21): `[ApiController]` mang lại những gì?**

- **Trả lời**:
  - Tự lấy tham số kiểu class từ JSON body, tự trả 400 khi dữ liệu không hợp lệ (action không chạy), bắt buộc attribute routing, và trả lỗi 4xx dạng ProblemDetails.

**Câu hỏi 8 (buổi 21): POST tạo mới nên trả gì? Vì sao không chỉ trả `Ok(item)`?**

- **Trả lời**:
  - `201 Created` qua `CreatedAtAction(...)`: kèm header `Location` trỏ tới URL của resource mới (vd. `/api/Todos/1`) và body là item vừa tạo.
  - Status code là "hợp đồng" với client: 201 nói rõ "đã tạo mới và đây là địa chỉ của nó", 200 chỉ nói "thành công".

**Câu hỏi 9 (buổi 22): Middleware convention-based nhận service ở constructor và ở `InvokeAsync` khác nhau thế nào? Service Scoped nên nhận ở đâu, vì sao?**

- **Trả lời**:
  - Middleware chỉ được tạo một lần khi khởi động, nên constructor chỉ chạy một lần — service nhận ở đây sống cùng app (hợp với Singleton). `InvokeAsync` chạy mỗi request, DI truyền tham số theo scope của request đó.
  - Service Scoped phải nhận ở `InvokeAsync`; nhận ở constructor thì Development báo lỗi, Production âm thầm dùng chung một instance cho mọi request.

**Câu hỏi 10 (buổi 22): Khi nào viết middleware, khi nào viết filter?**

- **Trả lời**:
  - Middleware chạy cho mọi request và chỉ thấy `HttpContext` → việc HTTP chung: log request, bắt exception toàn cục, CORS.
  - Filter chỉ chạy cho controller nhưng thấy action, tham số đã bind, `ModelState`, kết quả → việc gắn với action: log tham số, kiểm tra quyền theo action, đổi kết quả.

**Câu hỏi 11 (buổi 22): Minimal API khác Controller ở những điểm nào? Khi nào chọn cái nào?**

- **Trả lời**:
  - Minimal API khai báo bằng lambda trong `Map...`, nhóm bằng `MapGroup`, dùng endpoint filter, **không tự validate** (.NET 10 bật bằng `AddValidation()`), hỗ trợ Native AOT. Controller là class + attribute, có `[ApiController]` tự validate, nhiều loại filter.
  - API nhỏ / microservice cần gọn, khởi động nhanh → Minimal API; API lớn, nhiều endpoint, cần hệ thống filter → Controller. Dùng chung được trong một app.

---

## 6. Các buổi tiếp theo

- [x] **Buổi 19:** Project Web API, `Program.cs`, middleware pipeline
- [x] **Buổi 20:** Configuration — `appsettings.json`, `IOptions`, biến môi trường, User Secrets *(mục 2.F–G, 3.C–D)*
- [x] **Buổi 21:** Controller và Routing — CRUD endpoint với dữ liệu in-memory, test bằng Postman *(mục 2.H–K, 3.E)*
- [x] **Buổi 22:** Middleware tự viết, Filters and Attributes, so sánh Controller với Minimal API *(mục 2.L–O, 3.F, 4.M–P)*
