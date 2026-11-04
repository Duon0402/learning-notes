# Mục 8: ASP.NET Core Basics — Web API, `Program.cs` & Middleware Pipeline

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → ASP.NET Core Basics · Kế hoạch TECH: buổi #19–22

> **Trạng thái:** đang học. Đã xong buổi 19 (project Web API, `Program.cs`, pipeline) và buổi 20 (Configuration). Buổi 21–22 bổ sung dần — xem [6. Các buổi tiếp theo](#6-các-buổi-tiếp-theo).

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - Hiểu một app ASP.NET Core khởi động thế nào: `Program.cs` làm những gì, theo thứ tự nào.
  - Phân biệt 3 loại lệnh trong `Program.cs`: đăng ký **service**, thêm **middleware**, khai báo **endpoint** — và loại nào phụ thuộc thứ tự.
  - Nắm mô hình **middleware pipeline**: request đi vào theo thứ tự đăng ký, response đi ra theo chiều ngược lại.
  - *(Buổi 20)* Đọc cấu hình từ nhiều nguồn, hiểu nguồn nào ghi đè nguồn nào, và đọc config thành class có kiểu bằng **Options pattern** (`IOptions<T>`).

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

---

## 6. Các buổi tiếp theo

- [x] **Buổi 19:** Project Web API, `Program.cs`, middleware pipeline
- [x] **Buổi 20:** Configuration — `appsettings.json`, `IOptions`, biến môi trường, User Secrets *(mục 2.F–G, 3.C–D)*
- [ ] **Buổi 21:** Controller và Routing — CRUD endpoint với dữ liệu in-memory, test bằng Postman
- [ ] **Buổi 22:** Middleware tự viết, Filters and Attributes, so sánh Controller với Minimal API
