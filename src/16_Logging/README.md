# Mục 16: Logging — Serilog, structured logging, correlation id

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Log Frameworks (Serilog, NLog) · Kế hoạch TECH: buổi #35–37
>
> Phiên bản: .NET 10, `Serilog.AspNetCore` 10.0.0 (kéo theo Serilog 4.3.0, `Serilog.Sinks.Console` 6.1.1, `Serilog.Sinks.File` 7.0.0, `Serilog.Formatting.Compact` 3.0.0, `Serilog.Settings.Configuration` 10.0.0); buổi 36: `Serilog.Sinks.Seq` 9.1.0, `Serilog.Enrichers.Environment` 3.0.1, Seq 2026.1 (`datalust/seq`); buổi 37: `MongoDB.Driver` 3.13.0, MongoDB 8.3 (`mongo:8`) — project [MongoLab/](MongoLab/). Làm **trên repo [TicketHub](https://github.com/Duon0402/TicketHub)**.
>
> Buổi 35–37 làm **trên repo TicketHub** (Serilog, correlation id, Seq, log nghiệp vụ, exception có ngữ cảnh); buổi 37 thêm project console [MongoLab/](MongoLab/) (MongoDB).
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - *(Buổi 35)* Hiểu **structured logging** khác log chữ thường thế nào, và vì sao nó tìm / lọc được.
  - *(Buổi 35)* Phân biệt `ILogger<T>` (abstraction của .NET, code app dùng) với Serilog (thư viện cắm vào phía sau).
  - *(Buổi 35)* Viết **message template** đúng: `{EventId}`, `{@Order}` — không nội suy chuỗi `$"..."`.
  - *(Buổi 35)* Cấu hình Serilog bằng `appsettings.json`: level tối thiểu, override theo namespace, ghi **Console** (cho người đọc) và **File JSON** theo ngày (cho máy đọc).
  - *(Buổi 35)* Bắt được lỗi lúc khởi động bằng **bootstrap logger**.
  - *(Buổi 35)* Nền cho buổi #36 (enricher, correlation id) và #37 (log toàn bộ endpoint, exception có ngữ cảnh).
  - *(Buổi 36)* Chọn **level** đúng cho từng loại log; giảm ồn bằng một dòng tóm tắt cho mỗi request.
  - *(Buổi 36)* Hiểu **enricher**: gắn thêm property cho log mà không phải viết vào từng câu `LogInformation`.
  - *(Buổi 36)* Gắn **correlation id** cho mỗi request: mọi log trong request mang cùng một id, client nhận lại id đó để báo lỗi.
  - *(Buổi 36)* Phân biệt correlation id tự làm với **TraceId** (W3C Trace Context) .NET có sẵn — nền cho tracing nhiều service (OpenTelemetry, microservices).
  - *(Buổi 36)* Thêm một **sink** thứ ba: **Seq** — giao diện web tìm / lọc structured log.
  - *(Buổi 37)* Biết **log cái gì, ở đâu**: request logging lo "request nào"; service ghi **sự kiện nghiệp vụ**; không rải `LogInformation` vào từng endpoint.
  - *(Buổi 37)* Viết log bằng **`[LoggerMessage]`** (source generator): một chỗ cho mọi câu log của module, có mã `EventId` cố định.
  - *(Buổi 37)* Hiểu exception đi qua pipeline thế nào trong .NET 10, **vì sao log exception mất ngữ cảnh**, và cách gom exception + ngữ cảnh về **một dòng**.
  - *(Buổi 37)* Thử MongoDB: ghi / đọc / lọc / index / cập nhật nguyên tử; thấy lại schema lúc đọc (mục 15) và giới hạn transaction.

- **Vị trí trong lộ trình**:
  - Dựa trên mục 13 (Clean Architecture: Application chỉ biết `ILogger<T>`), mục 14 (TicketHub), mục 15 (document database, schema lúc đọc, Elasticsearch).
  - Sau mục này: OpenTelemetry / distributed tracing (TraceId qua nhiều service), Outbox (#68), giám sát và cảnh báo.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Log chữ và structured log (buổi 35)

Log chữ thường là một **chuỗi đã ghép sẵn**:

```
[11:18:19 INF] Published event 7 by u-42
```

Muốn tìm "mọi log của sự kiện 7" phải dò chuỗi (regex) — dễ trượt khi câu chữ đổi.

**Structured log** giữ riêng hai thứ: **mẫu câu** (message template) và **các giá trị** (property):

```json
{"@t":"2026-11-11T04:18:19.42Z","@mt":"Published event {EventId} by {UserId}","EventId":7,"UserId":"u-42"}
```

→ Hệ thống gom log (Seq, Elasticsearch / Kibana — mục 15) lọc được `EventId = 7`, đếm theo `UserId`, nhóm theo `@mt` ("câu log này xuất hiện bao nhiêu lần") mà không cần regex.

### B. `ILogger<T>` và Serilog — ai làm gì (buổi 35)

| | Là gì | Ai dùng |
|---|---|---|
| `ILogger<T>` (`Microsoft.Extensions.Logging.Abstractions`) | **Interface** ghi log của .NET | Code app: service, endpoint, handler |
| Serilog | **Thư viện thực hiện**: lọc level, định dạng, ghi ra đâu (sink) | Chỉ `Program.cs` + `appsettings.json` biết đến |

`AddSerilog(...)` thay phần xử lý phía sau của `ILogger<T>` bằng Serilog → code app **không đổi một dòng**, không `using Serilog` ở đâu ngoài `Program.cs`.

Clean Architecture (mục 13): tầng Application chỉ tham chiếu package `Microsoft.Extensions.Logging.Abstractions` (interface), **không** tham chiếu Serilog. Đổi Serilog sang NLog = sửa `Program.cs`.

### C. Message template — viết thế nào (buổi 35)

```csharp
logger.LogInformation("Published event {EventId} by {UserId}", id, sub);   // ✅ template + giá trị
logger.LogInformation($"Published event {id} by {sub}");                     // ❌ nội suy chuỗi
```

| Viết | Trong file JSON | Ghi chú |
|---|---|---|
| `"... {EventId}", id` | `"EventId": 7` | Giá trị điền theo **thứ tự**, không theo tên biến |
| `$"... {id}"` | Không có property nào, `@mt` là chuỗi đã ghép | Mỗi giá trị khác nhau tạo một `@mt` khác → không nhóm được; vẫn tốn công ghép chuỗi kể cả khi level bị tắt |
| `"... {Order}", order` | `"Order": "{ Id = 7, Total = 250000, Seats = System.String[] }"` | Object → gọi `ToString()` |
| `"... {@Order}", order` | `"Order": {"Id":7,"Total":250000,"Seats":["A1","A2"]}` | `@` = **destructure**: tách object thành các field |

Tên trong `{}` viết PascalCase, **cố định** (`EventId` ở mọi chỗ) để lọc chung được. Chỉ `@` object nhỏ, không chứa dữ liệu nhạy cảm (mật khẩu, token).

### D. Level và lọc (buổi 35)

Thứ tự: `Verbose` < `Debug` < `Information` < `Warning` < `Error` < `Fatal`. `MinimumLevel` = mức thấp nhất được ghi.

```json
"MinimumLevel": {
  "Default": "Information",
  "Override": { "Microsoft.AspNetCore": "Warning" }
}
```

`Override` theo **namespace** của nơi ghi log (`SourceContext`): code TicketHub ghi từ `Information`, còn framework ASP.NET Core chỉ từ `Warning` (bớt ồn).

Dùng Serilog thì section `"Logging": { "LogLevel": ... }` mặc định của .NET **hết tác dụng** — Serilog đọc section `"Serilog"` của nó (đã thử: `Logging:LogLevel:Default = Warning` nhưng log `Information` vẫn ra).

### E. Sink — ghi ra đâu (buổi 35)

**Sink** = nơi log đi tới. Một log ghi ra nhiều sink cùng lúc:

| Sink | Định dạng | Cho ai |
|---|---|---|
| Console | Chữ: `[11:18:19 INF] Published event 7 by u-42` | Người đọc khi dev |
| File | **JSON mỗi dòng một log** (`CompactJsonFormatter`) | Máy đọc: công cụ gom log, `grep`, `jq` |

Các field của `CompactJsonFormatter`:

| Field | Ý nghĩa |
|---|---|
| `@t` | Thời điểm, **UTC** |
| `@mt` | Message template (chưa điền giá trị) |
| `@l` | Level — **không có** nghĩa là `Information` (bỏ cho gọn) |
| `@x` | Exception (stack trace) nếu có |
| `@tr`, `@sp` | Trace id, span id — ASP.NET Core tự gắn cho mỗi request (dùng ở #36) |
| còn lại | Property: `EventId`, `SourceContext` (class ghi log), `RequestPath`… |

Muốn có thêm câu đã điền giá trị (`@m`) → `RenderedCompactJsonFormatter`.

File theo ngày: `"path": "logs/log-.json", "rollingInterval": "Day"` → `logs/log-20261111.json`, qua ngày tạo file mới; mặc định giữ **31 file** gần nhất (`retainedFileCountLimit`).

**Đường dẫn tương đối tính theo thư mục đang đứng (working directory)**, không theo thư mục project (đã thử: chạy file `.exe` từ thư mục khác → `logs/` sinh ở thư mục đó). `dotnet run --project` đặt working directory = thư mục project → `src/TicketHub.Api/logs/`.

### F. Bootstrap logger — log được cả lỗi lúc khởi động (buổi 35)

Serilog cấu hình bằng `appsettings.json` → chỉ dựng được **sau khi** đọc cấu hình. Lỗi xảy ra trước đó (thiếu connection string, `ValidateOnBuild` hỏng) thì không có logger nào ghi.

Hai giai đoạn:

```csharp
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();          // 1. logger tạm, chỉ Console

try
{
    var builder = WebApplication.CreateBuilder(args);
    builder.Services.AddSerilog((services, lc) => lc
        .ReadFrom.Configuration(builder.Configuration)   // 2. logger thật theo appsettings
        .ReadFrom.Services(services));
    // ...
    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Host terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();               // đẩy nốt log còn trong bộ đệm trước khi thoát
}
```

Lỗi lúc khởi động chỉ ra **Console** (logger tạm), không vào file — sink File chưa được dựng.

### G. Chọn level (buổi 36)

| Level | Khi nào | Ví dụ TicketHub |
|---|---|---|
| `Verbose` / `Trace` | Chi tiết từng bước, chỉ bật khi dò lỗi | giá trị từng biến trong vòng lặp |
| `Debug` | Thông tin cho dev, tắt ở production | câu SQL của EF (`Database.Command`) |
| `Information` | **Sự kiện nghiệp vụ** đáng ghi lại, luồng bình thường | sự kiện được publish / hủy, đơn được tạo |
| `Warning` | Bất thường nhưng hệ thống tự xử lý được | xóa cache lỗi (đã lưu DB), retry lần 2, sắp hết vé |
| `Error` | Một thao tác **thất bại**, cần người xem | request 500, gọi cổng thanh toán lỗi |
| `Fatal` | Cả app không chạy được | thiếu connection string lúc khởi động |

Quy tắc: production thường để `Information` cho code của mình, `Warning` cho framework (`Microsoft.*`). Lỗi do người dùng (400, 404) **không** phải `Error` — không có gì cần sửa.

### H. Request logging — một dòng cho mỗi request (buổi 36)

ASP.NET Core mặc định ghi nhiều dòng `Information` cho mỗi request (bắt đầu, chọn endpoint, kết thúc…) → đã tắt bằng `Override: Microsoft.AspNetCore = Warning` ở #35, nhưng mất luôn thông tin "request nào, mất bao lâu".

`app.UseSerilogRequestLogging()` ghi **một dòng** khi request kết thúc:

```
HTTP GET /events/5 responded 200 in 22.2483 ms
```

với property `RequestMethod`, `RequestPath`, `StatusCode`, `Elapsed`. Level tự chọn theo kết quả: 5xx hoặc exception → `Error`, còn lại `Information`.

Thêm property cho riêng dòng này bằng `EnrichDiagnosticContext`:

```csharp
app.UseSerilogRequestLogging(options =>
{
    options.EnrichDiagnosticContext = (diagnostic, http) =>
    {
        diagnostic.Set("UserAgent", http.Request.Headers.UserAgent.ToString());
    };
});
```

Callback chạy **lúc request kết thúc** → đọc được cả thông tin do middleware phía sau tạo ra (vd. `http.User` sau khi xác thực), dù `UseSerilogRequestLogging` đứng trước `UseAuthentication`.

Property set qua `EnrichDiagnosticContext` **chỉ nằm trên dòng tóm tắt** (đã thử trên Seq: dòng `HTTP POST ... responded 204` có `UserId`, dòng `Event ... published` và các câu SQL cùng request thì không). Muốn mọi dòng có `UserId` → mở scope riêng sau `UseAuthentication`, như cách làm với `CorrelationId`.

### I. Enricher — gắn property tự động (buổi 36)

**Enricher** thêm property vào **mọi** log đi qua nó:

| Cách | Gắn gì | Phạm vi |
|---|---|---|
| `"Properties": { "Application": "TicketHub" }` | Giá trị cố định | Mọi log của app — phân biệt app khi nhiều service ghi chung một Seq |
| `"Enrich": ["WithMachineName"]` (package `Serilog.Enrichers.Environment`) | Tên máy | Mọi log — biết log từ instance nào |
| `"Enrich": ["FromLogContext"]` + `logger.BeginScope(...)` | Giá trị theo **ngữ cảnh** | Chỉ các log ghi **bên trong** scope |

`BeginScope` là API của `ILogger` (không phải Serilog) → middleware không phụ thuộc Serilog:

```csharp
using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = id }))
{
    await next(context);   // mọi log trong phần còn lại của request mang CorrelationId
}
```

Scope chảy theo `async` (`AsyncLocal`), kết thúc khi ra khỏi `using`.

### J. Correlation id và TraceId (buổi 36)

**Vấn đề:** nhiều request chạy song song → log xen kẽ nhau; lọc "mọi log của request bị lỗi" cần một id chung.

**TraceId có sẵn** — ASP.NET Core tạo cho mỗi request một `Activity` theo chuẩn **W3C Trace Context**; Serilog ghi ra `@tr` (đã thấy ở #35). Nếu request đến kèm header `traceparent: 00-<trace-id>-<span-id>-01`, .NET **dùng lại trace-id** đó (đã thử: `@tr` = trace-id của header) → một chuỗi gọi qua nhiều service chung một trace-id; `HttpClient` tự gửi `traceparent` cho service tiếp theo.

**Correlation id tự làm** (`X-Correlation-Id`) — vẫn hay gặp vì:
- Dễ cho **client / bộ phận hỗ trợ**: trả về trong response header, người dùng báo "lỗi với mã abc-123".
- Hệ thống cũ, cổng thanh toán, message queue chưa hiểu `traceparent`.

| | TraceId (`@tr`) | `X-Correlation-Id` |
|---|---|---|
| Ai tạo | .NET tự động | Middleware mình viết |
| Có ở log ngoài middleware | **Có** — kể cả log của exception handler | Chỉ trong scope |
| Qua service khác | `HttpClient` tự truyền `traceparent` | Phải tự thêm header |
| Hướng hiện đại | OpenTelemetry, distributed tracing | Thêm cho client / hệ thống cũ |

Buổi này làm cả hai: viết middleware correlation id, và thấy TraceId có sẵn.

### K. Thứ tự middleware quyết định log nào có id (buổi 36)

Pipeline chạy từ ngoài vào trong, rồi quay ra. Scope `CorrelationId` chỉ phủ những gì chạy **bên trong** middleware đó.

```
CorrelationIdMiddleware      ← mở scope
  UseSerilogRequestLogging   ← dòng tóm tắt ghi lúc quay ra, VẪN trong scope → có CorrelationId
    UseExceptionHandler      ← log exception VẪN trong scope
      ... endpoint
```

Đặt `CorrelationIdMiddleware` **sau** `UseSerilogRequestLogging` → dòng tóm tắt ghi khi scope đã đóng → **không có** `CorrelationId` (đã thử). Log của middleware nằm ngoài (vd. trang lỗi Development tự đặt ở ngoài cùng) cũng không có — nhưng vẫn có `@tr`.

### L. Sink Seq — xem log như một database (buổi 36)

**Seq** là server nhận structured log qua HTTP, có giao diện web để lọc theo property:

```
CorrelationId = 'abc-123'
TicketEventId = '01a1c8f5-...' and @Level = 'Warning'
StatusCode >= 500
```

Miễn phí cho một người dùng khi dev. Chạy bằng Docker:

```
docker run -d --name tickethub-seq -e ACCEPT_EULA=Y -e SEQ_FIRSTRUN_NOAUTHENTICATION=true -p 8081:80 -p 5341:5341 datalust/seq:latest
```

`8081` = giao diện web, `5341` = cổng nhận log. Sink Seq gửi theo **lô**, chạy nền: Seq tắt thì app vẫn trả lời bình thường, log Seq **mất âm thầm** (đã thử: request vẫn 200, không báo lỗi).

Seq, Elasticsearch + Kibana (mục 15), Grafana Loki cùng một vai trò: kho gom log tập trung. Production thường ghi Console → hạ tầng gom về kho, thay vì app ghi file.

### M. Log cái gì, ở tầng nào (buổi 37)

| Tầng | Ghi gì | Ví dụ TicketHub |
|---|---|---|
| Request logging (#36) | **Mỗi request một dòng**: method, path, status, thời gian, `UserId`, `CorrelationId` | `HTTP POST /api/organizer/events/{id}/publish responded 204 in 28 ms` |
| Application (service) | **Sự kiện nghiệp vụ** đã xảy ra, sau khi lưu thành công | `Event X published by organizer Y` |
| Application | **Tín hiệu bảo mật / bất thường** | organizer gọi vào sự kiện không phải của mình → `Warning` |
| Exception handler | Lỗi đã xử lý (400, 409) → `Warning`; lỗi chưa xử lý (500) → `Error` kèm exception | `Business rule violated: Only a draft event can be edited` |

Endpoint **không** cần log riêng: request logging đã có "ai gọi gì, kết quả ra sao". Thêm `LogInformation("Calling publish")` vào từng endpoint chỉ nhân đôi số dòng.

### N. `[LoggerMessage]` — log bằng source generator (buổi 37)

```csharp
internal static partial class EventsLog
{
    [LoggerMessage(EventId = 1004, Level = LogLevel.Information,
        Message = "Event {TicketEventId} published by organizer {OrganizerId}")]
    public static partial void EventPublished(this ILogger logger, Guid ticketEventId, string organizerId);
}

_logger.EventPublished(eventId, organizerSub);   // gọi như một method bình thường
```

So với `_logger.LogInformation("...", a, b)`:
- **Nhanh hơn**: generator sinh sẵn code — không tạo mảng `object[]`, không đóng hộp (boxing) `Guid` / `int`, không phân tích template mỗi lần gọi, kiểm tra level trước khi làm gì.
- **Kiểm tra lúc build**: template có `{TicketEventId}` mà thiếu tham số tương ứng → lỗi biên dịch.
- **Một chỗ** cho mọi câu log của module → tên property thống nhất.
- **`EventId` có nghĩa** (bẫy 4.I của #35): mã cố định `1004` cho "publish" → lọc `EventId.Id = 1004` vẫn đúng khi câu chữ đổi. Analyzer `CA1848` gợi ý chuyển sang cách này.

### O. Exception đi qua pipeline (.NET 10) (buổi 37)

```
CorrelationIdMiddleware          ← scope CorrelationId
  UseSerilogRequestLogging       ← dòng tóm tắt (đọc IDiagnosticContext)
    UseExceptionHandler          ← gọi lần lượt các IExceptionHandler đã đăng ký
      endpoint → service         ← scope nghiệp vụ (nếu có) — đóng khi exception bay ra
```

Đã thử 3 trường hợp:

| Trường hợp | Log tự có |
|---|---|
| Lỗi nghiệp vụ, `IExceptionHandler` trả `true` (400) | **Không có dòng exception nào** — .NET 10 không log exception đã được handler xử lý; dòng tóm tắt chỉ ghi `responded 400`, mất lý do |
| Lỗi chưa xử lý (500) | `ExceptionHandlerMiddleware` ghi `Error` + exception, có `CorrelationId` nhưng **mất** property của scope trong service (scope đã đóng khi exception lan ra); dòng tóm tắt `Error` 500 **không** kèm exception |
| Bình thường | Log nghiệp vụ + dòng tóm tắt |

→ Muốn "exception có ngữ cảnh" phải tự làm hai việc:
1. Lỗi đã xử lý: handler **tự ghi** `Warning` (lý do, loại lỗi).
2. Lỗi 500: đưa exception lên **dòng tóm tắt** — nơi đã có sẵn `CorrelationId`, `UserId`, đường dẫn, thời gian.

### P. `IDiagnosticContext` — gom ngữ cảnh về một dòng (buổi 37)

`IDiagnosticContext` (Serilog) gắn property vào **dòng tóm tắt request**, kể cả khi exception đã làm các scope đóng:

- `diagnostic.Set("TicketEventId", ...)` — set ở `EnrichDiagnosticContext` từ **route value** (`http.GetRouteValue("id")`) → mọi endpoint có `{id}` tự có, không sửa từng endpoint.
- `diagnostic.SetException(exception)` — trong một `IExceptionHandler` đăng ký **cuối cùng**, trả `false` → dòng tóm tắt thành:

```
[ERR] (c-crash) HTTP POST /events/7/publish responded 500 in 0.4 ms
System.TimeoutException: Redis timeout
   at ...
```

với đủ `TicketEventId`, `UserId`, `CorrelationId`, `@x` trên **một** dòng (đã thử). `ExceptionHandlerMiddleware` vẫn ghi dòng riêng của nó → hai dòng `Error` cho một lỗi; muốn bỏ thì override level `Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware` lên `Fatal` (tùy chọn — chỉ làm khi chắc dòng tóm tắt luôn có exception).

`IDiagnosticContext` là của Serilog → chỉ dùng ở tầng Api, không đưa vào Application.

**Route value khi có exception:** `UseExceptionHandler` **xóa route values** (và endpoint) trước khi gọi các handler, rồi chạy lại phần còn lại của pipeline → lúc dòng tóm tắt được ghi, `http.GetRouteValue("id")` ra `null` với request lỗi (400, 500) dù request thành công thì có (gặp khi chạy). Bản gốc còn trong `IExceptionHandlerFeature.RouteValues`:

```csharp
var routeValues = http.Features.Get<IExceptionHandlerFeature>()?.RouteValues ?? http.Request.RouteValues;
if (routeValues.TryGetValue("id", out var ticketEventId) && ticketEventId != null)
{
    diagnostic.Set("TicketEventId", ticketEventId);
}
```

### Q. MongoDB — document database (buổi 37)

| PostgreSQL (mục 15) | MongoDB |
|---|---|
| Database → bảng → dòng | Database → **collection** → **document** (BSON — JSON có thêm kiểu `ObjectId`, ngày, số nguyên / thực…) |
| `CREATE TABLE` trước | Collection tự tạo khi ghi lần đầu; không schema |
| Khóa chính tự chọn | `_id` bắt buộc, mặc định `ObjectId` (12 byte: 4 byte thời gian + 5 byte ngẫu nhiên theo tiến trình + 3 byte bộ đếm) |
| `WHERE attrs->>'genre' = 'rock'` | `Filter.Eq("attrs.genre", "rock")` — chấm vào field lồng nhau |
| `CREATE INDEX` (B-tree, GIN) | `createIndex({"attrs.genre": 1})` — index trên **đường dẫn bất kỳ** trong document |
| `EXPLAIN`: Seq Scan / Index Scan | `explain()`: **`COLLSCAN`** / **`IXSCAN`** |
| `UPDATE ... SET sold = sold + 2` | `UpdateOne(filter, Update.Inc("sold", 2))` — nguyên tử trên **một** document |
| Transaction nhiều bảng: luôn có, kể cả một máy | Transaction nhiều document: **có từ 4.0** (2018; sharded từ 4.2) nhưng chỉ trên **replica set** / sharded cluster — dựa vào oplog (nhật ký thao tác) mà replica set dùng để đồng bộ. Server đơn lẻ → `NotSupportedException: Standalone servers do not support transactions`; replica set **một node** (`mongod --replSet rs0` + `rs.initiate()`) → `Abort` hủy cả 2 insert, `Commit` lưu (đã thử cả hai) |

Thiết kế Mongo: gom dữ liệu **hay đọc cùng nhau** vào một document (sự kiện + hạng vé lồng bên trong) → một lần đọc là đủ, cập nhật trong một document là nguyên tử. Dữ liệu cần ràng buộc chéo nhiều document (giữ vé + tạo đơn + trừ tồn kho) → relational dễ hơn (mục 15.G).

### R. Driver .NET: `BsonDocument` và class có kiểu (buổi 37)

- `IMongoCollection<BsonDocument>` — làm việc như từ điển, field tên gì cũng được, không kiểm tra gì.
- `IMongoCollection<EventDoc>` — ánh xạ sang class; lọc bằng LINQ `e => e.City == "Huế"`; `[BsonIgnoreExtraElements]` bỏ qua field class không khai báo; `[BsonElement("title")]` đổi tên field.

Schema lúc đọc (mục 15.D) lặp lại: document `"ageLimit": "mười tám"` **ghi thành công**; đọc bằng class có `int? AgeLimit` → `FormatException` **lúc đọc** (đã thử) — và lỗi nằm ở document nào thì phải tự tìm.

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Serilog cho TicketHub — console chữ, file JSON (buổi 35)

**Đã làm sẵn:**
- Package `Serilog.AspNetCore` 10.0.0 trong `TicketHub.Api`.
- Package `Microsoft.Extensions.Logging.Abstractions` 10.0.14 trong `TicketHub.Events.Application` (chỉ interface, không Serilog).
- `TODO (buổi #35)` ở 3 chỗ: `Program.cs`, `appsettings.json`, `OrganizerEventService.cs`.
- `logs/` đã nằm trong `.gitignore` của TicketHub.

**Bạn viết:** bước 1–3.

**Bước 1 — `appsettings.json`.** Thay section `"Logging"` bằng `"Serilog"`:
- `MinimumLevel`: `Default` = `Information`; `Override`: `Microsoft.AspNetCore` = `Warning`.
- `WriteTo` là **mảng** 2 sink:
  - `{ "Name": "Console" }`
  - `{ "Name": "File", "Args": { "path": ..., "rollingInterval": ..., "formatter": ... } }` — file `logs/log-.clef` theo ngày (đuôi `.clef`, không dùng `.json` — bẫy 4.G); formatter ghi bằng tên đầy đủ kèm assembly: `"Serilog.Formatting.Compact.CompactJsonFormatter, Serilog.Formatting.Compact"`.

Trong `appsettings.Development.json`: section `"Logging"` ở đó cũng bỏ; muốn xem câu SQL của EF thì thêm `"Serilog": { "MinimumLevel": { "Override": { "Microsoft.EntityFrameworkCore.Database.Command": "Information" } } }` — **chỉ** override level, không khai báo lại `WriteTo` (bẫy 4.D).

**Bước 2 — `Program.cs`.** Theo mục 2.F: bootstrap logger → `try` bọc từ `CreateBuilder` tới `app.Run()` → `AddSerilog(...)` đọc cấu hình → `catch` ghi `Log.Fatal` → `finally` `Log.CloseAndFlush()`. Cần `using Serilog;`.

**Bước 3 — `OrganizerEventService`.** Inject `ILogger<OrganizerEventService>`; sau khi publish / hủy **thành công** (sau `SaveChangesAsync`), ghi một log `Information` bằng message template có `TicketEventId` và `OrganizerId` (không đặt `EventId` — bẫy 4.I) (giá trị `organizerSub`).

**Bước 4 — chạy và xem.** Cần `tickethub-db`, `tickethub-redis`, Identity đang chạy (như buổi #33).

```
cd /d D:\MyData\MyProjects\TicketHub
dotnet run --project src/TicketHub.Api
```

Lấy token, tạo một sự kiện nháp rồi publish bằng `TicketHub.Api.http` (như buổi #49). Xem:
- Console: dòng log publish dạng chữ.
- File: `src/TicketHub.Api/logs/log-<ngày>.clef` — tìm dòng có `TicketEventId`.

**Bước 5 — thử nội suy.** Tạm đổi log ở bước 3 sang `$"..."`, chạy lại, publish một sự kiện khác, so 2 dòng trong file JSON (câu đoán 2). Đổi lại như cũ.

**Bước 6 — lỗi lúc khởi động.** Tạm đổi tên key `"Redis"` trong `appsettings.Development.json` thành `"RedisX"`, chạy (câu đoán 4). Đổi lại.

**Đoán trước khi chạy:**
1. Sau khi dùng Serilog, nếu vẫn để `"Logging": { "LogLevel": { "Default": "Warning" } }` thì log `Information` của bạn còn ra không?
2. Bước 5: dòng JSON của log nội suy `$"..."` có property `EventId` không? `@mt` trông thế nào?
3. Ghi `"Order {Order}"` và `"Order {@Order}"` với cùng một object `new { Id = 7, Seats = new[] { "A1" } }` — mỗi cái ra gì trong JSON?
4. Bước 6: log `Fatal` xuất hiện ở Console, ở file, hay cả hai?
5. Dòng log `Information` trong file JSON có field `@l` không?
6. `dotnet run --project src/TicketHub.Api` chạy từ thư mục gốc repo — thư mục `logs/` sinh ra ở đâu?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. **Còn ra** — Serilog không đọc `Logging:LogLevel`; level do `Serilog:MinimumLevel` quyết định.
2. **Không** — chỉ có `@mt` là chuỗi đã ghép sẵn (`"Interpolated: published event 7 by u-42"`), không property `EventId` / `UserId` → không lọc được theo `EventId`.
3. `{Order}` → `"Order": "{ Id = 7, ... Seats = System.String[] }"` (chuỗi từ `ToString()`); `{@Order}` → `"Order": {"Id":7,"Seats":["A1"]}` (object JSON thật).
4. **Chỉ Console** — `[.. FTL] Host terminated unexpectedly` + stack trace; file không có (lúc đó mới có bootstrap logger, sink File chưa dựng; thư mục `logs/` không được tạo nếu chưa có).
5. **Không** — `CompactJsonFormatter` bỏ `@l` khi là `Information`; `Warning` trở lên mới có `"@l":"Warning"`.
6. `src/TicketHub.Api/logs/` — `dotnet run` đặt working directory là thư mục project; chạy `.exe` từ thư mục khác thì `logs/` sinh ở thư mục đó.

</details>

### B. Correlation id, request logging, enricher và Seq — TicketHub (buổi 36)

**Đã làm sẵn:**
- Package `Serilog.Sinks.Seq` 9.1.0, `Serilog.Enrichers.Environment` 3.0.1 trong `TicketHub.Api`.
- Khung `src/TicketHub.Api/Logging/CorrelationIdMiddleware.cs` (hằng `HeaderName`, constructor, `TODO`). Build còn cảnh báo `logger` chưa dùng — hết khi viết xong.
- `TODO (buổi #36)` trong `Program.cs` ngay trên `UseExceptionHandler`.

**Bạn viết:** bước 2–4.

**Bước 1 — chạy Seq.** Lệnh `docker run` ở mục 2.L. Mở http://localhost:8081.

**Bước 2 — `appsettings.json`** (section `Serilog`):
- `"Enrich": ["FromLogContext", "WithMachineName"]`
- `"Properties": { "Application": "TicketHub" }`
- Thêm sink thứ ba vào `WriteTo`: `{ "Name": "Seq", "Args": { "serverUrl": "http://localhost:5341" } }`
- Sink Console: thêm `"Args": { "outputTemplate": "[{Timestamp:HH:mm:ss} {Level:u3}] ({CorrelationId}) {Message:lj}{NewLine}{Exception}" }` để thấy id ngay trên Console.

**Bước 3 — `CorrelationIdMiddleware`.** Làm 3 TODO: đọc header (không có → `Guid.NewGuid().ToString("N")`), ghi vào response header, `BeginScope` bao quanh `await next(context)`.

**Bước 4 — `Program.cs`.** Đăng ký `app.UseMiddleware<CorrelationIdMiddleware>()` và `app.UseSerilogRequestLogging(...)` theo thứ tự ở mục 2.K; trong `EnrichDiagnosticContext` set `UserId` = claim `sub` của `http.User` (khách chưa đăng nhập → không set).

**Bước 5 — chạy và xem.**
1. Gọi `GET /api/events` **hai lần**: một lần không header, một lần kèm `X-Correlation-Id: thu-36`. Xem response header và Console.
2. Publish một sự kiện (token như #35). Trên Seq lọc `CorrelationId = '<id của request publish>'` → thấy những dòng nào?
3. Gọi một request lỗi 404 (`GET /api/events/<guid bất kỳ>`) → dòng tóm tắt level gì?

**Bước 6 — đổi thứ tự.** Tạm đặt `UseMiddleware<CorrelationIdMiddleware>()` **sau** `UseSerilogRequestLogging`, gọi lại 5.1 (câu đoán 3). Đổi lại.

**Bước 7 — tắt Seq.** `docker stop tickethub-seq`, gọi `GET /api/events` (câu đoán 5). `docker start tickethub-seq`.

**Đoán trước khi chạy:**
1. Gọi `GET /api/events` không gửi `X-Correlation-Id` — response có header này không?
2. Request publish: dòng "Event ... published" ghi trong `OrganizerEventService` (tầng Application, không biết gì về middleware) có `CorrelationId` không?
3. Bước 6: sau khi đổi thứ tự, dòng `HTTP GET ... responded 200` còn `CorrelationId` không? Còn dòng log trong endpoint?
4. Bước 5.3: request trả 404 — dòng tóm tắt ghi level `Information`, `Warning` hay `Error`?
5. Bước 7: Seq tắt — request trả lỗi, chậm hẳn, hay bình thường?
6. Gửi kèm header `traceparent: 00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01` — `@tr` của các log trong request là gì?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. **Có** — middleware sinh id mới (32 ký tự hex) và trả về; mỗi request một id khác nhau.
2. **Có** — scope chảy theo `async` xuống mọi tầng; Application chỉ gọi `ILogger`, `FromLogContext` gắn `CorrelationId` vào. Đây là lý do không phải truyền id qua tham số từng hàm.
3. Dòng tóm tắt **mất** `CorrelationId` (ghi lúc quay ra, scope đã đóng); log trong endpoint **vẫn có** (nằm trong scope). `@tr` thì cả hai đều có.
4. **`Information`** — mặc định chỉ 5xx / exception mới `Error`; 404 là kết quả bình thường của request sai, không phải lỗi hệ thống.
5. **Bình thường** — request 200, Console vẫn có log; log gửi Seq mất âm thầm (sink chạy nền, không ném lỗi ra app).
6. `@tr` = **`0af7651916cd43dd8448eb211c80319c`** — .NET dùng lại trace-id của bên gọi thay vì tạo mới.

</details>

### C. Log đầy đủ và exception có ngữ cảnh — TicketHub (buổi 37)

**Đã làm sẵn:**
- `Events.Application/Logging/EventsLog.cs` — `[LoggerMessage]` mẫu `EventCreated` (1001), đã gọi trong `CreateAsync`.
- `Api/Errors/UnhandledExceptionHandler.cs` — khung, trả `false`.
- `TODO (buổi #37)` trong `EventsLog.cs`, `OrganizerEventService.cs`, `DomainExceptionHandler.cs`, `UnhandledExceptionHandler.cs`, `Program.cs` (2 chỗ).

**Bạn viết:** bước 1–4.

**Bước 1 — `EventsLog`.** Thêm 5 method theo mẫu `EventCreated`: `EventUpdated` (1002), `TicketTypeAdded` (1003, thêm tham số `ticketTypeId`), `EventPublished` (1004), `EventCancelled` (1005) mức `Information`; `EventNotOwned` (1006) mức `Warning`, message vd. `"Organizer {OrganizerId} requested event {TicketEventId} that is missing or not theirs"`.

**Bước 2 — `OrganizerEventService`.** Gọi đúng method sau khi lưu thành công ở `UpdateAsync`, `AddTicketTypeAsync`, `PublishAsync`, `CancelAsync` (thay 2 dòng `LogInformation` cũ); trong `GetOwnedAsync` khi trả `null` → `EventNotOwned`.

**Bước 3 — exception handler.**
- `DomainExceptionHandler`: inject `ILogger<DomainExceptionHandler>`; khi `status != 0` ghi `Warning` gồm `Title` và `exception.Message` (vd. `"{Title}: {Reason}"`) trước khi trả ProblemDetails.
- `UnhandledExceptionHandler`: inject `IDiagnosticContext` (namespace `Serilog`), gọi `SetException(exception)`.
- `Program.cs`: `AddExceptionHandler<UnhandledExceptionHandler>()` **sau** `DomainExceptionHandler`.

**Bước 4 — `TicketEventId` trên dòng tóm tắt.** Trong `EnrichDiagnosticContext`: `http.GetRouteValue("id")` khác `null` → `diagnostic.Set("TicketEventId", ...)`.

**Bước 5 — chạy và xem** (Seq, lọc theo `CorrelationId`):
1. Tạo sự kiện → thêm hạng vé → sửa → publish → hủy: mỗi bước một dòng nghiệp vụ có `EventId.Id` 1001–1005.
2. Publish một sự kiện **chưa có hạng vé** → 400: có những dòng nào?
3. Gọi `PUT` vào một id không phải của mình → 404 + `Warning` `EventNotOwned`.
4. Lỗi 500: `docker stop tickethub-redis`, publish một sự kiện nháp (lưu DB xong, xóa cache lỗi) → dòng tóm tắt có gì? `docker start tickethub-redis`.

### D. MongoDB đọc ghi cơ bản — [MongoLab/](MongoLab/) (buổi 37)

**Đã làm sẵn:** project console, package `MongoDB.Driver` 3.13.0, phần ghi 30.000 document, document sai kiểu, class `EventDoc` / `EventAttrs`, đoạn thử transaction.

**Bạn viết:** các `TODO (buổi #37)` ở mục 2, 3, 4 của `Program.cs`.

```
docker run -d --name lab37-mongo -p 27017:27017 mongo:8
cd /d D:\MyData\MyProjects\learning-notes
dotnet run --project src/16_Logging/MongoLab
```

Xem kế hoạch truy vấn bằng `mongosh` trong container (trước và sau khi tạo index):

```
docker exec lab37-mongo mongosh lab37 --quiet --eval "db.events.find({'attrs.genre':'rock'}).explain().queryPlanner.winningPlan"
docker exec lab37-mongo mongosh lab37 --quiet --eval "db.events.createIndex({'attrs.genre':1})"
```

Dọn: `docker rm -f lab37-mongo`.

**Đoán trước khi chạy:**
1. Bước C.5.2: publish sự kiện chưa có hạng vé → 400. Trước khi làm bước 3, log có dòng nào ghi lý do lỗi không?
2. Bước C.5.4: lỗi 500 — dòng log của `ExceptionHandlerMiddleware` có `CorrelationId` không? Có `TicketEventId` không?
3. `EventNotOwned` ghi ở `GetOwnedAsync` — response cho client có đổi gì không (vẫn 404)?
4. MongoLab: đếm `attrs.agelimit` (sai hoa thường) ra bao nhiêu — lỗi hay số?
5. MongoLab: 100 lệnh `Inc("sold", 1)` chạy song song trên cùng document (đang `sold = 2`) → `sold` cuối cùng?
6. MongoLab: transaction trên container `mongo:8` chạy bình thường → thành công hay lỗi?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. **Không** — .NET 10 không log exception mà `IExceptionHandler` đã xử lý; chỉ có dòng tóm tắt `responded 400`, không biết vì sao. Sau bước 3 mới có `Warning` `Business rule violated: ...`.
2. **Có `CorrelationId`** (middleware nằm trong scope correlation), **không có `TicketEventId`**; dòng tóm tắt sau bước 3–4 có cả hai + exception.
3. **Không đổi** — vẫn 404 (chống IDOR, #49); log chỉ phía server, client không biết id có tồn tại hay không.
4. **0**, không lỗi — Mongo phân biệt hoa thường, field không có thì không khớp (giống `jsonb` trả `NULL`).
5. **102** — `$inc` nguyên tử trên một document, không mất lượt nào (khác "đọc → cộng → ghi" ở app).
6. **Lỗi** — `NotSupportedException: Standalone servers do not support transactions.` Mongo có transaction từ 4.0 nhưng chỉ trên replica set; container `mongo:8` mặc định là server đơn lẻ. Chạy `mongo:8 --replSet rs0` + `rs.initiate()` (replica set một node, chuỗi kết nối thêm `directConnection=true`) thì transaction chạy được.

</details>

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Nội suy chuỗi trong log (buổi 35)

- **Vấn đề**: `logger.LogInformation($"Published event {id}")` → mất property, mỗi giá trị một `@mt` khác, ghép chuỗi cả khi level đang tắt.
- **Best Practice**: luôn message template hằng + tham số; bật analyzer `CA2254` (template phải là hằng) để IDE nhắc.

### B. Sửa `Logging:LogLevel` mà log không đổi (buổi 35)

- **Vấn đề**: đã chuyển sang Serilog nhưng vẫn chỉnh section `"Logging"` → không tác dụng.
- **Best Practice**: xóa section `"Logging"` cho khỏi nhầm; level đặt ở `Serilog:MinimumLevel` (+ `Override`).

### C. Đường dẫn file log tương đối (buổi 35)

- **Vấn đề**: `"path": "logs/log-.json"` tính theo working directory → chạy dạng service / IIS thì log có thể rơi vào thư mục hệ thống hoặc không có quyền ghi.
- **Best Practice**: production đặt đường dẫn tuyệt đối qua cấu hình theo môi trường; container thì ghi Console (stdout), để hạ tầng gom log.

### D. Khai báo lại `WriteTo` ở `appsettings.Development.json` (buổi 35)

- **Vấn đề**: cấu hình .NET gộp **mảng theo vị trí**, không thay thế → `"WriteTo": [ { "Name": "Console" } ]` ở Development chỉ đè phần tử 0, sink File ở vị trí 1 vẫn còn (đã thử). Muốn bỏ sink mà không được, hoặc sinh ra cấu hình lai khó hiểu.
- **Best Practice**: file môi trường chỉ override `MinimumLevel`; cần khác sink thì dùng `WriteTo` dạng object có tên (`"WriteTo": { "ConsoleSink": {...} }`) để đè theo khóa.

### E. Không có bootstrap logger / quên `CloseAndFlush` (buổi 35)

- **Vấn đề**: app chết lúc khởi động mà không log nào ghi lại lý do; thoát mà không flush có thể mất những log cuối (sink có bộ đệm).
- **Best Practice**: hai giai đoạn (mục 2.F), `try / catch Log.Fatal / finally Log.CloseAndFlush()`.

### F. `AddSerilog()` không tham số, bootstrap logger không sink (buổi 35, gặp khi làm bài)

- **Vấn đề**: `new LoggerConfiguration().CreateBootstrapLogger()` không có `WriteTo` → `Log.Fatal` không ra đâu; `AddSerilog()` không tham số dùng luôn `Log.Logger` (logger rỗng đó) → section `"Serilog"` không bao giờ được đọc. App chạy bình thường nhưng **không một dòng log nào**, không báo lỗi (đã thử).
- **Best Practice**: bootstrap có `.WriteTo.Console()`; `AddSerilog((services, lc) => lc.ReadFrom.Configuration(builder.Configuration).ReadFrom.Services(services))`. Chạy app xong nhìn Console ngay — không thấy `Now listening on` là logger chưa ổn.

### G. File log `.json` nằm trong thư mục project bị chép vào `bin/` (buổi 35, gặp khi chạy)

- **Vấn đề**: Web SDK coi mọi `**/*.json` trong project là Content (như `appsettings.json`) → mỗi lần build, `logs/log-*.json` bị **chép sang `bin/.../logs/`** (và vào gói publish). Thấy log "ở trong bin" thật ra là bản chép cũ, không phải nơi app đang ghi.
- **Best Practice**: đặt đuôi `.clef` (Compact Log Event Format) thay `.json`, hoặc ghi ra ngoài thư mục project, hoặc `<Content Remove="logs/**" />` trong `.csproj`.

### H. Hai process ghi cùng một file log (buổi 35, gặp khi chạy)

- **Vấn đề**: file đang bị process khác giữ → Serilog không ghi chung mà mở file mới `log-20261111_001.json` → log một ngày nằm rải ở nhiều file.
- **Best Practice**: mỗi instance một đường dẫn riêng; hoặc `"shared": true` (chậm hơn); production nhiều instance thì ghi Console / gửi thẳng tới hệ gom log thay vì file chung.

### I. Tên property trùng `EventId` của framework (buổi 35)

- **Vấn đề**: `ILogger` của .NET có khái niệm **EventId** riêng (mã loại log) và Serilog ghi nó ra property `EventId`: log của Kestrel có `"EventId":{"Id":14,"Name":"ListeningOnAddress"}`. Log của mình cũng tên `EventId` (id sự kiện TicketHub) → lọc `EventId` trộn hai nghĩa.
- **Best Practice**: với domain có chữ "Event", đặt tên rõ nghĩa hơn (vd. `TicketEventId`) — tên property là "API" của log, chọn một lần rồi giữ cố định.

### J. Middleware correlation id đặt sai chỗ (buổi 36)

- **Vấn đề**: đặt sau `UseSerilogRequestLogging` / `UseExceptionHandler` → dòng tóm tắt và log exception (đúng những dòng cần nhất khi điều tra lỗi) không có id.
- **Best Practice**: đặt **đầu tiên** trong pipeline; kiểm bằng cách lọc theo id và đếm đủ các dòng của request.

### K. Log quá nhiều hoặc sai level (buổi 36)

- **Vấn đề**: để `Microsoft.AspNetCore` ở `Information` → mỗi request 5–10 dòng; ghi 404 / validation là `Error` → báo động giả, che mất lỗi thật.
- **Best Practice**: framework `Warning` + một dòng `UseSerilogRequestLogging`; `Error` chỉ cho thứ cần người sửa.

### L. Tin header correlation id của client không kiểm tra (buổi 36)

- **Vấn đề**: chép nguyên `X-Correlation-Id` vào log → client gửi chuỗi rất dài hoặc có ký tự xuống dòng → làm phình / giả mạo dòng log (log injection).
- **Best Practice**: giới hạn độ dài và ký tự cho phép (vd. tối đa 64 ký tự chữ, số, `-`); không hợp lệ thì sinh id mới.

### M. Sink mạng (Seq, Elasticsearch) sập mà không ai biết (buổi 36)

- **Vấn đề**: sink gửi theo lô, lỗi được nuốt để không làm sập app → kho log mất dữ liệu âm thầm (đã thử).
- **Best Practice**: giữ thêm Console / File làm bản dự phòng; bật `Serilog.Debugging.SelfLog.Enable(Console.Error)` khi dò lỗi cấu hình sink; giám sát chính kho log.

### N. Ghi dữ liệu nhạy cảm vào log / property (buổi 36)

- **Vấn đề**: enrich cả header `Authorization`, body request, email, số điện thoại → kho log thành nơi rò rỉ dữ liệu.
- **Best Practice**: chỉ enrich id (`UserId` = `sub`), không token, không mật khẩu; cân nhắc che dữ liệu cá nhân.

### O. Rải log ở mọi endpoint (buổi 37)

- **Vấn đề**: `LogInformation("Start X")` / `("End X")` ở từng endpoint → gấp đôi số dòng, trùng với request logging, không thêm thông tin.
- **Best Practice**: request logging lo phần HTTP; service ghi sự kiện nghiệp vụ sau khi thành công; handler ghi lỗi.

### P. Log và ném lại (log-and-rethrow) (buổi 37)

- **Vấn đề**: `catch (Exception ex) { _logger.LogError(ex, ...); throw; }` ở nhiều tầng → một lỗi thành 3–4 dòng `Error` giống nhau, đếm lỗi sai.
- **Best Practice**: chỉ log exception **một lần** ở chỗ xử lý cuối (exception handler); tầng dưới muốn thêm ngữ cảnh thì set vào `IDiagnosticContext` / scope, hoặc bọc exception mới kèm thông tin.

### Q. Tin rằng framework tự log exception (buổi 37)

- **Vấn đề**: .NET 10 bỏ log mặc định cho exception đã được `IExceptionHandler` xử lý → lỗi nghiệp vụ 400 / 409 biến mất khỏi log (đã thử).
- **Best Practice**: handler tự ghi `Warning`; kiểm bằng cách cố tình gây lỗi rồi tìm trên Seq.

### R. `ObjectId` / dữ liệu Mongo đọc bằng class lệch kiểu (buổi 37)

- **Vấn đề**: collection không có schema → một document lệch kiểu làm `FormatException` khi đọc cả danh sách (đã thử), lỗi xuất hiện xa chỗ ghi.
- **Best Practice**: một nơi duy nhất ghi vào collection; bật **schema validation** của Mongo (`$jsonSchema`) cho field quan trọng; class đọc dùng kiểu nullable / `[BsonIgnoreExtraElements]`.

### S. Dùng Mongo như relational (buổi 37)

- **Vấn đề**: tách sự kiện, hạng vé, đơn ra nhiều collection rồi tự "join" trong code, cần transaction nhiều document trên server đơn lẻ → không chạy (đã thử) hoặc chậm.
- **Best Practice**: thiết kế theo **cách đọc** — gom thứ đọc cùng nhau vào một document; dữ liệu cần ràng buộc chéo → giữ ở relational (mục 15.G).

### T. Lấy route value sau exception (buổi 37, gặp khi chạy)

- **Vấn đề**: `http.GetRouteValue("id")` trong `EnrichDiagnosticContext` chạy đúng với 2xx, nhưng với 400 / 500 trả `null` → đúng những dòng lỗi lại mất `TicketEventId`.
- **Best Practice**: đọc `IExceptionHandlerFeature.RouteValues` trước, không có mới dùng `Request.RouteValues` (mục 2.P); luôn thử cả đường lỗi khi thêm ngữ cảnh cho log.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1 (buổi 35): Structured logging là gì, khác log chữ thường ở đâu? Vì sao không nên dùng `$"..."` trong `LogInformation`?**

- **Trả lời**: Mỗi log lưu **riêng** mẫu câu (`@mt`) và các giá trị thành property (`"TicketEventId": "..."`, `"OrganizerId": "..."`), thay vì một chuỗi đã ghép. → Công cụ gom log (Seq, Elasticsearch / Kibana) lọc / đếm theo field (`TicketEventId = X`, organizer nào publish nhiều nhất), nhóm theo `@mt` — không cần regex, đổi câu chữ không trượt. `$"..."` ghép chuỗi **trước khi** gọi logger → Serilog chỉ nhận chuỗi thành phẩm: mất property, mỗi giá trị một `@mt` khác (không nhóm được), vẫn tốn công ghép kể cả khi level đang tắt.

**Câu hỏi 2 (buổi 35): `ILogger<T>` và Serilog quan hệ thế nào? Tầng Application nên tham chiếu package nào, vì sao?**

- **Trả lời**: `ILogger<T>` là **interface** của .NET — code chỉ gọi `LogInformation`, không biết log đi đâu. Serilog là **phần thực hiện** phía sau (lọc level, định dạng, sink), nối vào bằng `AddSerilog(...)` ở `Program.cs` — ngoài `Program.cs` + `appsettings.json` không file nào `using Serilog` (giống `IDistributedCache` / Redis ở #32). Application tham chiếu **`Microsoft.Extensions.Logging.Abstractions`**, **không** Serilog: quy tắc phụ thuộc Clean Architecture (tầng trong chỉ biết interface), đổi sang NLog / OpenTelemetry chỉ sửa `Program.cs`, test service truyền `NullLogger<T>.Instance`.
  - *Lưu ý:* Serilog không "format lại" `ILogger` mà **thay** phần xử lý phía sau interface đó.

**Câu hỏi 3 (buổi 35): Vì sao cần bootstrap logger và `Log.CloseAndFlush()`? Lỗi thiếu connection string lúc khởi động sẽ được ghi ở đâu?**

- **Trả lời**: Serilog thật dựng từ `appsettings.json` → phải đọc xong cấu hình. Lỗi xảy ra **trước** đó (thiếu connection string, `ValidateOnBuild` hỏng) không có logger nào ghi → bootstrap logger tạm (chỉ Console) tạo ngay dòng đầu để `catch` ghi được `Log.Fatal`. Lỗi thiếu connection string → **chỉ Console** (bước 6: `[FTL] Application terminated unexpectedly`), không vào file vì sink File thuộc logger thật chưa dựng. `CloseAndFlush` trong `finally`: một số sink gom log vào **bộ đệm** (file có buffer, gửi qua mạng tới Seq / Elasticsearch) → thoát ngay thì mất những log cuối — thường chính là log `Fatal`; flush đẩy hết rồi đóng sink.

**Câu hỏi 4 (buổi 36): Correlation id giải quyết vấn đề gì? Vì sao một log trong tầng Application (không biết gì về HTTP) vẫn mang `CorrelationId`?**

- **Trả lời**: Server chạy nhiều request **song song** → log xen kẽ trong cùng file / Seq; khi một request lỗi cần lấy đúng các dòng của nó (SQL nào, service ghi gì, kết thúc status nào). Correlation id gắn chung vào mọi dòng của request → một lần lọc `CorrelationId = 'thu-publish'` ra đủ 5 dòng; trả về client để người dùng / hỗ trợ báo lỗi kèm mã. Log ở Application vẫn có id vì: `BeginScope` lưu trong `AsyncLocal` → **chảy theo luồng `async`** xuống mọi code chạy bên trong `await next(context)`; và **logger** gắn id (enricher `FromLogContext` đọc scope hiện tại), không phải code — service chỉ gọi `LogInformation`, không nhận id qua tham số.

**Câu hỏi 5 (buổi 36): TraceId (`@tr`) và `X-Correlation-Id` khác nhau thế nào? Khi gọi sang service khác thì id đi theo bằng cách nào?**

- **Trả lời**: TraceId do .NET tự tạo theo **W3C Trace Context**, có trên **mọi** log của request (kể cả middleware ngoài cùng), dành cho hệ tracing (OpenTelemetry, Jaeger). `X-Correlation-Id` do middleware mình viết, chỉ có trong scope (đặt sai chỗ là mất — bước 6), trả về client cho người đọc. Sang service khác: `HttpClient` **tự gửi** `traceparent: 00-<trace-id>-<span-id>-01`, bên nhận dùng lại trace-id (bước 5: gửi `0af76519...` → log có đúng `TraceId = 0af76519...`) → cả chuỗi gọi chung một trace-id không cần code. `X-Correlation-Id` **không** tự đi — phải tự thêm header (thường bằng `DelegatingHandler` trên `HttpClient`), qua message queue thì tự đặt vào message. Microservices: TraceId là xương sống, correlation id là lớp thêm cho con người.

**Câu hỏi 6 (buổi 36): Chọn level cho các tình huống: (a) sự kiện được publish; (b) request trả 404; (c) xóa cache lỗi sau khi DB đã lưu; (d) cổng thanh toán timeout, đơn không thanh toán được; (e) câu SQL EF chạy. Vì sao?**

- **Trả lời**:
  - **(a) `Information`** — sự kiện nghiệp vụ, luồng bình thường.
  - **(b) `Information`**, không phải `Error` — lỗi do client (id sai / không phải của họ), hệ thống không hỏng, không có gì để sửa; ghi `Error` thì báo động giả che lỗi thật (bẫy 4.K). Serilog cũng chọn `INF` (bước 5). 404 tăng đột biến là việc của giám sát, không phải level từng dòng.
  - **(c) `Warning`** — bất thường nhưng hệ thống vẫn đúng: DB đã lưu, TTL tự sửa cache.
  - **(d) `Error`** — thao tác thất bại thật, khách không trả được tiền, cần người xem. Ranh giới `Warning` / `Error` = hệ thống **có tự xử lý được không**: retry lần 1 timeout → `Warning`, hết retry vẫn lỗi → `Error`.
  - **(e) bản chất `Debug`** — thông tin cho dev. EF tự ghi ở `Information` → kiểm soát bằng `Override`: Development `Information` để xem SQL, Production `Warning` (mỗi request vài câu SQL làm phình kho log, có thể lộ dữ liệu).

**Câu hỏi 7 (buổi 37): Trong một API, log nên đặt ở những tầng nào, mỗi tầng ghi gì? Vì sao không log ở từng endpoint, và vì sao không log-and-rethrow?**

- **Trả lời**:
  - **Request logging**: mỗi request một dòng — method, path, status, thời gian, `UserId`, `CorrelationId`, `TicketEventId`, exception nếu 500. **Service**: sự kiện nghiệp vụ **sau khi lưu thành công** (`EventPublished` 1004) + tín hiệu bảo mật (`EventNotOwned` 1006, `Warning`). **Exception handler**: lỗi đã xử lý (400 / 409) → `Warning` kèm lý do; lỗi 500 → gắn exception vào dòng tóm tắt.
  - Không log ở từng endpoint: request logging đã ghi "ai gọi gì, kết quả ra sao" → chỉ nhân đôi số dòng.
  - Không log-and-rethrow (`catch { LogError; throw; }` ở nhiều tầng): một lỗi thành 3–4 dòng `Error` giống nhau → đếm lỗi sai, cảnh báo lặp, stack trace phình kho log. Log **một lần** ở chỗ xử lý cuối; tầng dưới thêm ngữ cảnh bằng `IDiagnosticContext` / scope hoặc bọc exception mới (`throw new XyzException("...", ex)`).

**Câu hỏi 8 (buổi 37): Vì sao log exception của lỗi 500 hay mất ngữ cảnh nghiệp vụ (vd. `TicketEventId`)? Làm thế nào để có một dòng log chứa đủ exception + ngữ cảnh?**

- **Trả lời**:
  - Ngữ cảnh **đã có** trước khi lỗi (dòng `Event ... published` có `TicketEventId`). Vấn đề là **chỗ và lúc ghi log**: exception bay ngược ra ngoài, `UseExceptionHandler` (gần ngoài cùng) mới bắt và ghi → scope / tham số bên trong (service, endpoint) đã kết thúc. `CorrelationId` còn vì `CorrelationIdMiddleware` nằm **ngoài** `UseExceptionHandler`, scope vẫn mở. Một dòng log chỉ nhận ngữ cảnh của các scope **bao quanh chỗ ghi**, không phải chỗ exception xảy ra.
  - Gom về **dòng tóm tắt request** (ghi cuối, ở lớp ngoài): `IDiagnosticContext.Set` trong `EnrichDiagnosticContext` (`TicketEventId` từ route values — khi có exception đọc `IExceptionHandlerFeature.RouteValues` vì route values đã bị xóa, bẫy 4.T; `UserId` từ `sub`) + `IDiagnosticContext.SetException(ex)` trong `IExceptionHandler` đăng ký cuối, trả `false` → `ERR HTTP POST .../publish responded 500` chứa exception + `TicketEventId` + `UserId` + `CorrelationId`.

**Câu hỏi 9 (buổi 37): MongoDB khác PostgreSQL + `jsonb` ở những điểm nào khi lưu dữ liệu nhiều hình dạng? Khi nào chọn Mongo cho TicketHub, khi nào không?**

- **Trả lời**:
  - Mongo: database → **collection** → **document** (BSON); collection tự tạo khi ghi lần đầu, không schema; `_id` bắt buộc (mặc định `ObjectId`).
  - Giống `jsonb`: đều schema lúc đọc — ghi gì cũng nhận, sai kiểu lộ lúc đọc (`FormatException` / lỗi ép `::int`), sai tên field trả rỗng / `NULL` âm thầm.
  - Khác: Postgres có cột thường + ràng buộc + `JOIN` cho phần cố định, Mongo mọi thứ là document; Mongo index đường dẫn bất kỳ tự nhiên (`createIndex({"attrs.genre": 1})`), GIN của `jsonb` chỉ phục vụ `@>`; Mongo `$set` / `$inc` từng field nguyên tử trên một document; transaction nhiều bản ghi: Postgres luôn có, Mongo chỉ trên replica set / cluster và tốn hơn; Mongo có sharding sẵn.
  - TicketHub: **không** dùng Mongo cho lõi (sự kiện, hạng vé, giữ vé, đơn, thanh toán — quan hệ chặt, ACID nhiều bản ghi); thuộc tính riêng từng loại sự kiện → cột `jsonb` là đủ. **Có thể** cho phần đọc cả cụm, ít ràng buộc, ghi nhiều (snapshot trang chi tiết dựng sẵn, audit / lịch sử hoạt động, nội dung người dùng đổi hình dạng liên tục) — và chỉ khi có nhu cầu cụ thể đo được.

---

## 6. Các buổi trong mục

- [x] **Buổi 35:** Serilog: cấu hình structured logging ra console và file *(mục 2.A–F, 3.A, 4.A–I · làm trên TicketHub)*
- [x] **Buổi 36:** ⭐ Log level, sink, enricher và correlation id cho từng request *(mục 2.G–L, 3.B, 4.J–N · làm trên TicketHub)*
- [x] **Buổi 37:** Thêm log cho toàn bộ endpoint, log exception có ngữ cảnh. Thử MongoDB đọc ghi cơ bản *(mục 2.M–R, 3.C–D, 4.O–T · TicketHub + MongoLab)*
