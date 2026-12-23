# Logging (Serilog) và MongoDB cơ bản — Sổ tay tra cứu (Mục 16)

> **Dùng khi:** cần nhớ lại structured logging, cấu hình Serilog / sink / enricher, correlation id và TraceId, log exception có ngữ cảnh, tra nhanh driver MongoDB, ôn phỏng vấn.
> **Phiên bản:** .NET 10 · `Serilog.AspNetCore` 10.0.0 (Serilog 4.3.0, `Serilog.Sinks.Console` 6.1.1, `Serilog.Sinks.File` 7.0.0, `Serilog.Formatting.Compact` 3.0.0, `Serilog.Settings.Configuration` 10.0.0) · `Serilog.Sinks.Seq` 9.1.0 · `Serilog.Enrichers.Environment` 3.0.1 · Seq 2026.1 (`datalust/seq`) · `MongoDB.Driver` 3.13.0, MongoDB 8.3 (`mongo:8`).
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** TicketHub — `src/TicketHub.Api/Program.cs`, `src/TicketHub.Api/Logging/CorrelationIdMiddleware.cs`, `src/TicketHub.Api/Errors/`, `Events.Application/Logging/EventsLog.cs`; MongoDB: [MongoLab/](MongoLab/).

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Structured logging](#1-structured-logging)
  - [2. ILogger và Serilog](#2-ilogger-và-serilog)
  - [3. Message template](#3-message-template)
  - [4. Level và lọc](#4-level-và-lọc)
  - [5. LoggerMessage source generator](#5-loggermessage-source-generator)
  - [6. Sink và định dạng](#6-sink-và-định-dạng)
  - [7. Bootstrap logger](#7-bootstrap-logger)
  - [8. Request logging](#8-request-logging)
  - [9. Enricher và scope](#9-enricher-và-scope)
  - [10. Correlation id và TraceId](#10-correlation-id-và-traceid)
  - [11. Exception có ngữ cảnh](#11-exception-có-ngữ-cảnh)
  - [12. Log cái gì, ở tầng nào](#12-log-cái-gì-ở-tầng-nào)
- **Thực hành**
  - [13. Cấu hình Serilog cho TicketHub](#13-cấu-hình-serilog-cho-tickethub)
  - [14. Pipeline TicketHub: correlation id, request logging, exception](#14-pipeline-tickethub-correlation-id-request-logging-exception)
  - [15. Seq](#15-seq)
  - [16. MongoDB (MongoLab)](#16-mongodb-mongolab)
- **Tra cứu**
  - [17. Chọn cái nào](#17-chọn-cái-nào)
  - [18. Bảng cấu hình hay dùng](#18-bảng-cấu-hình-hay-dùng)
  - [19. Bẫy hay gặp](#19-bẫy-hay-gặp)
  - [20. Câu hỏi phỏng vấn](#20-câu-hỏi-phỏng-vấn)
  - [21. Nguồn](#21-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Ghi log có property lọc được | `logger.LogInformation("Event {TicketEventId} published", id)` | [3](#3-message-template) |
| Ghi object thành JSON | `{@Order}` (destructure) | [3](#3-message-template) |
| Log nhanh, kiểm tra lúc build | `[LoggerMessage(EventId = 1004, Level = ..., Message = "...")]` | [5](#5-loggermessage-source-generator) |
| Cắm Serilog vào `ILogger<T>` | `builder.Services.AddSerilog((services, lc) => lc.ReadFrom.Configuration(...).ReadFrom.Services(services))` | [13](#13-cấu-hình-serilog-cho-tickethub) |
| Bắt lỗi lúc khởi động | `CreateBootstrapLogger()` + `try / catch Log.Fatal / finally Log.CloseAndFlush()` | [7](#7-bootstrap-logger) |
| Giảm ồn framework | `"Override": { "Microsoft.AspNetCore": "Warning" }` | [4](#4-level-và-lọc) |
| Một dòng cho mỗi request | `app.UseSerilogRequestLogging()` | [8](#8-request-logging) |
| Thêm property cho dòng tóm tắt | `options.EnrichDiagnosticContext = (diagnostic, http) => diagnostic.Set(...)` | [8](#8-request-logging) |
| Gắn id cho mọi log trong request | `logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = id })` + `"Enrich": ["FromLogContext"]` | [9](#9-enricher-và-scope) |
| Đưa exception 500 lên dòng tóm tắt | `IDiagnosticContext.SetException(ex)` trong `IExceptionHandler` đăng ký cuối, trả `false` | [11](#11-exception-có-ngữ-cảnh) |
| Lấy route value khi có exception | `http.Features.Get<IExceptionHandlerFeature>()?.RouteValues` | [11](#11-exception-có-ngữ-cảnh) |
| File JSON theo ngày | `"path": "logs/log-.clef", "rollingInterval": "Day"` + `CompactJsonFormatter` | [6](#6-sink-và-định-dạng) |
| Dò lỗi sink không ghi | `Serilog.Debugging.SelfLog.Enable(Console.Error)` | [6](#6-sink-và-định-dạng) |
| Chạy Seq | `docker run ... -p 8081:80 -p 5341:5341 datalust/seq` | [15](#15-seq) |
| Lấy trace-id hiện tại | `Activity.Current?.TraceId.ToString()` | [10](#10-correlation-id-và-traceid) |
| Mongo: cộng nguyên tử | `UpdateOneAsync(filter, Update.Inc("sold", 1))` | [16.6](#166-update-operators) |
| Mongo: xem có dùng index không | `explain()` → `IXSCAN` / `COLLSCAN` | [16.8](#168-index-và-explain) |

---

## 1. Structured logging

**Là gì** — Log chữ là **chuỗi đã ghép sẵn** → tìm "mọi log của sự kiện 7" phải regex, đổi câu chữ là trượt. Structured log giữ riêng **mẫu câu** (message template) và **giá trị** (property) → kho log lọc, đếm, nhóm theo field.

**Ví dụ**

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

**Sơ đồ**

```mermaid
flowchart LR
    C["Code: ILogger.LogInformation"] --> S["Serilog: lọc level, enrich"]
    S --> K1["Console - chữ cho người"]
    S --> K2["File .clef - JSON cho máy"]
    S --> K3["Seq - tìm, lọc trên web"]
```

**Lưu ý** — Logging là một trong ba trụ của observability (log, metric, trace). Log trả lời "chuyện gì đã xảy ra ở request này"; metric trả lời "bao nhiêu, nhanh chậm"; trace trả lời "request đi qua những đâu".

→ README [2.A](README.md#a-log-chữ-và-structured-log-buổi-35)

## 2. ILogger và Serilog

**Là gì**

| | Là gì | Ai dùng |
|---|---|---|
| `ILogger<T>` (`Microsoft.Extensions.Logging.Abstractions`) | **Interface** ghi log của .NET | Code app: service, endpoint, handler |
| Logging provider (Console, Debug, EventSource, EventLog… của .NET) | Nơi `ILogger` ghi ra khi **không** dùng Serilog | `WebApplication.CreateBuilder` tự đăng ký |
| Serilog | **Phần thực hiện**: lọc level, định dạng, ghi ra đâu (sink) | Chỉ `Program.cs` + `appsettings.json` |

`AddSerilog(...)` **thay** phần xử lý phía sau `ILogger<T>` → code app không đổi một dòng. Clean Architecture: Application chỉ tham chiếu `Microsoft.Extensions.Logging.Abstractions`; đổi sang NLog / OpenTelemetry = sửa `Program.cs`; test truyền `NullLogger<T>.Instance`.

**Sơ đồ**

```mermaid
flowchart LR
    APP["Application: OrganizerEventService"] -- "ILogger of T" --> MEL["Microsoft.Extensions.Logging"]
    MEL -- "AddSerilog" --> SER["Serilog pipeline"]
    SER --> SINK["Console / File / Seq"]
```

**Cú pháp** — API cơ bản của `ILogger`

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

// Cần category tự đặt (không theo class): ILoggerFactory
var log = loggerFactory.CreateLogger("TicketHub.Payments");
```

**Lưu ý**
- Category = tên đầy đủ của `T` → thành property `SourceContext`, dùng cho `Override` theo namespace.
- File có cả `using Serilog;` và `using Microsoft.Extensions.Logging;` → `ILogger` mơ hồ (CS0104) → alias `using ILogger = Microsoft.Extensions.Logging.ILogger;`.
- Không dùng Serilog thì .NET lọc level bằng section `"Logging": { "LogLevel": { "Default": "Information", "Microsoft.AspNetCore": "Warning" } }` (template mặc định); dùng Serilog thì section này **hết tác dụng** (mục 4).

→ README [2.B](README.md#b-iloggert-và-serilog--ai-làm-gì-buổi-35)

## 3. Message template

**Là gì** — Chuỗi hằng có placeholder `{Name}`; giá trị truyền riêng → mỗi placeholder thành một property.

**Cú pháp**

```csharp
logger.LogInformation("Published event {TicketEventId} by {UserId}", id, sub);   // đúng: template + giá trị
logger.LogInformation($"Published event {id} by {sub}");                         // sai: nội suy chuỗi
```

| Viết | Kết quả trong JSON |
|---|---|
| `LogInformation("Event {TicketEventId} published", id)` | `"TicketEventId": "..."` — lọc được |
| `LogInformation($"Event {id} published")` | chỉ `@mt` chuỗi đã ghép — **không** property |
| `"Order {Order}", order` | `"Order": "{ Id = 7, ... }"` (`ToString()`) |
| `"Order {@Order}", order` | `"Order": {"Id":7,...}` (`@` = destructure) |
| `"Order {$Order}", order` | Ép thành chuỗi (`$` = stringify) |

**Ví dụ** (đo thật, bước 3.A) — `order = new { Id = 7, Seats = new[] { "A1" } }`:

```json
{"@mt":"Order {Order}","Order":"{ Id = 7, Seats = System.String[] }"}
{"@mt":"Order {@Order}","Order":{"Id":7,"Seats":["A1"]}}
```

Log nội suy `$"..."` (đo thật): chỉ có `@mt` là chuỗi đã ghép (`"Interpolated: published event 7 by u-42"`), không có property nào.

**Lưu ý**
- Giá trị điền theo **thứ tự**, không theo tên biến.
- Tên property PascalCase, **cố định** ở mọi chỗ (`TicketEventId` ở đâu cũng vậy) — tên property là "API" của log.
- Không đặt `{EventId}` — trùng `EventId` của `ILogger` (Kestrel ghi `"EventId":{"Id":14,"Name":"ListeningOnAddress"}`) → dùng `TicketEventId`.
- `$"..."`: mất property, mỗi giá trị một `@mt` khác (không nhóm được), ghép chuỗi kể cả khi level đang tắt. Analyzer `CA2254` nhắc template phải là hằng.
- Chỉ `@` object nhỏ, không chứa mật khẩu, token, dữ liệu cá nhân.

→ README [2.C](README.md#c-message-template--viết-thế-nào-buổi-35)

## 4. Level và lọc

**Là gì** — Mỗi log có một level; `MinimumLevel` = mức **thấp nhất** được ghi, thấp hơn bị bỏ ngay.

| Serilog | `Microsoft.Extensions.Logging` (giá trị) | Viết tắt Console |
|---|---|---|
| `Verbose` | `Trace` (0) | `VRB` |
| `Debug` | `Debug` (1) | `DBG` |
| `Information` | `Information` (2) | `INF` |
| `Warning` | `Warning` (3) | `WRN` |
| `Error` | `Error` (4) | `ERR` |
| `Fatal` | `Critical` (5) | `FTL` |
| — | `None` (6) — tắt hẳn | |

**Cú pháp**

```json
"MinimumLevel": {
  "Default": "Information",
  "Override": { "Microsoft.AspNetCore": "Warning" }
}
```

`Override` theo **namespace** (tiền tố của `SourceContext`): code TicketHub từ `Information`, ASP.NET Core từ `Warning`.

**Chọn level**

| Level | Khi nào | Ví dụ TicketHub |
|---|---|---|
| `Verbose` / `Trace` | Chi tiết từng bước, chỉ bật khi dò lỗi | Giá trị từng biến trong vòng lặp |
| `Debug` | Thông tin cho dev, tắt ở production | Câu SQL của EF (`Database.Command`) |
| `Information` | **Sự kiện nghiệp vụ**, luồng bình thường; **404 / 400 cũng là `Information`** | Sự kiện được publish / hủy, đơn được tạo |
| `Warning` | Bất thường nhưng tự xử lý được | Xóa cache lỗi (DB đã lưu), retry lần 1, lỗi nghiệp vụ đã xử lý |
| `Error` | Thao tác **thất bại**, cần người xem | Request 500, gọi cổng thanh toán hết retry |
| `Fatal` | App không chạy được | Thiếu connection string lúc khởi động |

**Lưu ý**
- Ranh giới `Warning` / `Error` = hệ thống **có tự xử lý được không**. Lỗi do người dùng không phải `Error` (báo động giả che lỗi thật).
- Production: code mình `Information`, framework `Microsoft.*` `Warning`.
- Dùng Serilog thì `"Logging": { "LogLevel": ... }` **vô tác dụng** (đã thử: `Default = Warning` mà log `Information` vẫn ra) → xóa section đó.
- Đổi level lúc chạy không cần restart: `LoggingLevelSwitch` + `MinimumLevel.ControlledBy(levelSwitch)`; hoặc `appsettings.json` với `reloadOnChange` (Serilog.Settings.Configuration theo dõi thay đổi `MinimumLevel`).

→ README [2.D](README.md#d-level-và-lọc-buổi-35), [2.G](README.md#g-chọn-level-buổi-36)

## 5. LoggerMessage source generator

**Là gì** — Khai báo câu log bằng attribute `[LoggerMessage]` trên method `partial`; source generator sinh code ghi log hiệu năng cao lúc build.

**Cú pháp**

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

**Ví dụ** — TicketHub `EventsLog`: `EventCreated` 1001, `EventUpdated` 1002, `TicketTypeAdded` 1003, `EventPublished` 1004, `EventCancelled` 1005 (`Information`), `EventNotOwned` 1006 (`Warning`). Lọc Seq `EventId.Id = 1004`.

| | `LogInformation("...", a, b)` | `[LoggerMessage]` |
|---|---|---|
| Hiệu năng | Tạo `object[]`, boxing `Guid` / `int`, parse template | Code sinh sẵn, kiểm level trước, không boxing |
| Sai tham số | Lộ lúc chạy | **Lỗi biên dịch** |
| Tổ chức | Câu log rải rác | Một chỗ cho cả module, tên property thống nhất |
| `EventId` | Thường bỏ trống | Mã cố định → lọc `EventId.Id = 1004` kể cả khi câu chữ đổi |

**Lưu ý**
- Analyzer `CA1848` gợi ý chuyển sang cách này. Cách cũ trước .NET 6: `LoggerMessage.Define<...>(...)` (cùng ý tưởng, viết tay).
- IDE báo CS8795 mà `dotnet build` không lỗi → restart language server (generator cũ).

→ README [2.N](README.md#n-loggermessage--log-bằng-source-generator-buổi-37)

## 6. Sink và định dạng

**Là gì** — **Sink** = nơi log đi tới; một log ghi ra nhiều sink cùng lúc.

| Sink | Định dạng | Cho ai |
|---|---|---|
| Console | Chữ `[11:18:19 INF] ...` | Người đọc khi dev; container → stdout cho hạ tầng gom |
| File | JSON mỗi dòng một log (`CompactJsonFormatter`) | Máy đọc: `grep`, `jq`, công cụ gom log |
| Seq | HTTP, gửi theo **lô**, chạy nền | Tìm / lọc trên web |

**File JSON — `CompactJsonFormatter` (CLEF)**

| Field | Nghĩa |
|---|---|
| `@t` | Thời điểm UTC |
| `@mt` | Message template (chưa điền giá trị) |
| `@m` | Câu đã điền giá trị — chỉ có với `RenderedCompactJsonFormatter` |
| `@l` | Level — **không có** = `Information` |
| `@x` | Exception (stack trace) |
| `@tr` / `@sp` | Trace id / span id (W3C) |
| còn lại | Property: `TicketEventId`, `SourceContext`, `RequestPath`… |

**Ví dụ**

```json
{"@t":"2026-11-12T03:34:36.21Z","@mt":"Payment for order {OrderId} failed","@l":"Error","@x":"System.TimeoutException: gateway","OrderId":"...","SourceContext":"Demo"}
```

**Lưu ý**
- `rollingInterval: Day` → `log-20261111.clef`, giữ 31 file (`retainedFileCountLimit`). Đuôi `.clef`, **không** `.json` (Web SDK chép `*.json` sang `bin/`).
- Đường dẫn tương đối tính theo **working directory** (`dotnet run --project` = thư mục project → `src/TicketHub.Api/logs/`; chạy `.exe` từ thư mục khác → `logs/` sinh ở thư mục đó).
- File bị process khác giữ → Serilog ghi sang `_001`; muốn ghi chung thì `"shared": true` (chậm hơn).
- Sink mạng sập → app vẫn chạy, log **mất âm thầm** (đã thử). Dò lỗi cấu hình sink: `Serilog.Debugging.SelfLog.Enable(Console.Error);`.
- Sink chậm (file trên đĩa chậm, mạng) có thể bọc `WriteTo.Async(a => a.File(...))` (package `Serilog.Sinks.Async`) để không chặn thread ghi log.

→ README [2.E](README.md#e-sink--ghi-ra-đâu-buổi-35), [2.L](README.md#l-sink-seq--xem-log-như-một-database-buổi-36)

## 7. Bootstrap logger

**Là gì** — Serilog thật dựng từ `appsettings.json` → lỗi xảy ra **trước khi** đọc xong cấu hình (thiếu connection string, `ValidateOnBuild` hỏng) không có ai ghi. Giải pháp: hai giai đoạn — logger tạm (chỉ Console) rồi logger thật.

**Cú pháp**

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

**Sơ đồ**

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

**Ví dụ** (đo thật, bước 3.A.6: đổi key `Redis` → `RedisX`) — `[.. FTL] ... terminated unexpectedly` + stack trace **chỉ ở Console**; file không có, thư mục `logs/` không được tạo.

**Lưu ý**
- Bootstrap **phải có** `.WriteTo.Console()`; `AddSerilog()` không tham số dùng luôn `Log.Logger` → nếu bootstrap rỗng thì app chạy mà **không một dòng log nào** (đã thử).
- Chạy app xong nhìn Console ngay — không thấy `Now listening on` là logger chưa ổn.

→ README [2.F](README.md#f-bootstrap-logger--log-được-cả-lỗi-lúc-khởi-động-buổi-35)

## 8. Request logging

**Là gì** — ASP.NET Core mặc định ghi 5–10 dòng `Information` mỗi request → tắt bằng `Override: Microsoft.AspNetCore = Warning`, thay bằng **một dòng** tóm tắt lúc request kết thúc (`UseSerilogRequestLogging`).

**Ví dụ**

```text
HTTP GET /api/events responded 200 in 22.2483 ms
```

Property: `RequestMethod`, `RequestPath`, `StatusCode`, `Elapsed`. Level tự chọn: **5xx hoặc exception → `Error`**, còn lại (kể cả 404 — đã thử) `Information`.

**Cú pháp**

```csharp
app.UseSerilogRequestLogging(options =>
{
    options.EnrichDiagnosticContext = (diagnostic, http) =>
    {
        var userId = http.User.FindFirst("sub")?.Value;
        if (userId != null) { diagnostic.Set("UserId", userId); }
    };
    // options.GetLevel = (http, elapsedMs, ex) => ...;   // tự chọn level, vd. hạ /health xuống Verbose
    // options.MessageTemplate = "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000} ms";
});
```

**Lưu ý**
- Callback chạy **lúc request kết thúc** → đọc được `http.User` dù `UseSerilogRequestLogging` đứng trước `UseAuthentication`.
- `EnrichDiagnosticContext` chỉ gắn vào **dòng tóm tắt** (đã thử trên Seq: dòng `responded 204` có `UserId`, dòng nghiệp vụ và SQL cùng request thì không); muốn mọi dòng có thì mở scope (mục 9).
- .NET có sẵn `AddHttpLogging()` + `UseHttpLogging()` (ghi header / body tùy chọn) — xem so sánh ở [17](#17-chọn-cái-nào).

→ README [2.H](README.md#h-request-logging--một-dòng-cho-mỗi-request-buổi-36)

## 9. Enricher và scope

**Là gì** — **Enricher** thêm property vào **mọi** log đi qua nó, không phải viết vào từng câu log.

| Cách | Gắn gì | Phạm vi |
|---|---|---|
| `"Properties": { "Application": "TicketHub" }` | Giá trị cố định | Mọi log — phân biệt app khi nhiều service chung một Seq |
| `"Enrich": ["WithMachineName"]` (`Serilog.Enrichers.Environment`) | Tên máy | Mọi log — biết từ instance nào |
| `"Enrich": ["FromLogContext"]` + `BeginScope` / `LogContext.PushProperty` | Giá trị theo **ngữ cảnh** | Chỉ log ghi **bên trong** scope |

**Cú pháp** — scope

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

**Cú pháp** — enricher tự viết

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

**Lưu ý**
- `BeginScope` là API của `ILogger` (không phụ thuộc Serilog). Scope lưu trong `AsyncLocal` → **chảy theo `async`** xuống mọi tầng, kết thúc khi ra khỏi `using` → service không cần nhận id qua tham số.
- Thiếu `"Enrich": ["FromLogContext"]` thì scope không thành property.
- Không enrich header `Authorization`, body, mật khẩu, email — kho log thành nơi rò rỉ dữ liệu. Chỉ enrich id (`UserId` = `sub`).

→ README [2.I](README.md#i-enricher--gắn-property-tự-động-buổi-36)

## 10. Correlation id và TraceId

**Là gì** — Nhiều request song song → log xen kẽ; cần **một id chung** để lọc "mọi log của request lỗi".
- **TraceId**: ASP.NET Core tạo cho mỗi request một `Activity` theo chuẩn **W3C Trace Context**; Serilog ghi ra `@tr` / `@sp`. Request đến kèm `traceparent` → .NET **dùng lại trace-id**; `HttpClient` tự gửi `traceparent` cho service tiếp theo.
- **Correlation id** (`X-Correlation-Id`): middleware tự viết, trả về client để người dùng / hỗ trợ báo lỗi kèm mã; dùng cho hệ thống cũ, cổng thanh toán, queue chưa hiểu `traceparent`.

**Cú pháp** — header `traceparent`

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

**Sơ đồ**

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
| Phủ | Mọi log của request, kể cả middleware ngoài cùng và exception handler | Chỉ trong scope |
| Sang service khác | `HttpClient` tự gửi `traceparent` | Tự thêm header (`DelegatingHandler`) |
| Hướng | OpenTelemetry, distributed tracing | Cho client, bộ phận hỗ trợ, hệ thống cũ |

**Ví dụ** (đo thật, bước 3.B)
- Không gửi header → response vẫn có `X-Correlation-Id` (32 hex, mỗi request một id).
- Gửi `traceparent: 00-0af7651916cd43dd8448eb211c80319c-...` → `@tr` = `0af7651916cd43dd8448eb211c80319c`.
- Dòng "Event ... published" ở tầng Application vẫn có `CorrelationId` (scope chảy theo `async`).

**Lưu ý**
- Không chép nguyên header của client vào log (chuỗi rất dài, ký tự xuống dòng → log injection) → kiểm độ dài + ký tự, sai thì sinh mới.
- Qua message queue: tự đặt id vào header / thuộc tính của message.
- Code middleware, thứ tự pipeline và `DelegatingHandler` chuyển id: mục [14](#14-pipeline-tickethub-correlation-id-request-logging-exception).

→ README [2.J](README.md#j-correlation-id-và-traceid-buổi-36), [2.K](README.md#k-thứ-tự-middleware-quyết-định-log-nào-có-id-buổi-36)

## 11. Exception có ngữ cảnh

**Là gì** — Một dòng log chỉ nhận ngữ cảnh của các scope **bao quanh chỗ ghi**, không phải chỗ exception xảy ra. Exception bay ngược ra ngoài, scope trong service đã đóng → log exception mất ngữ cảnh nghiệp vụ.

**Sơ đồ** — exception đi qua pipeline (.NET 10)

```text
CorrelationIdMiddleware          ← scope CorrelationId
  UseSerilogRequestLogging       ← dòng tóm tắt (đọc IDiagnosticContext)
    UseExceptionHandler          ← gọi lần lượt các IExceptionHandler đã đăng ký
      endpoint → service         ← scope nghiệp vụ — đóng khi exception bay ra
```

**Ví dụ** (đo thật, 3 trường hợp)

| Trường hợp | Log tự có |
|---|---|
| Lỗi nghiệp vụ, `IExceptionHandler` trả `true` (400) | **Không có dòng exception nào** — .NET 10 không log exception đã được handler xử lý; dòng tóm tắt chỉ `responded 400`, mất lý do |
| Lỗi chưa xử lý (500) | `ExceptionHandlerMiddleware` ghi `Error` + exception, có `CorrelationId` nhưng **mất** scope trong service (`TicketEventId`); dòng tóm tắt 500 **không** kèm exception |
| Bình thường | Log nghiệp vụ + dòng tóm tắt |

**Cú pháp** — gom exception + ngữ cảnh về dòng tóm tắt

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

// trong DomainExceptionHandler, khi status != 0
logger.LogWarning("{Title}: {Reason}", title, exception.Message);
```

Kết quả (đo thật):

```text
[ERR] (c-crash) HTTP POST /events/7/publish responded 500 in 0.4 ms
System.TimeoutException: Redis timeout
   at ...
```

kèm `TicketEventId`, `UserId`, `CorrelationId`, `@x` trên **một** dòng.

**Lưu ý**
- Handler trả `true` → .NET 10 **không** ghi diagnostics (log `UnhandledException`, event, tag `error.type` của metric) → handler phải tự `LogWarning`. Muốn bật lại hành vi cũ: `UseExceptionHandler(new ExceptionHandlerOptions { SuppressDiagnosticsCallback = _ => false })`.
- `UseExceptionHandler` **xóa route values** trước khi gọi handler → đọc `IExceptionHandlerFeature.RouteValues` (mục 14).
- `ExceptionHandlerMiddleware` vẫn ghi dòng riêng → hai dòng `Error` cho một lỗi; muốn bỏ thì override level `Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware` lên `Fatal` (tùy chọn, chỉ khi chắc dòng tóm tắt luôn có exception).
- Log exception **một lần** ở handler, không log-and-rethrow.
- `IDiagnosticContext` là của Serilog → chỉ dùng ở tầng Api.

→ README [2.O](README.md#o-exception-đi-qua-pipeline-net-10-buổi-37), [2.P](README.md#p-idiagnosticcontext--gom-ngữ-cảnh-về-một-dòng-buổi-37)

## 12. Log cái gì, ở tầng nào

**Là gì** — Mỗi tầng ghi một loại log; không trùng nhau.

| Tầng | Ghi gì | Ví dụ |
|---|---|---|
| Request logging | Mỗi request một dòng: method, path, status, thời gian, `UserId`, `CorrelationId`, `TicketEventId`, exception nếu 500 | `HTTP POST /api/organizer/events/{id}/publish responded 204 in 28 ms` |
| Application (service) | **Sự kiện nghiệp vụ** sau khi lưu thành công | `Event X published by organizer Y` (1004) |
| Application | Tín hiệu bảo mật / bất thường | `EventNotOwned` (1006, `Warning`) — client vẫn nhận 404 (chống IDOR) |
| Exception handler | Lỗi đã xử lý → `Warning`; 500 → exception lên dòng tóm tắt | `Business rule violated: Only a draft event can be edited` |

**Lưu ý**
- Không log ở từng endpoint ("Start X" / "End X") — request logging đã có.
- Không log-and-rethrow: một lỗi thành 3–4 dòng `Error`, đếm lỗi sai. Tầng dưới thêm ngữ cảnh bằng scope / `IDiagnosticContext` hoặc bọc exception mới (`throw new XyzException("...", ex)`).

→ README [2.M](README.md#m-log-cái-gì-ở-tầng-nào-buổi-37)

---

## 13. Cấu hình Serilog cho TicketHub

**Package**

```powershell
dotnet add package Serilog.AspNetCore --version 10.0.0              # Console, File, Compact, Settings.Configuration
dotnet add package Serilog.Sinks.Seq --version 9.1.0
dotnet add package Serilog.Enrichers.Environment --version 3.0.1    # WithMachineName
dotnet add package Microsoft.Extensions.Logging.Abstractions        # tầng Application: chỉ interface
```

**`Program.cs`** — bootstrap + đọc cấu hình: xem [7](#7-bootstrap-logger).

**`appsettings.json`**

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

Development chỉ override level, **không** khai báo lại `WriteTo` (mảng gộp theo vị trí):

```json
"Serilog": { "MinimumLevel": { "Override": { "Microsoft.EntityFrameworkCore.Database.Command": "Information" } } }
```

**Cấu hình bằng code (tương đương)**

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

**Lưu ý**
- `{Properties:j}` trong `outputTemplate` in mọi property còn lại dạng JSON — tiện khi dev. `{Message:lj}` = chuỗi không bọc nháy, object dạng JSON.
- Formatter trong JSON phải ghi **tên đầy đủ kèm assembly**.
- Cần sink khác theo môi trường → `WriteTo` dạng object có tên (`"WriteTo": { "ConsoleSink": {...} }`) để đè theo khóa.

→ README [3.A](README.md#a-serilog-cho-tickethub--console-chữ-file-json-buổi-35), [3.B](README.md#b-correlation-id-request-logging-enricher-và-seq--tickethub-buổi-36)

## 14. Pipeline TicketHub: correlation id, request logging, exception

**Middleware correlation id**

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

**Thứ tự pipeline** — chạy từ ngoài vào trong rồi quay ra; scope chỉ phủ những gì chạy **bên trong** middleware mở nó.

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

**Ví dụ** (đo thật) — đặt `CorrelationIdMiddleware` **sau** `UseSerilogRequestLogging` → dòng tóm tắt ghi khi scope đã đóng → **mất** `CorrelationId`; log trong endpoint vẫn có; `@tr` thì cả hai đều có.

**Route value khi có exception** — `UseExceptionHandler` xóa route values (và endpoint) rồi chạy lại pipeline → `http.GetRouteValue("id")` ra `null` với request 400 / 500 (gặp khi chạy) → đọc `IExceptionHandlerFeature.RouteValues` trước (code trên).

**Chuyển correlation id sang service khác**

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

→ README [2.K](README.md#k-thứ-tự-middleware-quyết-định-log-nào-có-id-buổi-36), [3.B](README.md#b-correlation-id-request-logging-enricher-và-seq--tickethub-buổi-36), [3.C](README.md#c-log-đầy-đủ-và-exception-có-ngữ-cảnh--tickethub-buổi-37)

## 15. Seq

**Là gì** — Server nhận structured log qua HTTP, giao diện web lọc theo property. Miễn phí cho một người khi dev.

**Cú pháp**

```powershell
docker run -d --name tickethub-seq -e ACCEPT_EULA=Y -e SEQ_FIRSTRUN_NOAUTHENTICATION=true -p 8081:80 -p 5341:5341 datalust/seq:latest
```

`8081` = giao diện web http://localhost:8081, `5341` = cổng nhận log.

| Muốn tìm | Câu lọc Seq |
|---|---|
| Mọi log của một request | `CorrelationId = 'abc-123'` |
| Theo prefix | `CorrelationId like 'b37-%'` |
| Một sự kiện, chỉ Warning | `TicketEventId = '...' and @Level = 'Warning'` |
| Lỗi server | `StatusCode >= 500` |
| Một loại log `[LoggerMessage]` | `EventId.Id = 1004` |
| Có exception | `Has(@Exception)` |
| Đếm theo status | `select count(*) from stream group by StatusCode` |

**Ví dụ** (đo thật) — `docker stop tickethub-seq` → request vẫn 200, Console vẫn có log, log gửi Seq mất âm thầm.

**Lưu ý** — Seq, Elasticsearch + Kibana, Grafana Loki cùng vai trò: kho gom log tập trung. Production thường ghi Console → hạ tầng gom về kho, thay vì app ghi file.

→ README [2.L](README.md#l-sink-seq--xem-log-như-một-database-buổi-36)

## 16. MongoDB (MongoLab)

### 16.1 Khái niệm

**Là gì** — Document database: database → **collection** → **document** (BSON), không schema cố định.

| PostgreSQL | MongoDB |
|---|---|
| Database → bảng → dòng | Database → **collection** → **document** (BSON) |
| `CREATE TABLE` trước | Collection **tự tạo** khi ghi lần đầu; không schema |
| Khóa chính tự chọn | `_id` bắt buộc, mặc định `ObjectId` (12 byte: 4 byte thời gian + 5 byte ngẫu nhiên theo process + 3 byte bộ đếm) |
| `WHERE attrs->>'genre' = 'rock'` | `Filter.Eq("attrs.genre", "rock")` — chấm vào field lồng |
| `JOIN` | Nhúng (embed) document con, hoặc `$lookup` trong aggregation |
| `EXPLAIN`: Seq Scan / Index Scan | `explain()`: **`COLLSCAN`** / **`IXSCAN`** |
| `SET sold = sold + 1` | `Update.Inc("sold", 1)` — nguyên tử trên 1 document |
| Transaction luôn có | Có từ 4.0 (sharded từ 4.2) nhưng chỉ **replica set** / sharded cluster |

**BSON** = JSON nhị phân có thêm kiểu: `ObjectId`, `Date`, `Int32` / `Int64` / `Double` / `Decimal128`, binary. Một document tối đa **16 MB**.

→ README [2.Q](README.md#q-mongodb--document-database-buổi-37)

### 16.2 Embed hay reference

| | Embed (lồng) | Reference (lưu `_id`) |
|---|---|---|
| Ví dụ | Sự kiện + mảng hạng vé | Đơn trỏ tới khách bằng `customerId` |
| Đọc | Một lần là đủ | Nhiều lần / `$lookup` |
| Cập nhật | Nguyên tử trong một document | Nhiều document → cần transaction |
| Hợp khi | Con luôn đọc cùng cha, số lượng có giới hạn | Con lớn / tăng không giới hạn, dùng chung |

Thiết kế theo **cách đọc**: gom thứ đọc cùng nhau vào một document. Dữ liệu cần ràng buộc chéo nhiều document (giữ vé + tạo đơn + trừ tồn kho) → relational dễ hơn.

### 16.3 Driver .NET — kết nối và ghi / đọc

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

`IMongoCollection<BsonDocument>` — như từ điển, không kiểm tra gì; `IMongoCollection<EventDoc>` — ánh xạ class, lọc bằng LINQ.

→ README [2.R](README.md#r-driver-net-bsondocument-và-class-có-kiểu-buổi-37)

### 16.4 Filter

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

### 16.5 Sort, phân trang, projection, LINQ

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

### 16.6 Update operators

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

- 100 lệnh `Inc("sold", 1)` song song trên document `sold = 2` → **102** (đo thật): `$inc` nguyên tử, khác "đọc → cộng → ghi" ở app.
- `_id` không tồn tại → `MatchedCount = 0`, **không lỗi** → code phải tự kiểm.

### 16.7 mongosh

```powershell
docker run -d --name lab37-mongo -p 27017:27017 mongo:8
dotnet run --project src/16_Logging/MongoLab
docker exec lab37-mongo mongosh lab37 --quiet --eval "db.events.find({'attrs.genre':'rock'}).explain().queryPlanner.winningPlan"
docker exec lab37-mongo mongosh lab37 --quiet --eval "db.events.createIndex({'attrs.genre':1})"
docker rm -f lab37-mongo
```

```javascript
db.events.find({ city: { $in: ["Huế", "Hà Nội"] }, sold: { $gte: 3 } }, { title: 1, _id: 0 })
db.events.find({ $or: [{ sold: { $lt: 3 } }, { "attrs.genre": "rock" }] }).sort({ sold: -1 }).limit(5)
db.events.updateOne({ title: "Concert A" }, { $inc: { sold: 2 }, $set: { status: "hot" }, $push: { tags: "new" } })
db.events.deleteMany({ sold: { $lt: 3 } })
db.events.aggregate([{ $group: { _id: "$city", total: { $sum: "$sold" } } }, { $sort: { total: -1 } }])
db.events.getIndexes()
```

→ README [3.D](README.md#d-mongodb-đọc-ghi-cơ-bản--mongolab-buổi-37)

### 16.8 Index và explain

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

### 16.9 Aggregation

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

### 16.10 Transaction cần replica set

**Là gì** — Transaction nhiều document dựa vào **oplog** — thứ replica set dùng để đồng bộ. Server đơn lẻ (container `mongo:8` mặc định) → `NotSupportedException: Standalone servers do not support transactions.` (đo thật).

```csharp
using var session = await client.StartSessionAsync();
await session.WithTransactionAsync(async (s, ct) =>
{
    await orders.InsertOneAsync(s, order, cancellationToken: ct);
    await inventory.UpdateOneAsync(s, filter, update, cancellationToken: ct);
    return true;
});
```

Replica set một node để thử: chạy `mongo:8 --replSet rs0`, `rs.initiate()`, chuỗi kết nối thêm `directConnection=true` → `Abort` hủy cả hai thao tác, `Commit` lưu (đã thử).

### 16.11 Schema lúc đọc và schema validation

- Sai tên field (`attrs.agelimit`) → **0** kết quả, không lỗi (phân biệt hoa thường) — đo thật.
- Document `"ageLimit": "mười tám"` **ghi thành công**; đọc bằng class `int? AgeLimit` → `FormatException` **lúc đọc** — đo thật.
- Giữ cấu trúc ở database bằng `$jsonSchema`:

```javascript
db.createCollection("orders", { validator: { $jsonSchema: {
  bsonType: "object", required: ["customerId", "total"],
  properties: { total: { bsonType: ["int", "double", "decimal"], minimum: 0 } } } } })
db.orders.insertOne({ customerId: "u1", total: "abc" })   // MongoServerError: Document failed validation
```

### 16.12 MongoDB và PostgreSQL `jsonb`

| | PostgreSQL + `jsonb` | MongoDB |
|---|---|---|
| Phần cố định | Cột thường + ràng buộc + `JOIN` | Cũng là document |
| Index trong JSON | GIN chỉ phục vụ `@>`, `?`; muốn `->>` phải index biểu thức | Index đường dẫn bất kỳ tự nhiên |
| Cập nhật từng field | `jsonb_set` (ghi lại cả giá trị) | `$set` / `$inc` nguyên tử |
| Transaction nhiều bản ghi | Luôn có | Chỉ replica set / cluster, tốn hơn |
| Scale ngang | Khó (extension) | Sharding sẵn |
| TicketHub | **Lõi**: sự kiện, vé, đơn, thanh toán | Chỉ khi có nhu cầu đo được: snapshot đọc cả cụm, audit, nội dung đổi hình dạng liên tục |

**Lưu ý** — Sai tên field → 0 kết quả, không lỗi · sai kiểu → `FormatException` lúc đọc · `_id` không tồn tại → `MatchedCount = 0`, không lỗi.

---

## 17. Chọn cái nào

**Thư viện / cách ghi log**

| Lựa chọn | Mạnh | Yếu | Khi nào |
|---|---|---|---|
| Provider có sẵn của .NET (Console, Debug, EventSource) | Không thêm package, cấu hình `Logging:LogLevel` | Không có file / Seq / enricher phong phú | App nhỏ, container ghi stdout |
| Serilog | Structured log từ gốc, nhiều sink, enricher, `IDiagnosticContext`, request logging một dòng | Thêm package, cấu hình riêng section `Serilog` | Phần lớn dự án ASP.NET Core (TicketHub) |
| NLog | Cấu hình mạnh (file XML / JSON), nhiều target, lâu đời | Structured log có nhưng không phải trọng tâm ban đầu | Dự án đã dùng NLog |
| OpenTelemetry Logging (`builder.Logging.AddOpenTelemetry(...)` + OTLP exporter) | Chung chuẩn với trace / metric, gắn sẵn TraceId | Cần collector / backend (Grafana, Aspire dashboard…) | Microservices, observability đầy đủ; Serilog cũng có `Serilog.Sinks.OpenTelemetry` |

**Sink**

| Sink | Hợp khi | Lưu ý |
|---|---|---|
| Console | Dev; container (stdout → hạ tầng gom) | Production nên ghi JSON (formatter) cho máy đọc |
| File | Máy chủ không có hạ tầng gom | Đường dẫn tuyệt đối, `retainedFileCountLimit`, đuôi `.clef` |
| Seq | Dev / đội nhỏ, lọc theo property ngay | Gửi theo lô, sập thì mất âm thầm |
| Elasticsearch / Kibana, Grafana Loki | Kho log tập trung nhiều service | Vận hành nặng hơn |

**Request logging**

| | `UseSerilogRequestLogging` | `UseHttpLogging` (.NET) |
|---|---|---|
| Số dòng | Một dòng / request | Mặc định nhiều dòng (request, response); `CombineLogs = true` gộp một dòng |
| Nội dung | Method, path, status, thời gian + property tự thêm (`IDiagnosticContext`) | Header, body (tùy `LoggingFields`), có thể lộ dữ liệu nhạy cảm |
| Level | `Error` cho 5xx / exception | `Information` (category `Microsoft.AspNetCore.HttpLogging.HttpLoggingMiddleware`) |
| Dùng | Mặc định khi đã có Serilog | Dò lỗi tích hợp, cần xem header / body |

**Id theo dõi request** — TraceId (`@tr`) cho hệ thống / tracing, `X-Correlation-Id` cho con người: xem bảng ở [10](#10-correlation-id-và-traceid).

## 18. Bảng cấu hình hay dùng

**Serilog — section `Serilog`**

| Khóa | Ví dụ | Ghi chú |
|---|---|---|
| `MinimumLevel:Default` | `Information` | Mặc định của Serilog nếu không đặt: `Information` |
| `MinimumLevel:Override:<namespace>` | `Microsoft.AspNetCore: Warning` | So theo tiền tố `SourceContext` |
| `Enrich` | `["FromLogContext", "WithMachineName"]` | `FromLogContext` cần cho scope |
| `Properties` | `{ "Application": "TicketHub" }` | Property cố định cho mọi log |
| `WriteTo` | mảng sink | Gộp theo **vị trí** giữa các file appsettings |

**Sink File (`Serilog.Sinks.File`)**

| Tham số | Mặc định | Ghi chú |
|---|---|---|
| `path` | — | `logs/log-.clef` + rolling → chèn ngày trước đuôi |
| `rollingInterval` | `Infinite` | `Day`, `Hour`, `Month`… |
| `retainedFileCountLimit` | 31 | `null` = giữ hết |
| `fileSizeLimitBytes` | 1 GB | Đạt giới hạn: dừng ghi, trừ khi `rollOnFileSizeLimit` |
| `rollOnFileSizeLimit` | `false` | `true` → sang file `_001` |
| `shared` | `false` | Nhiều process ghi chung một file |
| `buffered` | `false` | `true` nhanh hơn, phải flush khi thoát |
| `formatter` | chữ (`outputTemplate`) | `CompactJsonFormatter` cho JSON |

**`UseSerilogRequestLogging` options**

| Option | Mặc định |
|---|---|
| `MessageTemplate` | `HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000} ms` |
| `GetLevel` | `Error` nếu 5xx hoặc có exception, còn lại `Information` |
| `EnrichDiagnosticContext` | `null` — thêm property cho dòng tóm tắt |

**`outputTemplate` (Console / File chữ)**

| Token | In ra |
|---|---|
| `{Timestamp:HH:mm:ss}` | Giờ |
| `{Level:u3}` | `INF`, `WRN`, `ERR` |
| `{Message:lj}` | Câu đã điền giá trị, chuỗi không bọc nháy |
| `{Properties:j}` | Mọi property còn lại dạng JSON |
| `{SourceContext}`, `{CorrelationId}` | Property bất kỳ theo tên |
| `{NewLine}{Exception}` | Xuống dòng + stack trace |

**.NET không dùng Serilog — section `Logging`**

| Khóa | Ví dụ |
|---|---|
| `Logging:LogLevel:Default` | `Information` |
| `Logging:LogLevel:Microsoft.AspNetCore` | `Warning` |
| `Logging:Console:FormatterName` | `json` / `simple` / `systemd` |

## 19. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Log không lọc được theo id, mỗi dòng một `@mt` | `$"..."` trong log | Message template hằng + tham số; `CA2254` | [4.A](README.md#a-nội-suy-chuỗi-trong-log-buổi-35) |
| Sửa level mà log không đổi | Sửa `Logging:LogLevel` khi dùng Serilog | `Serilog:MinimumLevel` (+ `Override`), xóa section `Logging` | [4.B](README.md#b-sửa-loggingloglevel-mà-log-không-đổi-buổi-35) |
| Log rơi vào thư mục lạ / không có quyền ghi | Đường dẫn tương đối theo working directory | Đường dẫn tuyệt đối theo môi trường; container ghi Console | [4.C](README.md#c-đường-dẫn-file-log-tương-đối-buổi-35) |
| Development vẫn ghi sink cũ / cấu hình lai | Khai báo lại `WriteTo` (mảng gộp theo vị trí) | Chỉ override level; hoặc `WriteTo` dạng object có tên | [4.D](README.md#d-khai-báo-lại-writeto-ở-appsettingsdevelopmentjson-buổi-35) |
| App chết lúc khởi động không để lại dấu vết, mất log cuối | Không bootstrap logger / quên `CloseAndFlush` | `try / catch Log.Fatal / finally Log.CloseAndFlush()` | [4.E](README.md#e-không-có-bootstrap-logger--quên-closeandflush-buổi-35) |
| App chạy mà không một dòng log nào | `AddSerilog()` không tham số + bootstrap không sink | Bootstrap `.WriteTo.Console()`; `AddSerilog((services, lc) => ...)` | [4.F](README.md#f-addserilog-không-tham-số-bootstrap-logger-không-sink-buổi-35-gặp-khi-làm-bài) |
| Thấy log "trong `bin/`" là bản cũ | Web SDK chép `*.json` sang `bin/` | Đuôi `.clef` hoặc `<Content Remove="logs/**" />` | [4.G](README.md#g-file-log-json-nằm-trong-thư-mục-project-bị-chép-vào-bin-buổi-35-gặp-khi-chạy) |
| Log một ngày rải ở `_001`, `_002` | Hai process ghi cùng file | Mỗi instance một đường dẫn; `"shared": true` | [4.H](README.md#h-hai-process-ghi-cùng-một-file-log-buổi-35-gặp-khi-chạy) |
| Lọc `EventId` ra cả log của Kestrel | Trùng `EventId` của `ILogger` | Đặt `TicketEventId` | [4.I](README.md#i-tên-property-trùng-eventid-của-framework-buổi-35) |
| Dòng tóm tắt / log exception không có `CorrelationId` | Middleware đặt sau request logging | Đặt correlation middleware đầu tiên | [4.J](README.md#j-middleware-correlation-id-đặt-sai-chỗ-buổi-36) |
| 5–10 dòng mỗi request, báo động giả | `Microsoft.AspNetCore` ở `Information`; 404 ghi `Error` | Framework `Warning` + một dòng request logging | [4.K](README.md#k-log-quá-nhiều-hoặc-sai-level-buổi-36) |
| Dòng log bị phình / giả mạo | Chép nguyên header client (log injection) | Giới hạn độ dài + ký tự, sai thì sinh mới | [4.L](README.md#l-tin-header-correlation-id-của-client-không-kiểm-tra-buổi-36) |
| Kho log thiếu dữ liệu, không ai báo | Sink mạng sập, lỗi bị nuốt | Giữ Console / File; `SelfLog`; giám sát kho log | [4.M](README.md#m-sink-mạng-seq-elasticsearch-sập-mà-không-ai-biết-buổi-36) |
| Token, email nằm trong kho log | Enrich header / body | Chỉ enrich id, che dữ liệu cá nhân | [4.N](README.md#n-ghi-dữ-liệu-nhạy-cảm-vào-log--property-buổi-36) |
| Gấp đôi số dòng, không thêm thông tin | Rải log ở mọi endpoint | Request logging + service ghi sự kiện nghiệp vụ | [4.O](README.md#o-rải-log-ở-mọi-endpoint-buổi-37) |
| Một lỗi thành 3–4 dòng `Error` | Log-and-rethrow | Log một lần ở handler; ngữ cảnh qua scope / `IDiagnosticContext` | [4.P](README.md#p-log-và-ném-lại-log-and-rethrow-buổi-37) |
| Lỗi 400 / 409 biến mất khỏi log | .NET 10 không log exception đã được `IExceptionHandler` xử lý | Handler tự `LogWarning`; hoặc `SuppressDiagnosticsCallback` | [4.Q](README.md#q-tin-rằng-framework-tự-log-exception-buổi-37) |
| `FormatException` khi đọc cả danh sách Mongo | Document lệch kiểu (schema lúc đọc) | Một nơi ghi, `$jsonSchema`, kiểu nullable | [4.R](README.md#r-objectid--dữ-liệu-mongo-đọc-bằng-class-lệch-kiểu-buổi-37) |
| Transaction Mongo lỗi, tự join chậm | Dùng Mongo như relational, server đơn lẻ | Thiết kế theo cách đọc; ràng buộc chéo → relational | [4.S](README.md#s-dùng-mongo-như-relational-buổi-37) |
| Dòng lỗi 400 / 500 mất `TicketEventId` | `UseExceptionHandler` xóa route values | Đọc `IExceptionHandlerFeature.RouteValues` trước | [4.T](README.md#t-lấy-route-value-sau-exception-buổi-37-gặp-khi-chạy) |
| CS0104 `ILogger` mơ hồ | `using Serilog;` cạnh `Microsoft.Extensions.Logging` | Alias, hoặc chỉ dùng `ILogger<T>` ngoài `Program.cs` | — |
| Mongo update "thành công" mà không đổi gì | `_id` sai → `MatchedCount = 0`, không lỗi | Luôn kiểm `MatchedCount` / `ModifiedCount` | — |
| IDE báo CS8795 với `[LoggerMessage]`, build vẫn qua | Language server giữ generator cũ | Restart language server | — |

## 20. Câu hỏi phỏng vấn

1. **Structured logging là gì? Hơn log chữ ở đâu?** Giữ riêng message template và từng property thay vì chuỗi đã ghép → kho log lọc `TicketEventId = 7`, nhóm theo `@mt`, không cần regex; đổi câu chữ không làm trượt bộ lọc. → [1](#1-structured-logging)
2. **`ILogger<T>` và Serilog quan hệ thế nào?** `ILogger<T>` là interface của .NET, code app dùng nó; Serilog là phần thực hiện phía sau, chỉ cấu hình ở `Program.cs` + `appsettings.json`. Đổi sang NLog / OpenTelemetry không sửa code app; test truyền `NullLogger<T>.Instance`. → [2](#2-ilogger-và-serilog)
3. **Vì sao không viết `logger.LogInformation($"Order {id}")`?** Mất property, mỗi giá trị một `@mt` (không nhóm được), ghép chuỗi cả khi level tắt. Viết `"Order {OrderId} created", id`; analyzer `CA2254`. → [3](#3-message-template)
4. **`{Order}` và `{@Order}` khác gì?** `{Order}` ghi `ToString()`; `{@Order}` destructure thành JSON từng field. Chỉ `@` object nhỏ, không dữ liệu nhạy cảm. → [3](#3-message-template)
5. **Các log level? 404 / 400 ghi level nào?** Trace / Debug / Information / Warning / Error / Critical (Serilog: Verbose … Fatal). Ranh giới Warning / Error = hệ thống có tự xử lý được không; 404 / 400 là lỗi người dùng → `Information`. Production: code `Information`, `Microsoft.*` `Warning`. → [4](#4-level-và-lọc)
6. **Đã sửa `Logging:LogLevel` mà log không đổi. Vì sao?** Dùng Serilog thì section `Logging` vô tác dụng; sửa `Serilog:MinimumLevel`. Khai báo lại `WriteTo` ở Development thì mảng gộp theo vị trí → chỉ override level. → [4](#4-level-và-lọc), [13](#13-cấu-hình-serilog-cho-tickethub)
7. **`[LoggerMessage]` hơn `LogInformation` ở đâu?** Code sinh sẵn: kiểm level trước, không boxing, không parse template; sai tham số là lỗi biên dịch; gom một chỗ, `EventId` cố định. `CA1848` gợi ý dùng. → [5](#5-loggermessage-source-generator)
8. **Sink là gì? Production nên ghi ra đâu?** Nơi log đi tới (Console, File, Seq…). Container: Console JSON → hạ tầng gom (Seq, Elasticsearch, Loki); máy chủ không có hạ tầng: File đường dẫn tuyệt đối + giới hạn số file. → [6](#6-sink-và-định-dạng), [17](#17-chọn-cái-nào)
9. **Bootstrap logger để làm gì? Vì sao cần `Log.CloseAndFlush()`?** Logger thật dựng từ cấu hình → lỗi trước đó không ai ghi; bootstrap (Console) bắt được, lỗi chỉ ra Console. `CloseAndFlush` đẩy nốt bộ đệm (Seq gửi theo lô) trước khi thoát. → [7](#7-bootstrap-logger)
10. **Request logging của Serilog khác log mặc định của ASP.NET Core / `UseHttpLogging`?** Một dòng / request với method, path, status, thời gian + property tự thêm; level `Error` cho 5xx. Mặc định framework ghi nhiều dòng; `UseHttpLogging` dùng để xem header / body. → [8](#8-request-logging), [17](#17-chọn-cái-nào)
11. **Enricher và scope là gì? Vì sao log ở tầng Application vẫn có `CorrelationId`?** Enricher gắn property vào mọi log; scope (`BeginScope` + `FromLogContext`) lưu trong `AsyncLocal` nên chảy theo `async` xuống mọi tầng, service không nhận id qua tham số. → [9](#9-enricher-và-scope)
12. **Correlation id là gì? Làm sao mọi log của request đều có?** Id chung để lọc và trả về client. Middleware đọc / kiểm / sinh `X-Correlation-Id`, ghi response, mở scope; đặt **trước** `UseSerilogRequestLogging`. → [14](#14-pipeline-tickethub-correlation-id-request-logging-exception)
13. **TraceId khác correlation id thế nào? Truyền sang service khác ra sao?** TraceId do .NET tạo theo W3C Trace Context, phủ mọi log, `HttpClient` tự gửi `traceparent`; correlation id tự viết, chỉ trong scope, truyền bằng `DelegatingHandler`. TraceId cho OpenTelemetry, correlation id cho con người. → [10](#10-correlation-id-và-traceid)
14. **Vì sao log exception 500 hay mất ngữ cảnh? Sửa thế nào?** Log chỉ nhận scope bao quanh chỗ ghi; exception bay ra ngoài, scope trong service đã đóng. Gom về dòng tóm tắt: `IDiagnosticContext.Set` + `SetException` trong `IExceptionHandler` cuối. → [11](#11-exception-có-ngữ-cảnh)
15. **.NET 10: exception đã được `IExceptionHandler` xử lý (trả `true`) có được log không?** Không — diagnostics bị tắt; handler phải tự `LogWarning`, hoặc bật lại bằng `SuppressDiagnosticsCallback`. → [11](#11-exception-có-ngữ-cảnh)
16. **Vì sao không log-and-rethrow? Log nên đặt ở tầng nào?** Một lỗi thành nhiều dòng `Error`, đếm sai. Request logging lo HTTP, service ghi sự kiện nghiệp vụ, handler ghi lỗi một lần. → [12](#12-log-cái-gì-ở-tầng-nào)
17. **Seq (sink mạng) sập thì app thế nào?** App vẫn chạy, log mất âm thầm. Giữ Console / File, `SelfLog.Enable`, giám sát kho log. → [15](#15-seq)
18. **Những gì không được ghi vào log?** Mật khẩu, token, header `Authorization`, body, email, dữ liệu cá nhân; header client phải kiểm (log injection). Chỉ enrich id. → [9](#9-enricher-và-scope), [19](#19-bẫy-hay-gặp)
19. **MongoDB: embed hay reference? Vì sao transaction lỗi trên server đơn lẻ?** Embed khi con luôn đọc cùng cha, số lượng có giới hạn; reference khi con lớn / dùng chung. Transaction cần oplog của replica set → `Standalone servers do not support transactions`. → [16.2](#162-embed-hay-reference), [16.10](#1610-transaction-cần-replica-set)
20. **MongoDB khác PostgreSQL + `jsonb` thế nào, khi nào chọn?** Cùng schema lúc đọc; Mongo index đường dẫn bất kỳ, `$inc` nguyên tử, sharding sẵn, transaction tốn hơn. TicketHub giữ lõi ở Postgres, Mongo chỉ khi có nhu cầu đo được. → [16.12](#1612-mongodb-và-postgresql-jsonb)

## 21. Nguồn

- Logging trong .NET / ASP.NET Core: https://learn.microsoft.com/en-us/dotnet/core/extensions/logging · https://learn.microsoft.com/en-us/aspnet/core/fundamentals/logging/
- `[LoggerMessage]` source generator: https://learn.microsoft.com/en-us/dotnet/core/extensions/logger-message-generator · CA1848: https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/ca1848 · CA2254: https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/ca2254
- HTTP logging: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/http-logging/
- Xử lý lỗi, `IExceptionHandler`: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling · breaking change .NET 10 (diagnostics bị tắt khi handler trả `true`): https://learn.microsoft.com/en-us/dotnet/core/compatibility/aspnet-core/10/exception-handler-diagnostics-suppressed
- Serilog: https://serilog.net/ · wiki (message template, cấu hình, enrichment): https://github.com/serilog/serilog/wiki · message templates: https://messagetemplates.org/
- Serilog.AspNetCore (bootstrap logger, request logging): https://github.com/serilog/serilog-aspnetcore · Settings.Configuration: https://github.com/serilog/serilog-settings-configuration · Sinks.File: https://github.com/serilog/serilog-sinks-file · Formatting.Compact (CLEF): https://github.com/serilog/serilog-formatting-compact
- Seq: https://docs.datalust.co/docs · image: https://hub.docker.com/r/datalust/seq
- W3C Trace Context: https://www.w3.org/TR/trace-context/ · OpenTelemetry .NET: https://opentelemetry.io/docs/languages/dotnet/
- MongoDB: https://www.mongodb.com/docs/manual/ · ObjectId: https://www.mongodb.com/docs/manual/reference/method/objectid/ · transaction: https://www.mongodb.com/docs/manual/core/transactions/ · C# driver: https://www.mongodb.com/docs/drivers/csharp/current/
