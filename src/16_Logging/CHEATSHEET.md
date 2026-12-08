# Logging với Serilog và MongoDB cơ bản — Sổ tay tra cứu (Mục 16)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md). Code thật: repo `D:\MyData\MyProjects\TicketHub` và [MongoLab/](MongoLab/).
>
> Phiên bản: .NET 10, `Serilog.AspNetCore` 10.0.0 (Serilog 4.3.0, Sinks.Console 6.1.1, Sinks.File 7.0.0, Formatting.Compact 3.0.0, Settings.Configuration 10.0.0), `Serilog.Sinks.Seq` 9.1.0, `Serilog.Enrichers.Environment` 3.0.1, Seq 2026.1, `MongoDB.Driver` 3.13.0, MongoDB 8 (`mongo:8`).

## Mục lục

- [1. Structured logging](#1-structured-logging)
- [2. ILogger và Serilog](#2-ilogger-và-serilog)
- [3. Message template](#3-message-template)
- [4. LoggerMessage source generator](#4-loggermessage-source-generator)
- [5. Level](#5-level)
- [6. Cấu hình Serilog](#6-cấu-hình-serilog)
- [7. Sink và định dạng](#7-sink-và-định-dạng)
- [8. Request logging](#8-request-logging)
- [9. Enricher và scope](#9-enricher-và-scope)
- [10. Correlation id và TraceId](#10-correlation-id-và-traceid)
- [11. Exception có ngữ cảnh](#11-exception-có-ngữ-cảnh)
- [12. Log cái gì, ở tầng nào](#12-log-cái-gì-ở-tầng-nào)
- [13. Seq](#13-seq)
- [14. MongoDB](#14-mongodb)
- [15. Bẫy hay gặp](#15-bẫy-hay-gặp)
- [16. Câu hỏi phỏng vấn hay gặp](#16-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Structured logging

### 1.1 Log chữ và structured log

Log chữ = **chuỗi đã ghép sẵn** → tìm "mọi log của sự kiện 7" phải regex, đổi câu chữ là trượt. Structured log giữ riêng **mẫu câu** (message template) và **giá trị** (property) → kho log lọc, đếm, nhóm theo field.

```text
[11:18:19 INF] Published event 7 by u-42
```

```json
{"@t":"2026-11-11T04:18:19.42Z","@mt":"Published event {TicketEventId} by {UserId}","TicketEventId":7,"UserId":"u-42"}
```

| | Log chữ | Structured log |
|---|---|---|
| Lọc theo sự kiện 7 | Regex trên chuỗi | `TicketEventId = 7` |
| Đếm "câu log này xuất hiện bao nhiêu lần" | Khó (mỗi giá trị một chuỗi) | Nhóm theo `@mt` |
| Đọc bằng mắt | Dễ | Cần công cụ (Seq, Kibana) |

```mermaid
flowchart LR
    C["Code: ILogger.LogInformation"] --> S["Serilog: lọc level, enrich"]
    S --> K1["Console - chữ cho người"]
    S --> K2["File .clef - JSON cho máy"]
    S --> K3["Seq - tìm, lọc trên web"]
```

---

## 2. ILogger và Serilog

### 2.1 Ai làm gì

| | Là gì | Ai dùng |
|---|---|---|
| `ILogger<T>` (`Microsoft.Extensions.Logging.Abstractions`) | **Interface** ghi log của .NET | Code app: service, endpoint, handler |
| Serilog | **Phần thực hiện**: lọc level, định dạng, ghi ra đâu (sink) | Chỉ `Program.cs` + `appsettings.json` |

`AddSerilog(...)` **thay** phần xử lý phía sau `ILogger<T>` → code app không đổi một dòng. Clean Architecture: Application chỉ tham chiếu `Microsoft.Extensions.Logging.Abstractions`; đổi sang NLog / OpenTelemetry = sửa `Program.cs`; test truyền `NullLogger<T>.Instance`.

```mermaid
flowchart LR
    APP["Application: OrganizerEventService"] -- "ILogger of T" --> MEL["Microsoft.Extensions.Logging"]
    MEL -- "AddSerilog" --> SER["Serilog pipeline"]
    SER --> SINK["Console / File / Seq"]
```

### 2.2 API cơ bản của `ILogger`

```csharp
public class OrganizerEventService(ILogger<OrganizerEventService> logger)
{
    public void Demo(Guid id, Exception ex)
    {
        logger.LogInformation("Event {TicketEventId} published", id);
        logger.LogWarning("Cache invalidation failed for {TicketEventId}", id);
        logger.LogError(ex, "Payment for order {OrderId} failed", id);     // exception là tham số ĐẦU
        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("Expensive dump {Dump}", BuildDump());          // chỉ tính khi Debug bật
        }
    }
}
```

- Category = tên đầy đủ của `T` → thành property `SourceContext`, dùng cho `Override` theo namespace.
- File có cả `using Serilog;` và `using Microsoft.Extensions.Logging;` → `ILogger` mơ hồ (CS0104) → alias `using ILogger = Microsoft.Extensions.Logging.ILogger;`.

---

## 3. Message template

### 3.1 Cú pháp

```csharp
logger.LogInformation("Published event {TicketEventId} by {UserId}", id, sub);   // ✅ template + giá trị
logger.LogInformation($"Published event {id} by {sub}");                         // ❌ nội suy chuỗi
```

| Viết | Kết quả trong JSON |
|---|---|
| `LogInformation("Event {TicketEventId} published", id)` | `"TicketEventId": "..."` — lọc được |
| `LogInformation($"Event {id} published")` | chỉ `@mt` chuỗi đã ghép — **không** property |
| `"Order {Order}", order` | `"Order": "{ Id = 7, ... }"` (`ToString()`) |
| `"Order {@Order}", order` | `"Order": {"Id":7,...}` (destructure) |

**Ví dụ** — `order = new { Id = 7, Seats = new[] { "A1" } }`:

```json
{"@mt":"Order {Order}","Order":"{ Id = 7, Seats = System.String[] }"}
{"@mt":"Order {@Order}","Order":{"Id":7,"Seats":["A1"]}}
```

### 3.2 Quy tắc

- Giá trị điền theo **thứ tự**, không theo tên biến.
- Tên property PascalCase, **cố định** ở mọi chỗ (`TicketEventId` ở đâu cũng vậy) — tên property là "API" của log.
- Không đặt `{EventId}` — trùng `EventId` của `ILogger` (Kestrel ghi `"EventId":{"Id":14,"Name":"ListeningOnAddress"}`) → dùng `TicketEventId`.
- `$"..."`: mất property, mỗi giá trị một `@mt` khác (không nhóm được), ghép chuỗi kể cả khi level đang tắt. Analyzer `CA2254` nhắc template phải là hằng.
- Chỉ `@` object nhỏ, không chứa mật khẩu, token, dữ liệu cá nhân.

---

## 4. LoggerMessage source generator

### 4.1 Cú pháp

```csharp
internal static partial class EventsLog
{
    [LoggerMessage(EventId = 1004, Level = LogLevel.Information,
        Message = "Event {TicketEventId} published by organizer {OrganizerId}")]
    public static partial void EventPublished(this ILogger logger, Guid ticketEventId, string organizerId);

    [LoggerMessage(EventId = 1006, Level = LogLevel.Warning,
        Message = "Organizer {OrganizerId} requested event {TicketEventId} that is missing or not theirs")]
    public static partial void EventNotOwned(this ILogger logger, Guid ticketEventId, string organizerId);
}

_logger.EventPublished(eventId, organizerSub);
```

Tham số khớp placeholder **theo tên** (không phân biệt hoa thường), nên thứ tự tham số có thể khác thứ tự trong câu. Tham số kiểu `Exception` được hiểu là exception của log:

```csharp
[LoggerMessage(EventId = 3001, Level = LogLevel.Error, Message = "Payment for order {OrderId} failed")]
public static partial void PaymentFailed(this ILogger logger, Exception exception, Guid orderId);
// JSON: "@l":"Error","@x":"System.TimeoutException: ...","OrderId":"...","EventId":{"Id":3001,"Name":"PaymentFailed"}
```

### 4.2 Hơn `LogInformation` ở đâu

| | `LogInformation("...", a, b)` | `[LoggerMessage]` |
|---|---|---|
| Hiệu năng | Tạo `object[]`, boxing `Guid` / `int`, parse template | Code sinh sẵn, kiểm level trước, không boxing |
| Sai tham số | Lộ lúc chạy | **Lỗi biên dịch** |
| Tổ chức | Câu log rải rác | Một chỗ cho cả module, tên property thống nhất |
| `EventId` | Thường bỏ trống | Mã cố định → lọc `EventId.Id = 1004` kể cả khi câu chữ đổi |

Analyzer `CA1848` gợi ý chuyển sang cách này. IDE báo CS8795 mà `dotnet build` không lỗi → restart language server (generator cũ).

---

## 5. Level

### 5.1 Thứ tự và tên

| Serilog | `Microsoft.Extensions.Logging` | Viết tắt Console |
|---|---|---|
| `Verbose` | `Trace` | `VRB` |
| `Debug` | `Debug` | `DBG` |
| `Information` | `Information` | `INF` |
| `Warning` | `Warning` | `WRN` |
| `Error` | `Error` | `ERR` |
| `Fatal` | `Critical` | `FTL` |

`MinimumLevel` = mức **thấp nhất** được ghi; thấp hơn bị bỏ ngay.

### 5.2 Chọn level

| Level | Dùng cho |
|---|---|
| `Debug` | Thông tin cho dev (SQL của EF), tắt ở production |
| `Information` | Sự kiện nghiệp vụ, luồng bình thường; **404 / 400 cũng là `Information`** |
| `Warning` | Bất thường nhưng tự xử lý được: xóa cache lỗi, retry lần 1, lỗi nghiệp vụ đã xử lý |
| `Error` | Thao tác thất bại cần người xem: 500, hết retry |
| `Fatal` | App không chạy được: lỗi lúc khởi động |

Ranh giới `Warning` / `Error` = hệ thống **có tự xử lý được không**. Lỗi do người dùng không phải `Error` (báo động giả che lỗi thật). Production: code mình `Information`, framework `Microsoft.*` `Warning`.

---

## 6. Cấu hình Serilog

### 6.1 Package

```powershell
dotnet add package Serilog.AspNetCore --version 10.0.0              # Console, File, Compact, Settings.Configuration
dotnet add package Serilog.Sinks.Seq --version 9.1.0
dotnet add package Serilog.Enrichers.Environment --version 3.0.1    # WithMachineName
dotnet add package Microsoft.Extensions.Logging.Abstractions        # tầng Application: chỉ interface
```

### 6.2 `Program.cs` — bootstrap + đọc cấu hình

Serilog thật dựng từ `appsettings.json` → lỗi xảy ra **trước khi** đọc xong cấu hình (thiếu connection string) không có ai ghi. Giải pháp: hai giai đoạn.

```csharp
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();                  // 1. logger tạm, chỉ Console

try
{
    var builder = WebApplication.CreateBuilder(args);
    builder.Services.AddSerilog((services, lc) => lc
        .ReadFrom.Configuration(builder.Configuration)    // 2. logger thật theo appsettings
        .ReadFrom.Services(services));
    // ...
    app.Run();
}
catch (Exception ex) { Log.Fatal(ex, "Application terminated unexpectedly"); }
finally { Log.CloseAndFlush(); }               // đẩy nốt log trong bộ đệm trước khi thoát
```

Lỗi lúc khởi động chỉ ra **Console** (logger tạm), không vào file — sink File chưa được dựng.

```mermaid
sequenceDiagram
    participant M as Main
    participant B as Bootstrap logger - Console
    participant R as Logger thật - Console, File, Seq
    M->>B: CreateBootstrapLogger
    M->>M: CreateBuilder, đọc appsettings
    alt lỗi trước khi dựng xong
        M->>B: Log.Fatal - chỉ ra Console
    else dựng xong
        M->>R: AddSerilog thay thế bootstrap
        M->>R: app.Run - mọi log đi qua đây
    end
    M->>R: finally CloseAndFlush
```

### 6.3 `appsettings.json`

```json
"Serilog": {
  "MinimumLevel": { "Default": "Information", "Override": { "Microsoft.AspNetCore": "Warning" } },
  "Enrich": [ "FromLogContext", "WithMachineName" ],
  "Properties": { "Application": "TicketHub" },
  "WriteTo": [
    { "Name": "Console", "Args": { "outputTemplate": "[{Timestamp:HH:mm:ss} {Level:u3}] ({CorrelationId}) {Message:lj}{NewLine}{Exception}" } },
    { "Name": "File", "Args": { "path": "logs/log-.clef", "rollingInterval": "Day",
        "formatter": "Serilog.Formatting.Compact.CompactJsonFormatter, Serilog.Formatting.Compact" } },
    { "Name": "Seq", "Args": { "serverUrl": "http://localhost:5341" } }
  ]
}
```

`Override` theo **namespace** của nơi ghi (`SourceContext`): code TicketHub từ `Information`, ASP.NET Core từ `Warning`.

Development chỉ override level, **không** khai báo lại `WriteTo` (mảng gộp theo vị trí):

```json
"Serilog": { "MinimumLevel": { "Override": { "Microsoft.EntityFrameworkCore.Database.Command": "Information" } } }
```

Section `"Logging": { "LogLevel": ... }` **không còn tác dụng** khi dùng Serilog → xóa.

### 6.4 Cấu hình bằng code (tương đương)

```csharp
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .Enrich.WithProperty("Application", "TicketHub")
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}")
    .WriteTo.File(new CompactJsonFormatter(), "logs/log-.clef", rollingInterval: RollingInterval.Day)
    .CreateLogger();
```

`{Properties:j}` trong `outputTemplate` in mọi property còn lại dạng JSON — tiện khi dev.

---

## 7. Sink và định dạng

### 7.1 Sink

| Sink | Định dạng | Cho ai |
|---|---|---|
| Console | Chữ `[11:18:19 INF] ...` | Người đọc khi dev; container → stdout cho hạ tầng gom |
| File | JSON mỗi dòng một log (`CompactJsonFormatter`) | Máy đọc: `grep`, `jq`, công cụ gom log |
| Seq | HTTP, gửi theo **lô**, chạy nền | Tìm / lọc trên web |

Sink mạng sập → app vẫn chạy, log **mất âm thầm**. Dò lỗi cấu hình sink: `Serilog.Debugging.SelfLog.Enable(Console.Error);`.

### 7.2 File JSON — `CompactJsonFormatter`

| Field | Nghĩa |
|---|---|
| `@t` | Thời điểm UTC |
| `@mt` | Message template (chưa điền giá trị) |
| `@l` | Level — **không có** = `Information` |
| `@x` | Exception (stack trace) |
| `@tr` / `@sp` | Trace id / span id (W3C) |
| còn lại | Property: `TicketEventId`, `SourceContext`, `RequestPath`… |

Muốn thêm câu đã điền giá trị (`@m`) → `RenderedCompactJsonFormatter`.

```json
{"@t":"2026-11-12T03:34:36.21Z","@mt":"Payment for order {OrderId} failed","@l":"Error","@x":"System.TimeoutException: gateway","OrderId":"...","SourceContext":"Demo"}
```

- `rollingInterval: Day` → `log-20261111.clef`, giữ 31 file (`retainedFileCountLimit`). Đuôi `.clef`, **không** `.json` (Web SDK chép `*.json` sang `bin/`).
- Đường dẫn tương đối tính theo **working directory** (`dotnet run --project` = thư mục project).
- File bị process khác giữ → Serilog ghi sang `_001`; muốn ghi chung thì `"shared": true` (chậm hơn).

---

## 8. Request logging

ASP.NET Core mặc định ghi 5–10 dòng `Information` mỗi request → tắt bằng `Override: Microsoft.AspNetCore = Warning`, thay bằng **một dòng** tóm tắt lúc request kết thúc:

```text
HTTP GET /api/events responded 200 in 22.2483 ms
```

Property: `RequestMethod`, `RequestPath`, `StatusCode`, `Elapsed`. Level tự chọn: **5xx hoặc exception → `Error`**, còn lại (kể cả 404) `Information`.

```csharp
app.UseSerilogRequestLogging(options =>
{
    options.EnrichDiagnosticContext = (diagnostic, http) =>
    {
        var userId = http.User.FindFirst("sub")?.Value;
        if (userId != null) { diagnostic.Set("UserId", userId); }
    };
});
```

- Callback chạy **lúc request kết thúc** → đọc được `http.User` dù `UseSerilogRequestLogging` đứng trước `UseAuthentication`.
- `EnrichDiagnosticContext` chỉ gắn vào **dòng tóm tắt**; muốn mọi dòng có thì mở scope.

---

## 9. Enricher và scope

### 9.1 Ba cách gắn property tự động

| Cách | Gắn gì | Phạm vi |
|---|---|---|
| `"Properties": { "Application": "TicketHub" }` | Giá trị cố định | Mọi log — phân biệt app khi nhiều service chung một Seq |
| `"Enrich": ["WithMachineName"]` | Tên máy | Mọi log — biết từ instance nào |
| `"Enrich": ["FromLogContext"]` + `BeginScope` / `LogContext.PushProperty` | Giá trị theo **ngữ cảnh** | Chỉ log ghi **bên trong** scope |

### 9.2 Scope

```csharp
using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = id }))
{
    await next(context);      // mọi log trong phần còn lại của request mang CorrelationId
}

using (logger.BeginScope("Order {OrderId}", 42))
{
    logger.LogInformation("Reserved {Quantity} tickets", 2);
    // JSON: "Quantity":2,"OrderId":42,"Scope":["Order 42"]
}

using (LogContext.PushProperty("CorrelationId", "abc"))   // API riêng của Serilog
{
    Log.Information("...");
}
```

`BeginScope` là API của `ILogger` (không phụ thuộc Serilog). Scope lưu trong `AsyncLocal` → **chảy theo `async`** xuống mọi tầng, kết thúc khi ra khỏi `using` → service không cần nhận id qua tham số.

### 9.3 Enricher tự viết

```csharp
public class ReleaseEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("Release", "1.4.2"));
    }
}

new LoggerConfiguration().Enrich.With<ReleaseEnricher>();
```

Không enrich header `Authorization`, body, mật khẩu, email — kho log thành nơi rò rỉ dữ liệu. Chỉ enrich id (`UserId` = `sub`).

---

## 10. Correlation id và TraceId

### 10.1 Middleware correlation id

Nhiều request song song → log xen kẽ; cần một id chung để lọc "mọi log của request lỗi" và trả về client để báo lỗi.

```csharp
// trong CorrelationIdMiddleware.InvokeAsync
var correlationId = context.Request.Headers[HeaderName].FirstOrDefault();
if (!IsValid(correlationId)) { correlationId = Guid.NewGuid().ToString("N"); }
context.Response.Headers[HeaderName] = correlationId;
using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = correlationId }))
{
    await next(context);
}
// IsValid: không rỗng, ≤ 64 ký tự, chỉ char.IsAsciiLetterOrDigit / '-' / '_'
```

Không chép nguyên header của client vào log (chuỗi rất dài, ký tự xuống dòng → log injection) → kiểm độ dài + ký tự, sai thì sinh mới.

### 10.2 Thứ tự pipeline

Pipeline chạy từ ngoài vào trong rồi quay ra; scope chỉ phủ những gì chạy **bên trong** middleware mở nó.

```csharp
app.UseMiddleware<CorrelationIdMiddleware>();          // 1. ngoài cùng: scope CorrelationId
app.UseSerilogRequestLogging(options =>                // 2. một dòng / request
{
    options.EnrichDiagnosticContext = (diagnostic, http) =>
    {
        var userId = http.User.FindFirst("sub")?.Value;
        if (userId != null) { diagnostic.Set("UserId", userId); }
        var routeValues = http.Features.Get<IExceptionHandlerFeature>()?.RouteValues ?? http.Request.RouteValues;
        if (routeValues.TryGetValue("id", out var id) && id != null) { diagnostic.Set("TicketEventId", id); }
    };
});
app.UseExceptionHandler();                             // 3.
app.UseAuthentication();
app.UseAuthorization();
```

```mermaid
flowchart LR
    R["Request"] --> C["CorrelationIdMiddleware - mở scope"]
    C --> L["UseSerilogRequestLogging"]
    L --> X["UseExceptionHandler"]
    X --> A["Auth"]
    A --> E["Endpoint, service"]
    E -. "quay ra" .-> X
    X -. "quay ra" .-> L
    L -. "ghi dòng tóm tắt - VẪN trong scope" .-> C
```

Đặt `CorrelationIdMiddleware` **sau** `UseSerilogRequestLogging` → dòng tóm tắt ghi khi scope đã đóng → **mất** `CorrelationId`; log trong endpoint vẫn có; `@tr` thì cả hai đều có.

### 10.3 TraceId — W3C Trace Context

ASP.NET Core tạo cho mỗi request một `Activity` theo chuẩn **W3C Trace Context**; Serilog ghi ra `@tr` / `@sp`. Request đến kèm header `traceparent` → .NET **dùng lại trace-id**; `HttpClient` tự gửi `traceparent` cho service tiếp theo.

```text
traceparent: 00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01
             │  │                                │                └ flags (01 = sampled)
             │  └ trace-id (32 hex, chung cả chuỗi) └ parent span-id (16 hex)
             └ version
```

```csharp
var traceId = Activity.Current?.TraceId.ToString();    // 0af7651916cd43dd8448eb211c80319c
var requestId = http.TraceIdentifier;                   // id nội bộ của Kestrel, khác trace-id
```

```mermaid
sequenceDiagram
    participant C as Client
    participant T as TicketHub API
    participant P as Payment service
    C->>T: POST /orders + X-Correlation-Id abc
    Note over T: Activity mới - trace-id 0af7...
    T->>P: HttpClient tự gửi traceparent 00-0af7...-span-01
    Note over P: dùng lại trace-id 0af7... - log @tr giống T
    P-->>T: 200
    T-->>C: 201 + X-Correlation-Id abc
```

| | TraceId (`@tr`) | `X-Correlation-Id` |
|---|---|---|
| Ai tạo | .NET (W3C Trace Context) | Middleware tự viết |
| Phủ | Mọi log của request, kể cả middleware ngoài cùng | Chỉ trong scope |
| Sang service khác | `HttpClient` tự gửi `traceparent` | Tự thêm header (`DelegatingHandler`) |
| Hướng | OpenTelemetry, distributed tracing | Cho client, bộ phận hỗ trợ, hệ thống cũ |

### 10.4 Chuyển correlation id sang service khác

```csharp
public class CorrelationIdHandler(IHttpContextAccessor accessor) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var correlationId = accessor.HttpContext?.Response.Headers["X-Correlation-Id"].ToString();
        if (!string.IsNullOrEmpty(correlationId))
        {
            request.Headers.TryAddWithoutValidation("X-Correlation-Id", correlationId);
        }

        return base.SendAsync(request, cancellationToken);
    }
}

builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<CorrelationIdHandler>();
builder.Services.AddHttpClient("payment").AddHttpMessageHandler<CorrelationIdHandler>();
```

Qua message queue: tự đặt id vào header / thuộc tính của message.

---

## 11. Exception có ngữ cảnh

### 11.1 Exception đi qua pipeline (.NET 10)

```text
CorrelationIdMiddleware          ← scope CorrelationId
  UseSerilogRequestLogging       ← dòng tóm tắt (đọc IDiagnosticContext)
    UseExceptionHandler          ← gọi lần lượt các IExceptionHandler đã đăng ký
      endpoint → service         ← scope nghiệp vụ — đóng khi exception bay ra
```

| Trường hợp | Log tự có |
|---|---|
| Lỗi nghiệp vụ, `IExceptionHandler` trả `true` (400) | **Không có dòng exception nào** — .NET 10 không log exception đã được handler xử lý |
| Lỗi chưa xử lý (500) | `ExceptionHandlerMiddleware` ghi `Error` + exception, có `CorrelationId` nhưng **mất** scope trong service; dòng tóm tắt 500 **không** kèm exception |
| Bình thường | Log nghiệp vụ + dòng tóm tắt |

Một dòng log chỉ nhận ngữ cảnh của các scope **bao quanh chỗ ghi**, không phải chỗ exception xảy ra.

### 11.2 Gom exception + ngữ cảnh về một dòng

```csharp
builder.Services.AddExceptionHandler<DomainExceptionHandler>();     // 400 / 409: tự LogWarning
builder.Services.AddExceptionHandler<UnhandledExceptionHandler>();  // đăng ký CUỐI

public class UnhandledExceptionHandler(IDiagnosticContext diagnosticContext) : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        diagnosticContext.SetException(exception);   // exception lên dòng tóm tắt
        return ValueTask.FromResult(false);          // để handler mặc định trả 500
    }
}
```

```csharp
// trong DomainExceptionHandler, khi status != 0
logger.LogWarning("{Title}: {Reason}", title, exception.Message);
```

- Handler trả `true` → .NET 10 **không** log exception → handler phải tự `LogWarning("{Title}: {Reason}", ...)`.
- Log của `ExceptionHandlerMiddleware` có `CorrelationId` nhưng mất ngữ cảnh trong service (scope đã đóng).
- Log exception **một lần** ở handler, không log-and-rethrow.
- `UseExceptionHandler` **xóa route values** trước khi gọi handler → đọc `IExceptionHandlerFeature.RouteValues` (mục 10.2).
- `IDiagnosticContext` là của Serilog → chỉ dùng ở tầng Api.

**Ví dụ** — dòng tóm tắt sau khi làm đủ:

```text
[ERR] (c-crash) HTTP POST /events/7/publish responded 500 in 0.4 ms
System.TimeoutException: Redis timeout
   at ...
```

kèm `TicketEventId`, `UserId`, `CorrelationId`, `@x` trên **một** dòng. `ExceptionHandlerMiddleware` vẫn ghi dòng riêng → hai dòng `Error`; muốn bỏ thì override level `Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware` lên `Fatal` (tùy chọn).

---

## 12. Log cái gì, ở tầng nào

| Tầng | Ghi gì | Ví dụ |
|---|---|---|
| Request logging | Mỗi request một dòng: method, path, status, thời gian, `UserId`, `CorrelationId`, exception nếu 500 | `HTTP POST /api/organizer/events/{id}/publish responded 204 in 28 ms` |
| Application (service) | **Sự kiện nghiệp vụ** sau khi lưu thành công | `Event X published by organizer Y` (1004) |
| Application | Tín hiệu bảo mật / bất thường | `EventNotOwned` (1006, `Warning`) |
| Exception handler | Lỗi đã xử lý → `Warning`; 500 → exception lên dòng tóm tắt | `Business rule violated: Only a draft event can be edited` |

- Không log ở từng endpoint ("Start X" / "End X") — request logging đã có.
- Không log-and-rethrow: một lỗi thành 3–4 dòng `Error`, đếm lỗi sai. Tầng dưới thêm ngữ cảnh bằng scope / `IDiagnosticContext` hoặc bọc exception mới (`throw new XyzException("...", ex)`).

---

## 13. Seq

```powershell
docker run -d --name tickethub-seq -e ACCEPT_EULA=Y -e SEQ_FIRSTRUN_NOAUTHENTICATION=true -p 8081:80 -p 5341:5341 datalust/seq:latest
```

`8081` = giao diện web http://localhost:8081, `5341` = cổng nhận log. Miễn phí cho một người khi dev. Seq tắt → app vẫn chạy, log Seq mất âm thầm.

| Muốn tìm | Câu lọc Seq |
|---|---|
| Mọi log của một request | `CorrelationId = 'abc-123'` |
| Theo prefix | `CorrelationId like 'b37-%'` |
| Một sự kiện, chỉ Warning | `TicketEventId = '...' and @Level = 'Warning'` |
| Lỗi server | `StatusCode >= 500` |
| Một loại log `[LoggerMessage]` | `EventId.Id = 1004` |
| Có exception | `Has(@Exception)` |
| Đếm theo status | `select count(*) from stream group by StatusCode` |

Seq, Elasticsearch + Kibana, Grafana Loki cùng vai trò: kho gom log tập trung. Production thường ghi Console → hạ tầng gom về kho.

---

## 14. MongoDB

### 14.1 Khái niệm

| PostgreSQL | MongoDB |
|---|---|
| Database → bảng → dòng | Database → **collection** → **document** (BSON) |
| `CREATE TABLE` trước | Collection **tự tạo** khi ghi lần đầu; không schema |
| Khóa chính tự chọn | `_id` bắt buộc, mặc định `ObjectId` (12 byte: 4 byte thời gian + 5 byte ngẫu nhiên + 3 byte bộ đếm) |
| `WHERE attrs->>'genre' = 'rock'` | `Filter.Eq("attrs.genre", "rock")` — chấm vào field lồng |
| `JOIN` | Nhúng (embed) document con, hoặc `$lookup` trong aggregation |
| `EXPLAIN`: Seq Scan / Index Scan | `explain()`: **`COLLSCAN`** / **`IXSCAN`** |
| `SET sold = sold + 1` | `Update.Inc("sold", 1)` — nguyên tử trên 1 document |
| Transaction luôn có | Có từ 4.0 nhưng chỉ **replica set** / sharded cluster |

**BSON** = JSON nhị phân có thêm kiểu: `ObjectId`, `Date`, `Int32` / `Int64` / `Double` / `Decimal128`, binary. Một document tối đa **16 MB**.

### 14.2 Embed hay reference

| | Embed (lồng) | Reference (lưu `_id`) |
|---|---|---|
| Ví dụ | Sự kiện + mảng hạng vé | Đơn trỏ tới khách bằng `customerId` |
| Đọc | Một lần là đủ | Nhiều lần / `$lookup` |
| Cập nhật | Nguyên tử trong một document | Nhiều document → cần transaction |
| Hợp khi | Con luôn đọc cùng cha, số lượng có giới hạn | Con lớn / tăng không giới hạn, dùng chung |

Thiết kế theo **cách đọc**: gom thứ đọc cùng nhau vào một document. Dữ liệu cần ràng buộc chéo nhiều document (giữ vé + tạo đơn + trừ tồn kho) → relational dễ hơn.

### 14.3 Driver .NET — kết nối và ghi / đọc

```csharp
var client = new MongoClient("mongodb://localhost:27017");     // singleton, an toàn đa luồng
var db = client.GetDatabase("lab37");
var raw = db.GetCollection<BsonDocument>("events");
await raw.InsertManyAsync(docs);
var rock = Builders<BsonDocument>.Filter.Eq("attrs.genre", "rock");
var count = await raw.CountDocumentsAsync(rock);
var one = await raw.Find(rock).FirstAsync();
var byId = Builders<BsonDocument>.Filter.Eq("_id", one["_id"]);
var result = await raw.UpdateOneAsync(byId, Builders<BsonDocument>.Update.Inc("sold", 2));   // MatchedCount / ModifiedCount
var typed = db.GetCollection<EventDoc>("events");                                           // [BsonIgnoreExtraElements], [BsonElement("title")]
var hue = await typed.Find(e => e.City == "Huế").Limit(2).ToListAsync();
```

```csharp
[BsonIgnoreExtraElements]                         // bỏ qua field class không khai báo
public class EventDoc
{
    public ObjectId Id { get; set; }              // tự ánh xạ _id
    [BsonElement("title")] public string Title { get; set; } = "";
    [BsonElement("city")] public string City { get; set; } = "";
    [BsonElement("sold")] public int Sold { get; set; }
}
```

### 14.4 Filter

```csharp
var f = Builders<BsonDocument>.Filter;
f.And(f.Eq("city", "Huế"), f.Gte("attrs.ageLimit", 18));
f.Or(f.Lt("sold", 3), f.Eq("city", "Huế"));
f.In("city", new[] { "Huế", "Hà Nội" });
f.Exists("attrs.genre");
f.Regex("title", new BsonRegularExpression("^Concert"));
f.Empty;                                                       // mọi document
```

| C# | mongosh | SQL |
|---|---|---|
| `Eq("city", "Huế")` | `{ city: "Huế" }` | `city = 'Huế'` |
| `Gte("sold", 3)` | `{ sold: { $gte: 3 } }` | `sold >= 3` |
| `In("city", [...])` | `{ city: { $in: [...] } }` | `city in (...)` |
| `Or(a, b)` | `{ $or: [a, b] }` | `a or b` |
| `Exists("x")` | `{ x: { $exists: true } }` | `attrs ? 'x'` (jsonb) |
| `Eq("tags", "live")` | `{ tags: "live" }` | phần tử trong mảng (`attrs @> ...`) |

### 14.5 Sort, phân trang, projection, LINQ

```csharp
var page = await raw.Find(f.Empty)
    .Sort(Builders<BsonDocument>.Sort.Descending("sold"))
    .Skip(20)
    .Limit(10)
    .Project(Builders<BsonDocument>.Projection.Include("title").Exclude("_id"))
    .ToListAsync();                                             // [{ "title" : "Concert A" }, ...]

var top = await typed.Find(e => e.Sold > 3).SortByDescending(e => e.Sold).ToListAsync();
var n = await typed.AsQueryable().Where(e => e.City == "Hà Nội").CountAsync();   // using MongoDB.Driver.Linq;
```

`CountAsync` / `ToListAsync` trên `AsQueryable()` nằm ở `MongoDB.Driver.Linq` — trùng tên với extension của EF Core nếu cùng file có `using Microsoft.EntityFrameworkCore;` (CS0121).

### 14.6 Update operators

| Toán tử | C# | Tác dụng |
|---|---|---|
| `$set` | `Update.Set("region", "Bắc")` | Gán field |
| `$unset` | `Update.Unset("draft")` | Xóa field |
| `$inc` | `Update.Inc("sold", 1)` | Cộng / trừ nguyên tử |
| `$push` | `Update.Push("tags", "hn")` | Thêm vào mảng |
| `$pull` | `Update.Pull("tags", "hn")` | Xóa khỏi mảng |
| `$addToSet` | `Update.AddToSet("tags", "hn")` | Thêm nếu chưa có |
| `$setOnInsert` | `Update.SetOnInsert("city", "Cần Thơ")` | Chỉ gán khi upsert tạo mới |

```csharp
var u = Builders<BsonDocument>.Update;
await raw.UpdateManyAsync(f.Eq("city", "Hà Nội"), u.Set("region", "Bắc").Push("tags", "hn").Unset("draft"));
await raw.UpdateOneAsync(f.Eq("title", "New"), u.Set("sold", 0).SetOnInsert("city", "Cần Thơ"),
    new UpdateOptions { IsUpsert = true });                    // không có thì tạo, UpsertedId != null

// Trừ tồn kho có điều kiện — nguyên tử, không bán quá
var take = await raw.UpdateOneAsync(f.And(byId, f.Gte("available", 2)), u.Inc("available", -2));
// take.ModifiedCount == 0 → không đủ vé

var after = await raw.FindOneAndUpdateAsync(byId, u.Inc("sold", 1),
    new FindOneAndUpdateOptions<BsonDocument> { ReturnDocument = ReturnDocument.After });

await raw.ReplaceOneAsync(byId, newDoc);       // thay cả document
await raw.DeleteOneAsync(byId);                // DeleteManyAsync(filter) xóa nhiều
```

- 100 lệnh `Inc("sold", 1)` song song trên document `sold = 2` → **102**: `$inc` nguyên tử, khác "đọc → cộng → ghi" ở app.
- `_id` không tồn tại → `MatchedCount = 0`, **không lỗi** → code phải tự kiểm.

### 14.7 mongosh

```powershell
docker run -d --name lab37-mongo -p 27017:27017 mongo:8
docker exec lab37-mongo mongosh lab37 --quiet --eval "db.events.find({'attrs.genre':'rock'}).explain().queryPlanner.winningPlan"
docker exec lab37-mongo mongosh lab37 --quiet --eval "db.events.createIndex({'attrs.genre':1})"
```

```javascript
db.events.find({ city: { $in: ["Huế", "Hà Nội"] }, sold: { $gte: 3 } }, { title: 1, _id: 0 })
db.events.find({ $or: [{ sold: { $lt: 3 } }, { "attrs.genre": "rock" }] }).sort({ sold: -1 }).limit(5)
db.events.updateOne({ title: "Concert A" }, { $inc: { sold: 2 }, $set: { status: "hot" }, $push: { tags: "new" } })
db.events.deleteMany({ sold: { $lt: 3 } })
db.events.aggregate([{ $group: { _id: "$city", total: { $sum: "$sold" } } }, { $sort: { total: -1 } }])
db.events.getIndexes()
```

### 14.8 Index và explain

```csharp
await raw.Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(
    Builders<BsonDocument>.IndexKeys.Ascending("city").Descending("sold")));            // tên: city_1_sold_-1
await raw.Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(
    Builders<BsonDocument>.IndexKeys.Ascending("title"), new CreateIndexOptions { Unique = true }));
await raw.Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(
    Builders<BsonDocument>.IndexKeys.Ascending("createdAt"), new CreateIndexOptions { ExpireAfter = TimeSpan.FromDays(30) }));   // TTL
```

| Index | Dùng cho |
|---|---|
| Single / compound | Lọc, sort theo đường dẫn bất kỳ (`attrs.genre`) |
| Unique | Trùng → `MongoWriteException`, `WriteError.Category = DuplicateKey` |
| TTL | Tự xóa document sau thời gian (session, log tạm) |
| Text | Tìm văn bản đơn giản (không bằng Elasticsearch) |

`explain("executionStats")`: plan `FETCH` ← `IXSCAN` là dùng index; `COLLSCAN` là đọc cả collection; xem `totalDocsExamined` so với `nReturned`.

### 14.9 Aggregation

```csharp
var byCity = await raw.Aggregate()
    .Match(f.Exists("city"))
    .Group(new BsonDocument { { "_id", "$city" }, { "total", new BsonDocument("$sum", "$sold") } })
    .Sort(new BsonDocument("total", -1))
    .ToListAsync();
// [{ "_id" : "Hà Nội", "total" : 11 }, { "_id" : "Huế", "total" : 6 }]
```

| Stage | SQL tương ứng |
|---|---|
| `$match` | `WHERE` |
| `$group` | `GROUP BY` |
| `$sort`, `$limit`, `$skip` | `ORDER BY`, `LIMIT`, `OFFSET` |
| `$project` | Chọn cột |
| `$lookup` | `LEFT JOIN` |
| `$unwind` | Bung mảng thành nhiều dòng |

### 14.10 Transaction cần replica set

Transaction nhiều document dựa vào **oplog** — thứ replica set dùng để đồng bộ. Server đơn lẻ (container `mongo:8` mặc định) → `NotSupportedException: Standalone servers do not support transactions.`

```csharp
using var session = await client.StartSessionAsync();
await session.WithTransactionAsync(async (s, ct) =>
{
    await orders.InsertOneAsync(s, order, cancellationToken: ct);
    await inventory.UpdateOneAsync(s, filter, update, cancellationToken: ct);
    return true;
});
```

Replica set một node để thử: chạy `mongo:8 --replSet rs0`, `rs.initiate()`, chuỗi kết nối thêm `directConnection=true` → `Abort` hủy cả hai thao tác, `Commit` lưu.

### 14.11 Schema lúc đọc và schema validation

- Sai tên field (`attrs.agelimit`) → **0** kết quả, không lỗi (phân biệt hoa thường).
- Document `"ageLimit": "mười tám"` **ghi thành công**; đọc bằng class `int? AgeLimit` → `FormatException` **lúc đọc**.
- Giữ cấu trúc ở database bằng `$jsonSchema`:

```javascript
db.createCollection("orders", { validator: { $jsonSchema: {
  bsonType: "object", required: ["customerId", "total"],
  properties: { total: { bsonType: ["int", "double", "decimal"], minimum: 0 } } } } })
db.orders.insertOne({ customerId: "u1", total: "abc" })   // MongoServerError: Document failed validation
```

### 14.12 MongoDB và PostgreSQL `jsonb`

| | PostgreSQL + `jsonb` | MongoDB |
|---|---|---|
| Phần cố định | Cột thường + ràng buộc + `JOIN` | Cũng là document |
| Index trong JSON | GIN chỉ phục vụ `@>`, `?`; muốn `->>` phải index biểu thức | Index đường dẫn bất kỳ tự nhiên |
| Cập nhật từng field | `jsonb_set` (ghi lại cả giá trị) | `$set` / `$inc` nguyên tử |
| Transaction nhiều bản ghi | Luôn có | Chỉ replica set / cluster, tốn hơn |
| Scale ngang | Khó (extension) | Sharding sẵn |
| TicketHub | **Lõi**: sự kiện, vé, đơn, thanh toán | Chỉ khi có nhu cầu đo được: snapshot đọc cả cụm, audit, nội dung đổi hình dạng liên tục |

Sai tên field → 0 kết quả, không lỗi · sai kiểu → `FormatException` lúc đọc · `_id` không tồn tại → `MatchedCount = 0`, không lỗi.

---

## 15. Bẫy hay gặp

- **`$"..."` trong log** — mất property → message template ([README 4.A](README.md))
- **Sửa `Logging:LogLevel`** — vô tác dụng → `Serilog:MinimumLevel` ([4.B](README.md))
- **Đường dẫn file log tương đối** — chạy dạng service rơi vào thư mục lạ → đường dẫn tuyệt đối theo môi trường, container ghi Console ([4.C](README.md))
- **`WriteTo` ở Development** — gộp theo vị trí, không thay thế → chỉ override level ([4.D](README.md))
- **Không bootstrap logger / quên `CloseAndFlush`** — chết lúc khởi động không để lại dấu vết, mất log cuối ([4.E](README.md))
- **`AddSerilog()` không tham số + bootstrap không sink** — không log gì ([4.F](README.md))
- **Log `.json` trong project** — bị chép vào `bin/` → `.clef` ([4.G](README.md))
- **Hai process ghi một file** — log rải sang `_001` → mỗi instance một đường dẫn hoặc `"shared": true` ([4.H](README.md))
- **`{EventId}`** — trùng `EventId` của `ILogger` → `TicketEventId` ([4.I](README.md))
- **Correlation middleware đặt sau request logging** — dòng tóm tắt mất id ([4.J](README.md))
- **Log quá nhiều / sai level** — 404 ghi `Error` → báo động giả ([4.K](README.md))
- **Tin header client** — log injection → whitelist + giới hạn độ dài ([4.L](README.md))
- **Sink mạng sập** — mất log âm thầm → giữ Console / File, `SelfLog` ([4.M](README.md))
- **Ghi dữ liệu nhạy cảm** — token, email trong log → chỉ enrich id ([4.N](README.md))
- **Rải log ở mọi endpoint** — trùng request logging → service ghi sự kiện nghiệp vụ ([4.O](README.md))
- **Log-and-rethrow** — một lỗi thành nhiều dòng `Error` ([4.P](README.md))
- **Tin framework tự log exception** — .NET 10 bỏ log exception đã xử lý ([4.Q](README.md))
- **Mongo đọc bằng class lệch kiểu** — `FormatException` xa chỗ ghi → một nơi ghi, `$jsonSchema`, kiểu nullable ([4.R](README.md))
- **Dùng Mongo như relational** — tự join trong code, transaction trên server đơn lẻ không chạy → thiết kế theo cách đọc ([4.S](README.md))
- **`GetRouteValue` sau exception** — `null` → `IExceptionHandlerFeature.RouteValues` ([4.T](README.md))
- **`using Serilog;` cạnh `Microsoft.Extensions.Logging`** — `ILogger` mơ hồ (CS0104) → alias hoặc chỉ dùng `ILogger<T>` ngoài `Program.cs`
- **Mongo `UpdateOne` với `_id` sai** — không lỗi, `MatchedCount = 0` → luôn kiểm kết quả

---

## 16. Câu hỏi phỏng vấn hay gặp

**Câu 1: Structured logging là gì? Hơn log chữ ở đâu?**
Log giữ riêng message template và từng property thay vì chuỗi đã ghép. Kho log (Seq, Kibana) lọc được `TicketEventId = 7`, nhóm theo `@mt` để đếm một loại log, không cần regex. Đổi câu chữ không làm trượt bộ lọc. → xem [mục 1](#1-structured-logging)

**Câu 2: `ILogger<T>` và Serilog quan hệ thế nào?**
`ILogger<T>` là interface của .NET, code app dùng nó. Serilog là phần thực hiện phía sau (lọc level, định dạng, sink), chỉ cấu hình ở `Program.cs` + `appsettings.json`. Đổi sang NLog / OpenTelemetry không phải sửa code app; test truyền `NullLogger<T>.Instance`. → xem [mục 2.1](#21-ai-làm-gì)

**Câu 3: Vì sao không nên viết `logger.LogInformation($"Order {id}")`?**
- Mất property → không lọc được theo `OrderId`.
- Mỗi giá trị ra một `@mt` khác → không nhóm / đếm được.
- Chuỗi bị ghép cả khi level đang tắt → tốn vô ích.
Viết đúng: `logger.LogInformation("Order {OrderId} created", id);` (analyzer `CA2254` nhắc). → xem [mục 3](#3-message-template)

**Câu 4: `{Order}` và `{@Order}` khác nhau gì?**
`{Order}` ghi `ToString()` của object. `{@Order}` destructure thành JSON có từng field. Chỉ `@` object nhỏ, không chứa mật khẩu, token, dữ liệu cá nhân. → xem [mục 3.1](#31-cú-pháp)

**Câu 5: Các log level? Lỗi 404 / 400 nên ghi level nào?**
Trace / Debug / Information / Warning / Error / Critical (Serilog: Verbose … Fatal). Ranh giới Warning / Error = hệ thống có tự xử lý được không. 404 / 400 là lỗi người dùng → `Information`; ghi `Error` sẽ thành báo động giả che lỗi thật. Production: code mình `Information`, `Microsoft.*` `Warning`. → xem [mục 5.2](#52-chọn-level)

**Câu 6: `[LoggerMessage]` source generator hơn `LogInformation` ở đâu?**
Code sinh sẵn: kiểm level trước, không boxing, không parse template mỗi lần → nhanh hơn. Sai tham số là lỗi biên dịch. Gom câu log một chỗ, có `EventId` cố định để lọc kể cả khi câu chữ đổi. Analyzer `CA1848` gợi ý dùng. → xem [mục 4.2](#42-hơn-loginformation-ở-đâu)

**Câu 7: Bootstrap logger để làm gì? Vì sao cần `Log.CloseAndFlush()`?**
Logger thật dựng từ `appsettings.json` → lỗi xảy ra trước khi đọc xong cấu hình không ai ghi. Bootstrap logger (chỉ Console) bắt được lỗi lúc khởi động. `CloseAndFlush` trong `finally` đẩy nốt log trong bộ đệm (sink Seq gửi theo lô) trước khi process thoát. → xem [mục 6.2](#62-programcs--bootstrap--đọc-cấu-hình)

**Câu 8: Đã sửa `Logging:LogLevel` trong appsettings mà log không đổi. Vì sao?**
Khi dùng Serilog, section `Logging` không còn tác dụng; phải sửa `Serilog:MinimumLevel` (`Default` + `Override` theo namespace). Thêm bẫy: khai báo lại `WriteTo` ở `appsettings.Development.json` thì mảng gộp theo vị trí, không thay thế → Development chỉ override level. → xem [mục 6.3](#63-appsettingsjson)

**Câu 9: Correlation id là gì? Làm thế nào để mọi log của một request đều mang nó?**
Id chung cho một request để lọc mọi log liên quan và trả về client khi báo lỗi. Middleware đọc header `X-Correlation-Id` (kiểm độ dài, ký tự; sai thì sinh mới), ghi vào response, mở `BeginScope` → scope lưu trong `AsyncLocal` nên chảy theo `async` xuống mọi tầng. Middleware phải đặt **trước** `UseSerilogRequestLogging`, nếu không dòng tóm tắt mất id. → xem [mục 10.1](#101-middleware-correlation-id)

**Câu 10: TraceId và correlation id khác nhau thế nào? Truyền sang service khác ra sao?**
TraceId do .NET tạo theo W3C Trace Context, phủ mọi log của request; `HttpClient` tự gửi header `traceparent` nên service sau dùng lại trace-id. Correlation id do mình tự viết, chỉ có trong scope, muốn truyền phải tự thêm header bằng `DelegatingHandler`. TraceId hướng tới OpenTelemetry; correlation id cho client / bộ phận hỗ trợ. → xem [mục 10.3](#103-traceid--w3c-trace-context)

**Câu 11: Vì sao không nên "log rồi throw lại" (log-and-rethrow)?**
Một lỗi thành 3–4 dòng `Error` → đếm lỗi sai, khó đọc. Log exception một lần ở exception handler. Tầng dưới muốn thêm ngữ cảnh thì dùng scope / `IDiagnosticContext`, hoặc bọc exception mới `throw new XyzException("...", ex)`. → xem [mục 12](#12-log-cái-gì-ở-tầng-nào)

**Câu 12: Seq (hoặc sink mạng) bị sập thì app thế nào? Bạn phát hiện ra sao?**
App vẫn chạy, log gửi Seq mất âm thầm. Giữ thêm Console / File; dò lỗi cấu hình sink bằng `Serilog.Debugging.SelfLog.Enable(Console.Error)`. Production thường ghi Console → hạ tầng gom về kho log. → xem [mục 7.1](#71-sink)

**Câu 13: Những gì không được ghi vào log?**
Mật khẩu, token, header `Authorization`, body request, email, dữ liệu cá nhân — kho log sẽ thành nơi rò rỉ. Chỉ enrich id (`UserId` = `sub`). Không chép nguyên header client vào log (log injection) → whitelist ký tự + giới hạn độ dài. → xem [mục 9.3](#93-enricher-tự-viết)

**Câu 14: Trong .NET 10, exception đã được `IExceptionHandler` xử lý (trả `true`) có được log không?**
Không. .NET 10 không log exception đã được handler xử lý → handler phải tự `LogWarning`. Với lỗi 500, trong TicketHub dùng `IDiagnosticContext.SetException` để đưa exception lên dòng tóm tắt request, kèm `CorrelationId`, `UserId`, `TicketEventId`. → xem [mục 11.2](#112-gom-exception--ngữ-cảnh-về-một-dòng)

**Câu 15 (MongoDB): Embed hay reference? Và vì sao transaction MongoDB lỗi trên server đơn lẻ?**
Embed khi con luôn đọc cùng cha và số lượng có giới hạn (cập nhật nguyên tử trong một document); reference khi con lớn / tăng không giới hạn / dùng chung. Transaction nhiều document cần oplog của replica set → server đơn lẻ báo `Standalone servers do not support transactions`. → xem [mục 14.2](#142-embed-hay-reference)
