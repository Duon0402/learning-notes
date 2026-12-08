# Microservices — Observability — Sổ tay tra cứu (Mục 28)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và kết quả chạy thật: [README.md](README.md). Code thật: `D:\MyData\MyProjects\TicketHub` — `ObservabilityExtensions.cs` của mỗi service (Gateway, `TicketHub.Api/Observability`, Notification), `Program.cs`, `appsettings.json` (mục `Serilog`), `compose.yaml` (`seq`, `aspire-dashboard`).
>
> Phiên bản: .NET 10 · Serilog.AspNetCore 10.0.0 · Serilog.Sinks.Seq 9.1.0 · OpenTelemetry .NET 1.21.0 · Aspire Dashboard 13.6.5 · MassTransit 8.5.12.

## Mục lục

- [1. Ba trụ: log, trace, metrics](#1-ba-trụ-log-trace-metrics)
- [2. Trace, span, TraceId, `traceparent`](#2-trace-span-traceid-traceparent)
- [3. TraceId đi qua từng chặng](#3-traceid-đi-qua-từng-chặng)
- [4. Log tập trung: Serilog + Seq](#4-log-tập-trung-serilog--seq)
- [5. OpenTelemetry — các thành phần](#5-opentelemetry--các-thành-phần)
- [6. Cấu hình OpenTelemetry cho một service](#6-cấu-hình-opentelemetry-cho-một-service)
- [7. Đọc một trace](#7-đọc-một-trace)
- [8. Sampler — lọc trace rác](#8-sampler--lọc-trace-rác)
- [9. Metrics](#9-metrics)
- [10. Health check: live và ready](#10-health-check-live-và-ready)
- [11. Compose và lệnh hay dùng](#11-compose-và-lệnh-hay-dùng)
- [12. Bẫy hay gặp](#12-bẫy-hay-gặp)
- [13. Câu hỏi phỏng vấn hay gặp](#13-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Ba trụ: log, trace, metrics

| | Trả lời câu hỏi | Ví dụ TicketHub | Xem ở |
|---|---|---|---|
| **Log** | Chuyện gì đã xảy ra, chi tiết | `Email for order … sent` | Seq (:8081) |
| **Trace** | Một request đi qua **đâu**, mỗi đoạn **mất bao lâu** | Thanh toán 657 ms, trong đó cổng thanh toán 174 ms | Aspire Dashboard (:18888) |
| **Metrics** | Hệ thống **tổng thể** thế nào theo thời gian | Request / giây, p95 độ trễ, % lỗi, GC | Aspire Dashboard |

Dùng cùng nhau: **metrics** báo chậm / lỗi → mở **trace** chậm xem chặng nào → lọc **log** theo TraceId của trace đó.

---

## 2. Trace, span, TraceId, `traceparent`

```text
traceparent: 00-55f54809849c29292baab2184d0bc377-85073a5853f045df-01
             │  └────────── TraceId (32 hex) ──────┘ └─ SpanId ─┘ └ cờ (01 = sampled)
```

- **Span**: một đoạn việc (request HTTP, câu SQL, gửi / nhận message) — có bắt đầu, kết thúc, `SpanId`, `ParentSpanId`.
- **Trace**: cây các span của **một** request, chung **TraceId**.
- .NET: `Activity` = span; `Activity.Current` mang TraceId của đoạn đang chạy. Serilog gắn `TraceId` / `SpanId` của `Activity.Current` vào mọi log.

| | `X-Correlation-Id` (#35–36) | TraceId W3C |
|---|---|---|
| Tạo / chuyển tiếp | Middleware tự viết, mỗi kênh tự chuyển | .NET, YARP, HttpClient, MassTransit tự làm |
| Chuẩn | Tự đặt | W3C Trace Context — công cụ tracing hiểu |
| Dùng cho | Trả client làm "mã yêu cầu" | Ghép log / trace giữa các service |

---

## 3. TraceId đi qua từng chặng

| Chặng | Cơ chế | Tự động? |
|---|---|---|
| Client → Gateway | ASP.NET Core đọc `traceparent` (không có → tạo trace mới) | Có |
| Gateway → TicketHub | YARP / HttpClient gắn `traceparent` vào request đi | Có |
| TicketHub → outbox → RabbitMQ | MassTransit ghi header `MT-Activity-Id` vào message — **cả trong `outbox_message.headers`** | **Chỉ khi nguồn `MassTransit` có listener** |
| RabbitMQ → Notification | MassTransit đọc `MT-Activity-Id`, tạo span con | Như trên, ở bên nhận |

```mermaid
sequenceDiagram
    participant C as Client
    participant G as Gateway
    participant A as TicketHub
    participant O as outbox_message
    participant N as Notification
    C->>G: POST /pay
    G->>A: traceparent: 00-55f5…
    A->>O: INSERT … headers {MT-Activity-Id: 00-55f5…}
    O-->>N: dịch vụ nền gửi (có thể muộn) — vẫn MT-Activity-Id
    Note over G,N: mọi span / log mang TraceId 55f5…
```

Nối chặng RabbitMQ — #70 (tự viết listener, ở **cả** bên gửi và bên nhận):

```csharp
ActivitySource.AddActivityListener(new ActivityListener
{
    ShouldListenTo = source => source.Name == "MassTransit",
    Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData
});
```

#71: `AddSource("MassTransit")` của OpenTelemetry **chính là** một listener → bỏ đoạn trên.

---

## 4. Log tập trung: Serilog + Seq

```csharp
builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services));
var app = builder.Build();
app.UseSerilogRequestLogging();   // một dòng mỗi request
```

```json
"Serilog": {
  "MinimumLevel": { "Default": "Information", "Override": { "Microsoft.AspNetCore": "Warning" } },
  "WriteTo": [
    { "Name": "Console", "Args": { "outputTemplate": "[{Timestamp:HH:mm:ss} {Level:u3}] ({TraceId}) {Message:lj}{NewLine}{Exception}" } },
    { "Name": "Seq", "Args": { "serverUrl": "http://localhost:5341" } }
  ],
  "Enrich": [ "FromLogContext" ],
  "Properties": { "Application": "Notification" }
}
```

| Việc | Cách |
|---|---|
| Ghi đè địa chỉ Seq trong compose | `Serilog__WriteTo__<chỉ số>__Args__serverUrl: http://seq:5341` — chỉ số = vị trí sink trong `WriteTo` |
| Lọc một request trong Seq | `@TraceId = '55f54809…'` |
| Lọc một service | `Application = 'Notification'` |
| Bớt log ồn | `MinimumLevel.Override` cho namespace (`Microsoft.EntityFrameworkCore`, `System.Net.Http`, `Polly`) |

---

## 5. OpenTelemetry — các thành phần

```mermaid
flowchart LR
    subgraph S[Mỗi service]
        I[Instrumentation<br/>ASP.NET Core · HttpClient · runtime<br/>AddSource / AddMeter] --> SA[Sampler<br/>giữ / bỏ span]
        SA --> E[Exporter OTLP]
        R[Resource<br/>service.name] -.gắn vào mọi span / số đo.-> E
    end
    E -->|OTLP :4317 / :18889| D[Aspire Dashboard<br/>UI :18888]
    E -.đổi endpoint.-> J[Jaeger / Tempo / Datadog…]
```

| Phần | Vai trò | TicketHub |
|---|---|---|
| **Resource** | Dữ liệu của ai | `AddService("gateway" / "tickethub-api" / "notification")` |
| **Instrumentation** | Chỗ sinh span / số đo | ASP.NET Core, HttpClient, runtime; `AddSource("MassTransit", "Npgsql", "Yarp.ReverseProxy")`, `AddMeter("MassTransit")` |
| **Sampler** | Giữ / bỏ span nào | `ParentBasedSampler(DropRootSpansSampler)` |
| **Exporter** | Gửi đi đâu | `AddOtlpExporter()` đọc `OTEL_EXPORTER_OTLP_ENDPOINT` |

**OTLP** = giao thức chuẩn, mọi backend hiểu → đổi công cụ xem chỉ đổi biến môi trường, không sửa code.

---

## 6. Cấu hình OpenTelemetry cho một service

Package: `OpenTelemetry.Extensions.Hosting`, `OpenTelemetry.Exporter.OpenTelemetryProtocol`, `OpenTelemetry.Instrumentation.AspNetCore`, `.Http`, `.Runtime`.

```csharp
public static IServiceCollection AddTelemetry(this IServiceCollection services, string serviceName,
    string[] activitySources, string[] meters, string[]? dropRootSpans = null)
{
    services.AddOpenTelemetry()
        .ConfigureResource(resource => resource.AddService(serviceName))
        .WithTracing(tracing => tracing
            .SetSampler(new ParentBasedSampler(new DropRootSpansSampler(dropRootSpans ?? [])))
            .AddAspNetCoreInstrumentation(options => options.Filter = http => !http.Request.Path.StartsWithSegments("/health"))
            .AddHttpClientInstrumentation()
            .AddSource(activitySources)
            .AddOtlpExporter())
        .WithMetrics(metrics => metrics
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddRuntimeInstrumentation()
            .AddMeter(meters)
            .AddOtlpExporter());
    return services;
}
```

Mỗi service gọi **một lần**, trong `Program.cs` **của chính nó**:

```csharp
builder.Services.AddTelemetry("tickethub-api", ["MassTransit", "Npgsql"], ["MassTransit"], ["postgresql", "CONNECT"]);   // TicketHub.Api
builder.Services.AddTelemetry("notification", ["MassTransit", "Npgsql"], ["MassTransit"]);                              // Notification
builder.Services.AddTelemetry("gateway", ["Yarp.ReverseProxy"], [], ["proxy.cluster_health_checks"]);                  // Gateway
```

Thứ tự các lệnh trong `WithTracing` không quan trọng — builder chỉ ghi nhận, áp dụng khi dựng `TracerProvider`.

---

## 7. Đọc một trace

Thanh toán qua gateway (18 span, 3 service):

```text
gateway        POST /api/{**rest} → proxy.forwarder → POST (HttpClient)
└ tickethub-api   POST /api/orders/{id}/pay            657 ms
    ├ postgresql ×7                                       (Npgsql)
    ├ POST → cổng thanh toán                       174 ms (dài nhất)
    ├ outbox send                                         (ghi outbox TRONG request)
    └ outbox process → OrderConfirmedEvent send          (dịch vụ nền, SAU khi trả 200)
        └ notification   order-confirmed receive → process → postgresql
```

- Span dài nhất = chỗ cần tối ưu (ở đây là cổng thanh toán).
- Notification nằm **sau** khoảng thời gian của request: outbox gửi muộn nhưng vẫn **cùng TraceId**.

---

## 8. Sampler — lọc trace rác

Việc nền không thuộc request nào sinh **trace gốc** riêng mỗi vài giây: Hangfire quét DB (`postgresql`, `CONNECT tickethub`), YARP health check (`proxy.cluster_health_checks`). Đã đo: ~140 trace / phút ở Api → 0 sau khi lọc.

```mermaid
flowchart TD
    S[Span mới] --> P{Có span cha?}
    P -- Có --> F[Theo quyết định của cha<br/>SQL trong request → giữ]
    P -- Không, span GỐC --> D{Tên bắt đầu bằng tiền tố<br/>trong dropRootSpans?}
    D -- Có --> X[Drop]
    D -- Không --> K[RecordAndSample]
```

```csharp
public class DropRootSpansSampler(string[] namePrefixes) : Sampler
{
    public override SamplingResult ShouldSample(in SamplingParameters samplingParameters)
    {
        foreach (var prefix in namePrefixes)
            if (samplingParameters.Name.StartsWith(prefix, StringComparison.Ordinal))
                return new SamplingResult(SamplingDecision.Drop);
        return new SamplingResult(SamplingDecision.RecordAndSample);
    }
}
```

| Cách lọc | Dùng khi |
|---|---|
| `AddAspNetCoreInstrumentation(o => o.Filter = …)` | Bỏ request đến theo đường dẫn (`/health`) |
| Sampler theo tên span gốc | Bỏ việc nền (job, health check chủ động) |
| `TraceIdRatioBasedSampler(0.1)` + `ParentBased` | Production: giữ 10% trace, cả trace cùng giữ / cùng bỏ |

---

## 9. Metrics

- Trace gửi gần như ngay (theo lô vài giây); **metrics gom và xuất mỗi 60 giây** → service vừa khởi động thì chưa thấy, đợi một chu kỳ.
- Số đo có sẵn: `http.server.request.duration`, `http.client.request.duration`, GC / thread pool (runtime), MassTransit (message nhận / lỗi).

---

## 10. Health check: live và ready

| | `/health/live` | `/health/ready` |
|---|---|---|
| Hỏi | Process còn sống không? | Nhận traffic được không? |
| Kiểm | Không gì (`Predicate = _ => false`) | DB (`AddDbContextCheck`), RabbitMQ (`masstransit-bus`, MassTransit tự thêm) |
| Hỏng → orchestrator | **Khởi động lại** | **Ngừng gửi traffic**, không restart |
| DB tắt (đã thử) | 200 | 503 |

```mermaid
flowchart LR
    O[Orchestrator / LB] -->|liveness| L["/health/live"]
    O -->|readiness| R["/health/ready"]
    L -- fail --> RS[Restart container]
    R -- fail --> NT[Rút khỏi load balancer]
    R --> DB[(DB)]
    R --> MQ[(RabbitMQ)]
```

```csharp
builder.Services.AddHealthChecks()
    .AddDbContextCheck<NotificationDbContext>("notification-db");   // masstransit-bus do AddMassTransit tự đăng ký

var live = app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false, ResponseWriter = WriteJson });
var ready = app.MapHealthChecks("/health/ready", new HealthCheckOptions { ResponseWriter = WriteJson });
var legacy = app.MapHealthChecks("/health");   // compose healthcheck vẫn gọi
if (allowAnonymous)   // TicketHub có fallback policy (#61)
{
    live.AllowAnonymous();
    ready.AllowAnonymous();
    legacy.AllowAnonymous();
}
```

| Trạng thái | Mã mặc định | Ví dụ |
|---|---|---|
| `Healthy` | 200 | — |
| `Degraded` | **200** | RabbitMQ tắt → `masstransit-bus: Degraded Endpoints: order-confirmed` |
| `Unhealthy` | 503 | DB tắt |

Muốn `Degraded` → 503: `ResultStatusCodes[HealthStatus.Degraded] = StatusCodes.Status503ServiceUnavailable`, hoặc đăng ký check với `failureStatus: HealthStatus.Unhealthy`. K8s còn **startup probe** cho app khởi động lâu (liveness chờ đến khi startup xong).

---

## 11. Compose và lệnh hay dùng

```yaml
aspire-dashboard:
  image: mcr.microsoft.com/dotnet/aspire-dashboard:13.6.5
  ports:
    - "18888:18888"   # giao diện
    - "4317:18889"    # OTLP gRPC cho service chạy bằng dotnet run trên máy
  environment:
    DOTNET_DASHBOARD_UNSECURED_ALLOW_ANONYMOUS: "true"   # chỉ máy dev

api:
  environment:
    OTEL_EXPORTER_OTLP_ENDPOINT: http://aspire-dashboard:18889
```

```powershell
docker compose up -d --build                                     # build lại sau khi sửa code
docker compose exec gateway wget -qO- http://api:8080/health/ready
Invoke-RestMethod http://localhost:5300/health/ready             # Notification
docker compose stop db; docker compose exec gateway wget -S -qO- http://api:8080/health/live; docker compose start db
# Dashboard: http://localhost:18888 (Traces, Metrics, Structured) · Seq: http://localhost:8081
```

---

## 12. Bẫy hay gặp

| Bẫy | Hậu quả | Cách tránh |
|---|---|---|
| MassTransit không có listener | Message không mang trace, chuỗi đứt ở RabbitMQ, không báo lỗi | Listener hoặc `AddSource("MassTransit")` ở cả bên gửi và bên nhận |
| Gọi `AddTelemetry` của nhiều service trong một `Program.cs` | Service khác không có OTel; service này hiện **sai tên** (`AddService` cuối thắng — Api hiện thành `gateway`) | Mỗi service một lời gọi, trong `Program.cs` của nó |
| Ghi đè sink Seq sai chỉ số | Container gửi log về `localhost:5341`, Seq trống | Đếm đúng vị trí sink trong `WriteTo` |
| Nhầm `X-Correlation-Id` với TraceId | Không thấy log của service khác | Tìm xuyên service bằng TraceId |
| Không lọc trace nền / `/health` | Trace thật chìm trong hàng trăm trace SQL / health | Sampler theo tên span gốc, `Filter` của ASP.NET Core |
| Liveness kiểm DB | DB chập chờn → mọi instance restart liên tục | Phụ thuộc bên ngoài để ở readiness |
| `Degraded` = 200 | LB coi là khỏe | Đổi `ResultStatusCodes` nếu Degraded nghĩa là không nên nhận traffic |
| Quên `AllowAnonymous` (có fallback policy) | Health 401 → unhealthy | `.AllowAnonymous()` cho endpoint health |
| Bỏ mất `/health` khi thêm live / ready | Compose healthcheck 404 → `api` unhealthy → `gateway` không lên | Giữ `/health` hoặc đổi healthcheck sang `/health/ready` |
| Chưa thấy metrics | Tưởng cấu hình hỏng | Đợi chu kỳ xuất 60 giây |

## 13. Câu hỏi phỏng vấn hay gặp

**Câu 1: Observability là gì? Khác monitoring thế nào?**
Monitoring: theo dõi các chỉ số đã biết trước (CPU, % lỗi) và cảnh báo. Observability: từ dữ liệu hệ thống phát ra (log, trace, metrics) trả lời được cả câu hỏi **chưa lường trước** — "vì sao request này chậm". Trong microservices một request đi qua nhiều service nên thiếu observability là không debug được. → xem [mục 1](#1-ba-trụ-log-trace-metrics)

**Câu 2: Ba trụ log, trace, metrics khác nhau thế nào? Dùng cùng nhau ra sao?**
- Log: chuyện gì đã xảy ra, chi tiết. Trace: request đi qua đâu, mỗi đoạn mất bao lâu. Metrics: hệ thống tổng thể theo thời gian (request / giây, p95, % lỗi).
- Quy trình: metrics báo chậm / lỗi → mở trace chậm xem chặng nào → lọc log theo TraceId của trace đó. → xem [mục 1](#1-ba-trụ-log-trace-metrics)

**Câu 3: Trace, span, TraceId là gì? Header `traceparent` gồm gì?**
- Span: một đoạn việc (request HTTP, câu SQL, gửi / nhận message), có `SpanId`, `ParentSpanId`. Trace: cây span của một request, chung TraceId.
- `traceparent` (chuẩn W3C): `version-TraceId-SpanId-flags`, ví dụ `00-55f5…-8507…-01` (`01` = sampled).
- Trong .NET, `Activity` chính là span. → xem [mục 2](#2-trace-span-traceid-traceparent)

**Câu 4: Correlation ID và TraceId khác nhau thế nào?**
`X-Correlation-Id` là header tự đặt, middleware tự viết, mỗi kênh phải tự chuyển tiếp; hợp để trả client làm "mã yêu cầu". TraceId theo chuẩn W3C, .NET / YARP / HttpClient / MassTransit tự truyền, công cụ tracing hiểu → dùng để ghép log / trace giữa các service. → xem [mục 2](#2-trace-span-traceid-traceparent)

**Câu 5: TraceId được truyền qua các service thế nào, kể cả qua message broker?**
- HTTP: ASP.NET Core đọc `traceparent` đến, HttpClient / YARP gắn `traceparent` vào request đi — tự động.
- RabbitMQ: MassTransit ghi header `MT-Activity-Id` vào message (kể cả trong `outbox_message`), bên nhận đọc và tạo span con.
- Bẫy trong TicketHub: MassTransit chỉ tạo Activity khi nguồn `MassTransit` có listener → không có thì chuỗi đứt ở RabbitMQ mà không báo lỗi. Sửa: `AddSource("MassTransit")` ở cả bên gửi và bên nhận. → xem [mục 3](#3-traceid-đi-qua-từng-chặng)

**Câu 6: Vì sao cần log tập trung? Structured logging là gì?**
Nhiều service, nhiều instance, container bị xóa → không thể đọc log từng máy. Gom về một chỗ (TicketHub: Serilog → Seq) và lọc theo `@TraceId`, `Application`. Structured logging: ghi log dạng thuộc tính có tên (`{OrderId}`), không chỉ chuỗi → lọc / truy vấn được. → xem [mục 4](#4-log-tập-trung-serilog--seq)

**Câu 7: OpenTelemetry là gì? Gồm những phần nào?**
Chuẩn mở + SDK để sinh và gửi trace / metrics / log, không phụ thuộc nhà cung cấp.
- Resource: dữ liệu của service nào (`service.name`).
- Instrumentation: chỗ sinh span (ASP.NET Core, HttpClient, `AddSource`).
- Sampler: giữ / bỏ span. Exporter: gửi đi bằng OTLP.
- Nhờ OTLP, đổi backend (Aspire Dashboard → Jaeger / Tempo / Datadog) chỉ đổi biến môi trường, không sửa code. → xem [mục 5](#5-opentelemetry--các-thành-phần)

**Câu 8: Cấu hình OpenTelemetry cho một ASP.NET Core service thế nào?**
`AddOpenTelemetry().ConfigureResource(r => r.AddService(name))`, `.WithTracing(...)` với instrumentation ASP.NET Core, HttpClient, `AddSource(...)`, `AddOtlpExporter()`; `.WithMetrics(...)` tương tự + runtime. Endpoint đọc từ `OTEL_EXPORTER_OTLP_ENDPOINT`. Bẫy TicketHub: gọi cấu hình của nhiều service trong một `Program.cs` → `AddService` cuối thắng, Api hiện sai tên `gateway`. → xem [mục 6](#6-cấu-hình-opentelemetry-cho-một-service)

**Câu 9: Một API bị chậm trên production. Bạn tìm nguyên nhân thế nào?**
- Metrics: endpoint nào p95 tăng, từ lúc nào, có đi cùng % lỗi không.
- Trace: mở trace chậm, tìm span dài nhất (TicketHub: thanh toán 657 ms, cổng thanh toán chiếm 174 ms); xem có nhiều câu SQL lặp (N+1) không.
- Log: lọc theo TraceId của trace đó để xem lỗi / retry / timeout. → xem [mục 7](#7-đọc-một-trace)

**Câu 10: Sampling là gì? Vì sao cần?**
Không giữ mọi trace vì tốn lưu trữ và trace thật chìm trong rác. TicketHub: việc nền (Hangfire quét DB, YARP health check) sinh ~140 trace / phút → lọc bằng `ParentBasedSampler(DropRootSpansSampler)` về 0, SQL trong request vẫn giữ. Production thường dùng `ParentBased` + `TraceIdRatioBasedSampler(0.1)`: giữ 10%, cả trace cùng giữ / cùng bỏ. → xem [mục 8](#8-sampler--lọc-trace-rác)

**Câu 11: Service vừa khởi động, trace đã có mà metrics chưa thấy. Vì sao?**
Trace gửi gần như ngay theo lô; metrics được gom và xuất theo chu kỳ (mặc định 60 giây). Đợi một chu kỳ rồi kiểm lại trước khi nghĩ cấu hình hỏng. → xem [mục 9](#9-metrics)

**Câu 12: Liveness và readiness khác nhau thế nào?**
- Liveness: process còn sống không → hỏng thì orchestrator **restart**. Không kiểm phụ thuộc bên ngoài.
- Readiness: nhận traffic được không → kiểm DB, RabbitMQ; hỏng thì **ngừng gửi traffic**, không restart.
- TicketHub đã thử: tắt DB → `/health/live` 200, `/health/ready` 503. → xem [mục 10](#10-health-check-live-và-ready)

**Câu 13: Vì sao không nên kiểm DB trong liveness probe?**
DB chập chờn → liveness của **mọi** instance fail cùng lúc → orchestrator restart hàng loạt, không giúp gì vì lỗi nằm ở DB, còn làm tệ hơn. Phụ thuộc bên ngoài đặt ở readiness. → xem [mục 10](#10-health-check-live-và-ready) và [mục 12](#12-bẫy-hay-gặp)

**Câu 14: Health check trả `Degraded` thì HTTP status là gì? Có bẫy gì?**
Mặc định `Degraded` trả **200**, `Unhealthy` trả 503. TicketHub: RabbitMQ tắt → `masstransit-bus: Degraded` mà ready vẫn 200 → load balancer coi là khỏe. Nếu Degraded nghĩa là không nên nhận traffic: đổi `ResultStatusCodes[HealthStatus.Degraded]` sang 503. Ngoài ra có fallback policy thì nhớ `AllowAnonymous()` cho endpoint health. → xem [mục 10](#10-health-check-live-và-ready)
