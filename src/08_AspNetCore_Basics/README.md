# Mục 8: ASP.NET Core Basics — Web API, `Program.cs` & Middleware Pipeline

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → ASP.NET Core Basics · Kế hoạch TECH: buổi #19–22

> **Trạng thái:** đang học. Đã xong buổi 19 (project Web API, `Program.cs`, pipeline). Buổi 20–22 bổ sung dần vào mục [6. Các buổi tiếp theo](#6-các-buổi-tiếp-theo).

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - Hiểu một app ASP.NET Core khởi động thế nào: `Program.cs` làm những gì, theo thứ tự nào.
  - Phân biệt 3 loại lệnh trong `Program.cs`: đăng ký **service**, thêm **middleware**, khai báo **endpoint** — và loại nào phụ thuộc thứ tự.
  - Nắm mô hình **middleware pipeline**: request đi vào theo thứ tự đăng ký, response đi ra theo chiều ngược lại.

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

---

## 6. Các buổi tiếp theo

- [ ] **Buổi 20:** Configuration — `appsettings.json`, `IOptions`, biến môi trường, User Secrets
- [ ] **Buổi 21:** Controller và Routing — CRUD endpoint với dữ liệu in-memory, test bằng Postman
- [ ] **Buổi 22:** Middleware tự viết, Filters and Attributes, so sánh Controller với Minimal API
